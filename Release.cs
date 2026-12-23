using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Net.Http;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Security.Cryptography;

sealed partial class Orbit
{
    static readonly string[] buttonNames="side,tabs,back,next,refresh,home,download,extensions".Split(',');
    readonly Dictionary<string,ToolButton> panelButtons=new Dictionary<string,ToolButton>();
    string[] panelOrder=buttonNames;
    int addressPercent=59;
    static bool ValidPanels(string spec){
        if(spec==null || spec.Length>128)return false;
        var p=spec.Split('|');
        if(p.Length!=5 || !"01234".Contains(p[0]) || p[0].Length!=1 || !"01234".Contains(p[1]) || p[1].Length!=1 ||
            !new[]{"250","318","390"}.Contains(p[2]) || !new[]{"43","59","80"}.Contains(p[3]))return false;
        var order=p[4].Split(new[]{','},StringSplitOptions.RemoveEmptyEntries);
        return order.All(buttonNames.Contains) && order.Distinct().Count()==order.Length;
    }
    void ApplyPanels(){
        if(!ValidPanels(preferences.Panels))preferences.Panels=new Preferences().Panels;
        var p=preferences.Panels.Split('|');
        var palette=new[]{"#333337","#181922","#302843","#183638","#42252e"}.Select(ColorTranslator.FromHtml).ToArray();
        Art.Chrome=palette[int.Parse(p[0])];
        Art.Field=p[0]=="0"?Color.FromArgb(29,29,32):ControlPaint.Dark(Art.Chrome,.35f);
        BackColor=toolbar.BackColor=field.BackColor=Art.Chrome;
        strip.BackColor=add.BackColor=palette[int.Parse(p[1])];
        bar.BackColor=shield.BackColor=Art.Field;
        foreach(ToolButton b in toolbar.Controls.OfType<ToolButton>()){
            b.BackColor=Art.Chrome;
            if(buttonNames.Contains(b.Symbol))panelButtons[b.Symbol]=b;
        }
        panelButtons["side"]=swap;
        panelOrder=p[4].Split(new[]{','},StringSplitOptions.RemoveEmptyEntries);
        foreach(var entry in panelButtons)entry.Value.Visible=panelOrder.Contains(entry.Key);
        Drawer=int.Parse(p[2]);addressPercent=int.Parse(p[3]);
        ResetDrawer();Invalidate(true);
    }

