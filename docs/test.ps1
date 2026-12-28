#Requires -Version 7.2
[CmdletBinding(DefaultParameterSetName='Folder')]
param(
    [Parameter(Mandatory, ParameterSetName='Folder')][string]$InputFolder,
    [Parameter(Mandatory, ParameterSetName='Files')][string[]]$InputFile,
    [string]$Name = 'BYD-EVT-Crop-GUI-v1.1.0-win-x64',
    [ValidateSet('Auto','Amd','Nvidia','Intel','Cpu')][string]$Encoder = 'Auto',
    [switch]$InspectOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root "dist/$Name/BYD-EVT-Crop-GUI.exe"
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Run docs/build.ps1 first.' }
$targets = if ($PSCmdlet.ParameterSetName -eq 'Folder') { @($InputFolder) } else { $InputFile }
$paths = @(Get-Item -LiteralPath $targets | Select-Object -ExpandProperty FullName -Unique)

function Invoke-VideoTool([string[]]$Arguments) {
    $info = [Diagnostics.ProcessStartInfo]::new($exe)
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = $info.StandardErrorEncoding = [Text.Encoding]::UTF8
    foreach ($arg in $Arguments) { $info.ArgumentList.Add($arg) }
    $process = [Diagnostics.Process]::Start($info)
    try {
        $errors = $process.StandardError.ReadToEndAsync()
        while ($null -ne ($line = $process.StandardOutput.ReadLine())) { $line }
        $process.WaitForExit()
        $detail = $errors.GetAwaiter().GetResult()
        if ($process.ExitCode -ne 0) { throw "Exit $($process.ExitCode) $detail" }
    } finally {
        $process.Dispose()
    }
}

$matchesByView = @(Invoke-VideoTool (@('--inspect') + $paths))
$four = @($matchesByView -like 'MATCH 4 *').Count
$five = @($matchesByView -like 'MATCH 5 *').Count
$skips = @($matchesByView -like 'SKIP *').Count
Write-Host "Detected EVT: $four, five-view: $five, skipped: $skips"
if ($InspectOnly) { return }
# Preserve the discovery order so repeated stems map to the correct numbered directory.
$sources = @($matchesByView | ForEach-Object { if ($_ -match '^MATCH [45] \S+ (.+)$') { $Matches[1] } })
if (!$sources.Count) { throw 'No supported files.' }
Get-Command uv -ErrorAction Stop | Out-Null
$out = Join-Path $root ('.cache/tests/' + [guid]::NewGuid().ToString('N'))
Write-Host "Validation outputs: $out"
Invoke-VideoTool (@('--batch', $Encoder, $out) + $paths) | ForEach-Object { Write-Host $_ }
$files = @(Get-ChildItem -LiteralPath $out -File -Recurse -Filter '*.mp4')
if ($files.Count -ne (4 * $four + 5 * $five)) { throw "Unexpected output count $($files.Count)" }
$manifest = "$out.json"
ConvertTo-Json -InputObject $sources | Set-Content -LiteralPath $manifest -Encoding utf8
try {
    & uv run --python 3.12 "$PSScriptRoot/verify.py" --output $out --manifest $manifest
    if ($LASTEXITCODE -ne 0) { throw 'Independent decode or timestamp check failed.' }
} finally {
    Remove-Item -LiteralPath $manifest
}
