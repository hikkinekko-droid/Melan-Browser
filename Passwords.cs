using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Microsoft.VisualBasic.FileIO;

// Only the native file chooser supplies input. There is no profile reader or
// password export bridge, and the settings page receives only status messages.
sealed class LoginVault
{
    public sealed class Login
    {
        public string Origin,User,Secret,Note;
    }
    public readonly List<Login> Rows=new List<Login>();
    public int Added,Duplicate,Skipped;
    const int MaxBytes=32*1024*1024, MaxRows=50000;
    static readonly byte[] Purpose=Encoding.UTF8.GetBytes("Melan.ImportedLogins.1");

    public static string OriginOf(string text)
    {
        Uri url;
        if(!Uri.TryCreate(text,UriKind.Absolute,out url) || url.UserInfo!="" ||
           (url.Scheme!="https" && url.Scheme!="http") || url.Host=="" ||
           url.Host.EndsWith(".invalid",StringComparison.OrdinalIgnoreCase))return null;
        string host=url.IdnHost.ToLowerInvariant();
        if(url.HostNameType==UriHostNameType.IPv6)host="["+host.Trim('[',']')+"]";
        return url.Scheme+"://"+host+(url.IsDefaultPort?"":":"+url.Port);
    }

    public void Merge(string path)
    {
        var known=new HashSet<Tuple<string,string,string,string>>(Rows.Select(v=>Tuple.Create(v.Origin,v.User,v.Secret,v.Note)));
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var csv=new TextFieldParser(file,new UTF8Encoding(false,true),true)){
            if(file.Length>MaxBytes)throw new InvalidDataException();
            csv.SetDelimiters(",");
            csv.TrimWhiteSpace=false;
            csv.HasFieldsEnclosedInQuotes=true;
            var header=csv.ReadFields();
            if(header==null)throw new InvalidDataException();
            var fields=header.Select(s=>s.Trim().ToLowerInvariant()).ToList();
            int url=fields.IndexOf("url"),user=fields.IndexOf("username"),secret=fields.IndexOf("password"),note=fields.IndexOf("note");
            if(url<0 || user<0 || secret<0 || fields.Distinct().Count()!=fields.Count)throw new InvalidDataException();
            while(!csv.EndOfData){
                string[] row;
                try{row=csv.ReadFields();}catch(MalformedLineException){Skipped++;continue;}
                if(row==null)break;
                if(row.Length!=header.Length || row[secret].Length==0){Skipped++;continue;}
                string origin=OriginOf(row[url]);
                if(origin==null){Skipped++;continue;}
                string memo=note<0?"":row[note];
                if(!known.Add(Tuple.Create(origin,row[user],row[secret],memo))){Duplicate++;continue;}
                if(Rows.Count>=MaxRows)throw new InvalidDataException();
                Rows.Add(new Login{Origin=origin,User=row[user],Secret=row[secret],Note=memo});
                Added++;
            }
        }
    }

    public static LoginVault Load(string path)
    {
        var vault=new LoginVault();
        if(!File.Exists(path))return vault;
        if(new FileInfo(path).Length>MaxBytes*2)throw new InvalidDataException();
        byte[] bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),Purpose,DataProtectionScope.CurrentUser);
        try{
            using(var reader=new BinaryReader(new MemoryStream(bytes,false),Encoding.UTF8)){
                if(reader.ReadInt32()!=1)throw new InvalidDataException();
                int count=reader.ReadInt32();
                if(count<0 || count>MaxRows)throw new InvalidDataException();
                for(int i=0;i<count;i++)vault.Rows.Add(new Login{
                    Origin=reader.ReadString(),User=reader.ReadString(),Secret=reader.ReadString(),Note=reader.ReadString()});
                if(reader.BaseStream.Position!=bytes.Length)throw new InvalidDataException();
            }
        }finally{Array.Clear(bytes,0,bytes.Length);}
        return vault;
    }

    public void Save(string path)
    {
        if(Rows.Count==0){File.Delete(path);return;}
        byte[] encrypted;
        using(var buffer=new MemoryStream())
        using(var writer=new BinaryWriter(buffer,Encoding.UTF8)){
            try{
                writer.Write(1);writer.Write(Rows.Count);
                foreach(var v in Rows){
                    writer.Write(v.Origin);writer.Write(v.User);writer.Write(v.Secret);writer.Write(v.Note);
                }
                writer.Flush();
                if(buffer.Length>MaxBytes)throw new InvalidDataException();
                var bytes=buffer.ToArray();
                try{encrypted=ProtectedData.Protect(bytes,Purpose,DataProtectionScope.CurrentUser);}
                finally{Array.Clear(bytes,0,bytes.Length);}
            }finally{Array.Clear(buffer.GetBuffer(),0,(int)buffer.Length);}
        }
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(temp,encrypted);
            if(File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}

sealed partial class Orbit
{
    static string VaultPath {get{return Path.Combine(Data,"accounts.bin");}}
    bool accountDialog;

    void ImportPasswords(Page page)
    {
        if(accountDialog)return;
        accountDialog=true;
        try{
            using(var picker=new OpenFileDialog{Title="Импорт паролей в Melan",Filter="Экспорт паролей (*.csv)|*.csv",
                CheckFileExists=true,RestoreDirectory=true,Multiselect=false}){
                if(picker.ShowDialog(this)!=DialogResult.OK || current!=page || page.IsDisposed ||
                   page.CoreWebView2.Source!=PasswordPage)return;
                var vault=LoginVault.Load(VaultPath);
                vault.Merge(picker.FileName);
                string summary="Новых записей — "+vault.Added+". Дубликатов — "+vault.Duplicate+". Пропущено — "+vault.Skipped+".";
                if(vault.Added>0){
                    if(MessageBox.Show(this,summary+"\n\nСохранить новые пароли в профиле Melan на этом компьютере?",
                        "Импорт паролей",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                    vault.Save(VaultPath);
                    RefreshVaultWindows(null);
                }
                if(!page.IsDisposed && page.CoreWebView2.Source==PasswordPage)
                    page.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new{
                        kind="importResult",text=summary+" Всего в Melan — "+vault.Rows.Count+"."}));
            }
        }catch(CryptographicException){SendNote(page,"Windows не смогла открыть хранилище. Проверьте учётную запись Windows.");}
        catch(Exception){SendNote(page,"Импорт не выполнен. Нужен CSV до 32 МБ с колонками url, username и password.");}
        finally{accountDialog=false;}
    }

    LoginVault.Login ChooseAccount(LoginVault vault,string origin)
    {
        bool fill=origin!=null;
        using(var window=new Form{Text=fill?"Подставить пароль · Melan":"Сохранённые аккаунты · Melan",
            StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(570,405),
            MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,BackColor=Art.Field,ForeColor=Art.Text,Font=Font}){
            var title=new Label{Text=fill?origin:"Аккаунтов в Melan — "+vault.Rows.Count,UseMnemonic=false,
                ForeColor=Art.Accent,Bounds=new Rectangle(20,17,530,28),AutoEllipsis=true};
            window.HandleCreated+=delegate{int dark=1;DwmSetWindowAttribute(window.Handle,20,ref dark,4);};
            var search=new TextBox{BorderStyle=BorderStyle.None,Bounds=new Rectangle(20,53,530,28),BackColor=Art.Chrome,ForeColor=Art.Text,
                AccessibleName="Поиск по сайту или логину"};
            var list=new ListView{View=View.Details,HeaderStyle=ColumnHeaderStyle.None,FullRowSelect=true,MultiSelect=false,HideSelection=false,
                Bounds=new Rectangle(20,89,530,246),BackColor=Art.Chrome,ForeColor=Art.Text,BorderStyle=BorderStyle.None};
            list.HandleCreated+=delegate{SetWindowTheme(list.Handle,"DarkMode_Explorer",null);};
            list.Columns.Add("Сайт",258);list.Columns.Add("Логин",250);
            var action=new Button{Bounds=new Rectangle(274,350,145,35),Text=fill?"Подставить":"Удалить запись",
                FlatStyle=FlatStyle.Flat,ForeColor=Art.Field,BackColor=fill?Art.Accent:Color.LightSalmon,Enabled=false};
            var close=new Button{Bounds=new Rectangle(429,350,121,35),Text="Закрыть",FlatStyle=FlatStyle.Flat,DialogResult=DialogResult.Cancel};
            window.Controls.AddRange(new Control[]{title,search,list,action,close});
            window.CancelButton=close;
            Action update=delegate{
                list.BeginUpdate();list.Items.Clear();
                foreach(var item in vault.Rows.Where(v=>!fill || v.Origin==origin).OrderBy(v=>v.Origin)){
                    if((item.Origin+" "+item.User).IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)<0)continue;
                    list.Items.Add(new ListViewItem(new[]{item.Origin,item.User.Length==0?"Без логина":item.User}){Tag=item});
                }
                list.EndUpdate();
                if(fill && list.Items.Count==1)list.Items[0].Selected=true;
                action.Enabled=list.SelectedItems.Count==1;
            };
            search.TextChanged+=delegate{update();};
            list.SelectedIndexChanged+=delegate{action.Enabled=list.SelectedItems.Count==1;};
            LoginVault.Login choice=null;
            action.Click+=delegate{
                if(list.SelectedItems.Count!=1)return;
                var entry=(LoginVault.Login)list.SelectedItems[0].Tag;
                if(fill){choice=entry;window.DialogResult=DialogResult.OK;return;}
                if(MessageBox.Show(window,"Удалить выбранную запись для "+entry.Origin+" из Melan?",
                    "Пароли Melan",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                vault.Rows.Remove(entry);
                try{vault.Save(VaultPath);}
                catch{vault.Rows.Add(entry);MessageBox.Show(window,"Не удалось сохранить изменение.","Melan");return;}
                title.Text="Аккаунтов в Melan — "+vault.Rows.Count;
                update();NotifyCenter();
            };
            window.Shown+=delegate{update();search.Focus();};
            window.ShowDialog(this);
            return choice;
        }
    }

    void ManageAccounts(Page page)
    {
        if(accountDialog)return;
        accountDialog=true;
        try{ChooseAccount(LoginVault.Load(VaultPath),null);}
        catch{SendNote(page,"Не удалось открыть хранилище в этой учётной записи Windows.");}
        finally{accountDialog=false;}
    }

    // Verify the live top-level origin again inside the document to handle navigation
    // during the native picker. Do not select hidden controls or submit a form.
    static string FillScript(LoginVault.Login login)
    {
        var json=new JavaScriptSerializer();
        return @"(()=>{
          if(!isSecureContext || top!==window || location.protocol!=='https:' || location.origin!=="+json.Serialize(login.Origin)+@")return false;
          const fields=Array.from(document.querySelectorAll('input')).filter(x=>!x.disabled&&!x.readOnly&&x.getClientRects().length&&getComputedStyle(x).visibility==='visible'&&getComputedStyle(x).opacity!=='0');
          const passwords=fields.filter(x=>x.type==='password');
          if(passwords.length>1 || passwords.some(x=>x.autocomplete.includes('new-password')))return false;
          const pass=passwords[0];
          const users=fields.filter(x=>['email','text','tel'].includes(x.type)&&(!pass||x.form===pass.form)&&
             !/one-time-code|new-password/.test(x.autocomplete)&&(/username|email/.test(x.autocomplete)||x.type==='email'||/user|login|mail/i.test(x.name+' '+x.id)));
          const user=users.includes(document.activeElement)?document.activeElement:users.length===1?users[0]:null;
          const target=pass||user;
          if(!target)return false;
          for(const field of [user,pass]){
            if(!field||!field.form)continue;
            if(new URL(field.form.action||location.href,location.href).origin!==location.origin)return false;
          }
          const put=(el,value)=>{
            Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(el,value);
            el.dispatchEvent(new Event('input',{bubbles:true}));
            el.dispatchEvent(new Event('change',{bubbles:true}));
          };
          const name="+json.Serialize(login.User)+@";
          if(user&&name)put(user,name);
          if(pass&&pass.isConnected&&pass.type==='password')put(pass,"+json.Serialize(login.Secret)+@");
          return !!pass||!!(user&&name);
        })()";
    }

    async void FillAccount()
    {
        if(accountDialog || current==null || !current.Ready)return;
        var page=current;
        var core=page.CoreWebView2;
        string origin=LoginVault.OriginOf(core.Source);
        if(IsCenter(core.Source) || page.AtHome || !File.Exists(VaultPath)){ShowCenter(PasswordPage);return;}
        if(origin==null || !origin.StartsWith("https://")){
            MessageBox.Show(this,"Откройте страницу входа по HTTPS.","Пароли Melan");return;
        }
        accountDialog=true;
        try{
            var vault=LoginVault.Load(VaultPath);
            if(!vault.Rows.Any(v=>v.Origin==origin)){
                MessageBox.Show(this,"Для "+origin+" нет импортированных записей.","Пароли Melan");return;
            }
            var entry=ChooseAccount(vault,origin);
            if(entry==null || page.IsDisposed || page!=current || !page.Ready || LoginVault.OriginOf(core.Source)!=entry.Origin)return;
            if(await core.ExecuteScriptAsync(FillScript(entry))!="true" && !finished)
                MessageBox.Show(this,"Не найдено подходящее поле. Откройте форму входа на этом сайте и повторите.","Пароли Melan");
        }catch{if(!finished)MessageBox.Show(this,"Не удалось открыть запись или заполнить форму.","Пароли Melan");}
        finally{accountDialog=false;}
    }
}
