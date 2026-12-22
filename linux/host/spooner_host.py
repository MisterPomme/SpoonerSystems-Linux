#!/usr/bin/env python3
# Spooner Systems - the Linux host (stands in for bin/SpoonerSystems.exe).
#
# The Windows host is a WinForms window with WebView2 drawn into it through
# DirectComposition (src/SpoonerSystems.cs). This is the same window on
# Linux: GTK3 + WebKit2, the same dashboard from app/ on 127.0.0.1:7820, the
# same bridge the page already speaks (window.chrome.webview.postMessage),
# the same guards on the keybind buttons (server/pressable.json, the game
# must be the window in front, one press at a time), and the same window
# modes from data/window.json (fill a 32:9 screen, or float).
#
# What a Linux host cannot do the Windows way, it does the Linux way:
#   SendInput scan codes        -> xdotool (XTEST), keys by name
#   GetForegroundWindow + exe   -> xdotool active window + /proc
#   ClipCursor (cockpit lock)   -> not ported yet (see README-LINUX.md)
#   layered-window game overlay -> not ported yet
#   Windows.Media.Ocr scanner   -> not ported yet (tesseract is installed)
#   tray icon                   -> AppIndicator when present
import glob
import json
import os
import shutil
import socket
import subprocess
import sys
import time

os.environ.setdefault("GDK_BACKEND", "x11")  # xdotool (keys, game check) speaks X
# WebKit's GPU process otherwise tries a GBM/DMABUF buffer even under X11 and
# draws nothing (black window): keep it off the dmabuf path.
os.environ.setdefault("WEBKIT_DISABLE_DMABUF_RENDERER", "1")

import gi

gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
from gi.repository import GLib, Gdk, Gio, Gtk  # noqa: E402

gi.require_version("WebKit2", "4.1")
from gi.repository import WebKit2  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))  # the repo, not linux/
DATA = os.path.join(ROOT, "data")
WINDOW_JSON = os.path.join(DATA, "window.json")
PRESSABLE = os.path.join(ROOT, "server", "pressable.json")
VENV_PY = os.path.join(HERE, "..", ".venv", "bin", "python")
RUN_SERVICE = os.path.join(HERE, "..", "run_service.py")

# The bridge the page already uses (app/js/main.js): window.chrome.webview.
BRIDGE = """
(function(){
  if (window.chrome && window.chrome.webview) return;
  window.chrome = window.chrome || {};
  var L = {};
  window.chrome.webview = {
    postMessage: function(m){ try{ window.webkit.messageHandlers.spooner.postMessage(String(m)); }catch(e){} },
    addEventListener: function(t,f){ (L[t]||(L[t]=[])).push(f); },
    removeEventListener: function(t,f){ if(L[t]) L[t]=L[t].filter(function(g){return g!==f;}); }
  };
  window.__spoonerDispatch = function(s){ (L['message']||[]).forEach(function(f){ try{ f({data:s}); }catch(e){} }); };
})();
"""

# Star Citizen's key names (as the page and the service send them) -> xdotool keysyms.
KEYSYM = {
    "escape": "Escape", "minus": "minus", "equals": "equal", "backspace": "BackSpace",
    "tab": "Tab", "lbracket": "bracketleft", "rbracket": "bracketright", "enter": "Return",
    "semicolon": "semicolon", "apostrophe": "apostrophe", "grave": "grave", "backslash": "backslash",
    "comma": "comma", "period": "period", "slash": "slash", "space": "space", "capslock": "Caps_Lock",
    "lctrl": "Control_L", "lshift": "Shift_L", "rshift": "Shift_R", "lalt": "Alt_L",
    "rctrl": "Control_R", "ralt": "Alt_R",
    "np_0": "KP_0", "np_1": "KP_1", "np_2": "KP_2", "np_3": "KP_3", "np_4": "KP_4",
    "np_5": "KP_5", "np_6": "KP_6", "np_7": "KP_7", "np_8": "KP_8", "np_9": "KP_9",
    "np_period": "KP_Decimal", "np_add": "KP_Add", "np_subtract": "KP_Subtract",
    "np_multiply": "KP_Multiply", "np_divide": "KP_Divide", "np_enter": "KP_Enter",
    "home": "Home", "up": "Up", "pgup": "Prior", "left": "Left", "right": "Right",
    "end": "End", "down": "Down", "pgdn": "Next", "insert": "Insert", "delete": "Delete",
}
for _r in ("qwertyuiop", "asdfghjkl", "zxcvbnm"):
    for _i, _c in enumerate(_r):
        KEYSYM[_c] = _c
