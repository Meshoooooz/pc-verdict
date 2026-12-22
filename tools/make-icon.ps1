# Draws the logo from Logo.cs into PCVerdict.ico (the .exe and setup icon) and logo-256.png / logo-512.png.
# Uses the C# compiler that ships with Windows, like build.ps1.
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $env:TEMP 'pcverdict-make-icon.exe'
& "$fw\csc.exe" /nologo /codepage:65001 /optimize+ /target:exe "/out:$exe" `
    /r:"$fw\WPF\PresentationFramework.dll" /r:"$fw\WPF\PresentationCore.dll" /r:"$fw\WPF\WindowsBase.dll" /r:"$fw\System.Xaml.dll" `
    (Join-Path $PSScriptRoot 'MakeIcon.cs') (Join-Path $root 'Logo.cs')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $exe $root
$code = $LASTEXITCODE
Remove-Item $exe -ErrorAction SilentlyContinue
exit $code
