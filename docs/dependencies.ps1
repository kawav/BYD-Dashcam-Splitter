#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$cache = Join-Path $root '.cache'
$packages = Join-Path $cache 'packages'
New-Item -ItemType Directory -Force -Path $packages | Out-Null

function Get-VerifiedDownload([string]$Url, [string]$Path, [string]$Hash) {
    $algorithm = if ($Hash.Length -eq 128) { 'SHA512' } else { 'SHA256' }
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
        if ((Get-FileHash -LiteralPath $Path -Algorithm $algorithm).Hash -eq $Hash) { return }
        throw "Cached download checksum mismatch. Inspect $Path"
    }
    Write-Host "Downloading $Url"
    $temp = "$Path.part"
    curl.exe --fail --silent --show-error --location --retry 3 --connect-timeout 30 --max-time 900 $Url --output $temp
    if ($LASTEXITCODE -ne 0) { throw "Download failed: $Url" }
    if ((Get-FileHash -LiteralPath $temp -Algorithm $algorithm).Hash -ne $Hash) {
        throw "Download checksum mismatch: $Url"
    }
    Move-Item -LiteralPath $temp -Destination $Path
}

function Expand-Tool([string]$archive, [string]$directory) {
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
    tar.exe -xf $archive -C $directory
    if ($LASTEXITCODE -ne 0) { throw "Extraction failed: $archive" }
}

$sdkZip = Join-Path $cache 'sdk.zip'
Get-VerifiedDownload 'https://dotnetcli.blob.core.windows.net/dotnet/Sdk/10.0.405/dotnet-sdk-10.0.405-win-x64.zip' $sdkZip '0f6f74b00a3a610520f722ae54ef00fdd5039df797eae23f42ed705a0d7d156759ca4aedbf888f5039d60d75e9a547e330e03e3f73a567a06c519fb09237c282'
$sdk = Join-Path $cache 'sdk'
if (!(Test-Path -LiteralPath "$sdk/sdk/10.0.405/dotnet.dll")) { Expand-Tool $sdkZip $sdk }

$ffArchive = Join-Path $cache 'ffmpeg.7z'
Get-VerifiedDownload 'https://github.com/GyanD/codexffmpeg/releases/download/9.0.2/ffmpeg-9.0.2-essentials_build.7z' $ffArchive '4705843ccaaf54257c16ad90f3e952ece33c17df964ecf7bfdbb0f49c7171077'
$ff = Join-Path $cache 'ffmpeg-9.0.2-essentials_build'
if (!(Test-Path -LiteralPath "$ff/bin/ffprobe.exe")) { Expand-Tool $ffArchive $cache }
if ((Get-FileHash "$ff/bin/ffmpeg.exe").Hash -ne '3256173F3F8BFFD7DF12227C68ADF68025EDB1832273A9530688A7BB1ED8EDEC' -or
    (Get-FileHash "$ff/bin/ffprobe.exe").Hash -ne 'F0D36ECBBDD3BCFAC3EFA078C96C7271C2E68B3810595552AC3B7F17E9A65C52') {
    throw 'FFmpeg tools failed verification'
}

$runtime = '10.0.16'
$hashes = @{
    'microsoft.aspnetcore.app.runtime.win-x64' = '063A62B6B69C8C7BCBAF06CB3FDD3679A804724D00745C57DC624637EE88D97C'
    'microsoft.net.illink.tasks' = '134764DCC75BF66AB8E69AC8326EEB580DF4ED6AC149A997DB5E94BF38C38E45'
    'microsoft.netcore.app.runtime.win-x64' = 'E5ECD16B22CC7E7268A7974845E343F893749E17D60A0C5AF3913401C534BCFC'
    'microsoft.windowsdesktop.app.runtime.win-x64' = '78F2004AA778CD044CDCB0250B4D389FF12C5263EB3BE856DD2DB9991BD4ECB2'
}
foreach ($id in $hashes.Keys) {
    $file = "$id.$runtime.nupkg"
    Get-VerifiedDownload "https://api.nuget.org/v3-flatcontainer/$id/$runtime/$file" "$packages/$file" $hashes[$id]
}
Write-Host 'Windows dependencies verified.'
