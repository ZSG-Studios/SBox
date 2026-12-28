#if SERVER
using DarkRPNext;

namespace DarkRPNext
{
	internal sealed partial class PropertyTitleLookup
	{
		/// <summary>The server shows access lists (sharing policy ShowAccessList) and titles are live.</summary>
		internal bool AccessListShown => Live && sharingReady && sharing.ShowAccessList && ReferenceEquals( Get( Scene ), this );
	}
}

// U4-11 property access page on the host (Server APIs). Each bound property group on the current map is checked through
// its own door object with the same PropertyTitleLookup calls rp_access_list and rp_access use (Lookup, CanListAccess,
// CanGrant, SetCoOwner), so ownership, the access gate, the sharing policy and title revisions are all enforced there.
// Two requests a second per player; replies go only to the caller.
public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal Guid PropertyAccessRead;
		internal Dictionary<string, PropertyDoorTitle> ReviewedProperties;
	}

	private readonly Dictionary<Guid, double> propertyAccessNext = new();

	private bool PropertyAccessPaced( Connection caller )
	{
		var now = RealTime.NowDouble;
		if ( propertyAccessNext.TryGetValue( caller.Id, out var next ) && now < next ) return false;
		if ( propertyAccessNext.Count > 256 )
			foreach ( var stale in propertyAccessNext.Where( x => x.Value <= now ).Select( x => x.Key ).ToArray() ) propertyAccessNext.Remove( stale );
		propertyAccessNext[caller.Id] = now + DrnPropertyAccessWire.RequestInterval;
		return true;
	}

	private bool PropertyAccessActor( Connection caller ) =>
		caller is not null && Application.IsDedicatedServer && Networking.IsHost && ProfileReady( caller ) && caller.IsActive
		&& ReferenceEquals( Connection.Find( caller.Id ), caller ) && Connection.All.Contains( caller )
		&& RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Characters" ) && RpConfig.Current.Enabled( "Property" );

	// Owned titles on this map, one observation each, through the group's door object.
	private IEnumerable<PropertyDoorTitle> OwnedPropertyTitles( Connection caller, PropertyTitleLookup lookup )
	{
		var account = (long)caller.SteamId;
		if ( account <= 0 || PropertyBindings.Get( Scene ) is not { } bindings ) yield break;
		foreach ( var (key, target, _) in bindings.BoundGroups() )
		{
			if ( lookup.Lookup( target, out var observed ) != PropertyLookupStatus.Found || observed.Title.Key != key
				|| observed.Title.Owner != account ) continue;
			yield return observed;
		}
	}

	private void PropertyAccessListOnHost( Connection caller, Guid request )
	{
		if ( request == Guid.Empty || caller is null ) return;
		void Send( DrnPropertyAccessStatus status, string rows = "" )
		{
			using ( Rpc.FilterInclude( caller ) ) ReceiveMyPropertyAccess( caller.Id, request, (byte)status, rows );
		}
		if ( !PropertyAccessActor( caller ) ) { Send( DrnPropertyAccessStatus.Unavailable ); return; }
		if ( !PropertyAccessPaced( caller ) ) { Send( DrnPropertyAccessStatus.Busy ); return; }
		var lookup = PropertyTitleLookup.Get( Scene );
		if ( lookup is null ) { Send( DrnPropertyAccessStatus.Unavailable ); return; }
		if ( !lookup.AccessListShown ) { Send( DrnPropertyAccessStatus.Disabled ); return; }

		var bindings = PropertyBindings.Get( Scene );
		var names = new Dictionary<long, (string Name, bool Online)>();
		var session = sessions[caller.Id];
		var reviewed = new Dictionary<string, PropertyDoorTitle>( StringComparer.Ordinal );
		var rows = new List<DrnPropertyAccess>();
		foreach ( var observed in OwnedPropertyTitles( caller, lookup ).Take( DrnPropertyAccessWire.MaxProperties ) )
		{
			if ( !lookup.CanListAccess( caller, observed.Target, observed ) ) continue;
			var title = bindings is not null && bindings.TryResolve( observed.Target, out _, out _, false, out var label ) && label is { Length: > 0 }
				? label : observed.Door.Group.Title ?? observed.Title.Key.GroupId;
			var holders = observed.Title.Grants
				.GroupBy( g => g.Account )
				.Take( DrnPropertyAccessWire.MaxHolders )
				.Select( g =>
				{
					var (name, online) = AccessHolderName( g.Key, names );
					return new DrnAccessHolder( g.Key, name, online, g.Any( x => x.Action == PropertyAction.Use ), g.Any( x => x.Action == PropertyAction.Lock ) );
				} ).ToArray();
			reviewed[observed.Title.Key.GroupId] = observed;
			rows.Add( new DrnPropertyAccess( observed.Title.Key.GroupId, title, lookup.CanGrant( PropertyAction.Use ), lookup.CanGrant( PropertyAction.Lock ), holders ) );
		}
		if ( !PropertyAccessActor( caller ) || !ReferenceEquals( sessions[caller.Id], session ) ) return;
		session.PropertyAccessRead = request;
		session.ReviewedProperties = reviewed;
		Send( DrnPropertyAccessStatus.Ok, DrnPropertyAccessWire.Pack( rows ) );
	}

	private void PropertyAccessChangeOnHost( Connection caller, string property, long account, byte right, bool allow, Guid request, Guid review )
	{
		if ( request == Guid.Empty || caller is null ) return;
		void Send( DrnPropertyAccessResult result )
		{
			using ( Rpc.FilterInclude( caller ) )
				ReceivePropertyAccessChange( caller.Id, request, ListingField( property, 65 ), account, (byte)result );
		}
		if ( !PropertyAccessActor( caller ) ) { Send( DrnPropertyAccessResult.Unavailable ); return; }
		if ( !PropertyAccessPaced( caller ) ) { Send( DrnPropertyAccessResult.Busy ); return; }
		if ( property is not { Length: > 0 and <= 65 } || right > 1 || account <= 0 || account == (long)caller.SteamId
			|| account.ToString( System.Globalization.CultureInfo.InvariantCulture ).Length != 17 )
		{
			Send( DrnPropertyAccessResult.Invalid );
			return;
		}
		var lookup = PropertyTitleLookup.Get( Scene );
		if ( lookup is null ) { Send( DrnPropertyAccessResult.Unavailable ); return; }
		var action = right == 0 ? PropertyAction.Use : PropertyAction.Lock;
		var owned = OwnedPropertyTitles( caller, lookup ).FirstOrDefault( t => t.Title.Key.GroupId == property );
		if ( owned.Title is null
			|| lookup.Check( caller, owned.Target, owned, PropertyAction.Grant ) != PropertyDecision.Owner )
		{
			Send( DrnPropertyAccessResult.NotOwner );
			return;
		}
		// The current owner may have sold and reacquired this group since opening the list.
		var session = sessions[caller.Id];
		if ( review == Guid.Empty || session.PropertyAccessRead != review
			|| session.ReviewedProperties is not { } reviewed || !reviewed.TryGetValue( property, out var listed )
			|| !ReferenceEquals( listed.Title, owned.Title ) )
		{
			Send( DrnPropertyAccessResult.Unconfirmed );
			return;
		}
		if ( allow && !lookup.CanGrant( action ) ) { Send( DrnPropertyAccessResult.GrantsDisabled ); return; }
		if ( allow && !Connection.All.Any( c => c.SteamId.Value == account && ProfileReady( c ) ) )
		{
			Send( DrnPropertyAccessResult.RecipientOffline );
			return;
		}
		// Use the reviewed binding as well as the snapshot. SetCoOwner revalidates both at append.
		var done = lookup.SetCoOwner( caller, owned.Target, listed, account, action, allow );
		// Use and Lock arrive separately. Advance only over this write's single revision,
		// never across another edit or a transfer. Idempotent writes keep the old snapshot.
		if ( done && listed.Title.Grants.Any( g => g.Account == account && g.Action == action ) != allow )
		{
			reviewed.Remove( property );
			if ( lookup.Lookup( owned.Target, out var next ) == PropertyLookupStatus.Found
				&& next.Title.Key == listed.Title.Key && next.Title.Owner == listed.Title.Owner
				&& next.Title.Revision == listed.Title.Revision + 1 )
				reviewed[property] = listed with { Title = next.Title };
		}
		if ( done ) Log.Info( $"[drn.property] {(long)caller.SteamId} {(allow ? "granted" : "revoked")} {action} on {property} for {account} (M menu)" );
		Send( done ? DrnPropertyAccessResult.Done : DrnPropertyAccessResult.Unconfirmed );
	}

	private (string Name, bool Online) AccessHolderName( long account, Dictionary<long, (string, bool)> names )
	{
		if ( names.TryGetValue( account, out var known ) ) return known;
		var online = Connection.All.FirstOrDefault( c => c.SteamId.Value == account );
		var value = online is null ? ("Offline player", false)
			: (characterNames.Get( online.Id ) is { Length: > 0 } character ? character : online.DisplayName, true);
		names[account] = value;
		return value;
	}
}
#endif
