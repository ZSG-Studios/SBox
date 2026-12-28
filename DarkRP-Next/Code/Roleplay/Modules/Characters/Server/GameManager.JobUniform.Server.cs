using DarkRPNext;
using DarkRPNext.Api;

/// <summary>
/// Required job uniforms (Rulings "Job uniform enforcement"): while a player holds a job whose brief sets UniformRequired
/// (job-briefs.json, with its SuggestedTint) or a city job (CityJobs, e.g. Police), they wear that tint. It is put on at spawn and
/// on job change (checked each second, no cooldown), and any other tint is refused with DrnAppearanceRefusal.UniformRequired.
/// Leaving the job frees the choice again. Off when Appearance, Jobs or Characters are off, or the tint is not allowed.
/// </summary>
public sealed partial class GameManager
{
	private double nextUniformCheck;
	private readonly Dictionary<string, (double Until, object Settings, int? Tint)> uniformCache = new( StringComparer.Ordinal );

	/// <summary>The tint <paramref name="owner"/>'s current job requires, or null.</summary>
	internal int? RequiredUniform( Connection owner )
	{
		if ( owner is null || RpConfig.Current is not { } settings || !TryReadSessionJob( owner, out var job ) || job == "drn.citizen" ) return null;
		var now = RealTime.NowDouble;
		if ( uniformCache.TryGetValue( job, out var cached ) && cached.Until > now && ReferenceEquals( cached.Settings, settings ) )
			return cached.Tint;
		int? configured = null;
		if ( CityJobs.Find( job ) is { } city ) configured = city.Tint;
		else if ( job != "drn.courier" && JobCatalogStartup.For( Scene )?.ActiveJobIds() is { } approved )
		{
			var briefs = new JobBriefConfig();
			if ( briefs.TryReload( approved, out _ ) && briefs.GetUniformRequired( job ) ) configured = briefs.GetSuggestedTint( job );
		}
		var tint = AllowedUniformTint( settings, configured )?.Id;
		uniformCache[job] = (now + 10, settings, tint);
		return tint;
	}

	partial void AdvanceJobUniforms()
	{
		var now = RealTime.NowDouble;
		if ( now < nextUniformCheck || !Application.IsDedicatedServer || !Networking.IsHost || Scene.IsEditor ) return;
		nextUniformCheck = now + 1;
		foreach ( var session in sessions.Values.ToArray() )
		{
			if ( session.Owner is not { } owner || !ProfileReady( owner ) || RequiredUniform( owner ) is not int tint ) continue;
			if ( FindLivePlayer( owner ) is not { } pawn || !pawn.IsValid() || pawn.Health <= 0
				|| !IsCurrentPlayerData( pawn.PlayerData, owner ) || pawn.PlayerData.ClothingPreset == tint ) continue;
			pawn.PlayerData.ClothingPreset = tint;
		}
	}
}
