#!/usr/bin/env python3
"""
AI Usage Tracker - UI Automation Bridge v2.
WPF sends stdin commands; this script emits newline-delimited JSON on stdout.
"""

import json
import psutil
import re
import sys
import threading
import time
import traceback
from contextlib import contextmanager
from typing import Optional

import uiautomation as auto

try:
    import win32gui
    import win32process
    import win32api
    import win32con
except Exception:
    win32gui = None
    win32process = None
    win32api = None
    win32con = None

_HOST_STDOUT = sys.stdout
sys.stdout = sys.stderr


def emit(data: dict):
    try:
        _HOST_STDOUT.write(json.dumps(data, ensure_ascii=False) + "\n")
        _HOST_STDOUT.flush()
    except Exception:
        pass


def emit_error(msg: str, exc: Exception = None):
    payload = {"event": "error", "message": msg}
    if exc:
        payload["detail"] = traceback.format_exc()
    emit(payload)


@contextmanager
def uia_thread_context():
    initializer = getattr(auto, "UIAutomationInitializerInThread", None)
    if initializer is None:
        yield
        return

    init = initializer()
    try:
        enter = getattr(init, "__enter__", None)
        if enter:
            enter()
        yield
    finally:
        exit_method = getattr(init, "__exit__", None)
        if exit_method:
            exit_method(None, None, None)


BROWSER_PROCESSES = {
    "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe",
    "opera.exe", "vivaldi.exe", "iexplore.exe"
}
OFFICE_PROCESSES = {
    "winword.exe", "excel.exe", "powerpnt.exe",
    "outlook.exe", "onenote.exe", "msaccess.exe"
}
TEAMS_PROCESSES = {"teams.exe", "ms-teams.exe", "msteams.exe"}
IDE_PROCESSES = {
    "code.exe", "code - insiders.exe", "cursor.exe", "windsurf.exe",
    "devenv.exe", "idea64.exe", "pycharm64.exe", "webstorm64.exe",
    "rider64.exe", "clion64.exe", "goland64.exe", "phpstorm64.exe",
    "rubymine64.exe", "eclipse.exe", "javaw.exe",
    "windowsterminal.exe", "wt.exe", "alacritty.exe", "wezterm.exe", "nvim.exe"
}


def extract_browser_url(window_control) -> str:
    if not window_control:
        return ""
    try:
        proc_name = psutil.Process(window_control.ProcessId).name().lower()
        if proc_name not in BROWSER_PROCESSES:
            return ""
    except Exception:
        return ""

    address_ids = {"addresseditbox", "urlbar-input", "omnibox", "addressbox", "urlbar"}
    address_names = {"address and search bar", "address bar", "url", "location bar", "search or type url"}

    def walk(ctrl, depth=0) -> Optional[str]:
        if depth > 7:
            return None
        if ctrl.ControlTypeName == "Edit":
            aid = (ctrl.AutomationId or "").lower()
            name = (ctrl.Name or "").lower()
            if any(k in aid for k in address_ids) or any(k in name for k in address_names):
                try:
                    vp = ctrl.GetValuePattern()
                    if vp:
                        val = vp.Value or ""
                        if val.startswith("http") or "." in val:
                            return val
                except Exception:
                    pass
        try:
            for child in ctrl.GetChildren():
                result = walk(child, depth + 1)
                if result:
                    return result
        except Exception:
            pass
        return None

    return walk(window_control) or ""


