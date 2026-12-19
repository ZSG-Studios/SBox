#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext.Api;
using Sandbox;
using Sandbox.UI;

namespace CityExamples;

/// <summary>Attach to a private menu after spawn. Only explicit clicks request a host action.</summary>
public sealed class CharacterMenu : Panel
{
	private Panel owner, controls, review;
	private TextEntry draft;
	private TextEntry rejoinPage;
	private Label feedback;
	private IDisposable contribution;
	private IDisposable readiness;
	private Func<bool> readinessCurrent;
	private IDisposable uniformRequest;
	private IDisposable snapshotRequest;
	private Func<bool> snapshotCurrent;
	private Label snapshot;
	private Button clearDisplayed;
	private Button editDisplayed;
	private Panel renameReview;
	private Panel clearReview;
	private IDisposable clearRequest;
	private double clearStarted;
	private Func<bool> uniformCurrent;
	private Label uniformStatus;
	private Button uniformPreview;
	private IReadOnlyList<string> choices;
	private int index;
	private bool attached, french, multipleWordsOnly;
	private Func<bool> sameSpawn;
	private Func<bool> sameRoster;

	private static bool French => Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;
	private string T( string en, string fr ) => french ? fr : en;

	public static bool TryAttach( Panel parent, out CharacterMenu menu )
	{
		menu = null;
		if ( !parent.IsValid() || parent.IsDeleting || parent.Children.OfType<CharacterMenu>().Any()
			|| !Application.IsFocused || !Networking.IsActive || Networking.IsHost || Game.IsOnMenu ) return false;

		var scene = Game.ActiveScene;
		var manager = GameManager.Current;
		var local = Connection.Local;
		var session = local?.Id ?? Guid.Empty;
		var account = local?.SteamId.Value ?? 0;
		var pawn = Player.FindLocalPlayer();
		var data = pawn.IsValid() ? pawn.PlayerData : null;
		bool Current() => Networking.IsActive && !Networking.IsHost && !Game.IsOnMenu
			&& scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor && ReferenceEquals( Game.ActiveScene, scene )
			&& manager != null && ReferenceEquals( GameManager.Current, manager ) && manager.Scene == scene
			&& session != Guid.Empty && ReferenceEquals( Connection.Local, local ) && local.IsActive
			&& local.SteamId.Value == account
			&& local.Id == session && ReferenceEquals( Connection.Find( session ), local ) && Connection.All.Contains( local )
			&& pawn.IsValid() && pawn.Active && pawn.Health > 0 && pawn.Scene == scene
			&& ReferenceEquals( Player.FindLocalPlayer(), pawn ) && ReferenceEquals( pawn.Network.Owner, local )
			&& data.IsValid() && data.Active && data.Scene == scene && ReferenceEquals( pawn.PlayerData, data )
			&& ReferenceEquals( data.Network.Owner, local );

		if ( !Current() ) return false;
		var view = parent.AddChild<CharacterMenu>();
		try
		{
			view.owner = parent;
			view.sameSpawn = Current;
			if ( !CivilianNames.TryRegister( "canal.residents", new[] { "Maëlle Fortier", "Émile" }, out view.contribution ) )
				return false;
			view.Build();
			if ( !view.CurrentView() ) return false;
			view.attached = true;
			menu = view;
			return true;
		}
		finally
		{
			if ( menu is null ) view.Detach();
		}
	}

	private bool CurrentView() => this.IsValid() && !IsDeleting && owner.IsValid() && !owner.IsDeleting
		&& ReferenceEquals( Parent, owner ) && sameSpawn?.Invoke() == true
		&& draft.IsValid() && !draft.IsDeleting && ReferenceEquals( draft.Parent, this );

	public override void Tick()
	{
		base.Tick();
		if ( !attached ) return;
		if ( !CurrentView() ) { Detach(); return; }
		if ( french != French ) BuildControls();
		if ( readinessCurrent != null && !readinessCurrent() ) RetireReadiness();
		if ( uniformCurrent != null && !uniformCurrent() ) RetireUniform();
		if ( snapshotCurrent != null && !snapshotCurrent() ) RetireSnapshot();
		if ( clearReview != null && !FreshClearReview() )
		{
			Cancel();
			feedback.Text = T( "Review expired. Review the name again.", "Délai expiré. Vérifiez le nom à nouveau." );
		}
		if ( review != null && (!Application.IsFocused || !IsVisible) ) Cancel();
		if ( sameRoster != null && !sameRoster() ) RosterChanged();
	}

