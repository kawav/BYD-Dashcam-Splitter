#Requires -Version 7.2
param([string]$Name = 'BYD-EVT-Crop-GUI-v1.2.0-win-x64')
$ErrorActionPreference = 'Stop'
if ($Name -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]*$') { throw 'Name must be a folder name.' }
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$out = Join-Path $dist $Name
if ((Test-Path -LiteralPath $out) -or (Test-Path -LiteralPath "$out.zip")) {
    throw "Output already exists. Use -Name for a fresh build: $out"
}
& "$PSScriptRoot/dependencies.ps1"
$cache = Join-Path $root '.cache'
$ff = Join-Path $cache 'ffmpeg-9.0.2-essentials_build'
$env:DOTNET_ROOT = Join-Path $cache 'sdk'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:NUGET_PACKAGES = Join-Path $cache 'nuget-store'
$dotnet = Join-Path $env:DOTNET_ROOT 'dotnet.exe'
$project = Join-Path $root 'src/BYD-EVT-Crop-GUI.csproj'
& $dotnet restore $project --source "$cache/packages"
if ($LASTEXITCODE -ne 0) { throw 'Restore failed' }
& $dotnet publish $project -c Release --no-restore -o $out
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
New-Item -Path "$out/tools","$out/licenses" -ItemType Directory | Out-Null
Copy-Item -LiteralPath "$ff/bin/ffmpeg.exe","$ff/bin/ffprobe.exe" -Destination "$out/tools"
Copy-Item -LiteralPath "$root/LICENSE" -Destination "$out/licenses/BYD-EVT-Crop-GUI-MIT.txt"
Copy-Item -LiteralPath "$ff/LICENSE" -Destination "$out/licenses/FFmpeg-GPLv3.txt"
Copy-Item -LiteralPath "$ff/README.txt" -Destination "$out/licenses/FFmpeg-build.txt"
Copy-Item -LiteralPath "$env:DOTNET_ROOT/LICENSE.txt" -Destination "$out/licenses/dotnet.txt"
Copy-Item -LiteralPath "$env:DOTNET_ROOT/ThirdPartyNotices.txt" -Destination "$out/licenses/dotnet-notices.txt"
Copy-Item -LiteralPath "$PSScriptRoot/使用说明.txt" -Destination $out
[IO.Compression.ZipFile]::CreateFromDirectory($out, "$out.zip", [IO.Compression.CompressionLevel]::Optimal, $true)
$sha = (Get-FileHash -LiteralPath "$out.zip").Hash
"$sha  $Name.zip" | Set-Content -LiteralPath "$out.zip.sha256" -Encoding ascii
Write-Host "Portable app: $out/BYD-EVT-Crop-GUI.exe"
Write-Host "ZIP: $out.zip  SHA256 $sha"