def find_ai_element(window_control, keywords, automation_ids, max_depth=10) -> dict:
    result = {"element_name": "", "control_type": "", "automation_id": "", "element_value": "", "element_details": ""}
    if not window_control:
        return result

    def read_value(ctrl):
        try:
            vp = ctrl.GetValuePattern()
            if vp:
                return (vp.Value or "")[:1000]
        except Exception:
            pass
        try:
            tp = ctrl.GetTextPattern()
            if tp:
                return tp.DocumentRange.GetText(500)
        except Exception:
            pass
        return ""

    def walk(ctrl, depth=0):
        if depth > max_depth:
            return False
        name = (ctrl.Name or "").lower()
        aid = (ctrl.AutomationId or "").lower()
        if any(kw in name for kw in keywords) or any(kw in aid for kw in automation_ids):
            result["element_name"] = ctrl.Name or ""
            result["control_type"] = ctrl.ControlTypeName or ""
            result["automation_id"] = ctrl.AutomationId or ""
            result["element_value"] = read_value(ctrl)
            try:
                result["element_details"] = "className={}; frameworkId={}".format(ctrl.ClassName or "", ctrl.FrameworkId or "")
            except Exception:
                pass
            return True
        try:
            for child in ctrl.GetChildren():
                if walk(child, depth + 1):
                    return True
        except Exception:
            pass
        return False

    try:
        walk(window_control)
    except Exception:
        pass
    return result


def collect_important_elements(window_control, keywords, automation_ids, max_depth=8, max_items=12) -> str:
    if not window_control:
        return ""
    items = []
    seen = set()

    def add(ctrl, reason):
        try:
            name = ctrl.Name or ""
        except Exception:
            name = ""
        try:
            aid = ctrl.AutomationId or ""
        except Exception:
            aid = ""
        try:
            control_type = ctrl.ControlTypeName or ""
        except Exception:
            control_type = ""

        key = (name, aid, control_type)
        if key in seen:
            return
        seen.add(key)

        value = ""
        if control_type in {"Edit", "Document", "Text"} or aid:
            value = read_control_value(ctrl, 160)
        text = "reason={}; name={}; type={}; automationId={}; value={}".format(
            reason,
            name[:120],
            control_type[:60],
            aid[:100],
            (value or "")[:160]
        )
        items.append(text)

    def is_candidate(ctrl):
        try:
            name = (ctrl.Name or "").lower()
        except Exception:
            name = ""
        try:
            aid = (ctrl.AutomationId or "").lower()
        except Exception:
            aid = ""
        try:
            control_type = ctrl.ControlTypeName or ""
        except Exception:
            control_type = ""

        if any(kw in name for kw in keywords) or any(kw in aid for kw in automation_ids):
            return "keyword"
        if control_type in {"Edit", "Document"} and any(k in name + " " + aid for k in {"chat", "prompt", "ask", "compose", "message", "copilot", "ai"}):
            return "input"
        return ""

    def walk(ctrl, depth=0):
        if depth > max_depth or len(items) >= max_items:
            return
        reason = is_candidate(ctrl)
        if reason:
            add(ctrl, reason)
        try:
            for child in ctrl.GetChildren():
                walk(child, depth + 1)
                if len(items) >= max_items:
                    return
        except Exception:
            pass

    try:
        walk(window_control)
    except Exception:
        pass
    return "\n".join(items)


OFFICE_KEYWORDS = {
    "ask copilot", "draft with copilot", "rewrite", "summarize", "explain",
    "suggest a formula", "analyze", "insights", "create presentation",
    "designer", "coach", "suggested replies", "copilot", "ai"
}
OFFICE_IDS = {"copilotpane", "copilottaskpane", "aicopilotpane", "copilotresult", "taskpaneframe"}
TEAMS_KEYWORDS = {"copilot", "ask me anything", "meeting recap", "intelligent recap", "channel summary", "rewrite", "adjust", "ai notes", "summary"}
TEAMS_IDS = {"copilot", "ai-compose", "ai-rewrite", "copilotpane", "copilot-channel", "recap"}
IDE_KEYWORDS = {
    "github copilot", "copilot chat", "ask copilot", "@workspace", "cursor",
    "cascade", "windsurf", "ai assistant", "jetbrains ai", "tabnine",
    "amazon q", "codewhisperer", "intellicode", "ask ai", "ai chat",
    "copilot cli", "ghcs", "gh copilot", "aichat"
}
IDE_IDS = {"workbench.panel.chatsidebar", "copilot", "aiassistanttoolwindow", "aichat", "copilotchatinput", "intellicodesuggestion", "copilotchat"}

