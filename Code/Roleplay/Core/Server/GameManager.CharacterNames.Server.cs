using DarkRPNext;

public sealed partial class GameManager
{
	private readonly CharacterNames characterNames = new();
	private readonly CharacterNameConfig characterNamePolicy = new();
	private bool characterNamesLoaded;

	partial void EnsureCharacterNames()
	{
		if ( characterNamesLoaded || !Application.IsDedicatedServer ) return;
		characterNamesLoaded = true;
		characterNamePolicy.TryReload( out _ );
	}

	partial void LeaveCharacterName( Guid session ) => characterNames.Leave( session );

	[ConCmd( "rp_character_name_check", ConVarFlags.Server | ConVarFlags.Admin, Help = "Check whether one active account has a session RP name." )]
	public static void CheckSessionNameCommand( Connection caller, string account ) =>
		InspectSessionName( caller, account, null );

	[ConCmd( "rp_character_name_reset", ConVarFlags.Server | ConVarFlags.Admin, Help = "Clear a session RP name only if it exactly matches the quoted current name." )]
	public static void ResetSessionNameCommand( Connection caller, string account, string expected ) =>
		InspectSessionName( caller, account, expected ?? string.Empty );

	private static void InspectSessionName( Connection caller, string account, string expected )
	{
		bool Operator() => Application.IsDedicatedServer && Networking.IsHost && caller?.IsHost == true && !Game.IsOnMenu;
		if ( !Operator() || Current is not { } manager || !manager.OwnsActiveScene() ) return;

		const string unavailable = "Session name check unavailable. No changes made.";
		if ( account is not { Length: >= 1 and <= 19 } || account[0] == '0'
			|| !account.All( c => c is >= '0' and <= '9' ) || !long.TryParse( account, out var id )
			|| (expected is not null && !CharacterNameConfig.ValidLabel( expected )) )
		{
			Log.Warning( unavailable );
			return;
		}

		var matches = Connection.All.Where( peer => peer.IsActive && peer.SteamId.Value == id ).Take( 2 ).ToArray();
		if ( matches.Length != 1 || !manager.ProfileReady( matches[0] ) )
		{
			Log.Warning( unavailable );
			return;
		}

		var owner = matches[0];
		var recipient = owner.Id;
		var scene = manager.Scene;
		var admission = manager.sessions[recipient];
		var loaded = RpConfig.EnsureLoaded();
		var settings = RpConfig.Current;
		if ( loaded && settings.Enabled( "Characters" ) ) manager.EnsureCharacterNames();
		if ( !Operator() || !manager.OwnsActiveScene() ) return;
		if ( !loaded || !ReferenceEquals( settings, RpConfig.Current ) || !settings.Enabled( "Characters" )
			|| !manager.characterNamePolicy.AllowOperatorReset || !manager.ProfileReady( owner )
			|| !ReferenceEquals( manager.sessions[owner.Id], admission ) || !owner.IsActive || owner.SteamId.Value != id
			|| !ReferenceEquals( Connection.Find( owner.Id ), owner ) || !Connection.All.Contains( owner )
			|| Connection.All.Any( peer => peer.IsActive && peer.SteamId.Value == id && !ReferenceEquals( peer, owner ) ) )
		{
			Log.Warning( unavailable );
			return;
		}

		if ( expected is null )
		{
			Log.Info( manager.characterNames.Get( owner.Id ) is null ? "No session RP name set." : "Session RP name set." );
			return;
		}
		if ( !manager.characterNames.TryOperatorReset( owner.Id, expected ) )
		{
			Log.Warning( "Session RP name did not match. No changes made." );
			return;
		}
		Log.Info( "Session RP name cleared." );
		bool CurrentResetRecipient() => manager.CurrentNameReader( owner, recipient, id, admission, scene, settings )
			&& manager.characterNamePolicy.AllowOperatorReset
			&& !Connection.All.Any( peer => peer.IsActive && peer.SteamId.Value == id && !ReferenceEquals( peer, owner ) )
			&& manager.characterNames.Get( recipient ) is null;
		manager.ReplyIfCurrent( owner, "An operator cleared your session RP name.", CurrentResetRecipient );
	}

	private void ShowCharacterNameRules( Connection caller, bool french ) =>
		ReadCharacterNamePolicy( caller, french, null );

	private bool BeginCharacterNameRequest( Connection caller, out double now, Guid clearVersion = default )
	{
		now = Time.NowDouble;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( caller ) ) return false;
		var session = sessions[caller.Id];
		bool CurrentReader() => ProfileReady( caller ) && ReferenceEquals( sessions[caller.Id], session )
			&& caller.IsActive && ReferenceEquals( Connection.Find( caller.Id ), caller ) && Connection.All.Contains( caller );

