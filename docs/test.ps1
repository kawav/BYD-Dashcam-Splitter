#Requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$InputFolder,
    [string]$Name = 'BYD-EVT-Crop-GUI-v1.0.0-win-x64',
    [ValidateSet('Auto','Amd','Nvidia','Intel','Cpu')][string]$Encoder = 'Auto'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root "dist/$Name/BYD-EVT-Crop-GUI.exe"
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Run docs/build.ps1 first.' }
Get-Command uv -ErrorAction Stop | Out-Null
$sources = @(Get-ChildItem -LiteralPath $InputFolder -File -Filter 'V5IN1H*.mp4' | Sort-Object Name)
if ($sources.Count -eq 0) { throw 'Expected V5IN1H*.mp4 directly inside InputFolder.' }
$out = Join-Path $root ('.cache/tests/' + [guid]::NewGuid().ToString('N'))
Write-Host "Validation outputs: $out"
$info = [Diagnostics.ProcessStartInfo]::new($exe)
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
foreach ($arg in @('--batch', $Encoder, $out) + $sources.FullName) { $info.ArgumentList.Add($arg) }
$process = [Diagnostics.Process]::Start($info)
$process.WaitForExit()
if ($process.ExitCode -ne 0) { throw "Batch exited with code $($process.ExitCode)" }
$files = @(Get-ChildItem -LiteralPath $out -File -Recurse -Filter '*.mp4')
if ($files.Count -ne 5 * $sources.Count) { throw "Unexpected output count $($files.Count)" }
$paths = @($sources.FullName)
& uv run --python 3.12 "$PSScriptRoot/verify.py" --output $out @paths
if ($LASTEXITCODE -ne 0) { throw 'Independent decode or timestamp check failed.' }
Write-Host "PASS: $($sources.Count) recordings, $($files.Count) outputs"
