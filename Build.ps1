param([switch]$Smoke)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$env:TEMP = $env:TMP = $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_HOME = $PSScriptRoot
$ref = "$PSScriptRoot\Smoke"
$compiler = 'tasks\netcore\bincore\csc.dll'
if (!(Test-Path $compiler)) { throw 'Install the Roslyn compiler in tasks/netcore/bincore.' }
$libs = foreach ($file in Get-ChildItem "$ref\dotnet" -Filter '*.dll') {
    try { [void][Reflection.AssemblyName]::GetAssemblyName($file.FullName); $file.FullName } catch {}
}
$libs += 'BepInEx.Core','BepInEx.Unity.IL2CPP','Il2CppInterop.Runtime','0Harmony' | % { "$ref\BepInEx\core\$_.dll" }
$libs += 'Assembly-CSharp','Unity.Netcode.Runtime','UnityEngine.CoreModule','Unity.InputSystem','UnityEngine.InputLegacyModule','UnityEngine.IMGUIModule','UnityEngine.TextRenderingModule','Il2Cppmscorlib','Il2CppSystem.Core','Unity.Collections','UnityEngine.AudioModule','Cinemachine' | % { "$ref\BepInEx\interop\$_.dll" }
$args = @('-nostdlib+', '-target:library', '-langversion:latest', '-out:ChainedBeasts.CouchOnline.dll')
$args += $libs | % { '-r:"' + $_ + '"' }
$args += 'Plugin.cs', 'DevicePicker.cs', 'Admission.cs', 'SeatCount.cs'
if ($Smoke) {
    $args += '-define:SMOKE', 'HostTest.cs', 'LoopbackHarness.cs', 'LoopbackTest.cs', ('-r:"' + $ref + '\BepInEx\interop\Unity.Networking.Transport.dll"')
    $args = $args.Replace('-out:ChainedBeasts.CouchOnline.dll', '-out:ChainedBeasts.CouchOnline.Test.dll')
}
$args | Set-Content compile.rsp -Encoding utf8
dotnet $compiler '@compile.rsp'
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
