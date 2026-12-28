<#
.SYNOPSIS
Opens a game that joins our editor's private session, to picture the screens an editor cannot show.

.DESCRIPTION
Host first from the editor (network_start_hosting, lobby privacy Private). Client then starts Steam's sbox.exe
as network_spawn_instance does, but at any size and on the tests' own desktop, never on the user's screen. No dedicated
server, so nothing is listed in Steam's server browser. Key and Click go through the engine's input router. Shot asks
the game for the last frame it drew for its window, menus and loading screen included. Stop closes the game this script
started.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Compare-Game.ps1 Client -ShotsWhileLoading Exports/Compare/loading
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Compare-Game.ps1 Key -Key KEY_ESCAPE
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Compare-Game.ps1 Shot -Out Exports/Compare/pause.png
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Compare-Game.ps1 Stop
#>
param(
	[Parameter( Mandatory, Position = 0 )][ValidateSet( 'Client', 'Run', 'Key', 'Click', 'Shot', 'Stop' )][string] $Action,
	[int] $Port,
	[int] $Width = 1920,
	[int] $Height = 1080,
	[string] $ShotsWhileLoading,
	[int] $Seconds = 60,
	[string] $Code,
	[string] $Key,
	[int] $X,
	[int] $Y,
	[string] $Out
)

$ErrorActionPreference = 'Stop'
. ( Join-Path $PSScriptRoot 'Harness.ps1' )
. ( Join-Path $PSScriptRoot 'SharedAssets.ps1' )
. ( Join-Path $PSScriptRoot 'TestWindow.ps1' )
$engine = Split-Path -Parent ( Split-Path -Parent ( Split-Path -Parent ( Get-SboxCli ) ) )
$work = Join-Path ( [IO.Path]::GetTempPath() ) 'buildkit-compare'
$stateFile = Join-Path $work 'game.pid'
New-Item -ItemType Directory -Force $work | Out-Null
$game = if ( Test-Path -LiteralPath $stateFile ) { [int]( Get-Content -LiteralPath $stateFile -Raw ) } else { 0 }
function Get-Ours { if ( $game ) { Get-Process -Id $game -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -eq 'sbox' } } }

