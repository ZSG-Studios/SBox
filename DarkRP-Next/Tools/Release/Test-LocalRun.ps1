<#
.SYNOPSIS
    Runs Start-LocalServer.ps1 and Start-LocalClient.ps1 against stand-in programs. No s&box process is started.

.DESCRIPTION
    Builds a throwaway "engine" under .data_drn\test\platform\localrun with tiny stand-ins for sbox-server.exe,
    sbox.exe and sbox-cli.exe, then stages the working tree, starts, sends a command, joins a -Play client and stops
    both. It proves the scripts' own steps (staging, arguments, records, quit then force), not the engine. The automated
    client mode (no -Play) and what the windows look like need a real game and are not covered. Windows PowerShell 5.1.
#>
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path $PSScriptRoot) 'DataRoot.ps1')
$drnTemp = Use-DrnTemp platform
$work = Get-DrnData test 'platform\localrun'
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
$engine = "$work\engine"; $managed = "$engine\bin\managed"; $out = "$work\run"
$null = New-Item -ItemType Directory -Force $managed, $out
$script:passed = 0; $script:failed = 0
function Check([string]$Name, [bool]$Ok, [string]$Detail) {
    if ($Ok) { $script:passed++; Write-Host "PASS $Name" } else { $script:failed++; Write-Host "FAIL $Name $Detail" }
}

# Stand-ins. The game ones are windowless programs, so this test opens nothing on the desktop and takes no focus.
# Each game process records its arguments and waits for quit-<its pid>; sbox-cli writes that file for "quit",
# and writes "join" for "connect local", which the server stand-in turns into a join line in its log.
$game = @'
using System; using System.IO; using System.Threading;
class P { static void Main(string[] args) {
  string dir = AppDomain.CurrentDomain.BaseDirectory; int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
  string name = System.Diagnostics.Process.GetCurrentProcess().ProcessName;
  File.WriteAllText(Path.Combine(dir, name + ".args"), Environment.CommandLine);
  if (name == "sbox-server") {
    string data = Path.Combine(dir, "data", "local", "drnlocalmp", "darkrp"); Directory.CreateDirectory(data);
    File.WriteAllText(Path.Combine(data, "settings.json"), "{}"); File.WriteAllText(Path.Combine(data, "run-" + pid + ".json"), "{}");
    Console.WriteLine("game.load success"); Console.Out.Flush(); }
  var end = DateTime.UtcNow.AddMinutes(3);
  while (DateTime.UtcNow < end && !File.Exists(Path.Combine(dir, "quit-" + pid))) {
    if (name == "sbox-server" && File.Exists(Path.Combine(dir, "join"))) { File.Delete(Path.Combine(dir, "join")); Console.WriteLine("Tester joined in 1s"); Console.Out.Flush(); }
    Thread.Sleep(100);
  }
} }
'@
$cli = @'
using System; using System.IO;
class P { static void Main(string[] a) {
  string root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", ".."));
  File.AppendAllText(Path.Combine(root, "cli.log"), string.Join(" ", a) + "\n");
  if (a.Length > 3 && a[3] == "instance_status") Console.WriteLine("{\"game\":\"local.drnlocalmp\"}");
  if (a.Length > 4 && a[4] == "{\"command\":\"quit\"}" && !File.Exists(Path.Combine(root, "ignore-quit"))) File.WriteAllText(Path.Combine(root, "quit-" + a[1]), "");
  if (a.Length > 4 && a[4].Replace("\\u0020", " ") == "{\"command\":\"connect local\"}") File.WriteAllText(Path.Combine(root, "join"), "");
} }
'@
Add-Type -TypeDefinition $game -OutputAssembly "$engine\sbox-server.exe" -OutputType WindowsApplication
Copy-Item "$engine\sbox-server.exe" "$engine\sbox.exe"
Add-Type -TypeDefinition $cli -OutputAssembly "$managed\sbox-cli.exe" -OutputType ConsoleApplication
[IO.File]::WriteAllText("$managed\Sandbox.Compiling.dll", '')