	private void RetireReadiness()
	{
		if ( readinessCurrent != null && feedback.IsValid() && !feedback.IsDeleting ) feedback.Text = "";
		readinessCurrent = null;
		readiness?.Dispose();
		readiness = null;
	}

	private void Release()
	{
		attached = false;
		RetireSnapshot();
		RetireUniform();
		RetireReadiness();
		sameSpawn = null;
		sameRoster = null;
		contribution?.Dispose();
		contribution = null;
		if ( draft.IsValid() && !draft.IsDeleting ) draft.OnTextEdited = null;
	}

	public void Detach()
	{
		Release();
		if ( this.IsValid() && !IsDeleting ) Delete( true );
	}

	public override void OnDeleted()
	{
		Release();
		base.OnDeleted();
	}

	private void Build()
	{
		Style.Set( "flex-direction:column; gap:8px; padding:16px; overflow:scroll; background-color:#142333; color:white; pointer-events:all;" );
		draft = AddChild<TextEntry>();
		draft.Multiline = false;
		draft.MaxLength = 33; // Detect overlong pastes instead of submitting a truncated valid name.
		draft.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		draft.OnTextEdited = _ => { if ( attached ) Cancel(); };
		draft.AddEventListener( "oncancel", () => { if ( attached ) Cancel(); } );
		choices = Suggestions();
		index = Math.Max( 0, Array.IndexOf( choices.ToArray(), "Maëlle Fortier" ) );
		BuildControls();
	}

	private void BuildControls()
	{
		var pageText = rejoinPage.IsValid() && !rejoinPage.IsDeleting && ReferenceEquals( rejoinPage.Parent, controls )
			? rejoinPage.Text : "1";
		RetireUniform();
		RetireSnapshot();
		Cancel();
		if ( controls.IsValid() ) controls.Delete( true );
		french = French;
		draft.Placeholder = T( "Character name", "Nom du personnage" );
		controls = AddChild<Panel>();
		controls.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
		var suggestion = controls.AddChild<Label>();
		feedback = controls.AddChild<Label>();
		var candidate = choices.Count == 0 ? null : choices[index];
		suggestion.Text = candidate is null ? T( "No matching suggestions.", "Aucune suggestion correspondante." )
			: "Suggestion · " + candidate;
		Click( controls, multipleWordsOnly ? T( "Show all suggestions", "Afficher toutes les suggestions" )
			: T( "Show multiword suggestions only", "Afficher uniquement les noms en plusieurs mots" ), () =>
		{
			multipleWordsOnly = !multipleWordsOnly;
			choices = Suggestions();
			index = Math.Max( 0, Array.IndexOf( choices.ToArray(), candidate ) );
			BuildControls();
		} );
		if ( candidate != null )
		{
			Click( controls, T( "Next suggestion", "Suggestion suivante" ), () =>
			{
				index = (index + 1) % choices.Count;
				BuildControls();
			} );
			Click( controls, T( "Copy suggestion to draft", "Copier dans le brouillon" ), () => draft.Text = candidate );
			Click( controls, T( "Check suggestion", "Vérifier la suggestion" ), () => Check( candidate ) );
		}
		Click( controls, T( "Check draft", "Vérifier le nom saisi" ), () => Check( draft.Text ) );
		Click( controls, T( "Check name rules", "Règles du nom" ), () => SocialActions.RequestCharacterNameRules( french ) );
		Click( controls, T( "Review initial RP name", "Vérifier le nom RP initial" ), ReviewInitialName );
		controls.AddChild<Label>().Text = T( "To rename, refresh your character card and edit the displayed name.",
			"Pour changer de nom, actualisez votre fiche et modifiez le nom affiché." );
		Click( controls, T( "Use server default for name visibility", "Visibilité du nom · Suivre le réglage du serveur" ),
			SocialActions.UseDefaultNameVisibility );
		Click( controls, T( "My report status", "État de mes signalements" ), () => ReportActions.RequestOwnStatus( french ) );
		controls.AddChild<Label>().Text = T( "Job return delays · 4 roles per page", "Délais de retour · 4 métiers par page" );
		var entry = rejoinPage = controls.AddChild<TextEntry>();
		entry.Multiline = false;
		entry.MaxLength = 5; // Retain one excess digit to reject overlong pastes.
		entry.Text = pageText;
		entry.Placeholder = T( "Page (1–9999)", "Page (1 à 9999)" );
		entry.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		Click( controls, T( "Check my delays on this page (F6)", "Voir mes délais sur cette page (F6)" ), () =>
		{
			if ( !ReferenceEquals( entry, rejoinPage ) || !entry.IsValid() || entry.IsDeleting || entry.Disabled
				|| !entry.IsVisible || !ReferenceEquals( entry.Parent, controls ) ) return;
			var text = entry.Text;
			if ( text is not { Length: >= 1 and <= 4 } || text.Any( c => c is < '0' or > '9' )
				|| !int.TryParse( text, out var page ) || page < 1 )
			{
				feedback.Text = T( "Enter a page from 1 to 9999.", "Saisissez une page de 1 à 9999." );
				return;
			}
			feedback.Text = JobActions.TryRequestMyJobRejoins( page, french )
				? T( "Check the private reply (F6).", "Consultez la réponse privée (F6)." )
				: T( "Job delay check unavailable.", "Vérification des délais indisponible." );
		} );
		Click( controls, T( "Choose a payment recipient", "Choisir un destinataire de paiement" ), ChooseRecipient );
		AddAppearance();
		Click( controls, T( "Refresh my character card", "Actualiser ma fiche de personnage" ), RefreshSnapshot );
		snapshot = controls.AddChild<Label>();
		snapshot.Tokenize = false;
	}

