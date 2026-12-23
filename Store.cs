using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.IO.Compression;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

// The stores expose CRX3 packages. Orbit accepts only an HTTPS store detail URL,
// then verifies the developer signature and the signed ID before reading the ZIP.
sealed class Listing
{
    internal const string Google="https://chromewebstore.google.com/category/extensions?hl=ru";
    internal const string Microsoft="https://microsoftedge.microsoft.com/addons/Microsoft-Edge-Extensions-Home?hl=ru";
    public readonly bool Edge;
    public readonly string Id;
    public string Store {get{return Edge?"Microsoft Edge Add-ons":"Chrome Web Store";}}
    Listing(bool edge,string id){Edge=edge;Id=id;}
    public static Listing Parse(string address)
    {
        Uri url;
        if(!Uri.TryCreate(address,UriKind.Absolute,out url) || url.Scheme!="https" ||
            !url.IsDefaultPort || url.UserInfo.Length!=0)return null;
        bool edge=url.Host=="microsoftedge.microsoft.com";
        if(!edge && url.Host!="chromewebstore.google.com")return null;
        var match=Regex.Match(url.AbsolutePath, (edge?"^/addons/detail/":"^/detail/")+@"(?:[^/]+/)?([a-p]{32})/?$");
        return match.Success?new Listing(edge,match.Groups[1].Value):null;
    }

    public async Task<byte[]> Download(string version,IWebProxy proxy=null)
    {
        string address=Edge?
            "https://edge.microsoft.com/extensionwebstorebase/v1/crx?response=redirect&x=id%3D"+Id+"%26installsource%3Dondemand%26uc":
            "https://clients2.google.com/service/update2/crx?response=redirect&prodversion="+Uri.EscapeDataString(version)+"&acceptformat=crx3&x=id%3D"+Id+"%26uc";
        const int limit=64*1024*1024;
        using(var client=new HttpClient(new HttpClientHandler{Proxy=proxy,AllowAutoRedirect=false,UseCookies=false}))
        using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(90)))
        {
            var url=new Uri(address);
            for(int i=0;i<6;i++)
            {
                string host=url.IdnHost.ToLowerInvariant();
                bool trusted=Edge ? host=="edge.microsoft.com" || host.EndsWith(".delivery.mp.microsoft.com",StringComparison.Ordinal)
                    : host=="clients2.google.com" || host.EndsWith(".googleusercontent.com",StringComparison.Ordinal) ||
                      host.EndsWith(".gvt1.com",StringComparison.Ordinal) || host.EndsWith(".google.com",StringComparison.Ordinal);
                // Some Edge redirects advertise the delivery CDN over HTTP. Never request it in clear text.
                if(Edge && host=="msedgeextensions.f.tlu.dl.delivery.mp.microsoft.com" && url.Scheme=="http" && url.IsDefaultPort)
                    url=new UriBuilder(url){Scheme=Uri.UriSchemeHttps,Port=-1,Host="msedgeextensions.sf.tlu.dl.delivery.mp.microsoft.com"}.Uri;
                if(!trusted || url.Scheme!="https" || !url.IsDefaultPort || url.UserInfo!="")
                    throw new InvalidDataException("Магазин перенаправил запрос на неизвестный сервер.");
                using(var response=await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false))
                {
                    if((int)response.StatusCode>=300 && (int)response.StatusCode<400 && response.Headers.Location!=null)
                    {url=new Uri(url,response.Headers.Location);continue;}
                    response.EnsureSuccessStatusCode();
                    using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using(var output=new MemoryStream())
                    {
                        byte[] buffer=new byte[65536];int read;
                        while((read=await input.ReadAsync(buffer,0,buffer.Length,timeout.Token).ConfigureAwait(false))>0)
                        {
                            if(output.Length+read>limit)throw new InvalidDataException("Размер пакета превышает 64 МБ.");
                            output.Write(buffer,0,read);
                        }
                        return output.ToArray();
                    }
                }
            }
        }
        throw new InvalidDataException("Слишком много перенаправлений магазина.");
    }
}

