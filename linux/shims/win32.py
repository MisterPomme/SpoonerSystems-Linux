# Linux shim for ctypes.windll, as used by server/dash_server.pyc.
#
# The service reaches Win32 through ctypes for process and memory
# introspection only (game_running, running_game_exe, process_memory,
# mem_counts, on_network_drive, _dpapi). Every one of those has a /proc
# or /sys equivalent, so the proxy below answers from the running system:
#
#   CreateToolhelp32Snapshot / Process32First / Process32Next  -> /proc
#   OpenProcess / CloseHandle / GetExitCodeProcess             -> /proc
#   QueryFullProcessImageName / K32GetProcessMemoryInfo        -> /proc
#   GlobalMemoryStatusEx                                       -> /proc/meminfo
#   GlobalAlloc / GlobalLock / LocalFree ...                   -> trivial
#   anything else                                              -> 0, logged once
#
# A failed call is not fatal: the service guards its Win32 use and falls
# back to "unknown", so a missing function degrades instead of crashing.
import ctypes
import os
import sys

_log_seen = set()


def _log(msg):
    if msg not in _log_seen:
        _log_seen.add(msg)
        print("[win32-shim] " + msg, file=sys.stderr)


# The service hands over ctypes objects: handles wrapped in c_void_p, structures
# by byref().
def _val(h):
    return (getattr(h, "value", h) or 0)


def _obj(ref):
    return getattr(ref, "_obj", ref)


def _argv(pid):
    try:
        with open("/proc/%d/cmdline" % pid, "rb") as f:
            return f.read().decode("utf-8", "replace").split("\0")
    except OSError:
        return [""]


# linux/host/spooner_host.py of this copy of the app, if that is what it runs
_HOST = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "host", "spooner_host.py")


def _own_host(pid, argv):
    if not (argv[1:2] and os.path.basename(argv[1]) == "spooner_host.py"):
        return ""
    try:
        return _HOST if os.path.samefile(os.path.join("/proc/%d/cwd" % pid, argv[1]), _HOST) else ""
    except OSError:
        return ""


def _is_exe(path):
    return path.lower().endswith(".exe")


# (pid, parent pid, name) of every process. A Windows program under Wine goes by
# its .exe, as on Windows; the others by the kernel's name for them. Our own host
# goes by the name of the Windows one, so its memory counts as the app's.
def _procs():
    out = []
    for entry in os.listdir("/proc"):
        if not entry.isdigit():
            continue
        pid = int(entry)
        try:
            with open("/proc/%d/stat" % pid, "rb") as f:
                stat = f.read().decode("utf-8", "replace")
        except OSError:
            continue
        # pid (name) state ppid ...: the name may hold spaces and brackets itself
        name, _, rest = stat.partition("(")[2].rpartition(")")
        argv = _argv(pid)
        if _is_exe(argv[0]):
            name = argv[0].replace("\\", "/").rpartition("/")[2]
        elif _own_host(pid, argv):
            name = "SpoonerSystems.exe"
        out.append((pid, int(rest.split()[1]), name))
    return out


# The file a process runs. Under Wine /proc/<pid>/exe is Wine's own loader, so the
# Windows path is followed through the prefix's drives instead. "" if unknown.
def _image_path(pid):
    argv = _argv(pid)
    argv0 = argv[0]
    if _own_host(pid, argv):
        return _HOST  # the service counts it as the app's only if it is in its folder
    try:
        if not _is_exe(argv0):
            return os.readlink("/proc/%d/exe" % pid)
        path = argv0.replace("\\", "/")
        if path[1:3] != ":/":
            return path if path.startswith("/") else ""
        with open("/proc/%d/environ" % pid, "rb") as f:
            env = dict(v.split(b"=", 1) for v in f.read().split(b"\0") if b"=" in v)
        prefix = os.fsdecode(env.get(b"WINEPREFIX", b"")) or os.path.join(
            os.fsdecode(env.get(b"HOME", b"")), ".wine")
        return os.path.join(os.path.realpath(os.path.join(prefix, "dosdevices", path[:2].lower())), path[3:])
    except OSError:
        return ""


