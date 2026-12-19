#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext.Api;
using DarkRPNext.Client;
using PassDuration = DarkRPNext.Api.GarageActions.PassDuration;
using Sandbox;
using Sandbox.UI;

namespace CityExamples;

/// <summary>Bind once per fresh menu page. The menu owns the callbacks for this visit.</summary>
public static class GarageMenu
{
	internal static bool FrenchSelected => Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;
	internal static string NextExpiryLabel( bool french ) => french
		? "Prochain accès emprunté à expirer (F6)" : "Next borrowed pass to expire (F6)";
	internal static string NextIssuedLabel( bool french ) => french
		? "Prochain accès accordé à expirer (F6)" : "Next issued pass to expire (F6)";

	public static Action AddButtons( Action<string, Action> addButton, int page, bool french )
	{
		var current = CaptureVisit();
		var garage = GarageActions.CaptureGarageVisit();
		if ( !current() || !garage() || french != FrenchSelected || page is < 1 or > int.MaxValue / 3 ) return () => { };
		// Ignore callbacks during construction, including a partially failed menu build.
		var ready = false;
		void Bind( string label, Action click ) => addButton( label, () =>
		{
			if ( !ready ) return;
			if ( !current() || !garage() || french != FrenchSelected ) { ready = false; return; }
			if ( Application.IsFocused ) click();
		} );
		Bind( french ? "Ouvrir mon garage" : "Open my garage",
			() => VehicleActions.TryOpenGarage() );
		Bind( french ? "Capacité du garage" : "Garage capacity",
			() => VehicleActions.RequestGarageCapacity( french ) );
		Bind( french ? $"Véhicules empruntés • page {page}" : $"Borrowed vehicles • page {page}",
			() => VehicleActions.TryRequestBorrowedPage( page, french ) );
		Bind( NextExpiryLabel( french ), () => VehicleActions.RequestNextBorrowedPass( french ) );
		Bind( french ? $"Véhicules que je partage • page {page}" : $"Vehicles I share • page {page}",
			() => VehicleActions.TryRequestIssuedPage( page, french ) );
		Bind( NextIssuedLabel( french ), () => VehicleActions.RequestNextIssuedPass( french ) );
		Bind( french ? "Conditions des accès invités" : "Guest pass terms",
			() => VehicleActions.RequestGaragePassTerms( french ) );
		const string model = "canalgarage.quay_buggy";
		Bind( french ? $"ID des buggys actifs • page {page}" : $"Active buggy IDs • page {page}",
			() => VehicleActions.TryRequestGarageModelMatches( model, false, page, french ) );
		Bind( french ? $"ID des buggys stationnés • page {page}" : $"Parked buggy IDs • page {page}",
			() => VehicleActions.TryRequestGarageModelMatches( model, true, page, french ) );
		ready = true;
		return () => ready = false;
	}

	internal static Func<bool> CaptureVisit()
	{
		if ( !Networking.IsActive || Networking.IsHost || Game.IsOnMenu ) return () => false;
		var scene = Game.ActiveScene;
		var local = Connection.Local;
		var manager = GameManager.Current;
		var pawn = Player.FindLocalPlayer();
		var session = local?.Id ?? Guid.Empty;
		var account = local?.SteamId.Value;
		return () => Networking.IsActive && !Networking.IsHost && !Game.IsOnMenu
			&& scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor && ReferenceEquals( scene, Game.ActiveScene )
			&& manager != null && ReferenceEquals( manager, GameManager.Current ) && manager.Scene == scene
			&& session != Guid.Empty && ReferenceEquals( local, Connection.Local ) && local.IsActive && local.Id == session
			&& local.SteamId.Value == account && ReferenceEquals( Connection.Find( session ), local ) && Connection.All.Contains( local )
			&& pawn.IsValid() && pawn.Active && !pawn.GameObject.IsDestroyed && pawn.Scene == scene && ReferenceEquals( pawn.Network.Owner, local )
			&& ReferenceEquals( pawn, Player.FindLocalPlayer() );
	}
}

/// <summary>Private garage usage, title and driver pass directories. Detach when the menu closes.
/// Guard external row callbacks with GarageActions.CaptureGarageVisit() before binding a vehicle.
/// A change notice clears the selection. Typed guest text returns on the next active row.</summary>
public sealed class GarageLabelLookup : Panel
{
	private Panel owner;
	private Panel directory;
	private TextEntry ownerRoot, borrowerReturn, exactModel;
	private TextEntry guestDraft;
	private OnlineGuest pickedGuest;
	private Action checkGuests;
	private int titlePage = 1, lockedTitlePage = 1;
	private int borrowedPage = 1, issuedPage = 1;
	private int activeIssuedPage = 1, parkedIssuedPage = 1, timedIssuedPage = 1, sessionIssuedPage = 1;
	private int activeUsagePage = 1, parkedUsagePage = 1;
	private int activeModelPage = 1, parkedModelPage = 1;
	private int activeMatchPage = 1, parkedMatchPage = 1;
	private int activeChoicePage = 1, parkedChoicePage = 1;
	private int labelChoicePage = 1, lockedLabelChoicePage = 1;
	private Action refreshLabelChoices;
	private int activeSearchPage = 1, parkedSearchPage = 1;
	private int occupiedPage = 1;
	private int minimumPassengers = 1, seatPage = 1, parkedSeatPage = 1;
	private TextEntry modelSearch;
	private TextEntry draft;
	private Panel labelActions;
	private Button check;
	private Button checkLocked;
	private Label feedback;
	private Func<bool> current;
	private Func<bool> session, garage;
	private bool pickedRoot, pickedReference;
	private VehicleQuery? scopedPick;
	private string pickedPartyRoot;
	private string retainedGuest = "";
	private bool french;
	private Panel titleControls;
	private string selectedId;
	private bool activeOwnerRow;
	private string selectedModel;
	private IDisposable pendingTitle;
	private IDisposable pendingRoom, pendingAllowance;
	private IDisposable pendingIncoming;
	private IDisposable pendingGrant;
	private IDisposable pendingReferences;
	private IDisposable passRequest;
	private IDisposable passTimeRequest;
	private Func<bool> passTimeCurrent;
	private Label passTimeStatus;
	private Panel passPrompt;
	private bool reviewingLock;
	private TextEntry driverDraft;
	private Action checkPassExpiry;
	private object referenceVisit;
	private IDisposable pendingVehicles;
	private object vehicleVisit;
	private object draftRevision = new();
	private Button copyTitle;

	private static bool French => GarageMenu.FrenchSelected;

	public static bool TryAttach( Panel parent, out GarageLabelLookup lookup )
	{
		lookup = null;
		if ( !parent.IsValid() || parent.IsDeleting || parent.Children.OfType<GarageLabelLookup>().Any() ) return false;
		var currentVisit = GarageMenu.CaptureVisit();
		if ( !currentVisit() ) return false;
		var panel = parent.AddChild<GarageLabelLookup>();
		try
		{
			panel.owner = parent;
			panel.session = currentVisit;
			panel.garage = GarageActions.CaptureGarageVisit();
			panel.Build();
			if ( !currentVisit() || !panel.garage() || !panel.Bound() ) return false;
			panel.current = panel.CurrentGarage;
			lookup = panel;
			return true;
		}
		finally
		{
			if ( lookup is null ) panel.Detach();
		}
	}

	private bool CurrentGarage() => session() && garage();

	private bool CanUseGarage()
	{
		if ( !Bound() || !session() ) { Detach(); return false; }
		return garage();
	}

	private bool Bound() => this.IsValid() && !IsDeleting && owner.IsValid() && !owner.IsDeleting
		&& modelSearch.IsValid() && !modelSearch.IsDeleting && ReferenceEquals( modelSearch.Parent, this )
		&& exactModel.IsValid() && !exactModel.IsDeleting && ReferenceEquals( exactModel.Parent, this )
		&& titleControls.IsValid() && !titleControls.IsDeleting && ReferenceEquals( titleControls.Parent, this )
		&& directory.IsValid() && !directory.IsDeleting && ReferenceEquals( directory.Parent, this )
		&& ReferenceEquals( Parent, owner ) && draft.IsValid() && !draft.IsDeleting && ReferenceEquals( draft.Parent, this )
		&& labelActions.IsValid() && !labelActions.IsDeleting && ReferenceEquals( labelActions.Parent, this )
		&& check.IsValid() && !check.IsDeleting && ReferenceEquals( check.Parent, labelActions )
		&& checkLocked.IsValid() && !checkLocked.IsDeleting && ReferenceEquals( checkLocked.Parent, labelActions )
		&& feedback.IsValid() && !feedback.IsDeleting && ReferenceEquals( feedback.Parent, this );

	private void Build()
	{
		Style.Set( "flex-direction:column; gap:6px; overflow:scroll; color:white; pointer-events:all;" );
		draft = AddChild<TextEntry>();
		draft.Multiline = false;
		draft.MaxLength = 65; // Keep an excess character so a long paste cannot become a valid prefix.
		draft.Style.Set( "background-color:#091521; color:white; padding:10px; pointer-events:all;" );
		labelActions = AddChild<Panel>();
		labelActions.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
		BindLabelActions();
		feedback = AddChild<Label>();
		titleControls = AddChild<Panel>();
		titleControls.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
		modelSearch = AddChild<TextEntry>();
		modelSearch.Multiline = false;
		modelSearch.MaxLength = 49;
		modelSearch.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		modelSearch.OnTextEdited = _ =>
		{
			if ( current == null || !Bound() || !current() ) return;
			activeSearchPage = parkedSearchPage = 1;
			ShowDirectories();
		};
		// Keep focus while replacing old page callbacks on every edit, including undo.
		exactModel = AddChild<TextEntry>();
		exactModel.Multiline = false;
		exactModel.MaxLength = 66;
		exactModel.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		exactModel.OnTextEdited = _ =>
		{
			if ( current == null || !Bound() || !current() ) return;
			occupiedPage = activeChoicePage = parkedChoicePage = 1;
			ShowDirectories();
		};
		Localize();
		draft.OnTextEdited = _ => LabelChanged();
	}

	private void LabelChanged()
	{
		draftRevision = new object();
		labelChoicePage = lockedLabelChoicePage = 1;
		if ( current == null || !Bound() || !current() ) return;
		feedback.Text = "";
		if ( copyTitle.IsValid() ) copyTitle.Delete( true );
		copyTitle = null;
		refreshLabelChoices?.Invoke();
	}

	private void BindLabelActions()
	{
		labelActions.DeleteChildren( true );
		check = LabelButton( VehicleActions.TryRequestGarageLabelMatches );
		checkLocked = LabelButton( VehicleActions.TryRequestLockedGarageLabelMatches );
	}

