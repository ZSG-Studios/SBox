using System;
using System.Collections.Generic;
using DarkRPNext;
using Sandbox;

// What the city's own code tells the activity log. Each method here implements a partial hook declared, and called
// once, in the file that owns the action. Nothing here may change the action or throw into it.

public sealed partial class GameManager
{
	private readonly Dictionary<Guid, string> loggedNames = new();
	private readonly HashSet<Guid> loggedCars = new();

	/// <summary>Character names and owned cars have no event: compare with what was last seen.</summary>
	internal void AdminLogWatch()
	{
		foreach ( var c in Connection.All )
		{
			var name = characterNames.Get( c.Id ) ?? "";
			if ( loggedNames.TryGetValue( c.Id, out var before ) && before != name )
				DrnAdminLog.Write( DrnLogCategory.Session, "character name", c, $"'{before}' -> '{name}'" );
			else if ( !loggedNames.ContainsKey( c.Id ) && name != "" )
				DrnAdminLog.Write( DrnLogCategory.Session, "character name", c, $"'{name}'" );
			if ( name != "" || loggedNames.ContainsKey( c.Id ) ) loggedNames[c.Id] = name;
		}
		var seen = new HashSet<Guid>();
		foreach ( var (car, out_) in ownedOut )
		{
			if ( !out_.Root.IsValid() ) continue;
			seen.Add( car );
			if ( loggedCars.Add( car ) )
				DrnAdminLog.Account( DrnLogCategory.Building, "vehicle out", out_.Account, 0, out_.Root.Name, out_.Root.WorldPosition );
		}
		foreach ( var car in new List<Guid>( loggedCars ) )
		{
			if ( seen.Contains( car ) ) continue;
			loggedCars.Remove( car );
			DrnAdminLog.Write( DrnLogCategory.Building, "vehicle stored or removed", null, $"car {car:N}" );
		}
	}

	/// <summary>The account whose garage car this is, 0 for any other vehicle.</summary>
	internal long LoggedCarOwner( GameObject root )
	{
		foreach ( var car in ownedOut.Values )
			if ( car.Root == root ) return car.Account;
		return 0;
	}

	partial void LogCashPickup( Connection caller, long from, int amount, Vector3 at ) =>
		DrnAdminLog.Account( DrnLogCategory.Money, "cash pickup", DrnAdminLog.IdOf( caller ), from,
			from == 0 ? $"${amount}, nobody's" : $"${amount}", at );

	partial void LogItemPickup( Connection caller, long from, string product, int quantity, Vector3 at ) =>
		DrnAdminLog.Account( DrnLogCategory.Money, "item pickup", DrnAdminLog.IdOf( caller ), from, $"{quantity} x {product}", at );

	partial void LogPropShare( Connection actor, Connection peer, string right, bool allow, GameObject prop ) =>
		DrnAdminLog.Write( DrnLogCategory.Building, allow ? "prop access granted" : "prop access revoked", actor,
			$"{right} on {prop?.Name}", peer, prop?.WorldPosition );

	private static void Refused( Connection caller, string area, object reason ) =>
		DrnAdminLog.Write( DrnLogCategory.Suspicious, "refused", caller, $"{area}: {reason}" );

	partial void LogRateLimit( Connection actor )
	{
		if ( DrnAdminLog.Current?.First( $"rate:{actor.Id}", 10 ) == true )
			DrnAdminLog.Write( DrnLogCategory.Suspicious, "rate limit", actor, "Too many requests." );
	}

	partial void LogBankResult( Connection caller, DrnBankAction action, DrnBankRefusal refusal )
	{
		if ( refusal != DrnBankRefusal.None ) Refused( caller, $"bank {action}", refusal );
	}

	partial void LogBusinessResult( Connection caller, DrnBusinessAction action, DrnBusinessRefusal refusal, string business )
	{
		if ( refusal != DrnBusinessRefusal.None ) Refused( caller, $"business {business} {action}", refusal );
		else if ( action is not (DrnBusinessAction.Overview or DrnBusinessAction.Log or DrnBusinessAction.Directory or DrnBusinessAction.BudgetLog
			or DrnBusinessAction.Services or DrnBusinessAction.Openings or DrnBusinessAction.FoundOptions or DrnBusinessAction.Contracts or DrnBusinessAction.Applications) )
			DrnAdminLog.Write( DrnLogCategory.Job, "business", caller, $"{action} {business}" );
	}

