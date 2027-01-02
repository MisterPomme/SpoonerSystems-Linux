// Spooner Systems: the Windows app. This is the source bin\SpoonerSystems.exe is built from.
//
// Build it yourself (the C# compiler that comes with Windows, C# 5), from the app folder:
//   %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /platform:x64 /optimize+
//     /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll /reference:bin\Microsoft.Web.WebView2.Core.dll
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
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint how);
    [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize, dwTime; }
    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
    public static bool RealTap()
    {
        try
        {
            var li = new LASTINPUTINFO(); li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref li) || unchecked((uint)Environment.TickCount - li.dwTime) > 4000) return false;
            uint me = (uint)Process.GetCurrentProcess().Id, pid;
            POINT c; if (GetCursorPos(out c)) { IntPtr top = GetAncestor(WindowFromPoint(c), 2); if (top != IntPtr.Zero) { GetWindowThreadProcessId(top, out pid); if (pid == me) return true; } }
            IntPtr fg = GetForegroundWindow(); if (fg != IntPtr.Zero) { GetWindowThreadProcessId(fg, out pid); if (pid == me) return true; }
        }
        catch { return true; }
        return false;
    }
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
    public static readonly HashSet<string> Allowed = new HashSet<string> {
        "v_power_toggle", "v_power_toggle_thrusters", "v_power_toggle_shields", "v_power_toggle_weapons",
        "v_engineering_assignment_weapons_increase", "v_engineering_assignment_weapons_decrease",
        "v_engineering_assignment_engine_increase", "v_engineering_assignment_engine_decrease",
        "v_engineering_assignment_shields_increase", "v_engineering_assignment_shields_decrease",
        "v_engineering_assignment_reset",
        "v_toggle_landing_system", "v_vtol_toggle", "v_ifcs_vector_decoupling_toggle", "v_lights", "v_flightready",
        "v_weapon_countermeasure_decoy_launch", "v_weapon_countermeasure_noise_launch" };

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
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static long lastPress = -10000;
    public const int PRESSED = 0, TOO_QUICK = 1, BLOCKED = 2;
    public static int lastError;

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

    public static string whyNot = "";
    public static bool guessed;
    public static IntPtr lastGame = IntPtr.Zero;
    public static Action<string> Say;
    static string lastBuild;
    static bool saidGuess;
    public static string GameInFront()
    {
        IntPtr h = Native.GetForegroundWindow();
        guessed = false;
        if (h == IntPtr.Zero) { whyNot = "no window is in front"; return null; }
        uint pid;
        Native.GetWindowThreadProcessId(h, out pid);
        IntPtr ph = Native.OpenProcess(0x1000, false, pid);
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
                    string bin = Path.GetDirectoryName(path);
                    lastBuild = Path.GetFileName(Path.GetDirectoryName(bin)).ToUpperInvariant();
                    lastGame = h;
                    return lastBuild;
                }
                err = Marshal.GetLastWin32Error();
            }
            finally { Native.CloseHandle(ph); }
        }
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
            for (int i = 0; i < down.Count; i++)
            {
                if (Native.SendInput(1, new[] { down[i] }, size) != 1)
                {
                    lastError = Marshal.GetLastWin32Error();
                    for (int j = i - 1; j >= 0; j--) Native.SendInput(1, new[] { Key(codes[j], true) }, size);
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

    static long lastLocate = -10000;
    static bool Tap(int sc)
    {
        int size = Marshal.SizeOf(typeof(Native.INPUT));
        if (Native.SendInput(1, new[] { Key(sc, false) }, size) != 1) { lastError = Marshal.GetLastWin32Error(); return false; }
        Thread.Sleep(35); Native.SendInput(1, new[] { Key(sc, true) }, size); Thread.Sleep(35);
        return true;
    }
    public static string Locate(bool keys, int wait)
    {
        long now = clock.ElapsedMilliseconds;
        if (now - lastLocate < 3000) return "too quick - once every 3 seconds";
        lastLocate = now;
        var enter = new List<int> { 0x1C };
        if (Press(enter, 60) != PRESSED) return "the first ENTER didn't go in (error " + lastError + ")";
        Thread.Sleep(wait);
        if (GameInFront() == null) return "stopped: " + whyNot;
        if (!keys) { if (Press(new List<int> { 0x1D, 0x2F }, 60) != PRESSED) return "CTRL+V didn't go in (error " + lastError + ")"; }
        else foreach (char ch in "/showlocation")
        {
            if (GameInFront() == null) return "stopped: " + whyNot;
            if (!Tap(ch == '/' ? 0x35 : Scan[ch.ToString()])) return "Windows blocked the typing (error " + lastError + ")";
        }
        Thread.Sleep(300);
        if (GameInFront() == null) return "stopped: " + whyNot;
        return Press(enter, 60) == PRESSED ? null : "the last ENTER didn't go in (error " + lastError + ")";
    }

    static Native.INPUT Key(int sc, bool release)
    {
        var inp = new Native.INPUT();
        inp.type = 1;
        inp.u.ki.wScan = (ushort)(sc & 0xFF);
        inp.u.ki.dwFlags = 0x0008 | (release ? 0x0002u : 0) | ((sc & 0x100) != 0 ? 0x0001u : 0);
        return inp;
    }
}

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
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; } }
}

