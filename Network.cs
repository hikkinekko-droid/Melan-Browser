using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Specialized;
using Map=System.Collections.Generic.Dictionary<string,object>;

sealed class NetworkProfile
{
    public string Protocol="SOCKS5",Host="",User="",Password="",HostKey="",Link="",KeyFile="";
    public int Port=1080;
    public SiteRules Sites=new SiteRules();
    public string Policy="auto";
    public NetworkProfile Copy()
    {
        var serializer=new JavaScriptSerializer();
        return serializer.Deserialize<NetworkProfile>(serializer.Serialize(this));
    }
    public bool Routed(string host)
    {
        return Policy=="all" || (Policy=="auto" && Sites.UsesProxy(host));
    }

    static Exception Invalid(string message){return new ArgumentException(message);}
    public Map Outbound()
    {
        if(Protocol=="VLESS")return Vless(Link.Trim());
        string host=Host.Trim().Trim('[',']');
        if(Uri.CheckHostName(host)==UriHostNameType.Unknown || Port<1 || Port>65535)
            throw Invalid("Проверьте адрес сервера и порт от 1 до 65535.");
        var result=new Map{{"server",host},{"server_port",Port},{"tag","upstream"}};
        if(Protocol=="SSH")
        {
            if(String.IsNullOrWhiteSpace(User))throw Invalid("Введите имя пользователя SSH.");
            if(String.IsNullOrWhiteSpace(HostKey))throw Invalid("Укажите открытый ключ сервера SSH, полученный у администратора.");
            result["type"]="ssh";result["user"]=User;
            result["host_key"]=new[]{HostKey.Trim()};
            if(KeyFile.Length>0)
            {
                if(!File.Exists(KeyFile))throw Invalid("Файл ключа SSH не найден.");
                result["private_key_path"]=Path.GetFullPath(KeyFile);
                if(Password!="")result["private_key_passphrase"]=Password;
            }
            else if(Password!="")result["password"]=Password;
            else throw Invalid("Укажите пароль SSH или файл закрытого ключа.");
        }
        else
        {
            if(Protocol=="SOCKS5"){result["type"]="socks";result["version"]="5";}
            else if(Protocol=="HTTP" || Protocol=="HTTPS")
            {
                result["type"]="http";
                if(Protocol=="HTTPS")result["tls"]=new {enabled=true,server_name=host};
            }
            else throw Invalid("Неизвестный протокол.");
            if(Password.Length>0 && User.Length==0)throw Invalid("Укажите логин для пароля.");
            if(User.Length>0){result["username"]=User;result["password"]=Password;}
        }
        return result;
    }

