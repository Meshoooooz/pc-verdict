# Builds dist\PCVerdict-Setup.exe: builds the app (..\build.ps1), then a small uninstall.exe, then the setup with
# PCVerdict.exe, uninstall.exe and the 4K test video inside (setup\video; make the video with tools\make-test-video.ps1).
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
$obj = Join-Path $root 'dist\obj'
New-Item -ItemType Directory -Force $obj | Out-Null

$common = @('/nologo', '/codepage:65001', '/optimize+', '/platform:anycpu', '/target:winexe', "/win32icon:$root\PCVerdict.ico",
    "/r:$fw\WPF\PresentationFramework.dll", "/r:$fw\WPF\PresentationCore.dll", "/r:$fw\WPF\WindowsBase.dll",
    "/r:$fw\System.Xaml.dll", '/r:System.Windows.Forms.dll', '/r:System.Core.dll')
$sources = @((Join-Path $PSScriptRoot 'Setup.cs'), (Join-Path $root 'Logo.cs'))

# 1. The uninstaller: the same program with no files inside, so the copy in the install folder stays small.
$uninstaller = Join-Path $obj ('uninstall' + $(if ($TestOut -ne "") { '-test' } else { '' }) + '.exe')
& "$fw\csc.exe" @common @manifest "/out:$uninstaller" @sources
if ($LASTEXITCODE -ne 0) { Write-Host "The uninstaller didn't build."; exit $LASTEXITCODE }

# 2. The setup, with the app, the uninstaller and the 4K test video inside.
#    (resource name = the file's path in the install folder, as Setup.cs expects)
$res = @("/resource:$app,PCVerdict.exe", "/resource:$uninstaller,uninstall.exe")
$video = Join-Path $PSScriptRoot 'video\1 Macaw parrot (4K).mp4'
if (Test-Path $video) {
    $res += "/resource:$video,Videos\1 Macaw parrot (4K).mp4"
    $res += "/resource:$(Join-Path $PSScriptRoot 'video\Credits.txt'),Videos\Credits.txt"
} else {
    Write-Host "Note: setup\video has no 4K test video (make it with tools\make-test-video.ps1), so this setup won't install one."
}
& "$fw\csc.exe" @common @manifest "/out:$out" @res @sources
$code = $LASTEXITCODE
if ($code -eq 0) { Write-Host ("Built " + $out + " (" + [math]::Round((Get-Item $out).Length / 1MB, 1) + " MB)") }
exit $code
