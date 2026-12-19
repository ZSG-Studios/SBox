#if !ENGINE
using DarkRPNext;
using Sandbox;

namespace DarkRPNext
{
	// The real DrnToolSettings (BuildAccess) reads [ClientEditable] properties through the engine TypeLibrary.
	// Its own rules are BuildAccess's; here only the audit's use of the verdict is checked.
	internal static class DrnToolSettings
	{
		internal static Func<GameObject, bool> Valid = _ => true;
		internal static bool ValidState( GameObject root ) => Valid( root );
	}
}

// DrnPlacementAudit (fd11e72): what replaced the deleted *Tool.Placement.Server.cs partials. Upstream Sandbox tools
// fire OnToolAction / OnPostToolAction; the audit reserves one burst root before, then checks, attributes and settles
// the created roots after, or destroys them and reports the reason to that player.
public sealed class RemoverTool : ToolMode { }

internal static class AuditChecks
{
	internal static void Run( Player builder, Model good, Func<List<GameObject>> one, Action<bool, string> check )
	{
		var scene = builder.Scene;
		var actor = builder.Owner;
		var bad = Model.Load( "models/table.vmdl" );
		// Restricted model policy (chair allowed, table blocked), restored afterwards.
		const string path = BuildingModelConfig.Path;
		var host = new Connection( 1290 ) { IsHost = true };
		var hadRules = FileSystem.Data.TryGetValue( path, out var priorRules );
		FileSystem.Data[path] = """{"Allowed":["models/chair.vmdl","models/table.vmdl"],"Blocked":["models/table.vmdl"]}""";
		BuildingModels.ReloadCommand( host );
		var audit = new DrnPlacementAudit( scene );
		IToolActionEvents events = audit;
		RealTime.NowDouble += 10; // a fresh two-root burst window
		var tool = new BalloonTool { Player = builder };

		IToolActionEvents.ActionData Pre( ToolMode by, Connection who, bool updating = false )
		{
			var e = new IToolActionEvents.ActionData { Tool = by, Player = who, UpdatingExisting = updating };
			events.OnToolAction( e );
			return e;
		}
		void Post( ToolMode by, Connection who, params GameObject[] created ) =>
			events.OnPostToolAction( new IToolActionEvents.PostActionData { Tool = by, Player = who, CreatedObjects = [.. created] } );
		GameObject Root( Model model )
		{
			var go = new GameObject { Scene = scene, WorldTransform = Transform.Zero };
			go.Components.Add( new Prop { GameObject = go, Model = model } );
			return go;
		}
		List<BuildingModels.Refusal> Since( int from ) =>
			BuildingModels.Refusals.Skip( from ).Where( r => r.Actor == actor ).Select( r => r.Reason ).ToList();
		// One placement through the audit: pre-event, then the post-event with what the tool created.
		(bool Cancelled, List<BuildingModels.Refusal> Reasons) Place( GameObject root )
		{
			var from = BuildingModels.Refusals.Count;
			if ( Pre( tool, actor ).Cancelled ) return (true, Since( from ));
			Post( tool, actor, root );
			return (false, Since( from ));
		}

		Application.IsDedicatedServer = false;
		var listen = Root( good );
		check( !Pre( tool, actor ).Cancelled && Run( () => Post( tool, actor, listen ) ) && !listen.IsDestroyed && listen.Item == null,
			"audit: a listen host leaves Sandbox placement alone" );
		listen.Destroy();
		Application.IsDedicatedServer = true;

		var plain = Root( good );
		check( !Pre( new RemoverTool { Player = builder }, actor ).Cancelled
			&& Run( () => Post( new RemoverTool { Player = builder }, actor, plain ) ) && !plain.IsDestroyed && plain.Item == null,
			"audit: tools that are not Sandbox placement tools are not audited" );
		plain.Destroy();
		check( Pre( tool, new Connection( actor.SteamId + 5000 ) ).Cancelled, "audit: a tool held by another player is cancelled" );
		check( !Pre( tool, actor, updating: true ).Cancelled, "audit: editing an existing object reserves nothing" );

		var placed = Root( good );
		var (cancelled, reasons) = Place( placed );
		check( !cancelled && !placed.IsDestroyed && placed.Item?.Owner == actor && reasons.Count == 0,
			"audit: an approved placement is attributed to the actor with no refusal" );

		void Refused( string label, GameObject root, BuildingModels.Refusal reason )
		{
			var (stopped, got) = Place( root );
			check( !stopped && root.IsDestroyed && root.Item == null && got.SequenceEqual( [reason] ),
				$"audit: {label} → destroyed, {reason} (got {string.Join( ",", got )})" );
		}
		Refused( "a blocked model", Root( bad ), BuildingModels.Refusal.ModelPolicy );
		var armed = Root( good );
		armed.Components.Add( new MotorEntity { GameObject = armed } );
		Refused( "a prohibited live component", armed, BuildingModels.Refusal.ProhibitedPart );
		var lost = Root( good );
		lost.WorldTransform = default;
		Refused( "a non-finite placement", lost, BuildingModels.Refusal.ProhibitedPart );
		DrnToolSettings.Valid = _ => false;
		Refused( "an unusable client setting", Root( good ), BuildingModels.Refusal.SettingInvalid );
		DrnToolSettings.Valid = _ => true;

		Pre( tool, actor ); // never finished: the next pre-event frees it
		var second = Root( good );
		check( !Place( second ).Cancelled && !second.IsDestroyed && second.Item?.Owner == actor,
			"audit: refused and abandoned placements gave their burst slot back" );
		check( one().Count == 0, "audit: settled tool placements share the burst with direct spawns" );
		var over = Place( Root( good ) );
		check( over.Cancelled && over.Reasons.SequenceEqual( [BuildingModels.Refusal.BurstLimit] ),
			"audit: a placement past the burst budget is cancelled → BurstLimit" );
		var stray = Root( good );
		var straySince = BuildingModels.Refusals.Count;
		Post( tool, actor, stray );
		check( stray.IsDestroyed && Since( straySince ).SequenceEqual( [BuildingModels.Refusal.BurstLimit] ),
			"audit: created roots without a reservation are destroyed → BurstLimit" );
		var mark = BuildingModels.Refusals.Count;
		Post( tool, actor, placed );
		check( !placed.IsDestroyed && placed.Item.Owner == actor && Since( mark ).Count == 0,
			"audit: an object already attributed to the actor is left alone" );

		Ropes( scene, Place, Since, Root, () => Root( bad ), one, actor, check );
		Blocks( builder, events, Since, Root, one, check );
		placed.Destroy();
		second.Destroy();
		if ( hadRules ) FileSystem.Data[path] = priorRules;
		else FileSystem.Data.Remove( path );
		BuildingModels.ReloadCommand( host );
		RealTime.NowDouble += 10;
	}

