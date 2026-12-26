using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
partial class WeDock
{
    delegate bool WindowCallback(IntPtr h, IntPtr data);
    [DllImport(U)] static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    bool trayOnly, skipAttach;
    // Process.MainWindowHandle omits hidden top-level windows.
    IntPtr HiddenMain()
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate (IntPtr h, IntPtr data)
        {
            if (IsWindowVisible(h) || !Valid(h))
                return true;
            var p = new int[11];
            p[0] = 44;
            if (!GetWindowPlacement(h, p) || p[9] - p[7] < 440 || p[10] - p[8] < 300)
                return true;
            var cls = new System.Text.StringBuilder(120);
            GetClassName(h, cls, 120);
            if (!cls.ToString().Contains("QWindowIcon") && !cls.ToString().Contains("WeChatMainWnd"))
                return true;
            found = h;
            return false;
        }, IntPtr.Zero);
        return found;
    }
    void KeepTab(IntPtr h)
    {
        if (target == IntPtr.Zero)
        {
            area = Screen.FromHandle(h).WorkingArea;
            left = upper = false;
            y = area.Top + area.Height / 2;
        }
        target = tracked = h;
        nativeHidden = !test;

        trayOnly = folded = true;
        due = settled = 0;
        alignPending = false;
        drag = IntPtr.Zero;
        hoverAfter = clock.ElapsedMilliseconds + 450;
        PositionTab();
        waitForExit = Bounds.Contains(Cursor.Position);
        Show();
    }
}