	private void RetireSnapshot()
	{
		snapshotCurrent = null;
		if ( renameReview != null && ReferenceEquals( review, renameReview ) ) Cancel();
		if ( editDisplayed.IsValid() && !editDisplayed.IsDeleting ) editDisplayed.Delete( true );
		editDisplayed = null;
		if ( clearReview != null && ReferenceEquals( review, clearReview ) ) Cancel();
		if ( clearDisplayed.IsValid() && !clearDisplayed.IsDeleting ) clearDisplayed.Delete( true );
		clearDisplayed = null;
		snapshotRequest?.Dispose();
		snapshotRequest = null;
		if ( snapshot.IsValid() && !snapshot.IsDeleting ) snapshot.Text = "";
	}

	private void RefreshSnapshot()
	{
		RetireSnapshot();
		var row = controls;
		var display = snapshot;
		var language = Game.Language?.SelectedCode;
		var sameJob = JobActions.CaptureCurrentJobVisit();
		Func<bool> active = () => attached && CurrentView() && sameJob() && ReferenceEquals( controls, row )
			&& row.IsValid() && !row.IsDeleting && ReferenceEquals( row.Parent, this )
			&& display.IsValid() && !display.IsDeleting && ReferenceEquals( display.Parent, row )
			&& Application.IsFocused && IsVisible && row.IsVisible && Game.Language?.SelectedCode == language;
		if ( !active() ) return;
		snapshotCurrent = active;
		bool Current() => ReferenceEquals( snapshotCurrent, active ) && active();
		display.Text = T( "Card requested. You can retry.", "Fiche demandée. Vous pouvez réessayer." );
		if ( !SocialActions.TryRequestCharacterSnapshot( (name, job, tint) =>
		{
			if ( !Current() ) return;
			snapshotRequest = null;
			var missing = T( "Unavailable", "Indisponible" );
			var look = AppearancePresets.TryGet( tint, out var preset ) ? Tint( preset ) : missing;
			display.Text = T( "Last check", "Dernière vérification" )
				+ T( " · RP name · ", " · Nom RP · " ) + (name.Length == 0 ? missing : name)
				+ T( " · Job · ", " · Métier · " ) + (job.Length == 0 ? missing : job)
				+ T( " · Tint · ", " · Teinte · " ) + look;
			if ( name.Length == 0 ) return;
			var card = display.Text;
			bool SameCard() => Current() && display.Text == card;
			editDisplayed = Click( row, T( "Edit displayed name", "Modifier le nom affiché" ), () =>
			{
				if ( SameCard() ) EditDisplayedName( name, SameCard );
			} );
			clearDisplayed = Click( row, T( "Review clearing my name", "Revoir le retrait du nom" ), () =>
			{
				if ( !SameCard() ) return;
				ReviewDisplayedName( name, SameCard );
			} );
		}, out snapshotRequest ) && Current() )
			display.Text = T( "Card unavailable.", "Fiche indisponible." );
	}