sealed class GameOverlay : Form
{
    public static readonly bool AnyWindow = Environment.GetEnvironmentVariable("SPOONER_OVERLAY_TEST") == "1";
    public float BannerScale = 1f;
    bool testing;
    public void Test()
    {
        info = false; id = "test"; kind = "invite"; title = "PARTY INVITE"; name = "CitizenSpooner"; what = "invites you to their party"; place = "";
        start = DateTime.Now; until = start.AddSeconds(6); testing = true; Forget();
    }
    public void Rescale(float f) { BannerScale = f; Forget(); }
    public Rectangle BannerRect { get { return Visible && face != null && alpha > 0f ? new Rectangle(at, face.Size) : Rectangle.Empty; } }
    public bool On = true;
    string id = "", kind = "", title = "", name = "", what = "", place = "";
    bool info;
    DateTime start, until;
    float alpha, drawnAlpha = -1f;
    int drawnStep = -1, lastTop, gameSeen = int.MinValue;
    Rectangle drawnScreen = Rectangle.Empty;
    Bitmap face;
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
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80 | 0x8; return cp; }
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (Environment.GetEnvironmentVariable("SPOONER_OVERLAY_CAPTURE") != "1") Native.SetWindowDisplayAffinity(Handle, 0x11);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; }
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }
        base.WndProc(ref m);
    }

    public static string Field(string json, string key)
    {
        try { var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); object o; return d.TryGetValue(key, out o) && o != null ? o.ToString() : ""; }
        catch { return ""; }
    }
    public void ShowNote(string json)
    {
        int secs; int.TryParse(Field(json, "secs"), out secs);
        id = Field(json, "id"); kind = Field(json, "kind");
        title = Cut(Field(json, "title"), 40); info = kind == "refinery" || kind == "rrr"; name = Cut(Field(json, "name"), 32);
        what = Cut(Field(json, "what"), 80); place = Cut(Field(json, "place"), 90);
        if (name == "" && what == "") what = Cut(Field(json, "text"), 120);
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

    IntPtr Game()
    {
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == Handle) return IntPtr.Zero;
        if (!AnyWindow && !testing && Keys.GameInFront() == null) return IntPtr.Zero;
        int st;
        if (Native.SHQueryUserNotificationState(out st) == 0 && st == 3) { blocked(); return IntPtr.Zero; }
        return fg;
    }

    IntPtr lastGame = IntPtr.Zero;
    void Step()
    {
        DateTime now = DateTime.Now;
        if (AnyWindow && now > until.AddSeconds(4)) Sample();
        if (testing && now >= until) testing = false;
        bool live = On && id != "" && now < until;
        IntPtr game = live ? Game() : IntPtr.Zero;
        if (game != IntPtr.Zero) { gameSeen = Environment.TickCount; lastGame = game; }
        bool show = live && Environment.TickCount - gameSeen < 700;
        double secsLeft = (until - now).TotalSeconds;
        float target = show ? (float)Math.Min(1.0, Math.Max(0.0, secsLeft / 3.0)) : 0f;
        if (target > alpha) alpha = Math.Min(target, alpha + 0.15f);
        else if (show) alpha = target;
        else alpha = Math.Max(0f, alpha - 0.10f);
        alpha = (float)Math.Round(alpha * 64) / 64f;
        if (alpha <= 0f) { if (Visible) { Hide(); drawnAlpha = -1f; } return; }
        Rectangle scr = Screen.FromHandle(lastGame != IntPtr.Zero ? lastGame : Native.GetForegroundWindow()).Bounds;
        if (face == null || drawnStep != 0 || scr != drawnScreen) { Render(scr); drawnStep = 0; drawnScreen = scr; Push(true); }
        else if (Math.Abs(alpha - drawnAlpha) > 0.001f) Push(true);
        if (!Visible) { Native.ShowWindow(Handle, 4); lastTop = Environment.TickCount; Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }
        else if (Environment.TickCount - lastTop > 5000)
        {
            lastTop = Environment.TickCount;
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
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
                    GameOverlay.Ink(g, Spaced(title), fTitle, cTitle, new RectangleF(padX, yTitle, tw * 0.55f, 18 * s), one);
                using (var cHint = new SolidBrush(Color.FromArgb(143, 190, 205)))
                    GameOverlay.Ink(g, Spaced(info ? "SPOONER SYSTEMS" : "ANSWER IN SPOONER SYSTEMS"), fHint, cHint, new RectangleF(padX + tw * 0.45f, yTitle + 1 * s, tw * 0.55f, 18 * s), right);
                using (var cName = new SolidBrush(Color.FromArgb(246, 250, 252)))
                    GameOverlay.Ink(g, name != "" ? name : what, fName, cName, new RectangleF(padX, yName, tw, 34 * s), one);
                if (name != "" && what != "")
                    using (var cWhat = new SolidBrush(Color.FromArgb(205, 225, 233)))
                        GameOverlay.Ink(g, what, fWhat, cWhat, new RectangleF(padX, yWhat, tw, 24 * s), one);
                if (place != "")
                {
                    using (var cLabel = new SolidBrush(Color.FromArgb(143, 190, 205)))
                        GameOverlay.Ink(g, Spaced("LOCATION"), fLabel, cLabel, new RectangleF(padX, yPlace + 4 * s, labelW, 16 * s), one);
                    using (var cPlace = new SolidBrush(Color.FromArgb(246, 250, 252)))
                        GameOverlay.Ink(g, place, fPlace, cPlace, new RectangleF(padX + labelW, yPlace, tw - labelW, placeH + 2 * s), wrap);
                }
            }
        }
    }
    internal static void Ink(Graphics g, string t, Font f, Brush b, RectangleF r, StringFormat sf)
    {
        if (string.IsNullOrEmpty(t)) return;
        using (var path = new System.Drawing.Drawing2D.GraphicsPath(System.Drawing.Drawing2D.FillMode.Winding))
        {
            path.AddString(t, f.FontFamily, (int)f.Style, f.Size, r, sf);
            var was = g.SmoothingMode; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.FillPath(b, path); g.SmoothingMode = was;
        }
    }
    internal static void Ink(Graphics g, string t, Font f, Brush b, float x, float y, StringFormat sf)
    {
        if (string.IsNullOrEmpty(t)) return;
        using (var path = new System.Drawing.Drawing2D.GraphicsPath(System.Drawing.Drawing2D.FillMode.Winding))
        {
            path.AddString(t, f.FontFamily, (int)f.Style, f.Size, new PointF(x, y), sf);
            var was = g.SmoothingMode; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.FillPath(b, path); g.SmoothingMode = was;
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

static class PosReader
{
    public sealed class Zone { public string name; public double[] m; }
    public sealed class Spot { public double[] sys; public Zone local; }
    public static Rectangle Area(Rectangle scr) { int w = Math.Min(scr.Width * 2 / 5, scr.Height * 9 / 10); return new Rectangle(scr.Right - w, scr.Top, w, scr.Height * 9 / 100); }
    static readonly System.Text.RegularExpressions.Regex Line = new System.Text.RegularExpressions.Regex(@"(?i)z?one\s*[:;.]?\s*(\S+(?:\s\d{6,})?).{0,3}\s*Pos\s*[:;.]?\s*(.+)$");
    static readonly System.Text.RegularExpressions.Regex Num = new System.Text.RegularExpressions.Regex(@"([-\u2013\u2014~]?)\s?(\d+)\s?\.\s?(\d{2,4})\s?(k|m)");

    public static List<Zone> Zones(Windows.Media.Ocr.OcrResult res)
    {
        var words = new List<Windows.Media.Ocr.OcrWord>(); foreach (var l in res.Lines) words.AddRange(l.Words);
        words.Sort((a, b) => (a.BoundingRect.Y + a.BoundingRect.Height / 2).CompareTo(b.BoundingRect.Y + b.BoundingRect.Height / 2));
        var rows = new List<List<Windows.Media.Ocr.OcrWord>>(); double at = -1000;
        foreach (var w in words)
        {
            double y = w.BoundingRect.Y + w.BoundingRect.Height / 2;
            if (rows.Count == 0 || y - at > 12) { rows.Add(new List<Windows.Media.Ocr.OcrWord>()); at = y; }
            rows[rows.Count - 1].Add(w); at = at + (y - at) / rows[rows.Count - 1].Count;
        }
        var text = new List<string>();
        foreach (var r in rows) { r.Sort((a, b) => a.BoundingRect.X.CompareTo(b.BoundingRect.X)); var sb = new System.Text.StringBuilder(); foreach (var w in r) { if (sb.Length > 0) sb.Append(' '); sb.Append(w.Text); } text.Add(sb.ToString()); }
        return Parse(text);
    }
    public static List<Zone> Parse(IEnumerable<string> lines)
    {
        var got = new List<Zone>();
        foreach (var t in lines)
        {
            var m = Line.Match(t); if (!m.Success) continue;
            var v = new List<double>();
            foreach (System.Text.RegularExpressions.Match n in Num.Matches(m.Groups[2].Value))
            {
                string d = n.Groups[2].Value; bool bad = d.Length > 1 && d[0] == '0';
                double x = bad ? double.NaN : double.Parse(d + "." + n.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture) * (n.Groups[4].Value == "k" ? 1000 : 1);
                v.Add(n.Groups[1].Value != "" ? -x : x);
            }
            if (v.Count == 3) got.Add(new Zone { name = m.Groups[1].Value.Trim().Replace(' ', '_'), m = v.ToArray() });
        }
        return got;
    }
    static bool Is(string n, string what) { n = n.ToLowerInvariant(); return what == "sys" ? n.StartsWith("solarsy") || n.StartsWith("so1arsy") : n.StartsWith("root"); }
    static double Agree(List<double> l)
    {
        double best = double.NaN; int most = 1;
        foreach (var a in l)
        {
            if (double.IsNaN(a)) continue; int n = 0; bool neg = false;
            foreach (var b in l) if (!double.IsNaN(b) && Math.Abs(Math.Abs(a) - Math.Abs(b)) < 0.02) { n++; if (b < 0) neg = true; }
            if (n > most) { most = n; best = neg ? -Math.Abs(a) : Math.Abs(a); }
        }
        return best;
    }
    static double[] Agree3(List<Zone> l)
    {
        var r = new double[3];
        for (int i = 0; i < 3; i++) { var c = new List<double>(); foreach (var z in l) c.Add(z.m[i]); r[i] = Agree(c); if (double.IsNaN(r[i])) return null; }
        return r;
    }
    static readonly System.Text.RegularExpressions.Regex Body = new System.Text.RegularExpressions.Regex(@"(?i)^(?:[O0]{2}C_)?(stanton|pyro|nyx)_?(\d)([a-z]?)(?:_|$)");
    public static string BodyOf(string zone) { var m = Body.Match(zone); return m.Success ? m.Groups[1].Value.Substring(0, 1).ToUpperInvariant() + m.Groups[1].Value.Substring(1).ToLowerInvariant() + m.Groups[2].Value + m.Groups[3].Value.ToLowerInvariant() : null; }
    public static Spot Settle(List<List<Zone>> reads)
    {
        var sys = new List<Zone>(); var body = new List<Zone>(); string bn = null;
        foreach (var r in reads) foreach (var z in r)
        {
            if (Is(z.name, "sys") || Is(z.name, "root")) sys.Add(z);
            else { string b = BodyOf(z.name); if (b != null && (bn == null || bn == b)) { bn = b; body.Add(z); } }
        }
        var s = new Spot { sys = Agree3(sys) }; if (s.sys == null) return null;
        var lm = Agree3(body); if (lm != null) s.local = new Zone { name = bn, m = lm };
        return s;
    }
    public static byte[] Prepare(Bitmap bmp, float s, out int W, out int H)
    {
        int w = bmp.Width, h = bmp.Height; W = Math.Max(1, (int)(w * s)); H = Math.Max(1, (int)(h * s)); var o = new byte[W * H];
        using (var big = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(big)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; g.DrawImage(bmp, new Rectangle(0, 0, W, H), 0, 0, w, h, GraphicsUnit.Pixel); }
            var lk = big.LockBits(new Rectangle(0, 0, W, H), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var px = new byte[lk.Stride * H]; Marshal.Copy(lk.Scan0, px, 0, px.Length); int st = lk.Stride; big.UnlockBits(lk);
            for (int y = 0; y < H; y++) { int r = y * st, q = y * W; for (int x = 0; x < W; x++, r += 4) o[q + x] = (byte)(255 - Math.Min(px[r], Math.Min(px[r + 1], px[r + 2]))); }
        }
        return o;
    }
}

sealed class MiningScanner
{
    public volatile bool Enabled, Wanted;
    public Action<int, Rectangle> Found;
    public Action Lost;
    public Action<RockReader.Rock> RockFound; public Action RockLost, RockGone;
    bool rockHeld; void Gone(string why) { if (!rockHeld) return; rockHeld = false; log("mining scanner: the rock's details are gone (" + why + ")"); if (RockGone != null) RockGone(); }
    public int Rocks; RockReader rr; RockReader.Rock rock; Rectangle rockAt = Rectangle.Empty; int rockSame, rockMiss, rockTries, lastRock = Environment.TickCount - 100000;
    string rockWhy = ""; int rockWhyLines;
    public volatile bool RefWanted;
    public Action<RefineryReader.Look> RefFound;
    RefineryReader fr; bool refOpen; int lastRef = Environment.TickCount - 100000, refMiss, refLines;
    public Action<RockReader.Lists, int> ListsFound;
    readonly ListVotes lists = new ListVotes(); int lastList = Environment.TickCount - 100000, listLooks;
    readonly Dictionary<string, int> inst = new Dictionary<string, int>();
    public int Looks, Fulls, Mids; public long Ms;
    public volatile string Why = "starting";
    public volatile int PinHue = -1;
    public volatile string AskedWhy = "";
    string saidWhy = "";
    int spellAt, spellFulls, spellMids, spellLooks, spellReads, spellMs; bool spellSaid30;
    public volatile string Miss = "";
    string spellMiss = "";
    readonly Action<string> log;
    object eng;
    Thread th;
    Rectangle box = Rectangle.Empty;
    int misses, candidate, candCount, idle, lastFull = Environment.TickCount - 100000, lastMid = Environment.TickCount - 100000;
    uint gamePid; int gamePidAt;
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

    public sealed class Hit { public int value; public Rectangle box; public int pin; public bool loose; }

    volatile HashSet<int> known; string knownFrom = "";
    public int KnownCount { get { var k = known; return k == null ? 0 : k.Count; } }
    public void SetKnown(string t)
    {
        if (t == null || t == knownFrom || t.Length > 2000) return; knownFrom = t; var k = new HashSet<int>();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(t, @"(\d{3,5})x(\d{1,2})")) { int a = int.Parse(m.Groups[1].Value), n = int.Parse(m.Groups[2].Value); for (int i = 1; i <= n; i++) if (a * i >= 1000 && a * i < 1000000) k.Add(a * i); }
        known = k.Count > 20 ? k : null;
    }
    bool Listed(int v) { var k = known; return k == null || k.Contains(v); }
    static readonly System.Text.RegularExpressions.Regex Loose = new System.Text.RegularExpressions.Regex(@"(?<![\d.,])(\d{1,3})[., ]{0,2}(\d{3})(?!\d)");
    readonly List<int> heard = new List<int>();
    public bool Sure(Hit h, int running)
    {
        heard.Add(h.value); if (heard.Count > 7) heard.RemoveAt(0);
        if (known == null) return running >= 2;
        if (Listed(h.value)) { if (h.loose) return running >= 3; if (running >= 2) return true; int c = 0; for (int i = Math.Max(0, heard.Count - 4); i < heard.Count; i++) if (heard[i] == h.value) c++; return c >= 2 && heard.Exists(x => !Listed(x)); }
        int same = 0; foreach (int x in heard) { if (x == h.value) same++; else if (Listed(x) && heard.FindAll(y => y == x).Count >= 2) return false; }
        return same >= 5;
    }
    public void Forget() { heard.Clear(); }

    public MiningScanner(Action<string> log) { this.log = log; }

    public bool Ready()
    {
        if (eng != null) return true;
        try
        {
            eng = MakeEngine();
        }
        catch (Exception e) { log("mining scanner: Windows OCR isn't available (" + e.Message + ")"); }
        if (eng == null) log("mining scanner: Windows has no OCR language installed");
        return eng != null;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static object MakeEngine()
    {
        Windows.Media.Ocr.OcrEngine e = Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages();
        if (e == null)
            foreach (var l in Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages) { e = Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(l); if (e != null) break; }
        return e;
    }

    public void Start()
    {
        if (th != null) return;
        th = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "mining scanner" };
        th.Start();
    }

    public bool PosOnly; public Action<PosReader.Spot> PosFound; int posMiss, posLines;
    public PosReader.Spot ReadPos(Bitmap bmp, int screenH)
    {
        var reads = new List<List<PosReader.Zone>>(); float k = Math.Max(1.2f, Math.Min(3.4f, 3f * 1125 / screenH));
        for (int i = 0; i < 3; i++)
        {
            int W, H; var o = PosReader.Prepare(bmp, k * (i == 0 ? 1f : i == 1 ? 1.3f : .8f), out W, out H); reads.Add(PosReader.Zones(Ocr(o, W, H)));
            if (i == 0 && reads[0].Count == 0) return null;
            if (i == 1) { var two = PosReader.Settle(reads); if (two != null) return two; }
        }
        return PosReader.Settle(reads);
    }
    void PosStep()
    {
        Rectangle scr; if (!Enabled || !Wanted || !GameScreen(out scr)) { Thread.Sleep(500); return; }
        own = OwnAbove(gameWnd, scr); PosReader.Spot p;
        using (var bmp = Grab(PosReader.Area(scr))) p = bmp == null ? null : ReadPos(bmp, scr.Height);
        if (p != null) { if (posMiss >= 0 && posLines++ < 40) log("position reader: reading" + (p.local != null ? ", by " + p.local.name : "")); posMiss = -1; if (PosFound != null) PosFound(p); }
        else if (posMiss < 0) posMiss = 1; else if (++posMiss == 10 && posLines++ < 40) log("position reader: no position in the display info (r_DisplayInfo 1 or more shows it)");
        Thread.Sleep(posMiss > 5 ? 3000 : 1000);
    }

    void Run()
    {
        while (!Enabled) Thread.Sleep(500);
        if (!Ready()) { Why = "Windows OCR isn't available"; return; }
        while (true)
        {
            try { if (PosOnly) PosStep(); else Step(); }
            catch (Exception e) { log((PosOnly ? "position reader: " : "mining scanner: ") + e.Message); Thread.Sleep(2000); }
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
            if (!box.IsEmpty) { box = Rectangle.Empty; candCount = 0; heard.Clear(); if (Lost != null) Lost(); }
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
        if (!box.IsEmpty) { h = Look(Around(box, scr), candCount > 0 && !Listed(candidate) ? new[] { 3f, 2.4f, 3.6f, 2.7f }[candCount % 4] : 3f); Looks++; spellLooks++; }
        float sc = Math.Max(1f, Math.Min(2.5f, 2880f / scr.Height));
        if (h == null && Environment.TickCount - lastMid > (idle > 30 ? 900 : 600))
        {
            lastMid = Environment.TickCount; Mids++; spellMids++;
            ScreenTall = scr.Height; ScreenWide = scr.Width; Unread = null; h = Look(Middle(scr), sc); Wonder(h);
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
            readAt = Environment.TickCount;
            if (candCount >= 1 && h.value == candidate) spellReads++;
            box = h.box; misses = 0; idle = 0;
            if (h.value == candidate) candCount++; else { candidate = h.value; candCount = 1; }
            bool sure = Sure(h, candCount); if (sure && Found != null) Found(h.value, h.box);
            Thread.Sleep(sure ? 300 : 60);
        }
        else
        {
            if (!box.IsEmpty && ++misses >= 4) { box = Rectangle.Empty; candCount = 0; heard.Clear(); if (Lost != null) Lost(); }
            if (box.IsEmpty) idle++;
            Thread.Sleep(200);
        }
    }

    void RockStep(Rectangle scr)
    {
        int since = Environment.TickCount - lastRock;
        if (since < (rockAt.IsEmpty ? (idle > 30 ? 2500 : 1500) : 450)) return;
        lastRock = Environment.TickCount;
        if (rr == null) rr = new RockReader(Ocr);
        Rectangle a = !rockAt.IsEmpty ? Rectangle.Intersect(Rectangle.FromLTRB(rockAt.Left - rockAt.Width / 2, rockAt.Top - rockAt.Width / 2, rockAt.Right + rockAt.Width, rockAt.Top + rockAt.Width * 3 / 2), scr)
            : ++rockTries % 4 == 0 ? scr : new Rectangle(scr.Left + (int)(scr.Width * .45), scr.Top + (int)(scr.Height * .12), (int)(scr.Width * .55), (int)(scr.Height * .76));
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
            else if (!hold.IsEmpty && Environment.TickCount - lastList > 1400)
            {
                lastList = Environment.TickCount;
                var L = rr.ReadLists(bmp, hold, false, 0);
                if (L.used != "" && lists.Add(L, false) && ListsFound != null) ListsFound(lists.Best(false), 0);
            }
        }
    }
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
            return Wait(((Windows.Media.Ocr.OcrEngine)eng).RecognizeAsync(sb));
    }
    public RockReader.Rock ReadRock(Bitmap bmp, Point origin, int screenH) { if (rr == null) rr = new RockReader(Ocr); return rr.Read(bmp, origin, screenH); }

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

    public static byte[] Shot(out string what, out int w, out int h, out byte[] mid)
    {
        mid = null;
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
            if (scr.Width > 1920) try
            {
                int mw = Math.Min((int)(scr.Width * .34f), (int)(scr.Height * .8f)), mh = (int)(scr.Height * .42f);
                using (var part = bmp.Clone(new Rectangle((scr.Width - mw) / 2, (int)(scr.Height * .14f), mw, mh), bmp.PixelFormat))
                    foreach (long q in new[] { 90L, 80L, 68L, 50L })
                    {
                        System.Drawing.Imaging.ImageCodecInfo jp = null; foreach (var c in System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders()) if (c.MimeType == "image/jpeg") jp = c;
                        using (var ep = new System.Drawing.Imaging.EncoderParameters(1)) using (var ms = new MemoryStream()) { ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, q); part.Save(ms, jp, ep); if (ms.Length < 980000) { mid = ms.ToArray(); break; } }
                    }
            } catch { mid = null; }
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

    static Rectangle Middle(Rectangle scr)
    {
        return new Rectangle(scr.Left + (int)(scr.Width * 0.3), scr.Top + (int)(scr.Height * 0.15), (int)(scr.Width * 0.4), (int)(scr.Height * 0.6));
    }

    static Rectangle Around(Rectangle b, Rectangle scr)
    {
        int h = Math.Max(10, b.Height);
        var r = Rectangle.FromLTRB(b.Left - 8 * h, b.Top - 5 * h, b.Right + 8 * h, b.Bottom + 5 * h);
        return Rectangle.Intersect(r, scr);
    }

    Hit Look(Rectangle a, float s) { using (var bmp = Grab(a)) return bmp == null ? null : Read(bmp, a.Location, s); }
    public Func<Rectangle, Bitmap> Picture = null;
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
                foreach (var o in own)
                {
                    var c = Rectangle.Intersect(o, a);
                    if (c.Width > 0 && c.Height > 0) g.FillRectangle(Brushes.Black, c.Left - a.Left, c.Top - a.Top, c.Width, c.Height);
                }
            }
            return bmp;
        }
        catch { bmp.Dispose(); throw; }
    }

    public Hit Read(Bitmap bmp, Point origin, float s)
    {
        int w = bmp.Width, h = bmp.Height;
        var lk = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var px = new byte[lk.Stride * h];
        Marshal.Copy(lk.Scan0, px, 0, px.Length);
        int stride = lk.Stride;
        bmp.UnlockBits(lk);
        var lo = new byte[w * h];
        for (int y = 0; y < h; y++) { int r = y * stride, o = y * w; for (int x = 0; x < w; x++, r += 4) { byte b0 = px[r], g0 = px[r + 1], r0 = px[r + 2]; lo[o + x] = b0 < g0 ? (b0 < r0 ? b0 : r0) : (g0 < r0 ? g0 : r0); } }
        int ph = PinHue;
        if (Cool(ph))
            for (int y = 0; y < h; y++) { int r = y * stride, o = y * w; for (int x = 0; x < w; x++, r += 4) { int B = px[r], G = px[r + 1], R = px[r + 2], mx = Math.Max(R, Math.Max(G, B)), mn = Math.Min(R, Math.Min(G, B)); if (mx - mn < mx / 2 && Maker(R, G, B, ph)) lo[o + x] = (byte)(mn + (mx - mn) / 4); } }
        float fit = Windows.Media.Ocr.OcrEngine.MaxImageDimension / (Math.Max(w, h) * s); if (fit < 1) s *= fit;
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
        Hit best = null; byte[] upLo = null, up3 = null; List<int[]> pins = null; Action shapes = () => { if (pins == null) { up3 = Stands(px, stride, lo, w, h, s, out upLo); pins = Pins(up3, w, h, s, px, stride, lessons, TaughtTall(s)); } };
        string miss = "", digits = ""; int digitsScore = 0;
        foreach (var line in res.Lines)
        {
            var words = new List<Windows.Media.Ocr.OcrWord>(line.Words);
            var at = new List<int>(); var sbT = new System.Text.StringBuilder();
            foreach (var wd in words) { if (sbT.Length > 0) sbT.Append(' '); at.Add(sbT.Length); sbT.Append(wd.Text); }
            string text = sbT.ToString();
            foreach (var wd in words)
            {
                var d = new System.Text.StringBuilder(); int nd = 0;
                foreach (char ch in wd.Text) { if (ch >= '0' && ch <= '9') { d.Append(ch); nd++; } else if (ch == ',' || ch == '.') d.Append(ch); }
                int score = nd + (d.Length > nd ? 2 : 0);
                if (nd >= 3 && d.Length <= 12 && score > digitsScore) { digits = d.ToString(); digitsScore = score; }
            }
            var ms = new List<System.Text.RegularExpressions.Match>(); foreach (System.Text.RegularExpressions.Match m in Num.Matches(text)) ms.Add(m); int whole = ms.Count;
            if (known != null) foreach (System.Text.RegularExpressions.Match m in Loose.Matches(text)) { int v = int.Parse(m.Groups[1].Value + m.Groups[2].Value); if (v >= 1000 && Listed(v) && !ms.Exists(x => x.Index < m.Index + m.Length && m.Index < x.Index + x.Length)) ms.Add(m); }
            for (int mi = 0; mi < ms.Count; mi++)
            {
                var m = ms[mi];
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
                int pin = Pin(px, stride, w, h, local, PinHue);
                if (pin >= 6 && Before(lo, w, h, local)) { miss = m.Value + " with more just left of it"; continue; }
                if (pin < 6 && miss == "") miss = m.Value + " with no pin beside it (" + pin + " pin px; looking for orange" + (PinHue >= 0 ? " or hue " + PinHue : "") + "; most colourful there " + Orangest(px, stride, w, h, local) + ")";
                if (pin < 6 || (best != null && best.pin >= pin)) continue;
                if (mi >= whole) shapes();
                if (mi >= whole && !pins.Exists(p => p[2] < local.Left + local.Height / 3 && local.Left - p[2] < local.Height * 1.3f && p[1] < local.Bottom && p[1] + p[3] > local.Top && p[3] < local.Height * 2.6f)) continue;
                best = new Hit { value = v, pin = pin, loose = mi >= whole, box = new Rectangle(local.X + origin.X, local.Y + origin.Y, local.Width, local.Height) };
            }
        }
        { var p = ByPin(px, stride, w, h, origin, lo, s, best == null); if (best == null || (p != null && NarrowFit > .78f && Math.Abs(p.box.Y - best.box.Y) < 2 * p.box.Height)) best = p ?? best; }
        if (best == null) { shapes(); best = Beside(pins, upLo, up3, w, h, origin); if (best == null && (Unread = Boxed(px, stride, w, h)) != null) Keep(bmp, px, stride, origin); }
        Miss = best != null ? "" : miss != "" ? miss : digits != "" ? "digits " + digits + " (not a scan number)" : "";
        return best;
    }

    static byte[] Stands(byte[] px, int stride, byte[] lo, int w, int h, float s, out byte[] upLo)
    {
        int rad = Math.Max(5, (int)(24f / s)); var best = new byte[w * h]; upLo = new byte[w * h]; var col = new int[4][];
        for (int c = 0; c < 4; c++) col[c] = new int[w]; var run = new int[4];
        for (int y = -rad; y < h; y++)
        {
            int add = y + rad, sub = y - rad - 1;
            if (add < h) for (int x = 0, i = add * stride; x < w; x++, i += 4) { col[0][x] += px[i]; col[1][x] += px[i + 1]; col[2][x] += px[i + 2]; col[3][x] += lo[add * w + x]; }
            if (sub >= 0) for (int x = 0, i = sub * stride; x < w; x++, i += 4) { col[0][x] -= px[i]; col[1][x] -= px[i + 1]; col[2][x] -= px[i + 2]; col[3][x] -= lo[sub * w + x]; }
            if (y < 0) continue; int rows = Math.Min(h - 1, y + rad) - Math.Max(0, y - rad) + 1;
            for (int c = 0; c < 4; c++) { run[c] = 0; for (int x = 0; x < rad && x < w; x++) run[c] += col[c][x]; }
            for (int x = 0, i = y * stride, k = y * w; x < w; x++, i += 4, k++)
            {
                int a = x + rad, b = x - rad - 1; for (int c = 0; c < 4; c++) { if (a < w) run[c] += col[c][a]; if (b >= 0) run[c] -= col[c][b]; }
                int n = rows * (Math.Min(w - 1, a) - Math.Max(0, x - rad) + 1);
                int d = Math.Max(px[i] - run[0] / n, Math.Max(px[i + 1] - run[1] / n, px[i + 2] - run[2] / n)), e = lo[k] - run[3] / n;
                best[k] = (byte)(d < 0 ? 0 : d); upLo[k] = (byte)(e < 0 ? 0 : e);
            }
        }
        return best;
    }
    static List<int[]> Pins(byte[] up, int w, int h, float s, byte[] px, int stride, List<Lesson> taught, float tall)
    {
        var found = new List<int[]>(); float want = 37.4f / s; int most = (int)(want * 2.2f);
        var ways = new List<int> { 24, 48, 49, 72 }; for (int i = 0; i < taught.Count && ways.Count < 7; i++) if (!taught.Exists(q => taught.IndexOf(q) < i && q.Like(taught[i]))) ways.Add(-1 - i);
        foreach (int way in ways)
        {
            int cut = way & ~1, down = way == 49 ? 2 : 0;
            var on = new bool[up.Length]; for (int i = 0; i < up.Length; i++) on[i] = way < 0 ? taught[-1 - way].Colour(px, i / w * stride + i % w * 4) : up[i] > cut; var stack = new Stack<int>(); var part = new List<int>(); int near = s < 1.6f ? 2 : 1;
            for (int i0 = 0; i0 < on.Length; i0++)
            {
                if (!on[i0]) continue; int l = w, r = 0, t = h, b = 0; part.Clear(); stack.Push(i0); on[i0] = false;
                while (stack.Count > 0)
                {
                    int q = stack.Pop(), x = q % w, y = q / w; if (part.Count < 6000) part.Add(q); l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y);
                    for (int dy = -near - 1 - down; dy <= near + 1 + down; dy++) for (int dx = -near - down / 2; dx <= near + down / 2; dx++) { int xx = x + dx, yy = y + dy; if (xx >= 0 && xx < w && yy >= 0 && yy < h && on[yy * w + xx]) { on[yy * w + xx] = false; stack.Push(yy * w + xx); } }
                }
                int pw = r - l + 1, ph = b - t + 1, n = part.Count; if (ph < 9 || ph < want * .55f || ph > most || pw < ph * .55f || pw > ph * 1.3f || n < pw * ph * .2f || n > pw * ph * .85f) continue;
                var wide = new int[ph]; int left = 0; var lo1 = new int[ph]; var hi1 = new int[ph]; for (int k = 0; k < ph; k++) { lo1[k] = w; hi1[k] = -1; }
                foreach (int q in part) { int x = q % w, k = q / w - t; lo1[k] = Math.Min(lo1[k], x); hi1[k] = Math.Max(hi1[k], x); if (2 * x < l + r) left++; }
                for (int k = 0; k < ph; k++) wide[k] = hi1[k] < 0 ? 0 : hi1[k] - lo1[k] + 1;
                int foot = 0, head = 0, waist = w, wm = 0; for (int k = 0; k < ph; k++) { if (k >= ph * .7f) foot = Math.Max(foot, wide[k]); else if (k < ph * .5f) head = Math.Max(head, wide[k]); if (k >= ph * .5f && k < ph * .85f && wide[k] < waist) { waist = wide[k]; wm = hi1[k] < 0 ? l + r : lo1[k] + hi1[k]; } }
                if (foot < pw * .8f || head < pw * .4f || head > foot * 1.05f || waist > head * .75f || waist > pw * .5f || Math.Abs(wm - l - r) > pw * .4f || Math.Abs(left - n / 2) > n * .2f) continue;
                if (!found.Exists(p => Math.Abs(p[0] - l) < 4 && Math.Abs(p[1] - t) < 4)) found.Add(new[] { l, t, r, ph });
            }
        }
        if (tall > 0) want = tall;
        found.Sort((p, q) => Math.Abs(Math.Log(p[3] / want)).CompareTo(Math.Abs(Math.Log(q[3] / want)))); return found;
    }
    Hit Beside(List<int[]> pins, byte[] upLo, byte[] up3, int w, int h, Point origin)
    {
        int tried = 0, kind = -1; Unread = null; seen.Clear();
        foreach (var p in pins)
        {
            int l = p[0], t = p[1], r = p[2], ph = p[3], x0 = r + 2, x1 = Math.Min(w, r + (int)(ph * 4.6f)), y0 = Math.Max(0, t - ph / 10), y1 = Math.Min(h, t + ph + ph / 10), cw = x1 - x0, ch = y1 - y0; if (cw < ph || ch < 8) continue;
            kind = -1;
            foreach (var up in new[] { upLo, up3 })
            {
                kind++;
                int top = 0, ink = 0, edge = 0, il = w, ir = 0, it = h, ib = 0; for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) top = Math.Max(top, up[y * w + x]); if (top < 30) continue;
                for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) if (up[y * w + x] > top / 2) { ink++; il = Math.Min(il, x); ir = Math.Max(ir, x); it = Math.Min(it, y); ib = Math.Max(ib, y); if (y < t + ph * .1f || y >= y1 - ch * .06f) edge++; }
                if (ink < ph || ink > cw * ch * .5f || edge > ink * .12f || ir - il < ph * .9f || il - r > ph * 1.2f || ib - it < ph * .35f || ib - it > ph * .95f) continue;
                if (tried++ > 7) return null;
                int v = Taught(up, w, h, r, t, ph, top, kind); if (v == 0) v = Enlarged(up, w, x0, t, r, t + ph - 1, ph, top, true);
                if (v == 0 && ir - il > ph * 1.25f && ir - il < ph * 3.9f && il - r < ph * .9f && ib - it > ph * .4f && ib - it < ph * .85f) seen.Add(new Tag { l = l, t = t, r = r, ph = ph, kind = kind, top = top, up = up, w = w, h = h, X = ir });
                if (v > 0) return new Hit { value = v, pin = ph, loose = true, box = new Rectangle(x0 + origin.X, t + ph / 4 + origin.Y, (int)(ph * 1.6f), ph / 2) };
            }
        }
        return null;
    }

    public sealed class Tag { public int l, t, r, ph, kind, top, w, h, X, Y, R, G, B; public byte[] up; public byte[] Jpg; public int tall; public int Guess; }
    public sealed class Piece { public int d, wide; public float[] a; }
    public sealed class Lesson
    {
        public int value, kind, tall, ph, R, G, B; public float off, dig; public List<Piece> pieces = new List<Piece>();
        public bool Like(Lesson o) { return Math.Abs(R - o.R) < 24 && Math.Abs(G - o.G) < 24 && Math.Abs(B - o.B) < 24; }
        public bool Colour(byte[] px, int i) { return Math.Abs(px[i] - B) < 42 && Math.Abs(px[i + 1] - G) < 42 && Math.Abs(px[i + 2] - R) < 42; }
        public string Line()
        {
            var c = System.Globalization.CultureInfo.InvariantCulture; var sb = new System.Text.StringBuilder();
            sb.Append(string.Join("|", new[] { "1", value.ToString(c), kind.ToString(c), tall.ToString(c), ph.ToString(c), R.ToString(c), G.ToString(c), B.ToString(c), off.ToString("0.###", c), dig.ToString("0.###", c) }));
            foreach (var p in pieces) sb.Append("|" + p.d + ":" + p.wide + ":" + Convert.ToBase64String(Array.ConvertAll(p.a, v => (byte)Math.Max(0, Math.Min(255, v * 255))))); return sb.ToString();
        }
        public static Lesson From(string t)
        {
            try
            {
                var c = System.Globalization.CultureInfo.InvariantCulture; var q = t.Split('|'); if (q.Length < 15 || q[0] != "1") return null;
                var k = new Lesson { value = int.Parse(q[1], c), kind = int.Parse(q[2], c), tall = int.Parse(q[3], c), ph = int.Parse(q[4], c), R = int.Parse(q[5], c), G = int.Parse(q[6], c), B = int.Parse(q[7], c), off = float.Parse(q[8], c), dig = float.Parse(q[9], c) };
                for (int i = 10; i < q.Length; i++) { var e = q[i].Split(':'); var p = new Piece { d = int.Parse(e[0], c), wide = int.Parse(e[1], c), a = Array.ConvertAll(Convert.FromBase64String(e[2]), b => b / 255f) }; if (p.d < 0 || p.d > 10 || p.wide < 1 || p.wide > 60 || p.a.Length != p.wide * LH) return null; k.pieces.Add(p); }
                return k;
            }
            catch { return null; }
        }
    }
    const float GuessScale = 2.927476406097412f; const int GuessH = 48, GuessN = 12, GuessW = 12; public static float GuessClear = .1f; public float GuessBy;
    const string GuessModel = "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";
    static float[] gW1, gB1, gW2, gB2;
    static void GuessLoad()
    {
        var b = Convert.FromBase64String(GuessModel); int D = GuessW * LH, i = 0; Func<int, float[]> take = n => { var a = new float[n]; for (int k = 0; k < n; k++, i += 2) a[k] = (short)(b[i] | b[i + 1] << 8) * GuessScale / 32767f; return a; };
        var w1 = take(D * GuessH); var b1 = take(GuessH); var w2 = take(GuessH * GuessN); var b2 = take(GuessN); gB1 = b1; gW2 = w2; gB2 = b2; gW1 = w1;
    }
    public int Guess(Tag u)
    {
        GuessBy = 0; var kn = known; if (u == null || u.up == null || kn == null) return 0;
        try
        {
            if (gW1 == null) GuessLoad();
            float ph = u.ph; int w = u.w, h = u.h, x1 = Math.Min(w, u.r + (int)(ph * 4.6f)), y0 = Math.Max(0, u.t), y1 = Math.Min(h, u.t + u.ph + 1); var row = new int[h]; int most = 0;
            for (int y = y0; y < y1; y++) { for (int x = u.r + 2; x < x1; x++) if (u.up[y * w + x] > u.top * .45f) row[y]++; most = Math.Max(most, row[y]); }
            int dt = -1, db = -1; for (int y = y0; y < y1; y++) if (row[y] >= most * .3f) { if (dt < 0) dt = y; db = y; } if (dt < 0) return 0;
            float off = (dt - u.t) / ph, dig = (db - dt + 1) / ph; if (dig < .35f || dig > .85f) return 0;
            int W, L, R; var a = Strip(u.up, w, h, u.r, u.t, ph, off, dig, u.top, out W); if (a == null || !Inked(a, W, out L, out R)) return 0; int span = R - L + 1, D = GuessW * LH; if (span > 140) return 0;
            var lp = new float[span, 20][]; var f = new float[D]; var hid = new float[GuessH]; var z = new float[GuessN];
            for (int x = 0; x < span; x++) for (int ww = 2; ww <= 19 && x + ww <= span; ww++)
            {
                float sum = 0;
                for (int i = 0; i < GuessW; i++)
                {
                    float fx = (i + .5f) * ww / GuessW - .5f; int xa = Math.Max(0, Math.Min(ww - 1, (int)Math.Floor(fx))), xb = Math.Min(ww - 1, xa + 1); float t = Math.Max(0, Math.Min(1, fx - xa));
                    for (int y = 0; y < LH; y++) { float v = a[y * W + L + x + xa] * (1 - t) + a[y * W + L + x + xb] * t; f[y * GuessW + i] = v; sum += v; }
                }
                float mean = sum / D, nn = 0; for (int i = 0; i < D; i++) { f[i] -= mean; nn += f[i] * f[i]; } nn = (float)Math.Sqrt(nn); float k = nn > 1e-6f ? 8f / nn : 0;
                for (int j = 0; j < GuessH; j++) hid[j] = gB1[j];
                for (int i = 0; i < D; i++) { float v = f[i] * k; if (v == 0) continue; int o = i * GuessH; for (int j = 0; j < GuessH; j++) hid[j] += v * gW1[o + j]; }
                for (int c = 0; c < GuessN; c++) z[c] = gB2[c];
                for (int j = 0; j < GuessH; j++) { float v = hid[j]; if (v <= 0) continue; int o = j * GuessN; for (int c = 0; c < GuessN; c++) z[c] += v * gW2[o + c]; }
                float mx = z[0]; for (int c = 1; c < GuessN; c++) mx = Math.Max(mx, z[c]); double se = 0; for (int c = 0; c < GuessN; c++) se += Math.Exp(z[c] - mx); float ls = mx + (float)Math.Log(se);
                var p = new float[GuessN]; for (int c = 0; c < GuessN; c++) p[c] = z[c] - ls; lp[x, ww] = p;
            }
            float one = -1e9f, two = -1e9f; int pick = 0; var sc = new float[span + 1]; var s2 = new float[span + 1];
            foreach (int v in kn)
            {
                string txt = v.ToString(); if (txt.Length < 4 || txt.Length > 6) continue; int len = txt.Length + 1;
                for (int x = 0; x <= span; x++) sc[x] = -1e9f; sc[0] = 0;
                for (int i = 0, q = 0; i < len; i++)
                {
                    int d = i == len - 4 ? 10 : txt[q++] - '0', lo = d == 10 ? 2 : d == 1 ? 3 : 6, hi = d == 10 ? 8 : 19; for (int x = 0; x <= span; x++) s2[x] = -1e9f;
                    for (int x = 0; x < span; x++) { if (sc[x] < -1e8f) continue; for (int ww = lo; ww <= hi && x + ww <= span; ww++) { float s = sc[x] + lp[x, ww][d]; if (s > s2[x + ww]) s2[x + ww] = s; } }
                    var sw = sc; sc = s2; s2 = sw;
                }
                float per = sc[span] / len; if (per > one) { two = one; one = per; pick = v; } else if (per > two) two = per;
            }
            GuessBy = one - two; return pick > 0 && one > -1e8f && GuessBy >= GuessClear ? pick : 0;
        }
        catch { return 0; }
    }
    const int LH = 24, LD = 18;
    volatile List<Lesson> lessons = new List<Lesson>(); public string LessonFile = ""; public int ScreenTall, ScreenWide;
    public Tag Unread; public Action<Tag> Ask; public volatile bool Asks = true;
    public int LessonCount { get { return lessons.Count; } }
    public string DigitsKnown { get { string t = ""; var k = lessons; for (int d = 0; d < 10; d++) if (k.Exists(x => x.pieces.Exists(p => p.d == d))) t += d; return t; } }
    public void LoadLessons(string file)
    {
        LessonFile = file; var k = new List<Lesson>();
        try { if (System.IO.File.Exists(file)) foreach (var t in System.IO.File.ReadAllLines(file)) { if (t == "ask off") Asks = false; var q = Lesson.From(t); if (q != null && k.Count < 30) k.Add(q); } } catch (Exception e) { log("mining scanner: what it learned could not be read (" + e.Message + ")"); }
        lessons = k; if (k.Count > 0) log("mining scanner: learned from " + k.Count + " answers on this PC, digits " + DigitsKnown);
    }
    void SaveLessons()
    {
        if (LessonFile == "") return;
        try { var t = new List<string>(); if (!Asks) t.Add("ask off"); foreach (var k in lessons) t.Add(k.Line()); System.IO.File.WriteAllLines(LessonFile + ".new", t.ToArray()); if (System.IO.File.Exists(LessonFile)) System.IO.File.Delete(LessonFile); System.IO.File.Move(LessonFile + ".new", LessonFile); }
        catch (Exception e) { log("mining scanner: what it learned could not be saved (" + e.Message + ")"); }
    }
    public void SetAsks(bool on) { Asks = on; SaveLessons(); }
    public void ForgetLessons() { lessons = new List<Lesson>(); SaveLessons(); }
    float TaughtTall(float s) { var k = lessons; if (ScreenTall <= 0) return 0; float t = 0; int n = 0; foreach (var q in k) if (q.tall == ScreenTall) { t += q.ph; n++; } return n > 0 ? t / n : 0; }

    readonly List<Tag> seen = new List<Tag>();
    Tag Boxed(byte[] px, int stride, int w, int h)
    {
        foreach (var u in seen)
        {
            int ph = u.ph, a0 = u.t - (int)(ph * .8f), a1 = u.t - (int)(ph * .35f), b0 = u.t + (int)(ph * 1.35f), b1 = u.t + (int)(ph * 1.8f); if (a0 < 0 || b1 >= h) continue;
            var sum = new float[3, 3]; var n = new int[3]; var sq = new float[3];
            for (int y = a0; y <= b1; y++)
            {
                int z = y <= a1 ? 0 : y >= b0 ? 2 : y >= u.t + ph / 6 && y < u.t + ph - ph / 6 ? 1 : -1; if (z < 0) continue;
                for (int x = u.l; x <= u.X; x++) { if (u.up[y * w + x] > (z == 1 ? Math.Max(8, u.top / 5) : 60)) continue; int i = y * stride + x * 4; n[z]++; for (int c = 0; c < 3; c++) { sum[z, c] += px[i + c]; if (c == 1) sq[z] += px[i + 1] * px[i + 1]; } }
            }
            if (n[0] < ph || n[1] < ph || n[2] < ph) continue; bool box = false;
            for (int c = 0; c < 3 && !box; c++) { float d = sum[1, c] / n[1] - sum[0, c] / n[0], e = sum[1, c] / n[1] - sum[2, c] / n[2]; box = d * e > 0 && Math.Min(Math.Abs(d), Math.Abs(e)) > 6; }
            if (!box || !Pinny(px, stride, w, u)) continue;
            float g = sum[1, 1] / n[1]; if ( Math.Sqrt(Math.Max(0, sq[1] / n[1] - g * g)) < 22) return u;
        }
        return null;
    }
    static bool Pinny(byte[] px, int stride, int w, Tag u)
    {
        var sat = new float[2]; var n = new int[2]; int pt = 0;
        for (int y = u.t; y < u.t + u.ph; y++) for (int x = u.l; x <= u.r; x++) pt = Math.Max(pt, u.up[y * w + x]);
        for (int y = u.t; y < u.t + u.ph; y++) for (int x = u.l; x <= u.X; x++)
        {
            int z = x <= u.r ? 0 : 1; if (u.up[y * w + x] < (z == 0 ? pt : u.top) * .7f) continue; int i = y * stride + x * 4;
            sat[z] += Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2])); n[z]++;
        }
        if (n[0] < 6 || n[1] < 6) return false; if (sat[0] / n[0] - sat[1] / n[1] > 22) return true; if (u.ph < 13) return false;
        int cx = (u.l + u.r) / 2, cy = u.t + (int)(u.ph * .3f), half = (u.r - u.l + 1) / 2, a = 0, b = 0, c = u.up[cy * w + cx], f = 0;
        for (int d = 1; d <= half; d++) { a = Math.Max(a, u.up[cy * w + cx - d]); b = Math.Max(b, u.up[cy * w + Math.Min(w - 1, cx + d)]); }
        for (int y = u.t + (int)(u.ph * .78f); y < u.t + u.ph; y++) { int k = 0; for (int x = u.l; x <= u.r; x++) if (u.up[y * w + x] > pt * .5f) k++; f = Math.Max(f, k); }
        return Math.Min(a, b) > pt * .6f && c < Math.Min(a, b) * .55f && f >= (u.r - u.l + 1) * .85f;
    }
    void Keep(Bitmap bmp, byte[] px, int stride, Point origin)
    {
        var u = Unread; int rs = 0, gs = 0, bs = 0, n = 0, pt = 0;
        for (int y = u.t; y < u.t + u.ph; y++) for (int x = u.l; x <= u.r; x++) pt = Math.Max(pt, u.up[y * u.w + x]);
        for (int y = u.t; y < u.t + u.ph; y++) for (int x = u.l; x <= u.r; x++) if (u.up[y * u.w + x] > pt * .7f) { int i = y * stride + x * 4; bs += px[i]; gs += px[i + 1]; rs += px[i + 2]; n++; }
        if (n > 0) { u.R = rs / n; u.G = gs / n; u.B = bs / n; }
        int ph = u.ph, x0 = Math.Max(0, u.l - ph), x1 = Math.Min(u.w, u.r + ph * 5), y0 = Math.Max(0, u.t - ph), y1 = Math.Min(u.h, u.t + 2 * ph), cw = x1 - x0, ch = y1 - y0;
        using (var big = new Bitmap(560, Math.Max(40, 560 * ch / cw), System.Drawing.Imaging.PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(big)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; g.DrawImage(bmp, new Rectangle(0, 0, big.Width, big.Height), x0, y0, cw, ch, GraphicsUnit.Pixel); }
            using (var ms = new MemoryStream()) { big.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg); u.Jpg = ms.ToArray(); }
        }
        var up = new byte[cw * ch]; for (int y = 0; y < ch; y++) Array.Copy(u.up, (y0 + y) * u.w + x0, up, y * cw, cw);
        u.X = u.r + origin.X; u.Y = u.t + origin.Y; u.up = up; u.l -= x0; u.r -= x0; u.t -= y0; u.w = cw; u.h = ch; u.tall = ScreenTall;
    }
    int unread, unreadAt, quietTill = Environment.TickCount, readAt = Environment.TickCount - 60000; Point unreadWas; Tag asked; int askedAt;
    void Wonder(Hit h)
    {
        int now = Environment.TickCount; if (h != null) { readAt = now; unread = 0; return; }
        var u = Unread; if (!Asks || Ask == null || u == null || u.Jpg == null) { if (u == null && now - unreadAt > 6000) unread = 0; return; }
        if (unread == 0 || Math.Abs(u.X - unreadWas.X) + Math.Abs(u.Y - unreadWas.Y) > u.ph * 6 || now - unreadAt > 6000) unread = 0;
        unread++; unreadAt = now; unreadWas = new Point(u.X, u.Y);
        if (unread < 4 || now - quietTill < 0 || now - readAt < 5000 || (asked != null && now - askedAt < 90000)) return;
        asked = u; askedAt = now; unread = 0; log("mining scanner: a tag it can't read (pin " + u.ph + " px, " + u.R + "," + u.G + "," + u.B + "): asking what it says"); u.Guess = Guess(u); Ask(u);
    }
    public void Skip() { asked = null; quietTill = Environment.TickCount + 600000; }
    public bool Teach(int value, bool sure = false)
    {
        var u = asked; asked = null; quietTill = Environment.TickCount + 4000; if (u == null || (!sure && (known == null || !Listed(value)))) return false;
        var k = Learn(u, value); if (k == null) return false;
        if (!Agrees(k, lessons))
        {
            var keep = lessons.FindAll(q => Agrees(k, new List<Lesson> { q })); if (keep.Count < lessons.Count) { log("mining scanner: " + (lessons.Count - keep.Count) + " earlier answers don't fit this one, dropped"); lessons = keep; SaveLessons(); } return false;
        }
        var was = lessons; var all = new List<Lesson>(was); all.Add(k); if (all.Count > 30) all.RemoveAt(0); lessons = all;
        Taught(u.up, u.w, u.h, u.r, u.t, u.ph, u.top, u.kind); if (!TaughtSaid.StartsWith(value + " fit ")) {
            lessons = was; return false; }
        SaveLessons(); return true;
    }
    static float[] Strip(byte[] up, int w, int h, int r, int t, float ph, float off, float dig, int top, out int W)
    {
        float k = dig * ph / LD; int x0 = r + 1; W = (int)(Math.Min(w - 2 - x0, ph * 4.5f) / k); if (W < 20) { W = 0; return null; } var a = new float[W * LH];
        for (int y = 0; y < LH; y++) for (int x = 0; x < W; x++)
        {
            float fx = Math.Max(0, Math.Min(w - 1.001f, x0 + (x + .5f) * k - .5f)), fy = Math.Max(0, Math.Min(h - 1.001f, t + off * ph + (y - 3 + .5f) * k - .5f)); int xa = (int)fx, ya = (int)fy; float wx = fx - xa, wy = fy - ya; int i = ya * w + xa, xn = xa + 1 < w ? 1 : 0, yn = ya + 1 < h ? w : 0;
            a[y * W + x] = Math.Min(1f, ((up[i] * (1 - wx) + up[i + xn] * wx) * (1 - wy) + (up[i + yn] * (1 - wx) + up[i + yn + xn] * wx) * wy) / top);
        }
        return a;
    }
    static bool Inked(float[] a, int W, out int L, out int R)
    {
        L = -1; R = -1; for (int x = 0; x < W; x++) { int n = 0; for (int y = 3; y < 3 + LD; y++) if (a[y * W + x] > .4f) n++; if (n >= 3) { if (L < 0) L = x; else if (x - R > LD * 1.6f) break; R = x; } }
        return L >= 0 && R - L > LD;
    }
    public static Lesson Learn(Tag u, int value)
    {
        string txt = value.ToString(); if (txt.Length < 4 || txt.Length > 6) return null; float ph = u.ph; int w = u.w, h = u.h, x1 = Math.Min(w, u.r + (int)(ph * 4.6f));
        int y0 = Math.Max(0, u.t), y1 = Math.Min(h, u.t + u.ph + 1); var row = new int[h]; int most = 0;
        for (int y = y0; y < y1; y++) { for (int x = u.r + 2; x < x1; x++) if (u.up[y * w + x] > u.top * .45f) row[y]++; most = Math.Max(most, row[y]); }
        int dt = -1, db = -1; for (int y = y0; y < y1; y++) if (row[y] >= most * .3f) { if (dt < 0) dt = y; db = y; } if (dt < 0) return null;
        var k = new Lesson { value = value, kind = u.kind, tall = u.tall, ph = u.ph, R = u.R, G = u.G, B = u.B, off = (dt - u.t) / ph, dig = (db - dt + 1) / ph }; if (k.dig < .35f || k.dig > .85f) return null;
        int W, L, R; var a = Strip(u.up, w, h, u.r, u.t, ph, k.off, k.dig, u.top, out W); if (a == null || !Inked(a, W, out L, out R)) return null;
        var ds = new List<int>(); for (int i = 0; i < txt.Length; i++) { if (i == txt.Length - 3) ds.Add(10); ds.Add(txt[i] - '0'); } int n = ds.Count, span = R - L + 1;
        var col = new float[W]; for (int x = 0; x < W; x++) for (int y = 3; y < 3 + LD; y++) col[x] += a[y * W + x] / LD;
        int[] cuts = null; float uni = 0, cheap = float.MaxValue;
        foreach (float one in new[] { .55f, .8f, 1f }) foreach (float com in new[] { .3f, .5f })
        {
            float sum = 0; foreach (int d in ds) sum += d == 10 ? com : d == 1 ? one : 1; float unit = span / sum; if (unit < 8.2f || unit > 19) continue;
            var cost = new float[n + 1, span + 1]; var from = new int[n + 1, span + 1]; for (int i = 0; i <= n; i++) for (int x = 0; x <= span; x++) cost[i, x] = 1e9f; cost[0, 0] = 0;
            for (int i = 1; i <= n; i++) { float want = unit * (ds[i - 1] == 10 ? com : ds[i - 1] == 1 ? one : 1); for (int x = 1; x <= span; x++) { float c = i == n ? 0 : col[Math.Min(W - 1, L + x)] * 1.6f; for (int b = Math.Max(0, x - (int)(want * 1.6f) - 1); b < x; b++) { float q = (x - b - want) / unit, v = cost[i - 1, b] + c + q * q * 2.5f; if (v < cost[i, x]) { cost[i, x] = v; from[i, x] = b; } } } }
            if (cost[n, span] >= cheap) continue; cheap = cost[n, span]; uni = unit; cuts = new int[n + 1]; cuts[n] = span; for (int i = n; i > 0; i--) cuts[i - 1] = from[i, cuts[i]];
        }
        if (cuts == null) return null;
        for (int i = 0; i < n; i++)
        {
            int wide = cuts[i + 1] - cuts[i]; if (wide < 1 || (ds[i] == 10 ? wide > uni * .95f : wide > uni * (ds[i] == 1 ? 1.02f : 1.25f) || wide < uni * (ds[i] == 1 ? .3f : .68f))) return null;
            var p = new Piece { d = ds[i], wide = wide, a = new float[wide * LH] };
            for (int y = 0; y < LH; y++) for (int x = 0; x < wide; x++) p.a[y * wide + x] = a[y * W + L + cuts[i] + x]; k.pieces.Add(p);
            if (p.d == 10) { float up = 0; for (int y = 3; y < 3 + LD / 2; y++) for (int x = 0; x < wide; x++) up += p.a[y * wide + x]; if (up / (LD / 2 * wide) > .5f) return null; }
        }
        for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) if (ds[i] == ds[j] && Alike(k.pieces[i], k.pieces[j]) < .55f) return null;
        return k;
    }
    static float Alike(Piece p, Piece q)
    {
        float best = -1; for (int o = -2; o <= 2; o++) { float sa = 0, sb = 0, aa = 0, bb = 0, ab = 0; int n = 0; for (int x = 0; x < 12; x++) for (int y = 0; y < LH; y++) { int xa = p.wide / 2 - 6 + x, xb = q.wide / 2 - 6 + x + o; float a = xa < 0 || xa >= p.wide ? 0 : p.a[y * p.wide + xa], b = xb < 0 || xb >= q.wide ? 0 : q.a[y * q.wide + xb]; sa += a; sb += b; aa += a * a; bb += b * b; ab += a * b; n++; } float va = aa - sa * sa / n, vb = bb - sb * sb / n; if (va > 0 && vb > 0) best = Math.Max(best, (ab - sa * sb / n) / (float)Math.Sqrt(va * vb)); }
        return best;
    }
    static bool Agrees(Lesson k, List<Lesson> was)
    {
        foreach (var p in k.pieces)
        {
            if (p.d == 10) continue; float own = -1, other = -1; foreach (var q in was) if (q.kind == k.kind) foreach (var e in q.pieces) { if (e.d == 10) continue; float a = Alike(p, e); if (e.d == p.d) own = Math.Max(own, a); else other = Math.Max(other, a); }
            if (own > -1 && other > .93f && other - own > .15f) return false;
        }
        return true;
    }
    public string TaughtSaid = "";
    int Taught(byte[] up, int w, int h, int r, int t, int ph, int top, int kind)
    {
        var all = lessons; TaughtSaid = ""; if (all.Count == 0) return 0; float bestAll = 0; int won = 0, bL = 0, bR = 0, bW = 0; float[][] bT = null;
        var use = new List<Lesson>(); for (int i = all.Count - 1; i >= 0 && use.Count < 4; i--) if (all[i].kind == kind && !use.Exists(q => Math.Abs(q.off - all[i].off) < .04f && Math.Abs(q.dig - all[i].dig) < .04f)) use.Add(all[i]); if (use.Count == 0) return 0;
        var T = new List<Piece>(); foreach (var k in all) if (k.kind == kind) T.AddRange(k.pieces);
        foreach (var k in use) foreach (float f in new[] { 1f, .93f, 1.07f }) foreach (float dy in new[] { 0f, -.05f, .05f })
        {
            int W, L, R; var a = Strip(up, w, h, r, t, ph, k.off + dy - (f - 1) * k.dig / 2, k.dig * f, top, out W); if (a == null || !Inked(a, W, out L, out R)) continue;
            var fit = new float[T.Count][];
            for (int q = 0; q < T.Count; q++)
            {
                var p = T[q]; int n = p.wide * LH; float st = 0, stt = 0; foreach (float v in p.a) { st += v; stt += v * v; } float vt = stt - st * st / n; fit[q] = new float[W];
                for (int x = 0; x < W; x++)
                {
                    if (x + p.wide > W || x < L - 3 || x > R + 2) { fit[q][x] = -9; continue; } float sf = 0, sff = 0, sx = 0;
                    for (int y = 0; y < LH; y++) for (int i = 0, g = y * W + x, m = y * p.wide; i < p.wide; i++) { float v = a[g + i]; sf += v; sff += v * v; sx += v * p.a[m + i]; }
                    float vf = sff - sf * sf / n;
                    if (p.d == 10) { float dd = (sff - 2 * sx + stt) / n; fit[q][x] = 1 - 3 * dd; }
                    else fit[q][x] = vf < n * .004f || vt < n * .004f ? -1 : (sx - sf * st / n) / (float)Math.Sqrt(vf * vt);
                }
            }
            float was = bestAll;
            for (int len = 5; len <= 7; len++)
            {
                var sc = new float[len + 1, W + 2]; var fr = new int[len + 1, W + 2]; for (int i = 0; i <= len; i++) for (int x = 0; x < W + 2; x++) sc[i, x] = -99; for (int x = Math.Max(0, L - 2); x <= L + 2 && x < W; x++) sc[0, x] = 0;
                for (int i = 0; i < len; i++) for (int x = 0; x < W; x++) { if (sc[i, x] < -50) continue; for (int q = 0; q < T.Count; q++) { if ((T[q].d == 10) != (i == len - 4) || fit[q][x] < .4f) continue; for (int j = -1; j <= 1; j++) { int e = x + T[q].wide + j; if (e <= x || e > W) continue; float v = sc[i, x] + fit[q][x] - Math.Abs(j) * .01f; if (v > sc[i + 1, e]) { sc[i + 1, e] = v; fr[i + 1, e] = x * 1000 + q; } } } }
                for (int e = Math.Max(0, R - 1); e <= R + 3 && e <= W; e++)
                {
                    float b = sc[len, e] / len; if (b <= bestAll) continue; int val = 0, mul = 1; float least = 1, sure = 1; string txt = "";
                    for (int i = len, x = e; i > 0; i--)
                    {
                        int q = fr[i, x] % 1000, at = fr[i, x] / 1000, d = T[q].d; least = Math.Min(least, fit[q][at]);
                        if (d < 10) { val += d * mul; mul *= 10; txt = d + txt; for (int q2 = 0; q2 < T.Count; q2++) if (T[q2].d < 10 && T[q2].d != d && Math.Abs(T[q2].wide - T[q].wide) < 5) for (int j = -1; j <= 1; j++) if (at + j >= 0 && at + j < W) sure = Math.Min(sure, fit[q][at] - fit[q2][at + j]); }
                        x = at;
                    }
                    bestAll = b; won = b > FIT && least > LEAST && sure > SURE && val >= 1000 && txt[0] != '0' ? val : 0; TaughtSaid = txt + " fit " + b.ToString("0.000") + " least " + least.ToString("0.000") + " sure " + sure.ToString("0.000");
                }
            }
            if (bestAll > was) { bT = fit; bL = L; bR = R; bW = W; }
        }
        var kn = known; if (won > 0 || kn == null || bT == null || bestAll < NEAR) return won;
        float one = -9, two = -9, oneLeast = 0; int pick = 0;
        foreach (int v in kn)
        {
            string txt = v.ToString(); if (txt.Length < 4 || txt.Length > 6) continue; int len = txt.Length + 1; bool all10 = true; foreach (char c in txt) if (!T.Exists(q => q.d == c - '0')) all10 = false; if (!all10) continue;
            var sc = new float[bW + 2]; var ls = new float[bW + 2]; for (int x = 0; x < sc.Length; x++) sc[x] = -99; for (int x = Math.Max(0, bL - 2); x <= bL + 2 && x < bW; x++) { sc[x] = 0; ls[x] = 1; }
            for (int i = 0, k = 0; i < len; i++)
            {
                int d = i == len - 4 ? 10 : txt[k++] - '0'; var s2 = new float[bW + 2]; var l2 = new float[bW + 2]; for (int x = 0; x < s2.Length; x++) s2[x] = -99;
                for (int x = 0; x < bW; x++) { if (sc[x] < -50) continue; for (int q = 0; q < T.Count; q++) { if (T[q].d != d || bT[q][x] < .4f) continue; for (int j = -1; j <= 1; j++) { int e = x + T[q].wide + j; if (e <= x || e > bW) continue; float f = sc[x] + bT[q][x] - Math.Abs(j) * .01f; if (f > s2[e]) { s2[e] = f; l2[e] = Math.Min(ls[x], bT[q][x]); } } } }
                sc = s2; ls = l2;
            }
            float b = -9, bl = 0; for (int e = Math.Max(0, bR - 1); e <= bR + 3 && e <= bW; e++) if (sc[e] / len > b) { b = sc[e] / len; bl = ls[e]; }
            b *= len; float per = b / len; if (per > one) { two = one; one = per; oneLeast = bl; pick = v; } else if (per > two) two = per;
        }
        TaughtSaid += "; of the rocks' " + pick + " fit " + one.ToString("0.000") + " least " + oneLeast.ToString("0.000") + " next " + two.ToString("0.000");
        return one >= NEAR && oneLeast >= LEAST1 && one - two >= CLEAR && bestAll - one <= .02f ? pick : 0;
    }
    public static float NEAR = .9f, LEAST1 = .8f, CLEAR = .022f;
    public static float FIT = .94f, LEAST = .88f, SURE = .07f;

    Hit ByPin(byte[] px, int stride, int w, int h, Point origin, byte[] lo, float s, bool tryOcr)
    {
        var or = new bool[w * h]; var found = new List<int[]>();
        for (int y = 0; y < h; y++) for (int x = 0, i = y * stride; x < w; x++, i += 4) { int B = px[i], G = px[i + 1], R = px[i + 2]; or[y * w + x] = (R > 150 && G > 40 && G < 215 && B < 125 && R - B > 85) || (Cool(PinHue) && Maker(R, G, B, PinHue)); }
        var stack = new Stack<int>(); int near = s < 1.6f ? 3 : 2;
        for (int i0 = 0; i0 < or.Length; i0++)
        {
            if (!or[i0]) continue;
            int l = w, r = 0, t = h, b = 0, n = 0; var part = new List<int>(); stack.Push(i0); or[i0] = false;
            while (stack.Count > 0)
            {
                int q = stack.Pop(), x = q % w, y = q / w; n++; if (part.Count < 4000) part.Add(q); l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y);
                for (int dy = -near; dy <= near; dy++) for (int dx = -near; dx <= near; dx++) { int xx = x + dx, yy = y + dy; if (xx >= 0 && xx < w && yy >= 0 && yy < h && or[yy * w + xx]) { or[yy * w + xx] = false; stack.Push(yy * w + xx); } }
            }
            int pw = r - l + 1, ph = b - t + 1;
            if (ph < 9 || ph > 60 || pw < ph * .65f || pw > ph * 1.25f || n < pw * ph * .3f || n > pw * ph * .85f) continue;
            int low = 0, mid = 0; foreach (int q in part) { int y = q / w; if (y > b - ph * .3f) low++; else if (y > t + ph * .45f && y < t + ph * .7f) mid++; }
            if (low < mid * 1.2f) continue;
            int x0 = r + 2, x1 = Math.Min(w, r + (int)(ph * 3.2f)), y0 = Math.Max(0, t - ph / 10), y1 = Math.Min(h, b + 1 + ph / 10), cw = x1 - x0, ch = y1 - y0; if (cw < ph || ch < 8) continue;
            int top = 0, lit = 0, ink = x1; for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) top = Math.Max(top, lo[y * w + x]);
            if (top < 110) continue;
            for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) if (lo[y * w + x] > top / 2) { lit++; if (x < ink && y > y0 + ch / 4 && y < y1 - ch / 4) ink = x; }
            if (lit < ph || lit > cw * ch * .6f) continue;
            found.Add(new[] { l, t, r, ph, n, top });
        }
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
    int Enlarged(byte[] lo, int w, int x0, int t, int r, int b, int ph, int top, bool far = false)
    {
        int h = lo.Length / w, x1 = Math.Min(w, r + (int)(ph * (far ? 4.6f : 3.6f))), y0 = Math.Max(0, t - ph / 10), y1 = Math.Min(h - 1, b + 1 + ph / 10), cw = x1 - x0, ch = y1 - y0; if (cw < ph || ch < 8) return 0;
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
            var res = Ocr(o, W, H); var m = Num.Match(res.Text); if (!m.Success && known != null) { m = Loose.Match(res.Text); if (m.Success && !Listed(int.Parse(m.Groups[1].Value + m.Groups[2].Value))) continue; } if (!m.Success) continue;
            float from = float.MaxValue; foreach (var ln in res.Lines) foreach (var wd in ln.Words) from = Math.Min(from, (float)wd.BoundingRect.X);
            if (from - pad - (ink - x0) * sx > tall * .35f) continue;
            int v1 = int.Parse(m.Groups[1].Value + m.Groups[2].Value), n; if (v1 < 1000) continue;
            votes.TryGetValue(v1, out n); votes[v1] = n + 1; most = next = 0;
            foreach (var e in votes) if (e.Value > most) { next = most; most = e.Value; won = e.Key; } else next = Math.Max(next, e.Value);
        }
        return most >= 3 && most - next >= 2 ? won : 0;
    }

    public float NarrowFit;
    public string NarrowSaid = "";
    int Narrow(byte[] lo, int w, int h, int x0, int t, int ph, int top)
    {
        const float SURE1 = .015f; const int TH = 18, GW = 12, GH = 22, YR = 3; float bestAll = 0, partly = 0; int won = 0; string said = "nothing";
        foreach (float f in new[] { .57f, .54f, .6f })
        {
            if (f != .57f && Math.Max(bestAll, partly) < .55f) break;
            float k = ph * f / TH, cy = t + ph * .5f + ph * .055f; int W = (int)(Math.Min(w - 1 - x0, ph * 3.2f) / k), H = GH + 2 * YR; if (W < 30) continue;
            var a = new float[W * H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                float fx = Math.Max(0, Math.Min(w - 1.001f, x0 + (x + .5f) * k - .5f)), fy = Math.Max(0, Math.Min(h - 1.001f, cy + (y + .5f - H / 2f) * k - .5f)); int xa = (int)fx, ya = (int)fy; float wx = fx - xa, wy = fy - ya; int i = ya * w + xa;
                int xn = xa + 1 < w ? 1 : 0, yn = ya + 1 < h ? w : 0;
                a[y * W + x] = (lo[i] * (1 - wx) + lo[i + xn] * wx) * (1 - wy) + (lo[i + yn] * (1 - wx) + lo[i + yn + xn] * wx) * wy;
            }
            float sg = Math.Max(.35f, (1 / k - 1) * .42f); int sn = (int)Math.Ceiling(sg * 2.5f); var T = new float[10][];
            for (int d = 0; d < 10; d++)
            {
                T[d] = new float[GW * GH];
                for (int y = 0; y < GH; y++) for (int x = 0; x < GW; x++) { float p = 0, q = 0; for (int j = -sn; j <= sn; j++) for (int i = -sn; i <= sn; i++) { float e = (float)Math.Exp(-(i * i + j * j) / (2 * sg * sg)); q += e; if (y + j >= 0 && y + j < GH && x + i >= 0 && x + i < GW) p += e * Argo[d][(y + j) * GW + x + i]; } T[d][y * GW + x] = p / q; }
            }
            for (int dy = 0; dy <= 2 * YR; dy++)
            {
                var fit = new float[10, W];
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

    static string Orangest(byte[] px, int stride, int w, int h, Rectangle n)
    {
        int bh = Math.Max(6, n.Height);
        int x0 = Math.Max(0, n.Left - 2 * bh), x1 = Math.Max(0, n.Left - 1), y0 = Math.Max(0, n.Top - bh / 2), y1 = Math.Min(h - 1, n.Bottom + bh / 2);
        int best = int.MinValue; string rgb = "none";
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1 && x < w; x++)
            {
                int i = y * stride + x * 4; int B = px[i], G = px[i + 1], R = px[i + 2];
                int c = Math.Max(R, Math.Max(G, B)) - Math.Min(R, Math.Min(G, B));
                if (c > best) { best = c; rgb = R + "," + G + "," + B + " hue " + Hue(R, G, B); }
            }
        return rgb;
    }

    public static int HueOf(int R, int G, int B) { return Hue(R, G, B); }
    static int Hue(int R, int G, int B)
    {
        int mx = Math.Max(R, Math.Max(G, B)), mn = Math.Min(R, Math.Min(G, B)), d = mx - mn; if (d == 0) return 0;
        float hh = mx == R ? (G - B) / (float)d : mx == G ? 2 + (B - R) / (float)d : 4 + (R - G) / (float)d;
        return ((int)Math.Round(hh * 60) + 360) % 360;
    }

    static bool Cool(int hue) { return hue >= 40 && hue <= 330; }

    static bool Maker(int R, int G, int B, int hue)
    {
        if (hue < 0) return false;
        int mx = Math.Max(R, Math.Max(G, B)), mn = Math.Min(R, Math.Min(G, B));
        if (mx < 140 || mx - mn < 40) return false;
        int d = Math.Abs(Hue(R, G, B) - hue); if (d > 180) d = 360 - d;
        return d <= 25;
    }

    static bool Before(byte[] lo, int w, int h, Rectangle n)
    {
        int y0 = Math.Max(0, n.Top), y1 = Math.Min(h, n.Bottom), tall = Math.Max(6, n.Height);
        for (int x = Math.Max(0, n.Left - (int)(tall * .55f)); x < n.Left - 1; x++) { int c = 0; for (int y = y0; y < y1; y++) if (lo[y * w + x] > 115) c++; if (c >= tall * .5f) return true; }
        return false;
    }

    static int Pin(byte[] px, int stride, int w, int h, Rectangle n, int hue)
    {
        int bh = Math.Max(6, n.Height);
        int x0 = Math.Max(0, n.Left - 2 * bh), x1 = Math.Max(0, n.Left - 1), y0 = Math.Max(0, n.Top - bh / 2), y1 = Math.Min(h - 1, n.Bottom + bh / 2);
        int c = 0;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1 && x < w; x++)
            {
                int i = y * stride + x * 4; int B = px[i], G = px[i + 1], R = px[i + 2];
                if ((R > 170 && G > 90 && G < 215 && B < 110 && R - B > 100) || Maker(R, G, B, hue)) c++;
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

sealed class ListVotes
{
    readonly Dictionary<string, Dictionary<string, int>> votes = new Dictionary<string, Dictionary<string, int>>();
    string[] was; string[] hold;
    string said = ""; int saidAt;
    public bool Done;
    public void NewRock() { votes.Clear(); Done = false; }
    static bool Blank(string s) { return s == "" || s == "?"; }
    void Vote(string k, string v) { if (Blank(v)) return; Dictionary<string, int> d; if (!votes.TryGetValue(k, out d)) votes[k] = d = new Dictionary<string, int>(); int n; d.TryGetValue(v, out n); d[v] = n + 1; }
    string Top(string k, int least)
    {
        Dictionary<string, int> d; string b = "?"; int n = least - 1; if (!votes.TryGetValue(k, out d)) return b;
        foreach (var e in d) if (e.Value > n) { n = e.Value; b = e.Key; }
        return b;
    }
    readonly Dictionary<string, float> caps = new Dictionary<string, float>();
    string cap = "";
    string Cap(string used)
    {
        string b = ""; float n = 1.5f, v; foreach (var e in caps) if (e.Value > n && Val(e.Key) >= Val(used)) { n = e.Value; b = e.Key; }
        if (b != cap && cap != "" && Val(cap) >= Val(used) && caps.TryGetValue(cap, out v) && v * 1.5f > n) b = cap;
        if (b != "") cap = b;
        return b;
    }
    public static readonly HashSet<string> Sizes = AllSizes();
    static HashSet<string> AllSizes()
    {
        var s = new HashSet<string>();
        foreach (var p in new[] { new[] { 2, 16, 20 }, new[] { 4, 8, 15 }, new[] { 8, 12, 15 } })
            for (int a = 0; a <= p[0]; a++) for (int b = 0; a + b <= p[0]; b++) if (a + b > 0) s.Add((a * p[1] + b * p[2]) + ".00");
        return s;
    }
    static double Val(string s) { double d; return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) ? d : -1; }
    public static bool Adds(RockReader.Lists L)
    {
        double used = Val(L.used), sum = 0; if (used < 0) return false; if (L.cargo == "") return true;
        var rows = L.cargo.Split('|'); bool all = true;
        foreach (var r in rows) { double v = Val(r.Split(',')[2]); if (v < 0) all = false; else sum += v; }
        return used > sum - .06 && (!all || rows.Length >= 5 || used < sum + .06);
    }
    static string[] Cells(RockReader.Lists L) { return (L.used + (L.cargo == "" ? "" : "," + L.cargo.Replace('|', ','))).Split(','); }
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
            float n; caps.TryGetValue(L.cap, out n); caps[L.cap] = n + (Sizes.Contains(L.cap) ? 1 : .1f);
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

sealed class RefineryReader
{
    public sealed class Order { public int no; public string time = "", rows = ""; }
    public sealed class Look { public string place = "", why = ""; public int unread; public List<Order> orders = new List<Order>(); }
    struct Word { public string t; public float x, y, w, h; public float Mid { get { return x + w / 2; } } public float Low { get { return y + h / 2; } } }
    readonly Func<byte[], int, int, Windows.Media.Ocr.OcrResult> ocr;
    public RefineryReader(Func<byte[], int, int, Windows.Media.Ocr.OcrResult> ocr) { this.ocr = ocr; }
    public static Rectangle TitleArea(Rectangle scr) { return new Rectangle(scr.Left + (int)(scr.Width * .25), scr.Top, (int)(scr.Width * .5), (int)(scr.Height * .36)); }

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
        if (L.orders.Count == 0)
        {
            float s = more > 0 ? more : More[tries++ % More.Length]; var big = Lines(bmp, new RectangleF(0, 0, bmp.Width, bmp.Height), s * 1080f / bmp.Height);
            string why = L.why; Cards(bmp, big, title, L); more = L.orders.Count > 0 ? s : 0; if (L.orders.Count == 0) L.why = why + "; larger: " + L.why;
        }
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
            foreach (var m in lines) foreach (var w in m)
            {
                float D = time.Low - w.Low, u = (w.x - time.x) / Math.Max(1, D);
                if (Is(Letters(w.t), "PROCESSING", 2) && w.y < time.y - title.h * 6 && u > -.12f && u < .6f && (!any || w.y < head.y)) { head = w; any = true; }
            }
            if (!any || L.orders.Count >= 6) continue;
            var o = Both(Card(bmp, time, head, 1900f), Card(bmp, time, head, 2500f)) ?? Both(Card(bmp, time, head, 1500f), Card(bmp, time, head, 3100f)); if (o != null) L.orders.Add(o); else unread++;
        }
        L.unread = unread; L.why = times + " x TIME REMAINING, " + heads + " x PROCESSING" + (unread > 0 ? ", " + unread + " found but its time not read" : "");
    }
    static readonly float[] Cols = { .387f, .481f, .575f, .667f };
    const float ROW0 = .187f, ROW = .0875f; const int ROWS = 7;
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
        float lean = (h2.x - .008f * d - t2.x) / d, row0 = ROW0; bool right = lean > .2f;
        foreach (var l in lines) foreach (var w in l)
        {
            float v = (w.Low - y0) / d, u = (w.x - x0) / d; string j = Letters(w.t);
            if (right && v > .02f && v < .2f && Math.Abs(u) < .08f && (Is(j, "WORK", 1) || Is(j, "MATERIALS", 3))) { lean = u / (1 - v); right = false; }
            if (v > .08f && v < .168f && (Is(j, "MATERIALS", 2) || Is(j, "YIELDED", 2) || Is(j, "QUALITY", 2) || Is(j, "DONE", 1))) row0 = v + .0585f;
        }
        if (right) lean = .02f;
        var o = new Order(); var name = new string[ROWS]; var num = new string[ROWS, 4];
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

sealed class RockReader
{
    public sealed class Rock
    {
        public bool extract;
        public int mass, res = -1, side;
        public double inst = -1; public string name = ""; public Rectangle head; public float score, sure, tint; public int looks = 1;
        public bool Same(Rock o) { return o != null && o.mass == mass && o.res == res && o.side == side; }
    }
    const int HW = 260;
    const int GW = 15, GH = 21;
    const float SURE = .02f;
    static readonly string[] Glyphs = {
        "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",
        "%Oj0zHwoDAwIAAAcQFhMHs7afeD0VCAcEDj5uel4p7OjgxY09DwcPPJHMyZpI4dTd3rpoHggpeMrp1pc6qI203Ml9LhBMq+PivGwXaUaO1tOIOyt40OjTkzYDVS+A0tmSTlqs4+O3XBIBdFOU19qdbYjP6dKOLAUCs6LG49mrkrLg4bNfGQ0O5N/l48uvstDf1p5aUF9i3trSwqupx93YzKiWtMnMi4yBdYKs3OXWwLbP4unqHSIkNnrC5ePNrrnk49LHBAcVRKLa38ymjbPizI9vBQglb8vq2KRvbrPguF4yBw9JpOPmw3E9XLLiuGA2Cip70OrWmTYeVLDlx4tvFlWt5uu+ZhIOQ6Lj3sa+HWu839KPNgcDJ3rC3eTiFEmCl4JHEQMBCTVtmLO3BRgrMCILAgIBAQYcNEpO" };
    static readonly string[] Glyphs5 = {
        "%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" };
    static readonly List<KeyValuePair<char, float[]>> Glyph = Load(Glyphs), Glyph5 = Both();
    static List<KeyValuePair<char, float[]>> Both() { var l = Load(Glyphs5); foreach (var g in Load(Glyphs)) if (!l.Exists(h => h.Key == g.Key)) l.Add(g); return l; }
    public string Why = "";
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

    public Rock Read(Bitmap bmp, Point origin, int screenH)
    {
        int w = bmp.Width, h = bmp.Height, st;
        var lk = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        st = lk.Stride; var px = new byte[st * h]; Marshal.Copy(lk.Scan0, px, 0, px.Length); bmp.UnlockBits(lk);
        string name; Rectangle head = Rectangle.Empty; name = "";
        bool small = h < screenH * .5f; int n0 = searches++;
        foreach (int ch in small ? new[] { chan, 3 - chan } : new[] { n0 % 4 == 3 ? 3 - chan : chan })
        {
            foreach (float m in small ? new[] { 1f, -1f, -1.3f, 1.35f } : n0 % 2 == 0 ? new[] { 1f } : new[] { -1f }) { head = Title(px, st, w, h, screenH, out name, Math.Abs(m), m < 0, ch);
                if (m < 0 && head.Width >= 8 * head.Height && !head.IsEmpty) { string n1; var u = under; var uf = underF; var plain = Title(px, st, w, h, screenH, out n1, 1f, false, ch); if (plain.IsEmpty) { under = u; underF = uf; } else { head = plain; name = n1; } }
                if (!head.IsEmpty || !Cargo.IsEmpty) break; }
            if (!head.IsEmpty) { chan = ch; break; }
            if (!Cargo.IsEmpty) break;
        }
        if (head.IsEmpty) { Why = "no SCAN RESULTS panel"; return null; }
        Rock k5 = null; string why5 = "";
        if (!old) { k5 = Read5(px, st, w, h, head); why5 = Why; if (k5 != null) V5 = true; }
        if (k5 != null) { k5.name = Name5(k5.head); k5.head = new Rectangle(k5.head.X + origin.X, k5.head.Y + origin.Y, k5.head.Width, k5.head.Height); return k5; }
        Rock k = null; loose = head.Width < 8 * head.Height;
        if (loose)
        {
            string why = "";
            foreach (float r in new[] { 1.69f, 1.65f, 1.73f })
            {
                int W = (int)Math.Round(head.Width * r); var t = new Rectangle(head.X + (int)Math.Round(W * .016f), head.Y, W, head.Height);
                var k1 = Numbers(px, st, w, h, t); if (why == "") why = Why;
                if (k1 != null) { k = k1; k.head = t; break; }
            }
            if (k == null) Why = why; else Why = "";
        }
        if (k == null) { k = Numbers(px, st, w, h, head); if (k != null) k.head = head; }
        if (k == null && old) { k5 = Read5(px, st, w, h, head); if (k5 != null) { old = false; V5 = true; k5.name = Name5(k5.head); k5.head = new Rectangle(k5.head.X + origin.X, k5.head.Y + origin.Y, k5.head.Width, k5.head.Height); return k5; } why5 = Why; }
        if (k == null) { if (why5 != "") Why = why5; return null; }
        old = true; V5 = false;
        head = k.head;
        foreach (var e in under)
            if (e.Value.Top > head.Bottom && e.Value.Top < head.Bottom + head.Width * .3 && Math.Abs(e.Value.Left - head.Left) < head.Width * .2 && e.Key.Length >= 4) { name = e.Key.Length > 24 ? e.Key.Substring(0, 24) : e.Key; break; }
        k.name = name; k.head = new Rectangle(head.X + origin.X, head.Y + origin.Y, head.Width, head.Height);
        return k;
    }

    public bool V5;
    bool old;
    float[] lastGF;
    float v5Lx, v5Y2, v5kx, v5ky;
    int chan = 2;
    float row5H, row5D; int row5Top;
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
                bool like = u.Length >= 3 && Near(u, want[i], tol[i]) || i == 0 && kk.Length >= 3 && kk.Length <= 4 && kk.EndsWith("SS") || i == 1 && kk.Length >= 8 && kk.StartsWith("RES") || i == 2 && kk.Length >= 6 && (kk.Contains("STAB") || kk.EndsWith("TY"));
                if (lab[i].IsEmpty && like) { lab[i] = r; break; }
            }
        }
        int got = 0; foreach (var r in lab) if (!r.IsEmpty) got++;
        if (got < 2) return null;
        Func<RectangleF, float> cy = r => r.Top + r.Height / 2f;
        var hs = new List<float>(); foreach (var r in lab) if (!r.IsEmpty) hs.Add(r.Height); hs.Sort(); float H = hs.Count == 2 ? (hs[0] + hs[1]) / 2 : hs[1];
        int a0 = !lab[0].IsEmpty ? 0 : 1, a1 = !lab[2].IsEmpty ? 2 : 1; float d = (cy(lab[a1]) - cy(lab[a0])) / (a1 - a0);
        if (H < 5 || d < H * 1.3f || d > H * 3.5f) { Why = "panel seen, its rows not found"; return null; }
        float lx = 1e9f; foreach (var r in lab) if (!r.IsEmpty) lx = Math.Min(lx, r.Left);
        var ys = new float[3]; for (int i = 0; i < 3; i++) ys[i] = !lab[i].IsEmpty ? cy(lab[i]) : cy(lab[a0]) + (i - a0) * d;
        float[] len = { 3.9f, 7.6f, 7.4f }; var ends = new float[3]; for (int i = 0; i < 3; i++) ends[i] = !lab[i].IsEmpty ? lab[i].Right : lx + H * len[i];
        if (lab[0].IsEmpty) lab[0] = new RectangleF(lx, ys[0] - H / 2, H * len[0], H);
        float L0 = lx + H * 3f, far = lx + H * 24f;
        PW = 640; float G = 1, F = 0, bs = 0, Hd = .425f * d;
        var tries = new List<float[]> { new[] { 1f, 1.2f }, new[] { .94f, 1.2f }, new[] { 1.06f, 1.2f }, new[] { 1f, 1.34f }, new[] { 1f, 1.06f } };
        if (lastGF != null) tries.Insert(0, lastGF);
        foreach (var gf in tries)
        {
            float g = gf[0], f = gf[1]; if (gf != lastGF && lastGF != null && bs > .9f) break;
            float ky = Hd * g / 19f, kx = Hd * g * .68f * f / 15.2f; PH = (int)((ys[2] - ys[0]) / ky) + 56; Soften((int)(HW * ky), true);
            var c = PanelAt(px, st, w, h, L0, ys[0] - 28 * ky, kx, ky); var a = Ink(c); var one = new float[a.Length]; for (int i = 0; i < one.Length; i++) one[i] = 1;
            int xm = Math.Max(0, (int)((ends[0] - L0) / kx)), xz = (int)((far - L0) / kx);
            float s1, u1; List<int> x1; string m = Row(a, one, Mid(a, 28, xm, xz), xm, xz, out s1, out x1, out u1); m = Whole(m, ref s1, ref u1, x1);
            int mass; if (m.Length < 1 || m.Length > 7 || !int.TryParse(m, out mass) || mass < 1) continue;
            if (s1 + Math.Min(u1, .05f) > bs) { bs = s1 + Math.Min(u1, .05f); G = g; F = f; }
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
        int end = x1[x1.Count - 1];
        string r = Row(a, wt, yc[1], Math.Max(x0[1], end - (int)(4.5f * Pitch)), end + 12, out s2, out x2, out u2);
        int res; if (!r.EndsWith("%") || !int.TryParse(r.TrimEnd('%'), out res) || res > 100) { Why = "panel seen, resistance not read"; return null; }
        if (Math.Abs(x2[x2.Count - 1] - end) > 10) { Why = "panel seen, resistance cut off"; return null; }
        if (Math.Min(u1, u2) < SURE) { Why = "panel seen, a digit could be either of two"; return null; }
        var k = new Rock { mass = mass, res = res, score = Math.Min(s1, s2), sure = Math.Min(u1, u2) };
        string n = Row(a, wt, yc[2], Math.Max(x0[2], end - (int)(5.6f * Pitch)), end + 8, out s3, out x3, out u3); double dd;
        if (s3 >= .72f && u3 >= .03f && n.IndexOf('.') == n.Length - 3 && n.Length >= 4 && Math.Abs(x3[x3.Count - 1] - end) <= 6 && double.TryParse(n, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dd)) k.inst = dd;
        float R = 0, G = 0, B = 0, q = 0;
        for (int y = yc[1] - 9; y <= yc[1] + 9; y++) for (int x = x2[0] - 7; x <= x2[x2.Count - 1] + 7 && x < PW; x++) { if (y < 0 || y >= PH || x < 0) continue; float v = a[y * PW + x]; if (v < 150) continue; R += c[0][y * PW + x]; G += c[1][y * PW + x]; B += c[2][y * PW + x]; q++; }
        if (q > 0) k.tint = (R - G) / q; if (q > 0) k.side = R / q - G / q > 51 ? 1 : G / q - R / q > 45 ? -1 : 0;
        Why = ""; return k;
    }
    int Mid(float[] a, int yc, int x0, int xe)
    {
        const int SP = 16; var rows = new int[2 * SP + 1]; int top = 0, ti = -1;
        for (int j = -SP; j <= SP; j++) { int y = yc + j; if (y < 0 || y >= PH) continue; int n = 0; for (int x = Math.Max(0, x0); x < Math.Min(PW, xe); x++) if (a[y * PW + x] > 140) n++; rows[j + SP] = n; if (n > top) { top = n; ti = j + SP; } }
        if (top < 3) return yc;
        int lo = ti, hi = ti; while (lo > 0 && rows[lo - 1] * 4 >= top) lo--; while (hi < 2 * SP && rows[hi + 1] * 4 >= top) hi++;
        int m = yc - SP + (lo + hi) / 2; return Math.Abs(m - yc) <= 12 ? m : yc;
    }
    string Whole(string m, ref float s, ref float u, List<int> at)
    {
        int i = m.IndexOf('.'); if (i < 0) return m;
        if (i != m.Length - 2 || i < 1 || rowS.Count != at.Count) return "";
        s = 1; u = 1; for (int j = 0; j < at.Count - 1; j++) { s = Math.Min(s, rowS[j]); u = Math.Min(u, rowU[j]); }
        at.RemoveAt(at.Count - 1); return m.Substring(0, i);
    }
    string Name5(Rectangle head)
    {
        foreach (var e in under)
            if (e.Value.Top > head.Bottom - 2 && e.Value.Top < row5Top - row5H * .5f && Math.Abs(e.Value.Left - head.Left) < row5H * 2 && e.Key.Length >= 3) return e.Key.Length > 24 ? e.Key.Substring(0, 24) : e.Key;
        return "";
    }

    public sealed class Lists { public string scu = "", used = "", cap = "", comp = "", cargo = ""; }
    public Rectangle Cargo;
    bool loose;
    float sure = SURE;
    string Num(float[] a, float[] one, int y, int x0, int x1, string like)
    {
        float s, u; List<int> at; string r = Row(a, one, y, x0, x1, out s, out at, out u, loose ? 10 : 7);
        return r == "" ? "" : s < .7f || u < sure || !System.Text.RegularExpressions.Regex.IsMatch(r, like) ? "?" : r;
    }
    float[] red;
    string Num(float[] a, float[] b, float[] one, int y, int x0, int x1, string like)
    {
        string p = Num(a, one, y, x0, x1, like), q = Num(b, one, y, x0, x1, like);
        bool no = p == "" || p == "?", nq = q == "" || q == "?";
        if (no && nq && loose && red != null) { string z = Num(red, one, y, x0, x1, like); if (z != "" && z != "?") return z; }
        return no && nq ? (p == "" ? q : p) : no ? q : nq || p == q ? p : "?";
    }
    string Strip(float[] v, int top, int bottom, int from, int blank = 0)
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
            int nd;
            if (s >= .7f && u >= .035f && d.Length >= 3 && d.Length <= 5 && (r == d || r.IndexOf('.') == r.Length - 3) && at[at.Count - 1] > 321 && at[at.Count - 1] < 335 && int.TryParse(d, out nd))
            {
                string v = (nd / 100000.0).ToString("0.00000", System.Globalization.CultureInfo.InvariantCulture);
                if (Fits(v, mass)) b = v;
            }
        }
        bool fa = Fits(a, mass);
        return fa == (b != "") ? "?" : fa ? a : b;
    }
    static bool Total(string top, Lists L)
    {
        var m = System.Text.RegularExpressions.Regex.Match(System.Text.RegularExpressions.Regex.Replace(top, "^[CGO][A-Z]{2,3}[O0]", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Replace('O', '0').Replace('o', '0').Replace(',', '.'), @"(\d{1,4}\.\d\d)/(\d{1,4}\.\d\d)");
        if (!m.Success) return false;
        L.used = m.Groups[1].Value.TrimStart('0'); if (L.used.StartsWith(".")) L.used = "0" + L.used; L.cap = m.Groups[2].Value;
        return ListVotes.Sizes.Contains(L.cap);
    }
    public Lists ReadLists(Bitmap bmp, Rectangle head, bool rock, int mass)
    {
        int w = bmp.Width, h = bmp.Height;
        var lk = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        int st = lk.Stride; var px = new byte[st * h]; Marshal.Copy(lk.Scan0, px, 0, px.Length); bmp.UnlockBits(lk);
        PW = 470; PH = 975; Soften(head.Width);
        var c = Panel(px, st, w, h, head); red = c[0]; var g = new float[c[0].Length]; for (int i = 0; i < g.Length; i++) g[i] = Math.Min(c[0][i], c[1][i]); var one = new float[g.Length]; for (int i = 0; i < one.Length; i++) one[i] = 1;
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
            if (b.X / 2 < 100 && (b.X + b.Width) / 2 > 145) stuck.Add(cy);
        }
        words.Sort((p, q) => p.Key.X.CompareTo(q.Key.X));
        Func<float, int, int, string> name = (y, x0, x1) => { string n = ""; foreach (var e in words) if (Math.Abs(e.Key.Y - y) < 14 && e.Key.X > x0 && e.Key.X < x1) n += Letters(e.Value); return n.Length > 24 ? n.Substring(0, 24) : n; };
        var L = new Lists(); const string QUAL = @"^(0|\d{3}|1000)$", TWO = @"^\d+\.\d\d%?$";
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
        if (!Total(top, L)) foreach (int ch in new[] { 0, 1 })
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

    bool compRight;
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
    Lists Comp5(byte[] px, int st, int w, int h, Rectangle head, int mass, bool right)
    {
        var L = new Lists(); float H = row5H, d = row5D; Soften((int)(HW * v5ky), true);
        PW = (int)(H * 27 / v5kx); PH = (int)(d * (right ? 8 : 11) / v5ky);
        var c = right ? PanelAt(px, st, w, h, head.Left + v5Lx + H * 23, head.Top - d, v5kx, v5ky) : PanelAt(px, st, w, h, head.Left + v5Lx - H * .5f, head.Top + v5Y2 + d * .7f, v5kx, v5ky); red = c[0];
        var g = new float[c[0].Length]; for (int i = 0; i < g.Length; i++) g[i] = Math.Min(c[0][i], c[1][i]); var one = new float[g.Length]; for (int i = 0; i < one.Length; i++) one[i] = 1;
        int W = PW * 2, HH = PH * 2; var o = new byte[W * HH];
        for (int Y = 0; Y < HH; Y++) for (int X = 0; X < W; X++)
        {
            int x = X / 2, y = Y / 2, x1 = Math.Min(PW - 1, x + (X & 1)), y1 = Math.Min(PH - 1, y + (Y & 1));
            o[Y * W + X] = (byte)(255 - Math.Min(255, (g[y * PW + x] + g[y * PW + x1] + g[y1 * PW + x] + g[y1 * PW + x1]) / 4 * 1.6f));
        }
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
            float nl = 1e9f, nr = -1, top = 1e9f, bot = -1, scu = PW; var nw = new List<int>();
            for (int j = 0; j < rows[i].Count; j++)
            {
                string raw = text[i][j]; int al = 0, dg = 0; foreach (char ch in raw) if (ch >= 'A' && ch <= 'Z') al++; else if (ch >= '0' && ch <= '9') dg++;
                if (raw == "SCU") { scu = rows[i][j].Left; continue; }
                if (al >= 2 && dg < al) nw.Add(j);
            }
            if (!comp && scu < PW)
            {
                comp = true; float from = 0; foreach (int j in nw) from = Math.Max(from, rows[i][j].Right);
                var e = rows[i][0]; int ym = Mid(g, (int)(e.Top + e.Height / 2), 0, PW); last = ym;
                string v = Num(g, c[1], one, ym, Math.Max((int)from + 2, (int)(scu - D * 3.5f)), (int)scu - 1, @"^\d+\.\d\d$"); if (Fits(v, mass)) L.scu = v;
                continue;
            }
            if (nw.Count == 0) continue;
            nw.Sort((p, q) => rows[i][p].Left.CompareTo(rows[i][q].Left));
            {
                var e = rows[i][nw[nw.Count - 1]]; int ym = (int)(e.Top + e.Height / 2);
                string q = nw.Count > 1 && text[i][nw[nw.Count - 1]].IndexOf('(') < 0 ? Num(g, c[1], one, ym, (int)e.Left - 2, (int)e.Right + 2, QUAL) : "";
                if (q != "" && q != "?") nw.RemoveAt(nw.Count - 1);
            }
            string name = ""; foreach (int j in nw) { var e = rows[i][j]; name += Letters(text[i][j]); nl = Math.Min(nl, e.Left); nr = Math.Max(nr, e.Right); top = Math.Min(top, e.Top); bot = Math.Max(bot, e.Bottom); }
            int y = Mid(g, (int)((top + bot) / 2), 0, PW);
            if (!comp) { if (name.StartsWith("COMP") || Near(name.Length > 11 ? name.Substring(0, 11) : name, "COMPOSITION", 3)) { comp = true; last = y; string v = Num(g, c[1], one, y, (int)nr + 2, (int)scu - 1, @"^\d+\.\d\d$"); if (Fits(v, mass)) L.scu = v; } continue; }
            if (y - last > D * (n == 0 ? 3.8f : 1.2f)) break;
            last = y;
            if (n >= 5 || name.Length < 3) continue;
            string pc = Num(g, c[1], one, y, 0, (int)nl - 1, PC); if (pc == "") continue;
            sure = .045f; string ql = Num(g, c[1], one, y, (int)nr + 2, PW, QUAL); sure = SURE;
            if (pc == "?") all = false; else sum += double.Parse(pc.TrimEnd('%'), I);
            L.comp += (n++ > 0 ? "|" : "") + pc.TrimEnd('%') + "," + (name.Length > 24 ? name.Substring(0, 24) : name) + "," + ql;
        }
        if (!comp) return null;
        if (n > 0 && all && Math.Abs(sum - 100) > .05) L.comp = "";
        if (L.scu == "") L.scu = "?";
        return L;
    }

    public int Mode(Bitmap bmp, int head)
    {
        int w = bmp.Width, h = bmp.Height;
        var lk = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        int st = lk.Stride; var px = new byte[st * h]; Marshal.Copy(lk.Scan0, px, 0, px.Length); bmp.UnlockBits(lk);
        float s = Math.Max(1f, Math.Min(4f, 340f / head)); int W = (int)(w * s), H = (int)(h * s);
        foreach (int ch in new[] { 2, 1 })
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

    List<KeyValuePair<string, Rectangle>> under = new List<KeyValuePair<string, Rectangle>>(); List<RectangleF> underF = new List<RectangleF>();
    int searches;
    Rectangle Title(byte[] px, int st, int w, int h, int screenH, out string name, float bigger = 1f, bool soft = false, int ch = 2)
    {
        name = ""; Cargo = Rectangle.Empty; float cl = 0, cy0 = 0, cw = 0;
        float s = bigger * Math.Max(1f, Math.Min(2.7f, 2880f / screenH));
        float sx = soft ? s * 1.6f : s, most = Windows.Media.Ocr.OcrEngine.MaxImageDimension / Math.Max(w * sx, h * s); if (most < 1) { s *= most; sx *= most; }
        int W = (int)(w * sx), H = (int)(h * s);
        var y8 = new float[w * h];
        for (int y = 0, i = 0; y < h; y++) for (int x = 0, r = y * st; x < w; x++, r += 4, i++) y8[i] = px[r + ch];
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
                float d = (v - g) / Math.Max(40f, 255f - g);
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
                bool spaced = started && u.Length >= 3 && u.Length <= 8 && u.StartsWith("RES") && !Near(u, "RESULTS", 2);
                started = true; l = Math.Min(l, (float)br.X); r = Math.Max(r, (float)(br.X + br.Width));
                if (!spaced) { tp = Math.Min(tp, (float)br.Y); b = Math.Max(b, (float)(br.Y + br.Height)); }
                if (Near(u, "RESULTS", 2) || Near(u, "SCANRESULTS", 3) || spaced) ended = true;
            }
            if (ended && t.IsEmpty) { t = Rectangle.FromLTRB((int)(l / sx), (int)(tp / s), (int)Math.Ceiling(r / sx), (int)Math.Ceiling(b / s)); continue; }
            var w0 = line.Words[0].BoundingRect; lines.Add(new KeyValuePair<string, Rectangle>(txt, new Rectangle((int)(w0.X / sx), (int)(w0.Y / s), (int)(w0.Width / sx), (int)(w0.Height / s))));
            linesF.Add(new RectangleF((float)w0.X / sx, (float)w0.Y / s, (float)w0.Width / sx, (float)w0.Height / s));
        }
        if (t.IsEmpty)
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
        if (t.IsEmpty)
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

    int PW = 470; const int PX = 30; int PH = 240;
    float[][] Panel(byte[] px, int st, int w, int h, Rectangle t)
    {
        float k = t.Width / (float)HW; return PanelAt(px, st, w, h, t.Left - PX * k, t.Top + t.Height / 2f, k, k);
    }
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
    float[] Ink(float[][] c)
    {
        var o = new float[PW * PH];
        for (int i = 0; i < o.Length; i++) { float R = c[0][i], G = c[1][i], B = c[2][i]; o[i] = Math.Max(0, Math.Min(Math.Max(R, G), R >= G ? 255 - 4 * Math.Max(0, G - B - 25) : 255)); }
        return o;
    }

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
            if (i > 0 && best[i].c != '%' && (best[i].x - best[i - 1].x) / Pitch > 1.25f) sb.Append('.');
            sb.Append(best[i].c); at.Add(best[i].x); score = Math.Min(score, best[i].v); float su = 1;
            foreach (var e in hits) if (e.c != best[i].c && Math.Abs(e.x - best[i].x) < 4) { su = best[i].v - e.v; break; }
            sure = Math.Min(sure, su); rowS.Add(best[i].v); rowU.Add(su);
            if (best[i].c == '%') break;
        }
        return sb.ToString();
    }
    const float Pitch = 15.2f;
    readonly List<float> rowS = new List<float>(), rowU = new List<float>();
    static readonly float[] RowAt = { .417f, .589f, .761f };

    Rock Numbers(byte[] px, int st, int w, int h, Rectangle t)
    {
        PW = 470; PH = 240; Soften(t.Width); var c = Panel(px, st, w, h, t);
        var A = Numbers(c, t, Ink(c)); string why = Why; var B = Numbers(c, t, c[0]);
        if (A != null && B != null && (A.mass != B.mass || A.res != B.res)) { Why = "panel seen, two looks don't agree"; return null; }
        if (A == null && B == null) { Why = why; return null; }
        if ((A == null || B == null) && (A ?? B).sure < .045f) { Why = A == null ? why : "panel seen, only one look was sure"; return null; }
        if (A == null) B.inst = -1; else if (B != null && B.inst >= 0 && B.inst != A.inst) A.inst = -1;
        if (A != null && B != null) { A.looks = 2; A.sure = Math.Max(A.sure, B.sure); } Why = ""; return A ?? B;
    }
    Rock Numbers(float[][] c, Rectangle t, float[] a)
    {
        var one = new float[a.Length]; for (int i = 0; i < one.Length; i++) one[i] = 1; var wt = NoLabel(c, a);
        float s1, s2, s3, u1, u2, u3; List<int> x1, x2, x3;
        string m = Row(a, one, (int)(RowAt[0] * HW), (int)(PX + .5f * HW), PW, out s1, out x1, out u1);
        int mass; if (m.Length < 1 || m.Length > 7 || !int.TryParse(m, out mass) || mass < 1) { Why = "panel seen, mass not read"; return null; }
        int from = x1[0] - 4;
        string r = Row(a, wt, (int)(RowAt[1] * HW), from, from + 80, out s2, out x2, out u2);
        int res; if (!r.EndsWith("%") || !int.TryParse(r.TrimEnd('%'), out res) || res > 100) { Why = "panel seen, resistance not read"; return null; }
        if (Math.Abs(x2[0] - x1[0]) > 5) { Why = "panel seen, resistance cut off"; return null; }
        if (Math.Min(u1, u2) < SURE) { Why = "panel seen, a digit could be either of two"; return null; }
        var k = new Rock { mass = mass, res = res, score = Math.Min(s1, s2), sure = Math.Min(u1, u2) };
        string n = Row(a, wt, (int)(RowAt[2] * HW), from, from + 160, out s3, out x3, out u3); double d;
        bool clear = t.Width >= 105 && s3 >= .72f && u3 >= .03f;
        if (clear && n.IndexOf('.') == n.Length - 3 && n.Length >= 4 && Math.Abs(x3[0] - x1[0]) <= 5 && double.TryParse(n, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) k.inst = d;
        float R = 0, G = 0, B = 0, q = 0; int yc = (int)(RowAt[1] * HW);
        for (int y = yc - 9; y <= yc + 9; y++) for (int x = x2[0] - 7; x <= x2[x2.Count - 1] + 7 && x < PW; x++) { float v = a[y * PW + x]; if (v < 150) continue; R += c[0][y * PW + x]; G += c[1][y * PW + x]; B += c[2][y * PW + x]; q++; }
        if (q > 0) k.tint = (R - G) / q; if (q > 0) k.side = R / q - G / q > 51 ? 1 : G / q - R / q > 45 ? -1 : 0;
        Why = ""; return k;
    }
}