PROMPT_TERMS = {
    "chat", "prompt", "ask", "message", "compose", "copilot",
    "ask ai", "ai assistant", "ai chat", "assistant", "composer",
    "cascade", "m365-chat", "chat-editor", "copilotchatinput", "@workspace"
}
SUBMIT_TERMS = {
    "send", "submit", "ask", "prompt", "run", "generate", "arrow",
    "copilot", "send message"
}
PROMPT_HOST_PROCESSES = BROWSER_PROCESSES | OFFICE_PROCESSES | TEAMS_PROCESSES | IDE_PROCESSES | {
    "copilot.exe", "microsoftcopilot.exe", "m365copilot.exe", "lmstudio.exe", "jan.exe", "gpt4all.exe", "codex.exe"
}
VK_OEM_PERIOD = getattr(win32con, "VK_OEM_PERIOD", 0xBE) if win32con else 0xBE
VK_OEM_COMMA = getattr(win32con, "VK_OEM_COMMA", 0xBC) if win32con else 0xBC
VK_OEM_MINUS = getattr(win32con, "VK_OEM_MINUS", 0xBD) if win32con else 0xBD
VK_OEM_PLUS = getattr(win32con, "VK_OEM_PLUS", 0xBB) if win32con else 0xBB


def get_foreground_window_info() -> dict:
    result = {"hwnd": 0, "process_name": "", "window_title": ""}
    if not win32gui or not win32process:
        return result

    try:
        hwnd = win32gui.GetForegroundWindow()
        result["hwnd"] = hwnd
        result["window_title"] = win32gui.GetWindowText(hwnd) or ""
        _, pid = win32process.GetWindowThreadProcessId(hwnd)
        result["process_name"] = psutil.Process(pid).name()
    except Exception:
        pass
    return result


def get_window_control_from_handle(hwnd):
    if not hwnd:
        return None
    try:
        return auto.ControlFromHandle(hwnd)
    except Exception:
        return None


def get_focused_control_safe():
    try:
        return auto.GetFocusedControl()
    except Exception:
        return None


def read_control_value(ctrl, max_chars=1000) -> str:
    if not ctrl:
        return ""
    try:
        vp = ctrl.GetValuePattern()
        if vp:
            return (vp.Value or "")[:max_chars]
    except Exception:
        pass
    try:
        tp = ctrl.GetTextPattern()
        if tp:
            return tp.DocumentRange.GetText(max_chars)
    except Exception:
        pass
    return ""


def control_to_dict(ctrl) -> dict:
    result = {"element_name": "", "control_type": "", "automation_id": "", "element_value": "", "element_details": ""}
    if not ctrl:
        return result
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
    try:
        result["element_details"] = "className={}; frameworkId={}".format(ctrl.ClassName or "", ctrl.FrameworkId or "")
    except Exception:
        pass
    result["element_value"] = read_control_value(ctrl)
    return result


def control_from_cursor_safe():
    try:
        from_cursor = getattr(auto, "ControlFromCursor", None)
        if from_cursor:
            return from_cursor()
    except Exception:
        pass
    try:
        if win32api:
            x, y = win32api.GetCursorPos()
            from_point = getattr(auto, "ControlFromPoint", None)
            if from_point:
                return from_point(x, y)
    except Exception:
        pass
    return None


def control_text(ctrl) -> str:
    if not ctrl:
        return ""
    parts = []
    try:
        parts.append(ctrl.Name or "")
    except Exception:
        pass
    try:
        parts.append(ctrl.AutomationId or "")
    except Exception:
        pass
    try:
        parts.append(ctrl.ControlTypeName or "")
    except Exception:
        pass
    return " ".join(parts).lower()


def is_prompt_host_active() -> bool:
    info = get_foreground_window_info()
    proc = (info.get("process_name", "") or "").lower()
    title = (info.get("window_title", "") or "").lower()
    return proc in PROMPT_HOST_PROCESSES or any(term in title for term in PROMPT_TERMS)


