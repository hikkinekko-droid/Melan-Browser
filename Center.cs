using System;
using System.IO;
using System.Drawing;
using System.Text;
using System.Linq;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using DataKinds=Microsoft.Web.WebView2.Core.CoreWebView2BrowsingDataKinds;

sealed partial class Orbit
{
    const string SettingsPage="https://center.melan.invalid/settings";
    const string StorePage="https://center.melan.invalid/store";
    static string PreferencesFile {get{return Path.Combine(Data,"preferences.json");}}
    const string PasswordPage="https://center.melan.invalid/import",AccountPage="https://center.melan.invalid/passwords",GroupsPage="https://center.melan.invalid/groups";
    static bool IsCenter(string url){return url==SettingsPage || url==StorePage || url==AccountPage || url==GroupsPage || url==PasswordPage;}
    byte[] centerBytes;
    bool clearing;
    sealed class Preferences
    {
        public string WidgetPositions="";
        public string Panels="0|0|318|59|side,tabs,back,next,refresh,home,download,extensions";
        public bool AutoCheck=true;
        public int CpuCap,RamCap;
        public bool StrictRam;
        public int Theme=-1,Engine=0,VideoMode=1;
        public bool Widgets=true,Shortcuts=true,SimpleEffects=false;
        public int Meters=7,SampleRate=1,SleepDelay=1;
    }
    Preferences preferences=new Preferences();
    void LoadPreferences()
    {
        try{
            if(File.Exists(PreferencesFile))
                preferences=new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(PreferencesFile))??new Preferences();
        }catch{preferences=new Preferences();}
        if(preferences.Engine<0 || preferences.Engine>3)preferences.Engine=0;
        if(preferences.Theme < -1 || preferences.Theme>2)preferences.Theme=-1;
        if(preferences.Meters<1 || preferences.Meters>7)preferences.Meters=7;
        if(preferences.SampleRate<0 || preferences.SampleRate>2)preferences.SampleRate=1;
        if(preferences.SleepDelay<0 || preferences.SleepDelay>3)preferences.SleepDelay=1;
        if(preferences.CpuCap<0||preferences.CpuCap>5)preferences.CpuCap=0;
        if(preferences.RamCap<0||preferences.RamCap>5)preferences.RamCap=0;
    }

    string SearchUrl()
    {
        return new[]{"https://www.google.com/search?q=","https://ya.ru/search/?text=",
            "https://duckduckgo.com/?q=","https://www.bing.com/search?q="}[preferences.Engine];
    }

    void SetupCenter()
    {
        using(var reader=new StreamReader(typeof(Orbit).Assembly.GetManifestResourceStream("Center.html")))
        using(var logo=typeof(Orbit).Assembly.GetManifestResourceStream("Melan-128.png"))
        using(var buffer=new MemoryStream())
        {
            logo.CopyTo(buffer);
            centerBytes=Encoding.UTF8.GetBytes(reader.ReadToEnd().Replace("melan-logo.png",
                "data:image/png;base64,"+Convert.ToBase64String(buffer.ToArray())));
        }
    }

    void ShowCenter(string address)
    {
        if(current==null || current.CoreWebView2==null)return;
        var found=pages.FirstOrDefault(p=>p.CoreWebView2!=null && p.CoreWebView2.Source==address);
        if(found!=null){SelectPage(found);NotifyCenter();return;}
        if(current.AtHome || IsCenter(current.CoreWebView2.Source))
            current.CoreWebView2.Navigate(address);
        else Open(address);
    }

    void BindCenter(Page page,CoreWebView2 c)
    {
        foreach(var url in new[]{SettingsPage,StorePage,PasswordPage,AccountPage,GroupsPage})
            c.AddWebResourceRequestedFilter(url,CoreWebView2WebResourceContext.Document,CoreWebView2WebResourceRequestSourceKinds.Document);
        c.WebResourceRequested+=(s,e)=>{
            if(IsCenter(e.Request.Uri))
                e.Response=env.CreateWebResourceResponse(new MemoryStream(centerBytes,false),200,"OK",
                    "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'");
        };
        c.WebMessageReceived+=(s,e)=>page.Window.CenterMessage(page,c,e);
    }
    void CenterMessage(Page page,CoreWebView2 c,CoreWebView2WebMessageReceivedEventArgs e)
    {
            if(finished || page.IsDisposed || c.Source!=e.Source || (!IsCenter(e.Source) && e.Source!=Home))return;
            string command,origin=e.Source;
            try{command=e.TryGetWebMessageAsString();}catch{return;}
            if(command==null || command.Length>4096)return;
            BeginInvoke(new Action(async delegate{
                if(finished || page.IsDisposed || page.CoreWebView2==null || page.CoreWebView2.Source!=origin)return;
                try{
                    if(command=="ready"){
                        SendState(page);
                        if(page.Customize && origin==Home){
                            page.Customize=false;c.PostWebMessageAsJson("{\"kind\":\"customize\"}");
                        }
                        return;
                    }
                    if(current!=page)return;
                    if(command.StartsWith("theme:")){
                        int theme;
                        if(Int32.TryParse(command.Substring(6),out theme) && theme>=0 && theme<3){preferences.Theme=theme;SavePreferences();}
                        return;
                    }
                    if(origin==Home){
                        if(command.StartsWith("layout:") && command.Length<=2055){
                            preferences.WidgetPositions=command.Substring(7);SavePreferences();return;
                        }
                        int mask;
                        if(command.StartsWith("engine:") && Int32.TryParse(command.Substring(7),out mask) && mask>=0 && mask<=3){
                            preferences.Engine=mask;SavePreferences();
                        }else if(command.StartsWith("meters:") && Int32.TryParse(command.Substring(7),out mask) && mask>=0 && mask<=7){
                            preferences.Widgets=mask!=0;
                            if(mask!=0)preferences.Meters=mask;
                            SavePreferences();Sample();
                        }else if(command=="links:1" || command=="links:0"){
                            preferences.Shortcuts=command=="links:1";SavePreferences();
                        }else if(command=="settings")ShowCenter(SettingsPage);
                        return;
                    }
                    if(command=="settings"){ShowCenter(SettingsPage);return;}
                    if(command=="store"){ShowCenter(StorePage);return;}
                    if(command=="passwords"){ShowCenter(PasswordPage);return;}
                    if(command=="accounts"){ShowCenter(AccountPage);return;}
                    if(command=="groups"){ShowCenter(GroupsPage);return;}
                    if(origin==GroupsPage){HandleGroupCommand(page,command);return;}
                    if(origin==AccountPage)return;
                    if(origin==PasswordPage){
                        if(command=="importCsv")ImportPasswords(page);
                        
                        return;
                    }
                    if(command=="manage"){Extensions();return;}
                    if(command=="list"){await SendExtensions(page);return;}
                    if(origin==StorePage){
                        if(command=="folder"){LoadUnpacked();return;}
                        if(command.StartsWith("install:")){
                            var listing=Listing.Parse(command.Substring(8));
                            if(listing==null){SendNote(page,"Нужна ссылка на расширение в Chrome Web Store или Microsoft Edge Add-ons.");return;}
                            if(!downloading){SendNote(page,"Загружаем пакет для проверки…");InstallListing(listing);}
                            return;
                        }
                        if(command.StartsWith("enable:") || command.StartsWith("remove:"))
                            await ChangeExtension(page,command);
                        return;
                    }
                    if(origin==SettingsPage && page==current){
                        if(command.StartsWith("panels:")){
                            string spec=command.Substring(7);
                            if(!ValidPanels(spec))return;
                            preferences.Panels=spec;
                            foreach(var win in windows.ToArray()){win.ApplyPanels();win.Arrange();}
                            SavePreferences();return;
                        }
                        if(command=="autoOn" || command=="autoOff"){preferences.AutoCheck=command=="autoOn";SavePreferences();return;}
                        if(command=="checkRelease"){CheckRelease(true);return;}
                        if(command=="installRelease"){InstallRelease();return;}
                    }
                    if(command=="customize"){page.Customize=true;c.Navigate(Home);return;}
                    if(origin==SettingsPage && command=="backup"){BackupProfile(false);return;}
                    if(origin==SettingsPage && command=="restore"){BackupProfile(true);return;}
                    if(command=="manager"){TaskPanel();return;}
                    if(command=="notebook"){Notebook();return;}
                    if(command=="block"){ShowShield();return;}
                    if(command.StartsWith("blockReset:")){
                        var domain=command.Substring(11);
                        if(blocker.Options.Sites.ContainsKey(domain))ChangeProtection(o=>o.Sites.Remove(domain));
                        return;
                    }
                    if(command=="network"){NetworkSettings();return;}
                    if(command=="sites"){EditSites();return;}
                    if(command=="forget"){ForgetNetwork();return;}
                    if(command.StartsWith("clear:")){await ClearData(page,command);return;}
                    if(command.StartsWith("resetHost:")){
                        if(router.Profile!=null && router.Profile.Sites.Choices.ContainsKey(command.Substring(10)))
                            SetSite(command.Substring(10),null);
                        return;
                    }
                    string[] parts=command.Split(':');int value;
                    if(origin==SettingsPage && parts.Length==2 && (parts[0]=="cpuCap"||parts[0]=="ramCap"||parts[0]=="strictRam")){
                        if(!Int32.TryParse(parts[1],out value)||value<0||value>5)return;
                        int cpu=parts[0]=="cpuCap"?value:preferences.CpuCap;
                        int ram=parts[0]=="ramCap"?value:preferences.RamCap;
                        bool strict=ram!=0 && (parts[0]=="strictRam"?value==1:preferences.StrictRam);
                        if(!ApplyCaps(cpu,ram,strict)){
                            SendState(page);SendNote(page,"Лимит недоступен. Проверьте запас памяти или выберите больший объём.");return;
                        }
                        preferences.CpuCap=cpu;preferences.RamCap=ram;preferences.StrictRam=strict;
                        SavePreferences();ReportLimits();return;
                    }
                    if(parts.Length!=2 || !Int32.TryParse(parts[1],out value) || value<0 || value>3)return;
                    switch(parts[0]){
                        case "placement":SetPlacement((Placement)value);return;
                        case "videoMode":preferences.VideoMode=Math.Min(2,value);break;
                        case "engine":preferences.Engine=value;break;
                        case "widgets":preferences.Widgets=value==1;break;
                        case "shortcuts":preferences.Shortcuts=value==1;break;
                        case "effects":preferences.SimpleEffects=value==1;break;
                        case "interval":preferences.SampleRate=Math.Min(value,2);break;
                        case "delay":preferences.SleepDelay=value;nextIdleCheck=DateTime.MinValue;break;
                        case "economy":ChangeProtection(o=>o.Economy=value==1);nextIdleCheck=DateTime.MinValue;return;
                        default:return;
                    }
                    SavePreferences();
                }catch(Exception){SendNote(page,"Не удалось применить действие. Проверьте доступ к профилю.");}
            }));
    }

    void SavePreferences()
    {
        File.WriteAllText(PreferencesFile,new JavaScriptSerializer().Serialize(preferences));
        timer.Interval=preferences.SampleRate==0?1500:preferences.SampleRate==1?3000:6000;
        NotifyCenter();
    }
    void NotifyCenter()
    {
        foreach(var page in pages.ToArray())SendState(page);
    }
    void SendState(Page page)
    {
        if(finished || page.IsDisposed || page.CoreWebView2==null)return;
        var c=page.CoreWebView2;
        if(c.Source!=Home && !IsCenter(c.Source))return;
        if(page!=current && c.IsSuspended){page.PendingState=true;return;}
        var p=router.Profile;
        var serializer=new JavaScriptSerializer();
        if(c.Source==SettingsPage)c.PostWebMessageAsJson(serializer.Serialize(new{kind="stats",counts=BlockStats()}));
        if(c.Source==Home){
            c.PostWebMessageAsJson(serializer.Serialize(new{kind="home",preferences}));return;
        }
        if(c.Source==GroupsPage){SendGroups(page);return;}
        if(c.Source==AccountPage)return;
        if(c.Source==PasswordPage){
            c.PostWebMessageAsJson(serializer.Serialize(new{kind="vault",saved=File.Exists(VaultPath),version=env.BrowserVersionString}));
            return;
        }
        c.PostWebMessageAsJson(serializer.Serialize(new{kind="state",preferences,placement=(int)placement,
            releaseStatus,releaseBusy,readyVersion,appVersion=CurrentVersion.ToString(3),
            protection=blocker.Options.Enabled,economy=blocker.Options.Economy,
            blockSites=c.Source==SettingsPage?blocker.Options.Sites.ToDictionary(entry=>entry.Key,entry=>(entry.Value&Protection.On)!=0):null,
            network=p==null?"Не настроен":p.Policy=="off"?"Отключён":p.Protocol+" · "+
                (!router.Online?"Повторное подключение":p.Policy=="all"?"Все сайты":SiteRules.Labels[p.Sites.Mode]),
            configured=p!=null,choices=p==null?null:p.Sites.Choices,version=env.BrowserVersionString}));
    }

    void SendNote(Page page,string text)
    {
        if(finished || page.IsDisposed || page.CoreWebView2==null)return;
        var c=page.CoreWebView2;
        if(IsCenter(c.Source))c.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new{kind="note",text}));
    }

    async Task SendExtensions(Page page)
    {
        var list=await page.CoreWebView2.Profile.GetBrowserExtensionsAsync();
        if(finished || page.IsDisposed || page.CoreWebView2.Source!=StorePage)return;
        var items=list.Select(e=>new {id=e.Id,name=e.Name,enabled=e.IsEnabled}).ToArray();
        page.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new{kind="extensions",items}));
    }
    async Task ChangeExtension(Page page,string command)
    {
        var list=await page.CoreWebView2.Profile.GetBrowserExtensionsAsync();
        if(finished || current!=page || page.IsDisposed || page.CoreWebView2.Source!=StorePage)return;
        var ext=list.FirstOrDefault(x=>x.Id==command.Substring(7));
        if(ext==null)return;
        bool remove=command.StartsWith("remove:");
        string action=remove?"Удалить":ext.IsEnabled?"Отключить":"Включить";
        if(MessageBox.Show(this,action+" расширение «"+ext.Name+"»?","Melan",MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        if(remove)await ext.RemoveAsync();else await ext.EnableAsync(!ext.IsEnabled);
        if(!page.IsDisposed)await SendExtensions(page);
    }

    static readonly DataKinds[] Kinds={DataKinds.DiskCache,DataKinds.BrowsingHistory,DataKinds.Cookies,
        DataKinds.AllDomStorage|DataKinds.ServiceWorkers,DataKinds.DownloadHistory};
    static readonly string[] DataLabels={"Кэш страниц и изображений","История посещений","Файлы cookie","Локальные данные сайтов","История загрузок"};
    async Task ClearData(Page page,string command)
    {
        if(clearing)return;
        int range,mask;
        var parts=command.Split(':');
        if(parts.Length!=3 || !Int32.TryParse(parts[1],out range) || range<0 || range>3 ||
            !Int32.TryParse(parts[2],out mask) || mask<1 || mask>31)return;
        DataKinds kinds=0;
        var labels=new List<string>();
        for(int i=0;i<Kinds.Length;i++)if((mask&(1<<i))!=0){kinds|=Kinds[i];labels.Add("• "+DataLabels[i]);}
        string prompt="Удалить данные за "+new[]{"последний час","последние сутки","последние 7 дней","всё время"}[range]+"?\n\n"+
            String.Join("\n",labels)+((mask&12)!=0?"\n\nНекоторые сайты могут запросить повторный вход.":"")+
            ((mask&8)!=0?"\n\nВ данные сайтов входят загруженные обои, заметка и настройки виджетов новой вкладки. Исходные файлы на компьютере сохранятся.":"");
        if(MessageBox.Show(this,prompt,"Очистка данных Melan",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2)!=DialogResult.Yes){SendNote(page,"Очистка отменена");return;}
        var profile=page.CoreWebView2.Profile;
        clearing=true;
        try{
            SendNote(page,"Очищаем выбранные данные…");
            var cutoff=range==3?DateTime.MinValue:DateTime.UtcNow.AddHours(-new[]{1,24,168}[range]);
            if(range==3)await profile.ClearBrowsingDataAsync(kinds);
            else{
                var end=DateTime.UtcNow;
                await profile.ClearBrowsingDataAsync(kinds,end.AddHours(-new[]{1,24,168}[range]),end);
            }
            if((mask&2)!=0)ClearVisitLog(cutoff);
            SendNote(page,"Выбранные данные очищены");
        }finally{clearing=false;}
    }
}