sealed class ScanLabel : Form
{
    string title = "", sub = "", head = ""; Color acc = Color.FromArgb(143, 190, 205);
    Rectangle screen = Rectangle.Empty, drawnScreen = Rectangle.Empty;
    DateTime until = DateTime.MinValue;
    float alpha, drawnAlpha = -1f, drawnScale = -1f;
    Bitmap face; Point at, drawnAt; bool redraw;
    int lastTop;
    public float AlertScale = 1f;
    public bool On = true;
    int bgPct = 95; float px = 50f, py = 8f;
    DateTime testUntil = DateTime.MinValue;
    string saidSet = "";
    public Action<string> Log;
    public Func<Rectangle> Avoid;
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
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80 | 0x8; return cp; }
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (Environment.GetEnvironmentVariable("SPOONER_OVERLAY_CAPTURE") != "1") Native.SetWindowDisplayAffinity(Handle, 0x11);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; }
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }
        base.WndProc(ref m);
    }

    static readonly Dictionary<string, Color> Tier = new Dictionary<string, Color> {
        { "legendary", Color.FromArgb(255, 216, 77) }, { "epic", Color.FromArgb(199, 146, 255) }, { "rare", Color.FromArgb(111, 184, 255) },
        { "uncommon", Color.FromArgb(69, 226, 155) }, { "common", Color.FromArgb(169, 188, 199) }, { "signal", Color.FromArgb(255, 182, 63) },
        { "ok", Color.FromArgb(69, 226, 155) }, { "warn", Color.FromArgb(255, 182, 63) }, { "no", Color.FromArgb(255, 76, 95) } };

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
    public void Seen(Rectangle number)
    {
        until = DateTime.Now.AddSeconds(2.5);
        var scr = Screen.FromRectangle(number).Bounds;
        if (scr != screen) { screen = scr; redraw = true; }
    }
    public void Gone() { until = DateTime.Now; }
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
    public void Test()
    {
        Say(9555, "Stileron", "3 ROCKS \u00b7 LEGENDARY", "legendary");
        var scr = Screen.FromHandle(Native.GetForegroundWindow()).Bounds;
        if (scr != screen) { screen = scr; redraw = true; }
        until = testUntil = DateTime.Now.AddSeconds(6);
    }
    public void Clear() { title = ""; until = DateTime.Now; }
    public Rectangle Rect { get { return Visible && face != null && alpha > 0f ? new Rectangle(at, face.Size) : Rectangle.Empty; } }

    void Step()
    {
        if (testUntil != DateTime.MinValue && DateTime.Now >= testUntil) { testUntil = DateTime.MinValue; title = ""; }
        bool show = On && title != "" && DateTime.Now < until && !screen.IsEmpty;
        alpha = show ? Math.Min(1f, alpha + 0.34f) : Math.Max(0f, alpha - 0.12f);
        if (alpha <= 0f) { if (Visible) { Hide(); drawnAlpha = -1f; } return; }
        float s = Math.Max(0.8f, Math.Min(2.5f, screen.Height / 1080f)) * AlertScale;
        if (face == null || redraw || s != drawnScale) { Render(s); redraw = false; drawnScale = s; drawnAt = new Point(int.MinValue, 0); }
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
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
        }
    }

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
                    using (var fill = new SolidBrush(Color.FromArgb((int)(bgPct * 2.55f), 9, 20, 27))) g.FillPath(fill, path);
                    var clip = g.Clip; g.SetClip(path);
                    using (var stripe = new SolidBrush(acc)) g.FillRectangle(stripe, box.Left, box.Top, 7 * s, box.Height);
                    g.Clip = clip;
                    using (var pen = new Pen(Color.FromArgb(230, acc), 1.6f * s)) g.DrawPath(pen, path);
                }
                var one = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
                using (var cHead = new SolidBrush(Color.FromArgb(143, 190, 205))) GameOverlay.Ink(g, hh, fHead, cHead, new RectangleF(padX, padT, w - padX, 18 * s), one);
                using (var cName = new SolidBrush(Color.FromArgb(246, 250, 252))) GameOverlay.Ink(g, title, fName, cName, new RectangleF(padX - 1 * s, yName, w - padX, 34 * s), one);
                if (sub != "") using (var cSub = new SolidBrush(acc)) GameOverlay.Ink(g, st, fSub, cSub, new RectangleF(padX, ySub, w - padX, 18 * s), one);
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
            Native.UpdateLayeredWindow(Handle, scr, ref dst, ref size, mem, ref src, 0, ref blend, 2);
        }
        finally
        {
            if (old != IntPtr.Zero) Native.SelectObject(mem, old);
            if (hb != IntPtr.Zero) Native.DeleteObject(hb);
            Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, scr);
        }
    }
}

