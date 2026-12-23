using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed partial class Orbit
{
    const int Rail=44;
    int Drawer=318;
    public sealed class TabGroup
    {
        public string Id=Guid.NewGuid().ToString("N");
        public string Name;
        public int Hue;
        public bool Folded;
    }
    static readonly Color[] tones={Color.FromArgb(172,187,255),Color.FromArgb(115,223,191),Color.FromArgb(255,175,134),Color.FromArgb(246,149,197),Color.FromArgb(200,158,255),Color.FromArgb(249,215,119)};
    readonly List<object> tabRows=new List<object>();
    TabGroup overGroup;
    Color Tone(TabGroup group){return tones[Math.Max(0,group.Hue%tones.Length)];}
    void GroupPage(Page page,TabGroup group)
    {
        if(!pages.Contains(page)||page.Group==group)return;
        StopMotion();
        var old=page.Group;
        int pos=pages.IndexOf(page);
        pages.Remove(page);
        int after=pages.FindLastIndex(p=>p.Group==(group??old));
        if(after<0 && old!=null)after=pages.FindLastIndex(p=>p.Group==old);
        if(after>=0)pos=after+1;
        page.Group=group;
        if(group!=null)group.Folded=false;
        pages.Insert(pos,page);Hover(-1);FitTabs();
    }
    void EditGroup(TabGroup group,Page create)
    {
        bool fresh=group==null;
        var item=group??new TabGroup{Hue=tabRows.OfType<TabGroup>().Count()%tones.Length};
        using(var dialog=new Form{Text=fresh?"Новая группа вкладок":"Группа вкладок",Font=Font,BackColor=Color.FromArgb(26,28,41),
            ForeColor=Art.Text,ClientSize=new Size(362,165),FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,
            ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false}){
            dialog.HandleCreated+=delegate{int dark=1;DwmSetWindowAttribute(dialog.Handle,20,ref dark,4);};
            var input=new TextBox{Text=item.Name??"Новая группа",MaxLength=44,Bounds=new Rectangle(19,18,324,26),
                BackColor=Art.Chrome,ForeColor=Art.Text,BorderStyle=BorderStyle.FixedSingle,AccessibleName="Название группы"};
            dialog.Controls.Add(input);int hue=item.Hue;
            var palette=new List<Button>();
            string[] names={"Голубой","Мятный","Персиковый","Розовый","Сиреневый","Жёлтый"};
            for(int j=0;j<tones.Length;j++){
                int k=j;
                var b=new Button{Bounds=new Rectangle(20+55*j,59,46,29),FlatStyle=FlatStyle.Flat,BackColor=tones[j],
                    AccessibleName=names[j],ForeColor=Art.Field,Text=hue==j?"✓":""};
                b.FlatAppearance.BorderSize=0;
                b.Click+=delegate{hue=k;foreach(var swatch in palette)swatch.Text=swatch==b?"✓":"";};
                palette.Add(b);dialog.Controls.Add(b);
            }
            var ok=new Button{Text=fresh?"Создать":"Сохранить",Bounds=new Rectangle(219,110,123,36),DialogResult=DialogResult.OK,FlatStyle=FlatStyle.Flat,BackColor=Art.Accent,ForeColor=Art.Field};
            var cancel=new Button{Text="Отмена",Bounds=new Rectangle(109,110,100,36),DialogResult=DialogResult.Cancel,FlatStyle=FlatStyle.Flat};
            ok.FlatAppearance.BorderSize=cancel.FlatAppearance.BorderSize=0;
            dialog.Controls.AddRange(new Control[]{ok,cancel});dialog.AcceptButton=ok;dialog.CancelButton=cancel;
            input.TextChanged+=delegate{ok.Enabled=input.Text.Trim().Length>0;};
            input.SelectAll();
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            item.Name=input.Text.Trim();item.Hue=hue;
            if(fresh)GroupPage(create,item);else strip.Invalidate();
        }
    }
    void GroupActions(ToolStripItemCollection items,Page page)
    {
        items.Add("Создать группу вкладок…",null,delegate{EditGroup(null,page);});
        foreach(var g in tabRows.OfType<TabGroup>().Where(g=>g!=page.Group)){
            var target=g;
            items.Add("●  Добавить в «"+g.Name.Replace("&","&&")+"»",null,delegate{GroupPage(page,target);}).ForeColor=Tone(g);
        }
        if(page.Group!=null)items.Add("Убрать из группы",null,delegate{GroupPage(page,null);});
    }
    void GroupMenu(Page page){
        if(page==null)return;
        var m=Popup();GroupActions(m.Items,page);m.Show(toolbar,new Point(toolbar.Width-8,40),ToolStripDropDownDirection.BelowLeft);
    }
    void ToggleGroup(TabGroup group){
        StopMotion();group.Folded=!group.Folded;Hover(-1);FitTabs();
    }
    void DrawGroup(Graphics g,TabGroup group,int j,int width)
    {
        int x=side?0:j*Slot,y=side?j*Slot:0;
        int span=side?drawerWidth:width;
        var color=Tone(group);
        bool compact=side&&drawerWidth<110;
        int number=pages.Count(p=>p.Group==group);
        bool picked=group.Folded&&current!=null&&current.Group==group;
        Art.Fill(g,Color.FromArgb(picked?60:group==overGroup?45:24,color),new Rectangle(x+5,y+5,span-10,30),9);
        const TextFormatFlags flags=TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine;
        if(compact){
            TextRenderer.DrawText(g,System.Globalization.StringInfo.GetNextTextElement(group.Name).ToUpperInvariant(),Font,new Rectangle(x+5,y+4,span-10,32),color,flags|TextFormatFlags.HorizontalCenter);
        }else{
            using(var pen=new Pen(color,1.6f)){
                int a=x+19,b=y+20;
                g.DrawLines(pen,group.Folded?new[]{new Point(a-2,b-4),new Point(a+2,b),new Point(a-2,b+4)}:
                    new[]{new Point(a-4,b-2),new Point(a,b+2),new Point(a+4,b-2)});
            }
            TextRenderer.DrawText(g,group.Name,Font,new Rectangle(x+31,y,span-80,40),color,flags);
            TextRenderer.DrawText(g,number.ToString(),domainFont,new Rectangle(x+span-45,y,29,40),color,flags|TextFormatFlags.Right);
        }
    }
    readonly Timer drawerTimer=new Timer();
    readonly Font domainFont=new Font("Segoe UI",8);
    int drawerWidth=Rail;
    bool expand, overClose;
    Page pressedClose;

    void InitTabs()
    {
        // Keep the WebView at the same size while the strip slides over it.
        strip.BringToFront();
        strip.Paint+=DrawTabs;
        strip.MouseDown+=TabMouseDown;
        strip.MouseUp+=TabMouseUp;
        strip.MouseMove+=(s,e)=>TrackPointer(e.Location);
        strip.MouseLeave+=delegate{overGroup=null;Hover(-1);tips.SetToolTip(strip,null);strip.Invalidate();};
        foreach(Control control in new Control[]{strip,add})
        {
            control.MouseEnter+=delegate{RequestDrawer(true);};
            control.MouseLeave+=delegate{
                if(!strip.ClientRectangle.Contains(strip.PointToClient(Cursor.Position)))RequestDrawer(false);
            };
        }
        drawerTimer.Tick+=delegate{
            if(dragging){drawerTimer.Stop();return;}
            bool inside=strip.ClientRectangle.Contains(strip.PointToClient(Cursor.Position));
            if(inside!=expand){RequestDrawer(inside);return;}
            StepDrawer();
        };
        Deactivate+=delegate{if(side && !finished && !showingPreview)ResetDrawer();};
    }

    void RequestDrawer(bool open)
    {
        if(!side || finished || dragging || (expand==open && (drawerTimer.Enabled || drawerWidth==(open?Drawer:Rail))))return;
        expand=open;
        drawerTimer.Stop();
        if(drawerWidth==(open?Drawer:Rail))return;
        drawerTimer.Interval=open?90:160;
        drawerTimer.Start();
    }

    void StepDrawer()
    {
        int target=expand?Drawer:Rail;
        int delta=target-drawerWidth;
        int step=preferences.SimpleEffects?Math.Abs(delta):Math.Min(Math.Abs(delta),Math.Max(12,Math.Abs(delta)*2/5));
        SetDrawerWidth(drawerWidth+Math.Sign(delta)*step);
        if(drawerWidth==target)drawerTimer.Stop();
        else drawerTimer.Interval=15;
    }

    void SetDrawerWidth(int width)
    {
        drawerWidth=width;
        strip.SetBounds(rightRail?ClientSize.Width-width:0,strip.Top,width,strip.Height);
        add.Width=width==Rail?32:Drawer-12;
        add.Left=rightRail?width-add.Width-6:6;
        add.Text=width==Rail?"":"Новая вкладка";
        strip.Invalidate();
    }

    void ResetDrawer()
    {
        if(dragged!=null)CancelDrag();
        StopMotion();
        drawerTimer.Stop();expand=false;pressedClose=null;Hover(-1);
        if(drawerWidth!=Rail)SetDrawerWidth(Rail);
    }

    int Slot {get{return side?40:Math.Max(136,Math.Min(218,(strip.Width-48)/Math.Max(1,tabRows.Count)));}}
    int Capacity {get{return Math.Max(1,((side?strip.Height:strip.Width)-48)/Slot);}}
    int VisibleTabs {get{return Math.Min(Capacity,tabRows.Count-first);}}

    void FitTabs()
    {
        tabRows.Clear();TabGroup previous=null;
        foreach(var p in pages){
            if(p.Group!=null && p.Group!=previous)tabRows.Add(p.Group);
            if(p.Group==null||!p.Group.Folded)tabRows.Add(p);
            previous=p.Group;
        }
        int selected=tabRows.IndexOf(current);
        if(selected<0 && current!=null)selected=tabRows.IndexOf(current.Group);
        first=Math.Max(0,Math.Min(first,tabRows.Count-Capacity));
        if(selected>=0){
            int header=current.Group==null?selected:tabRows.IndexOf(current.Group);
            first=Math.Max(selected-Capacity+1,Math.Min(first,header));
        }
        int end=VisibleTabs*Slot;
        add.IconRight=rightRail;
        add.Location=side?new Point(rightRail?drawerWidth-add.Width-6:6,end+8):new Point(end+8,4);
        strip.Invalidate();
    }

    int TabAt(Point point)
    {
        return pages.IndexOf(RowAt(point) as Page);
    }
    object RowAt(Point point)
    {
        if(!strip.ClientRectangle.Contains(point))return null;
        int pos=(side?point.Y:point.X)/Slot;
        return pos>=0 && pos<VisibleTabs?tabRows[first+pos]:null;
    }

    Rectangle CloseArea(int i)
    {
        if(i<0||i>=pages.Count)return Rectangle.Empty;
        i=tabRows.IndexOf(pages[i]);
        if(i<first || i>=first+VisibleTabs || (side && drawerWidth!=Drawer))return Rectangle.Empty;
        int offset=(i-first)*Slot;
        return side?new Rectangle(rightRail?11:Drawer-35,offset+8,24,24):new Rectangle(offset+Slot-32,8,24,24);
    }

    void TrackPointer(Point point)
    {
        if(dragging)return;
        var header=RowAt(point) as TabGroup;
        if(header!=overGroup){overGroup=header;strip.Invalidate();}
        int i=TabAt(point);
        Hover(i,CloseArea(i).Contains(point));
        if(header!=null && side && drawerWidth==Rail)tips.SetToolTip(strip,header.Name);
    }

    void Hover(int i,bool close=false)
    {
        if(i==hover && overClose==close)return;
        hover=i;overClose=close;
          tips.SetToolTip(strip,close?"Закрыть вкладку":null);
          ShowMini(i);
        strip.Invalidate();
    }

    void TabMouseDown(object sender,MouseEventArgs e)
    {
        HideMini();
        pressedClose=null;
        var head=RowAt(e.Location) as TabGroup;
        if(head!=null){
            if(e.Button==MouseButtons.Left)ToggleGroup(head);
            if(e.Button==MouseButtons.Right){
                var m=Popup();
                m.Items.Add("Название и цвет…",null,delegate{EditGroup(head,null);});
                m.Items.Add("Новая вкладка в группе",null,delegate{
                    Open(null,null,-1,head);
                });
                m.Items.Add(head.Folded?"Развернуть":"Свернуть",null,delegate{ToggleGroup(head);});
                m.Items.Add("Разгруппировать",null,delegate{foreach(var p in pages)if(p.Group==head)p.Group=null;FitTabs();});
                CollapseAfterMenu(m);m.Show(strip,e.Location);
            }
            return;
        }
        int i=TabAt(e.Location);
        if(i<0)return;
        var page=pages[i];
        if(e.Button==MouseButtons.Right){
            var menu=Popup();
            menu.Items.Add("Новая вкладка рядом",null,delegate{Open(null,page);});
            if(page.CoreWebView2!=null && WebLink(page.LastUrl)){
                menu.Items.Add("Громкость вкладки    "+page.Volume+" %",null,delegate{VolumePanel(page);});
                menu.Items.Add("Картинка в картинке",null,delegate{SelectPage(page);VideoWindow(page);});
            }
            if(InPair(page))menu.Items.Add("Завершить разделение",null,delegate{StopSplit();});
            else if(page!=current)menu.Items.Add("Открыть рядом с текущей",null,delegate{SplitWith(page);});
            PairSubmenu(menu,page);
            menu.Items.Add("Перенести в отдельное окно",null,delegate{NewWindow(page);});
            GroupActions(menu.Items,page);
            menu.Items.Add("Сохранить в подборку ссылок",null,delegate{OpenGroups(page);});
            menu.Items.Add("Закрыть вкладку",null,delegate{ClosePage(page);});
            menu.Items.Add(new ToolStripSeparator());
            AddPlacements(menu);
            CollapseAfterMenu(menu);menu.Show(strip,e.Location);return;
        }
        if(e.Button==MouseButtons.Middle)ClosePage(page);
        else if(e.Button==MouseButtons.Left)
        {
            if(CloseArea(i).Contains(e.Location))pressedClose=page;
            else {SelectPage(page);BeginDrag(page,e.Location);}
        }
    }

    void TabMouseUp(object sender,MouseEventArgs e)
    {
        if(e.Button==MouseButtons.Left && dragged!=null)EndDrag(e.Location);
        if(finished)return;
        var target=pressedClose;pressedClose=null;
        int i=TabAt(e.Location);
        if(e.Button==MouseButtons.Left && i>=0 && target==pages[i] && CloseArea(i).Contains(e.Location))
        {
            ClosePage(target);
            if(!finished)TrackPointer(e.Location);
        }
    }

    void DrawTabs(object sender,PaintEventArgs e)
    {
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        int w=Slot;
        int width=side?(drawerWidth>Rail?Drawer:Rail):w;
        const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|
            TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
        var lifted=dragging?dragged:landing;
        int top=lifted==null?-1:tabRows.IndexOf(lifted)-first;
        int count=VisibleTabs;
        long now=motionClock.ElapsedMilliseconds;
        for(int k=0;k<count;k++){
            var member=tabRows[first+k] as Page;
            if(member==null || member.Group==null)continue;
            using(var brush=new SolidBrush(Tone(member.Group)))g.FillRectangle(brush,side?
                new Rectangle(rightRail?drawerWidth-3:0,k*w,3,40):new Rectangle(k*w,placement==Placement.Bottom?0:37,w,3));
        }
        for(int pass=0;pass<=count;pass++)
        {
            int j=pass==count?top:pass;
            if(j<0 || j>=count || (pass<count && j==top))continue;
            object row=tabRows[first+j];
            if(row is TabGroup){DrawGroup(g,(TabGroup)row,j,width);continue;}
            var p=(Page)row;int i=pages.IndexOf(p);bool active=p==current;
            int delta=VisualOffset(p,j*w,now);
            int x=side?(rightRail?drawerWidth-width:0):j*w+delta,y=side?j*w+delta:0;
            int iconX=rightRail?drawerWidth-22:x+22;
            if(j==top){
                Art.Fill(g,Color.FromArgb(78,0,0,0),new Rectangle(x+3,y+4,width-6,36),9);
                Art.Fill(g,Color.FromArgb(88,87,98),new Rectangle(x+3,y+2,width-6,35),8);
            }
            else if(active||hover==i||InPair(p))
                Art.Fill(g,active?Art.Active:Color.FromArgb(66,66,72),new Rectangle(x+4,y+3,width-8,34),8);
            if(p.Group==null && active) Art.Fill(g,Art.Accent,side?new Rectangle(rightRail?drawerWidth-3:0,y+11,3,18):new Rectangle(x+16,placement==Placement.Bottom?0:37,w-32,3),1);
            DrawSiteIcon(g,p,iconX,y+20);
            if(!side || width>Rail)
            {
                string domain=side && p.Group==null && !p.AtHome && p.Source!=null?p.Source.Host:"";
                bool detail=domain.Length>0;
                TextRenderer.DrawText(g,p.Title,Font,new Rectangle(x+37,y+(detail?2:0),width-76,detail?19:39),
                    active?Color.White:Color.Gainsboro,flags);
                if(detail)TextRenderer.DrawText(g,domain,domainFont,new Rectangle(x+38,y+20,width-77,16),
                    Color.FromArgb(191,191,205),flags);
                var close=CloseArea(i);
                if(!close.IsEmpty && (active||hover==i||!side))
                {
                    close.Offset(side?0:delta,side?delta:0);
                    bool hot=hover==i && overClose;
                    if(hot)Art.Fill(g,Color.FromArgb(120,83,95),close,6);
                    Art.Icon(g,"close",close.X+12,close.Y+12,hot?Color.White:Color.LightGray);
                }
            }
        }
        if(side)g.DrawLine(Pens.DimGray,10,VisibleTabs*w+3,drawerWidth-10,VisibleTabs*w+3);
    }

    // WebView2 child HWNDs handle mouse input outside the WinForms menu loop.
    // Use parent notifications and check mouse presses only while a popup is open.
    ToolStripDropDown openPopup;
    readonly Timer popupTimer=new Timer{Interval=16};
    MouseButtons previousButtons;
    static bool PopupContains(ToolStripDropDown menu,Point screen){
        if(menu==null || menu.IsDisposed || !menu.Visible)return false;
        if(menu.Bounds.Contains(screen))return true;
        foreach(ToolStripItem item in menu.Items){
            var branch=item as ToolStripDropDownItem;
            if(branch!=null && branch.HasDropDownItems && PopupContains(branch.DropDown,screen))return true;
        }
        return false;
    }
    void CollapseAfterMenu(ContextMenuStrip menu){
        menu.Closed+=delegate{
            if(!finished && side && !dragging){
                ResetDrawer();
            }
        };
    }
    void DismissPopup(){
        var m=openPopup;
        if(m!=null && !m.IsDisposed && m.Visible)m.Close(ToolStripDropDownCloseReason.AppClicked);
    }
    void OutsidePress(Point screen){
        if(openPopup!=null && !PopupContains(openPopup,screen))DismissPopup();
    }
    void DismissOnWebFocus(Page page){
        if(openPopup!=null && page.Visible && MouseButtons!=MouseButtons.None)OutsidePress(Cursor.Position);
    }
    protected override void WndProc(ref Message m){
        const int ParentNotify=0x0210;
        if(m.Msg==ParentNotify && openPopup!=null){
            int kind=(int)(m.WParam.ToInt64()&0xffff);
            if(kind==0x0201 || kind==0x0204 || kind==0x0207 || kind==0x0246){
                long xy=m.LParam.ToInt64();
                OutsidePress(PointToScreen(new Point((short)xy,(short)(xy>>16))));
            }
        }
        base.WndProc(ref m);
    }
    void InitMenuDismissal(){
        popupTimer.Tick+=delegate{
            var down=Control.MouseButtons;
            var pressed=down & ~previousButtons;
            previousButtons=down;
            if(pressed!=MouseButtons.None)OutsidePress(Cursor.Position);
        };
        Deactivate+=delegate{
            if(openPopup!=null && !finished)BeginInvoke(new Action(()=>{
                if(!finished && !ContainsFocus && openPopup!=null && !openPopup.ContainsFocus)openPopup.Close();
            }));
        };
        FormClosing+=delegate{DismissPopup();};
        Disposed+=delegate{popupTimer.Dispose();};
    }
    void WatchPopup(ToolStripDropDown menu){
        menu.Opened+=delegate{
            if(openPopup!=menu)DismissPopup();
            openPopup=menu;previousButtons=Control.MouseButtons;popupTimer.Start();
        };
        EventHandler stop=delegate{
            if(openPopup!=menu)return;
            openPopup=null;popupTimer.Stop();
        };
        menu.Closed+=delegate{stop(null,EventArgs.Empty);};
        menu.Disposed+=stop;
    }
    ContextMenuStrip Popup()
    {
        var menu=new ContextMenuStrip {Renderer=new MenuStyle(),BackColor=Art.Chrome,ForeColor=Art.Text,Font=Font};
        WatchPopup(menu);
        menu.Closed+=delegate{if(!finished)BeginInvoke(new Action(menu.Dispose));};
        return menu;
    }

    void TabList()
    {
        var menu=Popup();
        foreach(var page in pages)
        {
            var p=page;string name=p.Title.Length>55?p.Title.Substring(0,55)+"…":p.Title;
            var item=(ToolStripMenuItem)menu.Items.Add(name.Replace("&","&&"),null,delegate{SelectPage(p);});
            if(p.Image!=null){
                var icon=new Bitmap(p.Image);
                item.Image=icon;
                menu.Disposed+=delegate{icon.Dispose();};
            }
            item.Checked=p==current;
        }
        menu.Show(toolbar,38,39);
    }

    void AddPlacements(ContextMenuStrip menu)
    {
        string[] labels={"Вкладки слева","Вкладки справа","Вкладки сверху","Вкладки снизу"};
        foreach(Placement value in Enum.GetValues(typeof(Placement)))
        {
            var item=(ToolStripMenuItem)menu.Items.Add(labels[(int)value],null,delegate{SetPlacement(value);});
            item.Checked=value==placement;
        }
    }

    void PlacementMenu()
    {
        var menu=Popup();
        AddPlacements(menu);
        menu.Show(toolbar,6,40);
    }

    void ShortcutHelp(){
        var popup=new ToolStripDropDown{BackColor=Art.Chrome,Padding=Padding.Empty};
        WatchPopup(popup);
        var panel=new Surface{Size=new Size(448,Math.Min(ClientSize.Height-65,580)),BackColor=Art.Field,AutoScroll=true};
        Caption(panel,"Горячие клавиши",18,6,350,42,Art.Text,14,true);
        int y=50;
        foreach(var line in new[]{
            "Диспетчер вкладок|Shift + Esc","Блокнот|Ctrl + Shift + Y","Картинка в картинке|Alt + P",
            "Новая вкладка|Ctrl + T","Вернуть закрытую|Ctrl + Shift + T","Закрыть вкладку|Ctrl + W / Ctrl + F4",
            "Сменить вкладку|Ctrl + Tab / Ctrl + Shift + Tab","Перейти по номеру|Ctrl + 1 … 8","Последняя вкладка|Ctrl + 9",
            "Переместить вкладку|Ctrl + Shift + PgUp / PgDn","Все вкладки|Ctrl + Shift + A","Положение вкладок|Ctrl + Shift + S",
            "Разделить или объединить|Ctrl + Shift + 2","Новое окно|Ctrl + N","Закрыть окно|Ctrl + Shift + W",
            "История|Ctrl + H","Загрузки|Ctrl + J","Адресная строка|Ctrl + L / Alt + D / F6",
            "Адрес в новой вкладке|Alt + Enter","Назад и вперёд|Alt + ← / →","Домой|Alt + Home",
            "Обновить|Ctrl + R / F5","Обновить без кэша|Ctrl + Shift + R / Ctrl + F5",
            "Масштаб|Ctrl + плюс / минус / 0","Полный экран|F11","Печать|Ctrl + P","Сохранить страницу|Ctrl + S",
            "Добавить в подборку|Ctrl + D","Подборки ссылок|Ctrl + Shift + B","Группы вкладок|Ctrl + Shift + D",
            "Вставить пароль|Ctrl + Shift + L","Настройки|Ctrl + ,","Очистка данных|Ctrl + Shift + Delete",
            "Меню|Alt + F","Инструменты разработчика|F12 / Ctrl + Shift + I","Горячие клавиши|F1"}){
            var pair=line.Split('|');
            Caption(panel,pair[0],18,y,204,31,Art.Text,9);
            Caption(panel,pair[1],224,y,199,31,Art.Accent,9,true);y+=32;
        }
        popup.Items.Add(new ToolStripControlHost(panel){AutoSize=false,Size=panel.Size,Padding=Padding.Empty,Margin=Padding.Empty});
        popup.Closed+=delegate{if(!finished)BeginInvoke(new Action(popup.Dispose));};
        popup.Show(toolbar,new Point(toolbar.Width-8,43),ToolStripDropDownDirection.BelowLeft);
    }
    void MainMenu()
    {
        var menu=Popup();
        if(readyVersion!=null)menu.Items.Add("Обновить Melan до "+readyVersion,null,delegate{InstallRelease();});
        menu.Items.Add("Новая вкладка     Ctrl+T",null,delegate{Open(null);});
        menu.Items.Add("Новое окно     Ctrl+N",null,delegate{NewWindow(null);});
        menu.Items.Add("Вернуть закрытую вкладку     Ctrl+Shift+T",null,delegate{RestoreClosed();}).Enabled=closedTabs.Count>0;
        menu.Items.Add("История     Ctrl+H",null,delegate{ShowHistory();});
        menu.Items.Add("Загрузки     Ctrl+J",null,delegate{ShowDownloads();});
        menu.Items.Add("Диспетчер вкладок     Shift+Esc",null,delegate{TaskPanel();});
        menu.Items.Add("Блокнот     Ctrl+Shift+Y",null,delegate{Notebook();});
        if(WebLink(current.LastUrl)){
            menu.Items.Add("Картинка в картинке     Alt+P",null,delegate{VideoWindow(current);});
            menu.Items.Add("Громкость вкладки     "+current.Volume+" %",null,delegate{VolumePanel(current);});
        }
        if(splitLeft!=null)menu.Items.Add("Завершить разделение     Ctrl+Shift+2",null,delegate{StopSplit();});
        PairSubmenu(menu,current);
        menu.Items.Add("Группы вкладок     Ctrl+Shift+D",null,delegate{GroupMenu(current);});
        menu.Items.Add("Подборки ссылок     Ctrl+Shift+B",null,delegate{OpenGroups(null);});
        menu.Items.Add("Полный экран     F11",null,delegate{ToggleScreen();});
        menu.Items.Add("Пароли",null,delegate{ShowCenter(AccountPage);});
        menu.Items.Add("Закрыть вкладку     Ctrl+W",null,delegate{ClosePage(current);});
        menu.Items.Add(new ToolStripSeparator());
        AddPlacements(menu);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Масштаб   "+Math.Round(current.ZoomFactor*100)+" %    ·    Сбросить",null,delegate{current.ZoomFactor=1;});
        menu.Items.Add("Увеличить",null,delegate{current.ZoomFactor=Math.Min(5,current.ZoomFactor+0.1);});
        menu.Items.Add("Уменьшить",null,delegate{current.ZoomFactor=Math.Max(0.25,current.ZoomFactor-0.1);});
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Настройки     Ctrl+,",null,delegate{ShowCenter(SettingsPage);});
        menu.Items.Add("Горячие клавиши     F1",null,delegate{ShortcutHelp();});
        if(MediaOrigin(current.CoreWebView2.Source)!=null)
            menu.Items.Add("Камера и микрофон сайта…",null,delegate{MediaMenu();});
        menu.Items.Add("Подставить пароль     Ctrl+Shift+L",null,delegate{FillAccount();});
        menu.Items.Add("VPN и прокси…",null,delegate{ProxyMenu();});
        menu.Items.Add("MelanBlock",null,delegate{ShowShield();});
        menu.Items.Add("Мои расширения",null,delegate{Extensions();});
        menu.Show(toolbar,new Point(toolbar.Width-6,40),ToolStripDropDownDirection.BelowLeft);
    }

    async void Extensions()
    {
        try
        {
            var profile=current.CoreWebView2.Profile;
            var list=await profile.GetBrowserExtensionsAsync();
            if(finished)return;
            var menu=Popup();
            menu.Items.Add("Настройки расширений",null,delegate{ShowCenter(SettingsPage);});
            if(offer!=null)menu.Items.Add("Установить в Melan…",null,delegate{InstallListing();}).Enabled=!downloading;
            menu.Items.Add(new ToolStripSeparator());
            foreach(var item in list)
            {
                var ext=item;
                var entry=(ToolStripMenuItem)menu.Items.Add(ext.Name.Replace("&","&&"));
                entry.Checked=ext.IsEnabled;
                entry.DropDown.Renderer=new MenuStyle();
                entry.DropDownItems.Add(ext.IsEnabled?"Отключить":"Включить",null,async delegate{
                    try{await ext.EnableAsync(!ext.IsEnabled);}catch(Exception ex){MessageBox.Show(ex.Message);}
                });
                entry.DropDownItems.Add("Удалить из Melan…",null,async delegate{
                    if(MessageBox.Show(this,"Удалить расширение «"+ext.Name+"» из профиля Melan?","Расширения",
                        MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                    try{await ext.RemoveAsync();}catch(Exception ex){MessageBox.Show(ex.Message);}
                });
            }
            if(list.Count>0)menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Загрузить распакованное расширение…",null,delegate{LoadUnpacked();});
            menu.Show(toolbar,new Point(toolbar.Width-12,40),ToolStripDropDownDirection.BelowLeft);
        }
        catch(Exception ex){if(!finished)MessageBox.Show(ex.Message);}
    }
}





