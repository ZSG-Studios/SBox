namespace DarkRPNext;

/// <summary>Scene-local host policy. Publish both operator files together after validation.</summary>
internal sealed class NeedsSetup
{
	private sealed record Snapshot( NeedsPolicy Policy, FoodApprovals Food );
	private Snapshot current = new( NeedsPolicy.Defaults, FoodApprovals.EmptySnapshot );
	private bool loading;

	internal NeedsPolicy Policy => current.Policy;
	internal FoodApprovals Food => current.Food;
	internal bool ShowFoodPicker => current.Policy is { Enabled: true, ShowFoodPicker: true };
	internal bool ShowFoodSuggestion => current.Policy is { Enabled: true, ShowFoodPicker: true, ShowFoodSuggestion: true };
	internal bool AvoidFoodWaste => ShowFoodSuggestion && current.Policy.AvoidFoodWaste;
	internal int? LowFullnessTarget => current.Policy is { Enabled: true, ShowLowFullnessDistance: true } policy
		? policy.LowFullnessHint : null;
	internal bool ShowFoodInfo => current.Policy is { Enabled: true, ShowFoodInfo: true };
	internal bool ShowFoodCapacity => ShowFoodInfo && current.Policy.ShowFoodCapacity;
	internal bool DebitsEnabled => current.Policy is { Enabled: true, AllowV4FoodDebits: true };

	internal bool TryReload( out string error )
	{
		if ( loading )
		{
			error = "Needs setup reload already in progress.";
			return false;
		}

		loading = true;
		try
		{
			if ( !NeedsConfig.TryReadPolicy( current.Policy, out var policy, out error )
				|| !current.Food.TryReadSnapshot( out var food, out error ) ) return false;

			current = new Snapshot( policy, food );
			return true;
		}
		finally
		{
			loading = false;
		}
	}
}