sealed class HeadingFeed
{
    readonly Func<string> url; readonly object gate = new object(); readonly Stopwatch clock = Stopwatch.StartNew(); long wanted = -100000; bool running; double val = double.NaN; long at = -100000; int seq;
    public HeadingFeed(Func<string> url) { this.url = url; }
    public void Want()
    {
        lock (gate) { wanted = clock.ElapsedMilliseconds; if (running) return; running = true; }
        new System.Threading.Thread(Run) { IsBackground = true, Name = "heading" }.Start();
    }
    bool Wanted { get { lock (gate) return clock.ElapsedMilliseconds - wanted < 5000; } }
    public bool Get(ref int seen, out float h, out float age) { lock (gate) { bool fresh = seq != seen; seen = seq; h = (float)val; age = (clock.ElapsedMilliseconds - at) / 1000f; return fresh && !double.IsNaN(val); } }
    void Run()
    {
        while (true)
        {
            int wait = 1000;
            try
            {
                var rq = (HttpWebRequest)WebRequest.Create(url()); rq.Proxy = null; rq.Timeout = 3000; rq.ReadWriteTimeout = 6000; rq.ConnectionGroupName = "heading"; rq.KeepAlive = false;
                using (var rs = rq.GetResponse()) using (var sr = new StreamReader(rs.GetResponseStream()))
                {
                    try { string l; while (Wanted && (l = sr.ReadLine()) != null) { if (!l.StartsWith("data: ")) continue; double v; bool ok = double.TryParse(l.Substring(6), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v); lock (gate) { val = ok ? v : double.NaN; at = clock.ElapsedMilliseconds; seq++; } } }
                    finally { rq.Abort(); }
                }
            }
            catch (WebException e) { var r = e.Response as HttpWebResponse; if (r != null) { wait = 15000; r.Close(); } }
            catch { }
            lock (gate) { val = double.NaN; if (clock.ElapsedMilliseconds - wanted >= 5000) { running = false; return; } }
            System.Threading.Thread.Sleep(wait);
        }
    }
}

