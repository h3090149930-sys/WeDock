using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;
using System.Threading;
class WeDock : Form
{
    [StructLayout(LayoutKind.Sequential)]
    struct R
    {
        public int l, t, r, b;
    }
    delegate void EventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint tid, uint time);
    const string U = "user32.dll";
    [DllImport(U)] static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, EventProc cb, uint pid, uint tid, uint flags);
    [DllImport(U)] static extern bool UnhookWinEvent(IntPtr h);
    [DllImport(U)] static extern bool GetWindowRect(IntPtr h, out R r);
    [DllImport(U)] static extern bool IsIconic(IntPtr h);
    [DllImport(U)] static extern bool IsZoomed(IntPtr h);
    [DllImport(U)] static extern bool IsWindowVisible(IntPtr h);
    [DllImport(U)] static extern bool ShowWindowAsync(IntPtr h, int n);
    [DllImport(U)] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport(U)] static extern IntPtr GetForegroundWindow();
    [DllImport(U)] static extern uint GetWindowThreadProcessId(IntPtr h, out int id);
    [DllImport(U, CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int len);
    [DllImport(U)] static extern bool SetProcessDPIAware();
    IntPtr target, drag, hook;
    EventProc callback;
    R start;
    bool left, ball, folded;
    int y;
    long due;
    Stopwatch clock = Stopwatch.StartNew();
    NotifyIcon tray = new NotifyIcon();
    string config = Path.Combine(Application.StartupPath, "ball.mode");
    ToolStripMenuItem a, b;
    bool test;
    protected override bool ShowWithoutActivation
    {
        get
        {
            return true;
        }
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x8000080;
            return p;
        }
    }
    bool Valid(IntPtr h)
    {
        if (h == IntPtr.Zero)
            return false;
        var s = new System.Text.StringBuilder(80);
        GetWindowText(h, s, 80);
        if (test)
            return s.ToString() == "WeDockTest";
        if (s.ToString() != "微信" && s.ToString() != "WeChat" && s.ToString() != "Weixin")
            return false;
        int id;
        GetWindowThreadProcessId(h, out id);
        try
        {
            using (var p = Process.GetProcessById(id))
                return p.ProcessName == "Weixin" || p.ProcessName == "WeChat";
        }
        catch { return false; }
    }
    [DllImport(U)] static extern bool SetWindowPos(IntPtr h, int z, int x, int y, int w, int b, int flags);
    IntPtr tracked;
    R last;
    long settled;
    Rectangle area;
    // Some custom window frames skip native move events. Wait until movement settles.
    void Watch()
    {
        if (tracked == IntPtr.Zero || !Valid(tracked))
        {
            tracked = IntPtr.Zero;
            foreach (string n in new[] { "Weixin", "WeChat" })
                foreach (var p in Process.GetProcessesByName(n))
                    using (p)
                    {
                        var h = p.MainWindowHandle;
                        if (Valid(h))
                        {
                            tracked = h;
                            break;
                        }
                    }
            last = new R();
        }
        R r;
        if (tracked == IntPtr.Zero || IsIconic(tracked) || IsZoomed(tracked) || !IsWindowVisible(tracked) || !GetWindowRect(tracked, out r))
            return;
        if (r.l != last.l || r.r != last.r || r.t != last.t || r.b != last.b)
        {
            bool initial = last.r == 0;
            last = r;
            settled = initial ? 0 : clock.ElapsedMilliseconds + 180;
        }
        if (settled == 0 || clock.ElapsedMilliseconds < settled || MouseButtons != MouseButtons.None)
            return;
        settled = 0;
        drag = IntPtr.Zero;
        TryDock(tracked, r);
    }
    void TryDock(IntPtr h, R r)
    {
        if (target == h)
            ReleaseDock(false);
        var w = Screen.FromHandle(h).WorkingArea;
        int dl = r.l - w.Left, dr = w.Right - r.r;
        if (Math.Min(dl, dr) > 48 || r.r - r.l >= w.Width || r.r < w.Left + 20 || r.l > w.Right - 20)
            return;
        left = dl < dr;
        area = w;
        target = h;
        y = Math.Max(w.Top + 60, Math.Min(w.Bottom - 60, (r.t + r.b) / 2));
        settled = 0;
        last = r;
        tracked = h;
        Fold();
    }
    void MoveEvent(IntPtr k, uint e, IntPtr h, int o, int c, uint t, uint ms)
    {
        if (e == 10)
        {
            drag = Valid(h) && GetWindowRect(h, out start) ? h : IntPtr.Zero;
            return;
        }
        if (h == IntPtr.Zero || h != drag)
            return;
        drag = IntPtr.Zero;
        R r;
        if (!GetWindowRect(h, out r) || IsZoomed(h) || IsIconic(h))
            return;
        if (r.l != start.l || r.t != start.t)
            TryDock(h, r);
    }
    // Restore the entire window inside the work area after an overshoot.
    void Align()
    {
        R r;
        if (!GetWindowRect(target, out r) || IsIconic(target))
            return;
        int x = left ? area.Left : area.Right - (r.r - r.l);
        int top = Math.Max(area.Top, Math.Min(r.t, area.Bottom - (r.b - r.t)));
        SetWindowPos(target, 0, x, top, 0, 0, 0x15);
        GetWindowRect(target, out last);
        settled = 0;
    }
    bool alignPending; void Fold()
    {
        if (!Valid(target) || !ShowWindowAsync(target, 7))
            return;
        folded = true;
        due = 0;
        PositionTab();
        Show();
    }
    void PositionTab()
    {
        var w = area;
        int width = ball ? 52 : 16, height = ball ? 52 : 86;
        Bounds = new Rectangle(left ? w.Left : w.Right - width, Math.Max(w.Top, Math.Min(w.Bottom - height, y - height / 2)), width, height);
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        if (ball)
            path.AddEllipse(ClientRectangle);
        else
            path.AddRectangle(ClientRectangle);
        Region = new Region(path);
        path.Dispose();
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if (ball)
        {
            g.FillEllipse(Brushes.White, 10, 13, 25, 20);
            g.FillPolygon(Brushes.White, new Point[] { new Point(14, 28), new Point(13, 35), new Point(21, 31) });
            using (var pen = new Pen(BackColor, 2))
            {
                g.FillEllipse(Brushes.White, 23, 23, 21, 17);
                g.DrawEllipse(pen, 23, 23, 21, 17);
            }
            using (var brush = new SolidBrush(BackColor))
                foreach (var p in new[] { new Point(16, 20), new Point(25, 20), new Point(28, 29), new Point(36, 29) })
                    g.FillEllipse(brush, p.X, p.Y, 3, 3);
        }
        else
            g.DrawLines(Pens.White, new Point[] { new Point(left ? 5 : 11, 36), new Point(left ? 11 : 5, 43), new Point(left ? 5 : 11, 50) });
    }
    void Expand()
    {
        if (!Valid(target))
        {
            ReleaseDock(false);
            return;
        }
        alignPending = true;
        Hide();
        folded = false;
        due = clock.ElapsedMilliseconds + 1500;
        ShowWindowAsync(target, 9);
        SetForegroundWindow(target);
    }
    void ReleaseDock(bool restore)
    {
        if (restore && folded && Valid(target))
            ShowWindowAsync(target, 9);
        alignPending = false;
        settled = 0;
        Hide();
        target = IntPtr.Zero;
        folded = false;
        due = 0;
    }
    void Tick()
    {
        if (target == IntPtr.Zero || (!folded && !alignPending))
            Watch();
        if (alignPending && Valid(target))
        {
            if (IsIconic(target) && clock.ElapsedMilliseconds < due)
                return;
            alignPending = false;
            Align();
        }
        if (target == IntPtr.Zero)
            return;
        if (!Valid(target) || !IsWindowVisible(target))
        {
            ReleaseDock(false);
            return;
        }
        long now = clock.ElapsedMilliseconds;
        if (folded && !IsIconic(target))
        {
            alignPending = true;
            Hide();
            folded = false;
            due = now + 1500;
            return;
        }
        if (!folded && IsIconic(target))
        {
            folded = true;
            PositionTab();
            Show();
            due = 0;
            return;
        }
        if (ContextMenuStrip.Visible || drag != IntPtr.Zero || MouseButtons != MouseButtons.None)
        {
            due = 0;
            return;
        }
        if (folded)
        {
            if (ball || !Bounds.Contains(Cursor.Position))
            {
                due = 0;
                return;
            }
            if (due == 0)
                due = now + 200;
            else if (now >= due)
                Expand();
        }
        else
        {
            R r;
            GetWindowRect(target, out r);
            int id, fg;
            GetWindowThreadProcessId(target, out id);
            var h = GetForegroundWindow();
            GetWindowThreadProcessId(h, out fg);
            if (IsZoomed(target))
            {
                ReleaseDock(false);
                return;
            }
            if (Rectangle.FromLTRB(r.l, r.t, r.r, r.b).Contains(Cursor.Position) || (fg == id && h != target))
            {
                due = 0;
                return;
            }
            if (due == 0)
                due = now + 850;
            else if (now >= due)
                Fold();
        }
    }
    void Mode(bool value)
    {
        ball = value;
        a.Checked = !ball;
        b.Checked = ball;
        if (folded)
            PositionTab();
        try
        {
            if (ball)
                File.WriteAllText(config, "B");
            else if (File.Exists(config))
                File.Delete(config);
        }
        catch { tray.ShowBalloonTip(3000, "微信贴边", "本次切换有效，无法保存设置", ToolTipIcon.Warning); }
    }
    WeDock(bool testing)
    {
        test = testing;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(5, 173, 100);
        var menu = new ContextMenuStrip();
        ContextMenuStrip = menu;
        a = (ToolStripMenuItem)menu.Items.Add("A  侧边条 · 悬停展开", null, delegate
        {
            Mode(false);
        });
        b = (ToolStripMenuItem)menu.Items.Add("B  悬浮球 · 点击展开", null, delegate
        {
            Mode(true);
        });
        menu.Items.Add("立即收起微信", null, delegate
        {
            Watch();
            R r;
            if (Valid(tracked) && !IsIconic(tracked) && GetWindowRect(tracked, out r))
            {
                area = Screen.FromHandle(tracked).WorkingArea;
                left = r.l - area.Left < area.Right - r.r;
                target = tracked;
                y = (r.t + r.b) / 2;
                Fold();
            }
        });
        menu.Items.Add("解除贴边", null, delegate
        {
            ReleaseDock(true);
        });
        menu.Items.Add("退出", null, delegate
        {
            Application.ExitThread();
        });
        ball = File.Exists(config);
        a.Checked = !ball;
        b.Checked = ball;
        MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Expand(); };
        tray.ContextMenuStrip = menu;
        tray.Text = "微信贴边 · 右键切换模式";
        tray.Icon = SystemIcons.Application;
        using (var bmp = new Bitmap(32, 32))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(BackColor);
            using (var pen = new Pen(Color.White, 3))
            {
                g.DrawLine(pen, 6, 5, 6, 27);
                g.DrawLines(pen, new Point[] { new Point(14, 8), new Point(23, 16), new Point(14, 24) });
            }
            tray.Icon = Icon.FromHandle(bmp.GetHicon());
        }
        tray.Visible = !test;
        callback = MoveEvent;
        hook = SetWinEventHook(10, 11, IntPtr.Zero, callback, 0, 0, 0);
        if (hook == IntPtr.Zero)
            throw new Exception("无法监听窗口移动");
        var timer = new System.Windows.Forms.Timer { Interval = 100 };
        timer.Tick += delegate
        {
            Tick();
        };
        timer.Start();
        Application.ThreadExit += delegate
        {
            timer.Stop();
            UnhookWinEvent(hook);
            ReleaseDock(true);
            tray.Dispose();
        };
    }
    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        bool test = args.Length == 1 && args[0] == "--self-test";
        using (var mutex = new Mutex(false, "Local\\WeDock_2026" + test))
        {
            if (!mutex.WaitOne(0))
                return;
            var app = new WeDock(test);
            if (test)
            {
                var f = new Form { Text = "WeDockTest", StartPosition = FormStartPosition.Manual, Location = new Point(150, 150) };
                f.Show();
                app.MoveEvent(IntPtr.Zero, 10, f.Handle, 0, 0, 0, 0);
                f.Left = 0;
                app.MoveEvent(IntPtr.Zero, 11, f.Handle, 0, 0, 0, 0);
                Application.DoEvents();
                bool ok = IsIconic(f.Handle) && app.Visible;
                app.ball = true;
                app.PositionTab();
                ok &= app.Width == 52;
                app.Expand();
                Application.DoEvents();
                Environment.ExitCode = ok && !IsIconic(f.Handle) && !app.Visible ? 0 : 1;
                f.Close();
                return;
            }
            Application.Run();
            GC.KeepAlive(app);
        }
    }
}