	private void EditDisplayedName( string expected, Func<bool> sameCard )
	{
		// A separate field keeps this edit out of the ordinary name submission path.
		BeginReview();
		var panel = renameReview = review;
		var edit = panel.AddChild<TextEntry>();
		edit.Multiline = false;
		edit.MaxLength = 33;
		edit.Text = expected;
		edit.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		var prompt = panel.AddChild<Label>();
		prompt.Tokenize = false;
		Button confirm = null;
		bool Current() => ReferenceEquals( review, panel ) && ReferenceEquals( renameReview, panel )
			&& sameCard() && edit.IsValid() && !edit.IsDeleting && !edit.Disabled && edit.IsVisible
			&& ReferenceEquals( edit.Parent, panel );
		void ResetConfirmation()
		{
			if ( !ReferenceEquals( renameReview, panel ) ) return;
			if ( confirm.IsValid() && !confirm.IsDeleting ) confirm.Delete( true );
			confirm = null;
			prompt.Text = "";
		}
		edit.OnTextEdited = _ => ResetConfirmation();
		Click( panel, T( "Cancel edit", "Annuler la modification" ), Cancel );
		Click( panel, T( "Review rename", "Vérifier la modification" ), () =>
		{
			if ( !Current() ) return;
			ResetConfirmation();
			var proposed = edit.Text;
			if ( proposed is not { Length: >= 3 and <= 32 } || proposed == expected )
			{
				prompt.Text = T( "Enter a different name of 3–32 characters.", "Saisissez un autre nom de 3 à 32 caractères." );
				return;
			}
			prompt.Text = T( $"Change “{expected}” to “{proposed}”?", $"Remplacer « {expected} » par « {proposed} » ?" );
			Button button = null;
			button = confirm = Click( panel, T( "Confirm rename", "Confirmer la modification" ), () =>
			{
				if ( !ReferenceEquals( confirm, button ) || !Current() || edit.Text != proposed ) return;
				ResetConfirmation();
				if ( !Current() || edit.Text != proposed ) return;
				if ( !SocialActions.TryRenameDisplayedCharacter( expected, proposed, french ) )
				{
					prompt.Text = T( "Check the name format.", "Vérifiez le format du nom." );
					return;
				}
				if ( !Current() ) return;
				RetireSnapshot();
				feedback.Text = T( "Check the private reply.", "Consultez la réponse privée." );
			} );
		} );
	}

	private bool FreshClearReview() => (RealTime.NowDouble - clearStarted) is >= 0 and < 10;

	private void ReviewDisplayedName( string name, Func<bool> sameCard )
	{
		BeginReview();
		var panel = clearReview = review;
		clearStarted = RealTime.NowDouble;
		var prompt = panel.AddChild<Label>();
		prompt.Tokenize = false;
		prompt.Text = T( "Checking the displayed name…", "Vérification du nom affiché…" );
		var reviewedVersion = Guid.Empty;
		bool Current() => ReferenceEquals( clearReview, panel ) && ReferenceEquals( review, panel )
			&& panel.IsValid() && !panel.IsDeleting && ReferenceEquals( panel.Parent, this )
			&& sameCard() && FreshClearReview();
		Click( panel, T( "Cancel", "Annuler" ), () =>
		{
			if ( !ReferenceEquals( clearReview, panel ) ) return;
			var abandon = reviewedVersion != Guid.Empty && Current();
			Cancel();
			if ( abandon && sameCard() && FreshClearReview() )
				SocialActions.TryAbandonNameClear( reviewedVersion );
		} );
		void Reviewed( Guid version )
		{
			if ( !Current() ) return;
			if ( version == Guid.Empty )
			{
				Cancel();
				feedback.Text = T( "Clear unavailable. Refresh your card before retrying.",
					"Retrait indisponible. Actualisez votre fiche avant de réessayer." );
				return;
			}
			reviewedVersion = version;
			prompt.Text = T( $"Clear the session name “{name}”?", $"Retirer le nom de session « {name} » ?" );
			Click( panel, T( "Confirm clear", "Confirmer le retrait" ), () =>
			{
				if ( !Current() ) return;
				Cancel();
				if ( !sameCard() || !FreshClearReview() ) return;
				RetireSnapshot();
				if ( !attached || !CurrentView() || french != French ) return;
				if ( SocialActions.TryConfirmNameClear( version, french ) )
					feedback.Text = T( "Check the private reply.", "Consultez la réponse privée." );
			} );
		}
		if ( !SocialActions.TryRequestDisplayedNameClearReview( name, Reviewed, out clearRequest ) )
			Reviewed( Guid.Empty );
	}

