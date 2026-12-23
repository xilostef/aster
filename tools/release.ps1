# Builds dist\Aster-Setup-<version>.exe: Setup with the app files inside. Models are not included. Run src\build.cmd first.
param([string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
# The version comes from src\Version.cs unless one is given.
if (!$Version) { $Version = [regex]::Match((Get-Content -Raw "$root\src\Version.cs"), 'Version = "([\d.]+)"').Groups[1].Value }
$files = 'Aster.exe', 'AsterCore.dll', 'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.Wpf.dll', 'WebView2Loader.dll',
         'NAudio.Core.dll', 'NAudio.WinMM.dll', 'NAudio-LICENSE.txt', 'README.md', 'LICENSE', 'Setup.exe', 'src/voice.py', 'src/ear.py',
         'src/Restore-Local.ps1', 'WebView2-terms/LICENSE.txt', 'WebView2-terms/NOTICE.txt'
$null = New-Item -ItemType Directory -Force "$root\dist"
$out = "$root\dist\Aster-Setup-$Version.exe"
$options = @('/nologo', '/platform:x64', '/optimize+', '/target:winexe', "/win32icon:$root\src\Aster.ico", "/out:$out",
             '/r:System.Windows.Forms.dll,Microsoft.CSharp.dll,System.Core.dll')
$options += $files | ForEach-Object { "/resource:$root\$($_.Replace('/', '\')),app/$_" }
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" @options "$root\src\Setup.cs" "$root\src\Version.cs"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Get-Item $out | Select-Object Name, Length
