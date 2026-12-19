#if !SERVER
using System;
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class SocialActions
{
	private static bool CanReadCharacterInfo() =>
		Networking.IsActive && !Game.IsOnMenu && Connection.Local is { } local && local.Id != Guid.Empty
		&& CityOverlay.HasLiveRecipient( GameManager.Current, local.Id );

	/// <summary>Request a private summary of the caller's current character, job and applied look.</summary>
	public static void RequestMyCharacterCard( bool french ) => TryRequestMyCharacterCard( french );

	/// <summary>Request your private character card. True means local dispatch only.</summary>
	public static bool TryRequestMyCharacterCard( bool french )
	{
		if ( !CanReadCharacterInfo() ) return false;
		GameManager.ReadMyCharacterCard( french );
		return true;
	}

	/// <summary>Read your RP name, canonical job ID and applied tint once for this visit.
	/// Missing text is empty and an unavailable tint is -1. Only the latest request can reply.
	/// Dispose on language change or leaving the private view.</summary>
	public static bool TryRequestCharacterSnapshot( Action<string, string, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || Connection.Local is not { } local || local.SteamId.Value <= 0 )
			return false;
		var sameJob = JobActions.CaptureCurrentJobVisit();
		var language = Game.Language?.SelectedCode;
		bool CurrentVisit() => sameJob() && DrnFocus.Has && Game.Language?.SelectedCode == language;
		if ( !CurrentVisit() ) return false;

		// Before roster replication, accept a reply only while the entry is still absent.
		var data = PlayerData.For( local );
		bool CurrentData() => data is null || (data.IsValid() && data.Active && data.Scene == Game.ActiveScene
			&& ReferenceEquals( data.Network.Owner, local ));
		bool Current() => CurrentVisit() && ReferenceEquals( PlayerData.For( local ), data )
			&& CurrentData() && CurrentVisit();
		if ( !CurrentData() || !CurrentVisit() ) return false;
		return new CharacterSnapshotRequest( Current, row => receive( row.Name, row.Job, row.Tint ) )
			.TrySend( out request );
	}

	private sealed class CharacterSnapshotRequest( Func<bool> current, Action<(string Name, string Job, int Tint)> callback )
		: InventoryActions.InventoryLookup<(string, string, int)>( callback )
	{
		private static CharacterSnapshotRequest pending;

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.CharacterSnapshotReply += Reply;
			GameManager.ReadCharacterSnapshot( token );
		}

		protected override void Unsubscribe()
		{
			GameManager.CharacterSnapshotReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid token, string rpName, string job, int tint )
		{
			if ( !Matches( token ) ) return;
			if ( !current() || !ReferenceEquals( pending, this ) || (rpName != "" && !CivilianNames.IsValidLabel( rpName ))
				|| (job != "" && !AddonMetadata.ValidId( job ))
				|| (tint != -1 && !AppearancePresets.TryGet( tint, out _ )) )
			{
				Dispose();
				return;
			}
			Complete( (rpName, job, tint) );
		}
	}

	/// <summary>Request a private summary of naming rules and the caller's remaining rename delay.</summary>
	public static void RequestCharacterNameRules( bool french ) => TryRequestCharacterNameRules( french );

	/// <summary>Check naming rules and rename delay. True means local dispatch only.</summary>
	public static bool TryRequestCharacterNameRules( bool french )
	{
		if ( !CanReadCharacterInfo() ) return false;
		GameManager.ReadCharacterNameRules( french );
		return true;
	}

	/// <summary>Request a session name only while the caller remains unnamed.
	/// True means local dispatch only. The host decides.</summary>
	public static bool TrySetFirstCharacterName( string draft, bool french )
	{
		if ( !CivilianNames.IsValidLabel( draft ) || !CanReadCharacterInfo() ) return false;
		GameManager.SetFirstCharacterName( draft, french );
		return true;
	}

	/// <summary>Submit the exact confirmed session name. True means local dispatch only.
	/// The host checks availability and cooldown. Invalid drafts never clear the name.</summary>
	public static bool TrySubmitCharacterName( string draft, bool french )
	{
		if ( !CivilianNames.IsValidLabel( draft ) || !CanReadCharacterInfo() ) return false;
		GameManager.SubmitCharacterName( draft, french );
		return true;
	}

	/// <summary>Request a rename only if the host still has the exact name displayed on the card.
	/// Both values are literal. True means local dispatch only. This never clears a name.</summary>
	public static bool TryRenameDisplayedCharacter( string expected, string draft, bool french )
	{
		if ( !CivilianNames.IsValidLabel( expected ) || !CivilianNames.IsValidLabel( draft )
			|| !CanReadCharacterInfo() ) return false;
		GameManager.RenameDisplayedCharacter( expected, draft, french );
		return true;
	}

	/// <summary>Explicitly request clearing the caller's session name with a localized reply.</summary>
	public static void RequestClearCharacterName( bool french ) => TryClearCharacterName( french );

	/// <summary>Request removal of the current session name. True means local dispatch only.</summary>
	public static bool TryClearCharacterName( bool french )
	{
		if ( !CanReadCharacterInfo() ) return false;
		GameManager.ClearCharacterName( french );
		return true;
	}

	/// <summary>True means a locally valid name was passed to the private availability check.
	/// Only the host can report availability. This never submits or reserves a name.</summary>
	public static bool TryCheckCharacterName( string draft, bool french )
	{
		if ( !CivilianNames.IsValidLabel( draft ) || !CanReadCharacterInfo() ) return false;
		GameManager.CheckCharacterName( draft, french );
		return true;
	}
}
#endif
