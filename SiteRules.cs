using System;
using System.Linq;
using System.Net;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Map=System.Collections.Generic.Dictionary<string,object>;

sealed class SiteRules
{
    public int Mode=0;
    public string[] Hosts=new string[0];
    internal static readonly string[] Labels={"Все сайты","Только выбранные","Все, кроме выбранных"};

    public static string Domain(string address)
    {
        string value=(address??"").Trim();
        if(value.StartsWith("*."))value=value.Substring(2);
        IPAddress ip;
        if(IPAddress.TryParse(value.Trim('[',']'),out ip))return ip.ToString();
        Uri url;
        if(!Uri.TryCreate(value.Contains("://")?value:"https://"+value,UriKind.Absolute,out url) ||
            (url.Scheme!="http" && url.Scheme!="https") || url.UserInfo!="" ||
            url.HostNameType==UriHostNameType.Basic || url.Host=="home.orbit.invalid" || url.Host=="center.melan.invalid")return "";
        try{return url.IdnHost.TrimEnd('.').ToLowerInvariant();}
        catch(UriFormatException){return "";}
    }

    public static SiteRules Parse(int mode,string text)
    {
        if(mode<0 || mode>2)throw new ArgumentException("Выберите режим.");
        var sites=new SiteRules{Mode=mode};
        if(mode==0)return sites;
        sites.Hosts=text.Split(new[]{'\r','\n',',',';',' ','\t'},StringSplitOptions.RemoveEmptyEntries)
            .Select(Domain).Distinct().ToArray();
        if(sites.Hosts.Any(h=>h.Length==0))
            throw new ArgumentException("Введите домены или адреса HTTP/HTTPS, по одному в строке.");
        if(sites.Hosts.Length>500)throw new ArgumentException("В списке может быть до 500 доменов.");
        return sites;
    }

    // More specific choices win, so a subdomain can be excluded without changing its parent.
    public Dictionary<string,bool> Choices=new Dictionary<string,bool>();
    public bool UsesProxy(string host)
    {
        return Match(host)??(Mode!=1);
    }
    public bool HasDirectRule(string host){return Match(host)==false;}
    bool? Match(string host)
    {
        string part=host;
        IPAddress ip;
        bool literal=IPAddress.TryParse(host,out ip);
        while(!String.IsNullOrEmpty(part))
        {
            bool value;
            if(Choices.TryGetValue(part,out value))return value;
            if(Mode!=0 && Hosts.Contains(part))return Mode==1;
            int dot=part.IndexOf('.');
            if(literal || dot<0)break;
            part=part.Substring(dot+1);
        }
        return null;
    }
}
sealed class SitesDialog:Form
{
    public SiteRules Result;
    public SitesDialog(Icon logo,SiteRules sites,string host)
    {
        Text="Сайты для прокси  –  Melan";Icon=logo;Font=new Font("Segoe UI",10);
        BackColor=Art.Field;ForeColor=Art.Text;ClientSize=new Size(516,467);
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
        ShowInTaskbar=false;StartPosition=FormStartPosition.CenterParent;
        var mode=new ComboBox{Bounds=new Rectangle(22,21,472,30),DropDownStyle=ComboBoxStyle.DropDownList,
            FlatStyle=FlatStyle.Flat,BackColor=Art.Chrome,ForeColor=Art.Text,AccessibleName="Режим прокси"};
        mode.Items.AddRange(SiteRules.Labels);
        var hint=new Label{Bounds=new Rectangle(22,64,471,70),ForeColor=Color.LightGray,
            Text="По одному домену в строке. Правило включает поддомены. Для рекламы, видео и других ресурсов с отдельных доменов действуют их собственные правила."};
        var list=new TextBox{Bounds=new Rectangle(22,137,472,144),Multiline=true,ScrollBars=ScrollBars.Vertical,
            BackColor=Art.Chrome,ForeColor=Art.Text,BorderStyle=BorderStyle.FixedSingle,AccessibleName="Адреса сайтов",
            Lines=sites.Hosts,AcceptsReturn=true};
        var add=new Button{Bounds=new Rectangle(22,292,472,34),Text=host==""?"Откройте сайт для быстрого добавления":"+  "+host,
            AutoEllipsis=true,Enabled=host!="",FlatStyle=FlatStyle.Flat,ForeColor=Art.Accent};
        var status=new Label{Bounds=new Rectangle(22,338,472,60),Text="Правила из верхнего меню имеют приоритет. Посмотреть или сбросить их можно в настройках Melan.",ForeColor=Color.LightGray};
        var cancel=new Button{Bounds=new Rectangle(223,409,120,36),Text="Отмена",DialogResult=DialogResult.Cancel,FlatStyle=FlatStyle.Flat};
        var ok=new Button{Bounds=new Rectangle(354,409,140,36),Text="Применить",BackColor=Art.Accent,ForeColor=Art.Field,FlatStyle=FlatStyle.Flat};
        Controls.AddRange(new Control[]{mode,hint,list,add,status,cancel,ok});CancelButton=cancel;
        mode.SelectedIndexChanged+=delegate{list.Enabled=mode.SelectedIndex!=0;};
        mode.SelectedIndex=sites.Mode;
        add.Click+=delegate{
            if(mode.SelectedIndex==0)mode.SelectedIndex=1;
            if(!list.Lines.Contains(host))list.AppendText((list.TextLength==0?"":Environment.NewLine)+host);
        };
        ok.Click+=delegate{
            try{Result=SiteRules.Parse(mode.SelectedIndex,list.Text);Result.Choices=new Dictionary<string,bool>(sites.Choices);DialogResult=DialogResult.OK;Close();}
            catch(ArgumentException ex){status.ForeColor=Color.Salmon;status.Text=ex.Message;}
        };
    }
}


