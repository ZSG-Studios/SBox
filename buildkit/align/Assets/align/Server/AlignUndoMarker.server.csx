/// <summary>
/// Host only. Sandbox's undo removes objects, so an Align move is undone through a small hidden
/// object holding this component: when the undo removes it, every object it recorded goes back to
/// where it was. One marker per action, so each action is one undo entry. Markers are listed in
/// <see cref="AlignServerHost.Undo"/>, whose single <see cref="AlignUndoListener"/> hears the undos.
/// </summary>
public sealed class AlignUndoMarker : Component
{
	readonly List<GameObject> targets = new();
	readonly List<Transform> before = new();
	// What each target was welded to, or null, and where that stood.
	readonly List<GameObject> supports = new();
	readonly List<Transform> supportsAt = new();

	/// <summary>
	/// The connection id of the player whose action this is. Set by <see cref="AlignUndoIndex.Add"/>.
	/// </summary>
	public Guid OwnerId { get; set; }

	/// <summary>
	/// When the marker was made. Informational: markers are trimmed in the order they were made.
	/// </summary>
	public RealTimeSince Age { get; set; }

	/// <summary>
	/// Whether <see cref="AlignUndoIndex"/> lists this marker (set by the index only).
	/// </summary>
	public bool Listed { get; set; }

	/// <summary>
	/// The object it was listed under (<see cref="AlignUndoIndex"/> only).
	/// </summary>
	public GameObject Holder { get; set; }

	/// <summary>
	/// Whether this marker has put its objects back already.
	/// </summary>
	public bool Restored { get; private set; }

	/// <summary>
	/// How many objects this marker will put back.
	/// </summary>
	public int Count => targets.Count;

	/// <summary>
	/// Remembers where <paramref name="target"/> is now, to put it back on undo.
	/// </summary>
	public void Record( GameObject target, Transform worldTransform ) => Record( target, worldTransform, null );

	/// <summary>
	/// As <see cref="Record(GameObject, Transform)"/>, for a part welded to <paramref name="support"/>: undo
	/// puts it back where it was on that, wherever that has gone since.
	/// </summary>
	public void Record( GameObject target, Transform worldTransform, GameObject support )
	{
		if ( !target.IsValid() ) return;

		targets.Add( target );
		before.Add( worldTransform );
		supports.Add( support );
		supportsAt.Add( support.IsValid() ? support.WorldTransform : new Transform() );
	}

	/// <summary>
	/// Puts every recorded object that still exists back where it was, with the parts on it: a welded part
	/// back to its place on what it is welded to, anything else to its place in the world. Runs once. One
	/// welded to something else since, or whose old place a player now stands in, stays where it is, and the
	/// marker's owner is told.
	/// </summary>
	public void Restore()
	{
		if ( Restored ) return;
		Restored = true;

		for ( int i = targets.Count - 1; i >= 0; i-- )
		{
			var target = targets[i];
			if ( !target.IsValid() ) continue;

			// Read anew for each: putting one back replaces joints.
			var links = new AlignLinks( target.Scene );
			var holder = links.Mount( target )?.Body;
			var elsewhere = holder.IsValid() && holder != supports[i];
			var at = holder.IsValid() && !elsewhere ? AlignMover.Carried( supportsAt[i], holder.WorldTransform, before[i] ) : before[i];
			if ( elsewhere || AlignMover.Held( target, links ) )
				AlignRefuse.Send( Connection.All.FirstOrDefault( x => x.Id == OwnerId ), "align.refuse.joined" );
			else if ( AlignMover.BlocksPlayer( target, at, links ) )
				AlignRefuse.Send( Connection.All.FirstOrDefault( x => x.Id == OwnerId ), "align.refuse.player_in_way" );
			else AlignMover.Place( target, at, links );
		}
	}

	protected override void OnDestroy()
	{
		AlignServerHost.Undo().Forget( this );
		base.OnDestroy();
	}
}
