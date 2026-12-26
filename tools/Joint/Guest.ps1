# Dot-source after tools\Workshop\Pictures.ps1: a privately hosted Play with one local guest, for the joint two-player runs.
function Say( [string] $Text ) { Write-Host $Text; $script:Lines.Add( $Text ) }

# Runs editor code on one game. Addon types are only visible inside Game.Scripting.Run.
function Invoke-Code( [int] $On, [string] $Code, [hashtable] $With = @{} ) {
	$before = $script:HarnessEditorId
	$script:HarnessEditorId = $On
	$path = Join-Path ( [IO.Path]::GetTempPath() ) ( 'buildkit-joint-' + [guid]::NewGuid() + '.cs' )
	[IO.File]::WriteAllText( $path, $Code, [Text.UTF8Encoding]::new( $false ) )
	try { return Invoke-HarnessScript $path $With }
	finally { Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue; $script:HarnessEditorId = $before }
}
# A game-code body, in the game's script context. Returns its string.
function Invoke-Script( [int] $On, [string] $Body ) {
	$code = 'return new { text = Game.Scripting.Run<string>( @"' + "`n" + $Body.Replace( '"', '""' ) + "`n" + '" ) };'
	return "$( ( Invoke-Code $On $code ).text )"
}
# The same on the host, with the workshop helpers (Box, Part, Own, Look, Done) in front.
function Invoke-HostStage( [string] $Body ) {
	$text = Invoke-Script $script:HostGame ( [IO.File]::ReadAllText( "$script:BuildkitRoot\tools\Workshop\common.cs" ) + "`n" + $Body )
	if ( $text -like 'FAILED*' ) { throw $text }
	return $text
}

# Hosts privately and joins one guest. Call inside Invoke-PictureSession; stop with Stop-JointGuest.
function Start-JointGuest {
	$script:HostGame = $script:HarnessEditorId
	$script:GuestGame = 0
	$script:StartedHosting = $false
	$private = 'Editor.EditorUtility.Network.HostPrivacy = Sandbox.Network.LobbyPrivacy.Private; return new { text = Editor.EditorUtility.Network.HostPrivacy.ToString() };'
	if ( ( Invoke-Code $script:HostGame $private ).text -ne 'Private' ) { throw 'The lobby could not be made private. NOT PLAYED.' }
	if ( -not ( Invoke-HarnessTool 'network_status' | ConvertFrom-Json ).IsActive ) {
		Invoke-HarnessTool 'network_start_hosting' | Out-Null
		$script:StartedHosting = $true
	}
	$script:GuestGame = [int]( & ( Join-Path $script:BuildkitRoot 'tools\Join-Guest.ps1' ) -Window -TimeoutSeconds 240 | Select-Object -Last 1 )
	$script:HarnessEditorId = $script:HostGame
	for ( $i = 0; $i -lt 30 -and ( Invoke-PictureScene 'guest' ) -ne 'here'; $i++ ) { Start-Sleep -Seconds 2 }
	if ( ( Invoke-PictureScene 'guest' ) -ne 'here' ) { throw 'The guest has no player. NOT PLAYED.' }
	Hide-JointNames
}
function Hide-JointNames {
	foreach ( $on in $script:HostGame, $script:GuestGame ) { $script:HarnessEditorId = $on; Invoke-PictureScript 'names.cs' @{ COMMAND = 'hide' } | Out-Null }
	$script:HarnessEditorId = $script:HostGame
}
function Stop-JointGuest {
	$script:HarnessEditorId = $script:HostGame
	if ( $script:GuestGame ) { Stop-Process -Id $script:GuestGame -ErrorAction SilentlyContinue; Start-Sleep -Seconds 2 }
	if ( $script:StartedHosting -and ( Invoke-HarnessTool 'network_status' | ConvertFrom-Json ).IsActive ) { Invoke-HarnessTool 'network_disconnect' | Out-Null }
}

# The owner's remembered players are kept in a file that sharing and "revoke all" rewrite. Save-Shares returns what
# is in it ("" for no file); Restore-Shares puts that back.
function Save-Shares {
	return Invoke-Script $script:HostGame 'return FileSystem.Data.FileExists( SafeguardRemember.File() ) ? FileSystem.Data.ReadAllText( SafeguardRemember.File() ) : "";'
}
function Restore-Shares( [string] $Kept ) {
	$back = if ( $Kept ) { 'FileSystem.Data.WriteAllText( SafeguardRemember.File(), @"' + $Kept.Replace( '"', '""' ) + '" ); return "";' }
		else { 'if ( FileSystem.Data.FileExists( SafeguardRemember.File() ) ) FileSystem.Data.DeleteFile( SafeguardRemember.File() ); return "";' }
	try { Invoke-Script $script:HostGame $back | Out-Null } catch { $script:Failed.Add( "Putting back the shared players: $_" ) }
}
