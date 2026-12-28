using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Sale by trade (Business-Plan section 2, project rule): on-duty staff who may sell offer the chosen product
/// to a player standing beside them. <c>GameManager.RequestStoreTrade( steamId, product, request )</c> (exact SteamID, so
/// names never mismatch) is answered by <c>StoreTradeResult</c>: None means offered, else a refusal worded by
/// <c>DrnStoreRules.Reason</c>. The host checks duty, permission, stock and both distances and opens the buyer's store
/// screen with that row for the store's trade time. The list here only shows who is within the site's synced
/// TradeDistance; the host decides.
/// </summary>
public partial class DrnStoreScreen
{
	private sealed record Nearby( Connection Connection, string Name, float Distance );

	private string offerFor;
	private readonly List<Nearby> nearby = new();
	private double nextNearbyScan;
	private Guid offerRequest;
	private double offerSince;
	private string offerProduct;

	private float OfferReach
	{
		get
		{
#if !SERVER
			var site = DrnStoreSite.Find( Game.ActiveScene, Snapshot.Site );
			if ( site.IsValid() && site.TradeDistance > 0 ) return site.TradeDistance;
#endif
			return 200f;
		}
	}

	// The business behind this counter when the local player is on duty there and may sell.
	private DrnMyBusiness? SellerBusiness
	{
		get
		{
#if !SERVER
			var site = DrnStoreSite.Find( Game.ActiveScene, Snapshot.Site );
			var ids = new[] { site.IsValid() ? site.SiteId : null, DrnDevSession.Active ? "dev.store" : null };
			foreach ( var mine in GameManager.LocalBusinesses )
				if ( ids.Contains( mine.Id ) && mine.OnDuty && DrnBusinessRules.Has( mine.Permissions, DrnBusinessPermission.Sell ) )
					return mine;
#endif
			return null;
		}
	}

	private bool CanOffer( DrnStoreRow row ) =>
		Snapshot.Mode == DrnStoreMode.Staffed && Snapshot.Kind != DrnStoreKind.Car && row.Stock != 0 && SellerBusiness is not null;

	private bool Offering( DrnStoreRow row ) => offerFor == row.ProductId && CanOffer( row );

	private bool OfferWaiting => offerRequest != Guid.Empty;

	private void ToggleOffer( DrnStoreRow row )
	{
		offerFor = offerFor == row.ProductId ? null : row.ProductId;
		nextNearbyScan = 0;
		ScanNearby();
	}

	private void ScanNearby()
	{
		nearby.Clear();
		if ( offerFor is null ) return;
		var me = Player.FindLocalPlayer();
		if ( !me.IsValid() ) return;
		var reach = OfferReach;
		foreach ( var c in Connection.All )
		{
			if ( c is null || c == Connection.Local ) continue;
			var pawn = Player.FindForConnection( c );
			if ( !pawn.IsValid() || pawn.Health <= 0 ) continue;
			var distance = pawn.WorldPosition.Distance( me.WorldPosition );
			if ( distance <= reach ) nearby.Add( new Nearby( c, c.DisplayName ?? "Player", distance ) );
		}
		nearby.Sort( ( a, b ) => a.Distance.CompareTo( b.Distance ) );
#if !SERVER
		// Editor dev session: Stores' dev host answers a trade with you as both seller and buyer.
		if ( DrnDevSession.Active && Connection.Local is { } local ) nearby.Add( new Nearby( local, "Test buyer (you)", 0 ) );
#endif
	}

	private void TickOffer( double now )
	{
		if ( OfferWaiting && now - offerSince > ReplySeconds )
		{
			offerRequest = Guid.Empty;
			Notify( DrnNotifyKind.Error, "The store didn't answer the offer. Try again." );
		}
		if ( offerFor is null || now < nextNearbyScan ) return;
		nextNearbyScan = now + 1;
		ScanNearby();
	}

	private void SendOffer( DrnStoreRow row, Nearby buyer )
	{
		if ( !CanOffer( row ) || OfferWaiting || buyer.Connection is null ) return;
		Subscribe();
		offerRequest = Guid.NewGuid();
		offerSince = RealTime.NowDouble;
		offerProduct = row.ProductId;
#if !SERVER
		GameManager.RequestStoreTrade( buyer.Connection.SteamId.Value.ToString(), row.ProductId, offerRequest );
#endif
	}

	private void ReceiveTrade( Guid request, DrnStoreRefusal refusal, string productId, string buyerName )
	{
		if ( request != offerRequest ) return;
		offerRequest = Guid.Empty;
		var name = Snapshot.Rows.FirstOrDefault( r => r.ProductId == (productId ?? offerProduct) ).Name ?? "it";
		if ( refusal == DrnStoreRefusal.None )
		{
			offerFor = null;
			Notify( DrnNotifyKind.Success, $"Offered {name} to {buyerName}. They can buy it at their screen for a short while." );
		}
		else Notify( DrnNotifyKind.Warning, DrnStoreRules.Reason( refusal ) );
	}

	private int HashOffer() => HashCode.Combine( offerFor, offerRequest, nearby.Count, nearby.Count > 0 ? nearby[0].Connection?.Id : null );
}
