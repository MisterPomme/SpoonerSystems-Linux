# Linux shim for ctypes.windll, as used by server/dash_server.pyc.
#
# The service reaches Win32 through ctypes for process and memory
# introspection only (game_running, running_game_exe, process_memory,
# mem_counts, on_network_drive, _dpapi). Every one of those has a /proc
# or /sys equivalent, so the proxy below answers from the running system:
#
#   CreateToolhelp32Snapshot / Process32First / Process32Next  -> /proc
#   OpenProcess / CloseHandle / GetExitCodeProcess             -> /proc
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


def _procs():
    out = []
    for entry in os.listdir("/proc"):
        if not entry.isdigit():
            continue
        try:
            with open("/proc/%s/comm" % entry, "rb") as f:
                name = f.read().decode("utf-8", "replace").strip()
        except OSError:
            continue
        out.append((int(entry), name))
    return out


def _meminfo():
    info = {}
    with open("/proc/meminfo") as f:
        for line in f:
            k, _, v = line.partition(":")
            info[k.strip()] = int(v.split()[0]) * 1024
    return info


def _fill_mem(lp):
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


def _fill_entry(ref, pid, name):
    if hasattr(ref, "dwSize"):
        try:
            ref.dwSize = ref.dwSize if isinstance(getattr(ref, "dwSize"), int) else ctypes.sizeof(ref)
        except Exception:
            pass
    for k, v in (("th32ProcessID", pid), ("th32ParentProcessID", 0), ("cntThreads", 0), ("dwFlags", 0)):
        if hasattr(ref, k):
            try:
                setattr(ref, k, v)
            except Exception:
                pass
    if hasattr(ref, "szExeFile"):
        try:
            field = getattr(ref, "szExeFile")
            enc = name.encode("utf-8") if isinstance(field, ctypes.Array) and field._type_ is ctypes.c_char else name.encode("utf-16-le")
            ctypes.memmove(ctypes.addressof(field), enc, min(len(enc), ctypes.sizeof(field) - 2))
        except Exception:
            pass


class _Snapshot:
    def __init__(self):
        self.items = _procs()
        self.i = -1


_snapshots = {}
_next_handle = [1000]


def _next():
    _next_handle[0] += 1
    return _next_handle[0]


_KNOWN = {
    "OpenProcess": lambda access, inherit, pid: pid,
    "CloseHandle": lambda h: 1,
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


def _call(name, args):
    if name[-1:] in ("W", "A") and name[:-1] in ("Process32First", "Process32Next", "CreateToolhelp32Snapshot", "GetProcessImageFileName", "QueryFullProcessImageName"):
        name = name[:-1]
    if name == "CreateToolhelp32Snapshot":
        h = _next()
        _snapshots[h] = _Snapshot()
        return h
    if name in ("Process32First", "Process32Next"):
        h = args[0]
        ref = args[1]
        snap = _snapshots.get(h)
        if snap is None:
            return 0
        if name == "Process32First":
            snap.i = 0
        else:
            snap.i += 1
        if snap.i >= len(snap.items):
            return 0
        pid, nm = snap.items[snap.i]
        _fill_entry(ref, pid, nm)
        return 1
    if name == "GetExitCodeProcess":
        code = args[1]
        try:
            code._obj.value = 259 if os.path.exists("/proc/%d" % args[0]) else 0
        except Exception:
            pass
        return 1
    if name in ("GetProcessImageFileName", "QueryFullProcessImageName"):
        buf = args[2] if name == "QueryFullProcessImageNameW" else args[1]
        try:
            path = os.readlink("/proc/%d/exe" % args[0]).encode("utf-8")
            ctypes.memmove(ctypes.addressof(buf), path, min(len(path) + 1, ctypes.sizeof(buf)))
        except Exception:
            pass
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