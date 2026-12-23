using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

sealed partial class Orbit : Form
{
    const string Home = "https://home.orbit.invalid/";
    static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OrbitBrowser");
    static readonly string LayoutFile = Path.Combine(Data,"tabs.txt");
    readonly Surface toolbar = new Surface(), strip = new Surface(), field = new Surface();
    readonly Panel host = new Panel();
    readonly TextBox bar = new TextBox();
    readonly ToolTip tips = new ToolTip {InitialDelay=350,ReshowDelay=100};
    readonly ToolButton back, next, swap, add;
    readonly List<Page> pages = new List<Page>();
    readonly Timer timer = new Timer {Interval=1500};
    readonly LoadSampler load = new LoadSampler();
    readonly byte[] homeBytes;
    CoreWebView2Environment env;
    Page current;
    enum Placement { Left, Right, Top, Bottom }
    Placement placement=Placement.Left;
    bool side { get {return placement==Placement.Left || placement==Placement.Right;} }
    bool rightRail { get {return placement==Placement.Right;} }
    bool sampling, finished;
    int first, hover=-1;

    sealed class Page : WebView2
    {
        public Orbit Window;
        public Page Opener;
        public string LoginOrigin;
        public DateTime LoginUntil {get;set;}
        public bool LoginActive {get{return LoginOrigin!=null && DateTime.UtcNow<LoginUntil;}}
        public TabGroup Group;
        public string PendingUrl,LastUrl;
        public Bitmap Image;
        public Bitmap Snapshot;
        public bool Capturing;
        public int Volume=100;
        public string Title="Новая вкладка";
        public string IconOrigin="";
        public readonly PageTraffic Traffic=new PageTraffic();
        public readonly Dictionary<string,int> BlockedHosts=new Dictionary<string,int>();
        public int Blocked;
        public Protection Mode;
        public bool ThirdParty,CookieUnsupported,Suspending,MediaPermission;
        public bool Customize,PendingState;
        public DateTime HiddenSince;
        public int IconVersion;
        public bool Ready;
        public bool AtHome {get{return CoreWebView2!=null && CoreWebView2.Source==Home;}}
        protected override void Dispose(bool disposing)
        {
            if(disposing && Image!=null){Image.Dispose(); Image=null;}
            if(disposing && Snapshot!=null){Snapshot.Dispose();Snapshot=null;}
            base.Dispose(disposing);
        }
    }

    [STAThread] static void Main()
    {
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        RunBrowser();
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark=1, title=0x232225;
        DwmSetWindowAttribute(Handle,20,ref dark,4);
        DwmSetWindowAttribute(Handle,35,ref title,4);
    }


