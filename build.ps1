# Builds PCVerdict.exe using the C# compiler that ships with Windows (no SDK needed).
# The app always runs as administrator (app.manifest). "-TestOut <path>" builds a copy without that
# requirement, used only to check the app automatically.
param([string]$TestOut = "")
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wm = "$env:WINDIR\System32\WinMetadata"
Push-Location $PSScriptRoot

if ($TestOut -eq "") {
    $out = 'PCVerdict.exe'
    $manifest = @("/win32manifest:$PSScriptRoot\app.manifest")
    # If the app is still open, its .exe is locked, but a running .exe can still be renamed: move it aside
    # (PCVerdict.old.exe, .old2.exe, ... when older copies are open too) so the new one can be written.
    # Copies that are no longer open are deleted.
    $exe = Join-Path $PSScriptRoot 'PCVerdict.exe'
    Get-ChildItem $PSScriptRoot -Filter 'PCVerdict.old*.exe' | ForEach-Object { Remove-Item $_.FullName -ErrorAction SilentlyContinue }
    if (Test-Path $exe) {
        try { [IO.File]::Open($exe, 'Open', 'ReadWrite', 'None').Close() }
        catch {
            $n = 1
            do { $old = Join-Path $PSScriptRoot ('PCVerdict.old' + $(if ($n -gt 1) { $n } else { '' }) + '.exe'); $n++ } while (Test-Path $old)
            Move-Item $exe $old
        }
    }
} else {
    $out = $TestOut
    $manifest = @()
}

# The icon comes from tools\make-icon.ps1 (drawn from Logo.cs).
$icon = @()
if (Test-Path "$PSScriptRoot\PCVerdict.ico") { $icon = @("/win32icon:$PSScriptRoot\PCVerdict.ico") }

# Windows' own camera API (WinRT) comes from the .winmd files in System32 plus a few facade assemblies.
$winrt = @('Windows.Foundation', 'Windows.Media', 'Windows.Graphics', 'Windows.Storage', 'Windows.Devices',
           'Windows.Security', 'Windows.UI', 'Windows.ApplicationModel', 'Windows.System') |
         ForEach-Object { "/r:$wm\$_.winmd" }
$facades = @('System.Runtime.dll', 'System.Runtime.InteropServices.WindowsRuntime.dll', 'System.Threading.Tasks.dll', 'System.ObjectModel.dll') |
         ForEach-Object { "/r:$fw\$_" }

& "$fw\csc.exe" /nologo /codepage:65001 /optimize+ /unsafe /platform:anycpu /target:winexe "/out:$out" @manifest @icon `
    /r:"$fw\WPF\PresentationFramework.dll" /r:"$fw\WPF\PresentationCore.dll" /r:"$fw\WPF\WindowsBase.dll" `
    /r:"$fw\WPF\System.Printing.dll" /r:"$fw\WPF\ReachFramework.dll" `
    /r:"$fw\System.Xaml.dll" /r:"$fw\System.Management.dll" /r:System.Core.dll `
    /r:System.Xml.dll /r:System.Xml.Linq.dll `
    @winrt @facades `
    *.cs
$code = $LASTEXITCODE
Pop-Location
exit $code
