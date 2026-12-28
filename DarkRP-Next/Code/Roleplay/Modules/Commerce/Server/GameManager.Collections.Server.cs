using DarkRPNext;

public sealed partial class GameManager
{
	private readonly CollectionGoalsConfig collectionGoals = new();

	partial void ReadCollectionGoal( Connection owner, int index, bool french, ref string message ) =>
		ReadCollection( owner, index, french, false, ref message );

	partial void ReadMissingItems( Connection owner, int index, bool french, ref string message ) =>
		ReadCollection( owner, index, french, true, ref message );

	private bool TryReadCollections( Connection owner, out IReadOnlyList<CollectionGoalsConfig.Goal> goals, out Profile profile )
	{
		goals = null;
		profile = null;
		if ( !Application.IsDedicatedServer || !Networking.IsHost
			|| !ProfileReady( owner ) || !owner.IsActive || !ReferenceEquals( Connection.Find( owner.Id ), owner )
			|| RpConfig.Current is not { } settings || !settings.Enabled( "Characters" ) || !settings.Enabled( "Inventory" ) ) return false;

		var session = sessions[owner.Id];
		var before = Accounts.Get( owner.Id );
		if ( !collectionGoals.TryRefresh( out _ ) || !collectionGoals.Enabled ) return false;

		// A settings read may outlive the original session or the inventory snapshot.
		if ( !ProfileReady( owner ) || !owner.IsActive || !ReferenceEquals( Connection.Find( owner.Id ), owner )
			|| sessions[owner.Id] != session || !ReferenceEquals( Accounts.Get( owner.Id ), before )
			|| !ReferenceEquals( RpConfig.Current, settings ) ) return false;

		goals = collectionGoals.Goals;
		profile = before;
		return true;
	}

	partial void ReadCollectionSources( Connection owner, int index, bool french, ref string message )
	{
		if ( index is < 1 or > 12 || !TryReadCollections( owner, out var goals, out var profile )
			|| index > goals.Count ) return;

		message = CollectionDeficits( goals[index - 1], profile, french, true );
	}

	// At most four validated products, each with at most 48 characters of authored guidance.
	private static string CollectionDeficits( CollectionGoalsConfig.Goal goal, Profile profile, bool french, bool sources )
	{
		var heading = sources ? "Sources" : french ? "Collection suivie" : "Tracked collection";
		var rows = new List<string>( 5 ) { $"{heading} — {goal.GetTitle( french )}" };
		foreach ( var target in goal.Targets.OrderBy( item => item.Key, StringComparer.Ordinal ) )
		{
			var missing = target.Value - Math.Clamp( profile.Inventory.GetValueOrDefault( target.Key ), 0, target.Value );
			if ( missing == 0 ) continue;
			var row = $"{target.Key} × {missing}";
			if ( sources )
			{
				var hint = goal.GetSource( target.Key, french ) ?? (french ? "Aucune indication." : "No hint.");
				row += $" — {hint}";
			}
			rows.Add( row );
		}
		if ( rows.Count == 1 ) rows.Add( french ? "Collection complète." : "Collection complete." );
		return string.Join( "\n", rows );
	}

	partial void TrackCollection( Connection owner, int index, bool french, ref string message )
	{
		if ( index is < -1 or > 12 || !Application.IsDedicatedServer || !Networking.IsHost
			|| !ProfileReady( owner ) || !owner.IsActive || !ReferenceEquals( Connection.Find( owner.Id ), owner ) ) return;

		var session = sessions[owner.Id];
		if ( index == -1 )
		{
			session.TrackedGoalId = null;
			message = french ? "Suivi arrêté." : "Collection tracking cleared.";
			return;
		}

		var previous = session.TrackedGoalId;
		if ( index == 0 && previous is null )
		{
			message = french ? "Aucune collection suivie." : "No tracked collection.";
			return;
		}
		if ( !TryReadCollections( owner, out var goals, out var profile ) || index > goals.Count
			|| session.TrackedGoalId != previous ) return;

		var goal = index == 0 ? goals.FirstOrDefault( item => item.Id == previous ) : goals[index - 1];
		if ( goal is null )
		{
			session.TrackedGoalId = null;
			return;
		}
		if ( index > 0 ) session.TrackedGoalId = goal.Id;
		message = CollectionDeficits( goal, profile, french, false );
	}

	partial void ReadCollectionDirectory( Connection owner, int page, bool french, ref string message )
	{
		const int size = 3;
		if ( page is < 1 or > 4 || !TryReadCollections( owner, out var goals, out var profile ) ) return;

		var start = (page - 1) * size;
		var total = goals.Count;
		if ( start >= total ) return;
		var rows = new List<string>( size + 1 ) { $"Collections — {page}/{(total + size - 1) / size}" };
		for ( var i = start; i < Math.Min( start + size, total ); i++ )
		{
			var goal = goals[i];
			var completed = 0;
			foreach ( var target in goal.Targets )
				if ( profile.Inventory.GetValueOrDefault( target.Key ) >= target.Value ) completed++;

			rows.Add( $"{i + 1}. {goal.GetTitle( french )} — {completed}/{goal.Targets.Count}" );
		}
		message = string.Join( "\n", rows );
	}

	private void ReadCollection( Connection owner, int index, bool french, bool missingOnly, ref string message )
	{
		if ( index is < 1 or > 12 || !TryReadCollections( owner, out var goals, out var profile )
			|| index > goals.Count ) return;

		var session = sessions[owner.Id];
		var settings = RpConfig.Current;
		var labels = inventoryLabels.TryRefresh( out _ ) ? inventoryLabels : null;
		// The optional label read can replace the caller, holdings or goals even on failure.
		if ( !ProfileReady( owner ) || !owner.IsActive || !ReferenceEquals( Connection.Find( owner.Id ), owner )
			|| sessions[owner.Id] != session || !ReferenceEquals( Accounts.Get( owner.Id ), profile )
			|| !ReferenceEquals( RpConfig.Current, settings ) || !ReferenceEquals( collectionGoals.Goals, goals ) ) return;

		var goal = goals[index - 1];
		var rows = new List<string> { $"Collection {index}/{goals.Count} — {goal.GetTitle( french )}" };
		var remaining = 0;
		foreach ( var target in goal.Targets.OrderBy( item => item.Key, StringComparer.Ordinal ) )
		{
			var owned = Math.Clamp( profile.Inventory.GetValueOrDefault( target.Key ), 0, target.Value );
			var missing = target.Value - owned;
			remaining += missing;
			if ( missingOnly && missing == 0 ) continue;
			var row = missingOnly ? $"{target.Key} × {missing}" : $"{target.Key} {owned}/{target.Value}";
			rows.Add( labels?.Get( target.Key, french ) is string label ? $"{row} — {label}" : row );
		}

		if ( remaining == 0 )
		{
			rows.Add( french ? "Collection complète." : "Collection complete." );
			if ( goal.GetCompletionNote( french ) is { Length: > 0 and <= 60 } note ) rows.Add( note );
		}
		else
		{
			rows.Add( french ? $"Unités restantes : {remaining}" : $"Remaining units: {remaining}" );
			if ( missingOnly && goal.GetHint( french ) is { Length: > 0 } hint ) rows.Add( hint );
		}
		message = string.Join( "\n", rows );
	}
}