	partial void LogGovernmentResult( Connection caller, DrnGovernmentAction action, Connection target, string text, int number, DrnGovernmentRefusal refusal )
	{
		if ( refusal != DrnGovernmentRefusal.None ) Refused( caller, $"government {action}", refusal );
		else if ( action == DrnGovernmentAction.DemoteVote )
			DrnAdminLog.Write( DrnLogCategory.Police, DrnLogRules.VoteAction, caller, $"demotion: {(number == 1 ? "yes" : "no")}" );
		else DrnAdminLog.Write( DrnLogCategory.Police, "government", caller, $"{action}: {text}", target );
	}

	partial void LogGovernment( string line ) => DrnAdminLog.Write( DrnLogCategory.Police, "city record", null, line );

	partial void LogItemDrop( Connection caller, DrnItemDropRefusal code, string product, int quantity )
	{
		if ( code != DrnItemDropRefusal.None ) Refused( caller, $"item drop {product}", code );
		else DrnAdminLog.Write( DrnLogCategory.Money, "item drop", caller, $"{quantity} x {product}" );
	}

	partial void LogServiceResult( Connection caller, DrnServiceAction action, DrnServiceRefusal refusal, string detail )
	{
		if ( refusal != DrnServiceRefusal.None ) Refused( caller, $"service {action}", refusal );
		else DrnAdminLog.Write( DrnLogCategory.Job, "service", caller, $"{action} {detail}" );
	}

	partial void LogStoreResult( Connection caller, DrnStoreRefusal refusal, string productId )
	{
		if ( refusal is DrnStoreRefusal.Busy ) return;
		if ( refusal != DrnStoreRefusal.None ) Refused( caller, $"store {productId}", refusal );
		else DrnAdminLog.Write( DrnLogCategory.Money, "store staff", caller, productId ?? "" );
	}

	// Successful purchases and payments are in the journal already.
	partial void LogCommerceResult( Connection caller, bool purchase, bool completed, string message )
	{
		if ( !completed ) Refused( caller, purchase ? "purchase" : "payment", message );
	}

	partial void LogStaffMessage( Connection sender, string text ) =>
		DrnAdminLog.Write( DrnLogCategory.Staff, "staff message", sender, text );

	partial void LogPropertyPurchase( Connection caller, bool completed, PropertyMarketReason reason, string group )
	{
		if ( completed ) DrnAdminLog.Write( DrnLogCategory.Property, "bought", caller, group ?? "property" );
		else Refused( caller, "property purchase", reason );
	}

	partial void LogPropertyRelease( Connection caller, bool completed, int refund, PropertyMarketReason reason, string group )
	{
		if ( completed ) DrnAdminLog.Write( DrnLogCategory.Property, "sold", caller, $"{group} refund ${refund}" );
		else Refused( caller, "property release", reason );
	}

	partial void LogAccessChange( Connection actor, long recipient, string right, bool allow, GameObject door ) =>
		DrnAdminLog.Account( DrnLogCategory.Property, allow ? "access granted" : "access removed", DrnAdminLog.IdOf( actor ), recipient,
			$"{right} on {door?.Name}", door?.WorldPosition );

	partial void LogDoorLock( Connection caller, GameObject door, bool locked )
	{
		if ( DrnAdminLog.Current?.First( $"lock:{caller.Id}:{door?.Id}:{locked}", 5 ) == true )
			DrnAdminLog.Write( DrnLogCategory.Property, locked ? "locked" : "unlocked", caller, door?.Name ?? "door", at: door?.WorldPosition );
	}

	partial void LogParty( Connection caller, DrnPartyAction action, long player, int value, string text, DrnPartyRefusal refusal )
	{
		if ( refusal != DrnPartyRefusal.None ) { Refused( caller, $"party {action}", refusal ); return; }
		if ( action == DrnPartyAction.State ) return;
		DrnAdminLog.Account( DrnLogCategory.Property, $"party {action}".ToLowerInvariant(), DrnAdminLog.IdOf( caller ), player,
			value != 0 ? $"permissions {(DrnPartyPermission)value} {text}".Trim() : text ?? "" );
	}
}

