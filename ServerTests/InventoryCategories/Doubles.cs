// Stand-ins for what the copied host block and page members touch.
using DarkRPNext;

namespace DarkRPNext
{
	internal static class AddonMetadata
	{
		public static bool ValidId( string id ) => id is { Length: > 2 } && id.Count( c => c == '.' ) == 1;
	}
}

internal sealed class DrnTabs
{
	public sealed record Tab( string Id, string Label, string Icon = null );
}

internal static partial class DrnInventoryBrowser
{
	internal const string Equipped = DrnInventoryFilters.Equipped;
	internal static bool Available;
	internal static string Category = "";
	internal static IReadOnlyList<string> Categories = Array.Empty<string>();
}

internal sealed partial class Page
{
	internal string category = "", query = "", selected;
	internal int queuedOffset = -1;
	internal IReadOnlyList<DrnTabs.Tab> Shown() => CategoryTabs();
}

internal sealed partial class Host
{
	internal sealed class Profile
	{
		public readonly Dictionary<string, int> Inventory = new();
		public long Account = 1, Sequence = 1;
	}
	internal sealed class Settings { public bool CanDiscardProduct( string id ) => true; }
	internal sealed class Catalog { public (object Definition, int Unused) Resolve( string id ) => (id, 0); }
	internal sealed class Session { public EquipmentState Equipment = null; }
	internal sealed class EquipmentState { public int EquippedUnits( string id ) => 0; }

	internal readonly Profile profile = new();
	internal readonly Dictionary<string, string> Categories = new();
	internal readonly HashSet<string> Favorites = new();
	private readonly Session session = new();
	private readonly Settings settings = new();
	private readonly Catalog products = new();
	private readonly HashSet<string> locks = null;
	private readonly object owner = null;

	private DrnItemDefinition ItemFor( Session s, Profile p, string id ) => new() { Id = id, Category = Categories[id] };
	private bool ItemRestricted( object o, Session s, Profile p, DrnItemDefinition item ) => false;
	private DrnItemFlags FavoriteFlag( long account, string id ) => Favorites.Contains( id ) ? DrnItemFlags.Favorite : DrnItemFlags.None;
	private bool IsApprovedMeal( Session s, Profile p, string id ) => false;
	private string ItemName( string id, Catalog c ) => id;

	// What the client receives.
	internal IReadOnlyList<DrnInventoryRow> Rows;
	internal IReadOnlyList<string> Present;
	internal int Total;
	internal string Status;

	private void Reply( long revision, int start, int total, string rows, string categories, string status )
	{
		Rows = DrnInventoryWire.DecodeRows( rows );
		Present = DrnInventoryWire.DecodeCategories( categories );
		Total = total;
		Status = status;
	}

	internal void Ask( string category = "", string term = "" ) => Browse( category, term, (int)DrnInventorySort.Name, 0, 64 );
}