function Invoke-Code( [string] $Body ) {
	if ( -not ( Get-Ours ) ) { throw 'No game window of ours is running.' }
	$path = Join-Path $work ( [guid]::NewGuid().ToString( 'N' ) + '.cs' )
	[IO.File]::WriteAllText( $path, $Body, [Text.UTF8Encoding]::new( $false ) )
	$script:HarnessEditorId = $game
	try { ( Invoke-HarnessTool 'run_csharp' @{ path = $path.Replace( '\', '/' ) } ).Trim() }
	finally { [IO.File]::Delete( $path ) }
}
$send = @'
var statics = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
var router = typeof( Sandbox.Input ).Assembly.GetType( "Sandbox.Engine.InputRouter" );
void Send( string method, params object[] values )
{
	var target = router.GetMethods( statics ).First( x => x.Name == method && x.GetParameters().Length == values.Length );
	var types = target.GetParameters();
	target.Invoke( null, values.Select( ( x, i ) => types[i].ParameterType.IsEnum
		? Enum.Parse( types[i].ParameterType, (string)x ) : Convert.ChangeType( x, types[i].ParameterType ) ).ToArray() );
}

'@

# The last frame the game drew for its window: what a player would see. The engine's own screenshot reads the same texture,
# but also puts each picture in the user's Steam library.
$frame = @'
Sandbox.Texture Frame()
{
	var all = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
	var windows = typeof( Sandbox.Input ).Assembly.GetType( "Sandbox.BorealisVulkanWindow" );
	return ( (System.Collections.IEnumerable)windows.GetField( "Live", all ).GetValue( null ) ).Cast<object>()
		.Select( x => (Sandbox.Texture)windows.GetProperty( "Target", all ).GetValue( x ) )
		.Where( x => x is not null && x.IsValid && x.Width >= 64 ).OrderByDescending( x => x.Width * x.Height ).FirstOrDefault();
}
// Read on the main thread, between two frames; made into a file beside it.
System.Threading.Tasks.Task Save( Sandbox.Texture shown, string path )
{
	var (width, height, pixels) = (shown.Width, shown.Height, shown.GetPixels( 0 ));
	return System.Threading.Tasks.Task.Run( () =>
	{
		using var bitmap = new Sandbox.Bitmap( width, height, false );
		// The window has no see-through parts, whatever the frame holds there.
		bitmap.SetPixels( pixels.Select( x => new Color( x.r / 255f, x.g / 255f, x.b / 255f, 1f ) ).ToArray() );
		System.IO.File.WriteAllBytes( path, bitmap.ToPng() );
	} );
}

'@
function Get-FullPath( [string] $Path ) {
	$full = [IO.Path]::GetFullPath( [IO.Path]::Combine( $PWD.Path, $Path ) )
	New-Item -ItemType Directory -Force ( Split-Path -Parent $full ) | Out-Null
	return $full
}
function Save-Frame( [string] $Path ) {
	$full = Get-FullPath $Path
	Remove-Item -LiteralPath $full -ErrorAction SilentlyContinue
	$said = Invoke-Code ( $frame + "var shown = Frame();`nif ( shown is null ) return `"no window frame`";`nawait Save( shown, @`"$full`" );`nreturn `"saved`";" )
	if ( -not ( Test-Path -LiteralPath $full ) ) { throw "No picture from the game window: $said" }
}
# Starts the game taking pictures of itself, so it goes on while it is too busy joining to answer. $false until it answers.
function Start-LoadingFrames( [string] $Prefix, [int] $For ) {
	$path = Join-Path $work 'loading.cs'
	[IO.File]::WriteAllText( $path, ( $frame + @"
async System.Threading.Tasks.Task Keep()
{
	var end = DateTime.UtcNow.AddSeconds( $For );
	for ( var n = 0; DateTime.UtcNow < end; await System.Threading.Tasks.Task.Delay( 700 ) )
	{
		try { if ( Frame() is { } shown ) { await Save( shown, @"$Prefix-" + n.ToString( "d3" ) + ".png" ); n++; } }
		catch ( Exception e ) { Log.Warning( "No loading picture: " + e.Message ); }
	}
}
_ = Keep();
return "pictures started";
"@ ), [Text.UTF8Encoding]::new( $false ) )
	$ErrorActionPreference = 'Continue'
	$said = & ( Get-SboxCli ) --connect $game --request-timeout 10 --call run_csharp ( ( @{ path = $path.Replace( '\', '/' ) } | ConvertTo-Json -Compress ) -replace '"', '\"' ) 2>&1
	return "$said" -match 'pictures started'
}

switch ( $Action ) {
	'Client' {
		if ( Get-Ours ) { throw 'Our game window is already open. Stop first.' }
		if ( -not $Port ) { throw 'Give -Port: the editor''s net_local_port.' }
		Wait-SharedAssets ( Get-OurHost $Port )
		$game = Start-HarnessWindow ( Join-Path $engine 'sbox.exe' ) "-joinlocal +net_local_port $Port +instanceid 1 -mcp -sw -w $Width -h $Height"
		Set-Content -LiteralPath $stateFile $game
		if ( $ShotsWhileLoading ) {
			$prefix = Get-FullPath $ShotsWhileLoading
			Remove-Item "$prefix-[0-9][0-9][0-9].png" -ErrorAction SilentlyContinue
			$end = ( Get-Date ).AddSeconds( $Seconds )
			do { Start-Sleep -Milliseconds 300; $left = [int]( $end - ( Get-Date ) ).TotalSeconds }
			until ( $left -le 0 -or -not ( Get-Ours ) -or ( Start-LoadingFrames $prefix $left ) )
			while ( ( Get-Date ) -lt $end -and ( Get-Ours ) ) { Start-Sleep -Seconds 1 }
			"$( @( Get-ChildItem "$prefix-[0-9][0-9][0-9].png" -ErrorAction SilentlyContinue ).Count ) pictures at $ShotsWhileLoading-*.png"
		}
		# The joining player must run our code only: nothing mounted from the Workshop.
		$script:HarnessEditorId = $game
		$end = ( Get-Date ).AddSeconds( 300 )
		do { Start-Sleep -Seconds 3; $in = try { ( Invoke-Code 'return Sandbox.Networking.IsClient && !Sandbox.Networking.IsConnecting;' ) -match 'true' } catch { $false } }
		until ( $in -or ( Get-Date ) -gt $end )
		try {
			if ( -not $in ) { throw 'Our game window did not join in 5 minutes.' }
			if ( $Port -eq $script:PlayPort ) { Add-PlayToGuest $game }
			Assert-GuestAddons $game
			Assert-HarnessNoWorkshopAddons
			Assert-GuestDownloads $game
		}
		catch { Get-Ours | Stop-Process; [IO.File]::Delete( $stateFile ); throw }
		"game pid $game"
	}
	'Run' { Invoke-Code $Code }
	'Key' { Invoke-Code ( $send + "Send( `"OnKey`", `"$Key`", `"$Key`", true, false );`nawait Task.Delay( 200 );`nSend( `"OnKey`", `"$Key`", `"$Key`", false, false );`nawait Task.Delay( 600 );`nreturn `"ok`";" ) }
	'Click' { Invoke-Code ( $send + "Send( `"OnMousePositionChange`", ${X}f, ${Y}f, 1f, 1f );`nawait Task.Delay( 200 );`nSend( `"OnMouseButton`", `"MouseLeft`", true, 1 );`nawait Task.Delay( 120 );`nSend( `"OnMouseButton`", `"MouseLeft`", false, 1 );`nawait Task.Delay( 700 );`nreturn `"ok`";" ) }
	'Shot' { Save-Frame $Out; "saved $Out" }
	'Stop' {
		if ( Get-Ours ) { Close-TestWindow $game }
		[IO.File]::Delete( $stateFile )
		'stopped'
	}
}
