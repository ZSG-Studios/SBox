//
// Host only. One copy, made in the runner's Copy lane a slice of roots at a time. The copy RPC only
// checks, selects and answers (BlueprintServerHost), then hands its selected roots here and the job
// makes the copy over the next steps: each step serializes at most CopySliceRoots roots with
// DuplicationData.CreateFromObjects around one origin, recording each slice's own JSON as it goes, so
// no step ever writes the whole text; once every root is done, the merged blueprint is walked for its
// groups a batch at a time, and one root of more than MaxGroupObjects objects, which no paste could
// read in one piece, refuses the copy with group_too_big. At the end the same checks run as a one-shot copy
// (MaxChars, room to hold it, content), the blueprint is held and its download starts.
// Missing roots are skipped before serialization. Every serialized source must remain accessible.
//

using System.Text.Json.Nodes;

/// <summary>
/// One copy of a selection, serialized over the next steps in the Copy lane.
/// </summary>
public sealed class BlueprintCopyJob
{
	readonly Scene scene;
	readonly BlueprintCaller session;
	readonly Connection owner;
	List<GameObject> objects;
	readonly List<GameObject> serialized = new();
	internal System.Func<GameObject, bool> Access { get; set; }
	// Where each root was when the copy was asked for: slices are made over several steps, and a build that
	// is moving must not come out bent.
	readonly Dictionary<GameObject, Transform> posed = new();
	// Left out during the copy: not the player's to copy, or holding a part that can't be copied. And the
	// roots copied without their door hardware or another helper.
	readonly List<GameObject> denied = new();
	readonly List<GameObject> unfit = new();
	readonly List<GameObject> stripped = new();
	int restarts;
	// The roots that were welded or roped to the map.
	readonly List<GameObject> mapped = new();
	// The roots outside the copy that something in it was joined, linked or wired to.
	readonly HashSet<GameObject> outside = new();

	/// <summary>How many objects the selection left out as they can't be copied.</summary>
	public int Unsupported { get; set; }

	/// <summary>How many objects of others the selection left out.</summary>
	internal int LeftOut { get; set; }

	/// <summary>What is welded or roped to the selection and stayed out of it, for the player to be told.</summary>
	internal List<GameObject> Beyond { get; set; } = new();

	// The measuring before the choice, in a scene with many objects far from the box.
	List<GameObject> unsure;
	HashSet<GameObject> hit;
	BBox area;
	int scanned;
	System.Func<string> choose;

	/// <summary>
	/// Has the job measure <paramref name="roots"/> against <paramref name="box"/> first, adding what it touches to
	/// <paramref name="touched"/>, then call <paramref name="then"/>, which picks the objects or gives a refusal.
	/// </summary>
	internal void ScanFirst( List<GameObject> roots, BBox box, HashSet<GameObject> touched, System.Func<string> then )
	{
		unsure = roots;
		area = box;
		hit = touched;
		choose = then;
	}

	/// <summary>The objects to copy.</summary>
	internal void Choose( List<GameObject> chosen )
	{
		objects = chosen;
		posed.Clear();
		foreach ( var go in chosen )
			if ( go.IsValid() ) posed[go] = go.WorldTransform;
	}

	// One slice of the measuring, and after the last one the choice.
	bool Scan( int sliceRoots )
	{
		for ( var left = Math.Max( 1, sliceRoots ) * 4; left > 0 && scanned < unsure.Count; left-- )
		{
			var go = unsure[scanned++];
			if ( go.IsValid() && !go.IsDestroyed && BlueprintArea.Touches( area, go ) ) hit.Add( go );
		}
		if ( scanned < unsure.Count ) return false;

		unsure = null;
		var refused = choose();
		choose = null;
		return refused is not null && Finish( refused );
	}

	/// <summary>The names of what the selection left out, for the lines that tell the player.</summary>
	internal string UnsupportedNames { get; set; }
	internal string LeftOutNames { get; set; }
	internal int Unowned { get; set; }
	internal string UnownedNames { get; set; }
	// A part in the copy had a wire or link to something that isn't in it.
	bool cut;
	HashSet<Guid> inside;
	Dictionary<Guid, GameObject> sceneObjects;