	// fb2d67f: a balloon or light rope's anchor (found through the body's ConstraintCleanup and SpringJoint) is
	// attributed and tracked as a rope, the burst settles bodies plus anchors, and only created scene roots are audited.
	private static void Ropes( Scene scene, Func<GameObject, (bool Cancelled, List<BuildingModels.Refusal> Reasons)> place,
		Func<int, List<BuildingModels.Refusal>> since, Func<Model, GameObject> root, Func<GameObject> blocked,
		Func<List<GameObject>> one, Connection actor, Action<bool, string> check )
	{
		var protection = PropProtection.Get( scene );
		var anchors = (Dictionary<GameObject, GameObject>)typeof( PropProtection )
			.GetField( "ropeAnchors", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance )
			.GetValue( protection );
		var good = Model.Load( "models/chair.vmdl" );
		var target = new GameObject( scene, false );
		target.SetParent( scene );
		(GameObject Body, GameObject Anchor) Rope( GameObject body )
		{
			var anchor = new GameObject( target, false, "anchor" );
			var item = new Ownable { GameObject = anchor };
			anchor.Item = item;
			anchor.Components.Add( item );
			RopeToolChecks.Connect( body, anchor, false );
			return (body, anchor);
		}
		bool Untouched() => !target.IsDestroyed && target.Item == null;

		RealTime.NowDouble += 10; // a fresh two-root window
		var (body, anchor) = Rope( root( good ) );
		var (cancelled, reasons) = place( body );
		check( !cancelled && reasons.Count == 0 && !body.IsDestroyed && body.Item?.Owner == actor
			&& !anchor.IsDestroyed && anchor.Item.Owner == actor && Untouched(),
			"audit rope: the body and its anchor are registered to the actor; the target is untouched" );
		check( anchors.TryGetValue( body, out var tracked ) && tracked == anchor
			&& anchors.TryGetValue( anchor, out var self ) && self == anchor,
			"audit rope: the pair is tracked as a rope (PropProtection.TrackRope), so rope removal guards apply" );
		var spare = one();
		check( spare.Count == 0, "audit rope: body plus anchor settle 2 burst roots on a fresh claim" );
		foreach ( var extra in spare ) extra.Destroy();

		RealTime.NowDouble += 10;
		var (refusedBody, refusedAnchor) = Rope( blocked() );
		var refused = place( refusedBody );
		check( !refused.Cancelled && refused.Reasons.SequenceEqual( [BuildingModels.Refusal.ModelPolicy] )
			&& refusedBody.IsDestroyed && refusedAnchor.IsDestroyed && refusedAnchor.Item.Owner == null && Untouched()
			&& !anchor.IsDestroyed,
			"audit rope: a refused rope placement destroys its anchor with the body, never the target" );

		var single = root( good );
		check( !place( single ).Cancelled && !single.IsDestroyed && single.Item?.Owner == actor,
			"audit rope: a one-piece placement settles on its own claim" );
		var (lateBody, lateAnchor) = Rope( root( good ) );
		var from = BuildingModels.Refusals.Count;
		var late = place( lateBody );
		var lateReasons = since( from );
		check( !late.Cancelled && lateReasons.SequenceEqual( [BuildingModels.Refusal.BurstLimit] )
			&& lateBody.IsDestroyed && lateAnchor.IsDestroyed && Untouched(),
			$"audit rope: a rope that no longer fits as 2 roots is destroyed whole with exactly one BurstLimit (got {string.Join( ",", lateReasons )})" );
		var retry = one();
		check( retry.Count == 1, "audit rope: the failed resettle gave its claim back" );
		foreach ( var extra in retry ) extra.Destroy();

		// Only roots: an object the tool reports that sits under the target is ignored.
		RealTime.NowDouble += 10;
		var nested = root( good );
		nested.SetParent( target );
		var nestedSince = BuildingModels.Refusals.Count;
		var under = place( nested );
		check( !under.Cancelled && since( nestedSince ).Count == 0 && !nested.IsDestroyed && nested.Item == null && Untouched(),
			"audit: a created object under the target is not audited; the target is never attributed or destroyed" );
		var freed = one();
		check( freed.Count == 1 && one().Count == 1, "audit: a placement with no created roots keeps no burst" );
		foreach ( var extra in freed ) extra.Destroy();

		single.Destroy();
		body.Destroy();
		anchor.SetParent( null );
		anchor.Destroy();
		nested.Destroy();
		target.Destroy();
		RealTime.NowDouble += 10;
	}

