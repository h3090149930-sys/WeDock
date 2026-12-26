using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;

partial class WeDock
{
    bool island, pressed, moving, wide;
    Point down, origin;
    long hoverAfter;
    ToolStripMenuItem simpleItem, ballItem, islandItem;
    static int Clamp(int v, int min, int max)
    {
        return Math.Max(min, Math.Min(v, max));
    }

    void SetupMenu(ContextMenuStrip menu)
    {
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        Cursor = Cursors.Hand;
        simpleItem = (ToolStripMenuItem)menu.Items.Add("简易条 · 悬停打开", null, delegate
        {
            Mode("A");
        });
        islandItem = (ToolStripMenuItem)menu.Items.Add("详细 · 灵动岛 · 悬停打开", null, delegate
        {
            Mode("I");
        });
        ballItem = (ToolStripMenuItem)menu.Items.Add("悬浮球 · 点击打开", null, delegate
        {
            Mode("B");
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("移到顶部中央", null, delegate
        {
            Place(0);
        });
        menu.Items.Add("移到左侧", null, delegate
        {
            Place(-1);
        });
        menu.Items.Add("移到右侧", null, delegate
        {
            Place(1);
        });
        var background = menu.Items.Add("收起后隐藏任务栏图标") as ToolStripMenuItem;
        menu.Opening += delegate
        {
            background.Checked = trayOnly;
        };
        background.Click += delegate
        {
            if (nativeHidden)
            {
                WakeNative();
                return;
            }
            trayOnly = !trayOnly;
            if (folded && Valid(target))
                ShowWindowAsync(target, trayOnly ? 0 : 7);
        };
        var state = menu.Items.Add("最近提醒");
        state.Enabled = false;
        menu.Opening += delegate
        {
            state.Text = "最近提醒 · " + signalState;
        };
        menu.Items.Add("测试消息提醒", null, delegate
        {
            if (!folded)
                Place(0);
            if (folded)
                Notify(0, true);
        });
        menu.Items.Add("清除提醒", null, delegate
        {
            ClearNotice();
        });
        menu.Items.Add(new ToolStripSeparator());
        string mode = "A";
        try
        {
            if (!test && File.Exists(config))
                mode = File.ReadAllText(config).Trim();
        }
        catch (IOException) { }
        Mode(mode, false);
    }
    void Mode(string mode, bool save = true)
    {
        ball = mode == "B";
        island = mode == "I";
        simpleItem.Checked = !ball && !island;
        ballItem.Checked = ball;
        islandItem.Checked = island;
        hoverAfter = clock.ElapsedMilliseconds + 900;
        if (folded)
            PositionTab();
        if (!save || test)
            return;
        try
        {
            File.WriteAllText(config, mode);
        }
        catch { tray.ShowBalloonTip(3000, "微信贴边", "本次切换有效，无法保存设置", ToolTipIcon.Warning); }
    }
    void Place(int edge)
    {
        if (!folded)
        {
            Watch();
            if (!Valid(tracked))
            {
                tray.ShowBalloonTip(2500, "微信贴边", "请先打开微信主窗口", ToolTipIcon.Info);
                return;
            }
            target = tracked;
            area = Screen.FromHandle(target).WorkingArea;
        }
        upper = edge == 0;
        left = edge < 0;
        y = upper ? area.Left + area.Width / 2 : area.Top + area.Height / 2;
        hoverAfter = clock.ElapsedMilliseconds + 1000;
        if (folded)
            PositionTab();
        else
            Fold();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        pressed = true;
        moving = false;
        Capture = true;
        down = PointToScreen(e.Location);
        origin = Location;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!pressed)
            return;
        var p = PointToScreen(e.Location);
        int dx = p.X - down.X, dy = p.Y - down.Y;
        if (!moving && Math.Abs(dx) + Math.Abs(dy) < 5)
            return;
        moving = true;
        Location = new Point(origin.X + dx, origin.Y + dy);
    }
    void Snap(Point p, Rectangle w)
    {
        area = w;
        left = p.X - w.Left < w.Right - p.X;
        upper = p.Y < w.Top + w.Height / 2 && p.Y - w.Top <= Math.Min(p.X - w.Left, w.Right - p.X);
        y = upper ? p.X : p.Y;
        hoverAfter = clock.ElapsedMilliseconds + 1200;
        PositionTab();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!pressed || e.Button != MouseButtons.Left)
            return;
        bool dragged = moving;
        pressed = moving = false;
        Capture = false;
        var point = PointToScreen(e.Location);
        if (dragged)
            Snap(point, Screen.FromPoint(point).WorkingArea);
        else
            Expand();
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (pressed && !Capture && MouseButtons != MouseButtons.None)
        {
            pressed = moving = false;
            PositionTab();
        }
    }
    void PositionTab()
    {
        if (pressed)
            return;
        wide = island && (alert || Bounds.Contains(Cursor.Position));
        int width = ball ? 56 : island ? (wide ? 232 : 116) : upper ? 92 : 16;
        int height = ball ? 56 : island ? (wide ? 62 : 38) : upper ? 16 : 92;
        if (island && !upper)
        {
            width = wide ? 62 : 38;
            height = wide ? 232 : 116;
        }
        int px = upper ? Clamp(y - width / 2, area.Left, area.Right - width) : left ? area.Left : area.Right - width;
        int py = upper ? area.Top : Clamp(y - height / 2, area.Top, area.Bottom - height - 12);
        Bounds = new Rectangle(px, py, width, height);
        using (var path = new GraphicsPath())
        {
            int d = Math.Min(width, height);
            if (ball)
                path.AddEllipse(ClientRectangle);
            else if (width >= height)
            {
                path.AddArc(0, 0, d, d, 90, 180);
                path.AddArc(width - d, 0, d, d, 270, 180);
            }
            else
            {
                path.AddArc(0, 0, d, d, 180, 180);
                path.AddArc(0, height - d, d, d, 0, 180);
            }
            path.CloseFigure();
            Region = new Region(path);
        }
        Invalidate();
    }
    static readonly Color Mint = Color.FromArgb(4, 180, 112), Red = Color.FromArgb(238, 55, 77);
    void CenterText(Graphics g, string text, int x, int top, int width, int height, int size, bool bold)
    {
        using (var font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            TextRenderer.DrawText(g, text, font, new Rectangle(x, top, width, height), bold ? Color.White : Color.LightGray,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
    void PaintIsland(Graphics g, Brush signal)
    {
        string name = alert && !string.IsNullOrEmpty(senderName) ? senderName : alert ? "微信新消息" : wide ? "打开微信" : "微信";
        string status = fromList ? "未读会话" : demo ? "测试提醒" : count > 0 ? count + " 条未读" : "新消息";
        if (upper)
        {
            g.FillEllipse(signal, 15, Height / 2 - 6, 12, 12);
            CenterText(g, name, 31, wide ? 5 : 0, Width - 50, wide ? 26 : Height, 16, true);
            if (wide)
                CenterText(g, alert ? status + "  ·  " + received : "悬停打开微信", 31, 30, Width - 50, 24, 13, false);
            return;
        }
        g.FillEllipse(signal, Width / 2 - 6, 15, 12, 12);
        var chars = System.Globalization.StringInfo.ParseCombiningCharacters(name);
        int length = Math.Min(chars.Length, 7);
        int start = (wide ? 103 : 68) - length * 10;
        for (int i = 0; i < length; i++)
        {
            int end = i + 1 < chars.Length ? chars[i + 1] : name.Length;
            string glyph = i == 6 && chars.Length > 7 ? "…" : name.Substring(chars[i], end - chars[i]);
            CenterText(g, glyph, 0, start + 20 * i, Width, 21, 15, true);
        }
        if (wide)
        {
            CenterText(g, alert ? status : "悬停", 0, 177, Width, 19, 12, false);
            CenterText(g, alert ? received : "打开", 0, 195, Width, 19, 12, false);
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(island ? Color.FromArgb(22, 24, 30) : alert && !ball ? Red : Mint);
        using (var signal = new SolidBrush(alert ? Red : Mint))
        {
            if (island)
                PaintIsland(g, signal);
            else if (ball)
            {
                g.FillEllipse(Brushes.White, 9, 14, 26, 21);
                g.FillPolygon(Brushes.White, new[] { new Point(14, 29), new Point(12, 38), new Point(23, 33) });
                using (var pen = new Pen(Mint, 2))
                {
                    g.FillEllipse(Brushes.White, 23, 25, 23, 18);
                    g.DrawEllipse(pen, 23, 25, 23, 18);
                }
                using (var green = new SolidBrush(Mint))
                    foreach (var p in new[] { new Point(16, 21), new Point(25, 21), new Point(29, 31), new Point(37, 31) })
                        g.FillEllipse(green, p.X, p.Y, 3, 3);
                if (alert)
                {
                    g.FillEllipse(Brushes.White, 30, 4, 22, 22);
                    g.FillEllipse(signal, 32, 6, 18, 18);
                    if (count > 0)
                        TextRenderer.DrawText(g, count > 99 ? "99+" : count.ToString(), SystemFonts.DefaultFont, new Rectangle(30, 4, 22, 22), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }
            else if (alert)
                g.FillEllipse(Brushes.White, Width / 2 - 4, Height / 2 - 4, 8, 8);
            else
                using (var pen = new Pen(Color.White, 2))
                {
                    if (upper)
                        g.DrawLines(pen, new[] { new Point(39, 5), new Point(46, 10), new Point(53, 5) });
                    else
                        g.DrawLines(pen, new[] { new Point(left ? 5 : 11, 39), new Point(left ? 11 : 5, 46), new Point(left ? 5 : 11, 53) });
                }
        }
    }
}
