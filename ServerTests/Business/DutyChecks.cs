using System;
using DarkRPNext;

// B-08: a shift follows the role's job. A committed job change ends it unless the new job is the role's own.
internal static class DutyChecks
{
	internal static void Run( Action<bool, string> check )
	{
		check( !BusinessBook.JobChangeEndsDuty( "drn.medic", "drn.medic" ), "duty: keeping the role's job keeps the shift" );
		check( BusinessBook.JobChangeEndsDuty( "drn.medic", "drn.citizen" ) && BusinessBook.JobChangeEndsDuty( "drn.medic", "drn.police" ), "duty: any other job ends it" );
		check( BusinessBook.JobChangeEndsDuty( null, "drn.citizen" ), "duty: a role without a job ends on a job change" );
		check( !BusinessBook.AwayEndsDuty( "drn.medic", "drn.medic" ) && BusinessBook.AwayEndsDuty( "drn.medic", "drn.citizen" )
			&& BusinessBook.AwayEndsDuty( null, "drn.citizen" ), "duty: going away ends a shift unless the worker still holds the role's job" );
	}
}
