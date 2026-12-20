using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Diagnostics;

internal static class Sequence
{
    public static int Minutes(string raw)
    {
        if(raw==null || !Regex.IsMatch(raw,@"\A[0-9]{1,6}\z") || Int32.Parse(raw)==0)
            throw new ArgumentException("请输入 1 到 999999 之间的整数分钟数。");
        return Int32.Parse(raw);
    }
    internal static readonly string[] Apps={"FlClash","CC Switch","ChatGPT","AweSun"};
    public static void RunApps(Action<string> run,CancellationToken token)
    {
        foreach(var step in Apps)
        {
            token.ThrowIfCancellationRequested();
            run(step);
        }
    }
    public static void Execute(Action<string> run,Action<int> wait,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        wait(300);
        RunApps(run,token);
        token.ThrowIfCancellationRequested();
        wait(120);
        token.ThrowIfCancellationRequested();
        run("继续");
    }
}

internal sealed class WakeForm:Form
{
    static readonly string BasePath=LocalApps.DataDirectory;
    static readonly string Settings=Path.Combine(BasePath,"minutes.txt");
    static readonly string LogPath=Path.Combine(BasePath,"automatic.log");
    readonly Color ink=Color.FromArgb(26,46,66), accent=Color.FromArgb(1,105,102);
    readonly TextBox minutes=new TextBox(), log=new TextBox();
    readonly ComboBox chats=new ComboBox();
    readonly Label time=new Label(), detail=new Label(), status=new Label();
    readonly Button paths=new Button(), start=new Button(), refresh=new Button(), check=new Button(), stop=new Button(), test=new Button(), preview=new Button();
    readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer();
    CancellationTokenSource running;
    DateTime target;
    bool confirmed, previewing;
    public WakeForm()
    {
        AutoScaleMode=AutoScaleMode.Dpi;
        AutoScaleDimensions=new SizeF(96F,96F);
        Font=new Font("Microsoft YaHei UI",10);
        ForeColor=ink;
        BackColor=Color.FromArgb(245,248,250);
        FormBorderStyle=FormBorderStyle.FixedSingle;
        StartPosition=FormStartPosition.CenterScreen;
        MaximizeBox=false;
        ClientSize=new Size(700,584);
        Text="定时唤醒  ·  Automatic 分享版";
        Add(new Label(),"定时唤醒",28,20,245,42,20,true);
        ButtonAt(paths,"应用路径",254,23,114,34,false);
        paths.Click+=(s,e)=>{
            using(var dialog=new AppPathsForm())
                if(dialog.ShowDialog(this)==DialogResult.OK)LoadList();
        };
        Add(status,"尚未安排",389,26,281,30,11,true);
        status.TextAlign=ContentAlignment.MiddleRight;
        status.ForeColor=accent;
        Add(new Label(),"睡眠时长（分钟）",30,77,200,24,10,true);
        Add(new Label(),"预计唤醒时间（本机时间）",264,77,365,24,10,true);
        string saved="";
        try {saved=File.ReadAllText(Settings).Trim();Sequence.Minutes(saved);} catch {saved="2";}
        Add(minutes,saved,31,106,185,36,15,false);
        Add(time,"",264,103,385,39,15,true);
        time.ForeColor=accent;
        Add(new Label(),"输入 1 至 999999。确认后立即睡眠，请保持供电。",30,148,634,25,9,false);
        Add(new Label(),"要发送“继续”的本地 ChatGPT 会话",30,187,607,25,10,true);
        chats.DropDownStyle=ComboBoxStyle.DropDownList;
        chats.DropDownWidth=820;
        Add(chats,"",31,217,531,30,10,false);
        ButtonAt(refresh,"刷新",572,215,96,32,false);
        Add(detail,"",30,251,640,26,9,false);
        Add(new Label(),"唤醒  →  等 5 分钟  →  FlClash 代理  →  CC Switch  →  ChatGPT  →  AweSun",30,293,650,27,10,true);
        Add(new Label(),"再等 2 分钟，向所选会话提交一次“继续”。保留 Windows 锁屏和向日葵验证设置。",30,325,650,28,9,false);
        Add(log,"",31,366,637,127,9,false);
        log.Multiline=true;
        log.ReadOnly=true;
        log.Height=127;
        log.BackColor=Color.White;
        log.ScrollBars=ScrollBars.Vertical;
        log.BorderStyle=BorderStyle.FixedSingle;
        ButtonAt(check,"只检查环境",31,515,110,43,false);
        ButtonAt(test,"仅测唤醒",149,515,100,43,false);
        ButtonAt(preview,"联调应用",257,515,105,43,false);
        ButtonAt(stop,"取消任务",370,515,105,43,false);
        ButtonAt(start,"下一步 · 确认睡眠",483,515,185,43,true);
        stop.Enabled=false;
        start.Click+=(s,e)=>Schedule(false);
        test.Click+=(s,e)=>Schedule(true);
        preview.Click+=(s,e)=>TryApps();
        check.Click+=(s,e)=>Preflight();
        refresh.Click+=(s,e)=>LoadList();
        stop.Click+=(s,e)=>{ if(running!=null){running.Cancel(); stop.Enabled=false;status.Text="正在取消";} };
        minutes.TextChanged+=(s,e)=>UpdateTime();
        chats.SelectedIndexChanged+=(s,e)=>UpdateChoice();
        clock.Interval=1000;
        clock.Tick+=(s,e)=>UpdateTime();
        clock.Start();
        LoadList();
        UpdateTime();
        FormClosing+=(s,e)=>{
            if(running!=null && e.CloseReason==CloseReason.UserClosing){
                e.Cancel=true;
                MessageBox.Show(this,"任务正在执行，请先按“取消任务”。",Text);
            }
        };
    }
    void Add(Control c,string txt,int x,int y,int w,int h,float size,bool bold)
    {
        c.Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular);
        c.Text=txt;
        c.SetBounds(x,y,w,h);
        if(c is Label) ((Label)c).TextAlign=ContentAlignment.MiddleLeft;
        Controls.Add(c);
    }
    void ButtonAt(Button b,string txt,int x,int y,int w,int h,bool primary)
    {
        Add(b,txt,x,y,w,h,10,true);
        b.FlatStyle=FlatStyle.Flat;
        b.FlatAppearance.BorderSize=primary?0:1;
        b.FlatAppearance.BorderColor=Color.FromArgb(195,210,216);
        b.BackColor=primary?accent:Color.White;
        b.ForeColor=primary?Color.White:ink;
    }
    Conversation Selected { get{return chats.SelectedItem as Conversation;} }
    void LoadList()
    {
        chats.Items.Clear();
        try {
            chats.Items.AddRange(Conversation.ListLocal());
            log.Text="已找到 "+chats.Items.Count+" 个本地会话。请选择本次目标，点击“只检查环境”可预检，电脑不会睡眠。";
            if(!LocalApps.Current.Ready) log.AppendText("\r\n首次使用请点“应用路径”选择本机程序。仅测唤醒无需设置。");
            var previous=WakeHistory.Latest(true);
            if(previous!=null) log.AppendText("\r\n最近一次由本程序唤醒    "+previous.Summary());
            log.AppendText("\r\n"+Desktop.RunningSummary()+"\r\n“联调应用”可立即测试启动顺序，不睡眠、不发送消息。");
        }catch(Exception ex){log.Text=ex.Message;}
        chats.SelectedIndex=-1;
        UpdateChoice();
    }
    void UpdateChoice()
    {
        detail.Text=Selected==null?"每次需重新选择，程序不会自动使用最近聊天。":"会话 ID   "+Selected.Id;
    }
    void UpdateTime()
    {
        if(previewing){time.Text="联调中 · 不睡眠";return;}
        try {time.Text=(running==null?DateTime.UtcNow.AddMinutes(Sequence.Minutes(minutes.Text)):target).ToLocalTime().ToString("yyyy-MM-dd   HH:mm:ss");}
        catch(ArgumentException){time.Text="请输入有效分钟数";}
    }

    bool Preflight()
    {
        try{
            int n=Sequence.Minutes(minutes.Text);
            Power.Check();
            Desktop.Check(Selected);
            log.Text="分钟数 "+n+"，睡眠和定时器策略可用。已找到四个应用的入口、命令行和目标会话。\r\n"
                +(Desktop.ProxyReady()?"FlClash 系统代理正在监听。":"暂未确认代理。建议睡眠前在 FlClash 开启系统代理并保持运行。")
                +"\r\n"+Desktop.RunningSummary()+"\r\n仅检查环境，未执行睡眠、启动或消息提交。";
            return true;
        }catch(Exception ex){log.Text="检查未通过    "+ex.Message;return false;}
    }
    void Busy(bool active)
    {
        paths.Enabled=minutes.Enabled=chats.Enabled=refresh.Enabled=check.Enabled=start.Enabled=test.Enabled=preview.Enabled=!active;
        stop.Enabled=active;
    }
    void TryApps()
    {
        if(running!=null)return;
        var chat=Selected;
        try{Desktop.Check(chat);}catch(Exception ex){log.Text=ex.Message;return;}
        string prompt="立即启动或复用 FlClash、CC Switch、ChatGPT 和 AweSun。若代理未开启，会尝试开启。\r\n\r\n打开会话   "+
            chat.Title+"\r\n"+chat.Id+"\r\n\r\n跳过睡眠和两段等待，不修改验证码，不发送消息。开始联调吗？";
        if(MessageBox.Show(this,prompt,"联调应用",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
            BeginJob(chat,false,true);
    }
    void Schedule(bool wakeOnly)
    {
        if(running!=null || (!wakeOnly && !Preflight())) return;
        int n;
        try {n=Sequence.Minutes(minutes.Text); Power.Check();}
        catch(Exception ex){log.Text=ex.Message;return;}
        Conversation chat=Selected;
        string msg=wakeOnly ? "仅测试定时唤醒。确认后电脑立即睡眠 "+n+" 分钟。请保存工作并保持供电。\r\n\r\n本次不会启动其他应用或发送消息。现在开始测试吗？" :
            "立即睡眠 "+n+" 分钟，保留当前桌面。\r\n\r\n目标会话   "+chat.Title+"\r\n"+chat.Id+
            "\r\n\r\n唤醒 5 分钟后按顺序启动应用，再等 2 分钟，用只读模式发送一次“继续”。这会让所选会话继续执行，可能消耗额度。\r\n\r\n"+
            (Desktop.ProxyReady()?"":"当前未检测到 FlClash 代理，唤醒后可能需要解锁并手动开启。\r\n\r\n")+
            "请保持供电，并确保目标会话空闲。提交成功后才打开目标会话。现在开始吗？";
        if(MessageBox.Show(this,msg,"确认本次任务",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
        target=DateTime.UtcNow.AddMinutes(n);
        try{Directory.CreateDirectory(BasePath);File.WriteAllText(Settings,n.ToString(),Encoding.ASCII);}
        catch(Exception ex){log.Text="保存失败，未睡眠。"+ex.Message; return;}
        BeginJob(chat,wakeOnly,false);
    }
    void BeginJob(Conversation chat,bool wakeOnly,bool appsOnly)
    {
        previewing=appsOnly;
        running=new CancellationTokenSource();
        confirmed=false;
        Busy(true);
        log.Clear();
        status.Text=appsOnly?"联调应用中":"等待定时唤醒";
        UpdateTime();
        var worker=new Thread(new ThreadStart(()=>Run(chat,running.Token,wakeOnly,appsOnly)));
        worker.IsBackground=true;
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }
    void Report(string message)
    {
        string line=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"   "+message+Environment.NewLine;
        try{Directory.CreateDirectory(BasePath);File.AppendAllText(LogPath,line,Encoding.UTF8);}catch(IOException){}catch(UnauthorizedAccessException){}
        BeginInvoke(new Action(()=>log.AppendText(line)));
    }
    void Run(Conversation chat,CancellationToken token,bool wakeOnly,bool appsOnly)
    {
        string outcome="任务已停止";
        try
        {
            var started=DateTime.UtcNow;
            if(!appsOnly) Power.SleepUntil(target,token,Report);
            Power.StayAwake(true);
            Action<string> run=step=>{
                Report(step=="继续"?"准备向指定会话提交“继续”。":"启动或复用 "+step);
                Desktop.RunStep(step,chat,Report,token,appsOnly);
                if(step=="继续") confirmed=true;
            };
            if(appsOnly)
            {
                Report("联调开始。本次不睡眠，不发送消息。");
                Sequence.RunApps(run,token);
                outcome="应用联调完成";
                confirmed=true;
                Report("已确认四个进程。请核对 ChatGPT 打开的会话。未发送消息。");
                return;
            }
            var elapsed=Stopwatch.StartNew();
            BeginInvoke(new Action(()=>status.Text="正在核对唤醒来源"));
            bool verified=WakeHistory.Verify(started,target,Report,token);
            if(wakeOnly)
            {
                outcome=verified?"定时唤醒验证成功":"计时结束 · 来源未确认";
                confirmed=true;
                Report("本次未启动应用或发消息。");
                return;
            }
            BeginInvoke(new Action(()=>status.Text="正在执行"));
            Sequence.Execute(run,seconds=>{
                TimeSpan left=TimeSpan.FromSeconds(seconds);
                if(seconds==300) left-=elapsed.Elapsed;
                if(left<=TimeSpan.Zero)return;
                Report("预计 "+DateTime.Now.Add(left).ToString("HH:mm:ss")+" 执行下一步。");
                if(token.WaitHandle.WaitOne(left))token.ThrowIfCancellationRequested();
            },token);
            outcome="任务完成";
            Report("Codex 已成功结束，请在所选 ChatGPT 会话中查看回复。");
        }
        catch(OperationCanceledException){ outcome="已取消"; Report("已取消后续步骤。"); }
        catch(Exception ex){ Report("任务停止。"+ex.Message); }
        finally
        {
            Power.StayAwake(false);
            BeginInvoke(new Action(()=>{
                status.Text=outcome;
                running.Dispose();
                running=null;
                previewing=false;
                Busy(false);
                chats.SelectedIndex=-1;
                UpdateTime();
                if(!confirmed && outcome=="任务已停止") System.Media.SystemSounds.Exclamation.Play();
            }));
        }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) clock.Dispose();
        base.Dispose(disposing);
    }
}

internal static class Entry
{
    [STAThread] public static void Main()
    {
        bool first;
        using(var gate=new Mutex(true,@"Local\AutomaticWake_Share",out first))
        {
            if(!first){MessageBox.Show("本程序已打开，请从任务栏返回已有窗口。");return;}
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new WakeForm());
        }
    }
}
