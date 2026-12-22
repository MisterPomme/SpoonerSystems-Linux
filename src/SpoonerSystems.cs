// Spooner Systems - the dashboard as a Windows app, for the Xeneon Edge.
//
// A borderless window that fills the 32:9 screen and shows the dashboard
// (app\ - the same screen as before) through WebView2, the web engine built
// into Windows 11. No browser: no tabs, no address bar, no sign-in, no sync,
// no extensions. Its own data folder in %LOCALAPPDATA%\SpoonerSystems\app.
//
// It never takes the keyboard from Star Citizen. The window cannot be
// activated (WS_EX_NOACTIVATE, WM_MOUSEACTIVATE / WM_POINTERACTIVATE answered
// "no"), and - the part that matters - the web engine does not get a window
// of its own on top: it draws into this one through DirectComposition, and
// this window hands it every mouse move, click, wheel and touch. A first
// version used the ordinary WebView2 control; its child window belongs to the
// engine's process, and clicking it took focus away from the program in front
// (tested 27 Nov with a stand-in window). It is left out of Alt+Tab. By default screen capture cannot see it either (OBS shows nothing
// there), because it can show where you are; the tray menu turns that off.
//
// It starts the dashboard service (server\dash_server.py) if nothing is
// answering on 127.0.0.1:7820, and stops it again on Quit.
//
// Cockpit lock: while the page is locked, the cursor is fenced off the
// dashboard's screen (ClipCursor to the other screens), so the mouse cannot
// drift onto it from the game. Only when nothing else is holding the cursor:
// a game that confines the cursor itself is left alone, and the fence comes
// back when it lets go. Touch still reaches the screen.
//
// Keybind buttons: a tap on a dash button can
// press that action's keybind, the way a Stream Deck Hotkey or Game Glass
// does. Guard rails: only the actions in Keys.Allowed; only when Star
// Citizen is the window in front (so nothing ever types into anything else);
// one key press per tap, never a sequence; at most one every 120 ms; every
// press is written to data\app.log. The page says which keys (your binds,
// from the service); this checks them.
//
// Window mode (data\window.json "mode": "window", 28 Nov, for testers without
// an Edge): a floating window instead of a whole screen. Resize from any edge,
// between 16:9 and 32:9 and from 960 x 540 to 2560 x 1080; move it by dragging
// an empty part of the dash's top bar; pin keeps it on top; the cockpit lock
// also stops it being moved or resized. No cursor fence in this mode. Its place
// and size are remembered. "port" and "name" let a second copy run beside this
// one (its own service, settings and web engine data).
//
// Tray icon: cockpit lock, which screen, hide from capture, reload, quit.
// Build (the C# compiler that ships with Windows, C# 5), from the app folder:
//   %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /platform:x64 /optimize+
//     /reference:System.Web.Extensions.dll /reference:bin\Microsoft.Web.WebView2.Core.dll
//     /reference:System.Runtime.dll /reference:System.Runtime.WindowsRuntime.dll
//     /reference:%WINDIR%\System32\WinMetadata\Windows.{Foundation,Media,Graphics,Storage,Globalization,Security}.winmd
//     /out:bin\SpoonerSystems.exe src\SpoonerSystems.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

static class Native
{
    [DllImport("user32.dll")] public static extern IntPtr SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("shcore.dll")] public static extern int SetProcessDpiAwareness(int v);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
    [DllImport("user32.dll")] public static extern IntPtr SetCursor(IntPtr c);
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll", EntryPoint = "ReleaseCapture")] public static extern bool ReleaseMouse();
    [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool QueryFullProcessImageName(IntPtr h, uint flags, System.Text.StringBuilder name, ref uint size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);

    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)] public struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public INPUTUNION u; }
    [DllImport("user32.dll")] public static extern bool ClipCursor(ref RECT r);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll", EntryPoint = "ClipCursor")] public static extern bool ReleaseCursor(IntPtr none);
    [DllImport("user32.dll")] public static extern bool GetClipCursor(out RECT r);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern IntPtr GetTopWindow(IntPtr parent);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint how);
    [StructLayout(LayoutKind.Sequential)] public struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public POINT pt; }
    [DllImport("user32.dll")] public static extern bool GetCursorInfo(ref CURSORINFO ci);
    [DllImport("user32.dll")] public static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT t);
    [DllImport("user32.dll")] public static extern bool GetPointerType(uint id, out uint type);
    [DllImport("user32.dll")] public static extern bool GetPointerTouchInfo(uint id, out POINTER_TOUCH_INFO info);
    [DllImport("user32.dll")] public static extern bool GetPointerDeviceRects(IntPtr device, out RECT pointerDevice, out RECT display);
    [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr h, ref POINT p);
    [DllImport("dcomp.dll")] public static extern int DCompositionCreateDevice2(IntPtr renderingDevice, [In] ref Guid iid,
        [MarshalAs(UnmanagedType.IUnknown)] out object device);

    // the game overlay (1 Dec): one see-through bitmap, drawn by this app
    [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct TRACKMOUSEEVENT { public uint cbSize, dwFlags; public IntPtr hwnd; public uint dwHoverTime; }
    [StructLayout(LayoutKind.Sequential)]
    public struct POINTER_INFO
    {
        public uint pointerType, pointerId, frameId, pointerFlags;
        public IntPtr sourceDevice, hwndTarget;
        public POINT ptPixelLocation, ptHimetricLocation, ptPixelLocationRaw, ptHimetricLocationRaw;
        public uint dwTime, historyCount;
        public int InputData;
        public uint dwKeyStates;
        public ulong PerformanceCount;
        public int ButtonChangeType;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct POINTER_TOUCH_INFO
    {
        public POINTER_INFO pointerInfo;
        public uint touchFlags, touchMask;
        public RECT rcContact, rcContactRaw;
        public uint orientation, pressure;
    }
}

static class Keys
{
    // the only actions the dash may press
    public static readonly HashSet<string> Allowed = new HashSet<string> {
        "v_power_toggle", "v_power_toggle_thrusters", "v_power_toggle_shields", "v_power_toggle_weapons",
        "v_engineering_assignment_weapons_increase", "v_engineering_assignment_weapons_decrease",
        "v_engineering_assignment_engine_increase", "v_engineering_assignment_engine_decrease",
        "v_engineering_assignment_shields_increase", "v_engineering_assignment_shields_decrease",
        "v_engineering_assignment_reset",
        "v_toggle_landing_system", "v_vtol_toggle", "v_ifcs_vector_decoupling_toggle", "v_lights", "v_flightready",
        "v_weapon_countermeasure_decoy_launch", "v_weapon_countermeasure_noise_launch" };

    // Star Citizen's key names -> keyboard scan codes (set 1). 0x100 = extended key.
    static readonly Dictionary<string, int> Scan = Build();
    static Dictionary<string, int> Build()
    {
        var d = new Dictionary<string, int>();
        string row1 = "qwertyuiop", row2 = "asdfghjkl", row3 = "zxcvbnm";
        for (int i = 0; i < row1.Length; i++) d[row1[i].ToString()] = 0x10 + i;
        for (int i = 0; i < row2.Length; i++) d[row2[i].ToString()] = 0x1E + i;
        for (int i = 0; i < row3.Length; i++) d[row3[i].ToString()] = 0x2C + i;
        for (int i = 1; i <= 9; i++) d[i.ToString()] = 0x01 + i;
        d["0"] = 0x0B;
        for (int i = 1; i <= 10; i++) d["f" + i] = 0x3A + i;
        d["f11"] = 0x57; d["f12"] = 0x58;
        d["escape"] = 0x01; d["minus"] = 0x0C; d["equals"] = 0x0D; d["backspace"] = 0x0E; d["tab"] = 0x0F;
        d["lbracket"] = 0x1A; d["rbracket"] = 0x1B; d["enter"] = 0x1C; d["semicolon"] = 0x27; d["apostrophe"] = 0x28;
        d["grave"] = 0x29; d["backslash"] = 0x2B; d["comma"] = 0x33; d["period"] = 0x34; d["slash"] = 0x35;
        d["space"] = 0x39; d["capslock"] = 0x3A;
        d["lctrl"] = 0x1D; d["lshift"] = 0x2A; d["rshift"] = 0x36; d["lalt"] = 0x38;
        d["rctrl"] = 0x11D; d["ralt"] = 0x138;
        d["np_0"] = 0x52; d["np_1"] = 0x4F; d["np_2"] = 0x50; d["np_3"] = 0x51; d["np_4"] = 0x4B; d["np_5"] = 0x4C;
        d["np_6"] = 0x4D; d["np_7"] = 0x47; d["np_8"] = 0x48; d["np_9"] = 0x49; d["np_period"] = 0x53;
        d["np_add"] = 0x4E; d["np_subtract"] = 0x4A; d["np_multiply"] = 0x37; d["np_divide"] = 0x135; d["np_enter"] = 0x11C;
        d["home"] = 0x147; d["up"] = 0x148; d["pgup"] = 0x149; d["left"] = 0x14B; d["right"] = 0x14D;
        d["end"] = 0x14F; d["down"] = 0x150; d["pgdn"] = 0x151; d["insert"] = 0x152; d["delete"] = 0x153;
        return d;
    }

    static readonly object gate = new object();
    // A stopwatch, not Environment.TickCount: that goes negative once Windows has been up for
    // ~25 days, and "now - 0 < 120" then refused every press as "too quick".
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static long lastPress = -10000;
    public const int PRESSED = 0, TOO_QUICK = 1, BLOCKED = 2;
    public static int lastError;

    // "lalt+f5" -> scan codes, modifiers first. null if anything is unknown.
    public static List<int> Parse(string keys)
    {
        if (string.IsNullOrEmpty(keys)) return null;
        var list = new List<int>();
        foreach (string part in keys.ToLowerInvariant().Split('+'))
        {
            int sc;
            if (!Scan.TryGetValue(part.Trim(), out sc)) return null;
            list.Add(sc);
        }
        return list.Count >= 1 && list.Count <= 3 ? list : null;
    }

    // which game is in front: "LIVE", "PTU" ... or null if it is not Star Citizen
    // (whyNot then says what is in front, for the log)
    public static string whyNot = "";
    public static bool guessed;                    // the build is a guess: the window was known, the program could not be read
    public static IntPtr lastGame = IntPtr.Zero;   // Star Citizen's window, the last time it was in front
    public static Action<string> Say;              // the app log
    static string lastBuild;
    static bool saidGuess;
    public static string GameInFront()
    {
        IntPtr h = Native.GetForegroundWindow();
        guessed = false;
        if (h == IntPtr.Zero) { whyNot = "no window is in front"; return null; }
        uint pid;
        Native.GetWindowThreadProcessId(h, out pid);
        IntPtr ph = Native.OpenProcess(0x1000, false, pid);          // PROCESS_QUERY_LIMITED_INFORMATION
        int err = ph == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
        if (ph != IntPtr.Zero)
        {
            try
            {
                var sb = new System.Text.StringBuilder(1024);
                uint n = (uint)sb.Capacity;
                if (Native.QueryFullProcessImageName(ph, 0, sb, ref n))
                {
                    string path = sb.ToString();
                    if (!string.Equals(Path.GetFileName(path), "StarCitizen.exe", StringComparison.OrdinalIgnoreCase))
                    { whyNot = "the window in front is " + Path.GetFileName(path); return null; }
                    // ...\StarCitizen\LIVE\Bin64\StarCitizen.exe -> LIVE
                    string bin = Path.GetDirectoryName(path);
                    lastBuild = Path.GetFileName(Path.GetDirectoryName(bin)).ToUpperInvariant();
                    lastGame = h;
                    return lastBuild;
                }
                err = Marshal.GetLastWin32Error();
            }
            finally { Native.CloseHandle(ph); }
        }
        // Windows would not say which program it is.
        // Know Star Citizen by its window instead: its window class, or its exact title. A browser
        // tab about the game is never just "Star Citizen", so nothing else can pass for it.
        var t = new System.Text.StringBuilder(256); Native.GetWindowText(h, t, t.Capacity);
        var c = new System.Text.StringBuilder(256); Native.GetClassName(h, c, c.Capacity);
        string title = t.ToString().Trim(), cls = c.ToString();
        if (cls == "CryENGINE" || title == "Star Citizen")
        {
            guessed = lastBuild == null;
            lastGame = h;
            if (!saidGuess && Say != null)
            {
                saidGuess = true;
                Say("game check: Windows would not name the program in front (error " + err + "), so Star Citizen was known by its window ('" +
                    title + "', " + cls + ")" + (guessed ? ", build taken as LIVE" : ", build taken as " + lastBuild));
            }
            return lastBuild ?? "LIVE";
        }
        whyNot = "Windows would not name the program in front (error " + err + "), and its window ('" + title + "', " + cls + ") is not Star Citizen's";
        return null;
    }

    // Press and release, with modifiers held around the key. Blocks for holdMs.
    // PRESSED, TOO_QUICK (another press under 120 ms ago) or BLOCKED (Windows refused it).
    public static int Press(List<int> codes, int holdMs)
    {
        lock (gate)
        {
            long now = clock.ElapsedMilliseconds;
            if (now - lastPress < 120) return TOO_QUICK;
            lastPress = now;
            var down = new List<Native.INPUT>();
            var up = new List<Native.INPUT>();
            foreach (int sc in codes) down.Add(Key(sc, false));
            for (int i = codes.Count - 1; i >= 0; i--) up.Add(Key(codes[i], true));
            int size = Marshal.SizeOf(typeof(Native.INPUT));
            // modifiers a moment before the key, as a hand would
            for (int i = 0; i < down.Count; i++)
            {
                if (Native.SendInput(1, new[] { down[i] }, size) != 1)
                {
                    // Windows said no: usually Star Citizen runs as administrator and this doesn't
                    lastError = Marshal.GetLastWin32Error();
                    for (int j = i - 1; j >= 0; j--) Native.SendInput(1, new[] { Key(codes[j], true) }, size);   // let go of what went down
                    return BLOCKED;
                }
                if (i < down.Count - 1) Thread.Sleep(25);
            }
            Thread.Sleep(Math.Max(30, Math.Min(holdMs, 600)));
            for (int i = 0; i < up.Count; i++)
            {
                Native.SendInput(1, new[] { up[i] }, size);
                if (i < up.Count - 1) Thread.Sleep(15);
            }
            return PRESSED;
        }
    }

    static Native.INPUT Key(int sc, bool release)
    {
        var inp = new Native.INPUT();
        inp.type = 1;                                                  // INPUT_KEYBOARD
        inp.u.ki.wScan = (ushort)(sc & 0xFF);
        inp.u.ki.dwFlags = 0x0008 | (release ? 0x0002u : 0) | ((sc & 0x100) != 0 ? 0x0001u : 0);   // SCANCODE, KEYUP, EXTENDED
        return inp;
    }
}

// DirectComposition, just the parts needed to give the web engine a surface
// in this window. Interface IDs checked against dcomp.dll itself (27 Nov).
[ComImport, Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDCompositionDevice
{
    void Commit();
    void WaitForCommitCompletion();
    void GetFrameStatistics(IntPtr statistics);
    IDCompositionTarget CreateTargetForHwnd(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost);
    [return: MarshalAs(UnmanagedType.IUnknown)] object CreateVisual();
}

[ComImport, Guid("EACDD04C-117E-4E17-88F4-D1B12B0E3D89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDCompositionTarget
{
    void SetRoot([MarshalAs(UnmanagedType.IUnknown)] object visual);
}

// ------------------------------------------------------------ the game overlay
// Invites, friend requests and beacons over the game, so you know to answer in the app: a
// see-through banner at the top of the screen Star Citizen is on, only while the game is the
// window in front. Clicks go straight through it and it never takes focus, so the game keeps
// the mouse and keyboard. It's a window of this app's own - nothing touches the game - so it
// shows over Borderless or Windowed, never exclusive Fullscreen (there it says so, once).
// It mirrors the app's own pop-up: the page says when one shows and when it goes.
// Hidden from OBS and screenshots (friends' names stay off stream). On unless switched off: the
// first-start agreement asks, and tray > Game overlay changes it.
// SPOONER_OVERLAY_TEST=1 shows it over any window, with a sample (for testing without the game).
// IDENTIFY: a screen's number in its middle for a few seconds; never takes the focus
sealed class ScreenNumber : Form
{
    public ScreenNumber(int n, Screen s)
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
        int size = Math.Max(140, Math.Min(280, s.Bounds.Height / 3));
        Bounds = new Rectangle(s.Bounds.Left + (s.Bounds.Width - size) / 2, s.Bounds.Top + (s.Bounds.Height - size) / 2, size, size);
        BackColor = Color.FromArgb(95, 216, 245); Padding = new Padding(3);
        var l = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Text = n.ToString(), BackColor = Color.FromArgb(4, 8, 13), ForeColor = Color.FromArgb(95, 216, 245),
            Font = new Font("Bahnschrift", size * 0.5f, FontStyle.Bold, GraphicsUnit.Pixel) };
        Controls.Add(l);
        var t = new System.Windows.Forms.Timer { Interval = 3000 };
        t.Tick += delegate { t.Stop(); t.Dispose(); Close(); };
        t.Start();
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; } }   // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
}

sealed class GameOverlay : Form
{
    public static readonly bool AnyWindow = Environment.GetEnvironmentVariable("SPOONER_OVERLAY_TEST") == "1";
    public float BannerScale = 1f;                        // Settings > ON-SCREEN NOTIFICATIONS: small 0.8, medium 1, large 1.3
    bool testing;                                   // TEST in Settings: a sample over whatever is in front, for 6 s
    public void Test()
    {
        info = false; id = "test"; kind = "invite"; title = "PARTY INVITE"; name = "CitizenSpooner"; what = "invites you to their party"; place = "";
        start = DateTime.Now; until = start.AddSeconds(6); testing = true; Forget();
    }
    public void Rescale(float f) { BannerScale = f; Forget(); }
    // where the banner is on screen while it shows (the mining scan alert goes under it)
    public Rectangle BannerRect { get { return Visible && face != null && alpha > 0f ? new Rectangle(at, face.Size) : Rectangle.Empty; } }
    public bool On = true;
    string id = "", kind = "", title = "", name = "", what = "", place = "";
    bool info;                                      // nothing to answer: a refinery order is done (15 Dec)
    DateTime start, until;
    float alpha, drawnAlpha = -1f;
    int drawnStep = -1, lastTop, gameSeen = int.MinValue;
    Rectangle drawnScreen = Rectangle.Empty;
    Bitmap face;                                   // the banner as last drawn; only redrawn when it changes
    Point at;
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 50 };
    readonly Action<string> log;
    readonly Action blocked;
    static string condFont;

    public GameOverlay(Action<string> log, Action blocked)
    {
        this.log = log; this.blocked = blocked;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(-32000, -32000, 10, 10);
        tick.Tick += delegate { Step(); };
        tick.Start();
        if (AnyWindow) Sample();
    }
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80 | 0x8; return cp; }   // layered, click-through, no focus, no taskbar, on top
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (Environment.GetEnvironmentVariable("SPOONER_OVERLAY_CAPTURE") != "1") Native.SetWindowDisplayAffinity(Handle, 0x11);   // not on stream
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; }   // WM_NCHITTEST: HTTRANSPARENT - clicks go to the game
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }      // WM_MOUSEACTIVATE: never take focus
        base.WndProc(ref m);
    }

    public static string Field(string json, string key)
    {
        try { var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); object o; return d.TryGetValue(key, out o) && o != null ? o.ToString() : ""; }
        catch { return ""; }
    }
    // { type:'overlay', id, kind: request | invite | medical | fight, title, name, what, place, secs }
    public void ShowNote(string json)
    {
        int secs; int.TryParse(Field(json, "secs"), out secs);
        id = Field(json, "id"); kind = Field(json, "kind");
        title = Cut(Field(json, "title"), 40); info = kind == "refinery" || kind == "rrr"; name = Cut(Field(json, "name"), 32);
        what = Cut(Field(json, "what"), 80); place = Cut(Field(json, "place"), 90);
        if (name == "" && what == "") what = Cut(Field(json, "text"), 120);      // an older page
        start = DateTime.Now; until = start.AddSeconds(Math.Max(3, Math.Min(60, secs <= 0 ? 20 : secs)));
        testing = false; Forget();
    }
    public void Done(string which) { if (which == id) until = DateTime.Now; }
    static string Cut(string s, int n) { s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); return s.Length > n ? s.Substring(0, n) : s; }
    void Forget() { drawnStep = -1; drawnScreen = Rectangle.Empty; }
    void Sample()
    {
        id = "test"; kind = "medical"; title = "MEDICAL BEACON"; name = "xX_AltFours_The_Longest_Xx"; what = "needs medical assistance";
        place = "Stanton - ArcCorp Mining Area 141, near the Lyria orbital station";
        start = DateTime.Now; until = start.AddSeconds(20); Forget();
    }

    // the game's window, if it's in front (and the overlay can show over it)
    IntPtr Game()
    {
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == Handle) return IntPtr.Zero;
        if (!AnyWindow && !testing && Keys.GameInFront() == null) return IntPtr.Zero;
        int st;
        if (Native.SHQueryUserNotificationState(out st) == 0 && st == 3) { blocked(); return IntPtr.Zero; }   // exclusive fullscreen
        return fg;
    }

    // Still: the picture is
    // drawn once per note and then left alone; it fades in, sits still, and fades out over its
    // last 3 seconds - the fade is the countdown. It's put back on top only now and then, and a
    // moment where the game check misses (alt-tab, a loading screen) doesn't hide it.
    IntPtr lastGame = IntPtr.Zero;
    void Step()
    {
        DateTime now = DateTime.Now;
        if (AnyWindow && now > until.AddSeconds(4)) Sample();
        if (testing && now >= until) testing = false;
        bool live = On && id != "" && now < until;
        IntPtr game = live ? Game() : IntPtr.Zero;
        if (game != IntPtr.Zero) { gameSeen = Environment.TickCount; lastGame = game; }
        bool show = live && Environment.TickCount - gameSeen < 700;             // brief misses don't count
        double secsLeft = (until - now).TotalSeconds;
        float target = show ? (float)Math.Min(1.0, Math.Max(0.0, secsLeft / 3.0)) : 0f;   // the last 3 s: fading out
        if (target > alpha) alpha = Math.Min(target, alpha + 0.15f);
        else if (show) alpha = target;                                          // fading with the time left
        else alpha = Math.Max(0f, alpha - 0.10f);
        alpha = (float)Math.Round(alpha * 64) / 64f;                            // no redraw for changes too small to see
        if (alpha <= 0f) { if (Visible) { Hide(); drawnAlpha = -1f; } return; }
        Rectangle scr = Screen.FromHandle(lastGame != IntPtr.Zero ? lastGame : Native.GetForegroundWindow()).Bounds;
        if (face == null || drawnStep != 0 || scr != drawnScreen) { Render(scr); drawnStep = 0; drawnScreen = scr; Push(true); }   // once per note
        else if (Math.Abs(alpha - drawnAlpha) > 0.001f) Push(true);            // fading: the same picture, a new see-through level
        if (!Visible) { Native.ShowWindow(Handle, 4); lastTop = Environment.TickCount; Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }
        else if (Environment.TickCount - lastTop > 5000)
        {
            lastTop = Environment.TickCount;
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);   // stay on top; don't move, size or activate
        }
    }

    internal static string Cond()
    {
        if (condFont != null) return condFont;
        foreach (string f in new[] { "Bahnschrift SemiBold SemiConden", "Bahnschrift SemiCondensed", "Bahnschrift", "Segoe UI Semibold", "Segoe UI" })
        {
            try { using (var t = new Font(f, 10f)) if (string.Equals(t.Name, f, StringComparison.OrdinalIgnoreCase)) return condFont = f; } catch { }
        }
        return condFont = "Segoe UI";
    }

    // Laid out in lines:
    //   MEDICAL BEACON                         ANSWER IN SPOONER SYSTEMS
    //   xX_AltFours_The_Longest_Xx
    //   needs medical assistance
    //   LOCATION  Stanton - ArcCorp Mining Area 141 ... (wraps to two lines)
    void Render(Rectangle b)
    {
        float s = Math.Max(0.8f, Math.Min(2.5f, b.Height / 1080f)) * BannerScale;
        int w = (int)(680 * s);
        Color acc = kind == "medical" ? Color.FromArgb(31, 157, 99) : kind == "fight" ? Color.FromArgb(208, 87, 63) : kind == "refinery" ? Color.FromArgb(69, 226, 155) : kind == "mining" ? Color.FromArgb(215, 154, 43) : kind == "rrr" ? Color.FromArgb(255, 216, 74) : Color.FromArgb(43, 212, 240);
        using (var fTitle = new Font(Cond(), 13f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fHint = new Font(Cond(), 11.5f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fName = new Font(Cond(), 28f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fWhat = new Font(Cond(), 19f * s, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var fLabel = new Font(Cond(), 11.5f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fPlace = new Font(Cond(), 17f * s, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            float padX = 24 * s, padT = 14 * s, tw = w - padX - 18 * s;
            float labelW = 0, placeH = 0;
            var wrap = new StringFormat() { Trimming = StringTrimming.EllipsisWord };
            using (var probe = new Bitmap(1, 1)) using (var pg = Graphics.FromImage(probe))
            {
                pg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                if (place != "")
                {
                    labelW = pg.MeasureString(Spaced("LOCATION"), fLabel).Width + 8 * s;
                    placeH = Math.Min(pg.MeasureString(place, fPlace, (int)(tw - labelW), wrap).Height, fPlace.GetHeight(pg) * 2 + 1);
                }
            }
            float yTitle = padT, yName = yTitle + 20 * s, yWhat = yName + 33 * s, yPlace = yWhat + (what != "" ? 26 * s : 0);
            int h = (int)(yPlace + (place != "" ? placeH + 6 * s : 0) + 16 * s);
            if (face != null) face.Dispose();
            face = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            at = new Point(b.Left + (b.Width - w) / 2, b.Top + (int)(36 * s));
            using (var g = Graphics.FromImage(face))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                float r = 10 * s, pad = 2 * s;
                var box = new RectangleF(pad, pad, w - 2 * pad, h - 2 * pad);
                using (var path = Round(box, r))
                {
                    using (var fill = new SolidBrush(Color.FromArgb(238, 9, 20, 27))) g.FillPath(fill, path);
                    var clip = g.Clip; g.SetClip(path);
                    using (var stripe = new SolidBrush(acc)) g.FillRectangle(stripe, box.Left, box.Top, 7 * s, box.Height);
                    g.Clip = clip;
                    using (var pen = new Pen(Color.FromArgb(230, acc), 1.6f * s)) g.DrawPath(pen, path);
                }
                var one = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
                var right = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter };
                using (var cTitle = new SolidBrush(kind == "medical" || kind == "fight" || kind == "mining" || info ? acc : Color.FromArgb(255, 182, 63)))
                    g.DrawString(Spaced(title), fTitle, cTitle, new RectangleF(padX, yTitle, tw * 0.55f, 18 * s), one);
                using (var cHint = new SolidBrush(Color.FromArgb(143, 190, 205)))
                    g.DrawString(Spaced(info ? "SPOONER SYSTEMS" : "ANSWER IN SPOONER SYSTEMS"), fHint, cHint, new RectangleF(padX + tw * 0.45f, yTitle + 1 * s, tw * 0.55f, 18 * s), right);
                using (var cName = new SolidBrush(Color.FromArgb(246, 250, 252)))
                    g.DrawString(name != "" ? name : what, fName, cName, new RectangleF(padX, yName, tw, 34 * s), one);
                if (name != "" && what != "")
                    using (var cWhat = new SolidBrush(Color.FromArgb(205, 225, 233)))
                        g.DrawString(what, fWhat, cWhat, new RectangleF(padX, yWhat, tw, 24 * s), one);
                if (place != "")
                {
                    using (var cLabel = new SolidBrush(Color.FromArgb(143, 190, 205)))
                        g.DrawString(Spaced("LOCATION"), fLabel, cLabel, new RectangleF(padX, yPlace + 4 * s, labelW, 16 * s), one);
                    using (var cPlace = new SolidBrush(Color.FromArgb(246, 250, 252)))
                        g.DrawString(place, fPlace, cPlace, new RectangleF(padX + labelW, yPlace, tw - labelW, placeH + 2 * s), wrap);
                }
            }
        }
    }
    internal static string Spaced(string t) { return string.Join(" ", (t ?? "").ToUpperInvariant().ToCharArray()); }
    static System.Drawing.Drawing2D.GraphicsPath Round(RectangleF b, float r)
    {
        var p = new System.Drawing.Drawing2D.GraphicsPath(); float d = r * 2;
        p.AddArc(b.Left, b.Top, d, d, 180, 90); p.AddArc(b.Right - d, b.Top, d, d, 270, 90);
        p.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90); p.AddArc(b.Left, b.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    // per-pixel see-through: the picture goes straight to the window
    void Push(bool fresh)
    {
        byte a = (byte)(alpha * 255);
        var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = a, AlphaFormat = 1 };
        var dst = new Native.POINT { X = at.X, Y = at.Y };
        var size = new Native.SIZE { cx = face.Width, cy = face.Height };
        var src = new Native.POINT { X = 0, Y = 0 };
        drawnAlpha = alpha;
        IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hb = face.GetHbitmap(Color.FromArgb(0));
            old = Native.SelectObject(mem, hb);
            Native.UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);   // ULW_ALPHA
        }
        finally
        {
            if (old != IntPtr.Zero) Native.SelectObject(mem, old);
            if (hb != IntPtr.Zero) Native.DeleteObject(hb);
            Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }
}

// ------------------------------------------------------------ the mining scanner
// Reads the RS number your mining scan shows off the screen, so the MINING tab and a label over
// the game say what the rock is (the idea: a tester's add-on, which used Python and Tesseract).
// Off unless switched on (MINING > AUTO-READ). It only looks while Star Citizen is the window in
// front and the page says you're scanning (or the game sends no telemetry to say). It reads with
// Windows' own OCR (Windows.Media.Ocr, part of Windows 10 and 11), so nothing is installed, and
// the picture is read in memory and dropped: nothing is saved and nothing leaves this PC.
// Where: the number sits in a small pill by an orange pin, under the scan screen. Your head, your
// FOV and the ship all move it, so it's searched for on the whole screen, then followed in a small
// box round where it was. A number counts once it reads the same twice in a row, and only next to
// the orange pin (a number in chat is white too).
// Proven 13 Dec on the PTU Golem, moving about and changing FOV: 20 of 22 cockpit frames read, none wrong.
sealed class MiningScanner
{
    public volatile bool Enabled, Wanted;
    public Action<int, Rectangle> Found;            // a number read twice running, and where it is on screen (every read)
    public Action Lost;                             // the number hasn't been seen for a moment
    // MINING > BREAK (15 Dec): the rock's own numbers, off the SCAN RESULTS panel - and that it's gone
    public Action<RockReader.Rock> RockFound; public Action RockLost, RockGone;   // Lost: the alert goes. Gone: BREAK empties too (not while the game just isn't in front: you may be tapping the dash)
    bool rockHeld; void Gone(string why) { if (!rockHeld) return; rockHeld = false; log("mining scanner: the rock's details are gone (" + why + ")"); if (RockGone != null) RockGone(); }
    public int Rocks; RockReader rr; RockReader.Rock rock; Rectangle rockAt = Rectangle.Empty; int rockSame, rockMiss, rockTries, lastRock = Environment.TickCount - 100000;
    string rockWhy = ""; int rockWhyLines;
    // MINING > REFINERY (15 Dec): the refinery terminal's screen, while you stand at it. The page asks (on foot, at a refinery)
    public volatile bool RefWanted;
    public Action<RefineryReader.Look> RefFound;
    RefineryReader fr; bool refOpen; int lastRef = Environment.TickCount - 100000, refMiss, refLines;
    // WHAT IT IS: what the rock is made of and what's in the hold, from the lists under its numbers
    public Action<RockReader.Lists, int> ListsFound;   // and the rock's mass (0: no rock up, only the hold)
    readonly ListVotes lists = new ListVotes(); int lastList = Environment.TickCount - 100000, listLooks;
    readonly Dictionary<string, int> inst = new Dictionary<string, int>();   // its instability, as read each time: drawn over its label, so the commonest counts
    public int Looks, Fulls, Mids; public long Ms;  // for the log: reads, whole-screen searches, middle searches, time spent
    public volatile string Why = "starting";       // why it isn't reading, for the log
    public volatile string AskedWhy = "";           // what the page said when it asked (or stopped asking): the seat and game mode
    // the log (14 Dec, report #45: on, no errors, never a number - and nothing said why): each time it starts or stops
    // looking and why, a line after 30 s of looking with nothing read, and the nearest miss (digits only, never other text)
    string saidWhy = "";
    int spellAt, spellFulls, spellMids, spellLooks, spellReads, spellMs; bool spellSaid30;
    public volatile string Miss = "";               // the nearest miss of the last read with no number
    string spellMiss = "";
    readonly Action<string> log;
    Windows.Media.Ocr.OcrEngine eng;
    Thread th;
    Rectangle box = Rectangle.Empty;                // the number, where it was last read (screen pixels)
    int misses, candidate, candCount, idle, lastFull = Environment.TickCount - 100000, lastMid = Environment.TickCount - 100000;
    uint gamePid; int gamePidAt;
    //
    // the dash's own windows above the game are blanked before every read. Windows hidden from capture (the label
    // beside the number, the game overlay) aren't in the picture anyway, and a window behind the game isn't on screen.
    IntPtr gameWnd;
    Rectangle[] own = new Rectangle[0];
    int ownSaid = -1, ownLines;
    static readonly uint myPid = (uint)Process.GetCurrentProcess().Id;
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out WinRect r);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr h, out uint a);
    struct WinRect { public int L, T, R, B; }
    static readonly System.Text.RegularExpressions.Regex Num =
        new System.Text.RegularExpressions.Regex(@"(?<![\d.,])(\d{1,3})[.,] ?(\d{3})(?![\d.,])");

    public sealed class Hit { public int value; public Rectangle box; public int pin; }

    public MiningScanner(Action<string> log) { this.log = log; }

    public bool Ready()
    {
        if (eng != null) return true;
        try
        {
            eng = Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages();
            if (eng == null)
                foreach (var l in Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages) { eng = Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(l); if (eng != null) break; }
        }
        catch (Exception e) { log("mining scanner: Windows OCR isn't available (" + e.Message + ")"); }
        if (eng == null) log("mining scanner: Windows has no OCR language installed");
        return eng != null;
    }

    public void Start()
    {
        if (th != null) return;
        th = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "mining scanner" };
        th.Start();
    }

    void Run()
    {
        while (!Enabled) Thread.Sleep(500);              // Windows OCR only starts once it's switched on
        if (!Ready()) { Why = "Windows OCR isn't available"; return; }
        while (true)
        {
            try { Step(); }
            catch (Exception e) { log("mining scanner: " + e.Message); Thread.Sleep(2000); }
        }
    }

    void Step()
    {
        Rectangle scr;
        if (Enabled && RefWanted && GameScreen(out scr)) RefStep(scr);
        if (!Enabled || !Wanted || !GameScreen(out scr))
        {
            Why = !Enabled ? "off" : !Wanted ? "not scanning" : "the game isn't in front";
            Said(Why, Rectangle.Empty);
            if (!box.IsEmpty) { box = Rectangle.Empty; candCount = 0; if (Lost != null) Lost(); }
            NoRock(); if (!Enabled || !Wanted) Gone(Why);
            Thread.Sleep(400); return;
        }
        Why = "reading";
        Said(Why, scr);
        own = OwnAbove(gameWnd, scr);
        if (own.Length != ownSaid)
        {
            if ((own.Length > 0 || ownSaid > 0) && ownLines < 100)
            {
                ownLines++;
                log(own.Length > 0 ? "mining scanner: not reading the dash's own window" + (own.Length > 1 ? "s" : "") + " over the game (" + own.Length + ")" : "mining scanner: no dash window over the game now");
            }
            ownSaid = own.Length;
        }
        if (!spellSaid30 && Environment.TickCount - spellAt > 30000 && spellReads == 0)
        {
            spellSaid30 = true;
            log("mining scanner: 30 s looking, no number read yet (" + Spell() + ")");
        }
        int t0 = Environment.TickCount;
        Hit h = null;
        if (!box.IsEmpty) { h = Look(Around(box, scr), 3f); Looks++; spellLooks++; }
        // the middle first: the scan number sits just
        // above the crosshair on the rock you're aiming at (every scan seen so far: 50% across, 39% down), so that part - a
        // quarter of the screen, read in about a third of the time - every 0.6 s (0.9 s once nothing has been seen for a
        // while), and the whole screen, for a number off to one side, every 3 s (6 s). It was the whole screen every 1.5 s (4 s).
        float sc = Math.Max(1f, Math.Min(2.5f, 2880f / scr.Height));   // the digits ~25 px tall, whatever the screen
        if (h == null && Environment.TickCount - lastMid > (idle > 30 ? 900 : 600))
        {
            lastMid = Environment.TickCount; Mids++; spellMids++;
            h = Look(Middle(scr), sc);
        }
        if (h == null && Environment.TickCount - lastFull > (idle > 30 ? 6000 : 3000))
        {
            lastFull = Environment.TickCount; Fulls++; spellFulls++;
            h = Look(scr, sc);
        }
        Ms += Environment.TickCount - t0; spellMs += Environment.TickCount - t0;
        RockStep(scr);
        if (h == null && Miss != "") spellMiss = Miss;
        if (h != null)
        {
            if (candCount >= 1 && h.value == candidate) spellReads++;
            box = h.box; misses = 0; idle = 0;
            if (h.value == candidate) candCount++; else { candidate = h.value; candCount = 1; }
            if (candCount >= 2 && Found != null) Found(h.value, h.box);
            Thread.Sleep(candCount >= 2 ? 300 : 60);   // read once: the second read, to be sure, straight after (was 300 ms)
        }
        else
        {
            if (!box.IsEmpty && ++misses >= 4) { box = Rectangle.Empty; candCount = 0; if (Lost != null) Lost(); }
            if (box.IsEmpty) idle++;
            Thread.Sleep(200);
        }
    }

    // the SCAN RESULTS panel: searched for where it has always been (right of the middle), every fourth time on the whole
    // screen (another ship's could be anywhere), then followed. The same numbers twice running before anyone hears of them
    void RockStep(Rectangle scr)
    {
        int since = Environment.TickCount - lastRock;
        if (since < (rockAt.IsEmpty ? (idle > 30 ? 2500 : 1500) : 450)) return;
        lastRock = Environment.TickCount;
        if (rr == null) rr = new RockReader(Ocr);
        Rectangle a = !rockAt.IsEmpty ? Rectangle.Intersect(Rectangle.FromLTRB(rockAt.Left - rockAt.Width / 2, rockAt.Top - rockAt.Width / 2, rockAt.Right + rockAt.Width, rockAt.Top + rockAt.Width * 3 / 2), scr)
            : ++rockTries % 4 == 0 ? scr : new Rectangle(scr.Left + (int)(scr.Width * .45), scr.Top + (int)(scr.Height * .12), (int)(scr.Width * .55), (int)(scr.Height * .76));
        // following a rock already sure of: its lists too, out of the same picture. Every look until each number has been read
        // the same twice, then every 2.5 s (the hold fills up)
        bool want = rockSame >= 2 && Environment.TickCount - lastList > (lists.Done || listLooks > 12 ? 2500 : 0);
        Rectangle tall = want ? Rectangle.Intersect(Rectangle.FromLTRB(a.Left, a.Top, a.Right, rockAt.Top + rockAt.Width * 4), scr) : a;
        if (tall.Height < a.Height) tall = a;
        using (var bmp = Grab(tall))
        {
            if (bmp == null) { Took(null); return; }
            RockReader.Rock k;
            if (tall == a) k = rr.Read(bmp, a.Location, scr.Height);
            else using (var part = bmp.Clone(new Rectangle(a.Left - tall.Left, a.Top - tall.Top, a.Width, a.Height), bmp.PixelFormat)) k = rr.Read(part, a.Location, scr.Height);
            Rectangle hold = k == null && rockAt.IsEmpty ? rr.Cargo : Rectangle.Empty;
            if (k != null && k.Same(rock)) ModeStep(scr, k.head);
            Took(k);
            if (k != null && want && rockSame >= 2)
            {
                lastList = Environment.TickCount; listLooks++;
                var h = k.head; h.Offset(-tall.Left, -tall.Top);
                if (lists.Add(rr.V5 ? rr.ReadLists5(bmp, h, rock.mass) : rr.ReadLists(bmp, h, true, rock.mass), true) && ListsFound != null) ListsFound(lists.Best(true), rock.mass);
            }
            else if (!hold.IsEmpty && Environment.TickCount - lastList > 1400)   // not aiming at a rock: the hold is still on screen
            {
                lastList = Environment.TickCount;
                var L = rr.ReadLists(bmp, hold, false, 0);
                if (L.used != "" && lists.Add(L, false) && ListsFound != null) ListsFound(lists.Best(false), 0);
            }
        }
    }
    // Fracture Mode or Extraction Mode. The game writes it above the
    // crosshair, level with the panel's title and 3.7 of its widths to the left. Not read: what it last said, for 15 s
    bool extract; int modeAt = Environment.TickCount - 100000, modeLook = Environment.TickCount - 100000;
    void ModeStep(Rectangle scr, Rectangle head)
    {
        if (Environment.TickCount - modeLook < 800) return;
        modeLook = Environment.TickCount; int w = head.Width;
        var a = Rectangle.Intersect(new Rectangle(head.Left - (int)(w * 5.2f), head.Top - (int)(w * .4f), (int)(w * 3.1f), (int)(w * .9f)), scr);
        int m; using (var bmp = Grab(a)) m = bmp == null ? 0 : rr.Mode(bmp, w);
        if (m != 0) { if (extract != (m == 2)) log("mining scanner: " + (m == 2 ? "extraction mode, no break alerts" : "fracture mode")); extract = m == 2; modeAt = Environment.TickCount; }
        else if (Environment.TickCount - modeAt > 15000) extract = false;
    }
    // what one look at the panel gave (null: nothing, or not sure)
    void Took(RockReader.Rock k)
    {
        if (k == null)
        {
            if (rr != null && rr.Why.StartsWith("panel") && rr.Why != rockWhy && rockWhyLines < 60) { rockWhyLines++; rockWhy = rr.Why; log("mining scanner: " + rr.Why); }
            if ((!rockAt.IsEmpty || rockHeld) && ++rockMiss >= (rockAt.IsEmpty ? 3 : 5)) { NoRock(); Gone("not on screen"); }
            return;
        }
        rockAt = k.head; rockMiss = 0;
        if (!k.Same(rock)) { if (rock == null || rock.mass != k.mass) { lists.NewRock(); listLooks = 0; } rock = k; rockSame = 1; inst.Clear(); } else rockSame++;
        if (k.name.Length > rock.name.Length) rock.name = k.name;
        if (k.inst >= 0)
        {
            string i = k.inst.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); int n; inst.TryGetValue(i, out n); inst[i] = n + 1;
            int best = 1; rock.inst = -1;
            foreach (var e in inst) if (e.Value > best) { best = e.Value; rock.inst = double.Parse(e.Key, System.Globalization.CultureInfo.InvariantCulture); }
        }
        else if (rockSame == 1) rock.inst = -1;
        rock.head = k.head;
        if (rockSame == 2) { Rocks++; rockWhy = ""; }
        if (rockSame >= 2) rockHeld = true;
        if (rockSame >= 2 && RockFound != null) RockFound(new RockReader.Rock { mass = rock.mass, res = rock.res, side = rock.side, inst = rock.inst, name = rock.name, head = rock.head, extract = extract });
    }
    void NoRock()
    {
        if (rockAt.IsEmpty) return;
        rockAt = Rectangle.Empty; rock = null; rockSame = rockMiss = 0; lists.NewRock(); listLooks = 0;
        if (RockLost != null) RockLost();
    }
    // The refinery terminal. Its title is all that's looked for (the top middle of the screen, every 1.5 s); with it up, the
    // orders on it, every 1.5 s until it's gone. The page wants two looks that agree before it adds one
    void RefStep(Rectangle scr)
    {
        if (Environment.TickCount - lastRef < 1500) return;
        lastRef = Environment.TickCount;
        if (fr == null) fr = new RefineryReader(Ocr);
        own = OwnAbove(gameWnd, scr); ownSaid = own.Length;
        if (!refOpen)
        {
            using (var top = Grab(RefineryReader.TitleArea(scr))) if (top == null || !fr.Open(top, scr.Height)) return;
            refOpen = true; refMiss = 0;
            if (refLines++ < 60) log("refinery terminal: open");
        }
        using (var bmp = Grab(scr))
        {
            var l = bmp == null ? null : fr.Read(bmp);
            if (l == null) { if (++refMiss >= 2) { refOpen = false; if (refLines++ < 60) log("refinery terminal: gone"); } return; }
            refMiss = 0;
            if (RefFound != null) RefFound(l);
        }
        lastRef = Environment.TickCount;
    }
    // a whole screen's picture -> the terminal on it, or null. Public for testing on screenshots
    public RefineryReader.Look ReadRefinery(Bitmap bmp) { if (fr == null) fr = new RefineryReader(Ocr); return fr.Read(bmp); }
    public bool RefineryOpen(Bitmap screen)
    {
        if (fr == null) fr = new RefineryReader(Ocr);
        using (var top = screen.Clone(RefineryReader.TitleArea(new Rectangle(0, 0, screen.Width, screen.Height)), screen.PixelFormat)) return fr.Open(top, screen.Height);
    }
    Windows.Media.Ocr.OcrResult Ocr(byte[] o8, int W, int H)
    {
        using (var sb = Windows.Graphics.Imaging.SoftwareBitmap.CreateCopyFromBuffer(
            Windows.Security.Cryptography.CryptographicBuffer.CreateFromByteArray(o8), Windows.Graphics.Imaging.BitmapPixelFormat.Gray8, W, H))
            return Wait(eng.RecognizeAsync(sb));
    }
    // a picture of (part of) the SCAN RESULTS panel's screen -> the rock. Public for testing on screenshots
    public RockReader.Rock ReadRock(Bitmap bmp, Point origin, int screenH) { if (rr == null) rr = new RockReader(Ocr); return rr.Read(bmp, origin, screenH); }

    // a line in the log each time it starts or stops looking (switching on and off is logged by the app)
    void Said(string why, Rectangle scr)
    {
        if (why == saidWhy) return;
        string was = saidWhy; saidWhy = why;
        if (was == "reading")
            log("mining scanner: stopped looking - " + (why == "not scanning" && AskedWhy != "" ? AskedWhy : why) + " (" + Spell() + ")");
        if (why == "reading")
        {
            spellAt = Environment.TickCount; spellFulls = spellMids = spellLooks = spellReads = spellMs = 0; spellSaid30 = false; spellMiss = ""; Miss = "";
            log("mining scanner: looking at the game's screen, " + scr.Width + "x" + scr.Height + (AskedWhy != "" ? " (" + AskedWhy + ")" : ""));
        }
        else if (why == "not scanning" && was != "off" && was != "reading")
            log("mining scanner: not looking - " + (AskedWhy != "" ? AskedWhy : "the app says you're not scanning"));
    }

    string Spell()
    {
        int secs = (Environment.TickCount - spellAt) / 1000, n = spellFulls + spellMids + spellLooks;
        return secs + " s, " + spellFulls + " screen searches, " + spellMids + " middle searches, " + spellLooks + " follow-up reads, " + (n > 0 ? spellMs / n : 0) + " ms each"
            + (spellReads > 0 ? ", numbers read" : ", nothing read") + (spellReads == 0 && spellMiss != "" ? "; nearest miss: " + spellMiss : "");
    }

    // the screen Star Citizen is on, if it's the window in front
    bool GameScreen(out Rectangle scr)
    {
        scr = Rectangle.Empty;
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        uint pid; Native.GetWindowThreadProcessId(fg, out pid);
        if (pid != gamePid || Environment.TickCount - gamePidAt > 10000)
        {
            bool sc = false;
            try { using (var p = Process.GetProcessById((int)pid)) sc = string.Equals(p.ProcessName, "StarCitizen", StringComparison.OrdinalIgnoreCase); } catch { }
            if (!sc) { gamePid = 0; return false; }
            gamePid = pid; gamePidAt = Environment.TickCount;
        }
        gameWnd = fg;
        scr = Screen.FromHandle(fg).Bounds;
        return true;
    }

    // this app's windows above the game (top to bottom, stopping at the game) that a screen grab can see, on its screen
    static Rectangle[] OwnAbove(IntPtr game, Rectangle scr)
    {
        var list = new List<Rectangle>(); bool found = false;
        EnumWindows((h, l) =>
        {
            if (h == game) { found = true; return false; }
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            if (pid != myPid || !IsWindowVisible(h) || IsIconic(h)) return true;
            uint aff; if (GetWindowDisplayAffinity(h, out aff) && aff != 0) return true;
            WinRect r; if (!GetWindowRect(h, out r)) return true;
            var b = Rectangle.Intersect(Rectangle.FromLTRB(r.L, r.T, r.R, r.B), scr);
            if (b.Width > 0 && b.Height > 0) list.Add(b);
            return true;
        }, IntPtr.Zero);
        return found ? list.ToArray() : new Rectangle[0];
    }

    // MINING > REPORT A SCANNER PROBLEM:
    // the game's screen as it is now, the dash's own windows over it blacked out like every scanner read, at most
    // 1920 wide, as a JPEG. what: "front" (the game was the window in front), "behind" (another window may cover it),
    // or why there's no picture. Asked for only by a tap, and the page shows it before anything is sent.
    public static byte[] Shot(out string what, out int w, out int h)
    {
        w = h = 0; what = "";
        IntPtr wnd = IntPtr.Zero, fg = Native.GetForegroundWindow();
        if (fg != IntPtr.Zero)
        {
            uint pid; Native.GetWindowThreadProcessId(fg, out pid);
            try { using (var p = Process.GetProcessById((int)pid)) if (string.Equals(p.ProcessName, "StarCitizen", StringComparison.OrdinalIgnoreCase)) wnd = fg; } catch { }
        }
        bool front = wnd != IntPtr.Zero;
        if (!front)
            foreach (var p in Process.GetProcessesByName("StarCitizen"))
                using (p) { try { if (wnd == IntPtr.Zero && p.MainWindowHandle != IntPtr.Zero) wnd = p.MainWindowHandle; } catch { } }
        if (wnd == IntPtr.Zero) { what = "Star Citizen isn't running"; return null; }
        if (IsIconic(wnd)) { what = "Star Citizen is minimised"; return null; }
        Rectangle scr = Screen.FromHandle(wnd).Bounds;
        Rectangle[] mine = OwnAbove(wnd, scr);
        using (var bmp = new Bitmap(scr.Width, scr.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(scr.Left, scr.Top, 0, 0, scr.Size, CopyPixelOperation.SourceCopy);
                foreach (var o in mine) g.FillRectangle(Brushes.Black, o.Left - scr.Left, o.Top - scr.Top, o.Width, o.Height);
            }
            float k = Math.Min(1f, 1920f / scr.Width);
            w = Math.Max(1, (int)(scr.Width * k)); h = Math.Max(1, (int)(scr.Height * k));
            using (var small = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bmp, 0, 0, w, h);
                }
                System.Drawing.Imaging.ImageCodecInfo jpeg = null;
                foreach (var c in System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders()) if (c.MimeType == "image/jpeg") jpeg = c;
                using (var ep = new System.Drawing.Imaging.EncoderParameters(1))
                using (var ms = new MemoryStream())
                {
                    ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 82L);
                    small.Save(ms, jpeg, ep);
                    what = front ? "front" : "behind";
                    return ms.ToArray();
                }
            }
        }
    }

    // the middle of the screen: 30-70% across, 15-75% down (around the crosshair, with room above it)
    static Rectangle Middle(Rectangle scr)
    {
        return new Rectangle(scr.Left + (int)(scr.Width * 0.3), scr.Top + (int)(scr.Height * 0.15), (int)(scr.Width * 0.4), (int)(scr.Height * 0.6));
    }

    static Rectangle Around(Rectangle b, Rectangle scr)
    {
        int h = Math.Max(10, b.Height);
        var r = Rectangle.FromLTRB(b.Left - 8 * h, b.Top - 5 * h, b.Right + 8 * h, b.Bottom + 5 * h);   // head bob and turning, between reads
        return Rectangle.Intersect(r, scr);
    }

    Hit Look(Rectangle a, float s) { using (var bmp = Grab(a)) return bmp == null ? null : Read(bmp, a.Location, s); }
    // that part of the screen, as a picture in memory
    public Func<Rectangle, Bitmap> Picture = null;         // for testing: a screenshot in place of the screen
    Bitmap Grab(Rectangle a)
    {
        if (Picture != null) return Picture(a);
        if (a.Width < 8 || a.Height < 8) return null;
        var bmp = new Bitmap(a.Width, a.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(a.Left, a.Top, 0, 0, a.Size, CopyPixelOperation.SourceCopy);
                foreach (var o in own)       // the dash's own windows over the game: blanked, never read
                {
                    var c = Rectangle.Intersect(o, a);
                    if (c.Width > 0 && c.Height > 0) g.FillRectangle(Brushes.Black, c.Left - a.Left, c.Top - a.Top, c.Width, c.Height);
                }
            }
            return bmp;
        }
        catch { bmp.Dispose(); throw; }
    }

    // A picture of (part of) the screen -> the scan number in it, if there is one. Public for testing on screenshots.
    public Hit Read(Bitmap bmp, Point origin, float s)
    {
        int w = bmp.Width, h = bmp.Height;
        var lk = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var px = new byte[lk.Stride * h];
        Marshal.Copy(lk.Scan0, px, 0, px.Length);
        int stride = lk.Stride;
        bmp.UnlockBits(lk);
        // white text: the darkest of the three colours is high (orange and blue HUD drop out)
        var lo = new byte[w * h];
        for (int y = 0; y < h; y++) { int r = y * stride, o = y * w; for (int x = 0; x < w; x++, r += 4) { byte b0 = px[r], g0 = px[r + 1], r0 = px[r + 2]; lo[o + x] = b0 < g0 ? (b0 < r0 ? b0 : r0) : (g0 < r0 ? g0 : r0); } }
        // scaled up (smooth), then black text on white
        int W = Math.Max(1, (int)(w * s)), H = Math.Max(1, (int)(h * s));
        var o8 = new byte[W * H];
        for (int Y = 0; Y < H; Y++)
        {
            float fy = (Y + 0.5f) / s - 0.5f; int y0 = (int)Math.Floor(fy); float wy = fy - y0;
            int ya = Math.Max(0, Math.Min(h - 1, y0)), yb = Math.Max(0, Math.Min(h - 1, y0 + 1));
            int ra = ya * w, rb = yb * w, ro = Y * W;
            for (int X = 0; X < W; X++)
            {
                float fx = (X + 0.5f) / s - 0.5f; int x0 = (int)Math.Floor(fx); float wx = fx - x0;
                int xa = Math.Max(0, Math.Min(w - 1, x0)), xb = Math.Max(0, Math.Min(w - 1, x0 + 1));
                float v = (lo[ra + xa] * (1 - wx) + lo[ra + xb] * wx) * (1 - wy) + (lo[rb + xa] * (1 - wx) + lo[rb + xb] * wx) * wy;
                o8[ro + X] = v > 125 ? (byte)0 : (byte)255;
            }
        }
        Windows.Media.Ocr.OcrResult res = Ocr(o8, W, H);
        Hit best = null;
        string miss = "", digits = ""; int digitsScore = 0;
        foreach (var line in res.Lines)
        {
            // the line's words, and where each starts in its text
            var words = new List<Windows.Media.Ocr.OcrWord>(line.Words);
            var at = new List<int>(); var sbT = new System.Text.StringBuilder();
            foreach (var wd in words) { if (sbT.Length > 0) sbT.Append(' '); at.Add(sbT.Length); sbT.Append(wd.Text); }
            string text = sbT.ToString();
            foreach (var wd in words)                // digits that aren't a scan number: only the digits and their separators
            {
                var d = new System.Text.StringBuilder(); int nd = 0;
                foreach (char ch in wd.Text) { if (ch >= '0' && ch <= '9') { d.Append(ch); nd++; } else if (ch == ',' || ch == '.') d.Append(ch); }
                int score = nd + (d.Length > nd ? 2 : 0);   // the most number-like: more digits, a separator
                if (nd >= 3 && d.Length <= 12 && score > digitsScore) { digits = d.ToString(); digitsScore = score; }
            }
            foreach (System.Text.RegularExpressions.Match m in Num.Matches(text))
            {
                int v = int.Parse(m.Groups[1].Value + m.Groups[2].Value);
                if (v < 1000) continue;
                float l = float.MaxValue, t = float.MaxValue, r = float.MinValue, b = float.MinValue;
                for (int i = 0; i < words.Count; i++)
                {
                    int ws = at[i], we = ws + words[i].Text.Length;
                    if (we <= m.Index || ws >= m.Index + m.Length) continue;
                    var br = words[i].BoundingRect;
                    l = Math.Min(l, (float)br.X); t = Math.Min(t, (float)br.Y); r = Math.Max(r, (float)(br.X + br.Width)); b = Math.Max(b, (float)(br.Y + br.Height));
                }
                if (l == float.MaxValue) continue;
                var local = Rectangle.FromLTRB((int)(l / s), (int)(t / s), (int)Math.Ceiling(r / s), (int)Math.Ceiling(b / s));
                int pin = Pin(px, stride, w, h, local);
                if (pin >= 6 && Before(lo, w, h, local)) { miss = m.Value + " with more just left of it"; continue; }
                if (pin < 6 && miss == "") miss = m.Value + " with no orange pin beside it (" + pin + " orange px; most orange colour there " + Orangest(px, stride, w, h, local) + ")";
                if (pin < 6 || (best != null && best.pin >= pin)) continue;
                best = new Hit { value = v, pin = pin, box = new Rectangle(local.X + origin.X, local.Y + origin.Y, local.Width, local.Height) };
            }
        }
        // read by the OCR: the shapes have the last word if they fit a narrow face well (16,364 read as 6,364)
        { var p = ByPin(px, stride, w, h, origin, lo, s, best == null); if (best == null || (p != null && NarrowFit > .78f && Math.Abs(p.box.Y - best.box.Y) < 2 * p.box.Height)) best = p ?? best; }
        Miss = best != null ? "" : miss != "" ? miss : digits != "" ? "digits " + digits + " (not a scan number)" : "";
        return best;
    }

    // Argo ships (MOLE) draw the scan number in a narrow face that the OCR mostly misses in a big picture (testers' MOLEs, reports
    // #45, #52, #53 and two screenshots, 15 Dec). So the pin is looked for first, and what's right of it is
    // read by the shapes of its digits
    Hit ByPin(byte[] px, int stride, int w, int h, Point origin, byte[] lo, float s, bool tryOcr)
    {
        var or = new bool[w * h]; var found = new List<int[]>();
        for (int y = 0; y < h; y++) for (int x = 0, i = y * stride; x < w; x++, i += 4) { int B = px[i], G = px[i + 1], R = px[i + 2]; or[y * w + x] = R > 150 && G > 40 && G < 215 && B < 125 && R - B > 85; }
        var stack = new Stack<int>(); int near = s < 1.6f ? 3 : 2;   // the drop and its foot don't quite touch
        for (int i0 = 0; i0 < or.Length; i0++)
        {
            if (!or[i0]) continue;
            int l = w, r = 0, t = h, b = 0, n = 0; var part = new List<int>(); stack.Push(i0); or[i0] = false;
            while (stack.Count > 0)
            {
                int q = stack.Pop(), x = q % w, y = q / w; n++; if (part.Count < 4000) part.Add(q); l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y);
                for (int dy = -near; dy <= near; dy++) for (int dx = -near; dx <= near; dx++) { int xx = x + dx, yy = y + dy; if (xx >= 0 && xx < w && yy >= 0 && yy < h && or[yy * w + xx]) { or[yy * w + xx] = false; stack.Push(yy * w + xx); } }
            }
            int pw = r - l + 1, ph = b - t + 1;       // the pin: 15 x 18 at 1440p, a drop on a wide foot
            if (ph < 9 || ph > 60 || pw < ph * .65f || pw > ph * 1.25f || n < pw * ph * .3f || n > pw * ph * .85f) continue;
            int low = 0, mid = 0; foreach (int q in part) { int y = q / w; if (y > b - ph * .3f) low++; else if (y > t + ph * .45f && y < t + ph * .7f) mid++; }
            if (low < mid * 1.2f) continue;
            // what's beside it: as tall as the pin and a bit, up to six digits and a comma long
            int x0 = r + 2, x1 = Math.Min(w, r + (int)(ph * 3.2f)), y0 = Math.Max(0, t - ph / 10), y1 = Math.Min(h, b + 1 + ph / 10), cw = x1 - x0, ch = y1 - y0; if (cw < ph || ch < 8) continue;
            int top = 0, lit = 0, ink = x1; for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) top = Math.Max(top, lo[y * w + x]);
            if (top < 110) continue;
            for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) if (lo[y * w + x] > top / 2) { lit++; if (x < ink && y > y0 + ch / 4 && y < y1 - ch / 4) ink = x; }
            if (lit < ph || lit > cw * ch * .6f) continue;
            found.Add(new[] { l, t, r, ph, n, top });
        }
        // the most pin-sized first: 13 in a thousand of the screen's height
        float want = 37.4f / s; found.RemoveAll(p => p[3] < want * .62f || p[3] > want * 1.75f); found.Sort((p, q) => Math.Abs(Math.Log(p[3] / want)).CompareTo(Math.Abs(Math.Log(q[3] / want))));
        for (int i = 0; i < found.Count && i < 8; i++)
        {
            int l = found[i][0], t = found[i][1], r = found[i][2], ph = found[i][3], n = found[i][4], top = found[i][5], x0 = r + 2, b1 = t + ph - 1;
            int v = Narrow(lo, w, h, r + 1, t, ph, top);
            if (v == 0 && tryOcr && i < 2 && NarrowFit < .74f) v = Enlarged(lo, w, x0, t, r, b1, ph, top);
            if (v > 0) return new Hit { value = v, pin = n, box = new Rectangle(x0 + origin.X, t + ph / 4 + origin.Y, (int)(ph * 1.6f), ph / 2) };
        }
        return null;
    }

    // Argo's digits (Barlow Condensed SemiBold, the game's fonts_en.gfx), 12 x 22 with the digit 18 tall, and how wide each is
    static readonly string[] ArgoGlyphs = {
        "0AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABZM74981cAAAAAACS////////gwAAADP///mTl/n//jAAAIn//3MAAHb//4kAAK7//zUAADX//64AAK///zAAADD//68AAK///zAAADD//68AAK///zAAADD//68AAK///zAAADD//68AAK///zAAADD//68AAK///zAAADD//68AAK///zAAADD//68AAK///zAAADD//68AAK7//zUAADX//64AAIn//3MAAHb//4kAADP///mTl/n//jAAAACS////////gwAAAAAAXcb498VUAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAA",
        "1AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABFe1v785AAAAAAAc3v////9QAAAAAAAo//////9QAAAAAAASmGW4//9QAAAAAAAAAACf//9QAAAAAAAAAACf//9QAAAAAAAAAACf//9QAAAAAAAAAACf//9QAAAAAAAAAACf//9QAAAAAAAAAACf//9QAAAAAAAAAACf//9QAAAAAAAAAACf//9QAAAAAAAAAACf//9QAAAAAAAAAACf//9QAAAAAAAAAACf//9QAAAAAAAAAACf//9QAAAAAAAAAACf//9QAAAAAAAAAABxv785AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
        "2AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQLXm6LFDAAAAAABv/v/////+XAAAABn2//6xvv//8RMAAHb//54AAcT//1UAAJr//2QAAIb//3AAAIzv71QAAKD//2gAAAAAAAAAAuL//0EAAAAAAAAAUP//6gYAAAAAAAAG2v//dgAAAAAAAAB6///dCQAAAAAAACz5//0/AAAAAAAABdD//5EAAAAAAAAAjf//zQcAAAAAAABI/v/1KgAAAAAAABzr//9oAAAAAAAAAIn///7Pz8/Pz6EAAI///////////88AAGW/v7+/v7+/v5UAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
        "3AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAE2/v7+/v7+/vzkAAHD//////////1AAAFC/v7+/0f///0kAAAAAAAAArv//vgMAAAAAAABs///rGwAAAAAAADD3//5PAAAAAAAADNf//5cAAAAAAAAASf7///iaBwAAAAAAAHOur///hAAAAAAAAAAAAMD/8wcAAAAAAAAAAIf//zgAAAAAAAAAAHj//1cAAHW/vzkAAHn//2AAAJX//2IAAIb//1AAAH///54AAMP//ysAADD///6vu///2gEAAACV///////8TQAAAAAAXL3o4q0+AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
        "4AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAJ+/vzQAAAAAAAAAI///9wwAAAAAAAAAeP//sgAAAAAAAAAAzP//XQAAAAAAAAAj///6EQAAAAAAAAB2//+3AAAAAAAAAADH//9kAAAAAAAAAB7+//wWAKPf3yUAAHP//7wAAL///zAAAMf//2wAAL///zAAIP7//4pwcN7//4wmUP////////////9gUP////////////9gDDAwMDAwMM7//1gOAAAAAAAAAL///zAAAAAAAAAAAL///zAAAAAAAAAAAL///zAAAAAAAAAAAIu/vx8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
        "5AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEW/v7+/v7+/v0UAAGD//////////2AAAGD//+rPz8/Pz0oAAGD//48AAAAAAAAAAGD//48AAAAAAAAAAGD//48AAAAAAAAAAGD//48AJiIBAAAAAGD//7TN///XMAAAAGD/////////4wkAAGD///uAcvD//1YAAEjPz4IAAID//4EAAAAAAAAAAFL//6MAAAAAAAAAAEX//64AAE3f34kAAFX//5wAADn//9kDAJP//4EAAAfm///Dqv3//0AAAABc/P//////pQAAAAAAQazh6cJqAwAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
        "6AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQrbj6cFOAAAAAABc/v//////agAAAA3y///Rxv//8xIAAE///9QEAsX//1oAAGD//5QAAIX//3AAAGD//48AADJwcCoAAGD//487bE8JAAAAAGD//+z////iNAAAAGD////59f//4gkAAGD//+seBrj//1sAAGD//5sAAFv//4oAAGD//4cAAEH//6YAAGD//4AAAED//68AAFP//5EAAE3//6QAADD//9IBAIr//4sAAALb//+2lvv//0kAAABK/P//////qwAAAAAAPajg6sVqAgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
        "7AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAFq/v7+/v7+/v3IAAID//////////58AAID//M/Pz+r//5wAAH//7QAAALv//2kAAAwgGQAAC/j//yAAAAAAAAAATv//1gAAAAAAAAAAlP//jQAAAAAAAAAA3f//RwAAAAAAAAAn///1CAAAAAAAAABw//+zAAAAAAAAAAC4//9sAAAAAAAAAAr3//8iAAAAAAAAAEz//9gAAAAAAAAAAJL//48AAAAAAAAAANv//0kAAAAAAAAAJP//9gkAAAAAAAAAbv//tgAAAAAAAAAAer+/VAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
        "8AAAAAAAAAAAAAAAAAAAAAAAGBQAAAAAAAAAAYtX//9BbAAAAAACC////////ewAAABn7//6Rlf7/9hUAAGX//6gAAKn//2QAAH3//2QAAGn//30AAHD//2gAAGn//28AADX//68AALD//zEAAAC7//6jo///sQAAAAAT6P/////lEAAAAACd///Mz///oQAAACT+/8UCAsr//iMAAGP//3EAAHj//2UAAH3//2AAAGD//30AAHD//28AAG7//3UAAEL//64AALL//0AAAAjk//+rrv//3gQAAABK+v/////5QwAAAAAAMqbi4KYyAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
        "9AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAGdMnq3qM1AAAAAAK8///////5PQAAAFn///iXwf//zQAAAJv//3kAA9v//yAAALb//zsAAKD//0IAAL///zAAAJL//1AAALn//zYAAJn//1AAAJ7//1AAAKz//1AAAGv//7MGI/P//1AAABDr///0+////1AAAAA+6P///vD//1AAAAAADFNwOZ///1AAADJwcCsAAJ///1AAAID//3UAAKT//1AAAGr//7gACuD//zoAACH8///D1v//6QQAAAB7///////6TgAAAAAAVLrq4aM4AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" };
    static readonly float[] ArgoWide = { .623f, .38f, .588f, .59f, .636f, .592f, .594f, .542f, .6f, .586f };
    static readonly float[][] Argo = Array.ConvertAll(ArgoGlyphs, g => Array.ConvertAll(Convert.FromBase64String(g.Substring(1)), b => (float)b));
    // another face: what's right of the pin through the OCR on its own, large, a few ways. Three have to give the same number, two more than any other
    int Enlarged(byte[] lo, int w, int x0, int t, int r, int b, int ph, int top)
    {
        int h = lo.Length / w, x1 = Math.Min(w, r + (int)(ph * 3.6f)), y0 = Math.Max(0, t - ph / 10), y1 = Math.Min(h - 1, b + 1 + ph / 10), cw = x1 - x0, ch = y1 - y0; if (cw < ph || ch < 8) return 0;
        int ink = x1; for (int x = x0; x < x1 && ink == x1; x++) { int c = 0; for (int y = y0 + ch / 4; y < y1 - ch / 4; y++) if (lo[y * w + x] > top / 2) c++; if (c >= 2) ink = x; }
        var votes = new Dictionary<int, int>(); int won = 0, most = 0, next = 0;
        for (int go = 0; go < 8 && (most < 3 || most - next < 2); go++)
        {
            if (go == 4 && most == 0) break;
            float tall = go % 2 == 0 ? 48f : 34f, sy = tall / (ph * .55f), sx = sy * new[] { 1f, 1.25f, 1.1f, .9f }[go / 2]; bool soft = go % 4 >= 2; int pad = (int)tall;
            int W = (int)(cw * sx) + 2 * pad, H = (int)(ch * sy) + 2 * pad; var o = new byte[W * H]; for (int i = 0; i < o.Length; i++) o[i] = 255;
            for (int Y = pad; Y < H - pad; Y++) for (int X = pad; X < W - pad; X++)
            {
                float fx = Math.Max(0, Math.Min(cw - 1.001f, (X - pad + .5f) / sx - .5f)), fy = Math.Max(0, Math.Min(ch - 1.001f, (Y - pad + .5f) / sy - .5f)); int xa = (int)fx, ya = (int)fy; float wx = fx - xa, wy = fy - ya; int k = (y0 + ya) * w + x0 + xa, xn = x0 + xa + 1 < w ? 1 : 0;
                float v = (lo[k] * (1 - wx) + lo[k + xn] * wx) * (1 - wy) + (lo[k + w] * (1 - wx) + lo[k + w + xn] * wx) * wy;
                o[Y * W + X] = soft ? (byte)(255 - Math.Max(0, Math.Min(255, (v - top * .25f) / (top * .6f) * 255))) : v > top * .5f ? (byte)0 : (byte)255;
            }
            var res = Ocr(o, W, H); var m = Num.Match(res.Text); if (!m.Success) continue;
            float from = float.MaxValue; foreach (var ln in res.Lines) foreach (var wd in ln.Words) from = Math.Min(from, (float)wd.BoundingRect.X);
            if (from - pad - (ink - x0) * sx > tall * .35f) continue;      // it begins further along than the number does
            int v1 = int.Parse(m.Groups[1].Value + m.Groups[2].Value), n; if (v1 < 1000) continue;
            votes.TryGetValue(v1, out n); votes[v1] = n + 1; most = next = 0;
            foreach (var e in votes) if (e.Value > most) { next = most; most = e.Value; won = e.Key; } else next = Math.Max(next, e.Value);
        }
        return most >= 3 && most - next >= 2 ? won : 0;
    }

    public float NarrowFit;                         // how well its digits fitted that face
    public string NarrowSaid = "";                  // what it made of the last one, for testing
    // the number right of a pin this tall, by the shapes of its digits: each has its own width, and there's a comma before the last
    // three. The run of digits that fits best, if it fits well, no digit could as well be another, and nothing is left over beside it
    int Narrow(byte[] lo, int w, int h, int x0, int t, int ph, int top)
    {
        const float SURE1 = .015f; const int TH = 18, GW = 12, GH = 22, YR = 3; float bestAll = 0, partly = 0; int won = 0; string said = "nothing";
        foreach (float f in new[] { .57f, .54f, .6f })
        {
            if (f != .57f && Math.Max(bestAll, partly) < .55f) break;       // nothing like a number at the likeliest size
            float k = ph * f / TH, cy = t + ph * .5f + ph * .055f; int W = (int)(Math.Min(w - 1 - x0, ph * 3.2f) / k), H = GH + 2 * YR; if (W < 30) continue;
            var a = new float[W * H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                float fx = Math.Max(0, Math.Min(w - 1.001f, x0 + (x + .5f) * k - .5f)), fy = Math.Max(0, Math.Min(h - 1.001f, cy + (y + .5f - H / 2f) * k - .5f)); int xa = (int)fx, ya = (int)fy; float wx = fx - xa, wy = fy - ya; int i = ya * w + xa;
                int xn = xa + 1 < w ? 1 : 0, yn = ya + 1 < h ? w : 0;
                a[y * W + x] = (lo[i] * (1 - wx) + lo[i + xn] * wx) * (1 - wy) + (lo[i + yn] * (1 - wx) + lo[i + yn + xn] * wx) * wy;
            }
            // the shapes as soft as this screen draws them
            float sg = Math.Max(.35f, (1 / k - 1) * .42f); int sn = (int)Math.Ceiling(sg * 2.5f); var T = new float[10][];
            for (int d = 0; d < 10; d++)
            {
                T[d] = new float[GW * GH];
                for (int y = 0; y < GH; y++) for (int x = 0; x < GW; x++) { float p = 0, q = 0; for (int j = -sn; j <= sn; j++) for (int i = -sn; i <= sn; i++) { float e = (float)Math.Exp(-(i * i + j * j) / (2 * sg * sg)); q += e; if (y + j >= 0 && y + j < GH && x + i >= 0 && x + i < GW) p += e * Argo[d][(y + j) * GW + x + i]; } T[d][y * GW + x] = p / q; }
            }
            for (int dy = 0; dy <= 2 * YR; dy++)
            {
                var fit = new float[10, W];          // how well each digit fits with its middle here
                for (int d = 0; d < 10; d++) { int c = (int)Math.Ceiling(ArgoWide[d] * TH / 2); for (int x = 0; x < W; x++)
                {
                    float sf = 0, sff = 0, st = 0, stt = 0, s = 0; int n = 0;
                    for (int i = -c; i < c; i++) { int gx = x + i; if (gx < 0 || gx >= W || GW / 2 + i < 0 || GW / 2 + i >= GW) continue; for (int y = 0; y < GH; y++) { float u = a[(y + dy) * W + gx], v = T[d][y * GW + GW / 2 + i]; sf += u; sff += u * u; st += v; stt += v * v; s += u * v; n++; } }
                    float vf = sff - sf * sf / Math.Max(1, n), vt = stt - st * st / Math.Max(1, n); fit[d, x] = n < GH * 4 || vf < n * top * top * .004f || vt < 1 ? -1 : (s - sf * st / n) / (float)Math.Sqrt(vf * vt);
                } }
                for (int len = 4; len <= 6; len++)
                {
                    var sc = new float[len, W, 10]; var from = new int[len, W, 10];
                    for (int x = 0; x < W; x++) for (int d = 0; d < 10; d++) sc[0, x, d] = fit[d, x];
                    for (int i = 1; i < len; i++) for (int x = 0; x < W; x++) for (int d = 0; d < 10; d++)
                    {
                        float m = -99; int mf = 0;
                        for (int d0 = 0; d0 < 10; d0++) { int mid = (int)Math.Round((ArgoWide[d] + ArgoWide[d0]) * TH / 2 + (i == len - 3 ? .276f * TH : 0)); for (int j = -1; j <= 1; j++) { int xb = x - mid + j; if (xb < 0) continue; float v = sc[i - 1, xb, d0]; if (v > m) { m = v; mf = xb * 10 + d0; } } }
                        sc[i, x, d] = m + fit[d, x]; from[i, x, d] = mf;
                    }
                    float b = 0; int bx = 0, bd = 0; for (int x = 0; x < W; x++) for (int d = 0; d < 10; d++) if (sc[len - 1, x, d] > b) { b = sc[len - 1, x, d]; bx = x; bd = d; }
                    b /= len; if (b <= bestAll || b < .5f) continue;
                    int val = 0, mul = 1, lx = bx, ld = bd, rx = bx, rd = bd; float least = 1, sure = 1; string txt = "";
                    for (int i = len - 1, x = bx, d = bd; i >= 0; i--)
                    {
                        val += d * mul; mul *= 10; least = Math.Min(least, fit[d, x]); txt = d + txt; lx = x; ld = d;
                        for (int d2 = 0; d2 < 10; d2++) if (d2 != d) for (int j = -2; j <= 2; j++) if (x + j >= 0 && x + j < W) sure = Math.Min(sure, fit[d, x] - fit[d2, x + j]);
                        int p = from[i, x, d]; x = p / 10; d = p % 10;
                    }
                    // anything beside it that's as tall as a digit's half: it was cut short
                    int L = (int)(lx - ArgoWide[ld] * TH / 2) - 1, R = (int)(rx + ArgoWide[rd] * TH / 2) + 1; bool extra = false;
                    for (int x = Math.Max(0, L - 8); x < Math.Min(W, R + 9); x++) { if (x >= L && x <= R) continue; int n = 0; for (int y = YR + 2; y < YR + 2 + TH; y++) if (a[y * W + x] > top * .55f) n++; if (n >= 8) extra = true; }
                    if (extra) { if (bestAll == 0) said = txt + " with more beside it"; partly = Math.Max(partly, b); continue; }
                    bestAll = b; won = least > .7f && sure > SURE1 && val >= 1000 && txt[0] != '0' ? val : 0;
                    said = txt + " fit " + b.ToString("0.00") + " least " + least.ToString("0.00") + " sure " + sure.ToString("0.000");
                }
            }
        }
        NarrowSaid = said; NarrowFit = bestAll; return won;
    }

    // the most orange pixel where the pin should be, as R,G,B: if HDR or a colour filter moves it, this says where to
    static string Orangest(byte[] px, int stride, int w, int h, Rectangle n)
    {
        int bh = Math.Max(6, n.Height);
        int x0 = Math.Max(0, n.Left - 2 * bh), x1 = Math.Max(0, n.Left - 1), y0 = Math.Max(0, n.Top - bh / 2), y1 = Math.Min(h - 1, n.Bottom + bh / 2);
        int best = int.MinValue; string rgb = "none";
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1 && x < w; x++)
            {
                int i = y * stride + x * 4; int B = px[i], G = px[i + 1], R = px[i + 2];
                if (R - B > best) { best = R - B; rgb = R + "," + G + "," + B; }
            }
        return rgb;
    }

    // something white and half as tall as a digit just left of the number: a first 1 the OCR left out (16,364 read as 6,364)
    static bool Before(byte[] lo, int w, int h, Rectangle n)
    {
        int y0 = Math.Max(0, n.Top), y1 = Math.Min(h, n.Bottom), tall = Math.Max(6, n.Height);
        for (int x = Math.Max(0, n.Left - (int)(tall * .55f)); x < n.Left - 1; x++) { int c = 0; for (int y = y0; y < y1; y++) if (lo[y * w + x] > 115) c++; if (c >= tall * .5f) return true; }
        return false;
    }

    // orange pixels just left of the number: the scan's pin icon
    static int Pin(byte[] px, int stride, int w, int h, Rectangle n)
    {
        int bh = Math.Max(6, n.Height);
        int x0 = Math.Max(0, n.Left - 2 * bh), x1 = Math.Max(0, n.Left - 1), y0 = Math.Max(0, n.Top - bh / 2), y1 = Math.Min(h - 1, n.Bottom + bh / 2);
        int c = 0;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1 && x < w; x++)
            {
                int i = y * stride + x * 4; int B = px[i], G = px[i + 1], R = px[i + 2];
                if (R > 170 && G > 90 && G < 215 && B < 110 && R - B > 100) c++;
            }
        return c;
    }

    static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
    {
        using (var done = new ManualResetEvent(false))
        {
            op.Completed = delegate { done.Set(); };
            if (!done.WaitOne(5000)) throw new TimeoutException("OCR took too long");
            return op.GetResults();
        }
    }
}

// The lists, read again and again, into one answer. The rock's: each number counts once it has been read the same twice (the
// commonest if they differ), and "?" until then. The hold's changes as it fills, so two looks running have to agree.
sealed class ListVotes
{
    readonly Dictionary<string, Dictionary<string, int>> votes = new Dictionary<string, Dictionary<string, int>>();
    string[] was; string[] hold;                    // the hold: used, then name, quality, amount for each row
    string said = ""; int saidAt;
    public bool Done;                               // every one of the rock's numbers is sure
    public void NewRock() { votes.Clear(); Done = false; }
    static bool Blank(string s) { return s == "" || s == "?"; }
    void Vote(string k, string v) { if (Blank(v)) return; Dictionary<string, int> d; if (!votes.TryGetValue(k, out d)) votes[k] = d = new Dictionary<string, int>(); int n; d.TryGetValue(v, out n); d[v] = n + 1; }
    string Top(string k, int least)
    {
        Dictionary<string, int> d; string b = "?"; int n = least - 1; if (!votes.TryGetValue(k, out d)) return b;
        foreach (var e in d) if (e.Value > n) { n = e.Value; b = e.Key; }
        return b;
    }
    // How big the hold is: the same from one look to the next, so it's the size read most often, never the latest one. Old looks fade,
    // so another ship's hold takes over
    readonly Dictionary<string, float> caps = new Dictionary<string, float>();
    string cap = "";
    string Cap(string used)
    {
        string b = ""; float n = 1.5f, v; foreach (var e in caps) if (e.Value > n && Val(e.Key) >= Val(used)) { n = e.Value; b = e.Key; }
        if (b != cap && cap != "" && Val(cap) >= Val(used) && caps.TryGetValue(cap, out v) && v * 1.5f > n) b = cap;      // near enough a tie: the one it had
        if (b != "") cap = b;
        return b;
    }
    // the sizes a hold can be: Golem 2 pods of 16 or 20, Prospector and Hyun up to 4 of 8 or 15, MOLE up to 8 of 12 or 15
    // (cargo_shipmining_pod_*.json, 4.x files, 15 Dec; run again if a patch adds a mining ship or a pod)
    public static readonly HashSet<string> Sizes = AllSizes();
    static HashSet<string> AllSizes()
    {
        var s = new HashSet<string>();
        foreach (var p in new[] { new[] { 2, 16, 20 }, new[] { 4, 8, 15 }, new[] { 8, 12, 15 } })
            for (int a = 0; a <= p[0]; a++) for (int b = 0; a + b <= p[0]; b++) if (a + b > 0) s.Add((a * p[1] + b * p[2]) + ".00");
        return s;
    }
    static double Val(string s) { double d; return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) ? d : -1; }
    // the total against the rows under it (the game lists the top five): it can't be less than they come to, and with fewer
    // than five it's the same
    public static bool Adds(RockReader.Lists L)
    {
        double used = Val(L.used), sum = 0; if (used < 0) return false; if (L.cargo == "") return true;
        var rows = L.cargo.Split('|'); bool all = true;
        foreach (var r in rows) { double v = Val(r.Split(',')[2]); if (v < 0) all = false; else sum += v; }
        return used > sum - .06 && (!all || rows.Length >= 5 || used < sum + .06);
    }
    static string[] Cells(RockReader.Lists L) { return (L.used + (L.cargo == "" ? "" : "," + L.cargo.Replace('|', ','))).Split(','); }
    // two looks at the hold as one, or null if they don't agree (names are the page's to sort out)
    static string[] Both(string[] a, string[] b)
    {
        if (a == null || a.Length != b.Length) return null;
        var o = new string[a.Length];
        for (int i = 0; i < a.Length; i++)
        {
            if (i >= 1 && (i - 1) % 3 == 0) { o[i] = b[i].Length >= a[i].Length ? b[i] : a[i]; continue; }
            if (!Blank(a[i]) && !Blank(b[i]) && a[i] != b[i]) return null;
            o[i] = Blank(b[i]) ? a[i] : b[i];
        }
        return o;
    }
    // true: there's something new to say (or it's 15 s since it was said)
    public bool Add(RockReader.Lists L, bool rock)
    {
        if (rock && L.comp != "")
        {
            var rows = L.comp.Split('|'); Vote("scu", L.scu); Vote("rows", rows.Length.ToString());
            for (int i = 0; i < rows.Length; i++) { var c = rows[i].Split(','); for (int j = 0; j < 3; j++) Vote(rows.Length + "." + i + "." + j, c[j]); }
            string b = Best(true).comp; Done = b != "" && Best(true).scu != "?" && b.IndexOf('?') < 0;
        }
        if (L.used != "" && !Adds(L)) L.used = "";
        if (L.used != "" && Val(L.cap) >= Val(L.used))
        {
            foreach (var k in new List<string>(caps.Keys)) caps[k] *= .97f;
            float n; caps.TryGetValue(L.cap, out n); caps[L.cap] = n + (Sizes.Contains(L.cap) ? 1 : .1f);       // a size no ship has: only if nothing else is ever read
        }
        var now = Cells(L); var both = Both(was, now); was = now;
        if (both != null && !Blank(both[0])) hold = Both(hold, both) ?? both;
        var B = Best(rock); string s = B.scu + ";" + B.comp + ";" + B.used + ";" + B.cap + ";" + B.cargo;
        if (B.comp == "" && B.used == "") return false;
        if (s == said && Environment.TickCount - saidAt < 15000) return false;
        said = s; saidAt = Environment.TickCount; return true;
    }
    public RockReader.Lists Best(bool rock)
    {
        var L = new RockReader.Lists(); int n;
        if (rock && int.TryParse(Top("rows", 2), out n))
        {
            L.scu = Top("scu", 2);
            for (int i = 0; i < n; i++) L.comp += (i > 0 ? "|" : "") + Top(n + "." + i + ".0", 2) + "," + Top(n + "." + i + ".1", 1).Replace("?", "") + "," + Top(n + "." + i + ".2", 2);
        }
        if (hold != null)
        {
            L.cap = Cap(hold[0]); if (L.cap == "") return L;
            L.used = hold[0];
            for (int i = 1; i + 2 < hold.Length; i += 3) L.cargo += (i > 1 ? "|" : "") + hold[i] + "," + (hold[i + 1] == "" ? "?" : hold[i + 1]) + "," + (hold[i + 2] == "" ? "?" : hold[i + 2]);
        }
        return L;
    }
}

// ------------------------------------------------------------ the refinery terminal
// Reads the REFINEMENT CENTER screen: the station, and for each order that's PROCESSING its number, TIME REMAINING and what's
// in it. Once over the whole screen to find the title and the cards, then each card again, enlarged: its small figures only
// read well at that size (four screenshots at 2160, 1440 and 1080 lines, 15 Dec). A card's layout is always the same, so a
// figure's column and row come from where it is, measured in the card's own height (PROCESSING down to TIME REMAINING).
// Nothing else on the screen is kept: not the balance, not the name.
sealed class RefineryReader
{
    public sealed class Order { public int no; public string time = "", rows = ""; }       // rows: LETTERS,quality,yield,to do,done|...
    public sealed class Look { public string place = "", why = ""; public List<Order> orders = new List<Order>(); }
    struct Word { public string t; public float x, y, w, h; public float Mid { get { return x + w / 2; } } public float Low { get { return y + h / 2; } } }
    readonly Func<byte[], int, int, Windows.Media.Ocr.OcrResult> ocr;
    public RefineryReader(Func<byte[], int, int, Windows.Media.Ocr.OcrResult> ocr) { this.ocr = ocr; }
    public static Rectangle TitleArea(Rectangle scr) { return new Rectangle(scr.Left + (int)(scr.Width * .25), scr.Top, (int)(scr.Width * .5), (int)(scr.Height * .36)); }

    // part of a picture, scaled, its greys turned round (the terminal is light on dark) and stretched -> its lines of words, in the
    // whole picture's own pixels
    List<List<Word>> Lines(Bitmap bmp, RectangleF a, float s)
    {
        a = RectangleF.Intersect(a, new RectangleF(0, 0, bmp.Width, bmp.Height));
        int W = (int)(a.Width * s), H = (int)(a.Height * s);
        var all = new List<List<Word>>(); if (W < 60 || H < 40) return all;
        int max = (int)Windows.Media.Ocr.OcrEngine.MaxImageDimension; if (Math.Max(W, H) > max) { float k = max / (float)Math.Max(W, H); s *= k; W = (int)(a.Width * s); H = (int)(a.Height * s); }
        var o8 = new byte[W * H]; var hist = new int[256];
        using (var big = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(big))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(bmp, new Rectangle(0, 0, W, H), a, GraphicsUnit.Pixel);
            }
            var lk = big.LockBits(new Rectangle(0, 0, W, H), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var px = new byte[lk.Stride * H]; Marshal.Copy(lk.Scan0, px, 0, px.Length); int st = lk.Stride; big.UnlockBits(lk);
            for (int y = 0; y < H; y++) for (int x = 0, i = y * st; x < W; x++, i += 4) { byte v = (byte)((px[i + 2] * 77 + px[i + 1] * 151 + px[i] * 28) >> 8); o8[y * W + x] = v; hist[v]++; }
        }
        int cut = W * H / 100, lo = 0, hi = 255; for (int n = hist[0]; n < cut && lo < 254; n += hist[++lo]) { } for (int n = hist[255]; n < cut && hi > lo + 1; n += hist[--hi]) { }
        for (int i = 0; i < o8.Length; i++) { int v = (o8[i] - lo) * 255 / (hi - lo); o8[i] = (byte)(255 - (v < 0 ? 0 : v > 255 ? 255 : v)); }
        foreach (var line in ocr(o8, W, H).Lines)
        {
            var l = new List<Word>();
            foreach (var w in line.Words) l.Add(new Word { t = w.Text, x = a.X + (float)w.BoundingRect.X / s, y = a.Y + (float)w.BoundingRect.Y / s, w = (float)w.BoundingRect.Width / s, h = (float)w.BoundingRect.Height / s });
            if (l.Count > 0) all.Add(l);
        }
        return all;
    }
    static string Letters(string s) { var b = new System.Text.StringBuilder(); foreach (char c in s.ToUpperInvariant()) if (c >= 'A' && c <= 'Z') b.Append(c); return b.ToString(); }
    static string Join(List<Word> l) { var b = new System.Text.StringBuilder(); foreach (var w in l) b.Append(w.t); return Letters(b.ToString()); }
    static int Apart(string a, string b)
    {
        var p = new int[b.Length + 1]; for (int j = 0; j <= b.Length; j++) p[j] = j;
        for (int i = 1; i <= a.Length; i++) { int d = p[0]; p[0] = i; for (int j = 1; j <= b.Length; j++) { int x = p[j]; p[j] = Math.Min(Math.Min(p[j], p[j - 1]) + 1, d + (a[i - 1] == b[j - 1] ? 0 : 1)); d = x; } }
        return p[b.Length];
    }
    static bool Is(string s, string want, int off) { return Math.Abs(s.Length - want.Length) <= off && Apart(s, want) <= off; }
    static bool Title(List<List<Word>> lines, out Word at)
    {
        at = new Word();
        foreach (var l in lines) if (Is(Join(l), "REFINEMENTCENTER", 4)) { at = l[0]; at.w = l[l.Count - 1].x + l[l.Count - 1].w - l[0].x; return true; }
        return false;
    }
    public bool Open(Bitmap top, int screenH) { Word t; return Title(Lines(top, new RectangleF(0, 0, top.Width, top.Height), Math.Min(1f, 900f / screenH)), out t); }

    public Look Read(Bitmap bmp)
    {
        var lines = Lines(bmp, new RectangleF(0, 0, bmp.Width, bmp.Height), Math.Min(1.35f, 1440f / bmp.Height));
        Word title; if (!Title(lines, out title)) return null;
        var L = new Look(); Cards(bmp, lines, title, L);
        // no order on it, or its small print is too soft to read at that size (report #54, 15 Dec: 1920x1080, the terminal found for
        // minutes and no order ever read; the same as a 1080p game drawn at 720p and enlarged): the size that last worked, or one
        // bigger size each look
        if (L.orders.Count == 0)
        {
            float s = more > 0 ? more : More[tries++ % More.Length]; var big = Lines(bmp, new RectangleF(0, 0, bmp.Width, bmp.Height), s * 1080f / bmp.Height);
            string why = L.why; Cards(bmp, big, title, L); more = L.orders.Count > 0 ? s : 0; if (L.orders.Count == 0) L.why = why + "; larger: " + L.why;
        }
        // the station: the big letters on the title's own line, left of it (the panel leans a little, so near enough)
        float best = title.h * 3;
        foreach (var l in lines)
        {
            float off = Math.Abs(l[0].Low - title.Low), end = l[l.Count - 1].x + l[l.Count - 1].w;
            if (end > title.x - title.h || l[0].h < title.h * .5f || off >= best || Join(l).Length < 4 || Join(l).Contains("REFINERYSYS") || Is(Letters(l[0].t), "REFINERY", 1)) continue;
            best = off; var b = new System.Text.StringBuilder();
            foreach (var w in l) { if (b.Length > 0) b.Append(' '); foreach (char c in w.t) if (c < 128 && (char.IsLetterOrDigit(c) || c == '-')) b.Append(c); }
            L.place = b.Length > 60 ? b.ToString(0, 60) : b.ToString();
        }
        return L;
    }
    static readonly float[] More = { 2f, 2.7f, 3.4f }; float more; int tries;
    // TIME REMAINING in a line: where it starts. The small TIME goes first on a soft screen; REMAINING alone says where it would be
    static bool Left(List<Word> l, out Word time)
    {
        time = new Word();
        for (int i = 0; i < l.Count; i++)
        {
            if (!Is(Letters(l[i].t), "REMAINING", 2)) continue;
            if (i > 0 && l[i].x - l[i - 1].x < l[i].w && Letters(l[i - 1].t).Length >= 2) { time = l[i - 1]; return true; }
            time = l[i]; time.x -= l[i].w * .54f; return true;
        }
        return false;
    }
    void Cards(Bitmap bmp, List<List<Word>> lines, Word title, Look L)
    {
        int times = 0, heads = 0, unread = 0; foreach (var m in lines) foreach (var w in m) if (Is(Letters(w.t), "PROCESSING", 2)) heads++;
        foreach (var l in lines)
        {
            Word time, head = new Word(); if (!Left(l, out time)) continue; bool any = false; times++;
            // its card's heading: the PROCESSING furthest up, straight above
            foreach (var m in lines) foreach (var w in m)
            {
                // above its left edge (Levski), or over on the card's right (Ruin Station, report #54). The next card is .76 along
                float D = time.Low - w.Low, u = (w.x - time.x) / Math.Max(1, D);
                if (Is(Letters(w.t), "PROCESSING", 2) && w.y < time.y - title.h * 6 && u > -.12f && u < .6f && (!any || w.y < head.y)) { head = w; any = true; }
            }
            if (!any || L.orders.Count >= 6) continue;
            var o = Both(Card(bmp, time, head, 1900f), Card(bmp, time, head, 2500f)) ?? Both(Card(bmp, time, head, 1500f), Card(bmp, time, head, 3100f)); if (o != null) L.orders.Add(o); else unread++;
        }
        L.why = times + " x TIME REMAINING, " + heads + " x PROCESSING" + (unread > 0 ? ", " + unread + " found but its time not read" : "");
    }
    // where things are on a card: across from TIME REMAINING's left edge and down from PROCESSING, as shares of its height
    static readonly float[] Cols = { .387f, .481f, .575f, .667f };              // quality, yield, to do, done: the middle of each
    const float ROW0 = .187f, ROW = .0875f; const int ROWS = 7;
    // a card read at two sizes, as one: what either saw, and nothing where they differ
    static Order Both(Order a, Order b)
    {
        if (a == null || b == null) return a ?? b;
        if (a.no == 0) a.no = b.no; else if (b.no != 0 && b.no != a.no) a.no = 0;
        var x = a.rows.Split('|'); var y = b.rows.Split('|');
        if (x.Length != y.Length) { if (y.Length > x.Length) a.rows = b.rows; return a; }
        for (int i = 0; i < x.Length; i++)
        {
            var p = x[i].Split(','); var q = y[i].Split(','); if (p.Length != 5 || q.Length != 5) continue;
            for (int k = 1; k < 5; k++) if (p[k] == "") p[k] = q[k]; else if (q[k] != "" && q[k] != p[k]) p[k] = "";
            if (q[0].Length > p[0].Length) p[0] = q[0];
            x[i] = string.Join(",", p);
        }
        a.rows = string.Join("|", x); return a;
    }
    Order Card(Bitmap bmp, Word time, Word head, float size)
    {
        float D = time.Low - head.Low; if (D < 100) return null;
        var lines = Lines(bmp, new RectangleF(time.x - D * .03f, head.y - D * .06f, D * .78f, D * 1.2f), size / D);
        // the two marks again, at this size
        Word t2 = new Word(), h2 = new Word(); bool gotT = false, gotH = false; var tw = new List<Word>();
        foreach (var l in lines)
        {
            string j = Join(l);
            if (j.StartsWith("TIMEREM") || Is(j, "TIMEREMAINING", 3)) { t2 = l[0]; gotT = true; }
            else if (!gotT && Math.Abs(l[0].Low - time.Low) < D * .06f && Left(l, out t2)) gotT = true;
            if (!gotH) foreach (var w in l) if (Is(Letters(w.t), "PROCESSING", 2) && Math.Abs(w.Low - head.Low) < D * .05f) { h2 = w; gotH = true; break; }
        }
        if (!gotT || !gotH) return null;
        float x0 = t2.x, y0 = h2.Low, d = t2.Low - h2.Low; if (d < 100) return null;
        // it leans: the top a little to the right. And the first row is a set way under the columns' names, wherever those are
        // (Levski .118 down, Ruin Station .150)
        float lean = (h2.x - .008f * d - t2.x) / d, row0 = ROW0; bool right = lean > .2f;
        foreach (var l in lines) foreach (var w in l)
        {
            float v = (w.Low - y0) / d, u = (w.x - x0) / d; string j = Letters(w.t);
            if (right && v > .02f && v < .2f && Math.Abs(u) < .08f && (Is(j, "WORK", 1) || Is(j, "MATERIALS", 3))) { lean = u / (1 - v); right = false; }
            if (v > .08f && v < .168f && (Is(j, "MATERIALS", 2) || Is(j, "YIELDED", 2) || Is(j, "QUALITY", 2) || Is(j, "DONE", 1))) row0 = v + .0585f;
        }
        if (right) lean = .02f;
        var o = new Order(); var name = new string[ROWS]; var num = new string[ROWS, 4];
        // WORK ORDER 1: beside PROCESSING, or on a line of its own under it
        foreach (var l in lines) for (int i = 1; i < l.Count; i++)
        {
            if (!Is(Letters(l[i - 1].t), "ORDER", 1) || l[i].Low - y0 > d * .1f || l[i].Low - y0 < -d * .05f) continue;
            int n; string one = l[i].t == "i" || l[i].t == "l" || l[i].t == "I" || l[i].t == "|" ? "1" : Digits(l[i].t); if (int.TryParse(one, out n) && n > 0 && n < 100) o.no = n;
        }
        foreach (var l in lines) foreach (var w in l)
        {
            float v = (w.Low - y0) / d, u = (w.Mid - x0) / d - lean * (1 - v);
            if (Math.Abs(v) < .035f && u > .5f && u < .75f) { int n; if (int.TryParse(Digits(w.t), out n) && n > 0 && n < 100) o.no = n; continue; }
            if (v > .965f && v < 1.09f && u > .38f) { tw.Add(w); continue; }
            float r = (v - row0) / ROW; int i = (int)Math.Round(r);
            if (i < 0 || i >= ROWS || Math.Abs(r - i) > .36f || v > .78f) continue;
            string dg = Digits(w.t); int c = -1; for (int k = 0; k < 4; k++) if (Math.Abs(u - Cols[k]) < .042f) c = k;
            if (c >= 0 && dg != "") { num[i, c] = dg.Length > 7 ? "" : dg; continue; }
            if (u < .36f && Letters(w.t).Length >= 2) name[i] = (name[i] ?? "") + Letters(w.t);
        }
        tw.Sort((p, q) => p.x.CompareTo(q.x)); var b = new System.Text.StringBuilder();
        foreach (var w in tw) { if (b.Length > 0) b.Append(' '); foreach (char c in w.t) if (c < 128 && (char.IsLetterOrDigit(c) || c == '-' || c == '|')) b.Append(c); }
        o.time = b.Length > 20 ? "" : b.ToString(); if (o.time == "") return null;
        for (int i = 0; i < ROWS; i++)
        {
            if (name[i] == null || name[i].Length < 3) continue;
            o.rows += (o.rows == "" ? "" : "|") + (name[i].Length > 40 ? name[i].Substring(0, 40) : name[i]);
            for (int k = 0; k < 4; k++) o.rows += "," + num[i, k];
        }
        return o;
    }
    // a figure as Windows read it: a few letters stand for digits (s2B is 528), any other letter and it isn't one
    static string Digits(string s)
    {
        var b = new System.Text.StringBuilder(); int real = 0;
        foreach (char c in s)
        {
            if (c >= '0' && c <= '9') { b.Append(c); real++; continue; }
            int i = "oOQDlI|sSBzZg".IndexOf(c);
            if (i >= 0) b.Append("0000111558229"[i]); else if (char.IsLetter(c)) return "";
        }
        return real > 0 ? b.ToString() : "";
    }
}

// ------------------------------------------------------------ the rock panel
// Reads the game's SCAN RESULTS panel - mass, resistance, instability - for MINING > BREAK. Windows' OCR finds
// the panel by its title, which reads well; the numbers don't (on Drake ships they're drawn over the ends of their own
// labels), so those are matched digit by digit against the game's own digits (Glyphs, from five Golem
// screenshots, 15 Dec). What the sky adds is taken off first, and
// the labels are orange where the numbers are white, red or green, so colour drops them.
// White = the rock's own number; red or green = the laser you have out is already counted in it.
sealed class RockReader
{
    public sealed class Rock
    {
        public bool extract;                        // the ship is in Extraction Mode: pulling pieces in, not breaking
        public int mass, res = -1, side;            // side: the resistance's colour - 0 white, 1 red (worse), -1 green (better)
        public double inst = -1; public string name = ""; public Rectangle head; public float score, sure, tint; public int looks = 1;   // tint: how much redder than green the resistance is; looks: how many of the two gave these numbers
        public bool Same(Rock o) { return o != null && o.mass == mass && o.res == res && o.side == side; }
    }
    const int HW = 260;                             // the panel's title is scaled to this many pixels wide; everything is measured in it
    const int GW = 15, GH = 21;                     // one digit's box at that scale
    const float SURE = .02f;                        // how far ahead of the next likeliest digit each one must be (60 test pictures, 15 Dec: 54 read, none wrong)
    static readonly string[] Glyphs = {
        "0AQEIFyg0PD46LRwPCAQCAgspU3qWo6WhjGY4FAYFCSxmn8be5uXj1bKBRBQEHmWu2+fp5+jq69/EhzYIPJrS6OXRws7h6eTesmEaTbfk6NKfibDW5OPnzYg0UsDp47dsYqrc5OTq2p9CUsXs365qccDn6OXn2qdGUcbr3LKDltTt6ePk2ahGU8Xs4MGpvd/p493g16dDU8Ts5c/F1uLc0NXg16hCUcLp5t3c5uLDr8nj3a9HT8Pm4uLl6tWZgbrl5LNITsXo4+Tm4bluY7Xn4rJJTMXs5ePk1JdPXbrr369JRLjo6OLhy5FkgMnt3qQ9Mpra7Ojl2Lakut3rzoUnHGy65erq5dra5OjdrloQCDh+udbg39vd3NCubygCAhQ5aJKnq6uro41jKgcAAAQQIjxMU1VSSDUaBAAA",
        "1AQABDCItMDExKxwIAwMCAQAGMnKXoqCdj2QnCQQDAQAQVLfe5ODf1Z1ACwMCAAAQXMPm6Ofq57dRDgMDAQEKOoWkutjo579VDwMDAQICES5Hdr3h5cBZEgQEAQAAAgsSRKjf5L9YEQYGAAABAQEFN6Pj6cFXDwUFAAAAAQIENaLi6cRaEQQHAQAAAQEDMqLh6MVcEgUFAgEAAAACM6Li6cVcEgUDAQEBAQADMqHh6cZcEQQEAQAAAQECL57h6MdbEQQDAQAAAQECLpzg6MVbEgQDAAABAgMELZvf6cZdEQMDAQABAgUFLZrg6shdDwICAAAAAgUGKpjg6sdbDwICAQAAAQQFKJTg68RbEQMDAgAAAAEDIn7M3rFQDwICAgAAAAAAEk2NoHUtBgABAQAAAAAABRkyOigNAQAC",
        "2AgECCxwqMDMwKBgJAwIDAgIVQnGUpKaikGs3EwUDAhVUmcba4uHf17yGQhIECD6c2Ojn4d7g4uDHiDQIFWG/5OPOsKayyuLfuWQVEkyXtqZ2TUNbldTiz4MfBx8/VEghCgkjdMnj1Y0lBAgNEg8IBxE4jNPl04slBQQFBQcSKlSRx+HhyXYbBAYIFCxViLbY5efWpksNBQgcT4q71d/m5NSnXRsHBRlbpdTm5t3Rt4hOGggGDUaj2eXh1LiJUygMAwQGHnLL5ODFlVwtEAcEBQYHKYnY59WYUCMRDQsLCgkIK47b6dOXW0VCQ0M+MRwMLJDb6d/ErKSnq6ujh0kUKIzY6Ofh3dze4+Tdw3IZH3rJ3t/d3dvc3t7YwnQYEUqFnJ+fnp2eoJ+XgEYNBhYrNzk6OTc4Ojo0JQ8D",
        "3BggLFiUuMjMvJxkKBAEBBhAoU3+bpKSbiGQ1EQUDDzNxqczf4+Hd07iHRREEI2q64enl39zg5d/FhjIJOpPV6NzBqae40+Lbs1oWLXSnsJRmR0hqqtriyXUiDidBSzgaCxA1jNPj0YIoAwgQFRUTEx5ElNXk04EnAwQHDCNKZnWOudzjy3AbBAQJFUiaztjc4uPgu1gQBAUJGFaz5Ofm6efgsksMAwUHEkKTwcnP3ubhuVgSBAQGCx5IaXuQu9ziyXQhBggLDg8XHydCiczg0YUuECM6Py8ZEBMtecji14wzI12WqIlWOThRk9Lm2YkwMYTI4NW7pqOwyuPny3AfJXK/5+7q4+Ll6ejXokcPCzKBwtrf3Nrc3NCpYh0DBA0wYYOTmZqZkHlQIQcBAwQIFCQxOT06MiEQBAEB",
        "4CQcIBwUCBBElMTAiDAIBCgcHBwUGFUF0i4RhMAwCCAgGBggSPYnF2s+iVhQDBgkHBg4udMPq7+bAbRsDCQkJCSBdrt/t7uTEcxsECwoHE0GR1Obp6ePGdBsECQoKKXbG6ejk5uLFdR4FCQkaVKvi6trS4OHEdB8FCBI8itDm3LWz3ePGdB8FCiZrwOXhvoGV3+fLeB8GGEuk5ujUmFaH4OfNfSMGNoTO7uPDglOQ3+PPizUNXbnn7OHAmYy34+HUrGkvcszq6ufa09bh6OTi2K9bds3m5+Tf4OPm5eHh4MJqYa7M0MrIztXe5OHg16xVLFdwdG9qb4Oy3+TWrGYlChMbHBkWGS1/1uTLgS0HBgUHBwYHCRdsz+PCbx0BAwMHCQcGBQ1AiqaEQhACAwIFBwQFBgkZLjUpEwQB",
        "5AAsfLTU1NDMzNDAjDgQBCz12lJ6hn56fn5JxOg0BHnXB3uPp6Obn6N67axoBJYzR4uPg19jZ2dW7ZRkDKZLW5t/IpqChoJuAPQsCLZTY5MuIRDM0My8iCwMDK5XY4cZ5MhwaFQ0GAwQDKZHU4NOgaVdQQioTBQYFKI/U5ODPs6umnIdVHAYGJYXR5uXj2tzf3c+fVRgGH3DD3d/d2Nnh5OPRlToJEDh3io2SiYykyeLlu1wRBAgWHB8fGyJJmdflyHAaAwQDAgQEAgMYeNPm0n4fBhs1PSoQBAgggNXm1H0iF0yOooZXPjpXpNrjynAdKHPG4tfAsqq32Ofjvl4UG12y3urs6ubn6uXTlTkIBCVtrtDa2tvZ1MKeUBEDAwgfS3mRnqGajXFCEgIDBAIDCxkpMzUwJRYGAAEC",
        "6BAcJEiQzOTg0KBMIBQYDBwooXo+nsrCpmGwzDAUDCyZysdXi5+bj2b6EPxIGF2K33eXi3tzh5eDHizAFNpvZ7OHBop2y0OTZslASTb/m7s2EVExkjrSvjD8SVcnk5bhiMys7VW1dPRkHV8zk5siSe32DhXVGHAkGVczl59vOzM7R0LuGPw4GU8zl6OTi4eDj5+HHkj8RUsvl6ubYycLI2OfhyHIiUcrk6dqqf2t3qODm3JEyT8nk5sRsMBsoctLl46I7Tsnl5bhNEQULWsvk56xCS8no6LpQEQgQYM/l6K9FQLvk5sqCTjxOj9rk5KhCL5va597ApZyoxOPk2pEyGF+04erj29rh5ebctVsZCSdxtdrg4uHk4taxcCYJBQosYI+krauro49hLgsCAwQIFzFBSEZFPS4ZCAIB",
        "7DSAsLS4wMjI0NTg4MBwHMXihpKWmp6alpaeklGIhTrfn6erp5ufl5eXj1Zc8Urvr7Onm4uPm6eru5KNBLXSZnZ6enqO61+Pq3I8yEi0+REZITFmPzuXlxmwdDA4QDQ0OEzKI2fDcnz8OCwsKCQgGC0ep4/DIcSAJDAsKCQgIHXbN5+ShQQwIDg0LCgYJPqnl6ctzHwUGDw4NCgQXbc3s4qdJDwQDDw4ODAg6oOPp0HojBwYGDw8PChpyzevisU4PBQcIDw4LDD6k4OnThysIBQcIDgsKG3DN5+W1VBIEBAUGDAkNOaTj59iMKgUCAwQHCQcXZcft5LdbEgICAgMGCggujdvy2IsyBgEDAwUGDQw8ntrltFcTAAACAwMECgonbJqebCUDAAABAgEBBwYLHzM0IAgCAQECAQIB",
        "8AQQJHDE+R0hEPSsQBAIBBA80aZissrGvp4lVIwcCDS13tt3o5+Xm5M+gXxsFG2a24e7q4dzh5+bRn0MNLpXS5+fFpZ2rxN7gxW0hPrLd5NKFTENVitLk1YszR7/f4L9WDwUbYsrj2pk8QrXb4clyLiM4e9Lm2pU4N6DW5dyrgXiKtOHn0oApJIHN7O/h1NTb4+rlw2IZHnbK7O7n4eLm6efhv1oXJ4XO6ejYyMXM2eTjx2seN6PW596uf25/qdjk1oovQrPd5st1MR40dcjg2pw8QrPe5clqIA4ka8fg3KFAOaHX5tqZXkxgl9Xk3Jk4K4HI5+jNsaqyy+ThyHonFVKp3+zo4eDg5OfVqFIWByRrsdrj39ve39SubiMFBQ4rWYaZoKKhnIZbKQwBAwMJFSk2PT88NSUQBAAB",
        "9AQUOHjdJTklORi4XBwECAwo2X4aeq6uplnRJJQoAEzKBttDX29zY0cedYBwELW2y3evs6OHk6OLPljoVP5jM7PDKsKq3zOTftmcoTLfb7ttsMDRLhtvmyYw5U7/a6c5CAAcaaOHz1pY5U7vW6dE/AAISY9/w1p07U7jX69RHChAnctnw26E6RZ7M5taEW2d+reTx2aA6M3i+4+XXzcrT4Ozt1qA+HFCv4uzs5tzi6fDx26M+DCxomL3IycXG0OPs2aE9CBgvUn+JjYuIntHm2aI9BSVUdH9TODM5b87n16A7FEeTt6d1UUNTjtrs05I6JFeq1NLLu6q60+juynUpF0Ch2OXp4t7n6+notkkRBiZtqNDe39nk5NazdCgFAhAmTH+bpqOnnoldMA0CAwcIFS47QkI7LyMaDQQG",
        "%Oj0zHwoDAwIAAAcQFhMHs7afeD0VCAcEDj5uel4p7OjgxY09DwcPPJHMyZpI4dTd3rpoHggpeMrp1pc6qI203Ml9LhBMq+PivGwXaUaO1tOIOyt40OjTkzYDVS+A0tmSTlqs4+O3XBIBdFOU19qdbYjP6dKOLAUCs6LG49mrkrLg4bNfGQ0O5N/l48uvstDf1p5aUF9i3trSwqupx93YzKiWtMnMi4yBdYKs3OXWwLbP4unqHSIkNnrC5ePNrrnk49LHBAcVRKLa38ymjbPizI9vBQglb8vq2KRvbrPguF4yBw9JpOPmw3E9XLLiuGA2Cip70OrWmTYeVLDlx4tvFlWt5uu+ZhIOQ6Lj3sa+HWu839KPNgcDJ3rC3eTiFEmCl4JHEQMBCTVtmLO3BRgrMCILAgIBAQYcNEpO" };
    // 5.0's digits (Grom's MOLE and Golem, 20 Dec: averaged from the readings that were right; its 0 has a stroke through it, which
    // 4.x's 8 matched as well as 4.x's 0 did). No 9 was on screen: 4.x's stands in
    static readonly string[] Glyphs5 = {
        "%j5GJcEAeBQAIIUNjdFs20tPLrXNBFAkURoaqs49W+PTx2qZrKRgkbsjk2q9r9e3x6s2TRDxdoeXx2p5U6d7s9eq1YGSb0ff00YEyvK/Z9u7DfYnD5/rnsFUYmonK9fDRnq/j+PjUjjQHvK3Y9e7cwM3v9uarZi4U4djp9Ovk3Ob58taRUzsw8fHz7d/g5/D47NOulpKO397Zz8rX7fX06dnU2uHhhYOCkLnb8/bt5eLo8PLvLy87Zrzr+/Pd3Ojy8uPbExxAfM/3/eO4xOjx4LOkCh5epuT8+M6QqePowoN5CyuCzfX44a1rkd7lvY+OIlWx8f/ntYBKf9nr1L2+Q4rU/PjOiFczbs3u593dTJPS7duoXTQgUqba7ezoQn22yat1LxMTL2er2d7ZJ0lrdF48EQMFEzRhh42J",
        "0AQkiQVdpcHBrYEosEAQACyZUhaW1vL+8sJZoOhkHI1aSyebt8PPz7NmscjkVR4/I6/by8/b5+fHZqF4pZb3t+vTg3ur1/Pvyz4JBeNH3+t+vrtbx+/z23ZxXhd38+dCRls/x+vz35atliN/8+NOeqt/4/Pnz469nieD899u2xOr9/fr05LBmid76+OfX3fL9+/j25q9giNz8/vXq7PX28/P06K9ch9v9//ry7/Dn4ury6LFdi9/+/vv28eXQz+Ly67Nei+D///z46862weHz7bNdhtz9/vz24LCdvOT27K5YetH2+vb15Lqrzu7356FNZ73t+fj07dzY6/f33Iw7TJXL7/fz7u3v8/Ljt2opJ1uY0err6evr6Nm1fkIYDSldk7K8vsHAuKF3RyENAg4nRFlkaWtqY1Q7IhAH",
        "1DwsNI0NQVllVRSoVCgQDFw0VRIeep6ynjVUqEAQCJQ0ZZM/q8fLv04REGAUDLBAaa+H8//3645dUIQgDMhQaZtfy9vf56KJfJwkDJw8QNnCRrdLv6aVhJQcDHQsJESBCc7fp66liIwUDEgcLDhIvYrPt8KphIgUDDQcLDAolW7Hw9KphIwcFEwoKCQcjWK7w9qthIwcGGw0JBwglWK3v9KpiIwcGIg8KCAgmWq3u8alhIwYFJhAMCQciV7Dx9KpgIQYGKRAMCQcgVbDy9athIgYGKw8MCQkhVa/v8atkJggEKA4KCAghVK7w86tlJwgDIwsJBwYgVK/x9qxiJAYEHgoHBQUfU6nr8KVbHwUEFQgGBQQcSpja35VQHAUCDgYFBQQRLmWcnGU3FQUCCQUFBAULGDVYVjYeDAMA",
        "2AAMQKD1LXGFeVEUtFQsEBhJCeaW6w8TCuKp7Rx4HEjR3t+Hs6ufo5d61gTwNJ2ey4/X5+O3j4N3bwGQZLnzL8vXs39rb4+Pm4X4vLXbA4uDIp5qbxOrq54tFIFGBlZR8YGB0svD17JRQChghJi8wMU57ufT465RTBAIACzJTaYqu1Pf154lBAwYMKXStzN3Y5PLo1XMmBBBCfLHZ6eju8e3Gl1AfBiCI0OTo2trw48+SUCsaM3vB7vv8+d2uiGhHJxwjWsru9//05bVrPB4SDRQrXdD29Prcqn5UPS4kHBopYNT04unTkW5fWldJPCooXtT47uzfxbWxsa6gkVUrXdP4+fDl5Onr7uzf0HUsW9L6/Pfp5ufm8fPo2XorSqzT1NLNzM3O0dDFtmYjIkVaXFxXU1ZfX1dNQicT",
        "3BhIhP11eYV9eV041GAoDCzBVgKuzurezoYtkOR8MFlKNt+Lp8e3o1L6RXTgYJ3vK3/Xy7u3s5+G4h1cnNZPr7fDi1dfa6PjZrXQ3NX7AtqyWf4aQvvLlyY1GMWORgXBWPEdWnezw4KJSGTJJTlRTUmJzrvDx4aFRAwMFIDtSan2QwPXx4KBOAQIGKUt7q7fA3Pnr0pRLAAIHMlyk7PDv9v/mxIlHAQMHKk6Mytbg7v3qzZFJAgMGI0FxorjM4/zu15lNDhooNUJYbn6PwPbw2ptOHDdRTEc/N0BLl+/w25xPK1yJhoFtWF9pqfHs05ZMPITIzNC1m6Sv0ffnyY1HOonV4/Hcx8zS4/fXq3M2LXjB3Pbt5eHf5/LBgE0fHVuWs9HQ0MvHx8eUVS0PCi5SaoKEh4mKgnhUKRME",
        "4AwICAwUNIDpQY1dFJBAOBAECBgsgRXSRppR3NxQRAgAEChY9esXg6NiySRQRBAIFESdrsur6/e7HVBcQBgUHGkCj6Pf7//LLWBkOBQUJMHLD8PT4/+7HVxwXBgkVUKTd9fH0/ezFVx8eCRQzfNn3+ezv9+zIWCAgEytqsvP558zZ8+zKWiAfHkmt5/nvzqO/8u7NWh8cQHjL9PrWrZW69vHPXycgZ6ji/PvDlpC8+vTTbDQnjNLs+vrfyMPa/frlnGU6nebx+Pjw6OXv/v3xw4xJis/o9PTt5+Xv/v710plKZ5u3xsjFxdDk+/rrvINAPl1ufIGDjajO9/TelFovHCkvNDk8R2On+OzLcjUbBAUEBAcKEy59382lThkOBQYGBwcHDBtEdW9cKxANBAQFBgYFCA8gMC8oFAsL",
        "5BhAiPEhNSEFKUktBMSAND06DscC+vbq8wMC6onQgIoLG8f347OHr9fn13qMtQ67o+f768+z1/Pfw4641SLvw9/z/69PY3dTJtIYuO7Pd7/3/zpKbpJuLYz0cMrPf8P//0pqkrJN0PxsSK7Xt8///48LKz59uLwoMMrrk5vb67+Dk5cmneUwgP8HY0+L29u3v9fjy2aI7LIvC1djc8v788fPv5MRqF0+IxM++6v788evk29SaDSxIYWlocX2x5Ovy9uOgBhMXFREMCglx1Oz+/uakHFF2j4ZuQxKA6vX+++GfLojI8OXDfS+X+/f089yTMKPc8e7ixKDQ7vDx89VwMKDd7vX49vLx4+3z6blNLFmV4fn6+vr42vTqrG0pIR9Rq8jJy87GvsS1bDAOCwAPOEdJTVJHPURBIwsA",
        "6ARMpRFhfaHFkTj0nEgYBCzRgkLTCy8/Gs5FjKgcBGlqWxOPp8vju2MiYTxgHKoTJ5fX29/j27eXEfz0bP6Hm8/Tk1dDY5+nVk0wfVbbw8uK8mYqhytrLjUkZZMP189+zloiavcCobjENasX39+7LvcLEyKp7QRIAaMT6+PXk4OTe0baKVSYJYcL59fPt6u3p29K9lVogZcH09/Tj4N/k5uvhu3cqasHr9+m+sKW42fLvyYsxaMP489aYZk16zvH12pQ1acX68MZ3PBxbzPH23ZY1aMT68MZ4PRxZxfD33ZU2Xr/58dWVZUh7zPH11pE1S7T2+e7Ptqe+5Pfz0IouN5vf9Pvv6OPn8PTjtnEmJG2x5f/47+vu8d68eTUWFUN6ttPQy8fIx7OORg4JDCI+X25sbWxnYFQ/HAQB",
        "7HTdMXV5eXFtcXVxSPCUQO3OSq7CvrKqqqqmadk8fWLbY8vj37uzt7u7esn8xXsDi+//88vD1+vvrv4w5WbTU6+vn3N/s+/7swIo8L1pqdnd1dJHD7fvop2EnDxUZHR0fJlys5/jgjz0VCwsMDxEXKGm+7vPSeiULCgYHCQwcP4bU8+ayXhgHCgQFBQkmZrHu986APRAHCQYGCRM8ktf98bJXIwkFCAYHDSVbuu/+45Y1DwQFCQYHE0KB0vXzxXUlCgQFCQUKH2as6PfkoFIYCAUFCAQQMZTb9vHMdzMPBgUGCAUdTbf3++CoVB4JBAQHBwc1ccz8+MyENw8FAwQKBglHi9b556tZHgYEBAcOBgxOktHnwHozDgIDAwYPBgs9b5eecj8YCAQDAQYOBAUkQlVVMxcGAwMBAAUJ",
        "8AQgUKkxcYmBbTTwqGggAAxlKfrLGyMK7tK2EWykEDDeBvOv7+u/h4ePCllEdJmO66Pj9/Pn29vPhwoJKRYrd+/rw497g7fnuzqR0Zqrp8/HSqqOq0vHq2ryce73v8uy+hn+LwvDw5syyfsTy+O7Fj4iWxfP269S8Z67p+fPYtLG72fT37sOgQ4/g/fru4OHm8fj37ap4OIng//318vX5+fbz6q+DO4vg/vbl6u3s8PPl0LmWVKbp/PXgwb7I3vXy5rubar7w+e/HiH6Pwvj1576gcMPx+O65aVhqr/f57sSka73w+fG+bVprsfj78MOgUJrk++3Xtq652/Hu5K+BN3bM8e/k3ubv9+zh0ZFbIk+cze748/P09vLUsl8iES1nl8LT1tTRzsWifDMGBRQpPFBcZmdiXVVFNREC" };
    static readonly List<KeyValuePair<char, float[]>> Glyph = Load(Glyphs), Glyph5 = Both();
    static List<KeyValuePair<char, float[]>> Both() { var l = Load(Glyphs5); foreach (var g in Load(Glyphs)) if (!l.Exists(h => h.Key == g.Key)) l.Add(g); return l; }
    public string Why = "";                         // what stopped it, for the log (never any text off the screen)
    Func<byte[], int, int, Windows.Media.Ocr.OcrResult> ocr;
    public RockReader(Func<byte[], int, int, Windows.Media.Ocr.OcrResult> ocr) { this.ocr = ocr; }

    static List<KeyValuePair<char, float[]>> Load(string[] gs)
    {
        var l = new List<KeyValuePair<char, float[]>>();
        foreach (var g in gs)
        {
            var b = Convert.FromBase64String(g.Substring(1)); var f = new float[b.Length];
            for (int i = 0; i < b.Length; i++) f[i] = b[i];
            l.Add(new KeyValuePair<char, float[]>(g[0], f));
        }
        return l;
    }
    // the digits as a screen this size shows them: shrunk to its pixels and back (a 1080p panel is a third of HW)
    List<KeyValuePair<char, float[]>> soft; int softW = -1; bool soft5;
    void Soften(int width, bool v5 = false)
    {
        int key = Math.Min(HW, width) / 8; if (key == softW && v5 == soft5) return; softW = key; soft5 = v5;
        float k = HW / (float)Math.Min(HW, Math.Max(60, width)); soft = new List<KeyValuePair<char, float[]>>();
        foreach (var g in v5 ? Glyph5 : Glyph)
        {
            var f = new float[GW * GH]; float sg = Math.Max(.01f, (k - 1f) * .42f); int n = (int)Math.Ceiling(sg * 2.5f);
            for (int y = 0; y < GH; y++) for (int x = 0; x < GW; x++)
            {
                float s = 0, q = 0;
                for (int j = -n; j <= n; j++) for (int i = -n; i <= n; i++) { float e = (float)Math.Exp(-(i * i + j * j) / (2 * sg * sg)); s += e * g.Value[Math.Max(0, Math.Min(GH - 1, y + j)) * GW + Math.Max(0, Math.Min(GW - 1, x + i))]; q += e; }
                f[y * GW + x] = s / q;
            }
            soft.Add(new KeyValuePair<char, float[]>(g.Key, f));
        }
    }

    // a picture of (part of) the game's screen -> the rock, or null. screenH: the whole screen's height
    public Rock Read(Bitmap bmp, Point origin, int screenH)
    {
        int w = bmp.Width, h = bmp.Height, st;
        var lk = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        st = lk.Stride; var px = new byte[st * h]; Marshal.Copy(lk.Scan0, px, 0, px.Length); bmp.UnlockBits(lk);
        // a narrow title can be missed at one size and read at another: a small picture (following it) is tried at three; the big
        // one while searching takes turns
        string name; Rectangle head = Rectangle.Empty; name = "";
        // (and minus: stretched, with its greys kept - a 1080p title is 50 pixels of mush otherwise)
        // 5.0 draws the title green on Argo ships (Grom's MOLE, 20 Dec): a small picture tries the other colour when its own finds
        // nothing; the big one takes turns, the colour the title was last seen in twice as often
        bool small = h < screenH * .5f; int n0 = searches++;
        foreach (int ch in small ? new[] { chan, 3 - chan } : new[] { n0 % 4 == 3 ? 3 - chan : chan })
        {
            foreach (float m in small ? new[] { 1f, -1f, -1.3f, 1.35f } : n0 % 2 == 0 ? new[] { 1f } : new[] { -1f }) { head = Title(px, st, w, h, screenH, out name, Math.Abs(m), m < 0, ch);
                // stretched, an ordinary title comes out a pixel or two wide, and the hold's rows with it: the plain look measures those
                if (m < 0 && head.Width >= 8 * head.Height && !head.IsEmpty) { string n1; var u = under; var uf = underF; var plain = Title(px, st, w, h, screenH, out n1, 1f, false, ch); if (plain.IsEmpty) { under = u; underF = uf; } else { head = plain; name = n1; } }
                if (!head.IsEmpty || !Cargo.IsEmpty) break; }
            if (!head.IsEmpty) { chan = ch; break; }
            if (!Cargo.IsEmpty) break;
        }
        if (head.IsEmpty) { Why = "no SCAN RESULTS panel"; return null; }
        // the layout last read goes first (a 4.x panel's labels can look like 5.0's, and the 5.0 try costs ~150 ms)
        Rock k5 = null; string why5 = "";
        if (!old) { k5 = Read5(px, st, w, h, head); why5 = Why; if (k5 != null) V5 = true; }
        if (k5 != null) { k5.name = Name5(k5.head); k5.head = new Rectangle(k5.head.X + origin.X, k5.head.Y + origin.Y, k5.head.Width, k5.head.Height); return k5; }
        // Everything's measured in the title's width, as the wide face most ships have draws it. Argo's (the MOLE) is narrow, so
        // there the same panel is 1.69 of its title across
        Rock k = null; loose = head.Width < 8 * head.Height;
        if (loose)
        {
            string why = "";
            foreach (float r in new[] { 1.69f, 1.65f, 1.73f })
            {
                int W = (int)Math.Round(head.Width * r); var t = new Rectangle(head.X + (int)Math.Round(W * .016f), head.Y, W, head.Height);
                var k1 = Numbers(px, st, w, h, t); if (why == "") why = Why;
                if (k1 != null) { k = k1; k.head = t; break; }       // 1.69 puts the lists' rows where they are, so it goes first
            }
            if (k == null) Why = why; else Why = "";
        }
        if (k == null) { k = Numbers(px, st, w, h, head); if (k != null) k.head = head; }
        if (k == null && old) { k5 = Read5(px, st, w, h, head); if (k5 != null) { old = false; V5 = true; k5.name = Name5(k5.head); k5.head = new Rectangle(k5.head.X + origin.X, k5.head.Y + origin.Y, k5.head.Width, k5.head.Height); return k5; } why5 = Why; }
        if (k == null) { if (why5 != "") Why = why5; return null; }      // a 5.0 panel's reason, when its rows were there
        old = true; V5 = false;
        // the line straight under the title is the rock's name
        head = k.head;
        foreach (var e in under)
            if (e.Value.Top > head.Bottom && e.Value.Top < head.Bottom + head.Width * .3 && Math.Abs(e.Value.Left - head.Left) < head.Width * .2 && e.Key.Length >= 4) { name = e.Key.Length > 24 ? e.Key.Substring(0, 24) : e.Key; break; }
        k.name = name; k.head = new Rectangle(head.X + origin.X, head.Y + origin.Y, head.Width, head.Height);
        return k;
    }

    // ---- 5.0 (LIVE from 19 Dec 2026; Grom's MOLE and Golem shots, 20 Dec): the labels down the left, each number right-aligned
    // well away from its label, a plainer face, and Argo's title green. The rows are where the OCR found MASS, RESISTANCE and
    // INSTABILITY (their letters' height sets the scale); the numbers are matched to the same digit shapes, which 5.0 draws
    // narrower: about 0.68 of their height from one digit to the next, not 0.8
    public bool V5;                                 // the last rock came off a 5.0 panel
    bool old;                                       // the last one read was a 4.x panel: that layout is tried first
    float[] lastGF;
    float v5Lx, v5Y2, v5kx, v5ky;                   // the labels' left and the INSTABILITY row's middle, from the title's top left; the scale its digits were read at                                 // the scale a 5.0 panel was last read at (of the rows' spacing; across)
    int chan = 2;                                   // the colour the title was last found in: 2 red, 1 green
    float row5H, row5D; int row5Top;                // that panel: its letters' height, the rows' spacing, the MASS label's top (picture pixels)
    Rock Read5(byte[] px, int st, int w, int h, Rectangle t)
    {
        Why = ""; var lab = new RectangleF[3]; string[] want = { "MASS", "RESISTANCE", "INSTABILITY" }; int[] tol = { 1, 3, 4 };
        for (int q = 0; q < under.Count && q < underF.Count; q++)
        {
            var e = under[q]; var r = underF[q]; if (r.Top <= t.Top || r.Top > t.Bottom + t.Height * 14 || Math.Abs(r.Left - t.Left) > Math.Max(t.Height, r.Height) * 2) continue;
            string kk = e.Key;
            for (int i = 0; i < 3; i++)
            {
                string u = kk.Length > want[i].Length ? kk.Substring(0, want[i].Length) : kk;
                bool like = u.Length >= 3 && Near(u, want[i], tol[i]) || i == 0 && kk.Length >= 3 && kk.Length <= 4 && kk.EndsWith("SS") || i == 1 && kk.Length >= 8 && kk.StartsWith("RES") || i == 2 && kk.Length >= 6 && (kk.Contains("STAB") || kk.EndsWith("TY"));   // the OCR's "NSS", "RES8TCE", "STEUTY"
                if (lab[i].IsEmpty && like) { lab[i] = r; break; }
            }
        }
        int got = 0; foreach (var r in lab) if (!r.IsEmpty) got++;
        if (got < 2) return null;                   // not a 5.0 panel (or not enough of one)
        Func<RectangleF, float> cy = r => r.Top + r.Height / 2f;      // (unrounded: at 1080p a letter is 8 pixels high)
        var hs = new List<float>(); foreach (var r in lab) if (!r.IsEmpty) hs.Add(r.Height); hs.Sort(); float H = hs.Count == 2 ? (hs[0] + hs[1]) / 2 : hs[1];
        // the rows are evenly spaced: one the OCR missed is put where it must be
        int a0 = !lab[0].IsEmpty ? 0 : 1, a1 = !lab[2].IsEmpty ? 2 : 1; float d = (cy(lab[a1]) - cy(lab[a0])) / (a1 - a0);
        if (H < 5 || d < H * 1.3f || d > H * 3.5f) { Why = "panel seen, its rows not found"; return null; }
        float lx = 1e9f; foreach (var r in lab) if (!r.IsEmpty) lx = Math.Min(lx, r.Left);
        var ys = new float[3]; for (int i = 0; i < 3; i++) ys[i] = !lab[i].IsEmpty ? cy(lab[i]) : cy(lab[a0]) + (i - a0) * d;
        float[] len = { 3.9f, 7.6f, 7.4f }; var ends = new float[3]; for (int i = 0; i < 3; i++) ends[i] = !lab[i].IsEmpty ? lab[i].Right : lx + H * len[i];
        if (lab[0].IsEmpty) lab[0] = new RectangleF(lx, ys[0] - H / 2, H * len[0], H);
        float L0 = lx + H * 3f, far = lx + H * 24f;     // the numbers end about 19 letter-heights from the labels' left
        // (the digits are 0.82 of their height from one to the next, as wide as 4.x's: .68 x 1.2)
        // the scale: the digits are 0.425 of the rows' spacing high (Grom's four shots at 1080, 1440 and 2160: 0.40 to 0.45; the
        // labels' OCR boxes are a pixel or two out either way, the spacing between their middles isn't), and the one that reads
        // the mass best around that
        PW = 640; float G = 1, F = 0, bs = 0, Hd = .425f * d;
        var tries = new List<float[]> { new[] { 1f, 1.2f }, new[] { .94f, 1.2f }, new[] { 1.06f, 1.2f }, new[] { 1f, 1.34f }, new[] { 1f, 1.06f } };
        if (lastGF != null) tries.Insert(0, lastGF);            // following a rock: the scale that read it last, and no more if that's clear
        foreach (var gf in tries)
        {
            float g = gf[0], f = gf[1]; if (gf != lastGF && lastGF != null && bs > .9f) break;   // (score .85 and well ahead)
            float ky = Hd * g / 19f, kx = Hd * g * .68f * f / 15.2f; PH = (int)((ys[2] - ys[0]) / ky) + 56; Soften((int)(HW * ky), true);
            var c = PanelAt(px, st, w, h, L0, ys[0] - 28 * ky, kx, ky); var a = Ink(c); var one = new float[a.Length]; for (int i = 0; i < one.Length; i++) one[i] = 1;
            int xm = Math.Max(0, (int)((ends[0] - L0) / kx)), xz = (int)((far - L0) / kx);
            float s1, u1; List<int> x1; string m = Row(a, one, Mid(a, 28, xm, xz), xm, xz, out s1, out x1, out u1); m = Whole(m, ref s1, ref u1, x1);
            int mass; if (m.Length < 1 || m.Length > 7 || !int.TryParse(m, out mass) || mass < 1) continue;
            if (s1 + Math.Min(u1, .05f) > bs) { bs = s1 + Math.Min(u1, .05f); G = g; F = f; }      // (how sure is for the two looks below to settle: a red number on the laser's red glow reads better in red alone)
        }
        if (bs == 0) { lastGF = null; Why = "panel seen, mass not read"; return null; }
        lastGF = new[] { G, F };
        float KY = Hd * G / 19f, KX = Hd * G * .68f * F / 15.2f; PH = (int)((ys[2] - ys[0]) / KY) + 56; Soften((int)(HW * KY), true);
        var C = PanelAt(px, st, w, h, L0, ys[0] - 28 * KY, KX, KY); var C0 = Ink(C);
        int[] yc = { 28, (int)Math.Round(28 + (ys[1] - ys[0]) / KY), (int)Math.Round(28 + (ys[2] - ys[0]) / KY) };
        int[] x0 = new int[3]; for (int i = 0; i < 3; i++) x0[i] = Math.Max(0, (int)((ends[i] - L0) / KX)); int xe = (int)((far - L0) / KX);
        for (int i = 0; i < 3; i++) yc[i] = Mid(C0, yc[i], x0[i], xe);
        var A = Numbers5(C, C0, yc, x0, xe); string why = Why; var B = Numbers5(C, C[0], yc, x0, xe);
        if (A != null && B != null && (A.mass != B.mass || A.res != B.res)) { Why = "panel seen, two looks don't agree"; return null; }
        if (A == null && B == null) { Why = why; return null; }
        if ((A == null || B == null) && (A ?? B).sure < .045f) { Why = A == null ? why : "panel seen, only one look was sure"; return null; }
        if (A == null) B.inst = -1; else if (B != null && B.inst >= 0 && B.inst != A.inst) A.inst = -1;
        if (A != null && B != null) { A.looks = 2; A.sure = Math.Max(A.sure, B.sure); }
        var k = A ?? B; Why = "";
        // what the rest of the scanner measures from - following it, the lists, the mode line - is the 4.x title's size: about as
        // wide as the panel is here
        k.head = new Rectangle(t.Left, t.Top, (int)Math.Round(H * 19), t.Height);
        row5H = H; row5D = d; row5Top = (int)lab[0].Top; v5Lx = lx - t.Left; v5Y2 = ys[2] - t.Top; v5kx = KX; v5ky = KY;
        return k;
    }
    Rock Numbers5(float[][] c, float[] a, int[] yc, int[] x0, int xe)
    {
        var one = new float[a.Length]; for (int i = 0; i < one.Length; i++) one[i] = 1; var wt = NoLabel(c, a);
        float s1, s2, s3, u1, u2, u3; List<int> x1, x2, x3;
        string m = Row(a, one, yc[0], x0[0], xe, out s1, out x1, out u1); m = Whole(m, ref s1, ref u1, x1);
        int mass; if (m.Length < 1 || m.Length > 7 || !int.TryParse(m, out mass) || mass < 1) { Why = "panel seen, mass not read"; return null; }
        int end = x1[x1.Count - 1];                 // the numbers end in line
        string r = Row(a, wt, yc[1], Math.Max(x0[1], end - (int)(4.5f * Pitch)), end + 12, out s2, out x2, out u2);
        int res; if (!r.EndsWith("%") || !int.TryParse(r.TrimEnd('%'), out res) || res > 100) { Why = "panel seen, resistance not read"; return null; }
        if (Math.Abs(x2[x2.Count - 1] - end) > 10) { Why = "panel seen, resistance cut off"; return null; }
        if (Math.Min(u1, u2) < SURE) { Why = "panel seen, a digit could be either of two"; return null; }
        var k = new Rock { mass = mass, res = res, score = Math.Min(s1, s2), sure = Math.Min(u1, u2) };
        // the instability: the last number on its row (a laser's +10% can stand before it)
        string n = Row(a, wt, yc[2], Math.Max(x0[2], end - (int)(5.6f * Pitch)), end + 8, out s3, out x3, out u3); double dd;
        if (s3 >= .72f && u3 >= .03f && n.IndexOf('.') == n.Length - 3 && n.Length >= 4 && Math.Abs(x3[x3.Count - 1] - end) <= 6 && double.TryParse(n, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dd)) k.inst = dd;
        float R = 0, G = 0, B = 0, q = 0;
        for (int y = yc[1] - 9; y <= yc[1] + 9; y++) for (int x = x2[0] - 7; x <= x2[x2.Count - 1] + 7 && x < PW; x++) { if (y < 0 || y >= PH || x < 0) continue; float v = a[y * PW + x]; if (v < 150) continue; R += c[0][y * PW + x]; G += c[1][y * PW + x]; B += c[2][y * PW + x]; q++; }
        if (q > 0) k.tint = (R - G) / q; if (q > 0) k.side = R / q - G / q > 51 ? 1 : G / q - R / q > 45 ? -1 : 0;
        Why = ""; return k;
    }
    // the middle of the number on a row, from where its ink is: the labels' OCR boxes can sit a few pixels off (Grom's turret,
    // 4 px low in one picture of the panel)
    int Mid(float[] a, int yc, int x0, int xe)
    {
        const int SP = 16; var rows = new int[2 * SP + 1]; int top = 0, ti = -1;
        for (int j = -SP; j <= SP; j++) { int y = yc + j; if (y < 0 || y >= PH) continue; int n = 0; for (int x = Math.Max(0, x0); x < Math.Min(PW, xe); x++) if (a[y * PW + x] > 140) n++; rows[j + SP] = n; if (n > top) { top = n; ti = j + SP; } }
        if (top < 3) return yc;
        int lo = ti, hi = ti; while (lo > 0 && rows[lo - 1] * 4 >= top) lo--; while (hi < 2 * SP && rows[hi + 1] * 4 >= top) hi++;
        int m = yc - SP + (lo + hi) / 2; return Math.Abs(m - yc) <= 12 ? m : yc;
    }
    // a mass is a whole number: one digit after a gap is the pointer beside it (Grom's turret, 20 Dec: "28650 <" read as 28650.4)
    string Whole(string m, ref float s, ref float u, List<int> at)
    {
        int i = m.IndexOf('.'); if (i < 0) return m;
        if (i != m.Length - 2 || i < 1 || rowS.Count != at.Count) return "";
        s = 1; u = 1; for (int j = 0; j < at.Count - 1; j++) { s = Math.Min(s, rowS[j]); u = Math.Min(u, rowU[j]); }
        at.RemoveAt(at.Count - 1); return m.Substring(0, i);
    }
    // the rock's name: the line between the title and MASS
    string Name5(Rectangle head)
    {
        foreach (var e in under)
            if (e.Value.Top > head.Bottom - 2 && e.Value.Top < row5Top - row5H * .5f && Math.Abs(e.Value.Left - head.Left) < row5H * 2 && e.Key.Length >= 3) return e.Key.Length > 24 ? e.Key.Substring(0, 24) : e.Key;
        return "";
    }

    // ---- the lists under the numbers: what the rock is made of, and what's in the hold. The same layout in every
    // shot, so each row's place is known: names by Windows' OCR (the page knows the ores and allows for a wrong letter), numbers
    // by their shapes like the rest. A number it isn't sure of is "?". The page checks them: an ore has only eight quality
    // values, and a rock's shares add up to 100
    public sealed class Lists { public string scu = "", used = "", cap = "", comp = "", cargo = ""; }   // comp, cargo: rows "a,b,c|a,b,c"
    public Rectangle Cargo;                         // the CARGO line in the last picture read, when there was no SCAN RESULTS: where that title would be
    bool loose;                                     // a narrow title's width is a rougher measure, so the lists' rows get a little more room
    float sure = SURE;                              // how sure Num must be
    string Num(float[] a, float[] one, int y, int x0, int x1, string like)
    {
        float s, u; List<int> at; string r = Row(a, one, y, x0, x1, out s, out at, out u, loose ? 10 : 7);
        return r == "" ? "" : s < .7f || u < sure || !System.Text.RegularExpressions.Regex.IsMatch(r, like) ? "?" : r;
    }
    // seen two ways (less of red and green: best on a bright sky; green alone: best by the red boxes in the hold's list). Sure in
    // one is enough, unless the other is sure of something else
    float[] red;                                    // the lists' picture in red alone
    string Num(float[] a, float[] b, float[] one, int y, int x0, int x1, string like)
    {
        string p = Num(a, one, y, x0, x1, like), q = Num(b, one, y, x0, x1, like);
        bool no = p == "" || p == "?", nq = q == "" || q == "?";
        // neither: Argo's orange has little green in it, so there they stand out in red
        if (no && nq && loose && red != null) { string z = Num(red, one, y, x0, x1, like); if (z != "" && z != "?") return z; }
        return no && nq ? (p == "" ? q : p) : no ? q : nq || p == q ? p : "?";
    }
    // one line of the panel through the OCR on its own, three times the size, dark on light: its words run together
    string Strip(float[] v, int top, int bottom, int from, int blank = 0)      // blank: nothing left of this is looked at
    {
        int W = PW * 3, H = (bottom - top) * 3; var o = new byte[W * H];
        for (int Y = 0; Y < H; Y++) for (int X = 0; X < W; X++)
        {
            float fx = Math.Min(PW - 1.001f, X / 3f), fy = top + Math.Min(bottom - top - 1.001f, Y / 3f); int x0 = (int)fx, y0 = (int)fy; float wx = fx - x0, wy = fy - y0; int k = y0 * PW + x0;
            float a = (v[k] * (1 - wx) + v[k + 1] * wx) * (1 - wy) + (v[k + PW] * (1 - wx) + v[k + PW + 1] * wx) * wy;
            o[Y * W + X] = fx < blank ? (byte)255 : (byte)(255 - Math.Max(0, Math.Min(255, a * 1.6f)));
        }
        var words = new List<KeyValuePair<float, string>>(); string s = "";
        foreach (var line in ocr(o, W, H).Lines) foreach (var wd in line.Words) if (wd.BoundingRect.X / 3 > from) words.Add(new KeyValuePair<float, string>((float)wd.BoundingRect.X, wd.Text));
        words.Sort((p, q) => p.Key.CompareTo(q.Key)); foreach (var e in words) s += e.Value;
        return s;
    }
    // How big the rock is, in SCU. Under 1 SCU the game writes thousandths: "583.45 mSCU". That's wider, so its digits sit further left, up against the end of COMPOSITION;
    // in the least of the three colours the orange label all but goes and the white figure stays. Which of the two it is, the mass
    // says: they're a thousand times apart, and a rock is 1,126 kg a SCU of iron down to 142 of inert (six rocks, 15 Dec)
    static bool Fits(string scu, int mass)
    {
        double v; return double.TryParse(scu, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && mass > 0 && v / mass > .00025 && v / mass < .0075;
    }
    string Size(float[][] c, float[] g, float[] one, int mass)
    {
        string a = Num(g, c[1], one, 323, 270, 358, @"^\d+\.\d\d$"), b = "";
        var w = new float[g.Length]; for (int i = 0; i < w.Length; i++) w[i] = Math.Min(g[i], c[2][i]);
        {
            float s, u; List<int> at; string r = Row(w, one, 323, 250, 338, out s, out at, out u, 7), d = r.Replace(".", "");
            int nd;                                  // the last digit always sits in the same place, just before the m (60 made-up pictures: 325 to 332)
            if (s >= .7f && u >= .035f && d.Length >= 3 && d.Length <= 5 && (r == d || r.IndexOf('.') == r.Length - 3) && at[at.Count - 1] > 321 && at[at.Count - 1] < 335 && int.TryParse(d, out nd))
            {
                string v = (nd / 100000.0).ToString("0.00000", System.Globalization.CultureInfo.InvariantCulture);      // always two decimals, so the point needn't be seen
                if (Fits(v, mass)) b = v;
            }
        }
        bool fa = Fits(a, mass);
        return fa == (b != "") ? "?" : fa ? a : b;
    }
    // CARGO 20.31 / 32.00 SCU. False if there's no such thing in it, or the size isn't one a hold can be
    static bool Total(string top, Lists L)
    {
        var m = System.Text.RegularExpressions.Regex.Match(System.Text.RegularExpressions.Regex.Replace(top, "^[CGO][A-Z]{2,3}[O0]", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Replace('O', '0').Replace('o', '0').Replace(',', '.'), @"(\d{1,4}\.\d\d)/(\d{1,4}\.\d\d)");
        if (!m.Success) return false;
        L.used = m.Groups[1].Value.TrimStart('0'); if (L.used.StartsWith(".")) L.used = "0" + L.used; L.cap = m.Groups[2].Value;   // the O of CARGO can stick to it: 010.31
        return ListVotes.Sizes.Contains(L.cap);
    }
    // head: the title, in this picture's pixels; rock: the composition too (not just the hold)
    public Lists ReadLists(Bitmap bmp, Rectangle head, bool rock, int mass)
    {
        int w = bmp.Width, h = bmp.Height;
        var lk = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        int st = lk.Stride; var px = new byte[st * h]; Marshal.Copy(lk.Scan0, px, 0, px.Length); bmp.UnlockBits(lk);
        PW = 470; PH = 975; Soften(head.Width);
        var c = Panel(px, st, w, h, head); red = c[0]; var g = new float[c[0].Length]; for (int i = 0; i < g.Length; i++) g[i] = Math.Min(c[0][i], c[1][i]); var one = new float[g.Length]; for (int i = 0; i < one.Length; i++) one[i] = 1;   // red or green, whichever is less: orange, white and the pink on red all stand out in it, and a bright sky doesn't
        // twice the size, dark on light, for the OCR
        int W = PW * 2, H = (PH - 280) * 2; var o = new byte[W * H];
        for (int Y = 0; Y < H; Y++) for (int X = 0; X < W; X++)
        {
            int x = X / 2, y = 280 + Y / 2, x1 = Math.Min(PW - 1, x + (X & 1)), y1 = Math.Min(PH - 1, y + (Y & 1));
            float v = (g[y * PW + x] + g[y * PW + x1] + g[y1 * PW + x] + g[y1 * PW + x1]) / 4;
            o[Y * W + X] = (byte)(255 - Math.Min(255, v * 1.6f));
        }
        var words = new List<KeyValuePair<PointF, string>>(); string top = ""; var stuck = new List<float>();
        foreach (var line in ocr(o, W, H).Lines) foreach (var wd in line.Words)
        {
            var b = wd.BoundingRect; float cx = (float)(b.X + b.Width / 2) / 2, cy = 280 + (float)(b.Y + b.Height / 2) / 2;
            words.Add(new KeyValuePair<PointF, string>(new PointF(cx, cy), wd.Text));
            if (b.X / 2 < 100 && (b.X + b.Width) / 2 > 145) stuck.Add(cy);      // a share run into its name: "100.00%IRON"
        }
        words.Sort((p, q) => p.Key.X.CompareTo(q.Key.X));
        Func<float, int, int, string> name = (y, x0, x1) => { string n = ""; foreach (var e in words) if (Math.Abs(e.Key.Y - y) < 14 && e.Key.X > x0 && e.Key.X < x1) n += Letters(e.Value); return n.Length > 24 ? n.Substring(0, 24) : n; };
        var L = new Lists(); const string QUAL = @"^(0|\d{3}|1000)$", TWO = @"^\d+\.\d\d%?$";        // a quality; a share or an amount: two decimals always
        if (rock)
        {
            L.scu = Size(c, g, one, mass);
            for (int i = 0; i < 5; i++)
            {
                float y = 412.5f + 35.6f * i; string n = name(y, 118, 342), pc = Num(g, c[1], one, (int)y, 18, 120, TWO), q = Num(g, c[1], one, (int)y, 345, 420, QUAL);
                if (stuck.Exists(v => Math.Abs(v - y) < 14)) { string n2 = Letters(Strip(g, (int)y - 15, (int)y + 16, 125, 130)); int cut = n2.Length; if (cut > 24) n2 = n2.Substring(0, 24); if (cut > n.Length) n = n2; }
                if (n.Length < 3 && q == "") break;
                L.comp += (i > 0 ? "|" : "") + pc.TrimEnd('%') + "," + n + "," + q;
            }
        }
        foreach (var e in words) if (Math.Abs(e.Key.Y - 675) < 18 && e.Key.X > 60) top += e.Value;
        if (!Total(top, L)) foreach (int ch in new[] { 0, 1 })      // a total or a size that can't be right: that one line again, in red alone, then green alone
        {
            string one3 = Strip(c[ch], 645, 705, 40);
            var L2 = new Lists(); if (Total(one3, L2)) { L.used = L2.used; L.cap = L2.cap; break; }
        }
        for (int i = 0; i < 5; i++)
        {
            float y = 806.5f + 35.6f * i; string n = name(y, 18, 252), q = Num(g, c[1], one, (int)y, 255, 318, QUAL), s = Num(g, c[1], one, (int)y, 320, 386, TWO);
            if (n.Length < 3 && q == "" && s == "") break;
            L.cargo += (i > 0 ? "|" : "") + n + "," + q + "," + s;
        }
        return L;
    }

    // 5.0's composition (Grom's MOLE and Golem, 20 Dec): under the numbers, "COMPOSITION 10.15 SCU", a bar, then a row a part,
    // "5.25%  TIN (ORE)  537" (share, name, quality; inert is 0), in the same digits as the numbers. The OCR finds the rows and
    // their names (it can't tell 5.0's slashed 0 from 8, or keep a row's columns together); the digits are matched as the numbers
    // are, at the size they were read at. A pilot's is under the numbers, the MOLE turret's beside them, level with the title.
    // The hold is a panel of its own in 5.0, not read here
    bool compRight;                                 // the last composition found was beside the numbers
    public Lists ReadLists5(Bitmap bmp, Rectangle head, int mass)
    {
        var L = new Lists(); if (row5H <= 0 || v5ky <= 0) return L;
        int w = bmp.Width, h = bmp.Height;
        var lk = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        int st = lk.Stride; var px = new byte[st * h]; Marshal.Copy(lk.Scan0, px, 0, px.Length); bmp.UnlockBits(lk);
        foreach (bool right in new[] { compRight, !compRight })
        {
            L = Comp5(px, st, w, h, head, mass, right);
            if (L != null) { compRight = right; return L; }
        }
        return new Lists { scu = "?" };
    }
    // null: no COMPOSITION there
    Lists Comp5(byte[] px, int st, int w, int h, Rectangle head, int mass, bool right)
    {
        var L = new Lists(); float H = row5H, d = row5D; Soften((int)(HW * v5ky), true);
        PW = (int)(H * 27 / v5kx); PH = (int)(d * (right ? 8 : 11) / v5ky);
        var c = right ? PanelAt(px, st, w, h, head.Left + v5Lx + H * 23, head.Top - d, v5kx, v5ky) : PanelAt(px, st, w, h, head.Left + v5Lx - H * .5f, head.Top + v5Y2 + d * .7f, v5kx, v5ky); red = c[0];
        var g = new float[c[0].Length]; for (int i = 0; i < g.Length; i++) g[i] = Math.Min(c[0][i], c[1][i]); var one = new float[g.Length]; for (int i = 0; i < one.Length; i++) one[i] = 1;
        int W = PW * 2, HH = PH * 2; var o = new byte[W * HH];     // twice the size, dark on light, for the OCR
        for (int Y = 0; Y < HH; Y++) for (int X = 0; X < W; X++)
        {
            int x = X / 2, y = Y / 2, x1 = Math.Min(PW - 1, x + (X & 1)), y1 = Math.Min(PH - 1, y + (Y & 1));
            o[Y * W + X] = (byte)(255 - Math.Min(255, (g[y * PW + x] + g[y * PW + x1] + g[y1 * PW + x] + g[y1 * PW + x1]) / 4 * 1.6f));
        }
        // the words, in rows (a row is .8 of the numbers' spacing below the last)
        var rows = new List<List<RectangleF>>(); var text = new List<List<string>>(); float near = d / v5ky * .3f;
        foreach (var line in ocr(o, W, HH).Lines) foreach (var wd in line.Words)
        {
            var b = wd.BoundingRect; var r = new RectangleF((float)b.X / 2, (float)b.Y / 2, (float)b.Width / 2, (float)b.Height / 2); float cy = r.Top + r.Height / 2;
            int at = rows.FindIndex(q => Math.Abs(q[0].Top + q[0].Height / 2 - cy) < near);
            if (at < 0) { rows.Add(new List<RectangleF>()); text.Add(new List<string>()); at = rows.Count - 1; }
            rows[at].Add(r); text[at].Add(wd.Text.ToUpperInvariant());
        }
        var order = new List<int>(); for (int i = 0; i < rows.Count; i++) order.Add(i); order.Sort((p, q) => rows[p][0].Top.CompareTo(rows[q][0].Top));
        const string QUAL = @"^(0|\d{3}|1000)$", PC = @"^\d{1,3}\.\d\d%$";
        var I = System.Globalization.CultureInfo.InvariantCulture; int n = 0; double sum = 0; bool all = true, comp = false; float last = 0, D = d / v5ky;
        foreach (int i in order)
        {
            // the name: the words of letters (more letters than digits); the share left of it, the quality right
            float nl = 1e9f, nr = -1, top = 1e9f, bot = -1, scu = PW; var nw = new List<int>();
            for (int j = 0; j < rows[i].Count; j++)
            {
                string raw = text[i][j]; int al = 0, dg = 0; foreach (char ch in raw) if (ch >= 'A' && ch <= 'Z') al++; else if (ch >= '0' && ch <= '9') dg++;
                if (raw == "SCU") { scu = rows[i][j].Left; continue; }
                if (al >= 2 && dg < al) nw.Add(j);
            }
            if (!comp && scu < PW)          // the title's row, by its SCU (the OCR can lose COMPOSITION, or make "COXPOSmON" of it)
            {
                comp = true; float from = 0; foreach (int j in nw) from = Math.Max(from, rows[i][j].Right);
                var e = rows[i][0]; int ym = Mid(g, (int)(e.Top + e.Height / 2), 0, PW); last = ym;
                string v = Num(g, c[1], one, ym, Math.Max((int)from + 2, (int)(scu - D * 3.5f)), (int)scu - 1, @"^\d+\.\d\d$"); if (Fits(v, mass)) L.scu = v;
                continue;
            }
            if (nw.Count == 0) continue;
            nw.Sort((p, q) => rows[i][p].Left.CompareTo(rows[i][q].Left));
            {   // the quality read as letters ("659" as "SSS"): the last word, if the digits make a quality of it
                var e = rows[i][nw[nw.Count - 1]]; int ym = (int)(e.Top + e.Height / 2);
                string q = nw.Count > 1 && text[i][nw[nw.Count - 1]].IndexOf('(') < 0 ? Num(g, c[1], one, ym, (int)e.Left - 2, (int)e.Right + 2, QUAL) : "";
                if (q != "" && q != "?") nw.RemoveAt(nw.Count - 1);
            }
            string name = ""; foreach (int j in nw) { var e = rows[i][j]; name += Letters(text[i][j]); nl = Math.Min(nl, e.Left); nr = Math.Max(nr, e.Right); top = Math.Min(top, e.Top); bot = Math.Max(bot, e.Bottom); }
            int y = Mid(g, (int)((top + bot) / 2), 0, PW);
            if (!comp) { if (name.StartsWith("COMP") || Near(name.Length > 11 ? name.Substring(0, 11) : name, "COMPOSITION", 3)) { comp = true; last = y; string v = Num(g, c[1], one, y, (int)nr + 2, (int)scu - 1, @"^\d+\.\d\d$"); if (Fits(v, mass)) L.scu = v; } continue; }
            if (y - last > D * (n == 0 ? 3.8f : 1.2f)) break;      // past the list: the bar's three rows down, then a row each .8 of the numbers' spacing
            last = y;
            if (n >= 5 || name.Length < 3) continue;
            string pc = Num(g, c[1], one, y, 0, (int)nl - 1, PC); if (pc == "") continue;     // not a row of it: EASY, LOCK TARG AUTO
            sure = .045f; string ql = Num(g, c[1], one, y, (int)nr + 2, PW, QUAL); sure = SURE;   // surer: a 9 has no 5.0 picture to match (Grom's 659 came out 650 at 1080p, .03 sure)
            if (pc == "?") all = false; else sum += double.Parse(pc.TrimEnd('%'), I);
            L.comp += (n++ > 0 ? "|" : "") + pc.TrimEnd('%') + "," + (name.Length > 24 ? name.Substring(0, 24) : name) + "," + ql;
        }
        if (!comp) return null;
        if (n > 0 && all && Math.Abs(sum - 100) > .05) L.comp = "";      // the shares add up to 100.00: one misread or missed
        if (L.scu == "") L.scu = "?";
        return L;
    }

    // the line above the crosshair: 1 Fracture Mode, 2 Extraction (or Collection) Mode, 0 neither could be read
    public int Mode(Bitmap bmp, int head)
    {
        int w = bmp.Width, h = bmp.Height;
        var lk = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        int st = lk.Stride; var px = new byte[st * h]; Marshal.Copy(lk.Scan0, px, 0, px.Length); bmp.UnlockBits(lk);
        float s = Math.Max(1f, Math.Min(4f, 340f / head)); int W = (int)(w * s), H = (int)(h * s);
        foreach (int ch in new[] { 2, 1 })         // red first: orange stands out most in it, whatever the sky
        {
            var v = new float[w * h]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) v[y * w + x] = px[y * st + x * 4 + ch];
            var bg = Blur(v, w, h, Math.Max(4, head / 12)); var o = new byte[W * H];
            for (int Y = 0; Y < H; Y++) for (int X = 0; X < W; X++)
            {
                float fx = Math.Min(w - 1.001f, X / s), fy = Math.Min(h - 1.001f, Y / s); int x0 = (int)fx, y0 = (int)fy; float wx = fx - x0, wy = fy - y0; int i = y0 * w + x0;
                int r = x0 + 1 < w ? 1 : 0, d = y0 + 1 < h ? w : 0;
                float a = (v[i] * (1 - wx) + v[i + r] * wx) * (1 - wy) + (v[i + d] * (1 - wx) + v[i + d + r] * wx) * wy;
                o[Y * W + X] = (byte)(255 - Math.Max(0, Math.Min(255, (a - bg[i]) * 2.2f)));
            }
            foreach (var line in ocr(o, W, H).Lines)
            {
                string all = ""; foreach (var wd in line.Words) all += Letters(wd.Text);
                if (Has(all, "EXTRACTION", 2) || Has(all, "COLLECTION", 2)) return 2;
                if (Has(all, "FRACTURE", 2)) return 1;
            }
        }
        return 0;
    }
    static bool Has(string s, string word, int max) { for (int i = 0; i + word.Length <= s.Length + max; i++) for (int n = word.Length - 1; n <= word.Length + 1; n++) if (i + n <= s.Length && Near(s.Substring(i, n), word, max)) return true; return false; }

    List<KeyValuePair<string, Rectangle>> under = new List<KeyValuePair<string, Rectangle>>(); List<RectangleF> underF = new List<RectangleF>();      // the other lines in that picture, and where each starts
    // the panel's title, found by Windows' OCR on a picture of what stands out from its surroundings
    int searches;
    Rectangle Title(byte[] px, int st, int w, int h, int screenH, out string name, float bigger = 1f, bool soft = false, int ch = 2)
    {
        name = ""; Cargo = Rectangle.Empty; float cl = 0, cy0 = 0, cw = 0;
        float s = bigger * Math.Max(1f, Math.Min(2.7f, 2880f / screenH));
        float sx = soft ? s * 1.6f : s, most = Windows.Media.Ocr.OcrEngine.MaxImageDimension / Math.Max(w * sx, h * s); if (most < 1) { s *= most; sx *= most; }
        int W = (int)(w * sx), H = (int)(h * s);
        var y8 = new float[w * h];
        for (int y = 0, i = 0; y < h; y++) for (int x = 0, r = y * st; x < w; x++, r += 4, i++) y8[i] = px[r + ch];  // red: the title is orange, and a bright blue sky has little red in it (green: 5.0 draws Argo's title green)
        int rad = Math.Max(6, screenH / 70);
        var bg = Blur(y8, w, h, rad);
        var o = new byte[W * H];
        for (int Y = 0; Y < H; Y++)
        {
            float fy = (Y + .5f) / s - .5f; int y0 = Math.Max(0, Math.Min(h - 1, (int)Math.Floor(fy))), y1 = Math.Min(h - 1, y0 + 1); float wy = Math.Max(0, fy - y0);
            for (int X = 0; X < W; X++)
            {
                float fx = (X + .5f) / sx - .5f; int x0 = Math.Max(0, Math.Min(w - 1, (int)Math.Floor(fx))), x1 = Math.Min(w - 1, x0 + 1); float wx = Math.Max(0, fx - x0);
                int a = y0 * w, b = y1 * w;
                float v = (y8[a + x0] * (1 - wx) + y8[a + x1] * wx) * (1 - wy) + (y8[b + x0] * (1 - wx) + y8[b + x1] * wx) * wy, g = bg[a + x0];
                float d = (v - g) / Math.Max(40f, 255f - g);          // how far it stands out, of how far it could
                o[Y * W + X] = soft ? (byte)(255 - Math.Max(0, Math.Min(255, (d - .12f) * 425))) : d > .38f ? (byte)0 : (byte)255;
            }
        }
        var res = ocr(o, W, H);
        Rectangle t = Rectangle.Empty; var lines = new List<KeyValuePair<string, Rectangle>>(); var linesF = new List<RectangleF>();
        foreach (var line in res.Lines)
        {
            string txt = ""; float l = 1e9f, tp = 1e9f, r = -1, b = -1; bool started = false, ended = false;
            foreach (var wd in line.Words)
            {
                string u = Letters(wd.Text); var br = wd.BoundingRect; txt += u;
                if (ended) continue;
                if (!started && !(Near(u, "SCAN", 1) || Near(u, "SCANRESULTS", 3))) continue;
                bool spaced = started && u.Length >= 3 && u.Length <= 8 && u.StartsWith("RES") && !Near(u, "RESULTS", 2);   // 5.0's letter-spaced title on the Golem reads "RES**S", its box taking in the line under it
                started = true; l = Math.Min(l, (float)br.X); r = Math.Max(r, (float)(br.X + br.Width));
                if (!spaced) { tp = Math.Min(tp, (float)br.Y); b = Math.Max(b, (float)(br.Y + br.Height)); }
                if (Near(u, "RESULTS", 2) || Near(u, "SCANRESULTS", 3) || spaced) ended = true;
            }
            if (ended && t.IsEmpty) { t = Rectangle.FromLTRB((int)(l / sx), (int)(tp / s), (int)Math.Ceiling(r / sx), (int)Math.Ceiling(b / s)); continue; }
            var w0 = line.Words[0].BoundingRect; lines.Add(new KeyValuePair<string, Rectangle>(txt, new Rectangle((int)(w0.X / sx), (int)(w0.Y / s), (int)(w0.Width / sx), (int)(w0.Height / s))));
            linesF.Add(new RectangleF((float)w0.X / sx, (float)w0.Y / s, (float)w0.Width / sx, (float)w0.Height / s));
        }
        if (t.IsEmpty)                              // 5.0's letter-spaced title (the Golem) can come out as two lines, SCAN and RES**S
            foreach (var l1 in res.Lines)
            {
                if (l1.Words.Count != 1 || !Near(Letters(l1.Words[0].Text), "SCAN", 1)) continue; var a1 = l1.Words[0].BoundingRect;
                foreach (var l2 in res.Lines)
                {
                    string u2 = ""; foreach (var wd in l2.Words) u2 += Letters(wd.Text); var a2 = l2.Words[0].BoundingRect; var z = l2.Words[l2.Words.Count - 1].BoundingRect;
                    if (u2.Length >= 3 && u2.Length <= 8 && u2.StartsWith("RES") && !u2.StartsWith("RESI") && a2.X > a1.X + a1.Width && a2.X < a1.X + a1.Width * 2.2 && Math.Abs(a2.Y - a1.Y) < a1.Height * 1.3)
                    { t = Rectangle.FromLTRB((int)(a1.X / sx), (int)(a1.Y / s), (int)Math.Ceiling((z.X + z.Width) / sx), (int)Math.Ceiling((a1.Y + a1.Height) / s)); break; }
                }
                if (!t.IsEmpty) break;
            }
        if (t.IsEmpty)                              // not aiming at a rock: the hold's line is still there, and says where the rest is
        {
            foreach (var line in res.Lines) foreach (var wd in line.Words) if (Near(Letters(wd.Text), "CARGO", 1)) { var b = wd.BoundingRect; cl = (float)b.X; cy0 = (float)(b.Y + b.Height / 2); cw = (float)b.Width; }
            if (cw > 0) foreach (var line in res.Lines) foreach (var wd in line.Words)
            {
                var b = wd.BoundingRect; float r = (float)(b.X + b.Width), k = (r - cl) / 403f;
                if (Near(Letters(wd.Text), "SCU", 1) && Math.Abs(b.Y + b.Height / 2 - cy0) < b.Height && r - cl > 3.5f * cw && r - cl < 5.5f * cw)
                    Cargo = new Rectangle((int)Math.Round((cl - 5 * k) / sx), (int)Math.Round(cy0 / s - 674 * k / sx) - 8, (int)Math.Round(HW * k / sx), 16);
            }
        }
        under = lines; underF = linesF;
        return t.IsEmpty || t.Width < 4 * t.Height || t.Width > 30 * t.Height ? Rectangle.Empty : t;
    }
    static string Letters(string s) { var b = new System.Text.StringBuilder(); foreach (char c in s.ToUpperInvariant()) if (c >= 'A' && c <= 'Z') b.Append(c); else if (c == '0') b.Append('O'); else if (c == '5') b.Append('S'); else if (c == '1') b.Append('I'); return b.ToString(); }
    static bool Near(string a, string b, int max)
    {
        if (Math.Abs(a.Length - b.Length) > max) return false;
        var p = new int[b.Length + 1]; for (int j = 0; j <= b.Length; j++) p[j] = j;
        for (int i = 1; i <= a.Length; i++) { int d = p[0]; p[0] = i; for (int j = 1; j <= b.Length; j++) { int t = p[j]; p[j] = Math.Min(Math.Min(p[j], p[j - 1]) + 1, d + (a[i - 1] == b[j - 1] ? 0 : 1)); d = t; } }
        return p[b.Length] <= max;
    }
    static float[] Blur(float[] a, int w, int h, int r)
    {
        var t = new float[w * h]; var o = new float[w * h];
        for (int y = 0; y < h; y++) { float s = 0; int q = y * w; for (int x = -r; x <= r; x++) s += a[q + Math.Max(0, Math.Min(w - 1, x))]; for (int x = 0; x < w; x++) { t[q + x] = s / (2 * r + 1); s += a[q + Math.Min(w - 1, x + r + 1)] - a[q + Math.Max(0, x - r)]; } }
        for (int x = 0; x < w; x++) { float s = 0; for (int y = -r; y <= r; y++) s += t[Math.Max(0, Math.Min(h - 1, y)) * w + x]; for (int y = 0; y < h; y++) { o[y * w + x] = s / (2 * r + 1); s += t[Math.Min(h - 1, y + r + 1) * w + x] - t[Math.Max(0, y - r) * w + x]; } }
        return o;
    }

    // the panel under its title, scaled so the title is HW wide: three colour planes, the sky's share taken off
    int PW = 470; const int PX = 30; int PH = 240;  // PW: 470 (640 for a 5.0 panel's rows); PX: how far left of the title it starts; PH: 240 for the three numbers, more for the lists under them
    float[][] Panel(byte[] px, int st, int w, int h, Rectangle t)
    {
        float k = t.Width / (float)HW; return PanelAt(px, st, w, h, t.Left - PX * k, t.Top + t.Height / 2f, k, k);
    }
    // any part of the picture: panel pixel x, y is the picture's left + x * kx, top + y * ky
    float[][] PanelAt(byte[] px, int st, int w, int h, float left, float top, float kx, float ky)
    {
        var c = new float[3][]; for (int i = 0; i < 3; i++) c[i] = new float[PW * PH];
        for (int y = 0; y < PH; y++) for (int x = 0; x < PW; x++)
        {
            float fx = Math.Max(0, Math.Min(w - 1.001f, left + x * kx)), fy = Math.Max(0, Math.Min(h - 1.001f, top + y * ky));
            int x0 = (int)fx, y0 = (int)fy; float wx = fx - x0, wy = fy - y0; int x1 = Math.Min(w - 1, x0 + 1), y1 = Math.Min(h - 1, y0 + 1);
            for (int i = 0; i < 3; i++)
                c[i][y * PW + x] = (px[y0 * st + x0 * 4 + 2 - i] * (1 - wx) + px[y0 * st + x1 * 4 + 2 - i] * wx) * (1 - wy) + (px[y1 * st + x0 * 4 + 2 - i] * (1 - wx) + px[y1 * st + x1 * 4 + 2 - i] * wx) * wy;
        }
        // the sky: the lower quarter of what's around each spot (text covers less than that)
        const int D = 3, R = 9; int sw = PW / D, sh = PH / D; var hist = new int[256];
        for (int i = 0; i < 3; i++)
        {
            var m = new float[sw * sh];
            for (int y = 0; y < sh; y++) for (int x = 0; x < sw; x++)
            {
                Array.Clear(hist, 0, 256); int n = 0;
                for (int yy = Math.Max(0, y - R); yy <= Math.Min(sh - 1, y + R); yy++) for (int xx = Math.Max(0, x - R); xx <= Math.Min(sw - 1, x + R); xx++) { hist[(int)c[i][yy * D * PW + xx * D]]++; n++; }
                int want = n / 4, v = 0, sum = hist[0]; while (sum <= want && v < 255) sum += hist[++v];
                m[y * sw + x] = v;
            }
            for (int y = 0; y < PH; y++) for (int x = 0; x < PW; x++)
            {
                float g = m[Math.Min(sh - 1, y / D) * sw + Math.Min(sw - 1, x / D)];
                c[i][y * PW + x] = Math.Max(0, Math.Min(255, (c[i][y * PW + x] - g) / Math.Max(30f, 255f - g) * 255f));
            }
        }
        return c;
    }
    // white, red and green stay; orange (more green than blue, by a lot) goes
    float[] Ink(float[][] c)
    {
        var o = new float[PW * PH];
        for (int i = 0; i < o.Length; i++) { float R = c[0][i], G = c[1][i], B = c[2][i]; o[i] = Math.Max(0, Math.Min(Math.Max(R, G), R >= G ? 255 - 4 * Math.Max(0, G - B - 25) : 255)); }
        return o;
    }

    // counts for less where a label's orange strokes are (and their soft edges), unless the number is drawn over them
    float[] NoLabel(float[][] c, float[] a)
    {
        var o = new bool[PW * PH]; var r = new float[PW * PH];
        for (int i = 0; i < o.Length; i++) o[i] = c[0][i] > 90 && c[0][i] - c[2][i] > 60 && c[1][i] - c[2][i] > 28;
        for (int y = 0; y < PH; y++) for (int x = 0; x < PW; x++)
        {
            bool near = false; for (int j = -1; j <= 1 && !near; j++) for (int i = -1; i <= 1; i++) { int yy = y + j, xx = x + i; if (yy >= 0 && yy < PH && xx >= 0 && xx < PW && o[yy * PW + xx]) { near = true; break; } }
            r[y * PW + x] = near && a[y * PW + x] < 170 ? .6f : 1f;
        }
        return r;
    }

    struct Hit { public float v; public int x; public char c; }
    // one row's number: its digits, where they sit and how sure
    string Row(float[] a, float[] wt, int yc, int x0, int xEnd, out float score, out List<int> at, out float sure, int dy = 5, float gapMax = 1.75f)
    {
        var hits = new List<Hit>(); var f = new float[GW * GH]; var ww = new float[GW * GH]; score = 0; sure = 0; at = new List<int>();
        for (int y = yc - dy; y <= yc + dy; y++)
            for (int x = x0; x < Math.Min(xEnd, PW - GW / 2 - 1); x++)
            {
                if (y - GH / 2 < 0 || y + GH / 2 >= PH || x - GW / 2 < 0) continue;
                float mn = 1e9f, mx = -1; int q = 0; float sw = 0, sf = 0, sff = 0;
                for (int j = -GH / 2; j <= GH / 2; j++) { int p = (y + j) * PW + x - GW / 2; for (int i = 0; i < GW; i++) { float v = a[p + i], u = wt[p + i]; ww[q] = u; f[q++] = v; sw += u; sf += u * v; sff += u * v * v; if (v < mn) mn = v; if (v > mx) mx = v; } }
                if (mx - mn < 60 || sw < f.Length * .5f) continue;
                float vf = sff - sf * sf / sw; if (vf < 1) continue;
                foreach (var g in soft) { var t = g.Value; float st = 0, stt = 0, s = 0; for (int i = 0; i < t.Length; i++) { float u = ww[i] * t[i]; st += u; stt += u * t[i]; s += u * f[i]; } s = (s - st * sf / sw) / (float)Math.Sqrt(Math.Max(1f, (stt - st * st / sw)) * vf); if (s > .66f) hits.Add(new Hit { v = s, x = x, c = g.Key }); }
            }
        hits.Sort((p, q) => q.v.CompareTo(p.v));
        var got = new List<Hit>();
        foreach (var e in hits) { bool ok = true; foreach (var g in got) if (Math.Abs(g.x - e.x) < 10) { ok = false; break; } if (ok) got.Add(e); }
        got.Sort((p, q) => p.x.CompareTo(q.x));
        // the digits are evenly spaced (Pitch), half as much again over a point: the best unbroken run
        List<Hit> best = null; float bs = 0;
        for (int i = 0; i < got.Count; i++)
        {
            var run = new List<Hit> { got[i] }; float s = got[i].v;
            for (int j = i + 1; j < got.Count; j++) { float gap = (got[j].x - got[j - 1].x) / Pitch; if (gap > .8f && gap < gapMax) { run.Add(got[j]); s += got[j].v; } else break; }
            if (s > bs) { bs = s; best = run; }
        }
        if (best == null) return "";
        var sb = new System.Text.StringBuilder(); score = 1; sure = 1; rowS.Clear(); rowU.Clear();
        for (int i = 0; i < best.Count; i++)
        {
            if (i > 0 && best[i].c != '%' && (best[i].x - best[i - 1].x) / Pitch > 1.25f) sb.Append('.');   // (the % is wider: its middle is further along)
            sb.Append(best[i].c); at.Add(best[i].x); score = Math.Min(score, best[i].v); float su = 1;
            foreach (var e in hits) if (e.c != best[i].c && Math.Abs(e.x - best[i].x) < 4) { su = best[i].v - e.v; break; }   // how far ahead of the next likeliest digit
            sure = Math.Min(sure, su); rowS.Add(best[i].v); rowU.Add(su);
            if (best[i].c == '%') break;
        }
        return sb.ToString();
    }
    const float Pitch = 15.2f;
    readonly List<float> rowS = new List<float>(), rowU = new List<float>();   // the last row's digits: each one's score and lead
    static readonly float[] RowAt = { .417f, .589f, .761f };   // MASS, RESISTANCE, INSTABILITY: this far under the title's middle, of its width

    Rock Numbers(byte[] px, int st, int w, int h, Rectangle t)
    {
        // a bright sky: it's blue, so the red in it stays low and even while rocks
        // drift through it, and white, orange and red text are all full of red. So a second look in red alone; a number the two
        // looks both give and don't agree on isn't used
        PW = 470; PH = 240; Soften(t.Width); var c = Panel(px, st, w, h, t);
        var A = Numbers(c, t, Ink(c)); string why = Why; var B = Numbers(c, t, c[0]);
        if (A != null && B != null && (A.mass != B.mass || A.res != B.res)) { Why = "panel seen, two looks don't agree"; return null; }
        if (A == null && B == null) { Why = why; return null; }
        if ((A == null || B == null) && (A ?? B).sure < .045f) { Why = A == null ? why : "panel seen, only one look was sure"; return null; }   // one look on its own has to be surer (135 pictures, 15 Dec: right ones .050 up, wrong ones .035 down)
        if (A == null) B.inst = -1; else if (B != null && B.inst >= 0 && B.inst != A.inst) A.inst = -1;   // the instability is only as good as the first look
        if (A != null && B != null) { A.looks = 2; A.sure = Math.Max(A.sure, B.sure); } Why = ""; return A ?? B;
    }
    Rock Numbers(float[][] c, Rectangle t, float[] a)
    {
        var one = new float[a.Length]; for (int i = 0; i < one.Length; i++) one[i] = 1; var wt = NoLabel(c, a);
        float s1, s2, s3, u1, u2, u3; List<int> x1, x2, x3;
        string m = Row(a, one, (int)(RowAt[0] * HW), (int)(PX + .5f * HW), PW, out s1, out x1, out u1);
        int mass; if (m.Length < 1 || m.Length > 7 || !int.TryParse(m, out mass) || mass < 1) { Why = "panel seen, mass not read"; return null; }
        int from = x1[0] - 4;                       // the three numbers start in line: nothing left of the mass is part of them
        string r = Row(a, wt, (int)(RowAt[1] * HW), from, from + 80, out s2, out x2, out u2);
        int res; if (!r.EndsWith("%") || !int.TryParse(r.TrimEnd('%'), out res) || res > 100) { Why = "panel seen, resistance not read"; return null; }
        if (Math.Abs(x2[0] - x1[0]) > 5) { Why = "panel seen, resistance cut off"; return null; }
        if (Math.Min(u1, u2) < SURE) { Why = "panel seen, a digit could be either of two"; return null; }
        var k = new Rock { mass = mass, res = res, score = Math.Min(s1, s2), sure = Math.Min(u1, u2) };
        string n = Row(a, wt, (int)(RowAt[2] * HW), from, from + 160, out s3, out x3, out u3); double d;
        bool clear = t.Width >= 105 && s3 >= .72f && u3 >= .03f;       // drawn over its own label: only when it's clear, and not on a 1080p panel
        if (clear && n.IndexOf('.') == n.Length - 3 && n.Length >= 4 && Math.Abs(x3[0] - x1[0]) <= 5 && double.TryParse(n, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) k.inst = d;
        // its colour: what the resistance's brightest parts are made of
        float R = 0, G = 0, B = 0, q = 0; int yc = (int)(RowAt[1] * HW);
        for (int y = yc - 9; y <= yc + 9; y++) for (int x = x2[0] - 7; x <= x2[x2.Count - 1] + 7 && x < PW; x++) { float v = a[y * PW + x]; if (v < 150) continue; R += c[0][y * PW + x]; G += c[1][y * PW + x]; B += c[2][y * PW + x]; q++; }
        if (q > 0) k.tint = (R - G) / q; if (q > 0) k.side = R / q - G / q > 51 ? 1 : G / q - R / q > 45 ? -1 : 0;
        Why = ""; return k;
    }
}

// The scan alert over the game: what the scanned rock is, top middle of the game's screen like the
// other notifications, for
// as long as the number shows and a moment after. Under an invite or beacon if one is showing.
// A window of this app's own like the game overlay: see-through, clicks go through, never takes the
// focus, and hidden from screenshots and OBS - so the scanner never reads it back.
sealed class ScanLabel : Form
{
    string title = "", sub = "", head = ""; Color acc = Color.FromArgb(143, 190, 205);
    Rectangle screen = Rectangle.Empty, drawnScreen = Rectangle.Empty;
    DateTime until = DateTime.MinValue;
    float alpha, drawnAlpha = -1f, drawnScale = -1f;
    Bitmap face; Point at, drawnAt; bool redraw;
    int lastTop;
    public float AlertScale = 1f;                   // Settings > MINING SCAN: S 0.8, M 1, L 1.3 (until 14 Dec: the notifications' size)
    // Settings > OVER THE GAME > MINING SCAN: on or off, background, and where on the game's screen (its middle, % across and down)
    public bool On = true;
    int bgPct = 95; float px = 50f, py = 8f;
    DateTime testUntil = DateTime.MinValue;
    string saidSet = "";
    public Action<string> Log;
    public Func<Rectangle> Avoid;                    // the game overlay's banner, if it's showing: go under it
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 40 };

    public ScanLabel()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(-32000, -32000, 10, 10);
        tick.Tick += delegate { Step(); };
        tick.Start();
    }
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80 | 0x8; return cp; }   // layered, click-through, no focus, no taskbar, on top
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (Environment.GetEnvironmentVariable("SPOONER_OVERLAY_CAPTURE") != "1") Native.SetWindowDisplayAffinity(Handle, 0x11);   // not in screenshots: the scanner must never read it
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; }   // WM_NCHITTEST: HTTRANSPARENT
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }      // WM_MOUSEACTIVATE: never take focus
        base.WndProc(ref m);
    }

    static readonly Dictionary<string, Color> Tier = new Dictionary<string, Color> {
        { "legendary", Color.FromArgb(255, 216, 77) }, { "epic", Color.FromArgb(199, 146, 255) }, { "rare", Color.FromArgb(111, 184, 255) },
        { "uncommon", Color.FromArgb(69, 226, 155) }, { "common", Color.FromArgb(169, 188, 199) }, { "signal", Color.FromArgb(255, 182, 63) },
        { "ok", Color.FromArgb(69, 226, 155) }, { "warn", Color.FromArgb(255, 182, 63) }, { "no", Color.FromArgb(255, 76, 95) } };   // BREAK (15 Dec): can, only just, can't

    // what to say (from the page, which knows the ores)
    public void Say(int rs, string t, string s, string tier, string top = null)
    {
        t = (t ?? "").Trim(); s = (s ?? "").Trim();
        if (t.Length > 28) t = t.Substring(0, 28);
        if (s.Length > 48) s = s.Substring(0, 48);
        Color c; if (!Tier.TryGetValue(tier ?? "", out c)) c = Color.FromArgb(143, 190, 205);
        string h = !string.IsNullOrEmpty(top) ? (top.Length > 40 ? top.Substring(0, 40) : top) : "MINING SCAN · " + rs.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " RS";
        if (t == title && s == sub && c == acc && h == head) return;
        title = t; sub = s; acc = c; head = h; redraw = true;
    }
    // the number was read (on this screen): the alert stays while it keeps being read
    public void Seen(Rectangle number)
    {
        until = DateTime.Now.AddSeconds(2.5);
        var scr = Screen.FromRectangle(number).Bounds;
        if (scr != screen) { screen = scr; redraw = true; }
    }
    public void Gone() { until = DateTime.Now; }
    // { type:'scan-ov', on, size:'s'|'m'|'l', bg:30-100, x, y (% of the screen, the alert's middle) }
    public void Set(string json)
    {
        Dictionary<string, object> m;
        try { m = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); } catch { return; }
        object o;
        On = !(m.TryGetValue("on", out o) && o is bool) || (bool)o;
        string sz = m.TryGetValue("size", out o) && o != null ? o.ToString() : "m";
        AlertScale = sz == "s" ? 0.8f : sz == "l" ? 1.3f : 1f;
        int b = (int)Num(m, "bg", 95); b = Math.Max(30, Math.Min(100, b));
        if (b != bgPct) { bgPct = b; redraw = true; }
        px = (float)Math.Max(0, Math.Min(100, Num(m, "x", 50))); py = (float)Math.Max(0, Math.Min(100, Num(m, "y", 8)));
        string now = (On ? "on" : "off") + ", size " + sz + ", background " + bgPct + "%, " + (px == 50f && py == 8f ? "top middle" : px.ToString("0") + "% across, " + py.ToString("0") + "% down");
        if (now != saidSet) { saidSet = now; if (Log != null) Log("mining scan alert: " + now); }
    }
    static double Num(Dictionary<string, object> m, string k, double d)
    {
        object o; double v;
        return m.TryGetValue(k, out o) && o != null && double.TryParse(Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : d;
    }
    // TEST: a made-up scan for 6 seconds, on the screen of whatever is in front
    public void Test()
    {
        Say(9555, "Stileron", "3 ROCKS \u00b7 LEGENDARY", "legendary");
        var scr = Screen.FromHandle(Native.GetForegroundWindow()).Bounds;
        if (scr != screen) { screen = scr; redraw = true; }
        until = testUntil = DateTime.Now.AddSeconds(6);
    }
    public void Clear() { title = ""; until = DateTime.Now; }

    void Step()
    {
        if (testUntil != DateTime.MinValue && DateTime.Now >= testUntil) { testUntil = DateTime.MinValue; title = ""; }   // the test's made-up ore isn't kept
        bool show = On && title != "" && DateTime.Now < until && !screen.IsEmpty;
        alpha = show ? Math.Min(1f, alpha + 0.34f) : Math.Max(0f, alpha - 0.12f);   // in over ~120 ms (was 200)
        if (alpha <= 0f) { if (Visible) { Hide(); drawnAlpha = -1f; } return; }
        float s = Math.Max(0.8f, Math.Min(2.5f, screen.Height / 1080f)) * AlertScale;
        if (face == null || redraw || s != drawnScale) { Render(s); redraw = false; drawnScale = s; drawnAt = new Point(int.MinValue, 0); }
        // where it was placed (top middle unless moved), kept on the screen; under the game overlay's banner if they'd overlap
        int x = screen.Left + (int)(px / 100f * screen.Width) - face.Width / 2, y = screen.Top + (int)(py / 100f * screen.Height) - face.Height / 2;
        x = Math.Max(screen.Left, Math.Min(screen.Right - face.Width, x)); y = Math.Max(screen.Top, Math.Min(screen.Bottom - face.Height, y));
        Rectangle av = Avoid != null ? Avoid() : Rectangle.Empty;
        if (!av.IsEmpty && av.IntersectsWith(new Rectangle(x, y, face.Width, face.Height))) y = av.Bottom + (int)(10 * s);
        at = new Point(x, y);
        if (at != drawnAt || Math.Abs(alpha - drawnAlpha) > 0.01f) { drawnAt = at; Push(); }
        if (!Visible) { Native.ShowWindow(Handle, 4); lastTop = Environment.TickCount; Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }
        else if (Environment.TickCount - lastTop > 5000)
        {
            lastTop = Environment.TickCount;
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);   // stay on top; don't move, size or activate
        }
    }

    // like the game overlay's banner:
    //   MINING SCAN · 9,555 RS
    //   Stileron
    //   3 ROCKS · LEGENDARY
    void Render(float s)
    {
        using (var fHead = new Font(GameOverlay.Cond(), 13f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fName = new Font(GameOverlay.Cond(), 28f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fSub = new Font(GameOverlay.Cond(), 13f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            string hh = GameOverlay.Spaced(head), st = GameOverlay.Spaced(sub);
            SizeF a, b, c;
            using (var probe = new Bitmap(1, 1)) using (var pg = Graphics.FromImage(probe))
            { pg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; a = pg.MeasureString(hh, fHead); b = pg.MeasureString(title, fName); c = pg.MeasureString(st, fSub); }
            float padX = 24 * s, padT = 14 * s;
            int w = (int)Math.Max(320 * s, Math.Max(a.Width, Math.Max(b.Width, c.Width)) + padX + 20 * s);
            float yName = padT + 20 * s, ySub = yName + 34 * s;
            int h = (int)(ySub + (sub != "" ? 20 * s : 0) + 14 * s);
            if (face != null) face.Dispose();
            face = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(face))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                float r = 10 * s, pad = 2 * s;
                var box = new RectangleF(pad, pad, w - 2 * pad, h - 2 * pad);
                using (var path = Round(box, r))
                {
                    using (var fill = new SolidBrush(Color.FromArgb((int)(bgPct * 2.55f), 9, 20, 27))) g.FillPath(fill, path);   // BACKGROUND (14 Dec)
                    var clip = g.Clip; g.SetClip(path);
                    using (var stripe = new SolidBrush(acc)) g.FillRectangle(stripe, box.Left, box.Top, 7 * s, box.Height);
                    g.Clip = clip;
                    using (var pen = new Pen(Color.FromArgb(230, acc), 1.6f * s)) g.DrawPath(pen, path);
                }
                var one = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
                using (var cHead = new SolidBrush(Color.FromArgb(143, 190, 205))) g.DrawString(hh, fHead, cHead, new RectangleF(padX, padT, w - padX, 18 * s), one);
                using (var cName = new SolidBrush(Color.FromArgb(246, 250, 252))) g.DrawString(title, fName, cName, new RectangleF(padX - 1 * s, yName, w - padX, 34 * s), one);
                if (sub != "") using (var cSub = new SolidBrush(acc)) g.DrawString(st, fSub, cSub, new RectangleF(padX, ySub, w - padX, 18 * s), one);
            }
        }
    }
    static System.Drawing.Drawing2D.GraphicsPath Round(RectangleF b, float r)
    {
        var p = new System.Drawing.Drawing2D.GraphicsPath(); float d = r * 2;
        p.AddArc(b.Left, b.Top, d, d, 180, 90); p.AddArc(b.Right - d, b.Top, d, d, 270, 90);
        p.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90); p.AddArc(b.Left, b.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    // for a test picture of it (scratch harness)
    public Bitmap Picture(float s) { Render(s); return face; }
    void Push()
    {
        var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = (byte)(alpha * 255), AlphaFormat = 1 };
        var dst = new Native.POINT { X = at.X, Y = at.Y };
        var size = new Native.SIZE { cx = face.Width, cy = face.Height };
        var src = new Native.POINT { X = 0, Y = 0 };
        drawnAlpha = alpha;
        IntPtr scr = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(scr), hb = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hb = face.GetHbitmap(Color.FromArgb(0));
            old = Native.SelectObject(mem, hb);
            Native.UpdateLayeredWindow(Handle, scr, ref dst, ref size, mem, ref src, 0, ref blend, 2);   // ULW_ALPHA
        }
        finally
        {
            if (old != IntPtr.Zero) Native.SelectObject(mem, old);
            if (hb != IntPtr.Zero) Native.DeleteObject(hb);
            Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, scr);
        }
    }
}

// ------------------------------------------------------------ stick inputs
// Every stick, throttle and pedal set, read through Raw Input: it arrives with the game in front
// (proven 7 Dec in flight; winmm's joystick calls said a plugged-in stick was unplugged).
// Only listens while the strip is showing. Each device's newest report is kept as it arrives and
// read through the HID parser only when the strip draws (30 a second), not per report (up to 1000 a second).
sealed class StickReader : NativeWindow
{
    [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort page, usage; public int flags; public IntPtr target; }
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, int n, int size);
    [DllImport("user32.dll")] static extern int GetRawInputData(IntPtr h, int cmd, IntPtr data, ref int size, int hdr);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetRawInputDeviceInfo(IntPtr dev, int cmd, IntPtr data, ref int size);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr pp, byte[] caps);
    [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int type, byte[] caps, ref ushort len, IntPtr pp);
    [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out int value, IntPtr pp, byte[] report, int len);
    [DllImport("hid.dll")] static extern int HidP_GetUsages(int type, ushort page, ushort link, ushort[] list, ref int len, IntPtr pp, byte[] report, int rlen);
    [DllImport("hid.dll")] static extern int HidP_MaxUsageListLength(int type, ushort page, IntPtr pp);
    const int OK = 0x00110000;

    class Axis { public ushort usage, link; public int lo, hi, nth; }
    class Dev { public string pid = "", name = ""; public IntPtr pp; public bool ids; public int maxBtn; public List<Axis> axes = new List<Axis>(); public Dictionary<int, byte[]> reports = new Dictionary<int, byte[]>(); }
    readonly Dictionary<IntPtr, Dev> devs = new Dictionary<IntPtr, Dev>();
    readonly Action<string> log;
    IntPtr buf = IntPtr.Zero; int bufSize;
    bool on;
    public int Changes;                            // goes up with every report: the strip redraws only when something moved

    public StickReader(Action<string> log) { this.log = log; CreateHandle(new CreateParams()); }   // a hidden window that's never shown

    public void Listen(bool want)
    {
        if (want == on) return;
        on = want;
        var list = new RAWINPUTDEVICE[3];
        ushort[] kinds = { 4, 5, 8 };                                  // joystick, gamepad, multi-axis (some pedals and throttles)
        for (int i = 0; i < 3; i++) list[i] = new RAWINPUTDEVICE { page = 1, usage = kinds[i], flags = want ? 0x100 : 0x1, target = want ? Handle : IntPtr.Zero };   // INPUTSINK: in the background too / REMOVE
        if (!RegisterRawInputDevices(list, 3, Marshal.SizeOf(typeof(RAWINPUTDEVICE)))) log("stick inputs: could not " + (want ? "listen to" : "stop listening to") + " the sticks (" + Marshal.GetLastWin32Error() + ")");
        if (!want) foreach (var d in devs.Values) if (d != null) d.reports.Clear();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x00FF) { try { Take(m.LParam); } catch { } }      // WM_INPUT
        base.WndProc(ref m);
    }
    void Take(IntPtr h)
    {
        int hdr = IntPtr.Size == 8 ? 24 : 16, size = 0;
        GetRawInputData(h, 0x10000003, IntPtr.Zero, ref size, hdr);
        if (size <= 0) return;
        if (size > bufSize) { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); buf = Marshal.AllocHGlobal(size); bufSize = size; }
        if (GetRawInputData(h, 0x10000003, buf, ref size, hdr) != size || Marshal.ReadInt32(buf) != 2) return;   // RIM_TYPEHID
        IntPtr dev = Marshal.ReadIntPtr(buf, 8);
        Dev d;
        if (!devs.TryGetValue(dev, out d)) { d = Learn(dev); devs[dev] = d; }
        if (d == null) return;
        int each = Marshal.ReadInt32(buf, hdr), count = Marshal.ReadInt32(buf, hdr + 4);
        if (each <= 0 || each > 4096) return;
        for (int r = 0; r < count; r++)
        {
            int key = 0;
            if (d.ids) key = Marshal.ReadByte(buf, hdr + 8 + r * each);
            byte[] rep;
            if (!d.reports.TryGetValue(key, out rep) || rep.Length != each) d.reports[key] = rep = new byte[each];
            Marshal.Copy(buf + hdr + 8 + r * each, rep, 0, each);
        }
        Changes++;
    }
    Dev Learn(IntPtr h)
    {
        try
        {
            var d = new Dev();
            int n = 0; GetRawInputDeviceInfo(h, 0x20000007, IntPtr.Zero, ref n);          // RIDI_DEVICENAME
            IntPtr nb = Marshal.AllocHGlobal(n * 2 + 2);
            try { GetRawInputDeviceInfo(h, 0x20000007, nb, ref n); d.name = Marshal.PtrToStringUni(nb) ?? ""; } finally { Marshal.FreeHGlobal(nb); }
            var pm = System.Text.RegularExpressions.Regex.Match(d.name, "PID_([0-9A-F]{4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            d.pid = pm.Success ? pm.Groups[1].Value.ToLowerInvariant() : "";
            int ps = 0; GetRawInputDeviceInfo(h, 0x20000005, IntPtr.Zero, ref ps);       // RIDI_PREPARSEDDATA
            if (ps <= 0) return null;
            d.pp = Marshal.AllocHGlobal(ps); GetRawInputDeviceInfo(h, 0x20000005, d.pp, ref ps);
            var caps = new byte[64]; HidP_GetCaps(d.pp, caps);
            ushort nv = BitConverter.ToUInt16(caps, 48);                                    // NumberInputValueCaps
            if (nv > 0)
            {
                var vc = new byte[72 * nv]; ushort len = nv;
                if (HidP_GetValueCaps(0, vc, ref len, d.pp) == OK)
                    for (int i = 0; i < len; i++)
                    {
                        int o = i * 72;
                        if (BitConverter.ToUInt16(vc, o) != 1) continue;                     // generic desktop only
                        if (vc[o + 2] != 0) d.ids = true;                                   // reports carry an id byte
                        bool range = vc[o + 12] != 0; ushort bits = BitConverter.ToUInt16(vc, o + 18);
                        int lo = BitConverter.ToInt32(vc, o + 40), hi = BitConverter.ToInt32(vc, o + 44);
                        if (hi < lo && bits > 0 && bits < 32) { lo &= (1 << bits) - 1; hi &= (1 << bits) - 1; }
                        ushort u0 = BitConverter.ToUInt16(vc, o + 56), u1 = range ? BitConverter.ToUInt16(vc, o + 58) : u0;
                        for (int u = u0; u <= u1 && u < 0x40; u++)
                        {
                            int nth = 0; foreach (var a in d.axes) if (a.usage == u) nth++;
                            d.axes.Add(new Axis { usage = (ushort)u, link = BitConverter.ToUInt16(vc, o + 6), lo = lo, hi = hi, nth = nth });
                        }
                    }
            }
            d.maxBtn = Math.Max(0, HidP_MaxUsageListLength(0, 9, d.pp));
            log("stick inputs: found " + (d.pid != "" ? "PID " + d.pid.ToUpperInvariant() : "a device") + " - " + d.axes.Count + " axes, up to " + d.maxBtn + " buttons");
            return d;
        }
        catch (Exception e) { log("stick inputs: could not read a device: " + e.Message); return null; }
    }

    // -1..1 (right / back positive, as the stick sends it); NaN when that stick or axis isn't there
    public double Value(string pid, int usage, int nth)
    {
        foreach (var d in devs.Values)
        {
            if (d == null || d.pid != pid) continue;
            foreach (var a in d.axes)
            {
                if (a.usage != usage || a.nth != nth) continue;
                foreach (var rep in d.reports.Values)
                {
                    int v;
                    if (HidP_GetUsageValue(0, 1, a.link, a.usage, out v, d.pp, rep, rep.Length) != OK) continue;
                    return a.hi > a.lo ? Math.Max(-1.0, Math.Min(1.0, (v - a.lo) * 2.0 / (a.hi - a.lo) - 1)) : 0;
                }
            }
        }
        return double.NaN;
    }
    public bool Button(string pid, int n)
    {
        foreach (var d in devs.Values)
        {
            if (d == null || d.pid != pid || d.maxBtn <= 0) continue;
            var list = new ushort[d.maxBtn];
            foreach (var rep in d.reports.Values)
            {
                int len = d.maxBtn;
                if (HidP_GetUsages(0, 9, 0, list, ref len, d.pp, rep, rep.Length) != OK) continue;
                for (int i = 0; i < len; i++) if (list[i] == n) return true;
            }
        }
        return false;
    }
}

// The strip: what your ship is being told to do, from any stick, pedal, button or key -
//        [ BOOST ]     [  ROLL  ]
//   [U/D][STRAFE ]     [PITCH·YAW]
// The page works out from your keybinds what feeds each movement (sticks with the game's own invert,
// buttons, keys) and sends it (inputs-set); this draws it over the game, where you placed it. Keys are
// read as held / not held (GetAsyncKeyState) for the bound keys only: nothing is kept or written down.
// Unlike the notifications it isn't hidden from capture: a streamer may want it on stream.
sealed class InputStrip : Form
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    class Src { public string d = ""; public int u, n, b; public float s = 1, c; }     // a stick axis (u, n) or button (b); game value = calibrated raw * s
    class Hold { public float v = 1; public int[] k = new int[0]; public Src btn; }     // keys held together, or a stick button: pushes v (+1 / -1)
    class Role { public List<Src> ax = new List<Src>(); public List<Hold> hold = new List<Hold>(); public bool Any { get { return ax.Count + hold.Count > 0; } } }
    class Dot { public float x, y; public int t; }
    readonly StickReader sticks;
    readonly Action<string> log, reply;
    Dictionary<string, Role> roles = new Dictionary<string, Role>();
    readonly Dictionary<string, List<Dot>> trails = new Dictionary<string, List<Dot>>();
    public bool On; public bool Seated;
    bool always; float size = 1f; int bg = 55; float px = 50, py = 88;
    DateTime testUntil = DateTime.MinValue, calAt = DateTime.MinValue;
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 33 };
    Bitmap face; Point at;
    int drawnChanges = -1, drawnKeys = -1, gameSeen = int.MinValue, lastTop, fgChecked;
    bool dirty = true, fading;
    Rectangle drawnScreen = Rectangle.Empty;
    IntPtr lastGame = IntPtr.Zero, fgSeen = IntPtr.Zero; bool fgIsGame;
    string said = "";

    public InputStrip(Action<string> log, Action<string> reply)
    {
        this.log = log; this.reply = reply;
        sticks = new StickReader(log);
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(-32000, -32000, 10, 10);
        tick.Tick += delegate { try { Step(); } catch (Exception e) { log("stick inputs: " + e.Message); tick.Interval = 1000; } };
        tick.Start();
    }
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80 | 0x8; return cp; }   // layered, click-through, no focus, no taskbar, on top
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; }   // clicks go to the game
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }      // never take focus
        base.WndProc(ref m);
    }

    // { type:'inputs-set', on, when:'seat'|'always', size:'s'|'m'|'l', bg:0-90, x, y (% of the screen),
    //   roles: { lat|lon|vert|pitch|yaw|roll|boost: { ax:[{d,u,n,s}], hold:[{v, k:[vk..]} | {v, d, b}] } },
    //   cal: { "pid:usage:n": centre } }
    // d: the stick's USB product number; u: the HID axis (0x30 X ... 0x36 slider); n: which of that kind; b: a button number
    public void Set(string json)
    {
        Dictionary<string, object> m;
        try { m = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); } catch { return; }
        On = Bool(m, "on"); always = Str(m, "when") == "always";
        string sz = Str(m, "size"); size = sz == "s" ? 0.8f : sz == "l" ? 1.3f : 1f;
        bg = Math.Max(0, Math.Min(90, (int)Num(m, "bg", 55)));
        px = (float)Math.Max(0, Math.Min(100, Num(m, "x", 50))); py = (float)Math.Max(0, Math.Min(100, Num(m, "y", 88)));
        var cal = Obj(m, "cal");
        var rs = new Dictionary<string, Role>();
        var ro = Obj(m, "roles");
        if (ro != null)
            foreach (string name in new[] { "lat", "lon", "vert", "pitch", "yaw", "roll", "boost" })
            {
                var rd = Obj(ro, name); if (rd == null) continue;
                var r = new Role();
                foreach (var a in List(rd, "ax"))
                {
                    var s = new Src { d = Str(a, "d").ToLowerInvariant(), u = (int)Num(a, "u", 0), n = (int)Num(a, "n", 0), s = Num(a, "s", 1) < 0 ? -1f : 1f };
                    object c; if (cal != null && cal.TryGetValue(s.d + ":" + s.u + ":" + s.n, out c)) { double cv; if (double.TryParse(Convert.ToString(c, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out cv)) s.c = (float)Math.Max(-0.5, Math.Min(0.5, cv)); }
                    if (s.d != "" && r.ax.Count < 4) r.ax.Add(s);
                }
                foreach (var h in List(rd, "hold"))
                {
                    var hd = new Hold { v = Num(h, "v", 1) < 0 ? -1f : 1f };
                    object ko; var kl = h.TryGetValue("k", out ko) ? ko as System.Collections.ArrayList : null;
                    if (kl != null) { var ks = new List<int>(); foreach (object k in kl) { int vk; if (int.TryParse(Convert.ToString(k), out vk) && vk > 0 && vk < 256) ks.Add(vk); } hd.k = ks.ToArray(); }
                    if (Str(h, "d") != "") hd.btn = new Src { d = Str(h, "d").ToLowerInvariant(), b = (int)Num(h, "b", 0) };
                    if ((hd.k.Length > 0 && hd.k.Length <= 3 || hd.btn != null) && r.hold.Count < 8) r.hold.Add(hd);
                }
                if (r.Any) rs[name] = r;
            }
        roles = rs; dirty = true;
        string now = (On ? "on" : "off") + (always ? ", always" : ", in a seat") + ", " + string.Join(" ", new List<string>(rs.Keys).ToArray());
        if (now != said) { said = now; log("stick inputs " + now); }
    }
    public void Test() { testUntil = DateTime.Now.AddSeconds(10); dirty = true; }
    // CALIBRATE: hands off the sticks; a second and a half later, where each stick rests becomes its centre
    public void Calibrate() { calAt = DateTime.Now.AddMilliseconds(1500); sticks.Listen(true); }
    void FinishCalibrate()
    {
        calAt = DateTime.MinValue;
        var parts = new List<string>(); var seen = new HashSet<string>();
        foreach (var r in roles.Values)
            foreach (var a in r.ax)
            {
                string key = a.d + ":" + a.u + ":" + a.n; if (!seen.Add(key)) continue;
                double raw = sticks.Value(a.d, a.u, a.n); if (double.IsNaN(raw) || Math.Abs(raw) > 0.5) continue;   // not heard from, or held over
                parts.Add("\"" + key + "\":" + raw.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture));
            }
        log("stick inputs: calibrated " + parts.Count + " axes");
        reply("{\"type\":\"inputs-cal\",\"cal\":{" + string.Join(",", parts.ToArray()) + "}}");
    }
    static Dictionary<string, object> Obj(Dictionary<string, object> m, string k) { object o; return m.TryGetValue(k, out o) ? o as Dictionary<string, object> : null; }
    static List<Dictionary<string, object>> List(Dictionary<string, object> m, string k)
    {
        var r = new List<Dictionary<string, object>>(); object o;
        if (m.TryGetValue(k, out o) && o is System.Collections.ArrayList) foreach (object x in (System.Collections.ArrayList)o) { var d = x as Dictionary<string, object>; if (d != null) r.Add(d); }
        return r;
    }
    static string Str(Dictionary<string, object> m, string k) { object o; return m.TryGetValue(k, out o) && o != null ? o.ToString() : ""; }
    static bool Bool(Dictionary<string, object> m, string k) { object o; return m.TryGetValue(k, out o) && o is bool && (bool)o; }
    static double Num(Dictionary<string, object> m, string k, double def) { object o; double v; return m.TryGetValue(k, out o) && o != null && double.TryParse(Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : def; }

    // ------------------------------------------------ values
    static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
    bool Held(Hold h)
    {
        if (h.btn != null) return sticks.Button(h.btn.d, h.btn.b);
        foreach (int k in h.k) if (!Down(k)) return false;
        return h.k.Length > 0;
    }
    static double Cal(double v, float c) { return v >= c ? (c >= 1 ? 0 : (v - c) / (1 - c)) : (c <= -1 ? 0 : (v - c) / (1 + c)); }
    // the movement asked for, -1..1 (+ = right / forward / up / nose up / roll right); NaN = nothing heard
    double Get(string name)
    {
        Role r; if (!roles.TryGetValue(name, out r)) return double.NaN;
        double v = 0; bool any = false;
        foreach (var a in r.ax) { double raw = sticks.Value(a.d, a.u, a.n); if (double.IsNaN(raw)) continue; any = true; v += Cal(raw, a.c) * a.s; }
        foreach (var h in r.hold) { any = true; if (Held(h)) v += h.v; }
        return any ? Math.Max(-1, Math.Min(1, v)) : double.NaN;
    }
    bool Lit(string name) { Role r; if (!roles.TryGetValue(name, out r)) return false; foreach (var h in r.hold) if (Held(h)) return true; return false; }
    bool Has(string name) { return roles.ContainsKey(name); }
    // which bound keys are down, as one number: the strip redraws when it changes
    int KeySig()
    {
        int sig = 17;
        foreach (var r in roles.Values) foreach (var h in r.hold) if (h.btn == null) sig = sig * 31 + (Held(h) ? 1 : 0);
        return sig;
    }

    // the game's window, when it's in front (asked of Windows at most every half second per window)
    IntPtr Game(bool test)
    {
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == Handle) return IntPtr.Zero;
        if (test || GameOverlay.AnyWindow) return fg;
        if (fg != fgSeen || Environment.TickCount - fgChecked > 500) { fgSeen = fg; fgChecked = Environment.TickCount; fgIsGame = Keys.GameInFront() != null; }
        if (!fgIsGame) return IntPtr.Zero;
        int st;
        if (Native.SHQueryUserNotificationState(out st) == 0 && st == 3) return IntPtr.Zero;   // exclusive fullscreen: nothing shows over it
        return fg;
    }

    void Step()
    {
        if (calAt != DateTime.MinValue && DateTime.Now >= calAt) FinishCalibrate();
        bool test = DateTime.Now < testUntil;
        bool want = roles.Count > 0 && (On && (always || Seated) || test);
        IntPtr game = want ? Game(test) : IntPtr.Zero;
        if (game != IntPtr.Zero) { gameSeen = Environment.TickCount; lastGame = game; }
        bool show = want && Environment.TickCount - gameSeen < 700;
        sticks.Listen(show || calAt != DateTime.MinValue);
        if (!show) { if (Visible) Hide(); return; }
        Rectangle scr = Screen.FromHandle(lastGame != IntPtr.Zero ? lastGame : Native.GetForegroundWindow()).Bounds;
        int keys = KeySig();
        if (dirty || fading || sticks.Changes != drawnChanges || keys != drawnKeys || scr != drawnScreen)
        {
            drawnChanges = sticks.Changes; drawnKeys = keys; dirty = false; drawnScreen = scr;
            Render(scr); Push();
        }
        if (!Visible) { Native.ShowWindow(Handle, 4); lastTop = Environment.TickCount; Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }
        else if (Environment.TickCount - lastTop > 5000)
        {
            lastTop = Environment.TickCount;
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
        }
    }

    // ------------------------------------------------ drawing (sizes at 1080p, medium)
    // [U/D][STRAFE]  [BOOST over ROLL, in the middle]  [PITCH · YAW]  
    const float BASE = 1.25f;                                                            // medium at 1080p: bigger than the first cut
    const float BOX = 120, BAR = 14, MIDW = 100, MIDH = 22, MGAP = 10, SGAP = 8, GAP = 16, LAB = 18, PADX = 16, PADT = 12, PADB = 6;
    static readonly Color Cyan = Color.FromArgb(95, 216, 245), Bright = Color.FromArgb(155, 232, 250), Amber = Color.FromArgb(255, 182, 63), Muted = Color.FromArgb(143, 169, 182);

    void Render(Rectangle scr)
    {
        float s = Math.Max(0.8f, Math.Min(2.5f, scr.Height / 1080f)) * size * BASE;
        bool ud = Has("vert"), strafe = Has("lat") || Has("lon"), fly = Has("pitch") || Has("yaw"), roll = Has("roll"), boost = Has("boost");
        var cols = new List<string>();
        if (ud) cols.Add("ud");
        if (strafe) cols.Add("strafe");
        if (roll || boost) cols.Add("mid");
        if (fly) cols.Add("fly");
        if (cols.Count == 0) return;
        float udW = BAR + 14;
        float W = PADX * 2, H = PADT + BOX + LAB + PADB;
        for (int i = 0; i < cols.Count; i++) { W += cols[i] == "ud" ? udW : cols[i] == "mid" ? MIDW : BOX; if (i > 0) W += cols[i - 1] == "ud" ? SGAP : GAP; }
        int bw = (int)Math.Ceiling(W * s), bh = (int)Math.Ceiling(H * s);
        if (face == null || face.Width != bw || face.Height != bh) { if (face != null) face.Dispose(); face = new Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppArgb); }
        int cx = scr.Left + (int)(px / 100f * scr.Width) - bw / 2, cy = scr.Top + (int)(py / 100f * scr.Height) - bh / 2;
        at = new Point(Math.Max(scr.Left, Math.Min(scr.Right - bw, cx)), Math.Max(scr.Top, Math.Min(scr.Bottom - bh, cy)));
        fading = false;
        using (var fLab = new Font(GameOverlay.Cond(), 10.5f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fIn = new Font(GameOverlay.Cond(), 11f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var g = Graphics.FromImage(face))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(s, s);
            int fillA = (int)(bg * 2.55f);
            using (var path = Round(new RectangleF(1, 1, W - 2, H - 2), 6))
            {
                if (fillA > 0) using (var b = new SolidBrush(Color.FromArgb(fillA, 5, 12, 19))) g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(56, Cyan), 1)) g.DrawPath(pen, path);
            }
            var centre = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            float yBox = PADT, x = PADX;
            for (int i = 0; i < cols.Count; i++)
            {
                string c = cols[i];
                if (c == "ud")
                {
                    DrawVBar(g, Get("vert"), x + (udW - BAR) / 2, yBox, fillA);
                    Label(g, "U/D", fLab, x, yBox + BOX, udW, centre);
                    x += udW + SGAP; continue;
                }
                if (c == "mid")
                {
                    // level with the middle of the boxes: boost on top, roll under (or whichever one there is, centred)
                    float mid = yBox + BOX / 2, yb = roll && boost ? mid - MGAP / 2 - MIDH : mid - MIDH / 2;
                    if (boost) DrawBoost(g, Lit("boost"), x, yb, MIDW, MIDH, fIn, centre);
                    if (roll) DrawHBar(g, "ROLL", Get("roll"), x, boost ? mid + MGAP / 2 : yb, MIDW, MIDH, fIn, centre);
                    x += MIDW + GAP; continue;
                }
                bool isStrafe = c == "strafe";
                double vx = isStrafe ? Get("lat") : Get("yaw"), vy = isStrafe ? Get("lon") : -Get("pitch");   // the flying box: nose down (stick forward) at the top
                DrawBox(g, c, vx, vy, x, yBox, fillA);
                Label(g, isStrafe ? "STRAFE" : Has("pitch") && Has("yaw") ? "PITCH · YAW" : Has("pitch") ? "PITCH" : "YAW", fLab, x, yBox + BOX, BOX, centre);
                x += BOX + GAP;
            }
        }
    }
    static void Label(Graphics g, string t, Font f, float x, float y, float w, StringFormat centre)
    {
        using (var lb = new SolidBrush(Muted)) g.DrawString(GameOverlay.Spaced(t), f, lb, new RectangleF(x - 10, y + 2, w + 20, LAB), centre);
    }

    void DrawBox(Graphics g, string key, double vx, double vy, float x, float y, int fillA)
    {
        bool missing = double.IsNaN(vx) && double.IsNaN(vy);
        float dx = double.IsNaN(vx) ? 0 : (float)vx, dy = double.IsNaN(vy) ? 0 : (float)vy;
        using (var b = new SolidBrush(Color.FromArgb(Math.Max(110, fillA), 5, 12, 19))) g.FillRectangle(b, x, y, BOX, BOX);
        using (var pen = new Pen(Color.FromArgb(40, Cyan), 1)) { g.DrawLine(pen, x + BOX / 2, y, x + BOX / 2, y + BOX); g.DrawLine(pen, x, y + BOX / 2, x + BOX, y + BOX / 2); }
        using (var pen = new Pen(Color.FromArgb(90, Cyan), 1) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) g.DrawEllipse(pen, x + BOX / 2 - 8, y + BOX / 2 - 8, 16, 16);
        using (var pen = new Pen(Color.FromArgb(115, Cyan), 1)) g.DrawRectangle(pen, x, y, BOX, BOX);
        // full travel: that edge lights up
        Action<bool, float, float, float, float> edge = (lit, x1, y1, x2, y2) => { if (lit) using (var pen = new Pen(Bright, 2.5f)) g.DrawLine(pen, x1, y1, x2, y2); };
        edge(dy > 0.95f, x, y, x + BOX, y); edge(dy < -0.95f, x, y + BOX, x + BOX, y + BOX);
        edge(dx < -0.95f, x, y, x, y + BOX); edge(dx > 0.95f, x + BOX, y, x + BOX, y + BOX);
        float r = BOX / 2 * 0.88f, cx = x + BOX / 2 + dx * r, cy = y + BOX / 2 - dy * r;
        // a short fading trail: where it was over the last quarter second
        List<Dot> trail; if (!trails.TryGetValue(key, out trail)) trails[key] = trail = new List<Dot>();
        int now = Environment.TickCount;
        var last = trail.Count > 0 ? trail[trail.Count - 1] : null;
        if (!missing && (last == null || Math.Abs(last.x - dx) + Math.Abs(last.y - dy) > 0.02f)) trail.Add(new Dot { x = dx, y = dy, t = now });
        trail.RemoveAll(t => now - t.t > 250);
        if (trail.Count > 1) fading = true;
        for (int i = 0; i < trail.Count - 1; i++)
        {
            var t = trail[i]; int a = (int)(80 * (1 - (now - t.t) / 250f));
            if (a > 0) using (var b = new SolidBrush(Color.FromArgb(a, Cyan))) g.FillEllipse(b, x + BOX / 2 + t.x * r - 3.5f, y + BOX / 2 - t.y * r - 3.5f, 7, 7);
        }
        Color dot = missing ? Muted : Cyan;
        using (var b = new SolidBrush(Color.FromArgb(missing ? 0 : 70, dot))) g.FillEllipse(b, cx - 11, cy - 11, 22, 22);
        using (var b = new SolidBrush(dot)) g.FillEllipse(b, cx - 6, cy - 6, 12, 12);
    }
    void DrawVBar(Graphics g, double v, float x, float y, int fillA)
    {
        float f = double.IsNaN(v) ? 0 : (float)v;                                       // up = up
        using (var b = new SolidBrush(Color.FromArgb(Math.Max(110, fillA), 5, 12, 19))) g.FillRectangle(b, x, y, BAR, BOX);
        using (var pen = new Pen(Color.FromArgb(105, Cyan), 1)) g.DrawRectangle(pen, x, y, BAR, BOX);
        using (var pen = new Pen(Color.FromArgb(130, Cyan), 1)) g.DrawLine(pen, x - 3, y + BOX / 2, x + BAR + 3, y + BOX / 2);
        float h = Math.Abs(f) * (BOX / 2 - 2);
        using (var b = new SolidBrush(Math.Abs(f) > 0.95f ? Bright : Cyan)) g.FillRectangle(b, x + 2, f >= 0 ? y + BOX / 2 - h : y + BOX / 2, BAR - 4, h);
    }
    // a bar with its name inside: centre-zero, filling the way it's pushed
    void DrawHBar(Graphics g, string name, double v, float x, float y, float w, float TOP, Font f, StringFormat centre)
    {
        float fv = double.IsNaN(v) ? 0 : (float)v;
        using (var b = new SolidBrush(Color.FromArgb(150, 5, 12, 19))) g.FillRectangle(b, x, y, w, TOP);
        float fw = Math.Abs(fv) * (w / 2 - 2);
        using (var b = new SolidBrush(Color.FromArgb(Math.Abs(fv) > 0.95f ? 255 : 200, Math.Abs(fv) > 0.95f ? Bright : Cyan))) g.FillRectangle(b, fv >= 0 ? x + w / 2 : x + w / 2 - fw, y + 2, fw, TOP - 4);
        using (var pen = new Pen(Color.FromArgb(105, Cyan), 1)) g.DrawRectangle(pen, x, y, w, TOP);
        using (var pen = new Pen(Color.FromArgb(130, Cyan), 1)) g.DrawLine(pen, x + w / 2, y - 2, x + w / 2, y + TOP + 2);
        using (var t = new SolidBrush(Color.FromArgb(230, 234, 246, 251))) g.DrawString(GameOverlay.Spaced(name), f, t, new RectangleF(x, y + 1, w, TOP), centre);
    }
    static void DrawBoost(Graphics g, bool held, float x, float y, float w, float TOP, Font f, StringFormat centre)
    {
        var r = new RectangleF(x, y, w, TOP);
        using (var path = Round(r, 3))
        {
            if (held) using (var b = new SolidBrush(Amber)) g.FillPath(b, path);
            using (var pen = new Pen(Color.FromArgb(held ? 255 : 90, Amber), 1)) g.DrawPath(pen, path);
        }
        using (var t = new SolidBrush(held ? Color.FromArgb(4, 18, 27) : Color.FromArgb(150, Amber))) g.DrawString(GameOverlay.Spaced("BOOST"), f, t, new RectangleF(x, y + 1, w, TOP), centre);
    }

    static System.Drawing.Drawing2D.GraphicsPath Round(RectangleF b, float r)
    {
        var p = new System.Drawing.Drawing2D.GraphicsPath(); float d = r * 2;
        p.AddArc(b.Left, b.Top, d, d, 180, 90); p.AddArc(b.Right - d, b.Top, d, d, 270, 90);
        p.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90); p.AddArc(b.Left, b.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    void Push()
    {
        var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
        var dst = new Native.POINT { X = at.X, Y = at.Y };
        var size = new Native.SIZE { cx = face.Width, cy = face.Height };
        var src = new Native.POINT { X = 0, Y = 0 };
        IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hb = face.GetHbitmap(Color.FromArgb(0));
            old = Native.SelectObject(mem, hb);
            Native.UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);
        }
        finally
        {
            if (old != IntPtr.Zero) Native.SelectObject(mem, old);
            if (hb != IntPtr.Zero) Native.DeleteObject(hb);
            Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }
}

static class Program
{
    [STAThread]
    static void Main()
    {
        // real pixels on every screen, so the window lands exactly on the Edge
        try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
        catch { try { Native.SetProcessDpiAwareness(2); } catch { } }
        bool first;
        string me = Path.GetDirectoryName(Path.GetDirectoryName(Application.ExecutablePath)) ?? "";
        var one = new Mutex(true, "SpoonerSystems_" + me.Replace('\\', '_').Replace(':', '_').Replace(' ', '_'), out first);
        if (!first) return;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        // never leave the cursor fenced in, however the app ends
        Application.ApplicationExit += delegate { DashForm.FreeCursor(); };
        // a crash leaves a file behind (data\crash-*.txt) for testers to send (29 Nov)
        AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { Crash("the app stopped", e.ExceptionObject); DashForm.FreeCursor(); };
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { Crash("an error the app carried on from", e.Exception); };
        Application.Run(new DashForm());
        GC.KeepAlive(one);
    }

    // what went wrong, the version, Windows and the screens: one file per crash, a line in app.log
    public static void Crash(string what, object ex)
    {
        try
        {
            string root = Path.GetDirectoryName(Path.GetDirectoryName(Application.ExecutablePath)) ?? "";
            string data = Path.Combine(root, "data");
            Directory.CreateDirectory(data);
            string ver = "dev";
            try { ver = File.ReadAllText(Path.Combine(root, "VERSION")).Trim(); } catch { }
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Spooner Systems " + ver + " - " + what + " - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Windows " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " 64-bit" : ""));
            try { foreach (var sc in Screen.AllScreens) sb.AppendLine("screen " + sc.DeviceName + " " + sc.Bounds + (sc.Primary ? " primary" : "")); } catch { }
            sb.AppendLine();
            sb.AppendLine(ex == null ? "(no details)" : ex.ToString());
            string name = "crash-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt";
            File.WriteAllText(Path.Combine(data, name), sb.ToString());
            string first = ex == null ? "" : ex.ToString().Split('\n')[0].Trim();
            File.AppendAllText(Path.Combine(data, "app.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss  ") + "CRASH: " + what + ": " + first + " (see " + name + ")\r\n");
        }
        catch { }
    }
}

class Settings
{
    public string monitor = "";            // \\.\DISPLAY5; empty = the 32:9 one
    public bool hideFromCapture = true;
    public string python = "";             // pythonw.exe; empty = found on PATH
    public bool devTools = false;
    public int port = 7820;                // the service's port; a second copy uses another
    public string name = "Spooner Systems";
    public string mode = "edge";           // "edge": fills a screen; "window": a floating window
    public int winX = 0, winY = 0, winW = 0, winH = 0;   // window mode: where it was left (0 = not yet)
    public bool pinned = false;            // window mode: kept on top
    public bool overlay = true;            // the game overlay: invites and beacons over the game (1 Dec); asked on first start, tray to change
    public string overlaySize = "m";       // s / m / l (Settings > ON-SCREEN NOTIFICATIONS)
    public bool scan = false;              // MINING > AUTO-READ: the scan number read off the screen (13 Dec); off until switched on
    public string bind = "";               // the service's address: "127.0.0.1" keeps it to this PC; empty = its own default
    public string wide = "";               // SCREEN SHAPE: the wide window VERTICAL left, to go back to: "x,y,w,h,filled,mode,monitor"
    public string tall = "";               // and the tall window as you last left it: "x,y,w,h"
}

// where a dragged pop-out would land (21 Dec, COMBINED POP-OUTS): a see-through block over that side of the other window
sealed class DropMark : Form
{
    public DropMark()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(95, 216, 245); Opacity = 0.42;
    }
    public void Mark(Rectangle b)
    {
        if (Bounds != b) Bounds = b;
        if (!Visible) Show();
        Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);   // over the one being dragged; no size, move or focus
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int c = Math.Max(8, Math.Min(26, Math.Min(Width, Height) / 4)), x = Width / 2, y = Height / 2;
        using (var p = new Pen(Color.FromArgb(4, 8, 13), Math.Max(2, c / 5))) { e.Graphics.DrawLine(p, x - c, y, x + c, y); e.Graphics.DrawLine(p, x, y - c, x, y + c); }
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x8; return p; } }   // no focus, no taskbar, clicks go through, on top
}

class DashForm : Form
{
    const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x00000080;
    const int WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3;
    const int WM_POINTERACTIVATE = 0x024B, PA_NOACTIVATE = 3;
    const int WM_DISPLAYCHANGE = 0x007E, WM_DPICHANGED = 0x02E0;
    static string URL = "http://127.0.0.1:7820/";
    const int MIN_W = 960, MIN_H = 540, MAX_W = 2560, MAX_H = 1080;
    const double A_MIN = 16.0 / 9, A_MAX = 32.0 / 9;
    // a tall window (SCREEN SHAPE > VERTICAL, 21 Dec): the same shapes stood up, narrower allowed. Its long side 720 to 4000, its short side 400 to 1080
    const int T_MIN_W = 400, T_MIN_H = 720, T_MAX_W = 1080, T_MAX_H = 4000;
    static Size MinSize(bool tall) { return tall ? new Size(T_MIN_W, T_MIN_H) : new Size(MIN_W, MIN_H); }
    bool windowed;                           // decided once at start: "window", or "auto" with no 32:9 screen
    bool Windowed { get { return windowed; } }
    static bool HasWideScreen()
    {
        foreach (var s in Screen.AllScreens) if (IsWide(s)) return true;
        return false;
    }

    readonly string root, data, settingsPath, logPath;
    Settings cfg = new Settings();
    CoreWebView2Environment env;
    CoreWebView2Controller ctl;               // the composition controller, or a plain one if that failed
    CoreWebView2CompositionController comp;
    CoreWebView2 core;
    IDCompositionDevice dcomp; IDCompositionTarget dtarget; object dvisual;
    bool tracking;
    bool locked;                              // the page says the cockpit is locked
    bool fenced; Native.RECT fence;           // our ClipCursor is in force
    System.Windows.Forms.Timer lockTimer;
    NotifyIcon tray;
    Process server;
    System.Windows.Forms.Timer keeper;

    // One tab in its own window: the same window class, showing ?solo=<tab>
    // with no tab bar. The main window opens them (right-click a tab), shares its web engine
    // with them, and tells its page which tabs are out, so they leave its bar until closed.
    readonly string solo = "";
    readonly DashForm owner;
    readonly Dictionary<string, DashForm> pops = new Dictionary<string, DashForm>();
    bool closingSolo;                          // closed by the person (not by the app quitting)
    bool Solo { get { return solo.Length > 0; } }
    static readonly string[] TABS = { "suit", "flight", "ground", "mfd", "fleet", "org", "keys", "mining", "bp" };   // (14 Dec: "mining" was missing, so its tab never popped out)
    // one org's page in its own window (5 Dec): solo "org:<id>", opened by a right-click on an org anywhere
    static bool IsOrgWin(string s) { return s != null && s.StartsWith("org:"); }
    // one panel or one MFD page in its own small window: solo "panel:<id>" or "mfd:<page>".
    // The page sends the box's size (panelsize); the window keeps that shape, from half to twice the size.
    static readonly System.Text.RegularExpressions.Regex PANEL_KEY = new System.Text.RegularExpressions.Regex("^(panel|mfd):[a-z0-9_]{1,20}$");
    static bool IsPanelWin(string s) { return s != null && PANEL_KEY.IsMatch(s); }
    // several panels in one window: solo "group:<id>", its layout in popouts.json. See COMBINED POP-OUTS below.
    static readonly System.Text.RegularExpressions.Regex GROUP_KEY = new System.Text.RegularExpressions.Regex("^group:[a-z0-9]{1,12}$");
    static bool IsGroupWin(string s) { return s != null && GROUP_KEY.IsMatch(s); }
    static bool CanJoin(string s) { return IsGroupWin(s) || (IsPanelWin(s) && !s.StartsWith("panel:bp_") && !s.StartsWith("panel:mn_")); }   // not the big BLUEPRINTS and MINING ones
    const double PANEL_MIN = 0.5, PANEL_MAX = 2.0;
    double natW, natH;                         // the box's size in screen pixels, at 1x
    static string SoloQuery(string s)
    {
        if (IsOrgWin(s)) return "org&org=" + Uri.EscapeDataString(s.Substring(4));
        if (IsPanelWin(s)) return s.StartsWith("mfd:") ? "panel&mfd=" + s.Substring(4) : "panel&panel=" + s.Substring(6);
        return s;
    }

    public DashForm() : this("", null, null) { }

    public DashForm(string soloTab, DashForm main, CoreWebView2Environment sharedEnv)
    {
        solo = soloTab ?? "";
        owner = main;
        env = sharedEnv;
        if (Keys.Say == null) Keys.Say = Log;
        root = Path.GetDirectoryName(Path.GetDirectoryName(Application.ExecutablePath));   // bin\ -> app folder
        data = Path.Combine(root, "data");
        Directory.CreateDirectory(data);
        settingsPath = Path.Combine(data, "window.json");
        logPath = Path.Combine(data, "app.log");
        LoadSettings();
        if (Solo) LoadPop();
        // the setup, for crash reports: version, mode and every screen
        try
        {
            string ver = "dev";
            try { ver = File.ReadAllText(Path.Combine(root, "VERSION")).Trim(); } catch { }
            var scr = new List<string>();
            foreach (var sc in Screen.AllScreens) scr.Add(sc.DeviceName.Replace(@"\\.\", "") + " " + sc.Bounds.Width + "x" + sc.Bounds.Height + "@" + sc.Bounds.X + "," + sc.Bounds.Y + (sc.Primary ? " primary" : ""));
            Log("version " + ver + ", mode " + cfg.mode + ", Windows " + Environment.OSVersion.Version + ", screens: " + string.Join(" | ", scr.ToArray()));
        }
        catch { }
        URL = "http://127.0.0.1:" + cfg.port + "/";
        windowed = Solo || cfg.mode == "window" || (cfg.mode == "auto" && !HasWideScreen());

        Text = Solo ? cfg.name + " - " + TabName(solo) : cfg.name;
        if (Windowed)
        {
            MinimumSize = IsPanelWin(solo) ? new Size(60, 40) : IsGroupWin(solo) ? new Size(120, 50) : Solo ? new Size(SOLO_MIN_W, SOLO_MIN_H) : MinSize(windowed && cfg.winH > cfg.winW);
            TopMost = cfg.pinned;
        }
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = Windowed;
        BackColor = Color.FromArgb(4, 8, 13);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        Place();

        if (!Solo) BuildTray();
        keeper = new System.Windows.Forms.Timer();
        keeper.Interval = 3000;
        keeper.Tick += delegate { Place(); };
        keeper.Start();
        lockTimer = new System.Windows.Forms.Timer();
        lockTimer.Interval = 200;
        lockTimer.Tick += delegate { PinCheck(); Fence(); Home(); if (alpha < 255 || ghost || shownAlpha >= 0) KeepAlpha(false); };
        lockTimer.Start();
        Load += async delegate { await Start(); };
    }

    // ------------------------------------------------------------ never take focus
    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Windowed ? WS_EX_NOACTIVATE | 0x00040000 : WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;   // window: WS_EX_APPWINDOW
            // a floating window can be minimised and filled from the taskbar. No WS_SYSMENU: with one,
            // Windows checks its Size item, which a borderless window has switched off, and refuses to
            // resize from the edges. Close from the taskbar is handled in WndProc instead.
            if (Windowed) cp.Style |= 0x00020000 | (IsPanelWin(solo) || IsGroupWin(solo) ? 0 : 0x00010000);   // WS_MINIMIZEBOX | WS_MAXIMIZEBOX (a panel's window never fills the screen)
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0218 && !Solo) Power((long)m.WParam);                  // WM_POWERBROADCAST: sleep and wake (see EngineDead)
        if (Windowed)
        {
            if (m.Msg == 0x0084 && !locked)                                 // WM_NCHITTEST: the edges resize
            {
                Point c = PointToClient(new Point(Lo(m.LParam), Hi(m.LParam)));
                int e = 8, w = ClientSize.Width, h = ClientSize.Height;
                bool l = c.X < e, r = c.X >= w - e, t = c.Y < e, b = c.Y >= h - e;
                int hit = t && l ? 13 : t && r ? 14 : b && l ? 16 : b && r ? 17 : l ? 10 : r ? 11 : t ? 12 : b ? 15 : 0;
                if (hit != 0) { m.Result = new IntPtr(hit); return; }
            }
            if (m.Msg == 0x0214) { Sizing(m); m.Result = new IntPtr(1); return; }   // WM_SIZING: keep the shape
            // the taskbar's Close window and Alt+F4 (WM_SYSCOMMAND SC_CLOSE): a proper Quit
            if (m.Msg == 0x0112 && ((long)m.WParam & 0xFFF0) == 0xF060) { BeginInvoke((Action)(Solo ? (Action)CloseSolo : Quit)); m.Result = IntPtr.Zero; return; }
            if (m.Msg == 0x0024)                                                   // WM_GETMINMAXINFO: filled = the whole screen
            {
                base.WndProc(ref m);
                var s = Screen.FromHandle(Handle);
                var mm = (MINMAXINFO)Marshal.PtrToStructure(m.LParam, typeof(MINMAXINFO));
                mm.ptMaxPosition.X = s.WorkingArea.Left - s.Bounds.Left; mm.ptMaxPosition.Y = s.WorkingArea.Top - s.Bounds.Top;
                mm.ptMaxSize.X = s.WorkingArea.Width; mm.ptMaxSize.Y = s.WorkingArea.Height;
                mm.ptMaxTrackSize.X = Math.Max(MAX_W, s.WorkingArea.Width); mm.ptMaxTrackSize.Y = Math.Max(MAX_H, s.WorkingArea.Height);
                Marshal.StructureToPtr(mm, m.LParam, false);
                return;
            }
            if (m.Msg == 0x0231) moveFrom = Bounds;                                 // WM_ENTERSIZEMOVE
            if (m.Msg == 0x0216 && CanJoin(solo)) DropLook();                       // WM_MOVING: over another pop-out?
            if (m.Msg == 0x0232) { if (!DropDone()) Remember(); }                   // WM_EXITSIZEMOVE
        }
        if (m.Msg == WM_MOUSEACTIVATE) { m.Result = new IntPtr(MA_NOACTIVATE); return; }
        if (m.Msg == WM_POINTERACTIVATE) { m.Result = new IntPtr(PA_NOACTIVATE); return; }
        if (comp != null)
        {
            if (m.Msg == 0x0020 && ((long)m.LParam & 0xFFFF) == 1)            // WM_SETCURSOR over the page
            {
                Native.SetCursor(PageCursor()); m.Result = new IntPtr(1); return;
            }
            if ((m.Msg >= 0x0200 && m.Msg <= 0x020E) || m.Msg == 0x02A3)     // mouse, and WM_MOUSELEAVE
            {
                ForwardMouse(m); m.Result = IntPtr.Zero; return;
            }
            if (m.Msg == 0x024C && touching) TouchEnded();                   // WM_POINTERCAPTURECHANGED: the touch was taken away
            if (m.Msg >= 0x0245 && m.Msg <= 0x024A && ForwardPointer(m)) { m.Result = IntPtr.Zero; return; }
        }
        base.WndProc(ref m);
        if (m.Msg == WM_DISPLAYCHANGE || m.Msg == WM_DPICHANGED) { Place(); if (m.Msg == WM_DISPLAYCHANGE) TellHost(); }
    }

    // The page's cursor, or the arrow once its web view has gone. A window whose web
    // view had been shut down still asked it on every mouse move, and each ask threw:
    // hundreds of errors a second in app.log (Tomo_CC, report #25, 3 Dec). The first
    // failure lets the web view go, so the window stops sending it the mouse too.
    IntPtr PageCursor()
    {
        var c = comp;
        if (c != null && !IsDisposed && !Disposing)
        {
            try { return c.Cursor; }
            catch (InvalidOperationException) { comp = null; Log("web view gone, mouse no longer sent to it"); }
            catch (Exception) { }
        }
        return Cursors.Default.Handle;
    }

    // while dragging an edge: between 16:9 and 32:9, and inside the size limits
    const int SOLO_MIN_W = 640, SOLO_MIN_H = 400;
    void Sizing(Message m)
    {
        var r = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
        int edge = (int)m.WParam;
        if (IsPanelWin(solo) && natW > 0 && natH > 0)  // a panel's window: the box's shape, half to twice its size
        {
            double a = natW / natH, pw = r.Right - r.Left, ph = r.Bottom - r.Top;
            if (edge == 3 || edge == 6) pw = ph * a;    // top or bottom: the height leads
            pw = Clamp(pw, natW * PANEL_MIN, natW * PANEL_MAX);
            int pwi = (int)Math.Round(pw), phi = (int)Math.Round(pw / a);
            if (edge == 1 || edge == 4 || edge == 7) r.Left = r.Right - pwi; else r.Right = r.Left + pwi;
            if (edge == 3 || edge == 4 || edge == 5) r.Top = r.Bottom - phi; else r.Bottom = r.Top + phi;
            Marshal.StructureToPtr(r, m.LParam, false);
            return;
        }
        if (IsGroupWin(solo))                           // a combined window: the corners keep its shape, the sides don't
        {
            int gw = Math.Max(120, r.Right - r.Left), gh = Math.Max(50, r.Bottom - r.Top);
            if (edge != 1 && edge != 2 && edge != 3 && edge != 6 && moveFrom.Width > 0 && moveFrom.Height > 0)
            {
                double k = Math.Max(Math.Max(120.0 / moveFrom.Width, 50.0 / moveFrom.Height), (double)gw / moveFrom.Width);
                gw = (int)Math.Round(moveFrom.Width * k); gh = (int)Math.Round(moveFrom.Height * k);
            }
            if (edge == 1 || edge == 4 || edge == 7) r.Left = r.Right - gw; else r.Right = r.Left + gw;
            if (edge == 3 || edge == 4 || edge == 5) r.Top = r.Bottom - gh; else r.Bottom = r.Top + gh;
            Marshal.StructureToPtr(r, m.LParam, false);
            return;
        }
        if (Solo)                                       // a solo window: any shape, not too small
        {
            if (r.Right - r.Left < SOLO_MIN_W) { if (edge == 1 || edge == 4 || edge == 7) r.Left = r.Right - SOLO_MIN_W; else r.Right = r.Left + SOLO_MIN_W; }
            if (r.Bottom - r.Top < SOLO_MIN_H) { if (edge == 3 || edge == 4 || edge == 5) r.Top = r.Bottom - SOLO_MIN_H; else r.Bottom = r.Top + SOLO_MIN_H; }
            Marshal.StructureToPtr(r, m.LParam, false);
            return;
        }
        // the long side and the short one: wide, width and height; tall (VERTICAL), the other way round
        bool tall = Height > Width;
        double w = r.Right - r.Left, h = r.Bottom - r.Top, L = tall ? h : w, S = tall ? w : h;
        double lMin = tall ? T_MIN_H : MIN_W, lMax = tall ? T_MAX_H : MAX_W, sMin = tall ? T_MIN_W : MIN_H, sMax = tall ? T_MAX_W : MAX_H;
        if (tall ? edge == 1 || edge == 2 : edge == 3 || edge == 6)   // the short side's edges: it leads
        {
            S = Clamp(S, sMin, sMax);
            L = Clamp(Clamp(L, S * A_MIN, S * A_MAX), lMin, lMax);
            S = Clamp(S, L / A_MAX, L / A_MIN);
        }
        else                                            // the long side's edges and the corners: the long side leads
        {
            L = Clamp(L, lMin, lMax);
            S = Clamp(Clamp(S, L / A_MAX, L / A_MIN), sMin, sMax);
            L = Clamp(L, S * A_MIN, S * A_MAX);
        }
        w = tall ? S : L; h = tall ? L : S;
        int iw = (int)Math.Round(w), ih = (int)Math.Round(h);
        if (edge == 1 || edge == 4 || edge == 7) r.Left = r.Right - iw; else r.Right = r.Left + iw;
        if (edge == 3 || edge == 4 || edge == 5) r.Top = r.Bottom - ih; else r.Bottom = r.Top + ih;
        Marshal.StructureToPtr(r, m.LParam, false);
    }

    static double Clamp(double v, double lo, double hi) { return v < lo ? lo : v > hi ? hi : v; }

    void Remember()
    {
        if (!Windowed || WindowState != FormWindowState.Normal) return;
        cfg.winX = Left; cfg.winY = Top; cfg.winW = Width; cfg.winH = Height;
        if (Height > Width) cfg.tall = string.Format("{0},{1},{2},{3}", Left, Top, Width, Height);
        SaveSettings();
    }

    [StructLayout(LayoutKind.Sequential)] struct MINMAXINFO { public Native.POINT ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }

    // double-click on the top bar: fill the screen it's on, or back to its own size
    void ToggleFill()
    {
        if (!Windowed || locked) return;
        WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        Log(WindowState == FormWindowState.Maximized ? "window fills its screen" : "window back to its own size");
    }

    // Filled, it is never kept on top (testers, 30 Nov: filled over the game, they lost the mouse
    // and couldn't get back). On top and filled, it hid the whole game screen while the game, still
    // in front underneath, held the mouse. Not on top, Alt+Tab or a click brings the game back over it.
    // Called whenever the size changes, so the taskbar's restore counts too.
    bool wasFilled;
    void FillChanged()
    {
        if (!Windowed) return;
        bool filled = WindowState == FormWindowState.Maximized;
        bool top = cfg.pinned && !filled;
        if (TopMost != top) TopMost = top;
        if (filled != wasFilled) { wasFilled = filled; TellHost(); }
    }

    void Unfill()
    {
        if (!Windowed || WindowState != FormWindowState.Maximized) return;
        WindowState = FormWindowState.Normal;
        Log("window back to its own size (tray)");
    }

    // the page asks to move the window: an empty part of its top bar was pressed
    void BeginMove()
    {
        if (!Windowed || locked) return;
        // dragging a filled window: back to its own size first, under the cursor, as
        // other apps do (moved while still "maximised", it couldn't be resized)
        // Only once the mouse really moves: a press that's only a click may be the
        // first of a double-click that puts it back (a restore on every press
        // turned that double-click into fill again, and left it stuck filled).
        if (WindowState == FormWindowState.Maximized)
        {
            Native.POINT c0; Native.GetCursorPos(out c0);
            var t = new System.Windows.Forms.Timer { Interval = 15 };
            t.Tick += delegate
            {
                if ((Control.MouseButtons & MouseButtons.Left) == 0) { t.Stop(); t.Dispose(); return; }   // just a click
                Native.POINT c; Native.GetCursorPos(out c);
                if (Math.Abs(c.X - c0.X) + Math.Abs(c.Y - c0.Y) < 8) return;
                t.Stop(); t.Dispose();
                double fx = Width > 0 ? (double)(c0.X - Left) / Width : 0.5;
                WindowState = FormWindowState.Normal;
                Location = new Point(c.X - (int)(Width * fx), c.Y - 20);
                Capture = false;
                Native.ReleaseMouse();
                Native.SendMessage(Handle, 0x00A1, new IntPtr(2), IntPtr.Zero);   // and on with the move
            };
            t.Start();
            return;
        }
        Capture = false;
        Native.ReleaseMouse();
        Native.SendMessage(Handle, 0x00A1, new IntPtr(2), IntPtr.Zero);   // WM_NCLBUTTONDOWN on the caption
    }

    void SetPin(bool on)
    {
        cfg.pinned = on; TopMost = on && WindowState != FormWindowState.Maximized; SaveSettings();
        Log(on ? "window kept on top" : "window no longer kept on top");
        TellHost();
    }

    // the page's top bar shows pin and window controls only in window mode
    void TellHost()
    {
        if (core == null) return;
        string mode = Windowed ? "window" : "edge";
        // "mirror": this app passes the page's stream-view state on to the service (below);
        // "browser": it opens sign-in pages in the person's own browser (openurl, 1 Dec)
        bool filled = Windowed && WindowState == FormWindowState.Maximized;
        try { core.PostWebMessageAsString("{\"type\":\"host\",\"mode\":\"" + mode + "\",\"pinned\":" + (cfg.pinned ? "true" : "false") + ",\"filled\":" + (filled ? "true" : "false") + ",\"mirror\":true,\"browser\":true,\"copy\":true,\"overlay\":" + (cfg.overlay ? "true" : "false") + ",\"ovsize\":\"" + cfg.overlaySize + "\",\"inputs\":true,\"scanner\":true,\"rocks\":true,\"scanov\":true,\"shot\":true,\"scan\":" + ((Solo && owner != null ? owner.cfg.scan : cfg.scan) ? "true" : "false") + (Solo ? "" : "," + ScreensJson()) + "}"); } catch { }
        TellSee();
    }

    // ------------------------------------------------------------ choosing the screen
    // First start and Settings > SCREEN draw these as a map; the tray has the same choices.
    // "screens": each screen; "monitor": the one picked ("" = automatic); "auto": where automatic
    // puts it; "on": where it is now
    string ScreensJson()
    {
        var list = new List<object>();
        foreach (var s in Screen.AllScreens)
            list.Add(new Dictionary<string, object> { { "id", s.DeviceName }, { "n", ScreenNo(s) }, { "x", s.Bounds.X }, { "y", s.Bounds.Y }, { "w", s.Bounds.Width }, { "h", s.Bounds.Height }, { "main", s.Primary } });
        Screen on = Windowed ? Screen.FromControl(this) : Target();
        string j = new JavaScriptSerializer().Serialize(new Dictionary<string, object> {
            { "screens", list }, { "monitor", cfg.monitor }, { "cfgmode", cfg.mode }, { "auto", AutoScreen().DeviceName }, { "on", on.DeviceName } });
        return j.Substring(1, j.Length - 2);
    }

    // monitor: a screen's DeviceName, or "" for automatic; mode: "edge" (fill it), "window" (floating) or "auto".
    // Filling and floating are decided at start, so switching between them restarts the app.
    void SetScreen(string monitor, string mode)
    {
        if (Solo) return;
        bool known = monitor == "";
        foreach (var s in Screen.AllScreens) if (string.Equals(s.DeviceName, monitor, StringComparison.OrdinalIgnoreCase)) known = true;
        if (!known) return;
        if (mode != "auto" && mode != "edge" && mode != "window") mode = cfg.mode;
        cfg.monitor = monitor; cfg.mode = mode;
        bool wantWin = mode == "window" || (mode == "auto" && !HasWideScreen());
        string where = (monitor == "" ? "automatic" : monitor) + ", " + (wantWin ? "floating window" : "filling the screen");
        if (wantWin != Windowed)
        {
            if (wantWin) cfg.winW = 0;                     // the floating window starts in the middle of the screen picked
            SaveSettings();
            Log("screen: " + where + " - restarting to switch");
            Relaunch();
            return;
        }
        SaveSettings();
        Log("screen: " + where);
        if (!Windowed) Place();
        else if (monitor != "")
        {
            Screen to = Target();
            if (Screen.FromControl(this).DeviceName != to.DeviceName)
            {
                if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
                Rectangle a = to.WorkingArea; int w = Math.Min(Width, a.Width), h = Math.Min(Height, a.Height);
                Bounds = new Rectangle(a.Left + (a.Width - w) / 2, a.Top + (a.Height - h) / 2, w, h);
                Remember();
            }
        }
        TellHost();
    }

    // SCREEN SHAPE: Settings > GENERAL > VERTICAL makes the window itself tall, HORIZONTAL puts back
    // the wide one it was (cfg.wide). The page lays itself out by its window's shape.
    // Floating: the full height of its screen, down the right side; from a screen too short for that (the Edge) to the
    // biggest screen that's tall enough, and a screen stood on its side is filled. Filling a screen: moves to a screen
    // stood on its side, or else becomes a floating window (a restart, as switching between the two always is).
    void Shape(string v)
    {
        if (Solo || (v != "v" && v != "h")) return;
        bool filled = Windowed && WindowState == FormWindowState.Maximized;
        Screen on = Windowed ? Screen.FromControl(this) : Target();
        Rectangle cur = Windowed ? (filled ? on.WorkingArea : Bounds) : on.Bounds;
        if (v == "v")
        {
            if (cur.Height > cur.Width) return;                                // tall already
            Rectangle keep = filled ? RestoreBounds : Bounds;
            cfg.wide = string.Format("{0},{1},{2},{3},{4},{5},{6}", keep.X, keep.Y, keep.Width, keep.Height, filled ? 1 : 0, Windowed ? "window" : "edge", Windowed ? "" : cfg.monitor);
            Screen up = null, big = null;
            foreach (var s in Screen.AllScreens)
            {
                if (s.Bounds.Height > s.Bounds.Width && (up == null || s.Bounds.Height > up.Bounds.Height)) up = s;
                if (s.WorkingArea.Height >= 1000 && (big == null || s.Bounds.Width * s.Bounds.Height > big.Bounds.Width * big.Bounds.Height)) big = s;
            }
            if (!Windowed && up != null) { Log("screen shape: vertical - filling " + up.DeviceName); SetScreen(up.DeviceName, "edge"); return; }
            Screen to = on.WorkingArea.Height >= 1000 || big == null ? on : big;
            Rectangle a = to.WorkingArea;
            bool fill = a.Height > a.Width;
            // not the whole height: three quarters of it, at most 1600, 16:5, down the right side
            int th = Math.Max(T_MIN_H, Math.Min(1600, (int)Math.Round(a.Height * 0.75))), w = fill ? a.Width : Math.Max(T_MIN_W, (int)Math.Round(th * 0.3125));
            Rectangle r = fill ? a : new Rectangle(a.Right - w - 12, a.Top + (a.Height - th) / 2, w, th);
            // as you last left it, if it's still on a screen
            string[] q = (cfg.tall ?? "").Split(','); int tx, ty, tw, tH;
            if (!fill && Windowed && q.Length == 4 && int.TryParse(q[0], out tx) && int.TryParse(q[1], out ty) && int.TryParse(q[2], out tw) && int.TryParse(q[3], out tH) && tH > tw && tw >= T_MIN_W)
                foreach (var s in Screen.AllScreens) if (s.WorkingArea.Contains(new Point(tx + tw / 2, ty + 20))) { r = new Rectangle(tx, ty, tw, tH); break; }
            if (!Windowed)
            {
                cfg.mode = "window"; cfg.monitor = to.DeviceName; cfg.winX = r.X; cfg.winY = r.Y; cfg.winW = r.Width; cfg.winH = r.Height;
                SaveSettings(); Log("screen shape: vertical - a floating window on " + to.DeviceName + ", restarting to switch"); Relaunch(); return;
            }
            if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
            MinimumSize = MinSize(true);
            Bounds = r;
            if (fill) WindowState = FormWindowState.Maximized;
            Remember(); SaveSettings(); TellHost();
            Log("screen shape: vertical - " + Width + " x " + Height + " on " + Screen.FromControl(this).DeviceName + (fill ? ", filled" : ""));
        }
        else
        {
            if (cur.Height <= cur.Width) return;                               // wide already
            string[] p = (cfg.wide ?? "").Split(',');
            int x, y, w, h;
            bool got = p.Length >= 7 && int.TryParse(p[0], out x) & int.TryParse(p[1], out y) & int.TryParse(p[2], out w) & int.TryParse(p[3], out h) && w > 100 && h > 50;
            if (got && p[5] == "edge")
            {
                Log("screen shape: horizontal - filling the screen again");
                if (!Windowed) SetScreen(p[6], "edge"); else { cfg.mode = "edge"; cfg.monitor = p[6]; SaveSettings(); Relaunch(); }
                return;
            }
            if (!Windowed) { SetScreen("", "edge"); return; }                 // nothing kept: the screen it picks itself
            int.TryParse(got ? p[0] : "0", out x); int.TryParse(got ? p[1] : "0", out y); int.TryParse(got ? p[2] : "0", out w); int.TryParse(got ? p[3] : "0", out h);
            Rectangle r = new Rectangle(x, y, w, h);
            bool seen = false;
            foreach (var s in Screen.AllScreens) if (s.WorkingArea.IntersectsWith(r)) seen = true;
            if (!got || !seen)
            {
                Rectangle a = on.WorkingArea; int ww = (int)Math.Min(a.Width * 0.9, 1920), hh = ww * 720 / 2560;
                r = new Rectangle(a.Left + (a.Width - ww) / 2, a.Top + (a.Height - hh) / 2, ww, hh);
            }
            if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
            Bounds = r;
            MinimumSize = MinSize(false);
            if (got && seen && p[4] == "1") WindowState = FormWindowState.Maximized;
            Remember(); TellHost();
            Log("screen shape: horizontal - " + r.Width + " x " + r.Height + (WindowState == FormWindowState.Maximized ? ", filled" : ""));
        }
    }

    // IDENTIFY: each screen's number on it for a few seconds, as Windows' display settings do
    void Identify()
    {
        foreach (var s in Screen.AllScreens) { try { new ScreenNumber(ScreenNo(s), s).Show(); } catch { } }
    }

    // ------------------------------------------------------------ the stream view's state
    // While OBS watches, the page sends its state up to 15 times a second. Sent by the page
    // itself (fetch), the web engine kept something of every request: the page grew ~33 MB a
    // minute and died every ~27 minutes for the whole stream. So the page
    // hands it here and this sends it: latest wins, one at a time, on a thread of its own.
    static readonly object mirrorGate = new object();
    static string mirrorNext;
    static readonly AutoResetEvent mirrorWake = new AutoResetEvent(false);
    static Thread mirrorThread;
    static bool mirrorSaidFail;

    void Mirror(string body)
    {
        lock (mirrorGate)
        {
            mirrorNext = body;
            if (mirrorThread == null)
            {
                mirrorThread = new Thread(MirrorLoop) { IsBackground = true, Name = "mirror" };
                mirrorThread.Start();
            }
        }
        mirrorWake.Set();
    }

    void MirrorLoop()
    {
        while (true)
        {
            mirrorWake.WaitOne();
            string body;
            lock (mirrorGate) { body = mirrorNext; mirrorNext = null; }
            if (body == null) continue;
            try
            {
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(body);
                var rq = (HttpWebRequest)WebRequest.Create(URL + "api/mirror");
                rq.Method = "PUT";
                rq.ContentType = "application/json";
                rq.Proxy = null;
                rq.Timeout = 2000;
                rq.ContentLength = bytes.Length;
                using (var s = rq.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                using (var r = (HttpWebResponse)rq.GetResponse()) { }
                mirrorSaidFail = false;
            }
            catch (Exception e)
            {
                if (!mirrorSaidFail) { mirrorSaidFail = true; Log("stream view state not sent: " + e.Message); }
            }
        }
    }

    static int Lo(IntPtr v) { return (short)((long)v & 0xFFFF); }
    static int Hi(IntPtr v) { return (short)(((long)v >> 16) & 0xFFFF); }

    void ForwardMouse(Message m)
    {
        var kind = (CoreWebView2MouseEventKind)m.Msg;
        var keys = (CoreWebView2MouseEventVirtualKeys)((long)m.WParam & 0xFFFF);
        uint data = 0;
        Point p;
        if (m.Msg == 0x020A || m.Msg == 0x020E)                     // wheels come in screen coordinates
        {
            data = unchecked((uint)Hi(m.WParam));
            p = PointToClient(new Point(Lo(m.LParam), Hi(m.LParam)));
        }
        else if (m.Msg == 0x02A3) { p = Point.Empty; tracking = false; }
        else
        {
            if (m.Msg >= 0x020B && m.Msg <= 0x020D) data = (uint)Hi(m.WParam);   // which X button
            p = new Point(Lo(m.LParam), Hi(m.LParam));
        }
        if (m.Msg == 0x0200 && !tracking)
        {
            var t = new Native.TRACKMOUSEEVENT();
            t.cbSize = (uint)Marshal.SizeOf(t); t.dwFlags = 0x2; t.hwnd = Handle;   // TME_LEAVE
            tracking = Native.TrackMouseEvent(ref t);
        }
        if (m.Msg == 0x0201 || m.Msg == 0x0204 || m.Msg == 0x0207) Capture = true;     // keep a drag going off the edge
        if (m.Msg == 0x0202 || m.Msg == 0x0205 || m.Msg == 0x0208) Capture = false;
        try { comp.SendMouseInput(kind, keys, data, p); } catch { }
    }

    // Touch goes to the page as touch, so it can tell a finger from the
    // mouse - the cockpit lock depends on that.
    bool ForwardPointer(Message m)
    {
        uint id = (uint)((long)m.WParam & 0xFFFF), type;
        if (!Native.GetPointerType(id, out type) || type != 2) return false;        // PT_TOUCH only
        // a touch while flying: Windows moves its pointer to the finger, off the
        // game's screen, and Star Citizen drops into its free cursor (as if F were
        // pressed). When the finger lifts, the pointer and the game's mouse lock
        // go back where they were.
        if (m.Msg == 0x0246)                                                                                   // WM_POINTERDOWN
        {
            touching = true;
            string g = Keys.GameInFront();
            touchInGame = haveHome && g != null;
            if (touchInGame) Pin();
            else SayTouch(g);
        }
        else if (m.Msg == 0x0247) TouchEnded();                                                                // WM_POINTERUP
        Native.POINTER_TOUCH_INFO ti;
        if (!Native.GetPointerTouchInfo(id, out ti)) return false;
        var pi = ti.pointerInfo;
        var info = env.CreateCoreWebView2PointerInfo();
        info.PointerKind = pi.pointerType;
        info.PointerId = pi.pointerId;
        info.FrameId = pi.frameId;
        info.PointerFlags = pi.pointerFlags;
        Native.RECT dev, disp;
        if (Native.GetPointerDeviceRects(pi.sourceDevice, out dev, out disp))
        {
            info.PointerDeviceRect = Rectangle.FromLTRB(dev.Left, dev.Top, dev.Right, dev.Bottom);
            info.DisplayRect = Rectangle.FromLTRB(disp.Left, disp.Top, disp.Right, disp.Bottom);
        }
        info.PixelLocation = Client(pi.ptPixelLocation);
        info.HimetricLocation = new Point(pi.ptHimetricLocation.X, pi.ptHimetricLocation.Y);
        info.PixelLocationRaw = Client(pi.ptPixelLocationRaw);
        info.HimetricLocationRaw = new Point(pi.ptHimetricLocationRaw.X, pi.ptHimetricLocationRaw.Y);
        info.Time = pi.dwTime;
        info.HistoryCount = pi.historyCount;
        info.InputData = pi.InputData;
        info.KeyStates = pi.dwKeyStates;
        info.PerformanceCount = pi.PerformanceCount;
        info.ButtonChangeKind = pi.ButtonChangeType;
        info.TouchFlags = ti.touchFlags;
        info.TouchMask = ti.touchMask;
        info.TouchContact = ClientRect(ti.rcContact);
        info.TouchContactRaw = ClientRect(ti.rcContactRaw);
        info.TouchOrientation = ti.orientation;
        info.TouchPressure = ti.pressure;
        try { comp.SendPointerInput((CoreWebView2PointerEventKind)m.Msg, info); } catch { return false; }
        return true;
    }

    Point Client(Native.POINT p) { Native.ScreenToClient(Handle, ref p); return new Point(p.X, p.Y); }
    Rectangle ClientRect(Native.RECT r)
    {
        var a = new Native.POINT(); a.X = r.Left; a.Y = r.Top;
        var b = new Native.POINT(); b.X = r.Right; b.Y = r.Bottom;
        Point pa = Client(a), pb = Client(b);
        return Rectangle.FromLTRB(pa.X, pa.Y, pb.X, pb.Y);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (ctl != null) ctl.Bounds = ClientRectangle;
        FillChanged();
    }

    // ------------------------------------------------------------ where it goes
    Screen Target() { return Picked() ?? AutoScreen(); }
    // the screen picked in the tray, Settings > SCREEN or at first start; null = automatic, or it's unplugged
    Screen Picked()
    {
        if (cfg.monitor.Length > 0)
            foreach (var s in Screen.AllScreens) if (string.Equals(s.DeviceName, cfg.monitor, StringComparison.OrdinalIgnoreCase)) return s;
        return null;
    }
    static Screen AutoScreen()
    {
        Screen best = null;
        foreach (var s in Screen.AllScreens)
            if (IsWide(s) && (best == null || WideRank(s) < WideRank(best))) best = s;
        return best ?? Screen.PrimaryScreen;
    }
    // the number the page, the tray and IDENTIFY all show: Windows' own (\\.\DISPLAY2 is 2)
    static int ScreenNo(Screen s)
    {
        string d = s.DeviceName ?? ""; int i = d.Length;
        while (i > 0 && char.IsDigit(d[i - 1])) i--;
        int n; return int.TryParse(d.Substring(i), out n) ? n : 0;
    }
    static bool IsWide(Screen s)
    {
        double r = s.Bounds.Height > 0 ? (double)s.Bounds.Width / s.Bounds.Height : 0;
        return r >= 3.3 && r <= 3.8;
    }
    // more than one 32:9 screen: the Edge's own size first,
    // then one that isn't the main screen, then the smallest
    static long WideRank(Screen s)
    {
        bool edge = s.Bounds.Width == 2560 && s.Bounds.Height == 720;
        return (edge ? 0L : 2L << 40) + (s.Primary ? 1L << 40 : 0L) + (long)s.Bounds.Width * s.Bounds.Height;
    }

    bool placed;
    void Place()
    {
        if (Windowed) { PlaceWindow(); return; }
        Rectangle b = Target().Bounds;
        if (Bounds != b) Bounds = b;
    }

    // window mode: where it was left, or 16:9 in the middle of the main screen;
    // brought back if no screen shows it any more
    void PlaceWindow()
    {
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        if (!placed && IsPanelWin(solo) && !(cfg.winW > 0 && cfg.winH > 0))
        {
            placed = true;                              // its real size comes with the page's panelsize
            int w = natW > 0 ? (int)natW : 360, h = natH > 0 ? (int)natH : 200, n = owner != null ? owner.pops.Count % 8 : 0;
            Bounds = new Rectangle(wa.Left + (wa.Width - w) / 2 + 30 * n, wa.Top + (wa.Height - h) / 2 + 30 * n, w, h);
        }
        if (!placed && Solo && !(cfg.winW > 0 && cfg.winH > 0))
        {
            placed = true;
            int w = Math.Min(IsOrgWin(solo) ? 1440 : 1280, wa.Width - 80), h = Math.Min(IsOrgWin(solo) ? 860 : 720, wa.Height - 80), n = IsOrgWin(solo) ? TABS.Length + (owner != null ? owner.pops.Count % 5 : 0) : Array.IndexOf(TABS, solo);
            Bounds = new Rectangle(wa.Left + (wa.Width - w) / 2 + 30 * n, wa.Top + (wa.Height - h) / 2 + 30 * n, w, h);
            Remember();
        }
        if (!placed)
        {
            placed = true;
            if (cfg.winW > 0 && cfg.winH > 0) Bounds = new Rectangle(cfg.winX, cfg.winY, cfg.winW, cfg.winH);
            else
            {
                Screen other = Picked();
                if (other == null)
                    foreach (var s in Screen.AllScreens)
                        if (!s.Primary && (other == null || s.WorkingArea.Width * s.WorkingArea.Height > other.WorkingArea.Width * other.WorkingArea.Height)) other = s;
                Rectangle a = other != null ? other.WorkingArea : wa;
                double w = Math.Min(a.Width * 0.95, Math.Min(MAX_H, Math.Max(MIN_H, a.Height * 0.8)) * A_MIN);
                double h = w / A_MIN;
                Bounds = new Rectangle(a.Left + (a.Width - (int)w) / 2, a.Top + (a.Height - (int)h) / 2, (int)w, (int)h);
                if (other == null && !cfg.pinned) { cfg.pinned = true; TopMost = true; }    // one screen: over the game
                Remember();
            }
        }
        bool seen = false;
        foreach (var s in Screen.AllScreens)
        {
            var i = Rectangle.Intersect(s.WorkingArea, Bounds);
            if (i.Width >= 120 && i.Height >= 60) { seen = true; break; }
        }
        if (!seen) Location = new Point(wa.Left + Math.Max(0, (wa.Width - Width) / 2), wa.Top + Math.Max(0, (wa.Height - Height) / 2));
    }

    void ApplyCapture()
    {
        // 0x11 = WDA_EXCLUDEFROMCAPTURE: OBS and screenshots see nothing there
        Native.SetWindowDisplayAffinity(Handle, cfg.hideFromCapture ? 0x11u : 0u);
    }

    // ------------------------------------------------------------ the game's pointer, after a touch
    bool touching, touchInGame, haveHome, haveClip, saidGiveBack;
    Native.POINT home; Native.RECT homeClip;

    // where the game keeps the pointer (and its mouse lock), noted while
    // Star Citizen is in front and the pointer is on its side
    void Home()
    {
        if (Keys.GameInFront() == null) { haveHome = false; haveClip = false; return; }
        if (touching || pinned) return;
        Native.POINT c; if (!Native.GetCursorPos(out c)) return;
        if (Bounds.Contains(c.X, c.Y)) return;                  // on the dash: not where the game left it
        home = c; haveHome = true;
        Native.RECT r;
        if (!fenced && Native.GetClipCursor(out r)) { homeClip = r; haveClip = true; }
    }

    void GiveBackSoon()
    {
        // a moment later, once Windows has finished moving its pointer to the finger
        var t = new System.Windows.Forms.Timer(); t.Interval = 40;
        t.Tick += delegate { t.Stop(); t.Dispose(); GiveBack(); };
        t.Start();
    }

    void GiveBack()
    {
        if (!haveHome || Keys.GameInFront() == null) return;
        Native.SetCursorPos(home.X, home.Y);
        if (haveClip) { var r = homeClip; Native.ClipCursor(ref r); }
        if (!saidGiveBack) { saidGiveBack = true; Log("touch: pointer and the game's mouse lock put back after a tap"); }
    }

    void TouchEnded()
    {
        touching = false;
        Unpin();
        if (touchInGame) { touchInGame = false; GiveBackSoon(); }
    }

    // Held still for the whole touch (Gufflenut, report #36, 7 Dec: "made ship aim down/look down
    // (cursor being dragged to the xeneon edge)"). Windows walks its pointer towards the finger;
    // with the game's mouse lock that stops at the bottom of the game's screen, and the ship
    // pitches down for as long as the finger stays on. Putting it back after the tap was too late:
    // now it goes straight back where the game had it, and a one-pixel lock keeps it there
    // until the finger lifts. The game's own lock comes back after.
    bool pinned, saidPin;
    long pinAt;
    static bool pinAny; static Native.RECT pinRect;
    void Pin()
    {
        if (pinned) return;                                     // a second finger: already held
        Native.SetCursorPos(home.X, home.Y);
        var r = new Native.RECT(); r.Left = home.X; r.Top = home.Y; r.Right = home.X + 1; r.Bottom = home.Y + 1;
        if (!Native.ClipCursor(ref r)) return;
        pinned = true; pinAny = true; pinRect = r; pinAt = Environment.TickCount;
        if (!saidPin) { saidPin = true; Log("touch: game pointer held still while a finger is on the dash"); }
    }

    void Unpin()
    {
        if (!pinned) return;
        pinned = false;
        Native.RECT now; Native.GetClipCursor(out now);
        if (!Same(now, pinRect)) return;                        // someone else has set one since: leave theirs
        if (haveClip) { var r = homeClip; Native.ClipCursor(ref r); } else Native.ReleaseCursor(IntPtr.Zero);
    }

    // never left on: not once the finger is off, and never past 5 seconds of one touch
    // SEE-THROUGH. Each window has its own: the main one from Settings (the page's config), each
    // pop-out from its own SEE-THROUGH button, kept in popouts.json with its place. The page sends
    // { type:'see', a: 20-100, hover, ghost }. Never below 20%, so it can be found.
    //  hover: solid while the mouse is over it, if the mouse is showing (in flight the game hides and holds it)
    //  ghost: click-through, pop-outs only - the mouse goes to the game. It can't be clicked to turn it off, so the
    //         main window's Settings and the tray icon can
    int alpha = 255; bool seeHover = true, ghost, hoverNow; int shownAlpha = -1;
    int SeePct { get { return (int)Math.Round(alpha * 100.0 / 255); } }
    void SeeThrough(string v) { ApplySee(v, null, null); }
    void SeeMsg(string json)
    {
        try
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); object a, h, g;
            d.TryGetValue("a", out a); d.TryGetValue("hover", out h); d.TryGetValue("ghost", out g);
            ApplySee(a == null ? "" : a.ToString(), h, g);
        }
        catch { }
    }
    void ApplySee(string a, object hover, object ghostOn)
    {
        int pct; if (int.TryParse(a, out pct)) alpha = Math.Max(20, Math.Min(100, pct)) * 255 / 100;
        if (hover is bool) seeHover = (bool)hover;
        if (ghostOn is bool) ghost = Solo && (bool)ghostOn;      // never the main window: nothing would be left to click
        KeepAlpha(true);
        if (Solo) { SavePop(); if (owner != null && !owner.IsDisposed) owner.TellPopped(); }
        TellSee();
    }
    void TellSee()
    {
        if (core == null) return;
        try { core.PostWebMessageAsString("{\"type\":\"see\",\"a\":" + SeePct + ",\"hover\":" + (seeHover ? "true" : "false") + ",\"ghost\":" + (ghost ? "true" : "false") + "}"); } catch { }
    }
    bool MouseOver()
    {
        var ci = new Native.CURSORINFO(); ci.cbSize = Marshal.SizeOf(typeof(Native.CURSORINFO));
        if (!Native.GetCursorInfo(ref ci) || (ci.flags & 1) == 0) return false;   // hidden: the game has the mouse
        return Bounds.Contains(ci.pt.X, ci.pt.Y);
    }
    void KeepAlpha(bool set)
    {
        if (!IsHandleCreated) return;
        hoverNow = alpha < 255 && seeHover && !ghost && MouseOver();
        int eff = hoverNow ? 255 : alpha;
        long ex = (long)Native.GetWindowLongPtr(Handle, -20);
        if (eff >= 255 && !ghost)
        {
            if ((ex & 0x80020L) != 0) Native.SetWindowLongPtr(Handle, -20, (IntPtr)(ex & ~0x80020L));   // WS_EX_LAYERED | WS_EX_TRANSPARENT off
            shownAlpha = -1; return;
        }
        long want = ex | 0x80000L; want = ghost ? want | 0x20L : want & ~0x20L;
        if (want != ex) { Native.SetWindowLongPtr(Handle, -20, (IntPtr)want); set = true; }   // a style change elsewhere took it off
        if (set || eff != shownAlpha) { Native.SetLayeredWindowAttributes(Handle, 0, (byte)eff, 2); shownAlpha = eff; }   // LWA_ALPHA
    }
    // the tray's way back from click-through
    void AllClickable()
    {
        foreach (var f in new List<DashForm>(pops.Values)) if (!f.IsDisposed && f.ghost) f.ApplySee("", null, false);
        Log("every pop-out clickable again (tray)");
    }

    void PinCheck()
    {
        if (pinned && (!touching || Environment.TickCount - pinAt > 5000)) { Unpin(); if (touchInGame) { touchInGame = false; GiveBackSoon(); } }
    }

    // why a touch was not treated as one over the game (once per run each, for reports)
    bool saidNoGame, saidNoHome;
    void SayTouch(string game)
    {
        if (game == null) { if (!saidNoGame) { saidNoGame = true; Log("touch: not over the game - " + Keys.whyNot); } }
        else if (!saidNoHome) { saidNoHome = true; Log("touch: Star Citizen is in front but the app has not seen where it keeps the pointer yet"); }
    }

    // ------------------------------------------------------------ the cursor fence
    // The other screens' outer box, if the dashboard's screen lies outside it
    // (true here: the Edge is below everything else). Otherwise the screen the
    // cursor is on now.
    Native.RECT FenceRect()
    {
        Rectangle me = Bounds, box = Rectangle.Empty;
        foreach (var s in Screen.AllScreens)
        {
            if (s.Bounds == me) continue;
            box = box.IsEmpty ? s.Bounds : Rectangle.Union(box, s.Bounds);
        }
        if (box.IsEmpty || box.IntersectsWith(me))
        {
            Native.POINT c; Native.GetCursorPos(out c);
            box = Screen.FromPoint(new Point(c.X, c.Y)).Bounds;
            if (box == me) box = Screen.PrimaryScreen.Bounds;
        }
        var r = new Native.RECT();
        r.Left = box.Left; r.Top = box.Top; r.Right = box.Right; r.Bottom = box.Bottom;
        return r;
    }

    static bool Same(Native.RECT a, Native.RECT b)
    {
        return a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;
    }

    void Fence()
    {
        Native.RECT now;
        Native.GetClipCursor(out now);
        Rectangle v = SystemInformation.VirtualScreen;
        bool free = now.Left <= v.Left && now.Top <= v.Top && now.Right >= v.Right && now.Bottom >= v.Bottom;
        Native.RECT mine = FenceRect();
        // window mode never fences the cursor, so it never touches one: there,
        // "ours" works out to the whole screen the cursor is on - exactly the
        // game's own clip - and the test copy released it five times a second
        //
        if (Windowed) { if (fenced && Same(now, fence)) Native.ReleaseCursor(IntPtr.Zero); fenced = false; return; }
        // a fence exactly like ours is ours, even if an earlier run of this app
        // left it behind (it was force-closed while locked) - but never while
        // Star Citizen is in front: the game clips the cursor to its own screen,
        // and where that matches ours, taking it for ours released the game's
        // hold on the mouse
        if (!fenced && Same(now, mine) && Keys.GameInFront() == null) { fenced = true; fence = now; lastFence = now; anyFence = true; }
        if (locked && !Windowed)
        {
            Native.RECT want = mine;
            if (fenced && Same(now, fence) && Same(want, fence)) return;
            // somebody else (the game) is holding the cursor: theirs wins, ours returns when they let go
            if (!free && !(fenced && Same(now, fence))) { return; }
            if (Native.ClipCursor(ref want)) { fenced = true; fence = want; lastFence = want; anyFence = true; }
        }
        else if (fenced)
        {
            if (Same(now, fence)) Native.ReleaseCursor(IntPtr.Zero);
            fenced = false;
        }
    }

    static Native.RECT lastFence; static bool anyFence;
    public static void FreeCursor()
    {
        if (!anyFence && !pinAny) return;
        Native.RECT now; Native.GetClipCursor(out now);
        if ((anyFence && Same(now, lastFence)) || (pinAny && Same(now, pinRect))) Native.ReleaseCursor(IntPtr.Zero);   // never leave the pointer held by a one-pixel lock
    }

    // one of this app's own windows is in front
    static bool OursInFront()
    {
        uint pid; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid);
        return pid == (uint)Process.GetCurrentProcess().Id;
    }

    void OnPress(string msg)
    {
        string action = "", why = null, game = null, keys = null;
        int hold = 60;
        bool handedBack = false;
        try
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(msg);
            action = (d["action"] ?? "").ToString();
            object h;
            if (d.TryGetValue("hold", out h) && h != null) hold = Convert.ToInt32(h);
            if (!MayPress(action)) why = "not an action the dash may press";
            else
            {
                game = Keys.GameInFront();
                if (game == null && OursInFront() && Keys.lastGame != IntPtr.Zero && Native.IsWindow(Keys.lastGame))
                {
                    // The dash itself is in front - a text box still holding the keyboard, or a
                    // click that brought the window forward. This window is the one in front, so Windows lets it
                    // hand the front back to the game; then press.
                    Native.SetForegroundWindow(Keys.lastGame);
                    game = Keys.GameInFront();
                    if (game != null) { handedBack = true; Log("press: the dash was the window in front - gave it back to Star Citizen first"); }
                }
                if (game == null) why = "Star Citizen is not the window in front" + (OursInFront() ? " - the dash is: click into the game once" : " (" + Keys.whyNot + ")");
                else
                {
                    var binds = d["binds"] as Dictionary<string, object>;
                    object k;
                    // the build is a guess (Windows would not say which program it is): with keys for one build only, that's the one
                    if (binds != null && Keys.guessed && !binds.ContainsKey(game) && binds.Count == 1) foreach (var b in binds.Keys) game = b;
                    if (binds == null || !binds.TryGetValue(game, out k) || k == null) why = "no keyboard key for it in " + game;
                    else keys = k.ToString();
                }
            }
        }
        catch (Exception e) { why = "bad request: " + e.Message; }
        List<int> codes = why == null ? Keys.Parse(keys) : null;
        if (why == null && codes == null) why = "the key '" + keys + "' is not one the dash knows how to press";
        string act = action, g = game, k2 = keys, w = why;
        bool wait = handedBack;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            if (wait) System.Threading.Thread.Sleep(80);          // let the game take the keyboard before the key goes in
            int res = w == null ? Keys.Press(codes, hold) : Keys.BLOCKED;
            bool ok = w == null && res == Keys.PRESSED;
            if (w == null && res == Keys.TOO_QUICK) w = "too quick - one press at a time";
            if (w == null && res == Keys.BLOCKED)
                w = "Windows blocked the key (error " + Keys.lastError + ") - if Star Citizen runs as administrator, run Spooner Systems as administrator too";
            Log((ok ? "pressed " : "did not press ") + act + (k2 != null ? " (" + k2 + ")" : "") + (g != null ? " in " + g : "") + (ok ? "" : " - " + w));
            string reply = "{\"type\":\"pressed\",\"action\":\"" + act + "\",\"ok\":" + (ok ? "true" : "false") +
                           ",\"why\":" + new JavaScriptSerializer().Serialize(w ?? "") + "}";
            try { BeginInvoke((Action)delegate { if (core != null) core.PostWebMessageAsString(reply); }); } catch { }
        });
    }

    // Settings > GAME FOLDER > BROWSE: the page cannot be typed into (the window
    // never takes the keyboard from the game), so the app asks with a folder picker.
    void Browse(string msg)
    {
        string start = "", chosen = null;
        try
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(msg);
            object o;
            if (d != null && d.TryGetValue("start", out o) && o != null) start = o.ToString();
        }
        catch { }
        using (var dlg = new FolderBrowserDialog())
        {
            dlg.Description = "Pick your Star Citizen folder - the one that holds LIVE and PTU";
            dlg.ShowNewFolderButton = false;
            try { if (Directory.Exists(start)) dlg.SelectedPath = start; } catch { }
            if (dlg.ShowDialog(this) == DialogResult.OK) chosen = dlg.SelectedPath;
        }
        Log(chosen != null ? "game folder picked: " + chosen : "game folder picker cancelled");
        if (chosen != null && core != null)
            core.PostWebMessageAsString("{\"type\":\"browsed\",\"path\":" + new JavaScriptSerializer().Serialize(chosen) + "}");
    }

    // the allow-list is server\pressable.json, shared with the service and re-read
    // on every press, so adding an action needs no rebuild. Unreadable: the
    // built-in list in Keys.Allowed.
    bool MayPress(string action)
    {
        try
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(
                File.ReadAllText(Path.Combine(root, "server", "pressable.json")));
            var list = d["actions"] as System.Collections.IEnumerable;
            if (list == null) return Keys.Allowed.Contains(action);
            foreach (var x in list) if (x as string == action) return true;
            return false;
        }
        catch { return Keys.Allowed.Contains(action); }
    }

    // A text box on the page has focus: take the keyboard (the window may be
    // activated for now), and hand it back to the window you were in - the game -
    // when you're done. The click that started it went to this window, so
    // Windows lets it come to the front.
    IntPtr typingFrom = IntPtr.Zero;
    void TakeKeys(bool on)
    {
        long ex = (long)Native.GetWindowLongPtr(Handle, -20);
        if (on)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg != Handle) typingFrom = fg;
            Native.SetWindowLongPtr(Handle, -20, new IntPtr(ex & ~(long)WS_EX_NOACTIVATE));
            Native.SetForegroundWindow(Handle);
            try { ctl.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); } catch { }
            Log("typing: keyboard taken from the game for a text box");
        }
        else
        {
            Native.SetWindowLongPtr(Handle, -20, new IntPtr(ex | WS_EX_NOACTIVATE));
            if (Native.GetForegroundWindow() == Handle && typingFrom != IntPtr.Zero && Native.IsWindow(typingFrom))
                Native.SetForegroundWindow(typingFrom);
            typingFrom = IntPtr.Zero;
            Log("typing: keyboard handed back");
        }
    }

    void SetPageLock(bool on)
    {
        if (core == null) return;
        core.ExecuteScriptAsync("window.spoonerSetLock && window.spoonerSetLock(" + (on ? "true" : "false") + ")");
        locked = on; Fence();
    }

    // ------------------------------------------------------------ start up
    async Task Start()
    {
        ApplyCapture();
        Log("start on " + Target().DeviceName + " " + Target().Bounds);
        try { await MakeView(); }
        catch (Exception e)
        {
            Log("WebView2 failed: " + e);
            MessageBox.Show("Spooner Systems could not start Windows' web engine (WebView2).\n\n" + e.Message, "Spooner Systems");
            Quit();
            return;
        }
        core.NavigateToString(Waiting("STARTING"));
        if (!Solo) await Task.Run(() => StartService());
        Go();
        // the tabs that were in their own windows when the app last closed come back out
        if (!Solo) foreach (var t in OpenPops()) PopOut(t);
    }

    // CLOSED AND OPENED AGAIN QUICKLY. Closed from the X at 20:57:36 and opened at 20:57:39: the old web engine was still shutting down and
    // holding its folder, so the new one couldn't open the page's storage and started an empty one. Chromium keeps
    // <folder>\EBWebView\lockfile open while it runs: wait (up to 20 s) until it can be opened, then start.
    void EngineLetGo(string userData)
    {
        string lf = Path.Combine(userData, "EBWebView", "lockfile");
        var sw = Stopwatch.StartNew();
        bool waited = false;
        while (sw.ElapsedMilliseconds < 20000)
        {
            if (!File.Exists(lf)) break;
            try { using (new FileStream(lf, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } break; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            waited = true;
            Thread.Sleep(250);
        }
        if (waited) Log("the last web engine was still closing: waited " + (sw.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s for it" + (sw.ElapsedMilliseconds >= 20000 ? " - gave up, starting anyway" : ""));
        if (waited) Thread.Sleep(500);                     // and a moment more for it to be fully gone
    }

    // the web engine, this window's view of it and the page's hooks: at the start, and again
    // after the engine itself has closed (see Rebuild)
    async Task MakeView()
    {
        {
            if (env == null)
            {
                string userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpoonerSystems", cfg.port == 7820 ? "app" : "app-" + cfg.port);
                var opts = new CoreWebView2EnvironmentOptions("--disable-features=msSmartScreenProtection,msEdgeTranslate --autoplay-policy=no-user-gesture-required");
                await Task.Run(() => EngineLetGo(userData));
                env = await CoreWebView2Environment.CreateAsync(null, userData, opts);
            }
            try
            {
                comp = await env.CreateCoreWebView2CompositionControllerAsync(Handle);
                if (dcomp == null)
                {
                    object dev;
                    Guid iid = typeof(IDCompositionDevice).GUID;
                    int hr = Native.DCompositionCreateDevice2(IntPtr.Zero, ref iid, out dev);
                    if (hr < 0) Marshal.ThrowExceptionForHR(hr);
                    dcomp = (IDCompositionDevice)dev;
                    dtarget = dcomp.CreateTargetForHwnd(Handle, true);   // once per window
                }
                dvisual = dcomp.CreateVisual();                          // a new one for each engine
                dtarget.SetRoot(dvisual);
                comp.RootVisualTarget = dvisual;
                dcomp.Commit();
                // Only while the mouse is over the dash. Setting it anyway left the dash's
                // hand cursor stuck over the game: Star Citizen hides its
                // cursor in a way that never redraws it.
                comp.CursorChanged += delegate
                {
                    Native.POINT c;
                    if (Native.GetCursorPos(out c) && Bounds.Contains(c.X, c.Y)) Native.SetCursor(PageCursor());
                };
                ctl = comp;
                Log("drawing through DirectComposition - the page cannot take focus");
            }
            catch (Exception e)
            {
                // still works, but a click may then take focus from the game
                Log("composition hosting failed, using a plain web view: " + e.Message);
                comp = null;
            }
            if (comp == null) ctl = await env.CreateCoreWebView2ControllerAsync(Handle);
            ctl.DefaultBackgroundColor = BackColor;
            ctl.Bounds = ClientRectangle;
            ctl.IsVisible = true;
            core = ctl.CoreWebView2;
        }
        var st = core.Settings;
        st.AreDefaultContextMenusEnabled = false;
        st.AreDevToolsEnabled = cfg.devTools;
        st.IsZoomControlEnabled = false;
        st.IsPinchZoomEnabled = false;            // pinch belongs to the ship viewer
        st.IsSwipeNavigationEnabled = false;
        st.IsStatusBarEnabled = false;
        st.AreBrowserAcceleratorKeysEnabled = false;
        st.IsGeneralAutofillEnabled = false;
        st.IsPasswordAutosaveEnabled = false;
        core.ProcessFailed += delegate (object s, CoreWebView2ProcessFailedEventArgs e)
        {
            // which part of the web engine, why, and its exit code: what a crash report needs
            string why = "";
            try { why = " (" + e.Reason + ", exit code " + e.ExitCode + (string.IsNullOrEmpty(e.ProcessDescription) ? "" : ", " + e.ProcessDescription) + ")"; } catch { }
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive && Busy(why)) return;   // busy, not dead: wait
            // the engine itself closed (report #37, 8 Dec): this view is dead and a reload can't work. The
            // main window starts a new engine; pop-outs share the engine, so they leave it to the main window.
            bool whole = e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited;
            // closed cleanly (exit code 0): the PC going to sleep or shutting down, not a crash (#43, see EngineDead)
            bool clean = false;
            try { clean = whole && e.ExitCode == 0; } catch { }
            Log("web engine process failed: " + e.ProcessFailedKind + why + (!whole ? " - reloading" : Solo ? " - the main window starts a new one"
                : clean ? " - it closed cleanly (the PC going to sleep?): a new one in " + CLEAN_WAIT / 1000 + " s, or when the PC wakes" : " - starting a new one"));
            if (whole && Solo) return;
            if (!clean) Program.Crash("the web engine failed: " + e.ProcessFailedKind + why, null);   // so it can be sent as a report
            BeginInvoke((Action)delegate
            {
                if (whole) { EngineDead(clean); return; }
                try { Go(); }
                catch (Exception ex) { Log("reload failed (" + ex.Message + ")" + (Solo ? "" : " - starting a new web engine")); if (!Solo) EngineDead(false); }
            });
        };
        core.WebMessageReceived += delegate (object s, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string msg = "";
            try { msg = e.TryGetWebMessageAsString() ?? ""; } catch { }
            // first, and by its prefix: the state is page data, which must never be read as an order below
            if (msg.StartsWith("mirror:", StringComparison.Ordinal)) { if (!Solo) Mirror(msg.Substring(7)); return; }
            if (msg.Contains("\"type\":\"lock\""))
            {
                bool on = msg.Contains("\"on\":true");
                if (on != locked) Log(on ? "cockpit locked - cursor kept off this screen" : "cockpit unlocked");
                locked = on;
                Fence();
            }
            else if (msg.Contains("\"type\":\"debug\"")) Log("page: " + msg);
            else if (msg.Contains("\"type\":\"opacity\"")) { string m8 = msg; BeginInvoke((Action)delegate { SeeThrough(GameOverlay.Field(m8, "v")); }); }
            else if (msg.Contains("\"type\":\"see\"")) { string m9 = msg; BeginInvoke((Action)delegate { SeeMsg(m9); }); }
            else if (msg.Contains("\"type\":\"popsee\"") && !Solo)
            {
                // Settings in the main window, for one of its pop-outs (the only way back from click-through but the tray)
                string m10 = msg;
                BeginInvoke((Action)delegate { DashForm f; string id = GameOverlay.Field(m10, "id"); if (pops.TryGetValue(id, out f) && !f.IsDisposed) f.SeeMsg(m10); });
            }
            else if (msg.Contains("\"type\":\"overlay-set\""))
            {
                string m5 = msg;
                if (!Solo) BeginInvoke((Action)delegate
                {
                    string on5 = GameOverlay.Field(m5, "on"), sz = GameOverlay.Field(m5, "size");
                    if (on5 == "True" || on5 == "False") cfg.overlay = on5 == "True";
                    if (sz == "s" || sz == "m" || sz == "l") cfg.overlaySize = sz;
                    SaveSettings();
                    if (overlay != null) { overlay.On = cfg.overlay; overlay.Rescale(SizeOf(cfg.overlaySize)); }
                    Log("game overlay " + (cfg.overlay ? "on" : "off") + ", size " + cfg.overlaySize + " (chosen in the app)");
                    TellHost();
                });
            }
            else if (msg.Contains("\"type\":\"screen-set\"")) { string m6 = msg; if (!Solo) BeginInvoke((Action)delegate { SetScreen(GameOverlay.Field(m6, "monitor"), GameOverlay.Field(m6, "mode")); }); }
            else if (msg.Contains("\"type\":\"identify\"")) { if (!Solo) BeginInvoke((Action)Identify); }
            else if (msg.Contains("\"type\":\"shape\"")) { string m10 = msg; if (!Solo) BeginInvoke((Action)delegate { Shape(GameOverlay.Field(m10, "v")); }); }
            else if (msg.Contains("\"type\":\"inputs-set\"")) { string m7 = msg; if (!Solo) BeginInvoke((Action)delegate { if (inputs != null) inputs.Set(m7); }); }
            else if (msg.Contains("\"type\":\"inputs-seat\"")) { bool seatOn = msg.Contains("\"on\":true"); if (!Solo) BeginInvoke((Action)delegate { if (inputs != null) inputs.Seated = seatOn; }); }
            else if (msg.Contains("\"type\":\"inputs-test\"")) { if (!Solo) BeginInvoke((Action)delegate { if (inputs != null) inputs.Test(); }); }
            else if (msg.Contains("\"type\":\"inputs-cal\"")) { if (!Solo) BeginInvoke((Action)delegate { if (inputs != null) inputs.Calibrate(); }); }
            // MINING > AUTO-READ (13 Dec): on / off; whether you're scanning (from the telemetry); what a number is (the page knows the ores)
            else if (msg.Contains("\"type\":\"scan-set\""))
            {
                string m9 = msg;
                if (!Solo) BeginInvoke((Action)delegate { ScanSet(GameOverlay.Field(m9, "on") == "True"); });
                else if (owner != null && !owner.IsDisposed) owner.BeginInvoke((Action)delegate { owner.ScanSet(GameOverlay.Field(m9, "on") == "True"); });   // (14 Dec) switched in a MINING window: the main window has the scanner
            }
            else if (msg.Contains("\"type\":\"scan-want\""))
            {
                bool want = msg.Contains("\"on\":true");
                if (!Solo && scanner != null)
                {
                    string why = GameOverlay.Field(msg, "why") ?? "";
                    if (why.Length > 120) why = why.Substring(0, 120);
                    scanner.AskedWhy = why;
                    // while it's on, the page's reason changing without a start or stop (the seat or game mode) is worth a line too
                    if (cfg.scan && want == scanner.Wanted && why != "" && scanWhyLines < 300) { scanWhyLines++; Log("mining scanner: " + (want ? "asked to look" : "not asked to look") + " - " + why); }
                    scanner.Wanted = want;
                    bool wr = msg.Contains("\"refinery\":true");
                    if (cfg.scan && wr != scanner.RefWanted && scanWhyLines < 300) { scanWhyLines++; Log("refinery terminal: " + (wr ? "asked to look" : "not asked to look")); }
                    scanner.RefWanted = wr;
                }
            }
            else if (msg.Contains("\"type\":\"scan-label\""))
            {
                string m9 = msg;
                if (!Solo) BeginInvoke((Action)delegate
                {
                    if (scanLabel == null) return;
                    if (GameOverlay.Field(m9, "rs") == "0") { if (RockUp) scanLabel.Say(0, GameOverlay.Field(m9, "title"), GameOverlay.Field(m9, "sub"), GameOverlay.Field(m9, "tier"), GameOverlay.Field(m9, "head")); }   // a rock: can you break it (BREAK, 15 Dec)
                    else if (!RockUp && GameOverlay.Field(m9, "rs") == scanSent.ToString())
                        scanLabel.Say(scanSent, GameOverlay.Field(m9, "title"), GameOverlay.Field(m9, "sub"), GameOverlay.Field(m9, "tier"));
                });
            }
            // MINING > REPORT A SCANNER PROBLEM (20 Dec): a picture of the game for the report, back to the page that asked
            else if (msg.Contains("\"type\":\"shot\""))
            {
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    string what = "", b64 = ""; int sw = 0, sh = 0;
                    try { byte[] jpg = MiningScanner.Shot(out what, out sw, out sh); if (jpg != null) b64 = Convert.ToBase64String(jpg); }
                    catch (Exception ex) { what = "could not take it (" + ex.Message + ")"; }
                    Log("report picture: " + (b64 != "" ? sw + "x" + sh + ", " + (b64.Length * 3 / 4 / 1024) + " KB, the game " + (what == "front" ? "in front" : "behind another window") : "none - " + what));
                    string reply = "{\"type\":\"shot\",\"ok\":" + (b64 != "" ? "true" : "false") + ",\"what\":" + new JavaScriptSerializer().Serialize(what) + ",\"w\":" + sw + ",\"h\":" + sh + ",\"jpg\":\"" + b64 + "\"}";
                    try { BeginInvoke((Action)delegate { if (core != null) core.PostWebMessageAsString(reply); }); } catch { }
                });
            }
            else if (msg.Contains("\"type\":\"scan-ov\"")) { string m10 = msg; if (!Solo) BeginInvoke((Action)delegate { if (scanLabel != null) scanLabel.Set(m10); }); }
            else if (msg.Contains("\"type\":\"scan-ov-test\"")) { if (!Solo) BeginInvoke((Action)delegate { if (scanLabel != null) { scanSent = 0; scanLabel.Test(); Log("mining scan alert: test"); } }); }   // scanSent: a real read after it is labelled again
            else if (msg.Contains("\"type\":\"overlay-test\"")) { if (!Solo) BeginInvoke((Action)delegate { if (overlay != null) overlay.Test(); }); }
            else if (msg.Contains("\"type\":\"overlay-done\"")) { string m4 = msg; if (!Solo) BeginInvoke((Action)delegate { if (overlay != null) overlay.Done(GameOverlay.Field(m4, "id")); }); }
            else if (msg.Contains("\"type\":\"overlay\"")) { string m4 = msg; if (!Solo) BeginInvoke((Action)delegate { if (overlay != null) overlay.ShowNote(m4); }); }
            else if (msg.Contains("\"type\":\"openurl\"")) { string u = UrlFrom(msg); if (u != null) BeginInvoke((Action)delegate { OpenInBrowser(u); }); }
            // COPY (1 Dec): the page can't take focus, so the browser's own clipboard won't work - the app does it
            else if (msg.Contains("\"type\":\"copy\"")) { string t = CopyText(msg); if (t != null) BeginInvoke((Action)delegate { try { Clipboard.SetText(t); } catch { } }); }
            else if (msg.Contains("\"type\":\"byedone\"")) { if (Solo) { if (owner != null && !owner.IsDisposed) owner.BeginInvoke((Action)owner.ByeDone); } else BeginInvoke((Action)ByeDone); }
            else if (msg.Contains("\"type\":\"quit\"")) { if (Solo) BeginInvoke((Action)CloseSolo); else { Log("closed from the X"); BeginInvoke((Action)Quit); } }
            else if (msg.Contains("\"type\":\"popout\"") && !Solo) { string m3 = msg; BeginInvoke((Action)delegate { PopOut(TabFrom(m3)); }); }
            // an org window asked for from a solo window (the ORG tab popped out, SOCIAL's cards): the main window opens it
            else if (msg.Contains("\"type\":\"popout\"") && Solo) { string m3 = msg; if (owner != null && !owner.IsDisposed) owner.BeginInvoke((Action)delegate { string t = TabFrom(m3); if (IsOrgWin(t) || IsPanelWin(t) || IsGroupWin(t)) owner.PopOut(t); }); }
            else if (msg.Contains("\"type\":\"keys\"")) { bool on = msg.Contains("\"on\":true"); BeginInvoke((Action)delegate { TakeKeys(on); }); }
            else if (msg.Contains("\"type\":\"drag\"")) BeginInvoke((Action)BeginMove);
            else if (msg.Contains("\"type\":\"group-ready\"")) BeginInvoke((Action)TellGroup);
            else if (msg.Contains("\"type\":\"group\"")) { string m6 = msg; BeginInvoke((Action)delegate { GroupMsg(m6); }); }
            else if (msg.Contains("\"type\":\"panelsize\"")) { string m5 = msg; BeginInvoke((Action)delegate { PanelSize(m5); }); }
            else if (msg.Contains("\"type\":\"fill\"")) BeginInvoke((Action)ToggleFill);
            else if (msg.Contains("\"type\":\"update-apply\"")) BeginInvoke((Action)ApplyUpdate);
            else if (msg.Contains("\"type\":\"pin\"")) { bool on = msg.Contains("\"on\":true"); BeginInvoke((Action)delegate { SetPin(on); }); }
            else if (msg.Contains("\"type\":\"press\"")) OnPress(msg);
            else if (msg.Contains("\"type\":\"browse\"")) { string m2 = msg; BeginInvoke((Action)delegate { Browse(m2); }); }
        };
        // links never open a browser window
        core.NewWindowRequested += delegate (object s, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; };
        // a page load that failed (the page reloaded itself while the service was
        // restarting, 28 Nov) would leave an error page on the Edge: try again
        // A pop-out loaded twice: its STARTING screen was cut short by the real page at once,
        // reported as a failure (ConnectionAborted), and the retry loaded the page again 2 s later
        core.NavigationStarting += delegate (object s, CoreWebView2NavigationStartingEventArgs e) { lastNav = e.NavigationId; if ((e.Uri ?? "").StartsWith("data:")) waitNavs.Add(e.NavigationId); };
        core.NavigationCompleted += delegate (object s, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.IsSuccess) { TellHost(); if (!Solo) TellPopped(); return; }
            if (waitNavs.Remove(e.NavigationId) || e.NavigationId != lastNav) return;   // a STARTING / waiting screen, or replaced by a newer load: not a failure
            Log("page did not load (" + e.WebErrorStatus + ") - trying again in 2 s");
            StopRetry();
            var t = retry = new System.Windows.Forms.Timer { Interval = 2000 };
            // a pop-out put back on the bar inside those 2 s has no web view left to load into
            // (crash report #20, 1 Dec): skip the retry then, never throw
            t.Tick += delegate
            {
                t.Stop(); t.Dispose(); if (retry == t) retry = null;
                if (IsDisposed || Disposing) return;
                try { Go(); }
                catch (InvalidOperationException) { Log("page retry skipped: the window had closed"); }
            };
            t.Start();
        };
    }

    // A NEW WEB ENGINE (report #37, 8 Dec): the engine's own process closed (exit code 259), the
    // reload after it threw on the dead view, and the dash stayed blank until the app was started
    // again. Now the main window lets the dead view go and starts a new engine in the same window.
    // Pop-outs run on the same engine, so they close and open again on the new one, where they were.
    bool rebuilding;
    async void Rebuild()
    {
        if (rebuilding || Solo || IsDisposed || Disposing) return;
        rebuilding = true;
        engineDead = true;                                           // until the new one is up
        Log("web engine: starting a new one" + (reviveTries > 0 ? " (try " + (reviveTries + 1) + ")" : ""));
        StopRetry();
        var reopen = new List<string>();
        foreach (var kv in new List<KeyValuePair<string, DashForm>>(pops))
            if (!kv.Value.IsDisposed) { reopen.Add(kv.Key); try { kv.Value.Close(); } catch { } }
        var old = ctl;
        comp = null; ctl = null; core = null; env = null;           // nothing sends to the dead view meanwhile
        try { if (old != null) old.Close(); } catch { }
        if (freshComp)
        {
            // the composition device made before a sleep may not survive it: let it go, MakeView makes a new one
            freshComp = false;
            try { if (dtarget != null) Marshal.ReleaseComObject(dtarget); } catch { }
            try { if (dcomp != null) Marshal.ReleaseComObject(dcomp); } catch { }
            dtarget = null; dcomp = null; dvisual = null;
            Log("web engine: a fresh composition device (the PC has slept)");
        }
        try
        {
            await MakeView();
            if (ctl != null) ctl.Bounds = ClientRectangle;
            Go();
            foreach (var t in reopen) PopOut(t);
            engineDead = false; reviveTries = 0;
            Log("web engine started again" + (reopen.Count > 0 ? " (" + reopen.Count + " pop-out window(s) opened again)" : ""));
        }
        catch (Exception e)
        {
            reviveTries++;
            if (reviveTries < REVIVE_MAX)
            {
                Log("could not start the web engine again: " + e.Message + " - trying again in " + REVIVE_GAP / 1000 + " s");
                ReviveIn(REVIVE_GAP);
            }
            else
            {
                Log("could not start the web engine again: " + e.Message + " - gave up after " + REVIVE_MAX + " tries");
                Program.Crash("the web engine could not start again: " + e.Message, null);
            }
        }
        finally { rebuilding = false; }
    }

    // SLEEP (report #43, the dev copy, 11 and 12 Dec; most likely #41 too): going to sleep, the PC
    // closed the web engine cleanly (exit code 0) seconds before it slept. A new engine was started at
    // once, as Windows went to sleep, and when the PC woke the app was gone with nothing in its log - it
    // died outside .NET, most likely on the composition device from before the sleep. So a dead engine
    // now waits: a few seconds after a crash, longer after a clean close (sleep may be on its way), never
    // while the PC sleeps, and 5 s after it wakes, with a fresh composition device. A new engine that
    // fails to start is tried again every 10 s, 6 times in all.
    const int CRASH_WAIT = 2000, CLEAN_WAIT = 15000, WAKE_WAIT = 5000, REVIVE_GAP = 10000, REVIVE_MAX = 6;

    // A page that stops answering is usually busy, not dead ("exit code 259" = still running), and
    // WebView2 raises RenderProcessUnresponsive again every few seconds until it answers. Up to 0.1.68
    // the first one reloaded the page, which started all its work again and made runs of freezes
    // (reports #71 and #73, 18-19 Dec: three each, 20-45 s apart). So wait: reload, and report a crash,
    // only if it is still not answering after BUSY_GIVE_UP seconds. Events more than BUSY_GAP apart
    // are separate runs.
    const int BUSY_GIVE_UP = 60, BUSY_GAP = 40;
    DateTime busySince = DateTime.MinValue, busyLast = DateTime.MinValue;
    bool busyProbe = false;

    bool Busy(string why)   // true: keep waiting; false: given up, reload
    {
        DateTime now = DateTime.Now;
        if (busySince == DateTime.MinValue || (now - busyLast).TotalSeconds > BUSY_GAP) busySince = now;
        busyLast = now;
        int s = (int)(now - busySince).TotalSeconds;
        if (s >= BUSY_GIVE_UP) { busySince = DateTime.MinValue; return false; }
        Log("page not answering" + (s > 0 ? " (" + s + " s so far)" : "") + why + " - waiting up to " + BUSY_GIVE_UP + " s before reloading");
        if (!busyProbe && core != null)
        {
            // a script runs only once the page answers again: log when that is (a run still reloads at BUSY_GIVE_UP)
            busyProbe = true;
            DateTime from = busySince;
            try
            {
                core.ExecuteScriptAsync("1").ContinueWith(t =>
                {
                    try { BeginInvoke((Action)delegate { busyProbe = false; if (busySince == from && !t.IsFaulted) Log("page answering again after " + (int)(DateTime.Now - from).TotalSeconds + " s"); }); }
                    catch { busyProbe = false; }
                });
            }
            catch { busyProbe = false; }
        }
        return true;
    }
    bool engineDead, asleep, freshComp;
    int reviveTries;
    System.Windows.Forms.Timer reviveTimer;
    void EngineDead(bool clean)
    {
        engineDead = true; reviveTries = 0;
        if (asleep) { ReviveIn(0); Log("web engine: waiting for the PC to wake"); return; }
        ReviveIn(clean ? CLEAN_WAIT : CRASH_WAIT);
    }
    void ReviveIn(int ms)
    {
        if (reviveTimer != null) { reviveTimer.Stop(); reviveTimer.Dispose(); reviveTimer = null; }
        if (ms <= 0 || IsDisposed || Disposing) return;
        reviveTimer = new System.Windows.Forms.Timer { Interval = ms };
        reviveTimer.Tick += delegate { ReviveIn(0); Revive(); };
        reviveTimer.Start();
    }
    void Revive()
    {
        if (!engineDead || asleep || IsDisposed || Disposing) return;
        if (rebuilding) { ReviveIn(2000); return; }
        Rebuild();
    }
    void Power(long what)
    {
        if (what == 4)                                                 // PBT_APMSUSPEND
        {
            asleep = true; ReviveIn(0);
            Log("the PC is going to sleep" + (engineDead ? " - the web engine starts again when it wakes" : ""));
        }
        else if (what == 7 || what == 0x12)                            // PBT_APMRESUMESUSPEND / PBT_APMRESUMEAUTOMATIC (both come)
        {
            bool was = asleep;
            asleep = false; freshComp = true;
            if (was) Log("the PC woke up" + (engineDead ? " - starting the web engine again in " + WAKE_WAIT / 1000 + " s" : ""));
            if (engineDead && !rebuilding) { reviveTries = 0; ReviveIn(WAKE_WAIT); }
        }
    }

    void Go()
    {
        if (core == null) return;                                  // between engines (see Rebuild)
        if (IsGroupWin(solo) && ServiceUp()) { core.Navigate(URL + "group.html?host=window"); return; }
        if (Solo && ServiceUp()) { core.Navigate(URL + "?solo=" + SoloQuery(solo) + "&host=window"); return; }
        if (ServiceUp()) { core.Navigate(URL + (Windowed ? "?host=window" : "")); return; }
        core.NavigateToString(Waiting("THE DASHBOARD SERVICE IS NOT RUNNING - SEE data" + (char)92 + "app.log"));
        // keep looking: the page comes back by itself once the service is up again
        var t = new System.Windows.Forms.Timer { Interval = 3000 };
        t.Tick += delegate { t.Stop(); t.Dispose(); Go(); };
        t.Start();
    }

    static string Waiting(string what)
    {
        return "<html><body style='margin:0;background:#04080d;color:#5fd8f5;font:22px Bahnschrift,sans-serif;letter-spacing:.2em;" +
               "display:grid;place-items:center;height:100vh'>SPOONER // SYSTEMS &nbsp; <span style='color:#86a2b3'>" + what + "</span></body></html>";
    }

    static bool ServiceUp()
    {
        try
        {
            var rq = (HttpWebRequest)WebRequest.Create(URL + "api/config");
            rq.Timeout = 800;
            rq.Proxy = null;
            using (var r = (HttpWebResponse)rq.GetResponse()) return r.StatusCode == HttpStatusCode.OK;
        }
        catch { return false; }
    }

    void StartService()
    {
        if (ServiceUp()) { Log("service already running"); return; }
        string py = FindPython();
        if (py == null) { Log("no Python found - set \"python\" in data\\window.json"); return; }
        try
        {
            string script = Path.Combine(root, "server", "dash_server.py");
            if (!File.Exists(script)) script = Path.Combine(root, "server", "dash_server.pyc");
            var psi = new ProcessStartInfo(py, "\"" + script + "\"");
            psi.WorkingDirectory = root;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.EnvironmentVariables["SPOONER_PORT"] = cfg.port.ToString();
            if (cfg.bind.Length > 0) psi.EnvironmentVariables["SPOONER_BIND"] = cfg.bind;
            server = Process.Start(psi);
            Log("service started with " + py);
        }
        catch (Exception e) { Log("service did not start: " + e.Message); return; }
        for (int i = 0; i < 60 && !ServiceUp(); i++) Thread.Sleep(250);
    }

    string FindPython()
    {
        if (cfg.python.Length > 0 && File.Exists(cfg.python)) return cfg.python;
        string bundled = Path.Combine(root, "runtime", "python", "python.exe");
        if (File.Exists(bundled)) return bundled;
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            try
            {
                // python.exe, not pythonw.exe: started with no window anyway, and it is the one
                // Windows Firewall already lets on the network (for OBS on the streaming PC)
                string p = Path.Combine(dir.Trim(), "python.exe");
                if (dir.Trim().Length > 0 && File.Exists(p) && !p.Contains("WindowsApps")) return p;
            }
            catch { }
        }
        string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Python");
        if (Directory.Exists(local))
            foreach (string d in Directory.GetDirectories(local))
                if (File.Exists(Path.Combine(d, "python.exe"))) return Path.Combine(d, "python.exe");
        return null;
    }

    // ------------------------------------------------------------ tray
    void BuildTray()
    {
        tray = new NotifyIcon();
        tray.Icon = Icon ?? SystemIcons.Application;
        tray.Text = cfg.name;
        tray.Visible = true;
        tray.DoubleClick += delegate { BringBack(); };
        var menu = new ContextMenuStrip();
        menu.Opening += delegate { FillMenu(menu); };
        FillMenu(menu);
        tray.ContextMenuStrip = menu;
        overlay = new GameOverlay(Log, OverlayBlocked) { On = cfg.overlay, BannerScale = SizeOf(cfg.overlaySize) };
        inputs = new InputStrip(Log, m => { try { if (core != null) core.PostWebMessageAsString(m); } catch { } });   // stick inputs: off until the page sends what to show
        Log("game overlay " + (cfg.overlay ? "on" : "off") + (GameOverlay.AnyWindow ? " (test: over any window)" : ""));
        // the mining scanner (13 Dec): its own thread; the label over the game, and the page, hear from it here
        scanLabel = new ScanLabel { Log = Log, Avoid = () => overlay != null ? overlay.BannerRect : Rectangle.Empty };   // its place and size: the page sends them (scan-ov)
        scanner = new MiningScanner(Log) { Enabled = cfg.scan };
        scanner.Found = (v, box) => { try { BeginInvoke((Action)delegate { ScanFound(v, box); }); } catch { } };
        scanner.Lost = () => { try { BeginInvoke((Action)delegate { if (scanLabel != null && !RockUp) scanLabel.Gone(); }); } catch { } };
        scanner.RockFound = k => { try { BeginInvoke((Action)delegate { RockFound(k); }); } catch { } };
        scanner.RockLost = () => { try { BeginInvoke((Action)delegate { if (RockUp && scanLabel != null) scanLabel.Gone(); rockSeen = 0; }); } catch { } };
        scanner.RockGone = () => { try { BeginInvoke((Action)delegate { rockSent = ""; TellMining("{\"type\":\"rock-gone\"}"); }); } catch { } };
        scanner.ListsFound = (l, mass) => { try { BeginInvoke((Action)delegate { ListsFound(l, mass); }); } catch { } };
        scanner.RefFound = l => { try { BeginInvoke((Action)delegate { RefineryFound(l); }); } catch { } };
        scanner.Start();
        if (cfg.scan) Log("mining scanner on");
    }
    MiningScanner scanner;
    ScanLabel scanLabel;
    int scanWhyLines;
    int scanSent, scanSentAt;
    // AUTO-READ on / off, from the main window or MINING in its own window (14 Dec); both are told
    void ScanSet(bool on)
    {
        cfg.scan = on;
        SaveSettings();
        if (scanner != null) scanner.Enabled = cfg.scan;
        if (!cfg.scan && scanLabel != null) scanLabel.Clear();
        Log("mining scanner " + (cfg.scan ? "on" : "off") + " (chosen in the app)");
        TellHost();
        DashForm mp;
        if (pops.TryGetValue("mining", out mp) && !mp.IsDisposed) mp.TellHost();
    }
    // a number read: the label follows it; the page hears each new number (and says what it is: scan-label)
    void ScanFound(int v, Rectangle box)
    {
        if (scanLabel == null || !cfg.scan) return;
        bool mine = !RockUp, back = mine && labelRock;       // while a rock's panel is up the alert is the rock's; after it, the number's again
        if (mine) { labelRock = false; if (v != scanSent || back) scanLabel.Clear(); scanLabel.Seen(box); }
        if (v == scanSent && !back && Environment.TickCount - scanSentAt < 15000) return;
        if (v != scanSent) Log("mining scanner read " + v + " (" + scanner.Looks + " follow-up reads, " + scanner.Fulls + " screen searches, " + scanner.Mids + " middle searches, " + scanner.Ms + " ms so far)");
        scanSent = v; scanSentAt = Environment.TickCount;
        TellMining("{\"type\":\"scan\",\"rs\":" + v + (RockUp ? ",\"rock\":true" : "") + "}");   // rock: a rock's panel is up too, so WHAT IT IS stays on the rock
    }
    void TellMining(string m)                       // the page, and (14 Dec) MINING in its own window
    {
        try { if (core != null) core.PostWebMessageAsString(m); } catch { }
        DashForm mp;
        if (pops.TryGetValue("mining", out mp) && !mp.IsDisposed && mp.core != null) try { mp.core.PostWebMessageAsString(m); } catch { }
    }
    // REFINERY (15 Dec): the orders on the terminal. The page keeps the list. Letters, digits, spaces, "-" and "|" only, so no escaping
    string refSaid = ""; int refLines;
    void RefineryFound(RefineryReader.Look l)
    {
        if (!cfg.scan) return;
        string j = "", said = l.place;
        foreach (var o in l.orders)
        {
            j += (j == "" ? "" : ",") + "{\"no\":" + o.no + ",\"time\":\"" + o.time + "\",\"rows\":\"" + o.rows + "\"}";
            said += "; order " + o.no + ", " + o.time + " left, " + o.rows.Replace("|", " / ");
        }
        if (l.orders.Count == 0) said += "; no order read (" + l.why + ")";
        if (said != refSaid && refLines < 150) { refSaid = said; refLines++; Log("refinery terminal: " + said); }
        TellMining("{\"type\":\"refinery\",\"place\":\"" + l.place + "\",\"orders\":[" + j + "]}");
    }
    // WHAT IT IS (15 Dec): what the rock is made of, and what's in the hold. Letters, digits, dots and "?" only, so no escaping
    string listSaid = "", holdSaid = ""; int listLines;
    void ListsFound(RockReader.Lists l, int mass)
    {
        if (!cfg.scan) return;
        if (listLines < 200 && l.comp != "" && l.comp.IndexOf('?') < 0 && mass + l.comp != listSaid) { listSaid = mass + l.comp; listLines++; Log("mining scanner read what's in it: " + l.scu + " SCU, " + l.comp.Replace("|", " / ")); }
        if (listLines < 200 && l.used != "" && l.used + l.cap != holdSaid) { holdSaid = l.used + l.cap; listLines++; Log("mining scanner read the hold: " + l.used + " of " + l.cap + " SCU" + (l.cargo != "" ? ", " + l.cargo.Replace("|", " / ") : "")); }
        TellMining("{\"type\":\"rock-lists\",\"mass\":" + mass + ",\"scu\":\"" + l.scu + "\",\"comp\":\"" + l.comp + "\",\"used\":\"" + l.used + "\",\"cap\":\"" + l.cap + "\",\"cargo\":\"" + l.cargo + "\"}");
    }
    // BREAK (15 Dec): a rock read off the SCAN RESULTS panel. The page works out whether your lasers can break it
    string rockSent = ""; int rockSentAt, rockSeen; bool labelRock;
    bool RockUp { get { return rockSeen != 0 && Environment.TickCount - rockSeen < 3000; } }
    void RockFound(RockReader.Rock k)
    {
        if (scanLabel == null || !cfg.scan) return;
        bool back = !labelRock || !RockUp;
        string rock = k.mass + "|" + k.res + "|" + k.side + (k.extract ? "|x" : "");
        if (k.extract) { if (RockUp) scanLabel.Gone(); rockSeen = 0; back = false; }   // pulling pieces in: nothing to say about breaking them
        else
        {
            rockSeen = Environment.TickCount; if (rockSeen == 0) rockSeen = 1;
            if (back) scanLabel.Clear();
            labelRock = true; scanLabel.Seen(k.head);
        }
        string now = rock + "|" + k.inst.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        if (now == rockSent && !back && Environment.TickCount - rockSentAt < 15000) return;
        if (!rockSent.StartsWith(rock + "|")) Log("mining scanner read a rock: " + k.mass + " kg, " + k.res + "%" + (k.side > 0 ? " (red)" : k.side < 0 ? " (green)" : "") + ", instability " + (k.inst >= 0 ? k.inst.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "not read yet"));
        rockSent = now; rockSentAt = Environment.TickCount;
        var name = new System.Text.StringBuilder(); foreach (char c in k.name) if (c >= 'A' && c <= 'Z') name.Append(c);
        string m = "{\"type\":\"rock\",\"mass\":" + k.mass + ",\"res\":" + k.res + ",\"inst\":" + k.inst.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + ",\"side\":" + k.side + (k.extract ? ",\"extract\":true" : "") + ",\"name\":\"" + name + "\"}";
        TellMining(m);
    }
    GameOverlay overlay;
    InputStrip inputs;
    bool overlayBlockedSaid;
    static float SizeOf(string s) { return s == "s" ? 0.8f : s == "l" ? 1.3f : 1f; }
    // Star Citizen in exclusive Fullscreen: nothing can show over it, so say so once
    void OverlayBlocked()
    {
        if (overlayBlockedSaid || core == null) return;
        overlayBlockedSaid = true;
        Log("game overlay: the game is in exclusive fullscreen - it needs Borderless");
        try { core.PostWebMessageAsString("{\"type\":\"overlay-blocked\"}"); } catch { }
    }

    void FillMenu(ContextMenuStrip menu)
    {
        menu.Items.Clear();
        var head = new ToolStripMenuItem(cfg.name);
        head.Enabled = false;
        menu.Items.Add(head);
        menu.Items.Add(new ToolStripSeparator());
        var lk = new ToolStripMenuItem(locked ? "Unlock the cockpit" : "Lock the cockpit (keep the mouse off it)");
        lk.Checked = locked;
        lk.Click += delegate { SetPageLock(!locked); };
        menu.Items.Add(lk);
        if (Windowed)
        {
            var pin = new ToolStripMenuItem("Keep on top");
            pin.Checked = cfg.pinned;
            pin.Click += delegate { SetPin(!cfg.pinned); };
            menu.Items.Add(pin);
            if (WindowState == FormWindowState.Maximized)
            {
                var back = new ToolStripMenuItem("Back to its own size (stop filling the screen)");
                back.Click += delegate { Unfill(); };
                menu.Items.Add(back);
            }
            var reset =new ToolStripMenuItem("Reset the window (16:9, middle of the screen)");
            reset.Click += delegate { cfg.winW = 0; placed = false; PlaceWindow(); Remember(); };
            menu.Items.Add(reset);
        }
        bool anyGhost = false;
        foreach (var f in pops.Values) if (!f.IsDisposed && f.ghost) anyGhost = true;
        if (anyGhost)
        {
            var clk = new ToolStripMenuItem("Make the click-through pop-outs clickable again");
            clk.Click += delegate { AllClickable(); };
            menu.Items.Add(clk);
        }
        // one Screen menu (7 Dec): the same choices as Settings > SCREEN, numbered as on its map
        var scr = new ToolStripMenuItem("Screen");
        var auto = new ToolStripMenuItem("Automatic (the Edge-sized screen, or a 32:9 one)");
        auto.Checked = cfg.monitor.Length == 0;
        auto.Click += delegate { SetScreen("", cfg.mode); };
        scr.DropDownItems.Add(auto);
        foreach (var s in Screen.AllScreens)
        {
            var it = new ToolStripMenuItem(ScreenNo(s) + "   " + s.Bounds.Width + " x " + s.Bounds.Height + (s.Primary ? "   (main)" : ""));
            string dev = s.DeviceName;
            it.Checked = string.Equals(cfg.monitor, dev, StringComparison.OrdinalIgnoreCase);
            it.Click += delegate { SetScreen(dev, cfg.mode); };
            scr.DropDownItems.Add(it);
        }
        scr.DropDownItems.Add(new ToolStripSeparator());
        var fill = new ToolStripMenuItem("Fill the screen");
        fill.Checked = !Windowed;
        fill.Click += delegate { if (Windowed) SetScreen(cfg.monitor, "edge"); };
        scr.DropDownItems.Add(fill);
        var flo = new ToolStripMenuItem("Floating window");
        flo.Checked = Windowed;
        flo.Click += delegate { if (!Windowed) SetScreen(cfg.monitor, "window"); };
        scr.DropDownItems.Add(flo);
        scr.DropDownItems.Add(new ToolStripSeparator());
        var idf = new ToolStripMenuItem("Identify screens");
        idf.Click += delegate { Identify(); };
        scr.DropDownItems.Add(idf);
        menu.Items.Add(scr);
        var ov = new ToolStripMenuItem("Game overlay (invites over the game - Borderless)");
        ov.Checked = cfg.overlay;
        ov.Click += delegate { cfg.overlay = !cfg.overlay; SaveSettings(); if (overlay != null) overlay.On = cfg.overlay; Log("game overlay " + (cfg.overlay ? "on" : "off")); TellHost(); };
        menu.Items.Add(ov);
        var cap = new ToolStripMenuItem("Hide from OBS and screenshots");
        cap.Checked = cfg.hideFromCapture;
        cap.Click += delegate { cfg.hideFromCapture = !cfg.hideFromCapture; SaveSettings(); ApplyCapture(); };
        menu.Items.Add(cap);
        var reload = new ToolStripMenuItem("Reload");
        reload.Click += delegate { if (core != null) Go(); };
        menu.Items.Add(reload);
        // for a bug report: the logs zipped onto the Desktop (the service does it), or the folder
        var report = new ToolStripMenuItem("Save a crash report");
        report.Click += delegate
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { using (var wc = new WebClient()) wc.UploadString(URL + "api/report", "POST", "{}"); }
                catch { try { Process.Start("explorer.exe", "\"" + data + "\""); } catch { } }
            });
        };
        menu.Items.Add(report);
        var folder = new ToolStripMenuItem("Open the app folder");
        folder.Click += delegate { Process.Start("explorer.exe", "\"" + root + "\""); };
        menu.Items.Add(folder);
        menu.Items.Add(new ToolStripSeparator());
        var quit = new ToolStripMenuItem("Quit");
        quit.Click += delegate { Quit(); };
        menu.Items.Add(quit);
    }

    // the tray icon, double-clicked: the window in front, on a screen
    void BringBack()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        if (Windowed) PlaceWindow();
        Show();
        bool top = TopMost; TopMost = true; TopMost = top;     // to the front without taking focus
    }

    // Settings > UPDATES > INSTALL: the service has unpacked the new version and
    // written data\update\apply.ps1, which waits for this app to close, copies the
    // new files over (never data\), and starts it again
    void ApplyUpdate()
    {
        string ps1 = Path.Combine(data, "update", "apply.ps1");
        if (!File.Exists(ps1)) { Log("update: nothing to install"); return; }
        try
        {
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + ps1 + "\" -AppPid " + Process.GetCurrentProcess().Id);
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.WorkingDirectory = root;
            Process.Start(psi);
            Log("update: installing, then starting again");
            Quit();
        }
        catch (Exception e) { Log("update: could not start the installer: " + e.Message); }
    }

    // start again a moment after this one has gone (one copy at a time)
    void Relaunch()
    {
        try
        {
            var psi = new ProcessStartInfo("cmd.exe", "/c timeout /t 2 /nobreak >nul & start \"\" \"" + Application.ExecutablePath + "\"");
            psi.CreateNoWindow = true; psi.UseShellExecute = false; psi.WorkingDirectory = root;
            Process.Start(psi);
        }
        catch (Exception e) { Log("could not restart: " + e.Message); }
        Quit();
    }

    // Quitting: first each window tells the party server it's going (window.spoonerBye),
    // so your party and friends see you offline at once rather than 20 s later. Each answers
    // "byedone"; after 1.5 s it quits anyway.
    bool quitting, gone;
    int byeWaiting;
    void Quit()
    {
        if (quitting) return;
        quitting = true;
        locked = false;
        try { Fence(); } catch { }
        var cores = new List<CoreWebView2>();
        if (core != null) cores.Add(core);
        foreach (var f in pops.Values) if (!f.IsDisposed && f.core != null) cores.Add(f.core);
        byeWaiting = cores.Count;
        foreach (var c in cores)
        {
            try { c.ExecuteScriptAsync("window.spoonerBye ? window.spoonerBye() : chrome.webview.postMessage('{\"type\":\"byedone\"}')"); }
            catch { byeWaiting--; }
        }
        if (byeWaiting <= 0) { Gone(); return; }
        var t = new System.Windows.Forms.Timer { Interval = 1500 };
        t.Tick += delegate { t.Stop(); Gone(); };
        t.Start();
    }
    void ByeDone() { if (--byeWaiting <= 0) Gone(); }

    // Signing in: the page asks for the sign-in page in the person's own browser.
    // Only these places, so a page can never make it open anything else.
    // what the page may put on the clipboard: a short line of text (a friend code), nothing else
    static string CopyText(string msg)
    {
        try
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(msg);
            object o; if (!d.TryGetValue("text", out o) || o == null) return null;
            string t = o.ToString();
            if (t.Length == 0 || t.Length > 64) return null;
            foreach (char c in t) if (char.IsControl(c)) return null;
            return t;
        }
        catch { }
        return null;
    }
    static string UrlFrom(string msg)
    {
        try
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(msg);
            object o; if (!d.TryGetValue("url", out o) || o == null) return null;
            Uri u; if (!Uri.TryCreate(o.ToString(), UriKind.Absolute, out u)) return null;
            string h = u.Host.ToLowerInvariant();
            // discord.com too (6 Dec): 0.1.47 dropped Discord sign-in links, so the party server sends them by way of itself
            if (u.Scheme == "https" && (h == "id.twitch.tv" || h == "discord.com" || h == "party.citizenspooner.com")) return u.AbsoluteUri;
            // Settings > GENERAL's SUPPORT AND UPDATES: exactly these two, nothing else on those sites
            if (u.AbsoluteUri == "https://discord.gg/SpoonerCrew" || u.AbsoluteUri == "https://www.twitch.tv/citizenspooner" || u.AbsoluteUri == "https://streamelements.com/citizenspooner/tip") return u.AbsoluteUri;
            if (u.Scheme == "http" && (h == "127.0.0.1" || h == "localhost")) return u.AbsoluteUri;   // a test party server
        }
        catch { }
        return null;
    }
    void OpenInBrowser(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); Log("page opened in the browser: " + new Uri(url).Host); }
        catch (Exception e) { Log("could not open the browser: " + e.Message); }
    }
    void Gone()
    {
        if (gone) return;
        gone = true;
        try { tray.Visible = false; } catch { }
        try
        {
            if (server != null && !server.HasExited) { server.Kill(); Log("service stopped"); }
        }
        catch { }
        Log("quit");
        Application.Exit();
    }

    // ------------------------------------------------------------ tabs in their own windows
    static string TabName(string t)
    {
        switch (t) { case "suit": return "On Foot"; case "flight": return "Flight"; case "ground": return "Ground"; case "mfd": return "MFD"; case "fleet": return "Social"; case "org": return "Org"; case "keys": return "Keybinds"; case "mining": return "Mining"; case "bp": return "Blueprints"; }
        if (IsOrgWin(t)) return "Org";
        if (IsPanelWin(t)) return t.StartsWith("mfd:") ? "MFD" : "Panel";
        if (IsGroupWin(t)) return "Combined";
        return t;
    }

    static string TabFrom(string msg)
    {
        try
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(msg);
            object t;
            if (d.TryGetValue("tab", out t) && t != null && t.ToString() == "panel")      // a panel or an MFD page (6 Dec)
            {
                object o; string k = null;
                if (d.TryGetValue("mfd", out o) && o != null) k = "mfd:" + o; else if (d.TryGetValue("panel", out o) && o != null) k = "panel:" + o; else if (d.TryGetValue("group", out o) && o != null) k = "group:" + o;
                return IsPanelWin(k) || IsGroupWin(k) ? k : null;
            }
            if (d.TryGetValue("tab", out t) && t != null && Array.IndexOf(TABS, t.ToString()) >= 0)
            {
                object o;   // an org's own window: tab "org" with its id (letters, digits, - and _ only)
                if (t.ToString() == "org" && d.TryGetValue("org", out o) && o != null && System.Text.RegularExpressions.Regex.IsMatch(o.ToString(), "^[A-Za-z0-9_-]{1,40}$")) return "org:" + o;
                return t.ToString();
            }
        }
        catch { }
        return null;
    }

    // the main window: open a tab in its own window, or bring it forward if it's already out
    void PopOut(string tab)
    {
        if (tab == null || core == null) return;
        DashForm f;
        if (pops.TryGetValue(tab, out f) && !f.IsDisposed) { f.BringBack(); return; }
        var inside = new List<string>();
        if (IsPanelWin(tab)) { foreach (var kv in pops) if (IsGroupWin(kv.Key) && !kv.Value.IsDisposed && GroupKeys(kv.Key).Contains(tab)) { kv.Value.BringBack(); return; } }   // out already, in a combined window
        else if (IsGroupWin(tab)) { inside = GroupKeys(tab); if (inside.Count < 2) { Log("combined pop-out " + tab + ": no layout kept for it"); SetPopOpen(tab, false); return; } }
        f = new DashForm(tab, this, env);
        pops[tab] = f;
        f.Show();
        SetPopOpen(tab, true);
        Log("tab in its own window: " + tab + (inside.Count > 0 ? " (" + string.Join(", ", inside.ToArray()) + ")" : ""));
        foreach (var k in inside) if (pops.TryGetValue(k, out f) && !f.IsDisposed) f.CloseSolo();   // each panel once: it's in the combined one now
        TellPopped();
    }

    // a solo window closed by the person: the tab goes back on the main bar
    void PopClosed(string tab)
    {
        pops.Remove(tab);
        SetPopOpen(tab, false);
        if (IsGroupWin(tab)) KeepClosed(tab);
        Log("tab back on the bar: " + tab);
        TellPopped();
    }

    void TellPopped()
    {
        if (core == null) return;
        var open = new List<string>();
        var all = ReadPops();
        foreach (var kv in pops) if (!kv.Value.IsDisposed) { open.Add(kv.Key); if (IsGroupWin(kv.Key)) open.AddRange(KeysOf(all, kv.Key)); }   // the panels inside count as out too
        var shut = new List<Dictionary<string, object>>();                      // combined ones closed lately: the right-click menu offers them again
        foreach (var kv in all) if (IsGroupWin(kv.Key) && !pops.ContainsKey(kv.Key)) shut.Add(new Dictionary<string, object> { { "id", kv.Key.Substring(6) }, { "keys", KeysOf(all, kv.Key) } });
        var wins = new List<Dictionary<string, object>>();
        foreach (var kv in pops)
        {
            if (kv.Value.IsDisposed) continue;
            string nm = kv.Value.Text; int dash = nm.IndexOf(" - "); if (dash >= 0) nm = nm.Substring(dash + 3);
            wins.Add(new Dictionary<string, object> { { "id", kv.Key }, { "name", nm }, { "a", kv.Value.SeePct }, { "hover", kv.Value.seeHover }, { "ghost", kv.Value.ghost } });
        }
        var js = new JavaScriptSerializer();
        try { core.PostWebMessageAsString("{\"type\":\"popped\",\"tabs\":" + js.Serialize(open) + ",\"wins\":" + js.Serialize(wins) + ",\"groups\":" + js.Serialize(shut) + "}"); } catch { }
    }

    void CloseSolo() { closingSolo = true; Close(); }

    // a panel's window: the page says how big its box is (CSS pixels, and the screen's scale). The window
    // takes that shape at the same scale as before - 1x the first time - kept between half and twice.
    void PanelSize(string msg)
    {
        if (!IsPanelWin(solo) || IsDisposed) return;
        try
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(msg);
            double w = Convert.ToDouble(d["w"]), h = Convert.ToDouble(d["h"]), dpr = d.ContainsKey("dpr") ? Convert.ToDouble(d["dpr"]) : 1;
            if (w < 20 || h < 20 || w > 4000 || h > 3000) return;
            dpr = Clamp(dpr, 0.5, 4);
            double oldW = natW;
            bool saved = cfg.winW > 0 && cfg.winH > 0;
            natW = w * dpr; natH = h * dpr;
            object o;
            if (d.TryGetValue("name", out o) && o != null && o.ToString().Length > 0 && o.ToString().Length <= 40)
            {
                string was = Text;
                Text = cfg.name + " - " + System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(o.ToString().ToLowerInvariant());
                if (Text != was && owner != null && !owner.IsDisposed) owner.TellPopped();   // Settings' list of pop-outs names it
            }
            if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
            double k = oldW > 0 && saved ? Width / oldW : saved ? Width / natW : 1;          // the scale it was at
            k = Clamp(k, PANEL_MIN, PANEL_MAX);
            int iw = (int)Math.Round(natW * k), ih = (int)Math.Round(natH * k);
            if (iw != Width || ih != Height) Size = new Size(iw, ih);
            Remember();
            Log("panel window " + solo + ": " + iw + "x" + ih + " (" + k.ToString("0.00") + "x)");
        }
        catch { }
    }

    // where each tab's window was, whether it's kept on top, and whether it was open: data\popouts.json
    // ------------------------------------------------------------ COMBINED POP-OUTS
    // "you go to drag gload into the velocity panel, it lets you combined them and customise the layout": let go of one
    // panel's window with the mouse over another's and they become one window. That's a "group:<id>" window showing
    // app/group.html, which holds each panel in a frame of its own. Its layout is a tree, kept in popouts.json:
    //   a panel { k:"panel:g" }, or a split { d:"r"|"c" (a row or a column), c:[...], s:[sizes] }
    // The page owns the tree once it's open (moving, sizing, pulling out) and sends it here on every change, with where
    // each panel is ("cells", as parts of the window), so a drop can land beside the right one.
    Rectangle moveFrom;                        // where the window was when this move or resize began
    DropMark mark; DashForm dropOn; string dropSide, dropAt;
    DashForm joining;                          // the window being taken into this combined one: closed once the page has it
    List<object[]> cells = new List<object[]>();   // key, x, y, w, h (0 to 1)
    const double JOIN_GROW = 1.35;             // a panel taken in is made at most this much bigger to match

    static List<string> KeysIn(object node, int deep)
    {
        var l = new List<string>(); var d = node as Dictionary<string, object>; object o;
        if (d == null || deep > 10) return l;
        if (d.TryGetValue("k", out o) && o != null) { if (IsPanelWin(o.ToString())) l.Add(o.ToString()); return l; }
        if (d.TryGetValue("c", out o) && o is System.Collections.IEnumerable && !(o is string)) foreach (var c in (System.Collections.IEnumerable)o) l.AddRange(KeysIn(c, deep + 1));
        return l;
    }
    static List<string> KeysOf(Dictionary<string, object> all, string group)
    {
        object o; var e = all.TryGetValue(group, out o) ? o as Dictionary<string, object> : null;
        return e != null && e.TryGetValue("tree", out o) ? KeysIn(o, 0) : new List<string>();
    }
    List<string> GroupKeys(string group) { return KeysOf(ReadPops(), group); }
    // this window as something to put into a layout: its panel or its tree, and its size now
    Dictionary<string, object> AsPart()
    {
        if (!IsGroupWin(solo)) return new Dictionary<string, object> { { "k", solo } };
        object o; return PopEntry(ReadPops(), solo).TryGetValue("tree", out o) ? o as Dictionary<string, object> : null;
    }

    // the pop-out under the mouse that this one could join, the front one if they overlap
    DashForm JoinTarget(Native.POINT p)
    {
        if (owner == null || owner.IsDisposed) return null;
        var hit = new Dictionary<IntPtr, DashForm>(); DashForm one = null;
        foreach (var f in owner.pops.Values)
            if (f != this && !f.IsDisposed && f.IsHandleCreated && f.Visible && !f.ghost && f.WindowState == FormWindowState.Normal && CanJoin(f.solo) && f.Bounds.Contains(p.X, p.Y)) { hit[f.Handle] = f; one = f; }
        if (hit.Count < 2) return one;
        int n = 0; DashForm t;
        for (var h = Native.GetTopWindow(IntPtr.Zero); h != IntPtr.Zero && n < 4000; h = Native.GetWindow(h, 2), n++) if (hit.TryGetValue(h, out t)) return t;   // GW_HWNDNEXT: front to back
        return one;
    }
    // while it's dragged: which window, which side, and the mark that shows it
    void DropLook()
    {
        Native.POINT p; Native.GetCursorPos(out p);
        dropOn = JoinTarget(p);
        if (dropOn == null) { if (mark != null && mark.Visible) mark.Hide(); return; }
        Rectangle b = dropOn.Bounds, box = b; dropAt = null;
        int rim = Math.Min(18, Math.Min(b.Width, b.Height) / 8);               // the very edge of a combined window: beside all of it
        bool whole = p.X < b.Left + rim || p.X >= b.Right - rim || p.Y < b.Top + rim || p.Y >= b.Bottom - rim;
        if (IsGroupWin(dropOn.solo) && !whole)
            foreach (var c in dropOn.cells)
            {
                var q = new Rectangle(b.Left + (int)((double)c[1] * b.Width), b.Top + (int)((double)c[2] * b.Height), (int)((double)c[3] * b.Width), (int)((double)c[4] * b.Height));
                if (q.Contains(p.X, p.Y)) { box = q; dropAt = (string)c[0]; break; }
            }
        double fx = (p.X - box.Left) / (double)Math.Max(1, box.Width), fy = (p.Y - box.Top) / (double)Math.Max(1, box.Height);
        double m = Math.Min(Math.Min(fx, 1 - fx), Math.Min(fy, 1 - fy));
        dropSide = m == fx ? "l" : m == 1 - fx ? "r" : m == fy ? "t" : "b";
        int zw = Math.Max(12, (int)(box.Width * 0.36)), zh = Math.Max(10, (int)(box.Height * 0.36));
        if (mark == null || mark.IsDisposed) mark = new DropMark();
        mark.Mark(dropSide == "l" ? new Rectangle(box.Left, box.Top, zw, box.Height) : dropSide == "r" ? new Rectangle(box.Right - zw, box.Top, zw, box.Height)
            : dropSide == "t" ? new Rectangle(box.Left, box.Top, box.Width, zh) : new Rectangle(box.Left, box.Bottom - zh, box.Width, zh));
    }
    // let go: true if it's joining another
    bool DropDone()
    {
        var t = dropOn; dropOn = null;
        if (mark != null) { mark.Close(); mark.Dispose(); mark = null; }
        if (t == null || t.IsDisposed || Bounds == moveFrom) return false;      // Escape puts it back where it was: not a drop
        string side = dropSide, at = dropAt;
        owner.BeginInvoke((Action)delegate { try { owner.Combine(t, this, side, at); } catch (Exception ex) { owner.Log("combining pop-outs: " + ex.Message); } });
        return true;
    }

    // the main window: s goes to that side of t ("l", "r", "t", "b"), beside the panel "at" if t is a combined window
    void Combine(DashForm t, DashForm s, string side, string at)
    {
        if (t == null || s == null || t == s || t.IsDisposed || s.IsDisposed) return;
        var part = s.AsPart(); if (part == null) return;
        if (IsGroupWin(t.solo))
        {
            if (t.core == null) return;
            t.joining = s;
            t.core.PostWebMessageAsString(new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "type", "group-add" }, { "tree", part }, { "w", s.Width }, { "h", s.Height }, { "side", side }, { "at", at } }));
            return;
        }
        bool row = side == "l" || side == "r", first = side == "l" || side == "t";
        double tw = t.Width, th = t.Height, add = row ? Math.Min(s.Width * th / s.Height, s.Width * JOIN_GROW) : Math.Min(s.Height * tw / s.Width, s.Height * JOIN_GROW);
        double w = row ? tw + add : tw, h = row ? th : th + add;
        Rectangle wa = Screen.FromControl(t).WorkingArea;
        double k = Math.Min(1, Math.Min(wa.Width / w, wa.Height / h));
        double x = side == "l" ? t.Left - add : t.Left, y = side == "t" ? t.Top - add : t.Top;
        w *= k; h *= k;
        x = Math.Max(wa.Left, Math.Min(wa.Right - w, x)); y = Math.Max(wa.Top, Math.Min(wa.Bottom - h, y));
        object mine = t.AsPart(), its = part; double ms = row ? tw : th;
        var tree = new Dictionary<string, object> { { "d", row ? "r" : "c" }, { "c", first ? new[] { its, mine } : new[] { mine, its } }, { "s", first ? new[] { Math.Round(add), ms } : new[] { ms, Math.Round(add) } } };
        string id = "group:" + Convert.ToString((DateTime.UtcNow.Ticks / 100000) % 0xFFFFFFFFFFL, 16);
        var all = ReadPops(); var e = PopEntry(all, id);
        e["tree"] = tree; e["x"] = (int)x; e["y"] = (int)y; e["w"] = (int)w; e["h"] = (int)h;
        e["pinned"] = t.cfg.pinned; e["see"] = t.SeePct; e["hover"] = t.seeHover;
        WritePops(all);
        Log("pop-outs combined: " + t.solo + " + " + s.solo + " (" + side + ")");
        PopOut(id);                                                 // which closes the two
        if (!s.IsDisposed) s.CloseSolo();                           // (a combined window put into a panel's)
        if (IsGroupWin(s.solo)) ForgetGroup(s.solo);
        TellPopped();
    }

    void TellGroup()
    {
        if (core == null || !IsGroupWin(solo)) return;
        object o; if (!PopEntry(ReadPops(), solo).TryGetValue("tree", out o)) return;
        core.PostWebMessageAsString(new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "type", "group-tree" }, { "tree", o } }));
    }

    // the page's layout changed: { tree, cells, name, w, h (a new size, in screen pixels), out (a panel pulled out) }
    void GroupMsg(string msg)
    {
        if (!IsGroupWin(solo) || IsDisposed || owner == null || owner.IsDisposed) return;
        try
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(msg); object o, o2;
            object tree; if (!d.TryGetValue("tree", out tree)) return;
            var keys = KeysIn(tree, 0);
            if (keys.Count > 24) return;
            var was = GroupKeys(solo);
            if (keys.Count > 0) { var all = ReadPops(); PopEntry(all, solo)["tree"] = tree; WritePops(all); }
            cells.Clear();
            if (d.TryGetValue("cells", out o) && o is System.Collections.IEnumerable)
                foreach (var c in (System.Collections.IEnumerable)o)
                {
                    var q = c as Dictionary<string, object>; if (q == null) continue;
                    cells.Add(new object[] { q["k"].ToString(), Convert.ToDouble(q["x"]), Convert.ToDouble(q["y"]), Convert.ToDouble(q["w"]), Convert.ToDouble(q["h"]) });
                }
            if (d.TryGetValue("name", out o) && o != null && o.ToString().Length > 0)
            {
                string n = o.ToString(); if (n.Length > 60) n = n.Substring(0, 57) + "...";
                Text = cfg.name + " - " + System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(n.ToLowerInvariant());
            }
            if (d.TryGetValue("w", out o) && o != null && d.TryGetValue("h", out o2) && o2 != null)
            {
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                double w = Math.Max(120, Convert.ToDouble(o)), h = Math.Max(50, Convert.ToDouble(o2)), k = Math.Min(1, Math.Min(wa.Width / w, wa.Height / h));
                int iw = (int)Math.Round(w * k), ih = (int)Math.Round(h * k);
                Bounds = new Rectangle(Math.Max(wa.Left, Math.Min(wa.Right - iw, Left)), Math.Max(wa.Top, Math.Min(wa.Bottom - ih, Top)), iw, ih);
                Remember();
            }
            var j = joining;
            if (j != null) { joining = null; if (!j.IsDisposed && keys.Contains(IsGroupWin(j.solo) ? GroupKeysFirst(j.solo) : j.solo)) { string js = j.solo; j.CloseSolo(); if (IsGroupWin(js)) owner.ForgetGroup(js); } }
            if (keys.Count != was.Count) Log("combined pop-out " + solo + ": " + string.Join(", ", keys.ToArray()));
            string pulled = d.TryGetValue("out", out o) && o != null && IsPanelWin(o.ToString()) ? o.ToString() : null;
            if (keys.Count < 2) { string last = keys.Count == 1 ? keys[0] : null; var g = this; owner.BeginInvoke((Action)delegate { owner.Dissolve(g, last, pulled); }); return; }
            if (pulled != null) { var at = Bounds; owner.BeginInvoke((Action)delegate { owner.PopBeside(pulled, at, true); }); }
            owner.TellPopped();
        }
        catch (Exception ex) { Log("combined pop-out: " + ex.Message); }
    }
    string GroupKeysFirst(string g) { var l = GroupKeys(g); return l.Count > 0 ? l[0] : ""; }

    // one panel left: an ordinary pop-out again, where the combined window was
    void Dissolve(DashForm g, string last, string pulled)
    {
        var at = g.Bounds; string id = g.solo;
        if (!g.IsDisposed) g.CloseSolo();
        ForgetGroup(id);
        if (last != null) PopBeside(last, at, false);
        if (pulled != null) PopBeside(pulled, at, true);
        TellPopped();
    }
    // a panel out of a combined window: at its own last size, beside that window (or in its place)
    void PopBeside(string key, Rectangle g, bool beside)
    {
        var all = ReadPops(); var e = PopEntry(all, key); object o;
        int w = e.TryGetValue("w", out o) && o is int ? (int)o : 0, h = e.TryGetValue("h", out o) && o is int ? (int)o : 0;
        if (w > 0 && h > 0)
        {
            Rectangle wa = Screen.FromRectangle(g).WorkingArea; int x = g.Left, y = g.Top;
            if (beside) { x = g.Right + 12; if (x + w > wa.Right) x = g.Left - w - 12; if (x < wa.Left) { x = g.Left + 40; y = g.Top + 40; } }
            e["x"] = Math.Max(wa.Left, Math.Min(wa.Right - w, x)); e["y"] = Math.Max(wa.Top, Math.Min(wa.Bottom - h, y));
            WritePops(all);
        }
        PopOut(key);
    }
    void ForgetGroup(string id) { var all = ReadPops(); if (all.Remove(id)) WritePops(all); }
    // a combined window closed: its layout is kept so it can be opened again - the last six, one for each set of panels
    void KeepClosed(string id)
    {
        var all = ReadPops(); object o;
        PopEntry(all, id)["closed"] = (int)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
        var mine = new HashSet<string>(KeysOf(all, id)); var shut = new List<KeyValuePair<int, string>>();
        foreach (var k in new List<string>(all.Keys))
        {
            if (!IsGroupWin(k) || pops.ContainsKey(k)) continue;
            if (k != id && mine.SetEquals(KeysOf(all, k))) { all.Remove(k); continue; }
            shut.Add(new KeyValuePair<int, string>(PopEntry(all, k).TryGetValue("closed", out o) && o is int ? (int)o : 0, k));
        }
        shut.Sort(delegate (KeyValuePair<int, string> a, KeyValuePair<int, string> b) { return b.Key.CompareTo(a.Key); });
        for (int i = 6; i < shut.Count; i++) all.Remove(shut[i].Value);
        WritePops(all);
    }

    string PopsPath { get { return Path.Combine(data, "popouts.json"); } }
    Dictionary<string, object> ReadPops()
    {
        try { if (File.Exists(PopsPath)) return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(PopsPath)) ?? new Dictionary<string, object>(); }
        catch { }
        return new Dictionary<string, object>();
    }
    Dictionary<string, object> PopEntry(Dictionary<string, object> all, string tab)
    {
        object o; var e = all.TryGetValue(tab, out o) ? o as Dictionary<string, object> : null;
        if (e == null) { e = new Dictionary<string, object>(); e["pinned"] = true; all[tab] = e; }
        return e;
    }
    void WritePops(Dictionary<string, object> all) { try { File.WriteAllText(PopsPath, new JavaScriptSerializer().Serialize(all)); } catch { } }
    List<string> OpenPops()
    {
        var list = new List<string>();
        foreach (var kv in ReadPops())
        {
            var e = kv.Value as Dictionary<string, object>; object o;
            if (e != null && e.TryGetValue("open", out o) && o is bool && (bool)o && (Array.IndexOf(TABS, kv.Key) >= 0 || IsPanelWin(kv.Key) || IsGroupWin(kv.Key))) list.Add(kv.Key);
        }
        return list;
    }
    void SetPopOpen(string tab, bool open) { var all = ReadPops(); PopEntry(all, tab)["open"] = open; WritePops(all); }
    void LoadPop()
    {
        var e = PopEntry(ReadPops(), solo); object o;
        cfg.winX = e.TryGetValue("x", out o) && o is int ? (int)o : 0; cfg.winY = e.TryGetValue("y", out o) && o is int ? (int)o : 0;
        cfg.winW = e.TryGetValue("w", out o) && o is int ? (int)o : 0; cfg.winH = e.TryGetValue("h", out o) && o is int ? (int)o : 0;
        cfg.pinned = !(e.TryGetValue("pinned", out o) && o is bool) || (bool)o;           // kept on top unless unpinned
        if (e.TryGetValue("see", out o) && o is int) alpha = Math.Max(20, Math.Min(100, (int)o)) * 255 / 100;
        if (e.TryGetValue("hover", out o) && o is bool) seeHover = (bool)o;
        if (e.TryGetValue("ghost", out o) && o is bool) ghost = (bool)o;
        object o2;
        if (IsPanelWin(solo) && e.TryGetValue("nw", out o) && o is int && e.TryGetValue("nh", out o2) && o2 is int) { natW = (int)o; natH = (int)o2; }
    }
    void SavePop()
    {
        var all = ReadPops(); var e = PopEntry(all, solo);
        e["x"] = cfg.winX; e["y"] = cfg.winY; e["w"] = cfg.winW; e["h"] = cfg.winH; e["pinned"] = cfg.pinned;
        e["see"] = SeePct; e["hover"] = seeHover; e["ghost"] = ghost;
        if (IsPanelWin(solo) && natW > 0) { e["nw"] = (int)Math.Round(natW); e["nh"] = (int)Math.Round(natH); }
        WritePops(all);
    }

    System.Windows.Forms.Timer retry;          // trying a failed page load again
    ulong lastNav;                             // the newest page load started: an older one cut short by it isn't a failure
    readonly HashSet<ulong> waitNavs = new HashSet<ulong>();   // the app's own waiting screens (NavigateToString)
    void StopRetry() { if (retry != null) { retry.Stop(); retry.Dispose(); retry = null; } }
    protected override void OnFormClosed(FormClosedEventArgs e) { StopRetry(); base.OnFormClosed(e); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        Unpin();                                                // never leave the game's pointer held
        if (Solo)
        {
            // the person closed it: back on the main bar. The app quitting: it opens again next time.
            if (closingSolo || e.CloseReason == CloseReason.UserClosing) { if (owner != null && !owner.IsDisposed) owner.PopClosed(solo); }
            base.OnFormClosing(e);
            return;
        }
        // On the Edge only Quit (tray) closes it. A floating window closes like any
        // app: the taskbar's Close window, or Alt+F4 - a proper Quit, service and all.
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; if (Windowed) BeginInvoke((Action)Quit); return; }
        base.OnFormClosing(e);
    }

    // ------------------------------------------------------------ settings and log
    void LoadSettings()
    {
        try
        {
            if (File.Exists(settingsPath))
            {
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(settingsPath));
                object v;
                if (d.TryGetValue("monitor", out v) && v != null) cfg.monitor = v.ToString();
                if (d.TryGetValue("hideFromCapture", out v) && v is bool) cfg.hideFromCapture = (bool)v;
                if (d.TryGetValue("python", out v) && v != null) cfg.python = v.ToString();
                if (d.TryGetValue("devTools", out v) && v is bool) cfg.devTools = (bool)v;
                if (d.TryGetValue("port", out v) && v is int) cfg.port = (int)v;
                if (d.TryGetValue("name", out v) && v != null) cfg.name = v.ToString();
                if (d.TryGetValue("mode", out v) && v != null) cfg.mode = v.ToString();
                if (d.TryGetValue("winX", out v) && v is int) cfg.winX = (int)v;
                if (d.TryGetValue("winY", out v) && v is int) cfg.winY = (int)v;
                if (d.TryGetValue("winW", out v) && v is int) cfg.winW = (int)v;
                if (d.TryGetValue("winH", out v) && v is int) cfg.winH = (int)v;
                if (d.TryGetValue("pinned", out v) && v is bool) cfg.pinned = (bool)v;
                if (d.TryGetValue("overlay", out v) && v is bool) cfg.overlay = (bool)v;
                if (d.TryGetValue("overlaySize", out v) && v != null && "sml".Contains(v.ToString()) && v.ToString().Length == 1) cfg.overlaySize = v.ToString();
                if (d.TryGetValue("scan", out v) && v is bool) cfg.scan = (bool)v;
                if (d.TryGetValue("bind", out v) && v != null) cfg.bind = v.ToString();
                if (d.TryGetValue("wide", out v) && v != null) cfg.wide = v.ToString();
                if (d.TryGetValue("tall", out v) && v != null) cfg.tall = v.ToString();
            }
        }
        catch (Exception e) { Log("window.json unreadable, using defaults: " + e.Message); }
        if (!Solo) SaveSettings();          // a solo window keeps its own place (popouts.json)
    }

    void SaveSettings()
    {
        if (Solo) { SavePop(); return; }
        try
        {
            var d = new Dictionary<string, object>();
            d["monitor"] = cfg.monitor; d["hideFromCapture"] = cfg.hideFromCapture; d["python"] = cfg.python; d["devTools"] = cfg.devTools;
            d["port"] = cfg.port; d["name"] = cfg.name; d["mode"] = cfg.mode;
            d["winX"] = cfg.winX; d["winY"] = cfg.winY; d["winW"] = cfg.winW; d["winH"] = cfg.winH; d["pinned"] = cfg.pinned; d["bind"] = cfg.bind; d["overlay"] = cfg.overlay; d["overlaySize"] = cfg.overlaySize; d["scan"] = cfg.scan; d["wide"] = cfg.wide; d["tall"] = cfg.tall;
            File.WriteAllText(settingsPath, new JavaScriptSerializer().Serialize(d));
        }
        catch { }
    }

    void Log(string s)
    {
        try { File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss  ") + s + "\r\n"); } catch { }
    }
}
