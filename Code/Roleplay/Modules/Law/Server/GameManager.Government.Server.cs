#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;
using DarkRPNext.Api;

// City government on the dedicated host: the Mayor's announcements, emergencies, laws and polls; permits; police fines
// and arrests; automatic Mayor elections. Every request is checked here from Rpc.Caller. Custody itself lives in
// Modules/Custody (GameManager.CustodyActions.Server.cs); the budget lives in Business (Rp.CityOffice is the link).
public sealed partial class GameManager
{
	private readonly GovernmentConfig governmentConfig = new();
	private bool governmentConfigTried;
	private PermitBook permitBook;
	private double nextPermitPrune;

	private (DrnEmergencyKind Kind, string Reason, double EndsAt, long DeclaredBy, string DeclaredByName, Guid Id)? emergency;
	private double emergencyEndedAt = double.NegativeInfinity;
	private readonly List<DrnCityAnnouncement> cityAnnouncements = new();
	private double lastAnnouncement = double.NegativeInfinity;
	private double lastMayorLawChange = double.NegativeInfinity;
	private readonly Dictionary<long, double> lastFineBy = new();
	private readonly Dictionary<long, double> lastArrestBy = new();
	private double noMayorSince = double.NaN;
	private double lastAutoElection = double.NegativeInfinity;

	private const int AnnouncementRows = 8;
	private bool budgetObserved;

	internal GovernmentPolicy GovernmentRules => governmentConfig.Current;

	private static long GovernmentUnix => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	private bool GovernmentHostReady() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu && OwnsActiveScene();

	private void EnsureGovernment()
	{
		if ( !budgetObserved )
		{
			budgetObserved = true;
			Businesses.BudgetChanged += AnnounceBudgetChange;
		}
		if ( !governmentConfigTried )
		{
			governmentConfigTried = true;
			if ( !governmentConfig.TryReload( out var error ) ) Log.Warning( error );
		}
		if ( permitBook is not null ) return;
		var data = FileSystem.Data;
		var book = new PermitBook(
			// Runtime data lives in drn_government (ruling R-55). The old darkrp/government file is read once while the new
			// one does not exist; the first save writes the new file and the old one is left alone.
			() => data.FileExists( PermitBook.Path ) ? data.ReadAllText( PermitBook.Path )
				: data.FileExists( PermitBook.LegacyPath ) ? data.ReadAllText( PermitBook.LegacyPath ) : null,
			text =>
			{
				if ( !data.DirectoryExists( "drn_government" ) ) data.CreateDirectory( "drn_government" );
				data.WriteAllText( PermitBook.Path, text );
			} );
		try { book.Load(); }
		catch ( Exception e ) { Log.Warning( $"[drn.government] Permits unreadable, starting empty in memory: {e.Message}" ); }
		permitBook = book;
	}

	[ConCmd( "rp_government_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload darkrp/government.json." )]
	public static void ReloadGovernmentPolicy( Connection caller )
	{
		if ( !Application.IsDedicatedServer || caller?.IsHost != true || Current is not { } manager ) return;
		manager.governmentConfigTried = true;
		if ( !manager.governmentConfig.TryReload( out var error ) ) { Log.Warning( error ); return; }
		Log.Info( "[drn.government] Government settings loaded." );
	}

	// ------------------------------------------------------------------ office and duty

	private Connection[] CitizensOnline() => Connection.All.Where( c => c.IsActive && ProfileReady( c ) ).ToArray();

	private bool IsMayorNow( Connection actor ) => Rp.CityOffice.IsMayor( actor );

	private static bool OnDutyInType( Connection actor, string type ) =>
		actor is not null && !string.IsNullOrEmpty( type ) && Businesses.OfType( type ).Any( id => Businesses.IsOnDuty( actor, id ) );

	private static bool AnyOnDutyInType( string type ) =>
		!string.IsNullOrEmpty( type ) && Businesses.OfType( type ).Any( id => Businesses.OnDutyCount( id ) > 0 );

	/// <summary>Police on duty in any business of the police type.</summary>
	internal bool IsPoliceOnDuty( Connection actor ) => OnDutyInType( actor, governmentConfig.Current.PoliceType );

	private string IssuerType( PermitTemplate permit ) =>
		permit.Issuer == "police" ? governmentConfig.Current.PoliceType : governmentConfig.Current.CityHallType;

	private bool CanIssue( Connection actor, PermitTemplate permit ) =>
		IsMayorNow( actor ) || OnDutyInType( actor, IssuerType( permit ) );

