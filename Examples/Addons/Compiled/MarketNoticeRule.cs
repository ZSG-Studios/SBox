namespace CityExamples
{
	using System;
	using DarkRPNext;

	/// <summary>Supply the resolved notice ID and the host's market update state.</summary>
	public readonly record struct NoticeRead( string BoardId, bool MarketBeingUpdated );

	/// <summary>Temporarily suspend reads of the market notice while its text changes.</summary>
	public static class MarketNoticeRule
	{
		public static bool TryRegister( DenyRuleRegistry<NoticeRead> rules, out IDisposable handle )
			=> rules.TryRegister( "quayside.market_update", 100,
				read => read.BoardId == "quayside.market" && read.MarketBeingUpdated, out handle );
	}
}
