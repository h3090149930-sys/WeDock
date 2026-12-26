using System;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Forms;
using System.Threading;

partial class WeDock
{
    [DllImport(U, CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
    [DllImport(U, CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
    bool nativeHidden, waking, waitForExit;
    static bool InvokeIcon(IntPtr container, bool arrow)
    {
        if (container == IntPtr.Zero)
            return false;
        var root = AutomationElement.FromHandle(container);
        var items = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);
        foreach (AutomationElement item in items)
        {
            if (item.Current.ClassName != "SystemTray.NormalButton")
                continue;
            string name = item.Current.Name.Trim();
            if (arrow)
            {
                if (!name.StartsWith("显示隐藏") && !name.StartsWith("Show hidden icons", StringComparison.OrdinalIgnoreCase))
                    continue;
            }
            else if (!TitlePattern.IsMatch(name))
                continue;
            object pattern;
            if (!item.TryGetCurrentPattern(InvokePattern.Pattern, out pattern))
                continue;
            ((InvokePattern)pattern).Invoke();
            return true;
        }
        return false;
    }
    static bool WakeTrayIcon()
    {
        var bar = FindWindow("Shell_TrayWnd", null);
        if (bar == IntPtr.Zero)
            return false;
        var bridge = FindWindowEx(bar, IntPtr.Zero, "Windows.UI.Composition.DesktopWindowContentBridge", null);
        if (bridge == IntPtr.Zero)
            bridge = bar;
        if (InvokeIcon(bridge, false))
            return true;
        var overflow = FindWindow("TopLevelWindowForOverflowXamlIsland", null);
        if (!IsWindowVisible(overflow) && !InvokeIcon(bridge, true))
            return false;
        for (int i = 0; i < 14; i++)
        {
            Thread.Sleep(55);
            overflow = FindWindow("TopLevelWindowForOverflowXamlIsland", null);
            if (overflow != IntPtr.Zero && InvokeIcon(overflow, false))
                return true;
        }
        return false;
    }
    void WakeNative()
    {
        if (waking)
            return;
        waking = true;
        var h = target;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                if (!IsWindowVisible(h) && WakeTrayIcon())
                {
                    for (int i = 0; i < 30 && !IsWindowVisible(h); i++)
                        Thread.Sleep(50);
                }
            }
            catch (Exception) { }
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    waking = false;
                    if (target != h)
                        return;
                    if (IsWindowVisible(h))
                    {
                        nativeHidden = false;
                        folded = false;
                        Hide();
                        ClearNotice();
                        alignPending = true;
                        due = clock.ElapsedMilliseconds + 1200;
                        SetForegroundWindow(h);
                    }
                    else
                    {
                        waitForExit = true;
                        tray.ShowBalloonTip(3000, "微信贴边", "请从系统托盘打开一次微信，避免显示无响应的窗口。", ToolTipIcon.Info);
                    }
                });
            }
            catch (InvalidOperationException) { }
        });
    }
}