	private bool SelfServiceOpen( PermitTemplate permit ) => permit.SelfService && !AnyOnDutyInType( IssuerType( permit ) );

	/// <summary>True when <paramref name="account"/> holds <paramref name="permit"/> now (Rp.Government.HasPermit).</summary>
	internal bool HasPermit( long account, string permit )
	{
		if ( !GovernmentHostReady() ) return false;
		EnsureGovernment();
		return permitBook.Has( account, permit, GovernmentUnix );
	}

	internal DrnEmergencyKind EmergencyNow => emergency?.Kind ?? DrnEmergencyKind.None;

	// ------------------------------------------------------------------ status

	private DrnGovernmentStatus BuildGovernmentStatus( Connection caller )
	{
		var rules = governmentConfig.Current;
		var now = RealTime.NowDouble;
		var unix = GovernmentUnix;
		Rp.CityOffice.TryGetMayor( Scene, out var mayor );
		var e = emergency;
		var custody = ReadCustody( caller );
		var isMayor = IsMayorNow( caller );
		var isPolice = IsPoliceOnDuty( caller );
		var permits = rules.Enabled ? rules.Permits.Select( p =>
		{
			var expires = permitBook.ExpiresAt( caller.SteamId.Value, p.Id, unix );
			return new DrnPermitRow( p.Id, p.Name, p.Issuer, p.Fee, p.Minutes, expires.HasValue, expires ?? 0, SelfServiceOpen( p ) );
		} ).ToArray() : Array.Empty<DrnPermitRow>();
		return new DrnGovernmentStatus(
			mayor?.Account ?? 0, mayor?.Name ?? "", mayor?.TermSecondsLeft ?? 0,
			e?.Kind ?? DrnEmergencyKind.None, e?.Reason ?? "", e is { } x ? (int)Math.Max( 0, Math.Ceiling( x.EndsAt - now ) ) : 0,
			custody.Seconds, custody.Reason,
			isMayor, isPolice, rules.Enabled && (isMayor || rules.Permits.Any( p => CanIssue( caller, p ) )), rules.FineMin, rules.FineMax,
			permits, cityAnnouncements.ToArray(), WarrantRows(), DemotionFor( caller ), e?.Id ?? Guid.Empty );
	}

	private void SendGovernmentStatus( Connection caller, Guid request )
	{
		if ( request == Guid.Empty || !GovernmentHostReady() || !ProfileReady( caller ) || !caller.IsActive ) return;
		var session = sessions[caller.Id];
		var time = Time.NowDouble;
		if ( !double.IsFinite( time ) || time < session.NextRequest ) return;
		session.NextRequest = time + 0.25;
		EnsureGovernment();
		var packed = DrnGovernmentWire.Pack( BuildGovernmentStatus( caller ) );
		using ( Rpc.FilterInclude( caller ) ) ReceiveGovernmentStatus( caller.Id, request, packed );
	}

	/// <summary>
	/// Unsolicited status for one player (arrest, release, expiry, emergency), with a fresh request id. Clients accept
	/// any id on GovernmentStatusReply, so a screen that shows status can react without polling.
	/// </summary>
	private void PushGovernmentStatus( Connection target )
	{
		if ( target is null || !GovernmentHostReady() || !ProfileReady( target ) || !target.IsActive ) return;
		EnsureGovernment();
		var packed = DrnGovernmentWire.Pack( BuildGovernmentStatus( target ) );
		using ( Rpc.FilterInclude( target ) ) ReceiveGovernmentStatus( target.Id, Guid.NewGuid(), packed );
	}

