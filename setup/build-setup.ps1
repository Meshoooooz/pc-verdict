# Builds dist\PCVerdict-Setup.exe: builds the app (..\build.ps1), then packs PCVerdict.exe into the installer.
# "-TestOut <path>" builds a setup without the administrator manifest, which installs for the current user only
# (used only to test the setup automatically).
param([string]$TestOut = "")
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$root = Split-Path $PSScriptRoot -Parent

& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1')
if ($LASTEXITCODE -ne 0) { Write-Host "The app didn't build."; exit $LASTEXITCODE }
$app = Join-Path $root 'PCVerdict.exe'

if ($TestOut -eq "") {
    $out = Join-Path $root 'dist\PCVerdict-Setup.exe'
    $manifest = @("/win32manifest:$PSScriptRoot\setup.manifest")
} else {
    $out = $TestOut
    $manifest = @()
}
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null

& "$fw\csc.exe" /nologo /codepage:65001 /optimize+ /platform:anycpu /target:winexe "/out:$out" @manifest `
    "/win32icon:$root\PCVerdict.ico" "/resource:$app,PCVerdict.exe" `
    /r:"$fw\WPF\PresentationFramework.dll" /r:"$fw\WPF\PresentationCore.dll" /r:"$fw\WPF\WindowsBase.dll" `
    /r:"$fw\System.Xaml.dll" /r:System.Windows.Forms.dll /r:System.Core.dll `
    (Join-Path $PSScriptRoot 'Setup.cs') (Join-Path $root 'Logo.cs')
$code = $LASTEXITCODE
if ($code -eq 0) { Write-Host ("Built " + $out + " (" + [math]::Round((Get-Item $out).Length / 1KB) + " KB)") }
exit $code
