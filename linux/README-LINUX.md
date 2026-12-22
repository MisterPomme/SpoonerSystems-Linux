# Spooner Systems on Linux

**Unofficial port.** This is community work, not an official release of
Spooner Systems: no Linux build is shipped by CitizenSpooner, and Spooner
Systems, Star Citizen and their names belong to their respective owners.
Only the Windows shell was replaced here; everything else is upstream,
byte for byte.

Port of the Windows beta (0.1.78). Nothing in `app/`, `server/`, `models/`,
`data/` or `keybinds/` was changed: the same dashboard, the same compiled
service, the same ship models. Only the Windows shell was replaced.

## Run

    linux/start.sh

That is the Linux stand-in for double-clicking *Start Spooner Systems.cmd*.
It needs:

- `python3` with PyGObject and WebKit2 4.1 (the system ones; the host window)
- `linux/.venv` with Python 3.13 + grpcio + protobuf (the service; made with
  `uv venv --python 3.13 linux/.venv && uv pip install --python linux/.venv/bin/python grpcio protobuf`)
- `xdotool` (keybind presses and the "is Star Citizen in front" check)
- an X display (`DISPLAY`); the host forces `GDK_BACKEND=x11` so xdotool and
  the window agree

## What was ported, and how

| Windows | Linux |
|---|---|
| `bin/SpoonerSystems.exe` (C# WinForms + WebView2 + DirectComposition) | `linux/host/spooner_host.py` (GTK3 + WebKit2) |
| `Start Spooner Systems.cmd` | `linux/start.sh` |
| `ctypes.windll` in the service (process list, memory, DPAPI) | `linux/shims/win32.py`, answered from `/proc` and `/proc/meminfo` |
| `winreg` in the service (`page_file`) | `linux/shims/winreg.py`, raises; the service falls back to "unknown" |
| `server/dash_server.pyc` run by `runtime/python/python.exe` | the same `.pyc`, run by `linux/run_service.py` under Python 3.13 (bytecode is portable; only its imports were not) |
| `SendInput` scan codes | `xdotool` keydown/keyup, same names and same guards |
| `GetForegroundWindow` + `StarCitizen.exe` / `CryENGINE` | `xdotool getactivewindow` + `_NET_WM_PID` + `/proc/*/cmdline` |
| `chrome.webview.postMessage` bridge | the same bridge, injected by the host (`window.chrome.webview`) |
| window modes from `data/window.json` | same: fill a 2560x720 or 32:9 screen, else float |
| `see` / `pin` / `drag` / `quit` / `browse` messages | window opacity / keep-above / move / quit / GTK folder picker |

## Not ported yet

- **Game overlay** (the see-through banner over the game): needs an
  override-redirect ARGB window (X11) or a layer-shell/overlay portal
  (Wayland). The page's `overlay-set`/`overlay-test` messages are accepted
  and ignored for now.
- **Mining scanner / refinery reader** (Windows.Media.Ocr): tesseract is
  installed; the C# glyph-matching code would have to be re-written.
- **Cockpit lock** (`ClipCursor`): X11 cursor confinement not wired yet.
- **Tray icon**: not wired (AppIndicator when available).
- **Hidden from OBS** (`SetWindowDisplayAffinity`): no X11 equivalent.
- **Game folder FIND**: the service scans Windows drives; on Linux add the
  folder with ADD FOLDER (e.g. the Steam compatdata path of the game).

## Star Citizen on Linux

The game runs under Proton; its telemetry (TCP 2942, and gRPC 50051 on 5.0)
is on 127.0.0.1 like on Windows, and its window is an XWayland window of
class `CryENGINE`, so the in-front check and the key presses work. Borderless
only, as on Windows, for the overlay once it is ported.