	// 154e147: the builder tool's block is audited too, but holds no pre-event claim (Sandbox's patched BuilderProp path
	// still holds its own); it is reserved for 1 after the action, attributed, or destroyed with one BurstLimit.
	private static void Blocks( Player builder, IToolActionEvents events, Func<int, List<BuildingModels.Refusal>> since,
		Func<Model, GameObject> root, Func<List<GameObject>> one, Action<bool, string> check )
	{
		var actor = builder.Owner;
		var good = Model.Load( "models/chair.vmdl" );
		var tool = new BuilderTool { Player = builder };
		(bool Cancelled, List<BuildingModels.Refusal> Reasons) Pre()
		{
			var from = BuildingModels.Refusals.Count;
			var e = new IToolActionEvents.ActionData { Tool = tool, Player = actor };
			events.OnToolAction( e );
			return (e.Cancelled, since( from ));
		}
		List<BuildingModels.Refusal> Post( GameObject block )
		{
			var from = BuildingModels.Refusals.Count;
			events.OnPostToolAction( new IToolActionEvents.PostActionData { Tool = tool, Player = actor, CreatedObjects = [block] } );
			return since( from );
		}
		List<GameObject> Drain()
		{
			var all = new List<GameObject>();
			for ( var spawned = one(); spawned.Count > 0; spawned = one() ) all.AddRange( spawned );
			return all;
		}

		RealTime.NowDouble += 10; // a fresh two-root window
		var block = root( good );
		var pre = Pre();
		var reasons = Post( block );
		check( !pre.Cancelled && pre.Reasons.Count == 0 && reasons.Count == 0 && !block.IsDestroyed && block.Item?.Owner == actor,
			"audit block: a builder block is attributed to the actor after the action" );
		var rest = Drain();
		check( rest.Count == 1, $"audit block: the block is charged exactly one burst root (room left {rest.Count})" );
		var full = Pre();
		check( !full.Cancelled && full.Reasons.Count == 0,
			"audit block: the builder tool holds no pre-event claim (not cancelled with the burst full)" );
		var late = root( good );
		var lateReasons = Post( late );
		check( late.IsDestroyed && late.Item == null && lateReasons.SequenceEqual( [BuildingModels.Refusal.BurstLimit] ),
			$"audit block: a block past the burst is destroyed with exactly one BurstLimit (got {string.Join( ",", lateReasons )})" );
		var again = Post( block );
		check( again.Count == 0 && !block.IsDestroyed && block.Item.Owner == actor,
			"audit block: a block already attributed to the actor is skipped" );
		RealTime.NowDouble += 10;
		var refill = Post( block ).Count == 0 ? Drain() : [];
		check( refill.Count == 2, "audit block: a skipped block is not charged again" );
		foreach ( var go in refill ) go.Destroy();

		foreach ( var go in rest ) go.Destroy();
		block.Destroy();
		RealTime.NowDouble += 10;
	}

	private static bool Run( Action action )
	{
		action();
		return true;
	}
}
#endif
