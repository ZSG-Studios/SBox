using System;
using Sandbox;

namespace DarkRPNext.Client;

// Client-only reads: the local connection, job title and the character snapshot (RP name) from the host.
public partial class DrnCharacterPage
{
	private readonly record struct CharacterInfo( string Name, string Avatar, string Job );

	private CharacterInfo Snapshot()
	{
#if !SERVER
		if ( Connection.Local is not { } local ) return default;
		return new( local.DisplayName ?? "", local.SteamId.Value > 0 ? $"avatar:{local.SteamId}" : null,
			GameManager.LocalJobTitle ?? "" );
#else
		return default;
#endif
	}

	private const double NameReplySeconds = 6;

	private bool nameBusy { get; set; }

#if !SERVER
	// The snapshot read (RP name) and the pending name change (GameManager.RequestCharacterNameChange, the host).
	private IDisposable nameRequest;
	private double nameDeadline;
	private Guid nameChange;
	private string nameSent;
	private double nameChangeDeadline;
	private bool nameSubscribed;
	private int nameDevRevision = DrnDevPageState.Revision;
#endif

	private void ReadName()
	{
#if !SERVER
		// A dev page-state force (R-24) sends nothing; the Steam name shows, as when the host doesn't answer.
		if ( DrnDevPageState.For( "character" ) != DrnDevPageState.Forced.None ) return;
		nameRequest?.Dispose();
		nameRequest = null;
		nameDeadline = RealTime.NowDouble + NameReplySeconds;
		if ( Api.SocialActions.TryRequestCharacterSnapshot( ReceiveName, out var request ) )
		{
			// A local host can reply inside the call.
			if ( nameDeadline > 0 ) nameRequest = request;
		}
		else nameDeadline = 0;
#endif
	}

#if !SERVER
	private void ReceiveName( string rpName, string jobId, int tint )
	{
		if ( !this.IsValid() || IsDeleting ) return;
		nameRequest = null;
		nameDeadline = 0;
		characterName = rpName ?? "";
		StateHasChanged();
	}

	private void ReceiveNameResult( Guid request, bool accepted, DrnNameRefusal code, int waitMs )
	{
		if ( !this.IsValid() || IsDeleting || request != nameChange ) return;
		nameChange = Guid.Empty;
		nameBusy = false;
		if ( accepted )
		{
			characterName = nameSent ?? characterName;
			DrnNotify.Show( DrnNotifyKind.Success, $"Your name is now {characterName}.", key: "character-name" );
			renaming = false;
		}
		else DrnNotify.Show( DrnNotifyKind.Warning, code switch
		{
			DrnNameRefusal.Taken => "That name is taken. Try another.",
			DrnNameRefusal.Invalid => "Use letters only, with a space between first and last name.",
			DrnNameRefusal.Cooldown => $"You can rename again in {DrnFormat.Duration( Math.Max( 1, (int)Math.Ceiling( waitMs / 1000.0 ) ) )}.",
			DrnNameRefusal.NotAllowed => "Names can't be changed right now.",
			_ => "The server couldn't change your name. Try again in a moment.",
		}, key: "character-name" );
		nameSent = null;
		// The host is the source of truth: read the name back either way (a refusal can mean the card was out of date).
		ReadName();
		StateHasChanged();
	}
#endif

	private void SaveName()
	{
#if !SERVER
		if ( !CanSaveName ) return;
		if ( !nameSubscribed )
		{
			nameSubscribed = true;
			GameManager.CharacterNameResult += ReceiveNameResult;
		}
		var request = Guid.NewGuid();
		if ( !GameManager.RequestCharacterNameChange( request, characterName ?? "", draft ) )
		{
			DrnNotify.Show( DrnNotifyKind.Error, "The name can't be sent right now.", key: "character-name" );
			StateHasChanged();
			return;
		}
		nameChange = request;
		nameSent = draft;
		nameBusy = true;
		nameChangeDeadline = RealTime.NowDouble + NameReplySeconds;
		StateHasChanged();
#endif
	}

	private void PollName()
	{
#if !SERVER
		if ( nameDevRevision != DrnDevPageState.Revision ) { nameDevRevision = DrnDevPageState.Revision; ReadName(); }
		var now = RealTime.NowDouble;
		if ( nameRequest != null && nameDeadline > 0 && now >= nameDeadline )
		{
			nameRequest.Dispose();
			nameRequest = null;
			nameDeadline = 0;
		}
		if ( nameChange != Guid.Empty && now >= nameChangeDeadline )
		{
			nameChange = Guid.Empty;
			nameSent = null;
			nameBusy = false;
			DrnNotify.Show( DrnNotifyKind.Error, "The server didn't answer.", key: "character-name" );
			StateHasChanged();
		}
#endif
	}

	private void RetireName()
	{
#if !SERVER
		nameRequest?.Dispose();
		nameRequest = null;
		nameChange = Guid.Empty;
		if ( !nameSubscribed ) return;
		nameSubscribed = false;
		GameManager.CharacterNameResult -= ReceiveNameResult;
#endif
	}
}
