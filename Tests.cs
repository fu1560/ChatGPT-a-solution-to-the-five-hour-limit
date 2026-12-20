using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;

internal static class Tests
{
    static int count;
    static void Assert(bool ok,string test)
    {
        if(!ok)throw new Exception(test);
        Console.WriteLine("PASS "+test);
        count++;
    }
    [STAThread] public static void Main()
    {
        foreach(string s in new[]{null,"","0","000000","-1","1.1","1000000","2x","1 2","3\n"})
        {
            bool blocked=false;
            try {Sequence.Minutes(s);}catch(ArgumentException){blocked=true;}
            Assert(blocked,"invalid input "+s);
        }
        foreach(var n in new[]{1,2,120,999999})
            Assert(Sequence.Minutes(n.ToString())==n && DateTime.UtcNow.AddMinutes(n).ToFileTimeUtc()>0,"minutes "+n);
        var events=new List<string>();
        int seconds=0;
        Sequence.Execute(step=>events.Add(step+"@"+seconds),delay=>seconds+=delay,CancellationToken.None);
        Assert(String.Join(",",events)=="FlClash@300,CC Switch@300,ChatGPT@300,AweSun@300,继续@420","order, delays and one submission");
        events.Clear();
        Sequence.RunApps(events.Add,CancellationToken.None);
        Assert(String.Join(",",events)=="FlClash,CC Switch,ChatGPT,AweSun","app rehearsal without submit");
        string xml="<Event><EventData><Data Name='SleepTime'>2000-01-01T12:00:00Z</Data><Data Name='WakeTime'>2000-01-01T12:02:00Z</Data><Data Name='WakeSourceType'>6</Data><Data Name='WakeTimerOwner'>Automatic.exe</Data></EventData></Event>";
        var sample=WakeHistory.Parse(xml,"Automatic.exe");
        var scheduled=new DateTime(2000,1,1,12,0,0,DateTimeKind.Utc);
        Assert(sample.Matches(scheduled,scheduled.AddMinutes(2)),"wake owned by this program");
        Assert(!sample.Matches(scheduled,scheduled.AddMinutes(3)),"early wake cannot verify later timer");
        Assert(!sample.Matches(scheduled.AddMinutes(1),scheduled.AddMinutes(2)),"ignore older sleep");
        Assert(!WakeHistory.Parse(xml,"unrelated.exe").OurTimer,"reject other timer owners");
        Assert(!WakeHistory.Parse(xml.Replace(">6<",">2<"),"Automatic.exe").OurTimer,"reject manual wake");
        Assert(WakeHistory.Parse("<Event/>","Automatic.exe")==null,"unavailable wake evidence");
        foreach(int stage in new[]{300,420})
        using(var source=new CancellationTokenSource())
        {
            events.Clear();
            seconds=0;
            try {Sequence.Execute(events.Add,s=>{seconds+=s;if(seconds==stage)source.Cancel();},source.Token);}
            catch(OperationCanceledException){}
            Assert(events.Count==(stage==300?0:4) && !events.Contains("继续"),"cancel before submit "+stage);
        }
        events.Clear();
        try {Sequence.Execute(step=>{events.Add(step);if(step=="FlClash")throw new TimeoutException();},s=>{},CancellationToken.None);}
        catch(TimeoutException){}
        Assert(events.Count==1,"failure stops sequence");
        Assert(Desktop.StartShape("",56,56,16,16) && Desktop.StartShape("00:00:00",56,56,24,25),"play shape");
        Assert(!Desktop.StartShape("00:01:59",56,56,16,16) && !Desktop.StartShape("",130,56,16,16)
            && !Desktop.StartShape("",56,56,16,300),"reject pause and wrong location");
        Assert(!new Conversation().Exists(),"missing thread rejected");
        var guid=Guid.NewGuid();
        var receipt=new Submission(guid);
        receipt.Error("thread-store conflict: thread "+guid+" already has an active writer");
        Assert(receipt.Failure(1).Contains("写入"),"report active writer without retry");
        receipt=new Submission(guid);
        receipt.Observe("not json");
        Assert(receipt.Failure(0)!=null,"no success from exit code alone");
        receipt.Observe("{\"type\":\"thread.started\",\"thread_id\":\""+guid+"\"}");
        receipt.Observe("{\"type\":\"turn.started\"}");
        Assert(receipt.Failure(0)!=null,"incomplete response");
        receipt.Observe("{\"type\":\"turn.completed\"}");
        Assert(receipt.Failure(0)==null,"completed matching thread");
        Assert(receipt.Failure(1)!=null,"exit failure after progress");
        receipt.Observe("{\"type\":\"thread.started\",\"thread_id\":\""+Guid.NewGuid()+"\"}");
        Assert(receipt.Failure(0)!=null,"wrong thread rejected");
        var mock=new Conversation {Id=guid};
        Assert(mock.Arguments.Contains(mock.Id.ToString()+" 继续") && mock.Link.EndsWith(mock.Id.ToString()),"same ID for open and submit");
        Assert(!new LocalApps().Ready,"no bundled paths");
        Assert(LocalApps.DataDirectory.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)+System.IO.Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"user-specific data directory");
        Assert(!LocalApps.IsAppPath("FlClash.exe","FlClash.exe"),"reject relative paths");
        Assert(!LocalApps.IsAppPath(@"\\server\share\FlClash.exe","FlClash.exe"),"reject network paths");
        Assert(!LocalApps.IsAppPath(System.IO.Path.Combine(Environment.SystemDirectory,"notepad.exe"),"cc-switch.exe"),"reject wrong executable");
        Console.WriteLine(count+" tests passed. No power transition or message.");
    }
}
