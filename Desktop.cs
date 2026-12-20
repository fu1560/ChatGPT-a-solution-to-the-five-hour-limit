using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using Microsoft.Win32;

internal sealed class Conversation
{
    public Guid Id;
    public string Title, FileName;
    public DateTime Updated;
    public override string ToString()
    {
        return Updated.ToString("yyyy/MM/dd HH:mm") + "    " + Title + "   ·   " + Id.ToString("N").Substring(8,8);
    }
    public string Link { get { return "codex://threads/"+Id.ToString("D"); } }
    public string Arguments { get { return "exec --sandbox read-only resume --json --skip-git-repo-check "+Id.ToString("D")+" 继续"; } }

    static StreamReader Shared(string path)
    {
        return new StreamReader(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete),Encoding.UTF8);
    }
    public bool Exists() { return Id!=Guid.Empty && ReadId(FileName)==Id; }
    internal static Guid ReadId(string path)
    {
        if(!File.Exists(path)) return Guid.Empty;
        try
        {
            using(var reader=Shared(path))
            {
                var record=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(reader.ReadLine());
                var meta=(Dictionary<string,object>)record["payload"];
                return (string)record["type"]=="session_meta" ? Guid.Parse((string)meta["id"]) : Guid.Empty;
            }
        } catch { return Guid.Empty; }
    }
    public static Conversation[] ListLocal()
    {
        var root=Environment.GetEnvironmentVariable("CODEX_HOME");
        if(String.IsNullOrWhiteSpace(root)) root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        var index=Path.Combine(root,"session_index.jsonl");
        var dir=Path.Combine(root,"sessions");
        var all=new Dictionary<Guid, Conversation>();
        if(!Directory.Exists(dir)) return all.Values.ToArray();
        foreach(string path in Directory.EnumerateFiles(dir,"rollout-*.jsonl",SearchOption.AllDirectories))
        {
            // One conversation can have several rollout files with unrelated suffixes.
            var id=ReadId(path);
            if(id==Guid.Empty) continue;
            var time=File.GetLastWriteTime(path);
            if(!all.ContainsKey(id) || all[id].Updated<time)
                all[id]=new Conversation{Id=id,Updated=time,FileName=path,Title="本地会话"};
        }
        if(File.Exists(index))
        using(var input=Shared(index))
        {
            string row;
            var serializer=new JavaScriptSerializer();
            while((row=input.ReadLine())!=null)
            {
                try
                {
                    var data=serializer.Deserialize<Dictionary<string,object>>(row);
                    Conversation item;
                    if(data==null || !data.ContainsKey("id") || !data.ContainsKey("thread_name")) continue;
                    if(!all.TryGetValue(Guid.Parse((string)data["id"]),out item)) continue;
                    string name=Regex.Replace(Convert.ToString(data["thread_name"]),@"\s+"," ").Trim();
                    if(name.Length>0) item.Title=name.Length>85?name.Substring(0,85)+"…":name;
                } catch(ArgumentException) {} catch(FormatException) {} catch(InvalidOperationException) {}
            }
        }
        return all.Values.OrderByDescending(t=>t.Updated).ToArray();
    }
}

// Only keep event types and failure categories, never conversation contents or raw errors.
internal sealed class Submission
{
    readonly Guid id;
    bool matchingThread,started,completed,busy,failed;
    internal Submission(Guid id){this.id=id;}
    internal void Error(string line)
    {
        if(line==null)return;
        if(line.IndexOf("thread "+id.ToString("D")+" already has an active writer",StringComparison.OrdinalIgnoreCase)>=0)
            busy=true;
    }
    internal void Observe(string line)
    {
        if(String.IsNullOrEmpty(line) || line.Length>65536)return;
        try
        {
            var obj=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(line);
            if(obj==null || !obj.ContainsKey("type"))return;
            Guid actual;
            switch(obj["type"] as string)
            {
                case "thread.started":
                    matchingThread=obj.ContainsKey("thread_id") && Guid.TryParse(obj["thread_id"] as string,out actual) && actual==id;
                    break;
                case "turn.started": started=true;break;
                case "turn.completed": completed=true;break;
                case "turn.failed": failed=true;Error(line);break;
                case "error": Error(line);break;
            }
        }catch(ArgumentException){}catch(InvalidOperationException){}
    }
    internal string Failure(int code)
    {
        if(busy && !started && !completed && code!=0)
            return "目标会话正由桌面端或其他任务写入，命令行无法接管。请等会话空闲后再操作。程序不会重发。";
        if(code!=0 || failed || !matchingThread || !started || !completed)
            return "未确认目标会话完整返回（命令行退出码 "+code+"）。请查看原会话，程序不会重发。";
        return null;
    }
}

