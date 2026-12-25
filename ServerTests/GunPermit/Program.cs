// B-50: with the store file's GunPermit on, a gun store sells only to a buyer who holds a live "gun" permit.
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}

	const long buyerId = 76561198000000001;
	var saved = "";
	var book = new PermitBook( () => saved, text => saved = text );
	long now = 1_000_000;
	DarkRPNext.Api.Rp.Government.Holds = ( player, permit ) => book.Has( player.Id, permit, now );

	var manager = new GameManager();
	var buyer = new Connection( buyerId );
	var gun = new StoreSpawn( new StoreSpec( DrnStoreKind.Gun ) );
	var food = new StoreSpawn( new StoreSpec( DrnStoreKind.Food ) );

	Check( !manager.Needs( gun, buyer ), "no store file: nothing is asked" );
	manager.storeConfig = new StoreConfig( false );
	Check( !manager.Needs( gun, buyer ), "off by default: nothing is asked" );
	manager.storeConfig = new StoreConfig( true );
	Check( manager.Needs( gun, buyer ), "on: a buyer without a permit is refused at a gun store" );
	Check( !manager.Needs( food, buyer ), "on: other stores ask nothing" );
	Check( !manager.Needs( null, buyer ), "no store: nothing is asked" );

	Check( book.Grant( buyerId, "business", 0, 0, now ), "another permit is granted" );
	Check( manager.Needs( gun, buyer ), "another permit does not count" );
	Check( book.Grant( buyerId, "gun", 60, 0, now ), "a one hour gun permit is granted" );
	Check( !manager.Needs( gun, buyer ), "the holder may buy" );
	Check( manager.Needs( gun, new Connection( buyerId + 1 ) ), "another account may not" );

	var reloaded = new PermitBook( () => saved, _ => { } );
	reloaded.Load();
	Check( reloaded.Has( buyerId, "gun", now ), "the permit survives a restart" );

	now += 3600;
	Check( manager.Needs( gun, buyer ), "an expired permit is refused" );
	Check( book.Grant( buyerId, "gun", 0, 0, now ) && !manager.Needs( gun, buyer ), "a new permit sells again" );
	Check( book.Revoke( buyerId, "gun", now ) && manager.Needs( gun, buyer ), "a revoked permit is refused at once" );

	Console.WriteLine( $"GunPermit: {passed} checks passed" );
} );

public enum DrnStoreKind { Gun, Food }
public sealed record StoreSpec( DrnStoreKind Kind );
public sealed record StoreSpawn( StoreSpec Spec );
public sealed record StoreConfig( bool GunPermit );
public sealed record Connection( long Id );

public sealed partial class GameManager
{
	public StoreConfig storeConfig;
	public bool Needs( StoreSpawn spawn, Connection buyer ) => StoreNeedsPermit( spawn, buyer );
}

namespace DarkRPNext.Api
{
	public static class Rp
	{
		public static class Government
		{
			public static Func<Connection, string, bool> Holds;
			public static bool HasPermit( Connection player, string permitId ) => Holds( player, permitId );
		}
	}
}
