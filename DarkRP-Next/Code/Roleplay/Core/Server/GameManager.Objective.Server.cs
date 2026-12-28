using DarkRPNext;

/// <summary>Host side of the current objective (GameManager.Objective.cs). Held in memory per connection, never saved.</summary>
public sealed partial class GameManager
{
	private readonly Dictionary<Guid, (string Text, string Source)> objectives = new();
	private readonly Dictionary<Guid, double> objectiveReads = new();

	/// <summary>
	/// Host: set (or with empty <paramref name="text"/> clear) <paramref name="owner"/>'s current objective and push it to them.
	/// <paramref name="source"/> names the module (for example "services"); a module clears only its own objective. False when
	/// refused (not the dedicated host, no ready profile, bad text, or clearing another module's objective).
	/// </summary>
	internal bool SetObjective( Connection owner, string source, string text )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || owner is null || !ProfileReady( owner )
			|| source is not { Length: >= 1 and <= 32 } || (text?.Length ?? 0) > ObjectiveMaxLength ) return false;
		text = (text ?? "").Trim();
		if ( text.Any( char.IsControl ) ) return false;
		var current = objectives.GetValueOrDefault( owner.Id );
		if ( text.Length == 0 )
		{
			if ( current.Source is not null && current.Source != source ) return false;
			if ( !objectives.Remove( owner.Id ) ) return true;
		}
		else if ( current == (text, source) ) return true;
		else objectives[owner.Id] = (text, source);
		SendObjective( owner, Guid.Empty, paced: false );
		return true;
	}

	private void SendObjective( Connection caller, Guid request, bool paced = true )
	{
		if ( caller is null || !caller.IsActive || !Application.IsDedicatedServer || !ProfileReady( caller ) ) return;
		if ( paced )
		{
			if ( request == Guid.Empty ) return;
			var now = Time.NowDouble;
			if ( objectiveReads.TryGetValue( caller.Id, out var next ) && now < next ) return;
			objectiveReads[caller.Id] = now + 0.25;
			if ( objectiveReads.Count > 512 )
				foreach ( var id in objectiveReads.Keys.Where( id => Connection.Find( id ) is null ).ToArray() ) objectiveReads.Remove( id );
		}
		if ( objectives.Count > 512 )
			foreach ( var id in objectives.Keys.Where( id => Connection.Find( id ) is null ).ToArray() ) objectives.Remove( id );
		var (text, source) = objectives.GetValueOrDefault( caller.Id );
		using ( Rpc.FilterInclude( caller ) )
			ReceiveObjective( caller.Id, request, text ?? "", source ?? "" );
	}
}