    static Map Vless(string text)
    {
        Uri uri;Guid uuid;
        if(!Uri.TryCreate(text,UriKind.Absolute,out uri) || uri.Scheme!="vless" ||
            uri.Host.Length==0 || uri.Port<1 || !Guid.TryParse(uri.UserInfo,out uuid))
            throw Invalid("Вставьте полную ссылку vless:// с UUID, сервером и портом.");
        NameValueCollection p=System.Web.HttpUtility.ParseQueryString(uri.Query);
        if((p["encryption"]??"none")!="none")throw Invalid("Параметр encryption этой ссылки не поддерживается.");
        var m=new Map{{"type","vless"},{"tag","upstream"},{"server",uri.IdnHost},{"server_port",uri.Port},{"uuid",uuid.ToString()}};
        string security=(p["security"]??"none").ToLowerInvariant();
        if(!String.IsNullOrEmpty(p["flow"]))m["flow"]=p["flow"];
        if(security=="tls" || security=="reality")
        {
            var tls=new Map{{"enabled",true},{"server_name",String.IsNullOrWhiteSpace(p["sni"])?uri.IdnHost:p["sni"]}};
            if(!String.IsNullOrEmpty(p["alpn"]))tls["alpn"]=p["alpn"].Split(',');
            if(security=="reality" || !String.IsNullOrEmpty(p["fp"]))
                tls["utls"]=new {enabled=true,fingerprint=String.IsNullOrEmpty(p["fp"])?"chrome":p["fp"]};
            if(security=="reality")
            {
                if(String.IsNullOrWhiteSpace(p["pbk"]))throw Invalid("В ссылке Reality нет открытого ключа pbk.");
                tls["reality"]=new {enabled=true,public_key=p["pbk"],short_id=p["sid"]??""};
            }
            m["tls"]=tls;
        }
        else if(security!="none" && security!="")throw Invalid("Неподдерживаемый тип защиты VLESS.");
        string transport=(p["type"]??"tcp").ToLowerInvariant();
        string path=String.IsNullOrEmpty(p["path"])?"/":p["path"];
        string host=p["host"]??"";
        switch(transport)
        {
            case "tcp": case "raw": case "":
                if(!String.IsNullOrEmpty(p["headerType"]) && p["headerType"]!="none")throw Invalid("TCP с дополнительным заголовком не поддерживается.");
                break;
            case "ws":
                var ws=new Map{{"type","ws"},{"path",path}};
                if(host!="")ws["headers"]=new {Host=host};
                m["transport"]=ws;break;
            case "grpc":m["transport"]=new {type="grpc",service_name=p["serviceName"]??""};break;
            case "httpupgrade":m["transport"]=new {type="httpupgrade",host=host,path=path};break;
            case "http":case "h2":m["transport"]=new {type="http",host=host.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries),path=path};break;
            default:throw Invalid("Поддерживаются TCP, WebSocket, gRPC, HTTP/2 и HTTPUpgrade.");
        }
        return m;
    }

    public static NetworkProfile Read(string file)
    {
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
        return new JavaScriptSerializer().Deserialize<NetworkProfile>(Encoding.UTF8.GetString(bytes));
    }

    public void Save(string file)
    {
        byte[] bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(this));
        var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllBytes(temp,ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));
            if(File.Exists(file))File.Replace(temp,file,null);
            else File.Move(temp,file);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}

