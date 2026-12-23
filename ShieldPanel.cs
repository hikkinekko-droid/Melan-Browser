using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Web.Script.Serialization;

sealed partial class Orbit
{
    readonly Button shield=new Button();
    static void Emblem(Graphics g,int x,int y,Color color)
    {
        var old=g.Save();g.TranslateTransform(x,y);g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=new GraphicsPath())
        using(var brush=new SolidBrush(color))
        using(var pen=new Pen(Ink,1.9f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}){
            path.AddLines(new[]{new Point(0,-11),new Point(10,-7),new Point(9,3)});
            path.AddBezier(9,3,8,7,3,10,0,12);
            path.AddBezier(0,12,-3,10,-8,7,-9,3);
            path.AddLine(-9,3,-10,-7);path.CloseFigure();
            g.FillPath(brush,path);
            g.DrawLines(pen,new[]{new Point(-4,3),new Point(-4,-4),new Point(0,1),new Point(4,-4),new Point(4,3)});
        }
        g.Restore(old);
    }

    void SetupShield()
    {
        shield.FlatStyle=FlatStyle.Flat;shield.FlatAppearance.BorderSize=0;shield.BackColor=Art.Field;
        shield.FlatAppearance.MouseOverBackColor=Soft;shield.FlatAppearance.MouseDownBackColor=Card;
        shield.Cursor=Cursors.Hand;shield.AccessibleName="MelanBlock";shield.TabStop=false;
        tips.SetToolTip(shield,"MelanBlock · Защита сайта");
        shield.Paint+=(s,e)=>{
            var g=e.Graphics;
            bool enabled=current==null || current.Traffic.Host==""?blocker.Options.Enabled:current.Mode!=Protection.Off;
            int n=current==null?0:current.Blocked;
            Emblem(g,n>0?13:21,13,current!=null && current.LoginActive?Art.Accent:enabled?Mint:Muted);
            if(n>0){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                var box=new Rectangle(16,0,25,15);
                Art.Fill(g,Art.Accent,box,7);
                TextRenderer.DrawText(g,n>99?"99+":n.ToString(),domainFont,box,Ink,
                    TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            }
        };
        shield.Click+=delegate{ShowShield();};
        field.Controls.Add(shield);
    }

    sealed class Toggle:CheckBox
    {
        public Toggle(){DoubleBuffered=true;Cursor=Cursors.Hand;AutoSize=false;Size=new Size(46,27);}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.Clear(Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            int d=Height-3;
            Art.Fill(g,!Enabled?Soft:Checked?Mint:Art.Active,new Rectangle(1,1,Width-2,d),d/2);
            using(var brush=new SolidBrush(!Enabled?Muted:Checked?Ink:Art.Text))
                g.FillEllipse(brush,Checked?Width-d+2:4,4,d-6,d-6);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
        }
    }
    static Toggle Switch(Control parent,string label,int x,int y,bool on,Action change)
    {
        var t=new Toggle{Location=new Point(x,y),AccessibleName=label,Checked=on};
        t.Click+=delegate{change();};parent.Controls.Add(t);return t;
    }
    static Toggle ShieldRow(Control panel,string title,int y,bool active,Action action,bool available=true)
    {
        var label=Caption(panel,title,16,y,283,36,available?Art.Text:Muted,10);
        var toggle=Switch(panel,title,307,y+5,active,action);
        toggle.Enabled=available;
        if(available){label.Cursor=Cursors.Hand;label.Click+=delegate{action();};}
        return toggle;
    }

    void ShowShield()
    {
        if(finished || current==null || current.CoreWebView2==null)return;
        var popup=CreateShieldPopup();
        popup.Show(field,new Point(shield.Right+3,36),ToolStripDropDownDirection.BelowLeft);
    }
    void ChangeProtection(Action<BlockOptions> change)
    {
        var old=blocker.Options;
        blocker.Save(change);
        shield.Invalidate();
        if(!blocker.Options.Economy)foreach(var tab in pages)Wake(tab);
        foreach(var tab in pages){
            var hostName=tab.Traffic.Host;
            var mode=EffectiveMode(tab,hostName);
            if(tab.Mode!=mode || old.Light!=blocker.Options.Light){
                tab.Mode=mode;
                if(tab==current && hostName!="")tab.Reload();
            }
        }
        NotifyCenter();
    }

    ToolStripDropDown CreateShieldPopup()
    {
        var page=current;string name=ActiveHost;ulong id=page.Traffic.Id;
        var pop=new ToolStripDropDown{Padding=new Padding(1),Margin=Padding.Empty,BackColor=Soft,Renderer=new ToolStripSystemRenderer()};
        WatchPopup(pop);
        var root=new Surface{Size=new Size(396,Math.Min(564,Screen.FromControl(this).WorkingArea.Height-80)),
            BackColor=Ink,ForeColor=Art.Text,AutoScroll=true};
        pop.Items.Add(new ToolStripControlHost(root){AutoSize=false,Size=root.Size,Padding=Padding.Empty,Margin=Padding.Empty});
        Action<Action<BlockOptions>> edit=change=>{
            pop.Close();
            if(finished || page!=current || page.Traffic.Id!=id || ActiveHost!=name)return;
            try{ChangeProtection(change);}
            catch(Exception){MessageBox.Show(this,"Не удалось применить настройки защиты.","MelanBlock");}
        };
        Action<int> render=null;
        render=view=>{
            root.SuspendLayout();
            foreach(Control control in root.Controls.Cast<Control>().ToArray())control.Dispose();
            root.AutoScrollPosition=Point.Empty;
            var panel=new Surface{Size=new Size(396,562),BackColor=Ink,ForeColor=Art.Text};
            root.Controls.Add(panel);
            var options=blocker.Options;
            var rules=options.For(name);
            if(view==0 && name=="")view=2;
            if(view==0){
                panel.Paint+=(s,e)=>Emblem(e.Graphics,30,30,Mint);
                Caption(panel,"MelanBlock",49,10,205,40,Art.Text,15,true);
                var reset=ActionAt(panel,"По умолчанию",247,15,134,30,()=>edit(o=>o.Sites.Remove(name)));
                reset.Visible=options.Sites.ContainsKey(name);
                var site=Group(panel,60,78);
                site.Paint+=(s,e)=>{if(!page.IsDisposed)DrawSiteIcon(e.Graphics,page,26,38);};
                var enabled=options.Active(name)!=Protection.Off;
                Caption(site,name,47,10,230,30,Art.Text,12,true);
                Caption(site,page.LoginActive?"Режим входа · до "+page.LoginUntil.ToLocalTime().ToString("HH:mm"):!options.Enabled?"Отключено в общих настройках":enabled?"Защита включена":"Защита выключена",47,39,235,26,enabled?Mint:Muted);
                var master=Switch(site,"Защита сайта",290,21,enabled,()=>edit(o=>o.Sites[name]=rules^Protection.On));
                master.Size=new Size(62,36);master.Enabled=options.Enabled;
                var number=Group(panel,148,74);
                Caption(number,Convert.ToString(page.Blocked),12,7,83,56,Mint,page.Blocked>999?17:24,true);
                Caption(number,"Заблокировано запросов\nна этой странице",100,10,187,52,Art.Text,10);
                ActionAt(number,"›",309,16,43,41,()=>render(3)).AccessibleName="Показать заблокированные домены";
                var switches=Group(panel,232,239);
                Action<Protection> flip=flag=>edit(o=>o.Sites[name]=rules^flag);
                ShieldRow(switches,"Блокировать рекламу и трекеры",5,(rules&Protection.Ads)!=0,()=>flip(Protection.Ads),enabled);
                ShieldRow(switches,"Скрывать рекламные блоки",43,(rules&Protection.Hide)!=0,()=>flip(Protection.Hide),enabled);
                ShieldRow(switches,"Блокировать JavaScript",81,(rules&Protection.Scripts)!=0,()=>flip(Protection.Scripts),enabled);
                ShieldRow(switches,"Фильтровать сбор отпечатков",119,(rules&Protection.Fingerprints)!=0,()=>flip(Protection.Fingerprints),enabled);
                ShieldRow(switches,page.CookieUnsupported?"Cookies · недоступно в движке":"Запрещать сторонние cookies",157,(rules&Protection.Cookies)!=0,
                    ()=>flip(Protection.Cookies),enabled && !page.CookieUnsupported);
                ActionAt(switches,"Очистить данные этого сайта…",13,197,342,33,()=>{
                    pop.Close();
                    if(page==current && id==page.Traffic.Id && name==ActiveHost)ClearOrigin(page);
                });
                ActionAt(panel,"Списки фильтров",14,484,179,39,()=>render(1));
                ActionAt(panel,"Общие настройки",202,484,180,39,()=>render(2));
                if(MediaOrigin(page.CoreWebView2.Source)!=null){
                    panel.Height=622;
                    foreach(Control el in panel.Controls)if(el.Top>=232)el.Top+=92;
                    ActionAt(panel,page.LoginActive?"Завершить режим входа":"Вход по QR или SMS  ·  10 минут",14,233,368,36,()=>{
                        pop.Close();
                        if(!finished && current==page && page.Traffic.Id==id && ActiveHost==name)ToggleLoginMode(page);
                    },true);
                    Caption(panel,"Перезагрузит вкладку. На этом сайте временно снимет фильтры рекламы и цифровых отпечатков.",17,271,361,46,Muted,9);
                }
                Caption(panel,"Если сайт работает неправильно, отключите защиту для него.",16,529,370,24,Muted,8.5f);
            }else{
                ActionAt(panel,"‹  Назад",14,16,89,34,()=>{if(name=="" && view==2)pop.Close();else render(0);});
                Caption(panel,view==1?"Списки фильтров":view==2?"Общие настройки":"Что заблокировано",117,10,267,45,Art.Text,14,true);
                if(view==1){
                    var lists=Group(panel,74,201);
                    Caption(lists,"MelanBlock   ·   базовые правила",16,10,336,30,Mint,11,true);
                    Caption(lists,"Рекламные серверы и адреса запросов. Работают при включённой блокировке рекламы.",16,42,339,51,Muted);
                    bool found=blocker.List.Count>0;
                    ShieldRow(lists,"HaGeZi  ·  Multi LIGHT",103,options.Light && found,()=>edit(o=>o.Light=!o.Light),found);
                    Caption(lists,found?blocker.List.Count.ToString("N0")+" доменов и их поддомены":"Не найден файл filters\\light.txt",16,141,328,40,Muted);
                    var about=Group(panel,288,158);
                    Caption(about,"Локальная фильтрация",16,11,330,32,Art.Text,11,true);
                    Caption(about,"Список общий для всех вкладок. Можно заменить файл filters\\light.txt новой версией Multi LIGHT в формате «Wildcard Domains» и перезапустить Melan.",16,44,330,100,Muted,10);
                    ActionAt(panel,"Источник списка  ↗",14,462,368,42,()=>{pop.Close();Open("https://github.com/hagezi/dns-blocklists");});
                }else if(view==2){
                    var global=Group(panel,74,114);
                    ShieldRow(global,"Включить MelanBlock",7,options.Enabled,()=>edit(o=>o.Enabled=!o.Enabled));
                    ShieldRow(global,"Экономить память и заряд",46,options.Economy,()=>edit(o=>o.Economy=!o.Economy));
                    Caption(global,"Задержку сна можно выбрать в настройках Melan.",16,79,340,26,Muted);
                    Caption(panel,"Для сайтов без своих настроек",16,193,365,45,Art.Text,11,true);
                    var defaults=Group(panel,239,173);
                    var d=options.Default;
                    ShieldRow(defaults,"Блокировать рекламу и трекеры",8,(d&Protection.Ads)!=0,()=>edit(o=>o.Default^=Protection.Ads));
                    ShieldRow(defaults,"Скрывать рекламные блоки",48,(d&Protection.Hide)!=0,()=>edit(o=>o.Default^=Protection.Hide));
                    ShieldRow(defaults,"Фильтровать сбор отпечатков",88,(d&Protection.Fingerprints)!=0,()=>edit(o=>o.Default^=Protection.Fingerprints));
                    ShieldRow(defaults,"Запрещать сторонние cookies",128,(d&Protection.Cookies)!=0,()=>edit(o=>o.Default^=Protection.Cookies),!page.CookieUnsupported);
                    ActionAt(panel,"Списки фильтров",14,426,368,41,()=>render(1));
                    Caption(panel,"Своих настроек сайтов · "+options.Sites.Count+"\nИзменения для фоновых страниц полностью вступят в силу при обновлении.",18,475,356,75,Muted);
                }else{
                    Caption(panel,name,17,66,364,42,Mint,11,true);
                    var list=Group(panel,116,407);list.AutoScroll=true;
                    int top=9;
                    foreach(var pair in page.BlockedHosts.OrderByDescending(x=>x.Value)){
                        Caption(list,pair.Key,14,top,268,34,Art.Text,10);
                        Caption(list,pair.Value.ToString(),290,top,49,34,Mint,10,true);top+=36;
                    }
                    if(top==9)Caption(list,"На этой странице блокировок пока нет.",15,12,328,45,Muted,10);
                    Caption(panel,"Список обновится при следующей загрузке страницы.",17,529,363,24,Muted,9);
                }
            }
            root.ResumeLayout(true);
        };
        render(0);
        EventHandler guard=delegate{if(page!=current || page.Traffic.Id!=id)pop.Close();};
        timer.Tick+=guard;
        pop.Closed+=delegate{timer.Tick-=guard;if(!finished)BeginInvoke(new Action(pop.Dispose));};
        return pop;
    }

    async void ClearOrigin(Page page)
    {
        var core=page.CoreWebView2;
        var url=new Uri(core.Source);
        string origin=url.GetLeftPart(UriPartial.Authority);
        if(MessageBox.Show(this,"Удалить cookies домена "+url.IdnHost+" и локальные данные "+origin+"? Может потребоваться повторный вход.",
            "MelanBlock",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        try{
            var cookieManager=core.CookieManager;
            foreach(var cookie in await cookieManager.GetCookiesAsync(""))
                if(String.Equals(cookie.Domain.TrimStart('.'),url.IdnHost,StringComparison.OrdinalIgnoreCase))cookieManager.DeleteCookie(cookie);
            await core.CallDevToolsProtocolMethodAsync("Storage.clearDataForOrigin",
                new JavaScriptSerializer().Serialize(new{origin,storageTypes="local_storage,indexeddb,cache_storage,service_workers,websql,file_systems"}));
            if(!finished && !page.IsDisposed && page.Source.GetLeftPart(UriPartial.Authority)==origin)page.Reload();
        }catch(Exception){if(!finished)MessageBox.Show(this,"Не удалось очистить все данные сайта.","MelanBlock");}
    }
}
