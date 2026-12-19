using System;
using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>While stock is scarce, veto another bookmark for buyers already holding one.</summary>
internal static class BinderyPurchaseRule
{
	/// <summary>The trusted scene owner keeps the handle until the restriction ends.</summary>
	internal static bool TryRegister( Scene scene, out IDisposable registration ) =>
		Rp.Server.TryRegisterPurchaseRule( scene, "bindery.short_supply", 100,
			request => request.ProductId == "bindery.bookmark" && request.HeldCount >= 1,
			out registration );
}
