global using DarkRPNext;
// Stand-ins for what the copied host code touches. Each records what reached it and decides nothing the host should.
public sealed class Toolgun
{
	public string Mode;
	public void SetToolMode( string mode ) => Mode = mode;
	public bool IsValid() => true;
}

public static class Valid
{
	public static bool IsValid( this Toolgun gun ) => gun is not null;
	public static bool IsValid( this Weapon item ) => item is not null;
}

public sealed class Weapon { }

public sealed class PlayerInventory
{
	public Toolgun Gun;
	public Weapon Rifle;
	public object ActiveWeapon;
	public int Switches;
	public bool SwitchWorks = true;
	public T GetWeapon<T>() where T : class => Gun as T;
	public bool HasWeapon<T>() where T : class => Gun is T;
	public void SwitchWeapon( object item ) { Switches++; if ( SwitchWorks ) ActiveWeapon = item; }
}

public static class DrnShortcuts
{
	public static Weapon Owned( PlayerInventory bag, string key ) => key == "w:prefabs/rifle" ? bag.Rifle : null;
	public static string Tool( string key ) => key == "t:Weld" ? "weld" : null;
}

public sealed class Config
{
	public readonly HashSet<string> Off = new();
	public bool Enabled( string feature ) => !Off.Contains( feature );
}
public static class RpConfig { public static Config Current = new(); }

public sealed class ShopStartup
{
	public static ShopStartup Get( object scene ) => Current;
	public static ShopStartup Current = new();
	public readonly HashSet<string> Approved = new();
	public string ApprovalIdentity( string product ) => Approved.Contains( product ) ? "approved" : null;
}

public sealed class Profile { public Dictionary<string, int> Inventory = new(); }
public sealed class Session { public object Needs = new(); }
public sealed class FoodList { public bool TryGetPoints( string product, out int points ) { points = 10; return product == "food.apple"; } }
public sealed class Needs { public FoodList Food = new(); }

internal partial class Host
{
	public PlayerInventory bag = new();
	public Profile profile = new();
	public Session session = new();
	public Needs needsSetup = new();
	public DrnLayout layout = new();
	public bool OwnerCurrent = true, GearEligible = true, EquipmentOn = true;
	public readonly List<string> Sent = new(), Consumed = new(), Toggled = new();
	private readonly object Scene = new(), owner = new();
	private readonly long current = 1;

	private bool IsConsumable( string product ) => false;
	private bool EquipmentEnabled() => EquipmentOn;
	private bool EquipmentShortcutEligible( object who, Session s, Profile p, string product ) => GearEligible;
	private bool CurrentOwner() => OwnerCurrent;
	private void Send( long version, DrnLayout state, string status ) => Sent.Add( status );
	private bool TryConsumeItem( object who, string product, out string status ) { Consumed.Add( product ); status = "Used"; return true; }
	private string ToggleEquipmentShortcut( object who, Session s, string product ) { Toggled.Add( product ); return "Equipped"; }
}
