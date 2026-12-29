using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

// Guard process. Restores the machine at the manifest deadline, or immediately if
// the engine dies without finishing. Manifest is key=value lines, rewritten by the
// engine (atomic replace) as the show progresses.
//
//   Restore.exe <manifest>        watchdog
//   Restore.exe <manifest> -now   restore immediately
class Program
{
    static string logPath;

    static void Main(string[] args)
    {
        if (args.Length >= 1 && args[0] == "-getvol")
        {
            Console.WriteLine(Audio.GetVolume().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
            return;
        }
        if (args.Length >= 2 && args[0] == "-setvol")
        {
            float f;
            if (float.TryParse(args[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f))
                Audio.SetVolume(f);
            return;
        }
        if (args.Length == 1 && args[0] == "-now")
        {
            // No manifest: best-effort blanket restore.
            KillByName("InputLock");
            KillByName("Overlay");
            RestoreRemapBackup();
            ShowTaskbar();
            return;
        }
        if (args.Length == 1 && args[0] == "-restore-remap")
        {
            RestoreRemapBackup();
            return;
        }
        if (args.Length < 1) return;

        string manifest = args[0];
        bool now = Array.IndexOf(args, "-now") >= 0;
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        logPath = Path.Combine(baseDir, "logs", "restore.log");
        Directory.CreateDirectory(Path.GetDirectoryName(logPath));

        if (now) { Restore(Parse(manifest)); Log("RESTORE (manual)"); return; }

        while (true)
        {
            var m = Parse(manifest);
            if (m.ContainsKey("done") && m["done"] == "1") { Log("engine finished; nothing to do"); return; }
            bool expired = true;
            DateTime deadline;
            if (m.ContainsKey("deadline") &&
                DateTime.TryParse(m["deadline"], null, System.Globalization.DateTimeStyles.RoundtripKind, out deadline))
                expired = DateTime.Now >= deadline;
            if (expired) { Restore(m); Log("RESTORE at deadline"); return; }

            if (m.ContainsKey("engine_pid"))
            {
                int pid;
                if (int.TryParse(m["engine_pid"], out pid) && !Alive(pid))
                {
                    Restore(m);
                    Log("RESTORE engine died early");
                    return;
                }
            }
            Thread.Sleep(400);
        }
    }

    static Dictionary<string, string> Parse(string path)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var line in File.ReadAllLines(path))
            {
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                string k = line.Substring(0, i).Trim();
                string v = line.Substring(i + 1).Trim();
                if (k.Equals("kill_pid", StringComparison.OrdinalIgnoreCase) ||
                    k.Equals("kill_cmdline", StringComparison.OrdinalIgnoreCase) ||
                    k.Equals("kill_image", StringComparison.OrdinalIgnoreCase))
                {
                    string cnt = k + "_n";
                    int n = d.ContainsKey(cnt) ? int.Parse(d[cnt]) : 0;
                    d[cnt] = (n + 1).ToString();
                    d[k + n] = v;
                }
                else d[k] = v;
            }
        }
        catch { }
        return d;
    }

    static void Restore(Dictionary<string, string> m)
    {
        // 1. Kill anything the engine started.
        for (int i = 0; m.ContainsKey("kill_cmdline_n") && i < int.Parse(m["kill_cmdline_n"]); i++)
            KillByCommandLine(m["kill_cmdline" + i]);
        for (int i = 0; m.ContainsKey("kill_pid_n") && i < int.Parse(m["kill_pid_n"]); i++)
        {
            int pid; if (int.TryParse(m["kill_pid" + i], out pid)) KillPid(pid);
        }
        for (int i = 0; m.ContainsKey("kill_image_n") && i < int.Parse(m["kill_image_n"]); i++)
            KillByName(m["kill_image" + i]);

        // 2. Audio.
        string vol;
        if (m.TryGetValue("volume", out vol)) { float f; if (float.TryParse(vol, out f)) Audio.SetVolume(f); }

        // 3. Mouse buttons.
        if (m.ContainsKey("swap_back")) SwapMouseButton(false);

        if (m.ContainsKey("mouse_swap_back")) RestoreRemapBackup();

        // 4. Taskbar.
        if (m.ContainsKey("taskbar_show")) ShowTaskbar();

        // 5. Cursor back on.
        try { System.Windows.Forms.Cursor.Show(); } catch { }
    }

    static bool Alive(int pid)
    {
        try { return !Process.GetProcessById(pid).HasExited; } catch { return false; }
    }

    static void KillPid(int pid)
    {
        try { var p = Process.GetProcessById(pid); p.Kill(); Log("killed pid " + pid); } catch { }
    }

    static void KillByName(string name)
    {
        try
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                try { p.Kill(); Log("killed image " + name + " pid " + p.Id); } catch { }
            }
        }
        catch { }
    }

    static void KillByCommandLine(string token)
    {
        try
        {
            using (var s = new ManagementObjectSearcher(
                "SELECT ProcessId, CommandLine FROM Win32_Process WHERE CommandLine LIKE '%" + token.Replace("'", "") + "%'"))
            {
                foreach (ManagementObject o in s.Get())
                {
                    try { KillPid(Convert.ToInt32(o["ProcessId"])); } catch { }
                }
            }
        }
        catch { }
    }

    [DllImport("user32.dll")] static extern bool SwapMouseButton(bool fSwap);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern IntPtr FindWindow(string cls, string win);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    static void ShowTaskbar()
    {
        IntPtr h = FindWindow("Shell_TrayWnd", null);
        if (h != IntPtr.Zero) ShowWindow(h, 5);
    }

    static void RestoreRemapBackup()
    {
        string backup = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "remap-backup.txt");
        try
        {
            if (!File.Exists(backup)) return;
            string[] lines = File.ReadAllLines(backup);
            bool mouseSwapped = lines.Length > 0 && lines[0] == "mouse=1";
            SwapMouseButton(mouseSwapped);
            File.Delete(backup);
        }
        catch { }
    }

    static void Log(string s)
    {
        try { File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + s + Environment.NewLine); } catch { }
    }
}

// Minimal Windows Core Audio volume control.
static class Audio
{
    enum EDataFlow { eRender = 0, eCapture, eAll }
    enum ERole { eConsole = 0, eMultimedia, eCommunications }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int NotImpl1();
        int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppDevice);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr pNotify);
        int UnregisterControlChangeNotify(IntPtr pNotify);
        int GetChannelCount(out uint pnChannelCount);
        int SetMasterVolumeLevel(float fLevelDB, Guid pguidEventContext);
        int SetMasterVolumeLevelScalar(float fLevel, Guid pguidEventContext);
        int GetMasterVolumeLevel(out float pfLevelDB);
        int GetMasterVolumeLevelScalar(out float pfLevel);
    }

    static IAudioEndpointVolume Endpoint()
    {
        var enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
        IMMDevice dev;
        enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out dev);
        Guid iid = typeof(IAudioEndpointVolume).GUID;
        object o;
        dev.Activate(ref iid, 23, IntPtr.Zero, out o);
        return (IAudioEndpointVolume)o;
    }

    public static void SetVolume(float level)
    {
        try
        {
            if (level < 0) level = 0; if (level > 1) level = 1;
            Endpoint().SetMasterVolumeLevelScalar(level, Guid.Empty);
        }
        catch { }
    }

    public static float GetVolume()
    {
        try { float f; Endpoint().GetMasterVolumeLevelScalar(out f); return f; }
        catch { return -1f; }
    }
}