sealed class GuideLabel : Form
{
    public HeadingFeed Feed; int feedSeen; long fedAt = -100000, sampAt = -100000, stepAt; float rate; readonly Stopwatch clock = Stopwatch.StartNew(); Bitmap back; string backKey = "";
    string head = "", title = "", sub = ""; float turn = float.NaN, hdg = float.NaN, want, shown = float.NaN;
    DateTime until = DateTime.MinValue; int gameSeen = Environment.TickCount - 100000, lastTop; IntPtr lastGame = IntPtr.Zero;
    float alpha, drawnAlpha = -1f, drawnScale = -1f; bool redraw; Bitmap face; Point at, drawnAt;
    const int WIDE = 480; public float BannerScale = 1f; public bool On = true; public Func<Rectangle[]> Avoid;
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 60 };
    static readonly Color Amber = Color.FromArgb(255, 194, 74);
    public GuideLabel()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Bounds = new Rectangle(-32000, -32000, 10, 10);
        tick.Tick += delegate { Step(); }; tick.Start();
    }
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80 | 0x8; return cp; } }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (Environment.GetEnvironmentVariable("SPOONER_OVERLAY_CAPTURE") != "1") Native.SetWindowDisplayAffinity(Handle, 0x11); }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; }
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }
        base.WndProc(ref m);
    }
    static string Cut(string s, int n) { s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); return s.Length > n ? s.Substring(0, n - 1).TrimEnd() + "\u2026" : s; }
    public void Say(string json)
    {
        Dictionary<string, object> d; object o;
        try { d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); } catch { return; }
        if (d.TryGetValue("off", out o)) { until = DateTime.MinValue; return; }
        Func<string, string> f = k => d.TryGetValue(k, out o) && o != null ? o.ToString() : "";
        string h = Cut(f("head"), 44), t = Cut(f("title"), 44), s = Cut(f("sub"), 64); double v; float a = float.NaN;
        if (d.TryGetValue("turn", out o) && o != null && double.TryParse(Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) a = (float)v;
        if (h != head || t != title || s != sub || !a.Equals(turn)) { head = h; title = t; sub = s; turn = a; redraw = true; }
        float nh = Num(d, "hdg"); want = Num(d, "want"); if (float.IsNaN(nh) != float.IsNaN(hdg)) { redraw = true; shown = nh; rate = 0f; }
        if (float.IsNaN(nh)) hdg = nh; else if (clock.ElapsedMilliseconds - fedAt > 400) Sample(nh);
        until = DateTime.Now.AddSeconds(9);
    }
    public static float Num(Dictionary<string, object> d, string k)
    {
        object o; double v; if (!d.TryGetValue(k, out o) || o == null) return float.NaN; var c = System.Globalization.CultureInfo.InvariantCulture;
        return double.TryParse(Convert.ToString(o, c), System.Globalization.NumberStyles.Float, c, out v) ? (float)v : float.NaN;
    }
    void Move()
    {
        long ms = clock.ElapsedMilliseconds; float dt = Math.Max(0.001f, Math.Min(0.1f, (ms - stepAt) / 1000f)); stepAt = ms; bool comp = !float.IsNaN(hdg);
        int every = comp ? 15 : 60; if (tick.Interval != every) tick.Interval = every;
        if (comp)
        {
            if (Feed != null) { float h, age; Feed.Want(); if (Feed.Get(ref feedSeen, out h, out age)) { fedAt = ms; Sample(h); } }
            float to = hdg + rate * Math.Min(0.1f, (ms - sampAt) / 1000f + 0.03f), gap = float.IsNaN(shown) ? 0f : Round180(to - shown);
            if (float.IsNaN(shown) || Math.Abs(gap) > 90f) { shown = hdg; redraw = true; } else if (Math.Abs(gap) > 0.04f) { shown += gap * (1f - (float)Math.Exp(-dt / 0.03f)); redraw = true; }
        }
    }
    void Sample(float h)
    {
        long now = clock.ElapsedMilliseconds; float dt = (now - sampAt) / 1000f, r = float.IsNaN(hdg) || dt > 0.5f ? 0f : dt < 0.02f ? rate : Round180(h - hdg) / dt; if (Math.Abs(r) > 400f) r = 0f;
        rate = Math.Abs(r) < Math.Abs(rate) || r * rate < 0f ? r : rate + (r - rate) * 0.6f; hdg = h; sampAt = now;
    }
    static float Round180(float a) { a = (a % 360f + 540f) % 360f - 180f; return a; }
    void Step()
    {
        bool live = On && title != "" && DateTime.Now < until;
        if (live && Environment.TickCount - gameSeen >= 60 && (GameOverlay.AnyWindow || Keys.GameInFront() != null)) { gameSeen = Environment.TickCount; lastGame = Native.GetForegroundWindow(); }
        bool show = live && Environment.TickCount - gameSeen < 700;
        float fade = tick.Interval / 60f; alpha = show ? Math.Min(1f, alpha + 0.25f * fade) : Math.Max(0f, alpha - 0.15f * fade);
        if (alpha <= 0f) { if (Visible) { Hide(); drawnAlpha = -1f; } if (tick.Interval != 60) tick.Interval = 60; return; }
        Move();
        Rectangle scr = Screen.FromHandle(lastGame).Bounds; float s = Math.Max(0.8f, Math.Min(2.5f, scr.Height / 1080f)) * BannerScale;
        if (face == null || redraw || s != drawnScale) { Render(s); redraw = false; drawnScale = s; drawnAt = new Point(int.MinValue, 0); }
        int x = scr.Left + (scr.Width - face.Width) / 2, y = scr.Top + (int)(36 * s);
        if (Avoid != null) foreach (var r in Avoid()) if (!r.IsEmpty && r.IntersectsWith(new Rectangle(x, y, face.Width, face.Height))) y = r.Bottom + (int)(10 * s);
        at = new Point(x, y);
        if (at != drawnAt || Math.Abs(alpha - drawnAlpha) > 0.01f) { drawnAt = at; Push(); }
        bool first = !Visible;
        if (first) Native.ShowWindow(Handle, 4);
        if (first || Environment.TickCount - lastTop > 5000) { lastTop = Environment.TickCount; Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | (first ? 0u : 0x0200u)); }
    }
    void Render(float s)
    {
        using (var fHead = new Font(GameOverlay.Cond(), 13f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fName = new Font(GameOverlay.Cond(), 26f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fSub = new Font(GameOverlay.Cond(), 18f * s, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            string hh = GameOverlay.Spaced(head); SizeF a, b, c;
            using (var probe = new Bitmap(1, 1)) using (var pg = Graphics.FromImage(probe))
            { pg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; a = pg.MeasureString(hh, fHead); b = pg.MeasureString(title, fName); c = pg.MeasureString(sub, fSub); }
            float tx = 88 * s, room = (WIDE - 88 - 18) * s; bool comp = !float.IsNaN(hdg) && !float.IsNaN(shown); int w = (int)(WIDE * s), h = (int)(140 * s), top = (int)((comp ? 42 : 21) * s);
            Func<float, float> fit = x => x <= room ? 1f : Math.Max(0.62f, (float)Math.Floor(room / x * 50f) / 50f); float ka = fit(a.Width), kb = fit(b.Width), kc = fit(c.Width);
            string key = head + "\n" + title + "\n" + sub + "\n" + s + comp; if (back == null || key != backKey)
            {
            backKey = key; if (back != null) back.Dispose(); back = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(back))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; g.Clear(Color.Transparent);
                float r = 10 * s, d = r * 2, p2 = 2 * s; var box = new RectangleF(p2, p2, w - 2 * p2, h - 2 * p2);
                using (var path = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    path.AddArc(box.Left, box.Top, d, d, 180, 90); path.AddArc(box.Right - d, box.Top, d, d, 270, 90); path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90); path.AddArc(box.Left, box.Bottom - d, d, d, 90, 90); path.CloseFigure();
                    using (var fill = new SolidBrush(Color.FromArgb(225, 9, 20, 27))) g.FillPath(fill, path);
                    using (var pen = new Pen(Color.FromArgb(120, Amber), 1.4f * s)) g.DrawPath(pen, path);
                }
                g.TranslateTransform(0, top);
                var one = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
                using (var f1 = new Font(GameOverlay.Cond(), 13f * s * ka, FontStyle.Bold, GraphicsUnit.Pixel)) using (var f2 = new Font(GameOverlay.Cond(), 26f * s * kb, FontStyle.Bold, GraphicsUnit.Pixel)) using (var f3 = new Font(GameOverlay.Cond(), 18f * s * kc, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                using (var q = new SolidBrush(Amber)) GameOverlay.Ink(g, hh, f1, q, new RectangleF(tx, 13 * s, w - tx - 10 * s, 18 * s), one);
                using (var q = new SolidBrush(Color.FromArgb(246, 250, 252))) GameOverlay.Ink(g, title, f2, q, new RectangleF(tx - 1 * s, (30 + 14 * (1f - kb)) * s, w - tx - 8 * s, 32 * s), one);
                using (var q = new SolidBrush(Color.FromArgb(205, 225, 233))) GameOverlay.Ink(g, sub, f3, q, new RectangleF(tx, (62 + 9 * (1f - kc)) * s, w - tx - 8 * s, 24 * s), one);
                }
            }
            }
            if (face == null || face.Width != w || face.Height != h) { if (face != null) face.Dispose(); face = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb); }
            using (var g = Graphics.FromImage(face))
            {
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy; g.DrawImage(back, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel); g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceOver;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                if (comp) Compass(g, w, s); g.TranslateTransform(0, top);
                float cx = 46 * s, cy = 49 * s, R = 27 * s, turn1 = comp && !float.IsNaN(turn) && !float.IsNaN(want) ? Round180(want - shown) : turn;
                using (var ring = new Pen(Color.FromArgb(110, Amber), 1.6f * s)) g.DrawEllipse(ring, cx - R, cy - R, R * 2, R * 2);
                g.TranslateTransform(cx, cy);
                using (var fill = new SolidBrush(Amber))
                {
                    if (float.IsNaN(turn1)) g.FillPolygon(fill, new[] { new PointF(0, -15 * s), new PointF(11 * s, 0), new PointF(0, 15 * s), new PointF(-11 * s, 0) });
                    else { g.RotateTransform(turn1); g.FillPolygon(fill, new[] { new PointF(0, -20 * s), new PointF(13 * s, 13 * s), new PointF(0, 6 * s), new PointF(-13 * s, 13 * s) }); }
                }
            }
        }
    }
    void Compass(Graphics g, int w, float s)
    {
        float l = 14 * s, r = w - 14 * s, mid = w / 2f, k = (r - l) / 120f, y = 38 * s; var st = g.Save(); g.SetClip(new RectangleF(l, 4 * s, r - l, 36 * s));
        using (var f1 = new Font(GameOverlay.Cond(), 16f * s, FontStyle.Bold, GraphicsUnit.Pixel)) using (var f2 = new Font(GameOverlay.Cond(), 12f * s, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var c = new StringFormat { Alignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            for (int d = (int)Math.Ceiling((shown - 60) / 5) * 5; d <= shown + 60; d += 5)
            {
                float x = mid + (d - shown) * k; int q = (d % 360 + 360) % 360; bool big = q % 45 == 0, some = q % 15 == 0; int al = (int)(255 * Math.Max(0.12f, 1f - Math.Abs(d - shown) / 62f));
                using (var b = new SolidBrush(Color.FromArgb(al, big ? Color.FromArgb(232, 246, 251) : Color.FromArgb(127, 166, 181))))
                {
                    float hh = (big ? 10 : some ? 8 : 4) * s; g.FillRectangle(b, x - (big ? 1f : 0.5f) * s, y - hh, (big ? 2f : 1f) * s, hh);
                    if (some) GameOverlay.Ink(g, big ? new[] { "N", "NE", "E", "SE", "S", "SW", "W", "NW" }[q / 45] : q.ToString("000"), big ? f1 : f2, b, x, (big ? 7f : 10f) * s, c);
                }
            }
        g.Restore(st);
        if (!float.IsNaN(want))
            using (var a = new SolidBrush(Amber))
            {
                float t = Round180(want - shown), x = Math.Max(l + 6 * s, Math.Min(r - 6 * s, mid + t * k));
                if (Math.Abs(t) > 58) { float z = Math.Sign(t); g.FillPolygon(a, new[] { new PointF(x + 8 * s * z, 24 * s), new PointF(x - 5 * s * z, 16 * s), new PointF(x - 5 * s * z, 32 * s) }); }
                else g.FillPolygon(a, new[] { new PointF(x, y + 1 * s), new PointF(x - 7 * s, y - 9 * s), new PointF(x, y - 19 * s), new PointF(x + 7 * s, y - 9 * s) });
            }
        using (var b = new SolidBrush(Color.FromArgb(232, 246, 251))) g.FillRectangle(b, mid - 1 * s, 4 * s, 2 * s, 7 * s);
        using (var p = new Pen(Color.FromArgb(60, Amber), 1f * s)) g.DrawLine(p, l, 43 * s, r, 43 * s);
    }
    public Bitmap Picture(float s) { shown = hdg; Render(s); return face; }
    void Push()
    {
        var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = (byte)(alpha * 255), AlphaFormat = 1 };
        var dst = new Native.POINT { X = at.X, Y = at.Y }; var size = new Native.SIZE { cx = face.Width, cy = face.Height }; var src = new Native.POINT { X = 0, Y = 0 };
        drawnAlpha = alpha; IntPtr scr = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(scr), hb = IntPtr.Zero, old = IntPtr.Zero;
        try { hb = face.GetHbitmap(Color.FromArgb(0)); old = Native.SelectObject(mem, hb); Native.UpdateLayeredWindow(Handle, scr, ref dst, ref size, mem, ref src, 0, ref blend, 2); }
        finally { if (old != IntPtr.Zero) Native.SelectObject(mem, old); if (hb != IntPtr.Zero) Native.DeleteObject(hb); Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, scr); }
    }
}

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
    public int Changes;

    public StickReader(Action<string> log) { this.log = log; CreateHandle(new CreateParams()); }

    public void Listen(bool want)
    {
        if (want == on) return;
        on = want;
        var list = new RAWINPUTDEVICE[3];
        ushort[] kinds = { 4, 5, 8 };
        for (int i = 0; i < 3; i++) list[i] = new RAWINPUTDEVICE { page = 1, usage = kinds[i], flags = want ? 0x100 : 0x1, target = want ? Handle : IntPtr.Zero };
        if (!RegisterRawInputDevices(list, 3, Marshal.SizeOf(typeof(RAWINPUTDEVICE)))) log("stick inputs: could not " + (want ? "listen to" : "stop listening to") + " the sticks (" + Marshal.GetLastWin32Error() + ")");
        if (!want) foreach (var d in devs.Values) if (d != null) d.reports.Clear();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x00FF) { try { Take(m.LParam); } catch { } }
        base.WndProc(ref m);
    }
    void Take(IntPtr h)
    {
        int hdr = IntPtr.Size == 8 ? 24 : 16, size = 0;
        GetRawInputData(h, 0x10000003, IntPtr.Zero, ref size, hdr);
        if (size <= 0) return;
        if (size > bufSize) { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); buf = Marshal.AllocHGlobal(size); bufSize = size; }
        if (GetRawInputData(h, 0x10000003, buf, ref size, hdr) != size || Marshal.ReadInt32(buf) != 2) return;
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
            int n = 0; GetRawInputDeviceInfo(h, 0x20000007, IntPtr.Zero, ref n);
            IntPtr nb = Marshal.AllocHGlobal(n * 2 + 2);
            try { GetRawInputDeviceInfo(h, 0x20000007, nb, ref n); d.name = Marshal.PtrToStringUni(nb) ?? ""; } finally { Marshal.FreeHGlobal(nb); }
            var pm = System.Text.RegularExpressions.Regex.Match(d.name, "PID_([0-9A-F]{4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            d.pid = pm.Success ? pm.Groups[1].Value.ToLowerInvariant() : "";
            int ps = 0; GetRawInputDeviceInfo(h, 0x20000005, IntPtr.Zero, ref ps);
            if (ps <= 0) return null;
            d.pp = Marshal.AllocHGlobal(ps); GetRawInputDeviceInfo(h, 0x20000005, d.pp, ref ps);
            var caps = new byte[64]; HidP_GetCaps(d.pp, caps);
            ushort nv = BitConverter.ToUInt16(caps, 48);
            if (nv > 0)
            {
                var vc = new byte[72 * nv]; ushort len = nv;
                if (HidP_GetValueCaps(0, vc, ref len, d.pp) == OK)
                    for (int i = 0; i < len; i++)
                    {
                        int o = i * 72;
                        if (BitConverter.ToUInt16(vc, o) != 1) continue;
                        if (vc[o + 2] != 0) d.ids = true;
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

sealed class InputStrip : Form
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    class Src { public string d = ""; public int u, n, b; public float s = 1, c; }
    class Hold { public float v = 1; public int[] k = new int[0]; public Src btn; }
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
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80 | 0x8; return cp; }
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; }
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }
        base.WndProc(ref m);
    }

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
    DateTime liveUntil = DateTime.MinValue; string liveSaid = ""; int liveAt; bool liveFront; int liveChecked;
    public void Live() { liveUntil = DateTime.Now.AddSeconds(10); }
    bool Feeding()
    {
        if (DateTime.Now >= liveUntil || !Seated || roles.Count == 0) return false;
        if (Environment.TickCount - liveChecked > 500) { liveChecked = Environment.TickCount; liveFront = Keys.GameInFront() != null; }
        return liveFront;
    }
    void SendLive(bool feed)
    {
        string[] names = { "pitch", "yaw", "roll", "lat", "vert", "lon" }, keys = { "p", "y", "r", "x", "u", "f" }; var sb = new System.Text.StringBuilder("{\"type\":\"inputs-now\""); bool any = false;
        for (int i = 0; i < 6; i++) { double v = feed ? Get(names[i]) : 0; if (double.IsNaN(v) || Math.Abs(v) < 0.04) v = 0; if (v != 0) any = true; sb.Append(",\"" + keys[i] + "\":" + v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)); }
        string s = sb.Append("}").ToString(); if (s == liveSaid && (!any || Environment.TickCount - liveAt < 500)) return;
        liveSaid = s; liveAt = Environment.TickCount; reply(s);
    }
    public void Test() { testUntil = DateTime.Now.AddSeconds(10); dirty = true; }
    public void Calibrate() { calAt = DateTime.Now.AddMilliseconds(1500); sticks.Listen(true); }
    void FinishCalibrate()
    {
        calAt = DateTime.MinValue;
        var parts = new List<string>(); var seen = new HashSet<string>();
        foreach (var r in roles.Values)
            foreach (var a in r.ax)
            {
                string key = a.d + ":" + a.u + ":" + a.n; if (!seen.Add(key)) continue;
                double raw = sticks.Value(a.d, a.u, a.n); if (double.IsNaN(raw) || Math.Abs(raw) > 0.5) continue;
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

    public static bool ClickedSince() { bool a = (GetAsyncKeyState(1) & 0x8001) != 0, b = (GetAsyncKeyState(2) & 0x8001) != 0; return a || b; }
    static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
    bool Held(Hold h)
    {
        if (h.btn != null) return sticks.Button(h.btn.d, h.btn.b);
        foreach (int k in h.k) if (!Down(k)) return false;
        return h.k.Length > 0;
    }
    static double Cal(double v, float c) { return v >= c ? (c >= 1 ? 0 : (v - c) / (1 - c)) : (c <= -1 ? 0 : (v - c) / (1 + c)); }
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
    int KeySig()
    {
        int sig = 17;
        foreach (var r in roles.Values) foreach (var h in r.hold) if (h.btn == null) sig = sig * 31 + (Held(h) ? 1 : 0);
        return sig;
    }

    IntPtr Game(bool test)
    {
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == Handle) return IntPtr.Zero;
        if (test || GameOverlay.AnyWindow) return fg;
        if (fg != fgSeen || Environment.TickCount - fgChecked > 500) { fgSeen = fg; fgChecked = Environment.TickCount; fgIsGame = Keys.GameInFront() != null; }
        if (!fgIsGame) return IntPtr.Zero;
        int st;
        if (Native.SHQueryUserNotificationState(out st) == 0 && st == 3) return IntPtr.Zero;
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
        bool feed = Feeding(); sticks.Listen(show || feed || calAt != DateTime.MinValue); if (feed || liveSaid != "") SendLive(feed); if (!feed) liveSaid = "";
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

    const float BASE = 1.25f;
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
                    float mid = yBox + BOX / 2, yb = roll && boost ? mid - MGAP / 2 - MIDH : mid - MIDH / 2;
                    if (boost) DrawBoost(g, Lit("boost"), x, yb, MIDW, MIDH, fIn, centre);
                    if (roll) DrawHBar(g, "ROLL", Get("roll"), x, boost ? mid + MGAP / 2 : yb, MIDW, MIDH, fIn, centre);
                    x += MIDW + GAP; continue;
                }
                bool isStrafe = c == "strafe";
                double vx = isStrafe ? Get("lat") : Get("yaw"), vy = isStrafe ? Get("lon") : -Get("pitch");
                DrawBox(g, c, vx, vy, x, yBox, fillA);
                Label(g, isStrafe ? "STRAFE" : Has("pitch") && Has("yaw") ? "PITCH · YAW" : Has("pitch") ? "PITCH" : "YAW", fLab, x, yBox + BOX, BOX, centre);
                x += BOX + GAP;
            }
        }
    }
    static void Label(Graphics g, string t, Font f, float x, float y, float w, StringFormat centre)
    {
        using (var lb = new SolidBrush(Muted)) GameOverlay.Ink(g, GameOverlay.Spaced(t), f, lb, new RectangleF(x - 10, y + 2, w + 20, LAB), centre);
    }

    void DrawBox(Graphics g, string key, double vx, double vy, float x, float y, int fillA)
    {
        bool missing = double.IsNaN(vx) && double.IsNaN(vy);
        float dx = double.IsNaN(vx) ? 0 : (float)vx, dy = double.IsNaN(vy) ? 0 : (float)vy;
        using (var b = new SolidBrush(Color.FromArgb(Math.Max(110, fillA), 5, 12, 19))) g.FillRectangle(b, x, y, BOX, BOX);
        using (var pen = new Pen(Color.FromArgb(40, Cyan), 1)) { g.DrawLine(pen, x + BOX / 2, y, x + BOX / 2, y + BOX); g.DrawLine(pen, x, y + BOX / 2, x + BOX, y + BOX / 2); }
        using (var pen = new Pen(Color.FromArgb(90, Cyan), 1) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) g.DrawEllipse(pen, x + BOX / 2 - 8, y + BOX / 2 - 8, 16, 16);
        using (var pen = new Pen(Color.FromArgb(115, Cyan), 1)) g.DrawRectangle(pen, x, y, BOX, BOX);
        Action<bool, float, float, float, float> edge = (lit, x1, y1, x2, y2) => { if (lit) using (var pen = new Pen(Bright, 2.5f)) g.DrawLine(pen, x1, y1, x2, y2); };
        edge(dy > 0.95f, x, y, x + BOX, y); edge(dy < -0.95f, x, y + BOX, x + BOX, y + BOX);
        edge(dx < -0.95f, x, y, x, y + BOX); edge(dx > 0.95f, x + BOX, y, x + BOX, y + BOX);
        float r = BOX / 2 * 0.88f, cx = x + BOX / 2 + dx * r, cy = y + BOX / 2 - dy * r;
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
        float f = double.IsNaN(v) ? 0 : (float)v;
        using (var b = new SolidBrush(Color.FromArgb(Math.Max(110, fillA), 5, 12, 19))) g.FillRectangle(b, x, y, BAR, BOX);
        using (var pen = new Pen(Color.FromArgb(105, Cyan), 1)) g.DrawRectangle(pen, x, y, BAR, BOX);
        using (var pen = new Pen(Color.FromArgb(130, Cyan), 1)) g.DrawLine(pen, x - 3, y + BOX / 2, x + BAR + 3, y + BOX / 2);
        float h = Math.Abs(f) * (BOX / 2 - 2);
        using (var b = new SolidBrush(Math.Abs(f) > 0.95f ? Bright : Cyan)) g.FillRectangle(b, x + 2, f >= 0 ? y + BOX / 2 - h : y + BOX / 2, BAR - 4, h);
    }
    void DrawHBar(Graphics g, string name, double v, float x, float y, float w, float TOP, Font f, StringFormat centre)
    {
        float fv = double.IsNaN(v) ? 0 : (float)v;
        using (var b = new SolidBrush(Color.FromArgb(150, 5, 12, 19))) g.FillRectangle(b, x, y, w, TOP);
        float fw = Math.Abs(fv) * (w / 2 - 2);
        using (var b = new SolidBrush(Color.FromArgb(Math.Abs(fv) > 0.95f ? 255 : 200, Math.Abs(fv) > 0.95f ? Bright : Cyan))) g.FillRectangle(b, fv >= 0 ? x + w / 2 : x + w / 2 - fw, y + 2, fw, TOP - 4);
        using (var pen = new Pen(Color.FromArgb(105, Cyan), 1)) g.DrawRectangle(pen, x, y, w, TOP);
        using (var pen = new Pen(Color.FromArgb(130, Cyan), 1)) g.DrawLine(pen, x + w / 2, y - 2, x + w / 2, y + TOP + 2);
        using (var t = new SolidBrush(Color.FromArgb(230, 234, 246, 251))) GameOverlay.Ink(g, GameOverlay.Spaced(name), f, t, new RectangleF(x, y + 1, w, TOP), centre);
    }
    static void DrawBoost(Graphics g, bool held, float x, float y, float w, float TOP, Font f, StringFormat centre)
    {
        var r = new RectangleF(x, y, w, TOP);
        using (var path = Round(r, 3))
        {
            if (held) using (var b = new SolidBrush(Amber)) g.FillPath(b, path);
            using (var pen = new Pen(Color.FromArgb(held ? 255 : 90, Amber), 1)) g.DrawPath(pen, path);
        }
        using (var t = new SolidBrush(held ? Color.FromArgb(4, 18, 27) : Color.FromArgb(150, Amber))) GameOverlay.Ink(g, GameOverlay.Spaced("BOOST"), f, t, new RectangleF(x, y + 1, w, TOP), centre);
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
        try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
        catch { try { Native.SetProcessDpiAwareness(2); } catch { } }
        bool first;
        string me = Path.GetDirectoryName(Path.GetDirectoryName(Application.ExecutablePath)) ?? "";
        var one = new Mutex(true, "SpoonerSystems_" + me.Replace('\\', '_').Replace(':', '_').Replace(' ', '_'), out first);
        if (!first) return;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ApplicationExit += delegate { DashForm.FreeCursor(); };
        AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { Crash("the app stopped", e.ExceptionObject); DashForm.FreeCursor(); };
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { Crash("an error the app carried on from", e.Exception); };
        Application.Run(new DashForm());
        GC.KeepAlive(one);
    }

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
    public string monitor = "";
    public bool hideFromCapture = true;
    public string python = "";
    public bool devTools = false;
    public int port = 7820;
    public string name = "Spooner Systems";
    public string mode = "edge";
    public int winX = 0, winY = 0, winW = 0, winH = 0;
    public bool pinned = false;
    public bool overlay = true;
    public string overlaySize = "m";
    public bool spot = false;
    public bool filled = false;
    public bool scan = false;
    public string bind = "";
    public string wide = "";
    public string tall = "";
}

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
        Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int c = Math.Max(8, Math.Min(26, Math.Min(Width, Height) / 4)), x = Width / 2, y = Height / 2;
        using (var p = new Pen(Color.FromArgb(4, 8, 13), Math.Max(2, c / 5))) { e.Graphics.DrawLine(p, x - c, y, x + c, y); e.Graphics.DrawLine(p, x, y - c, x, y + c); }
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x8; return p; } }
}

class DashForm : Form
{
    const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x00000080;
    const int WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3;
    const int WM_POINTERACTIVATE = 0x024B, PA_NOACTIVATE = 3;
    const int WM_DISPLAYCHANGE = 0x007E, WM_DPICHANGED = 0x02E0;
    const int MIN_W = 960, MIN_H = 540, MAX_W = 2560, MAX_H = 1080;
    const double A_MIN = 16.0 / 9, A_MAX = 32.0 / 9;
    const int T_MIN_W = 400, T_MIN_H = 720, T_MAX_W = 1080, T_MAX_H = 4000;
    static Size MinSize(bool tall) { return new Size(FREE_MIN, FREE_MIN); }
    const int FREE_MIN = 400;
    bool windowed;
    bool Windowed { get { return windowed; } }
    static bool HasWideScreen()
    {
        foreach (var s in Screen.AllScreens) if (IsWide(s)) return true;
        return false;
    }

    readonly string root, data, settingsPath, logPath;
    Settings cfg = new Settings();
    CoreWebView2Environment env;
    CoreWebView2Controller ctl;
    CoreWebView2CompositionController comp;
    CoreWebView2 core;
    IDCompositionDevice dcomp; IDCompositionTarget dtarget; object dvisual;
    bool tracking;
    bool locked;
    bool fenced; Native.RECT fence;
    System.Windows.Forms.Timer lockTimer;
    NotifyIcon tray;
    Process server;
    System.Windows.Forms.Timer keeper;

    readonly string solo = "";
    readonly DashForm owner;
    readonly Dictionary<string, DashForm> pops = new Dictionary<string, DashForm>();
    bool closingSolo;
    bool Solo { get { return solo.Length > 0; } }
    static readonly string[] TABS = { "suit", "flight", "ground", "mfd", "fleet", "map", "org", "keys", "mining", "bp", "custom", "server", "cargo", "trade", "hangar", "salvage", "deck" };
    static bool IsOrgWin(string s) { return s != null && s.StartsWith("org:"); }
    static readonly System.Text.RegularExpressions.Regex PANEL_KEY = new System.Text.RegularExpressions.Regex("^(panel|mfd):[a-z0-9_]{1,20}$");
    static bool IsPanelWin(string s) { return s != null && PANEL_KEY.IsMatch(s); }
    static readonly System.Text.RegularExpressions.Regex GROUP_KEY = new System.Text.RegularExpressions.Regex("^group:[a-z0-9]{1,12}$");
    static bool IsGroupWin(string s) { return s != null && GROUP_KEY.IsMatch(s); }
    static bool CanJoin(string s) { return IsGroupWin(s) || (IsPanelWin(s) && !s.StartsWith("panel:bp_") && !s.StartsWith("panel:mn_")); }
    const double PANEL_MIN = 0.5, PANEL_MAX = 2.0;
    double natW, natH; bool natFree;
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
        root = Path.GetDirectoryName(Path.GetDirectoryName(Application.ExecutablePath));
        data = Path.Combine(root, "data");
        Directory.CreateDirectory(data);
        settingsPath = Path.Combine(data, "window.json");
        logPath = Path.Combine(data, "app.log");
        LoadSettings();
        if (Solo) LoadPop();
        try
        {
            string ver = "dev";
            try { ver = File.ReadAllText(Path.Combine(root, "VERSION")).Trim(); } catch { }
            var scr = new List<string>();
            foreach (var sc in Screen.AllScreens) scr.Add(sc.DeviceName.Replace(@"\\.\", "") + " " + sc.Bounds.Width + "x" + sc.Bounds.Height + "@" + sc.Bounds.X + "," + sc.Bounds.Y + (sc.Primary ? " primary" : ""));
            Log("version " + ver + ", mode " + cfg.mode + ", Windows " + Environment.OSVersion.Version + ", screens: " + string.Join(" | ", scr.ToArray()));
        }
        catch { }
        if (!Solo) livePort = cfg.port;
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

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Windowed ? WS_EX_NOACTIVATE | 0x00040000 : WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
            if (Windowed) cp.Style |= 0x00020000 | (IsPanelWin(solo) || IsGroupWin(solo) ? 0 : 0x00010000);
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0218 && !Solo) Power((long)m.WParam);
        if (tucked && m.Msg == 0x0112 && ((long)m.WParam & 0xFFF0) == 0xF060) { BeginInvoke((Action)Quit); m.Result = IntPtr.Zero; return; }
        if (Windowed)
        {
            if (m.Msg == 0x0084 && !locked)
            {
                Point c = PointToClient(new Point(Lo(m.LParam), Hi(m.LParam)));
                int e = 8, w = ClientSize.Width, h = ClientSize.Height;
                bool l = c.X < e, r = c.X >= w - e, t = c.Y < e, b = c.Y >= h - e;
                int hit = t && l ? 13 : t && r ? 14 : b && l ? 16 : b && r ? 17 : l ? 10 : r ? 11 : t ? 12 : b ? 15 : 0;
                if (hit != 0) { m.Result = new IntPtr(hit); return; }
            }
            if (m.Msg == 0x0214) { Sizing(m); m.Result = new IntPtr(1); return; }
            if (m.Msg == 0x0112 && ((long)m.WParam & 0xFFF0) == 0xF060) { BeginInvoke((Action)(Solo ? (Action)CloseSolo : Quit)); m.Result = IntPtr.Zero; return; }
            if (m.Msg == 0x0024)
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
            if (m.Msg == 0x0231) moveFrom = Bounds;
            if (m.Msg == 0x0216 && CanJoin(solo)) DropLook();
            if (m.Msg == 0x0232) { if (!DropDone()) Remember(); }
        }
        if (m.Msg == WM_MOUSEACTIVATE) { m.Result = new IntPtr(MA_NOACTIVATE); return; }
        if (m.Msg == WM_POINTERACTIVATE) { m.Result = new IntPtr(PA_NOACTIVATE); return; }
        if (comp != null)
        {
            if (m.Msg == 0x0020 && ((long)m.LParam & 0xFFFF) == 1)
            {
                Native.SetCursor(PageCursor()); m.Result = new IntPtr(1); return;
            }
            if ((m.Msg >= 0x0200 && m.Msg <= 0x020E) || m.Msg == 0x02A3)
            {
                ForwardMouse(m); m.Result = IntPtr.Zero; return;
            }
            if (m.Msg == 0x024C && touching) TouchEnded();
            if (m.Msg >= 0x0245 && m.Msg <= 0x024A && ForwardPointer(m)) { m.Result = IntPtr.Zero; return; }
        }
        base.WndProc(ref m);
        if (tucked && !tucking && m.Msg == 0x0005 && (long)m.WParam != 1) BeginInvoke((Action)delegate { Tuck(false); });
        if (m.Msg == WM_DISPLAYCHANGE || m.Msg == WM_DPICHANGED) { Place(); if (m.Msg == WM_DISPLAYCHANGE) TellHost(); }
    }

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