	private void BeginReview()
	{
		review = AddChild<Panel>();
		review.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
	}

	private readonly record struct Member( Connection Actor, Guid Session, long Account, string Name, bool Active, bool Host )
	{
		internal static Member Capture( Connection player ) => new( player, player.Id, player.SteamId.Value,
			player.DisplayName, player.IsActive && ReferenceEquals( Connection.Find( player.Id ), player ), player.IsHost );
	}

	private static string RecipientLabel( string name, string id, string[] eligible )
	{
		var suffix = id[^4..];
		while ( suffix.Length < id.Length && eligible.Any( other => other != id && other.EndsWith( suffix, StringComparison.Ordinal ) ) )
			suffix = id[(id.Length - suffix.Length - 1)..];
		var literal = new string( (name ?? "").Where( c => !char.IsControl( c )
			&& char.GetUnicodeCategory( c ) != System.Globalization.UnicodeCategory.Format ).Take( 32 ).ToArray() );
		if ( literal.Length > 0 && char.IsHighSurrogate( literal[^1] ) ) literal = literal[..^1];
		return $"…{suffix} · {literal}";
	}

	private void RosterChanged()
	{
		Cancel();
		feedback.Text = T( "Player list changed. Choose again.", "La liste des joueurs a changé. Choisissez à nouveau." );
	}

	private void ChooseRecipient()
	{
		var local = Connection.Local;
		var roster = new Dictionary<Guid, Member>();
		foreach ( var player in Connection.All )
			if ( !roster.TryAdd( player.Id, Member.Capture( player ) ) ) { RosterChanged(); return; }

		// Keep the exact inputs to every label stable, including connections excluded as duplicates.
		bool Unchanged()
		{
			if ( roster.Count != Connection.All.Count || !ReferenceEquals( local, Connection.Local ) ) return false;
			foreach ( var player in Connection.All )
				if ( !roster.TryGetValue( player.Id, out var prior ) || !ReferenceEquals( prior.Actor, player )
					|| prior != Member.Capture( player ) ) return false;
			return true;
		}

		const long individualBase = 0x0110000100000000L;
		var players = roster.Values.GroupBy( p => p.Account ).Where( g => g.Count() == 1 ).Select( g => g.First() )
			.Where( p => p.Active && !p.Host && p.Session != Guid.Empty && p.Session != local.Id
				&& p.Account != local.SteamId.Value && p.Account > individualBase && p.Account <= individualBase + uint.MaxValue )
			.OrderBy( p => p.Account ).ToArray();
		var ids = players.Select( p => p.Account.ToString( System.Globalization.CultureInfo.InvariantCulture ) ).ToArray();
		if ( !Unchanged() ) { RosterChanged(); return; }
		if ( players.Length == 0 ) { RecipientUnavailable(); return; }
		BeginReview();
		sameRoster = Unchanged;
		Click( review, T( "Cancel", "Annuler" ), Cancel );
		for ( int i = 0; i < players.Length; i++ )
		{
			var player = players[i];
			var id = ids[i];
			var label = RecipientLabel( player.Name, id, ids );
			bool Online() => attached && CurrentView() && french == French && Unchanged()
				&& ReferenceEquals( Connection.Find( player.Session ), player.Actor )
				&& RecipientLabel( player.Actor.DisplayName, id, ids ) == label;
			Click( review, T( "Select • ", "Choisir • " ) + label, () =>
			{
				Cancel();
				if ( !Online() ) { RosterChanged(); return; }
				BeginReview();
				sameRoster = Unchanged;
				review.AddChild<Label>().Text = T( "Recipient • ", "Destinataire • " ) + label;
				Click( review, T( "Cancel", "Annuler" ), Cancel );
				Click( review, T( "Open Payments", "Ouvrir les paiements" ), () =>
				{
					if ( !Online() ) { RosterChanged(); return; }
					if ( CityGuide.TryOpenPaymentRecipient( id ) ) Cancel();
					else feedback.Text = T( "Payments unavailable. Try again.", "Paiements indisponibles. Réessayez." );
				} );
			} );
		}
	}

