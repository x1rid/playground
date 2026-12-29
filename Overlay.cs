using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Fullscreen/corner text overlays.
//   Overlay.exe -mode reveal    -text "YOU'VE BEEN RICKROLLED" -seconds 5
//   Overlay.exe -mode countdown -seconds 14
//
// The overlay is regularly re-raised into the topmost band (without stealing
// keyboard focus) and holds a named mutex while it runs. Player.exe sees that
// mutex and stops re-grabbing the foreground, so the overlay is never pushed
// behind the fullscreen video. The mutex is released automatically if this
// process dies, so the player recovers on its own.
class Program
{
    const string OverlayMutexName = "Playground_Overlay_Active";

    const uint SWP_NOSIZE = 0x0001;
    const uint SWP_NOMOVE = 0x0002;
    const uint SWP_NOACTIVATE = 0x0010;
    const uint SWP_NOOWNERZORDER = 0x0200;
    static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    static Mutex overlayMutex;

    [STAThread]
    static void Main(string[] args)
    {
        string mode = Get(args, "-mode", "reveal");
        string text = Get(args, "-text", "");
        int seconds = int.Parse(Get(args, "-seconds", "5"));
        if (seconds < 1) seconds = 1;

        // Held for the lifetime of this overlay so Player.exe knows to yield
        // the foreground. Not owned, just an open handle: the object vanishes
        // when the last overlay process exits.
        try { overlayMutex = new Mutex(false, OverlayMutexName); } catch { }

        Application.EnableVisualStyles();
        var form = new Form();
        form.FormBorderStyle = FormBorderStyle.None;
        form.StartPosition = FormStartPosition.Manual;
        form.TopMost = true;
        form.ShowInTaskbar = false;
        form.Text = "PlaygroundOverlay";

        var label = new Label();
        label.Dock = DockStyle.Fill;
        label.TextAlign = ContentAlignment.MiddleCenter;
        label.ForeColor = Color.White;
        label.BackColor = Color.Transparent;

        bool isReveal = mode != "countdown";
        if (mode == "countdown")
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            form.Bounds = new Rectangle(wa.Right - 250, wa.Top + 16, 234, 52);
            form.BackColor = Color.FromArgb(20, 20, 20);
            form.Opacity = 0.85;
            label.Font = new Font("Segoe UI", 16f, FontStyle.Bold);
            label.Text = "ends in " + seconds + "s";
        }
        else
        {
            form.Bounds = Screen.PrimaryScreen.Bounds;
            form.BackColor = Color.Black;
            form.Opacity = 0.94;
            label.Font = new Font("Segoe UI", 64f, FontStyle.Bold);
            label.Text = text;
        }
        form.Controls.Add(label);

        // Keep the overlay in the topmost band. No activation for the periodic
        // raise, so keyboard focus stays where it was (input locks keep working).
        var raise = new System.Windows.Forms.Timer();
        raise.Interval = 400;
        raise.Tick += delegate { Raise(form, false); };
        form.Shown += delegate
        {
            Raise(form, isReveal);
            raise.Start();
        };
        form.FormClosed += delegate
        {
            raise.Stop();
            try { if (overlayMutex != null) overlayMutex.Dispose(); } catch { }
        };

        int left = seconds;
        var timer = new System.Windows.Forms.Timer();
        timer.Interval = 1000;
        timer.Tick += delegate
        {
            left--;
            if (mode == "countdown")
            {
                if (left <= 0) { timer.Stop(); form.Close(); return; }
                label.Text = "ends in " + left + "s";
            }
            else if (left <= 0) { timer.Stop(); form.Close(); }
        };
        form.Shown += delegate { timer.Start(); };

        Application.Run(form);
    }

    static void Raise(Form form, bool activate)
    {
        try
        {
            if (form == null || form.IsDisposed) return;
            IntPtr h = form.Handle;
            if (h == IntPtr.Zero) return;
            uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOOWNERZORDER;
            if (!activate) flags |= SWP_NOACTIVATE;
            SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, flags);
            if (activate && GetForegroundWindow() != h) SetForegroundWindow(h);
        }
        catch { }
    }

    static string Get(string[] a, string key, string def)
    {
        for (int i = 0; i < a.Length - 1; i++) if (a[i] == key) return a[i + 1];
        return def;
    }
}
