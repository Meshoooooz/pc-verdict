# Makes the 4K test video that the setup installs (setup\video\1 Macaw parrot (4K).mp4):
# Mixkit's "Macaw parrot feeding on a branch" (video 4669, Mixkit Stock Video Free License),
# re-encoded with Windows' own H.264 encoder at a lower bitrate so the setup stays small.
# Still 3840 x 2160, 25 fps and full length. Needs no extra software.
#
#   tools\make-test-video.ps1                      downloads the original clip from Mixkit (about 95 MB), then encodes it
#   tools\make-test-video.ps1 -Source <file.mp4>   encodes a copy you already have
param([string]$Source = "", [double]$Mbps = 14)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$outDir = Join-Path $root 'setup\video'
$name = '1 Macaw parrot (4K).mp4'
New-Item -ItemType Directory -Force $outDir | Out-Null

if ($Source -eq "") {
    $Source = Join-Path $env:TEMP 'mixkit-4669-2160.mp4'
    if (-not (Test-Path $Source)) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Write-Host "Downloading the original clip from Mixkit (about 95 MB)..."
        Invoke-WebRequest 'https://assets.mixkit.co/videos/4669/4669-2160.mp4' -OutFile $Source -UseBasicParsing
    }
}
$Source = (Resolve-Path $Source).Path

Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Storage.StorageFile, Windows.Storage, ContentType = WindowsRuntime]
$null = [Windows.Storage.StorageFolder, Windows.Storage, ContentType = WindowsRuntime]
$null = [Windows.Media.MediaProperties.MediaEncodingProfile, Windows.Media.MediaProperties, ContentType = WindowsRuntime]
$null = [Windows.Media.Transcoding.MediaTranscoder, Windows.Media.Transcoding, ContentType = WindowsRuntime]
$ext = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 }
$asOp = $ext | Where-Object { $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
$asProgress = $ext | Where-Object { $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncActionWithProgress`1' } | Select-Object -First 1
function Wait-Op($op, [Type]$type) { $t = $asOp.MakeGenericMethod($type).Invoke($null, @($op)); $t.Wait(); $t.Result }

$src = Wait-Op ([Windows.Storage.StorageFile]::GetFileFromPathAsync($Source)) ([Windows.Storage.StorageFile])
$folder = Wait-Op ([Windows.Storage.StorageFolder]::GetFolderFromPathAsync($outDir)) ([Windows.Storage.StorageFolder])
$dst = Wait-Op ($folder.CreateFileAsync('encoding.tmp.mp4', [Windows.Storage.CreationCollisionOption]::ReplaceExisting)) ([Windows.Storage.StorageFile])

$profile = [Windows.Media.MediaProperties.MediaEncodingProfile]::CreateMp4([Windows.Media.MediaProperties.VideoEncodingQuality]::Uhd2160p)
$profile.Video.Width = 3840
$profile.Video.Height = 2160
$profile.Video.Bitrate = [uint32]($Mbps * 1000000)
$profile.Video.FrameRate.Numerator = 25
$profile.Video.FrameRate.Denominator = 1
$profile.Video.ProfileId = 100   # H.264 High profile
$profile.Audio = $null           # the clip has no sound

$transcoder = New-Object Windows.Media.Transcoding.MediaTranscoder
$transcoder.HardwareAccelerationEnabled = $true
$prep = Wait-Op ($transcoder.PrepareFileTranscodeAsync($src, $dst, $profile)) ([Windows.Media.Transcoding.PrepareTranscodeResult])
if (-not $prep.CanTranscode) { throw "Windows can't encode this video: $($prep.FailureReason)" }
Write-Host "Encoding at $Mbps Mbps..."
$sw = [Diagnostics.Stopwatch]::StartNew()
$task = $asProgress.MakeGenericMethod([double]).Invoke($null, @($prep.TranscodeAsync()))
$task.Wait()

$final = Join-Path $outDir $name
Move-Item (Join-Path $outDir 'encoding.tmp.mp4') $final -Force
Write-Host ("Made {0} ({1:N1} MB) in {2:N0} s" -f $final, ((Get-Item $final).Length / 1MB), $sw.Elapsed.TotalSeconds)
