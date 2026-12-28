using DarkRPNext;

// Editor dev session for U4-11 (see DrnDevSession). When the dev apartment is owned (GameManager.DevSession.Property.cs)
// it lists it with two test holders held in memory; grant and revoke change them. A grant to an unknown account answers
// RecipientOffline, like a real host with nobody online. Never compiled with SERVER and inert unless DrnDevSession.Active.
public sealed partial class GameManager
{
#if !SERVER
	private const string DevAccessProperty = "dev.apartment";
	private double devAccessNext;
	private readonly Dictionary<long, (string Name, bool Online, bool Use, bool Lock)> devAccessHolders = new()
	{
		[76561198000000001] = ("Alex Mercer", true, true, false),
		[76561198000000002] = ("Offline player", false, true, true),
	};

	private bool DevAccessPaced()
	{
		var now = RealTime.NowDouble;
		if ( now < devAccessNext ) return false;
		devAccessNext = now + DrnPropertyAccessWire.RequestInterval;
		return true;
	}

	partial void DevPropertyAccessList( Connection caller, Guid request )
	{
		if ( DevSessionFor( caller ) is null || request == Guid.Empty ) return;
		var status = DevAccessPaced() ? DrnPropertyAccessStatus.Ok : DrnPropertyAccessStatus.Busy;
		var rows = status == DrnPropertyAccessStatus.Ok && devPropertyOwned
			? new[] { new DrnPropertyAccess( DevAccessProperty, DevPropertyTitle, true, true,
				devAccessHolders.Where( h => h.Value.Use || h.Value.Lock )
					.Select( h => new DrnAccessHolder( h.Key, h.Value.Name, h.Value.Online, h.Value.Use, h.Value.Lock ) ).ToArray() ) }
			: Array.Empty<DrnPropertyAccess>();
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveMyPropertyAccess( Connection.Local.Id, request, (byte)status, DrnPropertyAccessWire.Pack( rows ) );
	}

	partial void DevPropertyAccessChange( Connection caller, string property, long account, byte right, bool allow, Guid request )
	{
		if ( DevSessionFor( caller ) is null || request == Guid.Empty ) return;
		DrnPropertyAccessResult result;
		if ( !DevAccessPaced() ) result = DrnPropertyAccessResult.Busy;
		else if ( right > 1 || account <= 0 || account == Connection.Local.SteamId.Value ) result = DrnPropertyAccessResult.Invalid;
		else if ( property != DevAccessProperty || !devPropertyOwned ) result = DrnPropertyAccessResult.NotOwner;
		else if ( allow && !(devAccessHolders.TryGetValue( account, out var known ) && known.Online) ) result = DrnPropertyAccessResult.RecipientOffline;
		else
		{
			(string Name, bool Online, bool Use, bool Lock) h = devAccessHolders.TryGetValue( account, out var held ) ? held : ("Offline player", false, false, false);
			if ( right == 0 ) h.Use = allow; else h.Lock = allow;
			devAccessHolders[account] = h;
			result = DrnPropertyAccessResult.Done;
		}
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceivePropertyAccessChange( Connection.Local.Id, request, ListingField( property, 65 ), account, (byte)result );
	}
#endif
}
