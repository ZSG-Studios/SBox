# Editor snapshot (QA, 2026-12-18): one shared copy of committed code for editor checks.
# Other roles' saves in the shared working folder hotload into an editor that runs on it. Open this copy instead:
# the check sees only what is committed at -Ref, plus the compiled assets the editor needs from the working tree.
# One folder for everyone (%TEMP%\drn-editor-snapshot\shared), safe because only the editor-lock holder may run this
# or open it. It is updated in place: only changed files are copied, removed files are deleted, and the editor's
# .sbox cache is kept, so only the first open pays the cold compile.
# Never copies .drn-data, .claude or .git. Never starts or touches any running s&box process.
# Windows PowerShell 5.1 compatible.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidatePattern('^[a-z][a-z0-9-]{1,31}$')] [string]$Role,
    [string]$Ref = 'HEAD',
    # Start sbox-dev on the snapshot minimised and without activation (CLAUDE.md 0609c4a: the editor never gets focus).
    [switch]$Launch,
    [string]$Editor = 'C:/Program Files (x86)/Steam/steamapps/common/sbox/sbox-dev.exe'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$started = Get-Date

# 0. Only the lock holder may touch the shared copy.
$lock = Join-Path (Split-Path $root) '.drn-editor.lock'
$holder = if (Test-Path -LiteralPath $lock) { (Get-Content -LiteralPath $lock -Raw).Trim() } else { $null }
# Roles write their name in different forms ("Theme", "DRN · UI City"); compare letters and digits only, ignoring case.
$norm = { param($s) ($s -replace '[^A-Za-z0-9]', '').ToLowerInvariant() }
$held = if ($holder) { & $norm $holder } else { '' }
$mine = & $norm $Role
if (-not $held -or -not ($held -eq $mine -or $held.EndsWith($mine) -or $held -eq "drn$mine")) {
    $who = if ($holder) { "'$holder'" } else { 'nobody' }
    Write-Output "EditorSnapshot refused: $lock is held by $who, not '$Role'. Claim the lock first (create-only, containing your role name)."
    exit 1
}

$commit = (& git -C $root rev-parse --verify "$Ref^{commit}").Trim()
if ($LASTEXITCODE -ne 0 -or -not $commit) { throw "Unknown ref $Ref" }

$base = Join-Path $env:TEMP 'drn-editor-snapshot'
$dest = Join-Path $base 'shared'
$staging = Join-Path $base 'staging'

