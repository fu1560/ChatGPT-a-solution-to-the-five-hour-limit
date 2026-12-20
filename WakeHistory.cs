using System;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Xml;

// Check the actual Windows wake source, independently of the app's timer.
internal sealed class WakeHistory
{
    internal DateTime SleepUtc, WakeUtc;
    internal bool OurTimer;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern uint QueryDosDevice(string drive,StringBuilder buffer,int length);

    static string ExpectedOwner()
    {
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Automatic.exe");
        string drive=Path.GetPathRoot(path).TrimEnd('\\');
        var device=new StringBuilder(1024);
        if(QueryDosDevice(drive,device,device.Capacity)==0) return path;
        return device.ToString()+path.Substring(drive.Length);
    }

    internal static WakeHistory Parse(string xml,string owner)
    {
        var doc=new XmlDocument{XmlResolver=null};
        doc.LoadXml(xml);
        Func<string,string> get=key=>{
            var node=doc.SelectSingleNode("//*[local-name()='EventData']/*[@Name='"+key+"']");
            return node==null ? "" : node.InnerText;
        };
        DateTime sleep,wake;
        const DateTimeStyles utc=DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal;
        if(!DateTime.TryParse(get("SleepTime"),CultureInfo.InvariantCulture,utc,out sleep) ||
           !DateTime.TryParse(get("WakeTime"),CultureInfo.InvariantCulture,utc,out wake) || wake<=sleep) return null;
        return new WakeHistory{SleepUtc=sleep,WakeUtc=wake,OurTimer=get("WakeSourceType")=="6" &&
            !String.IsNullOrEmpty(owner) && String.Equals(owner,get("WakeTimerOwner"),StringComparison.OrdinalIgnoreCase)};
    }

    internal bool Matches(DateTime start,DateTime target)
    {
        return OurTimer && SleepUtc>=start.AddSeconds(-1) && SleepUtc<target &&
            WakeUtc>=target.AddSeconds(-5) && WakeUtc<=target.AddMinutes(2);
    }

    internal string Summary()
    {
        var duration=TimeSpan.FromSeconds(Math.Round((WakeUtc-SleepUtc).TotalSeconds));
        return SleepUtc.ToLocalTime().ToString("MM-dd HH:mm:ss")+" 睡眠，"+
            WakeUtc.ToLocalTime().ToString("MM-dd HH:mm:ss")+" 唤醒，间隔 "+
            ((long)duration.TotalMinutes)+" 分 "+duration.Seconds+" 秒。";
    }

    internal static WakeHistory Latest(bool ownOnly)
    {
        try
        {
            string owner=ExpectedOwner();
            var q=new EventLogQuery("System",PathType.LogName,
                "*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1]]"){ReverseDirection=true};
            using(var r=new EventLogReader(q))
                for(int i=0;i<16;i++)
                    using(var evt=r.ReadEvent())
                    {
                        if(evt==null)break;
                        WakeHistory row=Parse(evt.ToXml(),owner);
                        if(row!=null && (!ownOnly || row.OurTimer))return row;
                        if(!ownOnly)break;
                    }
        }catch(EventLogException){}catch(UnauthorizedAccessException){}catch(XmlException){}catch(System.Security.SecurityException){}
        return null;
    }

    internal static bool Verify(DateTime start,DateTime target,Action<string> report,System.Threading.CancellationToken stop)
    {
        // Event 1 may not yet have been written when SetSuspendState returns.
        for(int attempt=0;attempt<12;attempt++)
        {
            stop.ThrowIfCancellationRequested();
            var row=Latest(false);
            if(row!=null && row.Matches(start,target))
            {
                report("Windows 已确认由 Automatic.exe 唤醒。"+row.Summary());
                return true;
            }
            if(attempt<11) Desktop.Pause(1,stop);
        }
        report("计时已结束，未能从 Windows 日志确认本次唤醒源。可能提前唤醒或记录尚未写入。");
        return false;
    }
}
