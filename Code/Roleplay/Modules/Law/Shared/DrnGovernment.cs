using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// City government (UI-Plan §26, Business-Plan §3-4): the Mayor's powers, permits, emergency states, police fines and
// custody, plus the read model for the City page and the civic UI. Host: Modules/Law/Server/GameManager.Government.Server.cs.

/// <summary>A city-wide emergency the Mayor can declare. None means normal city life.</summary>
public enum DrnEmergencyKind : byte { None = 0, Lockdown = 1, Curfew = 2, Disaster = 3 }

/// <summary>A government request, sent through <c>GameManager.RequestGovernmentAction</c>.</summary>
public enum DrnGovernmentAction : byte
{
	/// <summary>Mayor: a public City Hall announcement. Text = the announcement.</summary>
	Announce = 1,
	/// <summary>Mayor: declare an emergency. Number = kind, Amount = minutes, Text = reason.</summary>
	DeclareEmergency = 2,
	/// <summary>Mayor: end the reviewed emergency early. Target = EmergencyId.</summary>
	EndEmergency = 3,
	/// <summary>Mayor, City Hall staff on duty (or police for police-issued permits): grant Text permit to Target. Number = reviewed minutes, Amount = reviewed fee.</summary>
	IssuePermit = 4,
	/// <summary>As IssuePermit: revoke Text permit from Target.</summary>
	RevokePermit = 5,
	/// <summary>Any player: buy Text permit yourself, only while no issuer for it is on duty (City Hall's NPC desk). Number = reviewed minutes, Amount = reviewed fee.</summary>
	ApplyPermit = 6,
	/// <summary>Police on duty: fine Target Amount dollars. Text = reason (or an active law id).</summary>
	Fine = 7,
	/// <summary>Police on duty or staff: take Target into custody. Text = reason.</summary>
	Arrest = 8,
	/// <summary>Police on duty or staff: release Target from custody now.</summary>
	Release = 9,
	/// <summary>Mayor: enact an approved law template by exact id (Text).</summary>
	EnactLaw = 10,
	/// <summary>Mayor: repeal an active law by exact id (Text).</summary>
	RepealLaw = 11,
	/// <summary>Mayor: open an approved advisory poll by exact proposal id (Text).</summary>
	OpenPoll = 12,
	/// <summary>Police on duty or the Mayor: put Target on the wanted list. Text = reason, Amount = minutes (0 = the default).</summary>
	IssueWarrant = 13,
	/// <summary>Police on duty or the Mayor: take Target off the wanted list.</summary>
	RevokeWarrant = 14,
	/// <summary>Police baton strike: no damage, the target is stunned for BatonStunSeconds. Target only.</summary>
	Stun = 15,
	/// <summary>Start a vote to return a job holder to Citizen. Target = the player; Text = the reason (5..120).</summary>
	Demote = 16,
	/// <summary>Vote on the running demotion. Number = 1 for yes, 0 for no. One ballot per player, final.</summary>
	DemoteVote = 17,
}

/// <summary>Why the host refused a government request. None means it was applied.</summary>
public enum DrnGovernmentRefusal : byte
{
	None = 0,
	Unavailable = 1,
	Disabled = 2,
	NotMayor = 3,
	NotAuthorized = 4,
	NotOnline = 5,
	TooFar = 6,
	InvalidInput = 7,
	Cooldown = 8,
	AlreadyActive = 9,
	NotActive = 10,
	UnknownPermit = 11,
	AlreadyHeld = 12,
	NotHeld = 13,
	NotEnoughMoney = 14,
	NoJail = 15,
	InCustody = 16,
	NotInCustody = 17,
	IssuerOnDuty = 18,
	Busy = 19,
	Self = 20,
	NoWarrant = 21,
	AlreadyVoted = 22,
	NoJob = 23,
	Exempt = 24,
	TooFewPlayers = 25,
}

/// <summary>One permit type and whether the reader holds it. <paramref name="ExpiresUnix"/> is 0 for no expiry or not held.</summary>
public readonly record struct DrnPermitRow( string Id, string Name, string Issuer, int Fee, int Minutes, bool Held, long ExpiresUnix,
	bool SelfServiceNow );

/// <summary>One active warrant (the public wanted list). <paramref name="Account"/> is the wanted player's SteamID64.</summary>
public readonly record struct DrnWarrantRow( long Account, string Name, string Reason, string IssuedBy, long ExpiresUnix );

/// <summary>A public City Hall announcement.</summary>
public readonly record struct DrnCityAnnouncement( long UnixSeconds, string Author, string Text );

