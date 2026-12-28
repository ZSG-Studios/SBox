using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal SalarySettlement Salary;
	}

	private bool settlingSalaries;
	private readonly SalaryRotation<Session> salaryRotation = new();
	private bool drainingSalaries;
	private double lastSalaryCheck = -1;
	private RpSettings salarySettings;
	private IReadOnlyList<AddonJob> salaryCatalog;

	// A switch away and back between samples must still start a new interval.
	partial void InterruptSalary( long account )
	{
		foreach ( var session in sessions.Values )
			if ( session.Owner.SteamId.Value == account ) session.Salary = null;
	}

	private void ResetSalaryIntervals()
	{
		foreach ( var session in sessions.Values ) session.Salary = null;
	}

	private void AdvanceSalaries()
	{
		if ( settlingSalaries || sessions.Count == 0 ) return;
		var now = RealTime.NowDouble;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| Current != this || Scene != Game.ActiveScene || !Scene.IsValid() || Scene.IsDestroyed
			|| Scene.IsEditor || !double.IsFinite( now ) || now < 0 || now < lastSalaryCheck )
		{
			ResetSalaryIntervals();
			return;
		}
		if ( now == lastSalaryCheck || (!drainingSalaries && now - lastSalaryCheck < 1) ) return;
		drainingSalaries = false;
		lastSalaryCheck = now;

		var settings = RpConfig.Current;
		var catalog = AddonJobCatalog.Current;
		if ( !ReferenceEquals( salarySettings, settings ) || !ReferenceEquals( salaryCatalog, catalog ) )
		{
			ResetSalaryIntervals();
			salarySettings = settings;
			salaryCatalog = catalog;
			RefreshHudEconomy();
		}
		if ( settings?.Enabled( "Economy" ) != true || !settings.Enabled( "Characters" ) || !settings.Enabled( "Jobs" ) )
			return;
		if ( salaryLoadAttempted && payPreview?.Salaries.PayAutomatically != true ) return;

		settlingSalaries = true;
		try
		{
			var jobs = JobCatalogStartup.For( Scene )?.ActiveJobIds();
			if ( jobs is null ) { ResetSalaryIntervals(); return; }
			if ( !salaryLoadAttempted ) LoadSalaries( jobs );
			var policy = payPreview;
			if ( policy?.Salaries.PayAutomatically != true ) return;

			SalaryCandidate Resolve( Guid id, Session session )
			{
				var owner = session.Owner;
				if ( !ReferenceEquals( policy, payPreview ) || !ReferenceEquals( settings, RpConfig.Current )
					|| !ReferenceEquals( catalog, AddonJobCatalog.Current ) || Current != this || Scene != Game.ActiveScene
					|| !Networking.IsHost || Game.IsOnMenu || sessions.GetValueOrDefault( id ) != session
					|| !Rp.Jobs.TryGetCurrent( owner, out var job ) )
				{
					session.Salary = null;
					return default;
				}
				var settlement = session.Salary ??= new SalarySettlement( Accounts );
				return new( settlement, owner.SteamId.Value, Accounts.Get( id ), job, policy.Salaries, policy.Tax, jobs, true );
			}

			SalaryAttempt<Session> attempt = default;
			SalaryBreakdown credit;
			try
			{
				if ( !salaryRotation.TryAdvance( now, sessions, Resolve, out attempt, out credit ) ) return;
			}
			catch ( Exception )
			{
				Log.Warning( "Salary check failed. An uncertain posting requires profile recovery." );
				if ( attempt.Session is { } failed && sessions.GetValueOrDefault( attempt.Id ) == failed )
					ProfileUnavailable( failed.Owner );
				else ResetSalaryIntervals();
				return;
			}
			finally
			{
				// Continue a burst on the next update, then resume the ordinary idle cadence.
				drainingSalaries = attempt.Session is not null;
			}

			var paid = Accounts.Get( attempt.Id );
			var before = attempt.Before;
			if ( sessions.GetValueOrDefault( attempt.Id ) != attempt.Session || paid is null || paid.Account != before.Account
				|| paid.Receipt == Guid.Empty || paid.Receipt == before.Receipt || paid.Sequence != before.Sequence + 1
				|| paid.Balance - before.Balance != credit.Net ) return;

			SalaryEvents.Publish( Scene, new( paid.Account, paid.Receipt, attempt.JobId, credit.Gross, credit.Tax, credit.Net ) );
			if ( sessions.GetValueOrDefault( attempt.Id ) == attempt.Session && Accounts.Get( attempt.Id )?.Receipt == paid.Receipt
				&& Current == this && Scene == Game.ActiveScene && Networking.IsHost )
			{
				Reply( attempt.Session.Owner, $"Salary received: {DrnMoney.Text( credit.Net )} after {DrnMoney.Text( credit.Tax )} tax." );
				// HUD's "+$N to bank" notice, once per payout receipt, to the paid player only.
				var owner = attempt.Session.Owner;
				if ( credit.Net > 0 && owner is not null )
					using ( Rpc.FilterInclude( owner ) )
						ReceiveSalaryDeposit( owner.Id, paid.Receipt, credit.Net );
			}
		}
		finally { settlingSalaries = false; }
	}
}
