using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// Sanctions (R-40), offline lookup (R-41), the map list (R-42), settings tools (R-57) and the addon list (R-54) on
/// the host. Same rules as the rest of <see cref="DrnStaffAdmin"/>: capability checked at execution, staff act only on
/// people ranked below them and never on themselves, every change and refusal audited.
/// </summary>
public sealed partial class DrnStaffAdmin : Component.INetworkListener
{
	private const int MaxReason = 200;
	private const int MaxMaps = 32;

	/// <summary>Host only: is this player muted by staff now? For text chat and voice.</summary>
	public static bool IsStaffMuted( Connection connection ) => Networking.IsHost && StaffSanctions.IsMuted( connection );

	private string sentVoiceMutes;
	private bool voiceMutesDirty;

	/// <summary>Send the muted-voice list when it changed (a mute added, lifted or expired, someone joined or left). Called every second.</summary>
	private void SyncVoiceMutes()
	{
		// The other list voice needs, on the same beat.
		SyncVoiceListeners();
		var ids = string.Join( ",", Connection.All.Where( c => c.IsActive && StaffSanctions.IsMuted( c ) ).Select( c => c.Id.ToString( "N" ) ).OrderBy( x => x ) );
		if ( ids == sentVoiceMutes && !voiceMutesDirty ) return;
		sentVoiceMutes = ids;
		voiceMutesDirty = false;
		VoiceMutes( ids );
	}

	private string sentVoiceListeners;

	/// <summary>Send who may hear from where they spectate, when it changed or someone joined. Called every second.</summary>
	private void SyncVoiceListeners()
	{
		var ids = string.Join( ",", Connection.All.Where( c => c.IsActive && Has( c, DrnStaffCapability.Spectate ) ).Select( c => c.Id.ToString( "N" ) ).OrderBy( x => x ) );
		if ( ids == sentVoiceListeners ) return;
		sentVoiceListeners = ids;
		VoiceListeners( ids );
	}

	bool Component.INetworkListener.AcceptConnection( Connection connection, ref string reason )
	{
		if ( !Networking.IsHost || connection is null ) return true;
		var ban = StaffSanctions.ActiveBan( connection.SteamId.Value );
		if ( ban is null ) return true;
		reason = $"You're banned from this server {StaffSanctions.Remaining( ban )}: {ban.Reason}";
		return false;
	}

	void Component.INetworkListener.OnActive( Connection connection )
	{
		if ( !Networking.IsHost ) return;
		StaffPlayers.Record( connection );
		// The newcomer has no list yet: resend it to everyone at the next check.
		voiceMutesDirty = true;
		sentVoiceListeners = null;
		if ( StaffSanctions.ActiveMute( connection.SteamId.Value ) is { } mute )
			DarkRPNext.Client.DrnNotify.Send( connection, DarkRPNext.Client.DrnNotifyKind.Warning, $"You're muted {StaffSanctions.Remaining( mute )}: {mute.Reason}", icon: "volume_off", seconds: 8 );
	}

	// ---- sanctions ----