namespace DarkRPNext
{
	internal static partial class StaffAudit
	{
		static partial void Mirror( Connection actor, string action, string target, string detail, bool ok ) =>
			DrnAdminLog.Write( DrnLogCategory.Staff, action, actor, $"{(ok ? "" : "(refused) ")}{target} {detail}".Trim() );
	}

	public static partial class DrnBuildRefusals
	{
		static partial void LogRefusal( Connection actor, DrnBuildRefusal reason ) =>
			DrnAdminLog.Write( DrnLogCategory.Suspicious, "building refused", actor, reason.ToString() );
	}

	internal static partial class DrnCommandRegistry
	{
		static partial void LogCommand( Connection caller, string name, IReadOnlyList<string> arguments ) =>
			DrnAdminLog.Write( DrnLogCategory.Command, name, caller, arguments is null ? "" : string.Join( " ", arguments ) );
	}

	public sealed partial class DrnCommsHost
	{
		static partial void LogComms( Connection caller, DrnCommsAction kind, long player, int value, string text, string subject, string body, DrnCommsRefusal refusal )
		{
			var (category, action, detail) = kind switch
			{
				DrnCommsAction.Send => (DrnLogCategory.Message, "private message", body),
				DrnCommsAction.LetterPost => (DrnLogCategory.Message, "letter posted", $"{subject}: {body}"),
				DrnCommsAction.LetterHand => (DrnLogCategory.Message, "letter handed", $"{subject}: {body}"),
				DrnCommsAction.Channel => (DrnLogCategory.Chat, $"{(DrnChannel)value} channel".ToLowerInvariant(), body),
				DrnCommsAction.BoardPost => (DrnLogCategory.Chat, "board post", $"{subject}: {body}"),
				DrnCommsAction.Block => (DrnLogCategory.Chat, "blocked", ""),
				DrnCommsAction.Unblock => (DrnLogCategory.Chat, "unblocked", ""),
				_ => (DrnLogCategory.Chat, "", "")
			};
			if ( action == "" ) return;
			if ( refusal != DrnCommsRefusal.None ) detail = $"(refused: {refusal}) {detail}";
			DrnAdminLog.Account( category, action, DrnAdminLog.IdOf( caller ), player, detail );
		}

		static partial void LogLetter( Connection sender, long to, string subject, string body, DrnCommsRefusal refusal ) =>
			DrnAdminLog.Account( DrnLogCategory.Message, "postcard", DrnAdminLog.IdOf( sender ), to,
				$"{(refusal == DrnCommsRefusal.None ? "" : $"(refused: {refusal}) ")}{subject}: {body}" );

		static partial void LogEvent( string title, string body ) =>
			DrnAdminLog.Write( DrnLogCategory.Chat, "city notice", null, $"{title}: {body}" );
	}

	public sealed partial class DrnBuildLifetime
	{
		partial void LogGrab( IPhysgunEvent.GrabEvent e )
		{
			if ( e.Grabber is null || GameObject.GetComponent<Ownable>()?.Owner is not { } owner || owner == e.Grabber ) return;
			if ( DrnAdminLog.Current?.First( $"grab:{e.Grabber.Id}:{GameObject.Id}", 10 ) == true )
				DrnAdminLog.Write( DrnLogCategory.Building, e.Cancelled ? "physgun refused" : "physgun pickup", e.Grabber,
					$"{GameObject.Name}", owner, GameObject.WorldPosition );
		}
	}

	internal sealed partial class DowntownDoor
	{
		partial void LogKeys( Connection caller, bool locked ) =>
			DrnAdminLog.Write( DrnLogCategory.Property, locked ? "locked" : "unlocked", caller, GameObject.Name, at: GameObject.WorldPosition );

		partial void LogKeypad( Connection caller, string action ) =>
			DrnAdminLog.Write( DrnLogCategory.Property, action == "pin" ? "keypad opened lock" : $"door {action}", caller, GameObject.Name, at: GameObject.WorldPosition );
	}

	internal sealed partial class DowntownGlass
	{
		partial void LogBroken( in DamageInfo damage ) =>
			DrnAdminLog.Write( DrnLogCategory.Property, "window broken",
				damage.Attacker?.Root.GetComponent<Player>()?.Network.Owner, GameObject.Name, at: WorldPosition );
	}
}