/// <summary>
/// The reader's private view of city government. <paramref name="Mayor"/> is 0 with no Mayor in office. Emergency fields
/// are None, empty and 0 outside an emergency. <paramref name="CustodySecondsLeft"/> is the reader's own time left in
/// custody, 0 when free. The Can* flags say which actions the host would consider now (the host still checks each one).
/// </summary>
public readonly record struct DrnGovernmentStatus(
	long Mayor, string MayorName, int TermSecondsLeft,
	DrnEmergencyKind Emergency, string EmergencyReason, int EmergencySecondsLeft,
	int CustodySecondsLeft, string CustodyReason,
	bool IsMayor, bool IsPolice, bool CanIssuePermits, int FineMin, int FineMax,
	IReadOnlyList<DrnPermitRow> Permits, IReadOnlyList<DrnCityAnnouncement> Announcements, IReadOnlyList<DrnWarrantRow> Warrants = null, DrnDemotionVote? Demotion = null, Guid EmergencyId = default )
{
	/// <summary>The public wanted list, soonest expiry first; never null (empty when nobody is wanted).</summary>
	public IReadOnlyList<DrnWarrantRow> Warrants { get; init; } = Warrants ?? Array.Empty<DrnWarrantRow>();
}

/// <summary>
/// The running demotion vote, for everyone. <paramref name="Needed"/> is the number of ballots the vote needs to count;
/// it passes when at least that many voted and yes beats no. <paramref name="MyVote"/>: -1 not voted, 0 no, 1 yes, 2 not
/// allowed to vote (the target).
/// </summary>
public readonly record struct DrnDemotionVote( long Target, string TargetName, string Job, string Reason, string StartedBy,
	int SecondsLeft, int Yes, int No, int Needed, int MyVote );

/// <summary>English text for the government UI.</summary>
public static class DrnGovernmentText
{
	public static string Reason( DrnGovernmentRefusal refusal ) => refusal switch
	{
		DrnGovernmentRefusal.None => "Done.",
		DrnGovernmentRefusal.Unavailable => "City government is unavailable right now. Try again shortly.",
		DrnGovernmentRefusal.Disabled => "That part of city government is turned off on this server.",
		DrnGovernmentRefusal.NotMayor => "Only the elected Mayor can do that.",
		DrnGovernmentRefusal.NotAuthorized => "You are not allowed to do that. Go on duty in the right department first.",
		DrnGovernmentRefusal.NotOnline => "That player is not in the city.",
		DrnGovernmentRefusal.TooFar => "Get closer to that player first.",
		DrnGovernmentRefusal.InvalidInput => "Check the details and try again.",
		DrnGovernmentRefusal.Cooldown => "Wait a moment before doing that again.",
		DrnGovernmentRefusal.AlreadyActive => "That is already in effect.",
		DrnGovernmentRefusal.NotActive => "That is not in effect.",
		DrnGovernmentRefusal.UnknownPermit => "No such permit.",
		DrnGovernmentRefusal.AlreadyHeld => "They already hold that permit.",
		DrnGovernmentRefusal.NotHeld => "They don't hold that permit.",
		DrnGovernmentRefusal.NotEnoughMoney => "Not enough money in the bank.",
		DrnGovernmentRefusal.NoJail => "This city has no usable jail cell or release point.",
		DrnGovernmentRefusal.InCustody => "That player is already in custody.",
		DrnGovernmentRefusal.NotInCustody => "That player is not in custody.",
		DrnGovernmentRefusal.IssuerOnDuty => "Staff are on duty for this permit. Ask them to issue it.",
		DrnGovernmentRefusal.Busy => "Another vote or election is already running.",
		DrnGovernmentRefusal.Self => "You can't do that to yourself.",
		DrnGovernmentRefusal.NoWarrant => "That player is not wanted.",
		DrnGovernmentRefusal.AlreadyVoted => "You have already voted.",
		DrnGovernmentRefusal.NoJob => "That player has no job to lose.",
		DrnGovernmentRefusal.Exempt => "Staff and the Mayor can't be voted out of their job.",
		DrnGovernmentRefusal.TooFewPlayers => "Not enough players in the city for a vote.",
		_ => "Refused.",
	};

	public static string Emergency( DrnEmergencyKind kind ) => kind switch
	{
		DrnEmergencyKind.Lockdown => "Lockdown",
		DrnEmergencyKind.Curfew => "Curfew",
		DrnEmergencyKind.Disaster => "State of disaster",
		_ => "None",
	};
}

