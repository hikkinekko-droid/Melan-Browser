using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed partial class Orbit
{
    async Task TestPasswords()
    {
        if(!Data.Contains("test-session-"))throw new Exception("Test profile required");
        var core=current.CoreWebView2;
        var sample=Path.Combine(Data,"fixture.csv");
        string csv="name,url,username,password,note\r\n"+
            "Demo,https://login.example.test/entry,\"юзер,1\",\" a,\"\"b'\\c \",\"test\r\nnote\"\r\n"+
            "Demo,https://login.example.test:443/entry,\"юзер,1\",\" a,\"\"b'\\c \",\"test\r\nnote\"\r\n"+
            "Demo,https://login.example.test:8443/path,,dummypass2,\r\n"+
            "Demo,http://login.example.test/path,u,dummypass3,\r\n"+
            "Demo,javascript:void(0),u,no,\r\n"+
            "Demo,https://login.example.test,u,,\r\n";
        File.WriteAllText(sample,csv,new UTF8Encoding(true));
        var vault=LoginVault.Load(VaultPath);vault.Merge(sample);
        if(vault.Added!=3 || vault.Skipped!=2 || vault.Duplicate!=1)throw new Exception("CSV counting failed");
        vault.Save(VaultPath);
        if(Encoding.UTF8.GetString(File.ReadAllBytes(VaultPath)).Contains("dummypass"))throw new Exception("Plaintext found");
        vault=LoginVault.Load(VaultPath);vault.Merge(sample);
        var record=vault.Rows[0];
        if(vault.Added!=0 || vault.Duplicate!=4 || record.User!="юзер,1" || record.Secret!=" a,\"b'\\c " ||
            record.Origin!="https://login.example.test" || vault.Rows[1].Origin==record.Origin ||
            vault.Rows[2].Origin==record.Origin || LoginVault.OriginOf("https://login.example.test@other.test")!=null)
            throw new Exception("CSV round trip or origin check failed");
        vault.Rows.RemoveAt(2);vault.Save(VaultPath);
        if(LoginVault.Load(VaultPath).Rows.Count!=2)throw new Exception("Vault update failed");
        File.WriteAllText(sample,"name,example\r\nA,B");
        try{vault.Merge(sample);throw new Exception("Wrong headers accepted");}catch(InvalidDataException){}
        Console.WriteLine("Local CSV, Unicode, quoting, encrypted round trip, duplicates, invalid rows, account removal OK");
        core.Navigate(PasswordPage);await WaitTitle("Импорт паролей");await Task.Delay(350);
        if(bar.Text!="melan://import" || await core.ExecuteScriptAsync("!$('#passwords').hidden && !$('#accounts').disabled && !document.body.innerText.includes('dummypass') && document.documentElement.scrollWidth===innerWidth")!="true")
            throw new Exception("Import view failed");
        using(var file=File.Create("tests/passwords.png"))await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
        var oldSize=ClientSize;
        ClientSize=new Size(680,500);await Task.Delay(150);
        using(var file=File.Create("tests/passwords-small.png"))await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
        Console.WriteLine(await core.ExecuteScriptAsync("[innerWidth,document.documentElement.clientWidth,document.documentElement.scrollWidth,$('#importCsv').getBoundingClientRect().right]"));
        if(await core.ExecuteScriptAsync("document.documentElement.scrollWidth<=document.documentElement.clientWidth && $('#importCsv').getBoundingClientRect().right<=document.documentElement.clientWidth")!="true")
            throw new Exception("Narrow import page overflow");
        ClientSize=oldSize;await Task.Delay(100);
        core.AddWebResourceRequestedFilter("https://login.example.test/*",CoreWebView2WebResourceContext.Document);
        core.WebResourceRequested+=(s,e)=>{
            if(e.Request.Uri=="https://login.example.test/form")
                e.Response=env.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(
                    "<title>TestLogin</title><form><input id=u autocomplete=username><input id=p type=password></form>")),200,"OK","Content-Type: text/html; charset=utf-8");
        };
        core.Navigate("https://login.example.test/form");await WaitTitle("TestLogin");
        if(await core.ExecuteScriptAsync(FillScript(vault.Rows[1]))!="false" || await core.ExecuteScriptAsync(FillScript(record))!="true" ||
            await core.ExecuteScriptAsync("u.value==='юзер,1' && p.value===' a,\"b\\'\\\\c '")!="true")throw new Exception("Site form or port guard failed");
        await core.ExecuteScriptAsync("p.value='';document.forms[0].action='https://other.example.test/'");
        if(await core.ExecuteScriptAsync(FillScript(record))!="false" || await core.ExecuteScriptAsync("p.value===''")!="true")
            throw new Exception("Cross-origin submission guard failed");
        await core.ExecuteScriptAsync(@"(()=>{
          let canvas=document.createElement('canvas'),g=canvas.getContext('2d'),parts=[],n=0;
          document.body.append(canvas);canvas.width=300;canvas.height=150;
          let stream=canvas.captureStream(24),rec=new MediaRecorder(stream,{mimeType:'video/webm;codecs=vp8'});
          rec.ondataavailable=e=>parts.push(e.data);
          rec.onstop=()=>{window.streamBytes=parts.reduce((n,p)=>n+p.size,0);let v=window.movie=document.createElement('video');v.muted=true;v.loop=true;document.body.append(v);
            v.src=URL.createObjectURL(new Blob(parts,{type:'video/webm'}));v.play()};
          rec.start();let id=setInterval(()=>{g.fillStyle='hsl('+n*10+' 60% 50%)';g.fillRect(0,0,300,150);
          stream.getVideoTracks()[0].requestFrame();if(++n===60){clearInterval(id);rec.stop()}},50)
        })()");
        for(int i=0;i<80;i++){
            await Task.Delay(200);
            if(await core.ExecuteScriptAsync("!!(window.movie&&movie.getVideoPlaybackQuality().totalVideoFrames>3)")=="true")break;
        }
        Console.WriteLine(await core.ExecuteScriptAsync("[document.visibilityState,window.movie&&[movie.currentTime,movie.readyState,movie.paused,movie.error&&movie.error.message]]"));
        var frames=await core.ExecuteScriptAsync("window.movie&&movie.getVideoPlaybackQuality().totalVideoFrames");
        Console.WriteLine("WebM playback frames: "+frames+" bytes "+await core.ExecuteScriptAsync("window.streamBytes"));
        int decoded;bool videoOK=Int32.TryParse(frames,out decoded)&&decoded>=3;
        var original=current;
        var metrics=await Metrics(original);
        if(metrics==null||metrics[2]<=0)throw new Exception("No JS memory metrics");
        await TabVolume(original,37);
        if(await core.ExecuteScriptAsync("Math.round(movie.volume*100)")!="37")throw new Exception("Volume");
        await TabVolume(original,100);
        Console.WriteLine("Media level and tab metrics OK");
        var pip=await MediaEval(original,PiPScript);
        Console.WriteLine("PiP: "+pip);
        if(pip=="on")await MediaEval(original,PiPScript);
        Notebook();padText.Text="Test note";SavePad();padWindow.Close();
        SaveSession();var archived=PackProfile(true);
        if(!ReadBackup(archived).ContainsKey("accounts.bin") || ReadBackup(PackProfile(false)).ContainsKey("accounts.bin"))throw new Exception("Backup choice");
        AtomicWrite(PendingBackup,archived);
        AtomicWrite(PadFile,Seal(Encoding.UTF8.GetBytes("changed"),"notes"));
        ApplyPendingBackup();
        if(Encoding.UTF8.GetString(Unseal(File.ReadAllBytes(PadFile),"notes"))!="Test note" || BlockStats()[0]<4)throw new Exception("Restore/stats");
        Console.WriteLine("Backup round trip and block stats OK");
        await TestPanesAndSignIn(original);
        OpenGroups(current);await WaitTitle("Группы сайтов");await Task.Delay(350);
        var groupTab=current;
        await groupTab.CoreWebView2.ExecuteScriptAsync("$('#groupName').value='Работа';$('#createGroup').click()");
        await Task.Delay(400);
        if(!File.Exists(GroupsFile)||groups.Count!=1||groups[0].Links.Count!=1)throw new Exception("Group not saved");
        using(var file=File.Create("tests/groups.png"))await groupTab.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
        MoveWithin(original,1);
        if(pages[1]!=original)throw new Exception("Tab order");
        var second=NewWindow(original);
        await Task.Delay(500);
        if(second.current!=original||second.router!=router||await core.ExecuteScriptAsync("u.value==='юзер,1'")!="true")throw new Exception("Lost WebView state");
        second.Transfer(original,this,0);await Task.Delay(300);
        if(current!=original||!second.IsDisposed||await core.ExecuteScriptAsync("u.value==='юзер,1'")!="true")throw new Exception("Transfer back failed");
        ClosePage(groupTab);
        core.Navigate(AccountPage);await WaitTitle("Пароли");await Task.Delay(300);
        if(vaultPanel==null||vaultPanel.Controls.OfType<ListBox>().Single().Items.Count!=2)throw new Exception("Vault view");
        Picture(vaultPanel,"vault");
        Console.WriteLine("Site groups, tab reordering, live move to another window and back, vault OK");
        if(!videoOK)throw new Exception("Playback failed");
        vault.Rows.Clear();vault.Save(VaultPath);
        if(File.Exists(VaultPath))throw new Exception("Empty vault not removed");
        Console.WriteLine("Password view, exact HTTPS origin, port isolation and cross-site form rejection OK");
    }

    async Task TestPanesAndSignIn(Page original){
        if(MediaOrigin("http://insecure.example/")!=null || MediaOrigin(Home)!=null ||
            MediaOrigin("https://call.example:9443/meeting")!="https://call.example:9443")throw new Exception("Media origin validation");
        var core=original.CoreWebView2;
        await CreateTab(null);await WaitTitle("Новая вкладка");
        var other=current;await Task.Delay(350);Console.WriteLine("Snapshot "+(original.Snapshot!=null));SelectPage(original);
        using(var choices=Popup()){
            PairSubmenu(choices,original);
            var sub=(ToolStripMenuItem)choices.Items[0];
            sub.DropDownItems[1].PerformClick();
        }
        await Task.Delay(300);
        if(!original.Visible||!other.Visible||!divider.Visible||original.Bounds.IntersectsWith(other.Bounds)||
           original.Width+divider.Width+other.Width!=host.ClientSize.Width)throw new Exception("Two-pane layout failed");
        var oldPlacement=placement;var oldSize=ClientSize;
        foreach(Placement pos in Enum.GetValues(typeof(Placement))){
            SetPlacement(pos);
            foreach(int width in new[]{680,1001,1250}){
                ClientSize=new Size(width,751);ratio=.5;FitPair();var grip=GripBounds();
                if(2*(host.Left+divider.Left+grip.Left)+grip.Width!=ClientSize.Width || grip.Top*2+grip.Height!=host.Height)
                    throw new Exception("Divider off centre "+pos+" "+ClientSize);
                gripOffset=1;
                DragDivider(host.Left+divider.Left+gripOffset+6);
                if(ratio!=.5)throw new Exception("Divider snap failed");
            }
        }
        ClientSize=oldSize;SetPlacement(oldPlacement);
        int previous=original.Width;ratio=.65;FitPair();
        if(original.Width<=previous)throw new Exception("Resize split failed");
        SelectPage(original);
        if(!other.Visible || current!=original)throw new Exception("Pane selection failed");
        Open(null);
        if(paneOffer==null || paneOffer.Items.Count!=3)throw new Exception("Placement menu missing");
        paneOffer.Items[1].PerformClick();
        for(int i=0;i<60 && splitLeft==null;i++)await Task.Delay(100);
        if(splitLeft==original || splitRight!=other || current!=splitLeft || ratio!=.65 || original.Visible)throw new Exception("Replace left failed");
        var third=current;ClosePage(third);Pair(original,other);SelectPage(original);
        Console.WriteLine("Tab picker and new left pane OK");
        await core.ExecuteScriptAsync("window.open('about:blank','pane-test')");
        for(int i=0;i<80 && paneOffer==null;i++)await Task.Delay(100);
        if(paneOffer==null)throw new Exception("New link placement missing");
        var link=current;
        paneOffer.Items[2].PerformClick();
        if(splitLeft!=original || splitRight!=link || other.Visible)throw new Exception("New link placement failed");
        ClosePage(link);Pair(original,other);SelectPage(original);
        Console.WriteLine("New window link in right pane OK");
        if(!endSplit.Visible)throw new Exception("Missing exit button");
        endSplit.PerformClick();
        if(other.Visible||original.Dock!=DockStyle.Fill)throw new Exception("Exit split failed");
        Console.WriteLine("Side by side, resize, focus and exit OK. Media origin checks OK.");
        SetPlacement(Placement.Left);SetDrawerWidth(Drawer);
        var menu=Popup();CollapseAfterMenu(menu);menu.Opacity=0;menu.Items.Add("check");menu.Show(strip,new Point(5,15));
        if(!menu.Visible || !popupTimer.Enabled)throw new Exception("Menu not active");
        OutsidePress(new Point(menu.Left+4,menu.Top+5));
        if(!menu.Visible)throw new Exception("Inside menu click");
        var press=Message.Create(Handle,0x210,(IntPtr)0x201,(IntPtr)((host.Bottom-40)<<16 | (host.Right-30)));
        WndProc(ref press);
        if(menu.Visible || openPopup!=null || popupTimer.Enabled || drawerWidth!=Rail)throw new Exception("Menu or drawer did not close");
        menu=Popup();menu.Opacity=0;menu.Items.Add("check");menu.Show(strip,new Point(5,15));
        await core.ExecuteScriptAsync("window.receivedLogin=false;window.addEventListener('message',e=>{if(e.data==='melan-test-response')window.receivedLogin=true});window.signIn=window.open('about:blank','melan-auth');");
        for(int i=0;i<80 && (pages.Count!=3||pages[1].CoreWebView2==null);i++)await Task.Delay(100);
        await Task.Delay(400);
        if(pages.Count!=3||pages[0]!=original||pages[2]!=other||pages[1].Opener!=original)throw new Exception("Related tab placement failed");
        var popup=pages[1];
        if(menu.Visible||openPopup!=null)throw new Exception("New link left popup open");
        if(await popup.CoreWebView2.ExecuteScriptAsync("!!window.opener")!="true")throw new Exception("Opener lost");
        await popup.CoreWebView2.ExecuteScriptAsync("window.opener.postMessage('melan-test-response','*');setTimeout(()=>window.close(),50)");
        for(int i=0;i<60&&pages.Count!=2;i++)await Task.Delay(100);
        if(pages.Count!=2 || current!=original || await core.ExecuteScriptAsync("window.receivedLogin")!="true")
            throw new Exception("Auth message or focus lost");
        ClosePage(other);
        BeginDrag(original,new Point(20,18));
        DragAt(new MouseEventArgs(MouseButtons.Left,1,strip.Width+105,80,0));
        if(preview==null || !preview.Visible || !dragging)throw new Exception("Drag preview missing");
        var initial=preview.Location;
        DragAt(new MouseEventArgs(MouseButtons.Left,1,strip.Width+150,100,0));
        if(preview.Location==initial)throw new Exception("Preview did not follow");
        DragAt(new MouseEventArgs(MouseButtons.Left,1,20,19,0));
        CancelDrag();
        if(preview!=null)throw new Exception("Preview cleanup");
        Console.WriteLine("Drag preview follows pointer beyond strip and closes on return OK");
        Console.WriteLine("New window next to source, opener.postMessage, window.close and focus OK");
    }

    static async Task Respond(TcpClient client)
    {
        try{
            using(client){
                var io=client.GetStream();
                var reader=new StreamReader(io);
                var first=await reader.ReadLineAsync();
                if(first==null)return;
                bool tunnel=first.StartsWith("CONNECT 127.0.0.1:");
                if(!tunnel && !first.StartsWith("GET /"))return;
                string line;
                do{line=await reader.ReadLineAsync();}while(!String.IsNullOrEmpty(line));
                if(tunnel){
                    var ok=Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection established\r\n\r\n");
                    await io.WriteAsync(ok,0,ok.Length);
                    do{line=await reader.ReadLineAsync();}while(!String.IsNullOrEmpty(line));
                }
                var body="<title>"+(tunnel?"ProxyOK":"DirectOK")+"</title>";
                body+="<script>fetch('http://api.demo.invalid/data').catch(()=>{});</script>"+
                    "<script src='http://assets.demo.invalid/app.js'></script>"+
                    "<script src='http://excluded.demo.invalid/app.js'></script>";
                using(var logo=typeof(Orbit).Assembly.GetManifestResourceStream("Melan-128.png"))
                using(var bytes=new MemoryStream()){
                    logo.CopyTo(bytes);
                    body+="<link rel='icon' type='image/png' href='data:image/png;base64,"+Convert.ToBase64String(bytes.ToArray())+"'>";
                }
                if(first.StartsWith("GET /shield "))body="<title>Block test</title><div class='ad-slot'>Banner</div><div id='story'>Article</div>"+
                    "<script>window.scriptWorked=1</script><script src='http://ad.doubleclick.net/demo.js'></script>"+
                    "<script src='/pagead/ads.js'></script><img src='http://a.mc.yandex.ru/pixel'><script src='http://openfpcdn.io/fp.js'></script>";
                var reply=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nCache-Control: no-store\r\nContent-Type: text/html\r\nContent-Length: "+body.Length+"\r\nConnection: close\r\n\r\n"+body);
                await io.WriteAsync(reply,0,reply.Length);
            }
        }catch(IOException){}
    }
    static void Picture(Control panel,string name){
        using(var bmp=new Bitmap(panel.Width,panel.Height)){
            panel.DrawToBitmap(bmp,panel.ClientRectangle);
            bmp.Save("tests/"+name+".png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static Button FindButton(Control control,string name){
        if(control is Button && control.Text.StartsWith(name))return (Button)control;
        foreach(Control child in control.Controls){
            var found=FindButton(child,name);if(found!=null)return found;
        }
        return null;
    }
    async Task TestPanel(){
        var page=current;
        await Task.Delay(500);
        var traffic=page.Traffic;
        var suggestions=traffic.Suggestions(router.Profile).ToList();
        Console.WriteLine("Resource count: "+traffic.Resources.Count+", candidates: "+suggestions.Count);
        foreach(var r in traffic.Resources.Values)Console.WriteLine(r.Host+" "+r.Reason);
        if(suggestions.Count!=2 || suggestions[0].Host!="api.demo.invalid" || suggestions[0].Error!=403)
            throw new Exception("Recommendation order or explicit exclusion failed");
        if(!RecentReply(traffic.Host))throw new Exception("Missing proxy reply");
        var id=traffic.Id;
        var menu=CreateProxyPopup();
        menu.Opacity=0;
        menu.Show(toolbar,new Point(proxyBadge.Right,43),ToolStripDropDownDirection.BelowLeft);
        await Task.Delay(150);
        var panel=((ToolStripControlHost)menu.Items[0]).Control;
        Picture(panel,"proxy-menu");
        OutsidePress(panel.PointToScreen(new Point(120,50)));
        FindButton(panel,"По правилам").PerformClick();await Task.Delay(350);
        if(!menu.Visible)throw new Exception("Proxy panel closed on policy change");
        panel=((ToolStripControlHost)menu.Items[0]).Control;
        FindButton(panel,"Выбрать").PerformClick();
        if(!menu.Visible)throw new Exception("Popup closed during domain selection");
        Picture(panel,"proxy-domains");
        FindButton(panel,"Добавить и обновить").PerformClick();
        if(menu.Visible)throw new Exception("Popup did not close");
        for(int i=0;i<80 && (traffic.Id==id || !current.Ready);i++)await Task.Delay(100);
        if(traffic.Id==id || !current.Ready || !router.UsesProxy("api.demo.invalid") || router.UsesProxy("assets.demo.invalid") ||
           router.UsesProxy("excluded.demo.invalid") || !NetworkProfile.Read(Path.Combine(Data,"network.bin")).Routed("api.demo.invalid"))
            throw new Exception("Domain application or reload failed");
        Console.WriteLine("Checked domain saved and tab reloaded OK");
    }

    async Task WaitTitle(string title)
    {
        for(int i=0;i<140;i++){
            if(current!=null && current.Ready && current.CoreWebView2.DocumentTitle==title)return;
            await Task.Delay(100);
        }
        throw new Exception("Expected "+title+", got "+(current==null?"null":current.Title));
    }
    async Task WaitReload(Page p,ulong id)
    {
        for(int i=0;i<100 && (p.Traffic.Id==id || !p.Ready);i++)await Task.Delay(100);
        if(p.Traffic.Id==id || !p.Ready)throw new Exception("No reload after MelanBlock change");
        await Task.Delay(300);
    }
    async Task TestBlock(int port)
    {
        var tab=current;
        var c=tab.CoreWebView2;
        int bypass=0;
        c.WebResourceRequested+=(s,e)=>{
            var url=e.Request.Uri;
            if(url.Contains("ad.doubleclick.net/") || url.Contains("/pagead/") || url.Contains("a.mc.yandex.ru/") || url.Contains("openfpcdn.io/")){
                if(e.Response!=null)return;
                bypass++;
                e.Response=env.CreateWebResourceResponse(new MemoryStream(new byte[0]),200,"OK","Cache-Control: no-store\r\nContent-Type: application/javascript");
            }
        };
        var sw=System.Diagnostics.Stopwatch.StartNew();
        int hits=0;
        for(int j=0;j<100000;j++){
            if(blocker.List.Matches("a.mc.yandex.ru"))hits++;
            if(blocker.List.Matches("notmc.yandex.ru") || blocker.List.Matches("mc.yandex.ru.invalid"))throw new Exception("Domain boundary");
        }
        if(hits!=100000 || blocker.List.Count<90000)throw new Exception("Domain index failed");
        Console.WriteLine("MelanBlock list: "+blocker.List.Count+" entries, "+blocker.List.Bytes+" bytes; 300k lookups "+sw.ElapsedMilliseconds+" ms");
        c.Navigate("http://127.0.0.1:"+port+"/shield");
        await WaitTitle("Block test");await Task.Delay(400);
        var visible="getComputedStyle(document.querySelector('.ad-slot')).display==='none' && getComputedStyle(document.querySelector('#story')).display!=='none'";
        Console.WriteLine("Blocked="+tab.Blocked+", passed="+bypass);
        if(tab.Blocked!=4 || bypass!=0 || tab.Traffic.Resources.ContainsKey("ad.doubleclick.net") || await c.ExecuteScriptAsync(visible)!="true")
            throw new Exception("Network or cosmetic protection failed");
        ulong startId=tab.Traffic.Id;
        ToggleLoginMode(tab);await WaitReload(tab,startId);
        if(!tab.LoginActive || tab.Blocked!=0 || bypass!=4 || blocker.Options.Sites.ContainsKey("127.0.0.1"))throw new Exception("Temporary login mode failed");
        tab.LoginUntil=DateTime.UtcNow.AddSeconds(-1);ExpireLoginModes();
        if(tab.LoginActive || tab.Mode!=blocker.Options.Active("127.0.0.1"))throw new Exception("Filter reset failed");
        bypass=0;startId=tab.Traffic.Id;tab.Reload();await WaitReload(tab,startId);
        if(tab.Blocked!=4)throw new Exception("Filters not restored");
        Console.WriteLine("Temporary login mode and expiry OK");
        var popup=CreateShieldPopup();popup.Opacity=0;
        popup.Show(field,new Point(shield.Right+3,36),ToolStripDropDownDirection.BelowLeft);
        await Task.Delay(120);
        var panel=((ToolStripControlHost)popup.Items[0]).Control;
        Picture(panel,"melanblock");Picture(field,"melanblock-bar");
        var toggle=panel.Controls[0].Controls.OfType<Surface>().SelectMany(g=>g.Controls.OfType<Toggle>()).First(t=>t.AccessibleName=="Защита сайта");
        ulong before=tab.Traffic.Id;
        toggle.AccessibilityObject.DoDefaultAction();
        await WaitReload(tab,before);
        if(tab.Blocked!=0 || bypass!=4 || await c.ExecuteScriptAsync(visible)!="false" || blocker.Options.Active("127.0.0.1")!=Protection.Off)
            throw new Exception("Site exemption failed");
        var saved=new MelanBlock(Path.Combine(Data,"melanblock.json"));saved.Load();
        if(saved.Options.Active("127.0.0.1")!=Protection.Off || saved.Options.Active("other.test")==Protection.Off)
            throw new Exception("Site exemption was not saved");
        blocker.Save(o=>o.Sites["127.0.0.1"]=o.Default|Protection.Scripts|Protection.Cookies);
        before=tab.Traffic.Id;tab.Reload();await WaitReload(tab,before);
        if(await c.ExecuteScriptAsync("window.scriptWorked===1")!="false")throw new Exception("Script control failed");
        Console.WriteLine("Cookie controls supported: "+!tab.CookieUnsupported);
        blocker.Save(o=>o.Sites.Clear());
        Open(null);await WaitTitle("Новая вкладка");
        var blank=current;
        tab.HiddenSince=DateTime.UtcNow.AddMinutes(-3);nextIdleCheck=DateTime.MinValue;
        if(await Boost()<1)throw new Exception("Boost failed");
        await Task.Delay(1200);
        if(!c.IsSuspended)throw new Exception("Hidden WebView was not suspended");
        SelectPage(tab);
        if(c.IsSuspended)throw new Exception("Tab did not wake");
        ClosePage(blank);
        Console.WriteLine("MelanBlock on/off, persistence, JavaScript and sleep/wake OK");
    }
    async Task HomePicture(string name)
    {
        await Task.Delay(350);
        using(var file=File.Create("tests/"+name+".png"))await current.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
    }
    async Task CheckHome()
    {
        var core=current.CoreWebView2;
        await Task.Delay(650);
        Console.WriteLine(await core.ExecuteScriptAsync("JSON.stringify([scene,document.querySelector('#theme').textContent,document.body.scrollHeight,innerHeight])"));
        await HomePicture("home-samurai");
        if(await core.ExecuteScriptAsync("(()=>{for(const x of ['Tasks','World','Calc'])$('#show'+x).click();$('#taskText').value='example';$('#taskAdd').click();return calculate('2+3×(4-1)')==='11' && $('#tasks').children.length===1 && $('#worldTime').textContent.length>2})()")!="true")throw new Exception("New widgets");
        await HomePicture("utilities");
        await core.ExecuteScriptAsync("for(const x of ['Tasks','World','Calc'])$('#show'+x).click()");
        Console.WriteLine("Widgets OK. Memory MB "+MemoryMB()+" job "+jobReady);
        if(!ApplyCaps(4,4,true))throw new Exception("CPU/RAM setup failed");
        if(!ApplyCaps(0,0,false))throw new Exception("CPU/RAM reset failed");
        Console.WriteLine("CPU and RAM limits applied and reset");
        await core.ExecuteScriptAsync("customize();showPane(false);$('#arrange').click();positions[0]=[.45,.3,.85];renderTiles();$('#doneLayout').click()");
        await Task.Delay(300);
        if(!preferences.WidgetPositions.Contains("0.85")||await core.ExecuteScriptAsync("$('#hero').style.transform.includes('scale')")!="true")throw new Exception("Widget layout not saved");
        await core.ExecuteScriptAsync("customize();showPane(false);$('#arrange').click();$('#resetLayout').click();$('#doneLayout').click()");
        await Task.Delay(200);
        Console.WriteLine("Widget editor apply/reset OK");
        var actions=await core.ExecuteScriptAsync("(()=>{const q=document.querySelector('#query'),p=document.querySelector('#provider'),f=document.querySelector('#search');q.value='  тест  ';p.selectedIndex=1;p.onchange({target:p});let called=false;f.addEventListener('submit',e=>{called=true;e.preventDefault()},{once:true});document.querySelector('#go').click();const ok=called&&f.action==='https://ya.ru/search/'&&new FormData(f).get('text')==='тест';document.querySelector('#erase').click();return ok&&!q.value&&document.activeElement===q})()");
        await Task.Delay(250);
        if(actions!="true" || preferences.Engine!=1)throw new Exception("Search provider, action or clear failed");
        await core.ExecuteScriptAsync("document.querySelector('#provider').selectedIndex=0;document.querySelector('#provider').dispatchEvent(new Event('change'))");
        await Task.Delay(250);
        if(preferences.Engine!=0)throw new Exception("Search engine restore failed");
        Console.WriteLine("Search provider, submit, clear and persisted preference OK");
        if(await core.ExecuteScriptAsync("scene==='samurai' && $('#wall').style.backgroundImage.includes('samurai') && $('#ram').textContent.includes('%')")!="true")
            throw new Exception("Missing default scene or RAM widget");
        await core.ExecuteScriptAsync("$('#customize').click()");
        await HomePicture("home-gallery");
        if(await core.ExecuteScriptAsync("all('.picture img').filter(i=>i.naturalWidth>0).length")!="4")throw new Exception("Thumbnails not loaded");
        await core.ExecuteScriptAsync("$('#tabWidgets').click(); $('#showNotes').click();$('#showCalendar').click();$('#showTimer').click();$('#showGpu').click();$('#memo').value='Моя заметка';$('#memo').dispatchEvent(new Event('input'));$('#start').click()");
        await HomePicture("home-options");
        if(preferences.Meters!=5)throw new Exception("Inactive GPU still selected");
        await core.ExecuteScriptAsync("$('#close').click();choose('fjord')");
        await HomePicture("home-widgets");
        await core.ExecuteScriptAsync("const fake=document.createElement('canvas');fake.width=64;fake.height=36;fake.getContext('2d').fillRect(0,0,64,36);fake.toBlob(blob=>addPictures([new File([blob],'test.png',{type:'image/png'})]))");
        await Task.Delay(600);
        var id=current.Traffic.Id;current.Reload();await WaitReload(current,id);
        await Task.Delay(1200);
        Console.WriteLine(await core.ExecuteScriptAsync("[scene.startsWith('mine-'),$('#wall').style.backgroundImage.includes('blob:'),$('#memo').value==='Моя заметка',!$('#calendar').hidden,remaining(),!controls[1].checked]"));
        if(await core.ExecuteScriptAsync("scene.startsWith('mine-') && $('#wall').style.backgroundImage.includes('blob:') && $('#memo').value==='Моя заметка' && !$('#calendar').hidden && remaining()<1500 && !controls[1].checked")!="true")
            throw new Exception("Wallpaper, widgets or focus lost on reload");
        await core.ExecuteScriptAsync("choose('samurai');$('#reset').click();$('#showGpu').click()");
        await Task.Delay(220);
        Console.WriteLine("Home wallpaper, upload, widgets, local restore, focus and sensor mask OK");
    }
    static void CheckWebView()
    {
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        Task.Run(async delegate{
            try{while(true){
                var client=await listener.AcceptTcpClientAsync();
                var handling=Respond(client);
            }}catch(ObjectDisposedException){}catch(SocketException){}
        });
        var test=new NetworkProfile{Protocol="HTTP",Host="127.0.0.1",Port=((IPEndPoint)listener.LocalEndpoint).Port,Sites=new SiteRules{Mode=1}};
        test.Sites.Choices["excluded.demo.invalid"]=false;
        using(var browser=new Orbit())
        {
            browser.ShowInTaskbar=false;
            browser.Opacity=0;
            browser.ClientSize=new System.Drawing.Size(1250,900);
            browser.Shown+=async delegate{
                try{
                    await browser.WaitTitle("Новая вкладка");
                    var page=browser.current;
                    var core=page.CoreWebView2;
                    if(Environment.GetEnvironmentVariable("MELAN_PUBLIC_LOGIN_TEST")=="1"){
                        await core.CallDevToolsProtocolMethodAsync("Network.enable","{}");
                        var ws=core.GetDevToolsProtocolEventReceiver("Network.webSocketCreated");
                        ws.DevToolsProtocolEventReceived+=(s,e)=>{
                            var obj=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<System.Collections.Generic.Dictionary<string,object>>(e.ParameterObjectAsJson);
                            Console.WriteLine("WebSocket "+new Uri((string)obj["url"]).Host);
                        };
                        var connected=core.GetDevToolsProtocolEventReceiver("Network.webSocketHandshakeResponseReceived");
                        connected.DevToolsProtocolEventReceived+=(s,e)=>Console.WriteLine("Socket handshake");
                        foreach(string address in new[]{"https://web.telegram.org/k/","https://chibbis.ru/zelenograd"}){
                            core.Navigate(address);
                            await Task.Delay(13000);
                            Console.WriteLine("Before: "+page.Traffic.Status+" blocked="+string.Join(",",page.BlockedHosts.Keys));
                            browser.ToggleLoginMode(page);
                            await Task.Delay(13000);
                            if(!page.LoginActive)throw new Exception("Login mode not active");
                            if(address.Contains("telegram"))Console.WriteLine(await core.ExecuteScriptAsync(@"Array.from(document.querySelectorAll('[class*=qr]')).map(el=>[String(el.className).slice(0,45),el.offsetWidth,el.offsetHeight,el.querySelectorAll('canvas,svg,img').length])"));
                            else Console.WriteLine(await core.ExecuteScriptAsync(@"[document.querySelectorAll('input[type=tel]').length,Array.from(document.querySelectorAll('button')).map(el=>el.innerText.trim()).filter(t=>/войти|профиль|код|номер/i.test(t)).length]"));
                            Console.WriteLine(address+" status="+page.Traffic.Status+" blocked="+string.Join(",",page.BlockedHosts.Keys)+" errors="+string.Join(",",page.Traffic.Resources.Values.Where(r=>r.Failed).Select(r=>r.Host+" "+r.Reason)));
                            Console.WriteLine(await core.ExecuteScriptAsync(@"[document.readyState,document.querySelectorAll('canvas').length,!!document.querySelector('[class*=qr]'),/Войти|Вход|Log in|Sign in/i.test(document.body.innerText),document.body.innerText.length]"));
                        }
                        return;
                    }
                    Console.WriteLine("Home OK. Private profile: "+core.Profile.IsInPrivateModeEnabled);
                    await browser.CheckHome();
                    core.NavigationCompleted+=(s,e)=>Console.WriteLine("Navigation "+e.IsSuccess+" "+e.WebErrorStatus);
                    core.WebResourceRequested+=(s,e)=>{
                        string name=SiteRules.Domain(e.Request.Uri);
                        if(name.EndsWith(".demo.invalid")){
                            bool reject=name=="api.demo.invalid" && !browser.router.UsesProxy(name);
                            e.Response=browser.env.CreateWebResourceResponse(new MemoryStream(new byte[0]),reject?403:200,reject?"Forbidden":"OK",
                                "Content-Type: application/javascript\r\nAccess-Control-Allow-Origin: *\r\nCache-Control: no-store\r\n");
                        }
                    };
                    browser.ApplyNetwork(test,await ProxySession.Start(test));
                    core.Navigate("http://127.0.0.1:"+test.Port+"/");
                    await browser.WaitTitle("DirectOK");
                    await Task.Delay(1300);
                    if(page.Image==null)throw new Exception("Favicon did not render");
                    await core.ExecuteScriptAsync("history.pushState(null,'','/next#part')");
                    await Task.Delay(200);
                    if(page.Image==null)throw new Exception("Lost favicon on SPA navigation");
                    browser.SetPlacement(Placement.Right);
                    Picture(browser.strip,"right-rail");
                    Picture(browser.field,"address-icon");
                    Console.WriteLine("Site icon retained after history.pushState");
                    browser.SetSite("127.0.0.1",true);
                    await browser.WaitTitle("ProxyOK");
                    await browser.TestPanel();
                    browser.SetSite("127.0.0.1",false);
                    await browser.WaitTitle("DirectOK");
                    if(browser.router.LastReply("127.0.0.1")!=DateTime.MinValue)throw new Exception("Stale proxy indicator");
                    if(browser.pages.Count!=1 || browser.current!=page)throw new Exception("Tab replaced");
                    Console.WriteLine("WebView2 direct -> proxy -> direct with one tab OK");
                    await browser.TestBlock(test.Port);
                    await browser.TestPasswords();
                    core.Navigate(SettingsPage);
                    await browser.WaitTitle("Настройки");
                    await Task.Delay(550);
                    if(await core.ExecuteScriptAsync("!document.getElementById('version')&&!document.body.innerText.includes('WebView2')")!="true")
                        throw new Exception("Unexpected settings version");
                    await core.ExecuteScriptAsync("$('#railSize').value='390';$('#railTone').value='3';$('#topTone').value='2';$('#urlSize').value='43';$('#toolsEdit input').click()");
                    await Task.Delay(400);
                    if(browser.Drawer!=390 || browser.swap.Visible || browser.addressPercent!=43 || browser.strip.BackColor==browser.toolbar.BackColor ||
                       !File.ReadAllText(PreferencesFile).Contains("2|3|390|43|tabs,"))throw new Exception("Panel preferences");
                    await core.ExecuteScriptAsync("$('#toolsEdit button:not(:disabled)').click()");
                    await Task.Delay(400);
                    if(browser.panelOrder[0]!="back")throw new Exception("Toolbar order");
                    await core.ExecuteScriptAsync("$('#panelReset').click()");
                    await Task.Delay(400);
                    if(browser.Drawer!=318 || !browser.swap.Visible || browser.preferences.Panels!=new Preferences().Panels)throw new Exception("Panel reset");
                    Console.WriteLine("Panel controls, ordering, persistence and reset OK");
                    using(var file=File.Create("tests/settings.png"))await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
                    await core.ExecuteScriptAsync("const pause=document.getElementById('delay');pause.selectedIndex=0;pause.onchange();const hz=document.getElementById('interval');hz.selectedIndex=2;hz.onchange();document.getElementById('effects').click()");
                    await Task.Delay(250);
                    if(browser.timer.Interval!=6000 || !browser.preferences.SimpleEffects || browser.preferences.SleepDelay!=0)
                        throw new Exception("Performance changes not applied");
                    await core.ExecuteScriptAsync("document.querySelector('[data-cmd=customize]').click()");
                    await browser.WaitTitle("Новая вкладка");await Task.Delay(350);
                    if(await core.ExecuteScriptAsync("document.querySelector('#custom').open && document.body.classList.contains('simple')")!="true")throw new Exception("Settings link failed");
                    core.Navigate(SettingsPage);await browser.WaitTitle("Настройки");
                    Console.WriteLine("Performance and gallery shortcut OK");
                    if(await core.ExecuteScriptAsync("(()=>{let a=document.getElementById('selectAllData');a.click();let ok=bits()===31;a.click();ok=ok&&bits()===0&&document.getElementById('clear').disabled;checks[0].click();return ok&&bits()===1})()")!="true")throw new Exception("Select all failed");
                    browser.Shortcut(Keys.Control|Keys.T);await browser.WaitTitle("Новая вкладка");
                    browser.Shortcut(Keys.Control|Keys.W);
                    browser.Shortcut(Keys.Control|Keys.Shift|Keys.T);
                    await browser.WaitTitle("Новая вкладка");
                    if(browser.pages.Count!=2)throw new Exception("Restore closed tab failed");
                    browser.Shortcut(Keys.Control|Keys.D1);
                    if(browser.current!=page)throw new Exception("Tab switch failed");
                    browser.ClosePage(browser.pages[1]);
                    browser.Shortcut(Keys.Control|Keys.H);
                    if(browser.openPopup==null || !browser.openPopup.Visible)throw new Exception("History failed");
                    browser.openPopup.Close();
                    visits=null;LoadVisits();
                    if(!visits.Any(v=>v.Url.Contains("login.example.test")))throw new Exception("History persistence failed");
                    ClearVisitLog(DateTime.MinValue);
                    if(visits.Count!=0 || browser.closedTabs.Count!=0)throw new Exception("Clear log failed");
                    browser.Shortcut(Keys.Control|Keys.J);await Task.Delay(300);
                    if(!core.IsDefaultDownloadDialogOpen)throw new Exception("Downloads missing");
                    core.CloseDefaultDownloadDialog();
                    Console.WriteLine("Select all, closed tab, shortcuts, protected history and downloads OK");
                    if(!Data.Contains("test-session-"))throw new Exception("Not a test profile");
                    await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache,DateTime.UtcNow.AddHours(-1),DateTime.UtcNow);
                    Console.WriteLine("Disposable profile cache OK");
                    browser.ShowCenter(StorePage);
                    await browser.WaitTitle("Магазин расширений");
                    await Task.Delay(450);
                    Console.WriteLine(await core.ExecuteScriptAsync("document.getElementById('installed').textContent"));
                    var paths=await core.ExecuteScriptAsync("(()=>{const q=document.querySelector('#query');q.value='note test';q.oninput();const valid=['#google','#edge'].every(s=>document.querySelector(s).href.includes('search/note%20test'));q.value='https://chromewebstore.google.com/detail/test/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa';q.oninput();const shown=!document.querySelector('#paste').hidden;q.value='';q.oninput();return valid&&shown})()");
                    if(paths!="true")throw new Exception("Search and install link UI failed");
                    Console.WriteLine("Store search and link UI OK");
                    using(var file=File.Create("tests/store.png"))await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
                    if(Environment.GetCommandLineArgs().Contains("--check-saved-proxy")){
                        if(!Data.Contains("test-session-"))throw new Exception("Not a test profile");
                        var profile=NetworkProfile.Read(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OrbitBrowser","network.bin"));
                        if(!profile.Routed("example.com") || !profile.Routed("gemini.google.com"))throw new Exception("Not selected");
                        profile.Sites=SiteRules.Parse(1,"example.com");profile.Policy="auto";
                        try{
                            var session=await ProxySession.Start(profile);
                            browser.ApplyNetwork(profile,session);
                            core.Navigate("https://example.com/");
                            await browser.WaitTitle("Example Domain");
                            if(page.Traffic.Host!="example.com" || !browser.RecentReply("example.com"))throw new Exception("Missing real proxy evidence");
                            Console.WriteLine("WebView2 via saved proxy to example.com: "+page.Traffic.Status);
                            if(Environment.GetCommandLineArgs().Contains("--check-exit")){
                                string result=await browser.router.CheckProxy();
                                Console.WriteLine("Exit address returned: "+!String.IsNullOrEmpty(result)+", country present: "+result.Contains("·"));
                            }
                        }finally{browser.router.Apply(null);}
                    }
                }catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}
                finally{browser.Close();}
            };
            Application.Run(browser);
        }
        listener.Stop();
    }
}


