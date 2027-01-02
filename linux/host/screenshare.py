# Spooner Systems - the game's picture when it is a native Wayland window.
#
# ImageMagick's import only sees X11 (XWayland) windows. For a Wayland game the
# desktop's own screen sharing is the way: xdg-desktop-portal asks once which
# screen may be shared, and PipeWire hands over its picture. The portal's token is
# kept in data/scan-share.json, so the question does not come back at each start.
#
# The picture only flows while the scanner looks (the stream stops after a few
# seconds without a look), a few times a second. Nothing is saved or sent.
import json
import os
import threading
import time

from gi.repository import Gio, GLib

BUS = "org.freedesktop.portal.Desktop"
PATH = "/org/freedesktop/portal/desktop"
CAST = "org.freedesktop.portal.ScreenCast"
RAW = {"BGRx": "BGRX", "BGRA": "BGRX", "RGBx": "RGBX", "RGBA": "RGBX"}
CAPS = ("video/x-raw,format=(string){BGRx,BGRA,RGBx,RGBA},framerate=0/1,max-framerate=5/1",
        "video/x-raw,format=(string){BGRx,BGRA,RGBx,RGBA}")
IDLE = 10  # seconds without a look before the stream stops


class ScreenShare:
    # open/close/_tick run on the GLib main loop; frame() on the scanner's thread
    def __init__(self, token_file, log, on_lost=None, on_ask=None):
        self.on_ask = on_ask or (lambda on: None)  # the question is up / answered
        self.on_lost = on_lost or (lambda: None)  # not allowed, or stopped: no picture will come
        self.token_file = token_file
        self.log = log
        self.Why = "screen sharing is off"
        self.bus = None
        self.session = None
        self.node = None
        self.asking = False
        self.run = 0        # a late answer to a closed session is dropped
        self.n = 0
        self.pipe = self.sink = None
        self.caps = 0
        self.looked = 0.0
        self.lock = threading.Lock()
        self.Gst = None
        try:
            import gi
            gi.require_version("Gst", "1.0")
            gi.require_version("GstApp", "1.0")
            from gi.repository import Gst, GstApp  # noqa: F401
            Gst.init(None)
            if Gst.ElementFactory.find("pipewiresrc") and Gst.ElementFactory.find("appsink"):
                self.Gst = Gst
        except (ImportError, ValueError):
            pass
        if self.Gst is None:
            self.Why = "GStreamer's pipewiresrc is missing (gst-plugin-pipewire)"

    def known(self):
        # a choice was kept: opening asks nothing
        return os.path.exists(self.token_file)

    # ---- the question to the person ----------------------------------------
    def open(self):
        if self.Gst is None:
            self.log(self.Why)
            return
        if self.asking or self.node is not None:
            return
        self.asking = True
        self.on_ask(True)
        self.run += 1
        self.Why = "waiting for the screen sharing question"
        try:
            self.bus = self.bus or Gio.bus_get_sync(Gio.BusType.SESSION, None)
            self._ask("CreateSession", "(a{sv})", [],
                      {"session_handle_token": GLib.Variant("s", "spooner%d_%d" % (os.getpid(), self.run))},
                      self._created)
        except GLib.Error as e:
            self._fail("screen sharing: " + e.message)

    def _ask(self, method, sig, args, opts, then):
        self.n += 1
        run = self.run
        token = "spooner%d_r%d" % (os.getpid(), self.n)
        me = self.bus.get_unique_name()[1:].replace(".", "_")
        path = "%s/request/%s/%s" % (PATH, me, token)
        sub = [0]

        def answer(_c, _s, _p, _i, _m, params):
            self.bus.signal_unsubscribe(sub[0])
            if run != self.run:
                return
            code, res = params.unpack()
            if code:
                self._fail("screen sharing was not allowed: switch AUTO-READ on to be asked again"
                           if code == 1 else "screen sharing ended before it began")
                return
            try:
                then(res)
            except (GLib.Error, KeyError, IndexError) as e:
                self._fail("screen sharing: %s" % e)

        def called(bus, r):
            try:
                bus.call_finish(r)
            except GLib.Error as e:
                self.bus.signal_unsubscribe(sub[0])
                if run == self.run:
                    self._fail("screen sharing: " + e.message)

        sub[0] = self.bus.signal_subscribe(BUS, "org.freedesktop.portal.Request", "Response", path,
                                           None, Gio.DBusSignalFlags.NONE, answer)
        opts = dict(opts, handle_token=GLib.Variant("s", token))
        self.bus.call(BUS, PATH, CAST, method, GLib.Variant(sig, tuple(args) + (opts,)), None,
                      Gio.DBusCallFlags.NONE, -1, None, called)

    def _created(self, res):
        self.session = res["session_handle"]
        run = self.run
        self.bus.signal_subscribe(BUS, "org.freedesktop.portal.Session", "Closed", self.session, None,
                                  Gio.DBusSignalFlags.NONE,
                                  lambda *_: run == self.run and self._fail("screen sharing was stopped"))
        opts = {"types": GLib.Variant("u", 3),         # a screen, or the game's window
                "cursor_mode": GLib.Variant("u", 1),   # without the pointer
                "persist_mode": GLib.Variant("u", 2)}  # until it is taken back
        try:
            with open(self.token_file) as f:
                opts["restore_token"] = GLib.Variant("s", json.load(f)["token"])
        except (OSError, ValueError, KeyError, TypeError):
            self.log("pick the Star Citizen window, or the screen it is on, in the desktop's question")
        self._ask("SelectSources", "(oa{sv})", [self.session], opts, self._selected)

    def _selected(self, _res):
        self._ask("Start", "(osa{sv})", [self.session, ""], {}, self._started)

    def _started(self, res):
        node, props = res["streams"][0]
        if res.get("restore_token"):
            try:
                fd = os.open(self.token_file, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
                with os.fdopen(fd, "w") as f:
                    json.dump({"token": res["restore_token"]}, f)
            except OSError as e:
                self.log("the screen sharing choice could not be kept: %s" % e)
        self.asking = False
        self.on_ask(False)
        self.node = node
        self.Why = "waiting for a picture"
        self.log("screen sharing allowed: %s at %s" % (props.get("size"), props.get("position")))

    def _fail(self, why):
        self.log(why)
        self.close()
        self.Why = why
        self.on_lost()

    def close(self):
        self.run += 1
        self._stop()
        if self.session:
            self.bus.call(BUS, self.session, "org.freedesktop.portal.Session", "Close", None, None,
                          Gio.DBusCallFlags.NONE, -1, None, None)
        self.session = self.node = None
        if self.asking:
            self.asking = False
            self.on_ask(False)
        self.Why = "screen sharing is off"

    # ---- the stream ---------------------------------------------------------
    def _start(self):
        if self.pipe is not None or self.node is None:
            return False
        try:
            out, fds = self.bus.call_with_unix_fd_list_sync(
                BUS, PATH, CAST, "OpenPipeWireRemote", GLib.Variant("(oa{sv})", (self.session, {})),
                GLib.VariantType("(h)"), Gio.DBusCallFlags.NONE, 3000, None, None)
            fd = fds.get(out.unpack()[0])
            pipe = self.Gst.parse_launch(
                "pipewiresrc name=src always-copy=true ! %s ! "
                "appsink name=sink sync=false drop=true max-buffers=1" % CAPS[self.caps])
            src = pipe.get_by_name("src")
            src.set_property("fd", fd)
            src.set_property("path", str(self.node))
        except GLib.Error as e:
            self._fail("screen sharing: " + e.message)
            return False
        self.fd = fd
        with self.lock:
            self.pipe, self.sink = pipe, pipe.get_by_name("sink")
        pipe.set_state(self.Gst.State.PLAYING)
        GLib.timeout_add(1000, self._tick, pipe)
        return False

    def _stop(self):
        with self.lock:
            pipe, self.pipe, self.sink = self.pipe, None, None
        if pipe is not None:
            pipe.set_state(self.Gst.State.NULL)
            try:
                os.close(self.fd)
            except OSError:
                pass

    def _tick(self, pipe):
        if pipe is not self.pipe:
            return False
        m = pipe.get_bus().pop_filtered(self.Gst.MessageType.ERROR | self.Gst.MessageType.EOS)
        if m is not None:
            why = m.parse_error()[0].message if m.type == self.Gst.MessageType.ERROR else "the stream ended"
            self._stop()
            if self.caps + 1 < len(CAPS):
                self.caps += 1  # a compositor that won't limit the rate
                self.log("screen sharing: %s, trying without a rate limit" % why)
            else:
                self._fail("screen sharing: " + why)
            return False
        if time.monotonic() - self.looked > IDLE:
            self._stop()
            return False
        return True

    def frame(self):
        # the screen as it is now, as a PIL image, or None (Why says why)
        self.looked = time.monotonic()
        with self.lock:
            sink = self.sink
        if sink is None:
            if self.node is not None:
                GLib.idle_add(self._start)
            return None
        sample = sink.get_property("last-sample")
        if sample is None:
            return None
        from PIL import Image
        s = sample.get_caps().get_structure(0)
        w, h, buf = s.get_value("width"), s.get_value("height"), sample.get_buffer()
        ok, m = buf.map(self.Gst.MapFlags.READ)
        if not ok:
            return None
        try:
            self.Why = "reading"
            return Image.frombytes("RGB", (w, h), bytes(m.data), "raw", RAW[s.get_value("format")],
                                   m.size // h, 1)
        finally:
            buf.unmap(m)
