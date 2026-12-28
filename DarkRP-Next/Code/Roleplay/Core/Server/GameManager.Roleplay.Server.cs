using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private sealed class CourierRun
	{
		internal double? StartedAt = null;
		internal double? LastSample = null;
		internal int[] MinimumDistances = Array.Empty<int>();
		internal int[] MaximumDistances = Array.Empty<int>();
		internal int Completed = default;
		internal bool French = default;
	}

	private sealed class CourierChallenge
	{
		internal double Deadline = default;
		internal long LastDelivery = default;
		internal int Count = default;
		internal bool Cancelled = default;
		internal bool French = default;
	}

	private sealed record PetitionSnapshot( string Id, string Question, string[] Labels, RpSettings Settings );

	private sealed partial class Session
	{
		internal Guid ReminderPoll = Guid.Empty;
		internal bool PollReminderFrench = false;
		internal RpSettings ReminderSettings = null;
		internal PetitionSnapshot PetitionRead = null;
		internal PetitionSnapshot PetitionSigned = null;
		internal CourierRun Run = default;
		internal double? BestRunSeconds = null;
		internal Guid RunParcel = default;
		internal float RunDistance = default;
		internal CourierChallenge Challenge = default;
		internal double LastChallengeSample = default;
		internal double NextChallengeStart = default;
		internal Connection Owner { get; init; }
		internal readonly Delivery<Vector3> Route = new();
		internal double NextRequest;
		internal double NextGesture = 0;
		internal bool? HideFromIdentify = null;
		internal double NextBallotView = 0;
		internal double? LastChatAt = null;
		internal double? LastYellAt = null;
		internal bool AcceptAsides = false;
		internal double? AsidesStartedAt = null;
		internal string TrackedGoalId = null;
		internal string WatchedJob = null;
		internal object WatchedApproval = null;
		internal double WatchDeadline = 0;
		internal double CourierWatchUntil = 0;
		internal object CourierWatchIdentity = null;
		internal bool CourierWatchFrench = false;
		internal string CustomJob = null;
		internal Func<string, bool> CustomApproval;
		internal string ActiveCustomJob => CustomJob is { } id && CustomApproval?.Invoke( id ) == true ? id : null;

		internal void ClearCustomJob()
		{
			CustomJob = null;
			CustomApproval = null;
		}
	}

	private readonly Profiles profiles = new( new LocalStore() );
	private IProfileSession Accounts => profiles;
	private readonly PostCommitEvents<DeliveryCompleted>.Publisher deliveries = new();
	internal PostCommitEvents<DeliveryCompleted> DeliveryEvents => deliveries.Events;
	private readonly Dictionary<Guid, Session> sessions = new();

	private static string SessionJobId( Profile profile, Session session ) =>
		session.CustomJob ?? Rp.Jobs.GetCanonicalId( profile.Job );

	/// <summary>The job the host has this player in, null when not known (the activity log).</summary>
	internal string LoggedJob( Connection who ) =>
		sessions.TryGetValue( who.Id, out var session ) && Accounts.Get( who.Id ) is { } profile ? SessionJobId( profile, session ) : null;

	partial void ReadDeliverySeconds( ref int seconds );
	partial void CourierWatchCommand( Connection owner, string action, bool french, ref string message );
	partial void ReadJobWatch( Connection owner, ref string message );
	partial void ReadWatchOptions( Connection owner, string id, ref string message );
	partial void TimedJobWatch( Connection owner, string id, int seconds, ref string message );
	partial void JobWatchCommand( Connection owner, string id, ref string message );
	partial void CourierRunCommand( Connection owner, string action, bool french, ref string message );
	partial void AdvanceCourierRun( Connection owner, Delivery<Vector3> route, CourierRun run, float distance, ref string message );
	partial void ReadChallengeRules( Connection owner, bool french, ref string message );
	partial void CourierChallengeCommand( Connection owner, string action, bool french, double now, ref string message );
	partial void AppendChallengeProgress( Connection owner, Delivery<Vector3> route, double now, ref string message );
	partial void CountChallengeDelivery( Connection owner, Delivery<Vector3> route, double now );
	partial void ReadDeliveryGoal( ref int? goal );
	partial void CheckJobSwitch( long account, string destination, ref bool denied );
	partial void ReadJobRejoinNotice( long account, string destination, ref string notice );
	partial void CommittedJobSwitch( long account, string previous, string destination );

	private bool OwnsActiveScene() => Scene.IsValid() && !Scene.IsDestroyed && Scene == Game.ActiveScene && Current == this;

	private bool ProfileReady( Connection owner ) => OwnsActiveScene() && owner is not null && sessions.TryGetValue( owner.Id, out var session )
		&& ReferenceEquals( session.Owner, owner )
		&& profiles.Get( owner.Id )?.Account == owner.SteamId.Value;

	private bool OpenProfile( Connection owner )
	{
		if ( !OwnsActiveScene() ) return false;
		// A reconnect must wait for the previous connection's close, even if IDs match.
		if ( sessions.TryGetValue( owner.Id, out var previous ) && !ReferenceEquals( previous.Owner, owner ) )
		{
			ProfileUnavailable( owner );
			return false;
		}
		try
		{
			if ( RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Characters" )
				&& profiles.Open( owner.SteamId.Value, owner.Id, RpConfig.Current.StartingBalance ) )
			{
				if ( !OwnsActiveScene() || !Connection.All.Contains( owner ) )
				{
					CloseProfile( owner );
					return false;
				}
				sessions.TryAdd( owner.Id, new() { Owner = owner } );
				var admitted = sessions[owner.Id];
				JoinNeeds( owner, admitted );
				Reply( owner, "Welcome! Open the city menu (M by default) for jobs, the shop, property and notices." );

				// A welcome callback can retire this manager or replace the admission.
				if ( !sessions.TryGetValue( owner.Id, out var current ) || !ReferenceEquals( current, admitted ) )
					return false;
				if ( ProfileReady( owner ) && Connection.All.Contains( owner ) )
				{
					JoinItemDrops( owner );
					// An interrupted return closes the profile for recovery.
					return ProfileReady( owner );
				}
				CloseProfile( owner );
				return false;
			}
		}
		catch ( Exception e ) { Log.Error( e ); }
		ProfileUnavailable( owner );
		return false;
	}

	partial void JoinNeeds( Connection owner, Session admitted );
	partial void LeaveNeeds( Connection owner, Session departing );
	partial void LeaveEquipment( Connection owner, Session departing );
	partial void JoinItemDrops( Connection owner );
	partial void PublishCourierGuide( Connection owner );
	partial void SendHeldItems( Connection owner, string argument, bool foodOnly );
	partial void ReadFoodInfoFrench( Connection owner, string productId, ref string message );
	partial void ReadFoodInfo( Connection owner, string productId, ref string message );
	partial void ReadMissingItems( Connection owner, int index, bool french, ref string message );
	partial void ReadCollectionSources( Connection owner, int index, bool french, ref string message );
	partial void TrackCollection( Connection owner, int index, bool french, ref string message );
	partial void ReadCollectionDirectory( Connection owner, int page, bool french, ref string message );
	partial void ReadCollectionGoal( Connection owner, int index, bool french, ref string message );
	partial void ReadMyReports( Connection owner, bool french, ref string message );
	partial void ReadItemCount( Connection owner, string id, bool french, ref string message );
	partial void FindInventory( Connection owner, string query, int page, bool french, ref string message );
	partial void SuggestHeldFoodFrench( Connection owner, ref string message );
	partial void SuggestHeldFood( Connection owner, ref string message );
	partial void SendHeldFood( Connection owner, int page, Guid requestId );
	partial void PreviewMeal( Connection owner, string argument, ref string message );
	partial void NeedsReminderCommand( Connection owner, string action, ref string message );
	partial void ReadNeedsFrench( Connection owner, double now, ref string message );
	partial void ReadNeeds( Connection owner, double now, ref string message );
	partial void EnsureCharacterNames();
	partial void RollSizedDie( Connection owner, int sides, double now, ref string message );
	partial void RollDie( Connection owner, double now, ref string message );
	partial void ReadEmotePage( Connection owner, bool french, int page, ref string message );
	partial void ReadEmotePreview( Connection owner, bool french, int index, ref string message );
	partial void ReadEmoteMenu( Connection owner, bool french, ref string message );
	partial void DisplayEmoteMenu( Connection owner, string menu, bool french );
	partial void ClinicDirectory( Connection owner, bool french, ref string message );
	partial void ClinicCommand( Connection owner, bool treat, bool french, double now, ref string message );
	partial void ReadGestures( Connection owner, ref string message );
	partial void PerformGesture( Connection owner, string action, double now, ref string message );
	partial void VolunteerCommand( Connection owner, string action, ref string message );
	partial void EventAttendance( Connection owner, string action, ref string message );
	partial void ReadCityEvent( Connection owner, bool french, ref string message );
	partial void ReadEventVenue( Connection owner, bool french, ref string message );
	partial void DisplayEventVenue( Connection owner, string venue, bool french );
	partial void DisplayCityEvent( Connection owner, string announcement, bool french );
	partial void DisplayBulletin( Connection owner, string bulletin, bool french );
	partial void ReadFrenchCityBulletin( Connection owner, ref string message );
	partial void ReadCityBulletin( Connection owner, ref string message );
	partial void ActivityCommand( Connection owner, string action, double now, ref string message );
	partial void FindTipTarget( Connection owner, int range, ref Connection target );
	partial void RequestTip( Connection owner, ref string message );
	partial void NameVisibility( Connection owner, string mode, ref string message );
	partial void IdentifyCharacter( Connection owner, ref string message );
	partial void LeaveCharacterName( Guid session );
	partial void ReleaseReportClaims( Guid session );
	partial void CharacterNameCommand( Connection owner, string requested, bool clear, double now, ref string message );
	partial void ReleaseSessionState( Guid session );

	private void CloseProfile( Connection owner )
	{
		if ( sessions.TryGetValue( owner.Id, out var current ) && !ReferenceEquals( current.Owner, owner ) ) return;
		if ( current is not null ) LeaveEquipment( owner, current );
		if ( current is not null ) LeaveNeeds( owner, current );
		LeaveCharacterName( owner.Id );
		ReleaseReportClaims( owner.Id );
		sessions.Remove( owner.Id );
		ReleaseSessionState( owner.Id );
		profiles.Close( owner.SteamId.Value, owner.Id );
	}

	private void ProfileUnavailable( Connection owner )
	{
		CloseProfile( owner );
		if ( OwnsActiveScene() && Connection.All.Contains( owner ) ) owner.Kick( "Profile unavailable. Please reconnect later." );
	}

	private string ReplyStatus( Connection owner )
	{
		var profile = profiles.Get( owner.Id );
		var route = sessions[owner.Id].Route;
		var target = route.Active ? $" | Drop at {route.Destination}" : "";
		return $"{sessions[owner.Id].ActiveCustomJob ?? profile.Job.ToString()} | {DrnMoney.Text( profile.Balance )}{target} | ";
	}

	private void Reply( Connection owner, string message ) =>
		ReplyIfCurrent( owner, message, static () => true );

	private void ReplyIfCurrent( Connection owner, string message, Func<bool> current ) =>
		ReplyDeferredIfCurrent( owner, () => message ?? string.Empty, current );

	// Render once inside the recipient filter. A null result suppresses delivery.
	private void ReplyDeferredIfCurrent( Connection owner, Func<string> render, Func<bool> current )
	{
		if ( current is null || !ProfileReady( owner ) || !owner.IsActive || !Connection.All.Contains( owner ) ) return;
		if ( screenReplies > 0 ) render = ScreenSafe( render );
		var recipient = owner.Id;
		var account = owner.SteamId.Value;
		var admission = sessions[recipient];
		var route = admission.Route;
		// Pickup, cancellation and completion rotate the ticket on the same route object.
		var ticket = route.Ticket;
		bool SameAudience() => owner.IsActive && owner.Id == recipient && owner.SteamId.Value == account
			&& ReferenceEquals( Connection.Find( recipient ), owner ) && Connection.All.Contains( owner )
			&& ProfileReady( owner ) && ReferenceEquals( sessions[recipient], admission )
			&& ReferenceEquals( admission.Route, route ) && route.Ticket == ticket;

		using ( Rpc.FilterInclude( owner ) )
		{
			if ( !SameAudience() || !current() || !SameAudience() ) return;
			var message = render();
			if ( message is null || !SameAudience() ) return;
			ReceiveRoleplay( recipient, ticket, ReplyStatus( owner ) + message );
		}
		if ( SameAudience() ) PublishCourierGuide( owner );
	}

	private void RunRoleplay( Connection caller, string action, Guid ticket )
	{
		if ( !Networking.IsHost || !ProfileReady( caller ) || !Connection.All.Contains( caller ) ) return;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" ) )
		{
			ProfileUnavailable( caller );
			return;
		}

		try
		{
			if ( action == "emotes" || action?.StartsWith( "emotes ", StringComparison.Ordinal ) == true
				|| action?.StartsWith( "emotepreview ", StringComparison.Ordinal ) == true )
			{
				var french = action.EndsWith( " fr", StringComparison.Ordinal );
				var request = french ? action[..^3] : action;
				string menu = null;
				if ( request == "emotes" )
					ReadEmoteMenu( caller, french, ref menu );
				else
				{
					var preview = request.StartsWith( "emotepreview ", StringComparison.Ordinal );
					var number = request[(request.IndexOf( ' ' ) + 1)..];
					if ( number.Length is 1 or 2 && number[0] != '0'
						&& int.TryParse( number, out var index ) && number == index.ToString() )
					{
						if ( preview && index is >= 1 and <= 12 )
							ReadEmotePreview( caller, french, index, ref menu );
						else if ( !preview && index is >= 1 and <= 6 )
							ReadEmotePage( caller, french, index, ref menu );
					}
				}
				if ( sessions.GetValueOrDefault( caller.Id ) != session ) return;
				if ( string.IsNullOrWhiteSpace( menu ) )
					Reply( caller, french ? "Aucune expression disponible." : "No text emotes available." );
				else
					DisplayEmoteMenu( caller, menu, french );
				return;
			}
			if ( action is "eventvenue" or "eventvenue fr" )
			{
				var french = action == "eventvenue fr";
				string venue = null;
				ReadEventVenue( caller, french, ref venue );
				if ( sessions.GetValueOrDefault( caller.Id ) != session ) return;
				if ( string.IsNullOrWhiteSpace( venue ) )
					Reply( caller, french ? "Aucun lieu de rendez-vous disponible." : "No event venue available." );
				else
					DisplayEventVenue( caller, venue, french );
				return;
			}
			if ( action is "event" or "event fr" )
			{
				var french = action == "event fr";
				string announcement = null;
				ReadCityEvent( caller, french, ref announcement );
				if ( sessions.GetValueOrDefault( caller.Id ) != session ) return;
				if ( string.IsNullOrWhiteSpace( announcement ) )
					Reply( caller, french ? "Aucun événement en cours." : "No current city event." );
				else
					DisplayCityEvent( caller, announcement, french );
				return;
			}
			if ( action is "bulletin" or "bulletin fr" )
			{
				string bulletin = null;
				if ( action == "bulletin fr" ) ReadFrenchCityBulletin( caller, ref bulletin );
				else ReadCityBulletin( caller, ref bulletin );
				if ( sessions.GetValueOrDefault( caller.Id ) != session ) return;
				if ( string.IsNullOrWhiteSpace( bulletin ) ) Reply( caller, action == "bulletin fr" ? "Aucune annonce municipale disponible." : "No city announcement available." );
				else DisplayBulletin( caller, bulletin, action == "bulletin fr" );
				return;
			}
			if ( action is { Length: <= 49 } )
			{
				var foodOnly = action.StartsWith( "foods ", StringComparison.Ordinal );
				if ( foodOnly || action.StartsWith( "items ", StringComparison.Ordinal ) )
				{
					SendHeldItems( caller, action[6..], foodOnly );
					return;
				}
			}
			var courierStatus = action is "courierwatchstatus" or "courierwatchstatus fr";
			if ( courierStatus && !ReferenceEquals( sessions.GetValueOrDefault( caller.Id ), session ) ) return;
			var response = HandleCommand( caller, session.Route, action, ticket, now );
			// A valid Courier status owns its deferred reply, including suppression on turnover.
			if ( courierStatus && response is null ) return;
			if ( sessions.TryGetValue( caller.Id, out var current ) && current == session )
				Reply( caller, response );
		}
		catch ( Exception e )
		{
			Log.Error( e );
			if ( sessions.TryGetValue( caller.Id, out var remaining ) && remaining == session )
				ProfileUnavailable( caller );
		}
	}

	private string HandleCommand( Connection caller, Delivery<Vector3> route, string action, Guid ticket, double now )
	{
		// Meal offers are retired: eating is the Inventory's Use action. Old binds get a pointer, not silence.
		if ( action is "eat" || action?.StartsWith( "eat ", StringComparison.Ordinal ) == true )
			return "Eat and drink from your Inventory.";
		if ( action is { Length: <= 76 } && action.StartsWith( "foodinfofr ", StringComparison.Ordinal ) )
		{
			var message = "Informations nutritionnelles indisponibles.";
			ReadFoodInfoFrench( caller, action[11..], ref message );
			return message;
		}
		if ( action is { Length: <= 74 } && action.StartsWith( "foodinfo ", StringComparison.Ordinal ) )
		{
			var message = "Food information unavailable.";
			ReadFoodInfo( caller, action[9..], ref message );
			return message;
		}
		if ( action is { Length: <= 103 } && action.StartsWith( "food ", StringComparison.Ordinal ) )
		{
			var message = "Food unavailable. Check your inventory and fullness.";
			PreviewMeal( caller, action[5..], ref message );
			return message;
		}
		if ( action is "volunteer" or "unvolunteer" or "volunteerstatus" )
		{
			var message = "Event volunteering unavailable.";
			VolunteerCommand( caller, action, ref message );
			return message;
		}
		if ( action is "eventstatus" or "eventjoin" or "eventleave" or "eventwait"
			or "eventstatus fr" or "eventjoin fr" or "eventleave fr" or "eventwait fr" )
		{
			var message = action.EndsWith( " fr", StringComparison.Ordinal ) ? "Inscription indisponible." : "Event attendance unavailable.";
			EventAttendance( caller, action[5..], ref message );
			return message;
		}
		if ( action is "roll 4" or "roll 6" or "roll 8" or "roll 10" or "roll 12" or "roll 20" or "roll 100" )
		{
			var message = "Dice unavailable.";
			RollSizedDie( caller, int.Parse( action[5..] ), now, ref message );
			return message;
		}
		if ( action == "roll" )
		{
			var message = "Dice unavailable.";
			RollDie( caller, now, ref message );
			return message;
		}
		if ( action is "clinics" or "clinics fr" )
		{
			var french = action == "clinics fr";
			var message = french ? "Clinique indisponible." : "Clinic unavailable.";
			ClinicDirectory( caller, french, ref message );
			return message;
		}
		if ( action is "clinic" or "clinic fr" or "treat" or "treat fr" )
		{
			var french = action is "clinic fr" or "treat fr";
			var message = french ? "Clinique indisponible." : "Clinic unavailable.";
			ClinicCommand( caller, action is "treat" or "treat fr", french, now, ref message );
			return message;
		}
		if ( action == "gestures" )
		{
			var message = "Gestures unavailable.";
			ReadGestures( caller, ref message );
			return message;
		}
		if ( action is { Length: <= 13 } && action.StartsWith( "gesture ", StringComparison.Ordinal ) )
		{
			var message = "Gestures are unavailable.";
			PerformGesture( caller, action[8..], now, ref message );
			return message;
		}
		if ( action is "activity" or "activitystatus" or "rest" or "reststatus" or "stoprest" or "restbenefit" )
		{
			var message = "Rest is disabled.";
			ActivityCommand( caller, action, now, ref message );
			return message;
		}
		if ( action == "tip" )
		{
			var message = "Tips are unavailable.";
			RequestTip( caller, ref message );
			return message;
		}
		if ( action == "who" )
		{
			var message = "Aim at a nearby player with a character name.";
			EnsureCharacterNames();
			if ( sessions.TryGetValue( caller.Id, out var current ) && current.Route == route )
				IdentifyCharacter( caller, ref message );
			return message;
		}
		if ( action is "namevisibility" or "namevisibility hide" or "namevisibility show" or "namevisibility default" )
		{
			var message = "Character name visibility unavailable.";
			EnsureCharacterNames();
			if ( sessions.TryGetValue( caller.Id, out var current ) && current.Route == route )
				NameVisibility( caller, action == "namevisibility" ? "status" : action[15..], ref message );
			return message;
		}
		if ( action is "name" or "clearname" || (action is { Length: <= 37 } && action.StartsWith( "name ", StringComparison.Ordinal )) )
		{
			var message = "Character names are disabled.";
			var requested = action.StartsWith( "name ", StringComparison.Ordinal ) ? action[5..] : null;
			CharacterNameCommand( caller, requested, action == "clearname", now, ref message );
			return message;
		}
		if ( action is { Length: 7 or 9 } && (action.StartsWith( "goals ", StringComparison.Ordinal ) || action.StartsWith( "goalsfr ", StringComparison.Ordinal )) )
		{
			var french = action.StartsWith( "goalsfr ", StringComparison.Ordinal );
			if ( !RpConfig.Current.Enabled( "Inventory" ) )
				return french ? "Inventaire désactivé." : "Inventory is disabled.";

			var message = french ? "Collections indisponibles." : "Collections unavailable.";
			if ( action.Length == (french ? 9 : 7) && action[^1] is >= '1' and <= '4' )
				ReadCollectionDirectory( caller, action[^1] - '0', french, ref message );
			return message;
		}
		if ( action is "tracked" or "trackedfr" or "untrack" or "untrackfr" )
		{
			var french = action is "trackedfr" or "untrackfr";
			var clear = action is "untrack" or "untrackfr";
			if ( !clear && !RpConfig.Current.Enabled( "Inventory" ) )
				return french ? "Inventaire désactivé." : "Inventory is disabled.";

			var message = french ? "Collection indisponible." : "Collection unavailable.";
			TrackCollection( caller, clear ? -1 : 0, french, ref message );
			return message;
		}
		if ( action is { Length: <= 15 } && action.IndexOf( ' ' ) is > 0 and var splitAt
			&& action[..splitAt] is "collection" or "collectionfr" or "missing" or "missingfr"
				or "sources" or "sourcesfr" or "track" or "trackfr" )
		{
			var command = action[..splitAt];
			var french = command is "collectionfr" or "missingfr" or "sourcesfr" or "trackfr";
			if ( !RpConfig.Current.Enabled( "Inventory" ) )
				return french ? "Inventaire désactivé." : "Inventory is disabled.";

			var number = action[(splitAt + 1)..];
			var message = french ? "Collection indisponible." : "Collection unavailable.";
			if ( int.TryParse( number, out var index ) && index is >= 1 and <= 12 && number == index.ToString() )
			{
				if ( command is "sources" or "sourcesfr" )
					ReadCollectionSources( caller, index, french, ref message );
				else if ( command is "track" or "trackfr" )
					TrackCollection( caller, index, french, ref message );
				else if ( command is "missing" or "missingfr" )
					ReadMissingItems( caller, index, french, ref message );
				else
					ReadCollectionGoal( caller, index, french, ref message );
			}
			return message;
		}
		if ( action is "myreports" or "myreports fr" )
		{
			var french = action == "myreports fr";
			var message = french ? "Signalements indisponibles." : "Reports unavailable.";
			if ( RpConfig.Current.Enabled( "Moderation" ) )
				ReadMyReports( caller, french, ref message );
			return message;
		}
		if ( action is { Length: <= 77 } && (action.StartsWith( "itemcount ", StringComparison.Ordinal )
			|| action.StartsWith( "itemcountfr ", StringComparison.Ordinal )) )
		{
			var french = action.StartsWith( "itemcountfr ", StringComparison.Ordinal );
			var message = french ? "Quantité indisponible." : "Item count unavailable.";
			if ( RpConfig.Current.Enabled( "Inventory" ) )
				ReadItemCount( caller, action[(french ? 12 : 10)..], french, ref message );
			return message;
		}
		if ( action is { Length: <= 63 } && (action.StartsWith( "invfind ", StringComparison.Ordinal )
			|| action.StartsWith( "invfindfr ", StringComparison.Ordinal )) )
		{
			var french = action.StartsWith( "invfindfr ", StringComparison.Ordinal );
			if ( !RpConfig.Current.Enabled( "Inventory" ) )
				return french ? "Inventaire désactivé." : "Inventory is disabled.";

			var start = french ? 10 : 8;
			var split = action.IndexOf( ' ', start );
			var invalid = french ? "Recherche invalide." : "Invalid inventory search.";
			if ( split <= start || split > start + 4 || action[start] == '0' ) return invalid;
			var number = action[start..split];
			var term = action[(split + 1)..];
			if ( !int.TryParse( number, out var page ) || page is < 1 or > 9999 || number != page.ToString()
				|| !InventorySearch.IsValidTerm( term ) ) return invalid;

			var message = french ? "Recherche indisponible." : "Inventory search unavailable.";
			FindInventory( caller, term, page, french, ref message );
			return message;
		}
		if ( action == "foodsuggest fr" )
		{
			var message = "Suggestions de nourriture indisponibles.";
			SuggestHeldFoodFrench( caller, ref message );
			return message;
		}
		if ( action == "foodsuggest" )
		{
			var message = "Food suggestions unavailable.";
			SuggestHeldFood( caller, ref message );
			return message;
		}
		if ( action is "remindon" or "remindoff" or "remindstatus" or "remindon fr" or "remindoff fr" or "remindstatus fr" )
		{
			var message = action.EndsWith( " fr", StringComparison.Ordinal ) ? "Rappels de satiété indisponibles." : "Fullness reminders unavailable.";
			NeedsReminderCommand( caller, action, ref message );
			return message;
		}
		if ( action == "needs fr" )
		{
			var message = "Les besoins sont désactivés.";
			ReadNeedsFrench( caller, now, ref message );
			return message;
		}
		if ( action == "needs" )
		{
			var message = "Needs are disabled.";
			ReadNeeds( caller, now, ref message );
			return message;
		}
		if ( action == "status" ) return route.Active ? "Aim at the drop and use rp deliver." : "Use rp help for commands.";
		if ( action == "help" )
			return "rp status | rp shift | rp name | rp needs | rp citizen | rp courier | Courier parcels: talk to a dispatcher on the city map.";
		if ( action is "courierwatch" or "courierwatchstatus" or "courierunwatch"
			or "courierwatch fr" or "courierwatchstatus fr" or "courierunwatch fr" )
		{
			var french = action.EndsWith( " fr", StringComparison.Ordinal );
			var request = french ? action[..^3] : action;
			var message = french ? "Alerte de livraison indisponible." : "Courier alert unavailable.";
			if ( request == "courierunwatch" || RpConfig.Current.Enabled( "Jobs" ) )
				CourierWatchCommand( caller, request, french, ref message );
			return message;
		}
		if ( action == "jobwatch" )
		{
			if ( !RpConfig.Current.Enabled( "Jobs" ) ) return "Jobs are disabled.";
			var message = "Job alerts unavailable.";
			ReadJobWatch( caller, ref message );
			return message;
		}
		if ( action is { Length: <= 78 } && action.StartsWith( "watchoptions ", StringComparison.Ordinal ) )
		{
			if ( !RpConfig.Current.Enabled( "Jobs" ) ) return "Jobs are disabled.";
			var message = "Job alerts unavailable.";
			ReadWatchOptions( caller, action[13..], ref message );
			return message;
		}
		if ( action is { Length: <= 81 } && action.StartsWith( "timedwatch ", StringComparison.Ordinal ) )
		{
			if ( !RpConfig.Current.Enabled( "Jobs" ) ) return "Jobs are disabled.";
			const string invalid = "Use timedwatch <seconds> <job ID>.";
			var split = action.IndexOf( ' ', 11 );
			if ( split is < 12 or > 15 || action[11] == '0' ) return invalid;
			var duration = action[11..split];
			var id = action[(split + 1)..];
			if ( !int.TryParse( duration, out var seconds ) || seconds is < 1 or > 3600
				|| duration != seconds.ToString() || id.Length is 0 or > 65 || id.Contains( ' ' ) ) return invalid;
			var message = "Job alerts unavailable.";
			TimedJobWatch( caller, id, seconds, ref message );
			return message;
		}
		if ( action == "unwatchjob" || (action is { Length: <= 74 } && action.StartsWith( "watchjob ", StringComparison.Ordinal )) )
		{
			var id = action == "unwatchjob" ? null : action[9..];
			if ( id is not null && !RpConfig.Current.Enabled( "Jobs" ) ) return "Jobs are disabled.";
			var message = "Job alerts unavailable.";
			JobWatchCommand( caller, id, ref message );
			return message;
		}
		if ( !RpConfig.Current.Enabled( "Jobs" ) ) return "Jobs are disabled.";
		if ( action is "runbest" or "runrules" or "runstart" or "runstatus" or "runcancel"
			or "runbest fr" or "runrules fr" or "runstart fr" or "runstatus fr" or "runcancel fr" )
		{
			var french = action.EndsWith( " fr", StringComparison.Ordinal );
			var message = french ? "Tournée indisponible." : "Courier run unavailable.";
			CourierRunCommand( caller, french ? action[..^3] : action, french, ref message );
			return message;
		}
		if ( action is "challengerules" or "challengerules fr" )
		{
			var french = action == "challengerules fr";
			var message = french ? "Défi de livraison indisponible." : "Courier challenge unavailable.";
			ReadChallengeRules( caller, french, ref message );
			return message;
		}
		if ( action is "challenge" or "challengestart" or "challengecancel"
			or "challenge fr" or "challengestart fr" or "challengecancel fr" )
		{
			var french = action.EndsWith( " fr", StringComparison.Ordinal );
			var message = french ? "Défi de livraison indisponible." : "Courier challenge unavailable.";
			CourierChallengeCommand( caller, french ? action[..^3] : action, french, now, ref message );
			return message;
		}
		if ( action == "shift" )
		{
			int? goal = null;
			ReadDeliveryGoal( ref goal );
			var progress = goal is int target
				? route.CompletedCount >= target ? $" Goal reached ({target})." : $" Goal: {route.CompletedCount}/{target}."
				: "";
			return $"Courier this session | Deliveries: {route.CompletedCount} | Earned: {DrnMoney.Text( route.EarnedTotal )}.{progress}";
		}
		if ( route.Ticket != ticket ) return "Your status changed. Check it and try again.";

		var player = FindLivePlayer( caller );
		if ( !player.IsValid() || !(player.Health > 0) || !player.Controller.IsValid()
			|| !IsCurrentPlayerData( player.PlayerData, caller ) ) return "Spawn before working.";

		var profile = profiles.Get( caller.Id );
		if ( action is "courier" or "citizen" )
			return SwitchBuiltinJob( caller, profile, action == "courier" ? JobId.Courier : JobId.Citizen );

		if ( action == "cancel" )
		{
			route.Cancel();
			return "Route cleared.";
		}
		if ( action is not ("start" or "deliver") ) return "Unknown command. Enter rp help.";
		if ( !IsBuiltinJobEnabled( JobId.Courier ) ) return "Courier unavailable.";
		if ( profile.Job != JobId.Courier ) return "Enter rp courier first.";
		if ( !RpConfig.Current.Enabled( "Economy" ) ) return "Deliveries are disabled.";
		if ( route.Active != (action == "deliver") ) return route.Active ? "Already carrying a parcel." : "Enter rp start first.";
		if ( action == "deliver" )
		{
			var remaining = route.RemainingSeconds( now );
			if ( remaining > 0 )
				return remaining == 1 ? "No payment. Wait 1 more second." : $"No payment. Wait {remaining} more seconds.";
		}

		var eye = player.EyeTransform;
		if ( !(eye.Position.Distance( player.WorldPosition ) <= 100) ) return "Stand on foot.";
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 901 )
			.IgnoreGameObjectHierarchy( player.GameObject ).Run();
		if ( !hit.Hit || hit.StartedSolid || !hit.Body.IsValid() || hit.Body.BodyType != PhysicsBodyType.Static
			|| !(hit.Normal.z >= 0.7f) ) return "Aim at clear, level ground.";

		var distance = eye.Position.Distance( hit.HitPosition );
		if ( action == "start" )
		{
			var seconds = 3;
			ReadDeliverySeconds( ref seconds );
			if ( !route.Start( ticket, profile, hit.HitPosition, distance, now, seconds ) )
				return "Aim at ground 300-900 units away.";

			// A delivery uses the distance measured at pickup, never the final handoff distance.
			var pickup = sessions[caller.Id];
			pickup.RunParcel = route.Ticket;
			pickup.RunDistance = distance;
			return seconds == 3
				? "Parcel collected. Walk to the marked coordinates and aim at the ground. Enter rp deliver."
				: $"Parcel collected. Wait at least {seconds} seconds from pickup. Aim at the marked drop and enter rp deliver.";
		}

		var deliverySession = sessions[caller.Id];
		var run = deliverySession.RunParcel == ticket ? deliverySession.Run : null;
		var pickupDistance = deliverySession.RunDistance;
		var pay = RpConfig.Current.DeliveryPay;
		if ( !route.Finish( ticket, profiles, caller.Id, distance, route.Destination.Distance( hit.HitPosition ), now, pay ) )
			return "No payment. Aim within 40 units of the drop at close range.";

		// The ordinary delivery has committed. Optional progress cannot change its payment or suppress observers.
		var deliveryReply = $"Delivered! Earned {DrnMoney.Text( pay )}.";
		try
		{
			var attempt = sessions.GetValueOrDefault( caller.Id )?.Challenge;
			var previousCount = attempt?.Count ?? 0;
			CountChallengeDelivery( caller, route, now );
			if ( attempt != null && attempt.Count > previousCount && sessions.GetValueOrDefault( caller.Id )?.Challenge == attempt )
				AppendChallengeProgress( caller, route, now, ref deliveryReply );
		}
		catch ( Exception ) { Log.Warning( "Courier challenge progress unavailable after delivery." ); }

		if ( run != null && sessions.GetValueOrDefault( caller.Id ) == deliverySession && deliverySession.Run == run )
		{
			try { AdvanceCourierRun( caller, route, run, pickupDistance, ref deliveryReply ); }
			catch ( Exception ) { Log.Warning( "Courier run progress unavailable after delivery." ); }
		}

		foreach ( var listener in deliveries.Publish( new DeliveryCompleted( profile.Account, ticket, pay ) ) )
			Log.Warning( $"Delivery observer {listener} failed after payment." );
		return deliveryReply;
	}

	// rp courier / rp citizen, and a business role's built-in job on duty (GameManager.BusinessDuty.Server.cs). The
	// caller has checked a ready profile and a live player.
	private string SwitchBuiltinJob( Connection caller, Profile profile, JobId job )
	{
		if ( !IsBuiltinJobEnabled( job ) ) return "Job unavailable.";
		if ( profile.Job == job && sessions[caller.Id].CustomJob is null ) return "Already employed here.";
		var previous = SessionJobId( profile, sessions[caller.Id] );
		var destination = Rp.Jobs.GetCanonicalId( job );
		var denied = false;
		CheckJobSwitch( profile.Account, destination, ref denied );
		if ( denied )
		{
			string notice = null;
			ReadJobRejoinNotice( profile.Account, destination, ref notice );
			return notice ?? "Job change unavailable. Try again later.";
		}
		if ( profile.Job != job && !profiles.Commit( caller.Id, profile, profile with { Job = job } ) ) return "Job unchanged.";
		sessions[caller.Id].ClearCustomJob();
		sessions[caller.Id].Route.Cancel();
		CommittedJobSwitch( profile.Account, previous, destination );
		return Rp.Jobs.GetAll().First( j => j.Id == job ).Description;
	}
}