	// The Mayor's pick lists: approved templates not active now, and approved advisory proposals. Empty for anyone else.
	private void SendMayorChoices( Connection caller, Guid request )
	{
		if ( request == Guid.Empty || !GovernmentHostReady() || !ProfileReady( caller ) || !caller.IsActive ) return;
		var session = sessions[caller.Id];
		var time = Time.NowDouble;
		if ( !double.IsFinite( time ) || time < session.NextRequest ) return;
		session.NextRequest = time + 0.25;
		EnsureGovernment();
		var laws = new List<DrnMayorChoice>();
		var polls = new List<DrnMayorChoice>();
		if ( governmentConfig.Current.Enabled && IsMayorNow( caller ) )
		{
			var settings = RpConfig.Current;
			if ( settings is not null && settings.Enabled( "Characters" ) && settings.Enabled( "Law" )
				&& lawLimits.TryReload( out _ ) && TryApprovedLawTemplates( out var templates, out _ ) )
				laws.AddRange( templates.Where( t => lawLimits.Current.IsValidText( t.SuggestedText )
						&& !activeLaws.Any( a => a.Id == t.Id || a.SuggestedText == t.SuggestedText ) )
					.Take( 64 ).Select( t => new DrnMayorChoice( t.Id, t.SuggestedText ) ) );
			var approvals = new ProposalApprovals();
			if ( VotingEnabled() && CivicProposalCatalog.TryDiscover( out var items, out _ )
				&& approvals.TryReload( items.Select( item => (item.Id, item.Question, item.Labels) ), out _ ) )
				polls.AddRange( items.Where( item => approvals.IsAllowed( item.Id, item.Question, item.Labels ) )
					.Take( 64 ).Select( item => new DrnMayorChoice( item.Id, item.Question ) ) );
		}
		var packed = DrnMayorChoiceWire.Pack( laws, polls );
		using ( Rpc.FilterInclude( caller ) ) ReceiveMayorChoices( caller.Id, request, packed );
	}

	private void PushGovernmentStatusToAll()
	{
		foreach ( var citizen in CitizensOnline() ) PushGovernmentStatus( citizen );
	}

	// ------------------------------------------------------------------ actions

	private void HandleGovernmentAction( Connection caller, byte action, Guid targetId, string text, int number, int amount, Guid request )
	{
		if ( request == Guid.Empty || !GovernmentHostReady() || !ProfileReady( caller ) || !caller.IsActive ) return;
		var session = sessions[caller.Id];
		var time = Time.NowDouble;
		if ( !double.IsFinite( time ) || time < session.NextRequest ) return;
		session.NextRequest = time + 0.25;
		EnsureGovernment();

		text ??= "";
		var name = "";
		var cut = text.IndexOf( GovernmentNameSeparator );
		if ( cut >= 0 ) { name = text[..cut]; text = text[(cut + 1)..]; }
		text = text.Trim();

		if ( action == 0 )
		{
			// rp_gov: the status as chat lines.
			foreach ( var line in GovernmentStatusLines( BuildGovernmentStatus( caller ) ) ) Reply( caller, line );
			return;
		}
		if ( !Enum.IsDefined( typeof( DrnGovernmentAction ), action ) ) return;
		var kind = (DrnGovernmentAction)action;

		DrnGovernmentRefusal refusal;
		string message = null;
		if ( !governmentConfig.Current.Enabled ) refusal = DrnGovernmentRefusal.Disabled;
		else
		{
			var target = kind == DrnGovernmentAction.EndEmergency ? null
				: targetId != Guid.Empty ? Connection.Find( targetId ) : name != "" ? FindCitizen( name ) : null;
			if ( target is not null && !ProfileReady( target ) ) target = null;
			try { refusal = RunGovernmentAction( caller, kind, target, text, number, amount, targetId, out message ); }
			catch ( Exception e )
			{
				Log.Warning( $"[drn.government] {kind} failed: {e.Message}" );
				refusal = DrnGovernmentRefusal.Unavailable;
			}
		}
		message ??= DrnGovernmentText.Reason( refusal );
		if ( !ProfileReady( caller ) ) return;
		using ( Rpc.FilterInclude( caller ) )
			ReceiveGovernmentResult( caller.Id, request, action, (byte)refusal, DrnGovernmentWire.Clean( message, 256 ) );
	}

	private Connection FindCitizen( string name )
	{
		var people = CitizensOnline();
		var exact = people.Where( c => string.Equals( c.DisplayName, name, StringComparison.OrdinalIgnoreCase ) ).ToArray();
		if ( exact.Length == 1 ) return exact[0];
		var prefix = people.Where( c => c.DisplayName?.StartsWith( name, StringComparison.OrdinalIgnoreCase ) == true ).ToArray();
		return prefix.Length == 1 ? prefix[0] : null;
	}