		if ( !CurrentReader() || !double.IsFinite( now ) ) return false;
		if ( now < session.NextRequest && !characterNames.MatchesClearReview( caller.Id, session, clearVersion, now ) ) return false;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !CurrentReader() || !RpConfig.Current.Enabled( "Characters" ) ) return false;
		var settings = RpConfig.Current;
		EnsureCharacterNames();
		return CurrentReader() && ReferenceEquals( settings, RpConfig.Current ) && settings.Enabled( "Characters" );
	}

	private bool CurrentNameReader( Connection caller, Guid recipient, long account, Session admission, Scene scene,
		RpSettings settings ) => Application.IsDedicatedServer && Networking.IsHost && Current == this
		&& Scene == scene && ProfileReady( caller ) && !Game.IsOnMenu && !scene.IsEditor
		&& caller.IsActive && caller.Id == recipient && caller.SteamId.Value == account
		&& ReferenceEquals( Connection.Find( recipient ), caller ) && Connection.All.Contains( caller )
		&& ReferenceEquals( sessions.GetValueOrDefault( recipient ), admission ) && ReferenceEquals( admission.Owner, caller )
		&& ReferenceEquals( settings, RpConfig.Current ) && settings?.Enabled( "Characters" ) == true;

	private void SendNameClearReview( Connection caller, Guid request, string expected = null )
	{
		if ( request == Guid.Empty || Current != this || caller is null ) return;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var scene = Scene;
		if ( !sessions.TryGetValue( recipient, out var admission ) || !BeginCharacterNameRequest( caller, out _ ) ) return;
		var settings = RpConfig.Current;
		if ( !CurrentNameReader( caller, recipient, account, admission, scene, settings ) ) return;
		var now = Time.NowDouble;
		var enabled = characterNamePolicy.Enabled;
		var clear = characterNamePolicy.AllowClear;
		var cooldown = characterNamePolicy.CooldownSeconds;
		var name = characterNames.Get( recipient );
		var eligible = enabled && clear && characterNames.RemainingSeconds( recipient, now, cooldown ) == 0;
		// Only the legacy review omits expected. A mismatch retires any earlier version too.
		if ( expected is not null )
			eligible = eligible && expected.Length is >= 1 and <= 32
				&& !string.IsNullOrWhiteSpace( expected )
				&& string.Equals( name, expected, StringComparison.Ordinal );
		var version = characterNames.ReviewClear( recipient, admission, now, eligible );
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentNameReader( caller, recipient, account, admission, scene, settings )
				|| enabled != characterNamePolicy.Enabled || clear != characterNamePolicy.AllowClear
				|| cooldown != characterNamePolicy.CooldownSeconds
				|| !string.Equals( name, characterNames.Get( recipient ), StringComparison.Ordinal ) ) return;
			// A stable refusal has no version to validate. Delivery leaves a live review available for confirmation.
			if ( version != Guid.Empty && !characterNames.MatchesClearReview( recipient, admission, version, Time.NowDouble ) ) return;
			ReceiveNameClearReview( recipient, request, version );
		}
	}

	private void AbandonNameClear( Connection caller, Guid version )
	{
		if ( version == Guid.Empty || Current != this || !Application.IsDedicatedServer || !Networking.IsHost
			|| Game.IsOnMenu || Scene.IsEditor || caller is not { IsActive: true } || !ProfileReady( caller )
			|| !ReferenceEquals( Connection.Find( caller.Id ), caller ) || !Connection.All.Contains( caller ) ) return;

		// Cancellation can immediately follow review. Only the matching admission and version are consumed.
		characterNames.MatchesClearReview( caller.Id, sessions[caller.Id], version, Time.NowDouble, consume: true );
	}

	private void ConfirmNameClear( Connection caller, Guid version, bool french )
	{
		if ( version == Guid.Empty || Current != this || !BeginNameFeedback( caller, out _, out var currentAuthor, version )
			|| Current != this ) return;

		var now = Time.NowDouble;
		var session = sessions[caller.Id];
		if ( !characterNames.MatchesClearReview( caller.Id, session, version, now, consume: true ) )
		{
			ReplyIfCurrent( caller, french ? "Vérifiez de nouveau la suppression du nom." : "Review the name clear again.", currentAuthor );
			return;
		}

		var message = french ? "Les noms de personnage sont désactivés." : "Character names are disabled.";
		CharacterNameCommand( caller, null, true, now, ref message, french );
		ReplyIfCurrent( caller, message, currentAuthor );
	}

	private string ClearCurrentCharacterName( Guid sessionId, double now, bool french )
	{
		if ( !characterNamePolicy.Enabled )
			return french ? "Les noms de personnage sont désactivés." : "Character names are disabled.";
		if ( !characterNamePolicy.AllowClear )
			return french ? "La suppression du nom de personnage est désactivée." : "Clearing your character name is disabled.";

		return characterNames.TryClear( sessionId, now, characterNamePolicy.CooldownSeconds, out var reason )
			? (french ? "Nom de personnage effacé pour cette session." : "Character name cleared for this session.")
			: CharacterNameError( reason, french );
	}

	// Pin the author before loading policy. Delivery must never repeat the request gate or the action.
	private bool BeginNameFeedback( Connection caller, out double now, out Func<bool> currentAuthor, Guid clearVersion = default )
	{
		now = default;
		currentAuthor = null;
		if ( caller is null ) return false;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var scene = Scene;
		if ( !sessions.TryGetValue( recipient, out var admission )
			|| !BeginCharacterNameRequest( caller, out now, clearVersion ) ) return false;
		var settings = RpConfig.Current;
		currentAuthor = () => CurrentNameReader( caller, recipient, account, admission, scene, settings );
		return true;
	}

	private void SetFirstCharacterName( Connection caller, string draft, bool french )
	{
		if ( Current != this || Game.IsOnMenu || Scene.IsEditor || !BeginNameFeedback( caller, out var now, out var currentAuthor )
			|| Current != this || Game.IsOnMenu || Scene.IsEditor ) return;

		// The card may have been unnamed before the policy callbacks ran.
		if ( characterNames.Get( caller.Id ) is not null )
		{
			ReplyIfCurrent( caller, french ? "Un nom est déjà défini. Actualisez votre fiche de personnage avant de le modifier."
				: "A name is already set. Refresh your character card before changing it.", currentAuthor );
			return;
		}

		var message = french ? "Les noms de personnage sont désactivés." : "Character names are disabled.";
		CharacterNameCommand( caller, draft ?? string.Empty, false, now, ref message, french );
		ReplyIfCurrent( caller, message, currentAuthor );
	}

	private void RenameDisplayedCharacter( Connection caller, string expected, string draft, bool french )
	{
		if ( Current != this || Game.IsOnMenu || Scene.IsEditor || !BeginNameFeedback( caller, out var now, out var currentAuthor )
			|| Current != this || Game.IsOnMenu || Scene.IsEditor ) return;

		// Compare after policy callbacks. A missing card value must never become a first-name submission.
		if ( expected is not { Length: >= 1 and <= 32 } || string.IsNullOrWhiteSpace( expected )
			|| !string.Equals( characterNames.Get( caller.Id ), expected, StringComparison.Ordinal ) )
		{
			ReplyIfCurrent( caller, french ? "Actualisez votre fiche de personnage avant de modifier le nom."
				: "Refresh your character card before changing the name.", currentAuthor );
			return;
		}

		var message = french ? "Les noms de personnage sont désactivés." : "Character names are disabled.";
		CharacterNameCommand( caller, draft ?? string.Empty, false, now, ref message, french );
		ReplyIfCurrent( caller, message, currentAuthor );
	}

	// RequestCharacterNameChange: SetFirstCharacterName (expected "") or RenameDisplayedCharacter, plus a structured result.
	private void ChangeCharacterNameReviewed( Connection caller, Guid request, string expected, string draft )
	{
		if ( request == Guid.Empty || Current != this || Game.IsOnMenu || Scene.IsEditor
			|| !BeginNameFeedback( caller, out var now, out var currentAuthor ) || Current != this ) return;

		var current = characterNames.Get( caller.Id );
		DrnNameRefusal code;
		var waitMs = 0;
		string message;
		if ( expected.Length == 0 ? current is not null
			: (expected.Length > 32 || string.IsNullOrWhiteSpace( expected ) || !string.Equals( current, expected, StringComparison.Ordinal )) )
		{
			code = DrnNameRefusal.NotAllowed;
			message = current is not null && expected.Length == 0
				? "A name is already set. Refresh your character card before changing it."
				: "Refresh your character card before changing the name.";
		}
		else
		{
			message = "Character names are disabled.";
			CharacterNameCommand( caller, draft, false, now, ref message, false, out code, out waitMs );
		}
		ReplyIfCurrent( caller, message, currentAuthor );
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !currentAuthor() ) return;
			ReceiveCharacterNameResult( caller.Id, request, code == DrnNameRefusal.None, (int)code, waitMs );
		}
	}

	private void ChangeCharacterName( Connection caller, string draft, bool clear, bool french )
	{
		if ( !BeginNameFeedback( caller, out var now, out var currentAuthor ) ) return;
		var message = french ? "Les noms de personnage sont désactivés." : "Character names are disabled.";
		CharacterNameCommand( caller, draft, clear, now, ref message, french );
		ReplyIfCurrent( caller, message, currentAuthor );
	}

	// Only candidate names are subject to reservation. Existing names remain readable and clearable.
	private string ReservedNameRefusal( string candidate, bool french ) =>
		candidate is { Length: >= 3 and <= 32 } && characterNamePolicy.IsReserved( candidate )
			? (french ? "Ce nom de personnage est indisponible." : "That character name is unavailable.")
			: null;

	private void ReadCharacterNamePolicy( Connection caller, bool french, string draft, Guid? request = null )
	{
		if ( request == Guid.Empty || caller is null ) return;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var scene = Scene;
		if ( !sessions.TryGetValue( recipient, out var admission ) || !BeginCharacterNameRequest( caller, out var now ) ) return;
		var settings = RpConfig.Current;
		bool CurrentReader() => CurrentNameReader( caller, recipient, account, admission, scene, settings );
		if ( !CurrentReader() ) return;
		var originalName = characterNames.Get( recipient );
		if ( request.HasValue ) draft ??= string.Empty;
		var enabled = characterNamePolicy.Enabled;
		var clear = characterNamePolicy.AllowClear;
		var cooldown = characterNamePolicy.CooldownSeconds;
		var words = characterNamePolicy.RequireMultipleWords;
		var remaining = characterNames.RemainingSeconds( recipient, now, cooldown );
		bool CurrentPolicy()
		{
			if ( !CurrentReader() || enabled != characterNamePolicy.Enabled || clear != characterNamePolicy.AllowClear
				|| words != characterNamePolicy.RequireMultipleWords || cooldown != characterNamePolicy.CooldownSeconds ) return false;
			var deliveredAt = Time.NowDouble;
			return double.IsFinite( deliveredAt ) && deliveredAt >= now
				&& string.Equals( originalName, characterNames.Get( recipient ), StringComparison.Ordinal )
				&& remaining == characterNames.RemainingSeconds( recipient, deliveredAt, cooldown );
		}

		var wait = remaining is int seconds ? $"{seconds} s" : (french ? "indisponible" : "unavailable");
		if ( draft is not null )
		{
			var refusal = enabled && remaining.HasValue ? ReservedNameRefusal( draft, french ) : null;
			CharacterNames.DraftStatus? checkedDraft = null;
			bool CurrentDraft() => CurrentPolicy() && (!enabled || remaining is null
				|| (ReservedNameRefusal( draft, french ) == refusal
					&& (!checkedDraft.HasValue || characterNames.CheckDraft( recipient, draft, words ) == checkedDraft.Value)));
			void SendDraft( string status, int delay )
			{
				if ( request is not Guid nonce ) return;
				using ( Rpc.FilterInclude( caller ) )
					if ( CurrentDraft() ) ReceiveNameDraft( recipient, nonce, status, delay );
			}

			if ( !enabled || remaining is null )
			{
				if ( request.HasValue ) SendDraft( "unavailable", -1 );
				else ReplyIfCurrent( caller, french ? "Vérification du nom indisponible." : "Name check unavailable.", CurrentDraft );
				return;
			}

			if ( refusal is not null )
			{
				if ( request.HasValue ) SendDraft( "reserved", -1 );
				else ReplyIfCurrent( caller, refusal, CurrentDraft );
				return;
			}

			var check = characterNames.CheckDraft( recipient, draft, words );
			checkedDraft = check;
			if ( request.HasValue )
			{
				var status = check switch
				{
					CharacterNames.DraftStatus.NeedsWords => "words",
					CharacterNames.DraftStatus.Unchanged => "unchanged",
					CharacterNames.DraftStatus.Taken => "taken",
					CharacterNames.DraftStatus.Available => "available",
					_ => "invalid"
				};
				SendDraft( status, remaining.Value );
				return;
			}

			var result = check switch
			{
				CharacterNames.DraftStatus.NeedsWords => CharacterNameError( CharacterNames.WordRule, french ),
				CharacterNames.DraftStatus.Unchanged => french ? "C’est déjà votre nom." : "This is already your name.",
				CharacterNames.DraftStatus.Taken => french ? "Ce nom est déjà pris." : "That name is already taken.",
				CharacterNames.DraftStatus.Available => french ? "Nom disponible, sans réservation." : "Name available. No reservation made.",
				_ => french
					? "Utilisez de 3 à 32 caractères : lettres latines avec espaces, traits d’union ou apostrophes entre les lettres."
					: "Use 3–32 characters: Latin letters with spaces, hyphens or apostrophes between letters."
			};
			ReplyIfCurrent( caller, result + (french ? $" Délai restant : {wait}" : $" Rename wait remaining: {wait}"), CurrentDraft );
			return;
		}

		var rule = words ? " | " + CharacterNameError( CharacterNames.WordRule, french ) : "";
		ReplyIfCurrent( caller, french
			? $"Noms de personnage : {(enabled ? "activés" : "désactivés")} | Effacement autorisé : {(clear ? "oui" : "non")} | Délai restant : {wait}{rule}"
			: $"Character names: {(enabled ? "enabled" : "disabled")} | Clearing allowed: {(clear ? "yes" : "no")} | Rename wait remaining: {wait}{rule}", CurrentPolicy );
	}

	private static string CharacterNameError( string error, bool french ) => !french ? error : error switch
	{
		CharacterNames.WordRule => "Utilisez au moins deux mots séparés par un espace.",
		"You have no character name to clear." => "Vous n’avez aucun nom de personnage à effacer.",
		"Please wait before changing your character name." => "Patientez avant de changer de nom de personnage.",
		"That character name is already taken." => "Ce nom est déjà pris.",
		"Use 3–32 Latin letters with optional spaces, hyphens or apostrophes between letters." =>
			"Utilisez de 3 à 32 caractères : lettres latines avec espaces, traits d’union ou apostrophes entre les lettres.",
		_ => "Les noms de personnage sont indisponibles."
	};

	partial void CharacterNameCommand( Connection owner, string requested, bool clear, double now, ref string message ) =>
		CharacterNameCommand( owner, requested, clear, now, ref message, false );

	private void CharacterNameCommand( Connection owner, string requested, bool clear, double now, ref string message, bool french ) =>
		CharacterNameCommand( owner, requested, clear, now, ref message, french, out _, out _ );

	// The refusal code and wait feed the structured result (ChangeCharacterNameReviewed); the text is unchanged.
	private void CharacterNameCommand( Connection owner, string requested, bool clear, double now, ref string message, bool french,
		out DrnNameRefusal refusalCode, out int waitMs )
	{
		refusalCode = DrnNameRefusal.Unavailable;
		waitMs = 0;
		if ( !Application.IsDedicatedServer || !sessions.TryGetValue( owner.Id, out var session ) ) return;
		EnsureCharacterNames();
		if ( !characterNamePolicy.Enabled ) refusalCode = DrnNameRefusal.NotAllowed;
		if ( !characterNamePolicy.Enabled || !ProfileReady( owner )
			|| !sessions.TryGetValue( owner.Id, out var current ) || current != session ) return;
		if ( clear )
		{
			message = ClearCurrentCharacterName( owner.Id, now, french );
			refusalCode = DrnNameRefusal.None;
			return;
		}

		if ( ReservedNameRefusal( requested, french ) is { } refusal )
		{
			message = refusal;
			refusalCode = DrnNameRefusal.Taken;
			return;
		}

		if ( requested is not null && !characterNames.TrySet( owner.Id, requested, now,
			characterNamePolicy.CooldownSeconds, out var error, characterNamePolicy.RequireMultipleWords ) )
		{
			message = CharacterNameError( error, french );
			refusalCode = error switch
			{
				"That character name is already taken." => DrnNameRefusal.Taken,
				"Please wait before changing your character name." => DrnNameRefusal.Cooldown,
				CharacterNames.WordRule or "Use 3–32 Latin letters with optional spaces, hyphens or apostrophes between letters."
					=> DrnNameRefusal.Invalid,
				_ => DrnNameRefusal.Unavailable,
			};
			if ( error == "Please wait before changing your character name."
				&& characterNames.RemainingSeconds( owner.Id, now, characterNamePolicy.CooldownSeconds ) is int seconds && seconds > 0 )
			{
				message += french ? $" Délai restant : {seconds} s." : $" Remaining wait: {seconds} s.";
				waitMs = seconds * 1000;
			}
			return;
		}

		refusalCode = DrnNameRefusal.None;
		message = characterNames.Get( owner.Id ) is { } name
			? (french ? $"Nom de personnage : {name} (cette session)." : $"Character name: {name} (this session).")
			: "No character name yet. Choose one in the city guide.";
	}
}
