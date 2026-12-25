using System.Text.RegularExpressions;
using DarkRPNext;
using Sandbox;

var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool pass, string label ) { checks++; if ( !pass ) throw new Exception( label ); }

	// ---- everything that replicates to all clients ----
	// Adding a [Sync] member fails here until someone has decided every player may read it.
	var allowed = new Dictionary<string, string>
	{
		["Core/Shared/DrnPropertyDoorStatus.cs"] = "GroupId Ownership OwnerName OwnerSteamId PropertyTitle Price Locked",
		["Modules/Banking/Shared/DrnAtm.cs"] = "Label",
		["Modules/Banking/Shared/DrnCashDrop.cs"] = "Amount",
		["Modules/Characters/Shared/Appearance.cs"] = "ClothingPreset",
		["Modules/Communication/Shared/DrnCommsObjects.cs"] = "Label BoardId Label Preview Count",
		["Modules/Downtown/DowntownDoorHinges.cs"] = "ClosedPose PinDistance PairClearance",
		["Modules/Downtown/DowntownDoors.cs"] = "Glazed Steel WoodPanel FivePanelWood FlushSteel Sliding Manhole RightHinged LeafSize Revision IsOpen IsMoving TravelDuration IsLocked",
		["Modules/Downtown/DowntownGlass.cs"] = "Upgrade Fracture",
		["Modules/Downtown/DowntownGunAirlock.cs"] = "Revision startedAt",
		["Modules/Downtown/DowntownLadders.cs"] = "Lid SiteIndex",
		["Modules/Downtown/DowntownWindows.cs"] = "PaneSize",
		["Modules/Equipment/Shared/DrnItemDrop.cs"] = "Product Quantity Label",
		["Modules/Equipment/Shared/DrnWornArmor.cs"] = "WornArmor",
		["Modules/Jobs/Shared/PlayerData.PublicBusiness.cs"] = "PublicBusinessName PublicBusinessRole",
		["Modules/Jobs/Shared/PlayerData.PublicJob.cs"] = "PublicJobId PublicJobTitle PublicJobTitleFrench",
		["Modules/Medical/Shared/DrnMedicalNpcUse.cs"] = "Title",
		["Modules/Npcs/Shared/DrnBusinessNpc.cs"] = "Role",
		["Modules/Npcs/Shared/DrnNpcPost.cs"] = "PostId Kind DisplayName Business",
		["Modules/Property/Shared/PropertyDoorInteraction.Status.cs"] = "Ownership OwnerName OwnerSteamId PropertyTitle Price Locked",
		["Modules/Services/Shared/DrnServicePost.cs"] = "Kind Business PostId Title",
		["Modules/Services/Shared/DrnVehicleCondition.cs"] = "Condition Fuel Limping",
		["Modules/Stores/Shared/DrnStoreShelf.cs"] = "Site ProductId ProductName Price Stock",
		["Modules/Stores/Shared/DrnStoreSite.cs"] = "SiteId Kind Title Mode Markup TradeDistance TradeSeconds Site",
	};
	// The member name is the last word before the first { ; or = that follows the attribute list naming Sync.
	var sync = new Regex( @"^[ \t]*\[[^\]\r\n]*\bSync\b[^\]\r\n]*\]\s*(?:\[[^\]]*\]\s*)*[^\[{;=]*?\b(\w+)\s*(?=[{;=])", RegexOptions.Multiline );
	var root = Path.Combine( AppContext.BaseDirectory, "sources" );
	var found = new Dictionary<string, string>();
	foreach ( var path in Directory.GetFiles( root, "*.cs", SearchOption.AllDirectories ) )
	{
		var names = sync.Matches( File.ReadAllText( path ) ).Select( m => m.Groups[1].Value ).ToArray();
		if ( names.Length > 0 ) found[Path.GetRelativePath( root, path ).Replace( '\\', '/' )] = string.Join( " ", names );
	}
	var changed = found.Keys.Union( allowed.Keys ).Where( f => found.GetValueOrDefault( f, "" ) != allowed.GetValueOrDefault( f, "" ) )
		.Select( f => $"{f}: found '{found.GetValueOrDefault( f )}', allowed '{allowed.GetValueOrDefault( f )}'" ).ToArray();
	Check( changed.Length == 0, "[Sync] members differ from the reviewed list:\n" + string.Join( "\n", changed ) );

	// ---- the log search answers only a permitted caller ----
	var staff = new Connection( "staff" ) { Grants = { DrnStaffCapability.Logs } };
	var player = new Connection( "player" );
	var link = new DrnLogLink( new Scene() );
	void Ask( Connection caller, string query = "{}" )
	{
		RealTime.NowDouble += 5;
		Wire.Sent.Clear();
		Rpc.Caller = caller;
		link.Ask( Guid.NewGuid(), query );
	}

	Ask( player );
	Check( DrnAdminLog.Searches.Count == 0, "a player's request searches nothing" );
	Check( Wire.Sent is [{ Ok: false, Json: "" } refusal] && refusal.Recipient == player.Id && refusal.Filter == player, "the player alone gets an empty refusal" );
	Ask( player, "not json" );
	Check( Wire.Sent is [{ Ok: false, Json: "", Message: "You don't have permission for that." }], "a player learns nothing from a bad query either" );
	Ask( new Connection( "gone", listed: false ) { Grants = { DrnStaffCapability.Logs } } );
	Check( Wire.Sent.Count == 0 && DrnAdminLog.Searches.Count == 0, "a caller who is not connected gets no answer" );

	Ask( staff );
	Check( Wire.Sent is [{ Ok: true } page] && page.Recipient == staff.Id && page.Filter == staff && page.Json.Length > 0, "the page goes to the staff caller only" );
	Check( DrnAdminLog.Searches is [DrnLogSight.None], "logs.read alone shows no messages, staff rows or reports" );
	staff.Grants.UnionWith( new[] { DrnStaffCapability.LogMessages, DrnStaffCapability.Audit, "drn.reports.read" } );
	Ask( staff );
	Check( DrnAdminLog.Searches[^1] == (DrnLogSight.Messages | DrnLogSight.Staff | DrnLogSight.Reports), "each extra sight needs its own capability" );

	// Permission lost while the files were being read.
	foreach ( var lost in new[] { DrnStaffCapability.Logs, DrnStaffCapability.Audit } )
	{
		var slow = DrnAdminLog.Pending = new TaskCompletionSource<DrnLogPage>();
		Ask( staff );
		staff.Grants.Remove( lost );
		slow.SetResult( DrnAdminLog.Page );
		Check( Wire.Sent.Count == 0, "nothing is sent after losing " + lost );
		staff.Grants.Add( lost );
	}
	var left = DrnAdminLog.Pending = new TaskCompletionSource<DrnLogPage>();
	Ask( staff );
	Connection.All.Remove( staff );
	left.SetResult( DrnAdminLog.Page );
	Check( Wire.Sent.Count == 0, "nothing is sent to a caller who left" );

	Console.WriteLine( $"Sync allowlist and log reply checks passed: {checks} checks, {found.Values.Sum( v => v.Split( ' ' ).Length )} synced members." );
} );

