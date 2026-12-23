# Proves that downloaded parts work without an installed Python: runs the voice tests against a folder made with
# "Aster.exe --fetch <folder> shared". The installed Python is hidden by an empty profile and a short PATH.
param([Parameter(Mandatory)][string]$Models, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$app = "$Out\app"
$null = New-Item -ItemType Directory -Force "$app\src", "$Out\profile"
Copy-Item "$root\*.dll", "$root\Aster.exe" $app
Copy-Item "$root\src\*.py" "$app\src"
Set-Content "$app\model-folder.txt" $Models -Encoding utf8
$env:LOCALAPPDATA = "$Out\profile"
$env:PATH = "$env:WINDIR\System32;$env:WINDIR"
if (Get-Command python.exe -ErrorAction SilentlyContinue) { throw 'An installed Python is still visible.' }
$p = Start-Process "$app\Aster.exe" -ArgumentList '--test results.txt voice' -WorkingDirectory $app -PassThru
$null = $p.Handle
$used = @()
while (!$p.WaitForExit(500)) { $used += Get-Process python -ErrorAction SilentlyContinue | ForEach-Object Path }
"exit $($p.ExitCode)"
"python used: $($used | Sort-Object -Unique)"
Get-Content "$app\results.txt" -Encoding UTF8 | Select-Object -Last 15
exit $p.ExitCode