	private void RecipientUnavailable() => feedback.Text = T( "No matching player online. Choose again.",
		"Aucun joueur correspondant en ligne. Choisissez à nouveau." );

	private string Tint( AppearancePreset preset )
	{
		if ( preset.Id == 0 ) return T( "Original", "Tenue d’origine" );
		var hue = preset.Hue switch
		{
			"sky_blue" => T( "Sky blue", "Bleu ciel" ),
			"sage" => T( "Sage", "Sauge" ),
			"terracotta" => T( "Terracotta", "Terre cuite" ),
			"plum" => T( "Plum", "Prune" ),
			"amber" => T( "Amber", "Ambre" ),
			"rose" => "Rose",
			_ => preset.Hue
		};
		return hue + (preset.Intensity == 1f ? T( " · full", " · intense" ) : T( " · light", " · légère" ));
	}

	/// <summary>Optional immediate invalidation in addition to the host's job revision.</summary>
	public void NotifyJobChanged() => RetireUniform();

	private void RetireUniform()
	{
		uniformCurrent = null;
		uniformRequest?.Dispose();
		uniformRequest = null;
		if ( uniformPreview.IsValid() && !uniformPreview.IsDeleting ) uniformPreview.Delete( true );
		uniformPreview = null;
		if ( uniformStatus.IsValid() && !uniformStatus.IsDeleting ) uniformStatus.Text = "";
	}

	private void CheckUniform()
	{
		RetireUniform();
		var row = controls;
		var language = Game.Language?.SelectedCode;
		var status = uniformStatus;
		var sameJob = JobActions.CaptureCurrentJobVisit();
		Func<bool> active = () => attached && CurrentView() && sameJob() && ReferenceEquals( controls, row )
			&& row.IsValid() && !row.IsDeleting && ReferenceEquals( row.Parent, this )
			&& status.IsValid() && !status.IsDeleting && ReferenceEquals( status.Parent, row )
			&& Application.IsFocused && IsVisible && row.IsVisible && language == Game.Language?.SelectedCode;
		uniformCurrent = active;
		bool Current()
		{
			if ( !ReferenceEquals( uniformCurrent, active ) ) return false;
			if ( active() ) return true;
			RetireUniform();
			return false;
		}
		if ( !Current() ) return;
		var unavailable = T( "Job tint unavailable.", "Teinte du métier indisponible." );
		status.Text = T( "Job tint requested. You can retry.", "Teinte demandée. Vous pouvez réessayer." );
		if ( !JobActions.TryRequestCurrentUniformTint( french, result =>
		{
			if ( !Current() ) return;
			uniformRequest = null;
			if ( result is not { } preset )
			{
				status.Text = unavailable;
				return;
			}
			status.Text = T( "Job tint at last check · ", "Teinte du métier au dernier contrôle · " ) + Tint( preset );
			uniformPreview = Click( row, T( "Preview job tint · ", "Aperçu de la teinte du métier · " ) + Tint( preset ), () =>
			{
				if ( !Current() ) return;
				if ( AppearancePresets.TryPreview( preset.Id ) ) RetireUniform();
				else if ( Current() ) feedback.Text = T( "Preview unavailable.", "Aperçu indisponible." );
			} );
		}, out uniformRequest ) && Current() ) status.Text = unavailable;
	}