	/// <summary><paramref name="targetText"/> is a connection id (online) or a SteamID64 (online or not).</summary>
	private void Sanction( Connection actor, Guid request, string targetText, string json )
	{
		const string op = DrnStaffOp.Sanction;
		DrnSanctionRequest ask;
		try { ask = JsonSerializer.Deserialize<DrnSanctionRequest>( json ?? "" ); }
		catch ( Exception ) { ask = null; }
		if ( ask is null || ask.Kind is < DrnSanctionKind.Warn or > DrnSanctionKind.Ban ) { Refuse( actor, request, op, targetText, "That sanction isn't valid." ); return; }
		var kindOp = $"{op}.{ask.Kind.ToString().ToLowerInvariant()}";
		if ( !Require( actor, request, DrnStaffCapability.ForSanction( ask.Kind ), kindOp, targetText ) ) return;

		if ( !ResolveTarget( targetText, out var account, out var online ) ) { Refuse( actor, request, kindOp, targetText, "That player isn't online and isn't a SteamID64." ); return; }
		var name = online is not null ? Name( online ) : StaffPlayers.Get( account.ToString() )?.Name ?? "";
		var who = name.Length > 0 ? $"{name} ({account})" : account.ToString();
		if ( account == actor.SteamId.Value ) { Refuse( actor, request, kindOp, who, "You can't sanction yourself." ); return; }
		if ( !OutranksAccount( actor, account ) ) { Refuse( actor, request, kindOp, who, "They rank at or above you." ); return; }

		var reason = (ask.Reason ?? "").Trim();
		if ( reason.Length is < 3 or > MaxReason ) { Refuse( actor, request, kindOp, who, $"Give a reason (3 to {MaxReason} characters)." ); return; }
		var minutes = ask.Minutes;
		switch ( ask.Kind )
		{
			case DrnSanctionKind.Mute when minutes is < 1 or > StaffSanctions.MaxMuteMinutes:
				Refuse( actor, request, kindOp, who, "A mute lasts 1 minute to 7 days." ); return;
			case DrnSanctionKind.Ban when minutes is < 0 or > StaffSanctions.MaxBanMinutes:
				Refuse( actor, request, kindOp, who, "A ban lasts up to 365 days, or 0 for permanent." ); return;
			case DrnSanctionKind.Warn or DrnSanctionKind.Kick when online is null:
				Refuse( actor, request, kindOp, who, "They aren't online." ); return;
			case DrnSanctionKind.Mute when StaffSanctions.ActiveMute( account ) is not null:
				Refuse( actor, request, kindOp, who, "They're already muted. Lift that mute first." ); return;
			case DrnSanctionKind.Ban when StaffSanctions.ActiveBan( account ) is not null:
				Refuse( actor, request, kindOp, who, "They're already banned. Lift that ban first." ); return;
		}
		if ( ask.Kind is DrnSanctionKind.Warn or DrnSanctionKind.Kick ) minutes = 0;

		var entry = StaffSanctions.Add( account, name, ask.Kind, minutes, reason, actor );
		var length = ask.Kind switch
		{
			DrnSanctionKind.Mute or DrnSanctionKind.Ban => entry.Until == 0 ? "permanent" : Duration( minutes ),
			_ => ""
		};
		Done( actor, request, kindOp, who, string.IsNullOrEmpty( length ) ? reason : $"{length}: {reason}", ask.Kind switch
		{
			DrnSanctionKind.Warn => $"{name} was warned.",
			DrnSanctionKind.Mute => $"{name} is muted for {length}.",
			DrnSanctionKind.Kick => $"{name} was kicked.",
			_ => entry.Until == 0 ? $"{who} is banned permanently." : $"{who} is banned for {length}."
		} );

		if ( online is null || !online.IsActive && ask.Kind != DrnSanctionKind.Ban ) return;
		switch ( ask.Kind )
		{
			case DrnSanctionKind.Warn: DarkRPNext.Client.DrnNotify.Send( online, DarkRPNext.Client.DrnNotifyKind.Warning, $"Staff warning: {reason}", icon: "warning", seconds: 10 ); break;
			case DrnSanctionKind.Mute: DarkRPNext.Client.DrnNotify.Send( online, DarkRPNext.Client.DrnNotifyKind.Warning, $"You're muted for {length}: {reason}", icon: "volume_off", seconds: 10 ); break;
			case DrnSanctionKind.Kick: GameManager.Current?.Kick( online, reason ); break;
			case DrnSanctionKind.Ban: GameManager.Current?.Kick( online, entry.Until == 0 ? $"Banned: {reason}" : $"Banned for {length}: {reason}" ); break;
		}
	}

	private void RevokeSanction( Connection actor, Guid request, string id )
	{
		var entry = StaffSanctions.Find( id ?? "" );
		if ( entry is null || !StaffSanctions.IsActive( entry ) ) { Refuse( actor, request, DrnStaffOp.RevokeSanction, id, "That sanction isn't active." ); return; }
		var op = $"{DrnStaffOp.RevokeSanction}.{entry.Kind.ToString().ToLowerInvariant()}";
		var who = entry.Name.Length > 0 ? $"{entry.Name} ({entry.Account})" : entry.Account;
		if ( !Require( actor, request, DrnStaffCapability.ForSanction( entry.Kind ), op, who ) ) return;
		if ( !long.TryParse( entry.Account, out var account ) || !OutranksAccount( actor, account ) ) { Refuse( actor, request, op, who, "They rank at or above you." ); return; }
		StaffSanctions.Revoke( entry, actor );
		Done( actor, request, op, who, $"was: {entry.Reason}", entry.Kind == DrnSanctionKind.Ban ? $"{who} is no longer banned." : $"{who} is no longer muted." );
		if ( entry.Kind == DrnSanctionKind.Mute && Online( account ) is { } c )
			DarkRPNext.Client.DrnNotify.Send( c, DarkRPNext.Client.DrnNotifyKind.Success, "Staff lifted your mute.", icon: "volume_up", seconds: 6 );
	}