# An editor on the snapshot holds its files open, so a refresh would fail half-way (robocopy 11). Refuse first.
$holders = @(Get-CimInstance Win32_Process -Filter "Name = 'sbox-dev.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -and $_.CommandLine.IndexOf($base, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
if ($holders.Count) {
    Write-Output "EditorSnapshot refused: sbox-dev (pid $(($holders | ForEach-Object ProcessId) -join ', ')) has the snapshot open in $dest."
    Write-Output 'Close the editor first (end your editor turn), then run EditorSnapshot again to refresh it. Never close an editor you did not start.'
    exit 2
}

# robocopy with its error lines kept: exit codes 8 and above are failures, printed with the paths it could not copy.
function Invoke-Robocopy([string]$what, [string[]]$arguments) {
    $out = @(& robocopy @arguments)
    $code = $LASTEXITCODE
    if ($code -ge 8) {
        # Retries repeat each error with a new timestamp: drop it and show each failing path once.
        $errors = @($out | Where-Object { $_ -match 'ERROR \d+|^\s*\S.*\\' } |
            ForEach-Object { ($_ -replace '^\s*\d{4}/\d\d/\d\d \d\d:\d\d:\d\d ', '').Trim() } | Select-Object -Unique -First 20)
        $errors | ForEach-Object { Write-Output "[robocopy $what] $_" }
        throw "robocopy $what failed (exit $code). If files are locked, close any editor using $dest and run again."
    }
    $global:LASTEXITCODE = 0
}
New-Item -ItemType Directory -Force $dest | Out-Null
if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
New-Item -ItemType Directory -Force $staging | Out-Null

# 1. Committed tree at $Ref into staging. tar keeps the commit time on every file, so unchanged files compare equal.
$archive = Join-Path $base 'staging.tar'
& git -C $root archive --format=tar -o $archive $commit
if ($LASTEXITCODE -ne 0) { throw 'git archive failed' }
# Windows' own bsdtar: from Git Bash, PATH finds Git's GNU tar first, which reads "C:" as a remote host.
& (Join-Path $env:SystemRoot 'System32\tar.exe') -x -f $archive -C $staging
if ($LASTEXITCODE -ne 0) { throw 'tar failed' }
Remove-Item -LiteralPath $archive -Force

# 2. Compiled assets that git ignores (*.vmdl_c, *.vtex_c, *.generated.*): the editor recompiles missing ones and
#    reports FAILs for sources it cannot build, so take the working tree's. Tracked files from step 1 win (/XC /XN /XO).
Invoke-Robocopy 'Assets' @((Join-Path $root 'Assets'), (Join-Path $staging 'Assets'), '*_c', '*.generated.*', '/S', '/XC', '/XN', '/XO', '/NFL', '/NDL', '/NJH', '/NJS', '/NP', '/R:1', '/W:1')

# 3. Mirror staging into the shared copy: copy changed files, delete removed ones, keep the editor's .sbox cache.
Invoke-Robocopy 'mirror' @($staging, $dest, '/MIR', '/XD', '.sbox', '/NFL', '/NDL', '/NJH', '/NJS', '/NP', '/R:1', '/W:1')
Remove-Item -LiteralPath $staging -Recurse -Force

# 4. Package cache: cloud references the project resolves at open. Copied once; build and transient are the editor's.
$sboxFrom = Join-Path $root '.sbox'
$sboxTo = Join-Path $dest '.sbox'
if (-not (Test-Path (Join-Path $sboxTo 'cloud.db')) -and (Test-Path $sboxFrom)) {
    & robocopy $sboxFrom $sboxTo cloud.db cloud_references.json project.json /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
    & robocopy (Join-Path $sboxFrom 'cloud') (Join-Path $sboxTo 'cloud') /S /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy .sbox failed ($LASTEXITCODE)" }
}
Set-Content -LiteralPath (Join-Path $dest 'SNAPSHOT.txt') -Encoding utf8 -Value "commit $commit`nrole $Role`ntaken $(Get-Date -Format o)"

$seconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 1)
$project = Join-Path $dest 'darkrp_next.sbproj'
Write-Output "Shared snapshot at $($commit.Substring(0,7)) for $Role in $seconds s: $dest"
if (-not $Launch) {
    Write-Output "Launch with -Launch (minimised, never focused), then drive it only with sbox-cli run from $dest; release the lock when done."
    exit 0
}
# User decision (2026-12-19, "Yes, run alongside"): our editor may run beside the user's own editors on other projects.
# Refuse only when a running sbox-dev already has a DarkRP Next project open (ours or a stray), and list the others so
# the caller knows which pids are never to be touched. Drive ours only with sbox-cli --connect <our pid>.
$running = @(Get-CimInstance Win32_Process -Filter "Name = 'sbox-dev.exe'" -ErrorAction SilentlyContinue)
$ours = @($running | Where-Object { $_.CommandLine -and ($_.CommandLine -match 'drn-editor-snapshot|darkrp_next') })
if ($ours.Count -gt 0) {
    Write-Output "EditorSnapshot -Launch refused: a DarkRP Next editor is already running (pid $(($ours | ForEach-Object ProcessId) -join ', ')). Never touch an editor you did not start."
    exit 1
}
foreach ($other in ($running | Where-Object { $ours -notcontains $_ })) {
    Write-Output "Note: sbox-dev pid $($other.ProcessId) is the user's editor on another project. Never connect to, stop or focus it."
}
# The editor starts on its own hidden Windows desktop (WinSta0\drn-editor, Coordinator 2026-12-19): a window there can
# never become the foreground window on the user's desktop, so it cannot take their keyboard or mouse. Minimising alone
# was not enough (Downtown's R1 launches came to the front twice). Rendering, play mode, sbox-cli --connect and
# ui_screenshot all work from the hidden desktop (Coordinator test at dab8e15). SW_SHOWMINNOACTIVE stays as a second guard.
Add-Type -Namespace DrnQa -Name NoFocus -MemberDefinition @'
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct STARTUPINFO { public int cb; public string lpReserved, lpDesktop, lpTitle; public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags; public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError; }
[StructLayout(LayoutKind.Sequential)]
public struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool CreateProcess(string app, System.Text.StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, int flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
[DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern IntPtr CreateDesktop(string name, IntPtr dev, IntPtr mode, int flags, uint access, IntPtr sa);
[DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hWnd, int cmd);
[DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern bool LockSetForegroundWindow(uint code);
public static int Start(string exe, string args, string dir)
{
    if (CreateDesktop("drn-editor", IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero) == IntPtr.Zero)
        throw new System.ComponentModel.Win32Exception();
    var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(si); si.dwFlags = 1; si.wShowWindow = 7; si.lpDesktop = "WinSta0\\drn-editor";
    PROCESS_INFORMATION pi;
    if (!CreateProcess(exe, new System.Text.StringBuilder("\"" + exe + "\" " + args), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, dir, ref si, out pi))
        throw new System.ComponentModel.Win32Exception();
    CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
    return pi.dwProcessId;
}
'@
# Also block programmatic focus changes while it loads (LSFW_LOCK): tested with a Win32 app, the launched window
# otherwise still became the foreground window even though minimised. The user's own clicks and Alt still work.
[void][DrnQa.NoFocus]::LockSetForegroundWindow(1)
try {
$editorId = [DrnQa.NoFocus]::Start($Editor, "-project `"$project`" -mcp", (Split-Path $Editor))
Write-Output "Started sbox-dev (pid $editorId) on the hidden desktop drn-editor; it can never take focus. Drive it only with: sbox-cli --connect $editorId (run from $dest). Never a bare --call: other editors may be open."
# Memory log (Coordinator, 2026-12-18: the editor once ran the PC out of memory with extra scene cameras): a hidden
# PowerShell writes the editor's private memory and working set once a minute until it exits, so steady growth shows
# before a crash. It only reads the process; it ends by itself with the editor.
$memoryLog = Join-Path $base 'memory.log'
$watch = "`$p=$editorId; while (`$e = Get-Process -Id `$p -ErrorAction SilentlyContinue) { " +
    "'{0:u} pid {1} private {2:N0} MB working set {3:N0} MB' -f (Get-Date), `$p, (`$e.PrivateMemorySize64/1MB), (`$e.WorkingSet64/1MB) | " +
    "Add-Content -LiteralPath '$($memoryLog.Replace("'", "''"))'; Start-Sleep -Seconds 60 }"
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($watch))
$watcher = Start-Process powershell -WindowStyle Hidden -PassThru -ArgumentList @('-NoProfile', '-NonInteractive', '-EncodedCommand', $encoded)
Write-Output "Memory: once a minute to $memoryLog (watcher pid $($watcher.Id), stops with the editor)."
# Second guard, kept from the minimised launch: for two minutes, minimise any window it shows again without activating it
# (SW_SHOWMINNOACTIVE) and warn if it is ever the foreground window. On the hidden desktop this process usually cannot see
# the editor's window (MainWindowHandle stays zero), so the loop normally does nothing; it only matters if the desktop
# could not be used. Nothing here touches input. ui_screenshot renders on the hidden desktop (Coordinator test at dab8e15).
$until = (Get-Date).AddMinutes(2)
while ((Get-Date) -lt $until) {
    $process = Get-Process -Id $editorId -ErrorAction SilentlyContinue
    if (-not $process) { Write-Output "sbox-dev (pid $editorId) exited."; exit 1 }
    $window = $process.MainWindowHandle
    if ($window -ne [IntPtr]::Zero -and -not [DrnQa.NoFocus]::IsIconic($window)) { [void][DrnQa.NoFocus]::ShowWindowAsync($window, 7) }
    if ($window -ne [IntPtr]::Zero -and [DrnQa.NoFocus]::GetForegroundWindow() -eq $window -and -not $warned) {
        $warned = $true
        Write-Output 'WARNING: the editor window became the foreground window. Stop the turn; do not send it input.'
    }
    Start-Sleep -Milliseconds 500
}
} finally { [void][DrnQa.NoFocus]::LockSetForegroundWindow(2) }
Write-Output "Release the lock and message the next role when done. Stop only pid $editorId (the editor you started)."
exit 0