    const int SOLO_MIN_W = 400, SOLO_MIN_H = 260;
    void Sizing(Message m)
    {
        var r = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
        int edge = (int)m.WParam;
        if (IsPanelWin(solo) && natFree)
        {
            int fw = Math.Max(260, r.Right - r.Left), fh = Math.Max(180, r.Bottom - r.Top);
            if (edge == 1 || edge == 4 || edge == 7) r.Left = r.Right - fw; else r.Right = r.Left + fw;
            if (edge == 3 || edge == 4 || edge == 5) r.Top = r.Bottom - fh; else r.Bottom = r.Top + fh;
            Marshal.StructureToPtr(r, m.LParam, false);
            return;
        }
        if (IsPanelWin(solo) && natW > 0 && natH > 0)
        {
            double a = natW / natH, pw = r.Right - r.Left, ph = r.Bottom - r.Top;
            if (edge == 3 || edge == 6) pw = ph * a;
            pw = Clamp(pw, natW * PANEL_MIN, natW * PANEL_MAX);
            int pwi = (int)Math.Round(pw), phi = (int)Math.Round(pw / a);
            if (edge == 1 || edge == 4 || edge == 7) r.Left = r.Right - pwi; else r.Right = r.Left + pwi;
            if (edge == 3 || edge == 4 || edge == 5) r.Top = r.Bottom - phi; else r.Bottom = r.Top + phi;
            Marshal.StructureToPtr(r, m.LParam, false);
            return;
        }
        if (IsGroupWin(solo))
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
        if (Solo)
        {
            if (r.Right - r.Left < SOLO_MIN_W) { if (edge == 1 || edge == 4 || edge == 7) r.Left = r.Right - SOLO_MIN_W; else r.Right = r.Left + SOLO_MIN_W; }
            if (r.Bottom - r.Top < SOLO_MIN_H) { if (edge == 3 || edge == 4 || edge == 5) r.Top = r.Bottom - SOLO_MIN_H; else r.Bottom = r.Top + SOLO_MIN_H; }
            Marshal.StructureToPtr(r, m.LParam, false);
            return;
        }
        if (r.Right - r.Left < FREE_MIN) { if (edge == 1 || edge == 4 || edge == 7) r.Left = r.Right - FREE_MIN; else r.Right = r.Left + FREE_MIN; }
        if (r.Bottom - r.Top < FREE_MIN) { if (edge == 3 || edge == 4 || edge == 5) r.Top = r.Bottom - FREE_MIN; else r.Bottom = r.Top + FREE_MIN; }
        if (FREE_MIN > 0) { Marshal.StructureToPtr(r, m.LParam, false); return; }
        bool tall = Height > Width;
        double w = r.Right - r.Left, h = r.Bottom - r.Top, L = tall ? h : w, S = tall ? w : h;
        double lMin = tall ? T_MIN_H : MIN_W, lMax = tall ? T_MAX_H : MAX_W, sMin = tall ? T_MIN_W : MIN_H, sMax = tall ? T_MAX_W : MAX_H;
        if (tall ? edge == 1 || edge == 2 : edge == 3 || edge == 6)
        {
            S = Clamp(S, sMin, sMax);
            L = Clamp(Clamp(L, S * A_MIN, S * A_MAX), lMin, lMax);
            S = Clamp(S, L / A_MAX, L / A_MIN);
        }
        else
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

    void ToggleFill()
    {
        if (!Windowed || locked) return;
        fillReady = true;
        WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        Log(WindowState == FormWindowState.Maximized ? "window fills its screen" : "window back to its own size");
    }

    bool wasFilled, fillReady;
    void FillChanged()
    {
        if (!Windowed) return;
        bool filled = WindowState == FormWindowState.Maximized;
        bool top = cfg.pinned && !filled;
        if (TopMost != top) TopMost = top;
        if (filled != wasFilled) { wasFilled = filled; TellHost(); }
        if (fillReady && !Solo && cfg.filled != filled) { cfg.filled = filled; SaveSettings(); }
    }

    void Unfill()
    {
        if (!Windowed || WindowState != FormWindowState.Maximized) return;
        WindowState = FormWindowState.Normal;
        Log("window back to its own size (tray)");
    }

    void BeginMove()
    {
        if (!Windowed || locked) return;
        if (WindowState == FormWindowState.Maximized)
        {
            Native.POINT c0; Native.GetCursorPos(out c0);
            var t = new System.Windows.Forms.Timer { Interval = 15 };
            t.Tick += delegate
            {
                if ((Control.MouseButtons & MouseButtons.Left) == 0) { t.Stop(); t.Dispose(); return; }
                Native.POINT c; Native.GetCursorPos(out c);
                if (Math.Abs(c.X - c0.X) + Math.Abs(c.Y - c0.Y) < 8) return;
                t.Stop(); t.Dispose();
                double fx = Width > 0 ? (double)(c0.X - Left) / Width : 0.5;
                WindowState = FormWindowState.Normal;
                Location = new Point(c.X - (int)(Width * fx), c.Y - 20);
                Capture = false;
                Native.ReleaseMouse();
                Native.SendMessage(Handle, 0x00A1, new IntPtr(2), IntPtr.Zero);
            };
            t.Start();
            return;
        }
        Capture = false;
        Native.ReleaseMouse();
        Native.SendMessage(Handle, 0x00A1, new IntPtr(2), IntPtr.Zero);
    }

    void SetPin(bool on)
    {
        cfg.pinned = on; TopMost = on && WindowState != FormWindowState.Maximized; SaveSettings();
        Log(on ? "window kept on top" : "window no longer kept on top");
        TellHost();
    }

    void TellHost()
    {
        if (core == null) return;
        string mode = Windowed ? "window" : "edge";
        bool filled = Windowed && WindowState == FormWindowState.Maximized;
        try { core.PostWebMessageAsString("{\"type\":\"host\",\"mode\":\"" + mode + "\",\"pinned\":" + (cfg.pinned ? "true" : "false") + ",\"filled\":" + (filled ? "true" : "false") + ",\"mirror\":true,\"min\":true,\"browser\":true,\"copy\":true,\"overlay\":" + (cfg.overlay ? "true" : "false") + ",\"ovsize\":\"" + cfg.overlaySize + "\",\"inputs\":true,\"scanner\":true,\"rocks\":true,\"scanov\":true,\"shot\":true,\"spotter\":true,\"spot\":" + (cfg.spot ? "true" : "false") + ",\"scan\":" + ((Solo && owner != null ? owner.cfg.scan : cfg.scan) ? "true" : "false") + (Solo ? "" : "," + ScreensJson()) + "}"); } catch { }
        TellSee();
    }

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
            if (wantWin) cfg.winW = 0;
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

    void Shape(string v)
    {
        if (Solo || (v != "v" && v != "h")) return;
        bool filled = Windowed && WindowState == FormWindowState.Maximized;
        Screen on = Windowed ? Screen.FromControl(this) : Target();
        Rectangle cur = Windowed ? (filled ? on.WorkingArea : Bounds) : on.Bounds;
        if (v == "v")
        {
            if (cur.Height > cur.Width) return;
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
            int th = Math.Max(T_MIN_H, Math.Min(1600, (int)Math.Round(a.Height * 0.75))), w = fill ? a.Width : Math.Max(T_MIN_W, (int)Math.Round(th * 0.3125));
            Rectangle r = fill ? a : new Rectangle(a.Right - w - 12, a.Top + (a.Height - th) / 2, w, th);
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
            if (cur.Height <= cur.Width) return;
            string[] p = (cfg.wide ?? "").Split(',');
            int x, y, w, h;
            bool got = p.Length >= 7 && int.TryParse(p[0], out x) & int.TryParse(p[1], out y) & int.TryParse(p[2], out w) & int.TryParse(p[3], out h) && w > 100 && h > 50;
            if (got && p[5] == "edge")
            {
                Log("screen shape: horizontal - filling the screen again");
                if (!Windowed) SetScreen(p[6], "edge"); else { cfg.mode = "edge"; cfg.monitor = p[6]; SaveSettings(); Relaunch(); }
                return;
            }
            if (!Windowed) { SetScreen("", "edge"); return; }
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

    void Identify()
    {
        foreach (var s in Screen.AllScreens) { try { new ScreenNumber(ScreenNo(s), s).Show(); } catch { } }
    }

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
                var rq = (HttpWebRequest)WebRequest.Create(Svc + "api/mirror");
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
        if (m.Msg == 0x020A || m.Msg == 0x020E)
        {
            data = unchecked((uint)Hi(m.WParam));
            p = PointToClient(new Point(Lo(m.LParam), Hi(m.LParam)));
        }
        else if (m.Msg == 0x02A3) { p = Point.Empty; tracking = false; }
        else
        {
            if (m.Msg >= 0x020B && m.Msg <= 0x020D) data = (uint)Hi(m.WParam);
            p = new Point(Lo(m.LParam), Hi(m.LParam));
        }
        if (m.Msg == 0x0200 && !tracking)
        {
            var t = new Native.TRACKMOUSEEVENT();
            t.cbSize = (uint)Marshal.SizeOf(t); t.dwFlags = 0x2; t.hwnd = Handle;
            tracking = Native.TrackMouseEvent(ref t);
        }
        if (m.Msg == 0x0201 || m.Msg == 0x0204 || m.Msg == 0x0207) Capture = true;
        if (m.Msg == 0x0202 || m.Msg == 0x0205 || m.Msg == 0x0208) Capture = false;
        try { comp.SendMouseInput(kind, keys, data, p); } catch { }
    }

    bool ForwardPointer(Message m)
    {
        uint id = (uint)((long)m.WParam & 0xFFFF), type;
        if (!Native.GetPointerType(id, out type) || type != 2) return false;
        if (m.Msg == 0x0246)
        {
            touching = true; touchAt = Environment.TickCount; everTouched = true;
            string g = Keys.GameInFront();
            touchInGame = haveHome && g != null;
            if (touchInGame) Pin();
            else SayTouch(g);
        }
        else if (m.Msg == 0x0247) TouchEnded();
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

    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    int cornerCss = -1; bool rgnOn = false;
    void ApplyCorner()
    {
        if (!IsHandleCreated || cornerCss < 0) return;
        uint dpi = 96; try { dpi = GetDpiForWindow(Handle); } catch { }
        int r = (int)Math.Round(cornerCss * (dpi == 0 ? 96 : dpi) / 96.0);
        if (r <= 0 || WindowState == FormWindowState.Maximized) { if (rgnOn) { SetWindowRgn(Handle, IntPtr.Zero, true); rgnOn = false; } return; }
        SetWindowRgn(Handle, CreateRoundRectRgn(0, 0, Width + 1, Height + 1, r * 2, r * 2), true);
        rgnOn = true;
    }
    void SetCorner(string msg)
    {
        var mm = System.Text.RegularExpressions.Regex.Match(msg, "\"r\":(\\d+)");
        cornerCss = mm.Success ? Math.Min(40, int.Parse(mm.Groups[1].Value)) : 0;
        ApplyCorner();
    }
    void MakeShortcut()
    {
        bool ok = false; string said = "";
        if (!Native.RealTap()) { Log("desktop shortcut: asked for with no tap on the app - not made"); try { core.PostWebMessageAsString("{\"type\":\"shortcut\",\"ok\":false,\"name\":\"tap the button in the app's own window\"}"); } catch { } return; }
        try
        {
            string nm = System.Text.RegularExpressions.Regex.Replace(cfg.name ?? "", "[^A-Za-z0-9 ()_-]", "").Trim();
            if (nm.Length == 0) nm = "Spooner Systems";
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), nm + ".lnk");
            var BF = System.Reflection.BindingFlags.InvokeMethod; var SP = System.Reflection.BindingFlags.SetProperty;
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(t);
            object lnk = t.InvokeMember("CreateShortcut", BF, null, sh, new object[] { path });
            Type lt = lnk.GetType();
            lt.InvokeMember("TargetPath", SP, null, lnk, new object[] { Application.ExecutablePath });
            lt.InvokeMember("WorkingDirectory", SP, null, lnk, new object[] { Path.GetDirectoryName(Application.ExecutablePath) });
            lt.InvokeMember("IconLocation", SP, null, lnk, new object[] { Application.ExecutablePath + ",0" });
            lt.InvokeMember("Description", SP, null, lnk, new object[] { nm });
            lt.InvokeMember("Save", BF, null, lnk, null);
            ok = true; said = nm;
            Log("desktop shortcut: " + path);
        }
        catch (Exception ex) { said = ex.Message; Log("desktop shortcut failed: " + ex.Message); }
        try { core.PostWebMessageAsString("{\"type\":\"shortcut\",\"ok\":" + (ok ? "true" : "false") + ",\"name\":" + new JavaScriptSerializer().Serialize(said) + "}"); } catch { }
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (ctl != null) ctl.Bounds = ClientRectangle;
        FillChanged();
        ApplyCorner();
    }

    bool tucked, tucking;
    void Tuck(bool away)
    {
        if (Windowed || Solo || tucking || tucked == away || IsDisposed || !IsHandleCreated) return;
        tucking = true;
        try
        {
            Hide();
            long ex = Native.GetWindowLongPtr(Handle, -20).ToInt64(), st = Native.GetWindowLongPtr(Handle, -16).ToInt64();
            ex = away ? ex & ~0x80L | 0x40000L : ex & ~0x40000L | 0x80L;
            st = away ? st | 0x20000L : st & ~0x20000L;
            Native.SetWindowLongPtr(Handle, -20, new IntPtr(ex)); Native.SetWindowLongPtr(Handle, -16, new IntPtr(st));
            tucked = away;
            if (away) Native.ShowWindow(Handle, 7);
            else { if (WindowState == FormWindowState.Minimized) Native.ShowWindow(Handle, 4); Show(); Place(); }
        }
        catch (Exception e) { Log("minimise: " + e.Message); if (!away) tucked = false; Show(); }
        finally { tucking = false; }
    }

    Screen Target() { return Picked() ?? AutoScreen(); }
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
    static long WideRank(Screen s)
    {
        bool edge = s.Bounds.Width == 2560 && s.Bounds.Height == 720;
        return (edge ? 0L : 2L << 40) + (s.Primary ? 1L << 40 : 0L) + (long)s.Bounds.Width * s.Bounds.Height;
    }

    bool placed;
    void Place()
    {
        if (Windowed) { PlaceWindow(); return; }
        if (tucked) return;
        Rectangle b = Target().Bounds;
        if (Bounds != b) Bounds = b;
    }

    void PlaceWindow()
    {
        Rectangle wa = (startOn ?? (owner != null ? owner.openOn : null) ?? Screen.PrimaryScreen).WorkingArea;
        if (!placed && IsPanelWin(solo) && !(cfg.winW > 0 && cfg.winH > 0))
        {
            placed = true;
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
            if (cfg.winW > 0 && cfg.winH > 0) { Bounds = new Rectangle(cfg.winX, cfg.winY, cfg.winW, cfg.winH); if (cfg.filled && Windowed && !Solo) { WindowState = FormWindowState.Maximized; Log("window fills its screen, as it was left"); } fillReady = true; }
            else
            {
                Screen other = Picked();
                Rectangle a = other != null ? other.WorkingArea : wa;
                double w = Math.Min(a.Width * 0.95, Math.Min(MAX_H, Math.Max(MIN_H, a.Height * 0.8)) * A_MIN);
                double h = w / A_MIN;
                Bounds = new Rectangle(a.Left + (a.Width - (int)w) / 2, a.Top + (a.Height - (int)h) / 2, (int)w, (int)h);
                if (Screen.AllScreens.Length == 1 && !cfg.pinned) { cfg.pinned = true; TopMost = true; }
                Remember();
            }
        }
        if (WindowState == FormWindowState.Minimized) return;
        bool seen = false;
        foreach (var s in Screen.AllScreens)
        {
            var i = Rectangle.Intersect(s.WorkingArea, Bounds);
            if (i.Width >= Math.Min(120, Width) && i.Height >= Math.Min(60, Height)) { seen = true; break; }
        }
        if (!seen) Location = new Point(wa.Left + Math.Max(0, (wa.Width - Width) / 2), wa.Top + Math.Max(0, (wa.Height - Height) / 2));
    }

    void ApplyCapture()
    {
        Native.SetWindowDisplayAffinity(Handle, cfg.hideFromCapture ? 0x11u : 0u);
    }

    bool touching, touchInGame, haveHome, haveClip, saidGiveBack;
    Native.POINT home; Native.RECT homeClip;

    void Home()
    {
        if (Keys.GameInFront() == null) { haveHome = false; haveClip = false; return; }
        if (touching || pinned) return;
        Native.POINT c; if (!Native.GetCursorPos(out c)) return;
        if (Bounds.Contains(c.X, c.Y)) return;
        home = c; haveHome = true;
        Native.RECT r;
        if (!fenced && Native.GetClipCursor(out r)) { homeClip = r; haveClip = true; }
    }

    void GiveBackSoon()
    {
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

    bool pinned, saidPin;
    long pinAt;
    static bool pinAny; static Native.RECT pinRect;
    void Pin()
    {
        if (pinned) return;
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
        if (!Same(now, pinRect)) return;
        if (haveClip) { var r = homeClip; Native.ClipCursor(ref r); } else Native.ReleaseCursor(IntPtr.Zero);
    }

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
        if (ghostOn is bool) ghost = Solo && (bool)ghostOn;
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
        if (!Native.GetCursorInfo(ref ci) || (ci.flags & 1) == 0) return false;
        return Bounds.Contains(ci.pt.X, ci.pt.Y);
    }
    struct GlassEdge { public int l, r, t, b; }
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref GlassEdge m);
    bool pageGlass, glassOn; int glassTold = -1;
    int WordAlpha { get { return glassOn ? alpha + (255 - alpha) * 35 / 100 : alpha; } }
    void Glass()
    {
        bool want = pageGlass && alpha < 255 && comp != null && ctl != null;
        if (want != glassOn)
        {
            var m = new GlassEdge(); if (want) m.l = m.r = m.t = m.b = -1;
            bool ok = false; try { ok = DwmExtendFrameIntoClientArea(Handle, ref m) == 0; } catch { }
            if (want && !ok) { pageGlass = false; want = false; Log("see-through: this Windows can't do a clear backing, fading evenly"); }
            glassOn = want; glassTold = -1;
            try { if (ctl != null) ctl.DefaultBackgroundColor = glassOn ? Color.Transparent : BackColor; } catch { }
            Invalidate();
        }
    }
    void TellGlass(bool solid)
    {
        int g = !glassOn || solid ? 100 : (int)Math.Round(alpha * 100.0 / WordAlpha);
        if (!pageGlass || g == glassTold || core == null) return;
        glassTold = g; try { core.PostWebMessageAsString("{\"type\":\"glass\",\"a\":" + g + "}"); } catch { }
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (glassOn) e.Graphics.Clear(Color.Black); else base.OnPaintBackground(e);
    }
    void KeepAlpha(bool set)
    {
        if (!IsHandleCreated) return;
        Glass();
        hoverNow = alpha < 255 && seeHover && !ghost && MouseOver();
        int eff = hoverNow ? 255 : WordAlpha; TellGlass(hoverNow);
        long ex = (long)Native.GetWindowLongPtr(Handle, -20);
        if (eff >= 255 && !ghost)
        {
            if ((ex & 0x80020L) != 0) Native.SetWindowLongPtr(Handle, -20, (IntPtr)(ex & ~0x80020L));
            shownAlpha = -1; return;
        }
        long want = ex | 0x80000L; want = ghost ? want | 0x20L : want & ~0x20L;
        if (want != ex) { Native.SetWindowLongPtr(Handle, -20, (IntPtr)want); set = true; }
        if (set || eff != shownAlpha) { Native.SetLayeredWindowAttributes(Handle, 0, (byte)eff, 2); shownAlpha = eff; }
    }
    void AllClickable()
    {
        foreach (var f in new List<DashForm>(pops.Values)) if (!f.IsDisposed && f.ghost) f.ApplySee("", null, false);
        Log("every pop-out clickable again (tray)");
    }

    void PinCheck()
    {
        if (pinned && (!touching || Environment.TickCount - pinAt > 5000)) { Unpin(); if (touchInGame) { touchInGame = false; GiveBackSoon(); } }
    }

    bool saidNoGame, saidNoHome;
    void SayTouch(string game)
    {
        if (game == null) { if (!saidNoGame) { saidNoGame = true; Log("touch: not over the game - " + Keys.whyNot); } }
        else if (!saidNoHome) { saidNoHome = true; Log("touch: Star Citizen is in front but the app has not seen where it keeps the pointer yet"); }
    }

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
        if (Windowed) { if (fenced && Same(now, fence)) Native.ReleaseCursor(IntPtr.Zero); fenced = false; return; }
        if (!fenced && Same(now, mine) && Keys.GameInFront() == null) { fenced = true; fence = now; lastFence = now; anyFence = true; }
        if (locked && !Windowed)
        {
            Native.RECT want = mine;
            if (fenced && Same(now, fence) && Same(want, fence)) return;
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
        if ((anyFence && Same(now, lastFence)) || (pinAny && Same(now, pinRect))) Native.ReleaseCursor(IntPtr.Zero);
    }

