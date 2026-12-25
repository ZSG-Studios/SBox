// Stand-ins for the engine, the account, the settings and the page's other half. One process plays host and client: the
// client build's development hook hands the request to the real host answer.
global using System;
global using System.Collections.Generic;
global using System.Linq;
using DarkRPNext;

namespace Sandbox { internal static class Marker { } }

static class Application { public static bool IsDedicatedServer = true; }
static class Time { public static double NowDouble => RealTime.NowDouble; }
static class RealTime { public static double NowDouble; }

public sealed class Connection
{
	public Guid Id = Guid.NewGuid();
	public bool IsActive = true;
	public static readonly List<Connection> All = new();
	public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
}

[Flags] public enum NetFlags { HostOnly = 1 }

static class Rpc
{
	public static Connection Caller, Target;
	public sealed class HostAttribute : Attribute { }
	public sealed class BroadcastAttribute( NetFlags flags ) : Attribute { public NetFlags Flags = flags; }
	private sealed class Scope : IDisposable { public void Dispose() => Target = null; }
	public static IDisposable FilterInclude( Connection to ) { Target = to; return new Scope(); }
}

static class Accounts
{
	public static readonly Dictionary<Guid, Profile> All = new();
	public static Profile Get( Guid id ) => All.GetValueOrDefault( id );
}

public sealed partial class GameManager
{
	internal static GameManager Current = new();
	internal static Connection Local;
	// Who the last reply was addressed to.
	internal Connection SentTo;
	private bool ProfileReady( Connection c ) => Accounts.Get( c.Id ) is not null;
	private bool HasLocalRecipient( Guid id ) { SentTo = Rpc.Target; return Local?.Id == id; }
	partial void DevInventoryCapacity( Connection caller, Guid request ) => SendInventoryCapacity( caller, request );
}

namespace DarkRPNext
{
	internal sealed record Profile( long Account )
	{
		internal IReadOnlyDictionary<string, int> Inventory { get; init; } = new Dictionary<string, int>();
	}
	// The owner's settings the shop enforces; 0 is unlimited, the shipped default.
	internal sealed class RpSettings { public int MaxInventoryStacks, MaxInventoryUnits; }
	internal static class RpConfig { public static RpSettings Current = new(); }
	// Used by the host file's stacking rule, which this suite does not run.
	internal static class DrnItemCategories
	{
		public const string Consumables = "consumables", Materials = "materials", Weapons = "weapons", Armor = "armor", Gear = "gear", Tools = "tools";
	}
	internal static class DrnItems
	{
		public static (string Category, string Id) Resolve( string productId, bool meal ) => (DrnItemCategories.Materials, productId);
	}
}

namespace DarkRPNext.Client
{
	internal static class DrnDevSession { public static bool Active; }
	internal static class DrnFormat { public static string Number( int value ) => value.ToString( "N0", System.Globalization.CultureInfo.InvariantCulture ); }
	internal static class DrnInventoryBrowser
	{
		internal static bool Available = true;
		internal static int Generation = 1, DevCapacityUsed = -1;
	}

	public partial class DrnInventoryPage
	{
		internal string Subtitle => ItemsLine( 2, 0 );
		// One host answer for a newly finished item page.
		internal void Refresh()
		{
			RealTime.NowDouble += 1;
			DrnInventoryBrowser.Generation++;
			TickCapacity();
		}
		internal void Tick() => TickCapacity();
		private bool SyncSession() => true;
		private void StateHasChanged() { }
		private static string ItemCount( int items, int weapons ) => $"{items} items";
	}
}
