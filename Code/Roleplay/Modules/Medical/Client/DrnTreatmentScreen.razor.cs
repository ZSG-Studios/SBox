using System;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The NPC doctor's treatment screen inside <see cref="DrnTreatmentOverlay"/> (Docs/Business-Plan.md section 3). Shows
/// the snapshot Medical sent with <c>MedicalTreatmentOpened</c>: the player's health and one row per treatment (Heal,
/// Treat) at the hospital's fee. Paying is <c>RequestNpcTreatment</c>, answered by <c>MedicalResultReply</c> with ready
/// text; after a treatment the screen asks the host to open the doctor again so health and fees are the host's.
/// </summary>
public partial class DrnTreatmentScreen
{
	private const double ReplySeconds = 6;

	/// <summary>The doctor as the host opened it.</summary>
	[Parameter] public DrnTreatmentSnapshot Snapshot { get; set; }
	/// <summary>Close the overlay (Close button).</summary>
	[Parameter] public Action Closed { get; set; }

	private DrnMedicalService? waiting;
	private Guid pendingRequest;
	private double pendingSince;
	private string status;
	private bool statusGood;

	public DrnTreatmentScreen() => AddClass( "drn-treatment-screen" );

	private string Title => string.IsNullOrWhiteSpace( Snapshot.Title ) ? "Doctor" : Snapshot.Title;

#if !SERVER
	private static (long? Cash, long? Bank) Balances => GameManager.LocalBankBalances;
	private static long? Wallet => Balances is { Cash: { } cash, Bank: { } bank } ? cash + bank : GameManager.LocalHudEconomy.Wallet;
#else
	private static (long? Cash, long? Bank) Balances => default;
	private static long? Wallet => null;
#endif

	private static string MoneyLine => Balances is { Cash: { } cash, Bank: { } bank }
		? $"Cash {DrnFormat.Money( cash )} · Bank {DrnFormat.Money( bank )}"
		: Wallet is { } wallet ? $"Wallet {DrnFormat.Money( wallet )}" : null;

	private DrnPage.Status PageState => Snapshot.Options is { Count: > 0 } ? DrnPage.Status.Ready : DrnPage.Status.Empty;

	// The local pawn's synced health is fresher than the snapshot's; the snapshot answers when there is no pawn.
	private float Health => Player.FindLocalPlayer() is { } pawn && pawn.IsValid() ? pawn.Health : Snapshot.Health;
	private float MaxHealth => Player.FindLocalPlayer() is { } pawn && pawn.IsValid() && pawn.MaxHealth > 0 ? pawn.MaxHealth : Math.Max( 1, Snapshot.MaxHealth );

	private string HealthText => $"{(int)MathF.Ceiling( Math.Max( 0, Health ) )} / {(int)MathF.Round( MaxHealth )}";
	private float HealthFraction => MaxHealth > 0 ? Math.Clamp( Health / MaxHealth, 0f, 1f ) : 0f;
	private DrnBadge.Tone HealthTone => HealthFraction switch
	{
		< 0.3f => DrnBadge.Tone.Danger,
		< 0.7f => DrnBadge.Tone.Warning,
		_ => DrnBadge.Tone.Success,
	};

	private string Effect( DrnTreatmentOption option )
	{
		if ( DrnMedicalRules.HealthAfter( option.Service, Health, MaxHealth, Snapshot.HealPoints ) is not { } after )
			return "You're already at full health";
		var gain = (int)MathF.Ceiling( after - Health );
		return option.Service == DrnMedicalService.Treat ? $"Full health · +{gain}" : $"+{gain} health";
	}

	private bool CanBuy( DrnTreatmentOption option ) =>
		waiting is null && DrnMedicalRules.HealthAfter( option.Service, Health, MaxHealth, Snapshot.HealPoints ) is not null;

	private void Buy( DrnTreatmentOption option )
	{
		if ( !CanBuy( option ) ) return;
		if ( Wallet is { } wallet && wallet < option.Fee ) { Status( $"You need {DrnFormat.Money( option.Fee )} for this.", false ); return; }
		Subscribe();
		pendingRequest = Guid.NewGuid();
		pendingSince = RealTime.NowDouble;
		waiting = option.Service;
		status = null;
		GameManager.RequestNpcTreatment( Snapshot.Npc, option.Service, pendingRequest );
	}

	private void ReceiveResult( Guid request, DrnMedicalAction action, DrnMedicalRefusal refusal, string text )
	{
		if ( request != pendingRequest || waiting is null ) return;
		waiting = null;
		if ( refusal == DrnMedicalRefusal.None )
		{
			Status( string.IsNullOrWhiteSpace( text ) ? "Treated." : text, true );
			Reopen();
		}
		else Status( string.IsNullOrWhiteSpace( text ) ? DrnMedicalText.Reason( refusal ) : text, false );
	}

	// Ask the host for a fresh snapshot (health, fees); it arrives through MedicalTreatmentOpened and replaces Snapshot.
	private void Reopen() => GameManager.RequestTreatmentOpen( Snapshot.Npc );

	private void Close() => Closed?.Invoke();

	private void Status( string text, bool good )
	{
		status = text;
		statusGood = good;
	}

	public override void Tick()
	{
		base.Tick();
		if ( waiting is not null && RealTime.NowDouble - pendingSince > ReplySeconds )
		{
			waiting = null;
			Status( "No answer from the doctor. Check your health before paying again.", false );
		}
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( Snapshot.Npc );
		hash.Add( Snapshot.Title );
		hash.Add( Snapshot.HealPoints );
		foreach ( var option in Snapshot.Options ?? Array.Empty<DrnTreatmentOption>() ) hash.Add( option );
		hash.Add( (int)MathF.Ceiling( Health ) );
		hash.Add( (int)MathF.Round( MaxHealth ) );
		hash.Add( Wallet );
		hash.Add( Balances );
		hash.Add( waiting );
		hash.Add( status );
		return hash.ToHashCode();
	}

	public override void OnDeleted()
	{
		Unsubscribe();
		base.OnDeleted();
	}

#if !SERVER
	private bool subscribed;
#endif

	private void Subscribe()
	{
#if !SERVER
		if ( subscribed ) return;
		subscribed = true;
		GameManager.MedicalResultReply += ReceiveResult;
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.MedicalResultReply -= ReceiveResult;
#endif
	}
}
