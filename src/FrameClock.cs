using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Only run while sliding. Queue at most one UI callback even if WeChat is busy.
sealed class FrameClock
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateWaitableTimerEx(IntPtr security, string name, uint flags, uint access);
    [DllImport("kernel32.dll")]
    static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr cb, IntPtr arg, bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    readonly Control owner;
    readonly Action frame;
    volatile int generation;
    public bool Enabled
    {
        get
        {
            return (generation & 1) != 0;
        }
    }
    public FrameClock(Control owner, Action frame)
    {
        this.owner = owner;
        this.frame = frame;
    }
    public void Stop()
    {
        if (Enabled)
            generation++;
    }
    public void Start()
    {
        if (Enabled)
            return;
        int run = ++generation;
        var worker = new Thread(() => Pump(run)) { IsBackground = true, Name = "WeDock motion" };
        worker.Start();
    }
    void Pump(int run)
    {
        int pending = 0;
        IntPtr timer = CreateWaitableTimerEx(IntPtr.Zero, null, 2, 0x100002);
        try
        {
            while (run == generation)
            {
                long delay = -60000;
                if (timer != IntPtr.Zero && SetWaitableTimer(timer, ref delay, 0, IntPtr.Zero, IntPtr.Zero, false))
                    WaitForSingleObject(timer, 30);
                else
                    Thread.Sleep(6);
                if (run != generation || Interlocked.Exchange(ref pending, 1) != 0)
                    continue;
                owner.BeginInvoke((MethodInvoker)delegate
                {
                    Interlocked.Exchange(ref pending, 0);
                    if (run == generation)
                        frame();
                });
            }
        }
        catch (InvalidOperationException) { }
        finally { if (timer != IntPtr.Zero) CloseHandle(timer); }
    }
}
