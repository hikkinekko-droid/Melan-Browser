using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Microsoft.Web.WebView2.Core;

// One navigation, in memory. Never retain full URLs, headers or response bodies.
sealed class PageTraffic
{
    public sealed class Resource
    {
        public string Host;
        public int Priority,Error;
        public DateTime Pending;
        public int Outstanding;
        public bool TimedOut {get{return Outstanding>0 && DateTime.UtcNow-Pending>TimeSpan.FromSeconds(12);}}
        public bool Failed {get{return Error!=0 || TimedOut;}}
        public string Reason {get{
            if(Error<0)return "Ошибка сети";
            if(Error>0)return "HTTP "+Error;
            if(TimedOut)return "Нет ответа";
            return Priority==3?"Данные сайта":Priority==2?"Скрипт":Priority==1?"Содержимое":"Ресурс";
        }}
        public bool CanAdd(NetworkProfile profile)
        {
            IPAddress address;
            if(profile==null || profile.Policy!="auto" || profile.Routed(Host) ||
                !Host.Contains(".") || IPAddress.TryParse(Host,out address) ||
                Host.EndsWith(".localhost") || Host.EndsWith(".local") || Host.EndsWith(".internal"))return false;
            // Only offer routes currently direct by default. Never override an exclusion.
            return profile.Sites.Mode==1 && !profile.Sites.HasDirectRule(Host);
        }
    }

    public readonly Dictionary<string,Resource> Resources=new Dictionary<string,Resource>();
    public string Host="";
    public bool NavigationFailed;
    public int Status;
    public ulong Id;

    public void Begin(string host,ulong id)
    {
        Resources.Clear();Host=host;Id=id;
        NavigationFailed=false;Status=0;
    }

    public void Request(string name,CoreWebView2WebResourceContext type)
    {
        if(Host=="" || name=="" || name==Host || type==CoreWebView2WebResourceContext.Ping ||
            type==CoreWebView2WebResourceContext.CspViolationReport)return;
        Resource r;
        if(!Resources.TryGetValue(name,out r)){
            if(Resources.Count>=128)return;
            Resources[name]=r=new Resource{Host=name};
        }
        int priority;
        switch(type){
            case CoreWebView2WebResourceContext.Fetch:
            case CoreWebView2WebResourceContext.XmlHttpRequest:
            case CoreWebView2WebResourceContext.Websocket:
            case CoreWebView2WebResourceContext.EventSource:priority=3;break;
            case CoreWebView2WebResourceContext.Script:priority=2;break;
            case CoreWebView2WebResourceContext.Document:
            case CoreWebView2WebResourceContext.Media:
            case CoreWebView2WebResourceContext.Stylesheet:priority=1;break;
            default:priority=0;break;
        }
        r.Priority=Math.Max(priority,r.Priority);
        if(r.Outstanding++==0)r.Pending=DateTime.UtcNow;
    }
    public void Response(string name,int code)
    {
        Resource r;
        if(!Resources.TryGetValue(name,out r))return;
        if(r.Outstanding>0)r.Outstanding--;
        if(code==0)r.Error=-1;
        if(code==403 || code==408 || code==451 || code>=500)r.Error=code;
    }
    public IEnumerable<Resource> Suggestions(NetworkProfile profile)
    {
        if(profile==null || profile.Policy!="auto" || !profile.Routed(Host))return Enumerable.Empty<Resource>();
        return Resources.Values.Where(r=>r.CanAdd(profile) && (r.Failed || r.Priority>=2))
            .OrderByDescending(r=>r.Failed).ThenByDescending(r=>r.Priority).ThenBy(r=>r.Host);
    }
}

sealed partial class Orbit
{
    void WatchTraffic(Page page,CoreWebView2 c)
    {
        var stats=page.Traffic;
        c.NavigationStarting+=(s,e)=>stats.Begin(SiteRules.Domain(e.Uri),e.NavigationId);
        // Restrict observations to this WebView's documents. Shared service worker
        // requests can originate in a different tab and must not become suggestions.
        foreach(var filter in new[]{"https://*","http://*"})
            c.AddWebResourceRequestedFilter(filter,CoreWebView2WebResourceContext.All,
                CoreWebView2WebResourceRequestSourceKinds.Document);
        c.WebResourceRequested+=(s,e)=>{
            if(stats.Host=="")return;
            var uri=e.Request.Uri;
            var name=SiteRules.Domain(uri);
            if(!page.Window.BlockResource(page,e,uri,name))stats.Request(name,e.ResourceContext);
        };
        c.WebResourceResponseReceived+=(s,e)=>{
            if(!page.Window.finished && !page.IsDisposed && stats.Resources.Count>0 && e.Response!=null)
                stats.Response(SiteRules.Domain(e.Request.Uri),e.Response.StatusCode);
        };
        c.NavigationCompleted+=(s,e)=>{
            if(e.NavigationId!=stats.Id)return;
            stats.NavigationFailed=!e.IsSuccess && e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled;
            stats.Status=e.HttpStatusCode;
            if(page.Window.current==page)page.Window.RefreshProxy();
        };
    }
}
