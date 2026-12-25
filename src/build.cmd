@echo off
setlocal
cd /d "%~dp0"
set "fx=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
for /d %%D in ("%ProgramFiles(x86)%\Windows Kits\10\UnionMetadata\10.*") do if exist "%%D\Windows.winmd" set "meta=%%D\Windows.winmd"
if not defined meta exit /b 2
g++ -std=c++17 -O2 -Wall -shared -static Desktop.cpp -luser32 -lgdi32 -lwinmm -o ..\AsterCore.dll || exit /b 1
"%fx%\csc.exe" /nologo /platform:x64 /win32icon:Aster.ico /optimize+ /target:winexe /out:..\Aster.exe /resource:Shell.xaml,Shell.xaml /resource:Bar.xaml,Bar.xaml /resource:Index.html,Index.html /resource:Design.css,Design.css /resource:Client.js,Client.js /lib:"%fx%\WPF" /r:"%meta%" /r:"%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\System.Management.Automation\v4.0_3.0.0.0__31bf3856ad364e35\System.Management.Automation.dll" /r:..\Microsoft.Web.WebView2.Core.dll,..\Microsoft.Web.WebView2.Wpf.dll /r:..\NAudio.Core.dll,..\NAudio.WinMM.dll,netstandard.dll,UIAutomationClient.dll,UIAutomationTypes.dll,System.Runtime.dll,System.Runtime.WindowsRuntime.dll,System.Runtime.InteropServices.WindowsRuntime.dll,PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll,System.Speech.dll,System.Net.Http.dll,System.IO.Compression.dll,System.Web.Extensions.dll,System.Drawing.dll,System.Windows.Forms.dll,Microsoft.CSharp.dll App.cs Shell.cs TaskMemory.cs Control.cs Microphone.cs Local.cs Vision.cs Talk.cs Marks.cs Practice.cs Welcome.cs Speech.cs Checks.cs Diagnostics.cs Ear.cs Tray.cs Launcher.cs Commands.cs Butler.cs Sketch.cs Version.cs Updates.cs Handy.cs Catalog.cs Fetch.cs Hardware.cs Eyes.cs Ending.cs Ahead.cs Conversation.cs Pointers.cs Script.cs Hands.cs Recall.cs Bar.cs Faces.cs
if errorlevel 1 exit /b 1
"%fx%\csc.exe" /nologo /platform:x64 /win32icon:Aster.ico /optimize+ /target:winexe /out:..\Setup.exe /r:System.Windows.Forms.dll,Microsoft.CSharp.dll,System.Core.dll Setup.cs Version.cs
exit /b %errorlevel%
