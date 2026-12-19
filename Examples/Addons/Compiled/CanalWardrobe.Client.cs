#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext.Api;
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;

namespace CityExamples;

/// <summary>
/// Bind from the post-spawn menu after Player.FindLocalPlayer() and its data are ready.
/// Rebuild on each respawn. Supply keyboard-accessible buttons that return their own removal
/// handles and a visible status line. Use a non-modal menu that leaves the city overlay free.
/// Dispose before rebuilding, changing sessions or unloading. Only Apply in the editor commits a preview.
/// </summary>
public sealed class CanalWardrobe : IDisposable
{
	private readonly List<IDisposable> buttons = new();
	private bool active;
	private Func<bool> sameSpawn;

	internal bool IsCurrent => active && sameSpawn();
	internal (AppearancePreset Before, int? PreviewId)? LastEditorVisit { get; private set; }
	internal static bool FrenchSelected =>
		Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;

	// Coverage blocks input only. Never discard a valid visit or queue a preview for later.
	internal static bool CanActivate()
	{
		var scene = Game.ActiveScene;
		return Application.IsFocused && scene.IsValid() && !scene.IsDestroyed
			&& InputFocus.Current is not TextEntry && InputFocus.Next is not TextEntry
			&& !scene.GetAllComponents<CityOverlay>().Any() && !scene.GetAllComponents<ReportPanel>().Any();
	}

	public CanalWardrobe( bool french, Func<string, Action, IDisposable> addButton, Action<string> showStatus )
		: this( french, addButton, showStatus, null ) { }

