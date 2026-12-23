using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed partial class Orbit
{
    readonly Button install=new Button();
    Listing offer;
    bool downloading;
    void SetupStoreButton()
    {
        install.Tag=-197;
        install.Top=6;
        install.Size=new Size(87,30);
        install.BackColor=Art.Accent;
        install.ForeColor=Art.Field;
        install.FlatStyle=FlatStyle.Flat;
        install.FlatAppearance.BorderSize=0;
        install.Visible=false;
        install.Click+=delegate{InstallListing();};
        toolbar.Controls.Add(install);
        tips.SetToolTip(install,"Проверить расширение и посмотреть разрешения перед установкой");
    }

    void UpdateStoreButton()
    {
        offer=current!=null && current.CoreWebView2!=null?Listing.Parse(current.CoreWebView2.Source):null;
        install.Enabled=!downloading;
        install.Text=downloading?"Проверка…":"Добавить";
        install.Visible=offer!=null;
        Arrange();
    }

    bool ConfirmPackage(Listing listing,StorePackage package)
    {
        using(var dialog=new Form{Text="Расширения Melan",FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(550,443),
            Font=Font,BackColor=Art.Field,ForeColor=Art.Text,StartPosition=FormStartPosition.CenterParent,
            ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false})
        {
            dialog.Controls.Add(new Label{Text=listing.Store+"    /    "+package.Version,ForeColor=Art.Accent,
                Bounds=new Rectangle(22,18,506,24),AutoEllipsis=true,UseMnemonic=false});
            dialog.Controls.Add(new Label{Text=package.Name,Font=new Font("Segoe UI",15,FontStyle.Bold),AutoEllipsis=true,
                UseMnemonic=false,Bounds=new Rectangle(20,46,510,37)});
            dialog.Controls.Add(new Label{Text="ID   "+listing.Id,ForeColor=Color.LightGray,Bounds=new Rectangle(22,86,506,25)});
            dialog.Controls.Add(new Label{Text="Разрешения и доступ к сайтам",Bounds=new Rectangle(22,120,506,24)});
            dialog.Controls.Add(new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,
                BackColor=Art.Chrome,ForeColor=Color.White,BorderStyle=BorderStyle.FixedSingle,
                Text=package.Permissions.Replace("<all_urls>","все сайты (<all_urls>)"),Bounds=new Rectangle(23,148,504,128)});
            dialog.Controls.Add(new Label{Text="Устанавливайте только те расширения, которым доверяете. Они могут читать и изменять данные сайтов в пределах разрешений. В Melan нет автообновления расширений. Некоторые функции могут быть недоступны.",
                Bounds=new Rectangle(22,288,506,94),ForeColor=Color.Gainsboro});
            var cancel=new Button{Text="Отмена",Bounds=new Rectangle(236,389,114,34),FlatStyle=FlatStyle.Flat,DialogResult=DialogResult.Cancel};
            var yes=new Button{Text="Добавить в Melan",Bounds=new Rectangle(362,389,164,34),FlatStyle=FlatStyle.Flat,
                BackColor=Art.Accent,ForeColor=Art.Field,DialogResult=DialogResult.OK};
            dialog.Controls.AddRange(new Control[]{cancel,yes});
            dialog.CancelButton=cancel;dialog.AcceptButton=cancel;
            return dialog.ShowDialog(this)==DialogResult.OK;
        }
    }

    async void LoadUnpacked()
    {
        var page=current;
        if(page==null || page.CoreWebView2==null)return;
        try{
            using(var dialog=new FolderBrowserDialog{Description="Выберите папку с manifest.json",ShowNewFolderButton=false})
            {
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                if(MessageBox.Show(this,"Загрузить расширение из выбранной папки? Оно может читать данные сайтов. Продолжайте, только если доверяете источнику.",
                    "Расширения Melan",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                var extension=await page.CoreWebView2.Profile.AddBrowserExtensionAsync(dialog.SelectedPath);
                if(!finished)MessageBox.Show(this,"Добавлено в Melan — "+extension.Name,"Расширения");
                if(!page.IsDisposed && page.CoreWebView2.Source==StorePage)await SendExtensions(page);
            }
        }catch(Exception ex){if(!finished)MessageBox.Show(this,ex.Message,"Расширения Melan");}
    }

    async void InstallListing(Listing pasted=null)
    {
        var listing=pasted??offer;
        if(listing==null || downloading)return;
        downloading=true;
        var page=current;
        UpdateStoreButton();
        try
        {
            string version=env.BrowserVersionString.Split(' ')[0];
            byte[] data=await listing.Download(version,router.WebProxy);
            if(finished || page!=current)return;
            var package=await Task.Run(()=>new StorePackage(data,listing.Id));
            if(finished || page!=current || page.IsDisposed)return;
            if(pasted!=null){if(page.CoreWebView2.Source!=StorePage)return;}
            else if(offer==null || listing.Id!=offer.Id || offer.Edge!=listing.Edge)return;
            if(!ConfirmPackage(listing,package))return;
            var profile=page.CoreWebView2.Profile;
            string root=Path.Combine(Data,"Packages",listing.Id);
            string marker=Path.Combine(root,"orbit-id.txt");
            if(File.Exists(marker))
            {
                string id=File.ReadAllText(marker);
                if((await profile.GetBrowserExtensionsAsync()).Any(ext=>ext.Id==id))
                {
                    MessageBox.Show(this,"Расширение уже добавлено. Управление доступно через значок пазла.","Melan");
                    return;
                }
            }
            string destination=Path.Combine(root,Guid.NewGuid().ToString("N"));
            await Task.Run(()=>package.Extract(destination));
            if(finished || page.IsDisposed)return;
            var extension=await profile.AddBrowserExtensionAsync(destination);
            File.WriteAllText(marker,extension.Id);
            if(!finished)MessageBox.Show(this,"Добавлено в Melan — "+extension.Name,"Расширения");
            if(!page.IsDisposed && page.CoreWebView2.Source==StorePage)await SendExtensions(page);
        }
        catch(Exception ex)
        {
            if(!finished)MessageBox.Show(this,"Не удалось добавить расширение.\n\n"+ex.Message+
                "\n\nПроверьте доступность магазина и совместимость расширения с WebView2.","Melan",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        finally{downloading=false;if(!finished){UpdateStoreButton();if(pasted!=null)SendNote(page,"Проверка завершена");}}
    }
}




