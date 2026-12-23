using System;
using System.Drawing;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Melan")]
[assembly: System.Reflection.AssemblyProduct("Melan")]
[assembly: System.Reflection.AssemblyCompany("Melan")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.1.0.0")]

sealed partial class Orbit
{
    // All copies using this Windows profile must share one WebView2 router.
    // The activation event has no payload and can also fire before Shown.
    static EventWaitHandle launchEvent;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(int processId);

    [System.Runtime.InteropServices.DllImport("shell32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
    static void RunBrowser()
    {
        SetCurrentProcessExplicitAppUserModelID("Melan.Browser");
        string key;
        using(var hash=System.Security.Cryptography.SHA256.Create())
            key=@"Local\Melan-"+BitConverter.ToString(hash.ComputeHash(
                System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(Data).ToUpperInvariant())));
        using(var owner=new Mutex(false,key))
        using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,key+"-show"))
        using(var shared=MemoryMappedFile.CreateOrOpen(key+"-pid",sizeof(int)))
        using(var pid=shared.CreateViewAccessor(0,sizeof(int)))
        {
            bool acquired;
            try {acquired=owner.WaitOne(120);}
            catch(AbandonedMutexException){acquired=true;}
            if(!acquired)
            {
                int id=pid.ReadInt32(0);
                if(id>0)AllowSetForegroundWindow(id);
                signal.Set();
                return;
            }
            try
            {
                using(var process=System.Diagnostics.Process.GetCurrentProcess())pid.Write(0,process.Id);
                launchEvent=signal;
                ApplyPendingBackup();
                var first=new Orbit();
                first.Show();
                if(!first.IsDisposed)Application.Run();
            }
            finally {launchEvent=null;owner.ReleaseMutex();}
        }
    }

    void ListenForLaunches(object sender,EventArgs args)
    {
        if(launchEvent==null || windows.Count==0 || windows[0]!=this)return;
        var wait=ThreadPool.RegisterWaitForSingleObject(launchEvent,delegate{
            try {BeginInvoke(new Action(()=>{if(!finished)ShowBrowser();}));}
            catch(InvalidOperationException){/* Window already closed. */}
        },null,Timeout.Infinite,false);
        FormClosed+=delegate{wait.Unregister(null);if(windows.Count>0)windows[0].ListenForLaunches(null,EventArgs.Empty);};
    }

    readonly Bitmap pigeon;
    readonly Icon appIcon;
    FormWindowState previousState=FormWindowState.Normal;

    static Icon ReadIcon(Size size)
    {
        using(var stream=typeof(Orbit).Assembly.GetManifestResourceStream("Melan.ico"))
            return new Icon(stream,size);
    }

    void ShowBrowser()
    {
        if(WindowState==FormWindowState.Minimized)WindowState=previousState;
        Activate();
    }

    void SetupWindow()
    {
        Resize+=delegate{if(WindowState!=FormWindowState.Minimized)previousState=WindowState;};
        Disposed+=delegate{pigeon.Dispose();appIcon.Dispose();};
    }
}
