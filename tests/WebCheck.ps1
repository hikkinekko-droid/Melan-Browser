$ErrorActionPreference='Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    $source=Get-Content Orbit.cs -Raw -Encoding UTF8
    $source=$source.Replace('Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OrbitBrowser")','Path.Combine(Environment.CurrentDirectory,"tests","test-session-"+Guid.NewGuid().ToString("N"))')
    if(!$source.Contains('"tests","test-session-"')){throw 'Missing isolated test data path'}
    $source=$source.Replace('RunBrowser();','CheckWebView();').Replace('MessageBox.Show(this,ex.Message,"Melan");','Console.WriteLine(ex.Message);Environment.ExitCode=1;')
    Set-Content tests\WebOrbit.cs $source -Encoding UTF8
    C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /out:WebCheck.exe /target:exe /platform:x64 /win32icon:Melan.ico /resource:Melan.ico /resource:Melan-128.png /resource:Home.html /resource:Home.js /resource:Wallpapers\samurai.jpg,samurai.jpg /resource:Wallpapers\samurai-sm.jpg,samurai-sm.jpg /resource:Wallpapers\city.jpg,city.jpg /resource:Wallpapers\city-sm.jpg,city-sm.jpg /resource:Wallpapers\fjord.jpg,fjord.jpg /resource:Wallpapers\fjord-sm.jpg,fjord-sm.jpg /resource:Wallpapers\orbit.jpg,orbit.jpg /resource:Wallpapers\orbit-sm.jpg,orbit-sm.jpg Melan.cs Network.cs BrowserRouter.cs /resource:Center.html Center.cs Passwords.cs VaultTab.cs Windows.cs Features.cs Release.cs /resource:release-public.xml /resource:repository.txt /r:System.Runtime.dll /r:System.Runtime.WindowsRuntime.dll /r:System.Threading.Tasks.dll /r:C:\Windows\System32\WinMetadata\Windows.Security.winmd /r:C:\Windows\System32\WinMetadata\Windows.Foundation.winmd /r:Microsoft.VisualBasic.dll SiteRules.cs NetworkUI.cs PageTraffic.cs ProxyPanel.cs MelanBlock.cs ShieldPanel.cs /optimize+ /r:System.Web.dll /r:System.Security.dll /r:Microsoft.Web.WebView2.Core.dll /r:Microsoft.Web.WebView2.WinForms.dll tests\WebOrbit.cs tests\WebViewTest.cs /r:System.Net.Http.dll /r:System.IO.Compression.dll /r:System.Web.Extensions.dll Store.cs StoreUI.cs Chrome.cs Tabs.cs LoadSampler.cs
    if($LASTEXITCODE){throw 'Build failed'}
    .\WebCheck.exe
    if($LASTEXITCODE){throw 'Test failed'}
} finally {Pop-Location}
