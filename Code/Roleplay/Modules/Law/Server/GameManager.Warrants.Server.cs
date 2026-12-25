#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;

// Warrants and the public wanted list (PauseReports ruling R-47): issued by police on duty or the Mayor, with an expiry,
// cleared by an arrest, a revoke or expiry. Every change is audited to drn_government/audit.log and pushed to everyone,
// so the Scoreboard and HUD can show who is wanted.
public sealed partial class GameManager
{
	private sealed record Warrant( long Account, string Name, string Reason, long IssuedBy, string IssuedByName, long Expires );

	private readonly Dictionary<long, Warrant> warrants = new();

	private const string GovernmentAuditPath = "drn_government/audit.log";
	private const int GovernmentAuditLines = 1000;

	/// <summary>True when <paramref name="account"/> has an active warrant (Rp.Government.IsWanted).</summary>
	internal bool IsWanted( long account ) => warrants.TryGetValue( account, out var w ) && GovernmentUnix < w.Expires;

	private DrnWarrantRow[] WarrantRows()
	{
		var unix = GovernmentUnix;
		return warrants.Values.Where( w => unix < w.Expires ).OrderBy( w => w.Expires )
			.Select( w => new DrnWarrantRow( w.Account, w.Name, w.Reason, w.IssuedByName, w.Expires ) ).ToArray();
	}

	private bool CanIssueWarrants( Connection actor ) => IsMayorNow( actor ) || IsPoliceOnDuty( actor );

	private DrnGovernmentRefusal IssueWarrant( Connection caller, Connection target, string reason, int minutes, out string message )
	{
		message = null;
		var rules = governmentConfig.Current;
		if ( !CanIssueWarrants( caller ) ) return DrnGovernmentRefusal.NotAuthorized;
		if ( target is null ) return DrnGovernmentRefusal.NotOnline;
		if ( target == caller ) return DrnGovernmentRefusal.Self;
		if ( minutes == 0 ) minutes = rules.WarrantDefaultMinutes;
		if ( minutes < 1 || minutes > rules.WarrantMaxMinutes || !PolicyValidation.Plain( reason, 3, 120 ) ) return DrnGovernmentRefusal.InvalidInput;
		var account = target.SteamId.Value;
		if ( IsWanted( account ) ) return DrnGovernmentRefusal.AlreadyActive;
		var expires = GovernmentUnix + minutes * 60L;
		warrants[account] = new Warrant( account, DrnGovernmentWire.Clean( target.DisplayName, 64 ), DrnGovernmentWire.Clean( reason, 120 ),
			caller.SteamId.Value, DrnGovernmentWire.Clean( caller.DisplayName, 64 ), expires );
		AuditGovernment( $"warrant issued on {account} ({target.DisplayName}) by {caller.SteamId.Value} ({caller.DisplayName}) for {minutes} min: {reason}" );
		Reply( target, $"A warrant is out for you ({minutes} min): {reason}." );
		CityNotice( $"WANTED · {target.DisplayName}: {reason}", DarkRPNext.Client.DrnNotifyKind.Warning );
		// A banner for police on the job (Server's duty-only police job).
		try { SendJobAlert( "drn.police", $"Warrant: {target.DisplayName}", $"{reason} (issued by {caller.DisplayName}, {minutes} min)" ); }
		catch ( Exception e ) { Log.Warning( $"[drn.government] Warrant alert failed: {e.Message}" ); }
		PushGovernmentStatusToAll();
		message = $"{target.DisplayName} is wanted for {minutes} min.";
		return DrnGovernmentRefusal.None;
	}

	// The target may be offline: Text then carries the wanted player's SteamID64 from the wanted list.
	private DrnGovernmentRefusal RevokeWarrant( Connection caller, Connection target, string text, out string message )
	{
		message = null;
		if ( !CanIssueWarrants( caller ) ) return DrnGovernmentRefusal.NotAuthorized;
		var account = target?.SteamId.Value ?? (long.TryParse( text, out var id ) ? id : 0);
		if ( account <= 0 || !IsWanted( account ) ) return DrnGovernmentRefusal.NoWarrant;
		var name = warrants[account].Name;
		ClearWarrant( account, $"revoked by {caller.SteamId.Value} ({caller.DisplayName})" );
		message = $"Warrant on {name} revoked.";
		return DrnGovernmentRefusal.None;
	}

	/// <summary>Remove a warrant (arrest, revoke). Audited and pushed. False when there was none.</summary>
	private bool ClearWarrant( long account, string why )
	{
		if ( !warrants.Remove( account, out var w ) ) return false;
		AuditGovernment( $"warrant on {account} ({w.Name}) cleared: {why}" );
		PushGovernmentStatusToAll();
		return true;
	}

	private void PruneWarrants()
	{
		var unix = GovernmentUnix;
		foreach ( var w in warrants.Values.Where( w => unix >= w.Expires ).ToArray() )
		{
			warrants.Remove( w.Account );
			AuditGovernment( $"warrant on {w.Account} ({w.Name}) expired" );
			PushGovernmentStatusToAll();
		}
	}

	partial void LogGovernment( string line );
	/// <summary>Append one line to the government audit log (warrants, arrests, fines, permits, emergencies). Never throws.</summary>
	internal void AuditGovernment( string line )
	{
		Log.Info( $"[drn.government] {line}" );
		LogGovernment( line );
		try
		{
			var data = FileSystem.Data;
			if ( !data.DirectoryExists( "drn_government" ) ) data.CreateDirectory( "drn_government" );
			var lines = data.FileExists( GovernmentAuditPath )
				? data.ReadAllText( GovernmentAuditPath ).Split( '\n', StringSplitOptions.RemoveEmptyEntries ).ToList()
				: new List<string>();
			lines.Add( $"{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ssZ} {DrnGovernmentWire.Clean( line, 400 )}" );
			if ( lines.Count > GovernmentAuditLines ) lines.RemoveRange( 0, lines.Count - GovernmentAuditLines );
			data.WriteAllText( GovernmentAuditPath, string.Join( '\n', lines ) + "\n" );
		}
		catch ( Exception e ) { Log.Warning( $"[drn.government] Audit write failed: {e.Message}" ); }
	}
}
#endif
