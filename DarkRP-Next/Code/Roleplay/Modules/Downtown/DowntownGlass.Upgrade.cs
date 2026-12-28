using System;
using Sandbox;
#if !SERVER
using DarkRPNext.Client;
#endif

namespace DarkRPNext
{
	internal sealed partial class DowntownOverlay
	{
		internal bool OwnsPane( DowntownGlass pane )
		{
			if ( disposed || updating || removing || bound is null || !ReferenceEquals( CurrentMap(), bound ) ||
				roots.Count != activeOpenings.Count || !pane.IsValid() || !pane.Active || pane.IsProxy || pane.Scene != Scene )
				return false;
			var root = pane.GameObject;
			var slot = roots.IndexOf( root );
			return slot >= 0 && activeOpenings[slot].Kind == DowntownOpeningKind.Window &&
				root.IsValid() && !root.IsDestroyed && root.Active && ReferenceEquals( root.GetComponent<DowntownGlass>(), pane );
		}
	}

	internal sealed partial class DowntownGlass
	{
		private bool CanUpgradeTo( WindowUpgrade kind ) => DowntownGlassRules.Fitted( Upgrade, kind ) == WindowRefusal.None;

		private static bool UpgradeActor( Scene scene, Player pawn, Connection owner ) =>
			scene.IsValid() && scene == Game.ActiveScene && !scene.IsLoading && !scene.IsEditor && !Game.IsOnMenu &&
			owner is { IsActive: true } && owner.Id != Guid.Empty && ReferenceEquals( Connection.Find( owner.Id ), owner ) &&
			pawn.IsValid() && pawn.Active && pawn.Scene == scene && pawn.Health > 0 && !pawn.IsSeated && !pawn.IsDriving &&
			ReferenceEquals( pawn.Network.Owner, owner ) && pawn.Controller.IsValid() && pawn.Controller.Active &&
			pawn.PlayerData.IsValid() && ReferenceEquals( pawn.PlayerData.Network.Owner, owner );

		// Broken panes have no physics hit. Choose the nearest authored plane first,
		// even when it cannot be upgraded, then reject any intervening solid.
		private static DowntownGlass AimedPane( Scene scene, Player pawn )
		{
			var eye = pawn.EyeTransform;
			if ( !eye.Position.IsFinite || !eye.Forward.IsFinite || !(eye.Position.Distance( pawn.WorldPosition ) <= 100f) ) return null;
			var hit = scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 110f )
				.IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
			if ( hit.StartedSolid ) return null;
			var solid = hit.Hit ? hit.GameObject : null;
			DowntownGlass target = null;
			var nearest = float.PositiveInfinity;
			foreach ( var pane in scene.GetAllComponents<DowntownGlass>() )
			{
				// Only broken windows can be selected without a matching solid hit.
				if ( !pane.IsBroken && !ReferenceEquals( solid, pane.GameObject ) ) continue;
				if ( !pane.IsValid() || !pane.Active || pane.GameObject.IsDestroyed || !pane.AimsAtPane( eye, out var point ) ) continue;
				var distance = eye.Position.DistanceSquared( point );
				if ( !(distance <= 110f * 110f && distance < nearest) ) continue;
				if ( hit.Hit && !ReferenceEquals( solid, pane.GameObject ) && hit.Distance * hit.Distance < distance ) continue;
				nearest = distance;
				target = pane;
			}
			return target;
		}

#if !SERVER
		private static DowntownGlass LocalPane( Scene scene, out Player pawn )
		{
			pawn = Player.FindLocalPlayer();
			if ( Connection.Local is not { } owner || !UpgradeActor( scene, pawn, owner ) || !pawn.IsLocalPlayer ||
				!CityOverlay.HasLiveRecipient( GameManager.Current, owner.Id ) || DrnUsePrompt.OtherUiOwnsHint( scene ) ) return null;
			return AimedPane( scene, pawn );
		}

		private static string Key( DrnControl action ) => Input.UsingController
			? Input.GetButtonOrigin( action.ToString() )?.Trim() : DrnControls.Label( action );

		internal static string UpgradeHint( Scene scene )
		{
			var target = LocalPane( scene, out _ );
			if ( target is null || !target.CanUpgradeTo( WindowUpgrade.Bulletproof ) ) return null;
			var use = Key( DrnControl.Use );
			if ( string.IsNullOrWhiteSpace( use ) ) return null;
			var duck = Key( DrnControl.Duck );
			var run = Key( DrnControl.Run );
			var mesh = target.CanUpgradeTo( WindowUpgrade.Mesh ) && !string.IsNullOrWhiteSpace( duck ) ? $"{duck}+{use} Wire mesh" : null;
			var glass = !string.IsNullOrWhiteSpace( run ) ? $"{run}+{use} Bulletproof glass" : null;
			if ( mesh == null && glass == null ) return null;
			var state = target.IsBroken ? "Broken window" : "Window";
			if ( target.Upgrade == WindowUpgrade.Mesh ) state += " with mesh";
			return $"{state} · {mesh ?? glass}" + (mesh != null && glass != null ? $" · {glass}" : "");
		}

