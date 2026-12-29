using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Blocks specific keys for N seconds, then releases.
//   KeyBlock.exe W 30
//   KeyBlock.exe W,A,S,D 10
// Hooks are removed when this process exits, so a kill always restores the keys.
class Program
{
    const int WH_KEYBOARD_LL = 13;
    delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
    static extern IntPtr GetModuleHandle(string lpModuleName);

    [StructLayout(LayoutKind.Sequential)]
    struct KBDLLHOOKSTRUCT
    {
        public int vkCode; public int scanCode; public int flags; public int time; public IntPtr dwExtraInfo;
    }

    static IntPtr hook;
    static LowLevelProc proc;
    static HashSet<int> block;
    static string logPath;

    [STAThread]
    static void Main(string[] args)
    {
        string keys = args.Length > 0 ? args[0] : "W";
        int seconds = 30;
        if (args.Length > 1) int.TryParse(args[1], out seconds);
        if (seconds < 1) seconds = 1;
        if (seconds > 300) seconds = 300;

        block = new HashSet<int>(ParseKeys(keys));
        if (block.Count == 0) return;

        logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "keyblock.log");
        Directory.CreateDirectory(Path.GetDirectoryName(logPath));

        proc = Hook;
        hook = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(null), 0);
        Log(Stamp() + " START keys=" + keys + " seconds=" + seconds + " hook=" + (hook != IntPtr.Zero));

        var form = new Form();
        form.FormBorderStyle = FormBorderStyle.None;
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new System.Drawing.Point(-4000, -4000);
        form.Size = new System.Drawing.Size(1, 1);
        form.Opacity = 0;

        int left = seconds;
        var timer = new Timer();
        timer.Interval = 1000;
        timer.Tick += delegate
        {
            left--;
            if (left <= 0) { timer.Stop(); Release(); form.Close(); }
        };
        form.Shown += delegate { timer.Start(); };
        Application.Run(form);
        Release();
    }

    static IntPtr Hook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
            if (block.Contains(k.vkCode)) return (IntPtr)1;   // swallow
        }
        return CallNextHookEx(hook, nCode, wParam, lParam);
    }

    static void Release()
    {
        if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; Log(Stamp() + " RELEASE"); }
    }

    static IEnumerable<int> ParseKeys(string s)
    {
        var list = new List<int>();
        foreach (var raw in s.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            int vk = ToVk(raw.Trim().ToUpperInvariant());
            if (vk > 0) list.Add(vk);
        }
        return list;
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
        }
        return 0;
    }

    static string Stamp() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); }
    static void Log(string s) { try { File.AppendAllText(logPath, s + Environment.NewLine); } catch { } }
}
