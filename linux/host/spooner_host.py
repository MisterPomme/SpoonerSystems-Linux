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
#   SendInput scan codes        -> a uinput keyboard (gamelink.py), else xdotool; by position
#   GetForegroundWindow + exe   -> KWin (gamelink.py), else xdotool active window + /proc
#   ClipCursor (cockpit lock)   -> not ported yet (see README-LINUX.md)
#   layered-window game overlay -> not ported yet
#   Windows.Media.Ocr scanner   -> tesseract (linux/host/mining.py)
#   tray icon                   -> AppIndicator when present
import glob
import json
import os
import shutil
import signal
import socket
import subprocess
import sys
import time

# On a Wayland desktop with gtk-layer-shell, the dash is a layer-shell panel
# (like an on-screen keyboard): KWin never gives it the focus and a touch stays
# a touch, so the game keeps its keyboard and its captured mouse. xdotool (keys,
# game check, mining) still reaches the game through XWayland. SPOONER_X11=1,
# or no layer-shell: an X11 window as before.
def _want_layer():
    if os.environ.get("SPOONER_X11") or not os.environ.get("WAYLAND_DISPLAY"):
        return False
    try:
        import gi as _gi
        return bool(_gi.Repository.get_default().enumerate_versions("GtkLayerShell"))
    except Exception:
        return False


LAYER = _want_layer()
if LAYER:
    os.environ["GDK_BACKEND"] = "wayland"
else:
    os.environ.setdefault("GDK_BACKEND", "x11")  # xdotool (keys, game check) speaks X


# WebKit's GPU process otherwise tries a GBM/DMABUF buffer even under X11 and
# draws nothing (black window): keep it off the dmabuf path. The layer-shell
# panel does draw with it: "dmabuf" in data/window.json turns it on there, true or
# the render node to use (a /dev/dri/by-path link: renderD numbers can change). It takes far less CPU (no frame
# is copied back from the GPU) but more GPU, so it is not the default.
def _dmabuf():
    try:
        with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "data", "window.json")) as f:
            return json.load(f).get("dmabuf", False)
    except Exception:
        return False


_dma = _dmabuf() if LAYER else False
if _dma:
    if isinstance(_dma, str):
        os.environ.setdefault("WEBKIT_WEB_RENDER_DEVICE_FILE", os.path.realpath(_dma))
else:
    os.environ.setdefault("WEBKIT_DISABLE_DMABUF_RENDERER", "1")

import gi

gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
from gi.repository import GLib, Gdk, Gio, Gtk  # noqa: E402
gi.require_version("GdkX11", "3.0")
from gi.repository import GdkX11  # noqa: E402,F401  (GdkWindow.get_xid, for take_keys)

if LAYER:
    gi.require_version("GtkLayerShell", "0.1")
    from gi.repository import GtkLayerShell  # noqa: E402

gi.require_version("WebKit2", "4.1")
from gi.repository import WebKit2  # noqa: E402

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gamelink  # noqa: E402  (keys and the in-front check without X11)
import mining  # noqa: E402  (the mining OCR scanner, same folder)
import screenshare  # noqa: E402  (the game's picture, for a native Wayland game)
if LAYER:
    import overlay  # noqa: E402  (the game overlay, a layer-shell surface; Wayland only)

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))  # the repo, not linux/
DATA = os.path.join(ROOT, "data")

# X11 auth: the xauth file name changes whenever the X session restarts
# (e.g. /run/user/1000/xauth_SMkAAT). Pick it up automatically so the
# host never dies with "Authorization required" after a session restart.
if "XAUTHORITY" not in os.environ and os.environ.get("DISPLAY"):
    import glob as _glob
    _cands = _glob.glob("/run/user/%d/xauth_*" % os.getuid())
    if _cands:
        os.environ["XAUTHORITY"] = sorted(_cands)[0]
WINDOW_JSON = os.path.join(DATA, "window.json")
SERVER_LOG = os.path.join(DATA, "server.log")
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

