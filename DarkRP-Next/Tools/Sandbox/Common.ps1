# Dot-source. What the scripts here share.

$SandboxSha = [Security.Cryptography.SHA256]::Create()

# Same view of text as git with "* text=auto": no NUL byte in the first 8000 bytes means text, compared with LF.
function Get-SandboxHash([string]$File) {
    $bytes = [IO.File]::ReadAllBytes($File)
    if ([Array]::IndexOf($bytes, [byte]0, 0, [Math]::Min($bytes.Length, 8000)) -lt 0) {
        $latin = [Text.Encoding]::GetEncoding(28591)   # one byte per character, so nothing is re-encoded
        $bytes = $latin.GetBytes($latin.GetString($bytes).Replace("`r`n", "`n"))
    }
    ([BitConverter]::ToString($SandboxSha.ComputeHash($bytes)) -replace '-', '').ToLowerInvariant()
}

# sandbox.lock and addons.lock: "# key value" header lines, then
#   <sha256>  <path>            a fetched file as it must be here
#   from  <commit>  <path>      that file comes from this older official Sandbox commit
#   hook  <sha256>  <patch>     a patch in hooks/ that was applied
#   gone  <path>                an old Sandbox file that must not come back
function Read-SandboxLock([string]$Path) {
    $lock = @{ Head = @{}; Files = [ordered]@{}; From = [ordered]@{}; Hooks = [ordered]@{}; Gone = @() }
    if (!(Test-Path -LiteralPath $Path)) { return $lock }
    foreach ($line in [IO.File]::ReadAllLines($Path)) {
        if ($line -match '^# ([\w-]+) (.+)$') { $lock.Head[$Matches[1]] = $Matches[2]; continue }
        if ($line -match '^#' -or !$line.Trim()) { continue }
        $mark, $file = $line -split '  ', 2
        switch ($mark) {
            'from' { $commit, $file = $file -split '  ', 2; $lock.From[$file] = $commit }
            'hook' { $hash, $file = $file -split '  ', 2; $lock.Hooks[$file] = $hash }
            'gone' { $lock.Gone += $file }
            default { $lock.Files[$file] = $mark }
        }
    }
    $lock
}

$SandboxRepository = 'https://github.com/Facepunch/sbox-public'
$SandboxRaw = 'https://raw.githubusercontent.com/Facepunch/sbox-public'
$SandboxArtifacts = 'https://artifacts.sbox.game'
$SandboxPath = 'game/addons/sandbox'

# The allow list: what is taken from Sandbox. No project files, settings, documents or tests.
$SandboxAllow = @{ Code = '\.(cs|razor|scss)$'; Editor = '\.cs$'; Assets = '.'; Localization = '\.json$' }
$SandboxNotices = 'LICENSE', 'THIRD_PARTY_NOTICES'   # to Code/

# Buildkit's own documents, tests and test addons: never in our tree, never in the public snapshot.
function Test-SandboxForbidden([string]$Path) {
    $Path -match '(^|/)buildkit_tests(/|$)' -or $Path -match '^(extender|buildkit)/' -or
        $Path -match '(^|/)(Security|AddonLoader|HookMap)\.md$' -or
        $Path -match '(^|/)(ApiTests\.cs|ExtenderProbe\.csx(\.meta)?|MediaProbe\.csx|ServicesTests\.(cs|ps1))$'
}

# Project files and build output are the editor's, not source.
function Test-SandboxProjectFile([string]$Path) {
    $Path -match '\.(csproj|slnx?)$' -or $Path -match '(^|/)(obj|bin|Properties)/' -or $Path -match '\.meta$'
}

# Assets folder -> its path in Buildkit. entity/circuit holds Circuit's spawnable entities.
$SandboxAddons = [ordered]@{}
foreach ($n in 'access', 'align', 'blueprint', 'circuit', 'safeguard', 'sign', 'stack') { $SandboxAddons[$n] = "$n/Assets/$n" }
$SandboxAddons['surface_tool'] = 'surface/Assets/surface'
$SandboxAddons['entity/circuit'] = 'circuit/Assets/entity/circuit'
# Addons with a repository of their own beside this one. addons.lock names each commit as "# <name>-commit".
$SandboxOwnRepo = [ordered]@{ turret = @{ Folder = 'circuit_turret'; Path = 'Assets/turret' } }
$SandboxAddonNames = @($SandboxAddons.Keys) + @($SandboxOwnRepo.Keys)

# Sandbox is fetched, never committed: its block in .gitignore, written from the lock.
$SandboxIgnoreStart = '# >>> Sandbox (written by Tools/Sandbox/Pull.ps1 from sandbox.lock) >>>'
$SandboxIgnoreEnd = '# <<< Sandbox <<<'
function Get-OwnIgnore([string]$Root) {
    $text = [IO.File]::ReadAllText((Join-Path $Root '.gitignore')).Replace("`r`n", "`n")
    [regex]::Replace($text, "(?s)\n?$([regex]::Escape($SandboxIgnoreStart)).*?$([regex]::Escape($SandboxIgnoreEnd))\n?", "`n").TrimEnd() + "`n"
}
function Write-SandboxIgnore([string]$Root) {
    $lock = Read-SandboxLock (Join-Path $Root 'Tools/Sandbox/sandbox.lock')
    $lines = @($SandboxIgnoreStart)
    # Under Code and Editor whole folders, so nothing added inside one is ever committed by accident.
    $lines += $lock.Files.Keys | Where-Object { $_ -match '^(Code|Editor)/' } | ForEach-Object { $p = $_ -split '/'; "/$($p[0])/$($p[1])$(if ($p.Count -gt 2) { '/' })" } | Sort-Object -Unique
    $lines += $lock.Files.Keys | Where-Object { $_ -notmatch '^(Code|Editor)/' } | Sort-Object | ForEach-Object { $p = '/' + ($_ -replace '([\[\]\*\?\\])', '\$1'); $p; if ($_ -match '^Assets/') { "$p.meta" } }   # the editor's sidecar goes with its asset
    $lines += $SandboxIgnoreEnd
    [IO.File]::WriteAllText((Join-Path $Root '.gitignore'), (Get-OwnIgnore $Root) + "`n" + ($lines -join "`n") + "`n", (New-Object Text.UTF8Encoding $false))
}
# Which of $Paths our own ignore rules (not Sandbox's block) ignore.
function Get-SandboxIgnored([string]$Root, [string[]]$Paths, [string]$Stage) {
    $repo = Join-Path $Stage "ignore-$([guid]::NewGuid().ToString('N'))"
    git init -q $repo
    if ($LASTEXITCODE) { throw 'git init failed' }
    [IO.File]::WriteAllText((Join-Path $repo '.gitignore'), (Get-OwnIgnore $Root))
    foreach ($nested in git -C $Root -c core.quotePath=false ls-files -- '*/.gitignore') {
        $from = Join-Path $Root $nested
        if (!(Test-Path -LiteralPath $from)) { continue }
        $to = Join-Path $repo $nested
        $null = [IO.Directory]::CreateDirectory((Split-Path $to))
        [IO.File]::Copy($from, $to)
    }
    $list = Join-Path $repo '.git/paths.txt'
    [IO.File]::WriteAllText($list, (($Paths -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false))
    cmd /c "git -C `"$repo`" -c core.quotePath=false check-ignore --no-index --stdin < `"$list`""
    if ($LASTEXITCODE -gt 1) { throw "git check-ignore failed ($LASTEXITCODE)" }
}
