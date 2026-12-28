# Covers: safeguard
<#
.SYNOPSIS
A guest's Duplicator on builds that are only partly shared with them, by the guest's own clicks, and what it costs.

.DESCRIPTION
Only defines Test-JointCopyingGuest, for the joint runner. The rig is Ghosting.ps1's, the Duplicator helpers are Riders.ps1's.
B is shared with the guest and wired to C, which is not. D is the guest's own, E nobody's. Each block is found in a copy
by its name. Not played: a right click while driving a prop, and a saved dupe picked before the host has answered.
Cost: 2000 links between 400 of the host's boxes, the time of one share change and of one guest's copy. The host's
limits do not count: the boxes are frozen. Measured, and judged only against 250 ms.
#>
. "$PSScriptRoot\Riders.ps1"

$script:CopyStage = @'
var block = new Vector3( 30, 30, 30 );
Put( "jd_b", new Vector3( -700, 60, 15.5f ), block, false, 25, Color.Yellow );
Put( "jd_c", new Vector3( -700, -60, 15.5f ), block, false, 25, Color.Magenta );
var visitor = Connection.All.First( x => !x.IsHost );
SafeguardHost.For( scene ).TrackSpawn( Put( "jd_d", new Vector3( -700, 180, 15.5f ), block, false, 25, Color.Cyan, visitor ), visitor );
Put( "jd_e", new Vector3( -700, -180, 15.5f ), block, false, 25, Color.White );
return Finish( new[] { new Vector3( -850, 0, 0 ) } );
'@
# E belongs to nobody. Only once the stage has settled: Safeguard never watches a prop that had no owner from the start.
$script:CopyDisown = @'
var free = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_e" && x.Root == x );
free.GetComponent<Ownable>()?.Destroy();
free.Tags.Remove( SafeguardProtection.Tag );
free.Network.Refresh();
return "";
'@
$script:CopyOwner = 'var free = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_e" && x.Root == x ); return free.GetComponent<Ownable>().IsValid() || free.Tags.Has( SafeguardProtection.Tag ) ? "owned" : "free";'
# Nobody's E wired to C, as RiderWire does it with B.
$script:CopyWireFree = $script:RiderWire.Replace( '"jd_b"', '"jd_e"' )
$script:CopyWiredFree = $script:RiderWired.Replace( '"jd_b"', '"jd_e"' )
# The wires of RiderWire and CopyWireFree away again.
$script:CopyUnwire = @'
foreach ( var link in Game.ActiveScene.GetAllComponents<ManualLink>().Where( x => x.GameObject.Root.Name == "jd_b" || x.GameObject.Root.Name == "jd_c" || x.GameObject.Root.Name == "jd_e" ).ToArray() )
	if ( link.IsValid() ) link.GameObject.Destroy();
return "";
'@
$script:CopyHeld = @'
var tool = Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>()?.GetCurrentMode() as DuplicatorTool;
var json = tool?.CopiedJson ?? "";
var names = "";
foreach ( var name in new[] { "b", "c", "d", "e" } ) if ( json.Contains( "jd_" + name ) ) names += name;
return names;
'@
# How often the Duplicator's copy has been set or asked for, on the host and on the guest's own game. Sandbox counts one
# for each copy the host makes itself, two on the guest's game (asked, received); a copy it is given counts one on each.
$script:CopyRevision = @'
var tool = Game.Scripting.Run<GameObject>( "return Game.ActiveScene.GetAllComponents<Player>().First( x => x.Network.Owner is { IsHost: false } ).GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GameObject;" )
	.Components.GetAll( FindMode.EverythingInSelfAndDescendants ).First( x => x.GetType().Name == "DuplicatorTool" );
var all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
var held = tool.GetType().GetField( "_selection", all ).GetValue( tool );
return new { text = held.GetType().GetField( "_revision", all ).GetValue( held ).ToString() };
'@
# One press of the real right button, as the engine hears it from the mouse, not by the rig's keys.
$script:CopyMouse = @'
var send = typeof( Sandbox.Input ).Assembly.GetType( "Sandbox.Engine.InputRouter" )
	.GetMethods( System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic )
	.First( x => x.Name == "OnMouseButton" && x.GetParameters().Length == 3 );
