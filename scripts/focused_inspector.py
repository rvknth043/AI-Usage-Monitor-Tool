import json
import sys

try:
    import psutil
    import uiautomation as auto
    import win32gui
    import win32process
except Exception as import_error:
    psutil = None
    auto = None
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


def focused_control():
    try:
        return auto.GetFocusedControl()
    except Exception:
        return None


def is_embedded_webview_child(focused_process, foreground_process):
    if focused_process not in {"msedgewebview2.exe", "chrome.exe"}:
        return False
    return foreground_process in {
        "eclipse.exe",
        "javaw.exe",
        "teams.exe",
        "ms-teams.exe",
        "msteams.exe",
        "winword.exe",
        "excel.exe",
        "powerpnt.exe",
        "outlook.exe",
        "onenote.exe"
    }


def read_value(ctrl, max_chars=1000):
    if not ctrl:
        return ""
    try:
        value_pattern = ctrl.GetValuePattern()
        if value_pattern:
            return (value_pattern.Value or "")[:max_chars]
    except Exception:
        pass
    try:
        text_pattern = ctrl.GetTextPattern()
        if text_pattern:
            return text_pattern.DocumentRange.GetText(max_chars) or ""
    except Exception:
        pass
    return ""


def runtime_id(ctrl):
    try:
        return ".".join(str(part) for part in ctrl.GetRuntimeId())
    except Exception:
        return ""


def bounds_text(ctrl):
    try:
        rect = ctrl.BoundingRectangle
        left = int(float(getattr(rect, "left", getattr(rect, "Left", 0))))
        top = int(float(getattr(rect, "top", getattr(rect, "Top", 0))))
        right = int(float(getattr(rect, "right", getattr(rect, "Right", 0))))
        bottom = int(float(getattr(rect, "bottom", getattr(rect, "Bottom", 0))))
        return "{},{},{},{}".format(left, top, right, bottom)
    except Exception:
        return ""


def capture(cmd):
    info = foreground_info()
    requested_process = (cmd.get("process_name", "") or "").lower()
    actual_process = (info.get("process_name", "") or "").lower()
    requested_title = (cmd.get("window_title", "") or "").strip()
    actual_title = (info.get("window_title", "") or "").strip()
    result = {
        "event": "element_captured",
        "event_type": cmd.get("event_type", "focused_element") or "focused_element",
        "process_name": cmd.get("process_name", "") or info.get("process_name", "") or "",
        "window_title": cmd.get("window_title", "") or info.get("window_title", "") or "",
        "element_name": "",
        "element_value": "",
        "element_details": "",
        "control_type": "",
        "automation_id": "",
        "url": cmd.get("url", "") or "",
        "error": ""
    }

    if requested_process and actual_process and requested_process != actual_process:
        result["process_name"] = info.get("process_name", "") or ""
        result["window_title"] = info.get("window_title", "") or ""
        result["error"] = "foreground_mismatch requested_process={} actual_process={}".format(requested_process, actual_process)
        return result

    if requested_process in {"chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe"}:
        if requested_title and actual_title and requested_title.lower() != actual_title.lower():
            result["process_name"] = info.get("process_name", "") or ""
            result["window_title"] = actual_title
            result["error"] = "foreground_title_mismatch requested_title={} actual_title={}".format(requested_title, actual_title)
            return result

    ctrl = focused_control()
    if not ctrl:
        result["control_type"] = "sparse_uia"
        result["error"] = "no_focused_control"
        return result

    try:
        focused_process = psutil.Process(ctrl.ProcessId).name().lower()
        if actual_process and focused_process and focused_process != actual_process and not is_embedded_webview_child(focused_process, actual_process):
            result["error"] = "focused_process_mismatch foreground_process={} focused_process={}".format(actual_process, focused_process)
            return result
        if focused_process and focused_process != actual_process:
            result["element_details"] = "focusedProcess={}".format(focused_process)
    except Exception:
        pass

    try:
        result["element_name"] = ctrl.Name or ""
    except Exception:
        pass
    try:
        result["control_type"] = ctrl.ControlTypeName or ""
    except Exception:
        pass
    try:
        result["automation_id"] = ctrl.AutomationId or ""
    except Exception:
        pass

    details = []
    try:
        details.append("className={}".format(ctrl.ClassName or ""))
    except Exception:
        pass
    try:
        details.append("frameworkId={}".format(ctrl.FrameworkId or ""))
    except Exception:
        pass
    try:
        details.append("helpText={}".format(ctrl.HelpText or ""))
    except Exception:
        pass
    details.append("runtimeId={}".format(runtime_id(ctrl)))
    details.append("bounds={}".format(bounds_text(ctrl)))

    existing_details = result.get("element_details", "")
    result["element_details"] = "; ".join(part for part in [existing_details] + details if part)
    result["element_value"] = read_value(ctrl)
    return result


def main():
    if IMPORT_ERROR:
        emit({"event": "element_captured", "event_type": "focused_element", "error": "import_failed: {}".format(IMPORT_ERROR)})
        return

    try:
        text = sys.stdin.read()
        cmd = json.loads(text) if text.strip() else {}
    except Exception as exc:
        emit({"event": "element_captured", "event_type": "focused_element", "error": "invalid_command: {}".format(exc)})
        return

    emit(capture(cmd))


if __name__ == "__main__":
    main()
