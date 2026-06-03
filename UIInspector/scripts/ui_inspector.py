import json
import sys
import time

try:
    import psutil
    import uiautomation as auto
    import win32api
    import win32con
    import win32gui
    import win32process
except Exception as import_error:
    psutil = None
    auto = None
    win32api = None
    win32con = None
    win32gui = None
    win32process = None
    IMPORT_ERROR = import_error
else:
    IMPORT_ERROR = None


def emit(payload):
    sys.stdout.write(json.dumps(payload, ensure_ascii=False) + "\n")
    sys.stdout.flush()


def foreground_info():
    info = {"process_name": "", "window_title": ""}
    if not win32gui or not win32process or not psutil:
        return info
    try:
        hwnd = win32gui.GetForegroundWindow()
        info["window_title"] = win32gui.GetWindowText(hwnd) or ""
        _, pid = win32process.GetWindowThreadProcessId(hwnd)
        if pid:
            info["process_name"] = psutil.Process(pid).name()
    except Exception:
        pass
    return info


def safe_value(ctrl):
    if not ctrl:
        return ""
    try:
        value_pattern = ctrl.GetValuePattern()
        if value_pattern:
            return (value_pattern.Value or "")[:2000]
    except Exception:
        pass
    try:
        text_pattern = ctrl.GetTextPattern()
        if text_pattern:
            return text_pattern.DocumentRange.GetText(2000) or ""
    except Exception:
        pass
    return ""


def safe_runtime_id(ctrl):
    try:
        runtime_id = ctrl.GetRuntimeId()
        return ".".join(str(part) for part in runtime_id)
    except Exception:
        return ""


def safe_rect(ctrl):
    result = {"left": 0, "top": 0, "width": 0, "height": 0, "bounding_rectangle": ""}
    try:
        rect = ctrl.BoundingRectangle
        left = float(getattr(rect, "left", getattr(rect, "Left", 0)))
        top = float(getattr(rect, "top", getattr(rect, "Top", 0)))
        right = float(getattr(rect, "right", getattr(rect, "Right", 0)))
        bottom = float(getattr(rect, "bottom", getattr(rect, "Bottom", 0)))
        width = max(0, right - left)
        height = max(0, bottom - top)
        result["left"] = left
        result["top"] = top
        result["width"] = width
        result["height"] = height
        result["bounding_rectangle"] = "{},{},{},{}".format(int(left), int(top), int(right), int(bottom))
    except Exception:
        pass
    return result


def control_from_cursor():
    try:
        if hasattr(auto, "ControlFromCursor"):
            return auto.ControlFromCursor()
    except Exception:
        pass
    try:
        x, y = win32api.GetCursorPos()
        if hasattr(auto, "ControlFromPoint"):
            return auto.ControlFromPoint(x, y)
    except Exception:
        pass
    return None


def focused_control():
    try:
        return auto.GetFocusedControl()
    except Exception:
        return None


def control_identity(ctrl):
    if not ctrl:
        return ""
    parts = []
    for attr in ("ProcessId", "Name", "AutomationId", "ControlTypeName", "ClassName"):
        try:
            parts.append(str(getattr(ctrl, attr, "") or ""))
        except Exception:
            parts.append("")
    return "|".join(parts)


def capture_control(event_type, ctrl):
    info = foreground_info()
    payload = {
        "event": "element_captured",
        "event_type": event_type,
        "process_name": info.get("process_name", ""),
        "window_title": info.get("window_title", ""),
        "element_name": "",
        "element_value": "",
        "control_type": "",
        "automation_id": "",
        "class_name": "",
        "runtime_id": "",
        "framework_id": "",
        "help_text": "",
        "bounding_rectangle": "",
        "left": 0,
        "top": 0,
        "width": 0,
        "height": 0,
        "error": ""
    }
    if not ctrl:
        payload["error"] = "no_control"
        return payload

    try:
        payload["element_name"] = ctrl.Name or ""
    except Exception as exc:
        payload["error"] = str(exc)
    try:
        payload["control_type"] = ctrl.ControlTypeName or ""
    except Exception:
        pass
    try:
        payload["automation_id"] = ctrl.AutomationId or ""
    except Exception:
        pass
    try:
        payload["class_name"] = ctrl.ClassName or ""
    except Exception:
        pass
    try:
        payload["framework_id"] = ctrl.FrameworkId or ""
    except Exception:
        pass
    try:
        payload["help_text"] = ctrl.HelpText or ""
    except Exception:
        pass
    payload["runtime_id"] = safe_runtime_id(ctrl)
    payload["element_value"] = safe_value(ctrl)
    payload.update(safe_rect(ctrl))
    return payload


def is_left_button_down():
    try:
        return bool(win32api.GetAsyncKeyState(win32con.VK_LBUTTON) & 0x8000)
    except Exception:
        return False


def is_ctrl_down():
    try:
        return bool(win32api.GetAsyncKeyState(win32con.VK_CONTROL) & 0x8000)
    except Exception:
        return False


def main():
    if IMPORT_ERROR:
        emit({"event": "error", "error": "import_failed: {}".format(IMPORT_ERROR)})
        return

    capture_from_mouse = "--mouse" in sys.argv
    emit({"event": "ready"})
    last_ctrl_down = False
    last_emit_at = 0

    while True:
        try:
            now = time.time()
            ctrl_down = is_ctrl_down()
            if ctrl_down and not last_ctrl_down and now - last_emit_at >= 0.05:
                last_emit_at = now
                if capture_from_mouse:
                    emit(capture_control("ctrl_mouse", control_from_cursor()))
                else:
                    emit(capture_control("ctrl_focus", focused_control()))
            last_ctrl_down = ctrl_down
        except KeyboardInterrupt:
            break
        except Exception as exc:
            emit({"event": "error", "error": str(exc)})
        time.sleep(0.08)


if __name__ == "__main__":
    main()
