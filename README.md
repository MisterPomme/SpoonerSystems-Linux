# Spooner Systems on Linux

**Unofficial Linux fork.** This is community work, not an official release of
Spooner Systems: the only official version is the Windows one, and this fork
tries to stick as close to it as possible — same dashboard, same service, same
ship models, only the Windows shell is replaced. Not affiliated with, endorsed
or supported by CitizenSpooner or Cloud Imperium. Spooner Systems, Star
Citizen and their names belong to their respective owners.

Port of the Windows beta, currently tracking upstream **0.2.17**. `app/`,
`server/`, `models/`, `data/` and `keybinds/` are taken from the upstream tags
as-is, with one exception to re-apply after an update: in
`app/app-js/ships.js` and `app/map-js/ships.js`, a ship that has its own model
uses it instead of the built-in stand-in. Otherwise only the Windows shell was
replaced.

## Run

    linux/start.sh

That is the Linux stand-in for double-clicking *Start Spooner Systems.cmd*.
It needs:

- `python3` with PyGObject and WebKit2 4.1 (the system ones; the host window)
- `linux/.venv` with Python 3.13 + grpcio + protobuf (the service; made with
  `uv venv --python 3.13 linux/.venv && uv pip install --python linux/.venv/bin/python grpcio protobuf`)
- `python-evdev` and write access to `/dev/uinput` (optional, recommended): key
  presses go through a virtual keyboard, which a native Wayland game gets too
- `xdotool` (key presses without the above, and the "is Star Citizen in front"
  check outside KWin)
- for the mining reader: `tesseract` (its data is bundled in `linux/tessdata/`),
  `python-pillow` and `python-numpy`. For a native Wayland game also GStreamer with
  its Python bindings (`gst-python`), the PipeWire plugin (`gst-plugin-pipewire`) and
  the desktop's `xdg-desktop-portal`; for an XWayland one, ImageMagick's `import`
- an X display (`DISPLAY`) for xdotool, which reaches the game through
  XWayland. The host picks up the current `/run/user/<uid>/xauth_*` file by
  itself, so an X session restart does not break it.
- on a Wayland desktop, `gtk-layer-shell` (optional, recommended): the dash is
  then a layer-shell panel that never takes the game's focus (see below).
  Without it, or with `SPOONER_X11=1`, the host is an X11 window
  (`GDK_BACKEND=x11`), as before.