# Waits on the child PowerShell only: a pipeline would also wait for the server it leaves running.
$script:step = 0
function Run([string]$Script, [string[]]$ScriptArgs) {
    $script:step++
    $log = "$work\step$($script:step).log"
    $all = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot $Script)) + $ScriptArgs + @('-SboxDir', $engine, '-OutputRoot', $out)
    $line = ($all | ForEach-Object { if ($_ -match '[\s&]') { "`"$_`"" } else { $_ } }) -join ' '
    $p = Start-Process powershell.exe -ArgumentList $line -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    $null = $p.Handle
    if (-not $p.WaitForExit(120000)) { $p.Kill(); throw "$Script did not return." }
    [pscustomobject]@{ Code = $p.ExitCode; Text = (@(Get-Content -LiteralPath $log, "$log.err") -join "`n") }
}
try {
    $r = Run 'Start-LocalServer.ps1' @('-WorkingTree', '-Start', '-AllowUncompiled')
    Check 'server: working tree staged and started' ($r.Code -eq 0 -and $r.Text -match 'LOCAL SERVER UP') $r.Text
    $stage = "$out\worktree"
    Check 'server: copy is local.drnlocalmp with a private lobby' ((Test-Path "$stage\drnlocalmp.sbproj") -and -not (Test-Path "$stage\darkrp_next.sbproj") -and
        [IO.File]::ReadAllText("$stage\Code\Roleplay\Modules\Hosting\DrnHostLobby.cs") -match 'LobbyPrivacy\.Private, Hidden = true')
    $serverArgs = [IO.File]::ReadAllText("$engine\sbox-server.args")
    Check 'server: -mcp, three ports and a password' ($serverArgs -match '-mcp' -and $serverArgs -match '\+net_local_port (\d+) \+port (\d+) \+net_query_port (\d+)' -and
        [int]$Matches[2] -eq [int]$Matches[1] + 1 -and $serverArgs -match '\+sv_password [0-9a-f]{32}') $serverArgs
    $record = "$out\server.pid"; $serverPid = ((Get-Content $record -Raw) -split '\|')[0]

    $r = Run 'Start-LocalServer.ps1' @('-Command', 'rp_status one two')
    Check 'server: command with spaces arrives whole' ($r.Code -eq 0 -and [IO.File]::ReadAllText("$engine\cli.log").Contains("--connect $serverPid --call instance_console_command {`"command`":`"rp_status\u0020one\u0020two`"}")) ([IO.File]::ReadAllText("$engine\cli.log"))
    $r = Run 'Start-LocalServer.ps1' @('-WorkingTree', '-Start', '-AllowUncompiled')
    Check 'server: a second start is refused while one runs' ($r.Code -ne 0 -and $r.Text -match 'already running')

    $r = Run 'Start-LocalClient.ps1' @('-Instance', '1', '-Play', '-JoinSeconds', '3')
    Check 'client: joins after one connect local' ($r.Code -eq 0 -and $r.Text -match 'Sending connect local' -and $r.Text -match 'CLIENT 1 JOINED') $r.Text
    $clientArgs = [IO.File]::ReadAllText("$engine\sbox.args")
    Check 'client: joinlocal, password and the staged project' ($clientArgs -match '-joinlocal \+instanceid 1 ' -and $clientArgs -match '\+password [0-9a-f]{32}' -and
        $clientArgs -match '\+game "[^"]*drnlocalmp\.sbproj"' -and $clientArgs -match '-sw -w 1280') $clientArgs

    $r = Run 'Start-LocalClient.ps1' @('-Instance', '2')
    Check 'client: automated mode still needs the lock' ($r.Code -ne 0 -and $r.Text -match 'editor lock')

    $r = Run 'Start-LocalClient.ps1' @('-Stop')
    Check 'client: stop quits it' ($r.Code -eq 0 -and $r.Text -match 'Stopped client \d+ \(instance 1, quit\)') $r.Text
    [IO.File]::WriteAllText("$engine\ignore-quit", '')
    $r = Run 'Start-LocalServer.ps1' @('-Stop', '-QuitSeconds', '2')
    Check 'server: a server that ignores quit is forced' ($r.Code -eq 0 -and $r.Text -match '\(forced\)' -and -not (Test-Path $record)) $r.Text
    Remove-Item "$engine\ignore-quit"
    $r = Run 'Start-LocalServer.ps1' @('-WorkingTree', '-Start', '-AllowUncompiled')
    $r = Run 'Start-LocalServer.ps1' @('-Stop')
    Check 'server: stop quits it' ($r.Code -eq 0 -and $r.Text -match '\(quit\)') $r.Text

    # Update and rollback (Tools/Ops) over the same stand-in server.
    $log = "$work\rehearsal.log"
    $script = Join-Path (Split-Path $PSScriptRoot) 'Ops\Invoke-DrnServerRehearsal.ps1'
    $p = Start-Process powershell.exe -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$script`" -From HEAD~1 -To HEAD -SboxDir `"$engine`" -WorkRoot `"$work\ops`" -SettleSeconds 1 -AllowUncompiled" -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    $null = $p.Handle
    if (-not $p.WaitForExit(600000)) { $p.Kill(); throw 'The server rehearsal did not return.' }
    $text = @(Get-Content -LiteralPath $log, "$log.err") -join "`n"
    Check 'rehearsal: update then rollback on a server passes all steps' ($p.ExitCode -eq 0 -and $text -match 'SERVER REHEARSAL PASS') $text
}
finally {
    # Only the stand-ins started above, found by their throwaway folder.
    Get-Process sbox-server, sbox -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($engine, [StringComparison]::OrdinalIgnoreCase) } | Stop-Process -Force
}
Write-Host "[local-run] $($script:passed) passed, $($script:failed) failed (fixtures: $work)"
Undo-DrnTemp $drnTemp
if (!$script:failed) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
exit $(if ($script:failed) { 1 } else { 0 })