	internal CanalWardrobe( bool french, Func<string, Action, IDisposable> addButton, Action<string> showStatus,
		Func<string, int, IDisposable> addHue )
	{
		var local = Connection.Local;
		var sessionId = local?.Id ?? Guid.Empty;
		var account = local?.SteamId.Value;
		var manager = GameManager.Current;
		var scene = Game.ActiveScene;
		var pawn = Player.FindLocalPlayer();
		var data = pawn.IsValid() ? pawn.PlayerData : null;
		if ( local is null || sessionId == Guid.Empty || manager is null || !data.IsValid()
			|| !AppearancePresets.TryGetApplied( out var onEntry ) || !SameSpawn() )
		{
			showStatus( french ? "Ouvrez ce menu après votre apparition." : "Open this menu after spawning." );
			return;
		}

		bool SameSpawn() => Networking.IsActive && !Networking.IsHost && !Game.IsOnMenu
			&& scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor && manager.Scene == scene
			&& ReferenceEquals( Connection.Local, local ) && local.IsActive && local.Id == sessionId && local.SteamId.Value == account
			&& ReferenceEquals( Connection.Find( sessionId ), local ) && Connection.All.Contains( local )
			&& ReferenceEquals( GameManager.Current, manager ) && ReferenceEquals( Game.ActiveScene, scene )
			&& ReferenceEquals( Player.FindLocalPlayer(), pawn ) && pawn.IsValid() && data.IsValid()
			&& pawn.Active && pawn.Health > 0 && pawn.Scene == scene && data.Active && data.Scene == scene
			&& ReferenceEquals( pawn.Network.Owner, local ) && ReferenceEquals( data.Network.Owner, local )
			&& ReferenceEquals( pawn.PlayerData, data );

		sameSpawn = SameSpawn;

		// The API validates the current roster. This menu additionally belongs to one exact spawn.
		bool Current( out AppearancePreset applied )
		{
			applied = default;
			if ( !active ) return false;
			if ( AppearancePresets.TryGetApplied( out applied ) && SameSpawn() && active ) return true;
			Dispose();
			return false;
		}

		void Bind( string text, Func<bool> open, int? presetId = null, bool mark = true )
		{
			var handle = addButton( text, () =>
			{
				if ( !active || !CanActivate() || !Current( out var before ) ) return;
				var opened = open();
				if ( !Current( out _ ) ) return;
				if ( opened )
				{
					// Keep the pre-open synchronized tint across refreshes while replication catches up.
					LastEditorVisit = (before, presetId);
					showStatus( FrenchSelected ? "Au retour, actualisez la teinte appliquée."
						: "When you return, refresh the applied tint." );
				}
				else if ( CanActivate() )
					showStatus( FrenchSelected ? "Aperçu indisponible. Vérifiez vos vêtements compatibles et les menus ouverts."
						: "Preview unavailable. Check for compatible clothing and close other menus." );
			} );
			buttons.Add( handle ?? throw new InvalidOperationException( "Missing menu registration." ) );
			if ( mark && handle is CanalWardrobePanel.Entry entry ) entry.PresetId = presetId;
		}

		// These are stable catalog IDs, including the intensity. Never index GetAll() by ID.
		void Choice( int id, string label )
		{
			Bind( (french ? "Aperçu • " : "Preview • ") + label,
				() => AppearancePresets.TryGet( id, out var preset ) && AppearancePresets.TryPreview( preset.Id ), id );
		}

		var catalog = AppearancePresets.GetAll();
		void Pair( string hue, string label )
		{
			var seed = catalog.FirstOrDefault( preset => preset.Hue == hue );
			if ( addHue != null )
			{
				// Match the literal key in the private job brief even when the label is localized.
				buttons.Add( addHue( (french ? "Choisir • " : "Choose • ") + label + $" ({hue})", seed.Id ) );
				return;
			}
			if ( !AppearancePresets.TryGetPair( seed.Id, out var full, out var light ) ) return;
			Choice( full.Id, label + (french ? " · intense" : " · full") );
			Choice( light.Id, label + (french ? " · légère" : " · light") );
		}

		try
		{
			// Capture the approved outfit when this menu binds, even if the player later changes tint.
			Bind( french ? "Aperçu • Tenue à l’ouverture du menu" : "Preview • Outfit when this menu opened",
				() => AppearancePresets.TryPreview( onEntry.Id ), onEntry.Id, mark: false );
			Pair( "sky_blue", french ? "Aube sur le canal · bleu ciel" : "Canal dawn · sky blue" );
			Pair( "sage", french ? "Jardin des quais · sauge" : "Quayside garden · sage" );
			Pair( "terracotta", french ? "Toits du marché · terre cuite" : "Market rooftops · terracotta" );
			Pair( "plum", french ? "Crépuscule au port · prune" : "Harbor dusk · plum" );
			Pair( "amber", french ? "Lanternes du pont · ambre" : "Bridge lanterns · amber" );
			Pair( "rose", french ? "Fleurs du canal · rose" : "Canal blossoms · rose" );
			Choice( 0, french ? "Tenue d’origine" : "Original outfit" );
			Bind( french ? "Retour à l’éditeur" : "Return to editor", AppearancePresets.TryOpenEditor );
			active = true;
			Current( out _ ); // A registration callback may have replaced the pawn.
		}
		catch
		{
			ReleaseButtons();
			throw;
		}
	}

	internal bool TryPreviewChoice( AppearancePreset expected )
	{
		if ( !IsCurrent || !CanActivate() || !AppearancePresets.TryGetApplied( out var before )
			|| !AppearancePresets.TryGet( expected.Id, out var exact ) || exact != expected || exact.Id == 0
			|| !IsCurrent || !AppearancePresets.TryPreview( exact.Hue, light: exact.Intensity == 0.5f ) || !IsCurrent ) return false;
		LastEditorVisit = (before, exact.Id);
		return true;
	}

	internal bool TryPreviewPrevious( AppearancePreset before, AppearancePreset expected )
	{
		if ( !IsCurrent || !CanActivate() || LastEditorVisit is not { } visit || visit.Before != before
			|| !AppearancePresets.TryGetApplied( out var applied ) || applied != expected || applied == before
			|| !AppearancePresets.TryGet( before.Id, out var exact ) || exact != before || !IsCurrent ) return false;

		if ( !AppearancePresets.TryPreview( exact.Id ) || !IsCurrent ) return false;
		LastEditorVisit = (applied, exact.Id);
		return true;
	}

