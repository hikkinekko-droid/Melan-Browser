using System;
using System.Drawing;
using System.Linq;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Security.Credentials.UI;

sealed partial class Orbit
{
    Surface vaultPanel;
    [System.Runtime.InteropServices.DllImport("uxtheme.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr handle,string theme,string sub);
    void SyncVault(bool open){
        if(!open){
            if(vaultPanel!=null){vaultPanel.Dispose();vaultPanel=null;}
            return;
        }
        if(vaultPanel!=null){vaultPanel.BringToFront();return;}
        var view=vaultPanel=new Surface{Dock=DockStyle.Fill,BackColor=Color.FromArgb(14,16,25),ForeColor=Art.Text};
        host.Controls.Add(view);view.BringToFront();
        var card=Color.FromArgb(27,30,46);
        var muted=Color.FromArgb(173,178,204);
        var mint=Color.FromArgb(118,227,214);
        var heading=new Font("Segoe UI",24,FontStyle.Bold);
        var nameFont=new Font("Segoe UI",11,FontStyle.Bold);
        var filter=new TextBox{BorderStyle=BorderStyle.None,BackColor=card,ForeColor=Art.Text,Font=Font,AccessibleName="Поиск по сайту или логину"};
        var secret=new TextBox{ReadOnly=true,BackColor=card,ForeColor=mint,BorderStyle=BorderStyle.None,Font=Font,Visible=false,AccessibleName="Пароль"};
        var rows=new ListBox{DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=63,BorderStyle=BorderStyle.None,IntegralHeight=false,
            BackColor=card,ForeColor=Art.Text,AccessibleName="Аккаунты"};
        var status=new Label{AutoEllipsis=true,ForeColor=muted,BackColor=card,Text="Выберите аккаунт",TextAlign=ContentAlignment.MiddleLeft};
        rows.HandleCreated+=delegate{SetWindowTheme(rows.Handle,"DarkMode_Explorer",null);};
        var count=new Label{BackColor=card,ForeColor=mint,TextAlign=ContentAlignment.MiddleRight};
        Func<string,Color,Button> button=(title,ink)=>{
            var b=new Button{Text=title,ForeColor=ink,BackColor=card,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
            b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(61,62,90);
            view.Controls.Add(b);return b;
        };
        var settings=button("Настройки",muted);var import=button("Импорт паролей",Art.Accent);
        var reveal=button("Показать",mint);var delete=button("Удалить",Color.LightSalmon);
        view.Controls.AddRange(new Control[]{filter,rows,status,count,secret});
        var timerHide=new Timer{Interval=15000};
        Action hide=delegate{timerHide.Stop();secret.Visible=false;secret.Clear();status.Visible=true;reveal.Text="Показать";};
        timerHide.Tick+=delegate{hide();};
        EventHandler blur=delegate{hide();};
        Deactivate+=blur;
        view.Disposed+=delegate{Deactivate-=blur;timerHide.Dispose();heading.Dispose();nameFont.Dispose();};
        settings.Click+=delegate{ShowCenter(SettingsPage);};
        import.Click+=delegate{ShowCenter(PasswordPage);};
        LoginVault vault;
        try{vault=LoginVault.Load(VaultPath);}catch{vault=new LoginVault();status.Text="Не удалось открыть хранилище Windows";}
        Action refresh=delegate{
            hide();rows.BeginUpdate();rows.Items.Clear();
            foreach(var r in vault.Rows.OrderBy(x=>x.Origin))
                if((r.Origin+" "+r.User).IndexOf(filter.Text,StringComparison.OrdinalIgnoreCase)>=0)rows.Items.Add(r);
            rows.EndUpdate();count.Text=rows.Items.Count+" из "+vault.Rows.Count;
            reveal.Enabled=delete.Enabled=rows.Items.Count>0;
            if(rows.Items.Count>0)rows.SelectedIndex=0;
            else if(vault.Rows.Count>0)status.Text="Совпадений нет";
            else if(status.Text!="Не удалось открыть хранилище Windows")status.Text="Добавьте аккаунты через «Импорт паролей»";
            view.Invalidate();
        };
        filter.TextChanged+=delegate{refresh();};
        rows.SelectedIndexChanged+=delegate{hide();status.Text="Пароль     ••••••••••••";};
        rows.DrawItem+=(s,e)=>{
            if(e.Index<0 || e.Index>=rows.Items.Count)return;
            var item=(LoginVault.Login)rows.Items[e.Index];
            bool selected=(e.State&DrawItemState.Selected)!=0;
            var r=e.Bounds;var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var bg=new SolidBrush(card))g.FillRectangle(bg,r);
            if(selected)Art.Fill(g,Color.FromArgb(53,50,80),new Rectangle(0,r.Y+1,r.Width,60),12);
            string site=item.Origin.Substring(item.Origin.IndexOf("://")+3);
            Art.Fill(g,Color.FromArgb(42,65,75),new Rectangle(13,r.Y+12,38,38),12);
            TextRenderer.DrawText(g,site.Substring(0,1).ToUpperInvariant(),nameFont,new Rectangle(13,r.Y+12,38,38),mint,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g,site,nameFont,new Rectangle(63,r.Y,r.Width/2-70,62),Art.Text,flags);
            TextRenderer.DrawText(g,item.User==""?"Без логина":item.User,Font,new Rectangle(r.Width/2,r.Y,r.Width/2-12,62),selected?Art.Text:muted,flags);
        };
        delete.Click+=delegate{
            var item=rows.SelectedItem as LoginVault.Login;
            if(item==null)return;hide();
            if(MessageBox.Show(this,"Удалить выбранную запись для "+item.Origin+"?","Пароли Melan",MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            try{
                var latest=LoginVault.Load(VaultPath);
                latest.Rows.RemoveAll(x=>x.User==item.User && x.Secret==item.Secret && x.Origin==item.Origin && x.Note==item.Note);
                latest.Save(VaultPath);vault=latest;refresh();RefreshVaultWindows(this);
            }catch{status.Text="Изменения не сохранены";}
        };
        bool verifying=false;
        reveal.Click+=async delegate{
            if(secret.Visible){hide();return;}
            var item=rows.SelectedItem as LoginVault.Login;
            if(item==null||verifying)return;
            verifying=true;status.Text="Ожидаем подтверждения Windows…";
            try{
                var op=UserConsentVerifier.RequestVerificationAsync("Melan · Просмотр пароля для "+item.Origin);
                while((int)op.Status==0 && !view.IsDisposed)await Task.Delay(100);
                if(view.IsDisposed || rows.SelectedItem!=item)return;
                if(op.GetResults()!=UserConsentVerificationResult.Verified){status.Text="Просмотр отменён";return;}
                Activate();status.Visible=false;secret.Text=item.Secret;secret.Visible=true;secret.Select(0,0);
                reveal.Text="Скрыть";timerHide.Start();
            }catch{if(!view.IsDisposed)status.Text="Недоступно подтверждение Windows Hello";}
            finally{verifying=false;}
        };
        Action layout=delegate{
            int w=Math.Min(990,view.Width-48),x=(view.Width-w)/2,y=view.Height-85;
            settings.SetBounds(x+w-254,30,112,38);import.SetBounds(x+w-140,30,140,38);
            filter.SetBounds(x+34,114,w-200,26);count.SetBounds(x+w-151,108,124,30);
            rows.SetBounds(x+13,190,w-26,Math.Max(50,y-201));
            status.SetBounds(x+27,y+4,w-269,36);secret.SetBounds(x+27,y+12,w-269,25);
            reveal.SetBounds(x+w-234,y+4,110,36);delete.SetBounds(x+w-122,y+4,104,36);
            view.Invalidate();
        };
        view.Paint+=(s,e)=>{
            int w=Math.Min(990,view.Width-48),x=(view.Width-w)/2;
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var brush=new LinearGradientBrush(view.ClientRectangle,Color.FromArgb(35,32,63),view.BackColor,60f))g.FillRectangle(brush,view.ClientRectangle);
            TextRenderer.DrawText(g,"Пароли",heading,new Point(x,21),Art.Text);
            Art.Fill(g,card,new Rectangle(x,86,w,Math.Max(224,view.Height-110)),22);
            TextRenderer.DrawText(g,"Поиск по сайту или логину",Font,new Point(x+29,90),muted);
            using(var pen=new Pen(filter.Focused?Art.Accent:Color.FromArgb(67,68,92)))g.DrawLine(pen,x+30,140,x+w-30,140);
            TextRenderer.DrawText(g,"Сайт",Font,new Point(x+27,157),muted);
            TextRenderer.DrawText(g,"Логин",Font,new Point(x+w/2,157),muted);
        };
        view.Resize+=delegate{layout();};layout();refresh();
    }
    static void RefreshVaultWindows(Orbit except){
        foreach(var w in windows.ToArray()){
            if(w!=except && w.vaultPanel!=null){w.SyncVault(false);w.SyncVault(true);}
            w.NotifyCenter();
        }
    }
}