		internal static void ReadUpgradeInput( Scene scene )
		{
			if ( !Input.Pressed( "Use" ) || Input.Down( "attack1" ) || Input.Down( "attack2" ) ) return;
			var duck = Input.Down( "Duck" );
			var run = Input.Down( "Run" );
			if ( !duck && !run ) return;
			var target = LocalPane( scene, out var pawn );
			if ( target is null ) return;
			// The chord belongs to this window, never to a carry/use target behind broken glass.
			Input.Clear( "Use" );
			if ( duck == run || string.IsNullOrWhiteSpace( Key( DrnControl.Use ) ) ||
				string.IsNullOrWhiteSpace( Key( duck ? DrnControl.Duck : DrnControl.Run ) ) ) return;
			// The host answers a window that can't take this with the reason.
			var kind = duck ? WindowUpgrade.Mesh : WindowUpgrade.Bulletproof;
			if ( DrnDevSession.Active )
				ShowRefusal( target.ApplyWindowRequest( Connection.Local, pawn, pawn.GameObject.Id, target.Upgrade, target.IsBroken, kind ) );
			else
				target.RequestWindowUpgrade( pawn.GameObject.Id, (int)target.Upgrade, target.IsBroken, (int)kind );
		}
#endif

		[Rpc.Host]
		private void RequestWindowUpgrade( Guid pawnId, int expected, bool broken, int kind )
		{
#if SERVER
			var caller = Rpc.Caller;
			if ( !Application.IsDedicatedServer || !Networking.IsHost || caller == null ||
				GameManager.Current is not { } manager || manager.WindowUpgradePlayer( caller, true ) is not { } pawn ||
				(kind != (int)WindowUpgrade.Mesh && kind != (int)WindowUpgrade.Bulletproof) ) return;
			var refusal = ApplyWindowRequest( caller, pawn, pawnId, (WindowUpgrade)expected, broken, (WindowUpgrade)kind );
			if ( refusal == WindowRefusal.None ) KeepSaved();
			else
				using ( Rpc.FilterInclude( caller ) )
					ReceiveUpgradeRefusal( caller.Id, (byte)refusal );
#endif
		}

		[Rpc.Broadcast( NetFlags.HostOnly )]
		private void ReceiveUpgradeRefusal( Guid recipient, byte reason )
		{
#if !SERVER
			if ( Application.IsDedicatedServer || Connection.Local is not { } local || local.Id != recipient ) return;
			ShowRefusal( (WindowRefusal)reason );
#endif
		}

#if !SERVER
		private static double nextRefusalNotice;

		// Repeated presses on the same window stay quiet.
		private static void ShowRefusal( WindowRefusal reason )
		{
			if ( DowntownGlassRules.Text( reason ) is not { } text || RealTime.NowDouble < nextRefusalNotice ) return;
			nextRefusalNotice = RealTime.NowDouble + 1.5;
			DarkRPNext.Client.DrnNotify.Show( DarkRPNext.Client.DrnNotifyKind.Warning, text, key: "window-refusal", icon: "block", seconds: 4 );
		}
#endif

		private WindowRefusal ApplyWindowRequest( Connection caller, Player pawn, Guid pawnId, WindowUpgrade expected, bool broken, WindowUpgrade kind )
		{
			if ( !Networking.IsHost || !DowntownHost.Active || !IsValid || !Active || IsProxy ) return WindowRefusal.Unavailable;
			if ( !UpgradeActor( Scene, pawn, caller ) || pawnId == Guid.Empty || pawn.GameObject.Id != pawnId ) return WindowRefusal.NotNow;
			var fitted = DowntownGlassRules.Fitted( Upgrade, kind );
			if ( fitted != WindowRefusal.None ) return fitted;
			if ( Upgrade != expected || IsBroken != broken ) return WindowRefusal.Changed;
			if ( Scene.Get<DowntownOverlay>() is not { } overlay || !overlay.OwnsPane( this ) ) return WindowRefusal.Unavailable;
#if !SERVER
			if ( !DrnDevSession.Active || !ReferenceEquals( Connection.Local, caller ) ||
				!ReferenceEquals( Player.FindLocalPlayer(), pawn ) ) return WindowRefusal.Unavailable;
#endif
			var eye = pawn.EyeTransform;
			if ( !ReferenceEquals( AimedPane( Scene, pawn ), this ) ) return WindowRefusal.OutOfReach;
			if ( !UpgradeActor( Scene, pawn, caller ) || pawn.EyeTransform.Position != eye.Position ||
				pawn.EyeTransform.Forward != eye.Forward ) return WindowRefusal.NotNow;
			if ( !overlay.OwnsPane( this ) || Upgrade != expected || IsBroken != broken ) return WindowRefusal.Changed;
#if SERVER
			if ( !ReferenceEquals( GameManager.Current?.WindowUpgradePlayer( caller, false ), pawn ) ) return WindowRefusal.NotNow;
#endif
			if ( TryApplyUpgrade( kind ) ) return WindowRefusal.None;
			return IsBroken && !OpeningClear() ? WindowRefusal.Blocked : WindowRefusal.Unavailable;
		}
	}

#if !SERVER
	internal sealed class DowntownWindowInput : GameObjectSystem<DowntownWindowInput>
	{
		public DowntownWindowInput( Scene scene ) : base( scene )
		{
			if ( !scene.IsEditor )
				Listen( Stage.StartUpdate, -90, () => DowntownGlass.ReadUpgradeInput( Scene ), "Downtown window upgrades" );
		}
	}
#endif
}

#if SERVER
public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal double NextWindowUpgrade;
	}

	internal Player WindowUpgradePlayer( Connection caller, bool begin )
	{
		if ( !ProfileReady( caller ) || !caller.IsActive || caller.SteamId.Value == 0 ||
			!ReferenceEquals( Connection.Find( caller.Id ), caller ) ) return null;
		if ( begin )
		{
			var now = RealTime.NowDouble;
			var session = sessions[caller.Id];
			if ( !double.IsFinite( now ) || now < session.NextWindowUpgrade ) return null;
			session.NextWindowUpgrade = now + 0.25;
		}
		var pawn = FindLivePlayer( caller );
		return pawn.IsValid() && IsCurrentPlayerData( pawn.PlayerData, caller ) ? pawn : null;
	}
}
#endif