# Windows counts what a process has asked for (commit); the nearest here is its
# own memory, in RAM or swapped out.
def _process_memory(h, ref):
    kb = {}
    try:
        with open("/proc/%d/status" % _val(h)) as f:
            for line in f:
                k, _, v = line.partition(":")
                if k in ("VmRSS", "VmHWM", "RssAnon", "VmSwap"):
                    kb[k] = int(v.split()[0]) * 1024
    except OSError:
        return 0
    if "VmRSS" not in kb:
        return 0  # a kernel thread
    pmc = _obj(ref)
    private = kb.get("RssAnon", 0) + kb.get("VmSwap", 0)
    for k, v in (("WorkingSetSize", kb["VmRSS"]), ("PeakWorkingSetSize", kb.get("VmHWM", 0)),
                 ("PagefileUsage", private), ("PrivateUsage", private)):
        if hasattr(pmc, k):
            setattr(pmc, k, v)
    return 1


def _meminfo():
    info = {}
    with open("/proc/meminfo") as f:
        for line in f:
            k, _, v = line.partition(":")
            info[k.strip()] = int(v.split()[0]) * 1024
    return info


def _fill_mem(ref):
    lp = _obj(ref)
    m = _meminfo()
    total = m.get("MemTotal", 0)
    avail = m.get("MemAvailable", 0)
    swap = m.get("SwapTotal", 0)
    sfree = m.get("SwapFree", 0)
    vals = {
        "dwLength": 48,
        "dwMemoryLoad": int(100 * (total - avail) / total) if total else 0,
        "ullTotalPhys": total,
        "ullAvailPhys": avail,
        "ullTotalPageFile": total + swap,
        "ullAvailPageFile": avail + sfree,
        "ullTotalVirtual": total + swap,
        "ullAvailVirtual": avail + sfree,
        "ullExtendedVirtual": 0,
    }
    for k, v in vals.items():
        if hasattr(lp, k):
            try:
                setattr(lp, k, v)
            except (AttributeError, ValueError):
                pass
    return 1


def _fill_entry(ref, pid, ppid, name):
    entry = _obj(ref)
    entry.th32ProcessID = pid
    entry.th32ParentProcessID = ppid
    entry.szExeFile = name[:259]  # WCHAR[260]


class _Snapshot:
    def __init__(self):
        self.items = _procs()
        self.i = -1


_snapshots = {}
_next_handle = [1 << 32]  # above any pid: OpenProcess's handle is the pid itself


def _next():
    _next_handle[0] += 1
    return _next_handle[0]


def _close(h):
    _snapshots.pop(_val(h), None)
    return 1


_KNOWN = {
    "OpenProcess": lambda access, inherit, pid: pid if os.path.exists("/proc/%d" % pid) else 0,
    "CloseHandle": _close,
    "K32GetProcessMemoryInfo": lambda h, ref, size: _process_memory(h, ref),
    "GlobalMemoryStatusEx": _fill_mem,
    "GlobalAlloc": lambda flags, size: _next(),
    "GlobalLock": lambda h: h,
    "GlobalFree": lambda h: 1,
    "GlobalSize": lambda h: 0,
    "LocalAlloc": lambda flags, size: _next(),
    "LocalLock": lambda h: h,
    "LocalFree": lambda h: 1,
    "GetStdHandle": lambda n: 0,
    "SetConsoleMode": lambda h, m: 1,
    "GetConsoleMode": lambda h, m: 0,
    "AttachConsole": lambda pid: 1,
    "FreeConsole": lambda: 1,
    "GetFileType": lambda h: 0,
    "GetProcessTimes": lambda h, *a: 0,
    "GetProcessIoCounters": lambda h, *a: 0,
}


# DPAPI (CryptProtectData / CryptUnprotectData), used by the service's _dpapi
# to keep a typed telemetry passphrase. Windows ties the blob to the user
# account; here the secret goes to the desktop's Secret Service (KWallet,
# GNOME Keyring) through secret-tool, and the blob the service saves in
# telemetry-link.dat is only a random reference to it. No Secret Service:
# the call fails, as before, and the service says it could not save.
_DPAPI_TAG = b"SPOONER-LINUX-SECRET:"
_dpapi_bufs = []


