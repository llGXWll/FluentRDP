# Run from the repository after Build.ps1. Requires WiX 5.0.2 and its UI extension.
param(
    [string]$Executable = (Join-Path $PSScriptRoot '..\FluentRDP.exe'),
    [string]$OutputDir = (Join-Path $PSScriptRoot '..\dist'),
    [string]$Wix = 'wix',
    [string]$UIExtension = 'WixToolset.UI.wixext'
)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Executable).Path
if ([Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString() -ne '1.4.0.0') {
    throw 'This installer requires FluentRDP 1.4 Preview.'
}
$out = (New-Item -ItemType Directory -Force -Path $OutputDir).FullName
$temp = (New-Item -ItemType Directory -Path (Join-Path $out ([guid]::NewGuid().ToString('N')))).FullName
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $license = (Get-Content -Encoding UTF8 -LiteralPath LICENSE -Raw).Trim()
    $rtf = $license.Replace('\','\\').Replace('{','\{').Replace('}','\}')
    $rtf = ($rtf -replace '\r?\n\r?\n','\par\par ') -replace '\r?\n',' '
    $path = Join-Path $temp 'License.rtf'
    [IO.File]::WriteAllText($path, ('{\rtf1\ansi{\fonttbl{\f0 Segoe UI;}}\f0\fs19 ' + $rtf + '}'), [Text.Encoding]::ASCII)
    $msi = Join-Path $out 'FluentRDP-1.4-preview-x64.msi'
    $build = @('build', 'packaging\FluentRDP.wxs', '-arch', 'x64', '-culture', 'zh-CN',
               '-ext', $UIExtension, '-d', "Executable=$exe", '-d', "LicenseRtf=$path",
               '-intermediateFolder', $temp, '-pdbtype', 'none', '-o', $msi)
    if ($Wix.EndsWith('.dll')) { & dotnet $Wix @build } else { & $Wix @build }
    if ($LASTEXITCODE -ne 0) { throw 'WiX failed to build the MSI.' }
    Get-FileHash -LiteralPath $msi -Algorithm SHA256
} finally {
    Pop-Location
}
