# Private dedicated server plus two game clients on this PC, driven by script. For MAIN only.
# Dot-source it, or use Run.ps1. Nothing here takes window focus, and it only ever closes processes it started.
# Based on the run of 22 December 2026 (Docs/Team/evidence/multiplayer).

$ErrorActionPreference = 'Stop'
$Mp = @{
    Repo      = (Resolve-Path "$PSScriptRoot\..\..").Path
    Engine    = "$HOME\Documents\Codex\2026-12-21\gr\outputs\sbox\game"   # master build, never Steam
    Port      = 46371
    Procs     = @{}
    Results   = New-Object System.Collections.Generic.List[object]
    Scenario  = ''
    A         = '90071996842377217'
    B         = '90071996842377218'
    Lag       = 0     # simulated one-way latency in ms, applied by the server and both clients
    Loss      = 0     # simulated loss of unreliable messages, %
    Low       = $false # memory saving: small textures and earlier heap collections (Run.ps1 turns it on unless -Full)
    CapGB     = 0     # physical memory the server and clients may hold between them; 0 is no limit
    Width     = 1280  # the real window of each client; 720p is the smallest size the UI must work at
    Height    = 720
}

function Initialize-Run([string]$run = ('drnmp' + [guid]::NewGuid().ToString('N').Substring(0, 8))) {
    $Mp.Run = $run
    # Everything a run writes is under .data_drn (Work Brief "One data folder"). One stage, reused and deleted after.
    $Mp.Out = "$($Mp.Repo)\.data_drn\runs\multiplayer"
    $Mp.Stage = "$($Mp.Out)\stage"
    $Mp.Game = "$($Mp.Stage)\$run.sbproj"
    # What the players have: our files without any of Sandbox, naming facepunch.sandbox, as the published package does.
    $Mp.Client = "$($Mp.Out)\client"
    $Mp.Data = "$($Mp.Engine)\data\local\$run\darkrp"
    $Mp.Key = [guid]::NewGuid().ToString('N')
    $env:FACEPUNCH_ENGINE = $Mp.Engine
    # Inherited by the server and clients, whose collector (Satori) collects when the heap has grown to this percent of
    # what survived last time: 150 and 200 as shipped, 120 here. The runtime reads the number as hex.
    # Cleared otherwise, so a -Full run in the same shell does not inherit an earlier run's values.
    $env:DOTNET_gcGen1Target = $env:DOTNET_gcGen2Target = if ($Mp.Low) { '78' } else { $null }
}

# ---------------------------------------------------------------- copy of the working tree

# The one .cs file of this name in a copy of the game that holds all of these texts. Sandbox's files have moved before, so no
# path is assumed; none or several is an error.
function Find-StagedFile([string]$root, [string]$name, [string[]]$holds) {
    $found = @(Get-ChildItem -LiteralPath $root -Recurse -File -Filter $name | Where-Object { $_.FullName -notmatch '\\(obj|bin)\\' } | Where-Object {
        $text = [IO.File]::ReadAllText($_.FullName); !($holds | Where-Object { !$text.Contains($_) }) })
    if ($found.Count -ne 1) { throw "$($found.Count) files called $name hold '$($holds -join "' and '")'. Do not start a server or client." }
    $found[0].FullName
}

