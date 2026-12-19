namespace DarkRPNext;

/// <summary>
/// Host bookkeeping for one cash pickup, free of the scene so it can be tested alone. A claim is taken before the
/// journal write and kept if the write may have committed, so the cash is credited at most once. A merge consumes
/// the other claim for good.
/// </summary>
internal sealed class CashDropClaim
{
	internal CashDropClaim( int amount ) => Amount = Math.Max( 0, amount );

	internal int Amount { get; private set; }
	internal bool Taken { get; private set; }

	/// <summary>Take the cash for one pickup. False when already taken or empty.</summary>
	internal bool TryClaim()
	{
		if ( Taken || Amount <= 0 ) return false;
		Taken = true;
		return true;
	}

	/// <summary>Give back a claim whose write was refused (nothing was written).</summary>
	internal void Release() => Taken = false;

	/// <summary>Consume <paramref name="other"/> into this claim. False leaves both unchanged.</summary>
	internal bool TryAbsorb( CashDropClaim other )
	{
		if ( other is null || ReferenceEquals( other, this ) || Taken || other.Taken || other.Amount <= 0
			|| Amount > int.MaxValue - other.Amount ) return false;
		other.Taken = true;
		Amount += other.Amount;
		return true;
	}

	/// <summary>Consume the claim without crediting anyone (despawn). False when already taken.</summary>
	internal bool TryExpire()
	{
		if ( Taken ) return false;
		Taken = true;
		return true;
	}
}