	bool Allowed( GameObject go ) => go.IsValid() && !go.IsDestroyed && go.Scene == scene
		&& !BlueprintSelector.IsLeaving( go )
		&& (Access?.Invoke( go ) ?? OwnableExtensions.HasAccess( go, owner ))
		&& BlueprintBuildGuard.Allows( owner, go, true )
		&& BlueprintLeftOut.Selectable( go, owner );
	readonly Transform origin;
	readonly System.Func<BlueprintChunk, bool> send;
	BlueprintClip previous;
	BlueprintCopyMerge merge;
	BlueprintShape shape;
	BlueprintClusters groups;
	List<GameObject> slice;
	List<string> texts;
	string text;
	BlueprintData data;
	BlueprintClip prepared;
	int next;

	/// <summary>
	/// The next metered item. Finishing the root count alone does not publish a copy.
	/// </summary>
	public string Phase => IsDone ? "done" : unsure is not null ? "scan" : merge is null || next < objects.Count ? "roots"
		: groups is null || !groups.IsComplete ? "groups" : text is null ? "text"
		: data is null ? "validate" : prepared is null ? "prepare" : "publish";

	/// <summary>
	/// The id of the connection the copy belongs to.
	/// </summary>
	public Guid OwnerId => owner?.Id ?? Guid.Empty;

	/// <summary>
	/// How many selected roots are serialized so far, of <see cref="Total"/>.
	/// </summary>
	public int Done => next;

	/// <summary>
	/// How many roots the copy was given.
	/// </summary>
	public int Total => unsure?.Count ?? objects.Count;

	/// <summary>
	/// How many slices were serialized so far.
	/// </summary>
	public int Slices { get; private set; }

	/// <summary>
	/// True once the copy finished, was refused or was dropped.
	/// </summary>
	public bool IsDone { get; private set; }

	/// <summary>
	/// The refusal that ended the copy in the lane, or null. The player is told as one line either way.
	/// </summary>
	public string Refusal { get; private set; }

	/// <summary>
	/// A copy of <paramref name="objects"/> (held, not changed) around <paramref name="origin"/> for
	/// <paramref name="owner"/>, its download sent through <paramref name="send"/> once it is done
	/// (null holds it only).
	/// </summary>
	public BlueprintCopyJob( Scene scene, BlueprintCaller session, Connection owner, List<GameObject> objects, Transform origin, System.Func<BlueprintChunk, bool> send )
	{
		this.scene = scene;
		this.session = session;
		previous = session?.Clip;
		this.owner = owner;
		this.objects = objects;
		this.origin = origin;
		this.send = send;
		foreach ( var go in objects )
			if ( go.IsValid() ) posed[go] = go.WorldTransform;
	}

	/// <summary>
	/// One metered turn: a root slice, a group batch, text assembly, validation or publication.
	/// The driver charges each item and checks its budget before starting another.
	/// </summary>
	public bool Step( int sliceRoots )
	{
		// A copy that throws must end here: left queued it would throw every tick and hold up the lane.
		try { return Advance( sliceRoots ); }
		catch ( Exception e )
		{
			Log.Error( e, $"Blueprint copy stopped: {e.Message}" );
			// Past the publication only a notice or the download can fail: the copy is held.
			return Finish( prepared is not null && session?.Clip == prepared ? null : "blueprint.refuse.copy_failed" );
		}
	}

