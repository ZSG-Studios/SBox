using System;
using System.Collections.Generic;
using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>Track the first 100 distinct bookmark receipts during one private observation period.</summary>
internal sealed class BinderyMilestone : IDisposable
{
	private const int Target = 100;
	private readonly HashSet<Guid> receipts = new();
	private IDisposable subscription;

	internal int Progress => receipts.Count;

	internal bool TryAttach( Scene scene )
	{
		if ( subscription != null ) return false;
		return Rp.Server.TryObservePurchases( scene, "bindery.milestone", 10, Observe, out subscription );
	}

	private void Observe( ProductPurchased fact )
	{
		if ( fact.ProductId == "bindery.bookmark" && receipts.Count < Target )
			receipts.Add( fact.Receipt );
	}

	public void Dispose()
	{
		subscription?.Dispose();
		subscription = null;
		receipts.Clear();
	}
}