	public void Dispose()
	{
		if ( ReleaseButtons() is { } error ) throw new InvalidOperationException( "Menu removal failed.", error );
	}

	private Exception ReleaseButtons()
	{
		active = false;
		LastEditorVisit = null;
		sameSpawn = null;
		Exception failure = null;
		while ( buttons.Count > 0 )
		{
			var last = buttons.Count - 1;
			var handle = buttons[last];
			buttons.RemoveAt( last );
			try { handle.Dispose(); }
			catch ( Exception error ) { failure ??= error; }
		}
		return failure;
	}
}

/// <summary>Use CanalWardrobePanel.TryAttach(parent, french, out var menu) after spawn.
/// Choose a hue to reveal its two strengths. Only a separate preview click opens the editor.
/// Refresh applied tint after an editor visit to offer both current session favorites again.
/// Call menu.Detach() before hiding the parent, reattaching or unloading.</summary>
public sealed class CanalWardrobePanel : Panel
{
	internal sealed class Entry( Button button, string title ) : IDisposable
	{
		internal int? PresetId { get; set; }
		internal bool Mark( int? applied )
		{
			if ( !button.IsValid() || button.IsDeleting ) return false;
			button.Text = (applied.HasValue && PresetId == applied ? "✓ " : "") + title;
			return true;
		}
		public void Dispose()
		{
			if ( button.IsValid() && !button.IsDeleting ) button.Delete( true );
		}
	}

	private Panel owner;
	private CanalWardrobe binding;
	private readonly List<Entry> entries = new();
	private Label status;
	private IDisposable refreshButton;
	private Button characterCard;
	private Button uniformCheck;
	private Button uniformLookup;
	private IDisposable uniformRequest;
	private Func<bool> uniformVisit;
	private string uniformHint;
	private Button previousButton;
	private readonly Button[] favoriteButtons = new Button[2];
	private Button swapButton;
	private bool refreshFavoritesWhenVisible;
	private (AppearancePreset First, AppearancePreset Second, string Language)? shownFavorites;
	private Entry fullChoice, lightChoice;
	private readonly List<(Button Button, int Seed)> hues = new();
	private Button paletteToggle;
	private IDisposable paletteRequest;
	private object paletteVisit;
	private bool paletteFrench;
	private IReadOnlyList<AppearancePreset> permitted;
	private bool pairFrench;
	private Button uniformButton;
	private int? uniformId;
	private bool uniformFrench;
	private bool retired;

	private bool Current => this.IsValid() && !IsDeleting && owner.IsValid() && !owner.IsDeleting
		&& ReferenceEquals( Parent, owner ) && binding?.IsCurrent == true;

	public static bool TryAttach( Panel parent, out CanalWardrobePanel menu ) =>
		TryAttach( parent, CanalWardrobe.FrenchSelected, out menu );