# The page hides the pin/see buttons unless the window is in "window" mode;
# in fill/fullscreen there is then no way to ask for keep-above. Show the pin.
EXTRA = """
(function(){
  if (document.getElementById('spoonerPin')) return;
  var s = document.createElement('style');
  s.id = 'spoonerPin';
  s.textContent = 'body:not(.windowed) #pinBtn{display:grid!important}' +
    '#drawerHandle.pulse{animation:spoonerpulse 1s ease-in-out 3}' +
    '@keyframes spoonerpulse{50%{box-shadow:0 0 14px 3px rgba(95,216,245,.8)}}';
  document.head.appendChild(s);
  chrome.webview.addEventListener('message', function(e){
    var d; try{ d = JSON.parse(e.data); }catch(x){ return; }
    if (d.type !== 'contract') return;
    var dr = document.getElementById('drawer'), h = document.getElementById('drawerHandle');
    if (h) { h.classList.add('pulse'); setTimeout(function(){ h.classList.remove('pulse'); }, 3200); }
    if (dr && !dr.classList.contains('open') && h) h.click();
  });
})();
"""

# Less CPU (and GPU, with fps3d), the page's own files untouched. Any change on the page redraws
# the whole panel, so what moves all the time is made to move less often:
# - the heartbeat line and the live bars go at about 30 steps a second, not at the
#   screen's rate;
# - only if asked, with "fps3d" in data/window.json: animation frames (the 3D ships,
#   the pilot, the fleet) come that many times a second, at the full rate for 3 s
#   after a touch. Not while the map shows: it keeps its own rate, and takes slow
#   frames for a slow PC and halves its resolution. Without it the 3D keeps the
#   page's own rate (24 to 30), as on Windows.
SAVER = """
(function(FPS){
  if (window.__spoonerSaver) return;
  window.__spoonerSaver = true;
  var s = document.createElement('style');
  s.textContent = '.ecgg{animation-timing-function:steps(30)!important}' +
    '.meter .f,.meter .mk,.vt .ring .fg,.hpring .fg,.pm .bar u s,.minivit div i,' +
    '.sp .qn-bar i:not(.run){transition-timing-function:steps(12)!important}';
  document.documentElement.appendChild(s);
  if (!(FPS > 0)) return;
  var raf = window.requestAnimationFrame.bind(window), caf = window.cancelAnimationFrame.bind(window);
  var q = new Map(), id = 1e9, last = 0, armed = 0, touched = -1e9;
  ['pointerdown', 'pointermove', 'wheel'].forEach(function(n){
    window.addEventListener(n, function(){ touched = performance.now(); }, {capture: true, passive: true});
  });
  function full(t){
    if (t - touched < 3000) return true;
    var m = document.querySelector('.mp-gl canvas');
    return !!(m && m.offsetParent);
  }
  function tick(t){
    armed = 0;
    if (t - last < 1000 / FPS - 4 && !full(t)) { armed = raf(tick); return; }
    last = t;
    var r = Array.from(q.keys());
    r.forEach(function(k){
      var f = q.get(k);
      if (!f) return;  // cancelled by a callback before it
      q.delete(k);
      try { f(t); } catch (e) { setTimeout(function(){ throw e; }); }
    });
  }
  window.requestAnimationFrame = function(f){ q.set(++id, f); if (!armed) armed = raf(tick); return id; };
  window.cancelAnimationFrame = function(i){ if (!q.delete(i)) caf(i); };
})(%s);
"""

