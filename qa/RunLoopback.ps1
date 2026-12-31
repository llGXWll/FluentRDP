$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path $PSScriptRoot -Parent)
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs=@('PresentationCore','PresentationFramework','WindowsBase','WindowsFormsIntegration') | ForEach-Object {"/r:$net\WPF\$_.dll"}
& "$net\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /out:LoopCheck.exe /r:RdpInterop.dll /r:FluentRDP.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xaml.dll /r:System.Core.dll $refs .\qa\Loopback.cs
if($LASTEXITCODE -ne 0){throw 'Loopback build failed'}
foreach ($mode in @("--single","--multi")){
$p=Start-Process -ArgumentList $mode -FilePath (Resolve-Path .\LoopCheck.exe) -WorkingDirectory (Get-Location).Path -WindowStyle Hidden -PassThru
if(!$p.WaitForExit(15000)){$p.Kill();throw 'Loopback test timed out'}
Get-Content .\loop-report.txt -Raw
if($p.ExitCode -ne 0){throw 'Loopback failed'}
}