	private DrnGovernmentRefusal RunGovernmentAction( Connection caller, DrnGovernmentAction action, Connection target, string text,
		int number, int amount, Guid targetId, out string message )
	{
		message = null;
		var rules = governmentConfig.Current;
		var now = RealTime.NowDouble;
		switch ( action )
		{
			case DrnGovernmentAction.Announce:
			{
				if ( !IsMayorNow( caller ) ) return DrnGovernmentRefusal.NotMayor;
				if ( !PolicyValidation.Plain( text, 3, rules.AnnounceMaxLength ) ) return DrnGovernmentRefusal.InvalidInput;
				if ( now - lastAnnouncement < rules.AnnounceCooldownSeconds ) return DrnGovernmentRefusal.Cooldown;
				lastAnnouncement = now;
				AddAnnouncement( $"Mayor {caller.DisplayName}", text );
				Notify( $"City Hall · Mayor {caller.DisplayName}: {text}" );
				CivicEvent( "campaign", $"Mayor {caller.DisplayName}", text );
				CityAlert( $"Mayor {caller.DisplayName}", text );
				message = "Announcement made.";
				return DrnGovernmentRefusal.None;
			}
			case DrnGovernmentAction.DeclareEmergency:
			{
				if ( !IsMayorNow( caller ) ) return DrnGovernmentRefusal.NotMayor;
				if ( number is < 1 or > 3 || amount < 1 || amount > rules.EmergencyMaxMinutes
					|| !PolicyValidation.Plain( text, 3, 120 ) ) return DrnGovernmentRefusal.InvalidInput;
				if ( emergency is not null ) return DrnGovernmentRefusal.AlreadyActive;
				if ( now - emergencyEndedAt < rules.EmergencyCooldownSeconds ) return DrnGovernmentRefusal.Cooldown;
				var emergencyKind = (DrnEmergencyKind)number;
				emergency = (emergencyKind, text, now + amount * 60.0, caller.SteamId.Value, caller.DisplayName, Guid.NewGuid());
				var line = $"{DrnGovernmentText.Emergency( emergencyKind )} declared by Mayor {caller.DisplayName} for {amount} min: {text}";
				AddAnnouncement( "City Hall", line );
				Notify( $"EMERGENCY · {line}" );
				CivicEvent( "warning", $"{DrnGovernmentText.Emergency( emergencyKind )} declared", line );
				PushGovernmentStatusToAll();
				message = $"{DrnGovernmentText.Emergency( emergencyKind )} declared.";
				return DrnGovernmentRefusal.None;
			}
			case DrnGovernmentAction.EndEmergency:
			{
				if ( !IsMayorNow( caller ) ) return DrnGovernmentRefusal.NotMayor;
				if ( emergency is not { } active || now >= active.EndsAt ) return DrnGovernmentRefusal.NotActive;
				if ( targetId == Guid.Empty || targetId != active.Id )
				{
					message = "The emergency changed. Review the current declaration.";
					return DrnGovernmentRefusal.InvalidInput;
				}
				EndEmergencyNow( $"ended by Mayor {caller.DisplayName}" );
				message = "Emergency ended.";
				return DrnGovernmentRefusal.None;
			}
			case DrnGovernmentAction.IssuePermit:
			case DrnGovernmentAction.RevokePermit:
			{
				if ( rules.Permit( text ) is not { } permit ) return DrnGovernmentRefusal.UnknownPermit;
				if ( !CanIssue( caller, permit ) ) return DrnGovernmentRefusal.NotAuthorized;
				if ( target is null ) return DrnGovernmentRefusal.NotOnline;
				var unix = GovernmentUnix;
				var account = target.SteamId.Value;
				if ( action == DrnGovernmentAction.IssuePermit )
				{
					if ( amount != permit.Fee || number != permit.Minutes )
					{
						message = "Permit terms changed. Review the fee and duration again.";
						return DrnGovernmentRefusal.InvalidInput;
					}
					if ( permitBook.Has( account, permit.Id, unix ) ) return DrnGovernmentRefusal.AlreadyHeld;
					if ( permit.Fee > 0 && target != caller )
					{
						// The holder pays the fee to the city treasury; the issuer never chooses the amount.
						var paid = ChargeCity( target, permit.Fee, caller.SteamId.Value, out message );
						if ( paid != DrnGovernmentRefusal.None ) return paid;
					}
					if ( !permitBook.Grant( account, permit.Id, permit.Minutes, caller.SteamId.Value, unix ) ) return DrnGovernmentRefusal.Unavailable;
					Reply( target, $"{caller.DisplayName} issued you a {permit.Name}{Validity( permit )}." );
					Log.Info( $"[drn.government] {permit.Id} issued to {account} by {caller.SteamId.Value}" );
					message = $"{permit.Name} issued to {target.DisplayName}.";
				}
				else
				{
					if ( !permitBook.Revoke( account, permit.Id, unix ) ) return DrnGovernmentRefusal.NotHeld;
					Reply( target, $"{caller.DisplayName} revoked your {permit.Name}." );
					Log.Info( $"[drn.government] {permit.Id} revoked from {account} by {caller.SteamId.Value}" );
					message = $"{permit.Name} revoked from {target.DisplayName}.";
				}
				return DrnGovernmentRefusal.None;
			}
			case DrnGovernmentAction.ApplyPermit:
			{
				if ( rules.Permit( text ) is not { } permit ) return DrnGovernmentRefusal.UnknownPermit;
				if ( !permit.SelfService ) return DrnGovernmentRefusal.NotAuthorized;
				if ( !SelfServiceOpen( permit ) ) return DrnGovernmentRefusal.IssuerOnDuty;
				var unix = GovernmentUnix;
				if ( amount != permit.Fee || number != permit.Minutes )
				{
					message = "Permit terms changed. Review the fee and duration again.";
					return DrnGovernmentRefusal.InvalidInput;
				}
				if ( permitBook.Has( caller.SteamId.Value, permit.Id, unix ) ) return DrnGovernmentRefusal.AlreadyHeld;
				if ( permit.Fee > 0 )
				{
					var paid = ChargeCity( caller, permit.Fee, 0, out message );
					if ( paid != DrnGovernmentRefusal.None ) return paid;
				}
				if ( !permitBook.Grant( caller.SteamId.Value, permit.Id, permit.Minutes, 0, unix ) ) return DrnGovernmentRefusal.Unavailable;
				message = $"You now hold a {permit.Name}{Validity( permit )}.";
				return DrnGovernmentRefusal.None;
			}
			case DrnGovernmentAction.Fine:
			{
				if ( !IsPoliceOnDuty( caller ) ) return DrnGovernmentRefusal.NotAuthorized;
				if ( target is null ) return DrnGovernmentRefusal.NotOnline;
				if ( target == caller ) return DrnGovernmentRefusal.Self;
				if ( amount < rules.FineMin || amount > rules.FineMax ) return DrnGovernmentRefusal.InvalidInput;
				var lawCited = activeLaws.Any( l => l.Id == text );
				if ( rules.FineNeedsLaw ? !lawCited : !PolicyValidation.Plain( text, 3, 120 ) ) return DrnGovernmentRefusal.InvalidInput;
				if ( !WithinActionRange( caller, target ) ) return DrnGovernmentRefusal.TooFar;
				if ( lastFineBy.TryGetValue( caller.SteamId.Value, out var last ) && now - last < rules.FineCooldownSeconds )
					return DrnGovernmentRefusal.Cooldown;
				var paid = ChargeCity( target, amount, caller.SteamId.Value, out message );
				if ( paid != DrnGovernmentRefusal.None ) return paid;
				lastFineBy[caller.SteamId.Value] = now;
				Reply( target, $"Officer {caller.DisplayName} fined you ${amount}: {text}. Paid from your bank to the city." );
				Log.Info( $"[drn.government] fine ${amount} on {target.SteamId.Value} by {caller.SteamId.Value}: {text}" );
				message = $"Fined {target.DisplayName} ${amount}.";
				return DrnGovernmentRefusal.None;
			}
			case DrnGovernmentAction.Arrest:
			{
				var police = IsPoliceOnDuty( caller );
				if ( !police && !Rp.Server.HasStaffCapability( caller, "drn.custody.detain" ) ) return DrnGovernmentRefusal.NotAuthorized;
				if ( target is null ) return DrnGovernmentRefusal.NotOnline;
				if ( target == caller ) return DrnGovernmentRefusal.Self;
				if ( !PolicyValidation.Plain( text, 3, 120 ) ) return DrnGovernmentRefusal.InvalidInput;
				if ( police && !WithinActionRange( caller, target ) ) return DrnGovernmentRefusal.TooFar;
				if ( lastArrestBy.TryGetValue( caller.SteamId.Value, out var last ) && now - last < rules.ArrestCooldownSeconds )
					return DrnGovernmentRefusal.Cooldown;
				var result = TryDetainPlayer( caller, target, text, out var seconds );
				if ( result != DrnGovernmentRefusal.None ) return result;
				lastArrestBy[caller.SteamId.Value] = now;
				ClearWarrant( target.SteamId.Value, $"arrested by {caller.SteamId.Value} ({caller.DisplayName})" );
				AuditGovernment( $"arrest {target.SteamId.Value} ({target.DisplayName}) by {caller.SteamId.Value} ({caller.DisplayName}) for {seconds}s: {text}" );
				// Police challenges (Activities): only arrests made as police on duty, not staff holds.
				if ( police ) DrnActivitiesHost.Record( caller, DrnActivityMetrics.Arrest );
				Reply( target, $"You were taken into custody by {caller.DisplayName} for {seconds}s: {text}." );
				Log.Info( $"[drn.government] arrest {target.SteamId.Value} by {caller.SteamId.Value} for {seconds}s: {text}" );
				message = $"{target.DisplayName} is in custody for {seconds}s.";
				return DrnGovernmentRefusal.None;
			}
			case DrnGovernmentAction.Release:
			{
				if ( !IsPoliceOnDuty( caller ) && !Rp.Server.HasStaffCapability( caller, "drn.custody.release" ) ) return DrnGovernmentRefusal.NotAuthorized;
				if ( target is null ) return DrnGovernmentRefusal.NotOnline;
				var result = TryReleasePlayer( caller, target );
				if ( result != DrnGovernmentRefusal.None ) return result;
				Reply( target, $"{caller.DisplayName} released you from custody." );
				message = $"{target.DisplayName} released.";
				return DrnGovernmentRefusal.None;
			}
			case DrnGovernmentAction.Demote:
				return StartDemotion( caller, target, text, now, out message );
			case DrnGovernmentAction.DemoteVote:
				return CastDemotionBallot( caller, number, out message );
			case DrnGovernmentAction.Stun:
				return StunPlayer( caller, target, now, out message );
			case DrnGovernmentAction.IssueWarrant:
				return IssueWarrant( caller, target, text, amount, out message );
			case DrnGovernmentAction.RevokeWarrant:
				return RevokeWarrant( caller, target, text, out message );
			case DrnGovernmentAction.EnactLaw:
			case DrnGovernmentAction.RepealLaw:
				return MayorLawChange( caller, action == DrnGovernmentAction.EnactLaw, text, now, out message );
			case DrnGovernmentAction.OpenPoll:
			{
				if ( !IsMayorNow( caller ) ) return DrnGovernmentRefusal.NotMayor;
				if ( !VotingEnabled() ) return DrnGovernmentRefusal.Disabled;
				AdvancePoll();
				if ( poll is not null || electionReserved ) return DrnGovernmentRefusal.Busy;
				var error = StartPoll( text );
				if ( error is not null ) { message = error; return DrnGovernmentRefusal.InvalidInput; }
				message = "Poll opened.";
				return DrnGovernmentRefusal.None;
			}
		}
		return DrnGovernmentRefusal.InvalidInput;
	}

