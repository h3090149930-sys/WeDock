using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;
using System.Threading;
partial class WeDock : Form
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
    bool upper;
    long due;
    Stopwatch clock = Stopwatch.StartNew();
    NotifyIcon tray = new NotifyIcon();
    string config = Path.Combine(Application.StartupPath, "ball.mode");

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
        if (!TitlePattern.IsMatch(s.ToString()))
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
    long settled, nextSearch;
    Rectangle area;
    // Some custom window frames skip native move events. Wait until movement settles.
    void Watch()
    {
        if (!test && !skipAttach && target == IntPtr.Zero && Valid(tracked) && !IsWindowVisible(tracked))
        {
            KeepTab(tracked);
            return;
        }
        if (tracked == IntPtr.Zero || !Valid(tracked) || !IsWindowVisible(tracked))
        {
            if (clock.ElapsedMilliseconds < nextSearch)
                return;
            nextSearch = clock.ElapsedMilliseconds + 1200;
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
            if (!test && !skipAttach && tracked == IntPtr.Zero)
            {
                var hidden = HiddenMain();
                if (hidden != IntPtr.Zero)
                {
                    KeepTab(hidden);
                    return;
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
        if (Math.Min(r.t - w.Top, Math.Min(dl, dr)) > 48 || r.r - r.l >= w.Width || r.r < w.Left + 20 || r.l > w.Right - 20)
            return;
        skipAttach = false;
        upper = r.t - w.Top < Math.Min(dl, dr);
        left = dl < dr;
        area = w;
        target = h;
        y = Math.Max(w.Top + 60, Math.Min(w.Bottom - 60, (r.t + r.b) / 2));
        if (upper)
            y = (r.l + r.r) / 2;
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
        var dest = Destination(r.r - r.l, r.b - r.t);
        SetWindowPos(target, 0, dest.X, dest.Y, 0, 0, 0x15);
        GetWindowRect(target, out last);
        settled = 0;
    }
    bool alignPending;
    void Fold()
    {
        if (!Valid(target))
            return;
        RememberList();
        if (!ShowWindowAsync(target, trayOnly ? 0 : 7))
            return;
        folded = true;
        due = 0;
        PositionTab();
        Show();
    }
    void Expand()
    {
        restoreAfter = 0;
        if (!Valid(target))
        {
            ReleaseDock(false);
            return;
        }
        if (nativeHidden && !test && !IsWindowVisible(target))
        {
            WakeNative();
            return;
        }
        ClearNotice();
        if (Slide(true))
            return;
        alignPending = true;
        Hide();
        folded = false;
        due = clock.ElapsedMilliseconds + 1500;
        ShowWindowAsync(target, 9);
        SetForegroundWindow(target);
    }
    void ReleaseDock(bool restore)
    {
        if(restoreAfter!=0){restoreAfter=1;RestoreWhenIdle();}
        if (frames.Enabled)
        {
            frames.Stop();
            if (Valid(target))
                Align();
        }
        if (restore && folded && !trayOnly && Valid(target))
            ShowWindowAsync(target, 9);
        ClearNotice();
        alignPending = false;
        settled = 0;
        Hide();
        nativeHidden = waitForExit = false;
        trayOnly = false;
        target = IntPtr.Zero;
        folded = false;
        due = 0;
    }
    void Tick()
    {
        RestoreWhenIdle();
        if (waking)
            return;
        if (frames.Enabled)
            return;
        if (target != IntPtr.Zero && !IsWindowVisible(target) && !alignPending && (!folded || !trayOnly) && Valid(target))
        {
            KeepTab(target);
            return;
        }
        if (target == IntPtr.Zero || (!folded && !alignPending))
            Watch();
        if (alignPending && Valid(target))
        {
            if ((IsIconic(target) || !IsWindowVisible(target)) && clock.ElapsedMilliseconds < due)
                return;
            alignPending = false;
            Align();
            due = 0;
        }
        if (target == IntPtr.Zero)
            return;
        if (!Valid(target))
        {
            ReleaseDock(false);
            return;
        }
        long now = clock.ElapsedMilliseconds;
        if (folded && IsWindowVisible(target) && !IsIconic(target))
        {
            nativeHidden = waitForExit = false;
            ClearNotice();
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
        if (folded)
            UpdateTab(now);
        if (ContextMenuStrip.Visible || drag != IntPtr.Zero || MouseButtons != MouseButtons.None)
        {
            due = 0;
            return;
        }
        if (folded)
        {
            if (waitForExit && !Bounds.Contains(Cursor.Position))
                waitForExit = false;
            if (waitForExit || ball || now < hoverAfter || !Bounds.Contains(Cursor.Position))
            {
                due = 0;
                return;
            }
            if (due == 0)
                due = now + (island ? 240 : 160);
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
                due = now + (ball ? 120 : 450);
            else if (now >= due && !Slide(false))
                Fold();
        }
    }
    WeDock(bool testing)
    {
        test = testing;
        frames = new FrameClock(this, Frame);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(5, 173, 100);
        var menu = new ContextMenuStrip();
        ContextMenuStrip = menu;
        SetupMenu(menu);
        menu.Items.Add("立即收起微信", null, delegate
        {
            Watch();
            R r;
            if (Valid(tracked) && !IsIconic(tracked) && GetWindowRect(tracked, out r))
            {
                area = Screen.FromHandle(tracked).WorkingArea;
                upper = false;
                left = r.l - area.Left < area.Right - r.r;
                target = tracked;
                y = (r.t + r.b) / 2;
                Fold();
            }
        });
        menu.Items.Add("解除贴边", null, delegate
        {
            if (trayOnly && folded && !nativeHidden && Valid(target))
                ShowWindowAsync(target, 9);
            skipAttach = true;
            ReleaseDock(true);
        });
        menu.Items.Add("退出", null, delegate
        {
            Application.ExitThread();
        });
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
        if (!test)
            StartAlerts();
        callback = MoveEvent;
        hook = SetWinEventHook(10, 11, IntPtr.Zero, callback, 0, 0, 0);
        if (hook == IntPtr.Zero)
            throw new Exception("无法监听窗口移动");

        var timer = new System.Windows.Forms.Timer { Interval = 40 };
        timer.Tick += delegate
        {
            Tick();
        };
        timer.Start();
        Application.ThreadExit += delegate
        {
            StopAlerts();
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
#if LOCAL_OCR
        if(args.Length==1 && args[0]=="--test-ocr"){Environment.ExitCode=CheckOcr() && CheckListOcr()?0:1;return;}
#endif
        Application.EnableVisualStyles();
        bool test = args.Length == 1 && args[0] == "--self-test";
        using (var mutex = new Mutex(false, "Local\\WeDock_2026" + test))
        {
            try
            {
                if (!mutex.WaitOne(0))
                    return;
            }
            catch (AbandonedMutexException) { }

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
                ok &= app.CheckTab();
                app.ball = true;
                app.PositionTab();
                ok &= app.Width == 56;
                app.OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 28, 28, 0));
                app.OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, 28, 28, 0));
                Application.DoEvents();
                ok &= !IsIconic(f.Handle) && !app.Visible;
                app.Tick();
                f.Hide();
                app.Tick();
                ok &= app.Visible && app.folded && app.trayOnly;
                app.Expand();
                Application.DoEvents();
                ok &= IsWindowVisible(f.Handle) && !app.Visible;
                Environment.ExitCode = ok ? 0 : 1;
                f.Close();
                return;
            }
            int x, y;
            if (args.Length == 3 && args[0] == "--resume" && int.TryParse(args[1], out x) && int.TryParse(args[2], out y))
            {
                app.Watch();
                if (app.folded && app.trayOnly)
                {
                    var anchor = new Point(x, y);
                    app.Snap(anchor, Screen.FromPoint(anchor).WorkingArea);
                }
                else if (app.Valid(app.tracked) && IsIconic(app.tracked))
                {
                    app.target = app.tracked;
                    var point = new Point(x, y);
                    app.Snap(point, Screen.FromPoint(point).WorkingArea);
                    app.Fold();
                }
            }
            Application.Run();
            GC.KeepAlive(app);
        }
    }
}
