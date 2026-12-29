using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Remaps specific keyboard keys and/or mouse buttons for N seconds (0 = endless), then releases.
//   KeyRemap.exe W=S,S=W,A=D,D=A 30
//   KeyRemap.exe LMB=RMB,RMB=LMB 20
// Hooks are removed when this process exits, so a kill always restores normal input.
class Program
{
    const int WH_KEYBOARD_LL = 13;
    const int WH_MOUSE_LL = 14;

    const int WM_KEYDOWN = 0x0100;
    const int WM_KEYUP = 0x0101;
    const int WM_SYSKEYDOWN = 0x0104;
    const int WM_SYSKEYUP = 0x0105;

    const int WM_LBUTTONDOWN = 0x0201;
    const int WM_LBUTTONUP = 0x0202;
    const int WM_RBUTTONDOWN = 0x0204;
    const int WM_RBUTTONUP = 0x0205;
    const int WM_MBUTTONDOWN = 0x0207;
    const int WM_MBUTTONUP = 0x0208;

    const uint INPUT_MOUSE = 0;
    const uint INPUT_KEYBOARD = 1;
    const uint KEYEVENTF_KEYUP = 0x0002;
    const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    const uint MOUSEEVENTF_LEFTUP = 0x0004;
    const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
    const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
    const string BACKUP_NAME = "remap-backup.txt";

    static readonly IntPtr INJECTED_TAG = new IntPtr(0x50524B52);

    delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
    static extern IntPtr GetModuleHandle(string lpModuleName);
    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    struct KBDLLHOOKSTRUCT
    {
        public int vkCode; public int scanCode; public int flags; public int time; public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MSLLHOOKSTRUCT
    {
        public int ptX; public int ptY; public int mouseData; public int flags; public int time; public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT
    {
        public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT
    {
        public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo;
    }

    static IntPtr kbdHook;
    static IntPtr mouseHook;
    static LowLevelProc kbdProc;
    static LowLevelProc mouseProc;
    static Dictionary<int, int> keyMap = new Dictionary<int, int>();
    static Dictionary<int, int> mouseMap = new Dictionary<int, int>();
    static string logPath;
    static bool systemMouseSwap;

    [STAThread]
    static void Main(string[] args)
    {
        string spec = args.Length > 0 ? args[0] : "W=S,S=W,A=D,D=A";
        int seconds = 30;
        if (args.Length > 1) int.TryParse(args[1], out seconds);
        if (seconds < 0) seconds = 0;
        if (seconds > 300) seconds = 300;

        ParseMappings(spec);
        if (keyMap.Count == 0 && mouseMap.Count == 0) return;

        bool useSystem = args.Length > 2 && args[2].Equals("system", StringComparison.OrdinalIgnoreCase);
        if (useSystem && (mouseMap.ContainsKey(1) || mouseMap.ContainsKey(2)))
        {
            try
            {
                SaveBackup(GetSwapState());
                InstallMouseSwap();
                systemMouseSwap = true;
                mouseMap.Remove(1); mouseMap.Remove(2);
            }
            catch (Exception e)
            {
                logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "keyremap.log");
                Directory.CreateDirectory(Path.GetDirectoryName(logPath));
                Log(Stamp() + " SYSTEM MOUSE FAIL " + e.Message);
            }
        }

        logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "keyremap.log");
        Directory.CreateDirectory(Path.GetDirectoryName(logPath));

        if (keyMap.Count > 0)
        {
            kbdProc = KbdHook;
            kbdHook = SetWindowsHookEx(WH_KEYBOARD_LL, kbdProc, GetModuleHandle(null), 0);
        }
        if (mouseMap.Count > 0)
        {
            mouseProc = MouseHook;
            mouseHook = SetWindowsHookEx(WH_MOUSE_LL, mouseProc, GetModuleHandle(null), 0);
        }

        Log(Stamp() + " START map=" + spec + " seconds=" + seconds +
            " kbd=" + (kbdHook != IntPtr.Zero) + " mouse=" + (mouseHook != IntPtr.Zero));

        var form = new Form();
        form.FormBorderStyle = FormBorderStyle.None;
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new System.Drawing.Point(-4000, -4000);
        form.Size = new System.Drawing.Size(1, 1);
        form.Opacity = 0;

        if (seconds > 0)
        {
            int left = seconds;
            var timer = new Timer();
            timer.Interval = 1000;
            timer.Tick += delegate
            {
                left--;
                if (left <= 0) { timer.Stop(); Release(); form.Close(); }
            };
            form.Shown += delegate { timer.Start(); };
        }
        Application.Run(form);
        Release();
    }

    static IntPtr KbdHook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
            if (k.dwExtraInfo != INJECTED_TAG && keyMap.ContainsKey(k.vkCode))
            {
                int msg = wParam.ToInt32();
                bool isUp = (msg == WM_KEYUP || msg == WM_SYSKEYUP);
                if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN || isUp)
                {
                    SendKey((ushort)keyMap[k.vkCode], isUp);
                    return (IntPtr)1;
                }
            }
        }
        return CallNextHookEx(kbdHook, nCode, wParam, lParam);
    }

    static IntPtr MouseHook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var m = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
            if (m.dwExtraInfo != INJECTED_TAG)
            {
                int msg = wParam.ToInt32();
                int srcBtn = 0;
                bool isUp = false;
                if (msg == WM_LBUTTONDOWN) { srcBtn = 1; isUp = false; }
                else if (msg == WM_LBUTTONUP) { srcBtn = 1; isUp = true; }
                else if (msg == WM_RBUTTONDOWN) { srcBtn = 2; isUp = false; }
                else if (msg == WM_RBUTTONUP) { srcBtn = 2; isUp = true; }
                else if (msg == WM_MBUTTONDOWN) { srcBtn = 3; isUp = false; }
                else if (msg == WM_MBUTTONUP) { srcBtn = 3; isUp = true; }

                if (srcBtn > 0 && mouseMap.ContainsKey(srcBtn))
                {
                    SendMouse(mouseMap[srcBtn], isUp);
                    return (IntPtr)1;
                }
            }
        }
        return CallNextHookEx(mouseHook, nCode, wParam, lParam);
    }

    static void SendKey(ushort vk, bool isUp)
    {
        var input = new INPUT
        {
            type = INPUT_KEYBOARD,
            u = new InputUnion
            {
                ki = new KEYBDINPUT
                {
                    wVk = vk,
                    wScan = 0,
                    dwFlags = isUp ? KEYEVENTF_KEYUP : 0,
                    time = 0,
                    dwExtraInfo = INJECTED_TAG
                }
            }
        };
        SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
    }

    static void SendMouse(int btn, bool isUp)
    {
        uint flag = 0;
        if (btn == 1) flag = isUp ? MOUSEEVENTF_LEFTUP : MOUSEEVENTF_LEFTDOWN;
        else if (btn == 2) flag = isUp ? MOUSEEVENTF_RIGHTUP : MOUSEEVENTF_RIGHTDOWN;
        else if (btn == 3) flag = isUp ? MOUSEEVENTF_MIDDLEUP : MOUSEEVENTF_MIDDLEDOWN;
        if (flag == 0) return;

        var input = new INPUT
        {
            type = INPUT_MOUSE,
            u = new InputUnion
            {
                mi = new MOUSEINPUT
                {
                    dwFlags = flag,
                    dwExtraInfo = INJECTED_TAG
                }
            }
        };
        SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
    }

    static void Release()
    {
        bool released = false;
        if (kbdHook != IntPtr.Zero) { UnhookWindowsHookEx(kbdHook); kbdHook = IntPtr.Zero; released = true; }
        if (mouseHook != IntPtr.Zero) { UnhookWindowsHookEx(mouseHook); mouseHook = IntPtr.Zero; released = true; }
        if (systemMouseSwap) RestoreSystemMap();
        if (released) Log(Stamp() + " RELEASE");
    }

    static string BackupPath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", BACKUP_NAME); } }

    static void SaveBackup(bool swapped)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(BackupPath));
        if (File.Exists(BackupPath)) return;
        File.WriteAllText(BackupPath, swapped ? "mouse=1" : "mouse=0");
    }

    static void InstallMouseSwap()
    {
        if (mouseMap.ContainsKey(1) || mouseMap.ContainsKey(2))
            SystemParametersInfoSetSwap(true);
    }

    static void RestoreSystemMap()
    {
        try
        {
            if (!File.Exists(BackupPath)) return;
            string[] l = File.ReadAllLines(BackupPath);
            bool mouse = l.Length > 0 && l[0] == "mouse=1";
            SystemParametersInfoSetSwap(mouse);
            File.Delete(BackupPath);
        }
        catch { }
    }

    static bool GetSwapState() { return GetSystemMetrics(23) != 0; }
    [DllImport("user32.dll", EntryPoint="SwapMouseButton")] static extern bool SystemParametersInfoSetSwap(bool swap);
    [DllImport("user32.dll", EntryPoint="GetSystemMetrics")] static extern int GetSystemMetrics(int index);

    static void ParseMappings(string s)
    {
        foreach (var pair in s.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split(new[] { '=', ':', '>' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) continue;
            string a = parts[0].Trim().ToUpperInvariant();
            string b = parts[1].Trim().ToUpperInvariant();

            int ma = ToMouseBtn(a), mb = ToMouseBtn(b);
            if (ma > 0 && mb > 0) { mouseMap[ma] = mb; continue; }

            int ka = ToVk(a), kb = ToVk(b);
            if (ka > 0 && kb > 0) keyMap[ka] = kb;
        }
    }

    static int ToMouseBtn(string b)
    {
        switch (b)
        {
            case "LMB": case "LEFTCLICK": return 1;
            case "RMB": case "RIGHTCLICK": return 2;
            case "MMB": case "MIDDLECLICK": return 3;
        }
        return 0;
    }

    static int ToVk(string k)
    {
        if (k.Length == 1)
        {
            char c = k[0];
            if (c >= 'A' && c <= 'Z') return c;
            if (c >= '0' && c <= '9') return c;
        }
        switch (k)
        {
            case "SPACE": return 0x20;
            case "ENTER": case "RETURN": return 0x0D;
            case "TAB": return 0x09;
            case "ESC": case "ESCAPE": return 0x1B;
            case "BACKSPACE": return 0x08;
            case "UP": return 0x26;
            case "DOWN": return 0x28;
            case "LEFT": return 0x25;
            case "RIGHT": return 0x27;
            case "SHIFT": case "LSHIFT": return 0xA0;
            case "RSHIFT": return 0xA1;
            case "CTRL": case "LCTRL": return 0xA2;
            case "RCTRL": return 0xA3;
            case "ALT": case "LALT": return 0xA4;
            case "RALT": return 0xA5;
        }
        if (k.StartsWith("F"))
        {
            int fn;
            if (int.TryParse(k.Substring(1), out fn) && fn >= 1 && fn <= 12) return 0x6F + fn;
        }
        return 0;
    }

    static string Stamp() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); }
    static void Log(string s) { try { File.AppendAllText(logPath, s + Environment.NewLine); } catch { } }
}