	private static string Validity( PermitTemplate permit ) => permit.Minutes > 0 ? $" for {permit.Minutes} min" : "";

	// A fine or fee from the payer's bank to the city treasury, journaled by Business.
	private DrnGovernmentRefusal ChargeCity( Connection payer, int amount, long issuer, out string message )
	{
		message = null;
		var result = Businesses.PayFine( payer, amount, issuer, Guid.NewGuid() );
		if ( result == DrnBusinessRefusal.None ) return DrnGovernmentRefusal.None;
		message = DrnBusinessText.Reason( result );
		return result switch
		{
			DrnBusinessRefusal.NotEnoughMoney or DrnBusinessRefusal.NotEnoughFunds => DrnGovernmentRefusal.NotEnoughMoney,
			DrnBusinessRefusal.NotOnline => DrnGovernmentRefusal.NotOnline,
			DrnBusinessRefusal.InvalidAmount => DrnGovernmentRefusal.InvalidInput,
			_ => DrnGovernmentRefusal.Unavailable,
		};
	}

	private bool WithinActionRange( Connection actor, Connection target )
	{
		var a = FindLivePlayer( actor );
		var b = FindLivePlayer( target );
		if ( !a.IsValid() || !b.IsValid() || a.Health <= 0 || b.Health <= 0 ) return false;
		var distance = a.WorldPosition.Distance( b.WorldPosition );
		return float.IsFinite( distance ) && distance <= governmentConfig.Current.ActionRange;
	}

