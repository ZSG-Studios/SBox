# Dot-source. A fair queue with a few memory-aware build slots, in front of %TEMP%\drn-build.lock.
#
# While anyone holds a slot, the queue holds the old lock file (its text starts with "drnq"), so scripts that only know
# that file wait or refuse as before. While one of those scripts holds it, the queue grants nothing. Queue users share
# the slots; old scripts stay exclusive.
#
# Order: MAIN (and -Priority) first, then first come, first served. Only the head of the queue can be granted, so an
# exclusive or large job is never overtaken forever. A role holds one slot at a time (its output folders are shared).
#
# Test with DRN_QUEUE_DIR and DRN_BUILD_LOCK, which point it away from the real queue and lock.

. (Join-Path $PSScriptRoot '..\DataRoot.ps1')

$script:DrnQueueDir = if ($env:DRN_QUEUE_DIR) { $env:DRN_QUEUE_DIR } else { Get-DrnData tmp 'buildqueue' }
# Not $env:TEMP: a shell can be left pointing it into .data_drn.
$script:DrnLock = if ($env:DRN_BUILD_LOCK) { $env:DRN_BUILD_LOCK } else { Join-Path $env:LOCALAPPDATA 'Temp\drn-build.lock' }

function Get-DrnSetting([string]$Name, [double]$Default) {
    $v = [Environment]::GetEnvironmentVariable($Name)
    if ($v) { [double]$v } else { $Default }
}

function Get-DrnNow { [DateTime]::UtcNow.Ticks }
function Get-DrnAge($Ticks) { [TimeSpan]::FromTicks((Get-DrnNow) - [long]$Ticks).TotalSeconds }

function Get-DrnStart([int]$Id) {
    try { [string](Get-Process -Id $Id -ErrorAction Stop).StartTime.ToFileTimeUtc() } catch { $null }
}

# A process is the same one only if its start time matches too: Windows reuses ids.
function Test-DrnProcess($Id, $Start) {
    if (!$Id) { return $false }
    $now = Get-DrnStart ([int]$Id)
    [bool]($now -and (!$Start -or $now -eq [string]$Start))
}

function Test-DrnOwner($Ticket) {
    (Test-DrnProcess $Ticket.pid $Ticket.start) -or (Test-DrnProcess $Ticket.childPid $Ticket.childStart)
}

# Runs $Action on the queue state while no other process can; saves what it left.
function Invoke-DrnQueueState([scriptblock]$Action) {
    $null = New-Item -ItemType Directory -Force $script:DrnQueueDir
    $mutex = $null
    for ($i = 0; !$mutex; $i++) {
        try { $mutex = [IO.File]::Open((Join-Path $script:DrnQueueDir 'mutex'), 'OpenOrCreate', 'ReadWrite', 'None') }
        catch [IO.IOException] { if ($i -gt 3000) { throw 'The build queue state stayed busy for five minutes' }; Start-Sleep -Milliseconds (Get-Random -Minimum 50 -Maximum 150) }
    }
    try {
        $file = Join-Path $script:DrnQueueDir 'state.json'
        $read = $null
        if (Test-Path -LiteralPath $file) { try { $read = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json } catch {} }
        $state = @{ seq = [long]0; gateSince = [long]0; openUntil = [long]0; staleSince = [long]0; waiters = @(); holders = @() }
        if ($read) {
            foreach ($key in @($state.Keys)) { if ($null -ne $read.$key) { $state[$key] = $read.$key } }
            $state.waiters = @($state.waiters | Where-Object { $_ })
            $state.holders = @($state.holders | Where-Object { $_ })
        }
        & $Action $state
        [IO.File]::WriteAllText($file, (ConvertTo-Json -InputObject $state -Depth 4))
    } finally { $mutex.Dispose() }
}

function Get-DrnLockText {
    if (!(Test-Path -LiteralPath $script:DrnLock)) { return $null }
    try { [string](Get-Content -LiteralPath $script:DrnLock -Raw -ErrorAction Stop) } catch { '' }
}

# Writes the gate for the current holders. $false when an old script took the file first.
function Set-DrnGate($State) {
    $text = 'drnq ' + (($State.holders | ForEach-Object { "$($_.role)=$($_.pid):$($_.start)" }) -join ' ')
    $now = Get-DrnLockText
    if ($null -ne $now) {
        if ($now -notlike 'drnq*') { return $false }
        [IO.File]::WriteAllText($script:DrnLock, $text)
        return $true
    }
    try {
        $f = [IO.File]::Open($script:DrnLock, 'CreateNew', 'Write', 'None')
        $bytes = [Text.Encoding]::ASCII.GetBytes($text)
        $f.Write($bytes, 0, $bytes.Length); $f.Dispose()
        $true
    } catch [IO.IOException] { $false }
}