foreach ( var down in new[] { true, false } )
{
	send.Invoke( null, new object[] { Enum.Parse( send.GetParameters()[0].ParameterType, "MouseRight" ), down, 1 } );
	await Task.Delay( 150, cancellationToken );
}
return new { text = "" };
'@
$script:CopyPasted = @'
var all = Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x ).ToList();
return all.Count( x => x.Name.StartsWith( "jd_d" ) ).ToString() + ";" + all.Count( x => x.Name.StartsWith( "jd_e" ) ).ToString();
'@
$script:CopyProtect = 'SafeguardHost.For( Game.ActiveScene ).Protection = __ON__; return "";'

function Read-CopyRevision( [int] $On ) { [int]( Invoke-Code $On $script:CopyRevision ).text }
function Start-CopyCount {
	Invoke-Rig $script:GuestGame 'clicks' | Out-Null
	$script:CopyBefore = @( ( Read-CopyRevision $script:HostGame ), ( Read-CopyRevision $script:GuestGame ) )
}
# What became of the clicks since then. Every copy try says it, so a wrong one shows who made the copy.
function Read-CopyCount {
	$clicks = [int[]]( Invoke-Rig $script:GuestGame 'clicks' ).Split( ';' )
	$sets = ( Read-CopyRevision $script:HostGame ) - $script:CopyBefore[0]
	$stock = [Math]::Max( $clicks[1], ( Read-CopyRevision $script:GuestGame ) - $script:CopyBefore[1] - $sets )
	[pscustomobject]@{ Pressed = $clicks[0]; Taken = $clicks[0] - $clicks[1]; Left = $clicks[1]; Sandbox = $stock; Ours = $sets - $stock }
}
# One right click of the guest's on a block, with Run held or not. Returns the blocks in what they then hold.
function Invoke-CopyClick( [string] $Prop, [switch] $Run, [switch] $Twice, [switch] $Mouse ) {
	Invoke-Rig $script:GuestGame "look $Prop" | Out-Null
	Wait-State -What "the guest looks at $Prop" { ( Read-Rig $script:GuestGame ).Aimed }
	Start-Sleep -Milliseconds 700
	Start-CopyCount
	if ( $Run ) { Invoke-Rig $script:GuestGame 'press run' | Out-Null; Start-Sleep -Milliseconds 150 }
	if ( $Mouse ) { Invoke-Code $script:GuestGame $script:CopyMouse | Out-Null }
	else { Invoke-Rig $script:GuestGame 'press attack2 0.08' | Out-Null }
	if ( $Twice ) { Start-Sleep -Milliseconds 220; Invoke-Rig $script:GuestGame 'press attack2 0.08' | Out-Null }
	Start-Sleep -Seconds 1
	if ( $Run ) { Invoke-Rig $script:GuestGame 'release run' | Out-Null }
	Start-Sleep -Seconds 1
	return Invoke-Script $script:GuestGame $script:CopyHeld
}
# Run held, one right click on each block, a tenth of a second between them.
function Invoke-CopyRow( [string[]] $Props ) {
	Start-CopyCount
	Invoke-Rig $script:GuestGame 'press run' | Out-Null
	foreach ( $prop in $Props ) {
		Invoke-Rig $script:GuestGame "look $prop" | Out-Null
		Start-Sleep -Milliseconds 100
		Invoke-Rig $script:GuestGame 'press attack2 0.05' | Out-Null
		Start-Sleep -Milliseconds 80
	}
	Start-Sleep -Seconds 1
	Invoke-Rig $script:GuestGame 'release run' | Out-Null
	Start-Sleep -Seconds 1
	return Invoke-Script $script:GuestGame $script:CopyHeld
}
# With a number of clicks: Safeguard must have taken each one, and -Ours of the copies must be its own.
function Test-CopyHeld( [string] $What, [string] $Want, [string] $Got, [int] $Clicks = 1, [int] $Ours = -1 ) {
	$n = Read-CopyCount
	Judge 'Copying' "$What (wanted '$Want', holds '$Got'; $( $n.Pressed ) pressed, $( $n.Taken ) taken by Safeguard, $( $n.Left ) left for the tool, copies: $( $n.Sandbox ) Sandbox's, $( $n.Ours ) Safeguard's)" ( $Got -eq $Want )
	if ( $Clicks -ge 0 ) { Judge 'Copying' "$What`: $Clicks pressed, all taken" ( $n.Pressed -eq $Clicks -and $n.Left -eq 0 ) }
	if ( $Ours -ge 0 ) { Judge 'Copying' "$What`: $Ours of Safeguard's copies, $( $Clicks - $Ours ) of Sandbox's" ( $n.Ours -eq $Ours -and $n.Sandbox -eq $Clicks - $Ours ) }
}