    Orbit(Orbit parent=null)
    {
        if(parent==null){LoadPreferences();InitCaps();}
        else{router=parent.router;blocker=parent.blocker;env=parent.env;preferences=parent.preferences;starting=false;}
        timer.Interval=preferences.SampleRate==0?1500:preferences.SampleRate==1?3000:6000;
        appIcon=ReadIcon(SystemInformation.IconSize);
        
        Icon=appIcon;
        using(var logo=typeof(Orbit).Assembly.GetManifestResourceStream("Melan-128.png"))
        using(var image=Image.FromStream(logo))pigeon=new Bitmap(image,22,22);
        SetupWindow();
        Text="Melan";Font=new Font("Segoe UI",10);StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.None;
        ClientSize=new Size(Math.Min(1390,Screen.PrimaryScreen.WorkingArea.Width-48),
                            Math.Min(860,Screen.PrimaryScreen.WorkingArea.Height-72));
        MinimumSize=new Size(680,420);
        BackColor=Art.Chrome;
        using(var reader=new StreamReader(typeof(Orbit).Assembly.GetManifestResourceStream("Home.html")))
        using(var script=new StreamReader(typeof(Orbit).Assembly.GetManifestResourceStream("Home.js")))
            using(var logo=typeof(Orbit).Assembly.GetManifestResourceStream("Melan-128.png"))
        using(var buffer=new MemoryStream())
        {
            logo.CopyTo(buffer);
            homeBytes=System.Text.Encoding.UTF8.GetBytes(reader.ReadToEnd().Replace("melan-logo.png",
                "data:image/png;base64,"+Convert.ToBase64String(buffer.ToArray())).Replace("/*HOME_SCRIPT*/",script.ReadToEnd()));
        }
        try {
            Directory.CreateDirectory(Data);
            Placement saved;
            if(File.Exists(LayoutFile) && Enum.TryParse(File.ReadAllText(LayoutFile).Trim(),true,out saved)
                && Enum.IsDefined(typeof(Placement),saved))placement=saved;
        }
        catch(IOException){} catch(UnauthorizedAccessException){}
        Controls.AddRange(new Control[]{host,toolbar,strip});
        host.BackColor=Color.FromArgb(11,12,22);
        toolbar.BackColor=strip.BackColor=Art.Chrome;
        swap=ButtonAt("side",6,"Положение вкладок   Ctrl+Shift+S",PlacementMenu);
        ButtonAt("tabs",40,"Все вкладки",TabList);
        back=ButtonAt("back",78,"Назад",()=>current.GoBack());
        next=ButtonAt("next",111,"Вперёд",()=>current.GoForward());
        ButtonAt("refresh",144,"Обновить   Ctrl+R",()=>current.Reload());
        ButtonAt("home",177,"На главную",()=>current.CoreWebView2.Navigate(Home));
        NetworkButton();

        endSplit=ButtonAt("unsplit",-140,"Завершить разделение   Ctrl+Shift+2",StopSplit);
        endSplit.Visible=false;
        ButtonAt("download",-106,"Загрузки   Ctrl+J",ShowDownloads);
        ButtonAt("extensions",-72,"Расширения",Extensions);
        ButtonAt("menu",-38,"Меню Melan",MainMenu);
        SetupStoreButton();
        SetupCenter();
        toolbar.Controls.Add(field);
        field.BackColor=Art.Chrome;
        field.Paint+=(s,e)=>{
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            var bounds=new Rectangle(1,1,field.Width-2,field.Height-2);
            Art.Fill(g,Art.Field,bounds,9);
            if(bar.Focused)using(var path=Art.Box(bounds,9))using(var pen=new Pen(Art.Accent))g.DrawPath(pen,path);
            if(current==null || current.AtHome)Art.Icon(g,"search",19,17,Color.LightGray);
            else DrawSiteIcon(g,current,19,17);
        };
        bar.BorderStyle=BorderStyle.None;bar.BackColor=Art.Field;bar.ForeColor=Art.Text;
        bar.Font=new Font("Segoe UI",10);bar.AccessibleName="Адрес или поиск";
        bar.GotFocus+=delegate{field.Invalidate();};bar.LostFocus+=delegate{field.Invalidate();};
        bar.KeyDown+=(s,e)=>{
            if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Go(e.Alt);}
            if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;Sync();if(current!=null)current.Focus();}
        };
        field.Controls.Add(bar);field.Click+=delegate{bar.Focus();bar.SelectAll();};
        SetupShield();
        add=new ToolButton("plus"){AccessibleName="Новая вкладка"};
        tips.SetToolTip(add,"Новая вкладка   Ctrl+T");
        add.Click+=delegate{Open(null);};strip.Controls.Add(add);
        InitTabs();InitSplit();InitMenuDismissal();
        strip.MouseWheel+=(s,e)=>{if(current!=null)SelectPage(pages[Math.Max(0,Math.Min(pages.Count-1,pages.IndexOf(current)-Math.Sign(e.Delta)))]);};
        ApplyPanels();
        Resize+=delegate{Arrange();};Arrange();
        Shown+=ListenForLaunches;
        if(parent==null)Shown+=Initialize;
        else Shown+=delegate{timer.Start();RefreshProxy();};
        RegisterWindow();
        timer.Tick+=delegate{Sample();ExpireLoginModes();RetireIdlePages();FlushTotals();ReportLimits();
            if(launchEvent!=null && !starting && preferences.AutoCheck && DateTime.UtcNow>=nextReleaseCheck)CheckRelease(false);};
        FormClosed+=delegate{HideMini();FlushTotals(true);};
        Deactivate+=delegate{HideMini();};
        FormClosed+=delegate{finished=true;timer.Dispose();drawerTimer.Dispose();domainFont.Dispose();tips.Dispose();if(!sampling)load.Dispose();};
    }

    ToolButton ButtonAt(string icon,int x,string tip,Action action)
    {
        var b=new ToolButton(icon){Top=5,Tag=x,AccessibleName=tip};
        tips.SetToolTip(b,tip);toolbar.Controls.Add(b);
        b.Click+=delegate{if(current!=null && current.CoreWebView2!=null)action();};
        return b;
    }

    void Arrange()
    {
        if(WindowState==FormWindowState.Minimized)return;
        int w=ClientSize.Width,h=ClientSize.Height;
        if(fullScreen){
            toolbar.Visible=strip.Visible=false;
            host.SetBounds(0,0,w,h);FitPair();return;
        }
        toolbar.Visible=strip.Visible=true;
        toolbar.SetBounds(0,0,w,42);
        int left=6,right=38;
        foreach(string name in panelOrder){
            var button=panelButtons[name];
            if(name=="download" || name=="extensions")continue;
            button.Tag=left;left+=34;
        }
        left+=8;
        foreach(string name in panelOrder.Reverse()){
            if(name=="download" || name=="extensions")panelButtons[name].Tag=-(right+=34);
        }
        if(splitLeft!=null)endSplit.Tag=-(right+=34);
        install.Tag=-(right+91);
        if(offer!=null)right+=91;
        proxyBadge.Tag=-(right+120);
        foreach(Control b in toolbar.Controls)
            if(b.Tag is int)b.Left=(int)b.Tag<0?w+(int)b.Tag:(int)b.Tag;
        int limit=proxyBadge.Left-10;
        int fw=Math.Max(96,Math.Min(addressPercent==59?1080:1600,Math.Min(limit-left,Math.Max(w*addressPercent/100,320))));
        field.SetBounds(Math.Min(limit-fw,Math.Max(left,(w-fw)/2)),4,fw,34);
        bar.SetBounds(36,(34-bar.PreferredHeight)/2,fw-85,bar.PreferredHeight);
        shield.SetBounds(fw-46,3,42,28);
        swap.Symbol=placement==Placement.Left?"side":placement.ToString().ToLowerInvariant();swap.Invalidate();
        strip.SetBounds(rightRail?w-drawerWidth:0,placement==Placement.Bottom?h-40:42,side?drawerWidth:w,side?h-42:40);
        host.SetBounds(placement==Placement.Left?Rail:0,placement==Placement.Top?82:42,side?w-Rail:w,side?h-42:h-82);
        FitPair();
        FitTabs();
    }

    void SetPlacement(Placement value)
    {
        ResetDrawer();
        placement=value;first=0;Arrange();
        NotifyCenter();
        try {File.WriteAllText(LayoutFile,placement.ToString().ToLowerInvariant());}
        catch(IOException){}catch(UnauthorizedAccessException){}
    }

    static bool ProfileBusy(Exception error)
    {
        for(;error!=null;error=error.InnerException)
            if(error.HResult==unchecked((int)0x8007139F))return true;
        return false;
    }

    bool starting=true;
    async void Initialize(object sender,EventArgs args)
    {
        try
        {
            await Task.WhenAll(router.Start(),Task.Run((Action)blocker.Load));
            if(finished)return;
            var options=new CoreWebView2EnvironmentOptions {AreBrowserExtensionsEnabled=true,AdditionalBrowserArguments=router.Flags+(preferences.VideoMode==1?" --disable-accelerated-video-decode --disable_direct_composition_video_overlays":preferences.VideoMode==2?" --disable-gpu --disable-accelerated-video-decode":"")};
            // The previous WebView2 process may release its profile after Melan exits.
            // A new local router has different arguments, so retry the entire first view.
            int[] delays={250,750,1500};
            int attempt=0;
            while(!finished)
            {
                try
                {
                    env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Data,"Profile"),options);
                    if(finished)return;
                    var saved=LoadSession();
                    await CreateTab(saved[0].Urls[saved[0].Active]);
                    if(finished)return;
                    starting=false;
                    timer.Start();
                    RefreshProxy();
                    RestoreBackground(saved[0]);
                    foreach(var state in saved.GetRange(1,saved.Count-1)){
                        var other=NewWindow(null,state);
                        if(other!=null)other.RestoreBackground(state);
                    }
                    if(saved.Count>1)Activate();
                    if(Array.IndexOf(Environment.GetCommandLineArgs(),"--passwords")>=0)ShowCenter(PasswordPage);
                    return;
                }
                catch(Exception error)
                {
                    if(finished)return;
                    if(!ProfileBusy(error))throw;
                    env=null;
                }
                Text="Ожидание профиля  –  Melan";
                if(attempt==delays.Length)
                {
                    if(MessageBox.Show(this,"Профиль Melan пока занят. Сохраните нужные вкладки и закройте старую версию Melan через «Выход» в трее. Если она уже закрыта, подождите несколько секунд и нажмите «Повторить».",
                        "Melan · Профиль занят",MessageBoxButtons.RetryCancel,MessageBoxIcon.Information)!=DialogResult.Retry)
                    { Close(); return; }
                    attempt=0;
                }
                await Task.Delay(delays[attempt++]);
            }
        }
        catch(Exception ex){if(!finished){MessageBox.Show(this,ex.Message,"Melan");Close();}}
    }
    void Go(bool separate=false)
    {
        string q=bar.Text.Trim();if(q==""||current==null||current.CoreWebView2==null)return;
        if(q=="melan://groups"){current.CoreWebView2.Navigate(GroupsPage);return;}
        if(q=="melan://import"){current.CoreWebView2.Navigate(PasswordPage);return;}
        if(q=="melan://settings" || q=="melan://store" || q=="melan://passwords"){
            current.CoreWebView2.Navigate(q.EndsWith("store")?StorePage:q.EndsWith("passwords")?AccountPage:SettingsPage);return;
        }
        Uri u;
        if(!Uri.TryCreate(q.Contains("://")?q:"https://"+q,UriKind.Absolute,out u)||
            (u.Scheme!="https" && u.Scheme!="http")||(!u.Host.Contains(".")&&u.Host!="localhost")||q.Contains(" "))
            u=new Uri(SearchUrl()+Uri.EscapeDataString(q));
        if(separate){Open(u.AbsoluteUri,current);return;}
        current.Source=u;current.Focus();
    }

    void Sync()
    {
        if(current==null || finished)return;
        var c=current.CoreWebView2;
        bar.Text=c==null||current.AtHome||c.Source=="about:blank"?"":IsCenter(c.Source)?"melan://"+new Uri(c.Source).AbsolutePath.TrimStart('/'):c.Source;
        back.Enabled=c!=null && c.CanGoBack;next.Enabled=c!=null && c.CanGoForward;
        Text=current.Title+WindowSuffix;SyncVault(c!=null && c.Source==AccountPage);
        RefreshProxy();UpdateStoreButton();
        strip.Invalidate();field.Invalidate();shield.Invalidate();
    }

    void SelectPage(Page page)
    {
        if(splitLeft!=null && !InPair(page))StopSplit();
        if(page.Group!=null)page.Group.Folded=false;
        if(page.PendingUrl!=null){
            var url=page.PendingUrl;page.PendingUrl=null;
            ActivateSaved(page,url);return;
        }
        if(current!=page)
        {
            var old=current;if(old!=null && !InPair(old))RefreshImage(old);
            current=page;Wake(page);page.Visible=true;page.BringToFront();
            if(old!=null && !InPair(old)){old.Visible=false;old.HiddenSince=DateTime.UtcNow;}
            if(page.PendingState){page.PendingState=false;SendState(page);}
        }
        FitTabs();Sync();
        if(vaultPanel!=null)vaultPanel.Focus();else if(page.AtHome || page.CoreWebView2==null)bar.Focus();else page.Focus();
        if(page.Ready && page.AtHome)Sample();
    }

    void ClosePage(Page page,bool remember=true)
    {
        int i=pages.IndexOf(page);
        if(i<0)return;
        if(pages.Count==1){Close();return;}
        if(remember){
            closedTabs.Insert(0,new ClosedTab{Url=SafePage(page.PendingUrl??page.LastUrl),Index=i,Group=page.Group,At=DateTime.UtcNow});
            if(closedTabs.Count>30)closedTabs.RemoveAt(30);
        }
        var partner=InPair(page)?(page==splitLeft?splitRight:splitLeft):null;
        if(partner!=null)StopSplit();
        pages.Remove(page);Hover(-1);
        foreach(var p in pages)if(p.Opener==page)p.Opener=null;
        if(page==current)SelectPage(partner??(pages.Contains(page.Opener)?page.Opener:pages[Math.Min(i,pages.Count-1)]));
        page.Dispose();FitTabs();
    }

    async void Open(string url,Page source=null,int side=-1,TabGroup group=null)
    {
        if(starting || env==null || finished)return;
        var left=splitLeft;var right=splitRight;double saved=ratio;
        if(left!=null && side<0 && (url==null || WebLink(url))){
            OfferPane(left,right,choice=>{
                if(splitLeft==left && splitRight==right)Open(url,source,choice,group);
            });
            return;
        }
        try {
            var pending=CreateTab(url,null,source??(url!=null && WebLink(url)?current:null));
            var tab=current;
            if(group!=null && tab!=null && tab!=left && tab!=right)GroupPage(tab,group);
            await pending;
            if(left!=null && side>0)PlaceNew(tab,left,right,saved,side);
        }
        catch(Exception ex)
        {
            if(finished)return;
            MessageBox.Show(this,ProfileBusy(ex)?"Не удалось открыть вкладку. Проверьте, закрыты ли другие версии Melan.":ex.Message,"Melan");
            if(pages.Count==0)Close();
        }
    }

    async void ActivateSaved(Page page,string url)
    {
        try{await CreateTab(url,page);}
        catch{if(!finished)MessageBox.Show(this,"Не удалось восстановить вкладку.","Melan");}
    }

    async Task CreateTab(string url,Page existing=null,Page source=null,CoreWebView2NewWindowRequestedEventArgs popup=null)
    {
        var page=existing??new Page{Window=this,Dock=DockStyle.Fill,DefaultBackgroundColor=host.BackColor};
        page.LastUrl=url??Home;
        try
        {
            if(existing==null){
                int at=source==null?-1:pages.IndexOf(source);
                if(at<0)pages.Add(page);
                else{
                    page.Group=source.Group;
                    if(popup!=null)page.Opener=source;
                    pages.Insert(at+1,page);
                }
            }
            page.Enter+=delegate{page.Window.ActivatePane(page);};
            page.GotFocus+=delegate{page.Window.DismissOnWebFocus(page);page.Window.ActivatePane(page);};
            host.Controls.Add(page);SelectPage(page);
            await page.EnsureCoreWebView2Async(env);
            if(page.IsDisposed || finished)return;
            var c=page.CoreWebView2;
            Authenticate(c);
            BindCenter(page,c);
            WatchTraffic(page,c);
            InitProtection(page,c);
            c.PermissionRequested+=(s,e)=>page.Window.AskMedia(page,e);
            c.AddWebResourceRequestedFilter(Home, CoreWebView2WebResourceContext.Document,CoreWebView2WebResourceRequestSourceKinds.Document);
            c.WebResourceRequested+=(s,e)=>{
                var address=e.Request.Uri;
                if(address==Home)e.Response=env.CreateWebResourceResponse(new MemoryStream(homeBytes,false),200,"OK",
                    "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src 'self' data: blob:; frame-ancestors 'none'; base-uri 'none'");
                else if(address.StartsWith(Home+"scene/",StringComparison.Ordinal) && c.Source==Home){
                    string image=address.Substring((Home+"scene/").Length);
                    if(image=="samurai" || image=="samurai-sm" || image=="fjord" || image=="city" || image=="orbit" || image=="fjord-sm" || image=="city-sm" || image=="orbit-sm"){
                        var stream=typeof(Orbit).Assembly.GetManifestResourceStream(image+".jpg");
                        if(stream!=null)e.Response=env.CreateWebResourceResponse(stream,200,"OK","Content-Type: image/jpeg\r\nCache-Control: private, max-age=86400");
                    }
                }
            };
            c.NavigationStarting+=(s,e)=>{
                if(page.Snapshot!=null){page.Snapshot.Dispose();page.Snapshot=null;}
                if(page.Visible && page.Window.openPopup!=page.Window.paneOffer && page.Window.openPopup!=page.Window.proxyPopup)page.Window.DismissPopup();
                page.Ready=false;
                if(e.Uri==AccountPage && page.Window.InPair(page))page.Window.StopSplit();
            };
            c.NavigationCompleted+=async (s,e)=>{
                page.Ready=e.IsSuccess;
                if(e.IsSuccess && !page.IsDisposed && !c.Profile.IsInPrivateModeEnabled)RecordVisit(c.Source,c.DocumentTitle);
                if(page.Ready){page.Window.UpdateIcon(page);page.Window.InitialImage(page,e.NavigationId);}
                if(page==page.Window.current && page.AtHome && page.Ready)page.Window.Sample();
                if(page.Ready && page.Volume!=100)await TabVolume(page,page.Volume);
            };
            c.SourceChanged+=delegate{
                if(c.Source!="about:blank")page.LastUrl=c.Source;
                Uri urlNow;
                string origin=Uri.TryCreate(c.Source,UriKind.Absolute,out urlNow)?urlNow.GetLeftPart(UriPartial.Authority):"";
                if(page.IconOrigin!=origin){
                    page.IconOrigin=origin;page.IconVersion++;
                    if(page.Image!=null){page.Image.Dispose();page.Image=null;}
                }
                if(page==page.Window.current)page.Window.Sync();else page.Window.strip.Invalidate();
            };
            c.HistoryChanged+=delegate{if(page==page.Window.current){page.Window.back.Enabled=c.CanGoBack;page.Window.next.Enabled=c.CanGoForward;}};
            c.DocumentTitleChanged+=delegate{
                page.Title=string.IsNullOrWhiteSpace(c.DocumentTitle)?c.Source:c.DocumentTitle;
                if(page==page.Window.current)page.Window.Text=page.Title+WindowSuffix;
                page.Window.strip.Invalidate();
            };
            c.FaviconChanged+=delegate{page.Window.UpdateIcon(page);};
            c.NewWindowRequested+=(s,e)=>{
                if(page.Visible)page.Window.DismissPopup();
                page.Window.OpenFromPage(page,e);
            };
            if(popup!=null)c.WindowCloseRequested+=delegate{
                if(!page.IsDisposed && !page.Window.finished)
                    page.Window.BeginInvoke(new Action(()=>{if(!page.IsDisposed)page.Window.ClosePage(page,false);}));
            };
            page.KeyDown+=(s,e)=>{if(page.Window.IsShortcut(e.KeyData)){
                e.Handled=true;e.SuppressKeyPress=true;Keys key=e.KeyData;page.Window.BeginInvoke(new Action(()=>page.Window.Shortcut(key)));
            }};
            if(popup!=null){popup.NewWindow=c;popup.Handled=true;return;}
            c.Navigate(url??Home);
            if(page==current && url==null)bar.Focus();
        }
        catch
        {
            if(page.IsDisposed || finished)return;
            if(pages.Count>1)ClosePage(page,false);
            else
            {
                current=null;
                pages.Remove(page);
                page.Dispose();
                Hover(-1);FitTabs();strip.Invalidate();field.Invalidate();
            }
            throw;
        }
    }

    async void UpdateIcon(Page page)
    {
        if(finished || page.IsDisposed || SiteRules.Domain(page.CoreWebView2.Source)=="")return;
        int version=++page.IconVersion;
        foreach(int delay in new[]{45,350,1200})
        {
            await Task.Delay(delay);
            if(finished || page.IsDisposed || page.IconVersion!=version)return;
            try{
                if(String.IsNullOrEmpty(page.CoreWebView2.FaviconUri))continue;
                // WebView2 returns a COM stream. GDI+ needs a seekable stream for PNG.
                using(var stream=await page.CoreWebView2.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png))
                using(var bytes=new MemoryStream())
                {
                    if(finished || page.IsDisposed || page.IconVersion!=version)return;
                    if(stream==null)continue;
                    stream.CopyTo(bytes);
                    if(bytes.Length==0)continue;
                    bytes.Position=0;
                    using(var image=Image.FromStream(bytes)){
                        var icon=new Bitmap(image,18,18);
                        if(page.Image!=null)page.Image.Dispose();
                        page.Image=icon;
                    }
                    strip.Invalidate();if(page==current)field.Invalidate();
                    return;
                }
            }
            catch(Exception){/* Icon data may not be ready until after navigation. */}
        }
    }

    static readonly Color[] tileColors={Color.FromArgb(153,205,252),Color.FromArgb(255,168,173),
        Color.FromArgb(131,224,205),Art.Accent,Color.FromArgb(253,201,133),Color.FromArgb(233,163,247)};
    void DrawSiteIcon(Graphics g,Page page,int x,int y)
    {
        if(page.Image!=null){g.DrawImageUnscaled(page.Image,x-9,y-9);return;}
        var hostName=SiteRules.Domain(page.IconOrigin);
        if(hostName==""){g.DrawImageUnscaled(pigeon,x-11,y-11);return;}
        if(hostName.StartsWith("www.") && hostName.Length>4)hostName=hostName.Substring(4);
        int index=0;
        foreach(char ch in hostName)index=(index*31+ch)%997;
        var rect=new Rectangle(x-9,y-9,18,18);
        Art.Fill(g,tileColors[index%tileColors.Length],rect,5);
        TextRenderer.DrawText(g,hostName.Substring(0,1).ToUpperInvariant(),Font,rect,Art.Field,
            TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine);
    }

    DateTime nextIdleCheck;
    static readonly int[] SleepSeconds={30,120,300,900};
    void RetireIdlePages()
    {
        if(finished || !blocker.Options.Economy || pages.Count<2 || DateTime.UtcNow<nextIdleCheck)return;
        nextIdleCheck=DateTime.UtcNow.AddSeconds(15);
        foreach(var page in pages){
            if(page!=current && page.Ready && !page.Visible && !page.MediaPermission && !page.Suspending &&
                !page.LoginActive && !pages.Any(p=>p.Visible && p.Opener==page) &&
                (DateTime.UtcNow-page.HiddenSince).TotalSeconds>=(page.AtHome?15:SleepSeconds[preferences.SleepDelay]))
                SleepPage(page);
        }
    }
    void Wake(Page page)
    {
        if(page.IsDisposed || page.CoreWebView2==null)return;
        try{if(page.CoreWebView2.IsSuspended){
            page.CoreWebView2.Resume();
            page.CoreWebView2.MemoryUsageTargetLevel=CoreWebView2MemoryUsageTargetLevel.Normal;
        }}catch(Exception){}
    }
    async void SleepPage(Page page)
    {
        await Park(page,false);
    }

    async void Sample()
    {
        if(finished || sampling)return;
        if(!preferences.Widgets || WindowState==FormWindowState.Minimized || current==null || !current.Ready || !current.AtHome)
        { load.Dispose();return; }
        sampling=true;
        var page=current;
        try
        {
            int mask=preferences.Meters;
            string json=await Task.Run(()=>{
                if((mask&2)==0)load.CloseGpu();
                int? cpu=(mask&1)!=0?load.Cpu():null,gpu=(mask&2)!=0?load.Gpu():null,ram=(mask&4)!=0?load.Ram():null;
                return "["+(cpu.HasValue?cpu.ToString():"null")+","+(gpu.HasValue?gpu.ToString():"null")+","+(ram.HasValue?ram.ToString():"null")+"]";
            });
            if(!finished && current==page && page.Ready && page.AtHome)
                await page.CoreWebView2.ExecuteScriptAsync("if(location.href==='https://home.orbit.invalid/' && window.updateLoad)window.updateLoad("+json+")");
        }
        catch(InvalidOperationException){}catch(COMException){}
        finally {sampling=false;if(finished)load.Dispose();}
    }

    bool fullScreen;
    Rectangle priorBounds;
    FormWindowState priorState;
    void ToggleScreen(){
        if(!fullScreen){
            priorState=WindowState;priorBounds=priorState==FormWindowState.Normal?Bounds:RestoreBounds;
            var monitor=Screen.FromControl(this);
            fullScreen=true;WindowState=FormWindowState.Normal;FormBorderStyle=FormBorderStyle.None;Bounds=monitor.Bounds;
        }else{
            fullScreen=false;FormBorderStyle=FormBorderStyle.Sizable;Bounds=priorBounds;WindowState=priorState;
        }
        Arrange();current.Focus();
    }
    static readonly HashSet<Keys> moreKeys=new HashSet<Keys>{
        Keys.Shift|Keys.Escape,Keys.Control|Keys.Shift|Keys.Y,Keys.Alt|Keys.P,
        Keys.Control|Keys.Shift|Keys.T,Keys.Control|Keys.H,Keys.Control|Keys.J,Keys.Control|Keys.F4,Keys.Control|Keys.S,Keys.F1,
        Keys.Control|Keys.Shift|Keys.W,Keys.Control|Keys.PageDown,Keys.Control|Keys.PageUp,
        Keys.Control|Keys.Shift|Keys.PageUp,Keys.Control|Keys.Shift|Keys.PageDown,
        Keys.Alt|Keys.Left,Keys.Alt|Keys.Right,Keys.Alt|Keys.Home,Keys.Alt|Keys.D,Keys.F6,Keys.F11,
        Keys.Control|Keys.E,Keys.Control|Keys.K,Keys.Control|Keys.Shift|Keys.R,Keys.Control|Keys.F5,
        Keys.Control|Keys.Oemplus,Keys.Control|Keys.Shift|Keys.Oemplus,Keys.Control|Keys.Add,
        Keys.Control|Keys.OemMinus,Keys.Control|Keys.Subtract,Keys.Control|Keys.D0,Keys.Control|Keys.NumPad0,
        Keys.Control|Keys.P,Keys.Control|Keys.Shift|Keys.D,Keys.Control|Keys.Shift|Keys.B,
        Keys.Alt|Keys.F,Keys.Alt|Keys.E,Keys.Control|Keys.Shift|Keys.A,Keys.F12,Keys.Control|Keys.Shift|Keys.I
    };
    bool IsShortcut(Keys k)
    {
        if(moreKeys.Contains(k) || k>=(Keys.Control|Keys.D1) && k<=(Keys.Control|Keys.D9) ||
            k==Keys.Escape && (fullScreen || openPopup!=null))return true;
        return k==(Keys.Control|Keys.Shift|Keys.D2)||k==(Keys.Control|Keys.N)||k==(Keys.Control|Keys.D)||k==(Keys.Control|Keys.Shift|Keys.L)||k==(Keys.Control|Keys.Oemcomma)||k==(Keys.Control|Keys.Shift|Keys.Delete)||k==(Keys.Control|Keys.T)||k==(Keys.Control|Keys.W)||k==(Keys.Control|Keys.L)||
               k==(Keys.Control|Keys.Tab)||k==(Keys.Control|Keys.Shift|Keys.Tab)||
               k==(Keys.Control|Keys.Shift|Keys.S)||k==(Keys.Control|Keys.R)||k==Keys.F5;
    }
    void Shortcut(Keys k)
    {
        if(current==null || finished)return;
        if(k==(Keys.Shift|Keys.Escape)){TaskPanel();return;}
        if(k==(Keys.Control|Keys.Shift|Keys.Y)){Notebook();return;}
        if(k==(Keys.Alt|Keys.P)){VideoWindow(current);return;}
        if(k==Keys.Escape && openPopup!=null){openPopup.Close();return;}
        if(k==Keys.F1){ShortcutHelp();return;}
        if(k==Keys.Escape || k==Keys.F11){ToggleScreen();return;}
        if(k==(Keys.Control|Keys.Shift|Keys.T)){RestoreClosed();return;}
        if(k==(Keys.Control|Keys.Shift|Keys.W)){Close();return;}
        if(k==(Keys.Control|Keys.F4)){ClosePage(current);return;}
        if(k==(Keys.Control|Keys.H)){ShowHistory();return;}
        if(k==(Keys.Control|Keys.J)){ShowDownloads();return;}
        if(k==(Keys.Control|Keys.Shift|Keys.B)){OpenGroups(null);return;}
        if(k==(Keys.Control|Keys.Shift|Keys.A)){TabList();return;}
        if(k==(Keys.Alt|Keys.F) || k==(Keys.Alt|Keys.E)){MainMenu();return;}
        if(k>=(Keys.Control|Keys.D1)&&k<=(Keys.Control|Keys.D9)){
            int i=k==(Keys.Control|Keys.D9)?pages.Count-1:k-(Keys.Control|Keys.D1);
            if(i<pages.Count)SelectPage(pages[i]);return;
        }
        var key=k&Keys.KeyCode;
        if(key==Keys.PageUp||key==Keys.PageDown){
            int i=pages.IndexOf(current)+(key==Keys.PageUp?-1:1);
            if((k&Keys.Shift)!=0)MoveWithin(current,Math.Max(0,Math.Min(i,pages.Count-1)));
            else SelectPage(pages[(pages.Count+i)%pages.Count]);return;
        }
        if(k==Keys.F6||k==(Keys.Alt|Keys.D)||k==(Keys.Control|Keys.E)||k==(Keys.Control|Keys.K))k=Keys.Control|Keys.L;
        if(fullScreen && k==(Keys.Control|Keys.L))ToggleScreen();
        var c=current.CoreWebView2;
        if(c==null)return;
        if(k==(Keys.Alt|Keys.Left)){if(c.CanGoBack)c.GoBack();return;}
        if(k==(Keys.Alt|Keys.Right)){if(c.CanGoForward)c.GoForward();return;}
        if(k==(Keys.Alt|Keys.Home)){c.Navigate(Home);return;}
        if(k==(Keys.Control|Keys.P)){c.ShowPrintUI();return;}
        if(k==(Keys.Control|Keys.S)){SaveCurrent(c);return;}
        if(k==Keys.F12||k==(Keys.Control|Keys.Shift|Keys.I)){c.OpenDevToolsWindow();return;}
        if(k==(Keys.Control|Keys.Shift|Keys.R)||k==(Keys.Control|Keys.F5)){HardReload(c);return;}
        if(key==Keys.D0||key==Keys.NumPad0){current.ZoomFactor=1;return;}
        if(key==Keys.Oemplus||key==Keys.Add||key==Keys.OemMinus||key==Keys.Subtract){
            current.ZoomFactor=Math.Max(.25,Math.Min(5,current.ZoomFactor+(key==Keys.Add||key==Keys.Oemplus ? .1 : -.1)));return;
        }
        if(k==(Keys.Control|Keys.N)){NewWindow(null);return;}
        if(k==(Keys.Control|Keys.Shift|Keys.D2)){SplitWith(null);return;}
        if(k==(Keys.Control|Keys.D)){OpenGroups(current);return;}
        if(k==(Keys.Control|Keys.Shift|Keys.D)){GroupMenu(current);return;}
        if(k==(Keys.Control|Keys.Shift|Keys.L)){FillAccount();return;}
        if(k==(Keys.Control|Keys.Oemcomma)||k==(Keys.Control|Keys.Shift|Keys.Delete)){ShowCenter(SettingsPage);return;}
        if(k==(Keys.Control|Keys.L)){bar.Focus();bar.SelectAll();}
        else if(k==(Keys.Control|Keys.T))Open(null);
        else if(k==(Keys.Control|Keys.W))ClosePage(current);
        else if(k==(Keys.Control|Keys.Shift|Keys.S))PlacementMenu();
        else if((k&Keys.KeyCode)==Keys.Tab)SelectPage(pages[(pages.IndexOf(current)+((k&Keys.Shift)==0?1:-1)+pages.Count)%pages.Count]);
        else if(current.CoreWebView2!=null)current.Reload();
    }
    async void SaveCurrent(CoreWebView2 c){
        if(!WebLink(c.Source))return;
        try{await c.ShowSaveAsUIAsync();}
        catch(Exception){if(!finished)MessageBox.Show(this,"Не удалось открыть сохранение страницы.","Melan");}
    }
    async void HardReload(CoreWebView2 c){
        try{await c.CallDevToolsProtocolMethodAsync("Page.reload","{\"ignoreCache\":true}");}
        catch(Exception){if(!finished && current!=null && current.CoreWebView2==c)c.Reload();}
    }
    protected override bool ProcessCmdKey(ref Message m,Keys k)
    {
        if(k==Keys.Escape && dragged!=null){
            MoveWithin(dragged,Math.Min(pages.Count-1,dragStart));CancelDrag();StopMotion();return true;
        }
        if(IsShortcut(k)){Shortcut(k);return true;}
        return base.ProcessCmdKey(ref m,k);
    }
}





