using System;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

// Client-only reads stay here: the local connection, GameManager's job title, economy and bank pushes,
// the roster's public staff marker and the character snapshot (RP name) from the host.
public partial class DrnHomePage
{
	private readonly record struct HomeInfo( string Name, string Avatar, string Job, long? Cash, long? Bank, long? Gross,
		int? Interval, bool MoneyHidden, bool SalaryHidden, int? Online, string[] Staff );

	private static HomeInfo Snapshot()
	{
#if !SERVER
		if ( Connection.Local is not { } local ) return new( "", null, "", null, null, null, null, false, false, null, [] );
		var economy = GameManager.LocalHudEconomy;
		var (cash, bank) = DrnMoneySnapshot.Read( economy.Wallet ).Home;
		var display = DrnHudChoices.Current?.Display ?? (DrnHudChoices.Option.HideWallet | DrnHudChoices.Option.HideSalary);
		var staff = Connection.All
			.Where( c => DrnRosterModel.Live( c ) && DrnRosterModel.IsStaff( c ) )
			.Select( c => c.DisplayName ?? "" )
			.Where( n => n.Length > 0 )
			.OrderBy( n => n, StringComparer.OrdinalIgnoreCase )
			.ToArray();
		return new( local.DisplayName ?? "", local.SteamId.Value > 0 ? $"avatar:{local.SteamId}" : null,
			GameManager.LocalJobTitle ?? "", cash, bank, economy.Gross, economy.IntervalSeconds,
			(display & DrnHudChoices.Option.HideWallet) != 0, (display & DrnHudChoices.Option.HideSalary) != 0,
			Connection.All.Count( DrnRosterModel.Live ), staff );
#else
		return new( "", null, "", null, null, null, null, false, false, null, [] );
#endif
	}

#if !SERVER
	private IDisposable nameRequest;
	private double nameDeadline;
#endif

	// The character (RP) name, read once per visit; the Steam name shows until it arrives or when none is set.
	private void ReadName()
	{
#if !SERVER
		nameDeadline = RealTime.NowDouble + 6;
		if ( Api.SocialActions.TryRequestCharacterSnapshot( ( rpName, _, _ ) =>
			{
				if ( !this.IsValid() || IsDeleting ) return;
				nameRequest = null;
				nameDeadline = 0;
				characterName = rpName ?? "";
				StateHasChanged();
			}, out var request ) && nameDeadline > 0 ) nameRequest = request;
#endif
	}

	private void ExpireName()
	{
#if !SERVER
		if ( nameRequest == null || RealTime.NowDouble < nameDeadline ) return;
		nameRequest.Dispose();
		nameRequest = null;
#endif
	}

	private void RetireName()
	{
#if !SERVER
		nameRequest?.Dispose();
		nameRequest = null;
#endif
	}
}

// Unread private replies (Client UI's PrivateReplies, 57dbf63): the count on Home and the Open action.
public partial class DrnHomePage
{
	private int Unread()
	{
#if !SERVER
		return Game.ActiveScene is { } scene ? PrivateReplies.UnreadCount( scene ) : 0;
#else
		return 0;
#endif
	}

	private void OpenReplies()
	{
#if !SERVER
		if ( Game.ActiveScene is { } scene ) PrivateReplies.OpenFromMenu( scene );
#endif
	}

	private static string RepliesKey() =>
		DrnControls.Labels( DrnControl.PrivateReplies, DrnControl.PrivateRepliesAlternate ) is { Length: > 0 } key ? $"Key: {key}" : "";
}

// City news (Government, Docs/Laws.md "For UI"): the emergency, the player's own custody and the latest announcements.
// The host also pushes status on arrest, release, expiry and emergencies, so any reply id is accepted.
public partial class DrnHomePage
{
	private const int AnnouncementsShown = 3;

#if !SERVER
	private DrnGovernmentStatus? government;
	private bool governmentSubscribed;
#else
	private static DrnGovernmentStatus? government => null;
#endif

	private void ReadGovernment()
	{
#if !SERVER
		if ( !governmentSubscribed )
		{
			governmentSubscribed = true;
			GameManager.GovernmentStatusReply += ReceiveGovernment;
		}
		GameManager.RequestGovernmentStatus( Guid.NewGuid() );
#endif
	}

#if !SERVER
	private void ReceiveGovernment( Guid request, DrnGovernmentStatus status )
	{
		if ( !this.IsValid() || IsDeleting ) return;
		government = status;
		StateHasChanged();
	}
#endif

	private void RetireGovernment()
	{
#if !SERVER
		if ( !governmentSubscribed ) return;
		governmentSubscribed = false;
		GameManager.GovernmentStatusReply -= ReceiveGovernment;
#endif
	}

	private readonly record struct NewsRow( string Icon, string Title, string Detail );