$script:CopyCostStage = @'
foreach ( var old in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "cc_" ) ).ToArray() ) old.DestroyImmediate();
var made = new List<GameObject>();
var ledger = SafeguardHost.For( Game.ActiveScene );
for ( var i = 0; i < 400; i++ )
{
	var go = new GameObject( true, "cc_" + i );
	go.WorldPosition = new Vector3( (i % 20) * 60, (i / 20) * 60, 6000 );
	go.AddComponent<BoxCollider>().Scale = new Vector3( 20, 20, 20 );
	go.AddComponent<Rigidbody>().MotionEnabled = false;
	Ownable.Set( go, Connection.Local );
	ledger.TrackSpawn( go, Connection.Local );
	go.Tags.Add( SafeguardProtection.Tag );
	made.Add( go );
}
for ( var i = 0; i < 2000; i++ )
{
	var end = new GameObject( made[i % 400], true, "link" );
	end.AddComponent<ManualLink>().Body = made[(i % 400 + 1 + i / 400 * 7) % 400];
}
return "";
'@
# Milliseconds: a share change (it reads every link and tells the guest), a copy of all 400, and one that stops at once.
$script:CopyCost = @'
var ledger = SafeguardHost.For( Game.ActiveScene );
var guest = Connection.All.First( x => !x.IsHost );
var first = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "cc_0" && x.Root == x );
var culture = System.Globalization.CultureInfo.InvariantCulture;
var said = "links " + Game.ActiveScene.GetAllComponents<ManualLink>().Count().ToString();
foreach ( var all in new[] { true, false } )
{
	var clock = DateTime.UtcNow;
	ledger.SetBuddy( Connection.Local, all ? null : first, guest, true );
	said += ";" + (DateTime.UtcNow - clock).TotalMilliseconds.ToString( "0.0", culture );
	var closed = new List<GameObject>();
	clock = DateTime.UtcNow;
	var parts = SafeguardProtectionHost.Copied( ledger, guest, first, closed );
	said += ";" + (DateTime.UtcNow - clock).TotalMilliseconds.ToString( "0.0", culture ) + ";" + parts.Count.ToString() + ";" + closed.Count.ToString();
	ledger.RevokeAll( Connection.Local );
}
return said;
'@