- `python-fonttools` with brotli (optional): the overlay's banner uses the
  page's Barlow Semi Condensed, unpacked once from WOFF2 to TTF in
  `~/.cache/spooner-systems/fonts` (Pango can't read WOFF2). Without it the
  banner uses a system font.
- `secret-tool` and a Secret Service (KWallet, GNOME Keyring) to keep a
  telemetry passphrase you type in the dash; the one in the game's own
  settings is read without it.

## What was ported, and how

| Windows | Linux |
|---|---|
| `bin/SpoonerSystems.exe` (C# WinForms + WebView2 + DirectComposition) | `linux/host/spooner_host.py` (GTK3 + WebKit2) |
| `Start Spooner Systems.cmd` | `linux/start.sh` |
| `ctypes.windll` in the service (process list, is the game running and from where, memory) | `linux/shims/win32.py`, answered from `/proc` and `/proc/meminfo`; a Wine program goes by its `.exe` |
| DPAPI (`CryptProtectData`) for a typed telemetry passphrase | `linux/shims/win32.py`, the secret kept in the Secret Service with `secret-tool`; `telemetry-link.dat` holds only a reference |
| `winreg` in the service (`page_file`) | `linux/shims/winreg.py`: says the page file is managed by the system, raises for anything else and the service falls back to "unknown" |
| `server/dash_server.pyc` run by `runtime/python/python.exe` | the same `.pyc`, run by `linux/run_service.py` under Python 3.13 (bytecode is portable; only its imports were not) |
| `SendInput` scan codes | a `/dev/uinput` keyboard (`linux/host/gamelink.py`), else `xdotool` keydown/keyup by keycode; key position, whatever the layout, same names and same guards |
| `GetForegroundWindow` + `StarCitizen.exe` / `CryENGINE` | a small KWin script telling the active window over D-Bus (`linux/host/gamelink.py`), else `xdotool getactivewindow` + `_NET_WM_PID` + `/proc/*/cmdline` |
| `chrome.webview.postMessage` bridge | the same bridge, injected by the host (`window.chrome.webview`) |
| window modes from `data/window.json` | same: fill a 2560x720 or 32:9 screen, else float |
| `see` / `pin` / `drag` / `quit` / `browse` messages | window opacity / keep-above / move / quit / GTK folder picker |
| `Windows.Media.Ocr` (mining auto-read) | `linux/host/mining.py` with tesseract (`linux/tessdata/eng.traineddata`) |
| `WS_EX_NOACTIVATE` (a touch never takes the game's focus) + `TakeKeys` (a text box does, then hands it back) | Wayland: a gtk-layer-shell panel, keyboard mode NONE, EXCLUSIVE while the page's `keys` says a text box has the focus; a touch stays a touch, so the game keeps its keyboard and captured mouse. X11 fallback: accept-focus off, dock type hint, focus handed back to the game after a touch |
| `GameOverlay` (the see-through banner over the game: invites, beacons, refinery orders) | `linux/host/overlay.py`: a gtk-layer-shell surface on the overlay layer, top middle of the game's monitor, keyboard mode NONE and an empty input region (clicks go to the game), drawn with cairo and Pango in the page's Barlow Semi Condensed; `overlay`, `overlay-done`, `overlay-test`, `overlay-set` as on Windows, settings in `data/window.json`. `SPOONER_OVERLAY_TEST=1` shows a sample over any window |
| always-on-top over a fullscreen game | KWin window rule (layer=overlay, title "Spooner Systems"); the rule is in `linux/kwinrulesrc.snippet`, append it to `~/.config/kwinrulesrc` (X11 window only: the layer-shell panel is on the overlay layer by itself) |

## GPU and CPU use

Any change on the page redraws the whole panel, so the host makes what moves all
the time move less often (`SAVER` in `linux/host/spooner_host.py`; the page's
own files are untouched). Two optional keys in `data/window.json`, read at start:

- `"fps3d"`: caps the 3D views at that many frames a second (e.g. `15`) when
  nobody touches the dash; a touch brings the full rate back for 3 s. Less GPU,
  less smooth. Off by default. The map is left alone, it slows itself down when idle.
- `"dmabuf"`: `true`, or the render node to use (e.g.
  `"/dev/dri/by-path/pci-0000:13:00.0-render"`, to stay off the game's GPU; the
  `renderD` numbers can change between boots). Wayland panel only. Frames are no longer copied
  through the CPU: far less CPU, but more GPU. Off by default.

*Settings > LITE MODE* in the dash goes further: still pictures, no 3D ships.

## Not ported yet

- **Game overlay on X11**: only the Wayland host (gtk-layer-shell) has it;
  the X11 window still ignores the page's overlay messages. The mining scan
  label and the guide labels (`scan-ov`, `scan-label`, `guide`) are not ported.
- **Cockpit lock** (`ClipCursor`): X11 cursor confinement not wired yet.
- **Tray icon**: not wired (AppIndicator when available).
- **Hidden from OBS** (`SetWindowDisplayAffinity`): no X11 equivalent.
- **Copy** and **minimise** (page messages since upstream 0.2.12/0.2.13):
  ignored for now.
- **Text box keeps the keyboard** (the `still` / `fresh` flags on `keys`, since
  upstream 0.2.16): when a box you are still in loses the keyboard, the
  Windows host takes it back; here it goes back to the game, as before.
- **SEND REPORT's graphics details** (card, driver, driver events around a
  crash): read from the Windows registry and event log, so a report from Linux
  says "could not be read" / "could not be checked" there.
- **Game folder FIND**: the service scans Windows drives; on Linux add the
  folder with ADD FOLDER (e.g. the Steam compatdata path of the game).

## Star Citizen on Linux

The game runs under Proton or Wine; its telemetry (TCP 2942, and gRPC 50051 on
5.0) is on 127.0.0.1 like on Windows, once *Game Telemetry* is on in the game's
Options (COMMS, FOIP, VR & HEAD TRACKING). On KDE, with
`python-evdev`, the key presses and the in-front check work whether the game is an
XWayland window or a native Wayland one (a Wine build with the Wayland driver, e.g.
wine-tkg `experimental-wayland` runners). The mining reader works with both too: for a
native Wayland game, MINING > AUTO-READ opens the desktop's screen sharing question
once; pick the game or its monitor. The pictures stay in memory, they are never saved
or sent. On other desktops the rest needs an XWayland window (class `CryENGINE`, or
`starcitizen.exe` under Wine): start the launcher without `WAYLAND_DISPLAY`
(`env -u WAYLAND_DISPLAY wine ...`) and Wine falls back to X11. Borderless
only, as on Windows, for the overlay once it is ported.