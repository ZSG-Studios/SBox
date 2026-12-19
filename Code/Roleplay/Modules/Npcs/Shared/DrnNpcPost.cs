namespace DarkRPNext;

/// <summary>
/// The Use side of a placed business NPC (Docs/Places.md). It sits on the NPC's root beside Server's
/// <see cref="DrnBusinessNpc"/>. Pressing only asks the host: the host checks life, range and line of sight from the
/// player's eye to the NPC and answers with the screen to open (<c>GameManager.NpcPostOpened</c>). The NPC itself is
/// the only thing in the world: there is no marker, label or arrow.
/// </summary>
[Title( "DarkRP Next NPC Post" ), Category( "DarkRP Next" ), Icon( "badge" )]
public sealed class DrnNpcPost : Component, Component.IPressable
{
	/// <summary>The post id from the post list (e.g. <c>downtown.bank</c>).</summary>
	[Sync( SyncFlags.FromHost )] public string PostId { get; set; }

	/// <summary>What Use opens.</summary>
	[Sync( SyncFlags.FromHost )] public DrnNpcPostKind Kind { get; set; }

	/// <summary>Short English name for the tooltip and the City directory.</summary>
	[Sync( SyncFlags.FromHost )] public string DisplayName { get; set; }

	/// <summary>Business id the NPC stands in for, empty for the city.</summary>
	[Sync( SyncFlags.FromHost )] public string Business { get; set; }

	/// <summary>The object id a Use request names.</summary>
	public Guid PostKey => GameObject.Id;

	/// <summary>Every active post in <paramref name="scene"/>.</summary>
	public static IEnumerable<DrnNpcPost> In( Scene scene ) =>
		scene is null ? Enumerable.Empty<DrnNpcPost>() : scene.GetAll<DrnNpcPost>().Where( x => x.IsValid() && x.Active );

	/// <summary>The active post with this object id, or null.</summary>
	public static DrnNpcPost Find( Scene scene, Guid key ) =>
		key == Guid.Empty ? null : In( scene ).FirstOrDefault( x => x.GameObject.Id == key );

	/// <summary>The teller's desk ATM (a child object Banking checks on its own), or null for other kinds.</summary>
	public DrnAtm DeskAtm => Kind == DrnNpcPostKind.Teller
		? GameObject.Components.Get<DrnAtm>( FindMode.EnabledInSelfAndDescendants ) : null;

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) =>
		new Component.IPressable.Tooltip( string.IsNullOrWhiteSpace( DisplayName ) ? DrnNpcPostRules.DefaultName( Kind ) : DisplayName,
			DrnNpcPostRules.Icon( Kind ), DrnNpcPostRules.Hint( Kind ) );

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => Active && LocalPresser( e );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !Active || !LocalPresser( e ) ) return false;
		GameManager.RequestNpcPostOpen( PostKey );
		return true;
	}

	// Only the local player's own controller asks; the host repeats every check.
	private static bool LocalPresser( Component.IPressable.Event e )
	{
		if ( e.Source is not PlayerController controller || !controller.IsValid() ) return false;
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Health > 0 && ReferenceEquals( player.Controller, controller );
	}
}