	bool Advance( int sliceRoots )
	{
		if ( !Current() ) return true;
		if ( !BlueprintGameItems.Allows( "blueprint" ) ) return Finish( "blueprint.refuse.not_allowed" );

		if ( unsure is not null ) return Scan( sliceRoots );

		var policy = BlueprintPolicy.Current();
		if ( merge is not null && next >= objects.Count ) return CompleteStep( policy );

		// Only a copy that gets a turn needs serialization buffers. The driver
		// charges their creation to this slice. A failed shape append stays null.
		if ( merge is null )
		{
			shape = new BlueprintShape();
			slice = new List<GameObject>( Math.Min( objects.Count, Math.Max( 0, sliceRoots ) ) );
			texts = new List<string>();
			merge = new BlueprintCopyMerge();
			inside = BlueprintLeftOut.Ids( objects );
			sceneObjects = BlueprintLeftOut.SceneObjects( scene );
		}

		// Recheck this batch before serialization and the entire set before publication.
		slice.Clear();
		while ( slice.Count < sliceRoots && next < objects.Count )
		{
			var go = objects[next++];
			if ( !go.IsValid() || go.IsDestroyed || BlueprintRemoval.IsPending( go ) ) continue;
			if ( !Allowed( go ) ) return Deny( go );
			slice.Add( go );
			serialized.Add( go );
		}

		if ( slice.Count > 0 )
		{
			Slices++;
			var made = DuplicationData.CreateFromObjects( slice, origin );
			if ( IsDone ) return true;
			for ( var i = 0; i < slice.Count && i < made.Objects.Count; i++ )
			{
				BlueprintLeftOut.DropPlayers( slice[i], made.Objects[i], made.PreviewModels, origin );
				BlueprintConstraints.DropDead( made.Objects[i], slice[i] );
				if ( BlueprintLeftOut.DropMapJoints( made.Objects[i], inside, sceneObjects ) ) mapped.Add( slice[i] );
				if ( made.Objects[i] is JsonObject entry && posed.TryGetValue( slice[i], out var pose ) )
				{
					var local = origin.ToLocal( pose );
					entry["Position"] = JsonValue.Create( local.Position );
					entry["Rotation"] = JsonValue.Create( local.Rotation );
					entry["Scale"] = JsonValue.Create( local.Scale );
				}
			}
			made.Bounds = BlueprintArea.CopyBounds( slice, origin );
			cut |= BlueprintLeftOut.Prune( made.Objects, inside, sceneObjects, outside );
			texts.Add( made.Objects.ToJsonString() );
			// Append before the merge moves the nodes out of this slice.
			if ( shape is not null && !shape.Append( made.Objects, policy.MaxGroupObjects ) ) shape = null;
			merge.Append( made );
		}

		return false;
	}

	// One object the player may not copy leaves only itself out. The rest of the list is asked at once, so the
	// copy starts over one time and not once for each.
	bool Deny( GameObject first )
	{
		var gone = new List<GameObject> { first };
		gone.AddRange( objects.Where( x => x != first && x.IsValid() && !BlueprintRemoval.IsPending( x ) && !Allowed( x ) ) );
		denied.AddRange( gone.Where( x => x.IsValid() && !x.IsDestroyed && !BlueprintRemoval.IsPending( x ) ) );
		return Restart( gone, "blueprint.refuse.not_yours" );
	}

	// Makes the copy again without <paramref name="gone"/>, so no weld, wire or bound of theirs stays in it.
	bool Restart( List<GameObject> gone, string refusal )
	{
		objects = objects.Where( x => !gone.Contains( x ) ).ToList();
		if ( objects.Count == 0 || ++restarts > 3 ) return Finish( refusal );

		merge = null;
		groups = null;
		shape = null;
		slice = null;
		texts = null;
		text = null;
		data = null;
		prepared = null;
		next = 0;
		Slices = 0;
		cut = false;
		outside.Clear();
		mapped.Clear();
		stripped.Clear();
		serialized.Clear();
		return false;
	}