	private void AddAppearance()
	{
		var row = controls;
		var hasApplied = AppearancePresets.TryGetApplied( out var applied );
		row.AddChild<Label>().Text = T( "Applied · ", "Teinte appliquée · " )
			+ (hasApplied ? Tint( applied ) : T( "Unavailable", "Indisponible" ));
		Click( row, T( "Refresh tints", "Actualiser les teintes" ), BuildControls );
		Click( row, T( "Check tint eligibility (F6)", "Vérifier l’accès aux teintes (F6)" ), () =>
		{
			var requested = AppearancePresets.TryRequestStatus( french );
			if ( !attached || !CurrentView() || !ReferenceEquals( controls, row ) || french != French ) return;
			feedback.Text = requested ? T( "Check the private reply (F6).", "Consultez la réponse privée (F6)." )
				: T( "Status unavailable.", "État indisponible." );
		} );
		AddFavorite( 1 );
		AddFavorite( 2 );
		Click( row, T( "Check current job tint", "Vérifier la teinte du métier actuel" ), CheckUniform );
		uniformStatus = row.AddChild<Label>();

		void AddFavorite( int slot )
		{
			var hasFavorite = AppearancePresets.TryGetPreferred( slot, out var expected );
			row.AddChild<Label>().Text = T( $"Favorite {slot} · ", $"Teinte préférée {slot} · " )
				+ (hasFavorite ? Tint( expected ) : T( "None available", "Aucune disponible" ));
			if ( !hasApplied || !hasFavorite ) return;

			bool SameTints() => AppearancePresets.TryGetApplied( out var current ) && current == applied
				&& AppearancePresets.TryGetPreferred( slot, out var favorite ) && favorite == expected;

			Click( row, T( $"Check favorite {slot} readiness", $"Vérifier la disponibilité de la teinte préférée {slot}" ), () =>
			{
				if ( !SameTints() ) { BuildControls(); return; }
				var language = Game.Language?.SelectedCode;
				Func<bool> active = () => attached && CurrentView() && ReferenceEquals( controls, row )
					&& row.IsValid() && !row.IsDeleting && ReferenceEquals( row.Parent, this )
					&& IsVisible && row.IsVisible && Application.IsFocused
					&& feedback.IsValid() && !feedback.IsDeleting && french == French
					&& language == Game.Language?.SelectedCode && SameTints();
				readinessCurrent = active;
				feedback.Text = T( "Check requested. You can retry.", "Vérification demandée. Vous pouvez réessayer." );
				if ( !AppearancePresets.TryRequestTintReadiness( expected.Id, ( allowed, wait ) =>
				{
					if ( !ReferenceEquals( readinessCurrent, active ) || !active() ) return;
					readiness = null;
					var policy = allowed ? T( "Allowed", "Autorisée" ) : T( "Unavailable", "Indisponible" );
					feedback.Text = T( $"Favorite {slot} · {policy} · {wait} ms remaining at check",
						$"Teinte préférée {slot} · {policy} · Délai restant au contrôle · {wait} ms" );
				}, out readiness ) && ReferenceEquals( readinessCurrent, active ) && active() )
					feedback.Text = T( "Check unavailable. Try again.", "Vérification indisponible. Réessayez." );
			} );

			void Preview( AppearancePreset choice )
			{
				if ( !SameTints() )
				{
					if ( attached && CurrentView() && ReferenceEquals( controls, row ) ) BuildControls();
					return;
				}
				if ( !attached || !CurrentView() || !ReferenceEquals( controls, row ) || french != French ) return;
				var opened = choice == expected
					? AppearancePresets.TryPreviewPreferred( slot, expected )
					: AppearancePresets.TryPreview( choice.Id );
				if ( !attached || !CurrentView() || !ReferenceEquals( controls, row ) ) return;
				BuildControls();
				if ( !opened ) feedback.Text = T( "Preview unavailable. Open the editor manually.",
					"Aperçu indisponible. Ouvrez l’éditeur manuellement." );
			}

			var title = T( $"Preview favorite {slot}", $"Aperçu de la teinte préférée {slot}" );
			Click( row, title, () => Preview( expected ) );
			if ( !AppearancePresets.TryGetPair( expected.Id, out var full, out var light )
				|| (expected != full && expected != light) ) return;
			var alternate = expected == full ? light : full;
			Click( row, T( $"Preview alternative {slot} · ", $"Aperçu de la variante {slot} · " )
				+ Tint( alternate ), () => Preview( alternate ) );
		}
		Click( row, T( "Open appearance editor", "Ouvrir l’éditeur d’apparence" ), () =>
		{
			var opened = AppearancePresets.TryOpenEditor();
			if ( !attached || !CurrentView() || !ReferenceEquals( controls, row ) ) return;
			if ( opened ) BuildControls();
			else feedback.Text = T( "Editor unavailable.", "Éditeur indisponible." );
		} );
	}

