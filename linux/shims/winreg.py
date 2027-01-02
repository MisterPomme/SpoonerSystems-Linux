# Linux shim for the Windows-only "winreg" module.
# On Linux there is no registry: every call raises, and the service falls back
# to its "unknown" paths, exactly as it does when a key is missing on Windows.
# One value is answered: the paging-file setting page_file() reads, as "managed by
# the system". Its fallback is a page file of fixed size, which makes the service
# warn about low memory too early and advise a Windows setting.
HKEY_CLASSES_ROOT = 0
HKEY_CURRENT_USER = 0
HKEY_LOCAL_MACHINE = 0
HKEY_USERS = 0
KEY_READ = 0x20019
KEY_ALL_ACCESS = 0xF003F


_MEMORY = r"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management"
REG_MULTI_SZ = 7


class _MemoryKey:
    def __enter__(self):
        return self

    def __exit__(self, *_):
        return False


def OpenKey(root, path, reserve=0, access=KEY_READ):
    if path == _MEMORY:
        return _MemoryKey()
    raise FileNotFoundError(path)


def OpenKeyEx(root, path, reserve=0, access=KEY_READ):
    raise FileNotFoundError(path)


def QueryValueEx(key, name):
    if isinstance(key, _MemoryKey) and name == "PagingFiles":
        return [r"?:\pagefile.sys"], REG_MULTI_SZ
    raise FileNotFoundError(name)


def QueryValue(key, name):
    raise FileNotFoundError(name)


def SetValueEx(key, name, res=0, typ=0, data=None):
    raise OSError("read-only on Linux")


def CloseKey(key):
    pass


def EnumKey(key, index):
    raise OSError("no registry on Linux")


def EnumValue(key, index):
    raise OSError("no registry on Linux")


def DeleteKey(key, sub):
    raise OSError("read-only on Linux")


def DeleteValue(key, name):
    raise OSError("read-only on Linux")