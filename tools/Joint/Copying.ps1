# Covers: safeguard
<#
.SYNOPSIS
A guest's Duplicator on builds that are only partly shared with them, by the guest's own clicks, and what it costs.

.DESCRIPTION
Only defines Test-JointCopyingGuest, for the joint runner. The rig is Ghosting.ps1's, the Duplicator helpers are Riders.ps1's.
B is shared with the guest and wired to C, which is not. D is the guest's own. Each block is found in a copy by its name.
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
return Finish( new[] { new Vector3( -850, 0, 0 ) } );
'@
$script:CopyHeld = @'
var tool = Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>()?.GetCurrentMode() as DuplicatorTool;
var json = tool?.CopiedJson ?? "";
var names = "";
foreach ( var name in new[] { "b", "c", "d" } ) if ( json.Contains( "jd_" + name ) ) names += name;
return names;
'@
$script:CopyProtect = 'SafeguardHost.For( Game.ActiveScene ).Protection = __ON__; return "";'

# One right click of the guest's on a block, with Run held or not. Returns the blocks in what they then hold.
function Invoke-CopyClick( [string] $Prop, [switch] $Run, [switch] $Twice ) {
	Invoke-Rig $script:GuestGame "look $Prop" | Out-Null
	Wait-State -What "the guest looks at $Prop" { ( Read-Rig $script:GuestGame ).Aimed }
	Start-Sleep -Milliseconds 700
	if ( $Run ) { Invoke-Rig $script:GuestGame 'press run' | Out-Null; Start-Sleep -Milliseconds 150 }
	Invoke-Rig $script:GuestGame 'press attack2 0.08' | Out-Null
	if ( $Twice ) { Start-Sleep -Milliseconds 220; Invoke-Rig $script:GuestGame 'press attack2 0.08' | Out-Null }
	Start-Sleep -Seconds 1
	if ( $Run ) { Invoke-Rig $script:GuestGame 'release run' | Out-Null }
	Start-Sleep -Seconds 1
	return Invoke-Script $script:GuestGame $script:CopyHeld
}
function Test-CopyHeld( [string] $What, [string] $Want, [string] $Got ) {
	Judge 'Copying' "$What (wanted '$Want', holds '$Got')" ( $Got -eq $Want )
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
	Set-GhostShared $false
	Invoke-Rig $script:HostGame 'place -580 60 1' | Out-Null
	Start-Sleep -Milliseconds 500
	$clock = [Diagnostics.Stopwatch]::StartNew()
	do { $reply = Invoke-Script $script:HostGame $script:RiderShareOne; if ( $reply -eq 'result=ok' ) { break }; Start-Sleep -Milliseconds 300 } while ( $clock.Elapsed.TotalSeconds -lt 5 )
	if ( $reply -ne 'result=ok' ) { throw "Safeguard refused to share B: $reply" }
	Invoke-Rig $script:GuestGame 'place -850 0 1;tool duplicator' | Out-Null
	Wait-State -What 'the guest has the Duplicator' { ( Invoke-Script $script:GuestGame $script:RiderDuplicator ) -eq 'yes' }
	Invoke-Script $script:GuestGame $script:RiderForget | Out-Null

	Test-CopyHeld 'the guest copies their own D' 'd' ( Invoke-CopyClick 'jd_d' )
	Test-CopyHeld 'with nothing closed on B, Run adds it to D' 'bd' ( Invoke-CopyClick 'jd_b' -Run )
	Invoke-Script $script:HostGame $script:RiderWire | Out-Null
	Wait-State -What 'the link is there' { ( Invoke-Script $script:HostGame $script:RiderWired ) -eq 'yes' }
	Start-Sleep -Seconds 1
	Test-CopyHeld 'the guest copies D again' 'd' ( Invoke-CopyClick 'jd_d' )
	Test-CopyHeld 'B is wired to C: Run does not add it and D stays held' 'd' ( Invoke-CopyClick 'jd_b' -Run )
	Test-CopyHeld 'a copy of B leaves C out' 'b' ( Invoke-CopyClick 'jd_b' )
	Test-CopyHeld 'Run does not add D to that and B stays held' 'b' ( Invoke-CopyClick 'jd_d' -Run )
	Test-CopyHeld 'two quick clicks on B keep the copy' 'b' ( Invoke-CopyClick 'jd_b' -Twice )
	Invoke-Script $script:HostGame $script:CopyProtect.Replace( '__ON__', 'false' ) | Out-Null
	Start-Sleep -Seconds 2
	Test-CopyHeld 'with protection off a copy of B is Sandbox''s own, with C' 'bc' ( Invoke-CopyClick 'jd_b' )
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
