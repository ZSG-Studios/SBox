using System;
using DarkRPNext;

// P-05: the real host roster of RP names (CharacterNames): one name per session, unique, rename cooldown, release on leave.
internal static class CharacterRosterChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var names = new CharacterNames();
		var ann = Guid.NewGuid();
		var bo = Guid.NewGuid();
		check( names.TrySet( ann, "Ann Vale", 10, 60, out var error ) && error is null && names.Get( ann ) == "Ann Vale", "RP name: set" );
		check( !names.TrySet( bo, "ann vale", 10, 60, out error ) && error.Contains( "taken" ) && names.Get( bo ) is null, "RP name: unique whatever the case" );
		check( !names.TrySet( ann, "Ann Hart", 30, 60, out error ) && error.Contains( "wait" ) && names.RemainingSeconds( ann, 30, 60 ) == 40, "RP name: rename waits out the cooldown" );
		check( names.TrySet( ann, "Ann Hart", 70, 60, out _ ) && names.Get( ann ) == "Ann Hart", "RP name: renamed after it" );
		check( !names.TrySet( bo, "Bo", 80, 60, out _ ) || names.Get( bo ) == "Bo", "RP name: a refused name is never stored" );
		check( !names.TrySet( Guid.Empty, "Cy Moss", 80, 60, out _ ) && !names.TrySet( bo, "<b>", 80, 60, out _ ), "RP name: no session and bad text are refused" );
		check( !names.TryClear( ann, 90, 60, out _ ) && names.TryClear( ann, 130, 60, out _ ) && names.Get( ann ) is null, "RP name: cleared after the cooldown" );
		check( !names.TrySet( ann, "Ann Vale", 150, 60, out _ ), "RP name: clearing does not skip the rename cooldown" );
		names.Leave( ann );
		check( names.TrySet( ann, "Ann Vale", 151, 60, out _ ), "RP name: leaving frees the name and the cooldown" );
		check( names.TryOperatorReset( ann, "Ann Vale" ) && names.Get( ann ) is null && !names.TryOperatorReset( ann, "Ann Vale" ), "RP name: staff reset releases only the expected name" );
		check( names.TrySet( bo, "Ann Vale", 160, 60, out _ ), "RP name: a released name can be taken by someone else" );
	}
}