function Test-CopyClicks {
	Set-RiderStage $script:CopyStage
	Invoke-Script $script:HostGame $script:CopyDisown | Out-Null
	Wait-State -What 'nobody owns E on the guest''s game' { ( Invoke-Script $script:GuestGame $script:CopyOwner ) -eq 'free' }
	Set-GhostShared $false
	Invoke-Rig $script:HostGame 'place -580 60 1' | Out-Null
	Start-Sleep -Milliseconds 500
	$clock = [Diagnostics.Stopwatch]::StartNew()
	do { $reply = Invoke-Script $script:HostGame $script:RiderShareOne; if ( $reply -eq 'result=ok' ) { break }; Start-Sleep -Milliseconds 300 } while ( $clock.Elapsed.TotalSeconds -lt 5 )
	if ( $reply -ne 'result=ok' ) { throw "Safeguard refused to share B: $reply" }
	Invoke-Rig $script:GuestGame 'place -850 0 1;tool duplicator' | Out-Null
	Wait-State -What 'the guest has the Duplicator' { ( Invoke-Script $script:GuestGame $script:RiderDuplicator ) -eq 'yes' }
	Invoke-Script $script:GuestGame $script:RiderForget | Out-Null

	Test-CopyHeld 'the guest copies their own D' 'd' ( Invoke-CopyClick 'jd_d' ) 1 0
	Test-CopyHeld 'with nothing closed on B, Run adds it to D' 'bd' ( Invoke-CopyClick 'jd_b' -Run ) 1 1
	Invoke-Script $script:HostGame $script:RiderWire | Out-Null
	Wait-State -What 'the link is there' { ( Invoke-Script $script:HostGame $script:RiderWired ) -eq 'yes' }
	Start-Sleep -Seconds 1
	Test-CopyHeld 'the guest copies D again' 'd' ( Invoke-CopyClick 'jd_d' ) 1 0
	Test-CopyHeld 'B is wired to C: Run adds B alone to D' 'bd' ( Invoke-CopyClick 'jd_b' -Run ) 1 1
	Test-CopyHeld 'a copy of B leaves C out' 'b' ( Invoke-CopyClick 'jd_b' ) 1 1
	Test-CopyHeld 'Run adds D to that' 'bd' ( Invoke-CopyClick 'jd_d' -Run ) 1 1
	Test-CopyHeld 'the real mouse button on B leaves C out too' 'b' ( Invoke-CopyClick 'jd_b' -Mouse ) 1 1
	Test-CopyHeld 'and with Run on D' 'bd' ( Invoke-CopyClick 'jd_d' -Run -Mouse ) 1 1
	Test-CopyHeld 'Run adds a prop nobody owns' 'bde' ( Invoke-CopyClick 'jd_e' -Run ) 1 1
	Test-CopyHeld 'two quick clicks on B keep the copy' 'b' ( Invoke-CopyClick 'jd_b' -Twice ) 2 2
	Test-CopyHeld 'quick clicks with Run on D and E both count' 'bde' ( Invoke-CopyRow 'jd_d', 'jd_e' ) 2 2
	Test-CopyHeld 'the guest cannot copy C' '' ( Invoke-CopyClick 'jd_c' ) -1

	# The same from a prop nobody owns.
	Invoke-Script $script:HostGame $script:CopyUnwire | Out-Null
	Start-Sleep -Seconds 2
	Invoke-Script $script:GuestGame $script:RiderForget | Out-Null
	Test-CopyHeld 'the guest copies a prop nobody owns' 'e' ( Invoke-CopyClick 'jd_e' ) 1 0
	Invoke-Script $script:HostGame $script:CopyWireFree | Out-Null
	Wait-State -What 'E is wired to C' { ( Invoke-Script $script:HostGame $script:CopyWiredFree ) -eq 'yes' }
	Start-Sleep -Seconds 2
	Invoke-Script $script:GuestGame $script:RiderForget | Out-Null
	Start-Sleep -Milliseconds 500
	Test-CopyHeld 'wired to C, a copy of it leaves C out' 'e' ( Invoke-CopyClick 'jd_e' ) 1 1

	# Taken back: nothing the guest does brings B back, whoever's prop they add. First a copy Sandbox made itself.
	Invoke-Script $script:HostGame $script:CopyUnwire | Out-Null
	Start-Sleep -Seconds 2
	Test-CopyHeld 'unwired, the guest copies B' 'b' ( Invoke-CopyClick 'jd_b' )
	Set-GhostShared $false
	Start-Sleep -Seconds 1
	Test-CopyHeld 'B taken back: Run on D brings D without B' 'd' ( Invoke-CopyClick 'jd_d' -Run )
	Test-CopyHeld 'nor does Run on a prop nobody owns' 'de' ( Invoke-CopyClick 'jd_e' -Run )
	Test-CopyHeld 'a plain copy of D is D alone' 'd' ( Invoke-CopyClick 'jd_d' )

	Invoke-Script $script:HostGame $script:RiderWire | Out-Null
	Invoke-Script $script:HostGame $script:CopyProtect.Replace( '__ON__', 'false' ) | Out-Null
	Start-Sleep -Seconds 2
	Test-CopyHeld 'with protection off a copy of B is Sandbox''s own, with C' 'bc' ( Invoke-CopyClick 'jd_b' ) 1 0

	# Last, because it leaves pasted blocks behind. A left click right after a copy never places what was held before.
	Test-CopyHeld 'the guest holds D' 'd' ( Invoke-CopyClick 'jd_d' ) 1 0
	Invoke-Rig $script:GuestGame 'look jd_e' | Out-Null
	Wait-State -What 'the guest looks at E' { ( Read-Rig $script:GuestGame ).Aimed }
	Start-Sleep -Milliseconds 700
	Start-CopyCount
	Invoke-Rig $script:GuestGame 'press attack2 0.08;press attack1 0.08' | Out-Null
	Start-Sleep -Seconds 2
	Test-CopyHeld 'a copy of E with a left click at once' 'e' ( Invoke-Script $script:GuestGame $script:CopyHeld )
	$count = Invoke-Script $script:HostGame $script:CopyPasted
	Judge 'Copying' "that left click places no old copy of D (blocks D;E: $count)" ( $count -eq '1;1' )
	Invoke-Rig $script:GuestGame 'press attack1 0.08' | Out-Null
	Start-Sleep -Seconds 3
	$count = Invoke-Script $script:HostGame $script:CopyPasted
	Judge 'Copying' "the next one places E (blocks D;E: $count)" ( $count -eq '1;2' )
}