	private bool ResolveTarget( string text, out long account, out Connection online )
	{
		online = FindConnection( text );
		// A retiring connection can still resolve by GUID. Only an explicit account may be targeted offline.
		if ( online is { IsActive: false } ) { account = 0; return false; }
		if ( online is not null ) { account = online.SteamId.Value; return true; }
		try { account = ModerationRoles.ReadIndividualAccount( text ); }
		catch ( JsonException ) { account = 0; return false; }
		online = Online( account ) is { IsActive: true } peer ? peer : null;
		return true;
	}

	/// <summary>Like <see cref="Outranks"/> but for an account that may be offline: their group rank must be below mine, or they hold none.</summary>
	private bool OutranksAccount( Connection actor, long account )
	{
		var theirs = Access?.Groups.RankOf( account ) ?? 0;
		return theirs == 0 ? !HoldsRoleFileAccess( account ) || RankOf( actor ) > 0 : theirs < RankOf( actor );
	}

	/// <summary>People with staff access from the role file but no group are treated as staff: only ranked staff act on them.</summary>
	private bool HoldsRoleFileAccess( long account ) => Access?.HasAccount( account, DrnStaffCapability.View ) == true;

	private static string Duration( int minutes ) =>
		minutes >= 1440 && minutes % 1440 == 0 ? Plural( minutes / 1440, "day" )
		: minutes >= 60 && minutes % 60 == 0 ? Plural( minutes / 60, "hour" ) : Plural( minutes, "minute" );

	private static string Plural( int n, string unit ) => n == 1 ? $"1 {unit}" : $"{n} {unit}s";

	// ---- lookup ----

	/// <summary>SteamID64 (exact) or part of a last-seen name (up to 8 matches, newest first). Reads are not audited.</summary>
	private void Lookup( Connection actor, Guid request, string text )
	{
		text = (text ?? "").Trim();
		if ( text.Length < 2 ) { Answer( actor, request, false, "Type at least 2 characters or a SteamID64." ); return; }
		var accounts = new List<string>();
		if ( text.Length == 17 && long.TryParse( text, out var exact ) ) accounts.Add( exact.ToString() );
		else
		{
			accounts.AddRange( Connection.All.Where( c => c.IsActive && Name( c ).Contains( text, StringComparison.OrdinalIgnoreCase ) ).Select( c => c.SteamId.Value.ToString() ) );
			accounts.AddRange( StaffPlayers.ByName( text, 8 ).Select( s => s.Account ) );
		}
		var rows = accounts.Distinct().Take( 8 ).Select( a => LookupRow( actor, a ) ).Where( r => r is not null ).ToArray();
		Answer( actor, request, true, rows.Length == 0 ? "Nobody by that name or SteamID64 has been seen on this server." : "", new DrnStaffLookupMatches( rows ) );
	}

	private DrnStaffLookup LookupRow( Connection actor, string accountText )
	{
		if ( !long.TryParse( accountText, out var account ) ) return null;
		var seen = StaffPlayers.Get( accountText );
		var online = Online( account );
		var group = Access?.Groups.GroupOf( account );
		var actionable = account != actor.SteamId.Value && OutranksAccount( actor, account );
		if ( seen is null && online is null && group is null && !StaffSanctions.For( account ).Any() )
			return new DrnStaffLookup( accountText, "", false, 0, 0, 0, "", 0, [], [], actionable );
		var sanctions = StaffSanctions.For( account ).Reverse().Take( 50 )
			.Select( e => StaffSanctions.View( e, actionable && Has( actor, DrnStaffCapability.ForSanction( e.Kind ) ) ) ).ToArray();
		var audit = Has( actor, DrnStaffCapability.Audit ) ? StaffAudit.About( accountText, 25 ) : [];
		return new DrnStaffLookup( accountText, online is not null ? Name( online ) : seen?.Name ?? "", online is not null,
			seen?.First ?? 0, seen?.Last ?? 0, seen?.Visits ?? 0, group?.Title ?? "", group?.Rank ?? 0, sanctions, audit, actionable );
	}

