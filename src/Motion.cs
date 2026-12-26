using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class WeDock
{
    [DllImport(U)] static extern bool GetWindowPlacement(IntPtr h, [In, Out] int[] placement);
    [DllImport(U)] static extern bool SetWindowPlacement(IntPtr h, int[] placement);
    [DllImport(U)] static extern bool ShowWindow(IntPtr h, int command);
    // DWM can still composite a hidden window during its fade-out.
    // Do not move its cached surface back under the user until that has finished.
    long restoreAfter;
    void RestoreWhenIdle()
    {
        if (restoreAfter == 0 || clock.ElapsedMilliseconds < restoreAfter)
            return;
        restoreAfter = 0;
        if (!folded || !Valid(target) || frames.Enabled)
            return;
        if (!IsWindowVisible(target) && !IsIconic(target))
            SetWindowPos(target, 0, dockPoint.X, dockPoint.Y, 0, 0, 0x215);
        else if (IsIconic(target) && IsWindowVisible(target))
        {
            normal[2] = 7;
            SetWindowPlacement(target, normal);
        }
    }
    readonly FrameClock frames;
    long started;
    bool opening;
    Point dockPoint, outside;
    int[] normal;
    Point Destination(int width, int height)
    {
        int x = upper ? Clamp(y - width / 2, area.Left, area.Right - width) : left ? area.Left : area.Right - width;
        int top = upper ? area.Top : Clamp(y - height / 2, area.Top, area.Bottom - height);
        return new Point(x, top);
    }
    bool Slide(bool expand)
    {
        if (test || frames.Enabled || !SystemInformation.UIEffectsEnabled || (IsIconic(target) || !IsWindowVisible(target)) != expand || IsZoomed(target))
            return false;
        var p = new int[11];
        p[0] = 44;
        if (!GetWindowPlacement(target, p) || (p[1] & 2) != 0)
            return false;
        int w = p[9] - p[7], h = p[10] - p[8];
        if (w < 120 || h < 120 || w > area.Width || h > area.Height)
            return false;
        dockPoint = Destination(w, h);
        outside = upper ? new Point(dockPoint.X, area.Top - h + 24) : new Point(left ? area.Left - w + 24 : area.Right - 24, dockPoint.Y);
        var screen = Screen.FromRectangle(area);
        foreach (var other in Screen.AllScreens)
            if (other.DeviceName != screen.DeviceName && other.Bounds.IntersectsWith(new Rectangle(outside, new Size(w, h))))
                return false;
        int dx = area.Left - screen.Bounds.Left, dy = area.Top - screen.Bounds.Top;
        normal = (int[])p.Clone();
        normal[7] = dockPoint.X - dx;
        normal[8] = dockPoint.Y - dy;
        normal[9] = normal[7] + w;
        normal[10] = normal[8] + h;
        if (expand)
        {
            p[2] = 4;
            p[7] = outside.X - dx;
            p[8] = outside.Y - dy;
            p[9] = p[7] + w;
            p[10] = p[8] + h;
            if (!SetWindowPlacement(target, p) || IsIconic(target))
                return false;
            SetWindowPos(target, 0, outside.X, outside.Y, 0, 0, 0x11);
            SetForegroundWindow(target);
            folded = false;
            Hide();
        }
        else
        {
            R r;
            if (!GetWindowRect(target, out r) || Math.Abs(r.l - dockPoint.X) > 6 || Math.Abs(r.t - dockPoint.Y) > 6)
                return false;
            RememberList();
        }
        opening = expand;
        due = settled = 0;
        started = clock.ElapsedMilliseconds;
        frames.Start();
        return true;
    }
    void Frame()
    {
        if (!frames.Enabled)
            return;
        if (!IsWindowVisible(target) || IsIconic(target) || IsZoomed(target))
        {
            frames.Stop();
            return;
        }
        double t = Math.Min(1, (clock.ElapsedMilliseconds - started) / (opening ? 245.0 : 215.0));
        if (!opening && new Rectangle(dockPoint, new Size(normal[9] - normal[7], normal[10] - normal[8])).Contains(Cursor.Position))
        {
            opening = true;
            started = clock.ElapsedMilliseconds - (long)(245 * (1 - t));
            return;
        }
        double phase = opening ? 1 - t : t;
        double offset = phase * phase * (3 - 2 * phase);
        int x = dockPoint.X + (int)Math.Round((outside.X - dockPoint.X) * offset);
        int top = dockPoint.Y + (int)Math.Round((outside.Y - dockPoint.Y) * offset);
        SetWindowPos(target, 0, x, top, 0, 0, t < 1 ? 0x4015 : 0x15);
        if (t < 1)
            return;
        frames.Stop();
        if (!opening)
        {
            // SetWindowPlacement moves the window before it applies showCmd.
            // Hide at the outer edge first, then reset the restore rectangle.
            ShowWindow(target, trayOnly ? 0 : 7);
            if (IsWindowVisible(target) && !IsIconic(target))
            {
                ShowWindowAsync(target, trayOnly ? 0 : 7);
                return;
            }
            restoreAfter = clock.ElapsedMilliseconds + 500;
            folded = true;
            PositionTab();
            waitForExit = Bounds.Contains(Cursor.Position);
            Show();
        }
        else
            GetWindowRect(target, out last);
        settled = due = 0;
    }
}
