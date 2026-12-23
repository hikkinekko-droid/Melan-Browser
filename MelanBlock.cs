using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;

// Keep the list as ASCII bytes, with a single open-addressed index shared by all tabs.
// Matching a host and all its suffixes does not allocate strings or run regular expressions.
sealed class DomainTable
{
    readonly byte[] data;
    readonly int[] index;
    public int Count {get;private set;}
    public int Bytes {get{return data.Length+index.Length*4;}}
    public DomainTable(byte[] source)
    {
        data=source;
        int lines=1,capacity=16;
        foreach(var b in source)if(b==10)lines++;
        while(capacity<lines*2)capacity*=2;
        index=new int[capacity];
        for(int start=0,end=0;start<data.Length;start=end+1){
            end=start;
            while(end<data.Length && data[end]!=10)end++;
            int last=end-1;
            if(last>=start && data[last]==13)last--;
            if(last<=start || last-start>252 || data[start]=='#')continue;
            int hash=0;bool valid=true,dot=false;
            for(int i=last;i>=start;i--){
                byte b=data[i];
                if(b=='.')dot=true;
                else if(!(b>='a' && b<='z' || b>='0' && b<='9' || b=='-')){valid=false;break;}
                hash=unchecked(hash*31+b);
            }
            if(!valid || !dot)continue;
            int slot=hash&(index.Length-1);
            while(index[slot]!=0)slot=(slot+1)&(index.Length-1);
            index[slot]=start+1;Count++;
        }
    }

    public bool Matches(string host)
    {
        int hash=0;
        for(int i=host.Length-1;i>=0;i--){
            hash=unchecked(hash*31+host[i]);
            if(i!=0 && host[i-1]!='.')continue;
            int slot=hash&(index.Length-1);
            while(index[slot]!=0){
                int j=index[slot]-1,k=i;
                while(k<host.Length && j<data.Length && data[j]==host[k]){j++;k++;}
                if(k==host.Length && (j==data.Length || data[j]==10 || data[j]==13))return true;
                slot=(slot+1)&(index.Length-1);
            }
        }
        return false;
    }
}

[Flags]
enum Protection { Off=0, On=1, Ads=2, Hide=4, Scripts=8, Fingerprints=16, Cookies=32 }

sealed class BlockOptions
{
    public bool Enabled=true,Light=true,Economy=true;
    public Protection Default=Protection.On|Protection.Ads|Protection.Hide|Protection.Fingerprints;
    public Dictionary<string,Protection> Sites=new Dictionary<string,Protection>();
    public Protection For(string host)
    {
        Protection p;
        return Sites.TryGetValue(host,out p)?p:Default;
    }
    public Protection Active(string host)
    {
        var value=For(host);
        return Enabled && host!="" && (value&Protection.On)!=0?value:Protection.Off;
    }
}

