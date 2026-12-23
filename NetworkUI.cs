using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Net;
using System.Net.Http;
using Microsoft.Web.WebView2.Core;

sealed class NetworkDialog : Form
{
    readonly ComboBox kind=new ComboBox();
    readonly TextBox host=new TextBox(),port=new TextBox(),user=new TextBox(),password=new TextBox(),
        key=new TextBox(),file=new TextBox(),link=new TextBox();
    readonly CheckBox reveal=new CheckBox();
    readonly Label status=new Label(),hint=new Label();
    readonly Panel normal=new Panel(),ssh=new Panel(),vless=new Panel();
    readonly Button connect=new Button(),test=new Button();

    readonly Panel fields=new Panel();
    bool working;
    public ProxySession Result;
    SiteRules sites=new SiteRules();
    string policy="auto";

    Label LabelAt(Control parent,string text,int x,int y,int width,int h)
    {
        var label=new Label{Text=text,Bounds=new Rectangle(x,y,width,h),ForeColor=Color.FromArgb(201,200,218),UseMnemonic=false};
        parent.Controls.Add(label);return label;
    }
    void Box(Control parent,TextBox input,string title,int x,int y,int width)
    {
        LabelAt(parent,title,x,y,width,23);
        input.SetBounds(x,y+24,width,28);
        input.Font=new Font("Segoe UI",11);
        input.AccessibleName=title;
        input.ForeColor=Art.Text;input.BackColor=Art.Chrome;input.BorderStyle=BorderStyle.FixedSingle;
        parent.Controls.Add(input);
    }
    void ActionButton(Control parent,Button b,string caption,int x,int y,int width,bool primary)
    {
        b.SetBounds(x,y,width,37);b.Text=caption;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
        b.BackColor=primary?Art.Accent:Color.FromArgb(63,63,74);
        b.ForeColor=primary?Art.Field:Art.Text;parent.Controls.Add(b);
    }

