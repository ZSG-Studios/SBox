using DarkRPNext;

public sealed class Connection
{
	public Guid Id = Guid.NewGuid();
	public (long Value, int Unused) SteamId = (76561190000000001L, 0);
}

public static class Log
{
	public static void Info( object text ) { }
	public static void Warning( object text ) { }
	public static void Error( object text ) { }
}

public sealed class Player { }

namespace DarkRPNext
{
	public enum DrnBusinessRefusal { None, NotEnoughMoney, NoBusiness, Closed, InvalidAmount, Disabled, Unavailable, NotAllowed, CityOwned }

	internal sealed class RpSettings
	{
		public bool BankEnabled = true;
		public int Cap = 10_000;
		public bool Enabled( string module ) => true;
		public bool WithinTransactionLimit( int amount ) => amount <= Cap;
	}

	internal sealed class Profile { public int Balance; }

	internal interface IBankLedger { int? Cash( Guid connection ); }

	internal sealed class Ledger : IBankLedger
	{
		public int Carried;
		public int? Cash( Guid connection ) => Carried;
	}

	internal sealed record Business( string Id, string Name );

	internal static class Businesses
	{
		public static object Treasury = new();
		public static DrnBusinessRefusal Answer;
		public static bool Throws;
		public static readonly List<(string Business, int Amount, Guid Receipt, bool FromCash)> Posted = new();
		public static Business Get( string id ) => id == "shop" ? new Business( "shop", "Corner Shop" ) : null;

		public static DrnBusinessRefusal Donate( Connection caller, string business, int amount, Guid receipt, bool fromCash )
		{
			if ( Throws ) throw new IOException( "disk" );
			Posted.Add( (business, amount, receipt, fromCash) );
			return Answer;
		}
	}
}

public sealed partial class GameManager
{
	internal readonly RpSettings Settings = new();
	internal readonly Profile Account = new();
	internal readonly Ledger Purse = new();
	internal DrnBankRefusal Actor;
	internal readonly List<string> Replies = new();
	internal readonly List<(Guid Request, DrnBankRefusal Refusal)> Results = new();
	internal int Reloads, Pushes;
	internal readonly List<(string Amount, Guid Request)> Gifts = new();

	internal void Send( Connection caller, string target, string amount, DrnDonateFrom from, Guid request ) =>
		DonateOnHost( caller, target, amount, from, request );

	private DrnBankRefusal BankActor( Connection caller, out Player pawn, out Profile profile, out RpSettings settings, out IBankLedger ledger )
	{
		(pawn, profile, settings, ledger) = (new Player(), Account, Settings, Purse);
		return Actor;
	}

	private void GiveCashOnHost( Connection caller, string amount, Guid request, long recipient ) => Gifts.Add( (amount, request) );
	private void Reply( Connection caller, string text ) => Replies.Add( text );
	private void SendBankResult( Connection caller, Guid request, DrnBankAction action, DrnBankRefusal refusal ) => Results.Add( (request, refusal) );
	private void ProfileUnavailable( Connection caller ) => Reloads++;
	private void PushBankBalances( Connection caller ) => Pushes++;
}
