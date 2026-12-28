using DarkRPNext;

namespace DarkRPNext.Client
{
	public class PlayerInventory
	{
		public readonly List<BaseCombatWeapon> Weapons = new();
		public BaseCombatWeapon ActiveWeapon;
		public void SwitchWeapon( BaseCombatWeapon weapon ) => ActiveWeapon = weapon;
	}

	public class BaseCombatWeapon
	{
		public PlayerInventory Inventory;
		public bool Destroyed;
	}

	public class Toolgun : BaseCombatWeapon { }

	public static class Valid
	{
		public static bool IsValid( this BaseCombatWeapon weapon ) => weapon is { Destroyed: false };
	}

	public static class Application { public static ulong FrameCount; public static bool IsEditor, IsDedicatedServer; }
	public static class Mouse { public static bool Active; }

	public static class Input
	{
		public static readonly HashSet<string> Now = new(), Held = new();
		public static bool Pressed( string action ) => Now.Contains( action );
		public static bool Down( string action ) => Held.Contains( action );
		public static bool EscapePressed;
		public static class Keyboard { public static bool Down( string key ) => Held.Contains( "key:" + key ); }
	}

	public enum DrnControl { HotbarSelect1 = 1, HotbarSelect2, HotbarSelect3, HotbarManage }
	public enum DrnControlState { Off, Ready }
	public readonly record struct Chord( string Key, bool Alt, bool IsOff );

	public static class DrnControls
	{
		public static bool AltHeld;
		public static readonly HashSet<DrnControl> Now = new();
		public static bool Pressed( DrnControl control ) => Now.Contains( control );
		public static DrnControlState State( DrnControl control ) => DrnControlState.Off;
		public static Chord Binding( DrnControl control ) => default;
	}

	internal static class DrnLoadout
	{
		internal static State Layout = new();
		internal static readonly List<string> Sent = new();
		internal static void Send( string action, int a = 0, int b = 0, string key = "" ) => Sent.Add( $"{action} {a} {key}".Trim() );

		internal sealed class State
		{
			internal int Active;
			internal readonly string[] Slots = Enumerable.Repeat( "", DrnLayout.Size ).ToArray();
			internal int Start => Active * DrnLayout.Width;
			internal string this[int slot] => Slots[slot];
		}
	}

	internal sealed partial class Probe
	{
		internal PlayerInventory inventory = new();
		internal readonly List<BaseCombatWeapon> weaponHistory = new();
		internal BaseCombatWeapon[] sources = new BaseCombatWeapon[DrnLayout.Width];
		internal BaseCombatWeapon equipped;
		internal bool keyboard, pointer = false, swapping = false;
		private ulong? lastAction = null;
		private bool CanChoose() => true;
		private bool SameItems() => true;
		private void RevealBar() { }
		private BaseCombatWeapon WeaponAt( int column ) => sources[column];

		// One game frame: what the mount does, then the shortcut read.
		internal void Frame( string[] pressed = null, DrnControl? control = null, bool alt = false )
		{
			Application.FrameCount++;
			Input.Now.Clear();
			foreach ( var action in pressed ?? [] ) Input.Now.Add( action );
			DrnControls.Now.Clear();
			if ( control is { } key ) DrnControls.Now.Add( key );
			DrnControls.AltHeld = alt;
			equipped = inventory.ActiveWeapon;
			RememberActiveWeapon();
			ReadShortcut();
		}
	}
}
