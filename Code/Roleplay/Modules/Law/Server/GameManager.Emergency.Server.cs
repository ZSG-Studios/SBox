#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;

// Emergency rules (PauseReports ruling R-48), each off by default in darkrp/government.json:
//   curfew:   CurfewFine > 0 fines players found outdoors, after one warning, every CurfewIntervalSeconds.
//   lockdown: LockdownLocksCityDoors / LockdownBlocksSpawning are published through Rp.Government for Downtown, Property and
//             Protection to enforce in their own code.
// Police on duty, the Mayor, City Hall staff on duty and detained players are exempt from the curfew.
public sealed partial class GameManager
{
	private readonly Dictionary<long, double> curfewNextCheck = new();
	private readonly HashSet<long> curfewWarned = new();

	/// <summary>Lockdown is in force and the server owner turned on its door rule.</summary>
	internal bool LockdownLocksCityDoors => EmergencyNow == DrnEmergencyKind.Lockdown && governmentConfig.Current.LockdownLocksCityDoors;

	/// <summary>Lockdown is in force and the server owner turned on its spawn rule.</summary>
	internal bool LockdownBlocksSpawning => EmergencyNow == DrnEmergencyKind.Lockdown && governmentConfig.Current.LockdownBlocksSpawning;

	private void AdvanceCurfew( double now )
	{
		var rules = governmentConfig.Current;
		if ( EmergencyNow != DrnEmergencyKind.Curfew || rules.CurfewFine <= 0 )
		{
			curfewNextCheck.Clear();
			curfewWarned.Clear();
			return;
		}
		foreach ( var citizen in CitizensOnline() )
		{
			var account = citizen.SteamId.Value;
			if ( curfewNextCheck.TryGetValue( account, out var next ) && now < next ) continue;
			curfewNextCheck[account] = now + 5;
			if ( IsMayorNow( citizen ) || IsPoliceOnDuty( citizen ) || OnDutyInType( citizen, rules.CityHallType )
				|| CustodySecondsLeft( account ) > 0 ) continue;
			if ( FindLivePlayer( citizen ) is not { } pawn || !pawn.IsValid() || pawn.Health <= 0 || !IsOutdoors( pawn ) )
			{
				curfewWarned.Remove( account );
				continue;
			}
			if ( curfewWarned.Add( account ) )
			{
				Reply( citizen, $"Curfew is in force. Get indoors within {rules.CurfewIntervalSeconds}s or be fined {DrnMoney.Text( rules.CurfewFine )}." );
				curfewNextCheck[account] = now + rules.CurfewIntervalSeconds;
				continue;
			}
			curfewNextCheck[account] = now + rules.CurfewIntervalSeconds;
			var paid = ChargeCity( citizen, rules.CurfewFine, 0, out _ );
			if ( paid == DrnGovernmentRefusal.None )
			{
				Reply( citizen, $"Curfew fine: {DrnMoney.Text( rules.CurfewFine )} from your bank. Get indoors." );
				AuditGovernment( $"curfew fine ${rules.CurfewFine} on {account} ({citizen.DisplayName})" );
			}
		}
	}

	// Outdoors = nothing solid straight above the player's head (roof, ceiling, awning). A map whose sky blocks traces
	// reads as indoors everywhere, so the curfew then never fines: the safe failure.
	private bool IsOutdoors( Player pawn )
	{
		try
		{
			var from = pawn.WorldPosition + Vector3.Up * 72f;
			var trace = Scene.Trace.Ray( from, from + Vector3.Up * 4096f ).IgnoreGameObjectHierarchy( pawn.GameObject ).WithoutTags( "player" ).Run();
			return !trace.Hit;
		}
		catch ( Exception ) { return false; }
	}
}
#endif
