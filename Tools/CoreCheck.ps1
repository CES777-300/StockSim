param([string]$Editor)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $version = ((Get-Content ProjectSettings/ProjectVersion.txt -First 1) -split ': ')[1]
    if (!$Editor) { $Editor = "$env:LOCALAPPDATA\Unity\Hub\Editor\$version\Editor" }
    $compiler = Get-ChildItem "$Editor\Data\DotNetSdk\sdk\*\Roslyn\bincore\csc.dll" | Select-Object -First 1
    $nunit = Get-ChildItem 'Library/PackageCache/com.unity.ext.nunit*/net472/unity-custom/nunit.framework.dll' | Select-Object -First 1
    if (!$compiler -or !$nunit) { throw 'Unity SDK or cached NUnit missing.' }
    $out = 'Logs/CoreCheck'
    New-Item -ItemType Directory -Force -Path $out | Out-Null
    Copy-Item -LiteralPath $nunit.FullName -Destination $out -Force
    $refs = 'mscorlib','System.Core','System','System.Numerics' | ForEach-Object {
        "/r:$env:windir/Microsoft.NET/Framework64/v4.0.30319/$_.dll"
    }
    $files = (Get-ChildItem Assets/_Project/Scripts/Core,Assets/_Project/Tests/EditMode -Recurse -Filter *.cs).FullName
    dotnet $compiler.FullName /nologo /nostdlib $refs /r:Logs/CoreCheck/nunit.framework.dll /out:Logs/CoreCheck/Check.exe Tools/CoreCheck.cs Assets/_Project/Scripts/Unity/UI/TerminalPrefs.cs Assets/_Project/Scripts/Unity/Services/SaveGame.cs $files
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    & ./Logs/CoreCheck/Check.exe | Tee-Object "$out/results.txt"
    if ($LASTEXITCODE -ne 0) { throw 'Check failed.' }
}
finally {
    Pop-Location
}