// One authenticated loopback listener per browser session. Direct routes are opt-in.
sealed class ProxySession : IDisposable
{
    static readonly string Binary=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"network","sing-box-1.14.10-windows-amd64","sing-box.exe");
    const string Expected="60B7336156E510111D69EBE58A82D3CEF4F96450EE1C4AA65927BD2C4BF4F663";
    public readonly string Protocol;
    public readonly string User="melan",Secret=Guid.NewGuid().ToString("N");
    public readonly int Port;
    public NetworkProfile Profile { get; private set; }



    Process helper;
    IntPtr job;
    public bool Running {get{return helper!=null && !helper.HasExited;}}
    public string Address {get{return "http://127.0.0.1:"+Port;}}


    ProxySession(string protocol)
    {
        Protocol=protocol;
        var probe=new TcpListener(IPAddress.Loopback,0);
        probe.Start();
        try{Port=((IPEndPoint)probe.LocalEndpoint).Port;}finally{probe.Stop();}
    }

    public static Task<ProxySession> Start(NetworkProfile profile)
    {
        var outbound=profile==null?new Map{{"tag","direct"},{"type","direct"}}:profile.Outbound();
        return Task.Run(()=>{
            var session=new ProxySession(profile==null?"direct":profile.Protocol){Profile=profile};
            try{session.Launch(outbound);return session;}
            catch{session.Dispose();throw;}
        });
    }

    [DllImport("kernel32.dll")]static extern IntPtr CreateJobObject(IntPtr attributes,string name);
    [DllImport("kernel32.dll")]static extern bool SetInformationJobObject(IntPtr job,int kind,byte[] buffer,int length);
    [DllImport("kernel32.dll")]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);

    void Launch(Map outbound)
    {
        if(!File.Exists(Binary))throw new IOException("Рядом с Melan нет сетевого модуля sing-box.");
        using(var file=File.OpenRead(Binary))
        using(var hash=SHA256.Create())
            if(BitConverter.ToString(hash.ComputeHash(file)).Replace("-","")!=Expected)
                throw new IOException("Не удалось подтвердить целостность сетевого модуля.");
        if(Profile!=null && String.Equals((string)outbound["server"],"localhost",StringComparison.OrdinalIgnoreCase))
            outbound["server"]="127.0.0.1";
        var config=new {log=new {disabled=true},
            dns=new {servers=new[]{new {type="local",tag="system"}},final="system"},
            inbounds=new[]{new {type="http",listen="127.0.0.1",listen_port=Port,set_system_proxy=false,users=new[]{new {username=User,password=Secret}}}},
            outbounds=new[]{outbound},
            route=new {final=Profile==null?"direct":"upstream",default_domain_resolver="system",rules=new[]{new {domain="localhost",action="route",outbound=Profile==null?"direct":"upstream",override_address="127.0.0.1"}}}};
        var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(config));
        // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE. This application is built for x64.
        job=CreateJobObject(IntPtr.Zero,null);
        var limits=new byte[144];BitConverter.GetBytes(0x2000).CopyTo(limits,16);
        if(job==IntPtr.Zero || !SetInformationJobObject(job,9,limits,limits.Length))throw new IOException("Не удалось создать группу сетевых процессов.");
        helper=new Process{StartInfo=new ProcessStartInfo(Binary,"run -c stdin"){
            WorkingDirectory=Path.GetDirectoryName(Binary),CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardError=true,RedirectStandardOutput=true}};
        helper.Start();
        if(!AssignProcessToJobObject(job,helper.Handle))throw new IOException("Не удалось привязать сетевой модуль к окну.");
        helper.BeginErrorReadLine();helper.BeginOutputReadLine();
        helper.StandardInput.BaseStream.Write(bytes,0,bytes.Length);
        helper.StandardInput.Close();
        for(int i=0;i<60 && Running;i++)
        {
            Thread.Sleep(80);
            using(var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp))
            {
                try{
                    var request=socket.BeginConnect(IPAddress.Loopback,Port,null,null);
                    if(!request.AsyncWaitHandle.WaitOne(120))continue;
                    socket.EndConnect(request);
                    if(!helper.WaitForExit(80))return;
                }catch(SocketException){}
            }
        }
        throw new IOException("Модуль не запустился. Проверьте адрес, ключи и параметры протокола.");
    }

    public async Task Check()
    {
        var proxy=new WebProxy(Address){Credentials=new NetworkCredential(User,Secret)};
        using(var client=new HttpClient(new HttpClientHandler{UseProxy=true,Proxy=proxy,UseCookies=false,AllowAutoRedirect=false}))
        {
            client.Timeout=TimeSpan.FromSeconds(15);
            using(var response=await client.GetAsync("https://example.com/",HttpCompletionOption.ResponseHeadersRead))
                response.EnsureSuccessStatusCode();
        }
    }

    // Explicit user action only. Keep the address in the open popup, not in the profile.
    public async Task<string> CheckExit()
    {
        var proxy=new WebProxy(Address){Credentials=new NetworkCredential(User,Secret)};
        using(var client=new HttpClient(new HttpClientHandler{UseProxy=true,Proxy=proxy,UseCookies=false,AllowAutoRedirect=false}))
        {
            client.Timeout=TimeSpan.FromSeconds(15);
            client.MaxResponseContentBufferSize=8192;
            string trace=await client.GetStringAsync("https://www.cloudflare.com/cdn-cgi/trace");
            IPAddress ip=null;
            string location="";
            foreach(var row in trace.Split('\n')){
                var line=row.Trim();
                if(line.StartsWith("ip=",StringComparison.Ordinal))IPAddress.TryParse(line.Substring(3),out ip);
                if(line.StartsWith("loc=",StringComparison.Ordinal) && line.Length==6 && line.Substring(4).All(c=>c>='A' && c<='Z'))
                    location=line.Substring(4);
            }
            if(ip==null)throw new IOException("Сервис не вернул IP.");
            return (location==""?"":location+"  ·  ")+ip;
        }
    }

    void Stop()
    {
        if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}
        if(helper!=null){
            try{if(!helper.WaitForExit(500))helper.Kill();}catch(InvalidOperationException){}
            helper.Dispose();helper=null;
        }
    }

    public void Dispose(){Stop();}
}

