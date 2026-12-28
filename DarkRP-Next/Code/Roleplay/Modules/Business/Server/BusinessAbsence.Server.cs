namespace DarkRPNext;

/// <summary>
/// A store clerk who walks off and stays off leaves their shift, so the NPC comes back. Pure: how long each on-duty
/// member has been away from the premises without a break.
/// </summary>
internal sealed class BusinessAbsence
{
	internal const int DefaultSeconds = 300;
	private readonly Dictionary<(string Business, long Account), double> since = new();

	/// <summary>True once the member has been <paramref name="far"/> for <paramref name="limit"/> seconds; 0 turns the rule off.</summary>
	internal bool Gone( string business, long account, bool far, double real, int limit )
	{
		var key = (business, account);
		if ( !far || limit <= 0 )
		{
			since.Remove( key );
			return false;
		}
		if ( !since.TryGetValue( key, out var left ) ) since[key] = left = real;
		return real - left >= limit;
	}

	internal void Forget( string business, long account ) => since.Remove( (business, account) );
}
