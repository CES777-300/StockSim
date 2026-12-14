param([string]$Unity)
# 离线编译检查：用 Unity 安装目录里的 csc 和托管 DLL 编译 StockSim.Core + StockSim.Unity，
# 不需要打开 Unity 编辑器，也不跑测试。用于改完代码后快速抓语法/类型错误。
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $version = ((Get-Content ProjectSettings/ProjectVersion.txt -First 1) -split ': ')[1]
    if (!$Unity) {
        $Unity = @("$env:LOCALAPPDATA\Unity\Hub\Editor\$version\Editor",
                   "$env:ProgramFiles\Unity\Hub\Editor\$version\Editor") |
            Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    }
    if (!$Unity -or !(Test-Path -LiteralPath $Unity)) { throw "Specify the Unity $version editor folder with -Unity." }
    $data = Join-Path $Unity 'Data'
    $compiler = Get-ChildItem "$data\DotNetSdk\sdk\*\Roslyn\bincore\csc.dll" | Select-Object -First 1
    $netstandard = Join-Path $data 'NetStandard\ref\2.1.0\netstandard.dll'
    $engine = Join-Path $data 'Managed\UnityEngine'
    if (!$compiler -or !(Test-Path -LiteralPath $netstandard) -or !(Test-Path -LiteralPath $engine)) {
        throw "Unity $version managed assemblies or compiler missing under $data."
    }
    $out = 'Logs/UnityCheck'
    New-Item -ItemType Directory -Force -Path $out | Out-Null
    $refs = @("/r:$netstandard") + (Get-ChildItem $engine -Filter *.dll | ForEach-Object { "/r:$($_.FullName)" })
    $files = (Get-ChildItem Assets/_Project/Scripts/Core, Assets/_Project/Scripts/Unity -Recurse -Filter *.cs).FullName
    $arguments = @($compiler.FullName, '/nologo', '/nostdlib', '/langversion:9', '/target:library') +
        $refs + @("/out:$PWD\$out\Unity.dll") + $files
    $log = & dotnet $arguments 2>&1
    $log | Set-Content -LiteralPath "$out/compile.txt" -Encoding UTF8
    $log | Where-Object { $_ -match 'error ' -or $_ -match 'error CS' } | Select-Object -Last 40
    if ($LASTEXITCODE -ne 0) {
        $log | Select-Object -Last 30
        throw "Unity compile check failed. Full log: $out/compile.txt"
    }
    if ($log -match 'warning CS') {
        Write-Host ("Warnings: " + (($log | Where-Object { $_ -match 'warning CS' }).Count))
    }
    Write-Host 'Unity compile check passed.'
}
finally {
    Pop-Location
}