def has_text_pattern(ctrl) -> bool:
    if not ctrl:
        return False
    try:
        if ctrl.GetValuePattern():
            return True
    except Exception:
        pass
    try:
        if ctrl.GetTextPattern():
            return True
    except Exception:
        pass
    return False


def is_prompt_like_control(ctrl) -> bool:
    if not ctrl:
        return False
    text = control_text(ctrl)
    try:
        control_type = ctrl.ControlTypeName or ""
    except Exception:
        control_type = ""
    if any(term in text for term in PROMPT_TERMS):
        return True
    if is_prompt_host_active() and (control_type in {"Edit", "Document", "Text", "Pane", "Custom"} or has_text_pattern(ctrl)):
        return True
    return False


def is_submit_like_control(ctrl) -> bool:
    if not ctrl:
        return False
    text = control_text(ctrl)
    try:
        control_type = ctrl.ControlTypeName or ""
    except Exception:
        control_type = ""
    if control_type not in {"Button", "Hyperlink", "Text", "Pane", "Custom"}:
        return False
    if any(term in text for term in SUBMIT_TERMS):
        return True
    return is_prompt_host_active() and control_type in {"Button", "Hyperlink"} and not text.strip()


def emit_prompt_submitted(reason: str, ctrl=None, key_count: int = 0):
    info = get_foreground_window_info()
    control = control_to_dict(ctrl) if ctrl else control_to_dict(get_focused_control_safe())
    emit({
        "event": "prompt_submitted",
        "reason": reason,
        "key_count": key_count,
        "process_name": info.get("process_name", "") or "",
        "window_title": info.get("window_title", "") or "",
        "element_name": control.get("element_name", ""),
        "control_type": control.get("control_type", ""),
        "automation_id": control.get("automation_id", ""),
        "timestamp": time.time()
    })


def emit_key_counted(key_count: int):
    if key_count <= 0:
        return
    info = get_foreground_window_info()
    emit({
        "event": "key_counted",
        "key_count": key_count,
        "process_name": info.get("process_name", "") or "",
        "window_title": info.get("window_title", "") or "",
        "timestamp": time.time()
    })


_prompt_hook_stop = threading.Event()
_prompt_hook_thread = None
_prompt_lock = threading.Lock()
_prompt_state = {
    "typed_count": 0,
    "last_typed_at": 0.0,
    "last_emit_at": 0.0,
    "last_enter_down": False,
    "last_mouse_down": False,
    "down_keys": set(),
    "last_prompt_context_at": 0.0,
    "pending_key_count": 0,
    "last_key_emit_at": 0.0
}


def is_key_down(vk_code: int) -> bool:
    try:
        return bool(win32api.GetAsyncKeyState(vk_code) & 0x8000)
    except Exception:
        return False


def is_printable_or_edit_key(vk_code: int) -> bool:
    if 0x30 <= vk_code <= 0x5A:
        return True
    return vk_code in {
        win32con.VK_SPACE,
        win32con.VK_BACK,
        win32con.VK_DELETE,
        VK_OEM_PERIOD,
        VK_OEM_COMMA,
        VK_OEM_MINUS,
        VK_OEM_PLUS
    }


def mark_prompt_typing():
    focused = get_focused_control_safe()
    if not is_prompt_like_control(focused) and not is_prompt_host_active():
        return
    flush_count = 0
    with _prompt_lock:
        _prompt_state["typed_count"] += 1
        _prompt_state["pending_key_count"] += 1
        _prompt_state["last_typed_at"] = time.time()
        _prompt_state["last_prompt_context_at"] = _prompt_state["last_typed_at"]
        if _prompt_state["pending_key_count"] >= 5 or _prompt_state["last_typed_at"] - _prompt_state["last_key_emit_at"] >= 1:
            flush_count = _prompt_state["pending_key_count"]
            _prompt_state["pending_key_count"] = 0
            _prompt_state["last_key_emit_at"] = _prompt_state["last_typed_at"]
    emit_key_counted(flush_count)