	private DrnGovernmentRefusal MayorLawChange( Connection caller, bool enact, string id, double now, out string message )
	{
		message = null;
		if ( !IsMayorNow( caller ) ) return DrnGovernmentRefusal.NotMayor;
		if ( RpConfig.Current is not { } settings || !settings.Enabled( "Characters" ) || !settings.Enabled( "Law" ) ) return DrnGovernmentRefusal.Disabled;
		if ( now - lastMayorLawChange < governmentConfig.Current.MayorLawCooldownSeconds ) return DrnGovernmentRefusal.Cooldown;
		if ( !enact )
		{
			var active = activeLaws.FirstOrDefault( l => l.Id == id );
			if ( active is null ) return DrnGovernmentRefusal.NotActive;
			activeLaws.Remove( active );
			lastMayorLawChange = now;
			AddAnnouncement( "City Hall", $"Law repealed by Mayor {caller.DisplayName}: {active.Id}" );
			Notify( $"Law repealed by Mayor {caller.DisplayName}: {active.Id}." );
			CivicEvent( "gavel", "Law repealed", $"{active.Id}: {active.SuggestedText}" );
			CityAlert( "Law repealed", $"{active.Id}: {active.SuggestedText}" );
			message = "Law repealed.";
			return DrnGovernmentRefusal.None;
		}
		if ( !lawLimits.TryReload( out var error ) || !TryApprovedLawTemplates( out var templates, out error ) )
		{
			message = $"Laws unavailable. {error}";
			return DrnGovernmentRefusal.Unavailable;
		}
		var law = templates.FirstOrDefault( item => item.Id == id );
		var limits = lawLimits.Current;
		if ( law is null || !limits.IsValidText( law.SuggestedText ) ) { message = "That law is not an approved template."; return DrnGovernmentRefusal.InvalidInput; }
		if ( activeLaws.Any( item => item.Id == id || item.SuggestedText == law.SuggestedText ) ) return DrnGovernmentRefusal.AlreadyActive;
		if ( !limits.HasRoom( activeLaws.Count ) ) { message = "The active law limit is reached. Repeal one first."; return DrnGovernmentRefusal.InvalidInput; }
		if ( lastEnactment is double last && !limits.CooldownElapsed( now - last ) ) return DrnGovernmentRefusal.Cooldown;
		activeLaws.Add( law );
		lastEnactment = now;
		lastMayorLawChange = now;
		AddAnnouncement( "City Hall", $"Law enacted by Mayor {caller.DisplayName}: {law.Id}" );
		Notify( $"Law enacted by Mayor {caller.DisplayName}: {law.Id}. Enter rp_laws {activeLaws.Count} to read it." );
		CivicEvent( "gavel", "New law", $"{law.Id}: {law.SuggestedText}" );
		CityAlert( "New law", $"{law.Id}: {law.SuggestedText}" );
		message = "Law enacted.";
		return DrnGovernmentRefusal.None;
	}

