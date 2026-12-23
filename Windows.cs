using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

sealed partial class Orbit
{
    Page splitLeft,splitRight;
    ToolButton endSplit;
    readonly Surface divider=new Surface{Width=9,BackColor=Color.FromArgb(34,35,48),Cursor=Cursors.VSplit,Visible=false};
    double ratio=0.5;
    int gripOffset;
    Rectangle GripBounds(){
        int width=divider.ClientSize.Width,height=divider.ClientSize.Height;
        int h=Math.Min(height,40+(height&1));
        return new Rectangle(3,(height-h)/2,width-6,h);
    }
    void DragDivider(int pointerX){
        if(ClientSize.Width<1)return;
        double relative=(pointerX-gripOffset+divider.Width*.5)/ClientSize.Width;
        ratio=Math.Abs(relative-.5)*ClientSize.Width<=8 ? 0.5 : Math.Min(.8,Math.Max(.2,relative));
        FitPair();
    }
    bool InPair(Page p){return p!=null && (splitLeft==p || splitRight==p);}
    void InitSplit(){
        host.Controls.Add(divider);
        host.Resize+=delegate{FitPair();};
        divider.Paint+=(s,e)=>{
            var grip=GripBounds();
            if(grip.Height>2)Art.Fill(e.Graphics,Art.Accent,grip,1);
        };
        divider.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left){gripOffset=e.X;divider.Capture=true;}};
        divider.MouseMove+=(s,e)=>{
            if(divider.Capture && e.Button==MouseButtons.Left && host.Width>0){
                DragDivider(host.Left+divider.Left+e.X);
            }
        };
        divider.DoubleClick+=delegate{ratio=.5;FitPair();};
    }
    void FitPair(){
        if(splitLeft==null||host.Width<20||splitLeft.IsDisposed||splitRight.IsDisposed)return;
        // Keep the handle on the window centre line, including with a side rail.
        int width=10-(ClientSize.Width&1);
        int span=host.Width-width,limit=Math.Min(275,span/2);
        int x=Math.Max(limit,Math.Min(span-limit,(int)Math.Round(ClientSize.Width*ratio-width*.5)-host.Left));
        splitLeft.SetBounds(0,0,x,host.Height);
        divider.SetBounds(x,0,width,host.Height);
        splitRight.SetBounds(x+width,0,span-x,host.Height);
    }
    void StopSplit(){
        if(splitLeft==null)return;
        var pair=new[]{splitLeft,splitRight};
        splitLeft=splitRight=null;
        endSplit.Visible=false;Arrange();
        divider.Visible=false;
        foreach(var p in pair)if(!p.IsDisposed){
            if(p!=current){p.Visible=false;p.HiddenSince=DateTime.UtcNow;}
            p.Dock=DockStyle.Fill;
        }
        strip.Invalidate();
    }
    void ActivatePane(Page p){
        if(!InPair(p)||finished||p==current || p.IsDisposed)return;
        current=p;FitTabs();Sync();
        if(p.PendingState){p.PendingState=false;SendState(p);}
    }
    void Pair(Page left,Page right){
        if(left==right||!pages.Contains(left)||!pages.Contains(right))return;
        if(left.LastUrl==AccountPage||right.LastUrl==AccountPage){
            MessageBox.Show(this,"Для разделения выберите две вкладки без менеджера паролей.","Melan");return;
        }
        StopSplit();
        if(current!=null && current!=left && current!=right){current.Visible=false;current.HiddenSince=DateTime.UtcNow;}
        ratio=.5;
        splitLeft=left;splitRight=right;
        endSplit.Visible=true;Arrange();
        host.SuspendLayout();
        foreach(var p in new[]{left,right}){
            p.Dock=DockStyle.None;Wake(p);p.Visible=true;
        }
        divider.Visible=true;
        host.ResumeLayout(false);FitPair();SelectPage(right);
    }
    string PaneName(Page p){
        string title=String.IsNullOrWhiteSpace(p.Title)?p.LastUrl??"Новая вкладка":p.Title;
        return (title.Length>42?title.Substring(0,41)+"…":title).Replace("&","&&");
    }
    void AddPairChoices(ToolStripItemCollection items,Page anchor){
        if(anchor==null||anchor.LastUrl==AccountPage)return;
        items.Add("Новая вкладка справа",null,delegate{ChoosePair(anchor,null);});
        foreach(var candidate in pages){
            var tab=candidate;
            if(tab==anchor || tab.LastUrl==AccountPage)continue;
            var entry=items.Add(PaneName(tab),null,delegate{ChoosePair(anchor,tab);});
            entry.ToolTipText=SiteRules.Domain(tab.PendingUrl??tab.LastUrl);
            if(tab.Image!=null){
                var icon=new Bitmap(tab.Image);entry.Image=icon;
                entry.Disposed+=delegate{icon.Dispose();};
            }
        }
    }
    void PairSubmenu(ContextMenuStrip menu,Page anchor){
        if(anchor==null||anchor.LastUrl==AccountPage)return;
        var sub=(ToolStripMenuItem)menu.Items.Add("Разделить с вкладкой");
        sub.DropDown.Renderer=new MenuStyle();
        sub.DropDown.BackColor=Art.Chrome;sub.DropDown.ForeColor=Art.Text;
        AddPairChoices(sub.DropDownItems,anchor);
    }
    async void ChoosePair(Page anchor,Page other){
        if(finished||!pages.Contains(anchor)||other!=null&&!pages.Contains(other))return;
        try{
            if(anchor.PendingUrl!=null){
                string url=anchor.PendingUrl;anchor.PendingUrl=null;await CreateTab(url,anchor);
                if(finished||current!=anchor)return;
            }else SelectPage(anchor);
            SplitWith(other,true);
        }catch{if(!finished)MessageBox.Show(this,"Не удалось открыть выбранную вкладку.","Melan");}
    }
    ToolStripDropDown paneOffer;
    void OfferPane(Page left,Page right,Action<int> choose){
        var menu=Popup();
        paneOffer=menu;
        menu.Closed+=delegate{if(paneOffer==menu)paneOffer=null;};
        menu.Items.Add("На всё окно",null,delegate{choose(0);});
        menu.Items.Add("Слева  ·  вместо "+PaneName(left),null,delegate{choose(1);});
        menu.Items.Add("Справа  ·  вместо "+PaneName(right),null,delegate{choose(2);});
        menu.Show(toolbar,new Point(Math.Max(0,(toolbar.Width-menu.PreferredSize.Width)/2),toolbar.Height));
    }
    void PlaceNew(Page tab,Page left,Page right,double saved,int side){
        if(finished||current!=tab||side==0||!pages.Contains(side==1?right:left))return;
        if(side==1)Pair(tab,right);else Pair(left,tab);
        if(InPair(tab)){ratio=saved;FitPair();SelectPage(tab);}
    }
    async void SplitWith(Page other,bool explicitPair=false){
        if(current==null || finished || starting)return;
        if(!explicitPair && splitLeft!=null && (other==null||InPair(other))){StopSplit();return;}
        var left=current;
        if(left.LastUrl==AccountPage){MessageBox.Show(this,"Выберите вкладку сайта для разделения окна.","Melan");return;}
        if(!explicitPair && (other==null || other==left)){
            var menu=Popup();AddPairChoices(menu.Items,left);menu.Show(toolbar,38,toolbar.Height);return;
        }
        try{
            if(other==null){
                var open=CreateTab(null,null,left);other=current;await open;
            }else if(other.PendingUrl!=null){
                string url=other.PendingUrl;other.PendingUrl=null;await CreateTab(url,other);
            }else SelectPage(other);
            if(!finished && current==other && other.CoreWebView2!=null)Pair(left,other);
        }catch{if(!finished)MessageBox.Show(this,"Не удалось открыть вторую вкладку.","Melan");}
    }

    // Keep the original window.open operation alive, including its opener,
    // POST body and the close/postMessage handshake used by sign-in providers.
    async void OpenFromPage(Page source,CoreWebView2NewWindowRequestedEventArgs request){
        string url=request.Uri;
        Uri parsed;
        if(!string.IsNullOrEmpty(url) && url!="about:blank" &&
            (!Uri.TryCreate(url,UriKind.Absolute,out parsed)||(parsed.Scheme!="https"&&parsed.Scheme!="http"))){
            request.Handled=true;return;
        }
        var deferral=request.GetDeferral();
        try{
            await Task.Yield();
            if(source.IsDisposed||source.Window.finished){request.Handled=true;return;}
            var w=source.Window;
            var left=w.splitLeft;var right=w.splitRight;double saved=w.ratio;
            var pending=w.CreateTab(url,null,source,request);
            var tab=w.current;
            await pending;
            request.Handled=true;
            if(left!=null && !w.finished && w.current==tab && w.pages.Contains(left) && w.pages.Contains(right))
                w.OfferPane(left,right,side=>w.PlaceNew(tab,left,right,saved,side));
        }catch{
            request.Handled=true;
            if(!finished)BeginInvoke(new Action(()=>MessageBox.Show(this,"Не удалось открыть связанную вкладку.","Melan")));
        }finally{deferral.Complete();}
    }

    static string MediaOrigin(string url){
        Uri site;
        if(!Uri.TryCreate(url,UriKind.Absolute,out site) || site.UserInfo!="" ||
           site.Host.EndsWith(".invalid",StringComparison.OrdinalIgnoreCase)||
           (site.Scheme!="https" && !(site.Scheme=="http" && site.IsLoopback)))return null;
        return site.GetLeftPart(UriPartial.Authority);
    }
    static readonly System.Threading.SemaphoreSlim devicePrompt=new System.Threading.SemaphoreSlim(1,1);
    static string DeviceName(CoreWebView2PermissionKind kind){
        return kind==CoreWebView2PermissionKind.Camera?"камера":"микрофон";
    }
    async void AskMedia(Page page,CoreWebView2PermissionRequestedEventArgs e){
        var kind=e.PermissionKind;
        if(kind!=CoreWebView2PermissionKind.Camera && kind!=CoreWebView2PermissionKind.Microphone)return;
        if(e.State==CoreWebView2PermissionState.Allow){page.MediaPermission=true;return;}
        var wait=e.GetDeferral();var origin=MediaOrigin(e.Uri);var top=MediaOrigin(page.CoreWebView2.Source);
        var navigation=page.Traffic.Id;
        e.State=CoreWebView2PermissionState.Deny;
        e.SavesInProfile=false;
        try{
            await Task.Yield();
            await devicePrompt.WaitAsync();
            try{
                if(origin==null||top==null||page.IsDisposed||finished||page!=current||!ContainsFocus||
                   page.Traffic.Id!=navigation||MediaOrigin(page.CoreWebView2.Source)!=top)return;
                var message=origin+"\nЗапрошено устройство — "+DeviceName(kind)+".\n"+
                    (origin!=top?"Встроено на странице "+top+".\n":"")+
                    "\nРазрешить доступ сейчас? Постоянный доступ можно настроить в меню Melan.";
                var answer=MessageBox.Show(this,message,"Разрешения сайта",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
                if(answer==DialogResult.Yes && !page.IsDisposed && page==current && !finished &&
                   page.Traffic.Id==navigation && MediaOrigin(page.CoreWebView2.Source)==top){
                    e.State=CoreWebView2PermissionState.Allow;
                    page.MediaPermission=true;
                }
            }finally{devicePrompt.Release();}
        }catch{ /* Keep the default denial if the page disappears. */ }
        finally{wait.Complete();}
    }
    async void MediaMenu(){
        var page=current;
        if(page==null||page.CoreWebView2==null)return;
        var profile=page.CoreWebView2.Profile;
        string site=MediaOrigin(page.CoreWebView2.Source);
        if(site==null)return;
        try{
            var permissions=await profile.GetNonDefaultPermissionSettingsAsync();
            if(finished||page!=current||page.IsDisposed||MediaOrigin(page.CoreWebView2.Source)!=site)return;
            var popup=Popup();
            popup.Items.Add(site.Replace("&","&&")).Enabled=false;
            foreach(var kind in new[]{CoreWebView2PermissionKind.Camera,CoreWebView2PermissionKind.Microphone}){
                var item=(ToolStripMenuItem)popup.Items.Add(kind==CoreWebView2PermissionKind.Camera?"Камера":"Микрофон");
                var saved=permissions.FirstOrDefault(x=>x.PermissionKind==kind && MediaOrigin(x.PermissionOrigin)==site);
                item.DropDown.Renderer=new MenuStyle();
                foreach(var choice in new[]{CoreWebView2PermissionState.Default,CoreWebView2PermissionState.Allow,CoreWebView2PermissionState.Deny}){
                    string label=choice==CoreWebView2PermissionState.Default?"Спрашивать":choice==CoreWebView2PermissionState.Allow?"Всегда разрешать":"Блокировать";
                    var entry=(ToolStripMenuItem)item.DropDownItems.Add(label,null,async delegate{
                        if(page.IsDisposed || page!=current || MediaOrigin(page.CoreWebView2.Source)!=site)return;
                        try{
                            await profile.SetPermissionStateAsync(kind,site,choice);
                            if(!finished)MessageBox.Show(this,"Правило сохранено для "+site+". Обновите страницу для применения.","Melan");
                        }catch{if(!finished)MessageBox.Show(this,"Не удалось сохранить разрешение.","Melan");}
                    });
                    entry.Checked=choice==(saved==null?CoreWebView2PermissionState.Default:saved.PermissionState);
                }
            }
            popup.Show(toolbar,new Point(toolbar.Width-8,40),ToolStripDropDownDirection.BelowLeft);
        }catch{if(!finished)MessageBox.Show(this,"Настройки разрешений недоступны.","Melan");}
    }
    static readonly List<Orbit> windows=new List<Orbit>();
    Page dragged;
    TabPreview preview;
    bool showingPreview;
    sealed class TabPreview : Form
    {
        readonly Orbit owner;
        readonly Page tab;
        readonly bool mini;
        public TabPreview(Orbit window,Page page,bool thumbnail=false){
            mini=thumbnail && page.Snapshot!=null;
            owner=window;tab=page;FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
            ClientSize=new Size(289,mini?222:56);DoubleBuffered=true;
            BackColor=Color.FromArgb(41,42,52);Opacity=Math.Min(.96,window.Opacity);
            using(var path=Art.Box(new Rectangle(0,0,Width,Height),13))Region=new Region(path);
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            var g=e.Graphics;
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var tint=tab.Group==null?Art.Accent:owner.Tone(tab.Group);
            using(var path=Art.Box(new Rectangle(1,1,Width-3,Height-3),12))
            using(var pen=new Pen(Color.FromArgb(144,tint)))g.DrawPath(pen,path);
            owner.DrawSiteIcon(g,tab,26,28);
            if(mini && tab.Snapshot!=null)g.DrawImageUnscaled(tab.Snapshot,12,56);
            const TextFormatFlags flags=TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(g,tab.Title,owner.Font,new Rectangle(47,6,226,23),Art.Text,flags);
            string hostName=SiteRules.Domain(tab.LastUrl??"");
            TextRenderer.DrawText(g,hostName==""?"Melan":hostName,owner.domainFont,new Rectangle(47,28,226,19),tint,flags);
        }
    }
    void ClearPreview(){
        if(preview!=null){preview.Dispose();preview=null;}
    }
    void FollowTab(Point local){
        if(strip.ClientRectangle.Contains(local)){ClearPreview();return;}
        var pos=strip.PointToScreen(local);
        var screen=Screen.FromPoint(pos).WorkingArea;
        if(preview==null)preview=new TabPreview(this,dragged);
        int x=pos.X+14,y=pos.Y+16;
        if(x+preview.Width>screen.Right)x=pos.X-preview.Width-14;
        if(y+preview.Height>screen.Bottom)y=pos.Y-preview.Height-16;
        preview.Location=new Point(Math.Max(screen.Left,x),Math.Max(screen.Top,y));
        if(!preview.Visible){
            // Form.Show releases WinForms mouse capture even for a no-activate
            // tool window. Keep this one transfer inside the same drag.
            showingPreview=true;
            try{
                preview.TopMost=true;preview.Show(this);
                if(dragged!=null && !finished)strip.Capture=true;
            }finally{showingPreview=false;}
        }
    }
    Point dragPoint;
    bool dragging;
    static bool exiting;
    public sealed class SavedWindow{
        public List<string> Urls=new List<string>();
        public List<TabGroup> Groups=new List<TabGroup>();
        public int Active;
    }
    static string SessionFile{get{return Path.Combine(Data,"session.bin");}}
    sealed class ClosedTab{public string Url;public int Index;public TabGroup Group;public DateTime At;}
    readonly List<ClosedTab> closedTabs=new List<ClosedTab>();
    async void RestoreClosed(){
        if(closedTabs.Count==0||starting||finished)return;
        var saved=closedTabs[0];closedTabs.RemoveAt(0);
        try{
            var task=CreateTab(saved.Url);
            var tab=current;
            tab.Group=saved.Group;
            if(tab.Group!=null)tab.Group.Folded=false;
            MoveWithin(tab,Math.Min(saved.Index,pages.Count-1));FitTabs();
            await task;
        }catch{if(!finished){closedTabs.Insert(0,saved);MessageBox.Show(this,"Не удалось вернуть вкладку.","Melan");}}
    }
    void ShowDownloads(){
        var c=current.CoreWebView2;if(c==null)return;
        try{
            if(c.IsDefaultDownloadDialogOpen)c.CloseDefaultDownloadDialog();
            else c.OpenDefaultDownloadDialog();
        }catch(Exception){MessageBox.Show(this,"Не удалось открыть список загрузок.","Melan");}
    }
    public sealed class Visit{
        public string Url,Title;
        public long Time;
        public override string ToString(){return new DateTime(Time,DateTimeKind.Utc).ToLocalTime().ToString("dd.MM  HH:mm")+"     "+Title+"   ·   "+SiteRules.Domain(Url);}
    }
    static List<Visit> visits;
    static string VisitFile{get{return Path.Combine(Data,"visits.bin");}}
    static void LoadVisits(){
        if(visits!=null)return;
        visits=new List<Visit>();
        try{
            if(!File.Exists(VisitFile))return;
            var bytes=System.Security.Cryptography.ProtectedData.Unprotect(File.ReadAllBytes(VisitFile),null,System.Security.Cryptography.DataProtectionScope.CurrentUser);
            visits=new JavaScriptSerializer().Deserialize<List<Visit>>(System.Text.Encoding.UTF8.GetString(bytes))
                .Where(v=>v!=null && WebLink(v.Url) && v.Time>0 && v.Time<=DateTime.MaxValue.Ticks).Take(500).ToList();
        }catch(Exception){}
    }
    static void SaveVisits(){
        var bytes=System.Text.Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(visits));
        string tmp=VisitFile+".tmp";
        File.WriteAllBytes(tmp,System.Security.Cryptography.ProtectedData.Protect(bytes,null,System.Security.Cryptography.DataProtectionScope.CurrentUser));
        if(File.Exists(VisitFile))File.Replace(tmp,VisitFile,null);else File.Move(tmp,VisitFile);
    }
    static void RecordVisit(string url,string title){
        if(!WebLink(url)||url.Length>2048)return;
        LoadVisits();
        if(String.IsNullOrWhiteSpace(title))title=SiteRules.Domain(url);
        if(visits.Count>0 && visits[0].Url==url)visits.RemoveAt(0);
        visits.Insert(0,new Visit{Time=DateTime.UtcNow.Ticks,Url=url,Title=title.Substring(0,Math.Min(120,title.Length))});
        if(visits.Count>500)visits.RemoveAt(500);
        try{SaveVisits();}catch(Exception){}
    }
    static void ClearVisitLog(DateTime cutoff){
        LoadVisits();visits.RemoveAll(v=>v.Time>=cutoff.Ticks);
        foreach(var w in windows)w.closedTabs.RemoveAll(t=>t.At>=cutoff);
        SaveVisits();
    }
    void ShowHistory(){
        LoadVisits();
        var menu=new ToolStripDropDown{BackColor=Art.Chrome,Padding=Padding.Empty};
        WatchPopup(menu);
        var panel=new Surface{Size=new Size(Math.Min(ClientSize.Width-32,530),Math.Min(ClientSize.Height-65,460)),BackColor=Art.Field};
        Caption(panel,"История",16,6,210,39,Art.Text,14,true);
        ActionAt(panel,"Очистка данных",panel.Width-165,8,150,33,()=>{menu.Close();ShowCenter(SettingsPage);});
        var search=new TextBox{AccessibleName="Поиск по истории",BackColor=Art.Chrome,ForeColor=Art.Text,BorderStyle=BorderStyle.FixedSingle,Font=Font};
        search.SetBounds(16,54,panel.Width-32,28);
        var list=new ListBox{BackColor=Art.Field,ForeColor=Art.Text,BorderStyle=BorderStyle.None,Font=Font,IntegralHeight=false,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=35};
        list.SetBounds(10,88,panel.Width-20,panel.Height-100);
        list.DrawItem+=(s,e)=>{
            if(e.Index<0)return;
            Art.Fill(e.Graphics,(e.State&DrawItemState.Selected)!=0?Art.Active:Art.Field,e.Bounds,7);
            TextRenderer.DrawText(e.Graphics,list.Items[e.Index].ToString(),Font,Rectangle.Inflate(e.Bounds,-8,0),Art.Text,TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        };
        Action update=()=>{
            list.BeginUpdate();list.Items.Clear();
            foreach(var v in visits)if((v.Title+" "+v.Url).IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)>=0)list.Items.Add(v);
            if(list.Items.Count==0)list.Items.Add("Нет записей");else list.SelectedIndex=0;
            list.EndUpdate();
        };
        Action go=()=>{var v=list.SelectedItem as Visit;if(v!=null && visits.Contains(v)){menu.Close();Open(v.Url);}};
        search.TextChanged+=delegate{update();};
        list.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left && list.IndexFromPoint(e.Location)>=0)go();};
        foreach(Control item in new Control[]{search,list}){
            panel.Controls.Add(item);
            item.KeyDown+=(s,e)=>{
                if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;go();}
                if(e.KeyCode==Keys.Escape)menu.Close();
                if(s==search && e.KeyCode==Keys.Down)list.Focus();
            };
        }
        update();
        menu.Items.Add(new ToolStripControlHost(panel){AutoSize=false,Size=panel.Size,Padding=Padding.Empty,Margin=Padding.Empty});
        menu.Closed+=delegate{if(!finished)BeginInvoke(new Action(menu.Dispose));};
        menu.Show(toolbar,new Point(toolbar.Width-8,43),ToolStripDropDownDirection.BelowLeft);search.Focus();
    }
    static string SafePage(string s){
        return IsCenter(s)||s==Home||WebLink(s)?s:Home;
    }
    static List<SavedWindow> LoadSession(){
        try{
            if(File.Exists(SessionFile)){
                var bytes=System.Security.Cryptography.ProtectedData.Unprotect(File.ReadAllBytes(SessionFile),null,System.Security.Cryptography.DataProtectionScope.CurrentUser);
                var saved=new JavaScriptSerializer().Deserialize<List<SavedWindow>>(System.Text.Encoding.UTF8.GetString(bytes));
                foreach(var item in saved){
                    item.Urls=item.Urls.Select(SafePage).ToList();
                    item.Active=Math.Max(0,Math.Min(item.Active,item.Urls.Count-1));
                }
                saved.RemoveAll(w=>w.Urls.Count==0);
                if(saved.Count>0)return saved;
            }
        }catch{}
        return new List<SavedWindow>{new SavedWindow{Urls=new List<string>{Home}}};
    }
    static void SaveSession(){
        try{
            var saved=windows.Where(w=>!w.starting && !w.finished && w.pages.Count!=0).OrderByDescending(w=>w.ContainsFocus)
                .Select(w=>new SavedWindow{Urls=w.pages.Select(p=>SafePage(p.PendingUrl??p.LastUrl)).ToList(),Groups=w.pages.Select(p=>p.Group).ToList(),Active=w.pages.IndexOf(w.current)}).ToList();
            if(saved.Count==0)return;
            var bytes=System.Text.Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(saved));
            string tmp=SessionFile+".tmp";
            File.WriteAllBytes(tmp,System.Security.Cryptography.ProtectedData.Protect(bytes,null,System.Security.Cryptography.DataProtectionScope.CurrentUser));
            if(File.Exists(SessionFile))File.Replace(tmp,SessionFile,null);else File.Move(tmp,SessionFile);
        }catch(SystemException){/* Leave the last successful snapshot intact. */}
    }
    void RestoreBackground(SavedWindow state){
        for(int i=0;i<state.Urls.Count;i++){
            if(i==state.Active)continue;
            string url=state.Urls[i];
            var p=new Page{Window=this,PendingUrl=url,Dock=DockStyle.Fill,DefaultBackgroundColor=host.BackColor,
                Title=url==Home?"Новая вкладка":IsCenter(url)?"Melan · "+new Uri(url).AbsolutePath.Trim('/') : new Uri(url).Host,IconOrigin=url};
            pages.Insert(Math.Min(i,pages.Count),p);
        }
        if(state.Groups!=null && state.Groups.Count==pages.Count){
            TabGroup last=null;
            for(int i=0;i<pages.Count;i++){
                var g=state.Groups[i];
                if(g!=null && !String.IsNullOrEmpty(g.Name) && !String.IsNullOrEmpty(g.Id)){
                    if(last==null || last.Id!=g.Id)last=g;
                    pages[i].Group=last;
                }else last=null;
            }
        }
        FitTabs();
    }
    void ExitAll(){
        SaveSession();exiting=true;
        foreach(var w in windows.ToArray())w.Close();
    }
    void RegisterWindow()
    {
        windows.Add(this);
        FormClosing+=(s,e)=>{
            if(!exiting && (windows.Count==1 || e.CloseReason==CloseReason.WindowsShutDown)){
                SaveSession();if(e.CloseReason==CloseReason.WindowsShutDown)exiting=true;
            }
        };
        FormClosed+=delegate{foreach(var p in pages)if(p.PendingUrl!=null)p.Dispose();};
        FormClosed+=delegate{
            windows.Remove(this);
            if(windows.Count==0 && launchEvent!=null)Application.ExitThread();
        };
        Disposed+=delegate{windows.Remove(this);};
        strip.Cursor=Cursors.Arrow;
        strip.MouseCaptureChanged+=delegate{if(!showingPreview && !strip.Capture && dragged!=null)CancelDrag();};
        strip.MouseMove+=(s,e)=>DragAt(e);
        motionTimer.Tick+=delegate{PruneMotion(motionClock.ElapsedMilliseconds);strip.Invalidate();};
        Disposed+=delegate{motionTimer.Dispose();ClearPreview();};
    }
    struct Shift{public int Pixels;public long Start;}
    readonly Dictionary<Page,Shift> shifts=new Dictionary<Page,Shift>();
    readonly Timer motionTimer=new Timer{Interval=15};
    readonly System.Diagnostics.Stopwatch motionClock=System.Diagnostics.Stopwatch.StartNew();
    const int MotionDuration=165;
    int grab,dragAxis,dragStart;
    Page landing;
    int Axis(Point p){return side?p.Y:p.X;}
    int VisualOffset(Page page,int slot,long now){
        if(dragging && page==dragged)return dragAxis-slot;
        Shift shift;
        if(!shifts.TryGetValue(page,out shift))return 0;
        double remaining=Math.Max(0,1.0-(now-shift.Start)/(double)MotionDuration);
        return (int)Math.Round(shift.Pixels*remaining*remaining*remaining);
    }
    void ShiftFrom(Page page,int pixels,long now){
        if(preferences.SimpleEffects || pixels==0){shifts.Remove(page);return;}
        shifts[page]=new Shift{Pixels=pixels,Start=now};motionTimer.Start();
    }
    void PruneMotion(long now){
        foreach(var p in shifts.Keys.ToArray())
            if(p.IsDisposed || now-shifts[p].Start>=MotionDuration)shifts.Remove(p);
        if(landing!=null && !shifts.ContainsKey(landing))landing=null;
        if(shifts.Count==0)motionTimer.Stop();
    }
    void StopMotion(){
        motionTimer.Stop();shifts.Clear();landing=null;
    }
    void BeginDrag(Page page,Point point){
        StopMotion();
        dragPoint=point;dragged=page;dragStart=pages.IndexOf(page);
        dragAxis=(tabRows.IndexOf(page)-first)*Slot;grab=Axis(point)-dragAxis;
        strip.Capture=true;
    }
    void DragAt(MouseEventArgs e){
        if(dragged==null || e.Button!=MouseButtons.Left)return;
        if(!dragging && Math.Abs(e.X-dragPoint.X)+Math.Abs(e.Y-dragPoint.Y)<7)return;
        int old=tabRows.IndexOf(dragged);
        if(old<0 || VisibleTabs<1){CancelDrag();return;}
        dragging=true;Hover(-1);
        FollowTab(e.Location);
        int size=Slot;
        dragAxis=Math.Max(0,Math.Min((VisibleTabs-1)*size,Axis(e.Location)-grab));
        int next=first+(dragAxis+size/2)/size;
        var target=tabRows[next] as Page;
        overGroup=RowAt(e.Location) as TabGroup;
        if(next!=old && target!=null && target.Group==dragged.Group && strip.ClientRectangle.Contains(e.Location)){
            int direction=Math.Sign(next-old);
            long now=motionClock.ElapsedMilliseconds;
            for(int i=old+direction;i!=next+direction;i+=direction){
                var p=tabRows[i] as Page;
                if(p==null)continue;
                ShiftFrom(p,VisualOffset(p,(i-first)*size,now)+direction*size,now);
            }
            MoveWithin(dragged,pages.IndexOf(target));
        }
        strip.Invalidate();
    }
    void MoveWithin(Page page,int index){
        if(!pages.Contains(page)||pages.IndexOf(page)==index)return;
        pages.Remove(page);pages.Insert(index,page);FitTabs();
    }
    void CancelDrag(){
        var page=dragged;bool moved=dragging;
        dragged=null;dragging=false;
        ClearPreview();
        if(moved && pages.Contains(page)){
            landing=page;
            ShiftFrom(page,dragAxis-(tabRows.IndexOf(page)-first)*Slot,motionClock.ElapsedMilliseconds);
            if(!shifts.ContainsKey(page))landing=null;
        }
        if(strip.Capture)strip.Capture=false;
        if(!finished){
            strip.Invalidate();
            if(side)RequestDrawer(strip.ClientRectangle.Contains(strip.PointToClient(Cursor.Position)));
        }
    }
    void EndDrag(Point point){
        var page=dragged;bool moved=dragging;CancelDrag();
        if(!moved || page==null || !pages.Contains(page))return;
        if(strip.ClientRectangle.Contains(point)){
            var row=RowAt(point);
            var group=row is Page?((Page)row).Group:row as TabGroup;
            if(row!=null && group!=page.Group){
                if(row is Page){
                    StopMotion();
                    int at=pages.IndexOf((Page)row);
                    pages.Remove(page);page.Group=group;pages.Insert(at,page);FitTabs();
                }else GroupPage(page,group);
            }
            return;
        }
        Point screen=strip.PointToScreen(point);
        foreach(var other in windows.ToArray()){
            if(other==this || !other.Visible || other.WindowState==FormWindowState.Minimized)continue;
            var local=other.strip.PointToClient(screen);
            if(!other.strip.ClientRectangle.Contains(local))continue;
            Transfer(page,other,other.TabAt(local));return;
        }
        var area=strip.ClientRectangle;area.Inflate(28,28);
        if(!area.Contains(point))NewWindow(page,null,screen);
    }
    Orbit NewWindow(Page page,SavedWindow state=null,Point? drop=null){
        if(starting || (page!=null && (!pages.Contains(page)||(page.CoreWebView2==null && page.PendingUrl==null))))return null;
        var target=new Orbit(this);
        target.Opacity=Opacity;target.ShowInTaskbar=ShowInTaskbar;
        var work=Screen.FromPoint(drop??Cursor.Position).WorkingArea;
        target.StartPosition=FormStartPosition.Manual;
        target.Size=new Size(Math.Min(Width,work.Width-32),Math.Min(Height,work.Height-32));
        int x=drop.HasValue?drop.Value.X-105:Left+36,y=drop.HasValue?drop.Value.Y-22:Top+36;
        target.Location=new Point(Math.Max(work.Left,Math.Min(x,work.Right-target.Width)),Math.Max(work.Top,Math.Min(y,work.Bottom-target.Height)));
        target.Show();
        if(page==null)target.Open(state==null?null:state.Urls[state.Active]);else Transfer(page,target,-1);
        return target;
    }
    void Transfer(Page page,Orbit target,int index){
        int old=pages.IndexOf(page);
        if(old<0 || (page.CoreWebView2==null && page.PendingUrl==null) || target==this || target.finished)return;
        if(InPair(page))StopSplit();
        pages.Remove(page);Hover(-1);
        if(page==current){
            current=null;SyncVault(false);
            if(pages.Count!=0)SelectPage(pages[Math.Min(old,pages.Count-1)]);
        }
        page.Window=target;
        page.Group=index>=0 && index<target.pages.Count?target.pages[index].Group:null;
        page.Visible=false;
        if(page.PendingUrl==null)target.host.Controls.Add(page);
        target.pages.Insert(index<0?target.pages.Count:index,page);
        target.SelectPage(page);target.Activate();
        FitTabs();
        if(pages.Count==0)Close();
    }

    public sealed class SiteGroup{
        public string Name;
        public List<string> Links=new List<string>();
    }
    static string GroupsFile{get{return Path.Combine(Data,"site-groups.json");}}
    static List<SiteGroup> groups;
    static bool WebLink(string link){
        Uri u;
        return Uri.TryCreate(link,UriKind.Absolute,out u)&&(u.Scheme=="http"||u.Scheme=="https")&&u.UserInfo==""&&!IsCenter(link)&&link!=Home;
    }
    void OpenGroups(Page from){
        string url=from==null || from.CoreWebView2==null?"":from.CoreWebView2.Source;
        if(WebLink(url))pendingSite=url;
        ShowCenter(GroupsPage);
    }
    string pendingSite="";
    void SendGroups(Page page){
        if(page!=current || page.CoreWebView2.Source!=GroupsPage)return;
        var json=new JavaScriptSerializer();
        if(groups==null)groups=File.Exists(GroupsFile)?json.Deserialize<List<SiteGroup>>(File.ReadAllText(GroupsFile)):new List<SiteGroup>();
        page.CoreWebView2.PostWebMessageAsJson(json.Serialize(new{kind="groups",groups,pendingSite}));
    }
    void HandleGroupCommand(Page page,string command){
        string[] fields=command.Split(new[]{':'},3);
        int index;
        if(groups==null||fields.Length!=3||!int.TryParse(fields[1],out index))return;
        string name=fields[2].Trim();
        var serializer=new JavaScriptSerializer();
        var next=serializer.Deserialize<List<SiteGroup>>(serializer.Serialize(groups));
        if(fields[0]=="create"){
            if(name.Length==0 || name.Length>60)return;
            next.Add(new SiteGroup{Name=name});index=next.Count-1;
        }
        if(index<0||index>=next.Count)return;
        var g=next[index];
        int n;
        switch(fields[0]){
            case "create":case "add":
                if(WebLink(pendingSite) && !g.Links.Contains(pendingSite))g.Links.Add(pendingSite);break;
            case "visit":case "remove":
                if(!int.TryParse(name,out n)||n<0||n>=g.Links.Count)return;
                if(fields[0]=="visit"){if(WebLink(g.Links[n]))Open(g.Links[n]);return;}
                g.Links.RemoveAt(n);break;
            case "all":
                if(g.Links.Count>10 && MessageBox.Show(this,"Открыть все вкладки ("+g.Links.Count+")?","Melan",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                foreach(string url in g.Links.Where(WebLink))Open(url);return;
            case "delete":
                if(MessageBox.Show(this,"Удалить группу «"+g.Name+"» и ссылки из неё?","Группы сайтов",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                next.RemoveAt(index);break;
            case "rename":if(name.Length==0||name.Length>60)return;g.Name=name;break;
            default:return;
        }
        string tmp=GroupsFile+".tmp";File.WriteAllText(tmp,serializer.Serialize(next));
        if(File.Exists(GroupsFile))File.Replace(tmp,GroupsFile,null);else File.Move(tmp,GroupsFile);
        groups=next;
        if(fields[0]=="create"||fields[0]=="add")pendingSite="";
        foreach(var w in windows.ToArray())if(w.current!=null && w.current.CoreWebView2!=null)w.SendGroups(w.current);
    }
}