	// Takes off what a paste would refuse. A whole object that can't be copied starts the copy over without it.
	bool Trim()
	{
		var removed = new HashSet<string>();
		var gone = new List<GameObject>();
		for ( var i = 0; i < merge.Data.Objects.Count && i < serialized.Count; i++ )
		{
			if ( merge.Data.Objects[i] is not JsonObject entry ) continue;
			var status = BlueprintTrim.Trim( entry, removed );
			if ( status == BlueprintTrim.Unfit ) gone.Add( serialized[i] );
			else if ( status == BlueprintTrim.Trimmed ) stripped.Add( serialized[i] );
		}

		if ( gone.Count > 0 )
		{
			unfit.AddRange( gone );
			return Restart( gone, BlueprintCircuitFormat.Refusal );
		}

		if ( stripped.Count > 0 )
		{
			BlueprintTrim.Cut( merge.Data.Objects, removed );
			texts = new List<string> { merge.Data.Objects.ToJsonString() };
		}

		groups = new BlueprintClusters();
		return false;
	}

	// An intervening upload or a replacement job wins. Never clear the replacement's slot.
	bool Current()
	{
		if ( IsDone ) return false;
		if ( session is not null && session.CopyJob == this && session.Clip == previous ) return true;
		Stop();
		return false;
	}