# Star Citizen's key names (as the page and the service send them) -> X keycodes
# (evdev code + 8). The names are positions on a US keyboard, as the scan codes
# the C# host sends: by keysym, "w" on AZERTY would press the key where US has Z.
# xdotool takes a number as a keycode, but "9" (Escape) would be the digit: by name.
KEYCODE = {
    "escape": "Escape", "minus": "20", "equals": "21", "backspace": "22",
    "tab": "23", "lbracket": "34", "rbracket": "35", "enter": "36",
    "semicolon": "47", "apostrophe": "48", "grave": "49", "backslash": "51",
    "comma": "59", "period": "60", "slash": "61", "space": "65", "capslock": "66",
    "lctrl": "37", "lshift": "50", "rshift": "62", "lalt": "64",
    "rctrl": "105", "ralt": "108",
    "np_7": "79", "np_8": "80", "np_9": "81", "np_subtract": "82",
    "np_4": "83", "np_5": "84", "np_6": "85", "np_add": "86",
    "np_1": "87", "np_2": "88", "np_3": "89", "np_0": "90", "np_period": "91",
    "np_multiply": "63", "np_divide": "106", "np_enter": "104",
    "home": "110", "up": "111", "pgup": "112", "left": "113", "right": "114",
    "end": "115", "down": "116", "pgdn": "117", "insert": "118", "delete": "119",
    "f11": "95", "f12": "96",
}
for _first, _r in ((10, "1234567890"), (24, "qwertyuiop"), (38, "asdfghjkl"), (52, "zxcvbnm")):
    for _i, _c in enumerate(_r):
        KEYCODE[_c] = str(_first + _i)
for _i in range(1, 11):
    KEYCODE["f%d" % _i] = str(66 + _i)
MODIFIERS = tuple(KEYCODE[_m] for _m in ("lctrl", "rctrl", "lshift", "rshift", "lalt", "ralt"))


def evdev_code(tok):
    # an X keycode is the kernel's + 8
    return 1 if tok == "Escape" else int(tok) - 8


def xdotool(*args):
    try:
        return subprocess.run(["xdotool"] + list(args), capture_output=True, text=True, timeout=3).stdout.strip()
    except Exception:
        return ""


FRONT = None  # gamelink.Front, once the host is built


def game_in_front():
    # "LIVE" when Star Citizen is the window in front, else None. KWin knows it for
    # X11 and Wayland windows alike; without it, xdotool sees the X11 ones only.
    if FRONT is not None and FRONT.game is not None:
        return "LIVE" if FRONT.game else None
    return x_game_in_front()


def x_game_in_front():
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


# openurl: the sign-in pages (Twitch, Discord), the party server and the
# Settings links, opened in the person's own browser. The same list as the C#
# UrlFrom: nothing else is opened.
_OPEN_HOSTS = ("id.twitch.tv", "discord.com", "party.citizenspooner.com", "uexcorp.space")
_OPEN_EXACT = ("https://discord.gg/SpoonerCrew", "https://www.twitch.tv/citizenspooner",
               "https://streamelements.com/citizenspooner/tip")


def url_allowed(url):
    from urllib.parse import urlsplit
    try:
        u = urlsplit(str(url))
    except ValueError:
        return None
    h = (u.hostname or "").lower()
    if u.scheme == "https" and h in _OPEN_HOSTS:
        return u.geturl()
    if u.geturl() in _OPEN_EXACT:
        return u.geturl()
    if u.scheme == "http" and h in ("127.0.0.1", "localhost"):  # a test party server
        return u.geturl()
    return None


def open_in_browser(url):
    u = url_allowed(url)
    if not u:
        print("openurl: refused %r" % (url,), file=sys.stderr)
        return
    try:
        Gio.AppInfo.launch_default_for_uri(u, None)
        from urllib.parse import urlsplit
        print("page opened in the browser: " + (urlsplit(u).hostname or ""), file=sys.stderr)
    except GLib.Error as e:
        print("could not open the browser: %s" % e.message, file=sys.stderr)


def find_game_window():
    # the game's X window id, in front or not (XWayland: the RSI Launcher's
    # Wine must not get WAYLAND_DISPLAY), else None. The game has a small
    # "Star Citizen" window besides the real one ("Star Citizen "): take the largest
    best, area = None, 0
    for cls in ("starcitizen", "CryENGINE"):
        for wid in xdotool("search", "--class", cls).split():
            geo = xdotool("getwindowgeometry", "--shell", wid)
            v = dict(l.split("=", 1) for l in geo.splitlines() if "=" in l)
            try:
                a = int(v.get("WIDTH", 0)) * int(v.get("HEIGHT", 0))
            except ValueError:
                a = 0
            if a > area:
                best, area = wid, a
        if best:
            break
    return best if area > 10000 else None