# In a copy of the game, never the project itself: the server's lobby is private and hidden, and so is the one Sandbox's
# code would make if ours did not step in. An edit that changes nothing, or any lobby call left that does not say private
# and hidden, stops the run before a server or client starts.
function Set-PrivateLobby([string]$root) {
    if ((Resolve-Path -LiteralPath $root).Path.TrimEnd('\') -eq (Resolve-Path -LiteralPath $Mp.Repo).Path.TrimEnd('\')) { throw 'Set-PrivateLobby is for a copy, not the project.' }
    $utf8 = New-Object Text.UTF8Encoding $false
    $private = 'Privacy = Sandbox.Network.LobbyPrivacy.Private, Hidden = true'
    $edits = @(
        @{ File = 'DrnHostLobby.cs'; Old = 'DestroyWhenHostLeaves = true }'; New = "DestroyWhenHostLeaves = true, $private }"; Needs = 'OnHostPreInitialize' }
        @{ File = 'GameManager.cs'; Old = 'Privacy = Sandbox.Network.LobbyPrivacy.Public'; New = $private; Needs = 'CreateLobby(' }
    )
    foreach ($e in $edits) {
        $file = Find-StagedFile $root $e.File @($e.Needs)
        $before = [IO.File]::ReadAllText($file)
        $after = $before.Replace($e.Old, $e.New)
        if ($after -ceq $before) { throw "The lobby in $($e.File) was not made private: '$($e.Old)' is no longer in it. Nothing was started. Fix Set-PrivateLobby in Tools/Multiplayer/Lib.ps1." }
        [IO.File]::WriteAllText($file, $after, $utf8)
    }
    $open = @(Get-OpenLobbies $root)
    if ($open) { throw "A lobby that is not private is left in the copy: $(($open | Select-Object -First 3) -join ', '). Nothing was started." }
}

# Every place in a copy that makes a lobby without saying private and hidden right there. The editor's own dev session is
# the one call through a function, and that function is held to the same rule.
function Get-OpenLobbies([string]$root) {
    foreach ($f in Get-ChildItem -LiteralPath $root -Recurse -File -Include *.cs, *.csx, *.razor -ErrorAction SilentlyContinue) {
        $code = [IO.File]::ReadAllText($f.FullName) -replace '(?m)//.*$', ''
        foreach ($m in [regex]::Matches($code, 'CreateLobby\s*\((?!\s*DevSessionLobby\(\))|LobbyConfig\s+DevSessionLobby\(\)')) {
            $body = [regex]::Match($code.Substring($m.Index), '^[^{;]*\{([^{}]*)\}').Groups[1].Value
            if ($body -notmatch 'Privacy\s*=\s*(Sandbox\.Network\.)?LobbyPrivacy\.Private\b' -or $body -notmatch '\bHidden\s*=\s*true\b') {
                "$($f.Name):$(($code.Substring(0, $m.Index) -split "`n").Count)"
            }
        }
    }
}

function New-TestCopy {
    $stage = $Mp.Stage; $repo = $Mp.Repo
    # A compiled file older than its source would show the old look or text, and no check would say so.
    . "$repo\Tools\Sandbox\Common.ps1"; . "$repo\Tools\Sandbox\Compiled.ps1"
    $outdated = @(Get-OutdatedCompiled $repo)
    if ($outdated.Count) { throw "$($outdated.Count) compiled files are older than their source, first: $($outdated[0].Path). Open the project once in the editor. Nothing was started." }
    Remove-Stage
    $null = New-Item -ItemType Directory -Force $stage, "$stage\probes"
    # presentation: the art and icon on s&box's loading screen. Libraries: only if the project has any.
    foreach ($d in @('Assets', 'Code', 'Localization', 'ProjectSettings', 'presentation') + @('Libraries' | Where-Object { Test-Path "$repo\$_" })) {
        robocopy "$repo\$d" "$stage\$d" /E /MT:8 /XD obj bin .bin .data_drn /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "Copy failed: $d" }
    }
    $utf8 = New-Object Text.UTF8Encoding $false
    $p = Get-Content -LiteralPath "$repo\darkrp_next.sbproj" -Raw -Encoding UTF8 | ConvertFrom-Json
    $p.Ident = $Mp.Run
    [IO.File]::WriteAllText($Mp.Game, ($p | ConvertTo-Json -Depth 20), $utf8)
    Set-PrivateLobby $stage
    . "$repo\Tools\Release\CompiledResources.ps1"
    . "$repo\Tools\Release\SandboxAssets.ps1"
    $gaps = @((Copy-CompiledResources "$repo\Assets" "$stage\Assets").Missing)
    $known = Get-SandboxAssets $Mp.Engine
    $null = Remove-SandboxAssets "$stage\Assets" $known "$stage\SANDBOX-FILES.txt"
    $gaps = @($gaps | Where-Object { !(Test-SandboxPath $known $_) })
    Use-InstalledSandbox $stage
    "Copied to $stage. Resources of ours with no compiled copy: $($gaps.Count)"
    $gaps
}

# The way a real server runs (Docs/Team/Sandbox-Move.md, section 6, way D). $server holds our files and SANDBOX-FILES.txt,
# its lobby already private. Sandbox comes from the s&box install on both sides: the server mounts it, and what the engine
# itself opens lies in .sbox\cloud, which is never sent; the players' copy names facepunch.sandbox. Neither Assets folder may
# hold a Sandbox file, or a run would not show that something is missing.
function Use-InstalledSandbox([string]$server) {
    . "$($Mp.Repo)\Tools\Release\SandboxAssets.ps1"
    foreach ($name in 'DrnSandboxContent.Server.cs', 'DrnPackageServerStop.cs') {
        if (!(Test-Path -LiteralPath "$server\Code\Roleplay\Modules\Hosting\$name")) { throw "$name is not in the copy: D-mount.patch is not in the project. Nothing was started." }
    }
    $leaks = @(Get-SandboxLeaks "$server\Assets" (Get-SandboxAssets $Mp.Engine) $Mp.Engine)
    if ($leaks) { throw "$($leaks.Count) Sandbox files are in the server's Assets, first: $($leaks[0]). Nothing was started." }
    $utf8 = New-Object Text.UTF8Encoding $false
    $p = [IO.File]::ReadAllText($Mp.Game) | ConvertFrom-Json
    $p.PackageReferences = @($p.PackageReferences | Where-Object { $_ -ne 'facepunch.sandbox' })
    [IO.File]::WriteAllText($Mp.Game, ($p | ConvertTo-Json -Depth 20), $utf8)
    Remove-Item -LiteralPath $Mp.Client -Recurse -Force -ErrorAction SilentlyContinue
    foreach ($d in 'Assets', 'Code', 'Localization', 'ProjectSettings', 'presentation', 'Libraries') {
        if (!(Test-Path -LiteralPath "$server\$d")) { continue }
        robocopy "$server\$d" "$($Mp.Client)\$d" /E /MT:8 /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "Copy failed: $d" }
    }
    $p.PackageReferences = @($p.PackageReferences) + 'facepunch.sandbox'
    [IO.File]::WriteAllText("$($Mp.Client)\$($Mp.Run).sbproj", ($p | ConvertTo-Json -Depth 20), $utf8)
    $said = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$($Mp.Repo)\Tools\Ops\Get-SandboxAssets.ps1" -InstallRoot $server -SandboxFolder "$($Mp.Engine)\addons\sandbox" -Into Cloud | ForEach-Object { "$_" })
    if ($LASTEXITCODE) { throw "The server's own Sandbox files could not be fetched: $($said -join ' / ')" }
    $said | Select-Object -First 1 | Write-Host
}

# Makes the players' copy known to a client at the main menu, as an installed package is, without starting it. Again is harmless.
function Register-Package([string]$who) {
    $said = ''
    foreach ($try in 1..40) {
        if ($Mp.Procs[$who].HasExited) { throw "$who closed while loading." }
        $said = "$(Invoke-Script $who "$PSScriptRoot\Scenarios\register-package.cs" @{ PROJECT = "$($Mp.Client)\$($Mp.Run).sbproj" })"
        if ($said -match 'registered True') { break }
        Start-Sleep 3
    }
    if ($said -notmatch 'registered True, installed Sandbox known True') { throw "The package could not be made known to ${who}: $said" }
}

# Writes a file into the server's data folder before the server starts (settings.json, builtin-jobs.json and so on).
function Set-ServerData([string]$name, [string]$json) {
    $null = New-Item -ItemType Directory -Force $Mp.Data
    [IO.File]::WriteAllText("$($Mp.Data)\$name", $json)
}

# ---------------------------------------------------------------- processes

Add-Type -Namespace DrnMp -Name NoFocus -MemberDefinition @'
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct STARTUPINFO { public int cb; public string lpReserved, lpDesktop, lpTitle; public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags; public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError; }
[StructLayout(LayoutKind.Sequential)]
public struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool CreateProcess(string app, System.Text.StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, int flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
[DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
[DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
// Whose window has the keyboard. Only reads.
public static int Foreground() { uint id; GetWindowThreadProcessId(GetForegroundWindow(), out id); return (int)id; }
// Moves a window without activating it: no size change (0x1), no activation (0x10), no raising (0x4), without waiting for it (0x4000).
public static void Place(IntPtr window, int x, int y) { SetWindowPos(window, IntPtr.Zero, x, y, 0, 0, 0x4015); }
[StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
[DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out RECT rect);
// Makes a window larger or smaller, without moving, raising or activating it.
public static void Grow(IntPtr window, int x, int y) { RECT r; if (GetWindowRect(window, out r)) SetWindowPos(window, IntPtr.Zero, 0, 0, r.Right - r.Left + x, r.Bottom - r.Top + y, 0x4016); }
[DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetLong(IntPtr window, int index);
[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetLong(IntPtr window, int index, IntPtr value);
// Visible and in the taskbar, but Windows never activates it (WS_EX_NOACTIVATE with WS_EX_APPWINDOW). True when it took.
public static bool NeverActivate(IntPtr window)
{
    SetLong(window, -20, new IntPtr(GetLong(window, -20).ToInt64() | 0x08040000));
    return (GetLong(window, -20).ToInt64() & 0x08000000) != 0;
}
[DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int show);
[StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public uint Size, Time; }
[DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT info);
// What happened to the focus while clients ran, for the results. Written by the guard below.
public static readonly System.Collections.Generic.List<string> Guarded = new System.Collections.Generic.List<string>();
static readonly System.Collections.Generic.List<System.Threading.Timer> guards = new System.Collections.Generic.List<System.Threading.Timer>();
// Now and then a client gets the keyboard although it is marked never activate. Four times a second: if it has it, its
// window is minimised, which makes Windows hand the focus on, and shown again without being activated.
static void Guard(int id)
{
    System.Threading.Timer timer = null; bool busy = false;
    timer = new System.Threading.Timer(delegate
    {
        if (busy) return; busy = true;
        try
        {
            IntPtr window = GetForegroundWindow(); uint owner; GetWindowThreadProcessId(window, out owner);
            if (owner != id) { try { System.Diagnostics.Process.GetProcessById(id).Dispose(); } catch (ArgumentException) { timer.Dispose(); } return; }
            LASTINPUT last = new LASTINPUT(); last.Size = 8; GetLastInputInfo(ref last);
            uint idle = unchecked((uint)Environment.TickCount - last.Time);
            ShowWindowAsync(window, 6); System.Threading.Thread.Sleep(300);
            int next = Foreground();
            ShowWindowAsync(window, 4); System.Threading.Thread.Sleep(300);
            NeverActivate(window);
            lock (Guarded) Guarded.Add(DateTime.Now.ToString("HH:mm:ss") + " pid " + id + " had the focus, last user input " + idle + " ms before; handed on to pid " + next + ", now pid " + Foreground());
        }
        finally { busy = false; }
    }, null, 0, 250);
    lock (guards) guards.Add(timer);
}
// Starts the program on the user's desktop, shown without being given the focus.
public static int Start(string exe, string args, string dir)
{
    var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(si); si.dwFlags = 1;
    si.wShowWindow = 4;
    si.lpDesktop = "WinSta0\\Default";
    PROCESS_INFORMATION pi;
    if (!CreateProcess(exe, new System.Text.StringBuilder("\"" + exe + "\" " + args), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, dir, ref si, out pi))
        throw new System.ComponentModel.Win32Exception();
    CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
    Guard(pi.dwProcessId);
    return pi.dwProcessId;
}
'@

# Marks a process's window "never activate" as soon as it exists.
function Protect-Focus($process, [string]$who) {
    $ok = $false; $watch = [Diagnostics.Stopwatch]::StartNew()
    while (!$ok -and $watch.Elapsed.TotalSeconds -lt 15 -and !$process.HasExited) {
        $process.Refresh()
        if ($process.MainWindowHandle -ne [IntPtr]::Zero) { $ok = [DrnMp.NoFocus]::NeverActivate($process.MainWindowHandle) }
        else { Start-Sleep -Milliseconds 40 }
    }
    See '-' "$who's window $(if ($ok) { "is marked never activate after $([math]::Round($watch.Elapsed.TotalSeconds, 1)) s" } else { 'could NOT be marked never activate' })."
}

# What Windows can still hand out, physical memory and page file together. MAIN's rule: a run stops below 10 GB.
function Get-FreeCommitGB { (Get-CimInstance Win32_OperatingSystem).FreeVirtualMemory / 1MB }
function Assert-Commit { $free = Get-FreeCommitGB; if ($free -lt 10) { throw "Only $([math]::Round($free, 1)) GB of commit memory free, 10 needed." } }

function Get-FreeGB { (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB }

Add-Type -Namespace DrnMp -Name Memory -MemberDefinition '[DllImport("psapi.dll")] public static extern bool EmptyWorkingSet(IntPtr process);'

Add-Type -Namespace DrnMp -Name Cap -MemberDefinition '[DllImport("kernel32.dll", SetLastError = true)] public static extern bool SetProcessWorkingSetSizeEx(IntPtr process, IntPtr min, IntPtr max, int flags);'

# A hard limit on the physical memory one process holds. Above it Windows moves pages out; they come back when used,
# cheaply while memory is free and from the page file when it is not. It slows the process but removes nothing from it.
# A scenario that starts an extra server passes its process, and it gets the server's share.
function Set-Cap([string]$who, $process = $Mp.Procs[$who]) {
    if (!$Mp.CapGB) { return }
    $bytes = [long]($Mp.CapGB * @{ Server = 0.26; A = 0.37; B = 0.37 }[$who] * 1GB)
    # 6: the maximum is enforced, the minimum is not.
    if (![DrnMp.Cap]::SetProcessWorkingSetSizeEx($process.Handle, [IntPtr]20MB, [IntPtr]$bytes, 6)) {
        Write-Warning "Could not limit the memory of $who (error $([Runtime.InteropServices.Marshal]::GetLastWin32Error()))."
    }
}

# One line per running process in <stage>\memory.csv, so each run shows what it needed.
function Add-Memory([string]$stage) {
    $file = "$($Mp.Stage)\memory.csv"
    if (!(Test-Path $file)) { Set-Content -LiteralPath $file 'time,stage,who,workingMB,privateMB,peakWorkingMB,freeGB' }
    $free = [int]((Get-FreeGB) * 10) / 10
    foreach ($who in @($Mp.Procs.Keys)) {
        $p = $Mp.Procs[$who]
        if ($p.HasExited) { continue }
        $p.Refresh()
        Add-Content -LiteralPath $file ("{0:HH:mm:ss},{1},{2},{3},{4},{5},{6}" -f (Get-Date), $stage, $who,
            [int]($p.WorkingSet64 / 1MB), [int]($p.PrivateMemorySize64 / 1MB), [int]($p.PeakWorkingSet64 / 1MB),
            $free.ToString([Globalization.CultureInfo]::InvariantCulture))
    }
}

# Waits for this run's processes to finish loading (their memory stops moving), then lets Windows page out what they
# loaded and do not touch again, so the next one has physical memory to start in. Pages come back when used.
function Compress-Run {
    $script:lastSize = 0; $script:steady = 0
    $null = Wait-Until {
        $now = 0
        foreach ($p in $Mp.Procs.Values) { if (!$p.HasExited) { $p.Refresh(); $now += $p.WorkingSet64 } }
        $script:steady = if ([math]::Abs($now - $script:lastSize) -lt 150MB) { $script:steady + 1 } else { 0 }
        $script:lastSize = $now
        $script:steady -ge 12
    } 90
    foreach ($p in $Mp.Procs.Values) { if (!$p.HasExited) { $null = [DrnMp.Memory]::EmptyWorkingSet($p.Handle) } }
    "Free memory after settling: $([math]::Round((Get-FreeGB), 1)) GB" | Write-Host
}

# Whether a scenario file does anything with the second player. Row ids such as B-05 do not count; in doubt it says yes.
function Test-NeedsB([string]$file) {
    $code = (Get-Content -LiteralPath $file -Encoding UTF8 | Where-Object { $_ -notmatch '^\s*#' }) -join "`n"
    $code -cmatch '(?<![\w-])Bs?(?![\w-])'
}

# Arguments for a native program from Windows PowerShell: \u0020 keeps it from splitting the JSON at spaces.
function ConvertTo-NativeJson($value) { ($value | ConvertTo-Json -Compress).Replace(' ', '\u0020').Replace('"', '\"') }

function Invoke-Cli([string]$who, [string]$tool, $arguments) {
    $cli = "$($Mp.Engine)\bin\managed\sbox-cli.exe"
    if ($null -eq $arguments) { (& $cli --connect $Mp.Procs[$who].Id --call $tool 2>&1 | Out-String).Trim() }
    else { (& $cli --connect $Mp.Procs[$who].Id --call $tool (ConvertTo-NativeJson $arguments) 2>&1 | Out-String).Trim() }
}

function Get-ServerLog([int]$after = 0, [string]$pattern = '') {
    $lines = @(Get-Content -LiteralPath "$($Mp.Stage)\server.out" -ErrorAction SilentlyContinue | Select-Object -Skip $after)
    if ($pattern) { $lines | Where-Object { $_ -match $pattern } } else { $lines }
}
function Get-LogMark { @(Get-ServerLog).Count }
function Get-JoinCount { @(Get-ServerLog 0 ' joined in ').Count }

function Wait-Until([scriptblock]$test, [int]$seconds) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    do { if (& $test) { return $true }; Start-Sleep -Milliseconds 500 } while ($watch.Elapsed.TotalSeconds -lt $seconds)
    return $false
}

# A dedicated server, its output in $name.out and $name.err of the stage. Returns the server's process.
# It gets the classic console window (conhost): a new console would otherwise open in Windows Terminal, which takes the
# focus. -WindowStyle cannot ask for "shown, not activated" either. cmd does the redirection, from a batch file because
# conhost does not keep a command line's quotes.
function Start-ServerProcess([string]$arguments, [string]$name = 'server') {
    $out = "$($Mp.Stage)\$name.out"
    [IO.File]::WriteAllText("$($Mp.Stage)\$name-start.cmd",
        "@cd /d `"$($Mp.Engine)`"`r`n@`"$($Mp.Engine)\sbox-server.exe`" $arguments > `"$out`" 2> `"$($Mp.Stage)\$name.err`"`r`n",
        [Text.Encoding]::Default)
    Remove-Item -LiteralPath $out -ErrorAction SilentlyContinue
    $si = New-Object DrnMp.NoFocus+STARTUPINFO
    $si.cb = [Runtime.InteropServices.Marshal]::SizeOf($si); $si.dwFlags = 1
    $si.wShowWindow = 4
    $pi = New-Object DrnMp.NoFocus+PROCESS_INFORMATION
    $sys = "$env:SystemRoot\System32"
    $line = New-Object Text.StringBuilder "`"$sys\conhost.exe`" $sys\cmd.exe /d /c .\$name-start.cmd"
    if (![DrnMp.NoFocus]::CreateProcess("$sys\conhost.exe", $line, 0, 0, $false, 0, 0, $Mp.Stage, [ref]$si, [ref]$pi)) {
        throw "Could not start a console for the server (error $([Runtime.InteropServices.Marshal]::GetLastWin32Error()))."
    }
    $null = [DrnMp.NoFocus]::CloseHandle($pi.hThread); $null = [DrnMp.NoFocus]::CloseHandle($pi.hProcess)
    try { Protect-Focus (Get-Process -Id $pi.dwProcessId) "The $name" } catch { See '-' "The $name's console could not be marked: $($_.Exception.Message)" }
    # conhost runs cmd, which runs the server.
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.Elapsed.TotalSeconds -lt 30) {
        foreach ($cmd in Get-CimInstance Win32_Process -Filter "ParentProcessId=$($pi.dwProcessId) AND Name='cmd.exe'") {
            $server = Get-CimInstance Win32_Process -Filter "ParentProcessId=$($cmd.ProcessId) AND Name='sbox-server.exe'"
            if ($server) {
                $p = Get-Process -Id @($server)[0].ProcessId
                $null = $p.Handle # keeps the exit code readable
                return $p
            }
        }
        Start-Sleep -Milliseconds 200
    }
    throw "The server did not start. See $($Mp.Stage)\$name.err."
}

function Start-TestServer {
    $port = $Mp.Port
    if (Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue) { throw "Port $port is in use." }
    $a = "-mcp +game `"$($Mp.Game)`" +net_allow_local 1 +net_hide_address 1 +net_local_port $port +port $($port + 1) +net_query_port $($port + 2) +hostname $($Mp.Run) +sv_password $($Mp.Key)"
    $s = Start-ServerProcess $a
    $Mp.Procs['Server'] = $s
    Set-Cap Server
    $ready = Wait-Until { $s.HasExited -or (Get-ServerLog 0 'stores placed on|game\.load fail|Failed to load startup scene') } 600
    if (!$ready -or $s.HasExited -or !(Get-ServerLog 0 'stores placed on')) {
        Get-ServerLog | Select-Object -Last 25
        throw 'The server did not finish loading. Read the lines above.'
    }
    if (!(Get-ServerLog 0 'Sandbox content mounted')) { throw 'The server did not mount the installed Sandbox, so this is not how a real server runs.' }
    Wait-DataClaim
    Set-Lag Server
    Assert-NoWorkshop Server
    Assert-PrivateNet Server
    Add-Memory 'server ready'
    # Says which collector settings the server read.
    Get-ServerLog 0 ' GC Satori ' | Select-Object -First 1 | Write-Host
    "SERVER READY, pid $($s.Id), port $port"
}

# A published Buildkit item carries the same script paths as this checkout, so no Workshop addon may be on in a test.
function Assert-NoWorkshop([string]$who) {
    $script = "$($Mp.Repo)\Tools\Checks\WorkshopMounted.cs"
    if (!(Test-Path -LiteralPath $script)) { throw "Cannot check for Workshop addons: $script is missing." }
    $out = "$(Invoke-Script $who $script)"
    # Only mounted ones load here: the script's "enabled" entries are Sandbox's own subscriptions.
    $mounted = @([regex]::Matches($out, 'mounted \d[^;"\r\n]*') | ForEach-Object { $_.Value.Trim() })
    if ($mounted) { throw "Workshop addons are mounted for $who, turn them off and retry: $($mounted -join '; ')" }
    # An addon list may carry any title, so only other text is read as a failed call.
    if ($out -notmatch '^\W*enabled \d' -and $out -match '(?i)error|exception') { throw "Could not check $who for Workshop addons: $out" }
}

# No Steam lobby anywhere, and the server's Steam list entry is locked, hidden and carries only the run's neutral name.
function Assert-PrivateNet([string]$who) {
    $out = "$(Invoke-Script $who "$PSScriptRoot\Scenarios\lobby-proof.cs")".Trim('"')
    $ok = $out -match 'steamlobbies=0' -and $(if ($who -eq 'Server') {  $out -match 'password=True hidden=1 privacy=Private ' -and $out -match 'hideaddress=True' -and $out -match "name=$($Mp.Run)$" }
        else { $out -match 'host=False' })
    Check '-' "$who opened no lobby$(if ($who -eq 'Server') { ', and its Steam list entry is hidden and has a password' })" $ok $out
    if (!$ok) { throw "$who is not provably private: $out" }
}

# A new server waits for the last one's claim on the data folder to go stale (20 s without a beat) and says when it has it.
function Wait-DataClaim {
    if (!(Wait-Until { Get-ServerLog 0 'ata folder claimed by this server' } 30)) { Write-Warning 'The server has not logged its claim on the data folder.' }
}

function Start-TestClient([ValidateSet('A', 'B')][string]$who, [string]$label = 'first join') {
    Assert-Commit
    $instance = @{ A = 1; B = 2 }[$who]
    $mark = Get-LogMark
    $before = Get-JoinCount
    $args_ = "-joinlocal +instanceid $instance +net_local_port $($Mp.Port) +password $($Mp.Key) -mcp -sw -w $($Mp.Width) -h $($Mp.Height)"
    # No +game: that starts our project as a host first and would compile the Sandbox it names. The package is only made
    # known, then the client joins and takes the server's code, as a player with the published package does.
    # Caps video memory held by streamed textures (MiB).
    if ($Mp.Low) { $args_ += ' -borealisvulkan-texturebudget 512' }
    $hadFocus = [DrnMp.NoFocus]::Foreground()
    # SDL reads its hints from the environment: the engine's SDL_ShowWindow and SDL_RaiseWindow then leave the keyboard alone.
    $env:SDL_WINDOW_ACTIVATE_WHEN_SHOWN = '0'
    $env:SDL_WINDOW_ACTIVATE_WHEN_RAISED = '0'
    $id = [DrnMp.NoFocus]::Start("$($Mp.Engine)\sbox.exe", $args_, $Mp.Engine)
    $c = Get-Process -Id $id
    $Mp.Procs[$who] = $c
    Protect-Focus $c "Client $who"
    Set-Cap $who
    $watch = [Diagnostics.Stopwatch]::StartNew(); $asked = 0; $askedAt = -1; $low = 0; $placed = $false; $join = $null
    while ($watch.Elapsed.TotalSeconds -lt 300) {
        Start-Sleep 3
        if ($c.HasExited) { throw "$who closed while loading." }
        # A on the left, B beside it (overlapping on a narrow screen).
        if (!$placed) {
            $c.Refresh()
            if ($c.MainWindowHandle -ne [IntPtr]::Zero) {
                $x = if ($who -eq 'A') { 0 } else { [math]::Max(0, [math]::Min($Mp.Width + 16, [DrnMp.NoFocus]::GetSystemMetrics(0) - $Mp.Width)) }
                [DrnMp.NoFocus]::Place($c.MainWindowHandle, $x, 40)
                $placed = $true
            }
        }
        if ((Get-FreeCommitGB) -lt 10) { $low++ } else { $low = 0 }
        if ($low -ge 5) { Stop-Process -Id $c.Id -Force; throw "Memory ran out. Closed $who." }
        # After the window has its place: the watch and the package call run one after the other on a client.
        if (!$join) {
            if (!$placed) { continue }
            Register-Package $who
            $join = Start-JoinWatch $who $label
            Start-Sleep 1
            $mark = Get-LogMark; $asked = 1; $askedAt = $watch.Elapsed.TotalSeconds
            $null = Send-Console $who 'connect local'
        }
        if ((Get-JoinCount) -gt $before) {
            Set-Lag $who
            $focus = [DrnMp.NoFocus]::Foreground()
            if ($focus -eq $c.Id) { See '-' "Client $who's window had the keyboard focus after joining: it should not." }
            See '-' "focus at $who's join: before the start process $hadFocus, now $focus. The user's window $(if ($focus -eq $hadFocus) { 'kept' } else { 'LOST' }) focus."
            # Typed after the join: the saved texture quality overwrites the same setting given on the command line.
            if ($Mp.Low) { $null = Send-Console $who 'r_texture_stream_max_resolution 512' }
            $null = Wait-Ask Server "GameManager.profiles.Get(conn($who).Id).Job" '^(?!ERR|null)\w' 15
            Add-Memory "$who joined"
            # Screenshots are judged, so the game must really have the size asked for.
            $size = "$(Ask $who 'Screen.Width')x$(Ask $who 'Screen.Height')"
            if ($size -match '^(\d+)x(\d+)$' -and $size -ne "$($Mp.Width)x$($Mp.Height)") {
                $c.Refresh(); [DrnMp.NoFocus]::Grow($c.MainWindowHandle, $Mp.Width - [int]$Matches[1], $Mp.Height - [int]$Matches[2]); Start-Sleep 2
                $size = "$(Ask $who 'Screen.Width')x$(Ask $who 'Screen.Height')"
            }
            if ($size -ne "$($Mp.Width)x$($Mp.Height)") { Check '-' "client $who's window has the size asked for" $false "asked $($Mp.Width)x$($Mp.Height), the game has $size" }
            $seconds = [int]$watch.Elapsed.TotalSeconds
            Complete-JoinWatch $join
            # After the join watch, so the two run_csharp calls never wait on each other.
            Assert-NoWorkshop $who
            Assert-PrivateNet $who
            return "$who JOINED after $seconds s"
        }
        # A first join can drop while the client is still loading; asking again then works.
        $dropped = Get-ServerLog $mark "$($Mp[$who])\] disconnected|Unknown Player \[0\] disconnected"
        if ($asked -lt 3 -and ($dropped -or $watch.Elapsed.TotalSeconds - $askedAt -gt 100)) {
            Start-Sleep 5
            $mark = Get-LogMark; $asked++; $askedAt = $watch.Elapsed.TotalSeconds
            $null = Send-Console $who 'connect local'
        }
    }
    throw "$who did not join within 300 s."
}

function Send-Console([string]$who, [string]$command) { Invoke-Cli $who 'instance_console_command' @{ command = $command } }

# A player who leaves and comes back, in a new program each time. In the old one the engine starts our package by itself after a
# 'disconnect' and loads Sandbox's own code beside it: the game goes on using ours, but every run_csharp then finds two types
# called Player and refuses (24 December). The timing of a cold start is noted, not judged: the first joins are.
function Restart-Client([string]$who) {
    $mark = Get-LogMark
    if ($Mp.Procs[$who] -and !$Mp.Procs[$who].HasExited) {
        try { $null = Send-Console $who 'disconnect' } catch { }
        # A client that was not connected logs nothing, so this is short.
        $null = Wait-Until { Get-ServerLog $mark "$($Mp[$who])\] disconnected" } 5
        $null = Stop-Instance $who
    }
    try { $null = Start-TestClient $who 'rejoin' }
    catch {
        if ("$_" -match 'memory|commit') { throw }
        Add-Result 'FAIL' '-' "client $who did not join again" "$_"; return $false
    }
    # Joined is not ready: the profile loads and the pawn spawns a moment later.
    $null = Wait-Ask Server "GameManager.profiles.Get(conn($who).Id).Job" '^(?!ERR|null)\w' 15
    $null = Wait-Ask $who 'me.WorldPosition' '^Vector3' 15
    Start-Sleep 5
    Check-Hud "$who rejoined"
    $true
}

# ---------------------------------------------------------------- join timing and pictures

# One picture of a client's window each second until stopped, on its own thread so the run goes on.
function Start-PictureSeries([string]$who, [string]$tag) {
    $folder = "$($Mp.Stage)\shots"
    $null = New-Item -ItemType Directory -Force $folder
    $stop = [hashtable]::Synchronized(@{ Stop = $false })
    $ps = [powershell]::Create()
    $null = $ps.AddScript({
        param($id, $folder, $tag, $who, $stop, $grab)
        ${function:Get-WindowPicture} = [scriptblock]::Create($grab)
        $watch = [Diagnostics.Stopwatch]::StartNew(); $n = 0
        while (!$stop.Stop -and $n -lt 300) {
            try {
                $p = Get-Process -Id $id -ErrorAction Stop
                $picture = Get-WindowPicture $p.MainWindowHandle
                if ($picture) {
                    $picture.Save(("{0}\series_{1}_{2}_{3:000.0}s_{4:HHmmss}.jpg" -f $folder, $tag, $who, $watch.Elapsed.TotalSeconds, (Get-Date)), [Drawing.Imaging.ImageFormat]::Jpeg)
                    $picture.Dispose()
                }
            } catch { }
            $n++
            $wait = $n * 1000 - $watch.ElapsedMilliseconds
            if ($wait -gt 0) { Start-Sleep -Milliseconds $wait }
        }
    }).AddArgument($Mp.Procs[$who].Id).AddArgument($folder).AddArgument($tag).AddArgument($who).AddArgument($stop).AddArgument((Get-Command Get-WindowPicture).Definition)
    @{ Ps = $ps; Stop = $stop; Async = $ps.BeginInvoke() }
}
function Stop-PictureSeries($series) {
    if (!$series) { return }
    $series.Stop.Stop = $true
    try { $null = $series.Ps.EndInvoke($series.Async) } finally { $series.Ps.Dispose() }
}

# Runs join-watch.cs in the client on its own thread, asking again until the client takes it (it may still be starting).
function Start-JoinWatch([string]$who, [string]$label, [string]$mode = 'join') {
    $source = (Get-Content -LiteralPath "$PSScriptRoot\Scenarios\join-watch.cs" -Raw -Encoding UTF8).Replace('@SECONDS@', '240').Replace('@MODE@', $mode).Replace('@PARTY@', [string][int][bool]$Mp.ExpectParty)
    $path = "$($Mp.Stage)\probes\$who-join-$([guid]::NewGuid().ToString('N').Substring(0, 8)).cs"
    [IO.File]::WriteAllText($path, $source)
    $stop = [hashtable]::Synchronized(@{ Stop = $false })
    $ps = [powershell]::Create()
    $null = $ps.AddScript({
        param($cli, $id, $json, $stop)
        $watch = [Diagnostics.Stopwatch]::StartNew(); $out = ''
        while (!$stop.Stop -and $watch.Elapsed.TotalSeconds -lt 300) {
            $out = (& $cli --connect $id --call run_csharp $json 2>&1 | Out-String).Trim()
            if ($out -match '^"?JOIN ') { break }
            Start-Sleep -Milliseconds 500
        }
        $out
    }).AddArgument("$($Mp.Engine)\bin\managed\sbox-cli.exe").AddArgument($Mp.Procs[$who].Id).AddArgument((ConvertTo-NativeJson @{ path = $path.Replace('\', '/') })).AddArgument($stop)
    $pictures = if ($mode -eq 'join' -and $who -eq 'B' -and ($Mp.Scenario -in 'absent-owner', 'join-load' -or ($Mp.JoinPictures -and $label -eq 'first join'))) { Start-PictureSeries 'B' ($label -replace '[^\w]', '-') }
    @{ Who = $who; Label = $label; Ps = $ps; Stop = $stop; Pictures = $pictures; Async = $ps.BeginInvoke() }
}

# Waits for the watch, ends the pictures and records the result, one row per limit (General 1, 24 December). A reading may
# be one sample (0.1 s) late.
function Complete-JoinWatch($join) {
    if (!$join) { return }
    $out = ''
    try {
        if ($join.Async.AsyncWaitHandle.WaitOne(320000)) { $out = "$(@($join.Ps.EndInvoke($join.Async))[-1])".Trim('"') }
        else { $join.Stop.Stop = $true; $out = 'no answer in 320 s' }
    } catch { $out = $_.Exception.Message } finally {
        Stop-PictureSeries $join.Pictures
    }
    $who = $join.Who
    $title = "join timing $who ($($join.Label))"
    if ($out -notmatch '^JOIN late=(\d) ') { See '-' "$title not measured: $out"; return }
    $late = $Matches[1] -eq '1'
    Add-Content -LiteralPath "$($Mp.Stage)\join-times.csv" -Value "$($Mp.Scenario),$who,$($join.Label),$($out.Substring(5))"
    if ($late) { See '-' "${title}: already connected when the watch began, so the times are too short: $out"; return }
    $times = @{}; foreach ($m in [regex]::Matches($out, '(\w+)=([\d.]+|never)')) { if ($m.Groups[2].Value -ne 'never') { $times[$m.Groups[1].Value] = [double]::Parse($m.Groups[2].Value, [Globalization.CultureInfo]::InvariantCulture) } }
    if ($null -eq $times.spawned -or $null -eq $times.arrival) { Check '-' "${title}: the player is there and the loading screen goes" $false $out; return }
    if ($join.Label -eq 'rejoin') { See '-' "$title, in a new program: $out"; return }
    $slow = @(); $slowData = @()
    foreach ($v in @('health', 'cash', 'bank', 'job', 'wage', 'needs', 'hotbar') + @(if ($Mp.ExpectParty) { 'party' })) {
        $shown = if ($null -ne $times[$v]) { [math]::Round($times[$v] - $times.arrival, 2) } else { 'never' }
        $known = if ($null -ne $times["${v}Data"]) { [math]::Round($times["${v}Data"] - $times.spawned, 2) } else { 'never' }
        if ($shown -eq 'never' -or $shown -gt $(if ($v -eq 'health') { 0.1 } else { 0.6 })) { $slow += "$v $shown" }
        if ($known -eq 'never' -or $known -gt $(if ($v -eq 'health') { 0.1 } else { 1.1 })) { $slowData += "$v $known" }
    }
    Check '-' "${title}: shown when the loading screen goes (health at once, the rest within 0.5 s)" ($slow.Count -eq 0) "$(if ($slow) { "late: $($slow -join ', '). " })$out"
    Check '-' "${title}: known to the client after the player spawns (health at once, the rest within 1 s)" ($slowData.Count -eq 0) "$(if ($slowData) { "late: $($slowData -join ', ')" })"
    Check '-' "${title}: the city never stands bare between the loading screen and the player" ($times.bare -le 0.5) "bare for $($times.bare) s"
    # The arrival screen gives up 2 s after both the player and the end of the engine's own screen (DrnArrival.HudSeconds).
    $held = [math]::Round($times.arrival - [math]::Max($times.spawned, [double]$times.loading), 2)
    Check '-' "${title}: the arrival screen ends because the HUD is complete, not by its 2 s limit" ($held -lt 1.9) "stood $held s after the player and the engine's screen"
}

# After a rejoin or a load: every connected client's HUD must show the server's cash and bank, a job title, and the needs
# bars. Read a few seconds after, before anything has had time to change. The pictures of the two rows are the HUDs.
function Check-Hud([string]$when) {
    foreach ($p in 'A', 'B') {
        try {
            if ((Ask Server "conn($p)") -eq 'null') { continue }
            $held = Get-Money $p
            $hud = 'DrnMoneySnapshot.Read(GameManager.LocalHudEconomy.Item1).Hud'
            $seen = Invoke-Probe $p @("$hud.Item1", "$hud.Item2", 'GameManager.LocalJobTitle', 'DrnSurvival.Available')
            $ok = $seen[0] -eq "$($held.Cash)" -and $seen[1] -eq "$($held.Bank)" -and $seen[2] -notin '', 'null' -and $seen[2] -notlike 'ERR*' -and $seen[3] -eq 'True'
            Check '-' "HUD after ${when}: $p shows the server's cash and bank, a job title and the needs bars" $ok "server cash $($held.Cash) bank $($held.Bank); HUD cash $($seen[0]) bank $($seen[1]) job $($seen[2]) needs $($seen[3])"
        } catch { See '-' "HUD after ${when}: $p could not be read: $($_.Exception.Message)" }
    }
}

function Stop-Instance([string]$who) {
    $p = $Mp.Procs[$who]
    if (!$p -or $p.HasExited) { return }
    # A program that is already closing answers on stderr, which would stop the whole run.
    try { $null = Send-Console $who 'quit' } catch { Write-Warning "$who did not take quit: $($_.Exception.Message)" }
    if (!$p.WaitForExit(20000)) { Stop-Process -Id $p.Id -Force; "$who did not close in 20 s; stopped pid $($p.Id)" } else { "$who closed" }
}
function Stop-Run {
    'B', 'A', 'Server' | ForEach-Object { Stop-Instance $_ }
    Remove-Stage
}

# Keeps the small results of the stage (of this run, or of one left behind by -Keep), then deletes it. The run's test
# saves, which the engine writes under its own data folder, move into the results too.
function Remove-Stage {
    # Before Initialize-Run has finished there is no stage; never build a path from an empty folder.
    if (!$Mp.Out) { return }
    if ($Mp.RealTemp) { $env:TEMP = $env:TMP = $Mp.RealTemp; $Mp.RealTemp = $null }
    $stage = "$($Mp.Out)\stage"
    if (!(Test-Path -LiteralPath $stage)) { return }
    $old = @(Get-ChildItem -LiteralPath $stage -Filter drnmp*.sbproj | ForEach-Object BaseName)[0]
    # A new run that has not copied anything yet must not inherit the results of the one before it.
    $results = "$($Mp.Out)\results"
    # The results before these stay too (the clean-client run shares this folder), the newest five of them.
    if (Test-Path -LiteralPath "$results\results.md") {
        $kept = "$($Mp.Out)\earlier"
        $null = New-Item -ItemType Directory -Force $kept
        Move-Item -LiteralPath $results -Destination "$kept\$((Get-Item -LiteralPath "$results\results.md").LastWriteTime.ToString('yyyyMMdd-HHmmss'))"
        Get-ChildItem -LiteralPath $kept -Directory | Sort-Object Name -Descending | Select-Object -Skip 5 | Remove-Item -Recurse -Force
    }
    Remove-Item -LiteralPath $results -Recurse -Force -ErrorAction SilentlyContinue
    $null = New-Item -ItemType Directory -Force $results, "$($Mp.Out)\history"
    Get-ChildItem -LiteralPath $stage -File | Where-Object { $_.Extension -in '.md', '.csv', '.out', '.err', '.json', '.txt' } |
        Copy-Item -Destination $results
    if (Test-Path -LiteralPath "$stage\probes") { Copy-Item -LiteralPath "$stage\probes" -Destination "$results\probes" -Recurse }
    Copy-Shots
    if ($old) {
        if (Test-Path -LiteralPath "$results\results.md") { Copy-Item "$results\results.md" "$($Mp.Out)\history\$old.md" -Force }
        $data = "$($Mp.Engine)\data\local\$old"
        if (Test-Path -LiteralPath $data) { Move-Item -LiteralPath $data "$results\data" }
    }
    try {
        Remove-Item -LiteralPath $stage -Recurse -Force
        Remove-Item -LiteralPath "$($Mp.Out)\client" -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath "$($Mp.Repo)\.data_drn\tmp\multiplayer" -Recurse -Force -ErrorAction SilentlyContinue
        "Results kept in $results. The stage was deleted." | Write-Host
    } catch { Write-Warning "Could not delete $stage (is a run from -Keep still up?): $($_.Exception.Message)" }
}

# Temporary files of this script and of the programs it starts go under .data_drn too. Call after taking the build lock,
# which stays in the real %TEMP%.
function Use-RunTemp {
    $Mp.RealTemp = $env:TEMP
    $temp = "$($Mp.Repo)\.data_drn\tmp\multiplayer"
    $null = New-Item -ItemType Directory -Force $temp
    $env:TEMP = $env:TMP = $temp
}

function Restart-Server {
    Stop-Instance 'Server'
    Copy-Item "$($Mp.Stage)\server.out" "$($Mp.Stage)\server-before-restart.out" -Force
    Start-TestServer
}

# ---------------------------------------------------------------- asking the game

# Runs probe lines (see Probe.cs) on Server, A or B and returns one result string per line.
function Invoke-Probe([string]$who, [string[]]$lines) {
    $source = Get-Content -LiteralPath "$PSScriptRoot\Probe.cs" -Raw -Encoding UTF8
    $quoted = ($lines | ForEach-Object { '@"' + $_.Replace('"', '""') + '"' }) -join ', '
    $path = "$($Mp.Stage)\probes\$who-$([guid]::NewGuid().ToString('N').Substring(0, 8)).cs"
    [IO.File]::WriteAllText($path, $source.Replace('__LINES__', $quoted))
    $out = Invoke-Cli $who 'run_csharp' @{ path = $path.Replace('\', '/') }
    , @($out -split "`r?`n")
}

# One expression, one answer.
function Ask([string]$who, [string]$expression) { (Invoke-Probe $who @($expression))[0] }

# Waits until the answer matches the pattern, then returns the last answer either way.
function Wait-Ask([string]$who, [string]$expression, [string]$pattern, [int]$seconds = 20) {
    $script:last = ''
    $null = Wait-Until { $script:last = Ask $who $expression; $script:last -match $pattern } $seconds
    $script:last
}

function Get-Money([string]$who) {
    $v = Invoke-Probe 'Server' @("GameManager.profiles.Get(conn($who).Id).Balance", "GameManager.profiles.Get(conn($who).Id).Cash")
    [pscustomobject]@{ Bank = [long]$v[0]; Cash = [long]$v[1] }
}
function Get-PlayerJob([string]$who) { Ask 'Server' "GameManager.profiles.Get(conn($who).Id).Job" }

# ---------------------------------------------------------------- results

# Status: PASS, FAIL, SEE (a person has to look or press a real key); 95-not-scripted adds KEYS, STAFF, RELEASE, SETUP.
# ---------------------------------------------------------------- screenshots

Add-Type -AssemblyName System.Drawing
Add-Type -Namespace DrnMp -Name Shot -MemberDefinition @'
[StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
[DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr window, out RECT rect);
[DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr window, IntPtr hdc, uint flags);
[DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr window);
[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
'@

# Without this Windows reports a scaled size for the game's window on a scaled desktop, and the picture is cut.
$null = [DrnMp.Shot]::SetProcessDPIAware()

# The picture the window is showing, asked of Windows: nothing is activated or moved. $null when there is none to be had
# (no window on this desktop, a hung program, or a single flat colour, which is what a failed capture looks like).
function Get-WindowPicture([IntPtr]$window) {
    if ($window -eq [IntPtr]::Zero -or [DrnMp.Shot]::IsHungAppWindow($window)) { return }
    $r = New-Object DrnMp.Shot+RECT
    if (![DrnMp.Shot]::GetClientRect($window, [ref]$r) -or $r.Right -lt 64 -or $r.Bottom -lt 64) { return }
    $picture = New-Object Drawing.Bitmap $r.Right, $r.Bottom
    $g = [Drawing.Graphics]::FromImage($picture)
    $hdc = $g.GetHdc()
    # 1: the client area only; 2: what the compositor has, which covers GPU-drawn windows.
    $ok = [DrnMp.Shot]::PrintWindow($window, $hdc, 3)
    $g.ReleaseHdc($hdc); $g.Dispose()
    if ($ok) {
        $first = $picture.GetPixel(0, 0).ToArgb()
        foreach ($i in 1..7) { foreach ($j in 1..7) { if ($picture.GetPixel([int]($r.Right * $i / 8), [int]($r.Bottom * $j / 8)).ToArgb() -ne $first) { return $picture } } }
    }
    $picture.Dispose()
}

# The engine's own render of the client's view, for when the window gives nothing. Not the `screenshot` command: that one
# also puts every picture into the user's Steam screenshot library.
function Get-RenderedPicture([string]$who) {
    if ($Mp.RenderShotMisses -ge 3) { return }
    $folder = "$($Mp.Engine)\screenshots"
    $since = Get-Date
    $null = Send-Console $who "screenshot_highres $($Mp.Width) $($Mp.Height)"
    $script:shot = $null
    $null = Wait-Until { $script:shot = Get-ChildItem -LiteralPath $folder -Filter *.png -ErrorAction SilentlyContinue | Where-Object LastWriteTime -ge $since | Select-Object -Last 1; $script:shot } 5
    if (!$script:shot) { $Mp.RenderShotMisses++; return }
    $bytes = [IO.File]::ReadAllBytes($script:shot.FullName)
    Remove-Item -LiteralPath $script:shot.FullName -Force
    New-Object Drawing.Bitmap (New-Object IO.MemoryStream (, $bytes))
}

# A picture that is missing, the wrong size or left over from an earlier screen fails the run: nothing could be judged.
function Add-ShotFault([string]$who, [string]$rows, [string]$why) {
    $Mp.Results.Add([pscustomobject]@{ Status = 'FAIL'; Rows = $rows; Scenario = $Mp.Scenario; Name = "picture of $who"; Detail = $why })
    Write-Host ("FAIL    [{0}] picture of {1} :: {2}" -f $rows, $who, $why)
}
if (!$Mp.LastShot) { $Mp.LastShot = @{} }

# One picture from each running client, named by the result it belongs to. A missed picture never stops the run.
function Save-Shots([string]$status, [string]$rows) {
    if (!$Mp.Stage -or !(Test-Path -LiteralPath $Mp.Stage)) { return }
    $folder = "$($Mp.Stage)\shots"
    $null = New-Item -ItemType Directory -Force $folder
    $name = "{0:0000}_{1}_{2}_{3}" -f $Mp.Results.Count, ($rows -replace '[^\w,\-]', ''), $status, $Mp.Scenario
    if ($name.Length -gt 100) { $name = $name.Substring(0, 100) }
    foreach ($who in 'A', 'B') {
        try {
            $p = $Mp.Procs[$who]
            if (!$p -or $p.HasExited) { continue }
            $p.Refresh()
            $picture = Get-WindowPicture $p.MainWindowHandle
            if (!$picture) { $picture = Get-RenderedPicture $who }
            if (!$picture) { $Mp.ShotsMissed++; Add-ShotFault $who $rows 'missing: the window and the game gave none'; continue }
            if ($picture.Width -ne $Mp.Width -or $picture.Height -ne $Mp.Height) {
                # It had this size at the join, so someone resized the window: said once per client and scenario, not as a
                # failure of every picture after it.
                if (!$Mp.Disturbed) { $Mp.Disturbed = @{} }
                if (!$Mp.Disturbed["$who $($Mp.Scenario)"]) {
                    $Mp.Disturbed["$who $($Mp.Scenario)"] = $true
                    $why = "window $who disturbed: it is $($picture.Width)x$($picture.Height), asked $($Mp.Width)x$($Mp.Height). Judge this scenario's results with that in mind."
                    $Mp.Results.Add([pscustomobject]@{ Status = 'SEE'; Rows = $rows; Scenario = $Mp.Scenario; Name = $why; Detail = '' })
                    Write-Host "SEE     [$rows] $why"
                }
            }
            $file = "$folder\${name}_$who.jpg"
            $picture.Save($file, [Drawing.Imaging.ImageFormat]::Jpeg)
            $picture.Dispose()
            # The very same bytes as in an earlier scenario means the window stopped drawing.
            $hash = (Get-FileHash -LiteralPath $file -Algorithm MD5).Hash
            $last = $Mp.LastShot[$who]
            if ($last -and $last.Hash -eq $hash -and $last.Scenario -ne $Mp.Scenario) { Add-ShotFault $who $rows "old: the same picture as in $($last.Scenario)" }
            $Mp.LastShot[$who] = @{ Hash = $hash; Scenario = $Mp.Scenario }
        } catch { $Mp.ShotsMissed++; Add-ShotFault $who $rows "missing: $($_.Exception.Message)" }
    }
}

# Puts the pictures where the results are read from (after the stage's small files, or while the run stays up).
function Copy-Shots {
    if (!$Mp.Stage -or !(Test-Path -LiteralPath "$($Mp.Stage)\shots")) { return }
    $to = "$($Mp.Out)\results\shots"
    Remove-Item -LiteralPath $to -Recurse -Force -ErrorAction SilentlyContinue
    $null = New-Item -ItemType Directory -Force $to
    Copy-Item -Path "$($Mp.Stage)\shots\*" -Destination $to
    "Screenshots: $(@(Get-ChildItem -LiteralPath $to).Count) in $to$(if ($Mp.ShotsMissed) { " ($($Mp.ShotsMissed) missed)" })" | Write-Host
}

function Add-Result([string]$status, [string]$rows, [string]$name, [string]$detail) {
    $Mp.Results.Add([pscustomobject]@{ Status = $status; Rows = $rows; Scenario = $Mp.Scenario; Name = $name; Detail = $detail })
    if ($status -eq 'FAIL' -or ($status -eq 'SEE' -and $name -match '(?i)screenshot|picture|\bshot\b')) { Save-Shots $status $rows }
    "{0,-7} [{1}] {2}{3}" -f $status, $rows, $name, $(if ($detail) { " :: $detail" }) | Write-Host
}
function Check([string]$rows, [string]$name, $condition, [string]$detail = '') {
    Add-Result $(if ($condition) { 'PASS' } else { 'FAIL' }) $rows $name $detail
}
function Expect([string]$rows, [string]$name, [string]$answer, [string]$pattern) {
    Check $rows $name ($answer -match $pattern -and $answer -notmatch '^ERR:') $answer
}
function See([string]$rows, [string]$instruction) { Add-Result 'SEE' $rows $instruction '' }

function Save-Results {
    $out = "$($Mp.Stage)\results.md"
    foreach ($line in @([DrnMp.NoFocus]::Guarded)) { See '-' "A test client took the keyboard focus: $line" }
    [DrnMp.NoFocus]::Guarded.Clear()
    $lines = @("# Two-player scripted run", '', "Run ``$($Mp.Run)``, $(Get-Date -Format 'yyyy-MM-dd HH:mm'). Scripted requests, not real key presses.", '',
        '| Status | Rows | Scenario | Check | What came back |', '|---|---|---|---|---|')
    $lines += $Mp.Results | ForEach-Object { "| $($_.Status) | $($_.Rows) | $($_.Scenario) | $($_.Name) | $(([string]$_.Detail).Replace('|', '/')) |" }
    $lines += '', (($Mp.Results | Group-Object Status | ForEach-Object { "$($_.Name) $($_.Count)" }) -join ', ')
    $memory = "$($Mp.Stage)\memory.csv"
    if (Test-Path $memory) {
        $lines += '', '## Memory', '', "Limit: $(if ($Mp.CapGB) { "$($Mp.CapGB) GB" } else { 'none' }). Every sample is in memory.csv.", '',
            '| Process | Most physical MB at a sample | Most private MB at a sample |', '|---|---|---|'
        $lines += Import-Csv -LiteralPath $memory | Group-Object who | ForEach-Object {
            "| $($_.Name) | $(($_.Group | ForEach-Object { [int]$_.workingMB } | Measure-Object -Maximum).Maximum) | $(($_.Group | ForEach-Object { [int]$_.privateMB } | Measure-Object -Maximum).Maximum) |"
        }
    }
    [IO.File]::WriteAllLines($out, $lines)
    $out
}

# Runs a whole C# method body from a file (for steps that need several lines) and returns its text.
function Invoke-Script([string]$who, [string]$file, [hashtable]$tokens = @{}) {
    $source = Get-Content -LiteralPath $file -Raw -Encoding UTF8
    foreach ($k in $tokens.Keys) { $source = $source.Replace("@$k@", $tokens[$k]) }
    $path = "$($Mp.Stage)\probes\$who-$([guid]::NewGuid().ToString('N').Substring(0, 8)).cs"
    [IO.File]::WriteAllText($path, $source)
    Invoke-Cli $who 'run_csharp' @{ path = $path.Replace('\', '/') }
}

# Sends the same expression from A and B at the same moment (2 s from now), for races between players.
function Invoke-Race([string]$expression, [string]$forB = $expression) {
    $at = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() + 4000
    $source = Get-Content -LiteralPath "$PSScriptRoot\Probe.cs" -Raw -Encoding UTF8
    $running = foreach ($who in 'A', 'B') {
        $mine = if ($who -eq 'A') { $expression } else { $forB }
        $quoted = (@("at($at)", $mine) | ForEach-Object { '@"' + $_.Replace('"', '""') + '"' }) -join ', '
        $path = "$($Mp.Stage)\probes\race-$who-$at.cs"
        [IO.File]::WriteAllText($path, $source.Replace('__LINES__', $quoted))
        $json = ConvertTo-NativeJson @{ path = $path.Replace('\', '/') }
        Start-Process "$($Mp.Engine)\bin\managed\sbox-cli.exe" "--connect $($Mp.Procs[$who].Id) --call run_csharp $json" `
            -WindowStyle Hidden -PassThru -RedirectStandardOutput "$path.out"
    }
    $running | Wait-Process -Timeout 60
    'A', 'B' | ForEach-Object { (Get-Content -LiteralPath "$($Mp.Stage)\probes\race-$_-$at.cs.out" -Raw).Trim() -replace "`r?`n", ' / ' }
}

function Set-Lag([string]$who) {
    if ($Mp.Lag -or $Mp.Loss) { "$who network: $(Invoke-Script $who "$PSScriptRoot\lag.cs" @{ LAG = $Mp.Lag; LOSS = $Mp.Loss })" | Write-Host }
}

# Stand at a door and buy its property through the player's own quote and confirmation. Answers the quote line.
function Buy-Door([string]$who, [string]$door) {
    $stood = Ask $who "stand($door)"
    $null = Ask $who 'watch(GameManager.PropertyQuoteReply)'
    $null = Ask $who 'GameManager.RequestPropertyQuote(new)'
    Start-Sleep 3
    $quote = Ask $who 'seen(GameManager.PropertyQuoteReply)'
    # NotForSale with no title is the server's aim missing the door: say where the player stood and what the server has.
    if ($quote -notmatch '~ None$') {
        Write-Host "  $who at ${door}: $stood; server health $(Ask Server "player($who).Health"), position $(Ask Server "player($who).WorldPosition")"
    }
    $code = @($quote -split ' ~ ')[1]
    if ($code -and $code -ne [guid]::Empty.ToString()) {
        Start-Sleep 1
        $null = Ask $who "GameManager.ConfirmPropertyPurchase('$code')"
        Start-Sleep 3
    }
    $quote
}

# The goods stores follow their building's owner: A buys North Market's street door once.
function Buy-Store {
    $building = "find(DrnPropertyDoorStatus).where('GroupId', 'downtown.trade_door020').first"
    if ((Ask Server "$building.OwnerSteamId") -eq $Mp.A) { return 'already owned' }
    $mark = Get-LogMark
    $quote = Buy-Door A $building
    $null = Wait-Until { Get-ServerLog $mark 'premises downtown\.trade_door020 owner is now' } 20
    $quote
}
