using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Blocks keyboard and/or mouse for N seconds (default 10, capped at 30), then releases.
// Usage: InputLock.exe [seconds] [both|keyboard|mouse]
// Ctrl+Alt+Del is a secure attention sequence and cannot be blocked; that is the
// guaranteed way out if anything ever goes wrong.
class Program
{
    const int WH_KEYBOARD_LL = 13;
    const int WH_MOUSE_LL = 14;

    delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool BlockInput(bool fBlockIt);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
    static extern IntPtr GetModuleHandle(string lpModuleName);

    static IntPtr kbHook, msHook;
    static LowLevelProc kbProc, msProc;
    static string logPath;
    static bool released = false;

    [STAThread]
    static void Main(string[] args)
    {
        int seconds = 10;
        if (args.Length > 0) int.TryParse(args[0], out seconds);
        if (seconds < 1) seconds = 1;
        if (seconds > 30) seconds = 30;

        string mode = "both";
        if (args.Length > 1 && !string.IsNullOrWhiteSpace(args[1]))
        {
            string m = args[1].Trim().ToLowerInvariant();
            if (m == "keyboard" || m == "mouse" || m == "both") mode = m;
        }

        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        logPath = Path.Combine(baseDir, "logs", "inputlock.log");
        Directory.CreateDirectory(Path.GetDirectoryName(logPath));

        if (mode != "mouse")
        {
            kbProc = KbHook;
            kbHook = SetWindowsHookEx(WH_KEYBOARD_LL, kbProc, GetModuleHandle(null), 0);
        }
        if (mode != "keyboard")
        {
            msProc = MsHook;
            msHook = SetWindowsHookEx(WH_MOUSE_LL, msProc, GetModuleHandle(null), 0);
        }

        bool blocked = mode == "both" ? BlockInput(true) : false;
        int err = mode == "both" ? Marshal.GetLastWin32Error() : 0;
        Log(string.Format("{0} START {1}s mode={2} keyboardHook={3} mouseHook={4} blockInput={5} err={6}",
            Stamp(), seconds, mode, kbHook != IntPtr.Zero, msHook != IntPtr.Zero, blocked, err));

        var form = new Form();
        form.FormBorderStyle = FormBorderStyle.None;
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new System.Drawing.Point(-4000, -4000);
        form.Size = new System.Drawing.Size(1, 1);
        form.Opacity = 0;

        int elapsed = 0;
        var timer = new Timer();
        timer.Interval = 1000;
        timer.Tick += delegate
        {
            elapsed++;
            if (elapsed >= seconds) { timer.Stop(); Release(); form.Close(); }
        };
        form.Shown += delegate { timer.Start(); };

        Application.Run(form);
        Release();
    }

    static IntPtr KbHook(int nCode, IntPtr wParam, IntPtr lParam) { return (IntPtr)1; }
    static IntPtr MsHook(int nCode, IntPtr wParam, IntPtr lParam) { return (IntPtr)1; }

    static void Release()
    {
        if (released) return;
        released = true;
        try { BlockInput(false); } catch { }
        if (kbHook != IntPtr.Zero) { UnhookWindowsHookEx(kbHook); kbHook = IntPtr.Zero; }
        if (msHook != IntPtr.Zero) { UnhookWindowsHookEx(msHook); msHook = IntPtr.Zero; }
        Log(Stamp() + " RELEASE");
    }

    static string Stamp() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); }
    static void Log(string s) { try { File.AppendAllText(logPath, s + Environment.NewLine); } catch { } }
}
