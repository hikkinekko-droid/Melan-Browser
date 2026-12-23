using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// WebView2 keeps its endpoint for the life of the normal profile.
// Each tunnel is pinned to one local transport. Only changed routes are retired.
sealed class BrowserRouter : IDisposable
{
    readonly TcpListener listener=new TcpListener(IPAddress.Loopback,0);
    readonly object gate=new object();
    readonly Dictionary<TcpClient,string> active=new Dictionary<TcpClient,string>();
    // Keep only transient host-level evidence. A running helper or a local 200
    // CONNECT on its own says nothing about reachability of the remote server.
    readonly Dictionary<string,DateTime> responses=new Dictionary<string,DateTime>();
    readonly SemaphoreSlim capacity=new SemaphoreSlim(512);
    readonly string settings;
    ProxySession direct,upstream;
    bool stopped;
    public NetworkProfile Profile {get; private set;}
    public readonly string User="Melan", Secret=Guid.NewGuid().ToString("N");
    public int Port {get; private set;}
    public bool Online {get{return upstream!=null && upstream.Running;}}
    public bool DirectOnline {get{return direct!=null && direct.Running;}}
    public string Address {get{return "http://127.0.0.1:"+Port;}}
    public string Flags {get{return "--proxy-server="+Address+" --proxy-bypass-list=<-loopback> --disable-quic --force-webrtc-ip-handling-policy=disable_non_proxied_udp";}}
    public WebProxy WebProxy {get{return new WebProxy(Address){Credentials=new NetworkCredential(User,Secret)};}}
    public BrowserRouter(string settingsFile){settings=settingsFile;}
    public bool UsesProxy(string host){return Profile!=null && Profile.Routed(host);}
    public DateTime LastReply(string host)
    {
        DateTime time;
        lock(gate)return responses.TryGetValue(host,out time)?time:DateTime.MinValue;
    }

    public Task<string> CheckProxy()
    {
        var session=upstream;
        if(session==null || !session.Running)throw new IOException("Сетевой модуль не запущен.");
        return session.CheckExit();
    }

    public async Task Start()
    {
        if(File.Exists(settings))
        {
            try{Profile=NetworkProfile.Read(settings);if(Profile==null || Profile.Sites==null)throw new InvalidDataException();}
            catch{throw new IOException("Не удалось прочитать защищённые параметры прокси. Запустите Melan из той же учётной записи Windows.");}
        }
        await Repair();
        if(stopped)return;
        if(!DirectOnline)throw new IOException("Не удалось запустить сетевой модуль. Проверьте папку network рядом с Melan.exe.");
        listener.Start();
        Port=((IPEndPoint)listener.LocalEndpoint).Port;
        var accepting=Accept();
    }

    public async Task Repair()
    {
        if(!DirectOnline)
        {
            var next=await ProxySession.Start(null);
            if(stopped){next.Dispose();return;}
            lock(gate){if(direct!=null)direct.Dispose();direct=next;}
        }
        var previous=Profile;
        if(previous==null || previous.Policy=="off" || Online)return;
        try{
            var next=await ProxySession.Start(previous);
            if(stopped || Profile!=previous || Online){next.Dispose();return;}
            lock(gate){if(upstream!=null)upstream.Dispose();upstream=next;responses.Clear();}
        }catch{ /* Keep the selected sites blocked until the next retry. */ }
    }

    public void Apply(NetworkProfile next,ProxySession replacement=null)
    {
        if(stopped)throw new ObjectDisposedException("Melan");
        if(next==null){if(File.Exists(settings))File.Delete(settings);}
        else next.Save(settings);
        ProxySession retired=null;
        lock(gate)
        {
            var previous=Profile;
            Profile=next;
            if(replacement!=null || next==null || next.Policy=="off")
            {
                retired=upstream;upstream=replacement;responses.Clear();
            }
            else foreach(var name in responses.Keys.Where(h=>!UsesProxy(h)).ToArray())responses.Remove(name);
            foreach(var pair in active.ToArray())
            {
                bool was=previous!=null && previous.Routed(pair.Value);
                if(was!=UsesProxy(pair.Value) || (was && retired!=null))pair.Key.Close();
            }
        }
        if(retired!=null)retired.Dispose();
    }

    async Task Accept()
    {
        while(!stopped)
        {
            TcpClient client=null;
            try{client=await listener.AcceptTcpClientAsync().ConfigureAwait(false);}
            catch(ObjectDisposedException){return;}
            catch(SocketException){if(stopped)return;}
            if(client==null){await Task.Delay(150).ConfigureAwait(false);continue;}
            if(!capacity.Wait(0)){client.Close();continue;}
            var handling=Forward(client);
        }
    }

    static Task Reply(Stream stream,string status)
    {
        byte[] response=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nConnection: close\r\nContent-Length: 0\r\n\r\n");
        return stream.WriteAsync(response,0,response.Length);
    }

    static string Auth(string user,string password)
    {
        return "Basic "+Convert.ToBase64String(Encoding.ASCII.GetBytes(user+":"+password));
    }