for _i in range(10):
    KEYSYM[str(_i)] = str(_i)
for _i in range(1, 13):
    KEYSYM["f%d" % _i] = "F%d" % _i


def xdotool(*args):
    try:
        return subprocess.run(["xdotool"] + list(args), capture_output=True, text=True, timeout=3).stdout.strip()
    except Exception:
        return ""


def game_in_front():
    # "LIVE"/"PTU" when Star Citizen is the window in front, else None.
    cls = xdotool("getactivewindow", "getwindowclassname")
    name = xdotool("getactivewindow", "getwindowname")
    if cls == "CryENGINE" or name == "Star Citizen":
        return "LIVE"
    wid = xdotool("getactivewindow")
    if wid:
        out = subprocess.run(["xprop", "-id", wid, "_NET_WM_PID"], capture_output=True, text=True).stdout
        for tok in out.split():
            if tok.isdigit():
                try:
                    with open("/proc/%s/cmdline" % tok, "rb") as f:
                        cmd = f.read().decode("utf-8", "replace")
                    if "StarCitizen" in cmd:
                        return "LIVE"
                except OSError:
                    pass
    return None


class Host:
    def __init__(self):
        self.cfg = {}
        try:
            with open(WINDOW_JSON) as f:
                self.cfg = json.load(f)
        except Exception:
            pass
        self.port = int(self.cfg.get("port", 7820))
        self.name = self.cfg.get("name", "Spooner Systems")
        self.svc = None
        self.last_press = -10.0
        self.win = None
        self.web = None

    # ---- the service ----------------------------------------------------
    def service_up(self):
        s = socket.socket()
        s.settimeout(0.4)
        try:
            s.connect(("127.0.0.1", self.port))
            return True
        except OSError:
            return False
        finally:
            s.close()

    def start_service(self):
        if self.service_up():
            return
        py = VENV_PY if os.path.exists(VENV_PY) else sys.executable
        self.svc = subprocess.Popen([py, RUN_SERVICE], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        for _ in range(50):
            time.sleep(0.2)
            if self.service_up():
                return

    def stop_service(self):
        if self.svc:
            self.svc.terminate()
            self.svc = None

    # ---- keybind buttons -------------------------------------------------
    def may_press(self, action):
        try:
            with open(PRESSABLE) as f:
                return action in json.load(f).get("actions", [])
        except Exception:
            return True

    def press(self, msg):
        action = msg.get("action", "")
        hold = int(msg.get("hold", 60))
        binds = msg.get("binds") or {}
        keys = binds.get("LIVE") or binds.get(next(iter(binds), ""))
        why = None
        if not self.may_press(action):
            why = "not an action the dash may press"
        elif game_in_front() is None:
            why = "Star Citizen is not the window in front"
        elif not keys:
            why = "no keyboard key for it in LIVE"
        toks = [KEYSYM.get(t.strip()) for t in (keys or "").lower().split("+")] if keys else []
        if why is None and (not toks or None in toks):
            why = "the key '%s' is not one the dash knows how to press" % keys
        if why is None and time.monotonic() - self.last_press < 0.12:
            why = "too quick - one press at a time"
        self.last_press = time.monotonic()
        ok = why is None
        if ok:
            for t in toks:
                xdotool("keydown", t)
                time.sleep(0.025)
            time.sleep(max(0.03, min(hold, 600) / 1000.0))
            for t in reversed(toks):
                xdotool("keyup", t)
        reply = {"type": "pressed", "action": action, "ok": ok, "why": why or ""}
        self.say(json.dumps(reply))
        print(("pressed " if ok else "did not press ") + action + (" - " + why if why else ""), file=sys.stderr)

    # ---- the bridge ------------------------------------------------------
    def say(self, js):
        if self.web:
            self.web.run_javascript("window.__spoonerDispatch && __spoonerDispatch(%s)" % json.dumps(js))

    def on_message(self, _ucm, value):
        v = value.get_js_value() if hasattr(value, "get_js_value") else value
        js = v.to_string() if hasattr(v, "to_string") else str(v)
        try:
            msg = json.loads(js)
        except Exception:
            return
        t = msg.get("type")
        if t == "press":
            self.press(msg)
        elif t == "see":
            self.win.set_opacity(max(0.2, min(1.0, msg.get("a", 100) / 100.0)))
        elif t == "pin":
            self.win.set_keep_above(bool(msg.get("on")))
        elif t == "drag":
            d = Gdk.Display.get_default()
            seat = d.get_default_seat()
            src, x, y, _m = seat.get_pointer()
            self.win.begin_move_drag(1, int(x), int(y), 0)
        elif t == "quit":
            self.quit()
        elif t == "browse":
            self.browse(msg.get("start", ""))
        elif t == "shape":
            self.shape(msg.get("v"))
        elif t in ("overlay-set", "overlay-test", "panelsize", "popsee"):
            pass  # the game overlay and pop-outs are not ported yet

    # SCREEN SHAPE > VERTICAL/HORIZONTAL: the page stands its layout up and the
    # window follows, long side 720-4000, short side 400-1080 (as the C# host)
    def shape(self, v):
        if v == "v":
            self.win.unmaximize()
            self.win.resize(720, 2560)
        elif v == "h":
            self.win.unmaximize()
            self.win.resize(2560, 720)
        else:
            return
        self.cfg["shape"] = v
        try:
            with open(WINDOW_JSON, "w") as f:
                json.dump(self.cfg, f)
        except OSError:
            pass

    def browse(self, start):
        d = Gtk.FileChooserDialog(title="Pick your Star Citizen folder", parent=self.win,
                                  action=Gtk.FileChooserAction.SELECT_FOLDER)
        d.add_buttons("Cancel", Gtk.ResponseType.CANCEL, "Pick", Gtk.ResponseType.OK)
        if start and os.path.isdir(start):
            d.set_current_folder(start)
        chosen = None
        if d.run() == Gtk.ResponseType.OK:
            chosen = d.get_filename()
        d.destroy()
        if chosen:
            self.say(json.dumps({"type": "browsed", "path": chosen}))

    def quit(self):
        self.stop_service()
        Gtk.main_quit()

    # ---- the window ------------------------------------------------------
    def build(self):
        self.win = Gtk.Window(title=self.name)
        self.win.set_title(self.name)
        self.win.connect("destroy", lambda *_: self.quit())
        self.win.connect("key-press-event", lambda w, e: self.quit() if e.keyval == 65307 and e.state & 4 else None)
        self.web = WebKit2.WebView()
        st = self.web.get_settings()
        st.set_enable_write_console_messages_to_stdout(True)
        ucm = self.web.get_user_content_manager()
        ucm.register_script_message_handler("spooner")
        ucm.connect("script-message-received::spooner", self.on_message)
        # the page reads window.chrome.webview when its module runs, so the
        # bridge goes in at commit, before any script of the page
        self.web.connect("load-changed", lambda w, e: w.run_javascript(BRIDGE) if e in (WebKit2.LoadEvent.COMMITTED, WebKit2.LoadEvent.FINISHED) else None)
        probe = os.environ.get("SPOONER_PROBE")
        if probe:
            self.web.connect("load-changed", lambda w, e: w.run_javascript(open(probe).read()) if e == WebKit2.LoadEvent.FINISHED else None)
        self.win.add(self.web)
        self.start_service()
        self.web.load_uri("http://127.0.0.1:%d/" % self.port)
        mode = self.cfg.get("mode", "auto")
        disp = Gdk.Display.get_default()
        screens = [disp.get_monitor(i) for i in range(disp.get_n_monitors())]
        fill = None
        if mode == "auto":
            for i, m in enumerate(screens):
                g = m.get_geometry()
                if (g.width, g.height) == (2560, 720) or (g.width * 9 == g.height * 32 and m is not screens[0]):
                    fill = i
                    break
        elif mode == "fill":
            fill = 0
        if fill is not None:
            self.win.fullscreen_on_monitor(disp.get_default_screen(), fill)
        else:
            # the Corsair Xeneon Edge's own 2560x720, 32:9 like the dash is drawn for
            self.win.set_default_size(2560, 720)
            # this WM ignores the default size for a 32:9 window: set it once mapped
            GLib.timeout_add(200, self._fit_xeneon)
        shape = self.cfg.get("shape")
        if shape == "v":
            self.win.resize(720, 2560)
        elif shape == "h":
            self.win.resize(2560, 720)
        self.win.show_all()

    def _fit_xeneon(self):
        self.win.resize(*( (720, 2560) if self.cfg.get("shape") == "v" else (2560, 720)))
        return False

    def run(self):
        self.build()
        Gtk.main()


if __name__ == "__main__":
    Host().run()