sealed class MelanBlock
{
    readonly string file;
    public BlockOptions Options=new BlockOptions();
    public DomainTable List=new DomainTable(new byte[0]);
    public readonly DomainTable Base,Prints;
    public MelanBlock(string settings)
    {
        file=settings;
        Base=new DomainTable(Encoding.ASCII.GetBytes("doubleclick.net\ngooglesyndication.com\ngoogleadservices.com\ngoogle-analytics.com\nadservice.google.com\nads.youtube.com\nadfox.ru\nan.yandex.ru\nmc.yandex.ru\nad.mail.ru\nadsrvr.org\nads-twitter.com\nadnxs.com\nadsafeprotected.com\namazon-adsystem.com\ncriteo.com\ncriteo.net\ntaboola.com\noutbrain.com\nscorecardresearch.com\nhotjar.com\nclarity.ms\nappmetrica.yandex.ru\ncounter.yadro.ru\nadform.net\nadvertising.com\nadroll.com\nmoatads.com\nrubiconproject.com\npopads.net\npropellerads.com\nquantserve.com\nsmartadserver.com\nopenx.net\npubmatic.com\ncasalemedia.com\nzedo.com"));
        Prints=new DomainTable(Encoding.ASCII.GetBytes("fingerprintjs.com\nfingerprintjs.io\nfpjs.io\nfpjs.pro\nfptls.com\ncdn.fingerprint.com\napi.fpjs.io\napi.fingerprint.com\nopenfpcdn.io\nvisitorapi.com\nfingerprintcdn.com"));
    }
    public void Load()
    {
        try{
            if(File.Exists(file)){
                var options=new JavaScriptSerializer().Deserialize<BlockOptions>(File.ReadAllText(file));
                if(options!=null && options.Sites!=null)Options=options;
            }
        }catch(Exception){/* Corrupt preferences must not prevent startup. */}
        try{
            var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"filters","light.txt");
            if(File.Exists(path) && new FileInfo(path).Length<=12*1024*1024)
                List=new DomainTable(File.ReadAllBytes(path));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public void Save(Action<BlockOptions> edit)
    {
        var serializer=new JavaScriptSerializer();
        var next=serializer.Deserialize<BlockOptions>(serializer.Serialize(Options));
        edit(next);
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(tmp,serializer.Serialize(next));
            if(File.Exists(file))File.Replace(tmp,file,null);
            else File.Move(tmp,file);
            Options=next;
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public bool Deny(Protection mode,string top,string domain,CoreWebView2WebResourceContext type,string uri)
    {
        if(mode==Protection.Off || domain=="")return false;
        if(type==CoreWebView2WebResourceContext.Script && (mode&Protection.Scripts)!=0)return true;
        // Never block a site's main document, including direct visits to a listed host.
        if(domain==top && type==CoreWebView2WebResourceContext.Document)return false;
        if((mode&Protection.Fingerprints)!=0 && (Prints.Matches(domain) ||
            (type==CoreWebView2WebResourceContext.Script &&
             (uri.IndexOf("/fingerprintjs",StringComparison.OrdinalIgnoreCase)>=0 ||
              uri.IndexOf("/@fingerprintjs/",StringComparison.OrdinalIgnoreCase)>=0))))return true;
        if((mode&Protection.Ads)==0)return false;
        if(domain!=top && (Base.Matches(domain) || Options.Light && List.Matches(domain)))return true;
        int path=uri.IndexOf('/',uri.IndexOf("://",StringComparison.Ordinal)+3);
        if(path<0)return false;
        int query=uri.IndexOf('?',path);
        int length=(query<0?uri.Length:query)-path;
        if(length<5)return false;
        return uri.IndexOf("/pagead/",path,length,StringComparison.OrdinalIgnoreCase)>=0 ||
               uri.IndexOf("/adsbygoogle.js",path,length,StringComparison.OrdinalIgnoreCase)>=0 ||
               uri.IndexOf("/adserver/",path,length,StringComparison.OrdinalIgnoreCase)>=0 ||
               uri.IndexOf("/adclick/",path,length,StringComparison.OrdinalIgnoreCase)>=0 ||
               uri.IndexOf("/adverts/",path,length,StringComparison.OrdinalIgnoreCase)>=0 ||
               uri.IndexOf("/api/stats/ads",path,length,StringComparison.OrdinalIgnoreCase)>=0 ||
               (domain=="www.facebook.com" && uri.IndexOf("/tr/",path,length,StringComparison.OrdinalIgnoreCase)==path);
    }
}

sealed partial class Orbit
{
    readonly MelanBlock blocker=new MelanBlock(Path.Combine(Data,"melanblock.json"));
    const string CosmeticRules=@"ins.adsbygoogle,[id^='google_ads_iframe_'],[id^='div-gpt-ad-'],
        iframe[src*='doubleclick.net/'],.ad-banner,.ad-slot,.ad-container,.adsbygoogle,.advertisement,
        [data-ad-slot],[data-ad-client],[data-advertisement],.yandex-adaptive,.adfox-banner,
        ytd-ad-slot-renderer,ytd-promoted-sparkles-web-renderer,ytd-display-ad-renderer,
        ytd-in-feed-ad-layout-renderer,ytd-promoted-video-renderer,ytm-promoted-sparkles-web-renderer,
        #player-ads,#masthead-ad,.ytp-ad-overlay-container {display:none!important}";
    Protection EffectiveMode(Page page,string name){
        var m=blocker.Options.Active(name);
        return page.LoginActive ? m & ~(Protection.Ads|Protection.Hide|Protection.Fingerprints) : m;
    }
    void ExpireLoginModes(){
        foreach(var p in pages)if(p.LoginOrigin!=null && !p.LoginActive){
            p.LoginOrigin=null;
            p.Mode=blocker.Options.Active(p.Traffic.Host);
            if(p==current)shield.Invalidate();
        }
    }
    void ToggleLoginMode(Page p){
        string origin=MediaOrigin(p.CoreWebView2.Source);
        if(origin==null)return;
        p.LoginOrigin=p.LoginActive?null:origin;
        p.LoginUntil=DateTime.UtcNow.AddMinutes(10);
        Wake(p);p.Reload();
    }
    void InitProtection(Page page,CoreWebView2 c)
    {
        c.NavigationStarting+=(s,e)=>{
            var hostName=SiteRules.Domain(e.Uri);
            if(page.LoginOrigin!=null && page.LoginOrigin!=MediaOrigin(e.Uri))page.LoginOrigin=null;
            var mode=page.Window.EffectiveMode(page,hostName);
            page.Mode=mode;page.Blocked=0;page.BlockedHosts.Clear();
            bool scripts=(mode&Protection.Scripts)==0;
            if(c.Settings.IsScriptEnabled!=scripts)c.Settings.IsScriptEnabled=scripts;
            ApplyCookies(page,(mode&Protection.Cookies)!=0);
            if(page.Window.current==page)page.Window.shield.Invalidate();
        };
        c.DOMContentLoaded+=async (s,e)=>{
            if(page.Window.finished || page.IsDisposed || page.Traffic.Id!=e.NavigationId || (page.Mode&Protection.Hide)==0)return;
            try{
                string script="(()=>{if(!document.documentElement)return;const s=document.createElement('style');s.textContent="+
                    new JavaScriptSerializer().Serialize(CosmeticRules)+";(document.head||document.documentElement).appendChild(s)})()";
                await c.ExecuteScriptAsync(script);
            }catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}
        };
    }
    async void ApplyCookies(Page page,bool restrict)
    {
        if(page.ThirdParty==restrict)return;
        page.ThirdParty=restrict;
        try{
            await page.CoreWebView2.CallDevToolsProtocolMethodAsync("Network.setCookieControls",
                "{\"enableThirdPartyCookieRestriction\":"+(restrict?"true":"false")+",\"disableThirdPartyCookieMetadata\":true,\"disableThirdPartyCookieHeuristics\":true}");
        }catch(Exception){page.ThirdParty=false;page.CookieUnsupported=true;}
    }
    bool BlockResource(Page page,CoreWebView2WebResourceRequestedEventArgs e,string url,string domain)
    {
        if(!blocker.Deny(page.Mode,page.Traffic.Host,domain,e.ResourceContext,url))return false;
        e.Response=env.CreateWebResourceResponse(null,204,"No Content","Cache-Control: no-store\r\nContent-Length: 0");
        int count;
        if(page.BlockedHosts.TryGetValue(domain,out count) || page.BlockedHosts.Count<80)
            page.BlockedHosts[domain]=count+1;
        page.Blocked++;
        CountBlock();
        if(page==current && page.Blocked<=100)shield.Invalidate();
        return true;
    }
}
