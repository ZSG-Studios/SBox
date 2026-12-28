using DarkRPNext;
// Double for the client side of GameManager.Business.cs (Business): the local player's businesses, pushed by the host,
// and the request that asks for them. The rows are Business's own DrnMyBusiness (DrnBusiness.cs, compiled as it is).
// Client UI 779edc2 shows the "Business" rail entry only with a role and a compiled DrnBusinessPage.
public sealed partial class GameManager
{
	internal static List<DrnMyBusiness> BusinessRows = new();
	internal static int BusinessRequests;
	internal static IReadOnlyList<DrnMyBusiness> LocalBusinesses => BusinessRows;
	// Client UI df8e9e8: a pending invite shows the entry too, so a first-time hire can accept on the page.
	internal static List<DrnBusinessInvite> InviteRows = new();
	internal static IReadOnlyList<DrnBusinessInvite> LocalBusinessInvites => InviteRows;
	internal static void RequestMyBusinesses() => BusinessRequests++;
	// The host's switched-off rail systems (GameManager.MenuSystems.cs).
	internal static int MenuSystemsOff, MenuSystemRequests;
	// -1: the host has not answered yet.
	internal static bool MenuSystemPending( string id ) => MenuSystemsOff < 0 && id is ("business" or "services" or "party");
	internal static bool MenuSystemOff( string id ) => MenuSystemsOff > 0 && (MenuSystemsOff & id switch { "business" => 1, "services" => 2, "party" => 4, _ => 0 }) != 0;
	internal static void RequestMenuSystems() => MenuSystemRequests++;
}

namespace DarkRPNext.Client
{
	// DrnMenuPageHost finds a page owner's Drn<Name>Page by type name, which needs the engine's TypeLibrary. The suite
	// says which pages are "compiled in" instead.
	public sealed class DrnMenuPageHost
	{
		internal static readonly HashSet<string> Compiled = new( StringComparer.Ordinal );
		internal static bool Exists( string id ) => id != null && Compiled.Contains( id );
	}
}