	partial void LawChanged( string title, string body )
	{
		CivicEvent( "gavel", title, body );
		CityAlert( title, body );
	}

	/// <summary>A HUD banner for every ready player (Server APIs' job notices, kind Alert). Never throws.</summary>
	internal void CityAlert( string title, string text )
	{
		try { SendJobAlert( "", title, text ); }
		catch ( Exception e ) { Log.Warning( $"[drn.government] City alert failed: {e.Message}" ); }
	}

	/// <summary>A HUD banner for one player (Server APIs' job notices, kind Alert). Never throws.</summary>
	internal void PlayerAlert( Connection to, string title, string text )
	{
		try { if ( to is not null ) SendPlayerAlert( to, title, text ); }
		catch ( Exception e ) { Log.Warning( $"[drn.government] Alert failed: {e.Message}" ); }
	}

	/// <summary>A saved city event message (Communication's Events tab and a toast) for every ready player. Never throws.</summary>
	internal void CivicEvent( string icon, string title, string body )
	{
		try { DrnCommsHost.PostEvent( icon, title, body ); }
		catch ( Exception e ) { Log.Warning( $"[drn.government] Event message failed: {e.Message}" ); }
	}

	private void AddAnnouncement( string author, string text )
	{
		cityAnnouncements.Insert( 0, new DrnCityAnnouncement( GovernmentUnix, DrnGovernmentWire.Clean( author, 64 ), DrnGovernmentWire.Clean( text, 240 ) ) );
		if ( cityAnnouncements.Count > AnnouncementRows ) cityAnnouncements.RemoveRange( AnnouncementRows, cityAnnouncements.Count - AnnouncementRows );
	}

	// Business raises this on a Mayor's budget edit and on a reset to the default; the public line is ours.
	private void AnnounceBudgetChange( DrnCityBudgetChange change )
	{
		if ( Current != this || !GovernmentHostReady() ) { Businesses.BudgetChanged -= AnnounceBudgetChange; return; }
		var parts = new List<string>();
		if ( change.TaxBefore != change.TaxAfter ) parts.Add( $"sales tax {change.TaxBefore}% → {change.TaxAfter}%" );
		foreach ( var line in change.Lines ?? Array.Empty<DrnCityBudgetLineChange>() )
			if ( line.Before != line.After ) parts.Add( $"{line.Name} ${line.Before} → ${line.After} per pay" );
		var detail = parts.Count == 0 ? "no amounts changed" : string.Join( ", ", parts.Take( 6 ) ) + (parts.Count > 6 ? $" and {parts.Count - 6} more" : "");
		var text = change.IsDefault
			? $"No Mayor in office: the default city budget applies again ({detail})."
			: $"Mayor {(string.IsNullOrEmpty( change.MayorName ) ? "" : change.MayorName + " ")}changed the city budget: {detail}.";
		AddAnnouncement( "City Hall", text );
		Notify( $"City budget · {text}" );
		CivicEvent( "account_balance", "City budget", text );
	}