    public NetworkDialog(NetworkProfile saved,Icon logo,string hostName,bool onlyCurrent)
    {

        Font=new Font("Segoe UI",10);Text="VPN и прокси  –  Melan";Icon=logo;StartPosition=FormStartPosition.CenterParent;
        BackColor=Art.Field;ForeColor=Art.Text;FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=MinimizeBox=false;ShowInTaskbar=false;ClientSize=new Size(576,633);
        LabelAt(this,"Прокси только для Melan",24,15,526,38).Font=new Font("Segoe UI",17,FontStyle.Bold);
        LabelAt(this,"Данные сохраняются для вашей учётной записи Windows. Маршрут можно переключать справа от адресной строки.",25,57,531,44);
        fields.SetBounds(26,94,524,362);Controls.Add(fields);
        LabelAt(fields,"Протокол",0,3,111,25);
        kind.SetBounds(113,0,410,28);kind.DropDownStyle=ComboBoxStyle.DropDownList;
        kind.FlatStyle=FlatStyle.Flat;kind.BackColor=Art.Chrome;kind.ForeColor=Art.Text;
        kind.AccessibleName="Протокол";kind.Items.AddRange(new[]{"SOCKS5","HTTP","HTTPS","SSH","VLESS"});
        fields.Controls.Add(kind);
        normal.SetBounds(0,40,524,257);vless.Bounds=normal.Bounds;ssh.SetBounds(0,127,524,128);
        fields.Controls.AddRange(new Control[]{normal,vless});normal.Controls.Add(ssh);
        Box(normal,host,"Адрес сервера",0,0,395);Box(normal,port,"Порт",408,0,115);
        Box(normal,user,"Логин",0,64,253);Box(normal,password,"Пароль или фраза ключа",267,64,256);
        Box(ssh,key,"Открытый ключ сервера SSH  ·  например, ssh-ed25519 AAAA…",0,0,523);
        Box(ssh,file,"Файл закрытого ключа  ·  если используете ключ",0,63,418);
        var browse=new Button();ActionButton(ssh,browse,"Выбрать",429,83,94,false);
        browse.Click+=delegate{using(var picker=new OpenFileDialog{Title="Закрытый ключ SSH",CheckFileExists=true})
            if(picker.ShowDialog(this)==DialogResult.OK)file.Text=picker.FileName;};
        Box(vless,link,"Ссылка подключения vless://",0,0,523);
        LabelAt(vless,"Вставьте полную ссылку от провайдера. Поддерживаются TCP, WebSocket, gRPC, HTTP/2 и HTTPUpgrade, а также TLS и Reality.",0,76,518,65);
        hint.SetBounds(0,181,522,90);hint.ForeColor=Color.FromArgb(191,191,207);fields.Controls.Add(hint);hint.BringToFront();
        reveal.Text="Показать данные";reveal.SetBounds(0,301,218,26);

        fields.Controls.AddRange(new Control[]{reveal});
        reveal.CheckedChanged+=delegate{password.UseSystemPasswordChar=link.UseSystemPasswordChar=!reveal.Checked;};
        password.UseSystemPasswordChar=link.UseSystemPasswordChar=true;
        status.SetBounds(26,505,524,60);status.ForeColor=Art.Accent;Controls.Add(status);
        ActionButton(this,test,"Проверить",26,566,135,false);ActionButton(this,connect,"Сохранить",377,566,173,true);
        var cancel=new Button();ActionButton(this,cancel,"Отмена",246,566,120,false);
        cancel.Click+=delegate{Close();};CancelButton=cancel;
        test.Click+=delegate{Run(true);};connect.Click+=delegate{Run(false);};
        FormClosing+=(s,e)=>{if(working && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        kind.SelectedIndexChanged+=delegate{
            string p=kind.Text;
            bool sshMode=p=="SSH", byLink=p=="VLESS";
            vless.Visible=byLink;normal.Visible=!byLink;ssh.Visible=sshMode;
            hint.Visible=!sshMode && !byLink;
            hint.Text=p=="HTTPS"?"TLS-соединение с HTTPS-прокси. Введите имя сервера из его сертификата. Логин и пароль необязательны.":
                (p=="HTTP"?"HTTP-прокси должен поддерживать CONNECT. ":"SOCKS5 с паролем или без него. ")+
                "Сам протокол не шифрует логин и пароль. Используйте доверенный сервер.";
            port.Text=p=="SOCKS5"?"1080":p=="SSH"?"22":p=="HTTP"?"8080":"443";
            status.Text="«Проверить» отправляет запрос к https://example.com через ваш сервер. ";
        };
        kind.SelectedIndex=0;
        if(saved!=null)
        {
            sites=saved.Sites;policy=saved.Policy;
            kind.SelectedItem=saved.Protocol;host.Text=saved.Host;port.Text=saved.Port.ToString();
            user.Text=saved.User;password.Text=saved.Password;key.Text=saved.HostKey;
            file.Text=saved.KeyFile;link.Text=saved.Link;
        }
        else sites=new SiteRules{Mode=1};
        if(onlyCurrent && hostName!=""){sites.Choices[hostName]=true;policy="auto";}
        var scope=new Button();ActionButton(this,scope,"",26,428,524,false);scope.BringToFront();
        Action refresh=()=>scope.Text="Сайты   ·   "+(policy=="all"?"Все сайты":policy=="off"?"Прокси выключен":SiteRules.Labels[sites.Mode])+"    ▾";
        refresh();
        scope.Click+=delegate{
            if(working)return;
            using(var selector=new SitesDialog(Icon,sites,hostName))
            if(selector.ShowDialog(this)==DialogResult.OK){sites=selector.Result;policy="auto";refresh();}
        };
        LabelAt(this,onlyCurrent && hostName!=""?"Через прокси   ·   "+hostName:
            hostName==""?"Откройте сайт и выберите «Через прокси» в верхнем меню.":"Текущий сайт   ·   "+hostName,26,474,524,26);
    }
    async void Run(bool check)
    {
        if(working)return;
        ProxySession session=null;working=true;
        test.Enabled=connect.Enabled=fields.Enabled=false;
        try
        {
            int value;Int32.TryParse(port.Text,out value);
            var profile=new NetworkProfile{Protocol=kind.Text,Sites=sites,Policy=policy};
            if(kind.Text=="VLESS")profile.Link=link.Text.Trim();
            else
            {
                profile.Host=host.Text.Trim();profile.Port=value;profile.User=user.Text.Trim();profile.Password=password.Text;
                if(kind.Text=="SSH"){profile.HostKey=key.Text.Trim();profile.KeyFile=file.Text.Trim();}
            }
            status.Text=check?"Проверяем соединение через ваш сервер…":"Сохраняем подключение…";
            session=await ProxySession.Start(profile);
            if(IsDisposed)return;
            if(check)
            {
                await session.Check();
                status.Text="Соединение с example.com через "+profile.Protocol+" установлено.";
            }
            else
            {


                Result=session;session=null;working=false;DialogResult=DialogResult.OK;Close();
            }
        }
        catch(ArgumentException ex){status.Text=ex.Message;}
        catch(IOException ex){status.Text=ex.Message;}
        catch(TaskCanceledException){status.Text="Сервер не ответил за 15 секунд.";}
        catch(Exception){status.Text="Не удалось подключиться. Проверьте протокол, адрес, доступность сервера и данные входа.";}
        finally{
            if(session!=null)session.Dispose();
            working=false;
            if(!IsDisposed)test.Enabled=connect.Enabled=fields.Enabled=true;
        }
    }
}


sealed partial class Orbit
{
    readonly BrowserRouter router=new BrowserRouter(Path.Combine(Data,"network.bin"));
    readonly RouteBadge proxyBadge=new RouteBadge();
    bool repairing;
    bool checking;
    bool? probeOk;
    DateTime probeTime;
    DateTime nextRepair;
    string ActiveHost {get{return current==null || current.CoreWebView2==null?"":SiteRules.Domain(current.CoreWebView2.Source);}}
    const string WindowSuffix="  –  Melan";

    void RefreshProxy()
    {
        if(finished)return;
        var p=router.Profile;
        var domain=ActiveHost;
        var stats=current==null?null:current.Traffic;
        bool route=domain!="" && router.UsesProxy(domain);
        bool same=route && stats.Host==domain;
        bool error=route && (!router.Online || (same && stats.NavigationFailed));
        bool verified=same && current.Ready && RecentReply(domain);
        int count=same?stats.Suggestions(p).Count():0;
        var label=p==null?"Прокси":p.Policy=="off"?"Выкл.":domain==""?(p.Policy=="all"?"Все":"Правила"):
            error?"Сбой":!route?"Прямо":p.Protocol;
        if(count>0 && !error)label+=" +"+Math.Min(count,99);
        proxyBadge.Text=label;
        proxyBadge.Signal=error?Color.Salmon:verified?Mint:route?Art.Accent:Color.FromArgb(182,185,205);
        proxyBadge.Invalidate();
        var tip=(domain==""?"Прокси":domain+" · "+(route?p.Protocol:"Напрямую"))+
            (error?" · Ошибка загрузки":verified?" · Данные через прокси в "+router.LastReply(domain).ToLocalTime().ToString("HH:mm:ss"):"")+
            (count>0?"\nПодсказки по доменам: "+count:"");
        if(tips.GetToolTip(proxyBadge)!=tip)tips.SetToolTip(proxyBadge,tip);
    }

    // WebView2 can establish a tunnel before NavigationStarting or reuse it on reload.
    // Only show a recent signal for the current route. Apply() clears it on a switch.
    bool RecentReply(string hostName)
    {
        return router.Online && DateTime.UtcNow-router.LastReply(hostName)<TimeSpan.FromMinutes(2);
    }

    async Task RepairNetwork()
    {
        if(repairing || finished)return;
        repairing=true;
        try{await router.Repair();}
        catch{ /* Leave unavailable transports blocked until the next retry. */ }
        finally{
            repairing=false;nextRepair=DateTime.UtcNow.AddSeconds(12);
            if(!finished){RefreshProxy();NotifyCenter();}
        }
    }

    async void ApplyNetwork(NetworkProfile next,ProxySession replacement=null)
    {
        var tab=current;
        string host=ActiveHost;
        var hosts=tab==null || host==""?new string[0]:tab.Traffic.Resources.Keys.Concat(new[]{host}).ToArray();
        bool refresh=hosts.Any(h=>router.UsesProxy(h)!=(next!=null && next.Routed(h)) ||
            (replacement!=null && next!=null && next.Routed(h)));
        try{router.Apply(next,replacement);}
        catch(Exception){
            if(replacement!=null)replacement.Dispose();
            MessageBox.Show(this,"Изменения не сохранены. Проверьте доступ к папке профиля Melan.","VPN и прокси");
            return;
        }
        if(replacement!=null || next==null || next.Policy=="off")probeOk=null;
        if(next!=null && next.Policy!="off" && !router.Online)await RepairNetwork();
        if(finished)return;
        RefreshProxy();NotifyCenter();
        if(refresh && tab==current && host!="" && ActiveHost==host)
        {
            try{await tab.CoreWebView2.CallDevToolsProtocolMethodAsync("Page.reload","{\"ignoreCache\":true}");}
            catch(Exception){if(!finished && tab==current && !tab.IsDisposed && ActiveHost==host)tab.Reload();}
        }
    }

    void NetworkSettings(bool onlyCurrent=false)
    {
        using(var dialog=new NetworkDialog(router.Profile==null?null:router.Profile.Copy(),appIcon,ActiveHost,onlyCurrent))
        {
            if(dialog.ShowDialog(this)!=DialogResult.OK || dialog.Result==null)return;
            if(dialog.Result.Profile.Policy=="off"){
                var saved=dialog.Result.Profile;dialog.Result.Dispose();ApplyNetwork(saved);
            }else ApplyNetwork(dialog.Result.Profile,dialog.Result);
        }
    }

    void SetSite(string host,bool? enabled)
    {
        if(router.Profile==null){if(enabled==true)NetworkSettings(true);return;}
        var p=router.Profile.Copy();
        if(enabled.HasValue)p.Policy="auto";
        if(enabled.HasValue)p.Sites.Choices[host]=enabled.Value;
        else p.Sites.Choices.Remove(host);
        ApplyNetwork(p);
    }

    void EditSites()
    {
        if(router.Profile==null){NetworkSettings();return;}
        var p=router.Profile.Copy();
        using(var dialog=new SitesDialog(appIcon,p.Sites,ActiveHost))
            if(dialog.ShowDialog(this)==DialogResult.OK){p.Policy="auto";p.Sites=dialog.Result;ApplyNetwork(p);}
    }

    void SetPolicy(string policy)
    {
        if(router.Profile==null){NetworkSettings();return;}
        var p=router.Profile.Copy();p.Policy=policy;ApplyNetwork(p);
    }

    void ForgetNetwork()
    {
        if(router.Profile!=null && MessageBox.Show(this,"Удалить сохранённое подключение и все правила сайтов? Дальше сайты будут открываться напрямую.",
            "Забыть прокси",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
            ApplyNetwork(null);
    }

    void AddResources(Page page,ulong navigation,IEnumerable<string> selected)
    {
        if(page==null || page!=current || page.Traffic.Id!=navigation || page.Traffic.Host!=ActiveHost ||
            !router.UsesProxy(ActiveHost))return;
        var p=router.Profile.Copy();
        bool changed=false;
        foreach(string hostName in selected){
            PageTraffic.Resource resource;
            if(page.Traffic.Resources.TryGetValue(hostName,out resource) && resource.CanAdd(p)){
                p.Sites.Choices[hostName]=true;changed=true;
            }
        }
        if(changed)ApplyNetwork(p);
    }

    void NetworkButton()
    {
        proxyBadge.Tag=-226;proxyBadge.Top=6;proxyBadge.Size=new Size(116,30);
        proxyBadge.Font=new Font("Segoe UI",9,FontStyle.Bold);
        proxyBadge.AccessibleName="VPN и прокси · Выбор сайта";
        proxyBadge.FlatStyle=FlatStyle.Flat;proxyBadge.FlatAppearance.BorderSize=0;
        toolbar.Controls.Add(proxyBadge);RefreshProxy();
        proxyBadge.Click+=delegate{ProxyMenu();};
        timer.Tick+=async delegate{
            if(WindowState!=FormWindowState.Minimized && router.Profile!=null)RefreshProxy();
            if(!finished && !repairing && DateTime.UtcNow>=nextRepair &&
                (!router.DirectOnline || (router.Profile!=null && router.Profile.Policy!="off" && !router.Online)))
                await RepairNetwork();
        };
        Disposed+=delegate{if(windows.Count==0)router.Dispose();};
    }

    void Authenticate(CoreWebView2 c)
    {
        c.BasicAuthenticationRequested+=(s,e)=>{
            Uri url;
            if(Uri.TryCreate(e.Uri,UriKind.Absolute,out url) && url.Scheme=="http" &&
                url.Host=="127.0.0.1" && url.Port==router.Port)
            {
                e.Response.UserName=router.User;e.Response.Password=router.Secret;
            }
        };
    }
}


