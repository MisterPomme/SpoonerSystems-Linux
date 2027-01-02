# Spooner Systems - reaching a game that is a native Wayland window.
#
# xdotool only sees and reaches X11 (XWayland) windows. Under a Wine build with
# the Wayland driver, Star Citizen is not one of them. Two pieces do without X:
#   Front    KWin says which window is active, X11 or Wayland: a small KWin
#            script calls this process over D-Bus each time it changes
#   Keyboard a virtual keyboard made with /dev/uinput (python-evdev): KWin takes
#            it for a real one, so the keys go to the window in front
# Each says when it can't be used, and the host goes back to xdotool.
import os
import re
import sys

from gi.repository import Gio, GLib

NAME = "org.spoonersystems.LinuxHost"
PATH = "/Front"
PLUGIN = "spooner-systems-front"
XML = """<node><interface name="%s"><method name="Active">
<arg type="s" direction="in"/><arg type="s" direction="in"/>
</method></interface></node>""" % NAME
SCRIPT = """
function tell(w) {
    callDBus("%s", "%s", "%s", "Active",
             w ? String(w.resourceClass) : "", w ? String(w.pid) : "");
}
workspace.windowActivated.connect(tell);
tell(workspace.activeWindow);
""" % (NAME, PATH, NAME)

# The desktop's screen sharing question opens on the dash's monitor, under the dash
# (a layer-shell panel over every window): nobody sees it, and a key meant for the
# game cancels it. While it is asked, it goes to the middle of the game's screen.
ASK = PLUGIN + "-ask"
ASK_SCRIPT = """
function lift(w) {
    if (!w || String(w.resourceClass) != "org.freedesktop.impl.portal.desktop.kde") return;
    var all = workspace.stackingOrder, to = null;
    for (var i = 0; i < all.length; i++)
        if (/^(starcitizen|cryengine)/i.test(String(all[i].resourceClass))) to = all[i].output;
    if (!to) return;
    var g = w.frameGeometry, o = to.geometry;
    w.frameGeometry = {x: Math.round(o.x + (o.width - g.width) / 2),
                       y: Math.round(o.y + (o.height - g.height) / 2), width: g.width, height: g.height};
    if (ACTIVATE) workspace.activeWindow = w;
}
workspace.windowAdded.connect(lift);
workspace.stackingOrder.forEach(lift);
"""


def is_game(cls, pid):
    if cls.lower() in ("starcitizen.exe", "starcitizen", "cryengine"):
        return True
    if not pid.isdigit() or int(pid) <= 0:
        return False
    try:
        with open("/proc/%s/cmdline" % pid, "rb") as f:
            return b"starcitizen.exe" in f.read().lower()
    except OSError:
        return False


class Front:
    def __init__(self, log):
        self.log = log
        self.game = None  # True/False once KWin has said, None: not known
        self.bus = None
        try:
            self.bus = Gio.bus_get_sync(Gio.BusType.SESSION, None)
            self.bus.register_object(PATH, Gio.DBusNodeInfo.new_for_xml(XML).interfaces[0],
                                     self._call, None, None)
            Gio.bus_own_name_on_connection(self.bus, NAME, Gio.BusNameOwnerFlags.NONE, None, None)
            # also after a KWin restart, which forgets the script
            Gio.bus_watch_name_on_connection(self.bus, "org.kde.KWin", Gio.BusNameWatcherFlags.NONE,
                                             lambda *_: self._load(), self._gone)
        except GLib.Error as e:
            log("no window check through KWin: " + e.message)

    def _gone(self, *_):
        self.game = None

    def _kwin(self, path, iface, method, args=None):
        return self.bus.call_sync("org.kde.KWin", path, iface, method, args, None,
                                  Gio.DBusCallFlags.NO_AUTO_START, 2000, None)

    def _script(self, name, text):
        f = os.path.join(GLib.get_user_runtime_dir(), name + ".js")
        with open(f, "w") as out:
            out.write(text)
        s = "org.kde.kwin.Scripting"

        def load(nm):
            return self._kwin("/Scripting", s, "loadScript", GLib.Variant("(ss)", (f, nm))).unpack()[0]

        def unload(nm):
            self._kwin("/Scripting", s, "unloadScript", GLib.Variant("(s)", (nm,)))

        # KWin numbers a script by how many are loaded, so after an unload the number can
        # be one still in use: "run" would then reach the other script and this one would
        # never start. Fillers, loaded and not run, push the number past those in use
        unload(name)
        used = set(re.findall(r'node name="Script(\d+)"', self._kwin(
            "/Scripting", "org.freedesktop.DBus.Introspectable", "Introspect").unpack()[0]))
        fillers = []
        try:
            n = load(name)
            while str(n) in used and len(fillers) < 20:
                unload(name)
                fillers.append("%s-fill%d" % (name, len(fillers)))
                load(fillers[-1])
                n = load(name)
            self._kwin("/Scripting/Script%d" % n, "org.kde.kwin.Script", "run")
        finally:
            for nm in fillers:
                unload(nm)

    def asking(self, on, activate=True):
        # the screen sharing question is up (on) or answered (off)
        if self.bus is None:
            return
        try:
            if on:
                self._script(ASK, ASK_SCRIPT.replace("ACTIVATE", "true" if activate else "false"))
            else:
                self._kwin("/Scripting", "org.kde.kwin.Scripting", "unloadScript", GLib.Variant("(s)", (ASK,)))
        except (GLib.Error, OSError) as e:
            self.log("the screen sharing question may be under the dash: %s" % e)

    def _load(self):
        try:
            self._script(PLUGIN, SCRIPT)
        except (GLib.Error, OSError) as e:
            self.game = None
            self.log("no window check through KWin: %s" % e)

    def _call(self, _c, _s, _p, _i, _m, args, inv):
        cls, pid = args.unpack()
        inv.return_value(None)
        now = is_game(cls, pid)
        if now != self.game:
            self.log("Star Citizen is %s" % ("in front" if now else "not in front"))
        self.game = now

    def close(self):
        if self.bus is None:
            return
        try:
            self._kwin("/Scripting", "org.kde.kwin.Scripting", "unloadScript", GLib.Variant("(s)", (PLUGIN,)))
        except GLib.Error:
            pass


class Keyboard:
    # made once at start and kept: KWin needs a moment to take in a new keyboard
    def __init__(self, codes, log):
        self.dev = None
        try:
            from evdev import UInput, ecodes
            self.e = ecodes
            self.dev = UInput({ecodes.EV_KEY: sorted(codes)}, name="Spooner Systems keys")
            log("keys go through a virtual keyboard (uinput)")
        except Exception as e:  # no python-evdev, or no right to /dev/uinput
            log("no virtual keyboard (%s): keys go through xdotool" % e)

    def key(self, code, down):
        self.dev.write(self.e.EV_KEY, code, 1 if down else 0)
        self.dev.syn()