def game_monitor():
    # the Gdk monitor Star Citizen is on (the overlay goes there), else the
    # largest monitor that isn't the 2560x720 dash
    disp = Gdk.Display.get_default()
    mons = [disp.get_monitor(i) for i in range(disp.get_n_monitors())]
    wid = find_game_window()
    if wid:
        v = dict(l.split("=", 1) for l in xdotool("getwindowgeometry", "--shell", wid).splitlines() if "=" in l)
        try:
            cx = int(v["X"]) + int(v["WIDTH"]) // 2
            cy = int(v["Y"]) + int(v["HEIGHT"]) // 2
            for m in mons:
                g = m.get_geometry()
                if g.x <= cx < g.x + g.width and g.y <= cy < g.y + g.height:
                    return m
        except (KeyError, ValueError):
            pass
    best, area = None, -1
    for m in mons:
        g = m.get_geometry()
        if (g.width, g.height) != (2560, 720) and g.width * g.height > area:
            best, area = m, g.width * g.height
    return best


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
        self.keyboard = None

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
        # the 0.1.82 service refuses to bind while old TIME-WAIT sockets linger on
        # the port: relaunch a few times instead of dying at start
        for _ in range(6):
            self.svc = subprocess.Popen([py, RUN_SERVICE], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            for _ in range(50):
                time.sleep(0.2)
                if self.service_up():
                    return
            if self.svc:
                self.svc.terminate()
                self.svc = None
            time.sleep(8)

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

    def key(self, tok, down):
        if self.keyboard is not None and self.keyboard.dev is not None:
            self.keyboard.key(evdev_code(tok), down)
        else:
            xdotool("keydown" if down else "keyup", tok)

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
        toks = [KEYCODE.get(t.strip()) for t in (keys or "").lower().split("+")] if keys else []
        if why is None and (not toks or None in toks):
            why = "the key '%s' is not one the dash knows how to press" % keys
        # modifiers down first: the game's own binds say "f6+lalt" (power down), and
        # F6 before Alt can be taken for F6 alone (power up)
        toks.sort(key=lambda t: t not in MODIFIERS)
        if why is None and time.monotonic() - self.last_press < 0.12:
            why = "too quick - one press at a time"
        self.last_press = time.monotonic()
        ok = why is None
        if ok:
            for t in toks:
                self.key(t, True)
                time.sleep(0.025)
            time.sleep(max(0.03, min(hold, 600) / 1000.0))
            for t in reversed(toks):
                self.key(t, False)
        reply = {"type": "pressed", "action": action, "ok": ok, "why": why or ""}
        self.say(json.dumps(reply))
        print(("pressed " if ok else "did not press ") + action + (" - " + why if why else ""), file=sys.stderr)

    # ---- the bridge ------------------------------------------------------
    # The service logs "remembered N steps for <name>" when it learns a new
    # contract from Game.log; forward that to the page so it can open the
    # CONTRACTS drawer instead of staying quiet behind a closed drawer.
    def _tail_logs(self):
        try:
            size = os.path.getsize(SERVER_LOG)
            if size < self._log_off:
                self._log_off = 0
            if size > self._log_off:
                with open(SERVER_LOG, errors="replace") as f:
                    f.seek(self._log_off)
                    chunk = f.read()
                self._log_off = size
                for line in chunk.splitlines():
                    if "remembered" not in line or " steps for " not in line:
                        continue
                    name = line.split(" steps for ", 1)[1]
                    if " [" in name:
                        name = name.split(" [", 1)[0]
                    self.say(json.dumps({"type": "contract", "name": name}))
                    print("[contract] " + name, file=sys.stderr)
        except OSError:
            pass
        return True

    def say(self, js):
        if self.web:
            self.web.run_javascript("window.__spoonerDispatch && __spoonerDispatch(%s)" % json.dumps(js))

    # ---- the mining scanner -------------------------------------------------
    # The scanner thread hands it messages; they go to the page on the main
    # loop, in the same shapes the C# host sends (ScanFound/RockFound/
    # ListsFound/RefineryFound in src/SpoonerSystems.cs).
    def _say(self, js):
        GLib.idle_add(self.say, js)

    def _scanner_state(self):
        # as the C# TellHost: the page shows MINING > AUTO-READ when scanner is true
        # browser: the page asks for sign-in pages with openurl (as the C# host)
        caps = {"type": "host", "browser": True, "scanner": True, "rocks": True,
                "scan": bool(self.mine.Enabled)}
        if getattr(self, "overlay", None) is not None:
            # as the C# TellHost: the page shows Settings > ON-SCREEN NOTIFICATIONS
            caps["overlay"] = bool(self.cfg.get("overlay", True))
            caps["ovsize"] = self._ovsize()
        self._say(json.dumps(caps))

    def _wire_mining(self):
        log = lambda s: print("[mining] " + s, file=sys.stderr, flush=True)  # noqa: E731
        self.share = screenshare.ScreenShare(os.path.join(DATA, "scan-share.json"), log, self._share_lost,
                                             lambda on: FRONT is not None and FRONT.asking(on))
        self._xgame, self._xgame_at = None, 0.0
        m = self.mine = mining.MiningScanner(lambda: game_in_front() is not None, self._grab_game, log=log)
        m.on_scan = lambda v, rock: self._say(json.dumps(
            {"type": "scan", "rs": v, **({"rock": True} if rock else {})}))
        m.on_rock = lambda k: self._say(json.dumps(
            {"type": "rock", "mass": k["mass"], "res": k["res"], "inst": k["inst"],
             "side": k["side"], **({"extract": True} if k.get("extract") else {}),
             "name": k["name"]}))
        m.on_gone = lambda: self._say(json.dumps({"type": "rock-gone"}))
        m.on_lists = lambda l, mass: self._say(json.dumps(
            {"type": "rock-lists", "mass": mass, "scu": l["scu"], "comp": l["comp"],
             "used": l["used"], "cap": l["cap"], "cargo": l["cargo"]}))
        m.on_ref = lambda look: self._say(json.dumps(
            {"type": "refinery", "place": look["place"],
             "orders": [{"no": o["no"], "time": o["time"], "rows": o["rows"]}
                        for o in look["orders"]]}))
        m.Enabled = bool(self.cfg.get("scan", False))  # as the C#: cfg.scan
        m.start()
        if m.Enabled and os.environ.get("WAYLAND_DISPLAY"):
            if self.share.known():
                self.share.open()
            elif not find_game_window():
                self._share_lost()  # no question over the game at start: AUTO-READ asks it
        self._scanner_state()

    def _share_lost(self):
        # no picture of the game will come: AUTO-READ must not say it is on
        self.mine.Enabled = self.cfg["scan"] = False
        self._save_cfg()
        self._scanner_state()

    def _grab_game(self):
        # (picture, why not), on the scanner's thread. An X11 game is grabbed by its
        # window; a native Wayland one comes from the desktop's screen sharing
        if time.monotonic() - self._xgame_at > 10:
            self._xgame, self._xgame_at = find_game_window(), time.monotonic()
        if self._xgame:
            im = mining.grab_window(self._xgame)
            return im, "the window grab failed"
        return self.share.frame(), self.share.Why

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
        elif t == "drag" and LAYER:
            pass  # a layer-shell panel stays where it is anchored
        elif t == "drag":
            d = Gdk.Display.get_default()
            seat = d.get_default_seat()
            src, x, y, _m = seat.get_pointer()
            self.win.begin_move_drag(1, int(x), int(y), 0)
        elif t == "openurl":
            open_in_browser(msg.get("url", ""))
        elif t == "quit":
            self.quit()
        elif t == "browse":
            self.browse(msg.get("start", ""))
        elif t == "shape":
            self.shape(msg.get("v"))
        elif t == "keys":
            self.take_keys(bool(msg.get("on")))
        elif t == "scan-want":
            # the page says you're scanning (MINING tab) / at a refinery
            self.mine.Wanted = bool(msg.get("on"))
            self.mine.RefWanted = bool(msg.get("refinery"))
            self.mine.PinHue = mining.hue_of(msg.get("pin"))
        elif t == "scan-set":
            # MINING > AUTO-READ, from the main window or MINING in its own
            on = self.mine.Enabled = bool(msg.get("on"))
            self.cfg["scan"] = on
            self._save_cfg()
            if on and os.environ.get("WAYLAND_DISPLAY"):
                self.share.open()
            elif not on:
                self.share.close()
            self._scanner_state()
        elif t == "overlay" and self.overlay is not None:
            self.overlay.show_note(msg)
        elif t == "overlay-done" and self.overlay is not None:
            self.overlay.done(str(msg.get("id") or ""))
        elif t == "overlay-test" and self.overlay is not None:
            self.overlay.test()
        elif t == "overlay-set" and self.overlay is not None:
            self.overlay_set(msg)
        elif t in ("scan-ov", "scan-ov-test", "scan-label",
                    "overlay-set", "overlay-test", "panelsize", "popsee"):
            pass  # the game overlay, the scan label and pop-outs are not ported yet

    def _tell_host(self):
        if getattr(self, "mine", None) is not None:
            self._scanner_state()
        return False

    def _on_create(self, _web, action):
        req = action.get_request() if action is not None else None
        if req is not None:
            open_in_browser(req.get_uri())
        return None

    def _on_focus_in(self, *_):
        if not self.typing:
            GLib.timeout_add(250, self._give_back)
        return False

    def _give_back(self):
        if self.typing:
            return False
        gw = self.win.get_window()
        me = str(gw.get_xid()) if gw is not None and hasattr(gw, "get_xid") else ""
        game = find_game_window()
        if game and game != me and xdotool("getactivewindow") == me:
            xdotool("windowactivate", game)
        return False

    # a text box in the page has the focus (on) or lost it (off): as the C#
    # TakeKeys, take the keyboard only for typing, then give it back to the
    # window that had it (the game)
    def take_keys(self, on):
        if LAYER:
            # the panel asks for the keyboard while you type, then lets go: KWin
            # gives it back to the window that had it (the game)
            self.typing = on
            GtkLayerShell.set_keyboard_mode(self.win, GtkLayerShell.KeyboardMode.EXCLUSIVE if on else GtkLayerShell.KeyboardMode.NONE)
            print("typing: keyboard %s" % ("taken for a text box" if on else "handed back"), file=sys.stderr)
            return
        gw = self.win.get_window()
        me = str(gw.get_xid()) if gw is not None and hasattr(gw, "get_xid") else ""
        self.typing = on
        if on:
            fg = xdotool("getactivewindow")
            if fg and fg != me:
                self.typing_from = fg
            self.win.set_accept_focus(True)
            if me:
                xdotool("windowactivate", me)
            print("typing: keyboard taken from the game for a text box", file=sys.stderr)
        else:
            self.win.set_accept_focus(False)
            back = self.typing_from or find_game_window()
            self.typing_from = None
            if back and xdotool("getactivewindow") in (me, ""):
                xdotool("windowactivate", back)
            print("typing: keyboard handed back", file=sys.stderr)

    # SCREEN SHAPE > VERTICAL/HORIZONTAL: the page stands its layout up and the
    # window follows, long side 720-4000, short side 400-1080 (as the C# host)
    def _ovsize(self):
        sz = self.cfg.get("overlaySize", "m")
        return sz if sz in ("s", "m", "l") else "m"

    def _save_cfg(self):
        try:
            with open(WINDOW_JSON, "w") as f:
                json.dump(self.cfg, f)
        except OSError:
            pass

    # Settings > ON-SCREEN NOTIFICATIONS, as the C# overlay-set: on/off and the
    # size, kept in data/window.json (overlay, overlaySize) like the C# settings
    def overlay_set(self, msg):
        on, sz = msg.get("on"), msg.get("size")
        if isinstance(on, bool) or str(on) in ("True", "False", "true", "false"):
            self.cfg["overlay"] = on if isinstance(on, bool) else str(on).lower() == "true"
        if sz in ("s", "m", "l"):
            self.cfg["overlaySize"] = sz
        self._save_cfg()
        self.overlay.On = bool(self.cfg.get("overlay", True))
        self.overlay.rescale(overlay.SIZES[self._ovsize()])
        print("game overlay %s, size %s (chosen in the app)" % ("on" if self.overlay.On else "off", self._ovsize()), file=sys.stderr)
        self._scanner_state()

    def shape(self, v):
        if LAYER and v in ("v", "h"):
            pass  # anchored to the monitor's edges: the page re-lays itself out
        elif v == "v":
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
        if FRONT is not None:
            FRONT.close()
        if getattr(self, "share", None) is not None:
            self.share.close()
        self.stop_service()
        Gtk.main_quit()

    # ---- the window ------------------------------------------------------
    def build(self):
        global FRONT
        log = lambda s: print("[game] " + s, file=sys.stderr)  # noqa: E731
        FRONT = gamelink.Front(log)
        self.keyboard = gamelink.Keyboard({evdev_code(t) for t in KEYCODE.values()}, log)
        self.win = Gtk.Window(title=self.name)
        self.win.set_title(self.name)
        self.win.connect("destroy", lambda *_: self.quit())
        self.win.connect("key-press-event", self._on_key)
        self.typing_from = None
        self.typing = False
        if LAYER:
            # as the C# host (WS_EX_NOACTIVATE): no keyboard unless a text box asks
            GtkLayerShell.init_for_window(self.win)
            GtkLayerShell.set_namespace(self.win, "spooner-systems")
            GtkLayerShell.set_layer(self.win, GtkLayerShell.Layer.OVERLAY)
            for edge in (GtkLayerShell.Edge.LEFT, GtkLayerShell.Edge.RIGHT,
                         GtkLayerShell.Edge.TOP, GtkLayerShell.Edge.BOTTOM):
                GtkLayerShell.set_anchor(self.win, edge, True)
            GtkLayerShell.set_exclusive_zone(self.win, -1)
            GtkLayerShell.set_keyboard_mode(self.win, GtkLayerShell.KeyboardMode.NONE)
        else:
            # as the C# host (WS_EX_NOACTIVATE, WM_MOUSEACTIVATE): a touch on the dash
            # must not take the keyboard from the game; only a text box does (keys)
            self.win.set_accept_focus(False)
            self.win.set_focus_on_map(False)
            self.win.set_type_hint(Gdk.WindowTypeHint.DOCK)
            # KWin still hands an XWayland window the focus on a touch, so give it back
            self.win.connect("focus-in-event", self._on_focus_in)
        self.web = WebKit2.WebView()
        st = self.web.get_settings()
        st.set_enable_write_console_messages_to_stdout(True)
        ucm = self.web.get_user_content_manager()
        ucm.register_script_message_handler("spooner")
        ucm.connect("script-message-received::spooner", self.on_message)
        try:
            saver = SAVER % float(self.cfg.get("fps3d", 0))
        except (TypeError, ValueError):
            saver = SAVER % 0
        # the page reads window.chrome.webview when its module runs, so the
        # bridge goes in at commit, before any script of the page
        self.web.connect("load-changed", lambda w, e: w.run_javascript(BRIDGE + saver + EXTRA) if e in (WebKit2.LoadEvent.COMMITTED, WebKit2.LoadEvent.FINISHED) else None)
        probe = os.environ.get("SPOONER_PROBE")
        if probe:
            self.web.connect("load-changed", lambda w, e: w.run_javascript(open(probe).read()) if e == WebKit2.LoadEvent.FINISHED else None)
        # window.open (a page that did not get browser: true): no popup window in
        # the dash, the same allowed pages go to the browser, the rest nowhere
        self.web.connect("create", self._on_create)
        # as the C# TellHost after a navigation: the page learns what this host can
        # do (browser, scanner) once its scripts listen; the one sent at start is lost
        self.web.connect("load-changed", lambda w, e: e == WebKit2.LoadEvent.FINISHED and [GLib.timeout_add(ms, self._tell_host) for ms in (600, 2500)])
        self.win.add(self.web)
        self.start_service()
        self.overlay = None
        if LAYER:
            n = overlay.load_fonts(os.path.join(ROOT, "app"))
            self.overlay = overlay.GameOverlay(lambda: game_in_front() is not None, game_monitor,
                                               lambda s: print("[overlay] " + s, file=sys.stderr))
            self.overlay.On = bool(self.cfg.get("overlay", True))
            self.overlay.rescale(overlay.SIZES[self._ovsize()])
            print("game overlay %s, size %s (%d font files)" % ("on" if self.overlay.On else "off", self._ovsize(), n), file=sys.stderr)
        self._wire_mining()
        self._log_off = os.path.getsize(SERVER_LOG) if os.path.exists(SERVER_LOG) else 0
        GLib.timeout_add(2000, self._tail_logs)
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
        if LAYER:
            # anchored to all four edges: it fills the monitor it is put on
            if fill is not None:
                GtkLayerShell.set_monitor(self.win, screens[fill])
            else:
                for edge in (GtkLayerShell.Edge.LEFT, GtkLayerShell.Edge.TOP,
                             GtkLayerShell.Edge.RIGHT, GtkLayerShell.Edge.BOTTOM):
                    GtkLayerShell.set_anchor(self.win, edge, edge in (GtkLayerShell.Edge.LEFT, GtkLayerShell.Edge.TOP))
                self.win.set_default_size(*((720, 2560) if self.cfg.get("shape") == "v" else (2560, 720)))
            print("window: layer-shell panel on %s" % (screens[fill].get_model() if fill is not None else "the default monitor"), file=sys.stderr)
        elif fill is not None:
            self.win.fullscreen_on_monitor(disp.get_default_screen(), fill)
        else:
            # the Corsair Xeneon Edge's own 2560x720, 32:9 like the dash is drawn for
            self.win.set_default_size(2560, 720)
            # this WM ignores the default size for a 32:9 window: set it once mapped
            GLib.timeout_add(200, self._fit_xeneon)
        shape = self.cfg.get("shape")
        if LAYER:
            pass
        elif shape == "v":
            self.win.resize(720, 2560)
        elif shape == "h":
            self.win.resize(2560, 720)
        self.win.show_all()

    def _on_key(self, _w, e):
        if e.keyval == 65307 and e.state & 4:  # Ctrl+Q
            self.quit()
        elif e.keyval == 65480:  # F11: leave or re-enter fullscreen
            win = self.win.get_window()
            if win and win.get_state() & Gdk.WindowState.FULLSCREEN:
                self.win.unfullscreen()
                GLib.timeout_add(200, self._fit_xeneon)
            else:
                disp = Gdk.Display.get_default()
                self.win.fullscreen_on_monitor(disp.get_default_screen(), 0)
            return True
        return None

    def _fit_xeneon(self):
        self.win.resize(*( (720, 2560) if self.cfg.get("shape") == "v" else (2560, 720)))
        return False

    def run(self):
        self.build()
        # stopped from outside (systemctl, a logout): the same tidy end as Ctrl+Q
        GLib.unix_signal_add(GLib.PRIORITY_DEFAULT, signal.SIGTERM, self.quit)
        Gtk.main()


if __name__ == "__main__":
    Host().run()