function Test-CopyCost {
	Invoke-Script $script:HostGame $script:CopyCostStage | Out-Null
	Start-Sleep -Seconds 2
	$got = ( Invoke-Script $script:HostGame $script:CopyCost ).Split( ';' )
	$ms = $got[1, 2, 5, 6] | ForEach-Object { [double]::Parse( $_, [cultureinfo]::InvariantCulture ) }
	Say "COST | $( $got[0] ) | all shared: share change $( $got[1] ) ms, copy $( $got[2] ) ms ($( $got[3] ) parts) | one shared: share change $( $got[5] ) ms, copy $( $got[6] ) ms ($( $got[7] ) parts, $( $got[8] ) left out)"
	Judge 'Copying cost' "2000 links: no step takes 250 ms (longest $( ( $ms | Measure-Object -Maximum ).Maximum ))" ( ( $ms | Measure-Object -Maximum ).Maximum -lt 250 )
	Judge 'Copying cost' "both copies took what they should ($( $got[3] ) and $( $got[7] ) parts)" ( [int]$got[3] -eq 400 -and [int]$got[7] -eq 1 -and [int]$got[8] -gt 0 )
}

function Test-JointCopyingGuest {
	$rigged = [Collections.ArrayList]::new()
	try {
		Start-GhostScene $script:RiderAnchor 'jd_' $rigged
		foreach ( $case in 'Test-CopyClicks', 'Test-CopyCost' ) {
			try { & $case }
			catch { $script:Failed.Add( "$case`: $_" ); Say "FAIL | $case | $_" }
			finally { Invoke-Script $script:HostGame $script:CopyProtect.Replace( '__ON__', 'true' ) | Out-Null }
		}
	}
	finally {
		Invoke-Script $script:HostGame 'foreach ( var old in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "cc_" ) ).ToArray() ) old.DestroyImmediate(); return "";' | Out-Null
		try { Set-GhostShared $false } finally { Stop-GhostScene $rigged }
	}
}
