using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Management;
using Microsoft.Win32;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Automation;

// Localhost / LAN input-control portal.
//   Portal.exe [port] [bind]        default 5225 0.0.0.0 (open on LAN)
//   Portal.exe 5225 127.0.0.1       listen on localhost only
//
// Serves a page that toggles individual keys and mouse parts on/off. State is
// held in this process and stays until you turn it off from the page (or the
// process exits). Low-level hooks die with the process, so a kill frees
// everything.
//
// IMPORTANT: hooks are per-session. This must run inside the interactive
// console session (session 1), not a service/session-0 context.
//
// Safety: Ctrl+Alt+Del is the secure attention sequence and can never be
// blocked. Ctrl+Alt+F12 is a hidden release-everything combo handled by the
// hook before it swallows anything.
class Program
{
    const int WH_KEYBOARD_LL = 13;
    const int WH_MOUSE_LL = 14;

    delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
    static extern IntPtr GetModuleHandle(string lpModuleName);
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")]
    static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")]
    static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")]
    static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")]
    static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    [DllImport("user32.dll")]
    static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    [DllImport("user32.dll")]
    static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);
    [DllImport("user32.dll")]
    static extern bool LockWorkStation();
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("powrprof.dll", SetLastError = true)]
    static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);
    [DllImport("psapi.dll", SetLastError = true)]
    static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION pPerformanceInformation, uint cb);
    [DllImport("kernel32.dll")]
    static extern ulong GetTickCount64();
    [DllImport("ntdll.dll")]
    static extern int NtSuspendProcess(IntPtr processHandle);
    [DllImport("ntdll.dll")]
    static extern int NtResumeProcess(IntPtr processHandle);

    // Live input dashboard backend: XInput gamepad polling (keyboard + mouse are
    // captured in-process by the existing low-level hooks below).
    [StructLayout(LayoutKind.Sequential)]
    struct XINPUT_GAMEPAD
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX;
        public short sThumbLY;
        public short sThumbRX;
        public short sThumbRY;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct XINPUT_STATE
    {
        public uint dwPacketNumber;
        public XINPUT_GAMEPAD Gamepad;
    }
    [DllImport("xinput1_4.dll")]
    static extern int XInputGetState(int dwUserIndex, out XINPUT_STATE pState);

    [StructLayout(LayoutKind.Sequential)]
    struct PERFORMANCE_INFORMATION
    {
        public uint cb;
        public UIntPtr CommitTotal;
        public UIntPtr CommitLimit;
        public UIntPtr CommitPeak;
        public UIntPtr PhysicalTotal;
        public UIntPtr PhysicalAvailable;
        public UIntPtr SystemCache;
        public UIntPtr KernelTotal;
        public UIntPtr KernelPaged;
        public UIntPtr KernelNonpaged;
        public UIntPtr PageSize;
        public uint HandleCount;
        public uint ProcessCount;
        public uint ThreadCount;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    class MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
        public MEMORYSTATUSEX() { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)); }
    }

    static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
    static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
    const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;

    [StructLayout(LayoutKind.Sequential)]
    struct KBDLLHOOKSTRUCT
    {
        public int vkCode; public int scanCode; public int flags; public int time; public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT
    {
        public int x; public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MSLLHOOKSTRUCT
    {
        public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr dwExtraInfo;
    }

    static readonly object gate = new object();
    static readonly HashSet<string> active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<int> blockVks = new HashSet<int>();
    static bool mL, mR, mM, mWheel, mMove, mX1, mX2;
    static bool allKeyboard, allMouse;
    static IntPtr kbHook, msHook;
    static LowLevelProc kbProc, msProc;

    // ---- live input capture (backend sensor for the Live Dashboard) ----------
    // The existing keyboard/mouse low-level hooks feed an in-memory ring buffer.
    // A polling thread samples XInput for gamepads. /api/input/live long-polls
    // this buffer, so the page renders real OS input with no file I/O and no
    // per-key process startup. Multiple simultaneous keys are separate events.
    sealed class InputEvt { public long Seq; public string Json; }
    sealed class InputPadRuntime
    {
        public bool Connected;
        public string Id = "";
        public float[] Buttons = new float[17];
        public bool[] Pressed = new bool[17];
        public float[] Axes = new float[4];
    }
    static readonly object inputGate = new object();
    static long inputSeq;
    static long inputWake;
    static readonly List<InputEvt> inputEvents = new List<InputEvt>();
    static readonly HashSet<string> inputKeysDown = new HashSet<string>();
    static readonly bool[] inputMouseDown = new bool[5];
    static int inputMouseX, inputMouseY;
    static bool inputMouseDirty;
    static readonly InputPadRuntime[] inputPads = new InputPadRuntime[4];
    static long inputLastMouseWake;
    static bool inputXInputOk = true;
    static Thread inputMonitorThread;
    static string logPath;
    static string lanText = "";
    static int listenPort = 5225;
    static string uploadsDir;
    // Local password verifier and browser sessions protect every mutating route.
    static string authConfigPath = "";
    static string sessionStorePath = "";
    sealed class PortalUser
    {
        public string Username;
        public string Role;
        public byte[] Salt;
        public byte[] Hash;
    }
    static readonly Dictionary<string, PortalUser> authUsers = new Dictionary<string, PortalUser>(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, string> sessionUsers = new Dictionary<string, string>(StringComparer.Ordinal);
    static bool authConfigured = false;
    static readonly object authGate = new object();
    static readonly Playground.Security.SessionManager sessionMgr = new Playground.Security.SessionManager(TimeSpan.FromDays(365));

    // Remap tables (in memory). Keys are VK codes; mouse buttons are names.
    static readonly Dictionary<int, int> keyRemap = new Dictionary<int, int>();
    static readonly Dictionary<string, string> mouseRemap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<int> remapDown = new HashSet<int>();
    static readonly HashSet<string> mouseRemapDown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static readonly UIntPtr INJECT_TAG = new UIntPtr(0x50524D50);

    // Media playback state. One clip at a time; the page owns start/stop.
    static readonly object mediaGate = new object();
    static volatile bool mediaActive;
    static string mediaFile = "";
    static string mediaKind = "";
    static bool mediaLoop = true;
    static int mediaGen;
    // Player processes owned by each playback generation, so stop/relaunch only
    // touches the current clip and never another clip's windows.
    static readonly Dictionary<int, List<int>> genPids = new Dictionary<int, List<int>>();
    static readonly object genPidsGate = new object();
    // Keys the player swallows while a clip is running (so it cannot be closed
    // from the keyboard): ESC, F4 (Alt+F4), F11. Ctrl+W is handled separately.
    static readonly HashSet<int> shieldKeys = new HashSet<int> { 0x1B, 0x73, 0x7A };

    // System state: monitor power and volume (volume lives in Windows; we only
    // remember the mute pre-state).
    static readonly object sysGate = new object();
    static bool screenOff;
    static bool muted;
    static bool taskbarHidden;
    static double volBeforeMute = 0.5;

    // Live PC performance monitor (CPU / GPU / RAM / FPS / Temps / Disk / Net) + Corner OSD.
    static readonly object perfGate = new object();
    static Form mainForm;
    static OsdForm osdForm;
    static volatile bool osdVisible;
    static long lastPerfReqTicks;
    static long lastPerfSampleTicks;
    static string perfJsonCache = "";
    static string osdTextCache = "";
    static readonly AutoResetEvent perfWake = new AutoResetEvent(false);
    static readonly string[] rtssPaths = {
        @"C:\Program Files (x86)\RivaTuner Statistics Server\RTSS.exe",
        @"C:\Program Files\RivaTuner Statistics Server\RTSS.exe"
    };
    static readonly string[] abPaths = {
        @"C:\Program Files (x86)\MSI Afterburner\MSIAfterburner.exe",
        @"C:\Program Files\MSI Afterburner\MSIAfterburner.exe"
    };

    static readonly Dictionary<string, int[]> NameToVk = BuildMap();
    static readonly Dictionary<int, string> VkToName = BuildReverse();

    static Dictionary<int, string> BuildReverse()
    {
        var d = new Dictionary<int, string>();
        foreach (var kv in NameToVk)
            foreach (int v in kv.Value)
                if (!d.ContainsKey(v)) d[v] = kv.Key;
        return d;
    }

    static Dictionary<string, int[]> BuildMap()
    {
        var d = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
        for (char c = 'A'; c <= 'Z'; c++) d[c.ToString()] = new[] { (int)c };
        for (char c = '0'; c <= '9'; c++) d[c.ToString()] = new[] { (int)c };
        for (int i = 1; i <= 12; i++) d["F" + i] = new[] { 0x6F + i };            // F1 = 0x70
        d["SPACE"] = new[] { 0x20 }; d["ENTER"] = new[] { 0x0D }; d["TAB"] = new[] { 0x09 };
        d["ESC"] = new[] { 0x1B }; d["BACKSPACE"] = new[] { 0x08 };
        d["UP"] = new[] { 0x26 }; d["DOWN"] = new[] { 0x28 };
        d["LEFT"] = new[] { 0x25 }; d["RIGHT"] = new[] { 0x27 };
        d["INSERT"] = new[] { 0x2D }; d["DELETE"] = new[] { 0x2E };
        d["HOME"] = new[] { 0x24 }; d["END"] = new[] { 0x23 };
        d["PGUP"] = new[] { 0x21 }; d["PGDN"] = new[] { 0x22 };
        d["CAPS"] = new[] { 0x14 }; d["NUMLOCK"] = new[] { 0x90 }; d["SCROLLLOCK"] = new[] { 0x91 };
        d["PRINTSCREEN"] = new[] { 0x2C }; d["PAUSE"] = new[] { 0x13 }; d["APPS"] = new[] { 0x5D };
        d["MENU"] = new[] { 0x5D }; d["HELP"] = new[] { 0x2F }; d["CLEAR"] = new[] { 0x0C };
        // Punctuation (OEM keys)
        d["SEMICOLON"] = new[] { 0xBA }; d["APOSTROPHE"] = new[] { 0xDE };
        d["COMMA"] = new[] { 0xBC }; d["PERIOD"] = new[] { 0xBE };
        d["SLASH"] = new[] { 0xBF }; d["BACKSLASH"] = new[] { 0xDC };
        d["LBRACKET"] = new[] { 0xDB }; d["RBRACKET"] = new[] { 0xDD };
        d["MINUS"] = new[] { 0xBD }; d["EQUALS"] = new[] { 0xBB }; d["BACKTICK"] = new[] { 0xC0 };
        // Numeric keypad
        for (int i = 0; i <= 9; i++) d["NUM" + i] = new[] { 0x60 + i };
        d["NUMDIV"] = new[] { 0x6F }; d["NUMMUL"] = new[] { 0x6A };
        d["NUMSUB"] = new[] { 0x6D }; d["NUMADD"] = new[] { 0x6B };
        d["NUMDOT"] = new[] { 0x6E }; d["NUMSEP"] = new[] { 0x6C };
        // Media / browser keys
        d["MEDIAMUTE"] = new[] { 0xAD }; d["MEDIAVOLDN"] = new[] { 0xAE }; d["MEDIAVOLUP"] = new[] { 0xAF };
        d["MEDIANEXT"] = new[] { 0xB0 }; d["MEDIAPREV"] = new[] { 0xB1 };
        d["MEDIASTOP"] = new[] { 0xB2 }; d["MEDIAPLAY"] = new[] { 0xB3 };
        d["LAUNCHMAIL"] = new[] { 0xB4 }; d["LAUNCHMEDIA"] = new[] { 0xB5 };
        d["BROWSERBACK"] = new[] { 0xA6 }; d["BROWSERFWD"] = new[] { 0xA7 };
        d["BROWSERREFRESH"] = new[] { 0xA8 }; d["BROWSERHOME"] = new[] { 0xAC };
        // Physical keys report the left/right variants; include the generic codes too.
        d["CTRL"] = new[] { 0x11, 0xA2, 0xA3 };
        d["ALT"] = new[] { 0x12, 0xA4, 0xA5 };
        d["SHIFT"] = new[] { 0x10, 0xA0, 0xA1 };
        d["WIN"] = new[] { 0x5B, 0x5C };
        return d;
    }

    static void RebuildBlocked()
    {
        blockVks.Clear();
        foreach (var n in active)
            foreach (var v in NameToVk[n]) blockVks.Add(v);
    }

    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            if (!e.Name.StartsWith("System.Management.Automation,", StringComparison.OrdinalIgnoreCase)) return null;
            string gacRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "Microsoft.NET\\assembly\\GAC_MSIL\\System.Management.Automation");
            if (!Directory.Exists(gacRoot)) return null;
            foreach (string versionDir in Directory.GetDirectories(gacRoot))
            {
                string powershellAssembly = Path.Combine(versionDir, "System.Management.Automation.dll");
                if (File.Exists(powershellAssembly)) return Assembly.LoadFrom(powershellAssembly);
            }
            return null;
        };
        try { SetProcessDPIAware(); } catch { }
        int port = 5225;
        string bind = "0.0.0.0";
        if (args.Length > 0) int.TryParse(args[0], out port);
        if (args.Length > 1 && !string.IsNullOrWhiteSpace(args[1])) bind = args[1];

        logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "portal.log");
        Directory.CreateDirectory(Path.GetDirectoryName(logPath));

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
        {
            Log("CRASH ThreadException: " + e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
        {
            Log("CRASH UnhandledException (terminating=" + e.IsTerminating + "): " + e.ExceptionObject);
        };
        Application.ApplicationExit += delegate(object s, EventArgs e)
        {
            PowerShellConsole.StopAll();
            Log("STOP ApplicationExit");
        };
        listenPort = port;
        uploadsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "uploads");
        Directory.CreateDirectory(uploadsDir);

        authConfigPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "portal-auth.dat");
        sessionStorePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "portal-sessions.dat");
        LoadAuthConfig();
        LoadPersistedSessions();

        IPAddress bindIp;
        if (bind == "0.0.0.0" || bind == "*") bindIp = IPAddress.Any;
        else if (!IPAddress.TryParse(bind, out bindIp)) bindIp = IPAddress.Any;

        lanText = BuildLanList(port, bindIp);
        if (bindIp.Equals(IPAddress.Any)) EnsureFirewallRule(port);

        TcpListener listener;
        try
        {
            listener = new TcpListener(bindIp, port);
            listener.Start();
            // Keep children (Player, ...) from inheriting the listening
            // socket. .NET Framework Process.Start inherits handles, so an inherited
            // copy keeps the port bound -- and swallowing connections into a dead
            // backlog -- long after this process exits. HANDLE_FLAG_INHERIT = 0x1.
            try { SetHandleInformation(listener.Server.Handle, 0x00000001, 0); } catch { }
        }
        catch
        {
            Log("port " + port + " busy; opening existing portal");
            try { Process.Start("http://localhost:" + port + "/"); } catch { }
            return;
        }

        if (!SafeMode)
        {
            kbProc = KbHook; msProc = MsHook;
            kbHook = SetWindowsHookEx(WH_KEYBOARD_LL, kbProc, GetModuleHandle(null), 0);
            msHook = SetWindowsHookEx(WH_MOUSE_LL, msProc, GetModuleHandle(null), 0);
            for (int pi = 0; pi < inputPads.Length; pi++) inputPads[pi] = new InputPadRuntime();
            inputMonitorThread = new Thread(InputMonitorLoop);
            inputMonitorThread.IsBackground = true;
            inputMonitorThread.Start();
            var fgUrlThread = new Thread(FgUrlResolverLoop);
            fgUrlThread.IsBackground = true;
            fgUrlThread.Start();
        }
        else
        {
            Log("SAFE_MODE=1: global keyboard/mouse hooks disabled");
        }
        int session = -1;
        try { session = Process.GetCurrentProcess().SessionId; } catch { }
        Log("START port=" + port + " bind=" + bind + " session=" + session +
            " safeMode=" + SafeMode +
            " keyboardHook=" + (kbHook != IntPtr.Zero) + " mouseHook=" + (msHook != IntPtr.Zero) +
            " auth=" + (authConfigured ? "password" : "setup-required"));

        var server = new Thread(delegate() { Serve(listener); });
        server.IsBackground = true;

        server.Start();

        var form = new Form();
        mainForm = form;
        form.FormBorderStyle = FormBorderStyle.None;
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new System.Drawing.Point(-4000, -4000);
        form.Size = new System.Drawing.Size(1, 1);
        form.Opacity = 0;
        form.Load += delegate
        {
            Log("ready http://localhost:" + port + "/  LAN: " + lanText);
            var monThread = new Thread(MonitorLoop);
            monThread.IsBackground = true;
            monThread.Start();
        };
        form.FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            Log("STOP FormClosing reason=" + e.CloseReason);
        };
        Application.Run(form);
    }

    static readonly bool SafeMode = Environment.GetEnvironmentVariable("PLAYGROUND_SAFE_MODE") == "1";
    static readonly string SafeDataRoot = Environment.GetEnvironmentVariable("PLAYGROUND_DATA_ROOT") ?? "";

    static bool IsPathAllowed(string candidate)
    {
        if (!SafeMode) return true;
        if (string.IsNullOrWhiteSpace(SafeDataRoot) || string.IsNullOrWhiteSpace(candidate)) return false;
        try
        {
            string root = Path.GetFullPath(SafeDataRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(candidate);
            if (full.StartsWith(@"\\", StringComparison.Ordinal)) return false;
            return full.Equals(root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
                || full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    static void EnsureFirewallRule(int port)
    {
        if (SafeMode) { Log("SAFE_MODE=1: firewall modification skipped"); return; }
        try
        {
            RunHidden("netsh", "advfirewall firewall delete rule name=\"PrankShow Portal\"");
            RunHidden("netsh", "advfirewall firewall add rule name=\"PrankShow Portal\" dir=in action=allow protocol=TCP localport=" + port + " profile=any");
        }
        catch { }
    }

    static string BuildLanList(int port, IPAddress bindIp)
    {
        if (bindIp.Equals(IPAddress.Loopback)) return "";
        var sb = new StringBuilder();
        try
        {
            foreach (var ip in Dns.GetHostAddresses(Dns.GetHostName()))
            {
                if (ip.AddressFamily != AddressFamily.InterNetwork) continue;
                if (IPAddress.IsLoopback(ip)) continue;
                string s = ip.ToString();
                if (s.StartsWith("169.254.")) continue;
                if (sb.Length > 0) sb.Append("  ");
                sb.Append("http://").Append(s).Append(':').Append(port).Append('/');
                // Guest-view URL. Login is handled by the page.
            }
        }
        catch { }
        return sb.Length > 0 ? sb.ToString() : "(no LAN address found)";
    }

    static void Serve(TcpListener listener)
    {
        while (true)
        {
            TcpClient c;
            try { c = listener.AcceptTcpClient(); }
            catch { Thread.Sleep(100); continue; }
            ThreadPool.QueueUserWorkItem(delegate(object o) { Handle((TcpClient)o); }, c);
        }
    }

    static void Handle(TcpClient c)
    {
        try
        {
            using (c)
            using (var s = c.GetStream())
            {
                c.ReceiveTimeout = 15000;
                var buf = new byte[65536];
                int n = s.Read(buf, 0, buf.Length);
                if (n <= 0) return;

                string raw = Encoding.ASCII.GetString(buf, 0, n);
                int headEnd = raw.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (headEnd < 0)
                {
                    WriteResp(s, 400, "text/plain; charset=utf-8", "bad request");
                    return;
                }
                string[] lines = raw.Substring(0, headEnd).Split(new[] { "\r\n" }, StringSplitOptions.None);
                string[] parts = lines[0].Split(' ');
                string method = parts.Length > 0 ? parts[0].ToUpperInvariant() : "GET";
                string path = parts.Length > 1 ? parts[1] : "/";
                int q = path.IndexOf('?');
                string route = (q >= 0 ? path.Substring(0, q) : path).ToLowerInvariant();
                int bodyStart = headEnd + 4;

                // ---- auth gate -------------------------------------------------
                string peer = "";
                try { peer = ((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString(); } catch { }
                string sidCookie = CookieValue(HeaderValue(lines, "Cookie"), "portal_sid");
                var activeSess = sessionMgr.ValidateSession(sidCookie);

                if (route == "/api/auth/status" && method == "GET")
                {
                    bool configured; string username = "", role = "";
                    lock (authGate)
                    {
                        configured = authConfigured;
                        if (activeSess != null)
                        {
                            sessionUsers.TryGetValue(activeSess.SessionId, out username);
                            PortalUser current; if (username != null && authUsers.TryGetValue(username, out current)) role = current.Role;
                        }
                    }
                    WriteResp(s, 200, "application/json", "{\"configured\":" + (configured ? "true" : "false") +
                        ",\"loggedIn\":" + (activeSess != null ? "true" : "false") + ",\"username\":" + Quote(username) + ",\"role\":" + Quote(role) + ",\"csrf\":" + Quote(activeSess != null ? activeSess.CsrfToken : "") + "}", null);
                    return;
                }
                if (route == "/api/auth/setup" && method == "POST")
                {
                    string body = ReadBody(s, buf, bodyStart, n, lines);
                    string username = JsonStr(body, "username").Trim();
                    string password = JsonStr(body, "password");
                    IPAddress peerAddress;
                    if (!IPAddress.TryParse(peer, out peerAddress) || !IPAddress.IsLoopback(peerAddress))
                    {
                        WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"Create the first login from this PC using localhost.\"}", null);
                        return;
                    }
                    if (!ValidUsername(username) || password.Length < 12 || password.Length > 1024)
                    {
                        WriteResp(s, 400, "application/json", "{\"ok\":false,\"error\":\"Use 3–64 letters, numbers, dots, dashes or underscores for the username, and a password of at least 12 characters.\"}", null);
                        return;
                    }
                    lock (authGate)
                    {
                        if (authConfigured)
                        {
                            WriteResp(s, 409, "application/json", "{\"ok\":false,\"error\":\"Login is already set up.\"}", null);
                            return;
                        }
                        byte[] salt = new byte[16];
                        using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(salt);
                        byte[] hash = HashPassword(password, salt);
                        authUsers[username] = new PortalUser { Username = username, Role = "admin", Salt = salt, Hash = hash };
                        if (!SaveAuthConfig())
                        {
                            authUsers.Clear(); authConfigured = false;
                            WriteResp(s, 500, "application/json", "{\"ok\":false,\"error\":\"Could not save login settings.\"}", null);
                            return;
                        }
                        authConfigured = true;
                    }
                    activeSess = sessionMgr.CreateSession();
                    lock (authGate) sessionUsers[activeSess.SessionId] = username;
                    SavePersistedSessions();
                    string setupCookie = "Set-Cookie: portal_sid=" + activeSess.SessionId + "; Path=/; HttpOnly; SameSite=Lax; Max-Age=31536000";
                    WriteResp(s, 200, "application/json", "{\"ok\":true,\"username\":" + Quote(username) + ",\"role\":\"admin\",\"csrf\":" + Quote(activeSess.CsrfToken) + "}", setupCookie);
                    return;
                }
                if (route == "/api/auth/login" && method == "POST")
                {
                    string body = ReadBody(s, buf, bodyStart, n, lines);
                    string username = JsonStr(body, "username").Trim();
                    string password = JsonStr(body, "password");
                    PortalUser found = null;
                    lock (authGate)
                    {
                        if (authUsers.TryGetValue(username, out found) && FixedBytesEqual(HashPassword(password, found.Salt), found.Hash)) { }
                        else found = null;
                    }
                    if (found == null)
                    {
                        Thread.Sleep(250);
                        WriteResp(s, 401, "application/json", "{\"ok\":false,\"error\":\"Username or password is incorrect.\"}", null);
                        return;
                    }
                    activeSess = sessionMgr.RotateSession(sidCookie);
                    lock (authGate) sessionUsers[activeSess.SessionId] = found.Username;
                    SavePersistedSessions();
                    string loginCookie = "Set-Cookie: portal_sid=" + activeSess.SessionId + "; Path=/; HttpOnly; SameSite=Lax; Max-Age=31536000";
                    WriteResp(s, 200, "application/json", "{\"ok\":true,\"username\":" + Quote(found.Username) + ",\"role\":" + Quote(found.Role) + ",\"csrf\":" + Quote(activeSess.CsrfToken) + "}", loginCookie);
                    return;
                }
                if (route == "/api/auth/users" && method == "GET")
                {
                    if (!IsAdminSession(activeSess))
                    {
                        WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"admin_required\"}", null);
                        return;
                    }
                    var userRows = new List<string>();
                    lock (authGate) foreach (var user in authUsers.Values)
                        userRows.Add("{\"username\":" + Quote(user.Username) + ",\"role\":" + Quote(user.Role) + "}");
                    WriteResp(s, 200, "application/json", "{\"ok\":true,\"users\":[" + string.Join(",", userRows.ToArray()) + "]}", null);
                    return;
                }
                if (route == "/api/auth/logout" && method == "POST")
                {
                    if (!string.IsNullOrEmpty(sidCookie)) PowerShellConsole.StopForOwner(sidCookie);
                    if (!string.IsNullOrEmpty(sidCookie)) { sessionMgr.RevokeSession(sidCookie); lock (authGate) sessionUsers.Remove(sidCookie); }
                    SavePersistedSessions();
                    string clr = "Set-Cookie: portal_sid=; Path=/; HttpOnly; SameSite=Lax; Max-Age=0";
                    WriteResp(s, 200, "application/json", "{\"ok\":true}", clr);
                    return;
                }

                bool loggedIn = activeSess != null;
                if (!loggedIn && !IsReadOnlyRoute(route, method))
                {
                    Log("GUEST BLOCKED " + route + " peer=" + peer);
                    WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"login_required\"}", null);
                    return;
                }

                // Enforce Origin + session-bound X-CSRF-Token on cookie-authenticated mutations.
                bool isProtectedAction = !IsReadOnlyRoute(route, method) && route != "/api/auth/status";
                if (isProtectedAction && activeSess != null)
                {
                    string origin = HeaderValue(lines, "Origin");
                    string host = HeaderValue(lines, "Host");
                    string csrfHeader = HeaderValue(lines, "X-CSRF-Token");
                    bool originOk = string.IsNullOrEmpty(origin) || string.IsNullOrEmpty(host) ||
                        origin.Equals("http://" + host, StringComparison.OrdinalIgnoreCase) ||
                        origin.Equals("https://" + host, StringComparison.OrdinalIgnoreCase);
                    if (!originOk || !sessionMgr.ValidateCsrfToken(activeSess.SessionId, csrfHeader))
                    {
                        WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"csrf_rejected\"}", null);
                        return;
                    }
                }
                // ----------------------------------------------------------------

                if (route == "/api/auth/user/add" || route == "/api/auth/user/password" || route == "/api/auth/user/delete")
                {
                    if (!IsAdminSession(activeSess))
                    {
                        WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"admin_required\"}", null);
                        return;
                    }
                    string body = ReadBody(s, buf, bodyStart, n, lines);
                    string targetUser = JsonStr(body, "username").Trim();
                    if (route == "/api/auth/user/add")
                    {
                        string password = JsonStr(body, "password");
                        string role = JsonStr(body, "role");
                        if (!ValidUsername(targetUser) || password.Length < 12 || password.Length > 1024 || (role != "operator" && role != "admin"))
                        {
                            WriteResp(s, 400, "application/json", "{\"ok\":false,\"error\":\"Enter a valid username, a password of at least 12 characters, and a supported role.\"}", null);
                            return;
                        }
                        lock (authGate)
                        {
                            if (authUsers.ContainsKey(targetUser) || authUsers.Count >= 32)
                            {
                                WriteResp(s, 409, "application/json", "{\"ok\":false,\"error\":\"That username already exists or the 32-user limit was reached.\"}", null);
                                return;
                            }
                            byte[] salt = new byte[16]; using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(salt);
                            authUsers[targetUser] = new PortalUser { Username = targetUser, Role = role, Salt = salt, Hash = HashPassword(password, salt) };
                            if (!SaveAuthConfig()) { authUsers.Remove(targetUser); WriteResp(s, 500, "application/json", "{\"ok\":false,\"error\":\"Could not save user.\"}", null); return; }
                        }
                        WriteResp(s, 200, "application/json", "{\"ok\":true}", null);
                        return;
                    }
                    if (route == "/api/auth/user/password")
                    {
                        string password = JsonStr(body, "password");
                        if (password.Length < 12 || password.Length > 1024)
                        {
                            WriteResp(s, 400, "application/json", "{\"ok\":false,\"error\":\"Use a password of at least 12 characters.\"}", null);
                            return;
                        }
                        lock (authGate)
                        {
                            PortalUser target;
                            if (!authUsers.TryGetValue(targetUser, out target)) { WriteResp(s, 404, "application/json", "{\"ok\":false,\"error\":\"User not found.\"}", null); return; }
                            byte[] oldSalt = target.Salt, oldHash = target.Hash;
                            byte[] salt = new byte[16]; using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(salt);
                            target.Salt = salt; target.Hash = HashPassword(password, salt);
                            if (!SaveAuthConfig()) { target.Salt = oldSalt; target.Hash = oldHash; WriteResp(s, 500, "application/json", "{\"ok\":false,\"error\":\"Could not save password.\"}", null); return; }
                            var revoke = new List<string>();
                            foreach (var pair in sessionUsers) if (pair.Value.Equals(target.Username, StringComparison.OrdinalIgnoreCase) && pair.Key != activeSess.SessionId) revoke.Add(pair.Key);
                            foreach (string id in revoke) { sessionMgr.RevokeSession(id); sessionUsers.Remove(id); }
                        }
                        SavePersistedSessions();
                        WriteResp(s, 200, "application/json", "{\"ok\":true}", null);
                        return;
                    }
                    lock (authGate)
                    {
                        PortalUser target;
                        if (!authUsers.TryGetValue(targetUser, out target)) { WriteResp(s, 404, "application/json", "{\"ok\":false,\"error\":\"User not found.\"}", null); return; }
                        string currentName; sessionUsers.TryGetValue(activeSess.SessionId, out currentName);
                        if (target.Username.Equals(currentName, StringComparison.OrdinalIgnoreCase))
                        {
                            WriteResp(s, 400, "application/json", "{\"ok\":false,\"error\":\"Log in as another administrator before deleting this account.\"}", null);
                            return;
                        }
                        int admins = 0; foreach (var user in authUsers.Values) if (user.Role == "admin") admins++;
                        if (target.Role == "admin" && admins <= 1)
                        {
                            WriteResp(s, 400, "application/json", "{\"ok\":false,\"error\":\"The last administrator cannot be deleted.\"}", null);
                            return;
                        }
                        authUsers.Remove(target.Username);
                        if (!SaveAuthConfig()) { authUsers[target.Username] = target; WriteResp(s, 500, "application/json", "{\"ok\":false,\"error\":\"Could not delete user.\"}", null); return; }
                        var revoke = new List<string>();
                        foreach (var pair in sessionUsers) if (pair.Value.Equals(target.Username, StringComparison.OrdinalIgnoreCase)) revoke.Add(pair.Key);
                        foreach (string id in revoke) { sessionMgr.RevokeSession(id); sessionUsers.Remove(id); }
                    }
                    SavePersistedSessions();
                    WriteResp(s, 200, "application/json", "{\"ok\":true}", null);
                    return;
                }

                if (route == "/api/quit")
                {
                    WriteResp(s, 200, "application/json", "{\"ok\":true}");
                    osdVisible = false;
                    UpdateOsdWindow();
                    StopMedia("quit");
                    ReleaseAll();
                    MonitorPower(true);
                    SetTaskbarVisible(true);
                    Log("quit requested");
                    Thread.Sleep(150);
                    Environment.Exit(0);
                    return;
                }
                if (route == "/api/state")
                {
                    WriteResp(s, 200, "application/json", StateJson());
                    return;
                }
                if (route == "/api/toggle")
                {
                    ToggleKey(Query(path, "k"));
                    WriteResp(s, 200, "application/json", StateJson());
                    return;
                }
                if (route == "/api/mouse")
                {
                    ToggleMouse(Query(path, "k"));
                    WriteResp(s, 200, "application/json", StateJson());
                    return;
                }
                if (route == "/api/input")
                {
                    ToggleAllInput(Query(path, "k"), Query(path, "state"));
                    WriteResp(s, 200, "application/json", StateJson());
                    return;
                }
                if (route == "/api/perf")
                {
                    WriteResp(s, 200, "application/json", PerfJson());
                    return;
                }
                if (route == "/api/osd")
                {
                    SetOsd(Query(path, "state"));
                    WriteResp(s, 200, "application/json", "{\"osd\":" + (osdVisible ? "true" : "false") + "}");
                    return;
                }
                if (route == "/api/monlaunch")
                {
                    WriteResp(s, 200, "application/json", LaunchMonApp(Query(path, "app")));
                    return;
                }
                if (route == "/api/releaseall")
                {
                    ReleaseAll();
                    Log("release all (web)");
                    WriteResp(s, 200, "application/json", StateJson());
                    return;
                }
                if (route == "/api/panic" && method == "POST")
                {
                    StopMedia("panic");
                    ReleaseAll();
                    lock (gate)
                    {
                        keyRemap.Clear(); mouseRemap.Clear(); remapDown.Clear(); mouseRemapDown.Clear();
                    }
                    osdVisible = false;
                    UpdateOsdWindow();
                    MonitorPower(true);
                    SetTaskbarVisible(true);
                    Log("PANIC: media stopped, input released, remaps cleared, screen and taskbar restored");
                    WriteResp(s, 200, "application/json", "{\"ok\":true,\"panic\":true}");
                    return;
                }
                if (route == "/api/media")
                {
                    WriteResp(s, 200, "application/json", MediaJson());
                    return;
                }
                if (route == "/api/sys")
                {
                    WriteResp(s, 200, "application/json", SysJson());
                    return;
                }
                if (route == "/api/procs")
                {
                    WriteResp(s, 200, "application/json", ProcsJson());
                    return;
                }
                if (route == "/api/windows")
                {
                    WriteResp(s, 200, "application/json", WindowsJson());
                    return;
                }
                if (route == "/api/window" && method == "POST")
                {
                    string body = ReadBody(s, buf, bodyStart, n, lines);
                    long hwndVal;
                    long.TryParse(JsonStr(body, "hwnd"), NumberStyles.Integer, CultureInfo.InvariantCulture, out hwndVal);
                    WriteResp(s, 200, "application/json", WindowActionJson(new IntPtr(hwndVal), JsonStr(body, "action")));
                    return;
                }
                if (route == "/api/kill")
                {
                    int pid;
                    int.TryParse(Query(path, "pid"), out pid);
                    WriteResp(s, 200, "application/json", KillProc(pid, Query(path, "tree") == "1"));
                    return;
                }
                if (route == "/api/tm/proc")
                {
                    int tpid;
                    int.TryParse(Query(path, "pid"), out tpid);
                    WriteResp(s, 200, "application/json", ProcDetailsJson(tpid));
                    return;
                }
                if (route == "/api/tm/proc-action")
                {
                    if (method != "POST") { WriteResp(s, 405, "application/json", "{\"ok\":false,\"error\":\"method_not_allowed\"}"); return; }
                    string body = ReadBody(s, buf, bodyStart, n, lines);
                    int tpid; int.TryParse(JsonStr(body, "pid"), out tpid);
                    WriteResp(s, 200, "application/json", ProcActionJson(tpid, JsonStr(body, "action"), JsonStr(body, "value")));
                    return;
                }
                if (route == "/api/tm/startup")
                {
                    if (method == "POST")
                    {
                        string body = ReadBody(s, buf, bodyStart, n, lines);
                        bool en = JsonStr(body, "enabled") == "true" || JsonStr(body, "enabled") == "1";
                        WriteResp(s, 200, "application/json", StartupSet(JsonStr(body, "id"), en));
                        return;
                    }
                    WriteResp(s, 200, "application/json", StartupJson());
                    return;
                }
                if (route == "/api/tm/services")
                {
                    WriteResp(s, 200, "application/json", ServicesJson());
                    return;
                }
                if (route == "/api/tm/service")
                {
                    if (method != "POST") { WriteResp(s, 405, "application/json", "{\"ok\":false,\"error\":\"method_not_allowed\"}"); return; }
                    string body = ReadBody(s, buf, bodyStart, n, lines);
                    WriteResp(s, 200, "application/json", ServiceActionJson(JsonStr(body, "name"), JsonStr(body, "action")));
                    return;
                }
                if (route == "/api/tm/users")
                {
                    WriteResp(s, 200, "application/json", UsersJson());
                    return;
                }
                if (route == "/api/run" && method == "POST")
                {
                    if (SafeMode)
                    {
                        WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"disabled_in_safe_mode\"}");
                        return;
                    }
                    string body = ReadBody(s, buf, bodyStart, n, lines);
                    string mode = JsonStr(body, "mode");
                    string cmd = JsonStr(body, "cmd");
                    string prog = JsonStr(body, "prog");
                    string pargs = JsonStr(body, "args");
                    if (mode == "ps")
                    {
                        WriteResp(s, 200, "application/json", RunPowerShellCmd(cmd));
                        return;
                    }
                    if (mode == "prog")
                    {
                        string wd = JsonStr(body, "wd");
                        WriteResp(s, 200, "application/json", LaunchProgram(prog, pargs, wd));
                        return;
                    }
                    WriteResp(s, 400, "application/json", "{\"ok\":false,\"error\":\"bad mode\"}");
                    return;
                }
                if (route.StartsWith("/api/ps/", StringComparison.Ordinal) && method == "POST")
                {
                    if (SafeMode)
                    {
                        WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"disabled_in_safe_mode\"}");
                        return;
                    }
                    string body = ReadBody(s, buf, bodyStart, n, lines);
                    string result;
                    if (route == "/api/ps/start") result = PowerShellConsole.Start(activeSess.SessionId);
                    else if (route == "/api/ps/poll")
                    {
                        long since = 0;
                        Int64.TryParse(JsonStr(body, "since"), out since);
                        result = PowerShellConsole.Poll(activeSess.SessionId, since);
                    }
                    else if (route == "/api/ps/complete")
                    {
                        int cursor = 0;
                        Int32.TryParse(JsonStr(body, "cursor"), out cursor);
                        result = PowerShellConsole.Complete(activeSess.SessionId, JsonStr(body, "line"), cursor);
                    }
                    else if (route == "/api/ps/input") result = PowerShellConsole.Send(activeSess.SessionId, JsonStr(body, "text"), false);
                    else if (route == "/api/ps/key") result = PowerShellConsole.Send(activeSess.SessionId, JsonStr(body, "key"), true);
                    else if (route == "/api/ps/interrupt") result = PowerShellConsole.Interrupt(activeSess.SessionId);
                    else if (route == "/api/ps/stop") result = PowerShellConsole.Stop(activeSess.SessionId);
                    else { WriteResp(s, 404, "application/json", "{\"ok\":false,\"error\":\"unknown_console_route\"}"); return; }
                    WriteResp(s, 200, "application/json", result);
                    return;
                }
                // ---- live input dashboard backend (hooks + XInput) --------
                if (route == "/api/input/live")
                {
                    WriteResp(s, 200, "application/json", InputLiveJson(Query(path, "since"), Query(path, "wait")));
                    return;
                }
                if (route == "/api/remaps")
                {
                    WriteResp(s, 200, "application/json", RemapsJson());
                    return;
                }
                if (route == "/api/remap")
                {
                    string type = Query(path, "type");
                    string from = Query(path, "from");
                    string to = Query(path, "to");
                    if (method == "POST" && from.Length == 0)
                    {
                        string body = ReadBody(s, buf, bodyStart, n, lines);
                        if (type.Length == 0) type = JsonStr(body, "type");
                        if (from.Length == 0) from = JsonStr(body, "from");
                        if (to.Length == 0) to = JsonStr(body, "to");
                    }
                    if (type.Equals("mouse", StringComparison.OrdinalIgnoreCase)) SetMouseRemap(from, to);
                    else SetKeyRemapByName(from, to);
                    WriteResp(s, 200, "application/json", RemapsJson());
                    return;
                }
                if (route == "/api/remapclear")
                {
                    lock (gate)
                    {
                        keyRemap.Clear();
                        mouseRemap.Clear();
                        remapDown.Clear();
                        mouseRemapDown.Clear();
                    }
                    Log("remap cleared");
                    WriteResp(s, 200, "application/json", RemapsJson());
                    return;
                }
                if (route == "/api/screen/stream.jpg")
                {
                    ScreenStream(s, c, path);
                    return;
                }
                if (route == "/api/rc/mouse")
                {
                    HandleRcMouse(path);
                    WriteResp(s, 200, "application/json", "{\"ok\":true}");
                    return;
                }
                if (route == "/api/rc/key")
                {
                    HandleRcKey(path);
                    WriteResp(s, 200, "application/json", "{\"ok\":true}");
                    return;
                }
                if (route == "/api/screen")
                {
                    MonitorPower(Query(path, "state") == "on");
                    WriteResp(s, 200, "application/json", SysJson());
                    return;
                }
                if (route == "/api/action")
                {
                    WriteResp(s, 200, "application/json", RunSystemAction(Query(path, "do")));
                    return;
                }
                if (route == "/api/volume")
                {
                    string level = Query(path, "level");
                    string step = Query(path, "step");
                    if (level.Length > 0)
                    {
                        double v;
                        if (double.TryParse(level, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) SetVolume(v);
                    }
                    else if (step.Equals("up", StringComparison.OrdinalIgnoreCase)) StepVolume(1);
                    else if (step.Equals("down", StringComparison.OrdinalIgnoreCase)) StepVolume(-1);
                    else if (Query(path, "mute") == "1") ToggleMute();
                    WriteResp(s, 200, "application/json", SysJson());
                    return;
                }
                if (route == "/api/upload" && (method == "POST" || method == "PUT"))
                {
                    string name = SafeName(Query(path, "name"));
                    if (name.Length == 0)
                    {
                        WriteResp(s, 400, "application/json", "{\"ok\":false,\"error\":\"bad file name\"}");
                        return;
                    }
                    long len;
                    if (!long.TryParse(HeaderValue(lines, "Content-Length"), out len) || len <= 0)
                    {
                        WriteResp(s, 411, "application/json", "{\"ok\":false,\"error\":\"content-length required\"}");
                        return;
                    }
                    const long maxBytes = 2L * 1024 * 1024 * 1024;
                    if (len > maxBytes)
                    {
                        WriteResp(s, 413, "application/json", "{\"ok\":false,\"error\":\"file too large\"}");
                        return;
                    }
                    string dest = Path.Combine(uploadsDir, name);
                    string tmp = dest + ".part";
                    long got = 0;
                    try
                    {
                        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            int already = n - bodyStart;
                            if (already > 0)
                            {
                                int take = (int)Math.Min(already, len);
                                fs.Write(buf, bodyStart, take);
                                got = take;
                            }
                            var copy = new byte[65536];
                            while (got < len)
                            {
                                int r = s.Read(copy, 0, (int)Math.Min(copy.Length, len - got));
                                if (r <= 0) break;
                                fs.Write(copy, 0, r);
                                got += r;
                            }
                        }
                        if (got != len) throw new IOException("short upload");
                        if (File.Exists(dest)) File.Delete(dest);
                        File.Move(tmp, dest);
                    }
                    catch (Exception e)
                    {
                        try { File.Delete(tmp); } catch { }
                        Log("upload failed " + name + ": " + e.Message);
                        WriteResp(s, 500, "application/json", "{\"ok\":false,\"error\":\"upload failed\"}");
                        return;
                    }
                    Log("upload " + name + " (" + len + " bytes)");
                    WriteResp(s, 200, "application/json", MediaJson());
                    return;
                }
                if (route == "/api/play")
                {
                    StartMedia(SafeName(Query(path, "name")), Query(path, "loop") != "0");
                    WriteResp(s, 200, "application/json", MediaJson());
                    return;
                }
                if (route == "/api/stopmedia")
                {
                    StopMedia("web");
                    WriteResp(s, 200, "application/json", MediaJson());
                    return;
                }
                if (route == "/api/delete")
                {
                    DeleteMedia(SafeName(Query(path, "name")));
                    WriteResp(s, 200, "application/json", MediaJson());
                    return;
                }
                if (route == "/api/fs/roots")
                {
                    WriteResp(s, 200, "application/json", FsRootsJson());
                    return;
                }
                if (route == "/api/fs/list")
                {
                    string fsP = Query(path, "path");
                    if (!IsPathAllowed(fsP)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsListJson(fsP));
                    return;
                }
                if (route == "/api/fs/download")
                {
                    string fsP = Query(path, "path");
                    if (!IsPathAllowed(fsP)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    FsServeFile(s, lines, fsP, true);
                    return;
                }
                if (route == "/api/fs/preview")
                {
                    string fsP = Query(path, "path");
                    if (!IsPathAllowed(fsP)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    FsServeFile(s, lines, fsP, false);
                    return;
                }
                if (route == "/api/fs/upload" && (method == "POST" || method == "PUT"))
                {
                    string fsDir = Query(path, "dir");
                    if (!IsPathAllowed(fsDir)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsUpload(s, buf, bodyStart, n, lines, fsDir, Query(path, "name")));
                    return;
                }
                if (route == "/api/fs/mkdir")
                {
                    if (method != "POST") { WriteResp(s, 405, "application/json", "{\"ok\":false,\"error\":\"method_not_allowed\"}"); return; }
                    string fsP = Query(path, "path");
                    if (!IsPathAllowed(fsP)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsMkdir(fsP));
                    return;
                }
                if (route == "/api/fs/rename")
                {
                    if (method != "POST") { WriteResp(s, 405, "application/json", "{\"ok\":false,\"error\":\"method_not_allowed\"}"); return; }
                    string fsP = Query(path, "path");
                    if (!IsPathAllowed(fsP)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsRename(fsP, Query(path, "to")));
                    return;
                }
                if (route == "/api/fs/delete")
                {
                    if (method != "POST") { WriteResp(s, 405, "application/json", "{\"ok\":false,\"error\":\"method_not_allowed\"}"); return; }
                    string fsP = Query(path, "path");
                    if (!IsPathAllowed(fsP)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsDelete(fsP));
                    return;
                }
                if (route == "/api/fs/copy")
                {
                    if (method != "POST") { WriteResp(s, 405, "application/json", "{\"ok\":false,\"error\":\"method_not_allowed\"}"); return; }
                    string fsFrom = Query(path, "from"), fsTo = Query(path, "to");
                    if (!IsPathAllowed(fsFrom) || !IsPathAllowed(fsTo)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsCopyOrMove(fsFrom, fsTo, false));
                    return;
                }
                if (route == "/api/fs/move")
                {
                    if (method != "POST") { WriteResp(s, 405, "application/json", "{\"ok\":false,\"error\":\"method_not_allowed\"}"); return; }
                    string fsFrom = Query(path, "from"), fsTo = Query(path, "to");
                    if (!IsPathAllowed(fsFrom) || !IsPathAllowed(fsTo)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsCopyOrMove(fsFrom, fsTo, true));
                    return;
                }
                if (route == "/api/fs/write" && method == "POST")
                {
                    string body = ReadBody(s, buf, bodyStart, n, lines);
                    string fsP = JsonStr(body, "path");
                    if (!IsPathAllowed(fsP)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsWriteText(fsP, JsonStr(body, "text")));
                    return;
                }
                if (route == "/api/fs/open")
                {
                    string fsP = Query(path, "path");
                    if (!IsPathAllowed(fsP)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsOpenOnPc(fsP));
                    return;
                }
                if (route == "/api/fs/zip")
                {
                    FsZipDownload(s, Query(path, "path"));
                    return;
                }
                if (route == "/api/fs/search")
                {
                    string fsDir = Query(path, "dir");
                    if (!IsPathAllowed(fsDir)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsSearchJson(fsDir, Query(path, "q")));
                    return;
                }
                if (route == "/api/fs/props")
                {
                    string fsP = Query(path, "path");
                    if (!IsPathAllowed(fsP)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsPropsJson(fsP));
                    return;
                }
                if (route == "/api/fs/hash")
                {
                    string fsP = Query(path, "path");
                    if (!IsPathAllowed(fsP)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsHashJson(fsP));
                    return;
                }
                if (route == "/api/fs/extract")
                {
                    if (method != "POST") { WriteResp(s, 405, "application/json", "{\"ok\":false,\"error\":\"method_not_allowed\"}"); return; }
                    string fsP = Query(path, "path"), fsTo = Query(path, "to");
                    if (!IsPathAllowed(fsP) || !IsPathAllowed(fsTo)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
                    WriteResp(s, 200, "application/json", FsExtractZip(fsP, fsTo));
                    return;
                }
                if (route.StartsWith("/fonts/", StringComparison.Ordinal))
                {
                    ServeFont(s, route);
                    return;
                }
                if (route == "/api/media/thumb")
                {
                    if (method != "GET")
                    {
                        WriteResp(s, 405, "application/json", "{\"ok\":false,\"error\":\"method_not_allowed\"}");
                        return;
                    }
                    ServeMediaThumb(s, Query(path, "name"));
                    return;
                }
                if (route == "/media")
                {
                    ServeMedia(s, lines, SafeName(Query(path, "name")));
                    return;
                }
                if (route == "/play")
                {
                    string nm = SafeName(Query(path, "name"));
                    if (nm.Length == 0 || !File.Exists(Path.Combine(uploadsDir, nm)))
                    {
                        WriteResp(s, 404, "text/plain; charset=utf-8", "missing");
                        return;
                    }
                    WriteResp(s, 200, "text/html; charset=utf-8", PlayerPage(nm, Query(path, "loop") != "0"));
                    return;
                }
                if (route == "/" || route == "/index.html")
                {
                    string page = Page();
                    if (lanText.Length > 0) page = page.Replace("__LAN__", lanText);
                    else page = page.Replace("__LAN__", "localhost only");
                    WriteResp(s, 200, "text/html; charset=utf-8", page, null);
                    return;
                }
                WriteResp(s, 404, "text/plain; charset=utf-8", "not found");
            }
        }
        catch { }
    }

    static string HeaderValue(string[] lines, string name)
    {
        for (int i = 1; i < lines.Length; i++)
        {
            int colon = lines[i].IndexOf(':');
            if (colon <= 0) continue;
            if (lines[i].Substring(0, colon).Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
                return lines[i].Substring(colon + 1).Trim();
        }
        return "";
    }

    static string SafeName(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        s = Path.GetFileName(s.Trim());
        var sb = new StringBuilder();
        foreach (char ch in s)
            if (char.IsLetterOrDigit(ch) || ch == '.' || ch == '_' || ch == '-' || ch == ' ' || ch == '(' || ch == ')')
                sb.Append(ch);
        string r = sb.ToString().Trim();
        if (r.Length == 0 || r.StartsWith(".")) return "";
        return r;
    }

    static string KindOf(string name)
    {
        string ext = Path.GetExtension(name).ToLowerInvariant();
        switch (ext)
        {
            case ".mp4": case ".webm": case ".m4v": case ".ogv": case ".mov": return "video";
            case ".mp3": case ".m4a": case ".aac": case ".wav": case ".ogg": case ".oga":
            case ".flac": case ".opus": return "audio";
            case ".jpg": case ".jpeg": case ".png": case ".gif": case ".webp":
            case ".bmp": case ".avif": return "image";
            default: return "video";
        }
    }

    static string MimeOf(string name)
    {
        switch (Path.GetExtension(name).ToLowerInvariant())
        {
            case ".mp4": case ".m4v": return "video/mp4";
            case ".webm": return "video/webm";
            case ".ogv": return "video/ogg";
            case ".mov": return "video/quicktime";
            case ".mp3": return "audio/mpeg";
            case ".m4a": return "audio/mp4";
            case ".aac": return "audio/aac";
            case ".wav": return "audio/wav";
            case ".ogg": case ".oga": return "audio/ogg";
            case ".flac": return "audio/flac";
            case ".opus": return "audio/opus";
            case ".jpg": case ".jpeg": return "image/jpeg";
            case ".png": return "image/png";
            case ".gif": return "image/gif";
            case ".webp": return "image/webp";
            case ".bmp": return "image/bmp";
            case ".avif": return "image/avif";
            default: return "application/octet-stream";
        }
    }

    static string Quote(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char ch in s ?? "")
        {
            if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
            else if (ch == '\r' || ch == '\n') sb.Append(' ');
            else sb.Append(ch);
        }
        return sb.Append('"').ToString();
    }

    static string JsonStr(string json, string key)
    {
        string k = "\"" + key + "\"";
        int i = json.IndexOf(k, StringComparison.Ordinal);
        if (i < 0) return "";
        int j = json.IndexOf(':', i + k.Length);
        if (j < 0) return "";
        int st = j + 1;
        while (st < json.Length && (json[st] == ' ' || json[st] == '\t' || json[st] == '\r' || json[st] == '\n')) st++;
        if (st >= json.Length) return "";
        if (json[st] == '"')
        {
            st++;
            var sb = new StringBuilder();
            for (int p = st; p < json.Length; p++)
            {
                char c = json[p];
                if (c == '\\' && p + 1 < json.Length)
                {
                    char nx = json[p + 1];
                    if (nx == '"' || nx == '\\' || nx == '/') { sb.Append(nx); p++; }
                    else if (nx == 'n') { sb.Append('\n'); p++; }
                    else if (nx == 'r') { sb.Append('\r'); p++; }
                    else if (nx == 't') { sb.Append('\t'); p++; }
                    else sb.Append(c);
                }
                else if (c == '"') break;
                else sb.Append(c);
            }
            return sb.ToString();
        }
        int e = st;
        while (e < json.Length && json[e] != ',' && json[e] != '}' && json[e] != ']' && json[e] != ' ' && json[e] != '\t' && json[e] != '\r' && json[e] != '\n') e++;
        return json.Substring(st, e - st);
    }

    static string ReadBody(NetworkStream s, byte[] buf, int bodyStart, int n, string[] lines)
    {
        int clen = 0;
        int.TryParse(HeaderValue(lines, "Content-Length"), out clen);
        var bytes = new List<byte>();
        int avail = n - bodyStart;
        if (avail > 0)
        {
            var seg = new ArraySegment<byte>(buf, bodyStart, avail);
            bytes.AddRange(seg);
        }
        while (clen > 0 && bytes.Count < clen)
        {
            int want = Math.Min(65536, clen - bytes.Count);
            var extra = new byte[want];
            int r = s.Read(extra, 0, extra.Length);
            if (r <= 0) break;
            bytes.AddRange(new ArraySegment<byte>(extra, 0, r));
        }
        int len = clen > 0 ? Math.Min(bytes.Count, clen) : bytes.Count;
        return Encoding.UTF8.GetString(bytes.ToArray(), 0, len);
    }

    static readonly object thumbGate = new object();

    static void ServeMediaThumb(NetworkStream s, string rawName)
    {
        string name = SafeName(rawName);
        if (name.Length == 0)
        {
            WriteResp(s, 404, "text/plain; charset=utf-8", "missing");
            return;
        }
        string src = Path.Combine(uploadsDir, name);
        if (!File.Exists(src))
        {
            WriteResp(s, 404, "text/plain; charset=utf-8", "missing");
            return;
        }
        string ext = Path.GetExtension(name).ToLowerInvariant();
        bool isImage = ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".gif" ||
            ext == ".webp" || ext == ".bmp" || ext == ".avif";
        string thumbs = Path.Combine(uploadsDir, ".thumbs");
        string dst = Path.Combine(thumbs, name + ".jpg");
        try
        {
            lock (thumbGate)
            {
                Directory.CreateDirectory(thumbs);
                bool need = !File.Exists(dst) ||
                    File.GetLastWriteTimeUtc(dst) < File.GetLastWriteTimeUtc(src);
                if (need)
                {
                    string ff = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "ffmpeg.exe");
                    if (!File.Exists(ff))
                    {
                        WriteResp(s, 404, "text/plain; charset=utf-8", "ffmpeg missing");
                        return;
                    }
                    string tmp = Path.Combine(thumbs, name + "." + Guid.NewGuid().ToString("N") + ".jpg");
                    try
                    {
                        if (isImage)
                        {
                            RunThumbFfmpeg(ff, src, tmp, "");
                        }
                        else
                        {
                            RunThumbFfmpeg(ff, src, tmp, "00:00:01.000");
                            if (!File.Exists(tmp) || new FileInfo(tmp).Length < 64)
                                RunThumbFfmpeg(ff, src, tmp, "00:00:00.000");
                        }
                        if (File.Exists(tmp) && new FileInfo(tmp).Length >= 64)
                        {
                            if (File.Exists(dst)) File.Delete(dst);
                            File.Move(tmp, dst);
                        }
                    }
                    finally
                    {
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    }
                }
            }
            if (!File.Exists(dst))
            {
                WriteResp(s, 404, "text/plain; charset=utf-8", "no thumbnail");
                return;
            }
            byte[] bytes = File.ReadAllBytes(dst);
            string head = "HTTP/1.1 200 OK\r\nContent-Type: image/jpeg\r\nContent-Length: " +
                bytes.Length + "\r\nCache-Control: private, max-age=60\r\nConnection: close\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(head);
            s.Write(hb, 0, hb.Length);
            s.Write(bytes, 0, bytes.Length);
        }
        catch (Exception ex)
        {
            Log("thumb failed " + name + ": " + ex.Message);
            WriteResp(s, 500, "text/plain; charset=utf-8", "thumb failed");
        }
    }

    static void RunThumbFfmpeg(string ff, string src, string dst, string seek)
    {
        try
        {
            string args = "-y -hide_banner -loglevel error " +
                (seek.Length > 0 ? ("-ss " + seek + " ") : "") +
                "-i \"" + src + "\" -frames:v 1 -vf \"scale=320:-2:force_original_aspect_ratio=decrease\" -q:v 4 \"" + dst + "\"";
            var psi = new ProcessStartInfo(ff, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (var p = Process.Start(psi))
            {
                if (p == null) return;
                if (!p.WaitForExit(15000))
                {
                    try { p.Kill(); } catch { }
                }
            }
        }
        catch { }
    }

    static void ServeMedia(NetworkStream s, string[] headers, string name)
    {
        if (name.Length == 0)
        {
            WriteResp(s, 404, "text/plain; charset=utf-8", "missing");
            return;
        }
        string path = Path.Combine(uploadsDir, name);
        if (!File.Exists(path))
        {
            WriteResp(s, 404, "text/plain; charset=utf-8", "missing");
            return;
        }
        long size = new FileInfo(path).Length;
        long start = 0, end = size - 1;
        bool partial = false;
        string range = HeaderValue(headers, "Range");
        if (range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
        {
            string spec = range.Substring(6).Split(',')[0].Trim();
            int dash = spec.IndexOf('-');
            if (dash >= 0)
            {
                string a = spec.Substring(0, dash).Trim();
                string b = spec.Substring(dash + 1).Trim();
                long v;
                if (a.Length == 0)
                {
                    if (long.TryParse(b, out v)) start = Math.Max(0, size - v);
                }
                else
                {
                    if (long.TryParse(a, out v)) start = v;
                    if (b.Length > 0 && long.TryParse(b, out v)) end = v;
                }
                if (start < 0) start = 0;
                if (end >= size) end = size - 1;
                if (start > end || size == 0)
                {
                    WriteResp(s, 416, "text/plain; charset=utf-8", "range not satisfiable");
                    return;
                }
                partial = true;
            }
        }
        long len = size == 0 ? 0 : end - start + 1;
        string head = "HTTP/1.1 " + (partial ? "206 Partial Content" : "200 OK") +
            "\r\nContent-Type: " + MimeOf(name) +
            "\r\nContent-Length: " + len +
            "\r\nAccept-Ranges: bytes" +
            (partial ? "\r\nContent-Range: bytes " + start + "-" + end + "/" + size : "") +
            "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
        var hb = Encoding.ASCII.GetBytes(head);
        s.Write(hb, 0, hb.Length);
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            fs.Seek(start, SeekOrigin.Begin);
            var copy = new byte[65536];
            long left = len;
            while (left > 0)
            {
                int r = fs.Read(copy, 0, (int)Math.Min(copy.Length, left));
                if (r <= 0) break;
                s.Write(copy, 0, r);
                left -= r;
            }
        }
    }

    static string MediaJson()
    {
        var sb = new StringBuilder();
        string playing, kind;
        bool loop;
        lock (mediaGate) { playing = mediaFile; kind = mediaKind; loop = mediaLoop; }
        sb.Append("{\"playing\":").Append(Quote(playing));
        sb.Append(",\"kind\":").Append(Quote(kind));
        sb.Append(",\"loop\":").Append(loop ? "true" : "false");
        sb.Append(",\"files\":[");
        bool first = true;
        try
        {
            var files = new List<FileInfo>(new DirectoryInfo(uploadsDir).GetFiles());
            files.Sort(delegate(FileInfo a, FileInfo b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            foreach (var f in files)
            {
                if (f.Name.EndsWith(".part", StringComparison.OrdinalIgnoreCase)) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"name\":").Append(Quote(f.Name))
                  .Append(",\"size\":").Append(f.Length)
                  .Append(",\"kind\":").Append(Quote(KindOf(f.Name)))
                  .Append('}');
            }
        }
        catch { }
        sb.Append("]}");
        return sb.ToString();
    }

    static void MonitorPower(bool on)
    {
        try
        {
            // HWND_BROADCAST, WM_SYSCOMMAND, SC_MONITORPOWER: -1 = on, 2 = off
            SendMessage(new IntPtr(0xFFFF), 0x0112, new IntPtr(0xF170), new IntPtr(on ? -1 : 2));
            lock (sysGate) { screenOff = !on; }
            Log("monitor " + (on ? "on" : "off"));
        }
        catch (Exception e) { Log("monitor error: " + e.Message); }
    }

    static void SetTaskbarVisible(bool show)
    {
        try
        {
            IntPtr h = FindWindow("Shell_TrayWnd", null);
            if (h != IntPtr.Zero) ShowWindow(h, show ? 5 : 0);
            lock (sysGate) { taskbarHidden = !show; }
        }
        catch { }
    }

    static string RunSystemAction(string act)
    {
        string a = (act ?? "").Trim().ToLowerInvariant();
        try
        {
            switch (a)
            {
                case "desktop":
                    keybd_event(0x5B, 0, 0, INJECT_TAG);
                    keybd_event(0x44, 0, 0, INJECT_TAG);
                    keybd_event(0x44, 0, 0x0002, INJECT_TAG);
                    keybd_event(0x5B, 0, 0x0002, INJECT_TAG);
                    Log("action show desktop");
                    return "{\"ok\":true,\"action\":\"desktop\"}";
                case "lock":
                    LockWorkStation();
                    Log("action lock workstation");
                    return "{\"ok\":true,\"action\":\"lock\"}";
                case "taskbar":
                    bool nextShow;
                    lock (sysGate) { nextShow = taskbarHidden; }
                    SetTaskbarVisible(nextShow);
                    Log("action taskbar -> " + (nextShow ? "show" : "hide"));
                    return "{\"ok\":true,\"action\":\"taskbar\",\"hidden\":" + (nextShow ? "false" : "true") + "}";
                case "sleep":
                    if (SafeMode) return "{\"ok\":false,\"error\":\"disabled_in_safe_mode\"}";
                    Log("action sleep");
                    ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(250); SetSuspendState(false, true, false); });
                    return "{\"ok\":true,\"action\":\"sleep\"}";
                case "logout":
                    if (SafeMode) return "{\"ok\":false,\"error\":\"disabled_in_safe_mode\"}";
                    Log("action logout");
                    ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(250); Process.Start(new ProcessStartInfo("shutdown.exe", "/l") { CreateNoWindow = true, UseShellExecute = false }); });
                    return "{\"ok\":true,\"action\":\"logout\"}";
                case "restart":
                    if (SafeMode) return "{\"ok\":false,\"error\":\"disabled_in_safe_mode\"}";
                    Log("action restart");
                    ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(250); Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false }); });
                    return "{\"ok\":true,\"action\":\"restart\"}";
                case "shutdown":
                    if (SafeMode) return "{\"ok\":false,\"error\":\"disabled_in_safe_mode\"}";
                    Log("action shutdown");
                    ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(250); Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 0") { CreateNoWindow = true, UseShellExecute = false }); });
                    return "{\"ok\":true,\"action\":\"shutdown\"}";
                default:
                    return "{\"ok\":false,\"error\":\"unknown action\"}";
            }
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static string RestoreExe
    {
        get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Restore.exe"); }
    }

    // Runs a helper without any window (taskkill / Restore.exe) and captures stdout.
    static string RunHidden(string exe, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (var p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd();
                p.WaitForExit(4000);
                return o.Trim();
            }
        }
        catch (Exception e) { Log("run " + Path.GetFileName(exe) + " failed: " + e.Message); return ""; }
    }

    static double GetVolume()
    {
        double v;
        string s = RunHidden(RestoreExe, "-getvol");
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
        return -1;
    }

    static void SetVolume(double v)
    {
        if (v < 0) v = 0;
        if (v > 1) v = 1;
        RunHidden(RestoreExe, "-setvol " + v.ToString("0.###", CultureInfo.InvariantCulture));
        lock (sysGate) { if (v > 0.001) muted = false; }
    }

    static void StepVolume(int dir)
    {
        double cur = GetVolume();
        if (cur < 0) return;
        SetVolume(Math.Round((cur + dir * 0.1) * 100) / 100.0);
    }

    static void ToggleMute()
    {
        bool now;
        lock (sysGate)
        {
            if (muted)
            {
                muted = false;
                now = false;
                SetVolume(volBeforeMute);
            }
            else
            {
                double cur = GetVolume();
                if (cur >= 0) volBeforeMute = cur;
                muted = true;
                now = true;
                SetVolume(0);
            }
        }
        Log("volume " + (now ? "muted" : "unmuted"));
    }

    static string SysJson()
    {
        double v = GetVolume();
        bool m, off;
        lock (sysGate) { m = muted; off = screenOff; }
        var sb = new StringBuilder();
        sb.Append("{\"volume\":").Append(v < 0 ? "null" : v.ToString("0.###", CultureInfo.InvariantCulture));
        sb.Append(",\"muted\":").Append(m ? "true" : "false");
        sb.Append(",\"screenOff\":").Append(off ? "true" : "false");
        sb.Append('}');
        return sb.ToString();
    }

    static readonly HashSet<string> criticalProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "system", "registry", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsaiso"
    };

    static bool IsCriticalProc(string name)
    {
        return criticalProcs.Contains(name);
    }

    static uint ForegroundPid()
    {
        try
        {
            uint pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            return pid;
        }
        catch { return 0; }
    }

    // ---- per-process CPU%/disk sampling (Task-Manager style rates) --------
    // Rates need a previous sample, kept here keyed by PID. First sighting of a
    // PID (or after a backwards jump, e.g. PID reuse) reports 0; the next poll
    // (~2s later) has a real rate. Entries for dead PIDs are pruned each pass.
    struct ProcSample { public long CpuTicks; public long IoBytes; public long WallTicks; public string Path; }
    static readonly Dictionary<int, ProcSample> _procSamples = new Dictionary<int, ProcSample>();
    static readonly object _procGate = new object();

    [StructLayout(LayoutKind.Sequential)]
    struct IoCounters
    {
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetProcessIoCounters(IntPtr hProcess, out IoCounters counters);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetHandleInformation(IntPtr hObject, uint dwHandleInformationMask, uint dwHandleInformation);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool GetTokenInformation(IntPtr tokenHandle, int tokenInformationClass, IntPtr tokenInformation, int tokenInformationLength, out int returnLength);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool LookupAccountSid(string systemName, IntPtr sid, StringBuilder name, ref int cchName, StringBuilder referencedDomainName, ref int cchReferencedDomainName, out int use);

    static void ProcOwner(int pid, out string owner, out string domain)
    {
        owner = ""; domain = "";
        IntPtr h = OpenProcess(0x1000, false, pid);
        if (h == IntPtr.Zero) return;
        IntPtr tok = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(h, 0x0008, out tok) || tok == IntPtr.Zero) return;
            int len = 0;
            GetTokenInformation(tok, 1, IntPtr.Zero, 0, out len);
            if (len <= 0) return;
            IntPtr buf = Marshal.AllocHGlobal(len);
            try
            {
                if (!GetTokenInformation(tok, 1, buf, len, out len)) return;
                IntPtr sid = Marshal.ReadIntPtr(buf);
                int nlen = 256, dlen = 256, use;
                var nb = new StringBuilder(nlen);
                var db = new StringBuilder(dlen);
                if (LookupAccountSid(null, sid, nb, ref nlen, db, ref dlen, out use))
                {
                    owner = nb.ToString();
                    domain = db.ToString();
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        catch { }
        finally
        {
            if (tok != IntPtr.Zero) CloseHandle(tok);
            CloseHandle(h);
        }
    }

    static long ProcIoBytes(int pid)
    {
        // PROCESS_QUERY_INFORMATION (0x0400) | PROCESS_QUERY_LIMITED_INFORMATION (0x1000)
        IntPtr h = OpenProcess(0x1400, false, pid);
        if (h == IntPtr.Zero) return -1;
        try
        {
            IoCounters c;
            if (!GetProcessIoCounters(h, out c)) return -1;
            return (long)(c.ReadBytes + c.WriteBytes);
        }
        catch { return -1; }
        finally { CloseHandle(h); }
    }

    // ---- GUI windows (taskbar windows list + controls) ---------------------
    static string WindowsJson()
    {
        var rows = new List<string>();
        IntPtr fg = GetForegroundWindow();
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            try
            {
                if (!IsWindowVisible(h)) return true;
                int ex = GetWindowLong(h, -20);
                if ((ex & 0x00000080) != 0 && (ex & 0x00040000) == 0) return true; // tool window
                IntPtr owner = GetWindow(h, 4);
                if (owner != IntPtr.Zero && (ex & 0x00040000) == 0) return true; // owned dialog
                int cloaked = 0;
                try { if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true; } catch { }
                string title = WindowCaption(h);
                if (title.Length == 0) return true;
                string cn = "";
                try { var sb = new StringBuilder(160); GetClassName(h, sb, sb.Capacity); cn = sb.ToString(); } catch { }
                if (cn == "Progman" || cn == "WorkerW" || cn == "Shell_TrayWnd" || cn == "Shell_SecondaryTrayWnd" ||
                    cn == "Windows.UI.Core.CoreWindow" || cn == "ApplicationManager_DesktopShellWindow" || cn == "SysListView32") return true;
                bool min = IsIconic(h), max = IsZoomed(h);
                if (!min)
                {
                    RECT r;
                    if (GetWindowRect(h, out r) && (r.Right - r.Left <= 0 || r.Bottom - r.Top <= 0)) return true;
                }
                uint pid; GetWindowThreadProcessId(h, out pid);
                string app = "";
                try { using (var p = Process.GetProcessById((int)pid)) app = p.ProcessName; } catch { }
                if (app.Length == 0) return true;
                bool isFg = (h == fg);
                string state = min ? "minimized" : (max ? "maximized" : "normal");
                rows.Add("{\"hwnd\":\"" + h.ToInt64().ToString(CultureInfo.InvariantCulture) + "\",\"z\":" + (rows.Count + 1).ToString(CultureInfo.InvariantCulture) +
                    ",\"title\":" + Quote(title) + ",\"app\":" + Quote(app) + ",\"state\":\"" + state + "\",\"foreground\":" + (isFg ? "true" : "false") + "}");
            }
            catch { }
            return true;
        }, IntPtr.Zero);
        return "{\"ok\":true,\"windows\":[" + string.Join(",", rows.ToArray()) + "]}";
    }

    static string WindowActionJson(IntPtr h, string action)
    {
        action = (action ?? "").Trim().ToLowerInvariant();
        if (h == IntPtr.Zero || !IsWindow(h))
            return "{\"ok\":false,\"error\":\"Window not found\"}";
        switch (action)
        {
            case "minimize": ShowWindow(h, 6); break;
            case "maximize": ShowWindow(h, 3); break;
            case "restore": ShowWindow(h, 9); break;
            case "close": PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero); break;
            case "focus":
            case "activate":
            case "switch":
                if (IsIconic(h)) ShowWindow(h, 9);
                try { BringWindowToTop(h); } catch { }
                SetForegroundWindow(h);
                break;
            case "front":
            case "top":
            case "bringtofront":
                if (IsIconic(h)) ShowWindow(h, 9);
                SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_SHOWWINDOW);
                SetWindowPos(h, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_SHOWWINDOW);
                try { BringWindowToTop(h); } catch { }
                SetForegroundWindow(h);
                break;
            case "back":
            case "bottom":
            case "sendtoback":
                SetWindowPos(h, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
                break;
            default:
                return "{\"ok\":false,\"error\":\"Unknown action\"}";
        }
        return "{\"ok\":true,\"action\":" + Quote(action) + ",\"hwnd\":\"" + h.ToInt64().ToString(CultureInfo.InvariantCulture) + "\"}";
    }

    static string ProcsJson()
    {
        uint fg = ForegroundPid();
        int cores = Math.Max(1, Environment.ProcessorCount);
        long now = DateTime.UtcNow.Ticks;
        var rows = new List<string>();
        var seen = new HashSet<int>();
        lock (_procGate)
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    int pid = p.Id;
                    seen.Add(pid);
                    string name = p.ProcessName;
                    int session = 0;
                    try { session = p.SessionId; } catch { }
                    string title = "";
                    try { title = p.MainWindowTitle ?? ""; } catch { }
                    long mem = 0;
                    try { mem = p.WorkingSet64; } catch { }
                    int threads = 0;
                    try { threads = p.Threads.Count; } catch { }
                    long cpuTicks = -1;
                    try { cpuTicks = p.TotalProcessorTime.Ticks; } catch { }
                    long ioBytes = ProcIoBytes(pid);

                    double cpuPct = 0, diskMbs = 0;
                    ProcSample prev;
                    bool hadPrev = _procSamples.TryGetValue(pid, out prev);
                    if (hadPrev && prev.WallTicks > 0 && now > prev.WallTicks)
                    {
                        double dtSec = (now - prev.WallTicks) / 10000000.0;
                        if (dtSec > 0.05 && dtSec < 120)
                        {
                            if (cpuTicks >= 0 && prev.CpuTicks >= 0 && cpuTicks >= prev.CpuTicks)
                                cpuPct = (cpuTicks - prev.CpuTicks) / (double)(now - prev.WallTicks) / cores * 100.0;
                            if (ioBytes >= 0 && prev.IoBytes >= 0 && ioBytes >= prev.IoBytes)
                                diskMbs = (ioBytes - prev.IoBytes) / dtSec / 1048576.0;
                        }
                    }
                    if (cpuPct < 0) cpuPct = 0; if (cpuPct > 100) cpuPct = 100;
                    if (diskMbs < 0) diskMbs = 0;
                    string exePath = hadPrev ? (prev.Path ?? "") : "";
                    if (exePath.Length == 0) { try { exePath = p.MainModule.FileName ?? ""; } catch { } }
                    _procSamples[pid] = new ProcSample { CpuTicks = cpuTicks, IoBytes = ioBytes, WallTicks = now, Path = exePath };

                    long handles = 0, commit = 0, paged = 0, peak = 0, startMs = 0;
                    try { handles = p.HandleCount; } catch { }
                    try { commit = p.PrivateMemorySize64; } catch { }
                    try { paged = p.PagedMemorySize64; } catch { }
                    try { peak = p.PeakWorkingSet64; } catch { }
                    try { startMs = (long)(p.StartTime.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; } catch { }
                    string prio = "";
                    try { prio = p.PriorityClass.ToString(); } catch { }

                    var sb = new StringBuilder();
                    sb.Append("{\"pid\":").Append(pid);
                    sb.Append(",\"name\":").Append(Quote(name));
                    sb.Append(",\"title\":").Append(Quote(title));
                    sb.Append(",\"session\":").Append(session);
                    sb.Append(",\"mem\":").Append(mem);
                    sb.Append(",\"cpu\":").Append(cpuPct.ToString("F1", CultureInfo.InvariantCulture));
                    sb.Append(",\"disk\":").Append(diskMbs.ToString("F2", CultureInfo.InvariantCulture));
                    sb.Append(",\"threads\":").Append(threads);
                    sb.Append(",\"handles\":").Append(handles);
                    sb.Append(",\"commit\":").Append(commit);
                    sb.Append(",\"paged\":").Append(paged);
                    sb.Append(",\"peak\":").Append(peak);
                    sb.Append(",\"start\":").Append(startMs);
                    sb.Append(",\"path\":").Append(Quote(exePath));
                    sb.Append(",\"priority\":").Append(Quote(prio));
                    sb.Append(",\"fg\":").Append((uint)pid == fg ? "true" : "false");
                    sb.Append(",\"window\":").Append(title.Length > 0 ? "true" : "false");
                    sb.Append(",\"gui\":").Append(title.Length > 0 ? "true" : "false");
                    sb.Append(",\"protected\":").Append(IsCriticalProc(name) ? "true" : "false");
                    sb.Append('}');
                    rows.Add(sb.ToString());
                }
                catch { }
                finally { p.Dispose(); }
            }
            // prune samples for PIDs that no longer exist
            var dead = new List<int>();
            foreach (int k in _procSamples.Keys) if (!seen.Contains(k)) dead.Add(k);
            foreach (int k in dead) _procSamples.Remove(k);
        }
        return "[" + string.Join(",", rows.ToArray()) + "]";
    }

    static string KillProc(int pid, bool tree)
    {
        if (pid <= 4)
            return "{\"ok\":false,\"error\":\"protected system process\"}";
        string name = "";
        try
        {
            using (var p = Process.GetProcessById(pid)) name = p.ProcessName;
        }
        catch { return "{\"ok\":false,\"error\":\"process not found\"}"; }
        if (SafeMode)
            return "{\"ok\":false,\"error\":\"disabled_in_safe_mode\"}";
        if (IsCriticalProc(name))
            return "{\"ok\":false,\"error\":\"protected system process\"}";
        try
        {
            if (tree) RunHidden("taskkill", "/PID " + pid + " /T /F");
            else using (var p = Process.GetProcessById(pid)) p.Kill();
        }
        catch (Exception e)
        {
            Log("kill " + name + " pid=" + pid + " failed: " + e.Message);
            return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}";
        }
        Thread.Sleep(120);
        bool alive = false;
        try { using (var p = Process.GetProcessById(pid)) alive = !p.HasExited; } catch { alive = false; }
        if (alive)
        {
            Log("kill " + name + " pid=" + pid + " failed (still running)");
            return "{\"ok\":false,\"error\":\"could not terminate (access denied?)\"}";
        }
        Log("killed " + name + " pid=" + pid + (tree ? " (tree)" : ""));
        return "{\"ok\":true,\"pid\":" + pid + "}";
    }

    static string ProcDetailsJson(int pid)
    {
        if (pid <= 0) return "{\"ok\":false,\"error\":\"bad pid\"}";
        try
        {
            using (var p = Process.GetProcessById(pid))
            {
                var sb = new StringBuilder();
                sb.Append("{\"ok\":true,\"pid\":").Append(pid);
                sb.Append(",\"name\":").Append(Quote(p.ProcessName));
                string title = ""; try { title = p.MainWindowTitle ?? ""; } catch { }
                sb.Append(",\"title\":").Append(Quote(title));
                string path = "";
                try { path = p.MainModule.FileName ?? ""; } catch { }
                sb.Append(",\"path\":").Append(Quote(path));
                int session = 0; try { session = p.SessionId; } catch { }
                sb.Append(",\"session\":").Append(session);
                long startMs = 0;
                try { startMs = (long)(p.StartTime.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; } catch { }
                sb.Append(",\"start\":").Append(startMs);
                long mem = 0, peak = 0, commit = 0, paged = 0, pagedSys = 0, nonpaged = 0, virt = 0;
                try { mem = p.WorkingSet64; } catch { }
                try { peak = p.PeakWorkingSet64; } catch { }
                try { commit = p.PrivateMemorySize64; } catch { }
                try { paged = p.PagedMemorySize64; } catch { }
                try { pagedSys = p.PagedSystemMemorySize64; } catch { }
                try { nonpaged = p.NonpagedSystemMemorySize64; } catch { }
                try { virt = p.VirtualMemorySize64; } catch { }
                sb.Append(",\"mem\":").Append(mem).Append(",\"peak\":").Append(peak).Append(",\"commit\":").Append(commit)
                  .Append(",\"paged\":").Append(paged).Append(",\"pagedSys\":").Append(pagedSys)
                  .Append(",\"nonpaged\":").Append(nonpaged).Append(",\"virtual\":").Append(virt);
                long handles = 0; try { handles = p.HandleCount; } catch { }
                sb.Append(",\"handles\":").Append(handles);
                int threads = 0; try { threads = p.Threads.Count; } catch { }
                sb.Append(",\"threads\":").Append(threads);
                string prio = ""; try { prio = p.PriorityClass.ToString(); } catch { }
                sb.Append(",\"priority\":").Append(Quote(prio));
                long affinity = 0; try { affinity = p.ProcessorAffinity.ToInt64(); } catch { }
                sb.Append(",\"affinity\":").Append(affinity);
                long cpuTicks = -1; try { cpuTicks = p.TotalProcessorTime.Ticks; } catch { }
                sb.Append(",\"cpuTicks\":").Append(cpuTicks);

                // IO counters
                long ioRead = 0, ioWrite = 0, ioOther = 0, ioReadOps = 0, ioWriteOps = 0, ioOtherOps = 0;
                try
                {
                    IntPtr h = OpenProcess(0x1400, false, pid);
                    if (h != IntPtr.Zero)
                    {
                        try
                        {
                            IoCounters c;
                            if (GetProcessIoCounters(h, out c))
                            {
                                ioRead = (long)c.ReadBytes; ioWrite = (long)c.WriteBytes; ioOther = (long)c.OtherBytes;
                                ioReadOps = (long)c.ReadOps; ioWriteOps = (long)c.WriteOps; ioOtherOps = (long)c.OtherOps;
                            }
                        }
                        finally { CloseHandle(h); }
                    }
                }
                catch { }
                sb.Append(",\"ioRead\":").Append(ioRead).Append(",\"ioWrite\":").Append(ioWrite).Append(",\"ioOther\":").Append(ioOther)
                  .Append(",\"ioReadOps\":").Append(ioReadOps).Append(",\"ioWriteOps\":").Append(ioWriteOps).Append(",\"ioOtherOps\":").Append(ioOtherOps);

                string cmdLine = "", owner = "", domain = "", wmiPath = "";
                long parentPid = 0;
                try
                {
                    using (var s = new ManagementObjectSearcher("SELECT ProcessId,ParentProcessId,CommandLine,ExecutablePath FROM Win32_Process WHERE ProcessId=" + pid))
                    using (var r = s.Get())
                    {
                        foreach (ManagementObject mo in r)
                        {
                            cmdLine = (mo["CommandLine"] as string) ?? "";
                            wmiPath = (mo["ExecutablePath"] as string) ?? "";
                            if (mo["ParentProcessId"] != null) { try { parentPid = Convert.ToInt64(mo["ParentProcessId"]); } catch { } }
                            break;
                        }
                    }
                }
                catch { }
                try { ProcOwner(pid, out owner, out domain); } catch { }
                if (path.Length == 0) path = wmiPath;
                sb.Append(",\"cmdline\":").Append(Quote(cmdLine));
                sb.Append(",\"owner\":").Append(Quote(owner));
                sb.Append(",\"domain\":").Append(Quote(domain));
                sb.Append(",\"parentPid\":").Append(parentPid);
                sb.Append(",\"exePath\":").Append(Quote(path));

                var tlist = new List<string>();
                try
                {
                    foreach (ProcessThread t in p.Threads)
                    {
                        try
                        {
                            tlist.Add("{\"id\":" + t.Id + ",\"state\":" + Quote(t.ThreadState.ToString()) +
                                ",\"wait\":" + Quote(t.WaitReason.ToString()) + ",\"priority\":" + t.CurrentPriority + "}");
                        }
                        catch { }
                        if (tlist.Count >= 256) break;
                    }
                }
                catch { }
                sb.Append(",\"threadList\":[").Append(string.Join(",", tlist.ToArray())).Append("]}");
                return sb.ToString();
            }
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static string ProcActionJson(int pid, string action, string value)
    {
        if (pid <= 4) return "{\"ok\":false,\"error\":\"protected system process\"}";
        string name = "";
        try { using (var p = Process.GetProcessById(pid)) name = p.ProcessName; }
        catch { return "{\"ok\":false,\"error\":\"process not found\"}"; }
        if (SafeMode) return "{\"ok\":false,\"error\":\"disabled_in_safe_mode\"}";
        if (IsCriticalProc(name)) return "{\"ok\":false,\"error\":\"protected system process\"}";
        action = (action ?? "").Trim().ToLowerInvariant();
        try
        {
            if (action == "suspend" || action == "resume")
            {
                IntPtr h = OpenProcess(0x1800, false, pid);
                if (h == IntPtr.Zero) return "{\"ok\":false,\"error\":\"access denied\"}";
                try
                {
                    int st = action == "suspend" ? NtSuspendProcess(h) : NtResumeProcess(h);
                    if (st != 0) return "{\"ok\":false,\"error\":\"ntstatus_" + st + "\"}";
                }
                finally { CloseHandle(h); }
                Log("proc " + action + " " + name + " pid=" + pid);
                return "{\"ok\":true,\"pid\":" + pid + ",\"action\":\"" + action + "\"}";
            }
            if (action == "priority")
            {
                ProcessPriorityClass pc;
                string v = (value ?? "").Trim().ToLowerInvariant();
                if (v == "idle") pc = ProcessPriorityClass.Idle;
                else if (v == "belownormal") pc = ProcessPriorityClass.BelowNormal;
                else if (v == "normal" || v == "") pc = ProcessPriorityClass.Normal;
                else if (v == "abovenormal") pc = ProcessPriorityClass.AboveNormal;
                else if (v == "high") pc = ProcessPriorityClass.High;
                else if (v == "realtime") pc = ProcessPriorityClass.RealTime;
                else return "{\"ok\":false,\"error\":\"bad priority\"}";
                using (var p = Process.GetProcessById(pid)) p.PriorityClass = pc;
                Log("proc priority " + name + " pid=" + pid + " -> " + pc);
                return "{\"ok\":true,\"pid\":" + pid + ",\"priority\":" + Quote(pc.ToString()) + "}";
            }
            if (action == "affinity")
            {
                string s = (value ?? "").Trim();
                long mask;
                bool ok = s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                    ? long.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out mask)
                    : long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out mask);
                if (!ok || mask <= 0) return "{\"ok\":false,\"error\":\"bad affinity mask\"}";
                using (var p = Process.GetProcessById(pid)) p.ProcessorAffinity = new IntPtr(mask);
                Log("proc affinity " + name + " pid=" + pid + " -> 0x" + mask.ToString("X", CultureInfo.InvariantCulture));
                return "{\"ok\":true,\"pid\":" + pid + ",\"affinity\":" + mask + "}";
            }
            if (action == "select")
            {
                string path = "";
                try { using (var p = Process.GetProcessById(pid)) path = p.MainModule.FileName ?? ""; } catch { }
                if (path.Length == 0) return "{\"ok\":false,\"error\":\"no executable path\"}";
                var psi = new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
                return "{\"ok\":true}";
            }
            return "{\"ok\":false,\"error\":\"unknown action\"}";
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    // ---- Task Manager: startup entries (Run keys + Startup folders) ----
    const string StartupBackupSubKey = @"Software\PrankShowPortal\StartupBackup";
    static readonly string[] StartupRunSubKeys = {
        @"Software\Microsoft\Windows\CurrentVersion\Run",
        @"Software\Microsoft\Windows\CurrentVersion\RunOnce",
        @"Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Run",
        @"Software\Wow6432Node\Microsoft\Windows\CurrentVersion\RunOnce"
    };
    static string StartupBackupName(string id) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(id)); }
    static string StartupEncodeValue(RegistryValueKind kind, object val)
    {
        if (kind == RegistryValueKind.String || kind == RegistryValueKind.ExpandString)
            return ((int)kind) + "|" + Convert.ToBase64String(Encoding.UTF8.GetBytes(Convert.ToString(val) ?? ""));
        if (kind == RegistryValueKind.DWord)
            return ((int)kind) + "|" + Convert.ToInt32(val, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        if (kind == RegistryValueKind.MultiString)
        {
            string[] arr = val as string[];
            return ((int)kind) + "|" + Convert.ToBase64String(Encoding.UTF8.GetBytes(arr != null ? string.Join("\n", arr) : ""));
        }
        byte[] b = val as byte[];
        return ((int)kind) + "|" + Convert.ToBase64String(b ?? new byte[0]);
    }
    static bool StartupDecodeValue(string enc, out RegistryValueKind kind, out object val)
    {
        kind = RegistryValueKind.String; val = null;
        int bar = enc.IndexOf('|');
        if (bar <= 0) return false;
        int k;
        if (!int.TryParse(enc.Substring(0, bar), out k)) return false;
        kind = (RegistryValueKind)k;
        string data = enc.Substring(bar + 1);
        try
        {
            if (kind == RegistryValueKind.String || kind == RegistryValueKind.ExpandString)
                val = Encoding.UTF8.GetString(Convert.FromBase64String(data));
            else if (kind == RegistryValueKind.DWord)
                val = int.Parse(data, CultureInfo.InvariantCulture);
            else if (kind == RegistryValueKind.MultiString)
                val = Encoding.UTF8.GetString(Convert.FromBase64String(data)).Split('\n');
            else
                val = Convert.FromBase64String(data);
            return true;
        }
        catch { return false; }
    }
    static Microsoft.Win32.RegistryKey StartupHive(string hive)
    {
        return hive == "HKCU" ? Microsoft.Win32.Registry.CurrentUser : Microsoft.Win32.Registry.LocalMachine;
    }

    static string StartupJson()
    {
        var rows = new List<string>();
        foreach (string hive in new[] { "HKCU", "HKLM" })
        {
            var root = StartupHive(hive);
            foreach (string sub in StartupRunSubKeys)
            {
                try
                {
                    using (var key = root.OpenSubKey(sub))
                    {
                        if (key == null) continue;
                        string[] names = key.GetValueNames();
                        foreach (string vn in names)
                        {
                            if (string.IsNullOrEmpty(vn)) continue;
                            string command = "";
                            try { command = Convert.ToString(key.GetValue(vn)) ?? ""; } catch { }
                            string id = hive + "|" + sub + "|" + vn;
                            var sb = new StringBuilder();
                            sb.Append("{\"id\":").Append(Quote(id))
                              .Append(",\"name\":").Append(Quote(vn))
                              .Append(",\"command\":").Append(Quote(command))
                              .Append(",\"location\":").Append(Quote(hive + "\\" + sub))
                              .Append(",\"source\":\"Registry\"")
                              .Append(",\"enabled\":true,\"canToggle\":true}");
                            rows.Add(sb.ToString());
                        }
                    }
                }
                catch { }
            }
        }
        // Disabled entries backed up by this portal
        try
        {
            using (var bk = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(StartupBackupSubKey))
            {
                if (bk != null)
                {
                    foreach (string bn in bk.GetValueNames())
                    {
                        try
                        {
                            string rec = Convert.ToString(bk.GetValue(bn));
                            string id = Encoding.UTF8.GetString(Convert.FromBase64String(bn));
                            int us = rec.IndexOf('\u001f');
                            string command = us > 0 ? rec.Substring(0, us) : "";
                            string[] parts = id.Split(new[] { '|' }, 3);
                            if (parts.Length < 3) continue;
                            var sb = new StringBuilder();
                            sb.Append("{\"id\":").Append(Quote(id))
                              .Append(",\"name\":").Append(Quote(parts[2]))
                              .Append(",\"command\":").Append(Quote(command))
                              .Append(",\"location\":").Append(Quote(parts[0] + "\\" + parts[1]))
                              .Append(",\"source\":\"Registry (disabled)\"")
                              .Append(",\"enabled\":false,\"canToggle\":true}");
                            rows.Add(sb.ToString());
                        }
                        catch { }
                    }
                }
            }
        }
        catch { }
        // Startup folders
        foreach (string folder in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Startup), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup) })
        {
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
                foreach (string f in Directory.GetFiles(folder))
                {
                    string id = "folder|" + f;
                    string fn = Path.GetFileName(f);
                    var sb = new StringBuilder();
                    sb.Append("{\"id\":").Append(Quote(id))
                      .Append(",\"name\":").Append(Quote(fn))
                      .Append(",\"command\":").Append(Quote(f))
                      .Append(",\"location\":").Append(Quote(folder))
                      .Append(",\"source\":\"Startup folder\"")
                      .Append(",\"enabled\":true,\"canToggle\":false}");
                    rows.Add(sb.ToString());
                }
            }
            catch { }
        }
        return "{\"ok\":true,\"items\":[" + string.Join(",", rows.ToArray()) + "]}";
    }

    static string StartupSet(string id, bool enabled)
    {
        if (string.IsNullOrEmpty(id) || id.StartsWith("folder|", StringComparison.Ordinal))
            return "{\"ok\":false,\"error\":\"not toggleable\"}";
        string[] parts = id.Split(new[] { '|' }, 3);
        if (parts.Length < 3) return "{\"ok\":false,\"error\":\"bad id\"}";
        string hive = parts[0], sub = parts[1], vn = parts[2];
        if (hive != "HKCU" && hive != "HKLM") return "{\"ok\":false,\"error\":\"bad hive\"}";
        try
        {
            var root = StartupHive(hive);
            using (var bk = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(StartupBackupSubKey))
            {
                string bn = StartupBackupName(id);
                if (enabled)
                {
                    string rec = bk != null ? Convert.ToString(bk.GetValue(bn)) : null;
                    if (string.IsNullOrEmpty(rec)) return "{\"ok\":false,\"error\":\"no backup for entry\"}";
                    int us = rec.IndexOf('\u001f');
                    if (us < 0) return "{\"ok\":false,\"error\":\"corrupt backup\"}";
                    string enc = rec.Substring(us + 1);
                    RegistryValueKind kind; object val;
                    if (!StartupDecodeValue(enc, out kind, out val)) return "{\"ok\":false,\"error\":\"corrupt backup value\"}";
                    using (var key = root.CreateSubKey(sub))
                    {
                        if (key == null) return "{\"ok\":false,\"error\":\"cannot open key\"}";
                        key.SetValue(vn, val, kind);
                    }
                    if (bk != null) bk.DeleteValue(bn, false);
                    Log("startup enabled: " + id);
                    return "{\"ok\":true}";
                }
                else
                {
                    string command = "";
                    using (var key = root.OpenSubKey(sub, true))
                    {
                        if (key == null) return "{\"ok\":false,\"error\":\"key not found\"}";
                        object raw = key.GetValue(vn);
                        if (raw == null) return "{\"ok\":false,\"error\":\"entry not found\"}";
                        command = Convert.ToString(raw) ?? "";
                        RegistryValueKind kind = key.GetValueKind(vn);
                        string enc = StartupEncodeValue(kind, raw);
                        if (bk == null) return "{\"ok\":false,\"error\":\"cannot create backup\"}";
                        bk.SetValue(bn, command + "\u001f" + enc, RegistryValueKind.String);
                        key.DeleteValue(vn, false);
                    }
                    Log("startup disabled: " + id);
                    return "{\"ok\":true}";
                }
            }
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static string ServicesJson()
    {
        var rows = new List<string>();
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Name,DisplayName,State,StartMode,ProcessId,Description,PathName,StartName FROM Win32_Service"))
            using (var r = s.Get())
            {
                foreach (ManagementObject mo in r)
                {
                    try
                    {
                        string nm = (mo["Name"] as string) ?? "";
                        if (nm.Length == 0) continue;
                        var sb = new StringBuilder();
                        sb.Append("{\"name\":").Append(Quote(nm))
                          .Append(",\"display\":").Append(Quote((mo["DisplayName"] as string) ?? ""))
                          .Append(",\"state\":").Append(Quote((mo["State"] as string) ?? ""))
                          .Append(",\"startMode\":").Append(Quote((mo["StartMode"] as string) ?? ""))
                          .Append(",\"pid\":").Append(mo["ProcessId"] != null ? Convert.ToInt32(mo["ProcessId"]) : 0)
                          .Append(",\"description\":").Append(Quote((mo["Description"] as string) ?? ""))
                          .Append(",\"path\":").Append(Quote((mo["PathName"] as string) ?? ""))
                          .Append(",\"account\":").Append(Quote((mo["StartName"] as string) ?? ""))
                          .Append('}');
                        rows.Add(sb.ToString());
                    }
                    catch { }
                }
            }
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
        return "{\"ok\":true,\"services\":[" + string.Join(",", rows.ToArray()) + "]}";
    }

    static string ServiceActionJson(string name, string action)
    {
        if (string.IsNullOrEmpty(name) || !Regex.IsMatch(name, @"^[A-Za-z0-9_.\-]+$"))
            return "{\"ok\":false,\"error\":\"bad service name\"}";
        if (SafeMode) return "{\"ok\":false,\"error\":\"disabled_in_safe_mode\"}";
        string method;
        string a = (action ?? "").ToLowerInvariant();
        if (a == "start") method = "StartService";
        else if (a == "stop") method = "StopService";
        else if (a == "pause") method = "PauseService";
        else if (a == "resume") method = "ResumeService";
        else if (a == "restart") method = "RestartService";
        else return "{\"ok\":false,\"error\":\"unknown action\"}";
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT * FROM Win32_Service WHERE Name='" + name.Replace("'", "''") + "'"))
            using (var r = s.Get())
            {
                foreach (ManagementObject mo in r)
                {
                    int code = -1;
                    if (a == "restart")
                    {
                        var o1 = mo.InvokeMethod("StopService", null, null) as ManagementBaseObject;
                        int c1 = o1 != null && o1["ReturnValue"] != null ? Convert.ToInt32(o1["ReturnValue"]) : -1;
                        Thread.Sleep(600);
                        var o2 = mo.InvokeMethod("StartService", null, null) as ManagementBaseObject;
                        int c2 = o2 != null && o2["ReturnValue"] != null ? Convert.ToInt32(o2["ReturnValue"]) : -1;
                        code = c2 == 0 || c2 == 10 ? 0 : c2;
                    }
                    else
                    {
                        var o = mo.InvokeMethod(method, null, null) as ManagementBaseObject;
                        code = o != null && o["ReturnValue"] != null ? Convert.ToInt32(o["ReturnValue"]) : -1;
                    }
                    bool ok = code == 0 || code == 10;
                    if (!ok) Log("service " + name + " " + a + " failed code=" + code);
                    return "{\"ok\":" + (ok ? "true" : "false") + ",\"code\":" + code + (ok ? "" : ",\"error\":\"win32_" + code + "\"") + "}";
                }
            }
            return "{\"ok\":false,\"error\":\"service not found\"}";
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static string UsersJson()
    {
        string raw = RunHidden("query", "user");
        var rows = new List<string>();
        try
        {
            string[] lines = raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith(">", StringComparison.Ordinal)) line = line.TrimStart('>', ' ');
                string[] p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 3) continue;
                int id;
                if (!int.TryParse(p[2], out id)) continue;
                string state = p.Length > 3 ? p[3] : "";
                string idle = p.Length > 4 ? p[4] : "";
                string logon = p.Length > 5 ? string.Join(" ", p, 5, p.Length - 5) : (p.Length > 4 ? p[4] : "");
                var sb = new StringBuilder();
                sb.Append("{\"user\":").Append(Quote(p[0]))
                  .Append(",\"sessionName\":").Append(Quote(p[1]))
                  .Append(",\"sessionId\":").Append(id)
                  .Append(",\"state\":").Append(Quote(state))
                  .Append(",\"idle\":").Append(Quote(idle))
                  .Append(",\"logon\":").Append(Quote(logon)).Append('}');
                rows.Add(sb.ToString());
            }
        }
        catch { }
        return "{\"ok\":true,\"current\":{\"user\":" + Quote(Environment.UserName) + ",\"domain\":" + Quote(Environment.UserDomainName) +
            "},\"users\":[" + string.Join(",", rows.ToArray()) + "],\"raw\":" + Quote(raw) + "}";
    }

    // ---- Task Manager: storage reliability (temperatures, wear, hours) ----
    static string QueryStorageJson()
    {
        try
        {
            string script =
                "try { Get-PhysicalDisk | ForEach-Object { $d=$_; $c=$null; try { $c = $d | Get-StorageReliabilityCounter -ErrorAction Stop } catch {}; " +
                "$t=''; $mt=''; $w=''; $h=''; $re=''; $we=''; " +
                "if($c){ $t=$c.Temperature; $mt=$c.TemperatureMax; $w=$c.Wear; $h=$c.PowerOnHours; $re=$c.ReadErrorsTotal; $we=$c.WriteErrorsTotal }; " +
                "Write-Output (($d.FriendlyName) + [char]9 + ($d.MediaType) + [char]9 + ($d.Size) + [char]9 + ($d.HealthStatus) + [char]9 + ($d.BusType) + [char]9 + ($d.OperationalStatus) + [char]9 + $t + [char]9 + $mt + [char]9 + $w + [char]9 + $h + [char]9 + $re + [char]9 + $we) } } catch { }";
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + script + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (var p = Process.Start(psi))
            {
                var tr = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(12000)) { try { p.Kill(); } catch { } return "[]"; }
                string o = tr.Result;
                var rows = new List<string>();
                foreach (string rawLine in o.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0) continue;
                    string[] f = line.Split('\t');
                    if (f.Length < 6) continue;
                    Func<string, string> numOrNull = delegate(string s)
                    {
                        double d;
                        if (double.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                            return d.ToString("0.##", CultureInfo.InvariantCulture);
                        return "null";
                    };
                    var sb = new StringBuilder();
                    sb.Append("{\"name\":").Append(Quote(f[0].Trim()))
                      .Append(",\"media\":").Append(Quote(f[1].Trim()))
                      .Append(",\"size\":").Append(numOrNull(f[2]))
                      .Append(",\"health\":").Append(Quote(f[3].Trim()))
                      .Append(",\"bus\":").Append(Quote(f[4].Trim()))
                      .Append(",\"status\":").Append(Quote(f[5].Trim()))
                      .Append(",\"temp\":").Append(numOrNull(f.Length > 6 ? f[6] : ""))
                      .Append(",\"tempMax\":").Append(numOrNull(f.Length > 7 ? f[7] : ""))
                      .Append(",\"wear\":").Append(numOrNull(f.Length > 8 ? f[8] : ""))
                      .Append(",\"hours\":").Append(numOrNull(f.Length > 9 ? f[9] : ""))
                      .Append(",\"readErrors\":").Append(numOrNull(f.Length > 10 ? f[10] : ""))
                      .Append(",\"writeErrors\":").Append(numOrNull(f.Length > 11 ? f[11] : ""))
                      .Append('}');
                    rows.Add(sb.ToString());
                }
                return "[" + string.Join(",", rows.ToArray()) + "]";
            }
        }
        catch { return "[]"; }
    }

    // ---- Task Manager: extra thermal/hardware sensors (ACPI, LHM/OHM, battery) ----
    static List<string> PollExtraSensors()
    {
        var list = new List<string>();
        // ACPI thermal zones
        try
        {
            var scope = new ManagementScope(@"\\.\root\wmi");
            scope.Connect();
            using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT InstanceName,CurrentTemperature FROM MSAcpi_ThermalZoneTemperature")))
            using (var r = s.Get())
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (ManagementObject mo in r)
                {
                    try
                    {
                        double raw = Convert.ToDouble(mo["CurrentTemperature"], CultureInfo.InvariantCulture);
                        double c = raw / 10.0 - 273.15;
                        if (c < -40 || c > 200) continue;
                        string label = Convert.ToString(mo["InstanceName"]) ?? "Thermal zone";
                        int bs = label.LastIndexOf('\\');
                        if (bs >= 0 && bs + 1 < label.Length) label = label.Substring(bs + 1);
                        if (!seen.Add(label)) continue;
                        list.Add("{\"group\":\"ACPI\",\"name\":" + Quote(label) + ",\"kind\":\"temperature\",\"val\":" +
                            c.ToString("0.0", CultureInfo.InvariantCulture) + ",\"unit\":\"C\",\"source\":\"ACPI WMI\"}");
                    }
                    catch { }
                }
            }
        }
        catch { }
        // Windows Thermal Zone Information performance counters (works without ACPI WMI admin rights)
        try
        {
            var scope = new ManagementScope(@"\\.\root\cimv2");
            scope.Connect();
            using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Name,Temperature,HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation")))
            using (var r = s.Get())
            {
                foreach (ManagementObject mo in r)
                {
                    try
                    {
                        string label = Convert.ToString(mo["Name"]) ?? "Thermal zone";
                        double hp = 0;
                        bool got = false;
                        if (mo["HighPrecisionTemperature"] != null)
                        {
                            try { hp = Convert.ToDouble(mo["HighPrecisionTemperature"], CultureInfo.InvariantCulture); } catch { }
                            if (hp > 0) got = true;
                        }
                        double c;
                        if (got) c = hp / 10.0 - 273.15;
                        else
                        {
                            double tv = mo["Temperature"] != null ? Convert.ToDouble(mo["Temperature"], CultureInfo.InvariantCulture) : 0;
                            if (tv <= 0) continue;
                            c = tv - 273.15;
                        }
                        if (c < -40 || c > 200) continue;
                        list.Add("{\"group\":\"ACPI\",\"name\":" + Quote(label) + ",\"kind\":\"temperature\",\"val\":" +
                            c.ToString("0.0", CultureInfo.InvariantCulture) + ",\"unit\":\"C\",\"source\":\"Windows Thermal Zone\"}");
                    }
                    catch { }
                }
            }
        }
        catch { }
        // LibreHardwareMonitor / OpenHardwareMonitor WMI namespaces (when running)
        foreach (string ns in new[] { @"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor" })
        {
            try
            {
                var scope = new ManagementScope(@"\\.\" + ns);
                scope.Connect();
                using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Name,SensorType,Value,Identifier FROM Sensor")))
                using (var r = s.Get())
                {
                    int added = 0;
                    foreach (ManagementObject mo in r)
                    {
                        try
                        {
                            string st = Convert.ToString(mo["SensorType"]) ?? "";
                            string kind = st.ToLowerInvariant();
                            double val = Convert.ToDouble(mo["Value"], CultureInfo.InvariantCulture);
                            if (double.IsNaN(val) || double.IsInfinity(val)) continue;
                            string unit = kind == "temperature" ? "C" : kind == "fan" ? "RPM" : kind == "power" ? "W" :
                                kind == "clock" ? "MHz" : kind == "voltage" ? "V" : kind == "load" ? "%" : "";
                            string id = Convert.ToString(mo["Identifier"]) ?? "";
                            string grp = "Hardware";
                            if (id.IndexOf("/gpu", StringComparison.OrdinalIgnoreCase) >= 0) grp = "GPU";
                            else if (id.IndexOf("/cpu", StringComparison.OrdinalIgnoreCase) >= 0) grp = "CPU";
                            else if (id.IndexOf("/ram", StringComparison.OrdinalIgnoreCase) >= 0) grp = "RAM";
                            else if (id.IndexOf("/hdd", StringComparison.OrdinalIgnoreCase) >= 0 || id.IndexOf("/nvme", StringComparison.OrdinalIgnoreCase) >= 0) grp = "Storage";
                            list.Add("{\"group\":" + Quote(grp) + ",\"name\":" + Quote(Convert.ToString(mo["Name"]) ?? kind) +
                                ",\"kind\":" + Quote(kind) + ",\"val\":" + val.ToString("0.##", CultureInfo.InvariantCulture) +
                                ",\"unit\":" + Quote(unit) + ",\"source\":" + Quote(ns.Replace("root\\", "")) + "}");
                            if (++added > 500) break;
                        }
                        catch { }
                    }
                }
                break;
            }
            catch { }
        }
        // Battery temperature (root\wmi BatteryStatus) when exposed by firmware
        try
        {
            var scope = new ManagementScope(@"\\.\root\wmi");
            using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Temperature FROM BatteryStatus")))
            using (var r = s.Get())
            {
                foreach (ManagementObject mo in r)
                {
                    try
                    {
                        if (mo["Temperature"] == null) continue;
                        double t = Convert.ToDouble(mo["Temperature"], CultureInfo.InvariantCulture);
                        if (t <= 0 || t > 120) continue;
                        list.Add("{\"group\":\"Battery\",\"name\":\"Battery temperature\",\"kind\":\"temperature\",\"val\":" +
                            t.ToString("0.0", CultureInfo.InvariantCulture) + ",\"unit\":\"C\",\"source\":\"Battery WMI\"}");
                        break;
                    }
                    catch { }
                }
            }
        }
        catch { }
        // Elevated LibreHardwareMonitor sensor bridge (logs\sensors.json, refreshed every ~2s)
        try
        {
            bool fresh;
            List<string> bridge = ReadBridgeSensors(out fresh);
            if (bridge != null) list.AddRange(bridge);
        }
        catch { }
        return list;
    }

    static string ReadTextShared(string path)
    {
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var sr = new StreamReader(fs, Encoding.UTF8, true))
            return sr.ReadToEnd();
    }

    static List<string> ReadBridgeSensors(out bool fresh)
    {
        fresh = false;
        try
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "sensors.json");
            if (!File.Exists(path)) return null;
            string txt = ReadTextShared(path);
            Match mt = Regex.Match(txt, "\"ts\"\\s*:\\s*(\\d+)");
            long tsVal;
            if (!mt.Success || !long.TryParse(mt.Groups[1].Value, out tsVal)) return null;
            long nowMs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            if (nowMs - tsVal > 15000 || tsVal - nowMs > 300000) return null;
            int key = txt.IndexOf("\"sensors\":[", StringComparison.Ordinal);
            if (key < 0) return null;
            int start = txt.IndexOf('[', key);
            int depth = 0, end = -1;
            bool inStr = false, esc = false;
            for (int i = start; i < txt.Length; i++)
            {
                char ch = txt[i];
                if (inStr)
                {
                    if (esc) esc = false;
                    else if (ch == '\\') esc = true;
                    else if (ch == '"') inStr = false;
                }
                else if (ch == '"') inStr = true;
                else if (ch == '[') depth++;
                else if (ch == ']')
                {
                    depth--;
                    if (depth == 0) { end = i; break; }
                }
            }
            if (end < 0) return null;
            string arr = txt.Substring(start + 1, end - start - 1);
            var rows = new List<string>();
            foreach (Match m in Regex.Matches(arr, "\\{[^{}]*\\}"))
            {
                string obj = m.Value;
                if (obj.IndexOf("\"val\":", StringComparison.Ordinal) >= 0 &&
                    obj.IndexOf("\"name\":", StringComparison.Ordinal) >= 0)
                    rows.Add(obj);
            }
            fresh = true;
            return rows;
        }
        catch { return null; }
    }

    static string JsonFieldString(string obj, string key)
    {
        Match m = Regex.Match(obj, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
        if (!m.Success) return "";
        try { return Regex.Unescape(m.Groups[1].Value); } catch { return m.Groups[1].Value; }
    }

    static double? JsonFieldNumber(string obj, string key)
    {
        Match m = Regex.Match(obj, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+(?:\\.\\d+)?(?:[eE][+-]?\\d+)?)");
        double v;
        if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
        return null;
    }

    static double? FindSensorValue(List<string> rows, string group, string kind, string[] preferredNames)
    {
        if (rows == null) return null;
        double? fallback = null;
        foreach (string row in rows)
        {
            if (!string.Equals(JsonFieldString(row, "group"), group, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.Equals(JsonFieldString(row, "kind"), kind, StringComparison.OrdinalIgnoreCase)) continue;
            double? val = JsonFieldNumber(row, "val");
            if (!val.HasValue) continue;
            string name = JsonFieldString(row, "name");
            for (int i = 0; i < preferredNames.Length; i++)
            {
                if (name.IndexOf(preferredNames[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return val;
            }
            if (!fallback.HasValue) fallback = val;
        }
        return fallback;
    }

    static string CleanPsErr(string err)
    {
        if (string.IsNullOrEmpty(err) || err.IndexOf("#< CLIXML", StringComparison.Ordinal) < 0) return err ?? "";
        var sb = new StringBuilder();
        foreach (Match m in Regex.Matches(err, "<S S=\"Error\">(.*?)</S>", RegexOptions.Singleline))
        {
            string t = m.Groups[1].Value;
            t = t.Replace("_x000D_", "\r").Replace("_x000A_", "\n");
            t = t.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&amp;", "&");
            sb.Append(t);
        }
        string res = sb.ToString().Trim();
        return res.Length > 0 ? res : err;
    }

    static string RunPowerShellCmd(string cmd)
    {
        if (cmd.Length == 0) return "{\"ok\":false,\"error\":\"empty command\"}";
        try
        {
            string wrapped = "$ProgressPreference='SilentlyContinue'; " + cmd + " 2>&1 | Out-String";
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(wrapped));
            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + encoded);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (var p = Process.Start(psi))
            {
                string outp = p.StandardOutput.ReadToEnd();
                string errp = CleanPsErr(p.StandardError.ReadToEnd());
                if (!p.WaitForExit(20000)) { try { p.Kill(); } catch { } }
                int code = 0; try { code = p.ExitCode; } catch { }
                Log("run ps: " + cmd);
                var sb = new StringBuilder();
                sb.Append("{\"ok\":true,\"exit\":").Append(code);
                sb.Append(",\"out\":").Append(Quote(outp));
                sb.Append(",\"err\":").Append(Quote(errp));
                sb.Append('}');
                return sb.ToString();
            }
        }
        catch (Exception e)
        {
            Log("run ps failed: " + e.Message);
            return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}";
        }
    }

    static string LaunchProgram(string prog, string args, string wd)
    {
        if (prog.Length == 0) return "{\"ok\":false,\"error\":\"empty program\"}";
        try
        {
            var psi = new ProcessStartInfo(prog, args ?? "");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = false;
            // Working directory: an explicit wd wins; otherwise default to the folder
            // holding the exe so programs that resolve relative files next to themselves
            // find relative files when launched from the portal.
            if (!string.IsNullOrEmpty(wd)) psi.WorkingDirectory = wd;
            else { var d = Path.GetDirectoryName(prog); if (d != null && Directory.Exists(d)) psi.WorkingDirectory = d; }
            var p = Process.Start(psi);
            Log("launch prog: " + prog + (args.Length > 0 ? " " + args : "") + " pid=" + p.Id);
            return "{\"ok\":true,\"pid\":" + p.Id + ",\"prog\":" + Quote(prog) + "}";
        }
        catch (Exception e)
        {
            Log("launch prog failed: " + e.Message);
            return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}";
        }
    }

    static int KeyNameToVk(string name)
    {
        if (string.IsNullOrEmpty(name)) return 0;
        int[] v;
        if (NameToVk.TryGetValue(name, out v) && v.Length > 0) return v[0];
        int direct;
        if (int.TryParse(name, out direct)) return direct;
        return 0;
    }

    static string VkName(int vk)
    {
        string n;
        return VkToName.TryGetValue(vk, out n) ? n : ("VK" + vk);
    }

    static void SetKeyRemapByName(string fromName, string toName)
    {
        if (string.IsNullOrEmpty(fromName)) return;
        int to = KeyNameToVk(toName);
        int[] fromVks;
        if (NameToVk.TryGetValue(fromName, out fromVks) && fromVks.Length > 0)
        {
            int fromPrimary = fromVks[0];
            bool remove = (to <= 0 || to == fromPrimary || Array.IndexOf(fromVks, to) >= 0);
            lock (gate)
            {
                foreach (int fv in fromVks)
                {
                    if (remove) { keyRemap.Remove(fv); remapDown.Remove(fv); }
                    else keyRemap[fv] = to;
                }
            }
            Log("remap key " + VkName(fromPrimary) + " -> " + (remove ? "(none)" : VkName(to)));
            return;
        }
        SetKeyRemap(KeyNameToVk(fromName), to);
    }

    static void SetKeyRemap(int from, int to)
    {
        if (from <= 0) return;
        lock (gate)
        {
            if (to <= 0 || to == from) keyRemap.Remove(from);
            else keyRemap[from] = to;
        }
        Log("remap key " + VkName(from) + " -> " + (to <= 0 ? "(none)" : VkName(to)));
    }

    static void SetMouseRemap(string from, string to)
    {
        from = NormalizeMouseButton(from);
        to = NormalizeMouseButton(to);
        if (!IsRemappableMouse(from)) return;
        lock (gate)
        {
            if (!IsRemappableMouse(to) || to == from) mouseRemap.Remove(from);
            else mouseRemap[from] = to;
        }
        Log("remap mouse " + from + " -> " + (to.Length == 0 ? "(none)" : to));
    }

    static string NormalizeMouseButton(string name)
    {
        string s = (name ?? "").Trim().ToLowerInvariant();
        if (s == "x1" || s == "xbutton1" || s == "button4" || s == "button 4" || s == "4") return "back";
        if (s == "x2" || s == "xbutton2" || s == "button5" || s == "button 5" || s == "5") return "forward";
        return s;
    }

    static bool IsRemappableMouse(string name)
    {
        return name == "left" || name == "right" || name == "middle" || name == "back" || name == "forward";
    }

    static string RemapsJson()
    {
        var sb = new StringBuilder();
        sb.Append("{\"keys\":[");
        bool first = true;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        lock (gate)
        {
            foreach (var kv in keyRemap)
            {
                string fn = VkName(kv.Key);
                string tn = VkName(kv.Value);
                if (!seen.Add(fn + "->" + tn)) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"from\":").Append(Quote(fn))
                  .Append(",\"to\":").Append(Quote(tn))
                  .Append(",\"fromVk\":").Append(kv.Key)
                  .Append(",\"toVk\":").Append(kv.Value).Append('}');
            }
        }
        sb.Append("],\"mouse\":[");
        first = true;
        lock (gate)
        {
            foreach (var kv in mouseRemap)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"from\":").Append(Quote(kv.Key)).Append(",\"to\":").Append(Quote(kv.Value)).Append('}');
            }
        }
        sb.Append("]}");
        return sb.ToString();
    }

    static bool IsExtendedVk(int vk)
    {
        switch (vk)
        {
            case 0x21: case 0x22: case 0x23: case 0x24: case 0x25: case 0x26: case 0x27: case 0x28:
            case 0x2D: case 0x2E: case 0x90: case 0x2C: case 0x6F: case 0xA3: case 0xA5:
                return true;
            default: return false;
        }
    }

    static void SendKey(int vk, bool down)
    {
        uint flags = down ? 0u : 0x0002u;
        if (IsExtendedVk(vk)) flags |= 0x0001u;
        keybd_event((byte)vk, 0, flags, INJECT_TAG);
    }

    static void SendMouse(string btn, bool down)
    {
        uint f = 0;
        uint data = 0;
        if (btn == "left") f = down ? 0x0002u : 0x0004u;
        else if (btn == "right") f = down ? 0x0008u : 0x0010u;
        else if (btn == "middle") f = down ? 0x0020u : 0x0040u;
        else if (btn == "back") { f = down ? 0x0080u : 0x0100u; data = 1; }
        else if (btn == "forward") { f = down ? 0x0080u : 0x0100u; data = 2; }
        if (f != 0) mouse_event(f, 0, 0, data, INJECT_TAG);
    }

    static void DeleteMedia(string name)
    {
        if (name.Length == 0) return;
        string path = Path.Combine(uploadsDir, name);
        lock (mediaGate) { if (mediaActive && mediaFile.Equals(name, StringComparison.OrdinalIgnoreCase)) StopMedia("deleted"); }
        try
        {
            if (File.Exists(path)) { File.Delete(path); Log("deleted " + name); }
        }
        catch (Exception e) { Log("delete failed " + name + ": " + e.Message); }
    }

    static string FindBrowser()
    {
        string[] paths = {
            @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
            @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
            @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe"
        };
        foreach (var p in paths) if (File.Exists(p)) return p;
        return null;
    }

    static string PlayProfile(int gen)
    {
        return Path.Combine(Path.GetTempPath(), "PrankShow-play-" + gen);
    }

    static string PlayerExe
    {
        get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Player.exe"); }
    }

    static bool UseNativePlayer(string name)
    {
        if (!File.Exists(PlayerExe)) return false;
        string ext = Path.GetExtension(name ?? "").ToLowerInvariant();
        if (ext == ".webm" || ext == ".opus" || ext == ".avif" || ext == ".ogv" ||
            ext == ".ogg" || ext == ".oga" || ext == ".mkv" || ext == ".webp") return false;
        return true;
    }

    static Process LaunchBrowser(string url, int gen)
    {
        string name = Query(url, "name");
        string profile = PlayProfile(gen);
        if (UseNativePlayer(name))
        {
            string file = Path.Combine(uploadsDir, name);
            string loopArg = Query(url, "loop") == "0" ? "0" : "1";
            string kind = KindOf(name);
            string fallback = "http://localhost:" + listenPort + "/play?name=" +
                Uri.EscapeDataString(name) + "&loop=" + loopArg;
            // The native player is launched with the portal's own (elevated)
            // token, gets High priority, tiles the whole virtual screen, loops
            // forever and refuses Alt+F4. If its codec cannot decode the clip it
            // falls back to the same browser page in this generation's profile.
            var npsi = new ProcessStartInfo(PlayerExe,
                "\"" + file + "\" " + loopArg + " " + kind +
                " \"" + fallback + "\" \"" + profile + "\"");
            npsi.UseShellExecute = false;
            npsi.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;
            Process np = Process.Start(npsi);
            BoostPriority(np);
            TrackPlayer(gen, np.Id);
            return np;
        }
        string exe = FindBrowser();
        try { Directory.CreateDirectory(profile); } catch { }
        if (exe == null)
        {
            var plain = new ProcessStartInfo(url);
            plain.UseShellExecute = true;
            Process pp = Process.Start(plain);
            TrackPlayer(gen, pp.Id);
            return pp;
        }
        var psi = new ProcessStartInfo(exe);
        psi.UseShellExecute = false;
        psi.Arguments = "--app=\"" + url + "\" --start-fullscreen --user-data-dir=\"" + profile + "\"" +
            " --no-first-run --no-default-browser-check --disable-session-crashed-bubble" +
            " --autoplay-policy=no-user-gesture-required --disable-pinch" +
            " --overscroll-history-navigation=0 --disable-features=Translate,msEdgeSidebarV2";
        Process bp = Process.Start(psi);
        BoostPriority(bp);
        TrackPlayer(gen, bp.Id);
        return bp;
    }

    static void BoostPriority(Process p)
    {
        try { p.PriorityClass = ProcessPriorityClass.High; } catch { }
    }

    static bool PidAlive(int pid)
    {
        try
        {
            using (var p = Process.GetProcessById(pid)) return !p.HasExited;
        }
        catch { return false; }
    }

    static void TrackPlayer(int gen, int pid)
    {
        if (pid <= 0) return;
        lock (genPidsGate)
        {
            List<int> l;
            if (!genPids.TryGetValue(gen, out l)) { l = new List<int>(); genPids[gen] = l; }
            if (!l.Contains(pid)) l.Add(pid);
        }
    }

    // Every live process for this generation: the ones we launched (tracked by
    // pid) plus any browser children that carry the generation's private
    // profile. Tracking by pid means a relaunch can never see the previous
    // clip's player as "still running".
    static List<int> PlayersFor(int gen)
    {
        var pids = new List<int>();
        var seen = new HashSet<int>();
        lock (genPidsGate)
        {
            List<int> tracked;
            if (genPids.TryGetValue(gen, out tracked))
            {
                foreach (int id in tracked.ToArray())
                {
                    if (PidAlive(id)) { if (seen.Add(id)) pids.Add(id); }
                    else tracked.Remove(id);
                }
            }
        }
        string needle = PlayProfile(gen);
        try
        {
            using (var searcher = new ManagementObjectSearcher(
                "SELECT ProcessId,CommandLine FROM Win32_Process WHERE Name='msedge.exe' OR Name='chrome.exe' OR Name='Player.exe'"))
            using (var results = searcher.Get())
            {
                foreach (ManagementObject mo in results)
                {
                    string cmd = mo["CommandLine"] as string;
                    if (cmd == null) continue;
                    if (cmd.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    object pid = mo["ProcessId"];
                    if (pid == null) continue;
                    int id = Convert.ToInt32(pid);
                    if (seen.Add(id)) pids.Add(id);
                }
            }
        }
        catch { }
        return pids;
    }

    static void KillPlayers(int gen)
    {
        foreach (int pid in PlayersFor(gen))
        {
            try
            {
                RunHidden("taskkill", "/PID " + pid + " /T /F");
            }
            catch { try { Process.GetProcessById(pid).Kill(); } catch { } }
        }
        lock (genPidsGate) { genPids.Remove(gen); }
    }

    static void StartMedia(string name, bool loop)
    {
        if (name.Length == 0) { Log("play: empty name"); return; }
        string path = Path.Combine(uploadsDir, name);
        if (!File.Exists(path)) { Log("play: missing " + name); return; }
        StopMedia("switch");
        int gen;
        lock (mediaGate)
        {
            mediaFile = name;
            mediaKind = KindOf(name);
            mediaLoop = loop;
            mediaActive = true;
            gen = ++mediaGen;
        }
        string url = "http://localhost:" + listenPort + "/play?name=" +
                     Uri.EscapeDataString(name) + "&loop=" + (loop ? "1" : "0");
        try
        {
            Process p = LaunchBrowser(url, gen);
            Log("play " + name + " kind=" + mediaKind + " loop=" + loop + " pid=" + (p != null ? p.Id : 0));
        }
        catch (Exception e)
        {
            Log("play failed: " + e.Message);
            StopMedia("launch failed");
            return;
        }
        var t = new Thread(delegate() { MonitorPlayback(gen, url); });
        t.IsBackground = true;
        t.Start();
    }

    static void StopMedia(string reason)
    {
        string was;
        int gen;
        lock (mediaGate)
        {
            was = mediaFile;
            mediaActive = false;
            mediaFile = "";
            mediaKind = "";
            gen = mediaGen;
            mediaGen++;
        }
        if (gen > 0) KillPlayers(gen);
        if (was.Length > 0) Log("stop media " + was + " (" + reason + ")");
    }

    static void MonitorPlayback(int gen, string url)
    {
        // Watchdog: the clip must not stop. If the player exits (Alt+F4, crash,
        // task manager, session hiccup) it is restarted, forever, with a small
        // backoff. A clip that stays up for 20s resets the retry counter.
        int relaunches = 0;
        int noWindow = 0;
        DateTime healthy = DateTime.UtcNow;
        Thread.Sleep(1200);
        while (true)
        {
            lock (mediaGate) { if (!mediaActive || gen != mediaGen) return; }

            List<int> pids = PlayersFor(gen);
            IntPtr hwnd = IntPtr.Zero;
            foreach (int pid in pids)
            {
                IntPtr h = FindPlayerWindow(pid);
                if (h != IntPtr.Zero) { hwnd = h; break; }
            }

            if (pids.Count == 0)
            {
                relaunches++;
                try
                {
                    Process np = LaunchBrowser(url, gen);
                    Log("player gone -> relaunched pid=" + (np != null ? np.Id : 0) + " (restart " + relaunches + ")");
                    healthy = DateTime.UtcNow;
                    noWindow = 0;
                }
                catch (Exception e)
                {
                    Log("relaunch failed: " + e.Message + " (will retry)");
                }
                Thread.Sleep(Math.Min(700 + relaunches * 120, 3000));
                continue;
            }

            if ((DateTime.UtcNow - healthy).TotalSeconds > 20) { relaunches = 0; healthy = DateTime.UtcNow; }

            if (hwnd == IntPtr.Zero)
            {
                noWindow++;
                if (noWindow >= 15)   // slow decoder / slow disk gets 15s of grace
                {
                    Log("player has no window for 15s; killing and restarting");
                    KillPlayers(gen);
                    noWindow = 0;
                    continue;
                }
            }
            else
            {
                noWindow = 0;
                // Keep it over everything, including the taskbar and other
                // always-on-top windows.
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
            }
            Thread.Sleep(1000);
        }
    }

    // Process.MainWindowHandle reports 0 for tool windows (ShowInTaskbar=false),
    // which used to make the watchdog think the player had died. Enumerate top
    // level windows by pid instead.
    static IntPtr FindPlayerWindow(int pid)
    {
        IntPtr found = IntPtr.Zero;
        try
        {
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                uint owner;
                GetWindowThreadProcessId(h, out owner);
                if ((int)owner != pid) return true;
                if (!IsWindowVisible(h)) return true;
                RECT r;
                if (GetWindowRect(h, out r))
                {
                    if (r.Right - r.Left < 40 || r.Bottom - r.Top < 40) return true;
                }
                found = h;
                return false;
            }, IntPtr.Zero);
        }
        catch { }
        return found;
    }

    static string PlayerPage(string name, bool loop)
    {
        string src = "/media?name=" + Uri.EscapeDataString(name);
        string label = name.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        bool audio = KindOf(name) == "audio";
        bool image = KindOf(name) == "image";
        string mediaTag;
        if (image)
            mediaTag = "<img id='m' src='" + src + "' alt=''>";
        else if (audio)
            mediaTag = "<audio id='m' src='" + src + "' autoplay" + (loop ? " loop" : "") + " preload='auto'></audio>" +
                       "<div id='a'><h1>" + label + "</h1><div class='bar'><i></i></div></div>";
        else
            mediaTag = "<video id='m' src='" + src + "' autoplay" + (loop ? " loop" : "") + " playsinline preload='auto'></video>";
        string playScript;
        if (image) playScript = "";
        else
        {
            string retry = loop
                ? "\nsetInterval(function(){if(m&&m.paused){try{m.play()}catch(e){}}},400);"
                : "";
            string ended = loop
                ? "\nif(m){m.loop=true;m.addEventListener('ended',function(){try{m.currentTime=0;m.play()}catch(e){}},false);}"
                : "";
            playScript = "var m=document.getElementById('m');\nif(m){try{m.play()}catch(e){}}" + ended + retry;
        }
        return @"<!doctype html>
<html>
<head>
<meta charset='utf-8'>
<meta name='viewport' content='width=device-width,initial-scale=1'>
<title>Playback</title>
<style>
html,body{margin:0;height:100%;background:#000;overflow:hidden;cursor:none;color:#e8ebf2;font-family:'Segoe UI',system-ui,sans-serif}
video{position:fixed;inset:0;width:100vw;height:100vh;object-fit:contain;background:#000}
img{position:fixed;inset:0;width:100vw;height:100vh;object-fit:contain;background:#000}
#a{position:fixed;inset:0;display:flex;align-items:center;justify-content:center;flex-direction:column;gap:20px}
#a h1{font-size:20px;font-weight:600;margin:0;color:#cfd6e6;letter-spacing:.2px}
#a .bar{width:min(60vw,520px);height:8px;border-radius:99px;background:#1b2030;overflow:hidden}
#a .bar i{display:block;height:100%;width:30%;background:#e8543f;animation:sweep 1.6s ease-in-out infinite}
@keyframes sweep{0%{transform:translateX(-100%)}100%{transform:translateX(340%)}}
</style>
</head>
<body>
" + mediaTag + @"
<script>
" + playScript + @"
document.addEventListener('keydown',function(e){e.preventDefault();e.stopPropagation()},true);
document.addEventListener('keyup',function(e){e.preventDefault();e.stopPropagation()},true);
document.addEventListener('contextmenu',function(e){e.preventDefault()},true);
</script>
</body>
</html>";
    }


    static string Query(string path, string name)
    {
        int q = path.IndexOf('?');
        if (q < 0) return "";
        foreach (var kv in path.Substring(q + 1).Split('&'))
        {
            var p = kv.Split('=');
            if (p.Length == 2 && p[0].Equals(name, StringComparison.OrdinalIgnoreCase))
                return Uri.UnescapeDataString(p[1]);
        }
        return "";
    }

    static void ToggleKey(string name)
    {
        if (string.IsNullOrEmpty(name)) return;
        string key = name.ToUpperInvariant();
        if (!NameToVk.ContainsKey(key)) return;
        bool now;
        lock (gate)
        {
            if (active.Contains(key)) { active.Remove(key); now = false; }
            else { active.Add(key); now = true; }
            RebuildBlocked();
        }
        Log("key " + key + " -> " + (now ? "BLOCK" : "free"));
    }

    static void ToggleMouse(string name)
    {
        string k = NormalizeMouseButton(name);
        lock (gate)
        {
            switch (k)
            {
                case "left": mL = !mL; break;
                case "right": mR = !mR; break;
                case "middle": mM = !mM; break;
                case "wheel": mWheel = !mWheel; break;
                case "move": mMove = !mMove; break;
                case "back": mX1 = !mX1; break;
                case "forward": mX2 = !mX2; break;
                default: return;
            }
        }
        Log("mouse " + k + " toggled");
    }

    static void ToggleAllInput(string target, string stateArg)
    {
        string k = (target ?? "").Trim().ToLowerInvariant();
        string st = (stateArg ?? "").Trim().ToLowerInvariant();
        bool hasExplicit = st == "1" || st == "true" || st == "on" || st == "0" || st == "false" || st == "off";
        bool val = st == "1" || st == "true" || st == "on";
        lock (gate)
        {
            if (k == "keyboard" || k == "kb")
                allKeyboard = hasExplicit ? val : !allKeyboard;
            else if (k == "mouse" || k == "ms")
                allMouse = hasExplicit ? val : !allMouse;
            else if (k == "both" || k == "all")
            {
                bool next = hasExplicit ? val : !(allKeyboard && allMouse);
                allKeyboard = next;
                allMouse = next;
            }
            else return;
        }
        Log("input all " + k + " -> kb=" + allKeyboard + " ms=" + allMouse);
    }

    static void ReleaseAll()
    {
        lock (gate)
        {
            active.Clear();
            blockVks.Clear();
            mL = mR = mM = mWheel = mMove = mX1 = mX2 = false;
            allKeyboard = false;
            allMouse = false;
        }
    }

    static string StateJson()
    {
        lock (gate)
        {
            var sb = new StringBuilder();
            sb.Append("{\"keys\":[");
            bool first = true;
            foreach (var n in active)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(n).Append('"');
            }
            sb.Append("],\"mouse\":{\"left\":").Append(mL ? "true" : "false")
              .Append(",\"right\":").Append(mR ? "true" : "false")
              .Append(",\"middle\":").Append(mM ? "true" : "false")
              .Append(",\"wheel\":").Append(mWheel ? "true" : "false")
              .Append(",\"move\":").Append(mMove ? "true" : "false")
              .Append(",\"back\":").Append(mX1 ? "true" : "false")
              .Append(",\"forward\":").Append(mX2 ? "true" : "false")
              .Append("},\"allKeyboard\":").Append(allKeyboard ? "true" : "false")
              .Append(",\"allMouse\":").Append(allMouse ? "true" : "false")
              .Append('}');
            return sb.ToString();
        }
    }

    static IntPtr KbHook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
            // Ignore our own injected remap keys.
            if (k.dwExtraInfo != IntPtr.Zero && k.dwExtraInfo.ToInt64() == (long)INJECT_TAG.ToUInt64())
                return CallNextHookEx(kbHook, nCode, wParam, lParam);
            // Live dashboard backend: record the real key event before any block/remap.
            InputCaptureKey(wParam.ToInt32(), k);
            // Escape hatch before anything is swallowed: Ctrl+Alt+F12.
            if (k.vkCode == 0x7B &&
                (GetAsyncKeyState(0x11) & 0x8000) != 0 &&
                (GetAsyncKeyState(0x12) & 0x8000) != 0)
            {
                ReleaseAll();
                StopMedia("escape");
                MonitorPower(true);
                Log("escape Ctrl+Alt+F12 -> release all, stop media, screen on");
                return CallNextHookEx(kbHook, nCode, wParam, lParam);
            }
            bool block;
            lock (gate) { block = allKeyboard || blockVks.Contains(k.vkCode); }
            if (mediaActive) block = true;
            if (block) return (IntPtr)1;
            if (!mediaActive)
            {
                int msg = wParam.ToInt32();
                bool down = msg == 0x0100 || msg == 0x0104;
                bool up = msg == 0x0101 || msg == 0x0105;
                if (down || up)
                {
                    int target;
                    bool mapped;
                    lock (gate) { mapped = keyRemap.TryGetValue(k.vkCode, out target); }
                    if (mapped)
                    {
                        if (down)
                        {
                            lock (gate) remapDown.Add(k.vkCode);
                            SendKey(target, true);
                        }
                        else
                        {
                            bool had;
                            lock (gate) had = remapDown.Remove(k.vkCode);
                            if (had) SendKey(target, false);
                        }
                        return (IntPtr)1;
                    }
                }
            }
        }
        return CallNextHookEx(kbHook, nCode, wParam, lParam);
    }

    static IntPtr MsHook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            var m = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
            if (m.dwExtraInfo != IntPtr.Zero && m.dwExtraInfo.ToInt64() == (long)INJECT_TAG.ToUInt64())
                return CallNextHookEx(msHook, nCode, wParam, lParam);
            // Live dashboard backend: record the real mouse event before any block/remap.
            InputCaptureMouse(msg, m);
            bool block = false;
            lock (gate)
            {
                int xb = (int)((m.mouseData >> 16) & 0xFFFF);
                if (allMouse || mediaActive) block = true;
                else if (msg == 0x020B || msg == 0x020C) block = (xb == 2) ? mX2 : mX1;
                else switch (msg)
                {
                    case 0x0200: block = mMove; break;
                    case 0x0201: case 0x0202: case 0x0203: block = mL; break;
                    case 0x0204: case 0x0205: case 0x0206: block = mR; break;
                    case 0x0207: case 0x0208: case 0x0209: block = mM; break;
                    case 0x020A: case 0x020E: block = mWheel; break;
                }
            }
            if (block) return (IntPtr)1;
            if (!mediaActive)
            {
                string src = null;
                bool down = false;
                int xb = (int)((m.mouseData >> 16) & 0xFFFF);
                switch (msg)
                {
                    case 0x0201: case 0x0203: src = "left"; down = true; break;
                    case 0x0202: src = "left"; down = false; break;
                    case 0x0204: case 0x0206: src = "right"; down = true; break;
                    case 0x0205: src = "right"; down = false; break;
                    case 0x0207: case 0x0209: src = "middle"; down = true; break;
                    case 0x0208: src = "middle"; down = false; break;
                    case 0x020B: src = xb == 2 ? "forward" : "back"; down = true; break;
                    case 0x020C: src = xb == 2 ? "forward" : "back"; down = false; break;
                }
                if (src != null)
                {
                    string dst;
                    bool mapped;
                    lock (gate) { mapped = mouseRemap.TryGetValue(src, out dst); }
                    if (mapped)
                    {
                        if (down)
                        {
                            lock (gate) mouseRemapDown.Add(src);
                            SendMouse(dst, true);
                        }
                        else
                        {
                            bool had;
                            lock (gate) had = mouseRemapDown.Remove(src);
                            if (had) SendMouse(dst, false);
                        }
                        return (IntPtr)1;
                    }
                }
            }
        }
        return CallNextHookEx(msHook, nCode, wParam, lParam);
    }

    // ---- PC Performance Monitor (RTSS + Afterburner + nvidia-smi + Windows) ----
    class OsdForm : Form
    {
        public Label Lbl;
        public OsdForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(16, 16);
            BackColor = Color.FromArgb(14, 16, 22);
            Opacity = 0.88;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Lbl = new Label();
            Lbl.AutoSize = true;
            Lbl.Font = new Font("Consolas", 10.5f, FontStyle.Bold);
            Lbl.ForeColor = Color.FromArgb(255, 164, 72);
            Lbl.BackColor = Color.Transparent;
            Lbl.Padding = new Padding(10, 8, 12, 8);
            Lbl.Text = "MONITOR STARTING...";
            Controls.Add(Lbl);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00000020 | 0x00000080 | 0x08000000 | 0x00080000;
                return cp;
            }
        }
    }

    static string FindExisting(string[] paths)
    {
        foreach (var p in paths) if (File.Exists(p)) return p;
        return null;
    }

    static string FindNvidiaSmi()
    {
        string[] paths = {
            @"C:\Windows\System32\nvidia-smi.exe",
            @"C:\Program Files\NVIDIA Corporation\NVSMI\nvidia-smi.exe"
        };
        string hit = FindExisting(paths);
        if (hit != null) return hit;
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(';'))
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            try
            {
                string f = Path.Combine(dir.Trim(), "nvidia-smi.exe");
                if (File.Exists(f)) return f;
            }
            catch { }
        }
        return null;
    }

    static void SetOsd(string stateArg)
    {
        string st = (stateArg ?? "").Trim().ToLowerInvariant();
        bool next;
        if (st == "on" || st == "1" || st == "true") next = true;
        else if (st == "off" || st == "0" || st == "false") next = false;
        else next = !osdVisible;
        osdVisible = next;
        if (next) perfWake.Set();
        UpdateOsdWindow();
        Log("osd " + (next ? "on" : "off"));
    }

    static void UpdateOsdWindow()
    {
        Form mf = mainForm;
        if (mf == null || mf.IsDisposed) return;
        try
        {
            mf.BeginInvoke((Action)delegate
            {
                try
                {
                    if (!osdVisible)
                    {
                        if (osdForm != null && !osdForm.IsDisposed) { osdForm.Hide(); osdForm.Close(); osdForm.Dispose(); }
                        osdForm = null;
                        return;
                    }
                    if (osdForm == null || osdForm.IsDisposed) osdForm = new OsdForm();
                    string txt;
                    lock (perfGate) { txt = osdTextCache; }
                    if (string.IsNullOrEmpty(txt)) txt = "Collecting telemetry...";
                    if (osdForm.Lbl.Text != txt) osdForm.Lbl.Text = txt;
                    if (!osdForm.Visible) osdForm.Show();
                    SetWindowPos(osdForm.Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
                catch { }
            });
        }
        catch { }
    }

    static string LaunchMonApp(string app)
    {
        string a = (app ?? "").Trim().ToLowerInvariant();
        string exe = a == "rtss" ? FindExisting(rtssPaths) : (a == "afterburner" ? FindExisting(abPaths) : null);
        if (exe == null) return "{\"ok\":false,\"error\":\"not installed\"}";
        try
        {
            var psi = new ProcessStartInfo(exe);
            psi.UseShellExecute = true;
            Process.Start(psi);
            Log("launched monitor tool: " + exe);
            perfWake.Set();
            return "{\"ok\":true}";
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static string PerfJson()
    {
        Interlocked.Exchange(ref lastPerfReqTicks, Environment.TickCount);
        perfWake.Set();
        string cached;
        long age;
        lock (perfGate)
        {
            cached = perfJsonCache;
            age = unchecked((uint)Environment.TickCount - (uint)lastPerfSampleTicks);
        }
        if (string.IsNullOrEmpty(cached) || age > 4000)
        {
            for (int i = 0; i < 15; i++)
            {
                Thread.Sleep(100);
                lock (perfGate)
                {
                    if (!string.IsNullOrEmpty(perfJsonCache) &&
                        unchecked((uint)Environment.TickCount - (uint)lastPerfSampleTicks) < 2500)
                        return perfJsonCache;
                }
            }
        }
        return string.IsNullOrEmpty(cached) ? "{\"ready\":false}" : cached;
    }

    static string RtssApiName(uint flags)
    {
        switch (flags & 0xFFFFu)
        {
            case 1: return "OpenGL";
            case 2: return "DirectDraw";
            case 3: return "D3D8";
            case 4: return "D3D9";
            case 5: return "D3D9Ex";
            case 6: return "D3D10";
            case 7: return "D3D11";
            case 8: return "D3D12";
            case 9: return "D3D12 AFR";
            case 10: return "Vulkan";
            default: return "";
        }
    }

    static string ReadCString(byte[] buf, int off, int maxLen)
    {
        int end = off;
        int lim = Math.Min(buf.Length, off + maxLen);
        while (end < lim && buf[end] != 0) end++;
        return Encoding.ASCII.GetString(buf, off, end - off);
    }

    static string FmtNum(double? v, int dec)
    {
        if (!v.HasValue || double.IsNaN(v.Value) || double.IsInfinity(v.Value)) return "null";
        return v.Value.ToString("F" + dec, CultureInfo.InvariantCulture);
    }

    static void MonitorLoop()
    {
        // Static hardware info (read once).
        string cpuName = "CPU";
        int cpuCores = Environment.ProcessorCount, cpuThreads = Environment.ProcessorCount;
        int cpuBaseMhz = 0;
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed FROM Win32_Processor"))
            using (var r = s.Get())
            {
                foreach (ManagementObject mo in r)
                {
                    cpuName = ((mo["Name"] as string) ?? "CPU").Trim();
                    if (mo["NumberOfCores"] != null) cpuCores = Convert.ToInt32(mo["NumberOfCores"]);
                    if (mo["NumberOfLogicalProcessors"] != null) cpuThreads = Convert.ToInt32(mo["NumberOfLogicalProcessors"]);
                    if (mo["MaxClockSpeed"] != null) cpuBaseMhz = Convert.ToInt32(mo["MaxClockSpeed"]);
                    break;
                }
            }
        }
        catch { }

        string wmiGpuName = "";
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
            using (var r = s.Get())
            {
                foreach (ManagementObject mo in r)
                {
                    string n = (mo["Name"] as string) ?? "";
                    if (n.Length == 0) continue;
                    if (n.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        wmiGpuName.Length == 0)
                        wmiGpuName = n;
                }
            }
        }
        catch { }

        string nvidiaSmi = FindNvidiaSmi();
        bool rtssInstalled = FindExisting(rtssPaths) != null;
        bool abInstalled = FindExisting(abPaths) != null;

        PerformanceCounter pcCpuUtil = null, pcCpuPerf = null, pcCpuFreq = null;
        PerformanceCounter pcDiskPct = null, pcDiskRead = null, pcDiskWrite = null;
        var netRecv = new List<PerformanceCounter>();
        var netSent = new List<PerformanceCounter>();
        var netNames = new List<string>();
        long lastNetRefresh = 0;

        // Per-logical-processor CPU counters (Task Manager style core grid)
        var corePcs = new List<PerformanceCounter>();
        for (int ci = 0; ci < cpuThreads; ci++)
        {
            try
            {
                var cpc = new PerformanceCounter("Processor", "% Processor Time", ci.ToString(CultureInfo.InvariantCulture));
                cpc.NextValue();
                corePcs.Add(cpc);
            }
            catch { }
        }

        // Background storage reliability refresh (SMART temps, wear, hours)
        string[] storageBox = new string[] { "[]" };
        object storageGate = new object();
        var storageThread = new Thread(delegate()
        {
            while (true)
            {
                string j = QueryStorageJson();
                lock (storageGate) { storageBox[0] = j; }
                Thread.Sleep(15000);
            }
        });
        storageThread.IsBackground = true;
        storageThread.Start();

        var extraSensors = new List<string>();
        long lastExtraSensorPoll = 0;

        try { pcCpuUtil = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total"); pcCpuUtil.NextValue(); }
        catch
        {
            try { pcCpuUtil = new PerformanceCounter("Processor", "% Processor Time", "_Total"); pcCpuUtil.NextValue(); } catch { }
        }
        try { pcCpuPerf = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total"); pcCpuPerf.NextValue(); } catch { }
        try { pcCpuFreq = new PerformanceCounter("Processor Information", "Processor Frequency", "_Total"); pcCpuFreq.NextValue(); } catch { }
        try { pcDiskPct = new PerformanceCounter("PhysicalDisk", "% Disk Time", "_Total"); pcDiskPct.NextValue(); } catch { }
        try { pcDiskRead = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", "_Total"); pcDiskRead.NextValue(); } catch { }
        try { pcDiskWrite = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", "_Total"); pcDiskWrite.NextValue(); } catch { }

        while (true)
        {
            long now = unchecked((uint)Environment.TickCount);
            long reqAge = unchecked((uint)Environment.TickCount - (uint)Interlocked.Read(ref lastPerfReqTicks));
            if (!osdVisible && reqAge > 12000)
            {
                perfWake.WaitOne(500);
                continue;
            }

            // Extra thermal/hardware sensors every ~5s (ACPI zones, LHM/OHM, battery)
            if (extraSensors.Count == 0 || unchecked((uint)now - (uint)lastExtraSensorPoll) > 5000)
            {
                lastExtraSensorPoll = now;
                try { extraSensors = PollExtraSensors(); } catch { }
            }

            // Per-core CPU utilization
            var perCore = new List<string>();
            for (int ci = 0; ci < corePcs.Count; ci++)
            {
                double cv = 0;
                try { cv = Math.Min(100.0, Math.Max(0.0, corePcs[ci].NextValue())); } catch { }
                perCore.Add(cv.ToString("0.0", CultureInfo.InvariantCulture));
            }

            // Refresh network interface counters periodically.
            if (netRecv.Count == 0 || unchecked((uint)now - (uint)lastNetRefresh) > 20000)
            {
                lastNetRefresh = now;
                foreach (var c in netRecv) try { c.Dispose(); } catch { }
                foreach (var c in netSent) try { c.Dispose(); } catch { }
                netRecv.Clear(); netSent.Clear(); netNames.Clear();
                try
                {
                    var cat = new PerformanceCounterCategory("Network Interface");
                    foreach (var inst in cat.GetInstanceNames())
                    {
                        if (inst.IndexOf("Loopback", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        try
                        {
                            var r = new PerformanceCounter("Network Interface", "Bytes Received/sec", inst);
                            var t = new PerformanceCounter("Network Interface", "Bytes Sent/sec", inst);
                            r.NextValue(); t.NextValue();
                            netRecv.Add(r); netSent.Add(t); netNames.Add(inst);
                        }
                        catch { }
                    }
                }
                catch { }
            }

            double? cpuUtil = null, cpuClockMhz = null, cpuTempC = null, cpuPowerW = null;
            if (pcCpuUtil != null) try { cpuUtil = Math.Min(100.0, Math.Max(0.0, pcCpuUtil.NextValue())); } catch { }
            if (pcCpuFreq != null)
            {
                try
                {
                    double f = pcCpuFreq.NextValue();
                    if (f <= 0) f = cpuBaseMhz;
                    double p = pcCpuPerf != null ? pcCpuPerf.NextValue() : 100.0;
                    if (f > 0) cpuClockMhz = f * (p > 0 ? p / 100.0 : 1.0);
                }
                catch { }
            }

            // RAM
            double ramUsedMb = 0, ramTotalMb = 0, ramPct = 0;
            try
            {
                var ms = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(ms))
                {
                    ramTotalMb = ms.ullTotalPhys / 1048576.0;
                    ramUsedMb = (ms.ullTotalPhys - ms.ullAvailPhys) / 1048576.0;
                    ramPct = ms.dwMemoryLoad;
                }
            }
            catch { }

            // Disk & Net
            double? diskPct = null, diskReadMb = null, diskWriteMb = null;
            if (pcDiskPct != null) try { diskPct = Math.Min(100.0, Math.Max(0.0, pcDiskPct.NextValue())); } catch { }
            if (pcDiskRead != null) try { diskReadMb = pcDiskRead.NextValue() / 1048576.0; } catch { }
            if (pcDiskWrite != null) try { diskWriteMb = pcDiskWrite.NextValue() / 1048576.0; } catch { }

            double netDownKbps = 0, netUpKbps = 0;
            var netAdaptersJson = new List<string>();
            for (int ni = 0; ni < netRecv.Count; ni++)
            {
                double dk = 0, uk = 0;
                try { dk = netRecv[ni].NextValue() / 1024.0; } catch { }
                try { uk = netSent[ni].NextValue() / 1024.0; } catch { }
                netDownKbps += dk; netUpKbps += uk;
                netAdaptersJson.Add("{\"name\":" + Quote(ni < netNames.Count ? netNames[ni] : ("Adapter " + (ni + 1))) +
                    ",\"downKbps\":" + dk.ToString("0.0", CultureInfo.InvariantCulture) +
                    ",\"upKbps\":" + uk.ToString("0.0", CultureInfo.InvariantCulture) + "}");
            }

            // GPU via nvidia-smi
            string gpuName = wmiGpuName;
            double? gpuUtil = null, gpuMemUtil = null, gpuVramUsed = null, gpuVramTotal = null;
            double? gpuTemp = null, gpuClock = null, gpuMemClock = null, gpuPower = null, gpuFan = null;
            bool hasNvidia = false;
            if (nvidiaSmi != null)
            {
                try
                {
                    var psi = new ProcessStartInfo(nvidiaSmi,
                        "--query-gpu=name,utilization.gpu,utilization.memory,memory.used,memory.total,temperature.gpu,clocks.gr,clocks.mem,power.draw,fan.speed --format=csv,noheader,nounits");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.RedirectStandardOutput = true;
                    using (var p = Process.Start(psi))
                    {
                        string line = p.StandardOutput.ReadLine();
                        if (!p.WaitForExit(1400)) try { p.Kill(); } catch { }
                        if (!string.IsNullOrWhiteSpace(line))
                        {
                            var parts = line.Split(',');
                            if (parts.Length >= 10)
                            {
                                hasNvidia = true;
                                gpuName = parts[0].Trim();
                                double tmp;
                                if (double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tmp)) gpuUtil = tmp;
                                if (double.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tmp)) gpuMemUtil = tmp;
                                if (double.TryParse(parts[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tmp)) gpuVramUsed = tmp;
                                if (double.TryParse(parts[4].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tmp)) gpuVramTotal = tmp;
                                if (double.TryParse(parts[5].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tmp)) gpuTemp = tmp;
                                if (double.TryParse(parts[6].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tmp)) gpuClock = tmp;
                                if (double.TryParse(parts[7].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tmp)) gpuMemClock = tmp;
                                if (double.TryParse(parts[8].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tmp)) gpuPower = tmp;
                                if (double.TryParse(parts[9].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tmp)) gpuFan = tmp;
                            }
                        }
                    }
                }
                catch { }
            }

            // RTSS Shared Memory (FPS / Frametime / Hooked 3D Apps)
            bool rtssActive = false;
            double? fpsCur = null, ftMs = null, fpsMin = null, fpsAvg = null, fpsMax = null, fps1Low = null;
            string fpsApp = "", fpsApi = "", fpsRes = "";
            int fpsPid = 0;
            var rtssAppsJson = new List<string>();
            try
            {
                using (var mmf = MemoryMappedFile.OpenExisting("RTSSSharedMemoryV2", MemoryMappedFileRights.Read))
                using (var acc = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                {
                    uint sig = acc.ReadUInt32(0);
                    uint ver = acc.ReadUInt32(4);
                    if (sig == 0x52545353u && ver >= 0x00020000u)
                    {
                        rtssActive = true;
                        uint appSize = acc.ReadUInt32(8);
                        uint appOff = acc.ReadUInt32(12);
                        uint appCnt = acc.ReadUInt32(16);
                        uint fgPid = ver >= 0x00020010u ? acc.ReadUInt32(64) : 0;
                        uint sysFgPid = ForegroundPid();
                        uint nowTick = unchecked((uint)Environment.TickCount);
                        int bestScore = -1;
                        byte[] nameBuf = new byte[260];

                        for (uint i = 0; i < appCnt && i < 256; i++)
                        {
                            long b = (long)appOff + (long)i * (long)appSize;
                            uint pid = acc.ReadUInt32(b);
                            if (pid == 0) continue;
                            uint t0 = acc.ReadUInt32(b + 268);
                            uint t1 = acc.ReadUInt32(b + 272);
                            uint frames = acc.ReadUInt32(b + 276);
                            uint ftUs = acc.ReadUInt32(b + 280);
                            uint ageMs = unchecked(nowTick - t1);
                            if (t1 == 0 || ageMs > 3000 || (frames == 0 && ftUs == 0)) continue;

                            acc.ReadArray(b + 4, nameBuf, 0, 260);
                            string fullPath = ReadCString(nameBuf, 0, 260);
                            string exeName = Path.GetFileName(fullPath);
                            uint flags = acc.ReadUInt32(b + 264);
                            string api = RtssApiName(flags);

                            double appFps = ftUs > 0 ? (1000000.0 / ftUs) : (t1 > t0 ? (1000.0 * frames / (t1 - t0)) : 0);
                            double appFt = ftUs > 0 ? (ftUs / 1000.0) : (appFps > 0 ? (1000.0 / appFps) : 0);
                            uint sMin = acc.ReadUInt32(b + 304);
                            uint sAvg = acc.ReadUInt32(b + 308);
                            uint sMax = acc.ReadUInt32(b + 312);
                            uint s1Low = (ver >= 0x0002000Du && appSize >= 8620) ? acc.ReadUInt32(b + 8612) : 0;
                            uint resX = (ver >= 0x00020014u && appSize >= 8664) ? acc.ReadUInt32(b + 8656) : 0;
                            uint resY = (ver >= 0x00020014u && appSize >= 8664) ? acc.ReadUInt32(b + 8660) : 0;
                            string resStr = (resX > 0 && resY > 0) ? (resX + "x" + resY) : "";

                            var ab = new StringBuilder();
                            ab.Append("{\"pid\":").Append(pid)
                              .Append(",\"name\":").Append(Quote(exeName))
                              .Append(",\"api\":").Append(Quote(api))
                              .Append(",\"res\":").Append(Quote(resStr))
                              .Append(",\"fps\":").Append(appFps.ToString("0.0", CultureInfo.InvariantCulture))
                              .Append(",\"ft\":").Append(appFt.ToString("0.0", CultureInfo.InvariantCulture))
                              .Append('}');
                            rtssAppsJson.Add(ab.ToString());

                            int score = (pid == sysFgPid ? 100 : 0) + (pid == fgPid ? 50 : 0) + (api.Length > 0 ? 10 : 0) + (ageMs < 1200 ? 5 : 0);
                            if (score > bestScore)
                            {
                                bestScore = score;
                                fpsCur = appFps;
                                ftMs = appFt;
                                fpsApp = exeName;
                                fpsApi = api;
                                fpsRes = resStr;
                                fpsPid = (int)pid;
                                if (sMin > 0) fpsMin = sMin / 10.0;
                                if (sAvg > 0) fpsAvg = sAvg / 10.0;
                                if (sMax > 0) fpsMax = sMax / 10.0;
                                if (s1Low > 0) fps1Low = s1Low / 10.0;
                            }
                        }
                    }
                }
            }
            catch { }

            // MSI Afterburner Shared Memory (MAHMSharedMemory) - enriches CPU temp/power/clocks & GPU sensors
            bool abActive = false;
            var abSensors = new List<string>();
            try
            {
                using (var mmf = MemoryMappedFile.OpenExisting("MAHMSharedMemory", MemoryMappedFileRights.Read))
                using (var acc = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                {
                    uint sig = acc.ReadUInt32(0);
                    if (sig == 0x4D41484Du) // 'MAHM'
                    {
                        abActive = true;
                        uint hdrSize = acc.ReadUInt32(8);
                        uint numEntries = acc.ReadUInt32(12);
                        uint entrySize = acc.ReadUInt32(16);
                        byte[] sbuf = new byte[260];
                        for (uint i = 0; i < numEntries && i < 256; i++)
                        {
                            long b = (long)hdrSize + (long)i * (long)entrySize;
                            acc.ReadArray(b, sbuf, 0, 260);
                            string sName = ReadCString(sbuf, 0, 260);
                            acc.ReadArray(b + 260, sbuf, 0, 260);
                            string sUnits = ReadCString(sbuf, 0, 260);
                            float val = acc.ReadSingle(b + 1300);
                            uint srcId = acc.ReadUInt32(b + 1320);
                            if (float.IsNaN(val) || float.IsInfinity(val) || val > 1e20f) continue;

                            if (srcId == 0x80u || sName.Equals("CPU temperature", StringComparison.OrdinalIgnoreCase))
                                cpuTempC = val;
                            else if (srcId == 0x100u || sName.Equals("CPU power", StringComparison.OrdinalIgnoreCase))
                                cpuPowerW = val;
                            else if (srcId == 0x90u && !cpuUtil.HasValue)
                                cpuUtil = val;
                            else if (srcId == 0xA0u && !cpuClockMhz.HasValue)
                                cpuClockMhz = val;
                            else if (srcId == 0x00u && !gpuTemp.HasValue)
                                gpuTemp = val;
                            else if (srcId == 0x30u && !gpuUtil.HasValue)
                                gpuUtil = val;
                            else if (srcId == 0x20u && !gpuClock.HasValue)
                                gpuClock = val;
                            else if (srcId == 0x22u && !gpuMemClock.HasValue)
                                gpuMemClock = val;
                            else if (srcId == 0x10u && !gpuFan.HasValue)
                                gpuFan = val;
                            else if (srcId == 0x61u && !gpuPower.HasValue)
                                gpuPower = val;
                            else if (srcId == 0x50u && !fpsCur.HasValue)
                                fpsCur = val;
                            else if (srcId == 0x51u && !ftMs.HasValue)
                                ftMs = val;

                            string abKind = "other";
                            string lowerName = sName.ToLowerInvariant();
                            string lowerUnit = sUnits.ToLowerInvariant();
                            if (lowerUnit.IndexOf("c") >= 0 || lowerUnit.IndexOf("\u00b0") >= 0 || lowerName.IndexOf("temp") >= 0) abKind = "temperature";
                            else if (lowerName.IndexOf("fan") >= 0 || lowerUnit.IndexOf("rpm") >= 0) abKind = "fan";
                            else if (lowerName.IndexOf("power") >= 0 || lowerUnit == "w") abKind = "power";
                            else if (lowerName.IndexOf("clock") >= 0 || lowerUnit.IndexOf("mhz") >= 0) abKind = "clock";
                            else if (lowerName.IndexOf("usage") >= 0 || lowerName.IndexOf("load") >= 0 || lowerUnit == "%") abKind = "load";
                            else if (lowerUnit == "v") abKind = "voltage";
                            else if (lowerName.IndexOf("fps") >= 0 || lowerName.IndexOf("framerate") >= 0) abKind = "fps";
                            string abGroup = srcId >= 0x80u && srcId < 0xC0u ? "CPU" : (srcId < 0x80u ? "GPU" : "System");
                            if (lowerName.IndexOf("ram") >= 0 || lowerName.IndexOf("memory") >= 0) abGroup = "RAM";

                            var sbS = new StringBuilder();
                            sbS.Append("{\"name\":").Append(Quote(sName))
                               .Append(",\"val\":").Append(val.ToString("0.##", CultureInfo.InvariantCulture))
                               .Append(",\"unit\":").Append(Quote(sUnits))
                               .Append(",\"kind\":").Append(Quote(abKind))
                               .Append(",\"group\":").Append(Quote(abGroup))
                               .Append(",\"source\":\"Afterburner\"}")
                               ;
                            abSensors.Add(sbS.ToString());
                        }
                    }
                }
            }
            catch { }

            // Memory / system performance info
            double commitUsedMb = 0, commitTotalMb = 0, cacheMb = 0, pageSizeKb = 4;
            long procCount = 0, threadCount = 0, handleCount = 0;
            try
            {
                PERFORMANCE_INFORMATION pi = new PERFORMANCE_INFORMATION();
                pi.cb = (uint)Marshal.SizeOf(typeof(PERFORMANCE_INFORMATION));
                if (GetPerformanceInfo(out pi, pi.cb))
                {
                    ulong ps = pi.PageSize.ToUInt64();
                    if (ps == 0) ps = 4096;
                    pageSizeKb = ps / 1024.0;
                    commitUsedMb = pi.CommitTotal.ToUInt64() * ps / 1048576.0;
                    commitTotalMb = pi.CommitLimit.ToUInt64() * ps / 1048576.0;
                    cacheMb = pi.SystemCache.ToUInt64() * ps / 1048576.0;
                    procCount = pi.ProcessCount;
                    threadCount = pi.ThreadCount;
                    handleCount = pi.HandleCount;
                }
            }
            catch { }
            ulong uptimeSec = 0;
            try { uptimeSec = GetTickCount64() / 1000; } catch { }
            bool isElevated = false;
            try
            {
                var wp = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent());
                isElevated = wp.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { }

            // Drives + storage reliability cache
            var drivesJson = new List<string>();
            try
            {
                foreach (var dr in DriveInfo.GetDrives())
                {
                    try
                    {
                        bool ready = false; try { ready = dr.IsReady; } catch { }
                        string dtype = ""; try { dtype = dr.DriveType.ToString(); } catch { }
                        string label = ""; try { label = dr.VolumeLabel ?? ""; } catch { }
                        string fmt = ""; try { fmt = ready ? (dr.DriveFormat ?? "") : ""; } catch { }
                        long total = 0, free = 0;
                        if (ready) { try { total = dr.TotalSize; } catch { } try { free = dr.TotalFreeSpace; } catch { } }
                        long used = total > free ? total - free : 0;
                        drivesJson.Add("{\"drive\":" + Quote(dr.Name) + ",\"label\":" + Quote(label) + ",\"format\":" + Quote(fmt) +
                            ",\"type\":" + Quote(dtype) + ",\"ready\":" + (ready ? "true" : "false") +
                            ",\"total\":" + total + ",\"free\":" + free + ",\"used\":" + used + "}");
                    }
                    catch { }
                }
            }
            catch { }
            string storageJson;
            lock (storageGate) { storageJson = storageBox[0]; }

            // Unified sensor list (Afterburner + extra WMI/LHM sensors)
            var allSensors = new List<string>(abSensors);
            allSensors.AddRange(extraSensors);

            // Fill CPU temp/power from the elevated LibreHardwareMonitor bridge when
            // Afterburner shared memory is not supplying them.
            if (!cpuTempC.HasValue)
                cpuTempC = FindSensorValue(extraSensors, "CPU", "temperature",
                    new[] { "CPU Package", "Package", "Core Max", "Core Average" });
            if (!cpuPowerW.HasValue)
                cpuPowerW = FindSensorValue(extraSensors, "CPU", "power",
                    new[] { "CPU Package", "Package", "CPU Cores" });

            // Build JSON payload
            var jb = new StringBuilder();
            long unixMs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            jb.Append("{\"ready\":true,\"ts\":").Append(unixMs);
            jb.Append(",\"osd\":").Append(osdVisible ? "true" : "false");
            jb.Append(",\"sources\":{\"rtss\":").Append(rtssActive ? "true" : "false")
              .Append(",\"afterburner\":").Append(abActive ? "true" : "false")
              .Append(",\"nvidia\":").Append(hasNvidia ? "true" : "false")
              .Append(",\"rtssInstalled\":").Append(rtssInstalled ? "true" : "false")
              .Append(",\"afterburnerInstalled\":").Append(abInstalled ? "true" : "false").Append('}');

            jb.Append(",\"cpu\":{\"name\":").Append(Quote(cpuName))
              .Append(",\"cores\":").Append(cpuCores)
              .Append(",\"threads\":").Append(cpuThreads)
              .Append(",\"baseClock\":").Append(cpuBaseMhz)
              .Append(",\"util\":").Append(FmtNum(cpuUtil, 1))
              .Append(",\"clock\":").Append(FmtNum(cpuClockMhz, 0))
              .Append(",\"temp\":").Append(FmtNum(cpuTempC, 1))
              .Append(",\"power\":").Append(FmtNum(cpuPowerW, 1))
              .Append(",\"perCore\":[").Append(string.Join(",", perCore.ToArray())).Append("]}");

            jb.Append(",\"gpu\":{\"name\":").Append(Quote(gpuName))
              .Append(",\"util\":").Append(FmtNum(gpuUtil, 0))
              .Append(",\"memUtil\":").Append(FmtNum(gpuMemUtil, 0))
              .Append(",\"vramUsed\":").Append(FmtNum(gpuVramUsed, 0))
              .Append(",\"vramTotal\":").Append(FmtNum(gpuVramTotal, 0))
              .Append(",\"temp\":").Append(FmtNum(gpuTemp, 0))
              .Append(",\"clock\":").Append(FmtNum(gpuClock, 0))
              .Append(",\"memClock\":").Append(FmtNum(gpuMemClock, 0))
              .Append(",\"power\":").Append(FmtNum(gpuPower, 1))
              .Append(",\"fan\":").Append(FmtNum(gpuFan, 0)).Append('}');

            jb.Append(",\"ram\":{\"usedMb\":").Append(ramUsedMb.ToString("0", CultureInfo.InvariantCulture))
              .Append(",\"totalMb\":").Append(ramTotalMb.ToString("0", CultureInfo.InvariantCulture))
              .Append(",\"availMb\":").Append(Math.Max(0, ramTotalMb - ramUsedMb).ToString("0", CultureInfo.InvariantCulture))
              .Append(",\"pct\":").Append(ramPct.ToString("0.0", CultureInfo.InvariantCulture))
              .Append(",\"commitUsedMb\":").Append(commitUsedMb.ToString("0", CultureInfo.InvariantCulture))
              .Append(",\"commitTotalMb\":").Append(commitTotalMb.ToString("0", CultureInfo.InvariantCulture))
              .Append(",\"cacheMb\":").Append(cacheMb.ToString("0", CultureInfo.InvariantCulture))
              .Append(",\"pageSizeKb\":").Append(pageSizeKb.ToString("0.#", CultureInfo.InvariantCulture)).Append('}');

            jb.Append(",\"system\":{\"uptimeSec\":").Append(uptimeSec)
              .Append(",\"bootMs\":").Append(unixMs - (long)uptimeSec * 1000)
              .Append(",\"processes\":").Append(procCount)
              .Append(",\"threads\":").Append(threadCount)
              .Append(",\"handles\":").Append(handleCount)
              .Append(",\"user\":").Append(Quote(Environment.UserName))
              .Append(",\"machine\":").Append(Quote(Environment.MachineName))
              .Append(",\"elevated\":").Append(isElevated ? "true" : "false").Append('}');

            jb.Append(",\"fps\":{\"cur\":").Append(FmtNum(fpsCur, 1))
              .Append(",\"ft\":").Append(FmtNum(ftMs, 1))
              .Append(",\"min\":").Append(FmtNum(fpsMin, 1))
              .Append(",\"avg\":").Append(FmtNum(fpsAvg, 1))
              .Append(",\"max\":").Append(FmtNum(fpsMax, 1))
              .Append(",\"low1\":").Append(FmtNum(fps1Low, 1))
              .Append(",\"app\":").Append(Quote(fpsApp))
              .Append(",\"api\":").Append(Quote(fpsApi))
              .Append(",\"res\":").Append(Quote(fpsRes))
              .Append(",\"pid\":").Append(fpsPid).Append('}');

            jb.Append(",\"disk\":{\"pct\":").Append(FmtNum(diskPct, 1))
              .Append(",\"readMb\":").Append(FmtNum(diskReadMb, 2))
              .Append(",\"writeMb\":").Append(FmtNum(diskWriteMb, 2))
              .Append(",\"drives\":[").Append(string.Join(",", drivesJson.ToArray()))
              .Append("],\"storage\":").Append(storageJson).Append('}');

            jb.Append(",\"net\":{\"downKbps\":").Append(FmtNum(netDownKbps, 1))
              .Append(",\"upKbps\":").Append(FmtNum(netUpKbps, 1))
              .Append(",\"adapters\":[").Append(string.Join(",", netAdaptersJson.ToArray())).Append("]}");

            jb.Append(",\"apps\":[").Append(string.Join(",", rtssAppsJson.ToArray())).Append(']');
            jb.Append(",\"sensors\":[").Append(string.Join(",", allSensors.ToArray())).Append(']');
            jb.Append('}');

            // Format RivaTuner-style OSD text
            var ob = new StringBuilder();
            if (fpsCur.HasValue)
            {
                ob.AppendFormat(CultureInfo.InvariantCulture, "FPS  {0,5:0}   {1:0.0} ms", fpsCur.Value, ftMs ?? 0);
                if (fpsApi.Length > 0) ob.Append("  [").Append(fpsApi).Append(']');
                if (fpsApp.Length > 0) ob.Append("  ").Append(fpsApp);
                ob.AppendLine();
            }
            else if (rtssActive)
            {
                ob.AppendLine("FPS  idle (no active 3D app)");
            }
            ob.Append("GPU  ");
            if (gpuUtil.HasValue) ob.AppendFormat(CultureInfo.InvariantCulture, "{0,3:0}%", gpuUtil.Value);
            if (gpuTemp.HasValue) ob.AppendFormat(CultureInfo.InvariantCulture, "  {0,2:0}\u00B0C", gpuTemp.Value);
            if (gpuClock.HasValue) ob.AppendFormat(CultureInfo.InvariantCulture, "  {0:0} MHz", gpuClock.Value);
            if (gpuPower.HasValue) ob.AppendFormat(CultureInfo.InvariantCulture, "  {0:0} W", gpuPower.Value);
            if (gpuVramUsed.HasValue && gpuVramTotal.HasValue)
                ob.AppendFormat(CultureInfo.InvariantCulture, "  VRAM {0:0.0}/{1:0.0} GB", gpuVramUsed.Value / 1024.0, gpuVramTotal.Value / 1024.0);
            ob.AppendLine();

            ob.Append("CPU  ");
            if (cpuUtil.HasValue) ob.AppendFormat(CultureInfo.InvariantCulture, "{0,3:0}%", cpuUtil.Value);
            if (cpuTempC.HasValue) ob.AppendFormat(CultureInfo.InvariantCulture, "  {0,2:0}\u00B0C", cpuTempC.Value);
            if (cpuClockMhz.HasValue) ob.AppendFormat(CultureInfo.InvariantCulture, "  {0:0} MHz", cpuClockMhz.Value);
            if (cpuPowerW.HasValue) ob.AppendFormat(CultureInfo.InvariantCulture, "  {0:0} W", cpuPowerW.Value);
            ob.AppendLine();

            ob.AppendFormat(CultureInfo.InvariantCulture, "RAM  {0:0.0}/{1:0.0} GB ({2:0}%)",
                ramUsedMb / 1024.0, ramTotalMb / 1024.0, ramPct);
            if (netDownKbps > 1 || netUpKbps > 1)
                ob.AppendFormat(CultureInfo.InvariantCulture, "   NET \u2193{0:0} \u2191{1:0} KB/s", netDownKbps, netUpKbps);

            lock (perfGate)
            {
                perfJsonCache = jb.ToString();
                osdTextCache = ob.ToString().TrimEnd();
                lastPerfSampleTicks = Environment.TickCount;
            }
            if (osdVisible) UpdateOsdWindow();

            perfWake.WaitOne(950);
        }
    }

    // ---- File Explorer (/api/fs/*) ----
    static string FsRootsJson()
    {
        var sb = new StringBuilder();
        sb.Append("{\"ok\":true,\"drives\":[");
        bool first = true;
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                bool ready = false;
                try { ready = d.IsReady; } catch { }
                string label = "", fmt = "", dtype = "";
                long free = 0, total = 0;
                try { label = d.VolumeLabel ?? ""; } catch { }
                try { fmt = d.DriveFormat ?? ""; } catch { }
                try { dtype = d.DriveType.ToString(); } catch { }
                if (ready)
                {
                    try { free = d.AvailableFreeSpace; } catch { }
                    try { total = d.TotalSize; } catch { }
                }
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"path\":").Append(Quote(d.Name))
                  .Append(",\"label\":").Append(Quote(label))
                  .Append(",\"ready\":").Append(ready ? "true" : "false")
                  .Append(",\"format\":").Append(Quote(fmt))
                  .Append(",\"type\":").Append(Quote(dtype))
                  .Append(",\"free\":").Append(free)
                  .Append(",\"total\":").Append(total).Append('}');
            }
            catch { }
        }
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string appRoot = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        sb.Append("],\"places\":[");
        var places = new[] {
            new[] { "Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) },
            new[] { "Downloads", Path.Combine(home, "Downloads") },
            new[] { "Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) },
            new[] { "Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) },
            new[] { "Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic) },
            new[] { "Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) },
            new[] { "Home", home },
            new[] { "ADMIN", appRoot },
            new[] { "Media", Path.Combine(appRoot, "media") },
            new[] { "Uploads", Path.Combine(appRoot, "uploads") },
            new[] { "Windows", Environment.GetFolderPath(Environment.SpecialFolder.Windows) },
            new[] { "Program Files", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) }
        };
        first = true;
        foreach (var pl in places)
        {
            if (string.IsNullOrEmpty(pl[1]) || !Directory.Exists(pl[1])) continue;
            if (!first) sb.Append(',');
            first = false;
            sb.Append("{\"name\":").Append(Quote(pl[0])).Append(",\"path\":").Append(Quote(pl[1])).Append('}');
        }
        sb.Append("],\"home\":").Append(Quote(home)).Append('}');
        return sb.ToString();
    }

    static string FsListJson(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) dir = @"C:\";
        try
        {
            var di = new DirectoryInfo(dir);
            if (!di.Exists) return "{\"ok\":false,\"error\":\"folder not found\"}";
            string full = di.FullName;
            string parent = di.Parent != null ? di.Parent.FullName : "";
            var dirs = new List<DirectoryInfo>(di.GetDirectories());
            dirs.Sort(delegate(DirectoryInfo a, DirectoryInfo b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            var files = new List<FileInfo>(di.GetFiles());
            files.Sort(delegate(FileInfo a, FileInfo b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });

            var sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"path\":").Append(Quote(full)).Append(",\"parent\":").Append(Quote(parent))
              .Append(",\"mod\":").Append(Quote(di.LastWriteTime.ToString("yyyy-MM-dd HH:mm")))
              .Append(",\"created\":").Append(Quote(di.CreationTime.ToString("yyyy-MM-dd HH:mm")))
              .Append(",\"items\":[");
            bool first = true;
            foreach (var d in dirs)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"name\":").Append(Quote(d.Name))
                  .Append(",\"isDir\":true,\"size\":0,\"mod\":").Append(Quote(d.LastWriteTime.ToString("yyyy-MM-dd HH:mm")))
                  .Append(",\"created\":").Append(Quote(d.CreationTime.ToString("yyyy-MM-dd HH:mm")))
                  .Append(",\"attr\":").Append(Quote(d.Attributes.ToString()))
                  .Append(",\"hidden\":").Append((d.Attributes & FileAttributes.Hidden) != 0 ? "true" : "false")
                  .Append(",\"ext\":\"\"}");
            }
            foreach (var f in files)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"name\":").Append(Quote(f.Name))
                  .Append(",\"isDir\":false,\"size\":").Append(f.Length)
                  .Append(",\"mod\":").Append(Quote(f.LastWriteTime.ToString("yyyy-MM-dd HH:mm")))
                  .Append(",\"created\":").Append(Quote(f.CreationTime.ToString("yyyy-MM-dd HH:mm")))
                  .Append(",\"attr\":").Append(Quote(f.Attributes.ToString()))
                  .Append(",\"hidden\":").Append((f.Attributes & FileAttributes.Hidden) != 0 ? "true" : "false")
                  .Append(",\"ext\":").Append(Quote(f.Extension.ToLowerInvariant())).Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static void FsServeFile(NetworkStream s, string[] lines, string filePath, bool download)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            WriteResp(s, 404, "text/plain; charset=utf-8", "file not found");
            return;
        }
        try
        {
            long size = new FileInfo(filePath).Length;
            long start = 0, end = size > 0 ? size - 1 : 0;
            bool partial = false;
            string rng = HeaderValue(lines, "Range");
            if (!download && rng.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
            {
                var m = Regex.Match(rng, @"bytes=(\d*)-(\d*)");
                if (m.Success)
                {
                    if (m.Groups[1].Value.Length > 0) start = long.Parse(m.Groups[1].Value);
                    if (m.Groups[2].Value.Length > 0) end = Math.Min(end, long.Parse(m.Groups[2].Value));
                    if (start <= end && start < size) partial = true;
                }
            }
            long len = size == 0 ? 0 : end - start + 1;
            string name = Path.GetFileName(filePath);
            string mime = download ? "application/octet-stream" : MimeOf(name);
            string disp = download ? ("\r\nContent-Disposition: attachment; filename=\"" + name.Replace("\"", "_") + "\"") : "";
            string head = "HTTP/1.1 " + (partial ? "206 Partial Content" : "200 OK") +
                "\r\nContent-Type: " + mime +
                "\r\nContent-Length: " + len +
                "\r\nAccept-Ranges: bytes" + disp +
                (partial ? "\r\nContent-Range: bytes " + start + "-" + end + "/" + size : "") +
                "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(head);
            s.Write(hb, 0, hb.Length);
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                fs.Seek(start, SeekOrigin.Begin);
                var copy = new byte[65536];
                long left = len;
                while (left > 0)
                {
                    int r = fs.Read(copy, 0, (int)Math.Min(copy.Length, left));
                    if (r <= 0) break;
                    s.Write(copy, 0, r);
                    left -= r;
                }
            }
        }
        catch { }
    }

    static string FsUpload(NetworkStream s, byte[] buf, int bodyStart, int n, string[] lines, string dir, string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName) || rawName.IndexOfAny(new char[] { ':', '\\', '/' }) >= 0 || rawName.Contains(".."))
            return "{\"ok\":false,\"error\":\"invalid folder or file name\"}";
        string name = SafeName(rawName);
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir) || name.Length == 0)
            return "{\"ok\":false,\"error\":\"invalid folder or file name\"}";
        long len;
        if (!long.TryParse(HeaderValue(lines, "Content-Length"), out len) || len < 0)
            return "{\"ok\":false,\"error\":\"content-length required\"}";
        string dest = Path.Combine(dir, name);
        string tmp = dest + ".part";
        if (!IsPathAllowed(dir) || !IsPathAllowed(dest) || !IsPathAllowed(tmp))
            return "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}";
        long got = 0;
        try
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                int already = n - bodyStart;
                if (already > 0)
                {
                    int take = (int)Math.Min(already, len);
                    fs.Write(buf, bodyStart, take);
                    got = take;
                }
                var copy = new byte[65536];
                while (got < len)
                {
                    int r = s.Read(copy, 0, (int)Math.Min(copy.Length, len - got));
                    if (r <= 0) break;
                    fs.Write(copy, 0, r);
                    got += r;
                }
            }
            if (got != len) throw new IOException("short upload");
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(tmp, dest);
            Log("fs upload " + dest + " (" + len + " bytes)");
            return "{\"ok\":true}";
        }
        catch (Exception e)
        {
            try { File.Delete(tmp); } catch { }
            return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}";
        }
    }

    static string FsMkdir(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "{\"ok\":false,\"error\":\"empty path\"}";
        try { Directory.CreateDirectory(path); Log("fs mkdir " + path); return "{\"ok\":true}"; }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static string FsRename(string path, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName) || newName.IndexOfAny(new char[] { ':', '\\', '/' }) >= 0 || newName.Contains(".."))
            return "{\"ok\":false,\"error\":\"invalid name\"}";
        newName = SafeName(newName);
        if (string.IsNullOrWhiteSpace(path) || newName.Length == 0)
            return "{\"ok\":false,\"error\":\"invalid name\"}";
        try
        {
            string parent = Path.GetDirectoryName(path.TrimEnd('\\', '/'));
            string dest = Path.Combine(parent, newName);
            if (!IsPathAllowed(path) || !IsPathAllowed(dest))
                return "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}";
            if (Directory.Exists(path)) Directory.Move(path, dest);
            else if (File.Exists(path)) File.Move(path, dest);
            else return "{\"ok\":false,\"error\":\"not found\"}";
            Log("fs rename " + path + " -> " + dest);
            return "{\"ok\":true}";
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static void CopyDir(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (string f in Directory.GetFiles(src))
            File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        foreach (string d in Directory.GetDirectories(src))
            CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
    }

    static string FsCopyOrMove(string from, string toDir, bool move)
    {
        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(toDir) || !Directory.Exists(toDir))
            return "{\"ok\":false,\"error\":\"invalid source or destination\"}";
        try
        {
            string name = Path.GetFileName(from.TrimEnd('\\', '/'));
            string dest = Path.Combine(toDir, name);
            if (Directory.Exists(from))
            {
                if (move) Directory.Move(from, dest);
                else CopyDir(from, dest);
            }
            else if (File.Exists(from))
            {
                if (move) { if (File.Exists(dest)) File.Delete(dest); File.Move(from, dest); }
                else File.Copy(from, dest, true);
            }
            else return "{\"ok\":false,\"error\":\"source not found\"}";
            Log("fs " + (move ? "move " : "copy ") + from + " -> " + dest);
            return "{\"ok\":true}";
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static string FsDelete(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "{\"ok\":false,\"error\":\"empty path\"}";
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, true);
            else if (File.Exists(path)) File.Delete(path);
            else return "{\"ok\":false,\"error\":\"not found\"}";
            Log("fs delete " + path);
            return "{\"ok\":true}";
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static string FsWriteText(string path, string text)
    {
        if (string.IsNullOrWhiteSpace(path)) return "{\"ok\":false,\"error\":\"empty path\"}";
        try
        {
            File.WriteAllText(path, text ?? "", Encoding.UTF8);
            Log("fs write " + path);
            return "{\"ok\":true}";
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static string FsOpenOnPc(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || (!File.Exists(path) && !Directory.Exists(path)))
            return "{\"ok\":false,\"error\":\"not found\"}";
        try
        {
            var psi = new ProcessStartInfo(path);
            psi.UseShellExecute = true;
            Process.Start(psi);
            Log("fs open on pc: " + path);
            return "{\"ok\":true}";
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static void FsZipDownload(NetworkStream s, string zipParam)
    {
        if (string.IsNullOrWhiteSpace(zipParam))
        {
            WriteResp(s, 404, "text/plain; charset=utf-8", "nothing to zip");
            return;
        }
        var paths = new List<string>();
        foreach (string raw in zipParam.Split('|'))
        {
            string p = raw.Trim();
            if (p.Length == 0) continue;
            if (!IsPathAllowed(p)) { WriteResp(s, 403, "application/json", "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}"); return; }
            if (File.Exists(p) || Directory.Exists(p)) paths.Add(p);
        }
        if (paths.Count == 0)
        {
            WriteResp(s, 404, "text/plain; charset=utf-8", "file or folder not found");
            return;
        }
        string tmpZip = Path.Combine(Path.GetTempPath(), "ps-zip-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            var q = new StringBuilder();
            q.Append("@(");
            for (int i = 0; i < paths.Count; i++)
            {
                if (i > 0) q.Append(',');
                q.Append("'").Append(paths[i].Replace("'", "''")).Append("'");
            }
            q.Append(")");
            string cmd = "Compress-Archive -LiteralPath " + q + " -DestinationPath '" + tmpZip.Replace("'", "''") + "' -Force";
            RunPowerShellCmd(cmd);
            if (!File.Exists(tmpZip)) { WriteResp(s, 500, "text/plain; charset=utf-8", "zip failed"); return; }
            string zipName;
            if (paths.Count == 1)
            {
                string one = paths[0].TrimEnd('\\', '/');
                string baseName = Path.GetFileName(one);
                if (File.Exists(one)) baseName = Path.GetFileNameWithoutExtension(one);
                zipName = baseName + ".zip";
            }
            else zipName = "selection.zip";
            long len = new FileInfo(tmpZip).Length;
            string head = "HTTP/1.1 200 OK\r\nContent-Type: application/zip\r\nContent-Length: " + len +
                "\r\nContent-Disposition: attachment; filename=\"" + zipName.Replace("\"", "_") +
                "\"\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(head);
            s.Write(hb, 0, hb.Length);
            using (var fs = new FileStream(tmpZip, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var copy = new byte[65536];
                int r;
                while ((r = fs.Read(copy, 0, copy.Length)) > 0) s.Write(copy, 0, r);
            }
        }
        catch { }
        finally { try { File.Delete(tmpZip); } catch { } }
    }

    static string FsPropsJson(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "{\"ok\":false,\"error\":\"empty path\"}";
        try
        {
            bool isDir = Directory.Exists(path);
            bool isFile = File.Exists(path);
            if (!isDir && !isFile) return "{\"ok\":false,\"error\":\"not found\"}";
            string full = Path.GetFullPath(path);
            string created = "", modified = "", accessed = "", attrs = "";
            long size = 0;
            if (isDir)
            {
                var di = new DirectoryInfo(full);
                created = di.CreationTime.ToString("yyyy-MM-dd HH:mm:ss");
                modified = di.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss");
                accessed = di.LastAccessTime.ToString("yyyy-MM-dd HH:mm:ss");
                attrs = di.Attributes.ToString();
                try
                {
                    int files = 0, dirs = 0;
                    foreach (var fi in di.GetFiles()) { files++; try { size += fi.Length; } catch { } }
                    foreach (var d in di.GetDirectories()) dirs++;
                    return "{\"ok\":true,\"path\":" + Quote(full) + ",\"name\":" + Quote(di.Name) +
                        ",\"isDir\":true,\"size\":" + size + ",\"files\":" + files + ",\"folders\":" + dirs +
                        ",\"created\":" + Quote(created) + ",\"modified\":" + Quote(modified) + ",\"accessed\":" + Quote(accessed) +
                        ",\"attributes\":" + Quote(attrs) + ",\"ext\":\"\"}";
                }
                catch { }
            }
            var f = new FileInfo(full);
            created = f.CreationTime.ToString("yyyy-MM-dd HH:mm:ss");
            modified = f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss");
            accessed = f.LastAccessTime.ToString("yyyy-MM-dd HH:mm:ss");
            attrs = f.Attributes.ToString();
            size = f.Length;
            return "{\"ok\":true,\"path\":" + Quote(full) + ",\"name\":" + Quote(f.Name) +
                ",\"isDir\":false,\"size\":" + size + ",\"created\":" + Quote(created) +
                ",\"modified\":" + Quote(modified) + ",\"accessed\":" + Quote(accessed) +
                ",\"attributes\":" + Quote(attrs) + ",\"ext\":" + Quote(f.Extension.ToLowerInvariant()) + "}";
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static string FsHashJson(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return "{\"ok\":false,\"error\":\"file not found\"}";
        try
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder();
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                long size = new FileInfo(path).Length;
                return "{\"ok\":true,\"alg\":\"SHA-256\",\"hash\":" + Quote(sb.ToString()) + ",\"size\":" + size + "}";
            }
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static string FsExtractZip(string zipPath, string destDir)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            return "{\"ok\":false,\"error\":\"zip file not found\"}";
        try
        {
            if (string.IsNullOrWhiteSpace(destDir))
                destDir = Path.Combine(Path.GetDirectoryName(zipPath), Path.GetFileNameWithoutExtension(zipPath));
            if (!IsPathAllowed(destDir)) return "{\"ok\":false,\"error\":\"path_outside_allowed_root\"}";
            Directory.CreateDirectory(destDir);
            string cmd = "Expand-Archive -LiteralPath '" + zipPath.Replace("'", "''") +
                "' -DestinationPath '" + destDir.Replace("'", "''") + "' -Force";
            RunPowerShellCmd(cmd);
            Log("fs extract " + zipPath + " -> " + destDir);
            return "{\"ok\":true,\"path\":" + Quote(destDir) + "}";
        }
        catch (Exception e) { return "{\"ok\":false,\"error\":" + Quote(e.Message) + "}"; }
    }

    static string FsSearchJson(string dir, string q)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir) || string.IsNullOrWhiteSpace(q))
            return "{\"ok\":false,\"error\":\"invalid search\"}";
        var rows = new List<string>();
        var stack = new Stack<string>();
        stack.Push(dir);
        long deadline = unchecked((uint)Environment.TickCount) + 3000;
        while (stack.Count > 0 && rows.Count < 300 && unchecked((uint)Environment.TickCount) < deadline)
        {
            string cur = stack.Pop();
            try
            {
                foreach (string d in Directory.GetDirectories(cur))
                {
                    string n = Path.GetFileName(d);
                    if (n.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string mod = ""; try { mod = Directory.GetLastWriteTime(d).ToString("yyyy-MM-dd HH:mm"); } catch { }
                        rows.Add("{\"name\":" + Quote(n) + ",\"path\":" + Quote(d) + ",\"isDir\":true,\"size\":0,\"mod\":" + Quote(mod) + ",\"ext\":\"\"}");
                    }
                    if (rows.Count >= 300) break;
                    stack.Push(d);
                }
                foreach (string f in Directory.GetFiles(cur))
                {
                    string n = Path.GetFileName(f);
                    if (n.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        long sz = 0; string mod = "";
                        try { var fi = new FileInfo(f); sz = fi.Length; mod = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"); } catch { }
                        rows.Add("{\"name\":" + Quote(n) + ",\"path\":" + Quote(f) + ",\"isDir\":false,\"size\":" + sz + ",\"mod\":" + Quote(mod) + ",\"ext\":" + Quote(Path.GetExtension(f).ToLowerInvariant()) + "}");
                    }
                    if (rows.Count >= 300) break;
                }
            }
            catch { }
        }
        return "{\"ok\":true,\"items\":[" + string.Join(",", rows.ToArray()) + "]}";
    }

    // ---- live input dashboard backend --------------------------------------
    // Keyboard + mouse events come straight from the low-level hooks already
    // installed by Portal.exe; gamepads are polled through XInput. Events sit in
    // a small in-memory ring buffer and are served by /api/input/live using a
    // short long-poll, so nothing is written to disk and latency is one wakeup.

    static bool InputHooksActive()
    {
        return !SafeMode && kbHook != IntPtr.Zero && msHook != IntPtr.Zero;
    }

    // Foreground application + window/site context attached to key events so the
    // Live Dashboard recorder can say where text was typed. Browser URLs are read
    // best-effort from the foreground window's address-bar edit control on a
    // background thread (never on the hook thread).
    sealed class FgUrlInfo { public string Url = ""; public long At; }
    static readonly object fgGate = new object();
    static IntPtr fgHwnd = IntPtr.Zero;
    static long fgAt;
    static string fgApp = "", fgTitle = "", fgSite = "";
    static readonly Dictionary<IntPtr, FgUrlInfo> fgUrls = new Dictionary<IntPtr, FgUrlInfo>();
    static readonly List<IntPtr> fgUrlQueue = new List<IntPtr>();

    static string WindowCaption(IntPtr h)
    {
        try
        {
            int len = GetWindowTextLength(h);
            if (len <= 0) return "";
            var sb = new StringBuilder(len + 2);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }
        catch { return ""; }
    }

    static string WindowProcessName(IntPtr h)
    {
        try
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == 0) return "";
            using (var p = Process.GetProcessById((int)pid)) return p.ProcessName + ".exe";
        }
        catch { return ""; }
    }

    static bool IsBrowserProcess(string app)
    {
        string a = (app ?? "").ToLowerInvariant();
        return a == "chrome.exe" || a == "msedge.exe" || a == "firefox.exe" || a == "brave.exe" ||
               a == "opera.exe" || a == "vivaldi.exe" || a == "iexplore.exe" || a == "chromium.exe" ||
               a == "arc.exe" || a == "waterfox.exe" || a == "librewolf.exe" || a == "thorium.exe";
    }

    static bool LooksLikeUrl(string v)
    {
        if (string.IsNullOrEmpty(v)) return false;
        v = v.Trim();
        if (v.Length < 4 || v.Length > 2048 || v.IndexOf(' ') >= 0) return false;
        if (v.IndexOf("://", StringComparison.Ordinal) >= 0) return true;
        if (v.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) return true;
        return Regex.IsMatch(v, @"^[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+(/.*)?$");
    }

    static string SiteFromUrl(string url)
    {
        if (string.IsNullOrEmpty(url)) return "";
        try
        {
            Uri u;
            if (Uri.TryCreate(url.IndexOf("://", StringComparison.Ordinal) >= 0 ? url : "https://" + url, UriKind.Absolute, out u))
                return u.Host ?? "";
        }
        catch { }
        return "";
    }

    static string ReadBrowserUrl(IntPtr h)
    {
        try
        {
            var root = AutomationElement.FromHandle(h);
            if (root == null) return "";
            var edits = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            int n = Math.Min(edits.Count, 40);
            for (int i = 0; i < n; i++)
            {
                try
                {
                    var el = edits[i];
                    object pat;
                    if (el.TryGetCurrentPattern(ValuePattern.Pattern, out pat))
                    {
                        string val = ((ValuePattern)pat).Current.Value;
                        if (LooksLikeUrl(val)) return val.Trim();
                    }
                }
                catch { }
            }
        }
        catch { }
        return "";
    }

    static void FgUrlResolverLoop()
    {
        while (true)
        {
            IntPtr h = IntPtr.Zero;
            lock (fgUrls)
            {
                if (fgUrlQueue.Count > 0)
                {
                    h = fgUrlQueue[0];
                    fgUrlQueue.RemoveAt(0);
                }
            }
            if (h != IntPtr.Zero)
            {
                string url = ReadBrowserUrl(h);
                lock (fgUrls) fgUrls[h] = new FgUrlInfo { Url = url, At = (long)GetTickCount64() };
                Thread.Sleep(180);
            }
            else Thread.Sleep(60);
        }
    }

    static string ForegroundFieldsJson()
    {
        IntPtr h = GetForegroundWindow();
        long now = (long)GetTickCount64();
        lock (fgGate)
        {
            if (h != fgHwnd || now - fgAt > 350)
            {
                fgHwnd = h;
                fgAt = now;
                fgTitle = WindowCaption(h);
                fgApp = WindowProcessName(h);
                fgSite = "";
                if (IsBrowserProcess(fgApp))
                {
                    string url = "";
                    lock (fgUrls)
                    {
                        FgUrlInfo info;
                        if (fgUrls.TryGetValue(h, out info))
                        {
                            url = info.Url ?? "";
                            if (now - info.At > 1200 && !fgUrlQueue.Contains(h)) fgUrlQueue.Add(h);
                        }
                        else if (!fgUrlQueue.Contains(h)) fgUrlQueue.Add(h);
                    }
                    fgSite = SiteFromUrl(url);
                }
            }
        }
        return ",\"app\":" + Quote(fgApp) + ",\"title\":" + Quote(fgTitle) + ",\"site\":" + Quote(fgSite);
    }

    static void InputEmitLocked(string fields)
    {
        inputSeq++;
        long t = (long)GetTickCount64();
        string json = "{\"s\":" + inputSeq.ToString(CultureInfo.InvariantCulture) +
            ",\"t\":" + t.ToString(CultureInfo.InvariantCulture) + "," + fields + "}";
        inputEvents.Add(new InputEvt { Seq = inputSeq, Json = json });
        if (inputEvents.Count > 4096) inputEvents.RemoveRange(0, 1024);
        inputWake++;
        Monitor.PulseAll(inputGate);
    }

    static string CodeFromKey(int vk, int scan, bool ext)
    {
        // Lock keys and OS keys whose scan codes are ambiguous.
        if (vk == 0x90) return "NumLock";
        if (vk == 0x91) return "ScrollLock";
        if (vk == 0x13) return "Pause";
        if (vk == 0x2C) return "PrintScreen";
        if (vk == 0x5B) return "MetaLeft";
        if (vk == 0x5C) return "MetaRight";
        if (vk == 0x5D) return "ContextMenu";

        if (ext)
        {
            switch (scan)
            {
                case 0x1C: return "NumpadEnter";
                case 0x1D: return "ControlRight";
                case 0x35: return "NumpadDivide";
                case 0x37: return "PrintScreen";
                case 0x38: return "AltRight";
                case 0x47: return "Home";
                case 0x48: return "ArrowUp";
                case 0x49: return "PageUp";
                case 0x4B: return "ArrowLeft";
                case 0x4D: return "ArrowRight";
                case 0x4F: return "End";
                case 0x50: return "ArrowDown";
                case 0x51: return "PageDown";
                case 0x52: return "Insert";
                case 0x53: return "Delete";
                case 0x54: return "PrintScreen";
                case 0x5B: return "MetaLeft";
                case 0x5C: return "MetaRight";
                case 0x5D: return "ContextMenu";
            }
        }
        switch (scan)
        {
            case 0x01: return "Escape";
            case 0x02: return "Digit1"; case 0x03: return "Digit2"; case 0x04: return "Digit3";
            case 0x05: return "Digit4"; case 0x06: return "Digit5"; case 0x07: return "Digit6";
            case 0x08: return "Digit7"; case 0x09: return "Digit8"; case 0x0A: return "Digit9";
            case 0x0B: return "Digit0"; case 0x0C: return "Minus"; case 0x0D: return "Equal";
            case 0x0E: return "Backspace"; case 0x0F: return "Tab";
            case 0x10: return "KeyQ"; case 0x11: return "KeyW"; case 0x12: return "KeyE";
            case 0x13: return "KeyR"; case 0x14: return "KeyT"; case 0x15: return "KeyY";
            case 0x16: return "KeyU"; case 0x17: return "KeyI"; case 0x18: return "KeyO";
            case 0x19: return "KeyP"; case 0x1A: return "BracketLeft";
            case 0x1B: return "BracketRight"; case 0x1C: return "Enter";
            case 0x1D: return "ControlLeft";
            case 0x1E: return "KeyA"; case 0x1F: return "KeyS"; case 0x20: return "KeyD";
            case 0x21: return "KeyF"; case 0x22: return "KeyG"; case 0x23: return "KeyH";
            case 0x24: return "KeyJ"; case 0x25: return "KeyK"; case 0x26: return "KeyL";
            case 0x27: return "Semicolon"; case 0x28: return "Quote";
            case 0x29: return "Backquote"; case 0x2A: return "ShiftLeft";
            case 0x2B: return "Backslash";
            case 0x2C: return "KeyZ"; case 0x2D: return "KeyX"; case 0x2E: return "KeyC";
            case 0x2F: return "KeyV"; case 0x30: return "KeyB"; case 0x31: return "KeyN";
            case 0x32: return "KeyM"; case 0x33: return "Comma"; case 0x34: return "Period";
            case 0x35: return "Slash"; case 0x36: return "ShiftRight";
            case 0x37: return "NumpadMultiply"; case 0x38: return "AltLeft";
            case 0x39: return "Space"; case 0x3A: return "CapsLock";
            case 0x3B: return "F1"; case 0x3C: return "F2"; case 0x3D: return "F3";
            case 0x3E: return "F4"; case 0x3F: return "F5"; case 0x40: return "F6";
            case 0x41: return "F7"; case 0x42: return "F8"; case 0x43: return "F9";
            case 0x44: return "F10"; case 0x45: return "NumLock"; case 0x46: return "ScrollLock";
            case 0x47: return "Numpad7"; case 0x48: return "Numpad8"; case 0x49: return "Numpad9";
            case 0x4A: return "NumpadSubtract";
            case 0x4B: return "Numpad4"; case 0x4C: return "Numpad5"; case 0x4D: return "Numpad6";
            case 0x4E: return "NumpadAdd";
            case 0x4F: return "Numpad1"; case 0x50: return "Numpad2"; case 0x51: return "Numpad3";
            case 0x52: return "Numpad0"; case 0x53: return "NumpadDecimal";
            case 0x56: return "IntlBackslash";
            case 0x57: return "F11"; case 0x58: return "F12";
            case 0x5B: return "MetaLeft"; case 0x5C: return "MetaRight";
            case 0x5D: return "ContextMenu";
        }
        if (vk >= 0x41 && vk <= 0x5A) return "Key" + (char)vk;
        if (vk >= 0x30 && vk <= 0x39) return "Digit" + (char)vk;
        if (vk >= 0x70 && vk <= 0x7B) return "F" + (vk - 0x6F);
        if (vk >= 0x60 && vk <= 0x69) return "Numpad" + (vk - 0x60);
        switch (vk)
        {
            case 0x08: return "Backspace"; case 0x09: return "Tab"; case 0x0D: return "Enter";
            case 0x10: case 0xA0: return "ShiftLeft"; case 0xA1: return "ShiftRight";
            case 0x11: case 0xA2: return "ControlLeft"; case 0xA3: return "ControlRight";
            case 0x12: case 0xA4: return "AltLeft"; case 0xA5: return "AltRight";
            case 0x20: return "Space"; case 0x14: return "CapsLock"; case 0x1B: return "Escape";
            case 0x21: return "PageUp"; case 0x22: return "PageDown"; case 0x23: return "End";
            case 0x24: return "Home"; case 0x25: return "ArrowLeft"; case 0x26: return "ArrowUp";
            case 0x27: return "ArrowRight"; case 0x28: return "ArrowDown";
            case 0x2D: return "Insert"; case 0x2E: return "Delete";
            case 0x6A: return "NumpadMultiply"; case 0x6B: return "NumpadAdd";
            case 0x6D: return "NumpadSubtract"; case 0x6E: return "NumpadDecimal";
            case 0x6F: return "NumpadDivide";
            case 0xBA: return "Semicolon"; case 0xBB: return "Equal"; case 0xBC: return "Comma";
            case 0xBD: return "Minus"; case 0xBE: return "Period"; case 0xBF: return "Slash";
            case 0xC0: return "Backquote"; case 0xDB: return "BracketLeft";
            case 0xDC: return "Backslash"; case 0xDD: return "BracketRight";
            case 0xDE: return "Quote";
        }
        return "VK_" + vk.ToString("X2");
    }

    static void InputCaptureKey(int msg, KBDLLHOOKSTRUCT k)
    {
        bool down = msg == 0x0100 || msg == 0x0104;
        bool up = msg == 0x0101 || msg == 0x0105;
        if (!down && !up) return;
        string code = CodeFromKey(k.vkCode, k.scanCode, (k.flags & 0x01) != 0);
        lock (inputGate)
        {
            if (down)
            {
                if (!inputKeysDown.Add(code)) return;
                InputEmitLocked("\"type\":\"kb\",\"action\":\"down\",\"code\":" + Quote(code) +
                    ",\"vk\":" + k.vkCode + ",\"scan\":" + k.scanCode + ForegroundFieldsJson());
            }
            else
            {
                if (!inputKeysDown.Remove(code)) return;
                InputEmitLocked("\"type\":\"kb\",\"action\":\"up\",\"code\":" + Quote(code) +
                    ",\"vk\":" + k.vkCode + ",\"scan\":" + k.scanCode);
            }
        }
    }

    static void InputCaptureMouse(int msg, MSLLHOOKSTRUCT m)
    {
        lock (inputGate)
        {
            switch (msg)
            {
                case 0x0200:
                    inputMouseX = m.pt.x;
                    inputMouseY = m.pt.y;
                    inputMouseDirty = true;
                    return;
                case 0x020A:
                case 0x020E:
                {
                    short d = (short)(m.mouseData >> 16);
                    if (d == 0) return;
                    string axis = msg == 0x020A ? "y" : "x";
                    InputEmitLocked("\"type\":\"ms\",\"action\":\"wheel\",\"delta\":" + (int)d +
                        ",\"axis\":\"" + axis + "\",\"x\":" + m.pt.x + ",\"y\":" + m.pt.y);
                    return;
                }
            }
            int button = -1;
            bool down = false;
            switch (msg)
            {
                case 0x0201: button = 0; down = true; break;
                case 0x0202: button = 0; down = false; break;
                case 0x0204: button = 2; down = true; break;
                case 0x0205: button = 2; down = false; break;
                case 0x0207: button = 1; down = true; break;
                case 0x0208: button = 1; down = false; break;
                case 0x020B:
                    button = ((int)((m.mouseData >> 16) & 0xFFFF)) == 2 ? 4 : 3; down = true; break;
                case 0x020C:
                    button = ((int)((m.mouseData >> 16) & 0xFFFF)) == 2 ? 4 : 3; down = false; break;
                default: return;
            }
            if (button < 0 || button > 4) return;
            if (down)
            {
                if (inputMouseDown[button]) return;
                inputMouseDown[button] = true;
            }
            else
            {
                if (!inputMouseDown[button]) return;
                inputMouseDown[button] = false;
            }
            inputMouseX = m.pt.x;
            inputMouseY = m.pt.y;
            InputEmitLocked("\"type\":\"ms\",\"action\":\"" + (down ? "down" : "up") +
                "\",\"button\":" + button + ",\"x\":" + m.pt.x + ",\"y\":" + m.pt.y);
        }
    }

    static float PadButtonValue(XINPUT_GAMEPAD g, int b)
    {
        if (b == 6) return g.bLeftTrigger / 255f;
        if (b == 7) return g.bRightTrigger / 255f;
        int mask;
        switch (b)
        {
            case 0: mask = 0x1000; break;
            case 1: mask = 0x2000; break;
            case 2: mask = 0x4000; break;
            case 3: mask = 0x8000; break;
            case 4: mask = 0x0100; break;
            case 5: mask = 0x0200; break;
            case 8: mask = 0x0020; break;
            case 9: mask = 0x0010; break;
            case 10: mask = 0x0040; break;
            case 11: mask = 0x0080; break;
            case 12: mask = 0x0001; break;
            case 13: mask = 0x0002; break;
            case 14: mask = 0x0004; break;
            case 15: mask = 0x0008; break;
            default: return 0f;
        }
        return (g.wButtons & mask) != 0 ? 1f : 0f;
    }

    static float NormStick(short v)
    {
        float f = v >= 0 ? v / 32767f : v / 32768f;
        if (f > -0.08f && f < 0.08f) return 0f;
        if (f > 1f) f = 1f;
        if (f < -1f) f = -1f;
        return f;
    }

    static void InputPollGamepads()
    {
        if (!inputXInputOk) return;
        var states = new XINPUT_STATE[4];
        var ok = new bool[4];
        for (int i = 0; i < 4; i++)
        {
            try { ok[i] = XInputGetState(i, out states[i]) == 0; }
            catch (DllNotFoundException) { inputXInputOk = false; return; }
            catch (EntryPointNotFoundException) { inputXInputOk = false; return; }
            catch { ok[i] = false; }
        }
        lock (inputGate)
        {
            bool stateChanged = false;
            for (int i = 0; i < 4; i++)
            {
                var pad = inputPads[i];
                if (pad == null) continue;
                if (!ok[i])
                {
                    if (pad.Connected)
                    {
                        pad.Connected = false;
                        pad.Id = "";
                        for (int b = 0; b < 17; b++) { pad.Buttons[b] = 0f; pad.Pressed[b] = false; }
                        for (int a = 0; a < 4; a++) pad.Axes[a] = 0f;
                        InputEmitLocked("\"type\":\"gp\",\"action\":\"disconnect\",\"pad\":" + i);
                    }
                    continue;
                }
                if (!pad.Connected)
                {
                    pad.Connected = true;
                    pad.Id = "Xbox-compatible controller · XInput #" + (i + 1);
                    for (int b = 0; b < 17; b++) { pad.Buttons[b] = 0f; pad.Pressed[b] = false; }
                    for (int a = 0; a < 4; a++) pad.Axes[a] = 0f;
                    InputEmitLocked("\"type\":\"gp\",\"action\":\"connect\",\"pad\":" + i + ",\"id\":" + Quote(pad.Id));
                }
                XINPUT_GAMEPAD g = states[i].Gamepad;
                for (int b = 0; b < 17; b++)
                {
                    float v = PadButtonValue(g, b);
                    bool isDown = v >= 0.5f;
                    bool was = pad.Pressed[b];
                    pad.Buttons[b] = v;
                    if (isDown != was)
                    {
                        pad.Pressed[b] = isDown;
                        InputEmitLocked("\"type\":\"gp\",\"action\":\"" + (isDown ? "down" : "up") +
                            "\",\"pad\":" + i + ",\"button\":" + b);
                    }
                }
                float lx = NormStick(g.sThumbLX), ly = -NormStick(g.sThumbLY);
                float rx = NormStick(g.sThumbRX), ry = -NormStick(g.sThumbRY);
                if (Math.Abs(lx - pad.Axes[0]) > 0.004f || Math.Abs(ly - pad.Axes[1]) > 0.004f ||
                    Math.Abs(rx - pad.Axes[2]) > 0.004f || Math.Abs(ry - pad.Axes[3]) > 0.004f)
                {
                    pad.Axes[0] = lx; pad.Axes[1] = ly; pad.Axes[2] = rx; pad.Axes[3] = ry;
                    stateChanged = true;
                }
            }
            if (stateChanged)
            {
                inputWake++;
                Monitor.PulseAll(inputGate);
            }
        }
    }

    static void InputMonitorLoop()
    {
        long lastPadPoll = 0;
        while (true)
        {
            long now = (long)GetTickCount64();
            lock (inputGate)
            {
                if (inputMouseDirty && now - inputLastMouseWake >= 12)
                {
                    inputMouseDirty = false;
                    inputLastMouseWake = now;
                    inputWake++;
                    Monitor.PulseAll(inputGate);
                }
            }
            if (now - lastPadPoll >= 15)
            {
                lastPadPoll = now;
                try { InputPollGamepads(); } catch { }
            }
            Thread.Sleep(4);
        }
    }

    static void AppendInputState(StringBuilder sb)
    {
        sb.Append("\"state\":{\"capture\":").Append(InputHooksActive() ? "true" : "false");
        sb.Append(",\"keys\":[");
        bool first = true;
        foreach (string c in inputKeysDown)
        {
            if (!first) sb.Append(',');
            first = false;
            sb.Append(Quote(c));
        }
        sb.Append("],\"mouse\":{\"down\":[");
        for (int i = 0; i < 5; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(inputMouseDown[i] ? "true" : "false");
        }
        sb.Append("],\"x\":").Append(inputMouseX).Append(",\"y\":").Append(inputMouseY)
          .Append("},\"gamepads\":[");
        bool firstPad = true;
        for (int i = 0; i < 4; i++)
        {
            var p = inputPads[i];
            if (p == null || !p.Connected) continue;
            if (!firstPad) sb.Append(',');
            firstPad = false;
            sb.Append("{\"index\":").Append(i).Append(",\"id\":").Append(Quote(p.Id))
              .Append(",\"buttons\":[");
            for (int b = 0; b < 17; b++)
            {
                if (b > 0) sb.Append(',');
                sb.Append(p.Buttons[b].ToString("0.###", CultureInfo.InvariantCulture));
            }
            sb.Append("],\"axes\":[");
            for (int a = 0; a < 4; a++)
            {
                if (a > 0) sb.Append(',');
                sb.Append(p.Axes[a].ToString("0.###", CultureInfo.InvariantCulture));
            }
            sb.Append("]}");
        }
        sb.Append("]}");
    }

    static string InputLiveJson(string sinceArg, string waitArg)
    {
        long since;
        if (!long.TryParse(sinceArg, out since)) since = -1;
        bool wait = waitArg == "1";
        long deadline = (long)GetTickCount64() + 600;
        var sb = new StringBuilder(512);
        lock (inputGate)
        {
            long seenWake = inputWake;
            if (since < 0) since = inputSeq;   // initial connect: start from now
            while (wait && inputSeq <= since && inputWake == seenWake)
            {
                long rem = deadline - (long)GetTickCount64();
                if (rem <= 0) break;
                Monitor.Wait(inputGate, (int)Math.Min(rem, 250));
            }
            bool dropped = false;
            if (since > inputSeq) { dropped = true; since = inputSeq; }
            if (inputEvents.Count > 0 && since < inputEvents[0].Seq - 1) dropped = true;
            sb.Append("{\"ok\":true,\"seq\":").Append(inputSeq)
              .Append(",\"dropped\":").Append(dropped ? "true" : "false")
              .Append(",\"events\":[");
            int count = 0;
            long nextSince = since;
            for (int i = 0; i < inputEvents.Count; i++)
            {
                var e = inputEvents[i];
                if (e.Seq <= since) continue;
                if (count >= 512) break;
                if (count > 0) sb.Append(',');
                sb.Append(e.Json);
                nextSince = e.Seq;
                count++;
            }
            sb.Append("],\"next\":").Append(nextSince).Append(',');
            AppendInputState(sb);
            sb.Append('}');
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------
    // Local screen stream (roadmap Phase 0): MJPEG multipart/x-mixed-replace
    // of THIS machine's desktop. Source label: local GDI capture (remote victim
    // frames arrive in Phase 1). Runs on the worker thread that accepted this
    // connection; loops CopyFromScreen -> JPEG until the client disconnects
    // (zero-byte read after a readable-socket poll == FIN) or a write fails.
    // Query: ?fps=1..10, default 3. Frames capped at 1280x720 aspect-preserved.
    // ------------------------------------------------------------------
    static void ScreenStream(NetworkStream s, TcpClient c, string path)
    {
        int fps;
        if (!int.TryParse(Query(path, "fps"), out fps)) fps = 3;
        if (fps < 1) fps = 1;
        if (fps > 10) fps = 10;
        int intervalMs = Math.Max(100, 1000 / fps);

        try
        {
            string head = "HTTP/1.1 200 OK\r\n" +
                "Content-Type: multipart/x-mixed-replace; boundary=portalframe\r\n" +
                "Cache-Control: no-store\r\nConnection: close\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(head);
            s.Write(hb, 0, hb.Length);

            Rectangle bounds = SystemInformation.VirtualScreen; // all monitors
            int maxW = 1280, maxH = 720;
            double scale = Math.Min(1.0, Math.Min((double)maxW / bounds.Width, (double)maxH / bounds.Height));
            if (!(scale > 0)) scale = 1.0;
            int vw = Math.Max(2, (int)(bounds.Width * scale));
            int vh = Math.Max(2, (int)(bounds.Height * scale));

            var probe = new byte[4];
            while (true)
            {
                // disconnect check: readable socket + zero-byte read == FIN
                bool gone = false;
                try
                {
                    if (c.Client.Poll(0, SelectMode.SelectRead))
                        gone = s.Read(probe, 0, probe.Length) <= 0;
                }
                catch { }
                if (gone) break;

                byte[] jpg = null;
                using (var srcBmp = new Bitmap(bounds.Width, bounds.Height))
                {
                    using (Graphics g = Graphics.FromImage(srcBmp))
                        g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size);
                    using (var dst = new Bitmap(vw, vh))
                    {
                        using (Graphics g2 = Graphics.FromImage(dst))
                            g2.DrawImage(srcBmp, 0, 0, vw, vh);
                        using (var ms = new MemoryStream())
                        {
                            dst.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg); // default quality ~75%
                            jpg = ms.ToArray();
                        }
                    }
                }

                string part = "--portalframe\r\nContent-Type: image/jpeg\r\n" +
                    "Content-Length: " + jpg.Length + "\r\nCache-Control: no-store\r\n\r\n";
                var pb = Encoding.ASCII.GetBytes(part);
                s.Write(pb, 0, pb.Length);
                s.Write(jpg, 0, jpg.Length);
                var crlf = new byte[] { (byte)'\r', (byte)'\n' };
                s.Write(crlf, 0, 2);

                Thread.Sleep(intervalMs);
            }
        }
        catch { }
    }

    static void WriteResp(NetworkStream s, int code, string type, string body)
    {
        WriteResp(s, code, type, body, null);
    }

    static void WriteResp(NetworkStream s, int code, string type, string body, string extraHeaders)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        string head = "HTTP/1.1 " + code + (code == 200 ? " OK" : " Error") +
            "\r\nContent-Type: " + type +
            "\r\nContent-Length: " + bytes.Length +
            "\r\nCache-Control: no-store\r\nConnection: close\r\n" +
            (string.IsNullOrEmpty(extraHeaders) ? "" : extraHeaders + "\r\n") +
            "\r\n";
        var hb = Encoding.ASCII.GetBytes(head);
        s.Write(hb, 0, hb.Length);
        s.Write(bytes, 0, bytes.Length);
    }

    static void ServeFont(NetworkStream s, string route)
    {
        string name = route.Substring("/fonts/".Length);
        string[] allowed = { "VictorMono-Regular.ttf", "VictorMono-Bold.ttf", "Terminess-Regular.ttf", "Terminess-Bold.ttf", "Ubuntu-Regular.ttf" };
        bool found = false;
        foreach (string item in allowed) if (item.Equals(name, StringComparison.OrdinalIgnoreCase)) { name = item; found = true; break; }
        if (!found)
        {
            WriteResp(s, 404, "text/plain; charset=utf-8", "not found");
            return;
        }
        string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fonts", name);
        if (!File.Exists(file))
        {
            WriteResp(s, 404, "text/plain; charset=utf-8", "font not found");
            return;
        }
        byte[] bytes = File.ReadAllBytes(file);
        string head = "HTTP/1.1 200 OK\r\nContent-Type: font/ttf\r\nContent-Length: " + bytes.Length +
            "\r\nCache-Control: public, max-age=604800\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n";
        byte[] header = Encoding.ASCII.GetBytes(head);
        s.Write(header, 0, header.Length);
        s.Write(bytes, 0, bytes.Length);
    }

    static void LoadAuthConfig()
    {
        lock (authGate)
        {
            authUsers.Clear(); authConfigured = false;
            try
            {
                if (!File.Exists(authConfigPath)) return;
                string[] lines = File.ReadAllLines(authConfigPath, Encoding.UTF8);
                // Migrate the earlier single-account three-line format to an admin row.
                if (lines.Length == 3 && lines[0].Trim().Length >= 3 && !lines[0].Contains("|"))
                {
                    byte[] oldSalt = Convert.FromBase64String(lines[1].Trim());
                    byte[] oldHash = Convert.FromBase64String(lines[2].Trim());
                    if (oldSalt.Length >= 16 && oldHash.Length == 32)
                        authUsers[lines[0].Trim()] = new PortalUser { Username = lines[0].Trim(), Role = "admin", Salt = oldSalt, Hash = oldHash };
                }
                else
                {
                    foreach (string line in lines)
                    {
                        string[] row = line.Split('|');
                        if (row.Length != 4 || !ValidUsername(row[0]) || (row[1] != "admin" && row[1] != "operator")) continue;
                        byte[] salt = Convert.FromBase64String(row[2]);
                        byte[] hash = Convert.FromBase64String(row[3]);
                        if (salt.Length < 16 || hash.Length != 32) continue;
                        authUsers[row[0]] = new PortalUser { Username = row[0], Role = row[1], Salt = salt, Hash = hash };
                    }
                }
                authConfigured = authUsers.Count > 0;
            }
            catch { authUsers.Clear(); authConfigured = false; }
        }
    }

    static bool SaveAuthConfig()
    {
        try
        {
            var rows = new List<string>();
            foreach (var user in authUsers.Values)
                rows.Add(user.Username + "|" + user.Role + "|" + Convert.ToBase64String(user.Salt) + "|" + Convert.ToBase64String(user.Hash));
            File.WriteAllLines(authConfigPath, rows.ToArray(), new UTF8Encoding(false));
            authConfigured = authUsers.Count > 0;
            return true;
        }
        catch { return false; }
    }

    static byte[] SessionStoreEntropy()
    {
        return Encoding.UTF8.GetBytes("PlaygroundPortal.PersistentSessions.v1");
    }

    static void LoadPersistedSessions()
    {
        try
        {
            if (string.IsNullOrEmpty(sessionStorePath) || !File.Exists(sessionStorePath)) return;
            byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(sessionStorePath), SessionStoreEntropy(), DataProtectionScope.CurrentUser);
            string[] rows = Encoding.UTF8.GetString(plain).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            lock (authGate)
            {
                foreach (string rowText in rows)
                {
                    string[] row = rowText.TrimEnd('\r').Split('|');
                    long createdTicks, expiresTicks;
                    if (row.Length != 5 || !ValidUsername(row[0]) || !long.TryParse(row[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out createdTicks) || !long.TryParse(row[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out expiresTicks) || !authUsers.ContainsKey(row[0])) continue;
                    try
                    {
                        var entry = new Playground.Security.SessionEntry { SessionId = row[1], CsrfToken = row[2], CreatedUtc = new DateTime(createdTicks, DateTimeKind.Utc), ExpiresUtc = new DateTime(expiresTicks, DateTimeKind.Utc) };
                        sessionMgr.RestoreSession(entry);
                        if (sessionMgr.ValidateSession(entry.SessionId) != null) sessionUsers[entry.SessionId] = row[0];
                    }
                    catch { }
                }
            }
        }
        catch (Exception e) { Log("persistent session restore skipped: " + e.GetType().Name); }
    }

    static void SavePersistedSessions()
    {
        try
        {
            if (string.IsNullOrEmpty(sessionStorePath)) return;
            var rows = new List<string>();
            lock (authGate)
            {
                foreach (var session in sessionMgr.SnapshotActiveSessions())
                {
                    string username; PortalUser user;
                    if (!sessionUsers.TryGetValue(session.SessionId, out username) || !authUsers.TryGetValue(username, out user)) continue;
                    rows.Add(username + "|" + session.SessionId + "|" + session.CsrfToken + "|" + session.CreatedUtc.Ticks.ToString(CultureInfo.InvariantCulture) + "|" + session.ExpiresUtc.Ticks.ToString(CultureInfo.InvariantCulture));
                }
            }
            byte[] encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(string.Join("\n", rows.ToArray())), SessionStoreEntropy(), DataProtectionScope.CurrentUser);
            string temp = sessionStorePath + ".tmp";
            File.WriteAllBytes(temp, encrypted);
            if (File.Exists(sessionStorePath))
            {
                try { File.Replace(temp, sessionStorePath, null); }
                catch { File.Copy(temp, sessionStorePath, true); File.Delete(temp); }
            }
            else File.Move(temp, sessionStorePath);
        }
        catch (Exception e) { Log("persistent session save failed: " + e.GetType().Name); }
    }

    static bool ValidUsername(string username)
    {
        return !string.IsNullOrEmpty(username) && Regex.IsMatch(username, "^[A-Za-z0-9._-]{3,64}$");
    }

    static bool IsAdminSession(Playground.Security.SessionEntry session)
    {
        if (session == null) return false;
        lock (authGate)
        {
            string username; PortalUser user;
            return sessionUsers.TryGetValue(session.SessionId, out username) && authUsers.TryGetValue(username, out user) && user.Role == "admin";
        }
    }

    static byte[] HashPassword(string password, byte[] salt)
    {
        using (var derive = new Rfc2898DeriveBytes(password ?? "", salt, 120000))
            return derive.GetBytes(32);
    }

    static bool FixedBytesEqual(byte[] a, byte[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        int diff = 0;
        for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
        return diff == 0;
    }

    static bool IsReadOnlyRoute(string route, string method)
    {
        if (method != "GET") return false;
        return route == "/" || route == "/index.html" || route == "/favicon.ico" ||
            route.StartsWith("/fonts/", StringComparison.Ordinal) ||
            route == "/api/auth/status" || route == "/api/state" || route == "/api/perf" ||
            route == "/api/media" || route == "/api/media/thumb" || route == "/api/sys" || route == "/api/procs" ||
            route == "/api/tm/proc" || route == "/api/tm/startup" || route == "/api/tm/services" || route == "/api/tm/users" ||
            route == "/api/input/live" || route == "/api/remaps" || route == "/api/windows" ||
            route == "/api/screen/stream.jpg" || route == "/api/fs/roots" || route == "/api/fs/list" ||
            route == "/api/fs/download" || route == "/api/fs/preview" || route == "/api/fs/search" ||
            route == "/api/fs/props" || route == "/api/fs/hash" || route == "/api/fs/zip";
    }

    static string CookieValue(string header, string name)
    {
        if (string.IsNullOrEmpty(header)) return "";
        foreach (var part in header.Split(';'))
        {
            string kv = part.Trim();
            int eq = kv.IndexOf('=');
            if (eq <= 0) continue;
            if (kv.Substring(0, eq).Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
                return kv.Substring(eq + 1).Trim();
        }
        return "";
    }

    static void Log(string s)
    {
        try { File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + s + Environment.NewLine); } catch { }
    }

    static string Page()
    {
        // If portal.html sits next to Portal.exe, serve that file live so it can
        // be edited without recompiling (refresh the page to see changes).
        // __LAN__ in the file is replaced with the current guest-view URLs.
        try
        {
            string custom = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "portal.html");
            if (File.Exists(custom))
            {
                string s = File.ReadAllText(custom);
                if (!string.IsNullOrWhiteSpace(s)) return s;
            }
        }
        catch { }
        return @"<!--
  PrankShow input portal - editable page.
  Served live from this file whenever it sits next to Portal.exe.
  Edit, save, then refresh the browser tab (no rebuild, no restart).
  The guest-view address __LAN__ is replaced at request time with current URL(s).
  If this file is deleted or empty, Portal.exe falls back to its built-in copy.
-->
<!doctype html>
<html>
<head>
<meta charset='utf-8'>
<meta name='viewport' content='width=device-width,initial-scale=1'>
<title>Input Control</title>
<style>
*{box-sizing:border-box}
body{margin:0;background:#0e1014;color:#e8ebf2;font-family:'Segoe UI',system-ui,sans-serif}
header{display:flex;align-items:center;gap:14px;flex-wrap:wrap;padding:14px 20px;border-bottom:1px solid #20242e;background:#12151c;position:sticky;top:0;z-index:5}
h1{font-size:16px;margin:0;font-weight:650;letter-spacing:.2px}
.pill{font-size:12px;color:#98a1b3}
#summary{margin-left:auto;font-size:13px;font-weight:600}
#summary.live{color:#ff8b7d}
#summary.idle{color:#64d68a}
main{padding:18px 20px;max-width:1040px}
section{margin:0 0 20px}
h2{margin:0 0 9px;font-size:11px;letter-spacing:.12em;text-transform:uppercase;color:#78829a}
.grid{display:flex;flex-wrap:wrap;gap:8px}
button{font:inherit;font-size:14px;padding:9px 13px;min-width:48px;border-radius:9px;border:1px solid #2b3140;background:#171b24;color:#d5dae6;cursor:pointer;transition:background .12s,border-color .12s,transform .05s}
button:hover{background:#1d2230;border-color:#3a4358}
button:active{transform:translateY(1px)}
button.on{background:#b52d1f;border-color:#ff5a45;color:#fff}
button:disabled{opacity:.45;cursor:default}
.wide{min-width:132px}
.row{display:flex;gap:10px;flex-wrap:wrap;align-items:center}
.danger{background:#2a1414;border-color:#5a2323;color:#ffb4a8}
.danger:hover{background:#3a1919}
.file{font:inherit;font-size:14px;padding:9px 13px;border-radius:9px;border:1px dashed #3a4358;background:#141822;color:#cfd6e6;cursor:pointer}
.file:hover{border-color:#4b566f}
.file input{display:none}
.chk{display:flex;align-items:center;gap:7px;font-size:13px;color:#b9c2d4;cursor:pointer;padding:6px 2px}
.chk input{accent-color:#ff5a45;width:16px;height:16px}
.progwrap{height:6px;border-radius:99px;background:#1a1f2a;margin-top:10px;overflow:hidden;display:none}
.progwrap.on{display:block}
#prog{height:100%;width:0;background:#e8543f;transition:width .15s}
#playstatus.playing{color:#ff8b7d}
.files{margin-top:12px;display:flex;flex-direction:column;gap:8px}
.frow{display:flex;align-items:center;gap:10px;padding:9px 11px;border:1px solid #20242e;border-radius:9px;background:#12151c;flex-wrap:wrap}
.frow .fname{font-size:13px;color:#dfe4ef;word-break:break-all;flex:1;min-width:160px}
.frow .fmeta{font-size:11px;color:#78829a}
.frow button{font-size:13px;padding:7px 11px;min-width:0}
.frow .del{background:#20161a;border-color:#4a2a30;color:#e7a3a9}
.slider{flex:1;min-width:160px;max-width:340px;accent-color:#ff5a45;background:transparent}
.sysrow{margin-top:10px}
.search{font:inherit;font-size:14px;padding:9px 11px;border-radius:9px;border:1px solid #2b3140;background:#141822;color:#e6eaf3;min-width:200px;flex:1;max-width:320px}
.search:focus{outline:none;border-color:#ff5a45}
.procwrap{margin-top:12px;max-height:460px;overflow:auto;border:1px solid #20242e;border-radius:10px;background:#12151c}
.proctab{width:100%;border-collapse:collapse;font-size:13px}
.proctab th{position:sticky;top:0;background:#171b24;color:#78829a;font-size:10px;letter-spacing:.1em;text-transform:uppercase;text-align:left;padding:9px 10px;border-bottom:1px solid #20242e;z-index:1}
.proctab td{padding:7px 10px;border-bottom:1px solid #191d26;vertical-align:middle}
.proctab tr:last-child td{border-bottom:0}
.proctab tr.fg td{background:#1a1517}
.proctab .pname{font-weight:600;color:#dfe4ef}
.proctab .ptitle{color:#8b95a8;font-size:11px;word-break:break-all;max-width:360px}
.proctab .pnum{color:#98a1b3;font-variant-numeric:tabular-nums;white-space:nowrap}
.proctab .pkill{font-size:12px;padding:5px 9px;min-width:0;background:#20161a;border-color:#4a2a30;color:#e7a3a9}
.proctab .pkill:hover{background:#321a1c}
.proctab .pkill:disabled{opacity:.3}
.badge{display:inline-block;font-size:10px;letter-spacing:.06em;text-transform:uppercase;padding:2px 6px;border-radius:5px;border:1px solid #2b3140;color:#8b95a8;white-space:nowrap}
.badge.fg{color:#ffb4a8;border-color:#5a2a24;background:#2a1414}
.badge.win{color:#9ec7ff;border-color:#26405a;background:#141d2a}
.runout{margin-top:12px;padding:11px 13px;background:#0b0d11;border:1px solid #20242e;border-radius:9px;color:#b9c2d4;font-family:Consolas,monospace;font-size:12px;white-space:pre-wrap;word-break:break-word;max-height:280px;overflow:auto;min-height:20px}
.sel{font:inherit;font-size:14px;padding:8px 10px;border-radius:9px;border:1px solid #2b3140;background:#141822;color:#e6eaf3;min-width:130px}
.sel:focus{outline:none;border-color:#ff5a45}
.mon-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(230px,1fr));gap:10px;margin-top:10px}
.mcard{border:1px solid #20242e;border-radius:10px;background:#12151c;padding:12px 13px;display:flex;flex-direction:column;gap:6px}
.mhead{display:flex;justify-content:space-between;align-items:center;font-size:11px;letter-spacing:.08em;text-transform:uppercase;color:#78829a}
.mval{font-size:22px;font-weight:700;color:#e8ebf2;font-variant-numeric:tabular-nums;line-height:1.15}
.mval .sub{font-size:13px;font-weight:600;color:#ff9e44;margin-left:6px}
.mmeta{font-size:12px;color:#98a1b3;font-variant-numeric:tabular-nums;line-height:1.45}
.mchart{width:100%;height:38px;display:block;background:#0b0d11;border:1px solid #1b202a;border-radius:6px}
.badge.ok{color:#64d68a;border-color:#1f4a2e;background:#112418}
.badge.warn{color:#ffb470;border-color:#5a3b1f;background:#261a0e}
.mini-btn{font-size:11px;padding:4px 8px;min-width:0;border-radius:6px}
.mextra{margin-top:8px;display:flex;flex-wrap:wrap;gap:6px}
footer{padding:0 20px 28px;font-size:12px;color:#6f7a90;line-height:1.7;max-width:1040px}
kbd{background:#1b2030;border:1px solid #2f374a;border-radius:5px;padding:1px 6px;font-size:11px;color:#cfd6e6}
</style>
</head>
<body>
<header>
<h1>Input Control</h1>
<span class='pill'>__LAN__</span>
<span id='summary'></span>
</header>
<main>
<section><h2>Media</h2>
<div class='row'>
<label class='file'>Upload video, audio or image<input type='file' id='file' accept='video/*,audio/*,image/*,.mkv,.mov,.m4a,.flac,.opus'></label>
<label class='chk'><input type='checkbox' id='loop' checked> Loop video/audio</label>
<button class='wide' id='playfile' disabled>Upload &amp; play</button>
</div>
<div class='progwrap' id='progwrap'><div id='prog'></div></div>
<div class='row' style='margin-top:12px'>
<span id='playstatus' class='pill'>nothing playing</span>
<button class='danger wide' id='stopmedia' disabled>Stop playback</button>
</div>
<div class='files' id='files'></div>
</section>
<section><h2>Run</h2>
<div class='row'>
<input class='search' id='pscmd' placeholder='PowerShell command (e.g. Get-Process | Select -First 5)'>
<button class='wide' id='psrun'>Run</button>
</div>
<div class='row' style='margin-top:10px'>
<input class='search' id='progpath' placeholder='Program to launch (e.g. C:\Windows\notepad.exe)'>
<input class='search' id='progargs' placeholder='Arguments (optional)'>
<button class='wide' id='proglaunch'>Launch</button>
</div>
<pre class='runout' id='runout'>output appears here</pre>
<span class='pill'>Ctrl+Enter runs the command; Enter in the program box launches; Ctrl+R launches the program from anywhere on the page.</span>
</section>
<section><h2>Button remap</h2>
<div class='row'>
<span class='pill'>Key</span>
<select class='sel' id='rkfrom'></select>
<span class='pill'>to</span>
<select class='sel' id='rkto'></select>
<button class='wide' id='rkadd'>Map key</button>
<button class='wide' id='rkclear'>Clear all</button>
</div>
<div class='row' style='margin-top:10px'>
<span class='pill'>Mouse</span>
<select class='sel' id='rmfrom'><option value='left'>Left</option><option value='right'>Right</option><option value='middle'>Middle</option></select>
<span class='pill'>to</span>
<select class='sel' id='rmto'><option value='left'>Left</option><option value='right'>Right</option><option value='middle'>Middle</option></select>
<button class='wide' id='rmadd'>Map mouse</button>
</div>
<div class='files' id='remaplist'></div>
</section>
<section><h2>System</h2>
<div class='row'>
<span class='pill'>Volume</span>
<input type='range' class='slider' id='vol' min='0' max='100' step='1' value='50'>
<span class='pill' id='volnum'>--</span>
<button id='voldown'>-</button>
<button id='volup'>+</button>
<button class='wide' id='mute'>Mute</button>
</div>
<div class='row sysrow'>
<span class='pill'>Monitor</span>
<button class='wide' id='screenoff'>Turn screen off</button>
<button class='wide' id='screenon'>Turn screen on</button>
</div>
</section>
<section><h2>PC Monitor (Afterburner / RivaTuner)</h2>
<div class='row'>
<label class='chk'><input type='checkbox' id='monlive' checked> Live monitor (1s)</label>
<button class='wide' id='osdbtn'>PC Screen OSD</button>
<span class='badge' id='src-rtss'>RTSS: --</span>
<span class='badge' id='src-ab'>Afterburner: --</span>
<span class='badge' id='src-nv'>GPU: --</span>
<button class='mini-btn' id='launch-rtss' style='display:none'>Start RTSS</button>
<button class='mini-btn' id='launch-ab' style='display:none'>Start Afterburner</button>
</div>
<div class='mon-grid'>
  <div class='mcard'>
    <div class='mhead'><span>FPS / Frametime</span><span id='m-fps-api'>--</span></div>
    <div class='mval'><span id='m-fps'>--</span><span class='sub' id='m-ft'></span></div>
    <div class='mmeta' id='m-fps-meta'>Waiting for active 3D app...</div>
    <canvas class='mchart' id='c-fps' width='240' height='38'></canvas>
  </div>
  <div class='mcard'>
    <div class='mhead'><span>GPU</span><span id='m-gpu-name'>--</span></div>
    <div class='mval'><span id='m-gpu-util'>--</span><span class='sub' id='m-gpu-temp'></span></div>
    <div class='mmeta' id='m-gpu-meta'>--</div>
    <canvas class='mchart' id='c-gpu' width='240' height='38'></canvas>
  </div>
  <div class='mcard'>
    <div class='mhead'><span>CPU</span><span id='m-cpu-name'>--</span></div>
    <div class='mval'><span id='m-cpu-util'>--</span><span class='sub' id='m-cpu-temp'></span></div>
    <div class='mmeta' id='m-cpu-meta'>--</div>
    <canvas class='mchart' id='c-cpu' width='240' height='38'></canvas>
  </div>
  <div class='mcard'>
    <div class='mhead'><span>RAM / Disk / Net</span><span id='m-ram-pct'>--</span></div>
    <div class='mval'><span id='m-ram'>--</span><span class='sub' id='m-disk-pct'></span></div>
    <div class='mmeta' id='m-io-meta'>--</div>
    <canvas class='mchart' id='c-ram' width='240' height='38'></canvas>
  </div>
</div>
<div class='mextra' id='m-apps'></div>
<div class='mextra' id='m-sensors'></div>
</section>
<section><h2>Processes</h2>
<div class='row'>
<input class='search' id='psearch' placeholder='Filter by name, PID or window title'>
<label class='chk'><input type='checkbox' id='pgui'> Only apps with windows</label>
<label class='chk'><input type='checkbox' id='ptree' checked> Kill children too</label>
<span class='pill' id='pcount'>loading...</span>
</div>
<div class='procwrap'><table class='proctab'>
<thead><tr><th>Process</th><th>PID</th><th>Session</th><th>Memory</th><th>Kind</th><th></th></tr></thead>
<tbody id='ptbody'></tbody>
</table></div>
</section>
<section><h2>Disable Entire Device</h2>
<div class='row'>
<button class='wide' id='all-kb' data-all='keyboard'>Disable Keyboard</button>
<button class='wide' id='all-ms' data-all='mouse'>Disable Mouse</button>
<button class='wide' id='all-both' data-all='both'>Disable Both</button>
<button class='danger wide' id='panic-top' title='Stop media and capture, release input, and restore the screen and taskbar'>Panic</button>
</div>
</section>
<section><h2>Letters</h2><div class='grid' id='g-letters'></div></section>
<section><h2>Numbers</h2><div class='grid' id='g-numbers'></div></section>
<section><h2>Navigation</h2><div class='grid' id='g-nav'></div></section>
<section><h2>Function keys</h2><div class='grid' id='g-fn'></div></section>
<section><h2>Editing</h2><div class='grid' id='g-edit'></div></section>
<section><h2>Locks</h2><div class='grid' id='g-locks'></div></section>
<section><h2>Punctuation</h2><div class='grid' id='g-punct'></div></section>
<section><h2>Numpad</h2><div class='grid' id='g-num'></div></section>
<section><h2>Multimedia</h2><div class='grid' id='g-media'></div></section>
<section><h2>Modifiers</h2><div class='grid' id='g-mods'></div></section>
<section><h2>Mouse</h2><div class='grid' id='g-mouse'></div></section>
<section><h2>Master</h2>
<div class='row'>
<button class='danger wide' id='panic-master'>Panic · restore controls</button>
</div>
</section>
</main>
<footer>
Works from any device on your LAN while the PC is on. Blocked inputs stay blocked until you turn them off here. Closing this tab does not stop the portal.<br>
Playback (video, audio, images) runs fullscreen on the PC and reopens itself if closed, until you press <b>Stop playback</b> here (or <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>F12</kbd>).<br>
The process list refreshes every 2 seconds. Critical Windows processes (System, csrss, lsass, winlogon, ...) are protected and cannot be killed from here.<br>
Always-available exit: <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Del</kbd> reaches the secure screen, which hooks cannot block.<br>
Hidden release: <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>F12</kbd> frees every key, the mouse and stops playback instantly.
</footer>
<script>
var LETTERS='ABCDEFGHIJKLMNOPQRSTUVWXYZ'.split('');
var NUMBERS='1234567890'.split('');
var NAV=[['SPACE','SPACE'],['ENTER','ENTER'],['TAB','TAB'],['ESC','ESC'],['BACKSPACE','BACKSPACE'],['UP','UP'],['DOWN','DOWN'],['LEFT','LEFT'],['RIGHT','RIGHT']];
var FUN=[]; for(var fi=1;fi<=12;fi++)FUN.push('F'+fi);
var KEDIT=[['INSERT','INS'],['DELETE','DEL'],['HOME','HOME'],['END','END'],['PGUP','PG UP'],['PGDN','PG DN']];
var LOCKS=[['CAPS','CAPS LOCK'],['NUMLOCK','NUM LOCK'],['SCROLLLOCK','SCROLL LOCK'],['PRINTSCREEN','PRINT SCR'],['PAUSE','PAUSE'],['APPS','MENU'],['HELP','HELP']];
var PUNCT=[['BACKTICK','`'],['MINUS','-'],['EQUALS','='],['LBRACKET','['],['RBRACKET',']'],['BACKSLASH','\\'],['SEMICOLON',';'],['APOSTROPHE',""'""],['COMMA',','],['PERIOD','.'],['SLASH','/']];
var NUMPAD=[['NUM0','0'],['NUM1','1'],['NUM2','2'],['NUM3','3'],['NUM4','4'],['NUM5','5'],['NUM6','6'],['NUM7','7'],['NUM8','8'],['NUM9','9'],['NUMDIV','/'],['NUMMUL','*'],['NUMSUB','-'],['NUMADD','+'],['NUMDOT','.'],['NUMSEP',',']];
var MULTI=[['MEDIAPREV','PREV'],['MEDIAPLAY','PLAY'],['MEDIASTOP','STOP'],['MEDIANEXT','NEXT'],['MEDIAMUTE','MUTE'],['MEDIAVOLDN','VOL-'],['MEDIAVOLUP','VOL+'],['BROWSERBACK','BACK'],['BROWSERFWD','FWD'],['BROWSERREFRESH','RELOAD'],['BROWSERHOME','HOME'],['LAUNCHMAIL','MAIL'],['LAUNCHMEDIA','MEDIA']];
var MODS=['CTRL','ALT','SHIFT','WIN'];
var MOUSE=[['left','Left'],['right','Right'],['middle','Middle'],['wheel','Wheel'],['move','Move']];
var state={keys:[],mouse:{},allKeyboard:false,allMouse:false};
var media={playing:'',kind:'',loop:true,files:[]};
var sys={volume:null,muted:false,screenOff:false};
var procs=[];
var perfHist={fps:[],gpu:[],cpu:[],ram:[]};
function el(t,c,x){var e=document.createElement(t);if(c)e.className=c;if(x)e.textContent=x;return e;}
function keyBtn(k,label){var b=el('button',null,label||k);b.setAttribute('data-k',k);b.onclick=function(){fetch('/api/toggle?k='+encodeURIComponent(k)).then(refresh);};return b;}
function mouseBtn(k,l){var b=el('button','wide',l);b.setAttribute('data-m',k);b.onclick=function(){fetch('/api/mouse?k='+k).then(refresh);};return b;}
function addKeys(id,list){
  var g=document.getElementById(id);
  list.forEach(function(k){
    if(Object.prototype.toString.call(k)==='[object Array]') g.appendChild(keyBtn(k[0],k[1]));
    else g.appendChild(keyBtn(k));
  });
}
function build(){
  addKeys('g-letters',LETTERS);
  addKeys('g-numbers',NUMBERS);
  addKeys('g-nav',NAV);
  addKeys('g-fn',FUN);
  addKeys('g-edit',KEDIT);
  addKeys('g-locks',LOCKS);
  addKeys('g-punct',PUNCT);
  addKeys('g-num',NUMPAD);
  addKeys('g-media',MULTI);
  addKeys('g-mods',MODS);
  var gx=document.getElementById('g-mouse');MOUSE.forEach(function(m){gx.appendChild(mouseBtn(m[0],m[1]));});
}
function paint(){
  document.querySelectorAll('button[data-k]').forEach(function(b){b.classList.toggle('on',state.keys.indexOf(b.getAttribute('data-k'))>=0);});
  document.querySelectorAll('button[data-m]').forEach(function(b){b.classList.toggle('on',!!state.mouse[b.getAttribute('data-m')]);});
  document.getElementById('all-kb').classList.toggle('on',!!state.allKeyboard);
  document.getElementById('all-ms').classList.toggle('on',!!state.allMouse);
  document.getElementById('all-both').classList.toggle('on',!!(state.allKeyboard&&state.allMouse));
  var n=state.keys.length, m=0; for(var k in state.mouse) if(state.mouse[k]) m++;
  var parts=[];
  if(state.allKeyboard) parts.push('ALL KEYBOARD');
  else if(n) parts.push(n+' key'+(n==1?'':'s'));
  if(state.allMouse) parts.push('ALL MOUSE');
  else if(m) parts.push(m+' mouse');
  var s=document.getElementById('summary');
  s.textContent=parts.length?('ACTIVE - '+parts.join(', ')):'nothing blocked';
  s.className=parts.length?'live':'idle';
}
function refresh(){return fetch('/api/state').then(function(r){return r.json();}).then(function(s){state=s;paint();});}
function sizeText(b){if(b>1073741824)return (b/1073741824).toFixed(1)+' GB';if(b>1048576)return (b/1048576).toFixed(1)+' MB';if(b>1024)return Math.round(b/1024)+' KB';return b+' B';}
function playMedia(name){
  return fetch('/api/play?name='+encodeURIComponent(name)+'&loop='+(document.getElementById('loop').checked?'1':'0')).then(refreshMedia);
}
function renderMedia(){
  var st=document.getElementById('playstatus');
  var stop=document.getElementById('stopmedia');
  if(media.playing){
    st.textContent=(media.kind==='image'?'showing: ':'playing: ')+media.playing+(media.loop&&media.kind!=='image'?' (loop)':'');
    st.className='pill playing';
    stop.disabled=false;
  }else{
    st.textContent='nothing playing';
    st.className='pill';
    stop.disabled=true;
  }
  var box=document.getElementById('files');
  box.innerHTML='';
  if(!media.files.length){
    box.appendChild(el('div','pill','no files uploaded yet'));
    return;
  }
  media.files.forEach(function(f){
    var row=el('div','frow');
    var nm=el('div','fname',f.name);
    var meta=el('div','fmeta',(f.kind==='audio'?'audio':(f.kind==='image'?'image':'video'))+' - '+sizeText(f.size));
    var b=el('button',null,media.playing===f.name?'Replay':'Play');
    b.onclick=function(){playMedia(f.name);};
    var d=el('button','del','Delete');
    d.onclick=function(){
      if(!confirm('Delete '+f.name+'?')) return;
      fetch('/api/delete?name='+encodeURIComponent(f.name)).then(refreshMedia);
    };
    row.appendChild(nm);row.appendChild(meta);row.appendChild(b);row.appendChild(d);
    box.appendChild(row);
  });
}
function refreshMedia(){
  return fetch('/api/media').then(function(r){return r.json();}).then(function(m){media=m;renderMedia();});
}
function uploadAndPlay(file){
  var loop=document.getElementById('loop').checked?'1':'0';
  var wrap=document.getElementById('progwrap'), bar=document.getElementById('prog');
  wrap.className='progwrap on'; bar.style.width='0%';
  var xhr=new XMLHttpRequest();
  xhr.open('POST','/api/upload?name='+encodeURIComponent(file.name));
  xhr.upload.onprogress=function(e){if(e.lengthComputable)bar.style.width=(e.loaded/e.total*100).toFixed(1)+'%';};
  xhr.onload=function(){
    bar.style.width='100%';
    setTimeout(function(){wrap.className='progwrap';},400);
    if(xhr.status!==200){alert('Upload failed: '+(xhr.responseText||xhr.status));return;}
    fetch('/api/play?name='+encodeURIComponent(file.name)+'&loop='+loop).then(refreshMedia);
  };
  xhr.onerror=function(){wrap.className='progwrap';alert('Upload failed (network).');};
  xhr.send(file);
}
document.getElementById('file').onchange=function(){
  document.getElementById('playfile').disabled=!this.files.length;
};
document.getElementById('playfile').onclick=function(){
  var f=document.getElementById('file').files[0];
  if(f)uploadAndPlay(f);
};
document.getElementById('stopmedia').onclick=function(){fetch('/api/stopmedia').then(refreshMedia);};
document.getElementById('panic-top').onclick=function(){if(confirm('Stop media and keystroke capture, release input, clear remaps, and restore the screen and taskbar?'))fetch('/api/panic',{method:'POST'}).then(refresh);};
document.querySelectorAll('button[data-all]').forEach(function(b){
  b.onclick=function(){fetch('/api/input?k='+encodeURIComponent(b.getAttribute('data-all'))).then(refresh);};
});
document.getElementById('panic-master').onclick=function(){if(confirm('Stop media and keystroke capture, release input, clear remaps, and restore the screen and taskbar?'))fetch('/api/panic',{method:'POST'}).then(refresh);};
function renderSys(){
  var pct=(sys.volume===null)?null:Math.round(sys.volume*100);
  if(pct!==null){var s=document.getElementById('vol');if(document.activeElement!==s)s.value=pct;document.getElementById('volnum').textContent=pct+'%';}
  var mb=document.getElementById('mute');mb.textContent=sys.muted?'Unmute':'Mute';mb.classList.toggle('on',sys.muted);
  document.getElementById('screenoff').disabled=sys.screenOff;
  document.getElementById('screenon').disabled=!sys.screenOff;
}
function refreshSys(){return fetch('/api/sys').then(function(r){return r.json();}).then(function(s){sys=s;renderSys();});}
document.getElementById('vol').oninput=function(){document.getElementById('volnum').textContent=this.value+'%';};
document.getElementById('vol').onchange=function(){fetch('/api/volume?level='+(this.value/100)).then(refreshSys);};
document.getElementById('volup').onclick=function(){fetch('/api/volume?step=up').then(refreshSys);};
document.getElementById('voldown').onclick=function(){fetch('/api/volume?step=down').then(refreshSys);};
document.getElementById('mute').onclick=function(){fetch('/api/volume?mute=1').then(refreshSys);};
document.getElementById('screenoff').onclick=function(){fetch('/api/screen?state=off').then(refreshSys);};
document.getElementById('screenon').onclick=function(){fetch('/api/screen?state=on').then(refreshSys);};
function memText(b){
  if(!b)return '-';
  if(b>1073741824)return (b/1073741824).toFixed(1)+' GB';
  if(b>1048576)return (b/1048576).toFixed(0)+' MB';
  if(b>1024)return Math.round(b/1024)+' KB';
  return b+' B';
}
function killProc(p){
  var tree=document.getElementById('ptree').checked;
  if(!confirm('Terminate '+p.name+' (PID '+p.pid+')'+(tree?' and its child processes':'')+'?'))return;
  fetch('/api/kill?pid='+p.pid+'&tree='+(tree?'1':'0')).then(function(r){return r.json();}).then(function(j){
    if(!j.ok)alert('Could not terminate '+p.name+': '+(j.error||'unknown error'));
    refreshProcs();
  }).catch(function(){alert('Request failed.');});
}
function renderProcs(){
  var q=document.getElementById('psearch').value.trim().toLowerCase();
  var gui=document.getElementById('pgui').checked;
  var list=procs.slice().sort(function(a,b){
    if(a.fg!==b.fg)return a.fg?-1:1;
    if(a.window!==b.window)return a.window?-1:1;
    var an=a.name.toLowerCase(),bn=b.name.toLowerCase();
    if(an!==bn)return an<bn?-1:1;
    return a.pid-b.pid;
  });
  var body=document.getElementById('ptbody');
  var wrap=body.parentNode.parentNode;
  var top=wrap.scrollTop;
  body.innerHTML='';
  var shown=0;
  list.forEach(function(p){
    if(gui&&!p.window)return;
    if(q&&!(p.name.toLowerCase().indexOf(q)>=0||p.title.toLowerCase().indexOf(q)>=0||String(p.pid)===q))return;
    shown++;
    var tr=el('tr'); if(p.fg)tr.className='fg';
    var tdName=el('td');
    tdName.appendChild(el('div','pname',p.name));
    if(p.title)tdName.appendChild(el('div','ptitle',p.title));
    var tdKind=el('td');
    tdKind.appendChild(el('span','badge'+(p.fg?' fg':(p.window?' win':'')),p.fg?'foreground':(p.window?'window':'background')));
    var tdAct=el('td');
    var kb=el('button','pkill','Kill');
    kb.disabled=!!p.protected;
    kb.title=p.protected?'Protected system process':'Terminate PID '+p.pid;
    kb.onclick=function(){killProc(p);};
    tdAct.appendChild(kb);
    tr.appendChild(tdName);
    tr.appendChild(el('td','pnum',String(p.pid)));
    tr.appendChild(el('td','pnum',String(p.session)));
    tr.appendChild(el('td','pnum',memText(p.mem)));
    tr.appendChild(tdKind);
    tr.appendChild(tdAct);
    body.appendChild(tr);
  });
  wrap.scrollTop=top;
  document.getElementById('pcount').textContent=shown+' / '+procs.length+' processes';
}
function refreshProcs(){
  return fetch('/api/procs').then(function(r){return r.json();}).then(function(list){procs=list;renderProcs();}).catch(function(){});
}
document.getElementById('psearch').oninput=renderProcs;
document.getElementById('pgui').onchange=renderProcs;

function showRun(j){
  var box=document.getElementById('runout');
  if(!j.ok){box.textContent='ERROR: '+(j.error||'unknown error');return;}
  var t='';
  if(j.exit!==undefined)t+='exit code: '+j.exit+'\n';
  if(j.pid!==undefined)t+='launched pid '+j.pid+'\n';
  if(j.out)t+=j.out;
  if(j.err)t+=(t?'\n':'')+'[stderr]\n'+j.err;
  box.textContent=t||'(no output)';
}
function runPs(){
  var cmd=document.getElementById('pscmd').value.trim();
  if(!cmd)return;
  var box=document.getElementById('runout');
  box.textContent='running...';
  fetch('/api/run',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({mode:'ps',cmd:cmd})})
    .then(function(r){return r.json();}).then(showRun).catch(function(){box.textContent='request failed';});
}
function launchProg(){
  var prog=document.getElementById('progpath').value.trim();
  var args=document.getElementById('progargs').value;
  if(!prog)return;
  var box=document.getElementById('runout');
  box.textContent='launching...';
  fetch('/api/run',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({mode:'prog',prog:prog,args:args})})
    .then(function(r){return r.json();}).then(showRun).catch(function(){box.textContent='request failed';});
}
document.getElementById('psrun').onclick=runPs;
document.getElementById('proglaunch').onclick=launchProg;
document.getElementById('pscmd').addEventListener('keydown',function(e){
  if(e.key==='Enter'&&(e.ctrlKey||e.metaKey)){e.preventDefault();runPs();}
});
document.getElementById('progpath').addEventListener('keydown',function(e){
  if(e.key==='Enter'&&(e.ctrlKey||e.metaKey)){e.preventDefault();launchProg();}
  if(e.key==='Enter'&&!e.ctrlKey){e.preventDefault();launchProg();}
});
document.addEventListener('keydown',function(e){
  if(e.key==='r'&&(e.ctrlKey||e.metaKey)&&document.getElementById('progpath').value.trim()){
    e.preventDefault();launchProg();
  }
});

function populateRemapKeys(){
  var ks=['A','B','C','D','E','F','G','H','I','J','K','L','M','N','O','P','Q','R','S','T','U','V','W','X','Y','Z',
          '0','1','2','3','4','5','6','7','8','9',
          'Space','Enter','Tab','Esc','Backspace','Up','Down','Left','Right','Shift','Ctrl','Alt',
          'F1','F2','F3','F4','F5','F6','F7','F8','F9','F10','F11','F12'];
  var f=document.getElementById('rkfrom'),t=document.getElementById('rkto');
  ks.forEach(function(k){
    var o1=document.createElement('option');o1.value=k;o1.textContent=k;f.appendChild(o1);
    var o2=document.createElement('option');o2.value=k;o2.textContent=k;t.appendChild(o2);
  });
  f.value='W';t.value='S';
}
function applyRemap(url){
  var box=document.getElementById('remaplist');
  fetch(url).then(function(r){
    if(!r.ok) return r.text().then(function(t){throw new Error('HTTP '+r.status+': '+t);});
    return r.json();
  }).then(renderRemaps).catch(function(e){
    box.innerHTML='<span class=""pill"" style=""color:#ff8b7d"">remap failed: '+e.message+'</span>';
  });
}
function renderRemaps(d){
  var box=document.getElementById('remaplist');
  box.innerHTML='';
  var items=[];
  (d.keys||[]).forEach(function(x){items.push({type:'key',from:x.from,to:x.to});});
  (d.mouse||[]).forEach(function(x){items.push({type:'mouse',from:x.from,to:x.to});});
  if(!items.length){box.innerHTML='<span class=""pill"">no active remaps</span>';return;}
  items.forEach(function(x){
    var row=document.createElement('div');row.className='file';
    var lbl=document.createElement('span');lbl.textContent=(x.type==='mouse'?'Mouse ':'Key ')+x.from+' -> '+x.to;
    var btn=document.createElement('button');btn.textContent='Remove';
    btn.onclick=function(){
      applyRemap('/api/remap?type='+encodeURIComponent(x.type)+'&from='+encodeURIComponent(x.from)+'&to='+encodeURIComponent(x.from));
    };
    row.appendChild(lbl);row.appendChild(btn);box.appendChild(row);
  });
}
function refreshRemaps(){
  fetch('/api/remaps').then(function(r){
    if(!r.ok) throw new Error('HTTP '+r.status);
    return r.json();
  }).then(renderRemaps).catch(function(){});
}
document.getElementById('rkadd').onclick=function(){
  var f=document.getElementById('rkfrom').value,t=document.getElementById('rkto').value;
  applyRemap('/api/remap?type=key&from='+encodeURIComponent(f)+'&to='+encodeURIComponent(t));
};
document.getElementById('rmadd').onclick=function(){
  var f=document.getElementById('rmfrom').value,t=document.getElementById('rmto').value;
  applyRemap('/api/remap?type=mouse&from='+encodeURIComponent(f)+'&to='+encodeURIComponent(t));
};
document.getElementById('rkclear').onclick=function(){
  applyRemap('/api/remapclear');
};

function pushHist(arr,v){
  arr.push((v===null||v===undefined||isNaN(v))?null:Number(v));
  if(arr.length>60)arr.shift();
}
function drawChart(id,arr,maxVal,color){
  var c=document.getElementById(id); if(!c||!c.getContext)return;
  var ctx=c.getContext('2d'),w=c.width,h=c.height;
  ctx.clearRect(0,0,w,h);
  var vals=arr.filter(function(x){return x!==null;});
  if(!vals.length)return;
  var mx=maxVal;
  if(!mx){mx=10; vals.forEach(function(x){if(x>mx)mx=x;}); mx*=1.15;}
  ctx.strokeStyle=color; ctx.lineWidth=1.6; ctx.beginPath();
  var started=false, n=arr.length;
  for(var i=0;i<n;i++){
    if(arr[i]===null){started=false;continue;}
    var x=n<=1?w:i*(w/(n-1));
    var y=h-2-(Math.min(mx,Math.max(0,arr[i]))/mx)*(h-5);
    if(!started){ctx.moveTo(x,y);started=true;}else ctx.lineTo(x,y);
  }
  ctx.stroke();
}
function fmtNet(kbps){
  if(kbps===null||kbps===undefined)return '--';
  if(kbps>=1024)return (kbps/1024).toFixed(1)+' MB/s';
  return Math.round(kbps)+' KB/s';
}
function renderPerf(d){
  if(!d||!d.ready)return;
  var ob=document.getElementById('osdbtn');
  ob.classList.toggle('on',!!d.osd);
  ob.textContent=d.osd?'PC Screen OSD: ON':'PC Screen OSD';

  var src=d.sources||{};
  var sr=document.getElementById('src-rtss');
  sr.textContent='RTSS: '+(src.rtss?'live':'off');
  sr.className='badge '+(src.rtss?'ok':'');
  var sa=document.getElementById('src-ab');
  sa.textContent='Afterburner: '+(src.afterburner?'live':'off');
  sa.className='badge '+(src.afterburner?'ok':'');
  var sn=document.getElementById('src-nv');
  sn.textContent='GPU: '+(src.nvidia?'nvidia-smi':(src.afterburner?'Afterburner':'basic'));
  sn.className='badge '+((src.nvidia||src.afterburner)?'ok':'warn');
  document.getElementById('launch-rtss').style.display=(src.rtssInstalled&&!src.rtss)?'':'none';
  document.getElementById('launch-ab').style.display=(src.afterburnerInstalled&&!src.afterburner)?'':'none';

  var f=d.fps||{};
  document.getElementById('m-fps').textContent=(f.cur!==null&&f.cur!==undefined)?Math.round(f.cur)+' FPS':'--';
  document.getElementById('m-ft').textContent=(f.ft!==null&&f.ft!==undefined)?(f.ft.toFixed(1)+' ms'):'';
  document.getElementById('m-fps-api').textContent=[f.api,f.res].filter(Boolean).join(' ')||'--';
  var fm=[];
  if(f.app)fm.push(f.app);
  var fstats=[];
  if(f.min!==null&&f.min!==undefined)fstats.push('min '+Math.round(f.min));
  if(f.avg!==null&&f.avg!==undefined)fstats.push('avg '+Math.round(f.avg));
  if(f.max!==null&&f.max!==undefined)fstats.push('max '+Math.round(f.max));
  if(f.low1!==null&&f.low1!==undefined)fstats.push('1% '+Math.round(f.low1));
  if(fstats.length)fm.push(fstats.join(' | '));
  document.getElementById('m-fps-meta').textContent=fm.join(' - ')||(src.rtss?'RTSS active (no 3D frame yet)':'Start RTSS for live FPS');
  pushHist(perfHist.fps,f.cur);
  drawChart('c-fps',perfHist.fps,null,'#ff9e44');

  var g=d.gpu||{};
  document.getElementById('m-gpu-name').textContent=(g.name||'--').replace(/^NVIDIA GeForce /i,'');
  document.getElementById('m-gpu-util').textContent=(g.util!==null&&g.util!==undefined)?(Math.round(g.util)+'%'):'--';
  document.getElementById('m-gpu-temp').textContent=(g.temp!==null&&g.temp!==undefined)?(Math.round(g.temp)+'\u00B0C'):'';
  var gm=[];
  if(g.clock!==null&&g.clock!==undefined)gm.push(Math.round(g.clock)+' MHz');
  if(g.vramUsed!==null&&g.vramTotal!==null)gm.push('VRAM '+(g.vramUsed/1024).toFixed(1)+'/'+(g.vramTotal/1024).toFixed(1)+' GB');
  if(g.power!==null&&g.power!==undefined)gm.push(Math.round(g.power)+' W');
  if(g.fan!==null&&g.fan!==undefined)gm.push('Fan '+Math.round(g.fan)+'%');
  document.getElementById('m-gpu-meta').textContent=gm.join(' \u00B7 ')||'--';
  pushHist(perfHist.gpu,g.util);
  drawChart('c-gpu',perfHist.gpu,100,'#64d68a');

  var c=d.cpu||{};
  document.getElementById('m-cpu-name').textContent=(c.name||'CPU').replace(/\(R\)|\(TM\)|CPU.*$/gi,'').trim();
  document.getElementById('m-cpu-util').textContent=(c.util!==null&&c.util!==undefined)?(Math.round(c.util)+'%'):'--';
  document.getElementById('m-cpu-temp').textContent=(c.temp!==null&&c.temp!==undefined)?(Math.round(c.temp)+'\u00B0C'):'';
  var cm=[];
  if(c.clock!==null&&c.clock!==undefined)cm.push(Math.round(c.clock)+' MHz');
  if(c.cores)cm.push(c.cores+'C/'+c.threads+'T');
  if(c.power!==null&&c.power!==undefined)cm.push(c.power.toFixed(0)+' W');
  if(c.temp===null&&src.afterburnerInstalled&&!src.afterburner)cm.push('start Afterburner for temp');
  document.getElementById('m-cpu-meta').textContent=cm.join(' \u00B7 ')||'--';
  pushHist(perfHist.cpu,c.util);
  drawChart('c-cpu',perfHist.cpu,100,'#7cb7ff');

  var r=d.ram||{}, dk=d.disk||{}, nt=d.net||{};
  document.getElementById('m-ram-pct').textContent=(r.pct!==undefined)?(Math.round(r.pct)+'% RAM'):'--';
  document.getElementById('m-ram').textContent=(r.totalMb)?((r.usedMb/1024).toFixed(1)+'/'+(r.totalMb/1024).toFixed(0)+' GB'):'--';
  document.getElementById('m-disk-pct').textContent=(dk.pct!==null&&dk.pct!==undefined)?('Disk '+Math.round(dk.pct)+'%'):'';
  var im=[];
  if(dk.readMb!==null&&dk.writeMb!==null)im.push('R '+dk.readMb.toFixed(1)+' / W '+dk.writeMb.toFixed(1)+' MB/s');
  im.push('Net \u2193'+fmtNet(nt.downKbps)+' \u2191'+fmtNet(nt.upKbps));
  document.getElementById('m-io-meta').textContent=im.join(' \u00B7 ');
  pushHist(perfHist.ram,r.pct);
  drawChart('c-ram',perfHist.ram,100,'#ff6f61');

  var abox=document.getElementById('m-apps');
  abox.innerHTML='';
  (d.apps||[]).forEach(function(a){
    abox.appendChild(el('span','badge win',a.name+(a.api?' ['+a.api+']':'')+': '+Math.round(a.fps)+' FPS ('+a.ft+' ms)'));
  });
  var sbox=document.getElementById('m-sensors');
  sbox.innerHTML='';
  (d.sensors||[]).slice(0,14).forEach(function(s){
    sbox.appendChild(el('span','badge',s.name+': '+s.val+(s.unit?' '+s.unit:'')));
  });
}
function refreshPerf(){
  if(!document.getElementById('monlive').checked)return Promise.resolve();
  return fetch('/api/perf').then(function(r){return r.json();}).then(renderPerf).catch(function(){});
}
document.getElementById('osdbtn').onclick=function(){
  fetch('/api/osd').then(function(r){return r.json();}).then(function(j){
    var ob=document.getElementById('osdbtn');
    ob.classList.toggle('on',!!j.osd);
    ob.textContent=j.osd?'PC Screen OSD: ON':'PC Screen OSD';
  });
};
document.getElementById('monlive').onchange=function(){if(this.checked)refreshPerf();};
document.getElementById('launch-rtss').onclick=function(){fetch('/api/monlaunch?app=rtss').then(function(){setTimeout(refreshPerf,1500);});};
document.getElementById('launch-ab').onclick=function(){fetch('/api/monlaunch?app=afterburner').then(function(){setTimeout(refreshPerf,2000);});};

populateRemapKeys();
build();refresh();refreshMedia();refreshSys();refreshProcs();refreshRemaps();refreshPerf();
setInterval(refresh,600);
setInterval(refreshPerf,1000);
setInterval(refreshMedia,1500);
setInterval(refreshSys,3000);
setInterval(refreshProcs,2000);
setInterval(refreshRemaps,2000);
</script>
</body>
</html>
";
    }

    [DllImport("user32.dll")] static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] static extern void mouse_event(uint dwFlags, int dx, int dy, int dwData, UIntPtr dwExtraInfo);

    static void HandleRcMouse(string path)
    {
        double nx = 0, ny = 0;
        double.TryParse(Query(path, "x"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out nx);
        double.TryParse(Query(path, "y"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ny);
        Rectangle b = SystemInformation.VirtualScreen;
        int sx = b.Left + (int)Math.Round(Math.Max(0, Math.Min(1, nx)) * Math.Max(1, b.Width - 1));
        int sy = b.Top + (int)Math.Round(Math.Max(0, Math.Min(1, ny)) * Math.Max(1, b.Height - 1));
        SetCursorPos(sx, sy);
        string act = Query(path, "act");
        string btn = Query(path, "btn");
        uint downFlag = btn == "right" ? 0x0008u : (btn == "middle" ? 0x0020u : 0x0002u);
        uint upFlag = btn == "right" ? 0x0010u : (btn == "middle" ? 0x0040u : 0x0004u);
        if (act == "down") mouse_event(downFlag, 0, 0, 0, UIntPtr.Zero);
        else if (act == "up") mouse_event(upFlag, 0, 0, 0, UIntPtr.Zero);
        else if (act == "click") { mouse_event(downFlag, 0, 0, 0, UIntPtr.Zero); mouse_event(upFlag, 0, 0, 0, UIntPtr.Zero); }
        else if (act == "dblclick") {
            mouse_event(downFlag, 0, 0, 0, UIntPtr.Zero); mouse_event(upFlag, 0, 0, 0, UIntPtr.Zero);
            mouse_event(downFlag, 0, 0, 0, UIntPtr.Zero); mouse_event(upFlag, 0, 0, 0, UIntPtr.Zero);
        }
        else if (act == "wheel") {
            int delta = 0;
            int.TryParse(Query(path, "delta"), out delta);
            mouse_event(0x0800u, 0, 0, delta, UIntPtr.Zero);
        }
    }

    static void HandleRcKey(string path)
    {
        string text = Query(path, "text");
        if (!string.IsNullOrEmpty(text))
        {
            try { SendKeys.SendWait(text); } catch { }
            return;
        }
        int vk = 0;
        int.TryParse(Query(path, "vk"), out vk);
        if (vk <= 0 || vk > 255) return;
        string act = Query(path, "act");
        if (act == "down") keybd_event((byte)vk, 0, 0, UIntPtr.Zero);
        else if (act == "up") keybd_event((byte)vk, 0, 2, UIntPtr.Zero);
        else { keybd_event((byte)vk, 0, 0, UIntPtr.Zero); keybd_event((byte)vk, 0, 2, UIntPtr.Zero); }
    }
}