    static readonly Version CurrentVersion=typeof(Orbit).Assembly.GetName().Version;
    static DateTime nextReleaseCheck=DateTime.UtcNow.AddSeconds(12);
    static string releaseStatus="Проверка ещё не выполнялась",readyVersion,releaseHash;
    static bool releaseBusy;
    static string ResourceText(string name){
        using(var reader=new StreamReader(typeof(Orbit).Assembly.GetManifestResourceStream(name)))return reader.ReadToEnd().Trim();
    }
    static string Releases {get{
        string repo=ResourceText("repository.txt");
        if(!System.Text.RegularExpressions.Regex.IsMatch(repo,@"^[a-zA-Z0-9-]+/Melan-Browser$"))throw new InvalidOperationException();
        return "https://github.com/"+repo+"/releases/";
    }}
    static string[] VerifyRelease(byte[] data,byte[] signature){
        using(var rsa=new RSACryptoServiceProvider()){
            rsa.PersistKeyInCsp=false;
            rsa.FromXmlString(ResourceText("release-public.xml"));
            if(!rsa.VerifyData(data,CryptoConfig.MapNameToOID("SHA256"),signature))throw new CryptographicException();
        }
        var values=System.Text.Encoding.ASCII.GetString(data).Trim().Split('\n').Select(x=>x.Trim()).ToArray();
        if(values.Length!=2 || !System.Text.RegularExpressions.Regex.IsMatch(values[0],@"^\d{1,5}\.\d{1,5}\.\d{1,5}$") ||
           !System.Text.RegularExpressions.Regex.IsMatch(values[1],"^[A-F0-9]{64}$"))throw new InvalidDataException();
        return values;
    }
    HttpClient ReleaseClient(int max){
        var client=new HttpClient(new HttpClientHandler{UseCookies=false,Proxy=router.WebProxy});
        client.Timeout=TimeSpan.FromSeconds(max>4096?240:25);
        client.MaxResponseContentBufferSize=max;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Melan/"+CurrentVersion.ToString(3));
        return client;
    }
    static void ReleaseNotice(string message,bool busy){
        releaseStatus=message;releaseBusy=busy;
        foreach(var win in windows.ToArray())if(!win.finished)win.NotifyCenter();
    }
    async void CheckRelease(bool manual){
        if(releaseBusy)return;
        nextReleaseCheck=DateTime.UtcNow.AddHours(6);
        if(ResourceText("repository.txt").Length==0){ReleaseNotice("Канал GitHub пока не подключён",false);return;}
        ReleaseNotice("Проверяем GitHub…",true);
        try{
            using(var client=ReleaseClient(4096)){
                string path=Releases+"latest/download/update.";
                var data=await client.GetByteArrayAsync(path+"txt");
                var v=VerifyRelease(data,await client.GetByteArrayAsync(path+"sig"));
                if(new Version(v[0]+".0")>CurrentVersion){
                    bool notify=readyVersion!=v[0];
                    readyVersion=v[0];releaseHash=v[1];
                    ReleaseNotice("Доступна версия "+readyVersion,false);
                    if(notify && !manual && !finished){tips.Show("Доступно обновление Melan в меню ☰",toolbar,Math.Max(0,toolbar.Width-260),40,6500);}
                }else{readyVersion=null;ReleaseNotice("Установлена актуальная версия",false);}
            }
        }catch(CryptographicException){ReleaseNotice("Подпись обновления не прошла проверку",false);}
        catch{ReleaseNotice("Не удалось проверить релиз GitHub. Повторите позже.",false);}
    }
    async void InstallRelease(){
        if(releaseBusy || readyVersion==null)return;
        if(MessageBox.Show(this,"Скачать установщик Melan "+readyVersion+"? После проверки файла все окна Melan закроются. Сохраните введённые данные.","Обновление Melan",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
        ReleaseNotice("Загружаем и проверяем установщик…",true);
        try{
            string file=Path.Combine(Path.GetTempPath(),"Melan-"+Guid.NewGuid().ToString("N")+".exe");
            using(var client=ReleaseClient(128*1024*1024))
            using(var response=await client.GetAsync(Releases+"download/v"+readyVersion+"/Melan-Setup.exe",HttpCompletionOption.ResponseHeadersRead,System.Threading.CancellationToken.None)){
                response.EnsureSuccessStatusCode();
                using(var stream=await response.Content.ReadAsStreamAsync())
                using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read,65536,true))
                using(var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(5)))
                using(timeout.Token.Register(stream.Dispose)){
                    byte[] buf=new byte[65536];int n;
                    while((n=await stream.ReadAsync(buf,0,buf.Length,timeout.Token))!=0){
                        if(output.Length+n>128*1024*1024)throw new InvalidDataException();
                        await output.WriteAsync(buf,0,n);
                    }
                    output.Position=0;
                    using(var sha=SHA256.Create()){
                        if(BitConverter.ToString(await Task.Run(()=>sha.ComputeHash(output))).Replace("-","")!=releaseHash)throw new CryptographicException();
                    }
                }
            }
            if(finished){ReleaseNotice("Для установки повторите загрузку",false);return;}
            using(var locked=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var sha=SHA256.Create()){
                if(BitConverter.ToString(await Task.Run(()=>sha.ComputeHash(locked))).Replace("-","")!=releaseHash)throw new CryptographicException();
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file){UseShellExecute=false});
            }
            ReleaseNotice("Установщик запущен",false);ExitAll();
        }catch{ReleaseNotice("Не удалось загрузить, проверить или запустить установщик",false);}
    }
}