	public static bool TryAttach( Panel parent, bool french, out CanalWardrobePanel menu )
	{
		menu = null;
		if ( !parent.IsValid() || parent.IsDeleting || !AppearancePresets.TryGetApplied( out _ ) ) return false;
		foreach ( var previous in parent.Children.OfType<CanalWardrobePanel>().ToArray() )
		{
			// Refuse duplicate live visits, including a panel still under construction.
			if ( !previous.retired && (previous.binding is null || previous.Current) ) return false;
			previous.Detach();
		}
		if ( !parent.IsValid() || parent.IsDeleting || parent.Children.OfType<CanalWardrobePanel>().Any() ) return false;

		var local = Connection.Local;
		var manager = GameManager.Current;
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() ) return false;
		var data = pawn.PlayerData;
		var view = parent.AddChild<CanalWardrobePanel>();
		try
		{
			view.owner = parent;
			view.Style.Set( "flex-direction:column; gap:8px; padding:14px; overflow:scroll; background-color:#142333; color:white; pointer-events:all;" );
			view.status = view.AddChild<Label>();
			view.status.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
			view.paletteToggle = view.CreateButton( PaletteTitle( french ), view.TogglePalette );
			view.binding = new CanalWardrobe( french, view.AddChoice, view.ShowNotice, view.AddHue );
			if ( !view.Current || !ReferenceEquals( Connection.Local, local ) || !ReferenceEquals( GameManager.Current, manager )
				|| !ReferenceEquals( Player.FindLocalPlayer(), pawn ) || !ReferenceEquals( pawn.PlayerData, data ) ) return false;
			view.refreshButton = view.AddChoice( french ? "Actualiser la teinte appliquée" : "Refresh applied tint", () => view.RefreshApplied() );
			view.characterCard = view.CreateButton( french ? "Consulter ma fiche de personnage (F6)"
				: "Read my character card (F6)", view.ReadCharacterCard );
			view.uniformCheck = view.CreateButton( french ? "Vérifier l’uniforme de mon métier (F6)"
				: "Check my current job uniform (F6)", view.CheckCurrentUniform );
			view.uniformLookup = view.CreateButton( french ? "Chercher la teinte de mon métier"
				: "Find my current job tint", view.FindCurrentUniform );
			if ( !view.RefreshApplied() ) return false;
			menu = view;
			return true;
		}
		finally
		{
			if ( menu is null ) view.Detach();
		}
	}

	private void ReadCharacterCard()
	{
		if ( !Current || !CanalWardrobe.CanActivate() ) return;
		SocialActions.RequestMyCharacterCard( CanalWardrobe.FrenchSelected );
	}

	private void CheckCurrentUniform()
	{
		if ( !Current || !CanalWardrobe.CanActivate() ) return;
		// The host resolves the current job. Leave suggested looks and preview history untouched.
		AppearancePresets.TryRequestCurrentJobUniform( CanalWardrobe.FrenchSelected );
	}

	private void FindCurrentUniform()
	{
		if ( !Current || !CanalWardrobe.CanActivate() ) return;
		RetireUniform();
		var french = uniformFrench = CanalWardrobe.FrenchSelected;
		var unavailable = french ? "Teinte du métier indisponible." : "Job tint unavailable.";
		var sameJob = JobActions.CaptureCurrentJobVisit();
		if ( !sameJob() ) { status.Text = unavailable; return; }
		uniformVisit = sameJob;
		if ( !JobActions.TryRequestCurrentUniformTint( french, preset =>
		{
			if ( !ReferenceEquals( uniformVisit, sameJob ) ) return;
			uniformRequest = null;
			if ( !Current || !sameJob() || french != CanalWardrobe.FrenchSelected || !CanalWardrobe.CanActivate() )
			{
				RetireUniform();
				return;
			}
			// Only offer a separate preview button. The reply never opens the editor.
			if ( !OfferSuggestedTint( preset?.Id, sameJob ) ) { status.Text = unavailable; return; }
			uniformHint = french ? "Choisissez l’aperçu pour essayer cette teinte." : "Choose preview to try this tint.";
			status.Text = uniformHint;
		}, out uniformRequest ) )
		{
			RetireUniform();
			status.Text = unavailable;
		}
	}

	/// <summary>Supply the suggestion for this visit only. Pass null on withdrawal.
	/// Replacing the button never opens the editor or changes the player's outfit.</summary>
	public bool OfferSuggestedTint( int? presetId ) => OfferSuggestedTint( presetId, null );

	private bool OfferSuggestedTint( int? presetId, Func<bool> sameJob )
	{
		RetireUniform();
		if ( !Current || sameJob?.Invoke() == false || presetId is not int id || id == 0 || !AppearancePresets.TryGet( id, out var preset ) )
			return false;

		uniformVisit = sameJob;
		uniformId = id;
		var french = uniformFrench = CanalWardrobe.FrenchSelected;
		var label = (french ? "Aperçu de la tenue suggérée • " : "Preview suggested uniform • ") + Describe( preset, french );
		Button source = null;
		source = CreateButton( label, () =>
		{
			if ( !ReferenceEquals( source, uniformButton ) || uniformId != id
				|| french != CanalWardrobe.FrenchSelected || !CanalWardrobe.CanActivate() ) return;
			if ( sameJob?.Invoke() == false ) { RetireUniform(); return; }
			var opened = binding.TryPreviewChoice( preset );
			if ( !Current ) { ShowUnavailable(); return; }
			if ( !ReferenceEquals( source, uniformButton ) ) return;
			ShowNotice( opened
				? (french ? "Vérifiez la tenue dans l’éditeur avant de l’appliquer." : "Review the look in the editor before applying.")
				: (french ? "Aperçu indisponible." : "Preview unavailable.") );
		} );
		uniformButton = source;
		return true;
	}

	private void RetireUniform()
	{
		uniformVisit = null;
		if ( uniformHint != null && status.IsValid() && !status.IsDeleting && status.Text == uniformHint ) status.Text = "";
		uniformHint = null;
		uniformRequest?.Dispose();
		uniformRequest = null;
		var old = uniformButton;
		uniformButton = null;
		uniformId = null;
		if ( old.IsValid() && !old.IsDeleting ) old.Delete( true );
	}

	private static string PaletteTitle( bool french ) => french ? "Couleurs autorisées uniquement" : "Permitted colors only";

	private void TogglePalette()
	{
		if ( !Current || !CanalWardrobe.CanActivate() ) return;
		if ( paletteVisit != null ) { ClearPalette(); return; }
		var visit = paletteVisit = new object();
		var french = paletteFrench = CanalWardrobe.FrenchSelected;
		paletteToggle.Text = french ? "Annuler la demande de couleurs" : "Cancel palette request";
		if ( !AppearancePresets.TryRequestPermittedPresets( choices =>
		{
			if ( !Current || !ReferenceEquals( visit, paletteVisit ) ) return;
			if ( !CanalWardrobe.CanActivate() || french != CanalWardrobe.FrenchSelected )
			{
				ClearPalette();
				return;
			}
			RetirePair();
			permitted = choices;
			UpdateHues();
			paletteToggle.Text = choices.Count == 1
				? (french ? "Origine uniquement • Tout afficher" : "Original only • Show all")
				: (french ? "Palette filtrée • Tout afficher" : "Filtered palette • Show all");
		}, out paletteRequest ) )
		{
			ClearPalette();
			paletteToggle.Text = french ? "Palette indisponible • Réessayer" : "Palette unavailable • Retry";
		}
	}

	private void ClearPalette()
	{
		paletteVisit = null;
		paletteRequest?.Dispose();
		paletteRequest = null;
		if ( permitted != null )
		{
			permitted = null;
			RetirePair();
			UpdateHues();
		}
		paletteToggle.Text = PaletteTitle( CanalWardrobe.FrenchSelected );
	}

	private bool Offered( AppearancePreset preset ) => permitted == null || permitted.Contains( preset );

	private void UpdateHues()
	{
		foreach ( var (button, seed) in hues )
		{
			if ( !button.IsValid() || button.IsDeleting ) continue;
			bool visible = AppearancePresets.TryGetPair( seed, out var full, out var light )
				&& (Offered( full ) || Offered( light ));
			button.Disabled = !visible;
			button.Style.Display = visible ? DisplayMode.Flex : DisplayMode.None;
		}
	}

	private IDisposable AddHue( string label, int seedId )
	{
		var button = CreateButton( label, () => SelectHue( seedId ) );
		hues.Add( (button, seedId) );
		button.Disabled = !AppearancePresets.TryGetPair( seedId, out _, out _ );
		return new Entry( button, label );
	}

	private void SelectHue( int seedId )
	{
		if ( !Current || !CanalWardrobe.CanActivate() ) return;
		if ( paletteVisit != null && paletteFrench != CanalWardrobe.FrenchSelected ) { ClearPalette(); return; }
		RetirePair();
		if ( !AppearancePresets.TryGetPair( seedId, out var full, out var light ) ) return;
		var french = pairFrench = CanalWardrobe.FrenchSelected;
		Entry Strength( AppearancePreset preset )
		{
			var label = (french ? "Aperçu • " : "Preview • ") + Describe( preset, french );
			Entry entry = null;
			var button = CreateButton( label, () =>
			{
				if ( entry == null || (!ReferenceEquals( entry, fullChoice ) && !ReferenceEquals( entry, lightChoice ))
					|| !CanalWardrobe.CanActivate() || french != CanalWardrobe.FrenchSelected ) return;
				var opened = binding.TryPreviewChoice( preset );
				if ( !Current ) { ShowUnavailable(); return; }
				ShowNotice( opened
					? (french ? "Au retour, actualisez la teinte appliquée." : "When you return, refresh the applied tint.")
					: (french ? "Aperçu indisponible." : "Preview unavailable.") );
			} );
			entry = new Entry( button, label ) { PresetId = preset.Id };
			entries.Add( entry );
			return entry;
		}
		if ( Offered( full ) ) fullChoice = Strength( full );
		if ( Offered( light ) ) lightChoice = Strength( light );
		if ( AppearancePresets.TryGetApplied( out var applied ) && Current )
		{
			fullChoice?.Mark( applied.Id );
			lightChoice?.Mark( applied.Id );
		}
	}

	private void RetirePair()
	{
		var full = fullChoice;
		var light = lightChoice;
		fullChoice = lightChoice = null;
		if ( full != null ) { entries.Remove( full ); full.Dispose(); }
		if ( light != null ) { entries.Remove( light ); light.Dispose(); }
	}

	private IDisposable AddChoice( string text, Action click )
	{
		var button = CreateButton( text, click );
		var entry = new Entry( button, text );
		entries.Add( entry );
		return entry;
	}

	private Button CreateButton( string text, Action click )
	{
		var button = AddChild<Button>();
		button.Text = text;
		button.Style.Set( "background-color:#245967; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		button.AddEventListener( "onclick", () =>
		{
			if ( !Current ) { ShowUnavailable(); return; }
			if ( button.IsValid() && !button.IsDeleting && !button.Disabled && Application.IsFocused
				&& ReferenceEquals( button.Parent, this )
				&& !button.AncestorsAndSelf.Any( p => p.IsDeleting || !p.IsVisible || p.HasClass( "disabled" ) ) ) click();
		} );
		return button;
	}

	private void RetirePrevious()
	{
		var old = previousButton;
		previousButton = null;
		if ( old.IsValid() && !old.IsDeleting ) old.Delete( true );
	}

	private void RetireFavorites()
	{
		refreshFavoritesWhenVisible = false;
		shownFavorites = null;
		var old = swapButton;
		swapButton = null;
		if ( old.IsValid() && !old.IsDeleting ) old.Delete( true );
		for ( int slot = 1; slot <= favoriteButtons.Length; slot++ ) RetireFavorite( slot );
	}

	private static (AppearancePreset First, AppearancePreset Second, string Language) ReadFavorites()
	{
		AppearancePresets.TryGetPreferred( 1, out var first );
		AppearancePresets.TryGetPreferred( 2, out var second );
		return (first, second, Game.Language?.SelectedCode);
	}

	// Rebuild only the saved looks. Keep the before/after comparison and palette intact.
	private void RefreshFavorites()
	{
		RetireFavorites();
		if ( !Current || !CanalWardrobe.CanActivate() ) return;
		var french = CanalWardrobe.FrenchSelected;
		var pair = ReadFavorites();
		if ( !Current ) return;
		shownFavorites = pair;
		if ( pair.First.Id != 0 ) OfferFavorite( 1, pair.First, french );
		if ( pair.Second.Id != 0 ) OfferFavorite( 2, pair.Second, french );
		if ( !AppearancePresets.TryCapturePreferredSwap( out var first, out var second, out var swap )
			|| first != pair.First || second != pair.Second || !Current ) return;

		Button source = null;
		source = CreateButton( french ? "Permuter les favoris enregistrés 1 et 2" : "Swap saved favorites 1 and 2", () =>
		{
			if ( !ReferenceEquals( source, swapButton ) || !CanalWardrobe.CanActivate() ) return;
			if ( pair.Language == Game.Language?.SelectedCode ) swap();
			// A rejected stale revision also needs fresh buttons, even if the same pair returned.
			RefreshFavorites();
		} );
		swapButton = source;
	}

	private void RetireFavorite( int slot )
	{
		var old = favoriteButtons[slot - 1];
		favoriteButtons[slot - 1] = null;
		if ( old.IsValid() && !old.IsDeleting ) old.Delete( true );
	}

	// This side preview leaves the before/after comparison and its exact strength intact.
	private void OfferFavorite( int slot, AppearancePreset favorite, bool french )
	{
		var label = (french ? $"Aperçu du favori {slot} • " : $"Preview favorite {slot} • ") + Describe( favorite, french );
		Button source = null;
		source = CreateButton( label, () =>
		{
			if ( !ReferenceEquals( favoriteButtons[slot - 1], source ) || !CanalWardrobe.CanActivate() ) return;
			if ( !Current ) { ShowUnavailable(); return; }
			if ( shownFavorites != ReadFavorites() || !Current )
			{
				RefreshFavorites();
				return;
			}
			var opened = AppearancePresets.TryPreviewPreferred( slot, favorite );
			if ( !Current ) { ShowUnavailable(); return; }
			if ( !ReferenceEquals( favoriteButtons[slot - 1], source ) ) return;
			if ( opened ) RetireFavorites();
			else if ( source.IsValid() )
			{
				source.Disabled = true;
				source.Text = french ? "Aperçu indisponible. Actualisez la teinte appliquée."
					: "Preview unavailable. Refresh the applied tint.";
			}
		} );
		favoriteButtons[slot - 1] = source;
	}

	private void OfferPrevious( AppearancePreset before, AppearancePreset applied, bool french )
	{
		var label = (french ? "Aperçu de la teinte précédente • " : "Preview previous tint • ") + Describe( before, french );
		Button source = null;
		source = CreateButton( label, () =>
		{
			if ( !ReferenceEquals( previousButton, source ) || !CanalWardrobe.CanActivate() ) return;
			var opened = binding.TryPreviewPrevious( before, applied );
			if ( !Current ) { ShowUnavailable(); return; }
			if ( opened )
				ShowNotice( CanalWardrobe.FrenchSelected ? "Au retour, actualisez la teinte appliquée."
					: "When you return, refresh the applied tint." );
			else
				ShowNotice( CanalWardrobe.FrenchSelected ? "Aperçu exact indisponible. Actualisez la teinte appliquée."
					: "Exact preview unavailable. Refresh the applied tint." );
		} );
		previousButton = source;
	}

	private void ShowNotice( string text )
	{
		RetirePrevious();
		RetireFavorites();
		foreach ( var entry in entries ) entry.Mark( null );
		status.Text = text;
	}

	/// <summary>Compare the current replicated tint with the one before this menu last opened
	/// the editor. A refresh cannot tell whether the player submitted or canceled.</summary>
	public bool RefreshApplied()
	{
		if ( !Current ) { ShowUnavailable(); return false; }
		if ( !CanalWardrobe.CanActivate() ) return false;
		RetirePrevious();
		RetireFavorites();
		if ( !AppearancePresets.TryGetApplied( out var applied ) || !Current )
		{
			ShowUnavailable();
			return false;
		}
		foreach ( var entry in entries )
		{
			if ( !entry.Mark( applied.Id ) )
			{
				Detach();
				return false;
			}
		}
		var french = CanalWardrobe.FrenchSelected;
		RefreshFavorites();
		if ( !Current ) { ShowUnavailable(); return false; }
		var result = (french ? "Teinte appliquée actuellement • " : "Currently applied • ") + Describe( applied, french );
		if ( binding.LastEditorVisit is { } visit )
		{
			result = (french ? "Avant l’ouverture de l’éditeur • " : "Before opening the editor • ")
				+ Describe( visit.Before, french ) + "\n" + result;
			result += visit.Before.Id == applied.Id
				? (french ? "\nTeinte appliquée inchangée." : "\nApplied tint unchanged.")
				: (french ? "\nTeinte appliquée différente." : "\nApplied tint changed.");
			if ( visit.PreviewId is int id && AppearancePresets.TryGet( id, out var preview ) )
				result += (french ? "\nAperçu initial • " : "\nInitial preview • ") + Describe( preview, french );
			if ( visit.Before.Id != applied.Id )
			{
				if ( AppearancePresets.TryGet( visit.Before.Id, out var exact ) && exact == visit.Before )
					OfferPrevious( exact, applied, french );
				else
					result += french ? "\nAperçu exact indisponible." : "\nExact preview unavailable.";
			}
		}
		status.Text = result;
		return true;
	}

	private static string Describe( AppearancePreset preset, bool french )
	{
		var hue = preset.Hue switch
		{
			"sky_blue" => french ? "Bleu ciel" : "Sky blue",
			"sage" => french ? "Sauge" : "Sage",
			"terracotta" => french ? "Terre cuite" : "Terracotta",
			"plum" => french ? "Prune" : "Plum",
			"amber" => french ? "Ambre" : "Amber",
			"rose" => "Rose",
			_ => preset.Hue
		};
		if ( preset.Id == 0 ) return french ? "Tenue d’origine" : "Original outfit";
		return hue + (preset.Intensity == 1f ? (french ? " · intense" : " · full") : (french ? " · légère" : " · light"));
	}

	public override void Tick()
	{
		base.Tick();
		if ( binding != null && !Current ) { ShowUnavailable(); return; }
		if ( shownFavorites is { } shown && shown != ReadFavorites() )
		{
			RetireFavorites();
			refreshFavoritesWhenVisible = true;
		}
		if ( refreshFavoritesWhenVisible && Current && CanalWardrobe.CanActivate() ) RefreshFavorites();
		if ( paletteVisit != null && (paletteFrench != CanalWardrobe.FrenchSelected || !CanalWardrobe.CanActivate()) )
			ClearPalette();
		if ( (fullChoice != null || lightChoice != null) && pairFrench != CanalWardrobe.FrenchSelected ) RetirePair();
		if ( uniformVisit != null && (!uniformVisit() || uniformFrench != CanalWardrobe.FrenchSelected) ) RetireUniform();
		if ( uniformId.HasValue && uniformFrench != CanalWardrobe.FrenchSelected ) OfferSuggestedTint( uniformId );
	}

	private void ShowUnavailable()
	{
		if ( retired || binding is null ) return;
		if ( !owner.IsValid() || owner.IsDeleting || !ReferenceEquals( Parent, owner ) ) { Detach(); return; }
		retired = true;
		Release();
		if ( status.IsValid() ) status.Text = CanalWardrobe.FrenchSelected
			? "Tenue indisponible. Rouvrez le menu après votre apparition."
			: "Outfit unavailable. Reopen the menu after spawning.";
	}

	private void Release()
	{
		var old = binding;
		var refresh = refreshButton;
		binding = null;
		refreshButton = null;
		paletteVisit = null;
		paletteRequest?.Dispose();
		paletteRequest = null;
		permitted = null;
		hues.Clear();
		if ( paletteToggle.IsValid() && !paletteToggle.IsDeleting ) paletteToggle.Delete( true );
		paletteToggle = null;
		if ( characterCard.IsValid() && !characterCard.IsDeleting ) characterCard.Delete( true );
		characterCard = null;
		if ( uniformCheck.IsValid() && !uniformCheck.IsDeleting ) uniformCheck.Delete( true );
		uniformCheck = null;
		if ( uniformLookup.IsValid() && !uniformLookup.IsDeleting ) uniformLookup.Delete( true );
		uniformLookup = null;
		RetireUniform();
		RetirePair();
		RetirePrevious();
		RetireFavorites();
		owner = null;
		if ( status.IsValid() && !status.IsDeleting ) status.Text = "";
		entries.Clear();
		try { refresh?.Dispose(); }
		finally { old?.Dispose(); }
	}

	public void Detach()
	{
		try { Release(); }
		finally { if ( this.IsValid() && !IsDeleting ) Delete( true ); }
	}

	public override void OnDeleted()
	{
		Release();
		base.OnDeleted();
	}
}
#endif
