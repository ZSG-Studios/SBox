using System.Text.Json;
using System.Text.Json.Serialization;
using DarkRPNext.Api;

namespace DarkRPNext;

// Communication on the dedicated host: ready profiles, saved mail and boards under FileSystem.Data (drn_comms/),
// the policy file darkrp/communication.json, the loaded map, and channel membership from Parties, Businesses and Jobs.
public sealed partial class DrnCommsHost
{
	internal const string PolicyPath = "darkrp/communication.json";

	static partial void BackendStart( DrnCommsHost host )
	{
		var ok = LoadPolicy( out var message );
		if ( ok ) Log.Info( $"[drn.comms] {message}" );
		else Log.Warning( $"[drn.comms] {message}" );
		foreach ( var broken in host.Book?.Broken ?? Array.Empty<string>() ) Log.Warning( $"[drn.comms] {broken} is unreadable; left untouched." );
		RegisterChatChannels();
	}

	static partial void BackendStop( DrnCommsHost host )
	{
		foreach ( var registration in chatChannels ) registration.Dispose();
		chatChannels.Clear();
	}

	// /p and /b typed in chat (Server's DrnChatChannels hook, 8790fdf). The chat host has already suppressed the line and
	// checked profile, module switch, timeouts and message rules; the same send limits and membership checks as the
	// Messages page apply here (SayFor). Nothing falls through to proximity chat.
	private static readonly List<IDisposable> chatChannels = new();

	private static void RegisterChatChannels()
	{
		foreach ( var registration in chatChannels ) registration.Dispose();
		chatChannels.Clear();
		foreach ( var (command, channel) in new[] { ("/p", DrnChannel.Party), ("/party", DrnChannel.Party), ("/b", DrnChannel.Business), ("/biz", DrnChannel.Business) } )
		{
			var kind = channel;
			if ( DrnChatChannels.TryRegister( command, ( sender, body ) => ChatSay( sender, kind, body ), out var registration ) )
				chatChannels.Add( registration );
			else Log.Warning( $"[drn.comms] chat command {command} is taken; use the Messages page." );
		}
	}

	private static void ChatSay( Connection sender, DrnChannel channel, string body )
	{
		if ( string.IsNullOrWhiteSpace( body ) )
		{
			Notice( sender, "chat", channel == DrnChannel.Party ? "Type a message after /p." : "Type a message after /b.", 1 );
			return;
		}
		var refusal = SayFor( sender, channel, "", body );
		if ( refusal == DrnCommsRefusal.None ) return;
		var text = refusal == DrnCommsRefusal.NoChannel
			? channel == DrnChannel.Party ? "You're not in a party." : "You don't work for a business."
			: DrnCommsText.Reason( refusal );
		Notice( sender, "chat", text, 1 );
	}

	static partial void BackendReady( Connection owner, ref bool ready ) =>
		ready = GameManager.CommsReady( owner ) && RpConfig.Current?.Enabled( "Communication" ) != false;

	static partial void BackendStore( ref Func<string, string> read, ref Action<string, string> write )
	{
		var data = FileSystem.Data;
		read = path => data.FileExists( path ) ? data.ReadAllText( path ) : null;
		write = ( path, json ) =>
		{
			var dir = path[..path.LastIndexOf( '/' )];
			if ( !data.DirectoryExists( dir ) ) data.CreateDirectory( dir );
			data.WriteAllText( path, json );
		};
	}

	static partial void BackendStaffMuted( Connection owner, ref bool muted ) => muted = owner is not null && DrnStaffAdmin.IsStaffMuted( owner );

	static partial void BackendMap( ref string map )
	{
		var scene = Game.ActiveScene;
		var instance = scene?.GetAllComponents<MapInstance>().FirstOrDefault( m => m.IsValid() && m.IsLoaded );
		map = instance?.MapName ?? "";
	}