	private Button LabelButton( Func<string, bool, bool> read )
	{
		var visit = garage;
		var button = labelActions.AddChild<Button>();
		button.Style.Set( "background-color:#245967; color:white; padding:10px; pointer-events:all; cursor:pointer;" );
		button.AddEventListener( "onclick", () =>
		{
			if ( current == null ) return;
			if ( !ReferenceEquals( visit, garage ) || !CanUseGarage() ) return;
			if ( !Application.IsFocused || button.Disabled || draft.Disabled
				|| button.AncestorsAndSelf.Any( p => p.IsDeleting || !p.IsVisible || p.HasClass( "disabled" ) ) ) return;
			if ( french != French ) { Localize(); return; }
			var text = draft.Text;
			var revision = draftRevision;
			var language = french;
			var requested = read( text, language );
			if ( current == null || !Bound() || !current() || language != French
				|| !ReferenceEquals( revision, draftRevision ) || draft.Text != text ) return;
			feedback.Text = requested
				? (french ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).")
				: (french ? "Recherche indisponible." : "Lookup unavailable.");
		} );
		return button;
	}

	private void Localize()
	{
		french = French;
		ResetTitle();
		draft.Placeholder = french ? "Nom complet du véhicule" : "Full vehicle label";
		modelSearch.Placeholder = french ? "Nom, mot-clé ou alias du modèle" : "Model name, tag or alias";
		exactModel.Placeholder = french ? "ID exact du modèle" : "Exact model ID";
		check.Text = french ? "Vérifier les correspondances" : "Check matches";
		checkLocked.Text = french ? "Vérifier les correspondances avec accès invité verrouillé" : "Check locked matches";
		ShowDirectories();
	}

	/// <summary>Call on each owner row change or replacement, even for the same ID. Pass null to clear.</summary>
	public void BindSelectedVehicle( string id ) => BindSelectedVehicle( id, null );

	/// <summary>Supply both IDs from the same current owner row. Never derive a model from a label.</summary>
	public void BindSelectedVehicle( string id, string modelId ) => BindVehicle( id, modelId, false );

	/// <summary>Opt into short pass review only for a current active owner row. Rebind on replacement.</summary>
	public void BindActiveVehicle( string id, string modelId ) => BindVehicle( id, modelId, true );

