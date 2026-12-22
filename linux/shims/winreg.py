# Linux shim for the Windows-only "winreg" module.
# server/dash_server.pyc imports winreg (used by page_file(), to read the
# paging-file settings from the registry). On Linux there is no registry:
# every call raises or returns an empty answer, and the service falls back
# to its "unknown" paths, exactly as it does when a key is missing on Windows.
HKEY_CLASSES_ROOT = 0
HKEY_CURRENT_USER = 0
HKEY_LOCAL_MACHINE = 0
HKEY_USERS = 0
KEY_READ = 0x20019
KEY_ALL_ACCESS = 0xF003F


def OpenKey(root, path, reserve=0, access=KEY_READ):
    raise FileNotFoundError(path)


def OpenKeyEx(root, path, reserve=0, access=KEY_READ):
    raise FileNotFoundError(path)


def QueryValueEx(key, name):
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