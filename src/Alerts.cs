using System;
using System.Windows.Automation;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
partial class WeDock
{
    static readonly Regex TitlePattern = new Regex(@"^\s*(?:[\[（(](\d+)\+?[\]）)]\s*)?(?:微信|WeChat|Weixin)(?:\s*[\[（(](\d+)\+?[\]）)])?\s*$");
    [DllImport(U)] static extern bool RegisterShellHookWindow(IntPtr h);
    [DllImport(U)] static extern bool DeregisterShellHookWindow(IntPtr h);
    [DllImport(U, CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport(U)] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport(U)] static extern int GetWindowLong(IntPtr h, int index);
    uint shell;
    IntPtr popupHook;
    EventProc popupCallback;
    bool alert, demo;
    int count, previous;
    string received;
    void StartAlerts()
    {
        shell = RegisterWindowMessage("SHELLHOOK");
        RegisterShellHookWindow(Handle);
        popupCallback = Popup;
        popupHook = SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, popupCallback, 0, 0, 2);
    }
    void StopAlerts()
    {
        if (popupHook != IntPtr.Zero)
            UnhookWinEvent(popupHook);
        if (IsHandleCreated)
            DeregisterShellHookWindow(Handle);
    }
    protected override void WndProc(ref Message m)
    {
        if (!readingList && shell != 0 && m.Msg == shell && m.WParam.ToInt64() == 0x8006 && folded && m.LParam == target)
            Notify(count, false);
        base.WndProc(ref m);
    }
    // Only consider top-level, non-activating WeChat popups near the bottom right.
    // Retain the active notice across style changes. Only the island renders names.
    void Popup(IntPtr k, uint ev, IntPtr h, int obj, int child, uint tid, uint time)
    {
        if (!folded || obj != 0 || child != 0 || h == target || h == IntPtr.Zero || GetAncestor(h, 2) != h)
            return;
        int pid, other;
        GetWindowThreadProcessId(target, out pid);
        GetWindowThreadProcessId(h, out other);
        R r;
        if (pid == 0 || !GetWindowRect(h, out r))
            return;
        var w = Screen.FromHandle(h).WorkingArea;
        if (r.r - r.l >= 180 && r.r - r.l <= 660 && r.b - r.t >= 54 && r.b - r.t <= 350 && Math.Abs(w.Right - r.r) < 100 && Math.Abs(w.Bottom - r.b) < 360)
        {
            if (pid != other)
            {
                var cls = new System.Text.StringBuilder(96);
                GetClassName(h, cls, 96);
                if (cls.ToString() == "Windows.UI.Core.CoreWindow" || cls.ToString() == "Windows.UI.Composition.DesktopWindowContentBridge" || cls.ToString() == "ToastChildWindowClass")
                    ReadToast(h, noticeId);
                return;
            }
            if ((GetWindowLong(h, -20) & 0x08000008) == 0)
                return;
            Notify(count, false);
            ReadSender(h, pid, ++noticeId);
        }
    }
    [DllImport(U, CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder name, int length);
    void ReadToast(IntPtr h, int before)
    {
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                System.Threading.Thread.Sleep(280);
                var root = AutomationElement.FromHandle(h);
                using (var proc = System.Diagnostics.Process.GetProcessById(root.Current.ProcessId))
                {
                    if (!Regex.IsMatch(proc.ProcessName, "^(ShellExperienceHost|ShellHost|StartMenuExperienceHost)$", RegexOptions.IgnoreCase))
                        return;
                }
                var labels = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
                if (labels.Count > 24)
                    return;
                bool wechat = false;
                string name = null;
                foreach (AutomationElement item in labels)
                {
                    var info = item.Current;
                    if (info.IsOffscreen)
                        continue;
                    if (TitlePattern.IsMatch(info.Name))
                        wechat = true;
                    if (Regex.IsMatch(info.AutomationId, "^Title(Text)?(Block)?$|^ToastTitle$", RegexOptions.IgnoreCase))
                        name = SafeName(info.Name);
                }
                if (!wechat)
                    return;
                BeginInvoke((MethodInvoker)delegate
                {
                    if (!folded || before != noticeId)
                        return;
                    Notify(count, false);
                    signalState = "已检测到弹窗，未识别姓名";
                    popupTime = clock.ElapsedMilliseconds;
                    fromList = false;
                    senderName = name;
                    if (name != null)
                        signalState = "已识别姓名或会话名";
                    Invalidate();
                });
            }
            catch (Exception) { /* Transient Windows toast. */ }
        });
    }
    string senderName;
    string signalState = "等待提醒";
    int noticeId;
    long popupTime = -5000;
    static string SafeName(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        text = text.Trim();
        if (text.Length > 40 || TitlePattern.IsMatch(text) || Regex.IsMatch(text, @"[\r\n:：]|新消息|收到.*消息|消息提醒|条消息|通知|^\[|^New message", RegexOptions.IgnoreCase))
            return null;
        return text;
    }
    static string PopupSender(IntPtr h, int pid)
    {
        int actual;
        GetWindowThreadProcessId(h, out actual);
        if (pid != actual || !IsWindowVisible(h))
            return null;
        var root = AutomationElement.FromHandle(h);
        var labels = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
        if (labels.Count > 24)
            return null;
        string heading = null;
        foreach (AutomationElement item in labels)
        {
            var info = item.Current;
            if (info.IsOffscreen)
                continue;
            string tag = info.AutomationId + " " + info.ClassName;
            if (Regex.IsMatch(tag, "sender|nickname|contactname|displayname|fromname", RegexOptions.IgnoreCase))
            {
                string name = SafeName(info.Name);
                if (name != null)
                    return name;
            }
            if (Regex.IsMatch(tag, "title|chatname|sessionname", RegexOptions.IgnoreCase))
                heading = SafeName(info.Name);
        }
        return heading;
    }
    void ReadSender(IntPtr h, int pid, int id)
    {
        signalState = "已检测到弹窗，未识别姓名";
        popupTime = clock.ElapsedMilliseconds;
        senderName = null;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                for (int i = 0; i < 3; i++)
                {
                    System.Threading.Thread.Sleep(i == 0 ? 100 : 220);
                    string name = null;
                    try
                    {
                        name = PopupSender(h, pid);
                    }
                    catch (Exception) { }
#if LOCAL_OCR
                    if(name==null&&i>0)name=PopupOcr(h,pid);
#endif
                    if (name == null)
                        continue;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (id == noticeId && folded && alert && !demo)
                        {
                            fromList = false;
                            senderName = name;
                            if (name != null)
                                signalState = "已识别姓名或会话名";
                            Invalidate();
                        }
                    });
                    break;
                }
            }
            catch (Exception) { /* The popup can disappear during an accessibility query. */ }
        });
    }
    void Notify(int n, bool preview)
    {
        if (!preview && alert && !demo && n == count && clock.ElapsedMilliseconds - lastScan < 3000)
            return;
        if (preview || demo || clock.ElapsedMilliseconds - popupTime > 1500)
        {
            noticeId++;
            fromList = false;
            senderName = preview ? "小林" : null;
            signalState = preview ? "测试提醒" : "仅收到闪烁或未读数";
        }
        if (!preview && scanAt == 0)
            scanAt = clock.ElapsedMilliseconds + 650;
        demo = preview;
        alert = true;
        count = n;
        received = DateTime.Now.ToString("HH:mm");
        PositionTab();
    }
    void ClearNotice()
    {
        noticeId++;
        senderName = null;
        fromList = false;
        scanAt = 0;
        alert = demo = false;
        count = 0;
        if (folded)
            PositionTab();
    }
    static int Unread(string title)
    {
        var match = TitlePattern.Match(title);
        int n;
        int.TryParse(match.Groups[1].Value + match.Groups[2].Value, out n);
        return n;
    }
    void UpdateTab(long now)
    {
        if (pressed)
            return;
        var title = new System.Text.StringBuilder(80);
        GetWindowText(target, title, 80);
        int n = Unread(title.ToString());
        if (n != previous)
        {
            previous = n;
            if (n > 0)
                Notify(n, false);
            else if (count > 0)
                ClearNotice();
        }
        CheckList(now);
        if (island && wide != (alert || Bounds.Contains(Cursor.Position)))
            PositionTab();
    }
    bool CheckTab()
    {
        bool ok = Unread("微信 (12)") == 12 && Unread("[3] WeChat") == 3 && Unread("微信") == 0;
        foreach (string mode in new[] { "A", "I", "B" })
        {
            Mode(mode, false);
            Snap(new Point(area.Left + area.Width / 2, area.Top + 3), area);
            ok &= upper && Top == area.Top;
            Notify(8, false);
            ok &= alert && count == 8 && (!island || Width == 232);
            using (var bmp = new Bitmap(Width, Height))
                DrawToBitmap(bmp, ClientRectangle);
            ClearNotice();
            Snap(new Point(area.Left + 2, area.Bottom - 80), area);
            ok &= !upper && left && Left == area.Left && !alert;
            Snap(new Point(area.Right - 2, area.Bottom - 100), area);
            ok &= !left && !upper && Right == area.Right;
            Snap(new Point(area.Left + area.Width / 2, area.Bottom - 1), area);
            ok &= !upper && Bottom < area.Bottom && (Left == area.Left || Right == area.Right);
            if (island)
            {
                Notify(0, true);
                ok &= Height > Width && senderName == "小林" && SafeName("微信") == null && SafeName("小林：你好") == null && SafeName("小林") == "小林";
                using (var bmp = new Bitmap(Width, Height))
                    DrawToBitmap(bmp, ClientRectangle);
                ClearNotice();
                ok &= senderName == null;
            }
        }
        OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 28, 28, 0));
        var destination = new Point(area.Left + area.Width / 2, area.Top + 28);
        var delta = PointToClient(destination);
        OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, delta.X, delta.Y, 0));
        OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, 28, 28, 0));
        ok &= upper && folded && Visible && !pressed && Top == area.Top;
        return ok;
    }
}
