using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

internal static class Power
{
    [DllImport("powrprof.dll")] static extern byte IsPwrSuspendAllowed();
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid key, out uint val);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid key, out uint val);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr value);
    [DllImport("kernel32.dll", SetLastError=true)] static extern SafeWaitHandle CreateWaitableTimer(IntPtr attr, bool manual, string name);
    [DllImport("kernel32.dll", SetLastError=true)] static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long utc, int period, IntPtr callback, IntPtr arg, bool resume);
    [DllImport("kernel32.dll")] static extern void SetLastError(uint value);
    [DllImport("kernel32.dll")] static extern bool CancelWaitableTimer(SafeWaitHandle timer);
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint state);
    [StructLayout(LayoutKind.Sequential,Pack=4)]
    struct Privileges { public uint Count; public long Id; public uint Attributes; }
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll", SetLastError=true)] static extern bool OpenProcessToken(IntPtr proc,uint rights,out IntPtr token);
    [DllImport("advapi32.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern bool LookupPrivilegeValue(string system,string name,out long id);
    [DllImport("advapi32.dll", SetLastError=true)] static extern bool AdjustTokenPrivileges(IntPtr token,bool disable,ref Privileges desired,int size,out Privileges original,out int length);
    [DllImport("powrprof.dll", SetLastError=true)] static extern byte SetSuspendState(byte hibernate,byte force,byte disableWakeEvents);

    static void Suspend()
    {
        IntPtr token;
        if(!OpenProcessToken(GetCurrentProcess(),0x28,out token)) throw new Win32Exception();
        try
        {
            var desired=new Privileges{Count=1,Attributes=2};
            if(!LookupPrivilegeValue(null,"SeShutdownPrivilege",out desired.Id)) throw new Win32Exception();
            Privileges original;
            int length, size=Marshal.SizeOf(typeof(Privileges));
            if(!AdjustTokenPrivileges(token,false,ref desired,size,out original,out length) ||
               Marshal.GetLastWin32Error()==1300) throw new Win32Exception();
            try
            {
                if(SetSuspendState(0,0,0)==0) throw new Win32Exception();
            }
            finally
            {
                if(original.Count!=0) AdjustTokenPrivileges(token,false,ref original,size,out desired,out length);
            }
        }finally{CloseHandle(token);}
    }

    public static void Check()
    {
        if (IsPwrSuspendAllowed()==0) throw new Exception("当前电源配置不支持睡眠。");
        IntPtr ptr;
        uint err = PowerGetActiveScheme(IntPtr.Zero,out ptr);
        if(err!=0) throw new Win32Exception((int)err);
        Guid plan;
        try { plan = (Guid)Marshal.PtrToStructure(ptr, typeof(Guid)); }
        finally { LocalFree(ptr); }
        Guid group = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20");
        Guid key = new Guid("bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d");
        uint value;
        bool battery = SystemInformation.PowerStatus.PowerLineStatus==PowerLineStatus.Offline;
        err = battery ? PowerReadDCValueIndex(IntPtr.Zero,ref plan,ref group,ref key,out value)
                      : PowerReadACValueIndex(IntPtr.Zero,ref plan,ref group,ref key,out value);
        if(err!=0) throw new Win32Exception((int)err);
        if(value!=1) throw new Exception("请在当前电源计划的“睡眠”中启用“允许使用唤醒定时器”，并保持供电。");
    }

    internal sealed class Alarm : WaitHandle
    {
        internal Alarm(DateTime utc, bool wake)
        {
            if(utc.Kind!=DateTimeKind.Utc || utc<=DateTime.UtcNow) throw new ArgumentException("唤醒时间必须晚于现在。");
            SafeWaitHandle = CreateWaitableTimer(IntPtr.Zero,true,null);
            if(SafeWaitHandle.IsInvalid) throw new Win32Exception();
            long due = utc.ToFileTimeUtc();
            SetLastError(0);
            bool ok=SetWaitableTimer(SafeWaitHandle,ref due,0,IntPtr.Zero,IntPtr.Zero,wake);
            int error=Marshal.GetLastWin32Error();
            if(!ok || (wake && error==50))
            {
                Dispose();
                throw new Win32Exception(error);
            }
        }
        protected override void Dispose(bool explicitDispose)
        {
            if(explicitDispose && !SafeWaitHandle.IsClosed && !SafeWaitHandle.IsInvalid)
                CancelWaitableTimer(SafeWaitHandle);
            base.Dispose(explicitDispose);
        }
    }

    public static void SleepUntil(DateTime target, CancellationToken cancel, Action<string> report)
    {
        Check();
        using(var alarm=new Alarm(target,true))
        {
            cancel.ThrowIfCancellationRequested();
            report("定时器已设好，计划唤醒时间 " + target.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"));
            Suspend();
            if(DateTime.UtcNow < target.AddSeconds(-3)) report("已提前唤醒，仍按原定时间执行。可按“取消任务”结束。");
            WaitHandle.WaitAny(new WaitHandle[]{cancel.WaitHandle,alarm});
            cancel.ThrowIfCancellationRequested();
            if(DateTime.UtcNow > target.AddMinutes(30)) throw new Exception("唤醒已晚于计划超过 30 分钟，任务过期，未发送。");
        }
    }

    // The caller keeps the same worker thread throughout the sequence.
    public static void StayAwake(bool requested)
    {
        if(SetThreadExecutionState(requested ? 0x80000001u : 0x80000000u)==0 && requested)
            throw new Exception("无法保证执行期间电脑保持唤醒。");
    }
}
