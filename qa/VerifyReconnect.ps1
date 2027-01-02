$ErrorActionPreference='Stop'
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs=@('PresentationCore','PresentationFramework','WindowsBase','WindowsFormsIntegration') | ForEach-Object {"/r:$net\WPF\$_.dll"}
& "$net\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /out:CheckDialog.exe /r:RdpInterop.dll /r:FluentRDP.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xaml.dll /r:System.Core.dll $refs .\qa\VerifyReconnect.cs
if($LASTEXITCODE -ne 0){throw 'build failed'}
$p=Start-Process -FilePath "$pwd\CheckDialog.exe" -WorkingDirectory $pwd.Path -WindowStyle Hidden -PassThru
if(!$p.WaitForExit(30000)){$p.Kill();throw 'test timeout'}
Get-Content native-qa.txt
if($p.ExitCode -ne 0){throw 'native dialog test failed'}
