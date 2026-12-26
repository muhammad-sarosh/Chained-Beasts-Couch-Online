param([string[]]$Cases=@('3-1','1-3','2-2','1-1','3-2'))
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
foreach($case in $Cases) {
    $seats = $case.Split('-')
    & "$PSScriptRoot\RunLoop.ps1" -HostSeats $seats[0] -GuestSeats $seats[1] -Seconds 85
    foreach ($role in 'Host','Guest') {
        Copy-Item "Loopback\$role.txt.status" "Loopback\$case-$role.txt" -Force
        Copy-Item "Loopback\$role\player.log" "Loopback\$case-$role-player.log" -Force
    }
    if ([int]$seats[0]+[int]$seats[1] -gt 4) {
        if (!(Select-String -Quiet -Path Loopback\Host.txt.status -Pattern 'Approval approved=False')) { throw 'Oversized party admitted' }
        continue
    }
    foreach ($role in 'Host','Guest') {
        $log = Get-Content "Loopback\$role.txt.status" -Raw
        if ($log -notmatch 'Returned to staging after battle. Checkpoint: True') { throw "$case $role did not return" }
        $shared = [int]$seats[0] -gt 1 -or [int]$seats[1] -gt 1
        if ($shared -and $log -notmatch 'Potion offers=[1-9]\d* restricted=0\b') {
            throw "$case $role failed shared potion check"
        }
        for ($slot = 0; $slot -lt ([int]$seats[0] + [int]$seats[1]); $slot++) {
            $enabled = !$shared
            if (!$log.Contains("Target slot=$slot data=$slot shared=$shared glare=$enabled cone=$enabled")) { throw "$case $role target $slot" }
            foreach ($type in 'Glare','ConeOfVision','WeakerAttack') {
                $active = [int]($enabled -or $type -eq 'WeakerAttack')
                if (!$log.Contains("Effect slot=$slot type=$type active=$active")) { throw "$case $role $slot $type" }
            }
        }
        $locals = if ($role -eq 'Host') { [int]$seats[0] } else { [int]$seats[1] }
        if ([regex]::Matches($log, 'Account slot=\d+ unlocks=True progress=True').Count -lt 2 * $locals) {
            throw "$case $role missing lobby or arena account data"
        }
        if ($log -match 'camera=-1|input=False|shared=True mode=Solo|unlocks=False|progress=False|Missing data') { throw "$case $role incorrect player setup" }
    }
}