/// <summary>Flat wire format: tab-separated fields, one record per line, sections split by a form feed.</summary>
public static class DrnGovernmentWire
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
	private const char Section = '\f';

	/// <summary>Strip the separators from free text.</summary>
	public static string Clean( string text, int max ) =>
		new string( (text ?? "").Where( c => c != '\t' && c != '\n' && c != '\r' && c != Section ).Take( max ).ToArray() );

	private static string Join( params object[] fields ) => string.Join( '\t', fields.Select( f => f switch
	{
		bool b => b ? "1" : "0",
		string s => Clean( s, 256 ),
		IFormattable x => x.ToString( null, Inv ),
		_ => "",
	} ) );

	public static string Pack( DrnGovernmentStatus s ) => string.Join( Section, new[]
	{
		Join( s.Mayor, s.MayorName, s.TermSecondsLeft, (byte)s.Emergency, s.EmergencyReason, s.EmergencySecondsLeft,
			s.CustodySecondsLeft, s.CustodyReason, s.IsMayor, s.IsPolice, s.CanIssuePermits, s.FineMin, s.FineMax, s.EmergencyId ),
		string.Join( '\n', (s.Permits ?? Array.Empty<DrnPermitRow>()).Select( p =>
			Join( p.Id, p.Name, p.Issuer, p.Fee, p.Minutes, p.Held, p.ExpiresUnix, p.SelfServiceNow ) ) ),
		string.Join( '\n', (s.Announcements ?? Array.Empty<DrnCityAnnouncement>()).Select( a => Join( a.UnixSeconds, a.Author, a.Text ) ) ),
		string.Join( '\n', (s.Warrants ?? Array.Empty<DrnWarrantRow>()).Select( w => Join( w.Account, w.Name, w.Reason, w.IssuedBy, w.ExpiresUnix ) ) ),
		s.Demotion is { } d ? Join( d.Target, d.TargetName, d.Job, d.Reason, d.StartedBy, d.SecondsLeft, d.Yes, d.No, d.Needed, d.MyVote ) : "",
	} );

	public static DrnGovernmentStatus? UnpackStatus( string packed )
	{
		try
		{
			var parts = (packed ?? "").Split( Section );
			if ( parts.Length != 5 ) return null;
			var h = parts[0].Split( '\t' );
			if ( h.Length is not (13 or 14) ) return null;
			var emergencyId = Guid.Empty;
			if ( h.Length == 14 && !Guid.TryParseExact( h[13], "D", out emergencyId ) ) return null;
			var kind = byte.Parse( h[3], Inv );
			if ( !Enum.IsDefined( typeof( DrnEmergencyKind ), kind ) ) return null;
			var permits = Rows( parts[1], 8, r => new DrnPermitRow( r[0], r[1], r[2], Math.Max( 0, I( r[3] ) ), Math.Max( 0, I( r[4] ) ),
				r[5] == "1", Math.Max( 0, long.Parse( r[6], Inv ) ), r[7] == "1" ) );
			var news = Rows( parts[2], 3, r => new DrnCityAnnouncement( long.Parse( r[0], Inv ), r[1], r[2] ) );
			var wanted = Rows( parts[3], 5, r => new DrnWarrantRow( long.Parse( r[0], Inv ), r[1], r[2], r[3], long.Parse( r[4], Inv ) ) );
			DrnDemotionVote? demotion = null;
			if ( parts[4].Length > 0 )
			{
				var d = parts[4].Split( '\t' );
				if ( d.Length != 10 ) return null;
				demotion = new DrnDemotionVote( long.Parse( d[0], Inv ), d[1], d[2], d[3], d[4], Math.Max( 0, I( d[5] ) ),
					Math.Max( 0, I( d[6] ) ), Math.Max( 0, I( d[7] ) ), Math.Max( 0, I( d[8] ) ), Math.Clamp( I( d[9] ), -1, 2 ) );
			}
			return new DrnGovernmentStatus( long.Parse( h[0], Inv ), h[1], Math.Max( 0, I( h[2] ) ), (DrnEmergencyKind)kind, h[4],
				Math.Max( 0, I( h[5] ) ), Math.Max( 0, I( h[6] ) ), h[7], h[8] == "1", h[9] == "1", h[10] == "1",
				Math.Max( 0, I( h[11] ) ), Math.Max( 0, I( h[12] ) ), permits, news, wanted, demotion, emergencyId );
		}
		catch ( Exception ) { return null; }
	}

	private static int I( string s ) => int.Parse( s, Inv );

	private static IReadOnlyList<T> Rows<T>( string block, int width, Func<string[], T> make ) =>
		string.IsNullOrEmpty( block ) ? Array.Empty<T>()
		: block.Split( '\n' ).Select( l => l.Split( '\t' ) ).Select( r => r.Length == width ? make( r ) : throw new FormatException() ).ToArray();
}

/// <summary>One thing the Mayor can pick: an approved law template (Id, its text) or an approved poll proposal (Id, its question).</summary>
public readonly record struct DrnMayorChoice( string Id, string Text );

public static class DrnMayorChoiceWire
{
	private const char Section = '\f';

	public static string Pack( IEnumerable<DrnMayorChoice> laws, IEnumerable<DrnMayorChoice> polls ) =>
		Rows( laws ) + Section + Rows( polls );

	private static string Rows( IEnumerable<DrnMayorChoice> rows ) =>
		string.Join( '\n', (rows ?? Array.Empty<DrnMayorChoice>()).Select( r => DrnGovernmentWire.Clean( r.Id, 64 ) + '\t' + DrnGovernmentWire.Clean( r.Text, 512 ) ) );

	public static (IReadOnlyList<DrnMayorChoice> Laws, IReadOnlyList<DrnMayorChoice> Polls)? Unpack( string packed )
	{
		var parts = (packed ?? "").Split( Section );
		if ( parts.Length != 2 ) return null;
		static IReadOnlyList<DrnMayorChoice> Read( string block ) => string.IsNullOrEmpty( block ) ? Array.Empty<DrnMayorChoice>()
			: block.Split( '\n' ).Select( l => l.Split( '\t' ) ).Where( r => r.Length == 2 && r[0].Length > 0 )
				.Select( r => new DrnMayorChoice( r[0], r[1] ) ).ToArray();
		return (Read( parts[0] ), Read( parts[1] ));
	}
}