sealed class StorePackage
{
    public readonly string Name,Version,Permissions;
    readonly byte[] package;
    readonly int offset;
    const int MaxEntry=32*1024*1024;
    const int MaxTotal=192*1024*1024;

    static InvalidDataException Bad(){return new InvalidDataException("Не удалось проверить пакет CRX3 или его подпись.");}
    static int Number(BinaryReader b)
    {
        int n=0;
        for(int shift=0;shift<=28;shift+=7)
        {
            int v=b.ReadByte();
            if(shift==28 && v>7)throw Bad();
            n|=(v&127)<<shift;
            if(v<128)return n;
        }
        throw Bad();
    }
    static IEnumerable<KeyValuePair<int,byte[]>> Fields(byte[] bytes)
    {
        using(var b=new BinaryReader(new MemoryStream(bytes)))
        {
            while(b.BaseStream.Position<bytes.Length)
            {
                int tag=Number(b),size=Number(b);
                if((tag&7)!=2 || size>bytes.Length-b.BaseStream.Position)throw Bad();
                yield return new KeyValuePair<int,byte[]>(tag>>3,b.ReadBytes(size));
            }
        }
    }
    static string Id(byte[] bytes)
    {
        if(bytes.Length<16)throw Bad();
        var result=new StringBuilder();
        for(int i=0;i<16;i++)result.Append((char)('a'+(bytes[i]>>4))).Append((char)('a'+(bytes[i]&15)));
        return result.ToString();
    }

    // Extract the BIT STRING of the SubjectPublicKeyInfo for Windows' RSA provider.
    static byte[] Der(BinaryReader input,int tag)
    {
        if(input.ReadByte()!=tag)throw Bad();
        int length=input.ReadByte();
        if(length==129)length=input.ReadByte();
        else if(length==130)length=input.ReadByte()*256+input.ReadByte();
        else if(length>=128)throw Bad();
        var bytes=input.ReadBytes(length);
        if(bytes.Length!=length)throw Bad();
        return bytes;
    }

    static int Verify(byte[] data,string id)
    {
        byte[] header;
        using(var b=new BinaryReader(new MemoryStream(data)))
        {
            if(b.ReadInt32()!=0x34327243 || b.ReadInt32()!=3)throw Bad();
            int length=b.ReadInt32();
            if(length<1 || length>1024*1024 || length>=data.Length-12)throw Bad();
            header=b.ReadBytes(length);
        }
        int start=12+header.Length;
        var fields=Fields(header).ToLookup(f=>f.Key,f=>f.Value);
        byte[] signed=fields[10000].Single();
        byte[] statedId=Fields(signed).Single(f=>f.Key==1).Value;
        if(statedId.Length!=16 || Id(statedId)!=id)throw Bad();
        using(var sha=new SHA256CryptoServiceProvider())
        {
            foreach(var proof in fields[2])
            {
                var parts=Fields(proof).ToDictionary(f=>f.Key,f=>f.Value);
                var key=parts[1];
                if(Id(sha.ComputeHash(key))!=id)continue;
                byte[] bits;
                using(var reader=new BinaryReader(new MemoryStream(key)))
                using(var spki=new BinaryReader(new MemoryStream(Der(reader,48))))
                {
                    Der(spki,48);bits=Der(spki,3);
                    if(bits.Length<2 || bits[0]!=0)throw Bad();
                }
                var pk=new PublicKey(new Oid("1.2.840.113549.1.1.1"),new AsnEncodedData(new byte[]{5,0}),new AsnEncodedData(bits.Skip(1).ToArray()));
                var prefix=Encoding.UTF8.GetBytes("CRX3 SignedData\0").Concat(BitConverter.GetBytes(signed.Length)).Concat(signed).ToArray();
                sha.TransformBlock(prefix,0,prefix.Length,null,0);
                sha.TransformBlock(data,start,data.Length-start,null,0);
                sha.TransformFinalBlock(new byte[0],0,0);
                using(var rsa=(RSA)pk.Key)
                    if(rsa.VerifyHash(sha.Hash,parts[2],HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))return start;
                throw Bad();
            }
        }
        throw Bad();
    }

