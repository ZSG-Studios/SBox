using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private sealed record PayPreview( SalaryPolicy Salaries, SalaryTaxPolicy Tax );
	private PayPreview payPreview;
	private bool salaryLoadAttempted;

	partial void RefreshHudEconomy();

	[ConCmd( "rp_salaries_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload salary and tax previews together for approved jobs." )]
	public static void ReloadSalaries( Connection caller )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller?.IsHost != true
			|| Game.IsOnMenu || !Game.ActiveScene.IsValid() || Current?.Scene != Game.ActiveScene ) return;
		Current.LoadSalaries( JobCatalogStartup.For( Game.ActiveScene )?.ActiveJobIds() );
	}

	private void LoadSalaries( IReadOnlySet<string> jobs )
	{
		if ( jobs is null )
		{
			Log.Warning( "Salary preview unavailable. Verify active jobs and refresh the job catalog first." );
			return;
		}
		salaryLoadAttempted = true;
		var salaries = new SalaryConfig();
		var tax = new SalaryTaxConfig();
		if ( !salaries.TryReload( jobs, out var error ) || !tax.TryReload( out error ) )
		{
			Log.Warning( $"{error} Salary and tax previews unchanged." );
			return;
		}
		// A fresh loader retains the default reference only when the file is absent.
		// Once a file has been published, require an explicit {} reset instead.
		if ( payPreview is { } prior &&
			((prior.Salaries != SalaryPolicy.Defaults && salaries.Current == SalaryPolicy.Defaults)
			|| (prior.Tax != SalaryTaxPolicy.Defaults && tax.Current == SalaryTaxPolicy.Defaults)) )
		{
			Log.Warning( "Salary or tax file removed. Restore it or supply an empty JSON object to reset." );
			return;
		}
		payPreview = new( salaries.Current, tax.Current );
		RefreshHudEconomy();
		Log.Info( "Salary and tax preview rates loaded." );
	}

	private void ShowSalaryPreview( Connection caller, bool french = false )
	{
		if ( !Rp.Jobs.TryGetCurrent( caller, out var jobId ) || Current != this ) return;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		var account = caller.SteamId.Value;
		var settings = RpConfig.Current;
		var catalog = AddonJobCatalog.Current;
		var startup = JobCatalogStartup.For( Scene );
		var jobs = startup?.ActiveJobIds();
		var enabled = settings.Enabled( "Economy" );
		if ( jobs is not null && enabled && !salaryLoadAttempted ) LoadSalaries( jobs );
		var preview = payPreview;
		bool CurrentPreview() => Current == this && ReferenceEquals( sessions.GetValueOrDefault( caller.Id ), session )
			&& caller.SteamId.Value == account && Rp.Jobs.TryGetCurrent( caller, out var currentJob ) && currentJob == jobId
			&& ReferenceEquals( settings, RpConfig.Current ) && settings.Enabled( "Economy" ) == enabled
			&& ReferenceEquals( startup, JobCatalogStartup.For( Scene ) ) && ReferenceEquals( catalog, AddonJobCatalog.Current )
			&& ReferenceEquals( preview, payPreview );

		string message;
		if ( jobs is null || !enabled || preview is null )
			message = french ? "Aperçu du salaire indisponible." : "Salary previews unavailable.";
		else if ( preview.Salaries.TryGetAmount( jobId, jobs, out var amount )
			&& preview.Tax.TryCalculate( amount, out var rate ) )
			message = french
				? $"Aperçu uniquement pour {jobId} — brut {DrnMoney.Number( rate.Gross )} $, impôt {DrnMoney.Number( rate.Tax )} $, net {DrnMoney.Number( rate.Net )} $ toutes les {preview.Salaries.IntervalSeconds} s. Aucun versement effectué."
				: $"Preview only: {jobId} — {DrnMoney.Text( rate.Gross )} gross, {DrnMoney.Text( rate.Tax )} tax, {DrnMoney.Text( rate.Net )} net every {preview.Salaries.IntervalSeconds}s. This preview does not issue a payment.";
		else
			message = french ? $"Aucun salaire configuré pour {jobId}." : $"No salary configured for {jobId}.";
		ReplyIfCurrent( caller, message, CurrentPreview );
	}
}
