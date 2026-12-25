using System;
using Sandbox;

namespace DarkRPNext.Client;

// Only display choices are stored. Account, visit and revision are checked on each write.
internal sealed class DrnHudChoices
{
	[Flags]
	internal enum Option { Reset = 0, HideWallet = 1, HideSalary = 2, HidePortrait = 8 }

	internal Option Value { get; private init; }
	internal bool Has( Option flag ) => (Value & flag) != 0;

#if !SERVER
	private static DrnHudChoices current;

	/// <summary>Lets go of what belongs to a removed scene (DrnSceneCleanup).</summary>
	internal static void ForgetScene() => current = null;
	private readonly Connection recipient;
	private readonly GameManager manager;
	private readonly Guid id;
	private readonly long account;
	private string Key => $"drn.ui.hud.v1.{account}";

	private DrnHudChoices( Connection local, Option value )
	{
		recipient = local;
		manager = GameManager.Current;
		id = local.Id;
		account = local.SteamId.Value;
		Value = value;
	}
#endif

	internal static DrnHudChoices Current
	{
		get
		{
#if !SERVER
			var local = Connection.Local;
			if ( local == null || local.Id == Guid.Empty || local.SteamId.Value <= 0 ||
				!DrnHudMount.InSession( Game.ActiveScene, local ) ) return current = null;

			if ( current != null && ReferenceEquals( current.recipient, local ) &&
				ReferenceEquals( current.manager, GameManager.Current ) && current.id == local.Id &&
				current.account == local.SteamId.Value ) return current;

			// Missing cookies use the normal defaults. Unreadable choices must not reveal previously hidden pay.
			var next = new DrnHudChoices( local, Option.HideWallet | Option.HideSalary );
			try
			{
				var stored = Game.Cookies.Get( next.Key, "0" );
				if ( stored is { Length: 1 } && stored[0] >= '0' && stored[0] <= '7' )
					next = new DrnHudChoices( local, (Option)((stored[0] - '0') & 3) ); // 4 was the removed compact choice
				// Keep legacy digits strict. A bare 8 or 9 was never a valid setting.
				else if ( stored is { Length: 4 } && stored.StartsWith( "p1:", StringComparison.Ordinal ) &&
					stored[3] >= '0' && stored[3] <= '7' )
					next = new DrnHudChoices( local, Option.HidePortrait | (Option)((stored[3] - '0') & 3) );
			}
			catch ( Exception ) { Log.Warning( "DarkRP Next HUD preferences unavailable." ); }
			return current = next;
#else
			return null;
#endif
		}
	}

	private Draft preview;

	private static bool ValidChoice( Option choice ) => choice is
		Option.Reset or Option.HideWallet or Option.HideSalary or Option.HidePortrait;

	private static Option Toggle( Option value, Option choice ) =>
		choice == Option.Reset ? Option.Reset : value ^ choice;

	// Keep the original single-action path and the editor on one storage writer.
	internal bool Change( Option choice ) => ValidChoice( choice ) && Save( Toggle( Value, choice ) );

	private bool Save( Option value )
	{
#if !SERVER
		if ( !ReferenceEquals( Current, this ) ) return false;
		var next = new DrnHudChoices( recipient, value );
		try
		{
			var legacy = ((int)(value & ~Option.HidePortrait)).ToString( System.Globalization.CultureInfo.InvariantCulture );
			var encoded = next.Has( Option.HidePortrait ) ? "p1:" + legacy : legacy;
			Game.Cookies.Set( Key, encoded );

			// A backend can ignore a write without throwing. Never accept a reset
			// or expose previously hidden pay until the stored flags agree.
			const Option privacy = Option.HideWallet | Option.HideSalary;
			if ( value == Option.Reset || (Value & privacy & ~value) != 0 || ((Value | value) & Option.HidePortrait) != 0 )
			{
				if ( Game.Cookies.Get( Key, string.Empty ) != encoded ) return false;
			}
			if ( !ReferenceEquals( Current, this ) ) return false;
			current = next;
			return true;
		}
		catch ( Exception ) { Log.Warning( "DarkRP Next HUD preferences could not be saved." ); }
#endif
		return false;
	}

	// A draft belongs to one applied snapshot. Detaching it never writes a rollback.
	internal Option Display => preview is { } draft && draft.Active && !draft.Failed ? draft.Value : Value;

	internal Draft Begin( Func<bool> attached )
	{
		if ( !ReferenceEquals( Current, this ) || attached?.Invoke() != true ) return null;
		return preview = new Draft( this, attached );
	}

	internal sealed class Draft
	{
		private readonly DrnHudChoices owner;
		private readonly Func<bool> attached;
		internal Option Value { get; private set; }
		internal bool Failed { get; private set; }
		internal int Revision { get; private set; }
		internal bool Dirty => Value != owner.Value;

		internal Draft( DrnHudChoices owner, Func<bool> attached )
		{
			this.owner = owner;
			this.attached = attached;
			Value = owner.Value;
		}

		internal bool Active
		{
			get
			{
				if ( !ReferenceEquals( owner.preview, this ) ) return false;
				if ( ReferenceEquals( Current, owner ) && attached() ) return true;
				Cancel();
				return false;
			}
		}

		internal void Edit( Option choice )
		{
			if ( !ValidChoice( choice ) || !Active ) return;
			// Only an explicit retry may persist a failed draft. A new edit starts from the applied HUD.
			Value = Toggle( Failed ? owner.Value : Value, choice );
			Failed = false;
			Revision++;
		}

		internal bool Apply()
		{
			if ( !Active ) return false;
			if ( Dirty && !owner.Save( Value ) )
			{
				Failed = true;
				Revision++;
				return false;
			}
			Cancel();
			return true;
		}

		internal void Cancel()
		{
			if ( ReferenceEquals( owner.preview, this ) ) owner.preview = null;
		}
	}
}

#if !SERVER
public sealed partial class DrnPlayerHud
{
	static partial void ApplyOptions( ref Economy pay )
	{
		var choices = DrnHudChoices.Current;
		if ( choices == null )
		{
			pay = default;
			return;
		}

		var display = choices.Display;
		if ( (display & DrnHudChoices.Option.HideWallet) != 0 )
			pay = pay with { Wallet = null, Bank = null };
		if ( (display & DrnHudChoices.Option.HideSalary) != 0 )
			pay = pay with { Gross = null, Seconds = null };
		if ( pay.Empty ) pay = default;
	}
}
#endif