def _blob_in(ref):
    b = ref._obj
    return ctypes.string_at(b.pbData, b.cbData) if b.cbData else b""


def _blob_out(ref, data):
    buf = ctypes.create_string_buffer(data, len(data))
    _dpapi_bufs.append(buf)  # LocalFree is a no-op here; keep the last few alive
    del _dpapi_bufs[:-8]
    b = ref._obj
    b.cbData = len(data)
    b.pbData = ctypes.cast(buf, type(b.pbData))
    return 1


def _secret_attrs(token, entropy):
    import hashlib
    return ["application", "spooner-systems", "token", token,
            "entropy", hashlib.sha256(entropy).hexdigest()[:16]]


def _dpapi(name, args):
    import base64
    import subprocess
    try:
        data = _blob_in(args[0])
        entropy = _blob_in(args[2]) if args[2] is not None else b""
        if name == "CryptProtectData":
            token = os.urandom(16).hex()
            r = subprocess.run(["secret-tool", "store", "--label=Spooner Systems telemetry passphrase"]
                               + _secret_attrs(token, entropy),
                               input=base64.b64encode(data), capture_output=True, timeout=20)
            if r.returncode != 0:
                _log("secret-tool store failed: %s" % r.stderr.decode("utf-8", "replace").strip())
                return 0
            return _blob_out(args[6], _DPAPI_TAG + token.encode())
        if not data.startswith(_DPAPI_TAG):
            return 0  # a real Windows blob: not readable here
        token = data[len(_DPAPI_TAG):].decode("ascii", "replace")
        r = subprocess.run(["secret-tool", "lookup"] + _secret_attrs(token, entropy),
                           capture_output=True, timeout=20)
        if r.returncode != 0 or not r.stdout:
            return 0
        return _blob_out(args[6], base64.b64decode(r.stdout.strip()))
    except Exception as e:
        _log("%s failed: %s" % (name, e))
        return 0


def _call(name, args):
    if name in ("CryptProtectData", "CryptUnprotectData"):
        return _dpapi(name, args)
    if name[-1:] in ("W", "A") and name[:-1] in ("Process32First", "Process32Next", "CreateToolhelp32Snapshot", "GetProcessImageFileName", "QueryFullProcessImageName"):
        name = name[:-1]
    if name == "CreateToolhelp32Snapshot":
        h = _next()
        _snapshots[h] = _Snapshot()
        return h
    if name in ("Process32First", "Process32Next"):
        ref = args[1]
        snap = _snapshots.get(_val(args[0]))
        if snap is None:
            return 0
        if name == "Process32First":
            snap.i = 0
        else:
            snap.i += 1
        if snap.i >= len(snap.items):
            return 0
        _fill_entry(ref, *snap.items[snap.i])
        return 1
    if name == "GetExitCodeProcess":
        code = args[1]
        try:
            code._obj.value = 259 if os.path.exists("/proc/%d" % _val(args[0])) else 0
        except Exception:
            pass
        return 1
    if name in ("GetProcessImageFileName", "QueryFullProcessImageName"):
        buf = args[2] if name == "QueryFullProcessImageName" else args[1]
        path = _image_path(_val(args[0]))
        if not path or len(path) >= len(buf):
            return 0
        buf.value = path
        return 1
    if name in _KNOWN and _KNOWN[name] is not None:
        return _KNOWN[name](*args)
    _log("unhandled windll call: %s(%s)" % (name, ", ".join(type(a).__name__ for a in args)))
    return 0


class _Module:
    def __init__(self, mod):
        self._mod = mod

    def __getattr__(self, name):
        if name.startswith("__"):
            raise AttributeError(name)
        def fn(*args):
            return _call(name, args)
        return fn


class _Windll:
    def __getattr__(self, name):
        if name.startswith("__"):
            raise AttributeError(name)
        return _Module(name)


windll = _Windll()


def install():
    ctypes.windll = windll