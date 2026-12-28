namespace DarkRPNext;

internal static partial class DrnCardActions
{
	// Enough for one click on a full selection; a script gets no more than this per second.
	private const int PerSecond = 64;
	private static readonly Dictionary<Guid, (double Start, int Count)> pace = new();

	private static bool Paced( Connection actor )
	{
		var now = Time.NowDouble;
		if ( pace.Count > 256 ) pace.Clear();
		pace.TryGetValue( actor.Id, out var window );
		if ( now - window.Start >= 1 || now < window.Start ) window = (now, 0);
		pace[actor.Id] = (window.Start, window.Count + 1);
		return window.Count < PerSecond;
	}

	/// <summary>Host: one object, one change. Freeze and unfreeze need the physgun right, colour and material the tool right.</summary>
	internal static void Apply( Connection actor, GameObject target, Kind kind, Color colour, string material )
	{
		if ( !Networking.IsHost || actor is null || !BuildLedger.Active( actor ) || !Paced( actor ) ) return;
		var pawn = Player.FindForConnection( actor );
		if ( !pawn.IsValid() || pawn.Health <= 0 || !target.IsValid() || target.IsDestroyed || target.Scene != pawn.Scene ) return;
		var root = target.Network?.RootGameObject ?? target;
		if ( root.IsProxy || root.Tags.Has( "world" ) || root.Tags.Has( "player" ) || root.FindPlayer().IsValid() ) return;
		if ( !DrnBuildAccess.BuildingEnabled() ) { DrnBuildRefusals.Send( actor, DrnBuildRefusal.BuildingOff ); return; }

		var admin = Permissions.Has( actor, Permissions.Admin );
		if ( DrnCityLock.IsCity( root ) && !admin ) { DrnBuildRefusals.Send( actor, DrnBuildRefusal.CityProperty ); return; }
		// Only player builds. An owner who has left is handled by the city.
		var ownable = root.Components.Get<Ownable>( FindMode.EverythingInSelf );
		if ( !ownable.IsValid() || (ownable.Owner is null && !admin) ) { DrnBuildRefusals.Send( actor, DrnBuildRefusal.NotYours ); return; }
		var right = kind is Kind.Freeze or Kind.Unfreeze ? DrnPartyPermission.Physgun : DrnPartyPermission.Tool;
		if ( !DrnPropGrants.HasAccess( root, actor, right ) ) { DrnBuildRefusals.Send( actor, DrnBuildRefusal.NotYours ); return; }

		// One admin log entry per change that happened; refusals are logged by DrnBuildRefusals.
		void Log( string action, string detail ) =>
			DrnAdminLog.Write( DrnLogCategory.Building, action, actor, detail, ownable.Owner );

		switch ( kind )
		{
			case Kind.Freeze:
			case Kind.Unfreeze:
				// Clients need the refresh, as after the physics gun's freeze, or the menu keeps offering Freeze.
				if ( root.GetComponent<Rigidbody>() is { } body && body.MotionEnabled != (kind == Kind.Unfreeze) )
				{
					body.MotionEnabled = kind == Kind.Unfreeze;
					body.Network.Refresh( body );
					Log( kind == Kind.Freeze ? "card freeze" : "card unfreeze", root.Name );
				}
				break;

			case Kind.Colour:
				if ( !DrnToolPolicy.Allows( "ColourTool" ) ) { DrnBuildRefusals.Send( actor, DrnBuildRefusal.ToolNotApproved ); return; }
				if ( !float.IsFinite( colour.r + colour.g + colour.b + colour.a ) || !Colours.Any( c => c.Value == colour ) ) return;
				foreach ( var renderer in Renderers( root ) )
				{
					if ( renderer.GetComponent<Prop>() is { } prop && prop.IsValid() ) prop.Tint = colour;
					else renderer.Tint = colour;
					renderer.GameObject.Network?.Refresh();
				}
				Log( "card colour", $"{root.Name} {Colours.First( c => c.Value == colour ).Name}" );
				break;

			case Kind.Material:
				if ( !DrnToolPolicy.Allows( "MaterialTool" ) ) { DrnBuildRefusals.Send( actor, DrnBuildRefusal.ToolNotApproved ); return; }
				Material loaded = null;
				if ( !string.IsNullOrEmpty( material ) )
				{
					if ( !DrnMaterialPolicy.Allows( material ) || (loaded = Material.Load( material )) is null )
					{
						DrnBuildRefusals.Send( actor, DrnBuildRefusal.MaterialNotAllowed );
						return;
					}
				}
				var was = MaterialOf( root );
				foreach ( var renderer in Renderers( root ) )
				{
					renderer.MaterialOverride = loaded;
					renderer.GameObject.Network?.Refresh();
				}
				Log( "card material", $"{root.Name} {(loaded is null ? "original" : material)}" );
				CityChange( actor, root, "material", was, MaterialOf( root ) );
				break;
		}
	}

	/// <summary>The material every model under <paramref name="root"/> wears, as the staff log writes it.</summary>
	internal static string MaterialOf( GameObject root ) =>
		string.Join( ", ", Renderers( root ).Select( r => r.MaterialOverride?.ResourcePath ?? "original" ).Distinct() );

	/// <summary>
	/// Host: a staff change to a city object's material or breakable state, in the staff log with who, what, where and
	/// both values. Nothing for a player's build, or when nothing changed.
	/// </summary>
	internal static void CityChange( Connection actor, GameObject root, string what, string before, string after )
	{
		if ( !Networking.IsHost || actor is null || !root.IsValid() || !DrnCityLock.IsCity( root ) || before == after ) return;
		DrnAdminLog.Write( DrnLogCategory.Staff, $"city {what}", actor, $"{what} on {root.Name}: {before} -> {after}",
			at: root.WorldPosition );
	}

	private static IEnumerable<ModelRenderer> Renderers( GameObject root ) =>
		root.GetComponentsInChildren<ModelRenderer>().Where( r => !r.GameObject.FindPlayer().IsValid() ).ToArray();
}