	private void EndEmergencyNow( string why )
	{
		if ( emergency is not { } e ) return;
		emergency = null;
		emergencyEndedAt = RealTime.NowDouble;
		var line = $"{DrnGovernmentText.Emergency( e.Kind )} {why}.";
		AddAnnouncement( "City Hall", line );
		Notify( $"EMERGENCY OVER · {line}" );
		CivicEvent( "verified", "Emergency over", line );
		PushGovernmentStatusToAll();
	}

	private static IEnumerable<string> GovernmentStatusLines( DrnGovernmentStatus s )
	{
		yield return s.Mayor != 0 ? $"Mayor: {(s.MayorName == "" ? "offline" : s.MayorName)}, {s.TermSecondsLeft}s left in term." : "No Mayor in office. The default city budget applies.";
		if ( s.Emergency != DrnEmergencyKind.None )
			yield return $"Emergency: {DrnGovernmentText.Emergency( s.Emergency )}, {s.EmergencySecondsLeft}s left. ID {s.EmergencyId}. {s.EmergencyReason}";
		if ( s.CustodySecondsLeft > 0 ) yield return $"You are in custody for {s.CustodySecondsLeft}s more: {s.CustodyReason}";
		var held = s.Permits.Where( p => p.Held ).Select( p => p.Name ).ToArray();
		foreach ( var p in s.Permits ) yield return $"Permit {p.Id} · fee ${p.Fee}, minutes {p.Minutes} (0 = permanent)";
		yield return held.Length == 0 ? "You hold no permits." : $"Your permits: {string.Join( ", ", held )}.";
	}

	// ------------------------------------------------------------------ tick (DrnGovernmentSystem)

	internal void AdvanceGovernment()
	{
		if ( !GovernmentHostReady() ) return;
		EnsureGovernment();
		var rules = governmentConfig.Current;
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) ) return;

		if ( emergency is { } e )
		{
			if ( !rules.Enabled ) EndEmergencyNow( "ended: government is turned off" );
			else if ( now >= e.EndsAt ) EndEmergencyNow( "has ended" );
			else if ( rules.EmergencyEndsWithMayor && CityHead != e.DeclaredBy ) EndEmergencyNow( "ended with the Mayor's term" );
		}

		if ( now >= nextPermitPrune )
		{
			nextPermitPrune = now + 60;
			permitBook.Prune( GovernmentUnix );
			PruneWarrants();
		}

		AdvanceAutoElection( rules, now );
		AdvanceCurfew( now );
		AdvanceDemotion( now );
		AdvanceCustodyHold();
	}

	private void AdvanceAutoElection( GovernmentPolicy rules, double now )
	{
		if ( CityHead != 0 || electionReserved || poll is not null ) { noMayorSince = double.NaN; return; }
		if ( double.IsNaN( noMayorSince ) ) noMayorSince = now;
		if ( !rules.AutoElection || !VotingEnabled() || !electionConfig.Current.Enabled ) return;
		var since = Math.Max( noMayorSince, lastAutoElection );
		if ( now - since < rules.AutoElectionDelaySeconds ) return;
		if ( CitizensOnline().Length < electionConfig.Current.MinimumElectorate ) return;
		lastAutoElection = now;
		BeginElection();
	}
}

namespace DarkRPNext
{
	/// <summary>Drives city government on the dedicated host twice a second. Our own system, so Core needs no hook.</summary>
	internal sealed class DrnGovernmentSystem : GameObjectSystem
	{
		private double next;

		public DrnGovernmentSystem( Scene scene ) : base( scene )
		{
			if ( !Application.IsDedicatedServer ) return;
			Listen( Stage.StartUpdate, 6, () =>
			{
				var now = RealTime.NowDouble;
				if ( now < next ) return;
				next = now + 0.5;
				if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.AdvanceGovernment();
			}, "City government" );
		}
	}
}
#endif