	static partial void BackendChannels( Connection owner, long account, List<DrnChannelChoice> choices )
	{
		if ( DrnParties.PartyOf( account ) is { } party ) choices.Add( new DrnChannelChoice( DrnChannel.Party, party, DrnParties.PartyName( account ) ?? "Party" ) );
		if ( GameManager.Current?.LoadedBusinessBook is { } businesses )
			foreach ( var business in businesses.MembershipsOf( account ).OrderBy( b => b.Name, StringComparer.OrdinalIgnoreCase ) )
				choices.Add( new DrnChannelChoice( DrnChannel.Business, business.Id, business.Name ) );
		if ( Rp.Jobs.TryGetCurrent( owner, out var job ) && !string.IsNullOrEmpty( job ) )
			choices.Add( new DrnChannelChoice( DrnChannel.Job, job, "Job" ) );
	}

	static partial void BackendMembers( Connection owner, long account, DrnChannel channel, string id, List<long> members )
	{
		switch ( channel )
		{
			case DrnChannel.Party:
				if ( DrnParties.PartyOf( account ) == id ) members.AddRange( DrnParties.MembersOf( account ) );
				break;
			case DrnChannel.Business:
				if ( Businesses.Get( id ) is { } business && business.Member( account ) is not null ) members.AddRange( business.Members.Select( m => m.Account ) );
				break;
			case DrnChannel.Job:
				// Same exact job id, online and ready: the rules /team uses.
				foreach ( var c in Connection.All )
					if ( GameManager.CommsReady( c ) && Rp.Jobs.TryGetCurrent( c, out var job ) && job == id ) members.Add( c.SteamId.Value );
				break;
		}
	}

	/// <summary>Read <c>darkrp/communication.json</c>. Missing means defaults; an invalid file keeps the current rules.</summary>
	internal static bool LoadPolicy( out string message )
	{
		try
		{
			if ( !FileSystem.Data.FileExists( PolicyPath ) )
			{
				Apply( DrnCommsRules.Defaults, "defaults", out _ );
				message = $"{PolicyPath} not found; using defaults.";
				return true;
			}
			var next = DrnCommsRules.Parse( FileSystem.Data.ReadAllText( PolicyPath ) );
			if ( !Apply( next, PolicyPath, out var error ) )
			{
				message = $"{PolicyPath} refused, rules unchanged: {error}";
				return false;
			}
			message = $"{PolicyPath} loaded.";
			return true;
		}
		catch ( Exception e )
		{
			message = $"{PolicyPath} refused, rules unchanged: {e.Message}";
			return false;
		}
	}

	[ConCmd( "rp_comms_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Communication: read darkrp/communication.json again. An invalid file changes nothing." )]
	internal static void ReloadCommand( Connection caller )
	{
		if ( !Networking.IsHost || !Application.IsDedicatedServer || caller?.IsHost != true ) return;
		var ok = LoadPolicy( out var message );
		if ( ok ) Log.Info( $"[drn.comms] {message}" );
		else Log.Warning( $"[drn.comms] {message}" );
	}

	[ConCmd( "rp_comms_event", ConVarFlags.Server | ConVarFlags.Admin, Help = "Communication: send an event message to every player: rp_comms_event \"<title>\" \"<text>\" [icon]." )]
	internal static void EventCommand( Connection caller, string title, string text = "", string icon = "campaign" )
	{
		if ( !Networking.IsHost || !Application.IsDedicatedServer ) return;
		if ( caller is not null && !caller.IsHost && !Permissions.Has( caller, Permissions.Admin ) ) return;
		Log.Info( $"[drn.comms] event message sent to {PostEvent( icon, title, text )} players" );
	}

	[ConCmd( "rp_comms_status", ConVarFlags.Server | ConVarFlags.Admin, Help = "Communication: rules source, players and placed objects." )]
	internal static void StatusCommand( Connection caller )
	{
		if ( !Networking.IsHost || !Application.IsDedicatedServer || Current is not { } host ) return;
		Log.Info( $"[drn.comms] rules: {RulesSource}, on: {rules.Enabled}, players: {host.visitors.Count}, mailboxes: {DrnMailbox.In( host.Scene ).Count()}, boards: {DrnBulletinBoard.In( host.Scene ).Count()}" );
	}
}