	// ---- map list ----

	private void SaveMaps( Connection actor, Guid request, string json )
	{
		const string op = DrnStaffOp.SaveMaps;
		string[] asked;
		try { asked = JsonSerializer.Deserialize<string[]>( json ?? "" ); }
		catch ( Exception ) { asked = null; }
		if ( asked is null ) { Refuse( actor, request, op, "", "That map list isn't valid." ); return; }
		var maps = asked.Select( m => RpConfig.NormalizeMapId( (m ?? "").Trim() ) ).ToList();
		var bad = asked.Where( ( m, i ) => maps[i].Length == 0 ).FirstOrDefault();
		if ( bad is not null ) { Refuse( actor, request, op, bad, $"\"{Clip( bad, 40 )}\" isn't a map id (org.map)." ); return; }
		maps = maps.Distinct().ToList();
		if ( maps.Count == 0 ) { Refuse( actor, request, op, "", "Keep at least one map." ); return; }
		if ( maps.Count > MaxMaps ) { Refuse( actor, request, op, "", $"At most {MaxMaps} maps." ); return; }
		var before = StaffMaps.Allowed( "" );
		if ( !StaffMaps.TrySave( maps.ToArray() ) ) { Refuse( actor, request, op, "", "darkrp/staff-maps.json can't be written. Nothing changed." ); return; }
		var added = maps.Except( before ).ToList();
		var removed = before.Except( maps ).ToList();
		Done( actor, request, op, "map list", (added.Count > 0 ? $"+{string.Join( " +", added )} " : "") + (removed.Count > 0 ? $"-{string.Join( " -", removed )}" : "reordered"),
			"Map list saved.", new DrnStaffMaps( CurrentMap(), StaffMaps.Allowed( CurrentMap() ) ) );
	}

	// ---- settings tools ----

	private void SettingsPreview( Connection actor, Guid request )
	{
		var text = RpConfig.PreviewText();
		Answer( actor, request, true, "", new DrnStaffSettingsText( "Preview", text ?? "The settings files on disk don't load. Fix them before reloading.", text is not null ) );
	}

	private void SettingsStatus( Connection actor, Guid request )
	{
		var modules = RpConfig.ModuleList().Select( m => $"{m.Key}: {(m.Value ? "on" : "off")}" );
		Answer( actor, request, true, "", new DrnStaffSettingsText( "Status", RpConfig.StatusText() + "\n\nModules\n" + string.Join( "\n", modules ), true ) );
	}

	private void SettingsReload( Connection actor, Guid request )
	{
		if ( !RpConfig.TryReloadForStaff( out var error ) ) { Refuse( actor, request, DrnStaffOp.SettingsReload, "settings", error ); return; }
		Done( actor, request, DrnStaffOp.SettingsReload, "settings", "", "Settings reloaded.", StaffLiveSettings.Read() );
	}

	// ---- addons ----

	/// <summary>Addon content the host loaded (Addons' <c>Rp.Addons.GetAll</c>, R-54). A rejected catalogue is one row with its error.</summary>
	private void AddonList( Connection actor, Guid request )
	{
		var rows = DarkRPNext.Api.Rp.Addons.GetAll().Take( 500 ).Select( r => new DrnStaffAddon( r.Id ?? "",
			r.Enabled ? (string.IsNullOrEmpty( r.Name ) ? r.Id ?? "" : r.Name) : $"Rejected {r.Kind} catalogue",
			r.Kind ?? "", r.Enabled, Clip( r.Enabled && !string.IsNullOrEmpty( r.Id ) ? $"{r.Id} · {r.Detail}" : r.Detail ?? "", 200 ) ) ).ToArray();
		Answer( actor, request, true, "", new DrnStaffAddons( true, rows ) );
	}

	private static string Clip( string text, int max ) => text.Length > max ? text[..max] : text;
}
