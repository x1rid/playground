using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Native fullscreen media & image player (zero browser).
//   Player.exe "<filePath>" [loop:1|0] [kind:video|audio|image] [fallbackUrl] [profileDir]
//
// Hardened playback:
//   * loops forever (MediaEnded plus a watchdog that catches missed end events)
//   * covers the whole virtual screen, always on top, over the taskbar
//   * refuses Alt+F4 / close / minimize / Escape while running
//   * keeps the display awake and runs at High priority
//   * if the codec cannot be decoded, hands over to the portal's browser page
//
// The close guard is not a prison: the portal's stop / quit, Ctrl+Alt+F12,
// STOP.bat and Restore.exe all kill the process with taskkill /F, which the
// window guard cannot block.
class Program
{
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    const uint ES_CONTINUOUS = 0x80000000;
    const uint ES_SYSTEM_REQUIRED = 0x00000001;
    const uint ES_DISPLAY_REQUIRED = 0x00000002;

    static readonly object logGate = new object();

    static Application app;
    static Window win;
    static MediaElement me;
    static Uri source;
    static string fallbackUrl;
    static string profileDir;
    static bool loop;
    static string kind;
    static bool allowClose;
    static bool playing;
    static int failCount;
    static int stallTicks;
    static int endTicks;
    static DateTime lastForeground = DateTime.Now;
    static TimeSpan lastPos = TimeSpan.MinValue;
    static string logPath;
    static DispatcherTimer tick;

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 0 || !File.Exists(args[0])) return;
        string file = Path.GetFullPath(args[0]);
        loop = args.Length < 2 || args[1] != "0";
        kind = args.Length >= 3 ? args[2].ToLowerInvariant() : "video";
        fallbackUrl = args.Length >= 4 ? args[3] : null;
        profileDir = args.Length >= 5 && args[4].Length > 0
            ? args[4]
            : Path.Combine(Path.GetTempPath(), "Playground-play-fallback");

        try
        {
            logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "player.log");
            Directory.CreateDirectory(Path.GetDirectoryName(logPath));
        }
        catch { }

        Log("start " + file + " loop=" + loop + " kind=" + kind + " fallback=" + (fallbackUrl == null ? "-" : fallbackUrl));

        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High; } catch { }
        SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED);

        try { source = new Uri(file); } catch { Log("bad path"); return; }

        app = new Application();
        app.ShutdownMode = ShutdownMode.OnMainWindowClose;

        win = new Window();
        win.WindowStyle = WindowStyle.None;
        win.ResizeMode = ResizeMode.NoResize;
        win.WindowState = WindowState.Normal;
        win.ShowInTaskbar = false;
        win.Topmost = true;
        win.Background = Brushes.Black;
        win.Cursor = Cursors.None;
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        ApplyFullscreen();

        win.Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
        {
            if (!allowClose)
            {
                e.Cancel = true;
                Log("close attempt blocked");
            }
        };
        win.StateChanged += delegate
        {
            if (win.WindowState == WindowState.Minimized)
            {
                win.WindowState = WindowState.Normal;
                ApplyFullscreen();
            }
        };
        win.PreviewKeyDown += SwallowKey;
        win.PreviewKeyUp += SwallowKey;
        win.Loaded += delegate
        {
            try { win.Activate(); win.Focus(); } catch { }
            if (me != null) Play();
        };
        win.Deactivated += delegate { if (!OverlayActive()) win.Topmost = true; };

        if (kind == "image") BuildImage(file);
        else BuildMedia(file);

        tick = new DispatcherTimer();
        tick.Interval = TimeSpan.FromMilliseconds(300);
        tick.Tick += delegate { Guard(); };
        tick.Start();

        app.Run(win);
    }

    static void SwallowKey(object sender, KeyEventArgs e)
    {
        e.Handled = true;
    }

    static void ApplyFullscreen()
    {
        double l = SystemParameters.VirtualScreenLeft;
        double t = SystemParameters.VirtualScreenTop;
        double w = SystemParameters.VirtualScreenWidth;
        double h = SystemParameters.VirtualScreenHeight;
        if (w <= 0 || h <= 0)
        {
            l = 0; t = 0;
            w = SystemParameters.PrimaryScreenWidth;
            h = SystemParameters.PrimaryScreenHeight;
        }
        win.Left = l;
        win.Top = t;
        win.Width = w;
        win.Height = h;
        win.Topmost = true;
    }

    static void BuildImage(string file)
    {
        var img = new Image();
        img.Stretch = Stretch.Uniform;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = source;
            bmp.EndInit();
            img.Source = bmp;
            Log("image loaded");
        }
        catch (Exception e)
        {
            Log("image load failed: " + e.Message);
            Fallback(e.Message);
            return;
        }
        win.Content = img;
    }

    static void BuildMedia(string file)
    {
        var grid = new Grid();
        grid.Background = Brushes.Black;

        me = new MediaElement();
        me.LoadedBehavior = MediaState.Manual;
        me.UnloadedBehavior = MediaState.Manual;
        me.Stretch = Stretch.Uniform;
        me.Source = source;

        me.MediaOpened += delegate
        {
            failCount = 0;
            playing = true;
            try
            {
                if (loop && me.NaturalDuration.HasTimeSpan &&
                    me.Position >= me.NaturalDuration.TimeSpan - TimeSpan.FromMilliseconds(300))
                    Restart("opened at end");
            }
            catch { }
            Log("media opened " + (me.NaturalDuration.HasTimeSpan ? me.NaturalDuration.TimeSpan.ToString() : "duration=?"));
        };
        me.MediaEnded += delegate
        {
            playing = false;
            if (loop) Restart("ended");
            else Log("media ended");
        };
        me.MediaFailed += delegate(object s, ExceptionRoutedEventArgs e)
        {
            playing = false;
            failCount++;
            string why = (e != null && e.ErrorException != null) ? e.ErrorException.Message : "unknown";
            Log("media failed (" + failCount + "): " + why);
            if (failCount >= 3) Fallback(why);
            else ScheduleReopen();
        };
        grid.Children.Add(me);

        if (kind == "audio")
        {
            var lbl = new TextBlock();
            lbl.Text = Path.GetFileName(file);
            lbl.Foreground = new SolidColorBrush(Color.FromRgb(207, 214, 230));
            lbl.FontFamily = new FontFamily("Segoe UI");
            lbl.FontSize = 24;
            lbl.FontWeight = FontWeights.SemiBold;
            lbl.HorizontalAlignment = HorizontalAlignment.Center;
            lbl.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(lbl);
        }

        win.Content = grid;
    }

    static void Play()
    {
        if (me == null) return;
        try { me.Play(); playing = true; }
        catch (Exception e) { Log("play error: " + e.Message); }
    }

    static void Restart(string why)
    {
        if (me == null || !loop) return;
        try
        {
            // Rewind and keep the same clock. Stop() tears the clock down, which
            // makes the following Position assignment throw and drops playback
            // into a 1.5 s black reopen on every loop.
            me.Position = TimeSpan.Zero;
            me.Play();
            playing = true;
            lastPos = TimeSpan.Zero;
            stallTicks = 0;
            endTicks = 0;
            Log("loop restart (" + why + ")");
        }
        catch (Exception e)
        {
            Log("loop rewind failed: " + e.Message + "; reloading source");
            try
            {
                me.Source = null;
                me.Source = source;
                me.Play();
                playing = true;
                lastPos = TimeSpan.MinValue;
                stallTicks = 0;
                endTicks = 0;
                Log("loop reloaded source");
            }
            catch (Exception e2)
            {
                Log("loop reload failed: " + e2.Message);
                ScheduleReopen();
            }
        }
    }

    static void ScheduleReopen()
    {
        var one = new DispatcherTimer();
        one.Interval = TimeSpan.FromSeconds(1.5);
        one.Tick += delegate(object s, EventArgs e)
        {
            one.Stop();
            Reopen();
        };
        one.Start();
    }

    static void Reopen()
    {
        if (me == null) return;
        try
        {
            me.Stop();
            me.Source = null;
            me.Source = source;
            me.Play();
            playing = true;
            lastPos = TimeSpan.MinValue;
            Log("media reopened");
        }
        catch (Exception e)
        {
            Log("reopen failed: " + e.Message);
        }
    }

    static void Guard()
    {
        if (win == null) return;

        bool overlay = OverlayActive();

        if (win.WindowState == WindowState.Minimized)
        {
            win.WindowState = WindowState.Normal;
            ApplyFullscreen();
        }
        // While an overlay is on screen let it own the top of the z-order. We
        // stay topmost (so the playground still covers other apps) but stop stepping
        // in front of it and stop stealing the foreground back.
        if (!overlay && !win.Topmost) win.Topmost = true;

        if (Math.Abs(win.Left - SystemParameters.VirtualScreenLeft) > 1 ||
            Math.Abs(win.Top - SystemParameters.VirtualScreenTop) > 1 ||
            Math.Abs(win.Width - SystemParameters.VirtualScreenWidth) > 1 ||
            Math.Abs(win.Height - SystemParameters.VirtualScreenHeight) > 1)
            ApplyFullscreen();

        // Stay in front. Only re-grab after a short grace so UAC / secure
        // desktop can still come up, and never while an overlay is showing.
        if (!overlay)
        {
            if (win.IsActive) lastForeground = DateTime.Now;
            else if ((DateTime.Now - lastForeground).TotalSeconds >= 2.5)
            {
                lastForeground = DateTime.Now;
                try
                {
                    var h = new System.Windows.Interop.WindowInteropHelper(win).Handle;
                    if (h != IntPtr.Zero) SetForegroundWindow(h);
                }
                catch { }
            }
        }

        TickMedia();
    }

    static bool OverlayActive()
    {
        try
        {
            using (Mutex m = Mutex.OpenExisting("Playground_Overlay_Active")) { return true; }
        }
        catch (WaitHandleCannotBeOpenedException) { return false; }
        catch { return false; }
    }

    static void TickMedia()
    {
        if (me == null) return;
        TimeSpan pos;
        try { pos = me.Position; } catch { return; }

        if (!me.NaturalDuration.HasTimeSpan) { lastPos = pos; return; }
        TimeSpan dur = me.NaturalDuration.TimeSpan;
        if (dur <= TimeSpan.Zero) { lastPos = pos; return; }

        if (pos >= dur - TimeSpan.FromMilliseconds(250))
        {
            // Let MediaEnded drive the loop so the clip plays to the end. Only
            // if the end event never arrives (some codecs/streams) do we rewind
            // ourselves, after the position has been pinned at the end a while.
            if (!loop) { lastPos = pos; return; }
            endTicks++;
            if (endTicks >= 3)
            {
                endTicks = 0;
                Restart("end watchdog");
            }
            lastPos = pos;
            return;
        }
        endTicks = 0;

        if (pos == lastPos)
        {
            if (!playing) { lastPos = pos; return; }
            stallTicks++;
            if (stallTicks >= 10)
            {
                stallTicks = 0;
                Log("playback stalled at " + pos + "; resuming");
                Play();
            }
        }
        else stallTicks = 0;

        lastPos = pos;
    }

    static void Fallback(string why)
    {
        Log("falling back to browser (" + why + ")");
        string exe = FindBrowser();
        if (exe == null || string.IsNullOrEmpty(fallbackUrl))
        {
            ScheduleReopen();
            return;
        }
        try { Directory.CreateDirectory(profileDir); } catch { }
        var psi = new ProcessStartInfo(exe);
        psi.UseShellExecute = false;
        psi.Arguments = "--app=\"" + fallbackUrl + "\" --start-fullscreen" +
            " --user-data-dir=\"" + profileDir + "\"" +
            " --no-first-run --no-default-browser-check --disable-session-crashed-bubble" +
            " --autoplay-policy=no-user-gesture-required --disable-pinch" +
            " --overscroll-history-navigation=0 --disable-features=Translate";
        try
        {
            Process.Start(psi);
            Log("browser fallback started");
        }
        catch (Exception e)
        {
            Log("fallback failed: " + e.Message);
            ScheduleReopen();
            return;
        }
        CloseForReal();
    }

    static string FindBrowser()
    {
        string[] paths = {
            @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
            @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
            @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe"
        };
        foreach (string p in paths) if (File.Exists(p)) return p;
        return null;
    }

    static void CloseForReal()
    {
        allowClose = true;
        try { if (tick != null) tick.Stop(); } catch { }
        try { win.Close(); } catch { }
        try { app.Shutdown(); } catch { }
    }

    static void Log(string msg)
    {
        if (string.IsNullOrEmpty(logPath)) return;
        try
        {
            lock (logGate)
            {
                var fi = new FileInfo(logPath);
                if (fi.Exists && fi.Length > 2 * 1024 * 1024) fi.Delete();
                File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + msg + Environment.NewLine);
            }
        }
        catch { }
    }
}