    static bool OursInFront()
    {
        uint pid; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid);
        return pid == (uint)Process.GetCurrentProcess().Id;
    }

    void OnLocate()
    {
        bool handed = false, keys = false;
        int gap = 600;
        string why = null, file = Path.Combine(root, "data", "send-location.txt");
        try
        {
            if (File.Exists(file))
            {
                string how = File.ReadAllText(file); keys = how.Contains("mode=keys");
                var w8 = System.Text.RegularExpressions.Regex.Match(how, @"wait=(\d{3,4})\b"); if (w8.Success) gap = Math.Max(200, Math.Min(3000, int.Parse(w8.Groups[1].Value)));
            }
        }
        catch (Exception e) { why = e.Message; }
        if (why != null) { }
        else if (Keys.GameInFront() == null)
        {
            if (OursInFront() && Keys.lastGame != IntPtr.Zero && Native.IsWindow(Keys.lastGame)) { Native.SetForegroundWindow(Keys.lastGame); handed = Keys.GameInFront() != null; }
            if (!handed) why = "Star Citizen is not the window in front - click into the game once";
        }
        if (why == null && !keys) try { Clipboard.SetText("/showlocation"); } catch (Exception e) { why = "the clipboard is busy - try again (" + e.Message + ")"; }
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            string w = why;
            try { if (w == null) { if (handed) System.Threading.Thread.Sleep(120); w = Keys.Locate(keys, gap); } } catch (Exception e) { w = e.Message; }
            Log(w == null ? "send location: sent /showlocation" + (keys ? " (keys)" : " (pasted)") : "send location: not sent - " + w);
            string reply = "{\"type\":\"pressed\",\"action\":\"locate\",\"ok\":" + (w == null ? "true" : "false") + ",\"why\":" + new JavaScriptSerializer().Serialize(w ?? "") + "}";
            try { BeginInvoke((Action)delegate { if (core != null) core.PostWebMessageAsString(reply); }); } catch { }
        });
    }

    static Dictionary<string, object> bindsCache; static DateTime bindsAt;
    static Dictionary<string, object> BindsFromService()
    {
        if (bindsCache != null && (DateTime.UtcNow - bindsAt).TotalSeconds < 3) return bindsCache;
        try
        {
            var rq = (HttpWebRequest)WebRequest.Create(Svc + "api/binds");
            rq.Timeout = 2000; rq.ReadWriteTimeout = 2000; rq.Proxy = null; rq.AllowAutoRedirect = false;
            using (var r = (HttpWebResponse)rq.GetResponse())
            using (var sr = new StreamReader(r.GetResponseStream()))
            {
                var js = new JavaScriptSerializer(); js.MaxJsonLength = 16 * 1024 * 1024;
                bindsCache = js.Deserialize<Dictionary<string, object>>(sr.ReadToEnd()); bindsAt = DateTime.UtcNow;
            }
        }
        catch { bindsCache = null; }
        return bindsCache;
    }
    static string KeyFor(Dictionary<string, object> all, string build, string action)
    {
        object b, a, k, c;
        if (all == null || build == null || !all.TryGetValue(build, out b)) return null;
        var bd = b as Dictionary<string, object>; if (bd == null || !bd.TryGetValue(action, out a)) return null;
        var ad = a as Dictionary<string, object>; if (ad == null || !ad.TryGetValue("keys", out k) || k == null) return null;
        if (ad.TryGetValue("clash", out c)) { var l = c as System.Collections.ICollection; if (l != null && l.Count > 0) return null; }
        string s = k.ToString(); return s.Length > 0 ? s : null;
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
                    Native.SetForegroundWindow(Keys.lastGame);
                    game = Keys.GameInFront();
                    if (game != null) { handedBack = true; Log("press: the dash was the window in front - gave it back to Star Citizen first"); }
                }
                if (game == null) why = "Star Citizen is not the window in front" + (OursInFront() ? " - the dash is: click into the game once" : " (" + Keys.whyNot + ")");
                else
                {
                    var all = BindsFromService();
                    if (all == null) why = "the service did not answer with your keybinds";
                    else
                    {
                        if (Keys.guessed && !all.ContainsKey(game) && all.Count == 1) foreach (var b in all.Keys) game = b;
                        keys = KeyFor(all, game, action);
                        if (keys == null) why = "no keyboard key for it in " + game;
                    }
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
            if (wait) System.Threading.Thread.Sleep(80);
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

    IntPtr typingFrom = IntPtr.Zero;
    int backTries, backAt, touchAt; bool everTouched;
    public static bool KeysBack(bool oursInFront, bool fresh, bool pointerHere, bool buttonOrModifier, int tries)
    {
        return tries < 3 && (oursInFront || fresh && pointerHere && !buttonOrModifier);
    }
    public static bool StillHere(bool pointerOn, bool pointerHidden, bool touchedHere, bool clickedSince)
    {
        return pointerOn || touchedHere || pointerHidden && !clickedSince;
    }
    bool PointerHidden()
    {
        var ci = new Native.CURSORINFO(); ci.cbSize = Marshal.SizeOf(typeof(Native.CURSORINFO));
        return Native.GetCursorInfo(ref ci) && (ci.flags & 1) == 0;
    }
    void KeysSlipped(bool fresh)
    {
        if (unchecked(Environment.TickCount - backAt) > 4000) backTries = 0;
        bool front = Native.GetForegroundWindow() == Handle;
        string who = front ? "this window is still in front" : OursInFront() ? "another of the app's windows is in front" : Keys.GameInFront() != null ? "Star Citizen came to the front" : "another program came to the front";
        bool on = MouseOver(), hid = PointerHidden(), touch = everTouched && unchecked(Environment.TickCount - touchAt) < 8000, click = InputStrip.ClickedSince();
        who += on ? ", pointer here" : touch ? ", touch" : hid ? ", pointer hidden" : ", pointer elsewhere";
        if (KeysBack(front, fresh, StillHere(on, hid, touch, click), Control.MouseButtons != MouseButtons.None || Control.ModifierKeys != Keys_None, backTries))
        {
            backTries++; backAt = Environment.TickCount;
            Log("typing: the text box lost the keyboard (" + who + ") - taken back, try " + backTries);
            TakeKeys(true);
        }
        else { Log("typing: the text box lost the keyboard (" + who + ")"); TakeKeys(false); }
    }
    const System.Windows.Forms.Keys Keys_None = System.Windows.Forms.Keys.None;
    void TakeKeys(bool on)
    {
        long ex = (long)Native.GetWindowLongPtr(Handle, -20);
        if (on)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg != Handle) typingFrom = fg;
            InputStrip.ClickedSince();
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

    async Task Start()
    {
        ApplyCapture();
        Log("start on " + Target().DeviceName + " " + Target().Bounds);
        if (!Solo) await Task.Run(() => PickPort());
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
        if (!Solo)
        {
            startPops = true;
            foreach (var t in OpenPops()) { if (AwayFromScreens(t)) { lost[t] = false; Log("pop-out not opened, its screen isn't there: " + t); } else PopOut(t); }
            startPops = false;
            var sw = new System.Windows.Forms.Timer { Interval = 1500 }; sw.Tick += delegate { try { ScreenWatch(); } catch (Exception ex) { Log("screens: " + ex.Message); } }; sw.Start();
        }
    }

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
        if (waited) Thread.Sleep(500);
    }

    async Task MakeView()
    {
        {
            if (env == null)
            {
                string userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpoonerSystems", cfg.port == 7820 ? "app" : "app-" + cfg.port);
                mapped = livePort == cfg.port ? 0 : livePort; mapBad = false;
                var opts = new CoreWebView2EnvironmentOptions("--disable-features=msSmartScreenProtection,msEdgeTranslate --autoplay-policy=no-user-gesture-required" +
                    (mapped == 0 ? "" : " --host-resolver-rules=\"MAP 127.0.0.1:" + cfg.port + " 127.0.0.1:" + mapped + "\""));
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
                    dtarget = dcomp.CreateTargetForHwnd(Handle, true);
                }
                dvisual = dcomp.CreateVisual();
                dtarget.SetRoot(dvisual);
                comp.RootVisualTarget = dvisual;
                dcomp.Commit();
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
                Log("composition hosting failed, using a plain web view: " + e.Message);
                comp = null;
            }
            if (comp == null) ctl = await env.CreateCoreWebView2ControllerAsync(Handle);
            pageGlass = false; Glass();
            ctl.DefaultBackgroundColor = BackColor;
            ctl.Bounds = ClientRectangle;
            ctl.IsVisible = true;
            core = ctl.CoreWebView2;
        }
        var st = core.Settings;
        st.AreDefaultContextMenusEnabled = false;
        st.AreDevToolsEnabled = cfg.devTools;
        st.IsZoomControlEnabled = false;
        st.IsPinchZoomEnabled = false;
        st.IsSwipeNavigationEnabled = false;
        st.IsStatusBarEnabled = false;
        st.AreBrowserAcceleratorKeysEnabled = false;
        st.IsGeneralAutofillEnabled = false;
        st.IsPasswordAutosaveEnabled = false;
        core.ProcessFailed += delegate (object s, CoreWebView2ProcessFailedEventArgs e)
        {
            string why = "";
            try { why = " (" + e.Reason + ", exit code " + e.ExitCode + (string.IsNullOrEmpty(e.ProcessDescription) ? "" : ", " + e.ProcessDescription) + ")"; } catch { }
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive && Busy(why)) return;
            bool whole = e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited;
            bool clean = false;
            try { clean = whole && e.ExitCode == 0; } catch { }
            Log("web engine process failed: " + e.ProcessFailedKind + why + (!whole ? " - reloading" : Solo ? " - the main window starts a new one"
                : clean ? " - it closed cleanly (the PC going to sleep?): a new one in " + CLEAN_WAIT / 1000 + " s, or when the PC wakes" : " - starting a new one"));
            if (whole && Solo) return;
            if (!clean) Program.Crash("the web engine failed: " + e.ProcessFailedKind + why, null);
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
            else if (msg == "{\"type\":\"glass\"}") BeginInvoke((Action)delegate { pageGlass = true; glassTold = -1; KeepAlpha(true); });
            else if (msg.Contains("\"type\":\"popsee\"") && !Solo)
            {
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
                    if (guideLabel != null) { guideLabel.On = cfg.overlay; guideLabel.BannerScale = SizeOf(cfg.overlaySize); }
                    Log("game overlay " + (cfg.overlay ? "on" : "off") + ", size " + cfg.overlaySize + " (chosen in the app)");
                    TellHost();
                });
            }
            else if (msg.Contains("\"type\":\"screen-set\"")) { string m6 = msg; if (!Solo) BeginInvoke((Action)delegate { SetScreen(GameOverlay.Field(m6, "monitor"), GameOverlay.Field(m6, "mode")); }); }
            else if (msg.Contains("\"type\":\"identify\"")) { if (!Solo) BeginInvoke((Action)Identify); }
            else if (msg.Contains("\"type\":\"shape\"")) { string m10 = msg; if (!Solo) BeginInvoke((Action)delegate { Shape(GameOverlay.Field(m10, "v")); }); }
            else if (msg.Contains("\"type\":\"inputs-set\"")) { string m7 = msg; if (!Solo) BeginInvoke((Action)delegate { if (inputs != null) inputs.Set(m7); }); }
            else if (msg.Contains("\"type\":\"inputs-seat\"")) { bool seatOn = msg.Contains("\"on\":true"); if (!Solo) BeginInvoke((Action)delegate { if (inputs != null) inputs.Seated = seatOn; }); }
            else if (msg.Contains("\"type\":\"inputs-live\"")) { if (!Solo) BeginInvoke((Action)delegate { if (inputs != null) inputs.Live(); }); }
            else if (msg.Contains("\"type\":\"inputs-test\"")) { if (!Solo) BeginInvoke((Action)delegate { if (inputs != null) inputs.Test(); }); }
            else if (msg.Contains("\"type\":\"inputs-cal\"")) { if (!Solo) BeginInvoke((Action)delegate { if (inputs != null) inputs.Calibrate(); }); }
            else if (msg.Contains("\"type\":\"scan-set\""))
            {
                string m9 = msg;
                if (!Solo) BeginInvoke((Action)delegate { ScanSet(GameOverlay.Field(m9, "on") == "True"); });
                else if (owner != null && !owner.IsDisposed) owner.BeginInvoke((Action)delegate { owner.ScanSet(GameOverlay.Field(m9, "on") == "True"); });
            }
            else if (msg.Contains("\"type\":\"spot-set\"")) { bool son = msg.Contains("\"on\":true"); if (!Solo) BeginInvoke((Action)delegate { SpotSet(son); }); }
            else if (msg.Contains("\"type\":\"spot-want\"")) { if (!Solo && spotter != null) spotter.Wanted = msg.Contains("\"on\":true"); }
            else if (msg.Contains("\"type\":\"scan-want\""))
            {
                bool want = msg.Contains("\"on\":true");
                if (!Solo && scanner != null)
                {
                    string why = GameOverlay.Field(msg, "why") ?? "";
                    if (why.Length > 120) why = why.Substring(0, 120);
                    scanner.AskedWhy = why;
                    string pc = GameOverlay.Field(msg, "pin") ?? ""; int ph = -1;
                    if (System.Text.RegularExpressions.Regex.IsMatch(pc, "^#[0-9a-fA-F]{6}$")) { int n = Convert.ToInt32(pc.Substring(1), 16); ph = MiningScanner.HueOf(n >> 16 & 255, n >> 8 & 255, n & 255); }
                    if (ph != scanner.PinHue && cfg.scan && scanWhyLines < 300) { scanWhyLines++; Log("mining scanner: pin colour " + (ph < 0 ? "orange only" : pc + " (hue " + ph + ") or orange")); }
                    scanner.PinHue = ph;
                    int kn = scanner.KnownCount; scanner.SetKnown(GameOverlay.Field(msg, "known")); if (kn != scanner.KnownCount && cfg.scan) Log("mining scanner: checking against " + scanner.KnownCount + " known rock numbers");
                    if (cfg.scan && want == scanner.Wanted && why != "" && scanWhyLines < 300) { scanWhyLines++; Log("mining scanner: " + (want ? "asked to look" : "not asked to look") + " - " + why); }
                    scanner.Wanted = want;
                    bool wr = msg.Contains("\"refinery\":true");
                    if (cfg.scan && wr != scanner.RefWanted && scanWhyLines < 300) { scanWhyLines++; Log("refinery terminal: " + (wr ? "asked to look" : "not asked to look")); }
                    scanner.RefWanted = wr;
                }
            }
            else if (msg.Contains("\"type\":\"scan-lesson\""))
            {
                string m12 = msg;
                if (!Solo) BeginInvoke((Action)delegate { ScanLesson(m12); });
                else if (owner != null && !owner.IsDisposed) owner.BeginInvoke((Action)delegate { owner.ScanLesson(m12); });
            }
            else if (msg.Contains("\"type\":\"scan-label\""))
            {
                string m9 = msg;
                if (!Solo) BeginInvoke((Action)delegate
                {
                    if (scanLabel == null) return;
                    if (GameOverlay.Field(m9, "rs") == "0") { if (RockUp) scanLabel.Say(0, GameOverlay.Field(m9, "title"), GameOverlay.Field(m9, "sub"), GameOverlay.Field(m9, "tier"), GameOverlay.Field(m9, "head")); }
                    else if (!RockUp && GameOverlay.Field(m9, "rs") == scanSent.ToString())
                        scanLabel.Say(scanSent, GameOverlay.Field(m9, "title"), GameOverlay.Field(m9, "sub"), GameOverlay.Field(m9, "tier"));
                });
            }
            else if (msg.Contains("\"type\":\"shot\""))
            {
                bool tapped = Native.RealTap(); if (!tapped) Log("report picture: asked for with no tap on the app - not taken");
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    string what = "", b64 = ""; int sw = 0, sh = 0; byte[] mid = null;
                    if (!tapped) what = "tap the button in the app's own window";
                    else try { byte[] jpg = MiningScanner.Shot(out what, out sw, out sh, out mid); if (jpg != null) b64 = Convert.ToBase64String(jpg); }
                    catch (Exception ex) { what = "could not take it (" + ex.Message + ")"; }
                    Log("report picture: " + (b64 != "" ? sw + "x" + sh + ", " + (b64.Length * 3 / 4 / 1024) + " KB, the game " + (what == "front" ? "in front" : "behind another window") : "none - " + what));
                    string reply = "{\"type\":\"shot\",\"ok\":" + (b64 != "" ? "true" : "false") + ",\"what\":" + new JavaScriptSerializer().Serialize(what) + ",\"w\":" + sw + ",\"h\":" + sh + ",\"jpg\":\"" + b64 + "\",\"mid\":\"" + (mid != null ? Convert.ToBase64String(mid) : "") + "\"}";
                    try { BeginInvoke((Action)delegate { if (core != null) core.PostWebMessageAsString(reply); }); } catch { }
                });
            }
            else if (msg.Contains("\"type\":\"scan-ov\"")) { string m10 = msg; if (!Solo) BeginInvoke((Action)delegate { if (scanLabel != null) scanLabel.Set(m10); }); }
            else if (msg.Contains("\"type\":\"scan-ov-test\"")) { if (!Solo) BeginInvoke((Action)delegate { if (scanLabel != null) { scanSent = 0; scanLabel.Test(); Log("mining scan alert: test"); } }); }
            else if (msg.Contains("\"type\":\"overlay-test\"")) { if (!Solo) BeginInvoke((Action)delegate { if (overlay != null) overlay.Test(); }); }
            else if (msg.Contains("\"type\":\"overlay-done\"")) { string m4 = msg; if (!Solo) BeginInvoke((Action)delegate { if (overlay != null) overlay.Done(GameOverlay.Field(m4, "id")); }); }
            else if (msg.Contains("\"type\":\"guide\"")) { string m4 = msg; if (!Solo) BeginInvoke((Action)delegate { if (guideLabel == null) return; guideLabel.Say(m4); if (!guideSaid) { guideSaid = true; Log("marker guide: on the overlay"); } try { if (core != null) core.PostWebMessageAsString("{\"type\":\"guide-ok\"}"); } catch { } }); }
            else if (msg.Contains("\"type\":\"overlay\"")) { string m4 = msg; if (!Solo) BeginInvoke((Action)delegate { if (overlay != null) overlay.ShowNote(m4); }); }
            else if (msg.Contains("\"type\":\"openurl\"")) { string u = UrlFrom(msg); if (u != null) BeginInvoke((Action)delegate { OpenInBrowser(u); }); }
            else if (msg.Contains("\"type\":\"copy\"")) { string t = Native.RealTap() ? CopyText(msg) : null; if (t != null) BeginInvoke((Action)delegate { try { Clipboard.SetText(t); } catch { } }); }
            else if (msg.Contains("\"type\":\"byedone\"")) { if (Solo) { if (owner != null && !owner.IsDisposed) owner.BeginInvoke((Action)owner.ByeDone); } else BeginInvoke((Action)ByeDone); }
            else if (msg.Contains("\"type\":\"quit\"")) { if (Solo) BeginInvoke((Action)CloseSolo); else { Log("closed from the X"); BeginInvoke((Action)Quit); } }
            else if (msg.Contains("\"type\":\"hideall\"")) { bool ho = msg.Contains("\"on\":true"); if (!Solo) BeginInvoke((Action)delegate { HideAll(ho); }); }
            else if (msg.Contains("\"type\":\"away\"")) { string ma = msg; if (!Solo) BeginInvoke((Action)delegate { AwayMsg(ma); }); }
            else if (msg.Contains("\"type\":\"popout\"") && !Solo) { string m3 = msg; BeginInvoke((Action)delegate { PopOn(TabFrom(m3), GameOverlay.Field(m3, "on")); }); }
            else if (!Solo && DashMsg(msg)) { }
            else if (msg.Contains("\"type\":\"popout\"") && Solo) { string m3 = msg; if (owner != null && !owner.IsDisposed) owner.BeginInvoke((Action)delegate { string t = TabFrom(m3); if (IsOrgWin(t) || IsPanelWin(t) || IsGroupWin(t)) owner.PopOut(t); }); }
            else if (msg.Contains("\"type\":\"keys\"")) { bool on = msg.Contains("\"on\":true"), slip = !on && msg.Contains("\"still\":true"), fresh = msg.Contains("\"fresh\":true"); BeginInvoke((Action)delegate { if (slip) KeysSlipped(fresh); else TakeKeys(on); }); }
            else if (msg.Contains("\"type\":\"drag\"")) BeginInvoke((Action)BeginMove);
            else if (msg.Contains("\"type\":\"minimise\"") && !Solo) BeginInvoke((Action)delegate { Log("minimised from the top bar"); if (Windowed) WindowState = FormWindowState.Minimized; else Tuck(true); });
            else if (msg.Contains("\"type\":\"group-ready\"")) BeginInvoke((Action)TellGroup);
            else if (msg.Contains("\"type\":\"group\"")) { string m6 = msg; BeginInvoke((Action)delegate { GroupMsg(m6); }); }
            else if (msg.Contains("\"type\":\"panelsize\"")) { string m5 = msg; BeginInvoke((Action)delegate { PanelSize(m5); }); }
            else if (msg.Contains("\"type\":\"fill\"")) BeginInvoke((Action)ToggleFill);
            else if (msg.Contains("\"type\":\"update-apply\"")) BeginInvoke((Action)ApplyUpdate);
            else if (msg.Contains("\"type\":\"corner\"")) { string mc = msg; BeginInvoke((Action)delegate { SetCorner(mc); }); }
            else if (msg.Contains("\"type\":\"shortcut\"")) BeginInvoke((Action)MakeShortcut);
            else if (msg.Contains("\"type\":\"pin\"")) { bool on = msg.Contains("\"on\":true"); BeginInvoke((Action)delegate { SetPin(on); }); }
            else if (msg == "{\"type\":\"locate\"}") OnLocate();
            else if (msg.Contains("\"type\":\"press\"")) OnPress(msg);
            else if (msg.Contains("\"type\":\"browse\"")) { string m2 = msg; BeginInvoke((Action)delegate { Browse(m2); }); }
        };
        core.NewWindowRequested += delegate (object s, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; };
        core.NavigationStarting += delegate (object s, CoreWebView2NavigationStartingEventArgs e) { lastNav = e.NavigationId; if ((e.Uri ?? "").StartsWith("data:")) waitNavs.Add(e.NavigationId); };
        core.NavigationCompleted += delegate (object s, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.IsSuccess) { TellHost(); if (!Solo) { TellPopped(); CheckMapped(); } return; }
            if (waitNavs.Remove(e.NavigationId) || e.NavigationId != lastNav) return;
            Log("page did not load (" + e.WebErrorStatus + ") - trying again in 2 s");
            StopRetry();
            var t = retry = new System.Windows.Forms.Timer { Interval = 2000 };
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

    bool rebuilding;
    async void Rebuild()
    {
        if (rebuilding || Solo || IsDisposed || Disposing) return;
        rebuilding = true;
        engineDead = true;
        Log("web engine: starting a new one" + (reviveTries > 0 ? " (try " + (reviveTries + 1) + ")" : ""));
        StopRetry();
        var reopen = new List<string>();
        foreach (var kv in new List<KeyValuePair<string, DashForm>>(pops))
            if (!kv.Value.IsDisposed) { reopen.Add(kv.Key); try { kv.Value.Close(); } catch { } }
        var old = ctl;
        comp = null; ctl = null; core = null; env = null;
        try { if (old != null) old.Close(); } catch { }
        if (freshComp)
        {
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

    const int CRASH_WAIT = 2000, CLEAN_WAIT = 15000, WAKE_WAIT = 5000, REVIVE_GAP = 10000, REVIVE_MAX = 6;

    const int BUSY_GIVE_UP = 60, BUSY_GAP = 40;
    DateTime busySince = DateTime.MinValue, busyLast = DateTime.MinValue;
    bool busyProbe = false;

    bool Busy(string why)
    {
        DateTime now = DateTime.Now;
        if (busySince == DateTime.MinValue || (now - busyLast).TotalSeconds > BUSY_GAP) busySince = now;
        busyLast = now;
        int s = (int)(now - busySince).TotalSeconds;
        if (s >= BUSY_GIVE_UP) { busySince = DateTime.MinValue; return false; }
        Log("page not answering" + (s > 0 ? " (" + s + " s so far)" : "") + why + " - waiting up to " + BUSY_GIVE_UP + " s before reloading");
        if (!busyProbe && core != null)
        {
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
        if (what == 4)
        {
            asleep = true; ReviveIn(0);
            Log("the PC is going to sleep" + (engineDead ? " - the web engine starts again when it wakes" : ""));
        }
        else if (what == 7 || what == 0x12)
        {
            bool was = asleep;
            asleep = false; freshComp = true;
            if (was) Log("the PC woke up" + (engineDead ? " - starting the web engine again in " + WAKE_WAIT / 1000 + " s" : ""));
            if (engineDead && !rebuilding) { reviveTries = 0; ReviveIn(WAKE_WAIT); }
        }
    }

    static int livePort = 7820;
    static int mapped;
    static bool mapBad;
    static readonly int[] SPARE = { 7850, 7860, 7870, 7880, 17820, 27820 };
    readonly object svcLock = new object();
    readonly List<string> svcSaid = new List<string>();
    string svcWhy = "";
    string svcDo = "";
    bool shared;
    int svcFails;
    DateTime svcStart = DateTime.MinValue, svcNext = DateTime.MinValue;
    System.Threading.Timer minder;
    int minding;
    IntPtr job = IntPtr.Zero;

    static string Svc { get { return "http://127.0.0.1:" + livePort + "/"; } }
    string PageUrl { get { return "http://127.0.0.1:" + (mapped == livePort && !mapBad ? cfg.port : livePort) + "/"; } }

    static int Ask(int port, string path, out string body)
    {
        body = "";
        try
        {
            var rq = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/" + path);
            rq.Timeout = 1500; rq.ReadWriteTimeout = 1500; rq.Proxy = null; rq.AllowAutoRedirect = false;
            using (var r = (HttpWebResponse)rq.GetResponse())
            using (var sr = new StreamReader(r.GetResponseStream()))
            {
                var buf = new char[4096]; int n = sr.Read(buf, 0, buf.Length); body = n > 0 ? new string(buf, 0, n) : "";
                return (int)r.StatusCode;
            }
        }
        catch (WebException e) { var r = e.Response as HttpWebResponse; if (r == null) return 0; int c = (int)r.StatusCode; r.Close(); return c; }
        catch { return 0; }
    }

    static bool Free(int port)
    {
        System.Net.Sockets.TcpListener l = null;
        try { l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, port); l.Start(); return true; }
        catch { return false; }
        finally { try { if (l != null) l.Stop(); } catch { } }
    }

    [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr t, ref int size, bool order, int family, int cls, uint z);
    static int OwnerOf(int port)
    {
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 3, 0);
        IntPtr t = Marshal.AllocHGlobal(size + 4096); size += 4096;
        try
        {
            if (GetExtendedTcpTable(t, ref size, false, 2, 3, 0) != 0) return 0;
            int n = Marshal.ReadInt32(t);
            for (int i = 0; i < n; i++)
            {
                int row = 4 + i * 24, p = Marshal.ReadInt32(t, row + 8);
                if ((((p & 0xFF) << 8) | ((p >> 8) & 0xFF)) == port) return Marshal.ReadInt32(t, row + 20);
            }
        }
        catch { }
        finally { Marshal.FreeHGlobal(t); }
        return 0;
    }

    static string PathOf(Process p) { try { return p.MainModule.FileName; } catch { return null; } }
    static bool Same(string a, string b) { return a != null && b != null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

    static bool AppOpen(string itsRoot)
    {
        int me = Process.GetCurrentProcess().Id;
        foreach (var p in Process.GetProcessesByName("SpoonerSystems"))
            using (p)
            {
                if (p.Id == me) continue;
                string f = PathOf(p);
                if (f == null || Same(Path.GetDirectoryName(Path.GetDirectoryName(f)), itsRoot)) return true;
            }
        return false;
    }

    void Evict(int port)
    {
        for (int k = 0; k < 4; k++)
        {
            int own = OwnerOf(port);
            if (own <= 0) return;
            Process p; try { p = Process.GetProcessById(own); } catch { return; }
            using (p)
            {
                if (!p.ProcessName.StartsWith("python", StringComparison.OrdinalIgnoreCase)) return;
                string its = null, f = PathOf(p), tail = @"\runtime\python\python.exe", body;
                if (f != null && f.EndsWith(tail, StringComparison.OrdinalIgnoreCase) &&
                    (File.Exists(f.Substring(0, f.Length - tail.Length) + @"\server\telemetry_schema.bin") || Ask(port, "api/config", out body) == 200 || !Directory.Exists(f.Substring(0, f.Length - tail.Length) + @"\app"))) its = f.Substring(0, f.Length - tail.Length);
                else if (Ask(port, "api/who", out body) == 200)
                    try
                    {
                        var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(body);
                        object a, r, i;
                        if (d.TryGetValue("app", out a) && (a as string) == "spooner" && d.TryGetValue("root", out r) && d.TryGetValue("pid", out i) && i is int && (int)i == own) its = r as string;
                    }
                    catch { }
                if (its == null || (!Same(its, root) && AppOpen(its))) return;
                Log("an old service was still running on port " + port + " (" + (Same(its, root) ? "this folder's" : its) + ", process " + own + ") - closing it");
                try { p.Kill(); p.WaitForExit(4000); } catch (Exception e) { Log("could not close it: " + e.Message); return; }
                Thread.Sleep(200);
            }
        }
    }

    enum At { Nothing, Shared, Taken }
    At Look(int port)
    {
        Evict(port); Evict(port + 1);
        for (int i = 0; i < 10; i++) { if (Free(port)) return At.Nothing; if (OwnerOf(port) != 0) break; Thread.Sleep(150); }
        string body;
        return Ask(port, "api/config", out body) == 200 && body.TrimStart().StartsWith("{") && Ask(port, "", out body) == 200 && body.IndexOf("Spooner", StringComparison.OrdinalIgnoreCase) >= 0 ? At.Shared : At.Taken;
    }

    void PickPort()
    {
        var order = new List<int>();
        if (mapped != 0) { order.Add(mapped); if (livePort != mapped) order.Add(livePort); }
        else order.Add(cfg.port);
        foreach (int s in SPARE) if (!order.Contains(s) && s != cfg.port) order.Add(s);
        foreach (int port in order)
        {
            var at = Look(port);
            if (at == At.Taken) { Log("port " + port + " is held by another program (" + Holder(port) + ")"); continue; }
            if (at == At.Nothing && port != cfg.port && !Free(port + 1)) continue;
            if (port != livePort || port != cfg.port) Log("using port " + port + (port == cfg.port ? "" : " instead of " + cfg.port));
            livePort = port; shared = at == At.Shared;
            if (shared) Log("another copy of the app is open: using its service");
            return;
        }
        Log("no free port found - trying " + livePort + " anyway");
        shared = false;
    }
    static string Holder(int port)
    {
        int o = OwnerOf(port);
        if (o == 0) return "Windows has it reserved, or it can't be seen";
        try { using (var p = Process.GetProcessById(o)) return p.ProcessName; } catch { return "process " + o; }
    }

    [StructLayout(LayoutKind.Sequential)] struct JOBLIMITS { public long a, b; public uint flags; public UIntPtr c, d; public uint e; public UIntPtr f; public uint g, h; public ulong i1, i2, i3, i4, i5, i6; public UIntPtr j1, j2, j3, j4; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string n);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr j, int cls, ref JOBLIMITS l, int size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);
    void Tie(Process p)
    {
        try
        {
            if (job == IntPtr.Zero)
            {
                job = CreateJobObject(IntPtr.Zero, null);
                var l = new JOBLIMITS { flags = 0x2000 | 0x1000 };
                if (!SetInformationJobObject(job, 9, ref l, Marshal.SizeOf(typeof(JOBLIMITS)))) { Log("the service can't be tied to the app"); return; }
            }
            if (!AssignProcessToJobObject(job, p.Handle)) Log("the service isn't tied to the app (error " + Marshal.GetLastWin32Error() + ")");
        }
        catch (Exception e) { Log("the service isn't tied to the app: " + e.Message); }
    }

    static bool ServiceUp() { string b; return Ask(livePort, "api/config", out b) == 200; }

    string Script()
    {
        string s = Path.Combine(root, "server", "dash_server.py");
        return File.Exists(s) ? s : Path.Combine(root, "server", "dash_server.pyc");
    }

    void Why(string why, string todo)
    {
        if (why != svcWhy) Log("the service isn't running: " + why);
        svcWhy = why; svcDo = todo;
    }
    const string AGAIN = "Unzip a fresh download into a short folder like C:\\Spooner Systems and open it from there. If your antivirus removed the file, restore it and allow the app.";

    bool Missing()
    {
        string f = !File.Exists(Path.Combine(root, "app", "index.html")) ? "app\\index.html" : !File.Exists(Script()) ? "server\\dash_server.pyc" : null;
        if (f == null) return false;
        Why("Part of the app is missing: " + f, AGAIN);
        return true;
    }

    bool Launch()
    {
        string py = FindPython();
        if (py == null) { Why("Part of the app is missing: runtime\\python\\python.exe", AGAIN); return false; }
        try
        {
            var psi = new ProcessStartInfo(py, "\"" + Script() + "\"");
            psi.WorkingDirectory = root;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardError = true;
            psi.StandardErrorEncoding = System.Text.Encoding.UTF8;
            psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            psi.EnvironmentVariables["SPOONER_PORT"] = livePort.ToString();
            psi.EnvironmentVariables["SPOONER_PAGE_PORT"] = cfg.port.ToString();
            if (cfg.bind.Length > 0) psi.EnvironmentVariables["SPOONER_BIND"] = cfg.bind;
            lock (svcSaid) svcSaid.Clear();
            var p = new Process { StartInfo = psi };
            p.ErrorDataReceived += delegate (object s, DataReceivedEventArgs e)
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                lock (svcSaid) { svcSaid.Add(e.Data.Length > 400 ? e.Data.Substring(0, 400) : e.Data); if (svcSaid.Count > 30) svcSaid.RemoveAt(0); }
            };
            p.Start();
            server = p; svcStart = DateTime.UtcNow;
            Tie(p);
            p.BeginErrorReadLine();
            Log("service started with " + py + (livePort == cfg.port ? "" : " on port " + livePort));
            return true;
        }
        catch (Exception e)
        {
            Log("service did not start: " + e.Message);
            Why("Windows wouldn't start the app's service: " + e.Message, "This is usually antivirus. Allow Spooner Systems in it (don't turn it off), then wait: the app keeps trying.");
            return false;
        }
    }

    void Ended()
    {
        int code = 0;
        try { server.WaitForExit(500); code = server.ExitCode; } catch { }
        string last = "";
        lock (svcSaid) { if (svcSaid.Count > 0) last = svcSaid[svcSaid.Count - 1].Trim(); }
        Log("the service ended (code " + code + ")" + (last.Length > 0 ? ": " + last : ""));
        bool writes = true;
        try { string t = Path.Combine(data, "write-test.tmp"); File.WriteAllText(t, "x"); File.Delete(t); } catch { writes = false; }
        if (!Missing())
        {
            if (!writes) Why("The app can't write to its own data folder: " + data, "Move the app's folder somewhere of your own, like C:\\Spooner Systems (not Program Files or OneDrive), and open it from there.");
            else if (last.Contains("WinError 10013") || last.Contains("WinError 10048")) Why("Another program is using port " + livePort, "The app is moving to another port by itself. If this stays, restart your PC.");
            else Why("The app's service stopped" + (last.Length > 0 ? ": " + last : " (code " + code + ")"), "The app keeps trying. If this stays, restart your PC, then send us a crash report (below).");
        }
        try { server.Dispose(); } catch { }
        server = null;
        if ((DateTime.UtcNow - svcStart).TotalSeconds > 60) svcFails = 0;
    }

    void StartService()
    {
        lock (svcLock) TryStart();
        for (int i = 0; i < 60 && !ServiceUp() && server != null && !Done(server); i++) Thread.Sleep(250);
        minder = new System.Threading.Timer(delegate { Mind(); }, null, 1000, 1000);
    }
    static bool Done(Process p) { try { return p.HasExited; } catch { return true; } }

    void TryStart()
    {
        if (gone || quitting) return;
        if (!shared || !ServiceUp())
        {
            shared = false;
            if (Missing() || !Launch()) { }
        }
        svcFails++;
        svcNext = DateTime.UtcNow.AddSeconds(svcFails <= 2 ? 2 : svcFails <= 5 ? 6 : 20);
    }

    void Mind()
    {
        if (gone || quitting || Interlocked.Exchange(ref minding, 1) == 1) return;
        try
        {
            lock (svcLock)
            {
                if (gone || quitting) return;
                if (shared)
                {
                    if (ServiceUp()) return;
                    Thread.Sleep(700); if (ServiceUp()) return;
                    Log("the other copy's service has gone: starting our own"); shared = false; svcNext = DateTime.UtcNow;
                }
                if (server != null && !Done(server))
                {
                    double up = (DateTime.UtcNow - svcStart).TotalSeconds;
                    if (up > 20 && svcWhy.Length == 0 && !ServiceUp() && !Done(server))
                        Why("The app's service has started but isn't answering", "Your PC may be busy, or antivirus may be checking it: give it a minute. If this stays, restart your PC, then send us a crash report (below).");
                    else if (svcWhy.Length > 0 && ServiceUp()) { Log("the service is running again"); svcWhy = svcDo = ""; }
                    return;
                }
                if (server != null) Ended();
                if (DateTime.UtcNow < svcNext) return;
                PickPort();
                TryStart();
            }
        }
        catch (Exception e) { Log("service watch: " + e.Message); }
        finally { Interlocked.Exchange(ref minding, 0); }
    }

    string shown = "";
    void Go()
    {
        if (core == null) return;
        if (ServiceUp())
        {
            shown = "";
            try { core.Profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Microphone, PageUrl.TrimEnd('/'), CoreWebView2PermissionState.Allow); }
            catch (Exception ex) { Log("sound device names: not allowed (" + ex.Message + ")"); }
            core.Navigate(PageUrl + (IsGroupWin(solo) ? "group.html?host=window" : Solo ? "?solo=" + SoloQuery(solo) + "&host=window" : Windowed ? "?host=window" : ""));
            return;
        }
        string say = Solo ? Waiting("WAITING FOR THE DASHBOARD") : svcWhy.Length > 0 ? Trouble() : Waiting("STARTING THE DASHBOARD");
        if (say != shown) { shown = say; core.NavigateToString(say); }
        var t = new System.Windows.Forms.Timer { Interval = 2000 };
        t.Tick += delegate { t.Stop(); t.Dispose(); if (!IsDisposed && !Disposing) Go(); };
        t.Start();
    }

    async void CheckMapped()
    {
        if (Solo || mapped == 0 || mapped != livePort || mapBad || core == null) return;
        try
        {
            string r = await core.ExecuteScriptAsync("!!document.getElementById('tabs') || location.protocol !== 'http:'");
            if (r == "true") return;
            mapBad = true; Log("the page's address couldn't be sent to port " + livePort + ": using that port's own address"); Go();
        }
        catch { }
    }

    static string Html(string s) { return WebUtility.HtmlEncode(s); }
    string Trouble()
    {
        return "<html><body style='margin:0;background:#04080d;color:#dceaf2;font:16px/1.5 Bahnschrift,sans-serif;display:grid;place-items:center;height:100vh'>" +
               "<div style='max-width:min(860px,88vw)'><div style='color:#5fd8f5;font-size:20px;letter-spacing:.2em'>SPOONER // SYSTEMS</div>" +
               "<div style='color:#ffb454;font-size:18px;letter-spacing:.08em;margin:14px 0 4px'>THE DASHBOARD CAN'T START YET</div>" +
               "<div style='overflow-wrap:anywhere'>" + Html(svcWhy) + "</div>" +
               "<div style='color:#9fb6c4;margin-top:8px'>" + Html(svcDo) + "</div>" +
               "<div style='color:#86a2b3;margin-top:12px;font-size:14px'>Crash report: right-click the Spooner Systems icon by the clock &gt; Save a crash report. It goes on your desktop.</div></div></body></html>";
    }

    static string Waiting(string what)
    {
        return "<html><body style='margin:0;background:#04080d;color:#5fd8f5;font:22px Bahnschrift,sans-serif;letter-spacing:.2em;" +
               "display:grid;place-items:center;height:100vh'>SPOONER // SYSTEMS &nbsp; <span style='color:#86a2b3'>" + what + "</span></body></html>";
    }

    void SaveReport()
    {
        try
        {
            string where = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (where.Length == 0 || !Directory.Exists(where)) where = data;
            string zip = Path.Combine(where, "SpoonerSystems-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
            string ver = "dev"; try { ver = File.ReadAllText(Path.Combine(root, "VERSION")).Trim(); } catch { }
            using (var fs = new FileStream(zip, FileMode.CreateNew))
            using (var z = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
            {
                foreach (string f in Directory.Exists(data) ? Directory.GetFiles(data) : new string[0])
                {
                    string n = Path.GetFileName(f), l = n.ToLowerInvariant();
                    if (!(l.EndsWith(".log") || (l.StartsWith("crash-") && l.EndsWith(".txt")) || l == "window.json" || l == "config.json")) continue;
                    try
                    {
                        using (var src = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            if (src.Length > 3000000) src.Seek(-3000000, SeekOrigin.End);
                            using (var dst = z.CreateEntry(n).Open()) src.CopyTo(dst);
                        }
                    }
                    catch { }
                }
                using (var w = new StreamWriter(z.CreateEntry("start-problem.txt").Open()))
                {
                    w.WriteLine("Spooner Systems " + ver + " - made without the service - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                    w.WriteLine("Windows " + Environment.OSVersion.VersionString);
                    w.WriteLine("folder " + root);
                    w.WriteLine("port " + livePort + " (set: " + cfg.port + "), held by: " + (Free(livePort) ? "nobody" : Holder(livePort)));
                    w.WriteLine("why: " + svcWhy);
                    foreach (string f in new[] { "app\\index.html", "server\\dash_server.pyc", "server\\telemetry_schema.bin", "runtime\\python\\python.exe" }) w.WriteLine((File.Exists(Path.Combine(root, f)) ? "there    " : "MISSING  ") + f);
                    w.WriteLine("the service's last lines:");
                    lock (svcSaid) foreach (string s in svcSaid) w.WriteLine("  " + s);
                }
            }
            Log("crash report saved by the app itself: " + Path.GetFileName(zip));
            Process.Start("explorer.exe", "/select,\"" + zip + "\"");
        }
        catch (Exception e)
        {
            Log("crash report not saved: " + e.Message);
            try { Process.Start("explorer.exe", "\"" + data + "\""); } catch { }
        }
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
        inputs = new InputStrip(Log, m => { try { if (core != null) core.PostWebMessageAsString(m); } catch { } });
        Log("game overlay " + (cfg.overlay ? "on" : "off") + (GameOverlay.AnyWindow ? " (test: over any window)" : ""));
        scanLabel = new ScanLabel { Log = Log, Avoid = () => overlay != null ? overlay.BannerRect : Rectangle.Empty };
        guideLabel = new GuideLabel { Feed = new HeadingFeed(() => Svc + "api/heading"), On = cfg.overlay, BannerScale = SizeOf(cfg.overlaySize), Avoid = () => new[] { overlay != null ? overlay.BannerRect : Rectangle.Empty, scanLabel != null ? scanLabel.Rect : Rectangle.Empty } };
        scanner = new MiningScanner(Log) { Enabled = cfg.scan };
        scanner.Found = (v, box) => { try { BeginInvoke((Action)delegate { ScanFound(v, box); }); } catch { } };
        scanner.Lost = () => { try { BeginInvoke((Action)delegate { if (scanLabel != null && !RockUp) scanLabel.Gone(); }); } catch { } };
        scanner.RockFound = k => { try { BeginInvoke((Action)delegate { RockFound(k); }); } catch { } };
        scanner.RockLost = () => { try { BeginInvoke((Action)delegate { if (RockUp && scanLabel != null) scanLabel.Gone(); rockSeen = 0; }); } catch { } };
        scanner.RockGone = () => { try { BeginInvoke((Action)delegate { rockSent = ""; TellMining("{\"type\":\"rock-gone\"}"); }); } catch { } };
        scanner.ListsFound = (l, mass) => { try { BeginInvoke((Action)delegate { ListsFound(l, mass); }); } catch { } };
        scanner.RefFound = l => { try { BeginInvoke((Action)delegate { RefineryFound(l); }); } catch { } };
        scanner.LoadLessons(Path.Combine(root, "data", "scanner-learned.txt"));
        scanner.Ask = u => { try { string j = Convert.ToBase64String(u.Jpg); BeginInvoke((Action)delegate { if (cfg.scan) TellMining("{\"type\":\"scan-ask\",\"jpg\":\"" + j + "\",\"w\":" + scanner.ScreenWide + ",\"h\":" + scanner.ScreenTall + ",\"guess\":" + u.Guess + "}"); }); } catch { } };
        scanner.Start();
        if (cfg.scan) Log("mining scanner on");
        spotter = new MiningScanner(Log) { PosOnly = true, Enabled = cfg.spot };
        spotter.PosFound = p => { try { BeginInvoke((Action)delegate { SpotFound(p); }); } catch { } };
        spotter.Start();
    }
    MiningScanner spotter;
    void SpotSet(bool on) { cfg.spot = on; SaveSettings(); if (spotter != null) spotter.Enabled = on; Log("position reader " + (on ? "on" : "off") + " (chosen in the app)"); TellHost(); }
    static string Metres(double[] m) { var c = System.Globalization.CultureInfo.InvariantCulture; return "[" + m[0].ToString("0.##", c) + "," + m[1].ToString("0.##", c) + "," + m[2].ToString("0.##", c) + "]"; }
    void SpotFound(PosReader.Spot p)
    {
        if (!cfg.spot || p == null) return;
        try { if (core != null) core.PostWebMessageAsString("{\"type\":\"spot\",\"sys\":" + Metres(p.sys) + (p.local != null ? ",\"body\":\"" + p.local.name + "\",\"at\":" + Metres(p.local.m) : "") + "}"); } catch { }
    }
    MiningScanner scanner;
    ScanLabel scanLabel;
    GuideLabel guideLabel; bool guideSaid;
    int scanWhyLines;
    int scanSent, scanSentAt;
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
    void ScanFound(int v, Rectangle box)
    {
        if (scanLabel == null || !cfg.scan) return;
        bool mine = !RockUp, back = mine && labelRock;
        if (mine) { labelRock = false; if (v != scanSent || back) scanLabel.Clear(); scanLabel.Seen(box); }
        if (v == scanSent && !back && Environment.TickCount - scanSentAt < 15000) return;
        if (v != scanSent) Log("mining scanner read " + v + " (" + scanner.Looks + " follow-up reads, " + scanner.Fulls + " screen searches, " + scanner.Mids + " middle searches, " + scanner.Ms + " ms so far)");
        scanSent = v; scanSentAt = Environment.TickCount;
        TellMining("{\"type\":\"scan\",\"rs\":" + v + (RockUp ? ",\"rock\":true" : "") + "}");
    }
    void ScanLesson(string m)
    {
        if (scanner == null) return; string act = GameOverlay.Field(m, "act") ?? "", ok = "null"; int v;
        if (act == "teach" && int.TryParse(GameOverlay.Field(m, "value"), out v)) { bool y = scanner.Teach(v, m.Contains("\"sure\":true")); ok = y ? "true" : "false"; Log("mining scanner: told a tag says " + v + (y ? ", learned (" + scanner.LessonCount + " answers, digits " + scanner.DigitsKnown + ")" : ", but its digits weren't clear enough to learn from")); }
        else if (act == "skip") { scanner.Skip(); Log("mining scanner: the question was skipped, no more for 10 minutes"); }
        else if (act == "forget") { scanner.ForgetLessons(); Log("mining scanner: forgot what it had learned"); }
        else if (act == "asks") { bool on = m.Contains("\"on\":true"); scanner.SetAsks(on); Log("mining scanner: questions " + (on ? "on" : "off")); }
        TellMining("{\"type\":\"scan-learned\",\"act\":\"" + (act == "teach" || act == "forget" || act == "skip" ? act : "") + "\",\"ok\":" + ok + ",\"n\":" + scanner.LessonCount + ",\"digits\":\"" + scanner.DigitsKnown + "\",\"asks\":" + (scanner.Asks ? "true" : "false") + "}");
    }
    void TellMining(string m)
    {
        try { if (core != null) core.PostWebMessageAsString(m); } catch { }
        DashForm mp;
        if (pops.TryGetValue("mining", out mp) && !mp.IsDisposed && mp.core != null) try { mp.core.PostWebMessageAsString(m); } catch { }
    }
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
        TellMining("{\"type\":\"refinery\",\"place\":\"" + l.place + "\",\"unread\":" + l.unread + ",\"orders\":[" + j + "]}");
    }
    string listSaid = "", holdSaid = ""; int listLines;
    void ListsFound(RockReader.Lists l, int mass)
    {
        if (!cfg.scan) return;
        if (listLines < 200 && l.comp != "" && l.comp.IndexOf('?') < 0 && mass + l.comp != listSaid) { listSaid = mass + l.comp; listLines++; Log("mining scanner read what's in it: " + l.scu + " SCU, " + l.comp.Replace("|", " / ")); }
        if (listLines < 200 && l.used != "" && l.used + l.cap != holdSaid) { holdSaid = l.used + l.cap; listLines++; Log("mining scanner read the hold: " + l.used + " of " + l.cap + " SCU" + (l.cargo != "" ? ", " + l.cargo.Replace("|", " / ") : "")); }
        TellMining("{\"type\":\"rock-lists\",\"mass\":" + mass + ",\"scu\":\"" + l.scu + "\",\"comp\":\"" + l.comp + "\",\"used\":\"" + l.used + "\",\"cap\":\"" + l.cap + "\",\"cargo\":\"" + l.cargo + "\"}");
    }
    string rockSent = ""; int rockSentAt, rockSeen; bool labelRock;
    bool RockUp { get { return rockSeen != 0 && Environment.TickCount - rockSeen < 3000; } }
    void RockFound(RockReader.Rock k)
    {
        if (scanLabel == null || !cfg.scan) return;
        bool back = !labelRock || !RockUp;
        string rock = k.mass + "|" + k.res + "|" + k.side + (k.extract ? "|x" : "");
        if (k.extract) { if (RockUp) scanLabel.Gone(); rockSeen = 0; back = false; }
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
        if (pops.Count > 0) { var hp = new ToolStripMenuItem("Hide popped-out panels"); hp.Checked = AwayNow; hp.Click += delegate { HideAll(!AwayNow); }; menu.Items.Add(hp); }
        bool anyGhost = false;
        foreach (var f in pops.Values) if (!f.IsDisposed && f.ghost) anyGhost = true;
        if (anyGhost)
        {
            var clk = new ToolStripMenuItem("Make the click-through pop-outs clickable again");
            clk.Click += delegate { AllClickable(); };
            menu.Items.Add(clk);
        }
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
        ov.Click += delegate { cfg.overlay = !cfg.overlay; SaveSettings(); if (overlay != null) overlay.On = cfg.overlay; if (guideLabel != null) guideLabel.On = cfg.overlay; Log("game overlay " + (cfg.overlay ? "on" : "off")); TellHost(); };
        menu.Items.Add(ov);
        var cap = new ToolStripMenuItem("Hide from OBS and screenshots");
        cap.Checked = cfg.hideFromCapture;
        cap.Click += delegate { cfg.hideFromCapture = !cfg.hideFromCapture; SaveSettings(); ApplyCapture(); };
        menu.Items.Add(cap);
        var reload = new ToolStripMenuItem("Reload");
        reload.Click += delegate { if (core != null) Go(); };
        menu.Items.Add(reload);
        var report = new ToolStripMenuItem("Save a crash report");
        report.Click += delegate
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { using (var wc = new WebClient()) { wc.Proxy = null; if (!wc.UploadString(Svc + "api/report", "POST", "{}").Contains("\"ok\": true")) SaveReport(); } }
                catch { SaveReport(); }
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

    void BringBack()
    {
        if (tucked) { Tuck(false); return; }
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        if (Windowed) PlaceWindow();
        Show();
        bool top = TopMost; TopMost = true; TopMost = top;
    }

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
            if (u.Scheme == "https" && (h == "id.twitch.tv" || h == "discord.com" || h == "party.citizenspooner.com" || h == "uexcorp.space")) return u.AbsoluteUri;
            if (u.AbsoluteUri == "https://discord.gg/SpoonerCrew" || u.AbsoluteUri == "https://www.twitch.tv/citizenspooner" || u.AbsoluteUri == "https://streamelements.com/citizenspooner/tip") return u.AbsoluteUri;
            if (u.Scheme == "http" && (h == "127.0.0.1" || h == "localhost")) return u.AbsoluteUri;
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
            if (minder != null) minder.Dispose();
            bool got = Monitor.TryEnter(svcLock, 4000);
            try { if (server != null && !server.HasExited) { server.Kill(); Log("service stopped"); } }
            finally { if (got) Monitor.Exit(svcLock); }
        }
        catch { }
        Log("quit");
        Application.Exit();
    }

    static string TabName(string t)
    {
        switch (t) { case "suit": return "On Foot"; case "flight": return "Flight"; case "ground": return "Ground"; case "mfd": return "MFD"; case "fleet": return "Social"; case "map": return "Map"; case "org": return "Org"; case "keys": return "Keybinds"; case "mining": return "Mining"; case "bp": return "Blueprints"; case "custom": return "Custom"; case "server": return "Server"; case "cargo": return "Cargo"; case "trade": return "Trading"; case "hangar": return "Hangar"; case "salvage": return "Salvage"; case "deck": return "Deck"; }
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
            if (d.TryGetValue("tab", out t) && t != null && t.ToString() == "panel")
            {
                object o; string k = null;
                if (d.TryGetValue("mfd", out o) && o != null) k = "mfd:" + o; else if (d.TryGetValue("panel", out o) && o != null) k = "panel:" + o; else if (d.TryGetValue("group", out o) && o != null) k = "group:" + o;
                return IsPanelWin(k) || IsGroupWin(k) ? k : null;
            }
            if (d.TryGetValue("tab", out t) && t != null && Array.IndexOf(TABS, t.ToString()) >= 0)
            {
                object o;
                if (t.ToString() == "org" && d.TryGetValue("org", out o) && o != null && System.Text.RegularExpressions.Regex.IsMatch(o.ToString(), "^[A-Za-z0-9_-]{1,40}$")) return "org:" + o;
                return t.ToString();
            }
        }
        catch { }
        return null;
    }

    void PopOut(string tab)
    {
        if (tab == null || core == null) return;
        if (awayAll) HideAll(false);
        DashForm f;
        if (pops.TryGetValue(tab, out f) && !f.IsDisposed) { f.byHand = true; f.isAway = false; f.BringBack(); return; }
        var inside = new List<string>();
        if (IsPanelWin(tab)) { foreach (var kv in pops) if (IsGroupWin(kv.Key) && !kv.Value.IsDisposed && GroupKeys(kv.Key).Contains(tab)) { kv.Value.byHand = true; kv.Value.isAway = false; kv.Value.BringBack(); return; } }
        else if (IsGroupWin(tab)) { inside = GroupKeys(tab); if (inside.Count < 2) { Log("combined pop-out " + tab + ": no layout kept for it"); SetPopOpen(tab, false); return; } }
        f = new DashForm(tab, this, env); f.byHand = !startPops; f.startOn = openOn; lost.Remove(tab);
        pops[tab] = f;
        if (startPops) f.HandleCreated += delegate { if (startPops) Cloak(f, 1); };
        f.Show(); ApplyAway(); if (startPops) Cloak(f, 0);
        SetPopOpen(tab, true);
        Log("tab in its own window: " + tab + (inside.Count > 0 ? " (" + string.Join(", ", inside.ToArray()) + ")" : ""));
        foreach (var k in inside) if (pops.TryGetValue(k, out f) && !f.IsDisposed) f.CloseSolo();
        TellPopped(); ApplyAway();
    }

    List<string> awayKeys = new List<string>(); bool isAway, awayAll, byHand;
    bool gameWait = true, peek, startPops;
    bool AwayNow { get { return awayAll || (gameWait && !peek); } }
    [DllImport("dwmapi.dll", EntryPoint = "DwmSetWindowAttribute")] static extern int DwmCloak(IntPtr h, int what, ref int v, int size);
    static void Cloak(Form f, int on) { try { DwmCloak(f.Handle, 13, ref on, 4); } catch { } }
    void HideAll(bool on)
    {
        if (gameWait) { awayAll = false; peek = !on; if (on) foreach (var f in pops.Values) f.byHand = false; }
        else awayAll = on;
        Log(on ? "pop-outs hidden" : "pop-outs shown again"); ApplyAway(); TellPopped();
    }
    void AwayMsg(string json)
    {
        try
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); object o; var l = new List<string>();
            if (d.TryGetValue("keys", out o) && o is System.Collections.IEnumerable) foreach (var k in (System.Collections.IEnumerable)o) if (k is string && IsPanelWin((string)k)) l.Add((string)k);
            awayKeys = l; bool told = false;
            if (d.TryGetValue("wait", out o) && o is bool && (bool)o != gameWait)
            {
                gameWait = (bool)o; peek = false; told = true; foreach (var f in pops.Values) f.byHand = false;
                Log(gameWait ? "popped-out panels: put away till the game is on" : "popped-out panels: the game is on");
            }
            ApplyAway(); if (told) TellPopped();
        }
        catch (Exception ex) { Log("panels away: " + ex.Message); }
    }
    void ApplyAway()
    {
        int gone = 0, back = 0;
        foreach (var f in new List<DashForm>(pops.Values))
        {
            if (f.IsDisposed || !f.IsHandleCreated || !(awayAll || f.isAway || IsPanelWin(f.solo) || IsGroupWin(f.solo))) continue;
            var ks = IsGroupWin(f.solo) ? GroupKeys(f.solo) : new List<string> { f.solo };
            bool hide = awayAll || (gameWait && !peek && !f.byHand && (IsPanelWin(f.solo) || IsGroupWin(f.solo))) || (!gameWait && ks.Count > 0 && ks.TrueForAll(k => awayKeys.Contains(k)));
            if (hide && f.Visible) { f.isAway = true; f.Hide(); gone++; }
            else if (!hide && f.isAway) { f.isAway = false; if (!f.Visible) { f.Show(); back++; } }
        }
        if (gone + back > 0) Log("panels following you: " + gone + " put away, " + back + " back");
    }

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
        foreach (var kv in pops) if (!kv.Value.IsDisposed) { open.Add(kv.Key); if (IsGroupWin(kv.Key)) open.AddRange(KeysOf(all, kv.Key)); }
        var shut = new List<Dictionary<string, object>>();
        foreach (var kv in all) if (IsGroupWin(kv.Key) && !pops.ContainsKey(kv.Key) && !lost.ContainsKey(kv.Key)) shut.Add(new Dictionary<string, object> { { "id", kv.Key.Substring(6) }, { "keys", KeysOf(all, kv.Key) } });
        var wins = new List<Dictionary<string, object>>();
        foreach (var kv in pops)
        {
            if (kv.Value.IsDisposed) continue;
            string nm = kv.Value.Text; int dash = nm.IndexOf(" - "); if (dash >= 0) nm = nm.Substring(dash + 3);
            wins.Add(new Dictionary<string, object> { { "id", kv.Key }, { "name", nm }, { "a", kv.Value.SeePct }, { "hover", kv.Value.seeHover }, { "ghost", kv.Value.ghost }, { "scr", Screen.FromControl(kv.Value).DeviceName }, { "vis", kv.Value.Visible }, { "keys", IsGroupWin(kv.Key) ? KeysOf(all, kv.Key) : null } });
        }
        var at = new Dictionary<string, object>(); var gone = new List<object>();
        foreach (var kv in all) { var r = PopRect(kv.Value as Dictionary<string, object>); if (!r.IsEmpty && OnAScreen(r)) at[kv.Key] = Screen.FromRectangle(r).DeviceName; }
        foreach (var k in lost.Keys) gone.Add(new Dictionary<string, object> { { "id", k }, { "keys", IsGroupWin(k) ? KeysOf(all, k) : null } });
        var js = new JavaScriptSerializer();
        try { core.PostWebMessageAsString("{\"type\":\"popped\",\"tabs\":" + js.Serialize(open) + ",\"wins\":" + js.Serialize(wins) + ",\"groups\":" + js.Serialize(shut) + ",\"at\":" + js.Serialize(at) + ",\"lost\":" + js.Serialize(gone) + ",\"hidden\":" + (AwayNow ? "true" : "false") + "}"); } catch { }
    }

    void CloseSolo() { closingSolo = true; Close(); }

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
            natW = w * dpr; natH = h * dpr; natFree = msg.Contains("\"free\":true");
            object o;
            if (d.TryGetValue("name", out o) && o != null && o.ToString().Length > 0 && o.ToString().Length <= 40)
            {
                string was = Text;
                Text = cfg.name + " - " + System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(o.ToString().ToLowerInvariant());
                if (Text != was && owner != null && !owner.IsDisposed) owner.TellPopped();
            }
            if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
            double k = oldW > 0 && saved ? Width / oldW : saved ? Width / natW : 1;
            if (natFree && saved) { Remember(); return; }
            k = Clamp(k, PANEL_MIN, PANEL_MAX);
            int iw = (int)Math.Round(natW * k), ih = (int)Math.Round(natH * k);
            if (iw != Width || ih != Height) Size = new Size(iw, ih);
            Remember();
            Log("panel window " + solo + ": " + iw + "x" + ih + " (" + k.ToString("0.00") + "x)");
        }
        catch { }
    }

    Rectangle moveFrom;
    DropMark mark; DashForm dropOn; string dropSide, dropAt;
    DashForm joining;
    List<object[]> cells = new List<object[]>();
    const double JOIN_GROW = 1.35;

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
    Dictionary<string, object> AsPart()
    {
        if (!IsGroupWin(solo)) return new Dictionary<string, object> { { "k", solo } };
        object o; return PopEntry(ReadPops(), solo).TryGetValue("tree", out o) ? o as Dictionary<string, object> : null;
    }

    DashForm JoinTarget(Native.POINT p)
    {
        if (owner == null || owner.IsDisposed) return null;
        var hit = new Dictionary<IntPtr, DashForm>(); DashForm one = null;
        foreach (var f in owner.pops.Values)
            if (f != this && !f.IsDisposed && f.IsHandleCreated && f.Visible && !f.ghost && f.WindowState == FormWindowState.Normal && CanJoin(f.solo) && f.Bounds.Contains(p.X, p.Y)) { hit[f.Handle] = f; one = f; }
        if (hit.Count < 2) return one;
        int n = 0; DashForm t;
        for (var h = Native.GetTopWindow(IntPtr.Zero); h != IntPtr.Zero && n < 4000; h = Native.GetWindow(h, 2), n++) if (hit.TryGetValue(h, out t)) return t;
        return one;
    }
    void DropLook()
    {
        Native.POINT p; Native.GetCursorPos(out p);
        dropOn = JoinTarget(p);
        if (dropOn == null) { if (mark != null && mark.Visible) mark.Hide(); return; }
        Rectangle b = dropOn.Bounds, box = b; dropAt = null;
        int rim = Math.Min(18, Math.Min(b.Width, b.Height) / 8);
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
    bool DropDone()
    {
        var t = dropOn; dropOn = null;
        if (mark != null) { mark.Close(); mark.Dispose(); mark = null; }
        if (t == null || t.IsDisposed || Bounds == moveFrom) return false;
        string side = dropSide, at = dropAt;
        owner.BeginInvoke((Action)delegate { try { owner.Combine(t, this, side, at); } catch (Exception ex) { owner.Log("combining pop-outs: " + ex.Message); } });
        return true;
    }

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
        PopOut(id);
        if (!s.IsDisposed) s.CloseSolo();
        if (IsGroupWin(s.solo)) ForgetGroup(s.solo);
        TellPopped();
    }

    void TellGroup()
    {
        if (core == null || !IsGroupWin(solo)) return;
        object o; if (!PopEntry(ReadPops(), solo).TryGetValue("tree", out o)) return;
        core.PostWebMessageAsString(new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "type", "group-tree" }, { "tree", o } }));
    }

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

    void Dissolve(DashForm g, string last, string pulled)
    {
        var at = g.Bounds; string id = g.solo;
        if (!g.IsDisposed) g.CloseSolo();
        ForgetGroup(id);
        if (last != null) PopBeside(last, at, false);
        if (pulled != null) PopBeside(pulled, at, true);
        TellPopped();
    }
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
    void KeepClosed(string id)
    {
        var all = ReadPops(); object o;
        PopEntry(all, id)["closed"] = (int)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
        var mine = new HashSet<string>(KeysOf(all, id)); var shut = new List<KeyValuePair<int, string>>();
        foreach (var k in new List<string>(all.Keys))
        {
            if (!IsGroupWin(k) || pops.ContainsKey(k) || lost.ContainsKey(k)) continue;
            bool kept = PopEntry(all, k).TryGetValue("kept", out o) && o is bool && (bool)o;
            if (k != id && mine.SetEquals(KeysOf(all, k))) { if (kept) PopEntry(all, id)["kept"] = true; all.Remove(k); continue; }
            if (kept) continue;
            shut.Add(new KeyValuePair<int, string>(PopEntry(all, k).TryGetValue("closed", out o) && o is int ? (int)o : 0, k));
        }
        shut.Sort(delegate (KeyValuePair<int, string> a, KeyValuePair<int, string> b) { return b.Key.CompareTo(a.Key); });
        for (int i = 6; i < shut.Count; i++) all.Remove(shut[i].Value);
        WritePops(all);
    }

    string PopsPath { get { return Path.Combine(data, "popouts.json"); } }
    Dictionary<string, object> ReadPops()
    {
        foreach (var p in new[] { PopsPath, PopsPath + ".bak" })
            try { if (File.Exists(p)) { var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(p)); if (d != null) return d; } }
            catch { }
        return new Dictionary<string, object>();
    }
    Dictionary<string, object> PopEntry(Dictionary<string, object> all, string tab)
    {
        object o; var e = all.TryGetValue(tab, out o) ? o as Dictionary<string, object> : null;
        if (e == null) { e = new Dictionary<string, object>(); e["pinned"] = true; all[tab] = e; }
        return e;
    }
    void WritePops(Dictionary<string, object> all)
    {
        string t = new JavaScriptSerializer().Serialize(all);
        try { File.WriteAllText(PopsPath + ".new", t); if (File.Exists(PopsPath)) File.Replace(PopsPath + ".new", PopsPath, PopsPath + ".bak", true); else File.Move(PopsPath + ".new", PopsPath); }
        catch { try { File.WriteAllText(PopsPath, t); } catch { } }
    }

    Screen startOn;
    readonly Dictionary<string, bool> lost = new Dictionary<string, bool>();
    readonly Dictionary<string, Rectangle> homes = new Dictionary<string, Rectangle>(), seenAt = new Dictionary<string, Rectangle>();
    readonly Dictionary<string, string> homeScr = new Dictionary<string, string>();
    string scrSig; DateTime scrAt; bool scrMoved;

    static bool OnAScreen(Rectangle r)
    {
        if (r.Width < 1 || r.Height < 1) return false;
        foreach (var s in Screen.AllScreens) { var i = Rectangle.Intersect(s.WorkingArea, r); if (i.Width >= Math.Min(120, r.Width) && i.Height >= Math.Min(60, r.Height)) return true; }
        return false;
    }
    static Rectangle PopRect(Dictionary<string, object> e)
    {
        object x, y, w, h;
        if (e == null || !e.TryGetValue("x", out x) || !e.TryGetValue("y", out y) || !e.TryGetValue("w", out w) || !e.TryGetValue("h", out h) || !(x is int) || !(y is int) || !(w is int) || !(h is int) || (int)w < 1 || (int)h < 1) return Rectangle.Empty;
        return new Rectangle((int)x, (int)y, (int)w, (int)h);
    }
    bool AwayFromScreens(string tab) { var r = PopRect(PopEntry(ReadPops(), tab)); return !r.IsEmpty && !OnAScreen(r); }
    static Screen ScreenOf(string dev) { foreach (var s in Screen.AllScreens) if (string.Equals(s.DeviceName, dev, StringComparison.OrdinalIgnoreCase)) return s; return null; }
    static Rectangle OnScreen(Rectangle r, Screen to)
    {
        Rectangle a = Screen.FromRectangle(r).WorkingArea, b = to.WorkingArea;
        double k = Math.Min(1, Math.Min((double)b.Width / r.Width, (double)b.Height / r.Height));
        int w = (int)(r.Width * k), h = (int)(r.Height * k);
        bool was = OnAScreen(r);
        int x = was ? b.Left + (int)((double)(r.Left - a.Left) / a.Width * b.Width) : b.Left + (b.Width - w) / 2, y = was ? b.Top + (int)((double)(r.Top - a.Top) / a.Height * b.Height) : b.Top + (b.Height - h) / 2;
        return new Rectangle(Math.Max(b.Left, Math.Min(b.Right - w, x)), Math.Max(b.Top, Math.Min(b.Bottom - h, y)), w, h);
    }
    void PutPop(string tab, Rectangle r) { var all = ReadPops(); var e = PopEntry(all, tab); e["x"] = r.X; e["y"] = r.Y; e["w"] = r.Width; e["h"] = r.Height; WritePops(all); }
    void PopOn(string tab, string dev)
    {
        if (tab == null) return;
        Screen to = string.IsNullOrEmpty(dev) ? null : ScreenOf(dev);
        lost.Remove(tab);
        if (to == null) { PopOut(tab); return; }
        DashForm f;
        if (pops.TryGetValue(tab, out f) && !f.IsDisposed) { f.Bounds = OnScreen(f.Bounds, to); f.Remember(); PopOut(tab); TellPopped(); return; }
        var r = PopRect(PopEntry(ReadPops(), tab));
        if (!r.IsEmpty) PutPop(tab, OnScreen(r, to));
        openOn = to; try { PopOut(tab); } finally { openOn = null; }
    }
    Screen openOn;

    bool DashMsg(string msg)
    {
        string t = msg.Contains("\"type\":\"pops-get\"") ? "get" : msg.Contains("\"type\":\"pops-set\"") ? "set" : msg.Contains("\"type\":\"pops-open\"") ? "open"
            : msg.Contains("\"type\":\"pop-shut\"") ? "shut" : msg.Contains("\"type\":\"pop-here\"") ? "here" : msg.Contains("\"type\":\"save-file\"") ? "save" : null;
        if (t == null) return false;
        BeginInvoke((Action)delegate { try { DashDo(t, msg); } catch (Exception ex) { Log("dash " + t + ": " + ex.Message); } });
        return true;
    }
    static readonly System.Text.RegularExpressions.Regex ASK = new System.Text.RegularExpressions.Regex("^[a-z0-9]{1,12}$");
    void DashDo(string t, string msg)
    {
        var js = new JavaScriptSerializer { MaxJsonLength = 4000000 }; var d = js.Deserialize<Dictionary<string, object>>(msg); object o;
        string ask = d.TryGetValue("ask", out o) && o is string && ASK.IsMatch((string)o) ? (string)o : "", key = d.TryGetValue("key", out o) ? o as string : null;
        if (t == "get")
        {
            var all = ReadPops(); var w = new Dictionary<string, object>();
            foreach (var kv in all) if (Array.IndexOf(TABS, kv.Key) >= 0 || IsPanelWin(kv.Key) || IsGroupWin(kv.Key)) { var e = kv.Value as Dictionary<string, object>; if (e != null) w[kv.Key] = e; }
            var sc = new List<object>(); foreach (var s in Screen.AllScreens) sc.Add(new Dictionary<string, object> { { "n", ScreenNo(s) }, { "x", s.Bounds.X }, { "y", s.Bounds.Y }, { "w", s.Bounds.Width }, { "h", s.Bounds.Height }, { "main", s.Primary } });
            Say(js.Serialize(new Dictionary<string, object> { { "type", "pops-all" }, { "ask", ask }, { "wins", w }, { "screens", sc } }));
        }
        else if (t == "set")
        {
            var wins = d.TryGetValue("wins", out o) ? o as Dictionary<string, object> : null; if (wins == null || wins.Count > 200) return;
            foreach (var f in new List<DashForm>(pops.Values)) if (!f.IsDisposed && !IsOrgWin(f.solo)) f.CloseSolo();
            lost.Clear(); homes.Clear(); seenAt.Clear(); homeScr.Clear();
            var all = ReadPops(); foreach (var k in new List<string>(all.Keys)) if (Array.IndexOf(TABS, k) >= 0 || IsPanelWin(k) || IsGroupWin(k)) all.Remove(k);
            foreach (var kv in wins)
            {
                bool g = IsGroupWin(kv.Key); if (!g && !IsPanelWin(kv.Key) && Array.IndexOf(TABS, kv.Key) < 0) continue;
                var q = kv.Value as Dictionary<string, object>; if (q == null) continue;
                var e = new Dictionary<string, object> { { "pinned", true }, { "open", false } };
                foreach (var n in new[] { "x", "y", "w", "h", "nw", "nh", "see" }) if (q.TryGetValue(n, out o) && o is int && Math.Abs((long)(int)o) <= 100000) e[n] = o;
                foreach (var n in new[] { "pinned", "hover", "ghost" }) if (q.TryGetValue(n, out o) && o is bool) e[n] = o;
                if (g) { object tree = q.TryGetValue("tree", out o) ? PlainTree(o, 0) : null; int n = KeysIn(tree, 0).Count; if (n < 2 || n > 24) continue; e["tree"] = tree; e["kept"] = true; }
                all[kv.Key] = e;
            }
            WritePops(all); int back = 0;
            if (d.TryGetValue("open", out o) && o is System.Collections.IEnumerable)
            {
                startPops = true;
                try { foreach (var k in (System.Collections.IEnumerable)o) { string s = k as string; if (s == null || !all.ContainsKey(s) || (Array.IndexOf(TABS, s) < 0 && !IsPanelWin(s) && !IsGroupWin(s))) continue; if (AwayFromScreens(s)) { SetPopOpen(s, true); lost[s] = false; } else { PopOut(s); back++; } } }
                finally { startPops = false; }
            }
            Log("dash: " + wins.Count + " window places put in, " + back + " opened"); TellPopped();
            Say("{\"type\":\"pops-done\",\"ask\":\"" + ask + "\"}");
        }
        else if (t == "open") { if (d.TryGetValue("keys", out o) && o is System.Collections.IEnumerable) foreach (var k in (System.Collections.IEnumerable)o) { string s = k as string; if (s != null && (Array.IndexOf(TABS, s) >= 0 || IsPanelWin(s) || (IsGroupWin(s) && ReadPops().ContainsKey(s))) && !AwayFromScreens(s)) PopOut(s); } }
        else if (t == "shut")
        {
            foreach (var kv in new List<KeyValuePair<string, DashForm>>(pops)) if ((key == "*" || key == kv.Key) && !kv.Value.IsDisposed) kv.Value.CloseSolo();
            if (key != null && key != "*" && lost.Remove(key)) SetPopOpen(key, false);
            TellPopped();
        }
        else if (t == "here" && key != null)
        {
            Screen to = Screen.FromControl(this); DashForm f;
            if (pops.TryGetValue(key, out f) && !f.IsDisposed) { f.byHand = true; f.isAway = false; f.Bounds = OnScreen(Screen.FromControl(f).DeviceName == to.DeviceName ? Middle(f.Bounds, to) : f.Bounds, to); f.Remember(); f.BringBack(); TellPopped(); }
            else if (lost.ContainsKey(key)) PopOn(key, to.DeviceName);
        }
        else if (t == "save")
        {
            string name = d.TryGetValue("name", out o) ? o as string : null, text = d.TryGetValue("text", out o) ? o as string : null; bool ok = false;
            bool tap = Native.RealTap(); if (!tap) Log("saving a layout: asked for with no tap on the app - not saved");
            if (tap && text != null && text.Length < 1000000 && text.StartsWith("{\"app\":\"spooner-dash\""))
                try
                {
                    var sb = new System.Text.StringBuilder(); foreach (char c in name ?? "") if (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_') sb.Append(c);
                    string nm = sb.ToString().Trim(); if (nm.Length > 24) nm = nm.Substring(0, 24).Trim(); if (nm == "") nm = "layout";
                    string dir = Downloads(), p = Path.Combine(dir, nm + ".spooner-layout.json"); for (int i = 2; File.Exists(p) && i < 1000; i++) p = Path.Combine(dir, nm + " " + i + ".spooner-layout.json");
                    File.WriteAllText(p, text, new System.Text.UTF8Encoding(false)); ok = true; Log("a layout saved in Downloads");
                    if (Environment.GetEnvironmentVariable("SPOONER_NO_EXPLORER") == null) Process.Start("explorer.exe", "/select,\"" + p + "\"");
                }
                catch (Exception ex) { Log("saving a layout: " + ex.Message); }
            Say("{\"type\":\"saved-file\",\"ask\":\"" + ask + "\",\"ok\":" + (ok ? "true" : "false") + "}");
        }
    }
    void Say(string json) { try { if (core != null) core.PostWebMessageAsString(json); } catch { } }
    static Rectangle Middle(Rectangle r, Screen s) { var b = s.WorkingArea; return new Rectangle(b.Left + (b.Width - r.Width) / 2, b.Top + (b.Height - r.Height) / 2, r.Width, r.Height); }
    static object PlainTree(object node, int deep)
    {
        var d = node as Dictionary<string, object>; object o; if (d == null || deep > 9) return null;
        if (d.TryGetValue("k", out o) && o is string) return IsPanelWin((string)o) ? new Dictionary<string, object> { { "k", o } } : null;
        string way = d.TryGetValue("d", out o) ? o as string : null; if (way != "r" && way != "c") return null;
        var c = new List<object>(); var s = new List<object>(); object l, z; if (!d.TryGetValue("c", out l) || !(l is System.Collections.IList)) return null;
        var sizes = d.TryGetValue("s", out z) ? z as System.Collections.IList : null; int i = 0;
        foreach (var x in (System.Collections.IList)l) { var y = PlainTree(x, deep + 1); double n = 100; if (sizes != null && i < sizes.Count) try { n = Convert.ToDouble(sizes[i]); } catch { } if (y != null) { c.Add(y); s.Add(n > 0 && n < 100000 ? n : 100); } i++; }
        return c.Count > 1 ? new Dictionary<string, object> { { "d", way }, { "c", c }, { "s", s } } : c.Count == 1 ? c[0] : null;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
    static string Downloads()
    {
        IntPtr p = IntPtr.Zero;
        try { if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out p) == 0) { string s = Marshal.PtrToStringUni(p); if (Directory.Exists(s)) return s; } }
        catch { }
        finally { if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p); }
        return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    }

    void ScreenWatch()
    {
        if (gone || IsDisposed || Disposing) return;
        var sig = ""; foreach (var s in Screen.AllScreens) sig += s.DeviceName + s.Bounds + ";";
        string test = ScreensForTest(); if (test != null) sig += test;
        if (scrSig == null) scrSig = sig;
        if (sig != scrSig) { scrSig = sig; scrAt = DateTime.UtcNow; scrMoved = true; return; }
        if (scrMoved) { if ((DateTime.UtcNow - scrAt).TotalSeconds < 4) return; scrMoved = false; ScreensSettled(); return; }
        bool tell = false;
        foreach (var kv in pops)
        {
            if (kv.Value.IsDisposed || !kv.Value.IsHandleCreated || kv.Value.WindowState == FormWindowState.Minimized) continue;
            Rectangle b = kv.Value.Bounds, was; if (seenAt.TryGetValue(kv.Key, out was) && was == b && (!homes.TryGetValue(kv.Key, out was) || was != b))
            {
                string dev = Screen.FromRectangle(b).DeviceName, old; homes[kv.Key] = b; if (!homeScr.TryGetValue(kv.Key, out old) || old != dev) { homeScr[kv.Key] = dev; tell = true; }
            }
            seenAt[kv.Key] = b;
        }
        if (tell) TellPopped();
    }
    string ScreensForTest() { try { string p = Path.Combine(data, "test-screen-gone.txt"); return cfg.port != 7820 && cfg.port != 7880 && File.Exists(p) ? File.ReadAllText(p).Trim() : null; } catch { return null; } }
    bool Gone(string dev) { return ScreenOf(dev) == null || dev == ScreensForTest(); }
    void ScreensSettled()
    {
        int shut = 0, back = 0;
        foreach (var kv in new List<KeyValuePair<string, DashForm>>(pops))
        {
            Rectangle h; string dev; if (kv.Value.IsDisposed || IsOrgWin(kv.Key) || !homes.TryGetValue(kv.Key, out h) || !homeScr.TryGetValue(kv.Key, out dev) || !Gone(dev)) continue;
            if (ScreensForTest() == null && OnAScreen(h)) continue;
            bool hand = kv.Value.byHand; lost[kv.Key] = hand; kv.Value.CloseSolo(); PutPop(kv.Key, h); SetPopOpen(kv.Key, true); lostOn[kv.Key] = dev; shut++;
        }
        foreach (var k in new List<string>(lost.Keys))
        {
            string dev; if (AwayFromScreens(k) || (lostOn.TryGetValue(k, out dev) && dev == ScreensForTest())) continue;
            bool hand = lost[k]; lost.Remove(k); lostOn.Remove(k); startPops = true; try { PopOut(k); } finally { startPops = false; }
            DashForm f; if (hand && pops.TryGetValue(k, out f)) { f.byHand = true; ApplyAway(); } back++;
        }
        seenAt.Clear(); if (shut + back == 0) return;
        Log("screens changed: " + shut + " pop-outs closed with theirs, " + back + " back"); TellPopped();
        if (shut > 0) Say("{\"type\":\"pops-lost\",\"n\":" + shut + "}"); else Say("{\"type\":\"pops-back\",\"n\":" + back + "}");
    }
    readonly Dictionary<string, string> lostOn = new Dictionary<string, string>();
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
        cfg.pinned = !(e.TryGetValue("pinned", out o) && o is bool) || (bool)o;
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

    System.Windows.Forms.Timer retry;
    ulong lastNav;
    readonly HashSet<ulong> waitNavs = new HashSet<ulong>();
    void StopRetry() { if (retry != null) { retry.Stop(); retry.Dispose(); retry = null; } }
    protected override void OnFormClosed(FormClosedEventArgs e) { StopRetry(); base.OnFormClosed(e); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        Unpin();
        if (Solo)
        {
            if (closingSolo || e.CloseReason == CloseReason.UserClosing) { if (owner != null && !owner.IsDisposed) owner.PopClosed(solo); }
            base.OnFormClosing(e);
            return;
        }
        if (e.CloseReason == CloseReason.TaskManagerClosing && !gone) { e.Cancel = true; BeginInvoke((Action)Quit); return; }
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; if (Windowed) BeginInvoke((Action)Quit); return; }
        base.OnFormClosing(e);
    }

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
                if (d.TryGetValue("spot", out v) && v is bool) cfg.spot = (bool)v;
                if (d.TryGetValue("bind", out v) && v != null) cfg.bind = v.ToString();
                if (d.TryGetValue("wide", out v) && v != null) cfg.wide = v.ToString();
                if (d.TryGetValue("tall", out v) && v != null) cfg.tall = v.ToString();
                if (d.TryGetValue("filled", out v) && v is bool) cfg.filled = (bool)v;
            }
        }
        catch (Exception e) { Log("window.json unreadable, using defaults: " + e.Message); }
        if (!Solo) SaveSettings();
    }

    void SaveSettings()
    {
        if (Solo) { SavePop(); return; }
        try
        {
            var d = new Dictionary<string, object>();
            d["monitor"] = cfg.monitor; d["hideFromCapture"] = cfg.hideFromCapture; d["python"] = cfg.python; d["devTools"] = cfg.devTools;
            d["port"] = cfg.port; d["name"] = cfg.name; d["mode"] = cfg.mode;
            d["filled"] = cfg.filled; d["winX"] = cfg.winX; d["winY"] = cfg.winY; d["winW"] = cfg.winW; d["winH"] = cfg.winH; d["pinned"] = cfg.pinned; d["bind"] = cfg.bind; d["overlay"] = cfg.overlay; d["overlaySize"] = cfg.overlaySize; d["scan"] = cfg.scan; d["spot"] = cfg.spot; d["wide"] = cfg.wide; d["tall"] = cfg.tall;
            File.WriteAllText(settingsPath, new JavaScriptSerializer().Serialize(d));
        }
        catch { }
    }

    void Log(string s)
    {
        try { File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss  ") + s + "\r\n"); } catch { }
    }
}