internal static class Desktop
{
    internal static string Fl {get{return LocalApps.Current.FlClash;}}
    internal static string Switch {get{return LocalApps.Current.CCSwitch;}}
    internal static string Sun {get{return LocalApps.Current.AweSun;}}
    internal static string SunUI {get{return LocalApps.Current.AweSunClient;}}
    internal static string Cli()
    {
        var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenAI","Codex","bin");
        var exe=Directory.Exists(dir)?Directory.EnumerateFiles(dir,"codex.exe",SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault():null;
        if(exe==null) throw new Exception("本机未找到 ChatGPT 附带的 Codex 命令行。");
        return exe;
    }
    internal static void Check(Conversation chat)
    {
        LocalApps.Current.Validate();
        Cli();
        using(var key=Registry.ClassesRoot.OpenSubKey("codex"))
            if(key==null) throw new Exception("未找到 ChatGPT 的 codex 链接注册。");
        if(chat==null || !chat.Exists()) throw new Exception("请刷新并选择可用的本地会话。");
    }
    internal static bool IsRunning(string step)
    {
        string path;
        switch(step)
        {
            case "FlClash": path=Fl; break;
            case "CC Switch": path=Switch; break;
            case "ChatGPT": path="ChatGPT.exe"; break;
            case "AweSun": path=SunUI; break;
            default: return false;
        }
        if(String.IsNullOrWhiteSpace(path))return false;
        bool found=false;
        int session;
        using(var current=Process.GetCurrentProcess()) session=current.SessionId;
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
        using(p)
        {
            if(found)continue;
            try{
                if(p.SessionId!=session)continue;
                string location=p.MainModule.FileName;
                found=step=="ChatGPT" ?
                    (location.IndexOf(@"\WindowsApps\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0 &&
                     location.EndsWith(@"__2p2nqsd0c76g0\app\ChatGPT.exe",StringComparison.OrdinalIgnoreCase)) :
                    String.Equals(location,path,StringComparison.OrdinalIgnoreCase);
            }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        return found;
    }

    internal static string RunningSummary()
    {
        return String.Join("   ",Sequence.Apps.Select(step=>step+(IsRunning(step)?" 已运行":" 未检测到")));
    }

    internal static IntPtr Window(string path)
    {
        foreach(var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
        using(process)
        {
            try{
                if(process.SessionId==Process.GetCurrentProcess().SessionId && process.MainWindowHandle!=IntPtr.Zero &&
                   String.Equals(process.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))
                    return process.MainWindowHandle;
            }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        return IntPtr.Zero;
    }
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    static void Launch(string path)
    {
        var handle=Window(path==Sun?SunUI:path);
        if(handle!=IntPtr.Zero)
        {
            if(IsIconic(handle)) ShowWindowAsync(handle,9);
            return;
        }
        using(var proc=Process.Start(new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=true})){}
    }

    [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr table,ref int size,bool sort,int family,int kind,uint reserved);
    // MIB_TCPTABLE_OWNER_PID, AF_INET and TCP_TABLE_OWNER_PID_LISTENER.
    internal static bool ProxyReady()
    {
        using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
        {
            if(key==null || !Object.Equals(key.GetValue("ProxyEnable"),1)) return false;
            var server=Convert.ToString(key.GetValue("ProxyServer"));
            var match=Regex.Match(server,@"^(?:127\.0\.0\.1|localhost):([0-9]{1,5})$",RegexOptions.IgnoreCase);
            if(!match.Success) return false;
            int port=Int32.Parse(match.Groups[1].Value);
            int size=0;
            if(GetExtendedTcpTable(IntPtr.Zero,ref size,false,2,3,0)!=122) return false;
            IntPtr table=Marshal.AllocHGlobal(size);
            try
            {
                if(GetExtendedTcpTable(table,ref size,false,2,3,0)!=0) return false;
                int count=Marshal.ReadInt32(table);
                for(int row=0;row<count;row++)
                {
                    int offset=4+24*row;
                    int bound=Marshal.ReadInt32(table,offset+4);
                    int listening=(ushort)IPAddress.NetworkToHostOrder(Marshal.ReadInt16(table,offset+8));
                    if(listening!=port || (bound!=0 && bound!=0x0100007f)) continue;
                    try
                    {
                        using(var owner=Process.GetProcessById(Marshal.ReadInt32(table,offset+20)))
                            if(owner.ProcessName.Equals("FlClashCore",StringComparison.OrdinalIgnoreCase)) return true;
                    }catch(ArgumentException){}catch(InvalidOperationException){}
                }
            }finally{ Marshal.FreeHGlobal(table); }
            return false;
        }
    }

    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
    static bool Interactive()
    {
        var desk=OpenInputDesktop(0,false,1);
        if(desk==IntPtr.Zero) return false;
        CloseDesktop(desk);
        return true;
    }

    internal static bool StartShape(string label, double width, double height, double right, double bottom)
    {
        return (label=="" || label=="00:00:00" || label=="启动" || label=="开始" || label=="Start")
            && width>=48 && width<=68 && height>=48 && height<=68 && right>=0 && right<=46 && bottom>=0 && bottom<=46;
    }

    static AutomationElement FindPlay(IntPtr hwnd)
    {
        var root=AutomationElement.FromHandle(hwnd);
        var box=root.Current.BoundingRectangle;
        var factor=Math.Max(1.0,GetDpiForWindow(hwnd)/96.0);
        var buttons=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));
        bool dashboard=false;
        var choices=new List<AutomationElement>();
        foreach(AutomationElement button in buttons)
        {
            var b=button.Current;
            if(b.IsOffscreen || !b.IsEnabled) continue;
            string label=b.Name.Trim();
            if(label.StartsWith("系统代理") || label.StartsWith("System proxy",StringComparison.OrdinalIgnoreCase)) dashboard=true;
            var rect=b.BoundingRectangle;
            double right=(box.Right-rect.Right)/factor, bottom=(box.Bottom-rect.Bottom)/factor;
            if(right<50 && bottom<50 && Regex.IsMatch(label,@"^\d+:\d\d:\d\d$") && label!="00:00:00") return null;
            if(StartShape(label,rect.Width/factor,rect.Height/factor,right,bottom)) choices.Add(button);
        }
        return dashboard && choices.Count==1 ? choices[0] : null;
    }
    static bool StartProxy(CancellationToken cancel)
    {
        var handle=Window(Fl);
        if(handle==IntPtr.Zero || !Interactive()) return false;
        try
        {
            var first=FindPlay(handle);
            if(first==null) return false;
            Pause(1,cancel);
            var second=FindPlay(handle);
            object pattern;
            if(second==null || !Automation.Compare(first,second) || !second.TryGetCurrentPattern(InvokePattern.Pattern,out pattern)) return false;
            if(ProxyReady() || !Interactive() || Window(Fl)!=handle) return false;
            cancel.ThrowIfCancellationRequested();
            ((InvokePattern)pattern).Invoke();
            return true;
        } catch(ElementNotAvailableException){ return false; }
          catch(UnauthorizedAccessException){return false;}
          catch(COMException){return false;}
    }
    internal static void Pause(int seconds,CancellationToken cancel)
    {
        if(cancel.WaitHandle.WaitOne(TimeSpan.FromSeconds(seconds))) cancel.ThrowIfCancellationRequested();
    }
    static void EnsureProxy(Action<string> report, CancellationToken cancel)
    {
        Launch(Fl);
        for(int retry=0;retry<12 && !ProxyReady();retry++) Pause(1,cancel);
        if(ProxyReady()) {report("检测到 FlClash 系统代理正在监听，保持开启。");return;}
        report("等待代理就绪。如已锁屏，请解锁并打开 FlClash 仪表盘。");
        bool invoked=false;
        var limit=Stopwatch.StartNew();
        while(limit.Elapsed.TotalMinutes<15)
        {
            cancel.ThrowIfCancellationRequested();
            if(ProxyReady()) {report("FlClash 系统代理已就绪。");return;}
            if(!invoked && StartProxy(cancel))
            {
                invoked=true;
                report("已调用一次启动按钮，等待系统代理端口就绪。");
            }
            Pause(3,cancel);
        }
        throw new Exception("15 分钟内未能确认代理。请检查 FlClash 的系统代理和仪表盘。");
    }

    static void OpenChat(Conversation chat)
    {
        if(!chat.Exists()) throw new Exception("所选会话已不可用，停止执行。");
        using(var p=Process.Start(new ProcessStartInfo(chat.Link){UseShellExecute=true})){}
    }

    static void LaunchChatApp()
    {
        if(IsRunning("ChatGPT"))return;
        // Keep the selected conversation unloaded until the CLI has finished writing.
        string explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
        using(var p=Process.Start(new ProcessStartInfo(explorer,@"shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App"){UseShellExecute=true})){}
    }

    internal static void Submit(Conversation chat,Action<string> report,CancellationToken cancel)
    {
        Check(chat);
        if(!ProxyReady()) throw new Exception("提交前发现代理已断开，未发送。");
        var info=new ProcessStartInfo(Cli(),chat.Arguments){
            WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,
            RedirectStandardError=true,RedirectStandardOutput=true,
            StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
        };
        using(var p=new Process{StartInfo=info})
        {
            var receipt=new Submission(chat.Id);
            p.OutputDataReceived+=(s,e)=>receipt.Observe(e.Data);
            p.ErrorDataReceived+=(s,e)=>receipt.Error(e.Data);
            cancel.ThrowIfCancellationRequested();
            if(!p.Start()) throw new Exception("命令行启动失败。");
            p.StandardInput.Close();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            report("正在连接目标会话，等待命令行确认。此时取消不能保证撤回。");
            var time=Stopwatch.StartNew();
            while(!p.WaitForExit(500))
            {
                if(cancel.IsCancellationRequested || time.Elapsed.TotalMinutes>=30)
                    throw new Exception("已停止等待，命令行可能仍在处理。请在所选会话中核实，程序不会重发。");
            }
            p.WaitForExit(); // Flush both asynchronous readers before checking the receipt.
            string problem=receipt.Failure(p.ExitCode);
            if(problem!=null)throw new Exception(problem);
        }
        report("已确认目标会话 ID 和本轮执行完成。");
        try{OpenChat(chat);}catch(Exception){report("提交已完成，未能自动打开目标会话。请手动打开查看。");}
    }

    internal static void RunStep(string step,Conversation chat,Action<string> report,CancellationToken cancel,bool appsOnly)
    {
        switch(step)
        {
            case "FlClash": EnsureProxy(report,cancel); break;
            case "CC Switch": Launch(Switch); break;
            case "ChatGPT":
                if(appsOnly)OpenChat(chat);
                else LaunchChatApp();
                break;
            case "AweSun": Launch(Sun); break;
            case "继续": Submit(chat,report,cancel); return;
            default: throw new InvalidOperationException(step);
        }
        for(int retry=0;retry<=30;retry++)
        {
            cancel.ThrowIfCancellationRequested();
            if(IsRunning(step))
            {
                report(step+" 进程已确认。");
                return;
            }
            if(retry<30) Pause(1,cancel);
        }
        throw new Exception("30 秒内未确认 "+step+" 进程，已停止后续步骤。请检查程序路径和权限。");
    }
}