def flush_pending_key_count():
    flush_count = 0
    with _prompt_lock:
        flush_count = _prompt_state["pending_key_count"]
        _prompt_state["pending_key_count"] = 0
        _prompt_state["last_key_emit_at"] = time.time()
    emit_key_counted(flush_count)


def maybe_emit_prompt(reason: str, ctrl=None):
    now = time.time()
    host_active = is_prompt_host_active()
    with _prompt_lock:
        if _prompt_state["typed_count"] <= 0 and reason not in {"submit_click", "enter"}:
            return
        if _prompt_state["typed_count"] > 0 and now - _prompt_state["last_typed_at"] > 600:
            _prompt_state["typed_count"] = 0
            return
        if reason in {"submit_click", "enter"} and _prompt_state["typed_count"] <= 0 and not host_active and now - _prompt_state["last_prompt_context_at"] > 60:
            return
        if now - _prompt_state["last_emit_at"] < 1.5:
            return
        _prompt_state["typed_count"] = 0
        _prompt_state["last_emit_at"] = now
    flush_pending_key_count()
    emit_prompt_submitted(reason, ctrl, 0)


def prompt_hook_loop():
    if not win32api or not win32con:
        emit({"event": "info", "message": "pywin32 key/mouse monitoring unavailable"})
        return

    with uia_thread_context():
        watched_keys = list(range(0x30, 0x5B)) + [
            win32con.VK_SPACE,
            win32con.VK_BACK,
            win32con.VK_DELETE,
            VK_OEM_PERIOD,
            VK_OEM_COMMA,
            VK_OEM_MINUS,
            VK_OEM_PLUS
        ]

        while not _prompt_hook_stop.is_set():
            try:
                for vk in watched_keys:
                    down = is_key_down(vk)
                    with _prompt_lock:
                        was_down = vk in _prompt_state["down_keys"]
                        if down:
                            _prompt_state["down_keys"].add(vk)
                        else:
                            _prompt_state["down_keys"].discard(vk)
                    if down and not was_down and is_printable_or_edit_key(vk):
                        mark_prompt_typing()

                enter_down = is_key_down(win32con.VK_RETURN)
                with _prompt_lock:
                    was_enter_down = _prompt_state["last_enter_down"]
                    _prompt_state["last_enter_down"] = enter_down
                if enter_down and not was_enter_down and (is_prompt_like_control(get_focused_control_safe()) or is_prompt_host_active()):
                    maybe_emit_prompt("enter")

                mouse_down = is_key_down(win32con.VK_LBUTTON)
                with _prompt_lock:
                    was_mouse_down = _prompt_state["last_mouse_down"]
                    _prompt_state["last_mouse_down"] = mouse_down
                if mouse_down and not was_mouse_down:
                    clicked = control_from_cursor_safe()
                    if is_submit_like_control(clicked):
                        with _prompt_lock:
                            _prompt_state["last_prompt_context_at"] = time.time()
                        maybe_emit_prompt("submit_click", clicked)
            except Exception as exc:
                emit_error("prompt hook loop error", exc)
            time.sleep(0.03)


def start_prompt_hooks():
    global _prompt_hook_thread
    if _prompt_hook_thread and _prompt_hook_thread.is_alive():
        return
    _prompt_hook_stop.clear()
    _prompt_hook_thread = threading.Thread(target=prompt_hook_loop, daemon=True)
    _prompt_hook_thread.start()


def stop_prompt_hooks():
    _prompt_hook_stop.set()


