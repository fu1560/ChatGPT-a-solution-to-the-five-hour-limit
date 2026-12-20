using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

// The archive never supplies executable paths or account data.
internal sealed class LocalApps
{
    internal static readonly string DataDirectory = UserDirectory();
    static readonly string Config = Path.Combine(DataDirectory, "apps.txt");
    internal static LocalApps Current { get; private set; }
    internal string FlClash, CCSwitch, AweSun, AweSunClient;

    static string UserDirectory()
    {
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if(String.IsNullOrEmpty(local)) throw new DirectoryNotFoundException("无法定位本地用户目录。");
        return Path.Combine(local,"AutomaticWake");
    }

    static LocalApps()
    {
        Current=new LocalApps();
        try
        {
            if(!File.Exists(Config))return;
            var lines=File.ReadAllLines(Config,Encoding.UTF8);
            if(lines.Length==4)
                Current=new LocalApps{FlClash=lines[0],CCSwitch=lines[1],AweSun=lines[2],AweSunClient=lines[3]};
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
    }

    internal static bool IsAppPath(string path,string expected)
    {
        if(String.IsNullOrWhiteSpace(path) || path.Length<4 || path[1]!=':' || path[2]!='\\' ||
           !Char.IsLetter(path[0]) || path.IndexOf(':',2)>=0 || path.IndexOfAny(Path.GetInvalidPathChars())>=0)
            return false;
        try
        {
            return String.Equals(Path.GetFileName(path),expected,StringComparison.OrdinalIgnoreCase)
                && new DriveInfo(path.Substring(0,3)).DriveType==DriveType.Fixed && File.Exists(path);
        }
        catch(ArgumentException){return false;}
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
        catch(NotSupportedException){return false;}
    }

    internal bool Ready
    {
        get {return IsAppPath(FlClash,"FlClash.exe") && IsAppPath(CCSwitch,"cc-switch.exe") &&
            IsAppPath(AweSun,"AweSun.exe") && IsAppPath(AweSunClient,"AweSun.exe");}
    }
    internal void Validate()
    {
        if(!Ready) throw new InvalidOperationException("请点“应用路径”，检查四项本地 EXE 文件。");
    }

    internal void Save()
    {
        Validate();
        Directory.CreateDirectory(DataDirectory);
        File.WriteAllLines(Config,new[]{FlClash,CCSwitch,AweSun,AweSunClient},Encoding.UTF8);
        Current=this;
    }
}

internal sealed class AppPathsForm:Form
{
    readonly TextBox[] paths=new TextBox[4];
    readonly string[] names={"FlClash.exe","cc-switch.exe","AweSun.exe","AweSun.exe"};
    internal AppPathsForm()
    {
        Text="应用路径";
        AutoScaleMode=AutoScaleMode.Dpi;
        AutoScaleDimensions=new SizeF(96,96);
        Font=new Font("Microsoft YaHei UI",10);
        ClientSize=new Size(680,332);
        FormBorderStyle=FormBorderStyle.FixedDialog;
        StartPosition=FormStartPosition.CenterParent;
        MaximizeBox=MinimizeBox=false;
        BackColor=Color.FromArgb(245,248,250);
        ForeColor=Color.FromArgb(26,46,66);
        var apps=LocalApps.Current;
        string[] values={apps.FlClash,apps.CCSwitch,apps.AweSun,apps.AweSunClient};
        string[] labels={"FlClash","CC Switch","向日葵启动程序","向日葵界面进程"};
        Controls.Add(new Label{Text="只选择本机可信的程序。设置保存在当前用户的本地数据目录。",Left=20,Top=18,Width=638,Height=26});
        for(int i=0;i<4;i++)
        {
            int row=i, y=56+44*i;
            Controls.Add(new Label{Text=labels[i],Left=20,Top=y+3,Width=124,Height=27});
            paths[i]=new TextBox{Left=145,Top=y,Width=420,Text=values[i],ReadOnly=true,BackColor=Color.White};
            Controls.Add(paths[i]);
            var select=new Button{Left=577,Top=y-2,Width=80,Height=31,Text="浏览…"};
            select.Click+=(s,e)=>Browse(row);
            Controls.Add(select);
        }
        Controls.Add(new Label{Text="向日葵界面进程通常位于 flutter 子目录。ChatGPT 桌面版和 Codex 由程序自动查找。",Left=20,Top=233,Width=640,Height=43});
        var save=new Button{Text="保存",Left=446,Top=278,Width=100,Height=36};
        save.Click+=(s,e)=>{
            try
            {
                new LocalApps{FlClash=paths[0].Text,CCSwitch=paths[1].Text,AweSun=paths[2].Text,AweSunClient=paths[3].Text}.Save();
                DialogResult=DialogResult.OK;
            }
            catch(Exception){MessageBox.Show(this,"请确认四个程序文件都在本地固定磁盘上，且当前用户可保存设置。",Text);}
        };
        var cancel=new Button{Text="取消",Left=557,Top=278,Width=100,Height=36,DialogResult=DialogResult.Cancel};
        Controls.Add(save);
        Controls.Add(cancel);
        CancelButton=cancel;
    }

    void Browse(int row)
    {
        string expected=names[row];
        using(var dlg=new OpenFileDialog{Title="选择 "+expected,Filter=expected+"|"+expected,RestoreDirectory=true,CheckFileExists=true})
        {
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            if(!LocalApps.IsAppPath(dlg.FileName,expected))
            {
                MessageBox.Show(this,"请在本地固定磁盘上选择 "+expected,Text);
                return;
            }
            paths[row].Text=dlg.FileName;
            if(row==2)
            {
                string client=Path.Combine(Path.GetDirectoryName(dlg.FileName),"flutter","AweSun.exe");
                paths[3].Text=LocalApps.IsAppPath(client,expected)?client:dlg.FileName;
            }
        }
    }
}
