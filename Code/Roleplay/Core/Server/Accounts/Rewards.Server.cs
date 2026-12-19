namespace DarkRPNext;

internal static class Rewards
{
	internal static Profile Credit( Profile profile, int pay, Guid receipt ) =>
		receipt != Guid.Empty && profile.Sequence < int.MaxValue && pay > 0 && profile.Balance <= int.MaxValue - pay
			? profile with { Balance = profile.Balance + pay, Sequence = profile.Sequence + 1, Receipt = receipt } : null;
}