def get_focused_element_only_data(cmd: dict, event_type: str = "focused_element") -> dict:
    result = {
        "event": "element_captured",
        "event_type": cmd.get("event_type", event_type) or event_type,
        "process_name": cmd.get("process_name", "") or "",
        "window_title": cmd.get("window_title", "") or "",
        "element_name": "",
        "element_value": "",
        "element_details": "",
        "control_type": "",
        "automation_id": "",
        "url": cmd.get("url", "") or "",
        "error": ""
    }
    try:
        win32_info = get_foreground_window_info()
        requested_process = (result["process_name"] or "").lower()
        actual_process = (win32_info.get("process_name", "") or "").lower()
        if requested_process and actual_process and requested_process != actual_process:
            result["process_name"] = win32_info.get("process_name", "") or ""
            result["window_title"] = win32_info.get("window_title", "") or ""
            result["error"] = "foreground_mismatch requested_process={} actual_process={}".format(requested_process, actual_process)
            return result

        fg_window = get_window_control_from_handle(win32_info["hwnd"])
        if not fg_window:
            fg_window = auto.GetForegroundControl()
        proc_lower = (result["process_name"] or win32_info.get("process_name", "") or "").lower()
        focused = get_focused_control_safe()
        if focused:
            try:
                focused_process = psutil.Process(focused.ProcessId).name().lower()
                if actual_process and focused_process and focused_process != actual_process:
                    result["error"] = "focused_process_mismatch foreground_process={} focused_process={}".format(actual_process, focused_process)
                    return result
            except Exception:
                pass
            result.update(control_to_dict(focused))

        keywords = IDE_KEYWORDS | OFFICE_KEYWORDS | TEAMS_KEYWORDS
        automation_ids = IDE_IDS | OFFICE_IDS | TEAMS_IDS
        if proc_lower in OFFICE_PROCESSES:
            keywords = OFFICE_KEYWORDS
            automation_ids = OFFICE_IDS
        elif proc_lower in TEAMS_PROCESSES:
            keywords = TEAMS_KEYWORDS
            automation_ids = TEAMS_IDS
        elif proc_lower in IDE_PROCESSES:
            keywords = IDE_KEYWORDS
            automation_ids = IDE_IDS

        focused_details = result.get("element_details", "")
        details = collect_important_elements(fg_window, keywords, automation_ids)
        result["element_details"] = "\n".join(part for part in [focused_details, details] if part)

        if fg_window and not result["element_name"] and not result["automation_id"]:
            ai_element = find_ai_element(fg_window, keywords, automation_ids, 8)
            if ai_element.get("element_name") or ai_element.get("automation_id"):
                result.update(ai_element)
        if not result["element_name"] and not result["automation_id"] and not result["element_value"] and result["element_details"]:
            result["control_type"] = "window_context"
        if not result["element_name"] and not result["automation_id"] and not result["element_value"] and not result["element_details"]:
            result["control_type"] = "sparse_uia"
    except Exception as exc:
        result["error"] = str(exc)
    return result


def get_focused_element_data(event_type: str = "interval_poll") -> dict:
    result = {
        "event": "element_captured",
        "event_type": event_type,
        "process_name": "",
        "window_title": "",
        "element_name": "",
        "element_value": "",
        "element_details": "",
        "control_type": "",
        "automation_id": "",
        "url": "",
        "error": ""
    }
    try:
        win32_info = get_foreground_window_info()
        fg_window = get_window_control_from_handle(win32_info["hwnd"])
        if not fg_window:
            fg_window = auto.GetForegroundControl()
        if not fg_window:
            result["error"] = "no_foreground_window"
            return result
        result["window_title"] = win32_info["window_title"] or (fg_window.Name or "")
        try:
            result["process_name"] = win32_info["process_name"] or psutil.Process(fg_window.ProcessId).name()
        except Exception:
            pass
        proc_lower = result["process_name"].lower()
        if proc_lower in BROWSER_PROCESSES:
            result["url"] = extract_browser_url(fg_window)
            focused = get_focused_control_safe()
            if focused:
                result.update(control_to_dict(focused))
        elif proc_lower in OFFICE_PROCESSES:
            result.update(find_ai_element(fg_window, OFFICE_KEYWORDS, OFFICE_IDS, 8))
            if not result["element_name"] and not result["automation_id"]:
                focused = get_focused_control_safe()
                result.update(control_to_dict(focused))
        elif proc_lower in TEAMS_PROCESSES:
            result.update(find_ai_element(fg_window, TEAMS_KEYWORDS, TEAMS_IDS, 10))
            if not result["element_name"] and not result["automation_id"]:
                focused = get_focused_control_safe()
                result.update(control_to_dict(focused))
        elif proc_lower in IDE_PROCESSES:
            result.update(find_ai_element(fg_window, IDE_KEYWORDS, IDE_IDS, 10))
            if not result["element_name"] and not result["automation_id"]:
                focused = get_focused_control_safe()
                result.update(control_to_dict(focused))
        else:
            focused = get_focused_control_safe()
            if focused:
                result.update(control_to_dict(focused))

        if not result["element_name"] and not result["automation_id"] and not result["element_value"]:
            result["control_type"] = "sparse_uia"
    except Exception as exc:
        result["error"] = str(exc)
    return result