internal static class Wire
{
	internal sealed record Reply( Guid Recipient, bool Ok, string Message, string Json, Connection Filter );
	internal static readonly List<Reply> Sent = new();
	internal static void Add( Guid recipient, bool ok, string message, string json ) => Sent.Add( new( recipient, ok, message, json, Rpc.Filtered ) );
}

namespace DarkRPNext
{
	public sealed partial class DrnLogLink
	{
		internal void Ask( Guid request, string query ) => Search( request, query );
	}
	internal static class DrnStaffCapability { internal const string Logs = "drn.logs.read", LogMessages = "drn.logs.messages", Audit = "drn.audit.read"; }
	internal sealed class StaffAccess
	{
		internal static StaffAccess Get( Scene scene ) => new();
		internal bool Has( Connection c, string capability ) => c.Grants.Contains( capability );
	}
	internal static class StaffAudit { internal static void Write( Connection actor, string action, string target, string detail, bool ok ) { } }
	internal static class DrnAdminLog
	{
		internal static bool On => true;
		// No category is kept back in this suite.
		internal const int AllCategories = -1, OpenCategories = -1;
		internal static readonly DrnLogPage Page = new( [], 0, false, false, false );
		internal static readonly List<DrnLogSight> Searches = new();
		internal static TaskCompletionSource<DrnLogPage> Pending;
		internal static void Write( DrnLogCategory category, string action, Connection actor, string detail ) { }
		internal static Task<DrnLogPage> Search( DrnLogQuery query, DrnLogSight sight )
		{
			Searches.Add( sight );
			var wait = Pending; Pending = null;
			return wait?.Task ?? Task.FromResult( Page );
		}
	}
}

namespace Sandbox
{
	public class Scene { public bool IsValid() => true; }
	public class GameObjectSystem<T> { protected Scene Scene { get; } public GameObjectSystem( Scene scene ) => Scene = scene; }
	public class Connection
	{
		public static readonly List<Connection> All = new();
		public Connection( string name, bool listed = true ) { if ( listed ) All.Add( this ); }
		public Guid Id { get; } = Guid.NewGuid();
		public HashSet<string> Grants { get; } = new();
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
	}
	public static class RealTime { public static double NowDouble; }
	[Flags] public enum NetFlags { HostOnly = 1 }
	public static class Rpc
	{
		public static Connection Caller, Filtered;
		public static IDisposable FilterInclude( Connection c ) { Filtered = c; return new End(); }
		private sealed class End : IDisposable { public void Dispose() => Filtered = null; }
		public sealed class HostAttribute : Attribute { }
		public sealed class BroadcastAttribute : Attribute { public BroadcastAttribute( NetFlags flags ) { } }
	}
}
