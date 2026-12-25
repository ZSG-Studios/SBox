using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>The Budget tab's public pay: every role of each city department (a city-owned business that isn't a
/// store), with its wage per pay and the department head (Business's public RequestCityPay). Wages are set in the
/// department's business manager. The Mayor can dismiss an appointed head here (RequestCityDismiss, host-checked).</summary>
public partial class DrnCityPage
{
	private LogLoad payLoad = LogLoad.Loading;
	private IReadOnlyList<DrnCityPayRow> pay = Array.Empty<DrnCityPayRow>();
	private Guid payToken, dismissToken;
	private RealTimeSince sincePay, sinceDismiss;
	/// <summary>Department whose Dismiss is waiting for a second press.</summary>
	private string confirmDismiss;

	private async System.Threading.Tasks.Task RequestPaySoon()
	{
		await GameTask.DelaySeconds( 0.3f );
		if ( !this.IsValid() || IsDeleting ) return;
		RequestPay();
	}

	private void RequestPay()
	{
		if ( !Connected() ) { payLoad = LogLoad.Error; Changed(); return; }
		if ( pay.Count == 0 ) payLoad = LogLoad.Loading;
		payToken = Guid.NewGuid();
		sincePay = 0;
		AskPay( payToken );
		Changed();
	}

	private void ReceivePay( Guid token, IReadOnlyList<DrnCityPayRow> rows )
	{
#if !SERVER
		if ( DevHeld ) return;
#endif
		if ( token != payToken ) return;
		payToken = Guid.Empty;
		pay = rows ?? Array.Empty<DrnCityPayRow>();
		payLoad = LogLoad.Ready;
		Changed();
	}

	private void TickPay()
	{
		if ( payToken != Guid.Empty && sincePay > ReplyTimeout )
		{
			payToken = Guid.Empty;
			if ( pay.Count == 0 ) payLoad = LogLoad.Error;
			Changed();
		}
		TickAppoint();
		if ( dismissToken != Guid.Empty && sinceDismiss > ReplyTimeout )
		{
			dismissToken = Guid.Empty;
			PayResult( DrnNotifyKind.Error, "The server didn't answer. The head wasn't dismissed." );
		}
	}

	private void AskDismiss( string business )
	{
		confirmDismiss = business;
		Changed();
	}

	private void CancelDismiss()
	{
		confirmDismiss = null;
		Changed();
	}

	private void Dismiss( string business )
	{
		if ( !budget.CanEdit || dismissToken != Guid.Empty ) return;
		confirmDismiss = null;
		if ( !Connected() ) { PayResult( DrnNotifyKind.Error, "Not sent. You're not connected to the city right now." ); return; }
		dismissToken = Guid.NewGuid();
		sinceDismiss = 0;
		SendDismiss( business, dismissToken );
		Changed();
	}

	/// <summary>Answers to Dismiss arrive on the shared business result; true when it was ours.</summary>
	private bool TakeDismissResult( Guid request, DrnBusinessRefusal refusal )
	{
		if ( request == Guid.Empty || request != dismissToken ) return false;
		dismissToken = Guid.Empty;
		if ( refusal == DrnBusinessRefusal.None )
		{
			PayResult( DrnNotifyKind.Success, "Head dismissed. You head the department again." );
			RequestPay();
		}
		else PayResult( DrnNotifyKind.Warning, DrnBusinessText.Reason( refusal ) );
		return true;
	}

	private static string PayTitle( DrnCityPayRow row ) => $"{row.RoleName} · {row.BusinessName}";

	private static string PayDetail( DrnCityPayRow row ) =>
		row.IsHead ? (row.Head != 0 ? $"Head: {(string.IsNullOrWhiteSpace( row.HeadName ) ? "appointed" : row.HeadName)}" : "Head: the Mayor")
		: $"{row.Filled} of {row.Seats} seats · {row.CutPercent} % of sales";

	private bool CanDismiss( DrnCityPayRow row ) => budget.CanEdit && row.IsHead && row.Head != 0;

	private string PayStateTitle() => payLoad switch
	{
		LogLoad.Loading => "Loading public pay…",
		LogLoad.Error => "Public pay didn't load",
		_ => "No city departments",
	};
}

/// <summary>The Mayor appoints a department head: Appoint on a head row opens one picker card of the players in the
/// city (the client's own roster), then RequestCityAppoint (host-checked: Mayor, online, the department).</summary>
public partial class DrnCityPage
{
	private string appointFor, appointForName;
	private long appointPlayer;
	private Guid appointToken;
	private RealTimeSince sinceAppoint;

	private void PayResult( DrnNotifyKind kind, string text )
	{
		DrnNotify.Show( kind, text, key: "city-pay" );
		Changed();
	}

	private bool CanAppoint( DrnCityPayRow row ) => budget.CanEdit && row.IsHead;

	private void StartAppoint( DrnCityPayRow row )
	{
		appointFor = row.BusinessId;
		appointForName = row.BusinessName;
		appointPlayer = 0;
		Changed();
	}

	private void CancelAppoint()
	{
		appointFor = null;
		Changed();
	}

	/// <summary>Everyone else in the city with a SteamID, by name.</summary>
	private static List<Connection> AppointPlayers() =>
		Connection.All.Where( c => c is { IsActive: true } && c != Connection.Local && (long)c.SteamId.Value != 0 )
			.OrderBy( c => c.DisplayName, StringComparer.OrdinalIgnoreCase ).ToList();

	private void ChooseAppointee( long player )
	{
		appointPlayer = player;
		Changed();
	}

	private bool CanSendAppoint => budget.CanEdit && appointFor is not null && appointToken == Guid.Empty
		&& appointPlayer != 0 && AppointPlayers().Any( c => (long)c.SteamId.Value == appointPlayer );

	private void Appoint()
	{
		if ( !CanSendAppoint ) return;
		if ( !Connected() ) { PayResult( DrnNotifyKind.Error, "Not sent. You're not connected to the city right now." ); return; }
		appointToken = Guid.NewGuid();
		sinceAppoint = 0;
		SendAppoint( appointFor, appointPlayer, appointToken );
		Changed();
	}

	private void TickAppoint()
	{
		if ( appointToken == Guid.Empty || sinceAppoint <= ReplyTimeout ) return;
		appointToken = Guid.Empty;
		PayResult( DrnNotifyKind.Error, "The server didn't answer. Nobody was appointed." );
	}

	private bool TakeAppointResult( Guid request, DrnBusinessRefusal refusal )
	{
		if ( request == Guid.Empty || request != appointToken ) return false;
		appointToken = Guid.Empty;
		if ( refusal == DrnBusinessRefusal.None )
		{
			appointFor = null;
			PayResult( DrnNotifyKind.Success, "Head appointed." );
			RequestPay();
		}
		else PayResult( DrnNotifyKind.Warning, DrnBusinessText.Reason( refusal ) );
		return true;
	}
}