_stop_event = threading.Event()


def focus_event_handler(args):
    if _stop_event.is_set():
        return
    try:
        emit(get_focused_element_data(event_type="focus_changed"))
    except Exception as exc:
        emit_error("focus_event_handler error", exc)


def run_focus_event_mode():
    emit({"event": "mode_started", "mode": "focus_events"})
    with uia_thread_context():
        if not hasattr(auto, "RegisterFocusChangedEvent"):
            emit({
                "event": "info",
                "message": "uiautomation RegisterFocusChangedEvent unavailable; using polling fallback"
            })
            last_key = None
            while not _stop_event.is_set():
                try:
                    data = get_focused_element_data(event_type="focus_changed_poll_fallback")
                    key = (
                        data.get("process_name", ""),
                        data.get("window_title", ""),
                        data.get("element_name", ""),
                        data.get("automation_id", "")
                    )
                    if key != last_key:
                        last_key = key
                        emit(data)
                except Exception as exc:
                    emit_error("focus fallback loop crashed", exc)
                time.sleep(0.5)
            emit({"event": "mode_stopped", "mode": "focus_events"})
            return

        try:
            auto.RegisterFocusChangedEvent(focus_event_handler)
            while not _stop_event.is_set():
                auto.PumpEvents(timeout=0.1)
        except Exception as exc:
            emit_error("focus event loop crashed", exc)
        finally:
            emit({"event": "mode_stopped", "mode": "focus_events"})


def command_loop():
    focus_thread = None
    current_mode = None
    start_prompt_hooks()
    emit({"event": "ready", "version": "2.0.0"})
    for raw_line in sys.stdin:
        raw_line = raw_line.strip()
        if not raw_line:
            continue
        try:
            cmd = json.loads(raw_line)
        except json.JSONDecodeError:
            emit_error("bad JSON command")
            continue
        command = cmd.get("command", "")
        if command == "ping":
            emit({"event": "pong"})
        elif command == "stop":
            _stop_event.set()
            stop_prompt_hooks()
            emit({"event": "stopped"})
            break
        elif command == "poll":
            emit(get_focused_element_data(event_type="interval_poll"))
        elif command == "capture_focused_element":
            emit(get_focused_element_only_data(cmd))
        elif command == "start_interval":
            if current_mode == "focus_events":
                _stop_event.set()
                if focus_thread:
                    focus_thread.join(timeout=2)
                _stop_event.clear()
            current_mode = "interval"
            emit({"event": "mode_started", "mode": "interval"})
        elif command == "start_focus_events":
            if current_mode == "focus_events":
                emit({"event": "info", "message": "already in focus_events mode"})
                continue
            _stop_event.clear()
            current_mode = "focus_events"
            focus_thread = threading.Thread(target=run_focus_event_mode, daemon=True)
            focus_thread.start()
        else:
            emit_error("unknown command: " + command)
    _stop_event.set()


if __name__ == "__main__":
    try:
        command_loop()
    except KeyboardInterrupt:
        emit({"event": "stopped", "reason": "keyboard_interrupt"})
    except Exception as exc:
        emit_error("fatal error", exc)
        sys.exit(1)
