$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
if(!(Test-Path -LiteralPath .\RdpInterop.dll)){
    & "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File .\Interop.ps1
    if($LASTEXITCODE -ne 0){throw 'Failed to read local RDP type library'}
}
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs=@('PresentationCore','PresentationFramework','WindowsBase','WindowsFormsIntegration') | ForEach-Object {"/r:$net\WPF\$_.dll"}
& "$net\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32manifest:App.manifest /win32icon:App.ico /out:FluentRDP.exe /r:RdpInterop.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xaml.dll /r:System.Xml.Linq.dll /r:System.Core.dll /resource:RdpInterop.dll,RdpInterop.dll /resource:App.png,App.png /resource:View.xaml,View.xaml $refs *.cs
if($LASTEXITCODE -ne 0){throw 'Compiler failed'}
Get-Item .\FluentRDP.exe | Select-Object Name,Length,LastWriteTime
