param([int]$HostSeats=2,[int]$GuestSeats=2,[int]$Seconds=85,[switch]$Third)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$env:TEMP = $env:TMP = $PSScriptRoot
$env:CB_HOST_SEATS = $HostSeats
$env:CB_GUEST_SEATS = $GuestSeats
$env:CB_EXTRA_SEATS = [int]$Third.IsPresent
$roles = @('Host','Guest')
if ($Third) { $roles += 'Third' }
$env:CB_SMOKE = 'loop'
$env:CB_DIRECT_AUTOTEST = '1'
$env:CB_DIRECT_READY = "$PWD\Loopback\ready.txt"
$dir = "$PWD\Loopback"
if (!(Get-Process steam -ErrorAction SilentlyContinue)) { throw 'Steam required' }
if (!("GameAudio" -as [type])) { Add-Type -Path Silence.cs }
Add-Type -AssemblyName System.Windows.Forms
if ([System.Windows.Forms.Screen]::AllScreens.Count -lt 2) { throw 'Monitor 2 is unavailable.' }
$processes = @()
Set-Content $env:CB_DIRECT_READY 'wait'
try {
    foreach ($role in $roles) {
        $path = "$dir\$role"
        Copy-Item ChainedBeasts.CouchOnline.Test.dll "$path\BepInEx\plugins\ChainedBeasts.CouchOnline.dll" -Force
        $env:CB_DIRECT_COMMAND = "$dir\$role.txt"
        $env:CB_LOCAL_SEATS = if ($role -eq 'Host') { $HostSeats } elseif ($role -eq 'Guest') { $GuestSeats } else { 1 }
        $action = if ($role -eq 'Host') {'host'} else {'join'}
        Set-Content $env:CB_DIRECT_COMMAND "$action 127.0.0.1 17778 $role"
        Set-Content "$env:CB_DIRECT_COMMAND.status" ''
        $proc = Start-Process -FilePath "$path\ChainedBeasts.exe" -WorkingDirectory $path -ArgumentList '-noaudio -monitor 2 -screen-fullscreen 0 -screen-width 960 -screen-height 540 -logFile player.log' -PassThru
        $processes += $proc
        Write-Output "$role $($proc.Id)"
    }
    $until = [DateTime]::UtcNow.AddSeconds($Seconds)
    $muted = @{}
    while ([DateTime]::UtcNow -lt $until) {
        foreach ($proc in $processes) {
            if (!$proc.HasExited -and !$muted[$proc.Id] -and [GameAudio]::Mute($proc.Id)) {
                $muted[$proc.Id] = $true
                "Muted $($proc.Id)"
            }
        }
        $finished = 0
        foreach ($role in $roles) {
            if (Select-String -Quiet -Path "$dir\$role.txt.status" -Pattern 'Returned to staging') { $finished++ }
        }
        if ($finished -eq $roles.Count) { break }
        if ((Get-Content "$dir\Host.txt.status" -Tail 6) -match 'Approval approved=False') { break }
        Start-Sleep -Milliseconds 200
    }
} finally {
    foreach ($proc in $processes) {
        if (!$proc.HasExited) { $proc.CloseMainWindow() | Out-Null }
        if (!$proc.WaitForExit(3000)) { $proc.Kill() }
    }
}
foreach ($role in $roles) { Get-Content "$dir\$role.txt.status" -Tail 8 }
