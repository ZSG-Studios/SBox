using System;
using System.Collections.Generic;
using DarkRPNext;
using Sandbox;

// Ballots, player console commands that change something and have no record elsewhere, and the pace limits that
// drop requests without a refusal. Partial hooks, as in DrnAdminLog.Hooks.Server.cs.

public sealed partial class GameManager
{
	private static void SlowedDown( Connection actor, string what )
	{
		if ( actor is not null && DrnAdminLog.Current?.First( $"rate:{what}:{actor.Id}", 10 ) == true )
			DrnAdminLog.Write( DrnLogCategory.Suspicious, "rate limit", actor, what );
	}

	partial void LogReportBusy( Connection actor ) => SlowedDown( actor, "reports" );
	partial void LogElectionPace( Connection caller ) => SlowedDown( caller, "elections" );
	partial void LogBuilderPace( Connection actor ) => SlowedDown( actor, "builder grants" );

	partial void LogBallot( Connection caller, string question, IReadOnlyList<string> labels, int choice, bool counted )
	{
		var answer = labels is not null && choice >= 1 && choice <= labels.Count ? labels[choice - 1] : $"choice {choice}";
		DrnAdminLog.Write( DrnLogCategory.Police, DrnLogRules.VoteAction, caller, $"{(counted ? "" : "(not counted) ")}{question}: {answer}" );
	}

	partial void LogPetition( Connection caller, string id, bool supported ) =>
		DrnAdminLog.Write( DrnLogCategory.Police, supported ? "petition supported" : "petition withdrawn", caller, id ?? "" );

	partial void LogCandidacy( Connection caller, bool standing ) =>
		DrnAdminLog.Write( DrnLogCategory.Police, standing ? "stood for Mayor" : "left the election", caller, "" );

	partial void LogBuilder( Connection actor, long account, string change ) =>
		DrnAdminLog.Account( DrnLogCategory.Property, "builder right", DrnAdminLog.IdOf( actor ), account, change );

	partial void LogJobRefused( Connection actor, string jobId, string reason ) => Refused( actor, $"job {jobId}", reason );

	partial void LogReportFiled( Connection actor, long target, string reason, Guid id, string result )
	{
		var accepted = id != Guid.Empty && result == "Accepted";
		DrnAdminLog.Account( accepted ? DrnLogCategory.Command : DrnLogCategory.Suspicious, accepted ? "report filed" : "report refused",
			DrnAdminLog.IdOf( actor ), target, accepted ? $"{id:N}: {reason}" : $"{result}: {reason}" );
	}

	partial void LogReportAction( Connection actor, string action, Guid id ) =>
		DrnAdminLog.Write( DrnLogCategory.Command, $"report {action}".ToLowerInvariant(), actor, $"{id:N}" );

	partial void LogStoreEdit( Connection caller, string action, string detail ) =>
		DrnAdminLog.Write( DrnLogCategory.Command, $"rp_store_{action}", caller, detail.Trim() );

	partial void LogServicesEdit( Connection caller, string action, string detail ) =>
		DrnAdminLog.Write( DrnLogCategory.Command, $"rp_services_{action}", caller, detail.Trim() );
}

namespace DarkRPNext
{
	internal sealed partial class GarageBindings
	{
		static partial void LogVehiclePass( Connection owner, long guest, int minutes ) =>
			DrnAdminLog.Account( DrnLogCategory.Property, "vehicle shared", DrnAdminLog.IdOf( owner ), guest,
				minutes > 0 ? $"{minutes} minutes" : "this session" );
	}

	public sealed partial class DrnStaffAdmin
	{
		static partial void LogStaffPace( Connection actor )
		{
			if ( DrnAdminLog.Current?.First( $"rate:staff:{actor.Id}", 10 ) == true )
				DrnAdminLog.Write( DrnLogCategory.Suspicious, "rate limit", actor, "staff requests" );
		}
	}
}

public sealed partial class GameManager
{
	partial void LogVehiclePassEnd( Connection caller, string status ) =>
		DrnAdminLog.Write( DrnLogCategory.Property, "vehicle share ended", caller, status );

	partial void LogMedical( Connection caller, DrnMedicalAction action, DrnMedicalRefusal refusal, string detail )
	{
		if ( refusal == DrnMedicalRefusal.Busy ) SlowedDown( caller, "medical" );
		else if ( refusal != DrnMedicalRefusal.None ) Refused( caller, $"medical {action}", refusal );
		else if ( action is not (DrnMedicalAction.Open or DrnMedicalAction.Calls) )
			DrnAdminLog.Write( DrnLogCategory.Job, "medical", caller, $"{action} {detail}".Trim() );
	}
}
