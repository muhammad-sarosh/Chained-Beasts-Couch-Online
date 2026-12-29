param([string]$GameDirectory)
$ErrorActionPreference = 'Stop'

if (!$GameDirectory) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam').SteamPath
    $libraries = @($steam)
    $vdf = Get-Content "$steam\steamapps\libraryfolders.vdf" -Raw
    foreach ($match in [regex]::Matches($vdf, '"path"\s+"([^"]+)"')) {
        $libraries += $match.Groups[1].Value.Replace('\\','\')
    }
    foreach ($library in $libraries) {
        $candidate = Join-Path $library 'steamapps\common\Chained Beasts'
        if (Test-Path "$candidate\ChainedBeasts.exe") { $GameDirectory = $candidate; break }
    }
}
if (!$GameDirectory) { throw 'Could not locate the game. Supply -GameDirectory.' }
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
if (Get-Process ChainedBeasts -ErrorAction SilentlyContinue) {
    throw 'Close Chained Beasts before installing.'
}
$hashes = @{
    'GameAssembly.dll' = 'AAF09F7000DA65742BF7F26CCCBB64D77DFDFCF829E373CE1F238598D111B1B3'
    'ChainedBeasts_Data\il2cpp_data\Metadata\global-metadata.dat' = '2EB1233FC429842679C84C427A8E64A2DA27AB8CCD289AF41F5AC58C96FF35BF'
}
foreach ($item in $hashes.Keys) {
    if ((Get-FileHash -LiteralPath "$game\$item").Hash -ne $hashes[$item]) { throw 'This package requires Chained Beasts 1.2.0, Steam build 27542405.' }
}
$payload = Join-Path $PSScriptRoot 'Payload'
$previousHashes = '25424EB669F6C6834E0E59A447CF79C6B5F7E7036A83FC5B61DDA6EB2D69FAE5', 'E04C3149C78F819393C328610A3194D172462F77AFF9264574DFD669FBD4E546', '9CF9C55F5F602DEA2DFA308AFB66561474A67A433DAD90CAD1A8BBD03529B24A', 'FD04F9BF94EDF41C339BBC2FB85DEE01BAD023AE0B38870F345AC3555D6E677D', '79CC4A7B2A094A7CB7B1B3A25BD7A2B7FAEA95AA2EFC692495288B14C47BCC15', '5B588EAA075673563D32EFB640985726537A1512A43FC84725524A5D921BFCF4', 'EF83153849346A1BB95BDDD77BBA88E2CBC66EB80A37DA8D76E15ACCDE6C6273', 'CA23B1527B8FF7400502FD369D18FCEA07F82E847BE57CFB0B2F79F120D1005F', '74DD629D312A9F65C848003C9FB1307C26AC1B6B05F32A9CF0C2E523AE8AD369'
$pluginPath = 'BepInEx\plugins\ChainedBeasts.CouchOnline.dll'
$knownHashes = $previousHashes + (Get-FileHash -LiteralPath (Join-Path $payload $pluginPath)).Hash
$installed = Join-Path $game $pluginPath
$knownInstall = (Test-Path -LiteralPath $installed) -and (Get-FileHash -LiteralPath $installed).Hash -in $knownHashes
$upgrade = $null
$files = Get-ChildItem $payload -Recurse -File -Force
foreach ($file in $files) {
    $relative = $file.FullName.Substring($payload.Length + 1)
    $target = Join-Path $game $relative
    # BepInEx regenerates interop assemblies locally after launch.
    if ($knownInstall -and $relative.StartsWith('BepInEx\interop\')) { continue }
    if ((Test-Path -LiteralPath $target) -and (Get-FileHash $target).Hash -ne (Get-FileHash $file.FullName).Hash) {
        if ($relative -eq $pluginPath -and (Get-FileHash $target).Hash -in $previousHashes) {
            $previousHash = (Get-FileHash $target).Hash
            $upgrade = $target
            continue
        }
        throw "Existing file differs. Installation stopped before copying $relative"
    }
}
$backup = & "$PSScriptRoot\Backup.ps1"
foreach ($file in $files) {
    $relative = $file.FullName.Substring($payload.Length + 1)
    if ($knownInstall -and $relative.StartsWith('BepInEx\interop\')) { continue }
    $target = Join-Path $game $relative
    if (Test-Path -LiteralPath $target) { continue }
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    [IO.File]::Copy($file.FullName, $target)
}
if ($upgrade) {
    $source = Join-Path $payload 'BepInEx\plugins\ChainedBeasts.CouchOnline.dll'
    $temp = "$upgrade.$([guid]::NewGuid()).tmp"
    try {
        [IO.File]::Copy($source, $temp)
        if ((Get-FileHash $temp).Hash -ne (Get-FileHash $source).Hash) { throw 'Plugin copy failed verification' }
        if ((Get-FileHash $upgrade).Hash -ne $previousHash) { throw 'Plugin changed during install' }
        Copy-Item -LiteralPath $upgrade -Destination "$backup\CouchOnline-previous.dll"
        [IO.File]::Replace($temp, $upgrade, [System.Management.Automation.Language.NullString]::Value)
    } finally {
        if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
    }
}
Write-Host 'Couch Online installed. Launch Chained Beasts through Steam.'