	private IReadOnlyList<string> Suggestions() => multipleWordsOnly
		? CivilianNames.GetMultipleWordSuggestions() : CivilianNames.GetAll();

	private void Check( string name )
	{
		feedback.Text = SocialActions.TryCheckCharacterName( name, french )
			? T( "Check the private reply. No reservation.", "Voir la réponse privée. Aucune réservation." )
			: T( "Use a valid name of 3–32 characters.", "Saisissez un nom valide de 3 à 32 caractères." );
	}

	private void ReviewInitialName()
	{
		var text = draft.Text;
		if ( text is not { Length: >= 3 and <= 32 } )
		{
			feedback.Text = T( "Enter 3–32 characters.", "Saisissez de 3 à 32 caractères." );
			return;
		}
		// Each confirmation owns a distinct panel, even after editing back to identical text.
		BeginReview();
		var preview = review.AddChild<Label>();
		preview.Tokenize = false;
		preview.Text = T( "Set only if you have no RP name · ", "Définir uniquement si vous n’avez aucun nom RP · " ) + text;
		Click( review, T( "Cancel", "Annuler" ), Cancel );
		Click( review, T( "Confirm initial name", "Confirmer le nom initial" ), () =>
		{
			Cancel();
			if ( !attached || !CurrentView() || french != French || draft.Text != text ) return;
			if ( !SocialActions.TrySetFirstCharacterName( text, french ) )
			{
				feedback.Text = T( "Use a valid name of 3–32 characters.", "Saisissez un nom valide de 3 à 32 caractères." );
				return;
			}
			RetireSnapshot();
			feedback.Text = T( "Check the private reply.", "Consultez la réponse privée." );
		} );
	}

	private void Cancel()
	{
		RetireReadiness();
		sameRoster = null;
		var old = review;
		review = null;
		renameReview = null;
		clearReview = null;
		clearRequest?.Dispose();
		clearRequest = null;
		if ( old.IsValid() && !old.IsDeleting ) old.Delete( true );
		if ( feedback.IsValid() ) feedback.Text = "";
	}

	private Button Click( Panel row, string title, Action activate )
	{
		var button = row.AddChild<Button>();
		button.Text = title;
		button.Style.Set( "background-color:#245967; color:white; padding:10px; flex-shrink:0; pointer-events:all; cursor:pointer;" );
		button.AddEventListener( "onclick", () =>
		{
			if ( !attached ) return;
			if ( !CurrentView() ) { Detach(); return; }
			if ( !ReferenceEquals( row, controls ) && !ReferenceEquals( row, review ) ) return;
			if ( french != French ) { BuildControls(); return; }
			if ( !Application.IsFocused || !button.IsValid() || button.IsDeleting || button.Disabled
				|| !ReferenceEquals( button.Parent, row ) || !ReferenceEquals( row.Parent, this )
				|| button.AncestorsAndSelf.Any( p => p.IsDeleting || !p.IsVisible || p.HasClass( "disabled" ) ) ) return;
			var latest = Suggestions();
			if ( !choices.SequenceEqual( latest, StringComparer.Ordinal ) )
			{
				choices = latest;
				index = 0;
				BuildControls();
				feedback.Text = T( "Suggestions changed. Choose again.", "Suggestions modifiées. Choisissez à nouveau." );
				return;
			}
			if ( ReferenceEquals( row, controls ) ) Cancel();
			if ( !attached || !CurrentView() || french != French
				|| (!ReferenceEquals( row, controls ) && !ReferenceEquals( row, review )) ) return;
			activate();
		} );
		return button;
	}
}
#endif
