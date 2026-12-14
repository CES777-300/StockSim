param([string]$Unity)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$version = ((Get-Content "$root/ProjectSettings/ProjectVersion.txt" -First 1) -split ': ')[1]
if (!$Unity) {
    $Unity = @("$env:LOCALAPPDATA\Unity\Hub\Editor\$version\Editor\Unity.exe",
               "$env:ProgramFiles\Unity\Hub\Editor\$version\Editor\Unity.exe") |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (!$Unity -or !(Test-Path -LiteralPath $Unity)) { throw "Specify Unity $version with -Unity." }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$logs = "$root\Logs\Release-$stamp"
New-Item -ItemType Directory -Path $logs -Force | Out-Null

function Invoke-StockSimStage([string]$Stage, [string]$Exe, [string]$Options) {
    $log = "$logs\$Stage.log"
    Write-Host "Running $Stage"
    $process = Start-Process -FilePath $Exe -WorkingDirectory $root -WindowStyle Hidden -PassThru -ArgumentList "-batchmode -nographics -logFile ""$log"" $Options"
    if (!$process.WaitForExit(1800000)) { throw "$Stage timed out. See $log" }
    if ($process.ExitCode -ne 0) { throw "$Stage failed ($($process.ExitCode)). See $log" }
}

foreach ($mode in 'EditMode','PlayMode') {
    $result = "$logs\$mode.xml"
    Invoke-StockSimStage $mode $Unity "-projectPath ""$root"" -runTests -testPlatform $mode -testResults ""$result"""
    [xml]$xml = Get-Content -LiteralPath $result -Raw -Encoding UTF8
    $run = $xml.'test-run'
    if ($run.result -ne 'Passed' -or [int]$run.passed -lt 1 -or [int]$run.skipped -gt 0) {
        throw "$mode did not pass. See $result"
    }
    Write-Host "$mode passed $($run.passed)"
}
Invoke-StockSimStage Build $Unity "-projectPath ""$root"" -quit -buildTarget Win64 -executeMethod StockSim.EditorTools.WindowsRelease.Build"
$build = "$root\Builds\Windows"
$data = "$build\StockSim_Data\StreamingAssets\StockSim"
$source = "$root\Assets\_Project\Data"
foreach ($item in Get-ChildItem -LiteralPath $source -Recurse -Filter '*.json') {
    $copy = Join-Path $data $item.FullName.Substring($source.Length+1)
    if ((Get-FileHash -LiteralPath $item.FullName).Hash -ne (Get-FileHash -LiteralPath $copy).Hash) {
        throw "Data mismatch in $copy"
    }
}
Invoke-StockSimStage Player "$build\StockSim.exe" '-stockSimCheck'
$playerLog = Get-Content "$logs\Player.log" -Raw
if ($playerLog -notmatch 'STOCKSIM_PLAYER_OK' -or $playerLog -notmatch 'STOCKSIM_DELIVERY_OK' -or $playerLog -match '(?m)^\w+Exception:') {
    throw "Player check failed. See $logs\Player.log"
}
$package = "$root\Builds\StockSim-Windows-x64-$stamp.zip"
$files = Get-ChildItem -LiteralPath $build | Where-Object { $_.Name -notmatch 'DoNotShip|BackUpThisFolder|\.pdb$' }
Compress-Archive -LiteralPath $files.FullName -DestinationPath $package
Get-FileHash -LiteralPath $package