	// Only what is in effect now; an empty list hides the card.
	private NewsRow[] News()
	{
		if ( government is not { } status ) return [];
		var rows = new System.Collections.Generic.List<NewsRow>();
		if ( status.CustodySecondsLeft > 0 )
			rows.Add( new( "lock", $"In custody · {DrnFormat.Duration( status.CustodySecondsLeft )} left",
				string.IsNullOrWhiteSpace( status.CustodyReason ) ? "" : status.CustodyReason ) );
		if ( status.Emergency != DrnEmergencyKind.None )
			rows.Add( new( "emergency", $"{DrnGovernmentText.Emergency( status.Emergency )} · {DrnFormat.Duration( Math.Max( 0, status.EmergencySecondsLeft ) )} left",
				status.EmergencyReason ?? "" ) );
		if ( status.Announcements is { } list )
			foreach ( var item in list.OrderByDescending( a => a.UnixSeconds ).Take( AnnouncementsShown ) )
				rows.Add( new( "campaign", item.Text ?? "", string.IsNullOrWhiteSpace( item.Author ) ? "City Hall" : item.Author ) );
		return rows.ToArray();
	}
}

// Call EMS (Medical a0d174a): calls EMS for the nearest downed player within range who hasn't called yet.
// The host picks the patient and answers on MedicalResultReply; a notification shows that answer.
public partial class DrnHomePage
{
	private const double EmsReplySeconds = 6;

#if !SERVER
	private bool emsBusy;
	private Guid emsRequest;
	private double emsDeadline;
	private bool emsSubscribed;
#else
	private static bool emsBusy => false;
#endif

	// Only a living player can call for someone else; the death screen has its own call.
	private static bool CanCallEms()
	{
#if !SERVER
		var pawn = Player.FindLocalPlayer();
		return pawn.IsValid() && pawn.Health > 0;
#else
		return false;
#endif
	}

	private void CallEms()
	{
#if !SERVER
		if ( emsBusy || !CanCallEms() ) return;
		if ( !emsSubscribed )
		{
			emsSubscribed = true;
			GameManager.MedicalResultReply += ReceiveEms;
		}
		emsRequest = Guid.NewGuid();
		emsDeadline = RealTime.NowDouble + EmsReplySeconds;
		emsBusy = true;
		GameManager.RequestEmsCall( emsRequest );
		StateHasChanged();
#endif
	}

#if !SERVER
	private void ReceiveEms( Guid request, DrnMedicalAction action, DrnMedicalRefusal refusal, string text )
	{
		if ( !this.IsValid() || IsDeleting || request != emsRequest ) return;
		emsRequest = Guid.Empty;
		emsBusy = false;
		DrnNotify.Show( refusal == DrnMedicalRefusal.None ? DrnNotifyKind.Success : DrnNotifyKind.Warning,
			!string.IsNullOrWhiteSpace( text ) ? text : DrnMedicalText.Reason( refusal ), key: "ems-call" );
		StateHasChanged();
	}
#endif

	private void ExpireEms()
	{
#if !SERVER
		if ( !emsBusy || RealTime.NowDouble < emsDeadline ) return;
		emsRequest = Guid.Empty;
		emsBusy = false;
		DrnNotify.Show( DrnNotifyKind.Error, "The server didn't answer.", key: "ems-call" );
		StateHasChanged();
#endif
	}

	private void RetireEms()
	{
#if !SERVER
		emsRequest = Guid.Empty;
		if ( !emsSubscribed ) return;
		emsSubscribed = false;
		GameManager.MedicalResultReply -= ReceiveEms;
#endif
	}
}

// Current objective: set by modules on the host; the event also fires on every change.
public partial class DrnHomePage
{
#if !SERVER
	private bool objectiveSubscribed;
#endif

	private static (string Text, string Source) Objective()
	{
#if !SERVER
		return GameManager.CurrentObjective;
#else
		return ("", "");
#endif
	}

	private void ReadObjective()
	{
#if !SERVER
		if ( !objectiveSubscribed )
		{
			objectiveSubscribed = true;
			GameManager.ObjectiveReply += ReceiveObjective;
		}
		GameManager.RequestObjective( Guid.NewGuid() );
#endif
	}

#if !SERVER
	private void ReceiveObjective( Guid request, string text, string source )
	{
		if ( this.IsValid() && !IsDeleting ) StateHasChanged();
	}
#endif

	private void RetireObjective()
	{
#if !SERVER
		if ( !objectiveSubscribed ) return;
		objectiveSubscribed = false;
		GameManager.ObjectiveReply -= ReceiveObjective;
#endif
	}
}

// Editor dev session (R-24): rp_dev_page_state home loading|error forces the page state for screen checks. A forced load
// sends nothing; a forced error fails at once and Retry fails again until the force is lifted. Outside the dev session
// For() is always None, and Home's reads (name, city news, objective) stay best-effort with missing data hidden.
public partial class DrnHomePage
{
	private static DrnDevPageState.Forced ForcedPage => DrnDevPageState.For( "home" );

	private static DrnPage.Status PageState => ForcedPage switch
	{
		DrnDevPageState.Forced.Loading => DrnPage.Status.Loading,
		DrnDevPageState.Forced.Error => DrnPage.Status.Error,
		_ => DrnPage.Status.Ready,
	};

	private static string StateTitle => PageState == DrnPage.Status.Error ? "Home didn't load" : null;
	private static string StateDetail => PageState == DrnPage.Status.Error ? "The server didn't answer." : null;

	// Read everything Home asks the host for, unless the dev session forces a state.
	private void Reload()
	{
		if ( ForcedPage != DrnDevPageState.Forced.None ) { StateHasChanged(); return; }
		RetireName();
		ReadName();
		ReadGovernment();
		ReadObjective();
		StateHasChanged();
	}
}