	private void BindVehicle( string id, string modelId, bool active )
	{
		if ( current == null ) return;
		if ( !CanUseGarage() ) return;
		selectedId = id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key )
			&& key != Guid.Empty && key.ToString( "N" ) == id ? id : null;
		selectedModel = selectedId == null ? null : modelId;
		activeOwnerRow = active && selectedId != null;
		activeModelPage = parkedModelPage = 1;
		activeMatchPage = parkedMatchPage = 1;
		// Replace the row even when a new selection has the same two IDs.
		ShowDirectories();
		ResetTitle();
	}

	private void CancelTitle()
	{
		pendingTitle?.Dispose();
		pendingTitle = null;
	}

	private void ResetTitle()
	{
		CancelTitle();
		copyTitle = null;
		titleControls.DeleteChildren( true );
		if ( !string.IsNullOrEmpty( selectedId ) )
			TitleButton( french ? "Lire le nom du véhicule choisi" : "Read selected vehicle title", RequestTitle );
	}

	private Button TitleButton( string label, Action click )
	{
		var visit = garage;
		var button = titleControls.AddChild<Button>();
		button.Text = label;
		button.Style.Set( "background-color:#245967; color:white; padding:10px; pointer-events:all; cursor:pointer;" );
		button.AddEventListener( "onclick", () =>
		{
			if ( current == null || !button.IsValid() || button.IsDeleting || button.Disabled
				|| !ReferenceEquals( button.Parent, titleControls ) ) return;
			if ( !ReferenceEquals( visit, garage ) || !CanUseGarage() ) return;
			if ( french != French ) { Localize(); return; }
			if ( !Application.IsFocused || button.AncestorsAndSelf.Any( p => p.IsDeleting || !p.IsVisible || p.HasClass( "disabled" ) ) ) return;
			click();
		} );
		return button;
	}

	private void RequestTitle()
	{
		if ( pendingTitle != null ) return;
		var visit = garage;
		var id = selectedId;
		var language = french;
		var original = draft.Text;
		var revision = draftRevision;
		copyTitle = null;
		titleControls.DeleteChildren( true );
		TitleButton( french ? "Annuler la demande" : "Cancel title request", ResetTitle );
		void Received( string title )
		{
			if ( current == null ) return;
			if ( !ReferenceEquals( visit, garage ) || !CanUseGarage() ) return;
			if ( selectedId != id || french != language ) return;
			if ( french != French ) { Localize(); return; }
			ResetTitle();
			var result = titleControls.AddChild<Label>();
			result.Tokenize = false;
			result.Text = string.IsNullOrEmpty( title )
				? (french ? "Nom indisponible." : "Title unavailable.") : title;
			bool Unchanged() => ReferenceEquals( revision, draftRevision ) && draft.Text == original && !draft.Disabled;
			if ( string.IsNullOrEmpty( title ) || !Unchanged() ) return;
			copyTitle = TitleButton( french ? "Copier dans la recherche" : "Copy to label search", () =>
			{
				if ( selectedId != id || !Unchanged() ) return;
				ResetTitle();
				draft.Text = title;
				if ( ReferenceEquals( revision, draftRevision ) ) LabelChanged();
			} );
		}
		if ( !VehicleActions.TryRequestGarageTitle( id, language, Received, out pendingTitle ) ) Received( "" );
	}

	// Replacing the controls retires queued clicks even after a trip back to the same page.
	private void ShowDirectories()
	{
		CancelSnapshots();
		var old = directory;
		string Keep( TextEntry field ) => field.IsValid() && !field.IsDeleting && ReferenceEquals( field.Parent, old )
			? field.Text : "";
		var root = scopedPick.HasValue ? "" : Keep( ownerRoot );
		if ( scopedPick.HasValue ) pickedRoot = false;
		scopedPick = null;
		var reference = Keep( borrowerReturn );
		var driver = Keep( driverDraft );
		if ( guestDraft.IsValid() ) retainedGuest = pickedGuest == null ? Keep( guestDraft ) : "";
		ReleaseGuest();
		var row = directory = AddChild<Panel>();
		if ( old.IsValid() ) old.Delete( true );
		row.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
		feedback.Text = "";
		var term = modelSearch.Text;
		bool Search( bool parked, int page, bool language ) => !modelSearch.Disabled && modelSearch.IsVisible
			&& modelSearch.Text == term && GarageActions.SearchGarageModels( term, parked, page, language );
		AddPages( row, french ? "Rechercher parmi les véhicules actifs" : "Search active vehicles", activeSearchPage,
			next => activeSearchPage = next, (page, language) => Search( false, page, language ) );
		AddPages( row, french ? "Rechercher parmi les véhicules stationnés" : "Search parked vehicles", parkedSearchPage,
			next => parkedSearchPage = next, (page, language) => Search( true, page, language ) );
		var modelEntry = exactModel;
		var id = modelEntry.Text;
		bool SameModel() => ReferenceEquals( modelEntry, exactModel ) && !modelEntry.Disabled
			&& modelEntry.IsVisible && modelEntry.Text == id;
		DirectoryButton( row, french ? "Mes véhicules de ce modèle (F6)" : "My vehicles of this model (F6)", false, language =>
		{
			if ( !SameModel() ) return;
			var requested = GarageActions.TryRequestOwnedModelSummary( id, language );
			if ( current == null || !Bound() || !current() || !ReferenceEquals( row, directory )
				|| language != French || !modelEntry.IsValid() || modelEntry.Text != id ) return;
			feedback.Text = requested
				? (language ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).")
				: (language ? "ID de modèle invalide." : "Invalid model ID.");
		} );
		AddPages( row, french ? "Véhicules occupés de ce modèle" : "Occupied vehicles of this model", occupiedPage,
			next => occupiedPage = next, (page, language) => SameModel()
				&& GarageActions.TryRequestOccupiedModelVehicles( id, page, language ) );
		// Only manual entry or a deliberate owner choice fills this draft.
		ownerRoot = AddGarageDraft( row, root, borrowed: false );
		var model = selectedModel;
		if ( !string.IsNullOrEmpty( model ) )
		{
			AddPages( row, french ? "Modèle choisi • véhicules actifs" : "Selected model • active titles", activeModelPage,
				next => activeModelPage = next,
				(page, language) => VehicleActions.TryRequestGarageModelTitles( model, false, page, language ) );
			AddPages( row, french ? "Modèle choisi • véhicules stationnés" : "Selected model • parked titles", parkedModelPage,
				next => parkedModelPage = next,
				(page, language) => VehicleActions.TryRequestGarageModelTitles( model, true, page, language ) );
			AddPages( row, french ? "Modèle choisi • ID actifs" : "Selected model • active IDs", activeMatchPage,
				next => activeMatchPage = next,
				(page, language) => VehicleActions.TryRequestGarageModelMatches( model, false, page, language ) );
			AddPages( row, french ? "Modèle choisi • ID stationnés" : "Selected model • parked IDs", parkedMatchPage,
				next => parkedMatchPage = next,
				(page, language) => VehicleActions.TryRequestGarageModelMatches( model, true, page, language ) );
			// Only the native panel owns its pending request and private row receiver.
			DirectoryButton( row, french ? "Ouvrir le garage" : "Open garage", false, language =>
			{
				var opened = VehicleActions.TryOpenGarage();
				if ( current == null || !Bound() || !current() || !ReferenceEquals( row, directory ) || language != French ) return;
				feedback.Text = opened ? "" : (language
					? "Garage indisponible. Fermez les autres panneaux avant de réessayer."
					: "Garage unavailable. Close other panels before trying again.");
			} );
		}
		AddPages( row, french ? "Mes véhicules" : "My vehicle titles", titlePage,
			next => titlePage = next, VehicleActions.TryRequestGarageTitles );
		AddPages( row, french ? "Accès invité verrouillé" : "Guest access locked", lockedTitlePage,
			next => lockedTitlePage = next, VehicleActions.TryRequestLockedGarageTitles );
		AddSnapshot( row, allowance: false );
		AddPages( row, french ? "Places actives par modèle" : "Active slots by model", activeUsagePage,
			next => activeUsagePage = next, VehicleActions.TryRequestActiveGarageUsage );
		AddPages( row, french ? "Places de stationnement par modèle" : "Parked slots by model", parkedUsagePage,
			next => parkedUsagePage = next, VehicleActions.TryRequestParkedGarageUsage );
		AddSeatFinder( row );
		AddPages( row, french ? "Autorisations reçues" : "Borrowed passes", borrowedPage,
			next => borrowedPage = next, VehicleActions.TryRequestBorrowedPage );
		DirectoryButton( row, GarageMenu.NextExpiryLabel( french ), false, VehicleActions.RequestNextBorrowedPass );
		borrowerReturn = AddGarageDraft( row, reference, borrowed: true );
		DirectoryButton( row, french ? "Vérifier tous les accès reçus, y compris les accès temporaires"
			: "Review all borrowed passes, including timed passes",
			false, _ => ReviewPasses( row, PassScope.All ) );
		DirectoryButton( row, french ? "Vérifier uniquement les accès de session à rendre" : "Review return of session passes only",
			false, _ => ReviewPasses( row, PassScope.Session ) );
		DirectoryButton( row, french ? "Vérifier uniquement les accès temporaires à rendre" : "Review return of timed passes only",
			false, _ => ReviewPasses( row, PassScope.Timed ) );
		AddIncomingPreference( row );
		AddPages( row, french ? "Autorisations accordées" : "Issued passes", issuedPage,
			next => issuedPage = next, VehicleActions.TryRequestIssuedPage );
		DirectoryButton( row, GarageMenu.NextIssuedLabel( french ), false, VehicleActions.RequestNextIssuedPass );
		AddSnapshot( row, allowance: true );
		DirectoryButton( row, french ? "Vérifier les accès de session que j’ai accordés avant de les retirer"
			: "Review revocation of session passes I issued", false, _ => ReviewPasses( row, PassScope.IssuedSession ) );
		DirectoryButton( row, french ? "Vérifier les accès temporaires que j’ai accordés avant de les retirer"
			: "Review revocation of timed passes I issued", false, _ => ReviewPasses( row, PassScope.IssuedTimed ) );
		var account = driverDraft = row.AddChild<TextEntry>();
		account.Multiline = false;
		account.MaxLength = 18;
		account.Text = driver;
		account.Placeholder = french ? "SteamID64 du conducteur (17 chiffres)" : "Driver SteamID64 (17 digits)";
		account.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		account.OnTextEdited = _ => { if ( ReferenceEquals( row, directory ) ) RetirePassReview(); };
		DirectoryButton( row, french ? "Vérifier les accès à retirer à ce conducteur" : "Review revocation for this driver",
			false, _ => ReviewPasses( row, PassScope.Driver ) );
		if ( selectedId is { } vehicleId )
		{
			AddPassTime( row, french ? "Durée de l’accès accordé pour le véhicule choisi" : "Check selected vehicle’s issued pass time",
				false, () => selectedId == vehicleId ? vehicleId : null );
			if ( activeOwnerRow )
			{
				AddSeatRead( row, french ? "Places du véhicule choisi" : "Check selected vehicle seats",
					() => activeOwnerRow && selectedId == vehicleId ? vehicleId : null );
				AddPassGrant( row, vehicleId, retainedGuest );
			}
			DirectoryButton( row, french ? "Vérifier l’accès accordé pour le véhicule choisi" : "Check selected vehicle’s issued pass",
				false, language =>
				{
					if ( selectedId != vehicleId ) return;
					var requested = VehicleActions.TryRequestIssuedPass( vehicleId, language );
					if ( current == null || !Bound() || !current() || !ReferenceEquals( row, directory )
						|| selectedId != vehicleId || language != French ) return;
					feedback.Text = requested
						? (language ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).")
						: (language ? "Véhicule indisponible." : "Vehicle unavailable.");
				} );
		}
		DirectoryButton( row, french ? "Conditions des accès invités" : "Guest pass terms",
			false, VehicleActions.RequestGaragePassTerms );
	}

	private enum PassScope { All, Session, Timed, Driver, IssuedSession, IssuedTimed }

	private void RetirePassReview()
	{
		reviewingLock = false;
		checkPassExpiry = null;
		passRequest?.Dispose();
		passRequest = null;
		if ( passPrompt.IsValid() ) passPrompt.Delete( true );
		passPrompt = null;
	}

	private void ReviewGuestLock( Panel row, TextEntry entry, Func<bool> currentEntry, bool locked )
	{
		if ( !currentEntry() ) return;
		RetirePassReview();
		var id = entry.Text;
		var language = french;
		if ( id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var root )
			|| root == Guid.Empty || root.ToString( "N" ) != id )
		{
			feedback.Text = language ? "ID de véhicule invalide." : "Invalid vehicle ID.";
			return;
		}
		var locale = Game.Language?.SelectedCode;
		var start = RealTime.NowDouble;
		var submitted = false;
		reviewingLock = true;
		var prompt = passPrompt = row.AddChild<Panel>();
		prompt.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
		var status = prompt.AddChild<Label>();
		status.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
		status.Text = language ? "Vérification de l’accès invité…" : "Checking guest access…";
		bool Fresh()
		{
			if ( !ReferenceEquals( prompt, passPrompt ) ) return false;
			if ( current == null || !Bound() || !current() || !ReferenceEquals( row, directory )
				|| !prompt.IsValid() || prompt.IsDeleting || !ReferenceEquals( prompt.Parent, row )
				|| language != French || locale != Game.Language?.SelectedCode || !currentEntry() || entry.Text != id )
			{
				RetirePassReview();
				return false;
			}
			if ( (RealTime.NowDouble - start) is >= 0 and < 10 ) return true;
			RetirePassReview();
			feedback.Text = submitted
				? (language ? "Résultat inconnu. Vérifiez l’accès." : "Outcome unknown. Check driver access.")
				: (language ? "Vérification expirée." : "Review expired.");
			return false;
		}
		checkPassExpiry = () => Fresh();
		void Finish( string message )
		{
			if ( !Fresh() ) return;
			RetirePassReview();
			feedback.Text = message;
		}
		void Reviewed( Guid token )
		{
			if ( !Fresh() ) return;
			if ( token == Guid.Empty )
			{
				Finish( language ? "Modification indisponible." : "Change unavailable." );
				return;
			}
			status.Text = id + "\n" + (locked
				? (language ? "Bloquer la conduite par les invités sans retirer leur accès ?" : "Block guest driving without revoking the pass?")
				: (language ? "Déverrouiller la conduite ? Un accès valide peut redevenir utilisable."
					: "Unlock guest driving? A valid pass may become usable again."));
			DirectoryButton( row, language ? "Annuler" : "Cancel", false, _ =>
			{
				if ( !submitted && Fresh() ) RetirePassReview();
			}, prompt );
			DirectoryButton( row, language ? "Confirmer la modification" : "Confirm guest lock change", false, _ =>
			{
				if ( submitted || !Fresh() ) return;
				submitted = true;
				start = RealTime.NowDouble;
				prompt.DeleteChildren( true );
				if ( !Fresh() ) return;
				prompt.AddChild<Label>().Text = language ? "En attente du serveur…" : "Waiting for the host…";
				void Result( string value ) => Finish( value switch
				{
					"locked" => language ? "Accès invité verrouillé." : "Guest access locked.",
					"unlocked" => language ? "Accès invité déverrouillé." : "Guest access unlocked.",
					_ => language ? "Modification refusée. Vérifiez à nouveau." : "Change refused. Review again."
				} );
				if ( !GarageActions.TryConfirmGuestLock( id, locked, token, Result, out passRequest ) )
					Finish( language ? "Confirmation indisponible." : "Confirmation unavailable." );
			}, prompt );
		}
		if ( !GarageActions.TryReviewGuestLock( id, locked, Reviewed, out passRequest ) )
			Finish( language ? "Vérification indisponible." : "Review unavailable." );
	}

	private void ReviewPasses( Panel row, PassScope scope )
	{
		RetirePassReview();
		var language = french;
		var driverOnly = scope == PassScope.Driver;
		var issued = driverOnly || scope is PassScope.IssuedSession or PassScope.IssuedTimed;
		if ( driverOnly && (!driverDraft.IsValid() || driverDraft.IsDeleting || driverDraft.Disabled
			|| !driverDraft.IsVisible || !ReferenceEquals( driverDraft.Parent, row )) ) return;
		var account = driverOnly ? driverDraft.Text : "";
		var start = RealTime.NowDouble;
		var prompt = passPrompt = row.AddChild<Panel>();
		prompt.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
		var status = prompt.AddChild<Label>();
		status.Tokenize = false;
		status.Text = language ? "Vérification en cours…" : "Checking passes…";
		bool CurrentReview() => ReferenceEquals( prompt, passPrompt ) && ReferenceEquals( row, directory )
			&& prompt.IsValid() && !prompt.IsDeleting && ReferenceEquals( prompt.Parent, row )
			&& current != null && Bound() && current() && French == language && french == language
			&& (!driverOnly || (driverDraft.IsValid() && !driverDraft.IsDeleting && !driverDraft.Disabled
				&& ReferenceEquals( driverDraft.Parent, row ) && driverDraft.Text == account));

		bool Fresh()
		{
			if ( !CurrentReview() ) return false;
			if ( (RealTime.NowDouble - start) is >= 0 and < 10 ) return true;
			RetirePassReview();
			feedback.Text = language ? "Délai expiré. Vérifiez à nouveau." : "Review expired. Review again.";
			return false;
		}
		checkPassExpiry = () => Fresh();
		void Reviewed( Guid token, int count )
		{
			if ( !Fresh() ) return;
			if ( count == 0 )
			{
				checkPassExpiry = null;
				status.Text = scope switch
				{
					PassScope.IssuedTimed => language ? "Aucun accès temporaire à retirer. Les accès de session sont exclus."
						: "No timed passes to revoke. Session passes are excluded.",
					PassScope.Timed => language ? "Aucun accès temporaire à rendre. Les accès de session sont exclus."
						: "No timed passes to return. Session passes are excluded.",
					PassScope.IssuedSession => language ? "Aucun accès de session à retirer. Les accès temporaires sont exclus."
						: "No issued session passes to revoke. Timed passes are excluded.",
					PassScope.Session => language ? "Aucun accès de session à rendre. Les accès temporaires sont exclus."
						: "No session passes to return. Timed passes are excluded.",
					_ => language ? "Aucun accès correspondant." : "No matching passes."
				};
				return;
			}
			status.Text = scope switch
			{
				PassScope.Driver => language ? $"Retirer {count} accès au conducteur {account} ?" : $"Revoke {count} passes for driver {account}?",
				PassScope.IssuedTimed => language ? $"Retirer les accès temporaires accordés ({count}) et conserver les accès de session ?"
					: $"Revoke timed passes you issued ({count}) and keep session passes?",
				PassScope.Timed => language ? $"Rendre les accès temporaires ({count}) et conserver les accès de session ?"
					: $"Return timed passes ({count}) and keep session passes?",
				PassScope.IssuedSession => language ? $"Retirer les accès de session accordés ({count}) et conserver les accès temporaires ?"
					: $"Revoke session passes you issued ({count}) and keep timed passes?",
				PassScope.Session => language ? $"Rendre les accès de session ({count}) et conserver les accès temporaires ?"
					: $"Return session passes ({count}) and keep timed passes?",
				_ => language ? $"Rendre tous les accès reçus ({count}), y compris les accès temporaires ?"
					: $"Return all borrowed passes ({count}), including timed passes?"
			};
			DirectoryButton( row, language ? "Conserver" : "Keep", false, _ =>
			{
				if ( !Fresh() ) return;
				RetirePassReview();
				if ( issued ) GarageActions.TryAbandonIssuedRevocation( token );
				else GarageActions.TryAbandonBorrowedReturn( token );
			}, prompt );
			DirectoryButton( row, language ? "Confirmer" : "Confirm", false, _ =>
			{
				if ( !Fresh() ) return;
				RetirePassReview();
				feedback.Text = language ? "En attente de la réponse privée." : "Awaiting private reply.";
				var visit = garage;
				void Result( string result )
				{
					if ( !ReferenceEquals( row, directory ) || !ReferenceEquals( visit, garage )
						|| current == null || !Bound() || !current() || language != French ) return;
					feedback.Text = result switch
					{
						"returned" => language ? "Accès rendus." : "Passes returned.",
						"cleared" => language ? "Accès retirés." : "Passes revoked.",
						_ => language ? "Aucun changement." : "No change."
					};
				}
				var sent = issued ? GarageActions.TryConfirmIssuedRevocation( token, Result, out passRequest )
					: GarageActions.TryConfirmBorrowedReturn( token, Result, out passRequest );
				if ( !sent ) feedback.Text = language ? "Confirmation indisponible." : "Confirmation unavailable.";
			}, prompt );
		}
		var requested = scope switch
		{
			PassScope.Driver => GarageActions.TryRequestDriverRevocation( account, Reviewed, out passRequest ),
			PassScope.IssuedTimed => GarageActions.TryRequestTimedPassRevocation( Reviewed, out passRequest ),
			PassScope.Timed => GarageActions.TryRequestTimedPassReturn( Reviewed, out passRequest ),
			PassScope.IssuedSession => GarageActions.TryRequestSessionPassRevocation( Reviewed, out passRequest ),
			PassScope.Session => GarageActions.TryRequestSessionPassReturn( Reviewed, out passRequest ),
			PassScope.All => GarageActions.TryRequestBorrowedReturn( Reviewed, out passRequest ),
			_ => false
		};
		if ( !requested && CurrentReview() )
		{
			checkPassExpiry = null;
			status.Text = language ? "Vérification indisponible. Vérifiez la saisie." : "Review unavailable. Check the input.";
		}
	}

	private void CancelSnapshots()
	{
		RetirePassTime();
		RetirePassReview();
		if ( driverDraft.IsValid() ) driverDraft.OnTextEdited = null;
		refreshLabelChoices = null;
		RetireVehicles();
		if ( ownerRoot.IsValid() ) ownerRoot.OnTextEdited = null;
		RetireReferences();
		if ( borrowerReturn.IsValid() ) borrowerReturn.OnTextEdited = null;
		pendingRoom?.Dispose();
		pendingAllowance?.Dispose();
		CancelIncoming();
		pendingRoom = pendingAllowance = null;
	}

	private void CancelIncoming()
	{
		pendingIncoming?.Dispose();
		pendingIncoming = null;
	}

	private void AddIncomingPreference( Panel row )
	{
		row.AddChild<Label>().Text = french
			? "Nouveaux accès reçus pour cette session. Les accès existants restent inchangés."
			: "New incoming passes this session. Existing passes stay unchanged.";
		var result = row.AddChild<Label>();
		result.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
		bool Current( bool language ) => current != null && Bound() && current() && ReferenceEquals( row, directory )
			&& language == french && language == French && result.IsValid() && !result.IsDeleting
			&& ReferenceEquals( result.Parent, row );

		string ModeLabel( string mode ) => mode switch
		{
			"all" => french ? "tous" : "all",
			"timed" => french ? "toutes les durées limitées" : "all timed passes",
			"short" => french ? "2 minutes uniquement" : "2 minutes only",
			_ => french ? "aucun" : "none"
		};

		DirectoryButton( row, french ? "Vérifier ma préférence" : "Check incoming preference", false, language =>
		{
			if ( !Current( language ) ) return;
			CancelIncoming();
			result.Text = language ? "Lecture demandée." : "Preference requested.";
			var sent = GarageActions.TryRequestIncomingPassChoice( mode =>
			{
				if ( !Current( language ) ) return;
				result.Text = (language ? "Dernier réglage effectif vérifié · " : "Last checked effective mode · ") + ModeLabel( mode );
			}, out pendingIncoming );
			if ( !sent && Current( language ) ) result.Text = language ? "Lecture indisponible." : "Preference unavailable.";
		} );

		void Offer( string label, Action<bool> send ) => DirectoryButton( row, label, false, language =>
		{
			if ( !Current( language ) ) return;
			CancelIncoming();
			result.Text = language ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).";
			send( language );
		} );
		row.AddChild<Label>().Text = french
			? "Pause temporaire • Votre préférence est conservée, même si vous refusez tous les accès."
			: "Temporary break • Keeps your saved preference, even if you decline all passes.";
		Offer( french ? "Suspendre les nouveaux accès pendant 5 minutes" : "Pause new passes for 5 minutes",
			GarageActions.PauseIncomingPasses );
		DirectoryButton( row, french ? "Vérifier la durée restante et la préférence enregistrée"
			: "Check time left and saved preference", false, language =>
		{
			if ( !Current( language ) ) return;
			CancelIncoming();
			result.Text = language ? "Vérification de la pause…" : "Checking break status…";
			var sent = GarageActions.TryRequestIncomingBreak( (seconds, mode) =>
			{
				if ( !Current( language ) ) return;
				var saved = ModeLabel( mode );
				result.Text = seconds == 0
					? (language ? $"Dernière vérification • Aucune pause. Préférence enregistrée · {saved}"
						: $"Last check • No active break. Saved preference · {saved}")
					: (language ? $"Dernière vérification • {seconds} s restantes. Après la pause · {saved}"
						: $"Last check • {seconds} seconds left. After the break · {saved}");
			}, out pendingIncoming );
			if ( !sent && Current( language ) ) result.Text = language ? "Lecture indisponible." : "Break status unavailable.";
		} );
		Offer( french ? "Terminer la pause et rétablir ma préférence" : "End break and restore my preference",
			GarageActions.ResumeIncomingPasses );
		Offer( french ? "Vérifier ma préférence et la pause (F6)" : "Check preference and break status (F6)",
			GarageActions.RequestIncomingPasses );

		var defaults = row.AddChild<Label>();
		defaults.Style.Set( "white-space:normal; flex-shrink:0;" );
		defaults.Text = french
			? "Le réglage par défaut suit les changements du serveur et conserve la pause en cours. Si le serveur exige votre accord, choisissez un mode d’acceptation pour recevoir de nouveaux accès."
			: "The default follows server changes and keeps your current break. If the server requires opt-in, choose an acceptance mode to receive new passes.";
		Offer( french ? "Suivre le réglage par défaut du serveur" : "Follow server default",
			GarageActions.ResetIncomingGaragePasses );

		row.AddChild<Label>().Text = french
			? "Réglage manuel • Si le serveur accepte ce choix, il remplace la préférence et termine la pause."
			: "Manual preference • If accepted, this replaces the saved mode and ends the break.";
		Offer( french ? "Accepter tous les accès" : "Accept all passes", language => GarageActions.SetIncomingPasses( true, language ) );
		Offer( french ? "Accepter les accès à durée limitée uniquement" : "Accept timed passes only", GarageActions.AcceptTimedPasses );
		Offer( french ? "Accepter uniquement les accès de 2 minutes" : "Accept 2-minute passes only", GarageActions.AcceptShortPasses );
		Offer( french ? "Refuser les nouveaux accès" : "Decline new passes", language => GarageActions.SetIncomingPasses( false, language ) );
	}

	private void AddSnapshot( Panel row, bool allowance )
	{
		var title = allowance
			? (french ? "Vérifier mon quota d’accès invités" : "Check guest pass allowance")
			: (french ? "Vérifier les places du garage" : "Check garage space");
		var result = row.AddChild<Label>();
		result.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
		DirectoryButton( row, title, false, Read );

		void Read( bool language )
		{
			bool Current() => current != null && Bound() && current() && ReferenceEquals( row, directory )
				&& language == french && language == French && result.IsValid() && !result.IsDeleting
				&& ReferenceEquals( result.Parent, row );
			if ( !Current() ) return;
			result.Text = language ? "Lecture demandée. Vous pouvez réessayer." : "Snapshot requested. You can retry.";
			bool sent;
			if ( allowance )
			{
				pendingAllowance?.Dispose();
				sent = GarageActions.TryRequestGarageGrantAllowance( (remaining, maximum, grants, sessionPasses) =>
				{
					if ( !Current() ) return;
					string Policy( bool enabled ) => language ? (enabled ? "oui" : "non") : (enabled ? "yes" : "no");
					result.Text = language
						? $"Quota restant • {remaining}/{maximum}\nAttribution activée • {Policy( grants )}\nAccès pour la session activés • {Policy( sessionPasses )}"
						: $"Grants remaining • {remaining}/{maximum}\nGrants enabled • {Policy( grants )}\nSession passes enabled • {Policy( sessionPasses )}";
				}, out pendingAllowance );
			}
			else
			{
				pendingRoom?.Dispose();
				sent = GarageActions.TryRequestGarageRoom( (active, parked) =>
				{
					if ( !Current() ) return;
					var free = active == -1 ? (language ? "illimitées" : "unlimited") : active.ToString();
					result.Text = language
						? $"Places actives libres • {free}\nPlaces de stationnement libres • {parked}"
						: $"Active slots free • {free}\nParking slots free • {parked}";
				}, out pendingRoom );
			}
			if ( !sent && Current() ) result.Text = language ? "Lecture indisponible." : "Snapshot unavailable.";
		}
	}

	private sealed record OnlineGuest( Connection Actor, Guid Session, long Account, string Name )
	{
		internal string Number => Account.ToString( System.Globalization.CultureInfo.InvariantCulture );

		internal string Caption( OnlineGuest[] roster, bool french )
		{
			var number = Number;
			var suffix = number[^5..];
			while ( suffix.Length < number.Length && roster.Any( other => other.Account != Account
				&& other.Number.EndsWith( suffix, StringComparison.Ordinal ) ) )
				suffix = number[(number.Length - suffix.Length - 1)..];
			var name = new string( (Name ?? "").Where( c => !char.IsControl( c )
				&& char.GetUnicodeCategory( c ) != System.Globalization.UnicodeCategory.Format ).Take( 32 ).ToArray() ).Trim();
			if ( name.Length > 0 && char.IsHighSurrogate( name[^1] ) ) name = name[..^1];
			if ( name.Length == 0 ) name = french ? "Joueur" : "Player";
			return $"…{suffix} · {name}";
		}
	}

	private static bool EligibleGuest( Connection player )
	{
		const long individualBase = 0x0110000100000000L;
		var local = Connection.Local;
		return local != null && player is { IsActive: true, IsHost: false } && player.Id != Guid.Empty
			&& player.Id != local.Id && player.SteamId.Value != local.SteamId.Value
			&& player.SteamId.Value > individualBase && player.SteamId.Value <= individualBase + uint.MaxValue
			&& ReferenceEquals( Connection.Find( player.Id ), player );
	}

	private void ReleaseGuest()
	{
		pendingGrant?.Dispose();
		pendingGrant = null;
		checkGuests = null;
		pickedGuest = null;
		if ( guestDraft.IsValid() ) guestDraft.OnTextEdited = null;
		guestDraft = null;
	}

	private void AddPassGrant( Panel row, string vehicleId, string manualGuest )
	{
		var guest = guestDraft = row.AddChild<TextEntry>();
		guest.Multiline = false;
		guest.MaxLength = 18;
		guest.Text = manualGuest;
		guest.Placeholder = french ? "SteamID64 de l’invité (17 chiffres)" : "Guest SteamID64 (17 digits)";
		guest.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		Panel review = null;
		void Cancel()
		{
			pendingGrant?.Dispose();
			pendingGrant = null;
			var old = review;
			review = null;
			if ( old.IsValid() && !old.IsDeleting ) old.Delete( true );
		}
		Panel picker = null;
		void HidePicker()
		{
			var old = picker;
			picker = null;
			if ( old.IsValid() && !old.IsDeleting ) old.Delete( true );
		}
		guest.OnTextEdited = _ =>
		{
			if ( !ReferenceEquals( row, directory ) || !ReferenceEquals( guestDraft, guest ) ) return;
			pickedGuest = null;
			checkGuests = null;
			HidePicker();
			Cancel();
		};
		bool Ready() => activeOwnerRow && selectedId == vehicleId && ReferenceEquals( row, directory )
			&& guest.IsValid() && !guest.IsDeleting && !guest.Disabled && guest.IsVisible && ReferenceEquals( guest.Parent, row )
			&& InputFocus.Current is not TextEntry && InputFocus.Next is not TextEntry
			&& !CityOverlay.ReportOpen( Game.ActiveScene ) && !Game.ActiveScene.GetAllComponents<CityOverlay>().Any()
			&& !Game.ActiveScene.GetAllComponents<PrivateReplies>().Any( reply => reply.HandlesInput || reply.CoversEditor );
		DirectoryButton( row, french ? "Choisir un invité en ligne" : "Choose online guest", false, language =>
		{
			if ( !Ready() ) return;
			if ( !string.IsNullOrEmpty( guest.Text ) )
			{
				feedback.Text = language ? "Effacez d’abord le SteamID64 saisi." : "Clear the guest SteamID64 first.";
				return;
			}
			Cancel();
			HidePicker();
			checkGuests = null;
			var snapshot = new Dictionary<Guid, OnlineGuest>();
			foreach ( var player in Connection.All )
			{
				if ( !EligibleGuest( player ) ) continue;
				if ( snapshot.TryAdd( player.Id, new OnlineGuest( player, player.Id, player.SteamId.Value, player.DisplayName ) ) ) continue;
				feedback.Text = language ? "Liste des invités indisponible." : "Guest list unavailable.";
				return;
			}
			var roster = snapshot.Values.GroupBy( p => p.Account ).Where( g => g.Count() == 1 )
				.Select( g => g.First() ).OrderBy( p => p.Name, StringComparer.OrdinalIgnoreCase ).ThenBy( p => p.Account ).ToArray();
			bool Unchanged()
			{
				int count = 0;
				foreach ( var player in Connection.All )
				{
					if ( !EligibleGuest( player ) ) continue;
					if ( !snapshot.TryGetValue( player.Id, out var prior ) || !ReferenceEquals( prior.Actor, player )
						|| prior.Account != player.SteamId.Value || prior.Name != player.DisplayName ) return false;
					count++;
				}
				return count == snapshot.Count;
			}
			void Validate()
			{
				if ( Unchanged() ) return;
				var prior = pickedGuest;
				pickedGuest = null;
				checkGuests = null;
				HidePicker();
				Cancel();
				if ( prior != null && guest.Text == prior.Number ) guest.Text = "";
				feedback.Text = language ? "Liste des invités modifiée. Choisissez à nouveau." : "Guest list changed. Choose again.";
			}
			checkGuests = Validate;
			void Show( int page )
			{
				HidePicker();
				var panel = picker = row.AddChild<Panel>();
				panel.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
				const int size = 4;
				bool Active()
				{
					if ( !ReferenceEquals( picker, panel ) || !Ready() || !string.IsNullOrEmpty( guest.Text ) ) return false;
					Validate();
					return ReferenceEquals( picker, panel );
				}
				panel.AddChild<Label>().Text = $"Page {page + 1} / {(roster.Length + size - 1) / size}";
				foreach ( var candidate in roster.Skip( page * size ).Take( size ) )
				{
					var caption = (language ? "Choisir • " : "Choose • ") + candidate.Caption( roster, language );
					DirectoryButton( row, caption, false, _ =>
					{
						if ( !Active() ) return;
						HidePicker();
						guest.Text = candidate.Number;
						pickedGuest = candidate;
						checkGuests = Validate;
						feedback.Text = language ? "Invité sélectionné. Aucun accès accordé." : "Guest selected. No pass issued.";
					}, panel );
				}
				DirectoryButton( row, language ? "Précédente" : "Previous", page == 0,
					_ => { if ( Active() ) Show( page - 1 ); }, panel );
				DirectoryButton( row, language ? "Suivante" : "Next", (page + 1) * size >= roster.Length,
					_ => { if ( Active() ) Show( page + 1 ); }, panel );
				DirectoryButton( row, language ? "Annuler" : "Cancel", false, _ =>
				{
					if ( !ReferenceEquals( picker, panel ) ) return;
					checkGuests = null;
					HidePicker();
				}, panel );
			}
			if ( roster.Length == 0 )
			{
				checkGuests = null;
				feedback.Text = language ? "Aucun autre joueur disponible." : "No other players available.";
				return;
			}
			feedback.Text = "";
			Show( 0 );
		} );
		Panel options = null;
		DirectoryButton( row, french ? "Vérifier les durées proposées" : "Check available pass durations", false, language =>
		{
			if ( !Ready() ) return;
			Cancel();
			if ( options.IsValid() ) options.Delete( true );
			var list = options = row.AddChild<Panel>();
			list.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
			feedback.Text = language ? "Vérification des durées…" : "Checking durations…";
			var sent = GarageActions.TryRequestGarageGrantDurations( (two, ten, session) =>
			{
				if ( !ReferenceEquals( options, list ) || !list.IsValid() || list.IsDeleting || !Ready()
					|| current == null || !Bound() || !current() || language != French ) return;
				feedback.Text = two || ten || session
					? (language ? "Choisissez une durée à vérifier." : "Choose a duration to review.")
					: (language ? "Aucune durée disponible." : "No durations available.");
				void Offer( PassDuration duration, string name ) =>
					DirectoryButton( row, (language ? "Revoir • " : "Review • ") + name, false, _ =>
					{
						if ( ReferenceEquals( options, list ) ) Review( duration, name, language );
					}, list );
				if ( two ) Offer( PassDuration.TwoMinutes, "2 min" );
				if ( ten ) Offer( PassDuration.TenMinutes, "10 min" );
				if ( session ) Offer( PassDuration.Session, language ? "Session en cours" : "Current session" );
			}, out pendingGrant );
			if ( !sent ) feedback.Text = language ? "Durées indisponibles." : "Durations unavailable.";
		} );

		void Review( PassDuration duration, string name, bool language )
		{
			Cancel();
			if ( !Ready() ) return;
			var before = pickedGuest;
			checkGuests?.Invoke();
			if ( !ReferenceEquals( before, pickedGuest ) ) return;
			if ( picker != null ) return;
			var chosen = pickedGuest;
			var account = guest.Text;
			if ( chosen != null && account != chosen.Number ) return;
			const long individualBase = 0x0110000100000000L;
			if ( account is not { Length: 17 } || account.Any( c => c is < '0' or > '9' )
				|| !long.TryParse( account, out var target ) || target <= individualBase || target > individualBase + uint.MaxValue
				|| target == Connection.Local.SteamId.Value )
			{
				feedback.Text = language ? "Vérifiez le SteamID64 de l’invité." : "Check the guest SteamID64.";
				return;
			}
			feedback.Text = "";
			var prompt = review = row.AddChild<Panel>();
			prompt.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
			var summary = prompt.AddChild<Label>();
			summary.Style.Set( "white-space:normal; word-break:break-all; flex-shrink:0;" );
			summary.Text = language
				? $"Véhicule {vehicleId} • Invité {account} • Remplace tout accès invité existant. Durée maximale • {name}"
				: $"Vehicle {vehicleId} • Guest {account} • Replaces any current guest pass. Maximum duration • {name}";
			DirectoryButton( row, language ? "Annuler" : "Cancel", false, _ =>
			{
				if ( ReferenceEquals( prompt, review ) ) Cancel();
			}, prompt );
			DirectoryButton( row, (language ? "Confirmer • " : "Confirm • ") + name, false, _ =>
			{
				checkGuests?.Invoke();
				if ( !ReferenceEquals( prompt, review ) || !Ready() || guest.Text != account ) return;
				Cancel();
				checkGuests?.Invoke();
				if ( !ReferenceEquals( chosen, pickedGuest ) ) return;
				if ( current == null || !Bound() || !current() || language != French || !Ready() || guest.Text != account ) return;
				feedback.Text = language ? "Demande envoyée. Vérifiez l’accès accordé séparément."
					: "Pass requested. Check the issued pass separately.";
				var sent = GarageActions.TryGrantPass( vehicleId, account, duration, status =>
				{
					if ( current == null || !Bound() || !current() || language != French || !Ready()
						|| guest.Text != account || !ReferenceEquals( chosen, pickedGuest ) ) return;
					feedback.Text = status switch
					{
						"ten_disabled" => language ? "Accès de 10 minutes désactivés. Revérifiez les durées." : "10-minute passes disabled. Check durations again.",
						"timed_only" => language ? "Accès de session désactivés. Revérifiez les durées." : "Session passes disabled. Check durations again.",
						"grant_limit" => language ? "Quota atteint." : "Grant limit reached.",
						"granted" or "short_granted" => (language ? "Accès accordé • " : "Pass granted • ") + name,
						_ => language ? "Attribution non confirmée." : "Grant unconfirmed."
					};
					if ( options.IsValid() ) options.Delete( true );
					options = null;
				}, out pendingGrant );
				if ( !sent ) feedback.Text = language ? "Demande indisponible." : "Request unavailable.";
			}, prompt );
		}
	}

	private void AddSeatFinder( Panel row )
	{
		var minimum = minimumPassengers;
		void ChangeMinimum( int value )
		{
			if ( value is < 1 or > 8 || minimum != minimumPassengers ) return;
			// Retire only the untouched party result. Typed IDs and unrelated picks stay.
			if ( pickedPartyRoot != null && pickedRoot && ownerRoot.IsValid() && ownerRoot.Text == pickedPartyRoot )
			{
				ownerRoot.Text = "";
				pickedRoot = false;
			}
			pickedPartyRoot = null;
			minimumPassengers = value;
			seatPage = parkedSeatPage = 1;
			ShowDirectories();
		}
		DirectoryButton( row, french ? "Un passager de moins" : "One fewer passenger", minimum == 1,
			_ => ChangeMinimum( minimum - 1 ) );
		DirectoryButton( row, french ? "Un passager de plus" : "One more passenger", minimum == 8,
			_ => ChangeMinimum( minimum + 1 ) );
		var label = french ? $"Trouver des véhicules • Conducteur libre • Passagers ≥ {minimum}"
			: $"Find vehicles • Driver seat free • Passengers ≥ {minimum}";
		AddPages( row, label, seatPage, next => seatPage = next,
			(page, language) => minimum == minimumPassengers && page == seatPage
				&& VehicleActions.TryFindGarageSeats( minimum, page, language ) );
		var parked = french ? $"Véhicules garés • Capacité prévue ≥ {minimum} passagers"
			: $"Parked vehicles • Designed for ≥ {minimum} passengers";
		AddPages( row, parked, parkedSeatPage, next => parkedSeatPage = next,
			(page, language) => minimum == minimumPassengers && page == parkedSeatPage
				&& VehicleActions.TryFindParkedGarageSeats( minimum, page, language ) );
	}

	private void AddSeatRead( Panel row, string title, Func<string> currentId )
	{
		DirectoryButton( row, title, false, language =>
		{
			var id = currentId();
			if ( id is null ) return;
			var requested = VehicleActions.TryRequestGarageSeats( id, language );
			if ( current == null || !Bound() || !current() || !ReferenceEquals( row, directory )
				|| language != French || currentId() != id ) return;
			feedback.Text = requested
				? (language ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).")
				: (language ? "ID de véhicule invalide." : "Invalid vehicle ID.");
		} );
	}

	private void RetireVehicles()
	{
		vehicleVisit = null;
		pendingVehicles?.Dispose();
		pendingVehicles = null;
	}

	private enum VehicleQuery
	{
		ExactModel, ModelPhrase, Label, LockedLabel, Seats, ActiveIssued, ParkedIssued, TimedIssued, SessionIssued,
		Nearest, NearestSeats, NearestModelSeats, NearestUnlocked, NearestParty
	}

	private void AddVehiclePicker( Panel row, TextEntry entry, Func<bool> currentEntry )
	{
		var modelField = exactModel;
		var model = modelField.Text;
		bool SameModel() => ReferenceEquals( exactModel, modelField ) && modelField.IsValid() && !modelField.IsDeleting
			&& ReferenceEquals( modelField.Parent, this ) && !modelField.Disabled && modelField.IsVisible && modelField.Text == model;
		var term = modelSearch.Text;
		var activeSearch = activeSearchPage;
		var parkedSearch = parkedSearchPage;
		var minimum = minimumPassengers;
		var activeSeats = seatPage;
		var parkedSeats = parkedSeatPage;
		var choices = row.AddChild<Panel>();
		choices.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
		bool BoundPicker() => current != null && Bound() && current() && ReferenceEquals( row, directory )
			&& currentEntry() && choices.IsValid() && !choices.IsDeleting && ReferenceEquals( choices.Parent, row );
		void Reset()
		{
			RetireVehicles();
			choices.DeleteChildren( true );
		}
		entry.OnTextEdited = _ =>
		{
			if ( !ReferenceEquals( row, directory ) || !ReferenceEquals( entry, ownerRoot ) ) return;
			if ( reviewingLock ) RetirePassReview();
			RetirePassTime();
			pickedRoot = false;
			scopedPick = null;
			pickedPartyRoot = null;
			if ( choices.IsValid() ) Reset();
		};

		void ClearScopedPick()
		{
			if ( !scopedPick.HasValue || !ReferenceEquals( row, directory ) || !ReferenceEquals( entry, ownerRoot )
				|| !entry.IsValid() || entry.IsDeleting || !ReferenceEquals( entry.Parent, row ) ) return;
			if ( reviewingLock ) RetirePassReview();
			RetirePassTime();
			scopedPick = null;
			pickedRoot = false;
			entry.Text = "";
		}

		void Read( VehicleQuery query, bool parked, int page, bool language )
		{
			var locale = Game.Language?.SelectedCode;
			var issuedScope = query switch
			{
				VehicleQuery.ActiveIssued => language ? "Véhicules actifs" : "Active vehicles",
				VehicleQuery.ParkedIssued => language ? "Véhicules rangés" : "Parked vehicles",
				VehicleQuery.TimedIssued => language ? "Accès temporaires" : "Timed passes",
				VehicleQuery.SessionIssued => language ? "Accès de session" : "Session passes",
				_ => null
			};
			var label = draft.Text;
			var revision = draftRevision;
			bool SameQuery() => query switch
			{
				VehicleQuery.Nearest => true,
				VehicleQuery.ActiveIssued => page == activeIssuedPage,
				VehicleQuery.ParkedIssued => page == parkedIssuedPage,
				VehicleQuery.TimedIssued => page == timedIssuedPage,
				VehicleQuery.SessionIssued => page == sessionIssuedPage,
				VehicleQuery.NearestUnlocked => !parked,
				VehicleQuery.NearestSeats or VehicleQuery.NearestParty => !parked && minimum == minimumPassengers,
				VehicleQuery.NearestModelSeats => !parked && minimum == minimumPassengers && SameModel(),
				VehicleQuery.Seats => minimum == minimumPassengers && page == (parked ? parkedSeatPage : seatPage),
				VehicleQuery.ModelPhrase => modelSearch.Text == term && !modelSearch.Disabled && modelSearch.IsVisible
					&& page == (parked ? parkedSearchPage : activeSearchPage),
				VehicleQuery.Label or VehicleQuery.LockedLabel => ReferenceEquals( revision, draftRevision ) && draft.Text == label
					&& !draft.Disabled && draft.IsVisible && page == (query == VehicleQuery.LockedLabel ? lockedLabelChoicePage : labelChoicePage),
				VehicleQuery.ExactModel => SameModel()
					&& page == (parked ? parkedChoicePage : activeChoicePage),
				_ => false
			};
			if ( !BoundPicker() || !SameQuery() ) return;
			Reset();
			// A manual edit owns the field. Only retire IDs tied to the previous query.
			ClearScopedPick();
			if ( !BoundPicker() || !SameQuery() ) return;
			var status = choices.AddChild<Label>();
			if ( !string.IsNullOrEmpty( entry.Text ) )
			{
				status.Text = language ? "Effacez d’abord l’ID du véhicule." : "Clear the vehicle ID first.";
				return;
			}
			var visit = vehicleVisit = new object();
			bool Active() => ReferenceEquals( visit, vehicleVisit ) && BoundPicker() && SameQuery()
				&& language == french && language == French && locale == Game.Language?.SelectedCode && string.IsNullOrEmpty( entry.Text );
			void Show( IReadOnlyList<string> ids )
			{
				if ( !Active() ) return;
				if ( issuedScope != null )
					status.Text = $"{issuedScope} • page {page} • " + (ids.Count == 0
						? (language ? "Aucun accès accordé sur cette page." : "No issued passes on this page.")
						: (language ? "Choisissez un ID, puis vérifiez l’accès accordé par ID." : "Choose an ID, then check the issued pass by ID."));
				else if ( query == VehicleQuery.LockedLabel )
					status.Text = ids.Count == 0
						? (language ? "Aucun véhicule verrouillé sur cette page." : "No locked vehicles on this page.")
						: (language ? "Vérifiez l’accès dans F6. Choisir un ID remplit uniquement le champ."
							: "Inspect access in F6. Choosing an ID only fills the field.");
				else status.Text = ids.Count == 0
					? (language ? "Aucun véhicule sur cette page." : "No vehicles on this page.")
					: query is VehicleQuery.NearestUnlocked or VehicleQuery.NearestParty
						? (language ? "Choisir l’ID du véhicule • Aucun accès ne sera accordé." : "Choose the vehicle ID • No pass will be granted.")
						: (language ? "Remplir uniquement l’ID du véhicule" : "Fill the vehicle ID only");
				foreach ( var id in ids )
				{
					if ( query == VehicleQuery.LockedLabel )
						DirectoryButton( row, (language ? "Vérifier l’accès" : "Inspect driver access") + $" • {id}", false, _ =>
						{
							if ( Active() ) VehicleActions.TryRequestDriverAccess( id, language );
						}, choices );
					DirectoryButton( row, id, false, _ =>
					{
						if ( !Active() ) return;
						RetireVehicles();
						entry.Text = id;
						pickedRoot = true;
						scopedPick = (issuedScope != null || query is VehicleQuery.Label or VehicleQuery.LockedLabel) ? query : null;
						pickedPartyRoot = query == VehicleQuery.NearestParty ? id : null;
						if ( BoundPicker() ) choices.DeleteChildren( true );
					}, choices );
				}
			}
			void ShowNearest( string id )
			{
				if ( !Active() ) return;
				if ( id == "" )
				{
					if ( query == VehicleQuery.NearestParty )
					{
						status.Text = language ? $"Aucun véhicule à partager avec au moins {minimum} places passagers libres."
							: $"No shareable vehicle with at least {minimum} free passenger seats.";
						return;
					}
					if ( query == VehicleQuery.NearestUnlocked )
					{
						status.Text = language ? "Aucun véhicule disponible pour le partage lors de la vérification."
							: "No vehicle available to share at the last check.";
						return;
					}
					if ( query == VehicleQuery.NearestModelSeats )
					{
						status.Text = language ? $"Aucun véhicule actif de ce modèle avec au moins {minimum} places passagers libres."
							: $"No eligible active vehicle of this model with ≥ {minimum} free passenger seats.";
						return;
					}
					if ( query == VehicleQuery.NearestSeats )
					{
						status.Text = language ? $"Aucun véhicule actif avec au moins {minimum} places passagers libres."
							: $"No eligible active vehicle with ≥ {minimum} free passenger seats.";
						return;
					}
					status.Text = parked
						? (language ? "Aucun véhicule stationné admissible." : "No eligible parked vehicle.")
						: (language ? "Aucun véhicule actif admissible." : "No eligible active vehicle.");
					return;
				}
				Show( new[] { id } );
			}
			status.Text = language ? "Lecture demandée. Vous pouvez réessayer." : "Vehicles requested. You can retry.";
			bool sent = query switch
			{
				VehicleQuery.Nearest => GarageActions.TryRequestNearestGarageChoice( parked, ShowNearest, out pendingVehicles ),
				VehicleQuery.ActiveIssued => GarageActions.TryRequestIssuedPassChoices( page, language, Show, out pendingVehicles ),
				VehicleQuery.ParkedIssued => GarageActions.TryRequestParkedIssuedChoices( page, language, Show, out pendingVehicles ),
				VehicleQuery.TimedIssued => GarageActions.TryRequestTimedIssuedChoices( page, language, Show, out pendingVehicles ),
				VehicleQuery.SessionIssued => GarageActions.TryRequestSessionIssuedChoices( page, language, Show, out pendingVehicles ),
				VehicleQuery.NearestUnlocked => GarageActions.TryRequestNearestUnlockedGarageChoice( ShowNearest, out pendingVehicles ),
				VehicleQuery.NearestParty => GarageActions.TryRequestNearestUnlockedSeatChoice( minimum, ShowNearest, out pendingVehicles ),
				VehicleQuery.NearestSeats => GarageActions.TryRequestNearestSeatChoice( minimum, ShowNearest, out pendingVehicles ),
				VehicleQuery.NearestModelSeats => GarageActions.TryRequestNearestModelSeatChoice( model, minimum,
					ShowNearest, out pendingVehicles ),
				VehicleQuery.Seats => GarageActions.TryRequestGarageSeatChoices( minimum, parked, page, language, Show, out pendingVehicles ),
				VehicleQuery.ModelPhrase => GarageActions.TryRequestGarageModelChoices( term, parked, page, language, Show, out pendingVehicles ),
				VehicleQuery.Label => GarageActions.TryRequestGarageLabelChoices( label, page, language, Show, out pendingVehicles ),
				VehicleQuery.LockedLabel => GarageActions.TryRequestLockedGarageLabelChoices( label, page, language, Show, out pendingVehicles ),
				VehicleQuery.ExactModel => GarageActions.TryRequestGarageExactModelChoices( model, parked, page, language, Show, out pendingVehicles ),
				_ => false
			};
			if ( !sent && Active() )
			{
				RetireVehicles();
				status.Text = language ? "Vérifiez la recherche ou la disponibilité du garage." : "Check the search or garage availability.";
			}
		}

		var labels = row.AddChild<Panel>();
		labels.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
		void BindLabels()
		{
			var revision = draftRevision;
			labels.DeleteChildren( true );
			bool CurrentLabel() => ReferenceEquals( revision, draftRevision ) && !draft.Disabled && draft.IsVisible;
			AddPageControls( row, french ? "Choisir par nom complet" : "Choose by full label", labelChoicePage,
				next => labelChoicePage = next, (page, language) => Read( VehicleQuery.Label, false, page, language ), labels, CurrentLabel );
			AddPageControls( row, french ? "Véhicules verrouillés par nom complet" : "Locked vehicles by full label",
				lockedLabelChoicePage, next => lockedLabelChoicePage = next,
				(page, language) => Read( VehicleQuery.LockedLabel, false, page, language ), labels, CurrentLabel );
		}
		refreshLabelChoices = () =>
		{
			Reset();
			if ( scopedPick is VehicleQuery.Label or VehicleQuery.LockedLabel ) ClearScopedPick();
			BindLabels();
		};
		BindLabels();
		AddPageControls( row, french ? "Choisir un accès accordé sur un véhicule actif" : "Choose an issued pass on an active vehicle",
			activeIssuedPage, next => activeIssuedPage = next, (page, language) => Read( VehicleQuery.ActiveIssued, false, page, language ) );
		AddPageControls( row, french ? "Choisir un accès accordé sur un véhicule rangé" : "Choose an issued pass on a parked vehicle",
			parkedIssuedPage, next => parkedIssuedPage = next, (page, language) => Read( VehicleQuery.ParkedIssued, true, page, language ) );
		AddPageControls( row, french ? "Accès temporaires accordés • actifs et rangés" : "Timed passes issued • active and parked",
			timedIssuedPage, next => timedIssuedPage = next, (page, language) => Read( VehicleQuery.TimedIssued, false, page, language ) );
		AddPageControls( row, french ? "Accès de session accordés • actifs et rangés" : "Session passes issued • active and parked",
			sessionIssuedPage, next => sessionIssuedPage = next, (page, language) => Read( VehicleQuery.SessionIssued, false, page, language ) );
		DirectoryButton( row, french ? "Trouver mon véhicule actif le plus proche" : "Find my nearest active vehicle",
			false, language => Read( VehicleQuery.Nearest, false, 1, language ) );
		DirectoryButton( row, french ? "Trouver mon véhicule le plus proche disponible pour le partage"
			: "Find my nearest vehicle available to share", false,
			language => Read( VehicleQuery.NearestUnlocked, false, 1, language ) );
		DirectoryButton( row, french ? $"Véhicule à partager le plus proche • Places passagers libres ≥ {minimum}"
			: $"Nearest shareable vehicle • Free passenger seats ≥ {minimum}", false,
			language => Read( VehicleQuery.NearestParty, false, 1, language ) );
		DirectoryButton( row, french ? "Trouver mon véhicule stationné le plus proche" : "Find my nearest parked vehicle",
			false, language => Read( VehicleQuery.Nearest, true, 1, language ) );
		DirectoryButton( row, french ? $"Véhicule actif le plus proche • ≥ {minimum} places passagers libres"
			: $"Nearest active vehicle • ≥ {minimum} free passenger seats", false,
			language => Read( VehicleQuery.NearestSeats, false, 1, language ) );
		DirectoryButton( row, french ? $"Véhicule actif le plus proche du modèle saisi • ≥ {minimum} places passagers libres"
			: $"Nearest active vehicle of the exact model • ≥ {minimum} free passenger seats", string.IsNullOrEmpty( model ),
			language => Read( VehicleQuery.NearestModelSeats, false, 1, language ) );
		DirectoryButton( row, french ? $"Choisir parmi les résultats actifs • page {activeSearch}"
			: $"Choose active search result • page {activeSearch}", false,
			language => Read( VehicleQuery.ModelPhrase, false, activeSearch, language ) );
		DirectoryButton( row, french ? $"Choisir parmi les résultats stationnés • page {parkedSearch}"
			: $"Choose parked search result • page {parkedSearch}", false,
			language => Read( VehicleQuery.ModelPhrase, true, parkedSearch, language ) );
		AddPageControls( row, french ? "Choisir par modèle exact • actifs" : "Choose by exact model • active", activeChoicePage,
			next => activeChoicePage = next, (page, language) => Read( VehicleQuery.ExactModel, false, page, language ) );
		AddPageControls( row, french ? "Choisir par modèle exact • stationnés" : "Choose by exact model • parked", parkedChoicePage,
			next => parkedChoicePage = next, (page, language) => Read( VehicleQuery.ExactModel, true, page, language ) );
		DirectoryButton( row, french ? $"Choisir • ≥ {minimum} places libres • page {activeSeats}"
			: $"Choose active • ≥ {minimum} free passenger seats • page {activeSeats}", false,
			language => Read( VehicleQuery.Seats, false, activeSeats, language ) );
		DirectoryButton( row, french ? $"Choisir • stationnés • capacité ≥ {minimum} passagers • page {parkedSeats}"
			: $"Choose parked • capacity ≥ {minimum} passengers • page {parkedSeats}", false,
			language => Read( VehicleQuery.Seats, true, parkedSeats, language ) );
	}

	private void RetireReferences()
	{
		referenceVisit = null;
		pendingReferences?.Dispose();
		pendingReferences = null;
	}

	private void AddReferencePicker( Panel row, TextEntry entry, Func<bool> currentEntry )
	{
		var page = borrowedPage;
		var choices = row.AddChild<Panel>();
		choices.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
		DirectoryButton( row, french ? "Formater la référence collée" : "Format pasted reference", false, language =>
		{
			if ( !BoundPicker() ) return;
			var input = entry.Text;
			Reset();
			if ( !BoundPicker() || entry.Text != input ) return;
			if ( !VehicleActions.TryNormalizeBorrowedReference( input, out var formatted ) )
			{
				feedback.Text = language
					? "Référence non nulle de 32 chiffres hexadécimaux requise (64 caractères maximum avec les espaces)."
					: "Enter a nonzero reference of 32 hex digits (64 characters maximum including whitespace).";
				return;
			}
			if ( input != formatted ) entry.Text = formatted;
			feedback.Text = language ? "Référence formatée. Accès non vérifié." : "Reference formatted. Pass not checked.";
		} );
		DirectoryButton( row, french ? $"Choisir une référence de retour • page {page}"
			: $"Choose a return reference • page {page}", false, Read );
		DirectoryButton( row, french ? "Trouver l’accès emprunté le plus proche" : "Find nearest borrowed pass",
			false, FindNearest );
		bool BoundPicker() => current != null && Bound() && current() && ReferenceEquals( directory, row )
			&& borrowedPage == page && currentEntry() && choices.IsValid() && !choices.IsDeleting
			&& ReferenceEquals( choices.Parent, row );
		void Reset()
		{
			RetireReferences();
			choices.DeleteChildren( true );
		}
		entry.OnTextEdited = _ =>
		{
			// Even editing and then restoring the same text retires the previous choices.
			if ( !ReferenceEquals( row, directory ) || !ReferenceEquals( entry, borrowerReturn ) ) return;
			RetirePassTime();
			pickedReference = false;
			if ( choices.IsValid() ) Reset();
		};

		void FindNearest( bool language )
		{
			if ( !BoundPicker() ) return;
			Reset();
			if ( !BoundPicker() ) return;
			var visit = referenceVisit = new object();
			var status = choices.AddChild<Label>();
			var locale = Game.Language?.SelectedCode;
			bool Active() => ReferenceEquals( visit, referenceVisit ) && BoundPicker() && language == French
				&& language == french && locale == Game.Language?.SelectedCode && status.IsValid() && !status.IsDeleting;
			status.Text = language ? "Recherche en cours. Vous pouvez réessayer." : "Looking up pass. You can retry.";
			if ( !GarageActions.TryRequestNearestBorrowedPassChoice( reference =>
			{
				if ( !Active() ) return;
				if ( reference == "" )
				{
					status.Text = language ? "Aucun accès emprunté admissible." : "No eligible borrowed pass.";
					return;
				}
				status.Text = language ? "Accès le plus proche lors de la recherche" : "Nearest pass at last check";
				DirectoryButton( row, language ? "Examiner cet accès (F6)" : "Inspect this pass (F6)", false, _ =>
				{
					if ( !Active() ) return;
					Reset();
					if ( !BoundPicker() || language != French || locale != Game.Language?.SelectedCode ) return;
					if ( VehicleActions.TryRequestBorrowedPass( reference, language ) && BoundPicker() )
						feedback.Text = language ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).";
				}, choices );
			}, out pendingReferences ) && Active() )
			{
				RetireReferences();
				status.Text = language ? "Recherche indisponible." : "Lookup unavailable.";
			}
		}

		void Read( bool language )
		{
			if ( !BoundPicker() ) return;
			Reset();
			if ( !BoundPicker() ) return;
			var status = choices.AddChild<Label>();
			if ( !string.IsNullOrEmpty( entry.Text ) )
			{
				status.Text = language ? "Effacez d’abord la référence saisie." : "Clear the entered reference first.";
				return;
			}
			var visit = referenceVisit = new object();
			bool Active() => ReferenceEquals( visit, referenceVisit ) && BoundPicker() && language == French
				&& language == french && string.IsNullOrEmpty( entry.Text ) && status.IsValid() && !status.IsDeleting;
			status.Text = language ? "Lecture demandée. Vous pouvez réessayer." : "References requested. You can retry.";
			if ( !GarageActions.TryRequestBorrowedPassChoices( page, language, references =>
			{
				if ( !Active() ) return;
				status.Text = references.Count == 0
					? (language ? "Aucune référence sur cette page." : "No references on this page.")
					: (language ? "Remplir le champ de retour uniquement" : "Fill the return field only");
				foreach ( var reference in references )
					DirectoryButton( row, reference, false, _ =>
					{
						if ( !Active() ) return;
						RetireReferences();
						entry.Text = reference;
						pickedReference = true;
						if ( BoundPicker() ) choices.DeleteChildren( true );
					}, choices );
			}, out pendingReferences ) && Active() )
			{
				RetireReferences();
				status.Text = language ? "Références indisponibles." : "References unavailable.";
			}
		}
	}

	private void RetirePassTime()
	{
		passTimeCurrent = null;
		passTimeRequest?.Dispose();
		passTimeRequest = null;
		if ( passTimeStatus.IsValid() && !passTimeStatus.IsDeleting ) passTimeStatus.Text = "";
		passTimeStatus = null;
	}

	private void AddPassTime( Panel row, string title, bool borrowed, Func<string> selection )
	{
		Label status = null;
		DirectoryButton( row, title, false, language =>
		{
			var id = selection();
			if ( id is null ) return;
			RetirePassTime();
			var locale = Game.Language?.SelectedCode;
			Func<bool> active = () => current != null && Bound() && current() && ReferenceEquals( row, directory )
				&& status.IsValid() && !status.IsDeleting && ReferenceEquals( status.Parent, row )
				&& Application.IsFocused && IsVisible && language == French && locale == Game.Language?.SelectedCode
				&& selection() == id;
			if ( !active() ) return;
			passTimeCurrent = active;
			passTimeStatus = status;
			status.Text = language ? "Durée demandée. Vous pouvez réessayer." : "Time requested. You can retry.";
			void Receive( int seconds )
			{
				if ( !ReferenceEquals( active, passTimeCurrent ) || !active() ) return;
				status.Text = seconds switch
				{
					0 => language ? "Accès indisponible." : "Pass unavailable.",
					-1 => language ? "Accès pour la session." : "Session-length pass.",
					_ => language ? $"Au dernier contrôle, il restait {seconds} s." : $"{seconds} seconds left at last check."
				};
			}
			var sent = borrowed ? GarageActions.TryRequestBorrowedPassWindow( id, Receive, out passTimeRequest )
				: GarageActions.TryRequestIssuedPassWindow( id, Receive, out passTimeRequest );
			if ( !sent && ReferenceEquals( active, passTimeCurrent ) && active() )
				status.Text = language ? "Vérifiez la saisie ou la disponibilité du garage." : "Check the input or garage availability.";
		} );
		status = row.AddChild<Label>();
	}

	private TextEntry AddGarageDraft( Panel row, string text, bool borrowed )
	{
		var entry = row.AddChild<TextEntry>();
		entry.Multiline = false;
		entry.MaxLength = borrowed ? 65 : 33; // Keep one extra character to reject a truncated paste.
		entry.Text = text;
		entry.Placeholder = borrowed
			? (french ? "Référence de retour dans F6 (32 caractères)" : "Return reference from F6 (32 characters)")
			: (french ? "ID de mon véhicule dans F6 (32 caractères)" : "Owned vehicle ID from F6 (32 characters)");
		entry.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		bool CurrentEntry() => entry.IsValid() && !entry.IsDeleting && !entry.Disabled && entry.IsVisible
			&& ReferenceEquals( entry.Parent, row ) && ReferenceEquals( entry, borrowed ? borrowerReturn : ownerRoot );
		if ( borrowed )
			AddReferencePicker( row, entry, CurrentEntry );
		else
		{
			AddVehiclePicker( row, entry, CurrentEntry );
			DirectoryButton( row, french ? "Revoir le verrouillage de l’accès invité" : "Review locking guest access",
				false, _ => ReviewGuestLock( row, entry, CurrentEntry, true ) );
			DirectoryButton( row, french ? "Revoir le déverrouillage de l’accès invité" : "Review unlocking guest access",
				false, _ => ReviewGuestLock( row, entry, CurrentEntry, false ) );
			AddSeatRead( row, french ? "Vérifier les places par ID" : "Check seats by ID",
				() => CurrentEntry() ? entry.Text : null );
		}
		AddPassTime( row, borrowed
			? (french ? "Durée de l’accès emprunté par référence" : "Check borrowed pass time by reference")
			: (french ? "Durée de l’accès accordé par ID" : "Check issued pass time by vehicle ID"),
			borrowed, () => CurrentEntry() ? entry.Text : null );
		var checkTitle = borrowed
			? (french ? "Vérifier cet accès emprunté" : "Check this borrowed pass")
			: (french ? "Vérifier l’accès accordé par ID" : "Check issued pass by ID");
		DirectoryButton( row, checkTitle, false, language =>
		{
			if ( !CurrentEntry() ) return;
			var id = entry.Text;
			var requested = borrowed ? VehicleActions.TryRequestBorrowedPass( id, language )
				: VehicleActions.TryRequestIssuedPass( id, language );
			if ( current == null || !Bound() || !current() || !ReferenceEquals( row, directory )
				|| language != French || !CurrentEntry() || entry.Text != id ) return;
			feedback.Text = requested
				? (language ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).")
				: borrowed ? (language ? "Référence de retour invalide." : "Invalid return reference.")
				: (language ? "ID de véhicule invalide." : "Invalid vehicle ID.");
		} );
		var title = borrowed
			? (french ? "Préremplir le retour d’un accès" : "Open single-pass return draft")
			: (french ? "Préremplir la recherche du garage" : "Open garage with ID");
		DirectoryButton( row, title, false, language =>
		{
			if ( !CurrentEntry() ) return;
			var id = entry.Text;
			if ( id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key )
				|| key == Guid.Empty || key.ToString( "N" ) != id )
			{
				feedback.Text = language ? "Saisissez un ID non nul de 32 chiffres hexadécimaux minuscules."
					: "Enter a nonzero ID with 32 lowercase hexadecimal digits.";
				return;
			}
			var opened = borrowed ? VehicleActions.TryOpenPassReturn( id ) : VehicleActions.TryOpenGarageLookup( id );
			if ( current == null || !Bound() || !current() || !ReferenceEquals( row, directory )
				|| language != French || !CurrentEntry() || entry.Text != id ) return;
			feedback.Text = opened ? "" : (language ? "Garage indisponible." : "Garage unavailable.");
		} );
		return entry;
	}

	private void DirectoryButton( Panel row, string title, bool disabled, Action<bool> activate, Panel section = null )
	{
		var language = french;
		var parent = section ?? row;
		var button = parent.AddChild<Button>();
		button.Text = title;
		button.Style.Set( "background-color:#245967; color:white; padding:10px; pointer-events:all; cursor:pointer;" );
		button.Disabled = disabled;
		button.AddEventListener( "onclick", () =>
		{
			if ( current == null || language != french || !ReferenceEquals( row, directory ) ) return;
			if ( !CanUseGarage() ) return;
			if ( !Application.IsFocused || !button.IsValid() || button.Disabled || !ReferenceEquals( button.Parent, parent )
				|| !parent.IsValid() || (section != null && !ReferenceEquals( parent.Parent, row ))
				|| button.AncestorsAndSelf.Any( p => p.IsDeleting || !p.IsVisible || p.HasClass( "disabled" ) ) ) return;
			if ( language != French || !ReferenceEquals( row, directory ) ) return;
			activate( language );
		} );
	}

	private void AddPages( Panel row, string name, int shown, Action<int> selectPage, Func<int, bool, bool> read )
	{
		AddPageControls( row, name, shown, selectPage, (page, language) =>
		{
			var requested = read( page, language );
			if ( current == null || !Bound() || !current() || !ReferenceEquals( row, directory ) || french != French ) return;
			feedback.Text = requested
				? (french ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).")
				: (french ? "Recherche indisponible." : "Lookup unavailable.");
		} );
	}

	private void AddPageControls( Panel row, string name, int shown, Action<int> selectPage, Action<int, bool> read,
		Panel section = null, Func<bool> stillCurrent = null )
	{
		void PageButton( string title, int change )
		{
			int target = shown + change;
			DirectoryButton( row, title, target is < 1 or > int.MaxValue / 3, language =>
			{
				if ( stillCurrent != null && !stillCurrent() ) return;
				if ( change != 0 )
				{
					selectPage( target );
					ShowDirectories();
					return;
				}
				read( shown, language );
			}, section );
		}
		PageButton( french ? "Page précédente" : "Previous page", -1 );
		PageButton( $"{name} • page {shown}", 0 );
		PageButton( french ? "Page suivante" : "Next page", 1 );
	}

	private void ReplaceGarageVisit()
	{
		var next = GarageActions.CaptureGarageVisit();
		if ( !next() ) { Detach(); return; }
		current = null;
		CancelSnapshots();
		CancelTitle();
		selectedId = selectedModel = null;
		activeOwnerRow = false;
		draftRevision = new object();
		// Keep typed drafts. A picker result belongs only to its original garage view.
		if ( pickedRoot && ownerRoot.IsValid() ) ownerRoot.Text = "";
		if ( pickedReference && borrowerReturn.IsValid() ) borrowerReturn.Text = "";
		pickedRoot = pickedReference = false;
		pickedPartyRoot = null;
		garage = next;
		BindLabelActions();
		Localize();
		current = CurrentGarage;
		feedback.Text = french ? "Garage modifié. Vérifiez vos brouillons et sélectionnez de nouveau le véhicule."
			: "Garage changed. Check your drafts and select the vehicle again.";
	}

	public override void Tick()
	{
		base.Tick();
		if ( current == null ) return;
		if ( !Bound() || !session() ) { Detach(); return; }
		if ( !garage() ) { ReplaceGarageVisit(); return; }
		if ( french != French ) Localize();
		if ( passTimeCurrent != null && !passTimeCurrent() ) RetirePassTime();
		checkPassExpiry?.Invoke();
		checkGuests?.Invoke();
	}

	public void Detach()
	{
		Release();
		if ( this.IsValid() && !IsDeleting ) Delete( true );
	}

	private void Release()
	{
		current = null;
		session = garage = null;
		retainedGuest = "";
		ReleaseGuest();
		CancelSnapshots();
		if ( modelSearch.IsValid() ) modelSearch.OnTextEdited = null;
		if ( exactModel.IsValid() ) exactModel.OnTextEdited = null;
		ownerRoot = borrowerReturn = exactModel = null;
		driverDraft = null;
		CancelTitle();
		selectedId = null;
		selectedModel = null;
		copyTitle = null;
		owner = null;
	}

	public override void Delete( bool immediate = false )
	{
		Release();
		base.Delete( immediate );
	}

	public override void OnDeleted()
	{
		Release();
		base.OnDeleted();
	}
}
#endif