    async Task Forward(TcpClient client)
    {
        try
        {
            using(client)
            using(var target=new TcpClient(AddressFamily.InterNetwork))
            {
                client.NoDelay=true;
                var browser=client.GetStream();
                byte[] data=new byte[65536];
                int size=0,end=-1;
                using(var deadline=new Timer(s=>client.Close(),null,20000,Timeout.Infinite))
                {
                    while(end<0 && size<data.Length)
                    {
                        int n=await browser.ReadAsync(data,size,data.Length-size).ConfigureAwait(false);
                        if(n==0)return;
                        int scan=Math.Max(0,size-3);
                        size+=n;
                        for(int i=scan;i<size-3;i++)
                            if(data[i]==13 && data[i+1]==10 && data[i+2]==13 && data[i+3]==10){end=i+4;break;}
                    }
                }
                if(end<0)return;
                var latin=Encoding.GetEncoding(28591);
                string[] lines=latin.GetString(data,0,end-4).Split(new[]{"\r\n"},StringSplitOptions.None);
                string[] first=lines[0].Split(' ');
                if(first.Length!=3)return;
                bool tunnel=first[0]=="CONNECT";
                Uri url;
                if(!Uri.TryCreate(tunnel?"https://"+first[1]:first[1],UriKind.Absolute,out url)
                    || (url.Scheme!="https" && url.Scheme!="http" && url.Scheme!="ws") || url.UserInfo!="")
                {await Reply(browser,"400 Bad Request");return;}
                string host=url.IdnHost.ToLowerInvariant().TrimEnd('.');
                bool authorized=false,upgrade=false;
                var header=new StringBuilder(lines[0]).Append("\r\n");
                foreach(var line in lines.Skip(1))
                {
                    int colon=line.IndexOf(':');
                    if(colon<=0 || Char.IsWhiteSpace(line[0]))return;
                    string key=line.Substring(0,colon).Trim().ToLowerInvariant();
                    if(key=="proxy-authorization"){authorized=line.Substring(colon+1).Trim()==Auth(User,Secret);continue;}
                    if(key=="connection" || key=="proxy-connection")continue;
                    if(key=="upgrade")upgrade=true;
                    header.Append(line).Append("\r\n");
                }
                if(!authorized){
                    await Reply(browser,"407 Proxy Authentication Required\r\nProxy-Authenticate: Basic realm=\"Melan\"");
                    return;
                }
                int port=0;
                ProxySession route;
                bool proxied;
                lock(gate)
                {
                    if(stopped)return;
                    proxied=UsesProxy(host);
                    route=proxied?upstream:direct;
                    if(route!=null && route.Running){
                        active.Add(client,host);
                        port=route.Port;
                        header.Append("Proxy-Authorization: ").Append(Auth(route.User,route.Secret)).Append("\r\n");
                    }
                }
                if(port==0){await Reply(browser,"502 Bad Gateway");return;}
                // Do not reuse a plain HTTP connection for requests to a different host.
                header.Append(tunnel?"Proxy-Connection: keep-alive\r\n":upgrade?"Connection: Upgrade\r\n":"Connection: close\r\nProxy-Connection: close\r\n");
                byte[] updated=latin.GetBytes(header.Append("\r\n").ToString());
                await target.ConnectAsync(IPAddress.Loopback,port).ConfigureAwait(false);
                target.NoDelay=true;
                var local=target.GetStream();
                await local.WriteAsync(updated,0,updated.Length).ConfigureAwait(false);
                if(size>end)await local.WriteAsync(data,end,size-end).ConfigureAwait(false);
                var upload=Pump(browser,local);
                var download=proxied?ReceiveProxy(local,browser,tunnel,host,route):Pump(local,browser);
                await Task.WhenAny(upload,download).ConfigureAwait(false);
            }
        }
        catch(IOException){}catch(SocketException){}catch(ObjectDisposedException){}catch(InvalidOperationException){}
        finally{lock(gate)active.Remove(client);capacity.Release();}
    }

    async Task ReceiveProxy(Stream input,Stream output,bool tunnel,string host,ProxySession route)
    {
        var bytes=new byte[16384];
        int used=0,headerEnd=0;
        try{
            while(used<bytes.Length){
                int n=await input.ReadAsync(bytes,used,bytes.Length-used).ConfigureAwait(false);
                if(n==0)return;
                int scan=Math.Max(0,used-3);
                await output.WriteAsync(bytes,used,n).ConfigureAwait(false);
                used+=n;
                if(used<12)continue;
                if(tunnel && headerEnd==0){
                    for(int i=scan;i+3<used;i++)
                        if(bytes[i]==13 && bytes[i+1]==10 && bytes[i+2]==13 && bytes[i+3]==10){headerEnd=i+4;break;}
                    if(headerEnd==0)continue;
                }
                if(bytes[9]!='2' && bytes[9]!='3')break;
                if(used==headerEnd)continue;
                lock(gate){
                    if(upstream==route && UsesProxy(host)){
                        if(responses.Count>=512)responses.Clear();
                        responses[host]=DateTime.UtcNow;
                    }
                }
                break;
            }
            await Pump(input,output).ConfigureAwait(false);
        }catch(IOException){}catch(ObjectDisposedException){}catch(SocketException){}
    }

    static async Task Pump(Stream input,Stream output)
    {
        try{await input.CopyToAsync(output,32768).ConfigureAwait(false);}
        catch(IOException){}catch(ObjectDisposedException){}catch(SocketException){}
    }
    public void Dispose()
    {
        lock(gate)
        {
            stopped=true;listener.Stop();
            foreach(var client in active.Keys.ToArray())client.Close();
            if(upstream!=null)upstream.Dispose();
            if(direct!=null)direct.Dispose();
        }
    }
}

