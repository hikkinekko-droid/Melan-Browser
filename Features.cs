using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using Microsoft.Web.WebView2.Core;

sealed partial class Orbit
{
    static class BrowserJob {
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern IntPtr CreateJobObject(IntPtr attributes,string name);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetInformationJobObject(IntPtr job,int kind,byte[] buffer,int length);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool CloseHandle(IntPtr handle);
        static IntPtr job;
        public static bool Start(){
            if(job!=IntPtr.Zero)return true;
            if(IntPtr.Size!=8)return false;
            job=CreateJobObject(IntPtr.Zero,null);
            if(job==IntPtr.Zero)return false;
            using(var me=System.Diagnostics.Process.GetCurrentProcess())
                if(AssignProcessToJobObject(job,me.Handle))return true;
            CloseHandle(job);job=IntPtr.Zero;return false;
        }
        public static bool Cpu(int pct){
            var rate=new byte[8];
            BitConverter.GetBytes(pct==0?0:5).CopyTo(rate,0);
            BitConverter.GetBytes(pct*100).CopyTo(rate,4);
            return SetInformationJobObject(job,15,rate,rate.Length);
        }
        public static bool Memory(long bytes){
            // JOBOBJECT_EXTENDED_LIMIT_INFORMATION, x64. No kill-on-close flag.
            var limit=new byte[144];
            BitConverter.GetBytes(bytes==0?0:0x200).CopyTo(limit,16);
            BitConverter.GetBytes(bytes).CopyTo(limit,120);
            return SetInformationJobObject(job,9,limit,limit.Length);
        }
    }
    static readonly int[] cpuLevels={0,10,25,50,75,90},ramLevels={0,1024,2048,4096,8192,16384};
    static int cpuApplied,ramApplied;
    static bool jobReady,relieving;
    static DateTime nextRelief;
    void InitCaps(){
        jobReady=BrowserJob.Start();
        if(preferences.CpuCap!=0 && jobReady && BrowserJob.Cpu(cpuLevels[preferences.CpuCap]))cpuApplied=preferences.CpuCap;
        if(preferences.StrictRam && preferences.RamCap>0 && jobReady &&
            BrowserJob.Memory((long)ramLevels[preferences.RamCap]<<20))ramApplied=preferences.RamCap;
    }
    long MemoryMB(){
        long bytes=0;
        using(var me=System.Diagnostics.Process.GetCurrentProcess())bytes=me.PrivateMemorySize64;
        if(env!=null)try{
            foreach(var info in env.GetProcessInfos()){
                try{using(var child=System.Diagnostics.Process.GetProcessById(info.ProcessId))bytes+=child.PrivateMemorySize64;}catch{}
            }
        }catch{}
        return bytes>>20;
    }
    bool ApplyCaps(int cpu,int ram,bool strict){
        int target=strict?ram:0;
        if(target!=ramApplied && target>0 && ramLevels[target]<MemoryMB()+256)return false;
        if(cpu!=cpuApplied && (!jobReady||!BrowserJob.Cpu(cpuLevels[cpu])))return false;
        if(target!=ramApplied && (!jobReady||!BrowserJob.Memory((long)ramLevels[target]<<20))){
            if(cpuApplied!=cpu)BrowserJob.Cpu(cpuLevels[cpuApplied]);
            return false;
        }
        cpuApplied=cpu;ramApplied=target;return true;
    }
    async void ReportLimits(){
        if(finished||starting||current==null)return;
        var core=current.CoreWebView2;
        bool show=core!=null && core.Source==SettingsPage;
        int budget=ramLevels[preferences.RamCap];
        if(!show && (budget==0 || relieving || DateTime.UtcNow<nextRelief))return;
        long used=MemoryMB();
        if(show){
            bool failed=cpuApplied!=preferences.CpuCap || ramApplied!=(preferences.StrictRam?preferences.RamCap:0);
            string label=failed?"Windows не применила один из лимитов": "Память Melan и вкладок ≈ "+used+" МБ";
            core.PostWebMessageAsJson(jsonTools.Serialize(new{kind="limits",text=label}));
        }
        if(budget==0||used<budget*.90||relieving||DateTime.UtcNow<nextRelief)return;
        nextRelief=DateTime.UtcNow.AddSeconds(15);relieving=true;
        try{
            foreach(var w in windows.ToArray())if(!w.finished)await w.Boost();
        }finally{relieving=false;}
    }
    static readonly JavaScriptSerializer jsonTools=new JavaScriptSerializer{MaxJsonLength=48*1024*1024};
    static byte[] Seal(byte[] bytes,string purpose){
        return ProtectedData.Protect(bytes,Encoding.UTF8.GetBytes("Melan/"+purpose),DataProtectionScope.CurrentUser);
    }
    static byte[] Unseal(byte[] bytes,string purpose){
        return ProtectedData.Unprotect(bytes,Encoding.UTF8.GetBytes("Melan/"+purpose),DataProtectionScope.CurrentUser);
    }
    static void AtomicWrite(string file,byte[] bytes){
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(tmp,bytes);
            if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }

    // One daily counter for the whole profile, without domains or request URLs.
    static Dictionary<string,long> totals;
    static bool totalsDirty;
    static DateTime lastFlush;
    static string TotalsPath{get{return Path.Combine(Data,"blocked.json");}}
    static void LoadTotals(){
        if(totals!=null)return;
        try{totals=jsonTools.Deserialize<Dictionary<string,long>>(File.ReadAllText(TotalsPath));}catch{}
        if(totals==null)totals=new Dictionary<string,long>();
    }
    static void CountBlock(){
        LoadTotals();string day=DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        long n;totals.TryGetValue(day,out n);totals[day]=n+1;totalsDirty=true;
    }
    static void FlushTotals(bool force=false){
        if(!totalsDirty||!force && DateTime.UtcNow<lastFlush.AddSeconds(12))return;
        try{AtomicWrite(TotalsPath,Encoding.UTF8.GetBytes(jsonTools.Serialize(totals)));totalsDirty=false;lastFlush=DateTime.UtcNow;}catch{}
    }
    static long[] BlockStats(){
        LoadTotals();string day=DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        long n;totals.TryGetValue(day,out n);
        return new[]{n,totals.Where(p=>p.Key.StartsWith(day.Substring(0,7))).Sum(p=>p.Value),totals.Values.Sum()};
    }

