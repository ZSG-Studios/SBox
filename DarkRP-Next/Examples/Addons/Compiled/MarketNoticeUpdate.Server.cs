using System;
using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>Hold the handle only while the market editor is updating the map notice.</summary>
internal static class MarketNoticeUpdate
{
	/// <summary>Abort the protected update if registration fails. Public assets remain readable.</summary>
	internal static bool TryBegin( Scene scene, out IDisposable pause ) =>
		Rp.Server.TryRegisterNoticeRule( scene, "quayside.market_update", 100,
			read => read.BoardId == "quayside.market", out pause );
}
