// Read side of the Mayor's office for Rp.CityOffice (Api/CityOffice.Server.cs). Voting owns the election state.
public sealed partial class GameManager
{
	/// <summary>Whole seconds left in the Mayor's term, or 0 with no Mayor.</summary>
	internal int MayorTermSecondsLeft =>
		CityHead == 0 ? 0 : (int)Math.Clamp( Math.Ceiling( termEnd - RealTime.NowDouble ), 0, int.MaxValue );
}
