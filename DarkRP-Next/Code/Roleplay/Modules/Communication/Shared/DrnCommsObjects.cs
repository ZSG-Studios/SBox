namespace DarkRPNext;

/// <summary>
/// A city mailbox: a real object players walk up to. Use opens the Messages page on Letters with posting and
/// collecting unlocked while the player stays in range. The host spawns one per configured site
/// (darkrp/communication.json "Sites"), or a map or NPC desk can carry the component. Every letter request names this
/// object and the host checks range again.
/// </summary>
[Title( "DarkRP Next Mailbox" ), Category( "DarkRP Next" ), Icon( "markunread_mailbox" )]
public sealed class DrnMailbox : Component, Component.IPressable
{
	/// <summary>Model used until a site names another. Assets owns the file; a box stands in while it is missing.</summary>
	public const string DefaultModel = "models/drn/comms/mailbox.vmdl";

	[Sync( SyncFlags.FromHost )] public string Label { get; set; }

	/// <summary>True on the host for mailboxes Communication spawned from config.</summary>
	internal bool Spawned { get; set; }

	public Guid MailboxId => GameObject.Id;

	public static IEnumerable<DrnMailbox> In( Scene scene ) =>
		scene is null ? Enumerable.Empty<DrnMailbox>() : scene.GetAll<DrnMailbox>().Where( x => x.IsValid() && x.Active );

	public static DrnMailbox Find( Scene scene, Guid id ) =>
		id == Guid.Empty ? null : In( scene ).FirstOrDefault( x => x.GameObject.Id == id );

	/// <summary>The nearest mailbox within <paramref name="range"/> of <paramref name="position"/>, or null.</summary>
	public static DrnMailbox Near( Scene scene, Vector3 position, float range ) =>
		In( scene ).Where( x => x.WorldPosition.Distance( position ) <= range ).OrderBy( x => x.WorldPosition.Distance( position ) ).FirstOrDefault();

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) =>
		new Component.IPressable.Tooltip( string.IsNullOrWhiteSpace( Label ) ? "Mailbox" : Label, "markunread_mailbox",
			DrnComms.LettersWaiting > 0 ? $"Collect {DrnComms.LettersWaiting} letter{(DrnComms.LettersWaiting == 1 ? "" : "s")}" : "Post or collect letters" );

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => Active && DrnCommsObjects.LocalPresser( e );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !Active || !DrnCommsObjects.LocalPresser( e ) ) return false;
		DrnComms.OpenMailbox( MailboxId );
		return true;
	}
}

/// <summary>
/// A bulletin board: a real object with player notices pinned to it. Use opens the board in the Messages page; looking
/// at it shows a short preview of the newest titles (<see cref="Preview"/>, drawn by HUD). Notices are saved under
/// <see cref="BoardId"/>, so a board keeps them across restarts.
/// </summary>
[Title( "DarkRP Next Bulletin Board" ), Category( "DarkRP Next" ), Icon( "push_pin" )]
public sealed class DrnBulletinBoard : Component, Component.IPressable
{
	/// <summary>Model used until a site names another. It carries its own lettering; the live notices show on the board screen.</summary>
	public const string DefaultModel = "models/drn/comms/bulletin_board.vmdl";

	/// <summary>Stable id the notices are saved under (a–z, 0–9, - and _). Set by the site config or in the scene.</summary>
	[Property, Sync( SyncFlags.FromHost )] public string BoardId { get; set; } = "";

	[Property, Sync( SyncFlags.FromHost )] public string Label { get; set; }

	/// <summary>The newest notice titles, one per line (at most three), kept current by the host. Public: anyone can read a board.</summary>
	[Sync( SyncFlags.FromHost )] public string Preview { get; set; } = "";

	/// <summary>Live notices on the board, kept current by the host.</summary>
	[Sync( SyncFlags.FromHost )] public int Count { get; set; }

	internal bool Spawned { get; set; }

	public Guid ObjectId => GameObject.Id;

	public static IEnumerable<DrnBulletinBoard> In( Scene scene ) =>
		scene is null ? Enumerable.Empty<DrnBulletinBoard>() : scene.GetAll<DrnBulletinBoard>().Where( x => x.IsValid() && x.Active );

	public static DrnBulletinBoard Find( Scene scene, Guid id ) =>
		id == Guid.Empty ? null : In( scene ).FirstOrDefault( x => x.GameObject.Id == id );

	/// <summary>Preview lines for the HUD look-at card.</summary>
	public IReadOnlyList<string> PreviewLines =>
		string.IsNullOrEmpty( Preview ) ? Array.Empty<string>() : Preview.Split( '\n', StringSplitOptions.RemoveEmptyEntries ).Take( 3 ).ToArray();

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) =>
		new Component.IPressable.Tooltip( string.IsNullOrWhiteSpace( Label ) ? "Bulletin board" : Label, "push_pin",
			Count == 0 ? "No notices yet. Pin one" : $"{Count} notice{(Count == 1 ? "" : "s")}" );

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => Active && DrnCommsObjects.LocalPresser( e );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !Active || !DrnCommsObjects.LocalPresser( e ) ) return false;
		DrnComms.OpenBoard( ObjectId );
		return true;
	}
}

internal static class DrnCommsObjects
{
	// Only the local player's own controller opens a screen; the host repeats every check.
	internal static bool LocalPresser( Component.IPressable.Event e )
	{
		if ( e.Source is not PlayerController controller || !controller.IsValid() ) return false;
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Health > 0 && ReferenceEquals( player.Controller, controller );
	}
}
