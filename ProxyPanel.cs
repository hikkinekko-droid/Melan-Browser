using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

sealed partial class Orbit
{
    static readonly Color Ink=Color.FromArgb(26,26,32), Card=Color.FromArgb(38,38,47),
        Muted=Color.FromArgb(184,185,203), Soft=Color.FromArgb(55,55,68),
        Mint=Color.FromArgb(124,231,206), Rose=Color.FromArgb(255,156,147);

    sealed class ProxyAction : Button
    {
        public Color Fill;
        bool hot;
        public ProxyAction(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;DoubleBuffered=true;Cursor=Cursors.Hand;}
        protected override void OnMouseEnter(EventArgs e){hot=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hot=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Parent.BackColor);
            Art.Fill(g,!Enabled?Soft:hot?ControlPaint.Light(Fill,.18f):Fill,new Rectangle(0,0,Width-1,Height-1),8);
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,Enabled?ForeColor:Muted,
                TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|
                TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(4,4,Width-8,Height-8));
        }
    }

    static Label Caption(Control parent,string text,int x,int y,int w,int h,Color color,float size=9,bool bold=false)
    {
        var label=new Label{Bounds=new Rectangle(x,y,w,h),AutoEllipsis=true,Text=text,UseMnemonic=false,
            ForeColor=color,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),TextAlign=ContentAlignment.MiddleLeft};
        parent.Controls.Add(label);
        return label;
    }
    static ProxyAction ActionAt(Control parent,string text,int x,int y,int w,int h,Action action,bool selected=false)
    {
        var button=new ProxyAction{Bounds=new Rectangle(x,y,w,h),Text=text,AccessibleName=text,
            Fill=selected?Art.Accent:Soft,ForeColor=selected?Ink:Art.Text,Font=new Font("Segoe UI",9,FontStyle.Bold)};
        parent.Controls.Add(button);
        button.Click+=delegate{action();};return button;
    }
    static Surface Group(Control parent,int y,int height)
    {
        var block=new Surface{Bounds=new Rectangle(14,y,368,height),BackColor=Card};
        using(var path=Art.Box(block.ClientRectangle,13))block.Region=new Region(path);
        parent.Controls.Add(block);
        return block;
    }
    string ProbeLabel()
    {
        if(checking)return "Проверяю внешний IP…";
        if(router.Profile.Policy=="off")return "Прокси отключён для всех сайтов";
        if(!router.Online)return "Сетевой модуль не запущен";
        if(!probeOk.HasValue)return "Внешний IP и страна выхода";
        return (probeOk.Value?"IP проверен":"Ошибка проверки IP")+"  ·  "+probeTime.ToString("HH:mm:ss");
    }
    async void Probe(Label result,Button button)
    {
        if(checking || router.Profile==null || router.Profile.Policy=="off")return;
        var profile=router.Profile;
        string answer=null;
        checking=true;button.Enabled=false;result.Text=ProbeLabel();result.ForeColor=Muted;
        try{
            if(!router.Online)await RepairNetwork();
            answer=await router.CheckProxy();
            if(profile==router.Profile)probeOk=true;
        }catch(Exception){if(profile==router.Profile)probeOk=false;}
        finally{
            checking=false;
            if(!finished && profile==router.Profile){
                probeTime=DateTime.Now;
                RefreshProxy();
                if(!result.IsDisposed){
                    button.Enabled=true;result.Text=answer??"Нет ответа. Проверьте сервер.";
                    result.ForeColor=probeOk==true?Mint:Rose;
                }
            }
        }
    }

    ToolStripDropDown proxyPopup;
    void ProxyMenu()
    {
        if(proxyPopup!=null && proxyPopup.Visible){proxyPopup.Close();return;}
        var popup=CreateProxyPopup();
        popup.Show(toolbar,new Point(proxyBadge.Right,43),ToolStripDropDownDirection.BelowLeft);
    }

    ToolStripDropDown CreateProxyPopup()
    {
        var popup=new ToolStripDropDown{AutoSize=true,Padding=new Padding(1),Margin=Padding.Empty,BackColor=Soft,
            Renderer=new ToolStripSystemRenderer()};
        var tab=current;var site=ActiveHost;
        Action rebuild=null;
        var panel=BuildProxyPanel(()=>popup.Close(),()=>rebuild());
        proxyPopup=popup;
        popup.Closing+=(s,e)=>{
            if((e.CloseReason==ToolStripDropDownCloseReason.AppClicked || e.CloseReason==ToolStripDropDownCloseReason.ItemClicked ||
                e.CloseReason==ToolStripDropDownCloseReason.AppFocusChange && Control.MouseButtons!=MouseButtons.None)
                && popup.Bounds.Contains(Cursor.Position))e.Cancel=true;
        };
        WatchPopup(popup);
        var item=new ToolStripControlHost(panel){AutoSize=false,Size=panel.Size,Padding=Padding.Empty,Margin=Padding.Empty};
        popup.Items.Add(item);
        rebuild=()=>{
            if(finished || !popup.Visible || tab!=current || site!=ActiveHost)return;
            var old=panel;
            panel=BuildProxyPanel(()=>popup.Close(),rebuild);
            popup.SuspendLayout();
            popup.Items.Remove(item);
            item.Dispose();
            item=new ToolStripControlHost(panel){AutoSize=false,Size=panel.Size,Padding=Padding.Empty,Margin=Padding.Empty};
            popup.Items.Add(item);
            popup.ResumeLayout(true);
            if(!old.IsDisposed)old.Dispose();
        };
        EventHandler guard=delegate{
            if(tab!=current || site!=ActiveHost)popup.Close();
        };
        timer.Tick+=guard;
        popup.Closed+=delegate{
            if(proxyPopup==popup)proxyPopup=null;
            timer.Tick-=guard;
            if(!finished)BeginInvoke(new Action(popup.Dispose));
        };
        return popup;
    }

    Surface BuildProxyPanel(Action close,Action rebuild)
    {
        var p=router.Profile;
        var page=current;
        var hostName=ActiveHost;
        var hasSite=hostName!="";
        var stats=hasSite?page.Traffic:null;
        var nav=hasSite?stats.Id:0;
        bool routed=hasSite && router.UsesProxy(hostName);
        var root=new Surface{Size=new Size(396,p==null?207:hasSite?492:278),BackColor=Ink,ForeColor=Art.Text};
        var main=new Surface{Dock=DockStyle.Fill,BackColor=Ink};
        root.Controls.Add(main);
        Action<Action> go=action=>{
            close();
            if(!finished && page==current && (!hasSite || ActiveHost==hostName))action();
        };
        Action<Action> change=action=>{
            if(finished || current!=page || ActiveHost!=hostName){close();return;}
            action();
            if(!finished)BeginInvoke(rebuild);
        };
        Caption(main,"Прокси Melan",20,10,174,32,Art.Text,14,true);
        if(p==null){
            Caption(main,"Добавьте сервер HTTP, HTTPS, SOCKS5, SSH или VLESS. Данные сохранятся на этом компьютере.",21,46,360,48,Muted,10);
            Caption(main,hasSite?hostName:"После настройки выберите сайты в этом меню.",21,99,357,29,Art.Text,10,true);
            ActionAt(main,hasSite?"Подключить для этого сайта":"Добавить сервер",18,145,360,42,()=>go(()=>NetworkSettings(hasSite)),true);
            return root;
        }
        Caption(main,p.Protocol,193,14,94,28,Art.Accent,10,true);
        var status=Caption(main,ProbeLabel(),21,38,243,34,
            checking || !probeOk.HasValue?Muted:probeOk.Value?Mint:Rose);
        ProxyAction probe=null;
        probe=ActionAt(main,"Проверить IP",266,17,112,37,()=>Probe(status,probe));
        probe.Enabled=p.Policy!="off" && !checking;
        if(checking){
            var poll=new Timer{Interval=300};
            poll.Tick+=delegate{
                if(checking)return;
                poll.Stop();status.Text=ProbeLabel();probe.Enabled=p.Policy!="off";
            };
            root.Disposed+=delegate{poll.Dispose();};poll.Start();
        }
        int y=76;
        if(hasSite){
            var site=Group(main,y,114);
            site.Paint+=(s,e)=>{if(!page.IsDisposed)DrawSiteIcon(e.Graphics,page,23,23);};
            bool custom=p.Sites.Choices.ContainsKey(hostName);
            Caption(site,hostName,40,9,custom?218:310,27,Art.Text,10,true);
            if(custom)ActionAt(site,"Сбросить",264,8,92,28,()=>change(()=>SetSite(hostName,null)));
            ActionAt(site,"Напрямую",12,43,169,36,()=>change(()=>SetSite(hostName,false)),!routed);
            ActionAt(site,"Через прокси",187,43,169,36,()=>change(()=>SetSite(hostName,true)),routed);
            bool received=routed && RecentReply(hostName) && page.Ready;
            var info=!routed && (stats.NavigationFailed || stats.Status==403 || stats.Status==451)?"Сайт не открылся. Попробуйте через прокси.":
                stats.NavigationFailed?"Ошибка загрузки сайта":
                stats.Status>=400?"Сайт ответил HTTP "+stats.Status:
                p.Policy!="auto"?"Выбор для сайта включит режим «По правилам»":
                !routed?"Сайт открывается без прокси":!router.Online?"Прокси недоступен":
                received?"Данные через прокси  ·  "+router.LastReply(hostName).ToLocalTime().ToString("HH:mm:ss"):"Для сайта выбран прокси";
            Caption(site,info,14,82,342,23,stats.NavigationFailed || stats.Status>=400?Rose:received?Mint:Muted);
            y+=124;
            var resources=Group(main,y,80);
            var suggestions=stats.Suggestions(p).ToList();
            int errors=stats.Resources.Values.Count(r=>r.Failed);
            var first=suggestions.FirstOrDefault();
            var title=first==null?"Домены страницы":first.Failed?"Проблемы с загрузкой":"Можно добавить в прокси";
            Caption(resources,title,14,7,233,24,first==null?Art.Text:first.Failed?Rose:Art.Accent,10,true);
            string note=first!=null?first.Host+(suggestions.Count>1?"  +"+(suggestions.Count-1):"")+"\n"+first.Reason:
                stats.Resources.Count==0?"Других доменов пока нет":
                errors>0?"С ошибками или без ответа · "+errors:
                !routed?"Включите прокси для подсказок":
                stats.Resources.Values.All(r=>p.Routed(r.Host))?"Все домены уже через прокси.\nМожно проверить IP и страну.":"Нет новых рекомендаций";
            Caption(resources,note,14,30,228,42,Muted);
            var show=ActionAt(resources,first==null?"Список  ›":"Выбрать  ›",246,21,110,38,
                ()=>ShowResources(root,main,page,p,go),first!=null);
            show.Enabled=stats.Resources.Count>0;
            y+=90;
        }
        var policy=Group(main,y,113);
        Caption(policy,"Режим для браузера",14,7,338,28,Art.Text,10,true);
        ActionAt(policy,"По правилам",12,40,130,36,()=>change(()=>SetPolicy("auto")),p.Policy=="auto");
        ActionAt(policy,"Все сайты",148,40,107,36,()=>change(()=>SetPolicy("all")),p.Policy=="all");
        ActionAt(policy,"Выкл.",261,40,95,36,()=>change(()=>SetPolicy("off")),p.Policy=="off");
        Caption(policy,p.Policy=="off"?"Сохранённые правила временно отключены":
            p.Policy=="all"?"Прокси действует даже для исключений":
            p.Sites.Mode==1?"По умолчанию сайты открываются напрямую":"По умолчанию сайты идут через прокси",
            14,79,343,25,Muted);
        y+=126;
        ActionAt(main,"Сервер",14,y,113,36,()=>go(()=>NetworkSettings()));
        ActionAt(main,"Правила сайтов",133,y,144,36,()=>go(EditSites));
        ActionAt(main,"Забыть",283,y,99,36,()=>go(ForgetNetwork)).ForeColor=Rose;
        Caption(main,"Проверка IP отправит запрос к Cloudflare без cookies.",18,y+40,360,22,Muted,8.5f);
        return root;
    }

    void ShowResources(Surface root,Surface main,Page page,NetworkProfile p,Action<Action> go)
    {
        var stats=page.Traffic;
        var nav=stats.Id;
        var choices=new HashSet<string>();
        var suggestions=stats.Suggestions(p).ToList();
        var panel=new Surface{Dock=DockStyle.Fill,BackColor=Ink};
        root.Controls.Add(panel);panel.BringToFront();main.Visible=false;
        ActionAt(panel,"‹  Назад",14,14,88,34,()=>{main.Visible=true;panel.Dispose();});
        Caption(panel,"Домены страницы",115,10,263,40,Art.Text,13,true);
        Caption(panel,suggestions.Count>0?"Сначала показаны ошибки и прямые запросы данных или скриптов. Проверьте домены перед добавлением.":
            p.Routed(stats.Host)?"Показаны запросы этой вкладки. Если всё уже идёт через прокси, проверьте сервер и его регион.":
            "Чтобы добавить домены, сначала включите прокси для текущего сайта.",17,54,362,49,Muted);
        var list=new Surface{Bounds=new Rectangle(14,111,368,265),AutoScroll=true,BackColor=Card};
        panel.Controls.Add(list);
        var submit=ActionAt(panel,"Добавить и обновить",14,436,368,40,
            ()=>go(()=>AddResources(page,nav,choices)),true);
        Action update=()=>{
            submit.Enabled=choices.Count>0;
            submit.Text=choices.Count==0?"Выберите домены":"Добавить и обновить  ·  "+choices.Count;
        };
        int top=2;
        foreach(var r in suggestions.Concat(stats.Resources.Values.Except(suggestions).OrderByDescending(t=>t.Failed).ThenBy(t=>t.Host))){
            var row=new Surface{Bounds=new Rectangle(3,top,341,54),BackColor=Card};
            list.Controls.Add(row);top+=55;
            bool can=p.Routed(stats.Host) && r.CanAdd(p);
            string route=p.Routed(r.Host)?"Прокси":can?"Напрямую":"Исключение";
            if(!p.Routed(stats.Host) && !p.Routed(r.Host))route="Напрямую";
            if(can){
                var box=new CheckBox{Bounds=new Rectangle(12,5,320,25),Text=r.Host,AutoEllipsis=true,
                    Cursor=Cursors.Hand,UseMnemonic=false,ForeColor=Art.Text,Font=new Font("Segoe UI",10,FontStyle.Bold)};
                row.Controls.Add(box);
                box.CheckedChanged+=delegate{if(box.Checked)choices.Add(r.Host);else choices.Remove(r.Host);update();};
                box.Checked=r.Failed;
            }else Caption(row,r.Host,26,4,306,25,Art.Text,10,true);
            Caption(row,route+"   ·   "+r.Reason,26,27,310,21,r.Failed?Rose:suggestions.Contains(r)?Art.Accent:Muted);
        }
        Caption(panel,"Правила распространяются на поддомены во всех вкладках. Сбросить их можно в настройках Melan.",17,381,365,48,Muted);
        update();
    }
}