    ZipArchive Archive()
    {
        return new ZipArchive(new MemoryStream(package,offset,package.Length-offset,false),ZipArchiveMode.Read);
    }
    static Dictionary<string,object> Json(ZipArchiveEntry entry)
    {
        if(entry==null || entry.Length>2*1024*1024)throw Bad();
        using(var reader=new StreamReader(entry.Open()))
            return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
    }
    static string Str(Dictionary<string,object> map,string key)
    {
        object value;
        return map!=null && map.TryGetValue(key,out value)?value as string:null;
    }
    static object[] Items(Dictionary<string,object> map,string key)
    {
        object value;
        if(map==null || !map.TryGetValue(key,out value))return new object[0];
        var list=value as System.Collections.IList;
        if(list==null)throw Bad();
        return list.Cast<object>().ToArray();
    }
    public StorePackage(byte[] bytes,string id)
    {
        package=bytes;
        offset=Verify(bytes,id);
        using(var zip=Archive())
        {
            if(zip.Entries.Count>16000 || zip.Entries.Any(e=>e.Length>MaxEntry) ||
                zip.Entries.Sum(e=>e.Length)>MaxTotal)throw new InvalidDataException("Слишком большой объём распакованных файлов.");
            var m=Json(zip.GetEntry("manifest.json"));
            if(!m.ContainsKey("manifest_version") || m.ContainsKey("theme"))throw new InvalidDataException("Этот тип дополнения не поддерживается.");
            string manifestKey=Str(m,"key");
            if(manifestKey!=null)using(var hash=SHA256.Create())
                if(Id(hash.ComputeHash(Convert.FromBase64String(manifestKey)))!=id)throw Bad();
            Name=Str(m,"name")??id;Version=Str(m,"version")??"";
            var token=Regex.Match(Name,@"^__MSG_([a-zA-Z0-9_@]+)__$");
            if(token.Success)
            {
                foreach(string lang in new[]{"ru",Str(m,"default_locale"),"en"})
                {
                    var entry=zip.GetEntry("_locales/"+lang+"/messages.json");
                    if(entry==null)continue;
                    var text=Json(entry).FirstOrDefault(k=>k.Key.Equals(token.Groups[1].Value,StringComparison.OrdinalIgnoreCase));
                    var label=Str(text.Value as Dictionary<string,object>,"message");
                    if(!String.IsNullOrEmpty(label)){Name=label;break;}
                }
            }
            var sites=Items(m,"content_scripts").SelectMany(s=>Items(s as Dictionary<string,object>,"matches"));
            var permissions=Items(m,"permissions").Concat(Items(m,"host_permissions")).Concat(sites)
                .Select(x=>x as string??new JavaScriptSerializer().Serialize(x)).Distinct().ToArray();
            Permissions=permissions.Length==0?"Не заявлены":String.Join(", ",permissions);
        }
    }

    public void Extract(string directory)
    {
        string root=Path.GetFullPath(directory)+Path.DirectorySeparatorChar;
        if(Directory.Exists(root))throw new IOException("Папка уже занята.");
        Directory.CreateDirectory(root);
        using(var archive=Archive())
        {
            long total=0;
            byte[] buffer=new byte[65536];
            foreach(var entry in archive.Entries)
            {
                if(entry.Name=="" || entry.FullName.StartsWith("_metadata/",StringComparison.OrdinalIgnoreCase))continue;
                var parts=entry.FullName.Split('/');
                if(parts.Any(part=>part=="" || part.EndsWith(" ") || part.EndsWith(".") ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                    Regex.IsMatch(part,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",RegexOptions.IgnoreCase)))throw Bad();
                string path=Path.GetFullPath(Path.Combine(root,entry.FullName));
                if(!path.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw Bad();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var input=entry.Open())
                using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    int n;
                    while((n=input.Read(buffer,0,buffer.Length))>0)
                    {
                        total+=n;
                        if(total>MaxTotal || output.Length+n>MaxEntry)throw Bad();
                        output.Write(buffer,0,n);
                    }
                }
            }
        }
    }
}

