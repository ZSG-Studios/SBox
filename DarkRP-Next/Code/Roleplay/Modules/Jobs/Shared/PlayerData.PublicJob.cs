// The current job of each player, visible to everyone (scoreboard grouping, name plates).
// Set only by the host when the owner's private job title is delivered, and cleared when it is not.
// Empty means unknown: no job yet, jobs disabled, or the title could not be resolved.
public sealed partial class PlayerData
{
	/// <summary>Canonical job ID, for example <c>drn.citizen</c>, <c>drn.courier</c> or an approved addon job ID.</summary>
	[Sync( SyncFlags.FromHost )] public string PublicJobId { get; internal set; } = "";

	/// <summary>English job label.</summary>
	[Sync( SyncFlags.FromHost )] public string PublicJobTitle { get; internal set; } = "";

	/// <summary>French job label. Fall back to <see cref="PublicJobTitle"/> when empty.</summary>
	[Sync( SyncFlags.FromHost )] public string PublicJobTitleFrench { get; internal set; } = "";

	/// <summary>The label for the current language, or empty when the job is unknown.</summary>
	public string PublicJobLabel =>
		Game.Language?.SelectedCode?.StartsWith( "fr", System.StringComparison.OrdinalIgnoreCase ) == true
			&& !string.IsNullOrWhiteSpace( PublicJobTitleFrench ) ? PublicJobTitleFrench : PublicJobTitle ?? "";

	internal void SetPublicJob( string id, string english, string french )
	{
		if ( !Networking.IsHost ) return;
		id ??= ""; english ??= ""; french ??= "";
		if ( PublicJobId != id ) PublicJobId = id;
		if ( PublicJobTitle != english ) PublicJobTitle = english;
		if ( PublicJobTitleFrench != french ) PublicJobTitleFrench = french;
	}

	internal void ClearPublicJob() => SetPublicJob( "", "", "" );
}