	bool CompleteStep( BlueprintPolicy policy )
	{
		if ( groups is null )
		{
			var done = Trim();
			if ( groups is null ) return done;
		}
		if ( !groups.IsComplete )
		{
			groups.GroupCap = policy.MaxGroupObjects;
			if ( !groups.Step( merge.Data.Objects, null, Math.Max( 1, policy.CopySliceRoots ) ) ) return false;
			if ( groups.UnsupportedCircuit ) return Finish( BlueprintCircuitFormat.Refusal );
			if ( groups.TooBig ) return Finish( "blueprint.refuse.group_too_big" );
			if ( merge.Data.Objects.Count == 0 ) return Finish( "blueprint.refuse.nothing_selected" );
			return false;
		}

		if ( text is null )
		{
			text = merge.WriteText( texts, origin );
			texts = null;
			if ( text.Length > policy.MaxChars ) return Finish( "blueprint.refuse.too_big" );
			return false;
		}

		if ( data is null )
		{
			var room = Room( policy );
			if ( room is not null ) return Finish( room );
			data = BlueprintData.From( merge.WriteNode( origin ), text );
			if ( data is null ) return Finish( "blueprint.refuse.bad_file" );
			var invalid = BlueprintServerHost.ContentRefusal( data, policy );
			if ( invalid is not null ) return Finish( invalid );
			return false;
		}

		// Sandbox lazily parses the entire JSON for BuilderPolicy. Building the clip and filling that cache is
		// a step of its own, so the step that publishes holds only the checks and the swap. All spawn
		// listeners still run on every paste.
		if ( prepared is null )
		{
			var made = new BlueprintClip( data, shape );
			var blocks = made.Spawner.BuilderBlocks;
			if ( IsDone ) return true;
			prepared = made;
			return false;
		}

		// No yield from the last checks through package setup, clipboard swap and download.
		if ( !Attached() ) return true;
		var refused = policy.Allow?.Invoke( owner );
		if ( !Attached() ) return true;
		var revision = BlueprintGameItems.Revision();
		refused ??= Room( policy ) ?? BlueprintServerHost.ContentRefusal( data, policy );
		if ( refused is not null ) return Finish( refused );

		foreach ( var go in serialized )
			if ( !Allowed( go ) ) return Deny( go );
		if ( !Attached() ) return true;

		if ( revision != BlueprintGameItems.Revision() && !BlueprintCircuitFormat.Allowed( data.Objects ) )
			return Finish( "blueprint.refuse.not_allowed" );
		session.Clip = prepared;
		if ( Unsupported > 0 && BlueprintOnce.Fresh( owner, "blueprint.notice.unsupported" ) )
			Notices.SendLocalizedNotice( owner, "info", BlueprintLook.Accent, "#blueprint.notice.unsupported", new Dictionary<string, string> { { "count", Unsupported.ToString() }, { "names", UnsupportedNames ?? "" } }, 8 );
		var theirs = LeftOut + denied.Count;
		var theirNames = string.Join( ", ", new[] { LeftOutNames, BlueprintLeftOut.Names( denied, owner ) }.Where( x => !string.IsNullOrEmpty( x ) ) );
		if ( theirs > 0 && BlueprintOnce.Fresh( owner, "blueprint.notice.others" ) )
			Notices.SendLocalizedNotice( owner, "info", BlueprintLook.Accent, "#blueprint.notice.others", new Dictionary<string, string> { { "count", theirs.ToString() }, { "names", theirNames } }, 8 );
		if ( unfit.Count > 0 && BlueprintOnce.Fresh( owner, "blueprint.notice.unfit" ) )
			Notices.SendLocalizedNotice( owner, "info", BlueprintLook.Accent, "#blueprint.notice.unfit", new Dictionary<string, string> { { "count", unfit.Count.ToString() }, { "names", BlueprintLeftOut.Names( unfit, owner ) } }, 8 );
		if ( stripped.Count > 0 && BlueprintOnce.Fresh( owner, "blueprint.notice.stripped" ) )
			Notices.SendLocalizedNotice( owner, "info", BlueprintLook.Accent, "#blueprint.notice.stripped", new Dictionary<string, string> { { "count", stripped.Count.ToString() }, { "names", BlueprintLeftOut.Names( stripped, owner ) } }, 8 );
		if ( Unowned > 0 && BlueprintOnce.Fresh( owner, "blueprint.notice.unowned" ) )
			Notices.SendLocalizedNotice( owner, "info", BlueprintLook.Accent, "#blueprint.notice.unowned", new Dictionary<string, string> { { "count", Unowned.ToString() }, { "names", UnownedNames ?? "" } }, 8 );
		if ( mapped.Count > 0 && BlueprintOnce.Fresh( owner, "blueprint.notice.map" ) )
			Notices.SendLocalizedNotice( owner, "info", BlueprintLook.Accent, "#blueprint.notice.map", new Dictionary<string, string> { { "count", mapped.Count.ToString() }, { "names", BlueprintLeftOut.Names( mapped, owner ) } }, 8 );
		// Kept apart from outside, which a copy starting over clears.
		var missing = outside.Concat( Beyond.Where( x => x.IsValid() && !serialized.Contains( x ) ) ).ToHashSet();
		if ( (cut || missing.Count > 0) && BlueprintOnce.Fresh( owner, "blueprint.notice.outside" ) )
			Notices.SendLocalizedNotice( owner, "info", BlueprintLook.Accent, "#blueprint.notice.outside", new Dictionary<string, string> { { "count", Math.Max( 1, missing.Count ).ToString() }, { "names", BlueprintLeftOut.Names( missing, owner ) } }, 8 );

		if ( send is not null )
		{
			session.Download.Start( text, policy.ChunkChars, send );

			// What the rates allow goes at once, so a small copy arrives without waiting for a tick.
			BlueprintPasteDriver.Find( scene )?.SendDownloads( RealTime.Now );
		}

		return Finish( null );
	}

	bool Attached()
	{
		if ( !Current() ) return false;
		if ( BlueprintOwners.Connected( OwnerId ) && BlueprintCallers.For( owner ) == session ) return true;
		Stop();
		return false;
	}



	string Room( BlueprintPolicy policy )
	{
		if ( text.Length > policy.MaxChars ) return "blueprint.refuse.too_big";
		return BlueprintServerHost.CopyRoom( session, text.Length, policy );
	}

	// Ends the job and frees the session's slot. A refusal goes to its player as one line.
	bool Finish( string refusal )
	{
		Stop();
		Refusal = refusal;
		if ( refusal is not null ) BlueprintOnce.Refuse( owner, refusal );
		return true;
	}

	/// <summary>
	/// Drops the copy without a refusal: its player left, or the scene is ending.
	/// </summary>
	public void Stop()
	{
		if ( IsDone ) return;

		IsDone = true;
		Refusal = null;
		previous = null;
		merge = null;
		groups = null;
		shape = null;
		slice = null;
		sceneObjects = null;
		serialized.Clear();
		Access = null;
		texts = null;
		text = null;
		data = null;
		prepared = null;
		if ( session is not null && session.CopyJob == this ) session.CopyJob = null;
	}
}
