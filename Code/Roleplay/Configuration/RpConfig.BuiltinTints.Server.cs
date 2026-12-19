using Sandbox;
using System;

namespace DarkRPNext;

// Observe the accepted job store without forcing lazy job initialization or keeping a scene alive.
internal sealed partial class BuiltinJobConfig
{
	private static readonly WeakReference<Scene> doctorScene = new( null );
	private static readonly WeakReference<BuiltinJobConfig> doctorJobs = new( null );

	partial void CaptureDoctorRegistration( ref Action accepted )
	{
		var scene = Game.ActiveScene;
		accepted = () =>
		{
			if ( scene is null || !ReferenceEquals( scene, Game.ActiveScene ) ) return;
			doctorScene.SetTarget( scene );
			doctorJobs.SetTarget( this );
		};
	}

	internal static BuiltinJobPolicy DoctorPolicy =>
		doctorScene.TryGetTarget( out var scene ) && ReferenceEquals( scene, Game.ActiveScene )
		&& scene.IsValid() && !scene.IsDestroyed && doctorJobs.TryGetTarget( out var jobs ) ? jobs.Current : null;
}

public static partial class RpConfig
{
	static partial void DiagnoseBuiltinJobs( RpSettings settings, ref string summary )
	{
		var jobs = BuiltinJobConfig.DoctorPolicy;
		if ( jobs is null )
		{
			summary += "\nBuilt-in tint suggestions unchecked (job policy not loaded)."
				+ "\nAllowOperatorDemotion = unavailable (no accepted job policy)."
				+ "\nDemotionRejoinSeconds = unavailable.";
			return;
		}

		var blocker = !settings.Enabled( "Jobs" ) ? "blocked by Modules.Jobs"
			: !settings.Enabled( "Characters" ) ? "blocked by Modules.Characters"
			: !jobs.AllowOperatorDemotion ? "opt-in off" : null;
		var delay = blocker is null ? $"Same-role delay after a new successful demotion: {jobs.DemotionRejoinSeconds}s."
			: "Demotion inactive. No new same-role delay.";
		summary += $"\nAllowOperatorDemotion = {jobs.AllowOperatorDemotion} ({blocker ?? "policy enabled, individual eligibility unchecked"})"
			+ $"\nDemotionRejoinSeconds = {jobs.DemotionRejoinSeconds}. {delay}"
			+ " Voluntary switch cooldown and existing deadlines are unchanged."
			+ $"\nBuilt-in tint checks\nCitizenTint = {settings.DescribeUniformTint( jobs.CitizenTint )}"
			+ $"\nCourierTint = {settings.DescribeUniformTint( jobs.CourierTint )}";
	}
}