    // Capture only when a page leaves the foreground. Never persist screenshots.
    async void RefreshImage(Page tab){await RememberImage(tab);}
    async void InitialImage(Page tab,ulong navigation){
        await Task.Delay(750);
        if(!tab.IsDisposed && tab.Visible && tab.Traffic.Id==navigation)await RememberImage(tab);
    }
    async Task RememberImage(Page tab){
        if(tab==null || !tab.Ready || tab.IsDisposed || tab.CoreWebView2==null || !WebLink(tab.LastUrl) || tab.Capturing)return;
        string url=tab.LastUrl;
        tab.Capturing=true;
        try{
            using(var data=new MemoryStream()){
                await tab.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg,data);
                if(tab.IsDisposed || tab.LastUrl!=url || data.Length==0)return;
                data.Position=0;
                using(var bitmap=Image.FromStream(data)){
                    int h=Math.Max(1,Math.Min(154,bitmap.Height*265/bitmap.Width));
                    var small=new Bitmap(265,154);
                    using(var g=Graphics.FromImage(small)){
                        g.Clear(Ink);int w=h*bitmap.Width/bitmap.Height;
                        g.DrawImage(bitmap,(265-w)/2,(154-h)/2,w,h);
                    }
                    if(tab.Snapshot!=null)tab.Snapshot.Dispose();
                    tab.Snapshot=small;
                }
            }
        }catch(Exception){}finally{tab.Capturing=false;}
    }
    TabPreview hoverPopup;
    int hoverGeneration;
    void HideMini(){
        hoverGeneration++;
        if(hoverPopup!=null){hoverPopup.Dispose();hoverPopup=null;}
    }
    async void ShowMini(int i){
        HideMini();
        if(i<0 || i>=pages.Count || overClose || dragging || finished)return;
        var tab=pages[i];int version=hoverGeneration;
        await Task.Delay(530);
        if(version!=hoverGeneration||finished||!ContainsFocus||openPopup!=null||dragged!=null||tab.IsDisposed||
           i>=pages.Count||pages[i]!=tab||TabAt(strip.PointToClient(Cursor.Position))!=i)return;
        if(tab.Snapshot==null && tab.CoreWebView2!=null && !tab.CoreWebView2.IsSuspended)await RememberImage(tab);
        if(version!=hoverGeneration||finished||tab.IsDisposed||dragged!=null||openPopup!=null)return;
        var pos=Cursor.Position;var work=Screen.FromPoint(pos).WorkingArea;
        hoverPopup=new TabPreview(this,tab,true);
        var bounds=strip.RectangleToScreen(strip.ClientRectangle);
        int x=side?(rightRail?bounds.Left-297:bounds.Right+8):pos.X-140;
        int y=side?pos.Y-20:placement==Placement.Bottom?bounds.Top-hoverPopup.Height-6:bounds.Bottom+6;
        hoverPopup.Location=new Point(Math.Max(work.Left,Math.Min(x,work.Right-hoverPopup.Width)),
            Math.Max(work.Top,Math.Min(y,work.Bottom-hoverPopup.Height)));
        hoverPopup.Show(this);
    }

    static async Task<string> MediaEval(Page tab,string expression){
        var response=await tab.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
            jsonTools.Serialize(new{expression,userGesture=true,returnByValue=true,awaitPromise=true}));
        var result=jsonTools.Deserialize<Dictionary<string,object>>(response);
        object value;
        var inner=(Dictionary<string,object>)result["result"];
        return inner.TryGetValue("value",out value)?Convert.ToString(value):"";
    }
    const string PiPScript=@"(async()=>{
        if(document.pictureInPictureElement){await document.exitPictureInPicture();return 'off'}
        const v=Array.from(document.querySelectorAll('video')).filter(x=>x.readyState>0 && !x.disablePictureInPicture)
          .sort((a,b)=>Number(b.paused===false)-Number(a.paused===false)||b.clientWidth-a.clientWidth)[0];
        if(!v || !document.pictureInPictureEnabled)return 'missing';
        await v.requestPictureInPicture();return 'on'
    })()";
    async void VideoWindow(Page tab){
        if(tab==null||tab.IsDisposed||tab.CoreWebView2==null)return;
        try{
            var result=await MediaEval(tab,PiPScript);
            if(result=="on"||result=="off")return;
        }catch{}
        if(!finished)MessageBox.Show(this,"Запустите видео на странице. Встроенный плеер может не поддерживать отдельное окно.","Картинка в картинке");
    }
    static async Task TabVolume(Page tab,int level){
        tab.Volume=Math.Max(0,Math.Min(100,level));
        var c=tab.CoreWebView2;
        if(c==null || c.IsSuspended)return;
        c.IsMuted=tab.Volume==0;
        var js=@"(()=>{
          const key=Symbol.for('melan.volume.v1');
          if(window[key])document.removeEventListener('play',window[key],true);
          const apply=e=>{if(e.target instanceof HTMLMediaElement)e.target.volume="+tab.Volume+@"/100};
          window[key]=apply;document.addEventListener('play',apply,true);
          document.querySelectorAll('audio,video').forEach(target=>apply({target}));
        })()";
        try{await c.ExecuteScriptAsync(js);}catch{}
    }
    void VolumePanel(Page tab){
        if(tab.IsDisposed || tab.CoreWebView2==null)return;
        var pop=new ToolStripDropDown{BackColor=Ink,Padding=Padding.Empty};
        WatchPopup(pop);
        var box=new Surface{Size=new Size(310,100),BackColor=Ink};
        var label=Caption(box,"Громкость вкладки",16,6,212,34,Art.Text,11,true);
        label.AutoEllipsis=true;
        var n=Caption(box,tab.Volume+" %",234,6,72,34,Mint,11,true);
        var slider=new TrackBar{Minimum=0,Maximum=100,Value=tab.Volume,TickStyle=TickStyle.None,
            BackColor=Ink,Bounds=new Rectangle(10,48,290,38),AccessibleName="Громкость вкладки"};
        slider.ValueChanged+=async delegate{if(tab.IsDisposed)return;n.Text=slider.Value+" %";await TabVolume(tab,slider.Value);};
        box.Controls.Add(slider);
        pop.Items.Add(new ToolStripControlHost(box){Size=box.Size,AutoSize=false,Margin=Padding.Empty,Padding=Padding.Empty});
        pop.Closed+=delegate{if(!finished)BeginInvoke(new Action(pop.Dispose));};
        pop.Show(Cursor.Position);
    }
    static bool Eligible(Page p){
        return !p.IsDisposed && p.Ready && !p.Visible && p!=p.Window.current && !p.Suspending && !p.MediaPermission &&
            !p.LoginActive && p.CoreWebView2!=null && !p.CoreWebView2.IsSuspended && !p.CoreWebView2.IsDocumentPlayingAudio &&
            !p.Window.pages.Any(child=>child.Opener==p && child.Visible);
    }
    static async Task<bool> Park(Page p,bool manual){
        if(!Eligible(p))return false;
        p.Suspending=true;
        try{
            var c=p.CoreWebView2;
            if(!p.AtHome && c.Settings.IsScriptEnabled && await c.ExecuteScriptAsync("!!(document.pictureInPictureElement || Array.from(document.querySelectorAll('video,audio')).some(v=>!v.paused&&!v.ended))")!="false")return false;
            if(p.IsDisposed || p.Visible || p==p.Window.current || p.MediaPermission || p.LoginActive || c.IsDocumentPlayingAudio)return false;
            if(!await c.TrySuspendAsync() || p.IsDisposed)return false;
            if(p.Visible || p==p.Window.current || !manual && !p.Window.blocker.Options.Economy){p.Window.Wake(p);return false;}
            try{c.MemoryUsageTargetLevel=CoreWebView2MemoryUsageTargetLevel.Low;}catch{}
            return true;
        }catch{return false;}finally{p.Suspending=false;}
    }
    async Task<int> Boost(){
        int n=0;
        foreach(var p in pages.ToArray())if(await Park(p,true))n++;
        return n;
    }
    static async Task<double[]> Metrics(Page p){
        var c=p.CoreWebView2;
        if(c==null||c.IsSuspended)return null;
        double[] result=null;
        try{
            await c.CallDevToolsProtocolMethodAsync("Performance.enable","{}");
            var data=await c.CallDevToolsProtocolMethodAsync("Performance.getMetrics","{}");
            var obj=jsonTools.Deserialize<Dictionary<string,object>>(data);
            var metrics=((System.Collections.ArrayList)obj["metrics"]).Cast<Dictionary<string,object>>()
                .ToDictionary(x=>(string)x["name"],x=>Convert.ToDouble(x["value"]));
            result=new[]{metrics["Timestamp"],metrics["TaskDuration"],metrics["JSHeapUsedSize"]};
        }catch{}
        try{await c.CallDevToolsProtocolMethodAsync("Performance.disable","{}");}catch{}
        return result;
    }
    Form ToolForm(string title,int width,int height){
        return new Form{Text=title+"  ·  Melan",BackColor=Ink,ForeColor=Art.Text,Font=Font,Icon=appIcon,
            ClientSize=new Size(width,height),StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false,
            FormBorderStyle=FormBorderStyle.FixedDialog,ShowInTaskbar=false};
    }
    Form manager;
    void TaskPanel(){
        if(manager!=null && !manager.IsDisposed){manager.Activate();return;}
            var f=manager=ToolForm("Диспетчер вкладок",670,455);
        Caption(f,"Вкладки",20,10,220,40,Art.Text,17,true);
        var status=Caption(f,"Активность основного потока и память JavaScript",22,51,630,28,Muted,10);
        var rows=new ListBox{Bounds=new Rectangle(18,91,634,290),BackColor=Card,ForeColor=Art.Text,
            IntegralHeight=false,BorderStyle=BorderStyle.None,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=47};
        f.Controls.Add(rows);
        var samples=new Dictionary<Page,double[]>();
        var labels=new Dictionary<Page,string>();
        rows.DrawItem+=(s,e)=>{
            if(e.Index<0 || e.Index>=rows.Items.Count)return;
            var p=(Page)rows.Items[e.Index];int y=e.Bounds.Y;
            Art.Fill(e.Graphics,(e.State&DrawItemState.Selected)!=0?Soft:Card,e.Bounds,10);
            DrawSiteIcon(e.Graphics,p,22,y+23);
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics,p.Title,Font,new Rectangle(43,y+1,333,26),Art.Text,flags);
            TextRenderer.DrawText(e.Graphics,SiteRules.Domain(p.LastUrl),domainFont,new Rectangle(43,y+23,330,21),Muted,flags);
            string label;
            TextRenderer.DrawText(e.Graphics,labels.TryGetValue(p,out label)?label:"…",Font,new Rectangle(380,y,215,46),Mint,flags|TextFormatFlags.Right);
        };
        bool busy=false;
        Action refresh=async ()=>{
            if(busy||f.IsDisposed||finished)return;
            busy=true;
            try{
                var tabs=pages.ToArray();
                if(!rows.Items.Cast<Page>().SequenceEqual(tabs)){
                    var selected=rows.SelectedItem as Page;
                    rows.Items.Clear();rows.Items.AddRange(tabs);rows.SelectedItem=pages.Contains(selected)?selected:current;
                    foreach(var stale in samples.Keys.Except(tabs).ToArray()){samples.Remove(stale);labels.Remove(stale);}
                }
                foreach(var p in tabs){
                    if(f.IsDisposed||finished)break;
                    if(p.IsDisposed)continue;
                    if(p.CoreWebView2==null || p.CoreWebView2.IsSuspended){
                        labels[p]=p.CoreWebView2==null?"Отложена":"Спит";samples.Remove(p);continue;
                    }
                    var m=await Metrics(p);
                    double[] old;
                    if(m==null){labels[p]="Нет данных";continue;}
                    var cpu=samples.TryGetValue(p,out old)&&m[0]>old[0]?Math.Max(0,Math.Min(100,(m[1]-old[1])*100/(m[0]-old[0]))).ToString("0")+" %":"…";
                    labels[p]=cpu+"      "+(m[2]/1048576).ToString("0.0")+" МБ JS";samples[p]=m;
                }
                if(!f.IsDisposed)rows.Invalidate();
            }finally{busy=false;}
        };
        Action activate=()=>{var tab=rows.SelectedItem as Page;if(pages.Contains(tab)){f.Close();SelectPage(tab);}};
        rows.DoubleClick+=delegate{activate();};
        ActionAt(f,"Открыть",20,397,114,39,activate);
        ActionAt(f,"Усыпить",142,397,120,39,async ()=>{
            var p=rows.SelectedItem as Page;if(p==null)return;
            bool ok=await Park(p,true);
            if(!f.IsDisposed){status.Text=ok?"Вкладка приостановлена":"Можно усыпить фоновую вкладку без активного медиа.";refresh();}
        });
        ActionAt(f,"Закрыть вкладку",270,397,152,39,()=>{var p=rows.SelectedItem as Page;if(pages.Contains(p)){ClosePage(p);refresh();}});
        ActionAt(f,"Melan Boost",463,397,186,39,async ()=>{
            int count=await Boost();if(!f.IsDisposed){status.Text="Приостановлено фоновых вкладок · "+count;refresh();}
        },true);
        var tick=new Timer{Interval=2000};
        tick.Tick+=delegate{refresh();};f.FormClosed+=delegate{tick.Dispose();};f.Show(this);refresh();tick.Start();
    }

    static string PadFile{get{return Path.Combine(Data,"notebook.bin");}}
    static Form padWindow;
    static TextBox padText;
    static bool SavePad(){
        if(padWindow==null || padWindow.IsDisposed)return true;
        try{AtomicWrite(PadFile,Seal(Encoding.UTF8.GetBytes(padText.Text),"notes"));return true;}catch{return false;}
    }
    void Notebook(){
        if(padWindow!=null && !padWindow.IsDisposed){padWindow.Activate();return;}
        string text="";
        try{if(File.Exists(PadFile))text=Encoding.UTF8.GetString(Unseal(File.ReadAllBytes(PadFile),"notes"));}
        catch{MessageBox.Show(this,"Заметки не удалось открыть. Файл сохранён без изменений.","Melan");return;}
        var f=padWindow=ToolForm("Блокнот",600,530);
        f.AutoScaleMode=AutoScaleMode.None;f.FormBorderStyle=FormBorderStyle.Sizable;
        f.MaximizeBox=true;f.MinimumSize=new Size(572,360);
        int dark=1,ink=Ink.R|(Ink.G<<8)|(Ink.B<<16);
        DwmSetWindowAttribute(f.Handle,20,ref dark,4);DwmSetWindowAttribute(f.Handle,35,ref ink,4);
        f.Opacity=Opacity;
        var mark=new PictureBox{Bounds=new Rectangle(22,21,24,24),Image=pigeon,SizeMode=PictureBoxSizeMode.Zoom};
        f.Controls.Add(mark);
        Caption(f,"Блокнот",54,10,163,44,Art.Text,16,true);
        var status=Caption(f,"Автосохранение",20,484,300,30,Mint);
        var counter=Caption(f,"",320,484,260,30,Muted);
        counter.TextAlign=ContentAlignment.MiddleRight;
        var findBox=new Surface{BackColor=Card};f.Controls.Add(findBox);
        var find=new TextBox{ForeColor=Art.Text,BackColor=Card,BorderStyle=BorderStyle.None,Font=new Font("Segoe UI",10),AccessibleName="Поиск по заметке"};
        findBox.Controls.Add(find);
        var hint=Caption(findBox,"Поиск по заметке    Ctrl + F",12,0,222,34,Muted);
        hint.Click+=delegate{find.Focus();};
        find.GotFocus+=delegate{hint.Visible=false;};
        find.LostFocus+=delegate{hint.Visible=find.TextLength==0;};
        var box=padText=new TextBox{Multiline=true,AcceptsReturn=true,AcceptsTab=true,ScrollBars=ScrollBars.Vertical,
            BorderStyle=BorderStyle.None,ForeColor=Art.Text,BackColor=Card,Font=new Font("Segoe UI",11),
              HideSelection=false,MaxLength=500000,Text=text,AccessibleName="Текст заметки"};
        var bg=new Surface{BackColor=Card};
        f.Controls.Add(bg);bg.Controls.Add(box);
        Action count=()=>counter.Text=box.TextLength.ToString("N0")+" симв.  ·  "+(box.GetLineFromCharIndex(box.SelectionStart)+1)+" стр.";
        box.KeyUp+=delegate{count();};box.MouseUp+=delegate{count();};count();
        Action next=()=>{
            if(find.TextLength==0){find.Focus();return;}
            int start=box.SelectionStart+box.SelectionLength;
            int at=box.Text.IndexOf(find.Text,start,StringComparison.CurrentCultureIgnoreCase);
            if(at<0)at=box.Text.IndexOf(find.Text,StringComparison.CurrentCultureIgnoreCase);
            if(at<0){counter.Text="Совпадений нет";return;}
            box.Select(at,find.TextLength);box.ScrollToCaret();count();
        };
        var nextBtn=ActionAt(f,"Найти ↓",0,0,90,35,next);
        var pin=ActionAt(f,"Поверх окон",0,0,143,35,()=>{});
        pin.Click+=delegate{f.TopMost=!f.TopMost;pin.Text=f.TopMost?"✓ Поверх окон":"Поверх окон";pin.ForeColor=f.TopMost?Mint:Art.Text;pin.Invalidate();};
        f.KeyPreview=true;
        f.KeyDown+=(s,e)=>{
            if(e.KeyData==(Keys.Control|Keys.F)){find.Focus();find.SelectAll();}
            else if(e.KeyCode==Keys.F3||find.Focused&&e.KeyCode==Keys.Enter)next();
            else if(find.Focused&&e.KeyCode==Keys.Escape){find.Clear();box.Focus();}
            else if(e.KeyData==(Keys.Control|Keys.S))status.Text=SavePad()?"Сохранено":"Ошибка сохранения";
            else return;
            e.SuppressKeyPress=true;
        };
        var debounce=new Timer{Interval=450};
        box.TextChanged+=delegate{count();status.Text="Сохраняем…";debounce.Stop();debounce.Start();};
        debounce.Tick+=delegate{debounce.Stop();status.Text=SavePad()?"Сохранено на этом компьютере":"Не удалось сохранить";};
        var quote=ActionAt(f,"Добавить выделение",262,13,190,36,async ()=>{
            var p=current;if(p==null||p.CoreWebView2==null||!WebLink(p.LastUrl))return;
            string url=p.LastUrl;
            try{
                var raw=await p.CoreWebView2.ExecuteScriptAsync("String(window.getSelection()).slice(0,12000)");
                if(f.IsDisposed||p.IsDisposed||url!=p.LastUrl)return;
                string clip=jsonTools.Deserialize<string>(raw);
                box.AppendText((box.TextLength==0?"":"\r\n\r\n")+p.Title+"\r\n"+url+"\r\n"+clip);
                box.Focus();
            }catch{if(!f.IsDisposed)status.Text="Выделение недоступно";}
        },true);
        var link=ActionAt(f,"Вставить ссылку",298,424,154,36,()=>{
            if(current!=null&&WebLink(current.LastUrl))box.SelectedText=current.LastUrl;
        });
        Action layout=()=>{
            int w=f.ClientSize.Width,h=f.ClientSize.Height;
            quote.Location=new Point(w-210,15);link.Location=new Point(w-372,15);
            findBox.SetBounds(20,66,w-291,35);find.SetBounds(12,8,findBox.Width-24,22);
            nextBtn.Location=new Point(w-262,66);pin.Location=new Point(w-163,66);
            bg.SetBounds(20,115,w-40,h-168);box.SetBounds(16,16,bg.Width-32,bg.Height-32);
            status.Top=h-43;counter.Location=new Point(w-280,h-43);
            foreach(var surface in new[]{bg,findBox}){
                var previous=surface.Region;
                using(var path=Art.Box(surface.ClientRectangle,12))surface.Region=new Region(path);
                if(previous!=null)previous.Dispose();
            }
        };
        layout();f.Resize+=delegate{if(f.WindowState!=FormWindowState.Minimized)layout();};
        f.FormClosing+=(s,e)=>{if(!SavePad() && !finished && MessageBox.Show(f,"Заметку не удалось сохранить. Закрыть без сохранения?","Melan",MessageBoxButtons.YesNo)!=DialogResult.Yes)e.Cancel=true;};
        f.FormClosed+=delegate{debounce.Dispose();padWindow=null;padText=null;};
        f.Show(this);box.Focus();
    }

    static readonly string[] SyncFiles={"preferences.json","tabs.txt","melanblock.json","session.bin","site-groups.json","notebook.bin","accounts.bin"};
    static string PendingBackup{get{return Path.Combine(Data,"restore.pending");}}
    static byte[] PackProfile(bool includeVault){
        var files=new Dictionary<string,string>();
        long size=0;
        foreach(string name in SyncFiles){
            if(name=="accounts.bin"&&!includeVault)continue;
            string path=Path.Combine(Data,name);
            if(!File.Exists(path))continue;
            size+=new FileInfo(path).Length;
            if(size>24*1024*1024)throw new IOException();
            files[name]=Convert.ToBase64String(File.ReadAllBytes(path));
        }
        return Seal(Encoding.UTF8.GetBytes(jsonTools.Serialize(files)),"backup-v1");
    }
    static Dictionary<string,byte[]> ReadBackup(byte[] data){
        if(data.Length>40*1024*1024)throw new IOException();
        var map=jsonTools.Deserialize<Dictionary<string,string>>(Encoding.UTF8.GetString(Unseal(data,"backup-v1")));
        if(map==null || map.Count==0 || map.Keys.Any(k=>!SyncFiles.Contains(k)))throw new InvalidDataException();
        return map.ToDictionary(x=>x.Key,x=>Convert.FromBase64String(x.Value));
    }
    static void ApplyPendingBackup(){
        if(!File.Exists(PendingBackup))return;
        try{
            var files=ReadBackup(File.ReadAllBytes(PendingBackup));
            var before=new Dictionary<string,byte[]>();
            foreach(var name in files.Keys){
                string path=Path.Combine(Data,name);before[path]=File.Exists(path)?File.ReadAllBytes(path):null;
            }
            AtomicWrite(Path.Combine(Data,"before-restore.melan"),PackProfile(files.ContainsKey("accounts.bin")));
            try{
                foreach(var pair in files)AtomicWrite(Path.Combine(Data,pair.Key),pair.Value);
                File.Delete(PendingBackup);
            }catch{
                foreach(var old in before)if(old.Value!=null)AtomicWrite(old.Key,old.Value);else if(File.Exists(old.Key))File.Delete(old.Key);
                throw;
            }
        }catch{MessageBox.Show("Не удалось восстановить профиль. Проверьте доступ к файлам Melan.","Melan Sync");}
    }
    void BackupProfile(bool restore){
        const string filter="Копия Melan (*.melan)|*.melan";
        try{
            if(!restore){
                using(var save=new SaveFileDialog{Title="Создать резервную копию",Filter=filter,DefaultExt="melan",FileName="Melan-"+DateTime.Now.ToString("yyyy-MM-dd-HHmm")+".melan"}){
                    if(save.ShowDialog(this)!=DialogResult.OK)return;
                    bool vault=false;
                    if(File.Exists(VaultPath)){
                        var choice=MessageBox.Show(this,"Включить хранилище паролей в защищённую копию? Восстановление возможно только под этой учётной записью Windows на этом компьютере.","Melan Sync",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
                        if(choice==DialogResult.Cancel)return;
                        vault=choice==DialogResult.Yes;
                    }
                    if(!SavePad())throw new IOException();
                    SaveSession();
                    var bytes=PackProfile(vault);
                    ReadBackup(bytes);AtomicWrite(save.FileName,bytes);
                    MessageBox.Show(this,"Копия создана и проверена.","Melan Sync");
                }
            }else using(var open=new OpenFileDialog{Title="Восстановить Melan",Filter=filter}){
                if(open.ShowDialog(this)!=DialogResult.OK)return;
                if(new FileInfo(open.FileName).Length>40*1024*1024)throw new IOException();
                var bytes=File.ReadAllBytes(open.FileName);
                var files=ReadBackup(bytes);
                string[] titles={"настройки","панель вкладок","MelanBlock","открытые вкладки","подборки","блокнот","пароли"};
                var items=String.Join(", ",files.Keys.Select(k=>titles[Array.IndexOf(SyncFiles,k)]));
                if(MessageBox.Show(this,"При следующем запуске будут заменены данные из копии ("+items+"). Предыдущая версия сохранится в профиле как before-restore.melan. Продолжить?","Melan Sync",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                AtomicWrite(PendingBackup,bytes);
                MessageBox.Show(this,"Закройте все окна Melan и снова запустите браузер для восстановления.","Melan Sync");
            }
        }catch{MessageBox.Show(this,"Не удалось обработать копию. Проверьте доступ к файлу и учётную запись Windows.","Melan Sync");}
    }
}