# An old script's lock holds only its role name, so "stale" has to be judged from outside: the file is old, and no
# process that could be building, testing or running a server is left. Seen twice, a minute apart, it is moved aside.
function Test-DrnLegacyStale($State) {
    $minutes = Get-DrnSetting 'DRN_QUEUE_STALE_MINUTES' 20
    $item = Get-Item -LiteralPath $script:DrnLock -ErrorAction SilentlyContinue
    if (!$item -or ([DateTime]::UtcNow - $item.LastWriteTimeUtc).TotalMinutes -lt $minutes) { $State.staleSince = [long]0; return $false }
    $queued = @($State.waiters + $State.holders | ForEach-Object { [int]$_.pid }) + $PID
    $busy = Get-CimInstance Win32_Process | Where-Object {
        $queued -notcontains [int]$_.ProcessId -and (
            $_.Name -match '^(dotnet|msbuild|sbox|sbox-server|csc|VBCSCompiler)(\.exe)?$' -or
            $_.CommandLine -match 'drn-build|Tools[\\/](Multiplayer|Ops|PreReport|Test-All)|ServerTests[\\/]')
    } | Select-Object -First 1
    if ($busy) { $State.staleSince = [long]0; return $false }
    if (!$State.staleSince) { $State.staleSince = Get-DrnNow; return $false }
    (Get-DrnAge $State.staleSince) -ge (Get-DrnSetting 'DRN_QUEUE_STALE_CONFIRM_SECONDS' 60)
}

# Drops dead tickets and settles the lock file. Returns why nothing may be granted now, or $null.
function Update-DrnQueue($State) {
    foreach ($key in 'waiters', 'holders') {
        foreach ($t in @($State[$key] | Where-Object { !(Test-DrnOwner $_) })) {
            if ($key -eq 'holders') { [Console]::Error.WriteLine("[queue] freed the slot of '$($t.role)' (process $($t.pid) has ended)") }
        }
        $State[$key] = @($State[$key] | Where-Object { Test-DrnOwner $_ })
    }
    $text = Get-DrnLockText
    # A holder that takes its own lock (-SelfLocking) writes a plain name there; it is exclusive, so nothing else runs.
    if (@($State.holders | Where-Object { $_.selfLock }).Count) { return "'$($State.holders[0].role)' is running" }
    if ($null -eq $text) {
        $State.staleSince = [long]0
        if ($State.holders.Count) { $null = Set-DrnGate $State }
        else { $State.gateSince = [long]0 }
        return $null
    }
    if ($text -like 'drnq*') {
        $State.staleSince = [long]0
        if ($State.holders.Count) { return $null }
        # No holders on record. If the state file was lost, the gate still names live processes.
        foreach ($m in [regex]::Matches($text, '=(\d+):(\d+)')) {
            if (Test-DrnProcess $m.Groups[1].Value $m.Groups[2].Value) { return 'a slot holder missing from the state file is still running' }
        }
        Remove-Item -LiteralPath $script:DrnLock -Force -ErrorAction SilentlyContinue
        $State.gateSince = [long]0
        return $null
    }
    if (Test-DrnLegacyStale $State) {
        $aside = Join-Path $script:DrnQueueDir "stale-lock-$(Get-Date -Format yyyyMMdd-HHmmss).txt"
        Move-Item -LiteralPath $script:DrnLock -Destination $aside -Force
        [Console]::Error.WriteLine("[queue] moved a stale lock of '$($text.Trim())' to $aside (old, and nothing builds or runs)")
        $State.staleSince = [long]0
        return $null
    }
    "the old lock is held by '$($text.Trim())'"
}

