$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found: .NET Framework 4.x is required (it ships with Windows 10/11)." }
$speech = (Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Speech" -Recurse -Filter System.Speech.dll | Select-Object -First 1).FullName
if (-not $speech) { throw "System.Speech.dll not found." }
New-Item -ItemType Directory dist -Force | Out-Null
& $csc /nologo /target:winexe /optimize+ /win32icon:src\app.ico /out:dist\ClaudeAlarm.exe `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll "/r:$speech" `
    src\Core.cs src\Ringer.cs src\Runner.cs src\UI.cs src\Lang.cs
if ($LASTEXITCODE -ne 0) { throw "Build failed." }
Write-Host "Built: $PSScriptRoot\dist\ClaudeAlarm.exe"
