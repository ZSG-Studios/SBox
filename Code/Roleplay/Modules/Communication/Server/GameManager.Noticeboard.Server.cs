using DarkRPNext;

public sealed partial class GameManager
{
	private void ShowNoticeboard( Connection caller )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || Scene != Game.ActiveScene
			|| !ProfileReady( caller ) || !Connection.All.Contains( caller ) ) return;
		var scene = Scene;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var session = sessions[recipient];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() ) return;
		var settings = RpConfig.Current;
		bool CurrentReader() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
			&& Scene == scene && scene == Game.ActiveScene && scene.IsValid() && !scene.IsDestroyed
			&& ReferenceEquals( settings, RpConfig.Current ) && settings.Enabled( "Characters" ) && settings.Enabled( "Communication" )
			&& caller.Id == recipient && caller.SteamId.Value == account && caller.IsActive
			&& ReferenceEquals( Connection.Find( recipient ), caller ) && Connection.All.Contains( caller )
			&& ProfileReady( caller ) && ReferenceEquals( session, sessions[recipient] );
		if ( !CurrentReader() ) return;

		var player = FindLivePlayer( caller );
		if ( !player.IsValid() || !(player.Health > 0) || !player.Controller.IsValid()
			|| !IsCurrentPlayerData( player.PlayerData, caller ) ) return;

		var controller = player.Controller;
		var data = player.PlayerData;
		bool CurrentPawn() => player.IsValid() && ReferenceEquals( FindLivePlayer( caller ), player )
			&& player.Health > 0 && controller.IsValid() && ReferenceEquals( player.Controller, controller )
			&& ReferenceEquals( player.PlayerData, data ) && IsCurrentPlayerData( data, caller );

		GameObject AimTarget()
		{
			var eye = player.EyeTransform;
			if ( !(eye.Position.Distance( player.WorldPosition ) <= 100) ) return null;
			var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 110 )
				.IgnoreGameObjectHierarchy( player.GameObject ).Run();
			if ( !hit.Hit || hit.StartedSolid || !(eye.Position.Distance( hit.HitPosition ) <= 110) ) return null;
			return hit.GameObject;
		}

		var target = AimTarget();
		if ( !TryReadBoard( target, out var board, out var currentTarget ) )
		{
			ReplyIfCurrent( caller, "Aim directly at a nearby map noticeboard.", CurrentReader );
			return;
		}
		// Compiled rules may synchronously move a reader, replace a session or change a mount.
		if ( !CurrentReader() ) return;
		var allowed = NoticeAdmissionRules.CanRead( Scene, caller, board.Id );
		if ( !CurrentReader() ) return;
		if ( !allowed || !CurrentPawn() || !ReferenceEquals( AimTarget(), target )
			|| !TryReadBoard( target, out var fresh, out _ ) || fresh != board )
		{
			ReplyIfCurrent( caller, "Notice unavailable.", CurrentReader );
			return;
		}
		ReplyReader( caller, board.Heading, board.Message, () => CurrentReader() && CurrentPawn()
			&& ReferenceEquals( AimTarget(), target ) && currentTarget() && CurrentReader() && CurrentPawn() );
	}

	private bool TryReadBoard( GameObject target, out NoticeboardDefinition board, out Func<bool> currentTarget )
	{
		board = default;
		currentTarget = null;
		if ( !target.IsValid() ) return false;
		MapInstance LaunchMap()
		{
			var maps = Scene.GetAllComponents<MapInstance>()
				.Where( m => m.IsValid() && m.Active && m.UseMapFromLaunch && m.IsLoaded ).Take( 2 ).ToArray();
			return maps.Length == 1 ? maps[0] : null;
		}
		var map = LaunchMap();
		if ( map is null ) return false;
		var root = map.GameObject;
		if ( target == root || !target.IsAncestor( root ) || !NoticeboardCatalog.TryDiscover( [], out var boards, out _ ) ) return false;
		NoticeboardMarker[] Markers() => Scene.GetAllComponents<NoticeboardMarker>()
			.Where( m => m.IsValid() && m.Active && m.Scene == Scene && ReferenceEquals( m.Target, target )
				&& m.GameObject != root && m.GameObject.IsAncestor( root ) ).Take( 2 ).ToArray();
		var markers = Markers();
		if ( !NoticeboardBinding.TryResolve( Scene, target, markers, boards, out board ) ) return false;
		var holder = markers[0].GameObject;
		var id = board.Id;
		currentTarget = () => ReferenceEquals( LaunchMap(), map ) && ReferenceEquals( map.GameObject, root )
			&& target.IsValid() && target.Active && target.Scene == Scene && target.IsAncestor( root )
			&& Markers() is [var marker] && ReferenceEquals( marker, markers[0] )
			&& ReferenceEquals( marker.GameObject, holder ) && marker.BoardId == id;
		return true;
	}
}