# Why the ticket cannot be granted now, or $null when it was.
function Step-DrnQueue($State, [string]$Id) {
    $blocked = Update-DrnQueue $State
    $held = @($State.holders | ForEach-Object { $_.role })
    $order = @($State.waiters | Sort-Object @{ e = { [int]$_.priority }; Descending = $true }, @{ e = { [long]$_.seq } })
    $head = $order | Where-Object { $held -notcontains $_.role } | Select-Object -First 1
    if ($blocked) { return $blocked }
    if (!$head -or $head.id -ne $Id) {
        $ahead = 0; foreach ($t in $order) { if ($t.id -eq $Id) { break }; $ahead++ }
        return "$ahead ahead in the queue; running: $(if ($held) { $held -join ', ' } else { 'none' })"
    }
    if ($State.openUntil -gt (Get-DrnNow)) { return 'leaving the lock free briefly for scripts outside the queue' }
    $count = $State.holders.Count
    if ($count) {
        if (@($State.holders | Where-Object { $_.exclusive }).Count) { return "'$($held -join ', ')' runs alone" }
        if ($head.exclusive) { return "waiting for $($held -join ', ') to finish (this job runs alone)" }
        if ($State.gateSince -and (Get-DrnAge $State.gateSince) -gt 60 * (Get-DrnSetting 'DRN_QUEUE_TURN_MINUTES' 10)) {
            return "letting the lock go free once $($held -join ', ') finishes"
        }
        if ($count -ge (Get-DrnSetting 'DRN_BUILD_SLOTS' 3)) { return "all slots taken: $($held -join ', ')" }
        # A job that started moments ago has not taken its memory yet, so it is still counted against what is free.
        $free = (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB
        foreach ($t in $State.holders) { if ((Get-DrnAge $t.granted) -lt 90) { $free -= $t.memGB } }
        $need = $head.memGB + 2
        if ($free -lt $need) { return ('not enough free memory ({0:0.0} GB, needs {1:0.0}); running: {2}' -f $free, $need, ($held -join ', ')) }
    }
    $head | Add-Member -NotePropertyName granted -NotePropertyValue (Get-DrnNow) -Force
    $State.holders = @($State.holders) + $head
    if (!$head.selfLock) {
        if (!(Set-DrnGate $State)) {
            $State.holders = @($State.holders | Where-Object { $_.id -ne $Id })
            return 'the old lock was just taken'
        }
        if (!$State.gateSince) { $State.gateSince = Get-DrnNow }
    }
    $State.waiters = @($State.waiters | Where-Object { $_.id -ne $Id })
    $null
}

# Waits for a slot. Returns its id for Exit-DrnBuild, or $null when this process tree already has a slot.
function Enter-DrnBuild {
    param(
        [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Role,
        [int]$OwnerPid = $PID,
        [switch]$Priority,
        [switch]$Exclusive,
        [switch]$SelfLocking,
        [double]$MemGB = 4,
        [double]$WaitMinutes = 240
    )
    if ($env:DRN_BUILD_SLOT) {
        $mine = @{ found = $false }
        Invoke-DrnQueueState { param($s) $mine.found = [bool]@($s.holders | Where-Object { $_.id -eq $env:DRN_BUILD_SLOT }).Count }
        if ($mine.found) { return $null }
    }
    $start = Get-DrnStart $OwnerPid
    if (!$start) { throw "Owner process $OwnerPid is not running" }
    $ticket = New-Object psobject -Property @{
        id = [guid]::NewGuid().ToString('N'); role = $Role.ToLowerInvariant(); pid = $OwnerPid; start = $start
        childPid = 0; childStart = ''; priority = [int]($Priority -or $Role -eq 'main'); exclusive = [bool]($Exclusive -or $SelfLocking)
        selfLock = [bool]$SelfLocking; memGB = $MemGB; seq = [long]0
    }
    $began = Get-DrnNow
    $said = ''
    $why = @{ text = $null }
    $granted = $false
    try {
        while ($true) {
            Invoke-DrnQueueState { param($s)
                if (!@($s.waiters | Where-Object { $_.id -eq $ticket.id }).Count) {
                    if (!$ticket.seq) { $s.seq = [long]$s.seq + 1; $ticket.seq = [long]$s.seq }
                    $s.waiters = @($s.waiters) + $ticket
                }
                $why.text = Step-DrnQueue $s $ticket.id
            }
            if (!$why.text) { $granted = $true; break }
            # Numbers in the message move on their own; say it again only when the reason changes.
            $shape = $why.text -replace '[\d.]+ GB', ''
            if ($shape -ne $said) { [Console]::Error.WriteLine("[queue] $Role waits: $($why.text)"); $said = $shape }
            if ((Get-DrnAge $began) -gt 60 * $WaitMinutes) { throw "No build slot after $WaitMinutes minutes: $($why.text)" }
            # Far back in a long queue, look less often: every look takes the shared state.
            $back = 1
            if ($why.text -match '^(\d+) ahead') { $back = [math]::Min(6, 1 + [int]$Matches[1] / 4) }
            Start-Sleep -Milliseconds ([int](1000 * $back * (Get-DrnSetting 'DRN_QUEUE_POLL_SECONDS' 2)))
        }
    } finally {
        if (!$granted) { Exit-DrnBuild $ticket.id }
    }
    [Console]::Error.WriteLine("[queue] $Role has a slot")
    $env:DRN_BUILD_SLOT = $ticket.id
    $ticket.id
}

# Gives back a slot (or leaves the queue). -Role releases every slot and ticket of that role.
function Exit-DrnBuild {
    param([string]$Id, [string]$Role)
    if (!$Id -and !$Role) { return }
    Invoke-DrnQueueState { param($s)
        $gone = { ($Id -and $_.id -eq $Id) -or ($Role -and $_.role -eq $Role) }
        $had = @($s.holders | Where-Object $gone)
        $s.holders = @($s.holders | Where-Object { !(& $gone) })
        $s.waiters = @($s.waiters | Where-Object { !(& $gone) })
        if (!$had.Count) { return }
        if (@($had | Where-Object { $_.selfLock }).Count) { return }
        if ($s.holders.Count) { $null = Set-DrnGate $s; return }
        if ((Get-DrnLockText) -like 'drnq*') { Remove-Item -LiteralPath $script:DrnLock -Force -ErrorAction SilentlyContinue }
        # After a long turn, stay off the file long enough for a script that only polls it to get in.
        if ($s.gateSince -and (Get-DrnAge $s.gateSince) -gt 60 * (Get-DrnSetting 'DRN_QUEUE_TURN_MINUTES' 10)) {
            $s.openUntil = (Get-DrnNow) + [TimeSpan]::FromSeconds(20).Ticks
        }
        $s.gateSince = [long]0
    }
    if ($Id -and $env:DRN_BUILD_SLOT -eq $Id) { $env:DRN_BUILD_SLOT = $null }
}
