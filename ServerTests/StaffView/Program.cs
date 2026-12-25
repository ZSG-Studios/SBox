using System.Reflection;
using System.Text.Json;
using DarkRPNext;
using DarkRPNext.Client;
using Sandbox;
using Cap = DarkRPNext.DrnStaffCapability;

var passed = 0;
var failed = new List<string>();
void Check( bool ok, string what ) { if ( ok ) passed++; else failed.Add( what ); Console.WriteLine( (ok ? "ok   " : "FAIL ") + what ); }

return GuardedRunner.Run( () =>
{
	Game.ActiveScene = new Scene();
	Connection Join( string name, int rank, params string[] caps )
	{
		var c = new Connection { DisplayName = name, Rank = rank, Caps = [.. caps] };
		Connection.All.Add( c );
		var pawn = Game.ActiveScene.CreateObject();
		pawn.Network.Owner = c;
		pawn.WorldPosition = new Vector3( 100 * Connection.All.Count, 0, 0 );
		pawn.Components.Create<Player>();
		return c;
	}
	var me = Join( "Ada", 50, Cap.View, Cap.Spectate, Cap.FreeCam, Cap.Diagnostics );
	var player = Join( "Bo", 0 );
	var senior = Join( "Cy", 80 );
	var ordinary = Join( "Di", 0 );
	Connection.Local = me;

	var host = new Host { Props = { [player.Id] = 12, [senior.Id] = 30 } };
	DrnStaffAccess Access( params string[] caps ) => new( caps.Length > 0, 50, "moderator", caps );
	DrnStaffAdminAccess.Refresh( force: true );
	DrnStaffAdminLink.Sent[^1].Answer( new( true, Access( me.Caps.ToArray() ) ) );
	Check( DrnStaffAdminAccess.CanOpen, "a staff client learns it may open staff admin" );
	DrnStaffCamera.Hook();
	DrnStaffOverlay.Hook();

	DrnStaffCamera Camera() => Game.ActiveScene.GetAllComponents<DrnStaffCamera>().SingleOrDefault();
	(Vector3 Position, Angles Angles) View()
	{
		var view = new CameraView { Position = new( -1, -1, -1 ) };
		((ICameraModifier)Camera()).ModifyCamera( Game.ActiveScene.Camera, ref view );
		return (view.Position, view.Rotation.At);
	}

	// Spectating, and what it tells the staff member.
	Check( Camera() is null && DrnStaffOverlay.Mounted is null, "nothing staff-only exists before the host grants it" );
	host.SpectateNow( me, me );
	host.SpectateNow( me, senior );
	host.SpectateNow( me, null );
	Check( host.Refused.Count == 3 && host.Grants.Count == 0 && Camera() is null, "never yourself, someone ranked above you, or someone who left" );
	host.SpectateNow( me, player );
	Check( DrnStaffCamera.Mode == DrnStaffView.Spectate && DrnStaffCamera.Target == player.Id && DrnStaffCamera.TargetName == "Bo",
		"spectating a player starts the camera and names them" );
	Check( DrnStaffOverlay.Mounted is not null && host.Grants is [var g] && g.To == me.Id, "with its label, granted to that staff member alone" );
	Check( Camera().GameObject.NetworkMode == NetworkMode.Never, "the camera is never networked" );
	Camera().Update();
	var (at, _) = View();
	Check( at == new Vector3( 200 - 160, 0, 64 ), "the view orbits 160 units behind the player's head: " + at );
	Check( Game.ActiveScene.Camera.RenderExcludeTags.Contains( "firstperson" ), "your own first-person arms and weapon are not drawn over their view" );
	var ears = Camera().GameObject.All.OfType<AudioListener>().SingleOrDefault();
	Check( ears is { Enabled: true } && Camera().GameObject.WorldPosition == new Vector3( 200, 0, 64 ) && DrnCommsVoice.ListenFrom == new Vector3( 200, 0, 0 ),
		"you hear from the watched player's head, and proximity voice measures from where they stand" );
	Input.AnalogLook = new Angles( 0, 90, 0 ); Camera().Update(); Input.AnalogLook = default;
	Check( Camera().GameObject.WorldPosition == new Vector3( 200, 0, 64 ) && Camera().WorldRotation.Angles() == new Angles( 0, 90, 0 ),
		"looking around turns your ears while the watched player stands still" );
	var move = true;
	((Local.IPlayerEvents)Camera()).OnMove( ref move );
	Check( !move && DrnStaffCamera.BlockedActions.All( Input.Cleared.Contains ), "your own player can't move, fire, use, reload or drop meanwhile" );
	var turned = new Angles( 5, 5, 0 );
	((Local.IPlayerEvents)Camera()).OnCameraMove( ref turned );
	Check( turned == default( Angles ), "and doesn't turn" );
	host.StopNow( me );
	Check( DrnStaffCamera.Mode == DrnStaffView.None && Camera() is null && DrnStaffCamera.TargetName == "", "Stop returns the camera" );
	Check( DrnCommsVoice.ListenFrom is null, "and your own ears" );
	DrnStaffOverlay.Mounted?.Update();
	Check( DrnStaffOverlay.Mounted is null, "and the label goes" );

	// The free camera flies from where the player was looking.
	Game.ActiveScene.Camera.WorldPosition = new Vector3( 10, 20, 30 );
	host.FreeCamNow( me );
	Check( DrnStaffCamera.Mode == DrnStaffView.FreeCam && View().Position == new Vector3( 10, 20, 30 ), "the free camera starts at your view" );
	Camera().Update();
	Check( DrnCommsVoice.ListenFrom is null && !Camera().GameObject.All.OfType<AudioListener>().Any( x => x.Enabled ), "the free camera does not move what you hear of players" );
	Camera().GameObject.WorldPosition = default;
	Input.AnalogMove = new Vector3( 1, 0, 0 );
	Time.Delta = 0.5f; Camera().Update();
	Check( View().Position == new Vector3( 210, 20, 30 ), "forward flies 400 a second: " + View().Position );
	Input.Held = ["run", "jump"]; Camera().Update();
	Check( View().Position == new Vector3( 810, 20, 630 ), "Run is faster and jump rises: " + View().Position );
	Input.AnalogMove = default; Input.Held = []; Input.AnalogLook = new Angles( 200, 90, 0 ); Camera().Update();
	Check( View().Angles == new Angles( 89, 90, 0 ), "the mouse looks around, pitch held within 89 degrees" );
	Input.AnalogLook = default;

	// Losing the permission ends it: at the host, and at the client on its own.
	me.Caps.Remove( Cap.FreeCam ); host.Tick( 1.1f );
	Check( DrnStaffCamera.Mode == DrnStaffView.None && Camera() is null, "the host ends the free camera when the permission is taken" );
	me.Caps.Add( Cap.FreeCam );
	host.SpectateNow( me, player ); player.Rank = 60; host.Tick( 1.1f );
	Check( DrnStaffCamera.Mode == DrnStaffView.None, "and spectating when the player now outranks you" );
	player.Rank = 0;
	host.SpectateNow( me, player ); Connection.All.Remove( player ); host.Tick( 1.1f );
	Check( DrnStaffCamera.Mode == DrnStaffView.None && StaffAudit.Rows[^1].EndsWith( "|target left|True" ),
		"and when the player leaves, which is logged: " + StaffAudit.Rows[^1] );
	Connection.All.Add( player );

	// Diagnostics.
	host.DiagnosticsNow( me, true );
	Time.Delta = 0.5f;
	host.Tick( 1.1f );
	var overlay = DrnStaffOverlay.Mounted;
	var s = DrnStaffOverlay.Sample;
	Check( overlay is not null && s is not null && DrnStaffOverlay.DiagnosticsOn, "diagnostics mounts the overlay and feeds it" );
	Check( s is { Players: 4, Props: 42, AvgPing: 40, UptimeSeconds: 3700 } && s.Objects > 0 && s.ServerFps > 0 && MathF.Abs( s.FrameMs - 1000f / s.ServerFps ) < 0.5f && MathF.Abs( s.FrameMs - 1100f ) < 1f,
		"players, props, objects, ping, uptime and frame rate come from the host" );
	Check( s.TopProps is [{ Name: "Cy", Count: 30 }, { Name: "Bo", Count: 12 }] && MathF.Abs( s.NetInKBps - 6f ) < 0.01f && MathF.Abs( s.NetOutKBps - 12f ) < 0.01f,
		"biggest builders first and network totals over the other players" );
	Check( s.Missing.Contains( "Not shown" ) && s.Missing.Contains( "memory" ) && s.MemoryMB == -1, "what can't be measured is said, not invented" );
	overlay.Built(); overlay.Update();
	Check( overlay.Fps > 0 && DrnStaffOverlay.Mounted == overlay, "it adds your own frame rate and stays up" );
	var before = host.Samples.Count; host.Tick( 0.3f ); var early = host.Samples.Count; host.Tick( 0.8f );
	Check( early == before && host.Samples.Count == before + 1 && host.Samples.All( x => x.To == me.Id ), "once a second, to that staff member alone" );
	host.DiagnosticsNow( me, false ); overlay.Update();
	Check( DrnStaffOverlay.Sample is null && DrnStaffOverlay.Mounted is null, "off removes the overlay" );
	host.DiagnosticsNow( me, true ); host.Tick( 1.1f ); me.Caps.Remove( Cap.Diagnostics ); host.Tick( 1.1f );
	var sent = host.Samples.Count; host.Tick( 2f ); DrnStaffOverlay.Mounted?.Update();
	Check( DrnStaffOverlay.Sample is null && DrnStaffOverlay.Mounted is null && host.Samples.Count == sent, "losing the permission ends the samples and the overlay" );
	me.Caps.Add( Cap.Diagnostics );

	// The client's own guard: when the host says access shrank, camera and overlay close without waiting.
	DrnStaffAdmin.Granted( DrnStaffView.FreeCam, Guid.Empty );
	DrnStaffAdmin.Sampled( JsonSerializer.Serialize( s ) );
	DrnStaffAdmin.Changed();
	DrnStaffAdminLink.Sent[^1].Answer( new( true, DrnStaffAccess.None ) );
	Check( DrnStaffCamera.Mode == DrnStaffView.None && DrnStaffOverlay.Sample is null && !DrnStaffAdminAccess.CanOpen, "the client closes both when its access goes" );

	// An ordinary player gets none of it, even from a reply meant for someone else.
	Connection.Local = ordinary;
	host.FreeCamNow( me ); host.DiagnosticsNow( me, true ); host.Tick( 1.1f );
	Check( DrnStaffCamera.Mode == DrnStaffView.None && DrnStaffOverlay.Sample is null, "another player's client receives neither" );

	// What the overlay draws (razor markup, read as source).
	var root = typeof( Program ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
	var razor = File.ReadAllText( Path.Combine( root, "Code/Roleplay/Client/Interface/Staff/DrnStaffOverlay.razor" ) );
	string[] drawn = [ "@if ( DrnStaffCamera.Mode != DrnStaffView.None )", "? $\"Spectating {DrnStaffCamera.TargetName}\" : \"Spectating · player left\")", ": \"Free camera\";",
		"@if ( Sample is { } s )", "Server frame rate", "Your frame rate", "Title=\"Players\"", "Title=\"Objects\"", "Title=\"Props\"", "Title=\"Network\"", "Server memory",
		"@foreach ( var p in s.TopProps ?? [] )", "Text=@s.Missing", "DrnStaffCamera.TargetName, Sample, (int)LocalFps" ];
	Check( drawn.All( razor.Contains ), "the overlay names the view and lists every figure: missing " + string.Join( ", ", drawn.Where( d => !razor.Contains( d ) ) ) );

	Console.WriteLine( failed.Count == 0 ? $"StaffView passed {passed} checks" : $"{failed.Count} FAILED" );
	if ( failed.Count > 0 ) throw new Exception( string.Join( " | ", failed ) );
} );
