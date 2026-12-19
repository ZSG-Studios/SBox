#if !SERVER
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DarkRPNext.Api;
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;

namespace CityExamples;

/// <summary>One instance per open menu. Only the request and paging buttons contact the host.</summary>
public sealed class OrchardBrowser : IDisposable
{
	private readonly Scene scene = Game.ActiveScene;
	private readonly Player pawn = Player.FindLocalPlayer();
	private readonly CityOverlay.Audience audience;
	private readonly long account;
	private object inventoryButtons;
	private object goalButtons;
	private bool disposed;

	public OrchardBrowser()
	{
		if ( Connection.Local is { } local )
		{
			audience = new( GameManager.Current, local, local.Id );
			account = local.SteamId.Value;
		}
		if ( !IsCurrent ) Dispose();
	}

	internal bool IsCurrent => !disposed && Networking.IsActive && !Game.IsOnMenu
		&& ReferenceEquals( scene, Game.ActiveScene ) && audience?.IsBound == true
		&& audience.Local.SteamId.Value == account
		&& pawn.IsValid() && pawn.Active && pawn.Scene == scene && !pawn.GameObject.IsDestroyed
		&& ReferenceEquals( pawn, Player.FindLocalPlayer() ) && ReferenceEquals( pawn.Network.Owner, audience.Local );

	public void Dispose()
	{
		if ( disposed ) return;
		disposed = true;
		inventoryButtons = goalButtons = null;
		SelectionRetired?.Invoke();
		SelectionRetired = null;
	}

	internal bool CanActivate()
	{
		if ( !IsCurrent ) { Dispose(); return false; }
		return Application.IsFocused && pawn.Health > 0 && InputFocus.Current is not TextEntry
			&& InputFocus.Next is not TextEntry && !CityOverlay.ReportOpen( scene )
			&& !scene.GetAllComponents<CityOverlay>().Any()
			&& !scene.GetAllComponents<PrivateReplies>().Any( reply => reply.HandlesInput || reply.CoversEditor );
	}

	internal const string AppleId = "orchardtray.apple";
	private const string PearId = "orchardtray.pear";
	public string SelectedId { get; private set; } = AppleId;
	public string AppleLabel { get; init; }
	public string PearLabel { get; init; }
	private bool french;
	internal object SelectionVersion { get; private set; } = new();
	internal event Action SelectionRetired;
	public bool French
	{
		get => french;
		set
		{
			if ( french == value ) return;
			french = value;
			SelectionVersion = new object();
			SelectionRetired?.Invoke();
		}
	}
	public string Filter { get; private set; } = "";
	public int Page { get; private set; } = 1;
	public int? GoalPage { get; private set; }
	public int? SelectedGoal { get; private set; }

	public void SelectFruit( bool pear ) => SelectHeldItem( pear ? PearId : AppleId );

	internal void SelectHeldItem( string id )
	{
		SelectedId = id;
		SelectionVersion = new object();
		SelectionRetired?.Invoke();
	}

	public bool SetFilter( string term )
	{
		if ( !InventorySearch.IsValidTerm( term ) ) return false;
		Filter = term;
		Page = 1;
		return true;
	}

	public void ClearFilter()
	{
		Filter = "";
		Page = 1;
	}

	public bool RequestCount() => CanActivate() && InventoryActions.TryRequestCount( SelectedId, French );
	public bool RequestLowStacks( int maximumQuantity, int page ) =>
		CanActivate() && InventoryActions.TryRequestLowStacks( maximumQuantity, page, French );
	public bool RequestPage() => Browse( Page );
	public bool Previous() => Browse( Page - 1 );
	public bool Next() => Browse( Page + 1 );

	public void AddButtons( Action<string, Action> addButton ) => AddButtons( addButton, true );
	internal void AddButtons( Action<string, Action> addButton, bool includeCount, Action suggest = null ) =>
		Bind( addButton, add => BuildInventory( add, includeCount, suggest ), false );
	public void AddGoalButtons( Action<string, Action> addButton ) => Bind( addButton, BuildGoals, true );

	private void Bind( Action<string, Action> addButton, Action<Action<string, Action>> build, bool goals )
	{
		if ( !IsCurrent ) return;
		var token = new object();
		if ( goals ) goalButtons = token;
		else inventoryButtons = token;
		// Registration can invoke a callback immediately or fail partway through.
		var ready = false;
		build( (label, click) => addButton( label, () =>
		{
			if ( ready && ReferenceEquals( token, goals ? goalButtons : inventoryButtons ) && CanActivate() )
				click();
		} ) );
		ready = IsCurrent;
	}

	private void BuildInventory( Action<string, Action> addButton, bool includeCount, Action suggest )
	{
		// Captions are display data only. Resolve the selected ID and language at click time.
		addButton( AddonMetadata.Plain( AppleLabel, 64 ) ? AppleLabel : (French ? "Pomme" : "Apple"), () => SelectFruit( false ) );
		addButton( AddonMetadata.Plain( PearLabel, 64 ) ? PearLabel : (French ? "Poire" : "Pear"), () => SelectFruit( true ) );
		if ( includeCount ) addButton( "Count selected", () => RequestCount() );
		addButton( French ? "Détails de la pile sélectionnée" : "Selected stack details",
			() => InventoryActions.TryInspectHeldStack( SelectedId, French ) );
		addButton( French ? "Vérifier la protection de l’objet choisi" : "Check selected item's discard protection",
			() => InventoryActions.TryRequestDiscardProtection( SelectedId, French ) );
		addButton( "Check food value", () => NeedsActions.TryRequestFoodInfo( SelectedId, French ) );
		addButton( "Open food controls", CityGuide.OpenNeeds );
		addButton( "Open food picker", CityGuide.OpenFoodPicker );
		addButton( "Check my needs", () => NeedsActions.RequestStatus( French ) );
		addButton( "Suggest held food / Suggérer un aliment", suggest ?? (() => NeedsActions.RequestFoodSuggestion( French )) );
		addButton( "Filter by fruit", () => SetFilter( "fruit" ) );
		addButton( "Clear filter", ClearFilter );
		addButton( "Read page", () => RequestPage() );
		// These reads use the whole inventory and leave the current filter and selection intact.
		addButton( "Inventory summary", () => InventoryActions.RequestSummary( French ) );
		addButton( "Largest stacks • current page", () => InventoryActions.TryRequestLargestStacks( Page, French ) );
		addButton( "Delisted stacks • current page", () => InventoryActions.TryRequestDelistedStacks( Page, French ) );
		addButton( "Check discard rules / Règles de suppression manuelle (F6)",
			() => InventoryActions.RequestDiscardRules( French ) );
		addButton( "Protection summary / Bilan des protections (F6)",
			() => InventoryActions.RequestProtectedSummary( French ) );
		addButton( French ? "Piles protégées • page actuelle" : "Protected stacks • current page",
			() => InventoryActions.TryRequestProtectedStacks( Page, French ) );
		addButton( "Previous", () => Previous() );
		addButton( "Next", () => Next() );
	}

	private void BuildGoals( Action<string, Action> addButton )
	{
		for ( int page = 1; page <= 4; page++ )
		{
			int number = page;
			addButton( $"Goals page {number}", () =>
			{
				if ( !InventoryActions.TryRequestGoals( number, French ) ) return;
				GoalPage = number;
				SelectedGoal = null;
			} );
		}

		for ( int row = 1; row <= 3; row++ )
		{
			int position = row;
			addButton( $"Select row {position}", () => SelectedGoal = (GoalPage - 1) * 3 + position );
		}

		addButton( "Read selected goal", () =>
		{
			if ( SelectedGoal is int index ) InventoryActions.TryRequestCollection( index, French );
		} );
		addButton( "Open selected sources", () =>
		{
			if ( SelectedGoal is int index ) CityGuide.TryOpenCollectionSources( index );
		} );
	}

	private bool Browse( int page )
	{
		if ( !CanActivate() ) return false;
		var valid = Filter.Length == 0
			? CityGuide.TryRequestInventoryPage( page, French )
			: InventoryActions.TryFind( Filter, page, French );
		if ( valid ) Page = page;
		return valid;
	}
}

/// <summary>One private menu visit. Detach before hiding or reusing the parent.</summary>
public sealed class OrchardBrowserPanel : Panel
{
	private Panel owner;
	private Label discardStatus;
	private IDisposable discardObserver;
	private IDisposable discardLimitRead;
	private Panel review;
	private Panel amountReview;
	private bool reviewFrench;
	private string reviewLanguage;
	private object reviewVersion;
	private double? reviewStarted;
	private bool awaitingProtection;
	private TextEntry target;
	private TextEntry protectionTag;
	private TextEntry stockLimit;
	private Panel estimateRow;
	private Panel reclaimableRow;
	private int reclaimablePage = 1;
	private object reclaimableVersion;
	private Panel unprotectedRow;
	private int unprotectedPage = 1;
	private object unprotectedSelection;
	private object unprotectedVersion;
	private object estimateSelection;
	private object estimateVersion;
	private string estimateDraft;
	private (string Id, int Total)? firstTarget, secondTarget;
	// Only the inactive list is stored. The active list lives in the existing fields and selection.
	private sealed record RestockList( (string Id, int Total)? First, (string Id, int Total)? Second,
		string Product, string DesiredTotal );
	private RestockList otherList;
	private bool listB;
	private Label resultHint;
	private bool attached;
	public OrchardBrowser Browser { get; private set; }

	private bool Current => this.IsValid() && !IsDeleting && owner.IsValid() && !owner.IsDeleting
		&& discardStatus.IsValid() && !discardStatus.IsDeleting && ReferenceEquals( discardStatus.Parent, this )
		&& protectionTag.IsValid() && !protectionTag.IsDeleting && ReferenceEquals( protectionTag.Parent, this )
		&& stockLimit.IsValid() && !stockLimit.IsDeleting && ReferenceEquals( stockLimit.Parent, this )
		&& target.IsValid() && !target.IsDeleting && ReferenceEquals( target.Parent, this )
		&& estimateRow.IsValid() && !estimateRow.IsDeleting && ReferenceEquals( estimateRow.Parent, this )
		&& unprotectedRow.IsValid() && !unprotectedRow.IsDeleting && ReferenceEquals( unprotectedRow.Parent, this )
		&& ReferenceEquals( Parent, owner ) && Browser?.IsCurrent == true;

	public static bool TryAttach( Panel parent, bool french, out OrchardBrowserPanel menu ) =>
		TryAttach( parent, french, null, null, out menu );

	public static bool TryAttach( Panel parent, bool french, string appleLabel, string pearLabel, out OrchardBrowserPanel menu )
	{
		menu = null;
		if ( !parent.IsValid() || parent.IsDeleting || parent.Children.OfType<OrchardBrowserPanel>().Any() )
			return false;
		var browser = new OrchardBrowser { French = french, AppleLabel = appleLabel, PearLabel = pearLabel };
		if ( !browser.IsCurrent ) return false;
		var view = parent.AddChild<OrchardBrowserPanel>();
		try
		{
			view.owner = parent;
			view.Browser = browser;
			view.Style.Set( "flex-direction:column; gap:8px; padding:14px; overflow:scroll; background-color:#142333; color:white; pointer-events:all;" );
			browser.AddButtons( view.AddAction, includeCount: false, suggest: view.SuggestMeal );
			view.discardStatus = view.AddChild<Label>();
			view.discardStatus.Tokenize = false;
			view.discardStatus.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
			browser.SelectionRetired += view.StopObservingDiscard;
			view.AddRestockView();
			view.AddEstimate();
			view.unprotectedRow = view.AddChild<Panel>();
			view.unprotectedRow.Style.Set( "flex-direction:column; flex-shrink:0;" );
			view.BindUnprotected();
			browser.AddGoalButtons( view.AddAction );
			view.AddTagProtection();
			view.AddAction( "Review held stack protection / Revoir la protection des piles", view.ReviewProtection );
			view.AddAction( "Review removal for an empty stack / Vérifier le retrait pour une pile vide", view.ReviewDepleted );
			view.AddAction( "Review all unused protections / Vérifier toutes les protections inutilisées", view.ReviewUnusedProtections );
			view.resultHint = view.AddChild<Label>();
			if ( !view.Current ) return false;
			view.attached = true;
			menu = view;
			return true;
		}
		finally
		{
			if ( menu is null ) view.Detach();
		}
	}

	private string[] quickSlots = new string[3];

	private void BindUnprotected( int quantity = 1 )
	{
		StopLimitRead();
		var page = unprotectedPage;
		var french = Browser.French;
		var id = Browser.SelectedId;
		var selection = unprotectedSelection = Browser.SelectionVersion;
		var version = unprotectedVersion = new object();
		unprotectedRow.DeleteChildren( true );
		bool SameSelection() => attached && Current && ReferenceEquals( version, unprotectedVersion )
			&& page == unprotectedPage && ReferenceEquals( selection, Browser.SelectionVersion )
			&& Browser.SelectedId == id && french == Browser.French;

		var slots = quickSlots;
		for ( var i = 0; i < slots.Length; i++ )
		{
			var index = i;
			var label = slots[i] == null
				? (french ? $"Case {i + 1} • Ajouter {id}" : $"Slot {i + 1} • Add {id}")
				: (french ? $"Case {i + 1} • Enlever {slots[i]} de la liste" : $"Slot {i + 1} • Unlist {slots[i]}");
			AddAction( unprotectedRow, label, () =>
			{
				if ( !SameSelection() || !Browser.CanActivate() || !ReferenceEquals( slots, quickSlots ) ) return;
				var updated = slots.ToArray();
				updated[index] = slots[index] == null ? id : null;
				quickSlots = updated;
				BindUnprotected( quantity );
			} );
		}
		if ( slots.Any( slot => slot != null ) )
			AddAction( unprotectedRow, french ? "Vérifier les protections à retirer des cases" : "Review quick-slot unlocks",
				() => { if ( SameSelection() ) ReviewRemoval( RemovalScope.Quick, slots ); } );

		AddAction( unprotectedRow, french ? "Examiner les plus grandes piles" : "Inspect largest stacks",
			() => BrowseStackChoices( 1, StackList.Largest ) );
		AddAction( unprotectedRow, french ? "Examiner les plus petites piles" : "Inspect smallest stacks",
			() => BrowseStackChoices( 1, StackList.Smallest ) );
		AddAction( unprotectedRow, french ? "Examiner les piles hors catalogue" : "Inspect delisted stacks",
			() => BrowseStackChoices( 1, StackList.Delisted ) );
		AddAction( unprotectedRow, french ? "Revoir la protection des piles hors catalogue" : "Review protecting delisted stacks",
			() => { if ( SameSelection() ) ReviewProtection( null, delisted: true ); } );
		AddAction( unprotectedRow, french ? "Revoir le retrait des protections hors catalogue" : "Review unlocking delisted stacks",
			() => { if ( SameSelection() ) ReviewRemoval( RemovalScope.Delisted ); } );
		AddAction( unprotectedRow, french ? "Choisir une pile à réexaminer" : "Choose a stack for fresh review",
			() => BrowseStackChoices( 1, StackList.Reclaimable ) );
		AddAction( unprotectedRow, (french ? "Quantité et protections" : "Check quantity and locks") + $" • {id}", () =>
		{
			if ( SameSelection() && Browser.CanActivate() ) CheckStackProtection( id, SameSelection );
		} );
		// Keep the advisory cap separate from receipts and the caller's exact retry quantity.
		var cap = unprotectedRow.AddChild<Label>();
		cap.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
		AddAction( unprotectedRow, french ? "Vérifier la limite de suppression" : "Check discard limit", () =>
		{
			bool CurrentRow() => SameSelection() && cap.IsValid() && !cap.IsDeleting
				&& ReferenceEquals( cap.Parent, unprotectedRow );
			if ( !Browser.CanActivate() || !CurrentRow() ) return;
			StopLimitRead();
			cap.Text = french ? "Limite demandée. Vous pouvez réessayer." : "Limit requested. You can check again.";
			var sent = InventoryActions.TryRequestDiscardLimit( limit =>
			{
				if ( !CurrentRow() ) return;
				cap.Text = limit == 0
					? (french ? "Nouvelles suppressions désactivées." : "New discards disabled.")
					: (french ? $"Dernière limite vérifiée • Unités par nouvelle suppression · {limit}"
						: $"Last checked limit • Units per new discard · {limit}");
			}, out var read );
			if ( !CurrentRow() ) { read?.Dispose(); return; }
			discardLimitRead = read;
			if ( !sent ) cap.Text = french ? "Limite indisponible." : "Limit unavailable.";
		} );

		// Quantity changes only rebuild local controls. A preview never starts a reviewed discard.
		void Adjust( int next )
		{
			if ( Browser.CanActivate() && SameSelection() ) BindUnprotected( next );
		}
		if ( quantity > 1 ) AddAction( unprotectedRow, french ? "Une unité de moins" : "One fewer unit", () => Adjust( quantity - 1 ) );
		if ( quantity < 8 ) AddAction( unprotectedRow, french ? "Une unité de plus" : "One more unit", () => Adjust( quantity + 1 ) );
		var title = french ? "Aperçu de la place libérée sans suppression" : "Preview space freed without discarding";
		AddAction( unprotectedRow, $"{title} • {id} × {quantity} (F6)", () =>
		{
			if ( !Browser.CanActivate() || !SameSelection() ) return;
			if ( InventoryActions.TryPreviewDiscardRoom( id, quantity, french ) && SameSelection() )
				resultHint.Text = french ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).";
		} );

		void Activate( int change )
		{
			if ( !Browser.CanActivate() || !SameSelection() ) return;
			if ( change != 0 )
			{
				unprotectedPage = page + change;
				BindUnprotected( quantity );
				return;
			}
			if ( InventoryActions.TryRequestUnprotectedStacks( page, french ) && SameSelection() )
				resultHint.Text = french ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).";
		}
		if ( page > 1 ) AddAction( unprotectedRow, french ? "Page précédente" : "Previous page", () => Activate( -1 ) );
		AddAction( unprotectedRow, (french ? "Piles non protégées" : "Unprotected stacks") + $" • {page}", () => Activate( 0 ) );
		AddAction( unprotectedRow, (french ? "Examiner les piles sans protection personnelle" : "Inspect stacks without personal protection")
			+ $" • Page {page}", () =>
		{
			if ( SameSelection() ) BrowseStackChoices( page, StackList.Unprotected );
		} );
		if ( page < int.MaxValue / 4 ) AddAction( unprotectedRow, french ? "Page suivante" : "Next page", () => Activate( 1 ) );
	}

	private void CheckStackProtection( string id, Func<bool> sameSelection )
	{
		var french = Browser.French;
		var started = RealTime.NowDouble;
		BeginReview( id + (french ? " • Ce relevé ne permet pas de jeter l’article."
			: " • This snapshot does not authorize discard.") );
		var row = review;
		reviewStarted = started;
		var status = row.AddChild<Label>();
		status.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
		status.Text = french ? "Vérification des protections…" : "Checking protections…";
		bool Active() => ReferenceEquals( row, review ) && sameSelection() && ReviewCurrent() && WithinReview( started )
			&& status.IsValid() && !status.IsDeleting && ReferenceEquals( status.Parent, row );
		string Flag( bool value ) => value ? (french ? "oui" : "yes") : (french ? "non" : "no");
		string Snapshot( int count, bool locked, bool restricted ) => french
			? $"Quantité détenue • {count}\nProtection personnelle • {Flag( locked )}\nRestriction du serveur • {Flag( restricted )}"
			: $"Held • {count}\nPersonal lock • {Flag( locked )}\nServer restriction • {Flag( restricted )}";
		var sent = InventoryActions.TryRequestStackProtection( id, (held, personal, serverProtected) =>
		{
			if ( !Active() ) return;
			status.Text = Snapshot( held, personal, serverProtected );
			if ( held <= 0 ) return;
			var confirm = personal
				? (french ? "Confirmer le retrait de la protection personnelle" : "Confirm removing personal protection")
				: (french ? "Confirmer la protection personnelle" : "Confirm adding personal protection");
			var language = reviewLanguage;
			AddAction( row, $"{confirm} • {id} × {held}", () =>
			{
				if ( !Active() ) return;
				CancelReview();
				if ( !sameSelection() || review != null || !Browser.CanActivate()
					|| language != Game.Language?.SelectedCode || !WithinReview( started ) ) return;
				BeginReview( id, french ? "Fermer" : "Close" );
				var outcome = review;
				var submitted = RealTime.NowDouble;
				reviewStarted = submitted;
				awaitingProtection = true;
				var result = outcome.AddChild<Label>();
				result.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
				result.Text = french ? "En attente de l’état du serveur…" : "Waiting for host state…";
				bool Waiting() => awaitingProtection && ReferenceEquals( outcome, review ) && sameSelection()
					&& ReviewCurrent() && WithinReview( submitted ) && result.IsValid() && !result.IsDeleting
					&& ReferenceEquals( result.Parent, outcome );
				void Receive( int count, bool locked, bool restricted )
				{
					if ( !Waiting() ) return;
					awaitingProtection = false;
					reviewStarted = null;
					pickerRequest = null;
					var heading = count != held || locked == personal
						? (french ? "État différent. Vérifiez à nouveau la pile." : "State differs. Check the stack again.")
						: (french ? "État communiqué par le serveur" : "Host-reported state");
					result.Text = heading + "\n" + Snapshot( count, locked, restricted );
				}
				if ( !Waiting() ) return;
				var requested = InventoryActions.TrySetReviewedProtection( id, held, personal, !personal, french,
					Receive, out var observer );
				if ( !Waiting() ) { observer?.Dispose(); return; }
				if ( requested ) { pickerRequest = observer; return; }
				CancelReview();
				if ( sameSelection() ) resultHint.Text = french ? "État inconnu. Vérifiez à nouveau la pile."
					: "State unknown. Check the stack again.";
			} );
		}, out var read );
		if ( !Active() ) { read?.Dispose(); return; }
		pickerRequest = read;
		if ( sent ) return;
		CancelReview();
		if ( sameSelection() ) resultHint.Text = french ? "Protections indisponibles." : "Protection check unavailable.";
	}

	private bool TryStockLimit( out int maximum )
	{
		maximum = 0;
		var text = stockLimit.Text;
		return !stockLimit.Disabled && stockLimit.IsVisible && text is { Length: >= 1 and <= 4 }
			&& text.All( c => c is >= '0' and <= '9' )
			&& int.TryParse( text, NumberStyles.None, CultureInfo.InvariantCulture, out maximum )
			&& maximum is >= 1 and <= 9999;
	}

	// Paging is local. A protection review covers the threshold across all pages.
	private void AddRestockView()
	{
		var page = 1;
		var settings = AddChild<Label>();
		settings.Style.Set( "flex-shrink:0; white-space:normal;" );
		void Show() => settings.Text = $"Threshold / Seuil (1–9999) • Low stock maximum / Maximum du stock faible • High stock minimum / Minimum du stock élevé\nLow stock / Stock faible • Page {page}";
		Show();
		stockLimit = AddChild<TextEntry>();
		stockLimit.Multiline = false;
		stockLimit.MaxLength = 5;
		stockLimit.Text = "3";
		stockLimit.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		stockLimit.OnTextEdited = _ =>
		{
			if ( !attached || !Current ) return;
			CancelReview();
			page = 1;
			Show();
		};
		bool Limit( out int maximum )
		{
			if ( TryStockLimit( out maximum ) ) return true;
			resultHint.Text = Browser.French ? "Saisissez un seuil de 1 à 9999." : "Enter a limit from 1 to 9999.";
			return false;
		}

		AddAction( "Change limit / Changer le seuil (1, 3, 5)", () =>
		{
			if ( !Browser.CanActivate() ) return;
			stockLimit.Text = stockLimit.Text switch { "1" => "3", "3" => "5", _ => "1" };
			page = 1;
			Show();
		} );
		AddAction( "Previous low stock page / Page précédente", () =>
		{
			if ( !Browser.CanActivate() || page <= 1 ) return;
			page--;
			Show();
		} );
		AddAction( "Next low stock page / Page suivante", () =>
		{
			if ( !Browser.CanActivate() || page >= 9999 ) return;
			page++;
			Show();
		} );
		AddAction( "Read low stock / Consulter le stock faible", () =>
		{
			if ( Limit( out var maximum ) && Browser.RequestLowStacks( maximum, page ) && attached && Current )
				resultHint.Text = Browser.French ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).";
		} );
		AddAction( "Review low-stock protection / Revoir la protection du stock faible", () =>
		{
			if ( Browser.CanActivate() && Limit( out var maximum ) ) ReviewProtection( null, threshold: maximum );
		} );
		AddAction( "Inspect high stock (≥) / Examiner le stock élevé (≥)", () =>
		{
			if ( Browser.CanActivate() && Limit( out _ ) ) BrowseStackChoices( 1, StackList.High );
		} );
		AddAction( "Review high-stock protection (≥) / Revoir la protection du stock élevé (≥)", () =>
		{
			if ( Browser.CanActivate() && Limit( out var minimum ) ) ReviewProtection( null, threshold: minimum, high: true );
		} );
	}

	private void AddEstimate()
	{
		target = AddChild<TextEntry>();
		target.Multiline = false;
		target.MaxLength = 5; // Keep an excess digit so a long paste cannot become a valid prefix.
		target.Placeholder = "Desired total / Total souhaité (1–9999)";
		target.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		estimateRow = AddChild<Panel>();
		estimateRow.Style.Set( "flex-direction:column; flex-shrink:0;" );
		BindEstimate();
	}

	private void BindTargetEdits( object version )
	{
		target.OnTextEdited = _ =>
		{
			if ( !attached || !Current || !ReferenceEquals( version, estimateVersion ) ) return;
			CancelReview();
			if ( !attached || !Current || !ReferenceEquals( version, estimateVersion ) ) return;
			resultHint.Text = "";
			BindEstimate();
		};
	}

	private void SwitchRestockList()
	{
		// No receipts, vendor fields or suggested quantities belong to the saved list.
		if ( review != null || pickerRequest != null ) CancelReview();
		if ( !attached || !Current || review != null || !Browser.CanActivate() ) return;
		estimateVersion = null;
		target.OnTextEdited = null;
		var next = otherList;
		otherList = new( firstTarget, secondTarget, Browser.SelectedId, target.Text );
		listB = !listB;
		firstTarget = next?.First;
		secondTarget = next?.Second;
		// Rotate the selection token even when both lists point to the same product.
		Browser.SelectHeldItem( next?.Product ?? OrchardBrowser.AppleId );
		if ( !attached || !Current ) return;
		target.Text = next?.DesiredTotal ?? "";
		resultHint.Text = "";
		BindEstimate();
		if ( attached && Current ) BindUnprotected();
	}

	private void BindEstimate( int sellerPage = 1 )
	{
		if ( amountReview != null ) CancelReview();
		var version = estimateVersion = new object();
		BindTargetEdits( version );
		var selection = estimateSelection = Browser.SelectionVersion;
		var draft = estimateDraft = target.Text;
		var id = Browser.SelectedId;
		var french = Browser.French;
		estimateRow.DeleteChildren( true );
		bool SameTarget() => attached && Current && ReferenceEquals( version, estimateVersion )
			&& ReferenceEquals( selection, Browser.SelectionVersion ) && Browser.SelectedId == id
			&& Browser.French == french && !target.Disabled && target.Text == draft;
		var active = listB ? "B" : "A";
		var other = listB ? "A" : "B";
		estimateRow.AddChild<Label>().Text = french ? $"Liste de réassort {active} • {id} • Pour cette visite"
			: $"Restock list {active} • {id} • This visit only";
		AddAction( estimateRow, french ? $"Passer à la liste {other}" : $"Switch to list {other}", () =>
		{
			if ( SameTarget() && Browser.CanActivate() ) SwitchRestockList();
		} );
		void ShowReplyHint()
		{
			if ( SameTarget() )
				resultHint.Text = french ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).";
		}

		// Capacity reads are independent of the desired total and allocation order.
		var plan = firstTarget;
		void AddStackRoom( string productId )
		{
			AddAction( estimateRow, (french ? "Place disponible pour" : "Check room for") + $" • {productId}", () =>
			{
				if ( !Browser.CanActivate() || !SameTarget() || firstTarget != plan ) return;
				if ( InventoryActions.TryRequestStackRoom( productId, french ) ) ShowReplyHint();
			} );
		}
		AddAction( estimateRow, (french ? "Quantité détenue" : "Count selected") + $" • {id}", () =>
		{
			if ( !Browser.CanActivate() || !SameTarget() ) return;
			if ( InventoryActions.TryRequestCount( id, french ) ) ShowReplyHint();
		} );
		AddStackRoom( id );
		var roomHint = estimateRow.AddChild<Label>();
		roomHint.Style.Set( "white-space:normal; flex-shrink:0;" );
		roomHint.Text = french
			? "Chaque exemplaire ajoute une unité. Seul un produit que vous ne détenez pas encore nécessite une nouvelle pile."
			: "Each item adds one unit. Only a product you don’t already hold needs a new stack.";
		AddAction( estimateRow, french ? "Vérifier la place avant le réassort (F6)" : "Check room before restock (F6)", () =>
		{
			if ( !Browser.CanActivate() || !SameTarget() ) return;
			InventoryActions.RequestCapacity( french );
			ShowReplyHint();
		} );
		var pager = reclaimableRow = estimateRow.AddChild<Panel>();
		pager.Style.Set( "flex-direction:column; flex-shrink:0;" );
		void BindReclaimable()
		{
			var revision = reclaimableVersion = new object();
			var page = reclaimablePage;
			pager.DeleteChildren( true );
			void Activate( int change )
			{
				if ( !SameTarget() || !Browser.CanActivate() || !ReferenceEquals( revision, reclaimableVersion )
					|| !ReferenceEquals( pager, reclaimableRow ) || page != reclaimablePage ) return;
				if ( change != 0 )
				{
					reclaimablePage = page + change;
					BindReclaimable();
					return;
				}
				if ( InventoryActions.TryRequestReclaimableStacks( page, french ) ) ShowReplyHint();
			}
			if ( page > 1 ) AddAction( pager, french ? "Page précédente" : "Previous page", () => Activate( -1 ) );
			AddAction( pager, (french ? "Consulter les piles admissibles (F6)" : "Check reclaimable stacks (F6)")
				+ $" • Page {page}", () => Activate( 0 ) );
			if ( page < int.MaxValue / 3 ) AddAction( pager, french ? "Page suivante" : "Next page", () => Activate( 1 ) );
		}
		BindReclaimable();
		AddAction( estimateRow, french ? "Choisir une pile pour le réassort" : "Choose a held stack for restocking", () =>
		{
			if ( Browser.CanActivate() && SameTarget() ) BrowseStackChoices( 1, StackList.Restock );
		} );
		Panel staging = null;
		if ( firstTarget is { } kept )
		{
			estimateRow.AddChild<Label>().Text = (french ? "En premier" : "First") + $" • {kept.Id} → {kept.Total}";
			staging = estimateRow.AddChild<Panel>();
			staging.Style.Set( "flex-direction:column; flex-shrink:0;" );
			bool SameFirst() => SameTarget() && firstTarget == kept && Browser.CanActivate();
			AddAction( estimateRow, french ? "Quantité suggérée pour le premier article seul" : "Check amount for first target only", () =>
			{
				if ( SameFirst() ) ReviewAmounts( kept, null, null, SameFirst, staging );
			} );
			if ( secondTarget is { } saved )
			{
				estimateRow.AddChild<Label>().Text = (french ? "En deuxième" : "Second") + $" • {saved.Id} → {saved.Total}";
				bool SamePair() => SameFirst() && secondTarget == saved;
				if ( kept.Id != saved.Id && id != kept.Id && id != saved.Id && AddonMetadata.ValidId( id ) )
				{
					AddAction( estimateRow, french ? "Vérifier la place pour des lots de trois articles détenus"
						: "Check room for sets of three held items", () =>
					{
						if ( SamePair() ) PreviewTrioSpace( kept.Id, saved.Id, id, SamePair );
					} );
				}
				AddAction( estimateRow, french ? "Quantités suggérées pour les deux articles gardés" : "Check amounts for saved pair", () =>
				{
					if ( SamePair() ) ReviewAmounts( kept, saved, null, SamePair, staging );
				} );
			}
			if ( kept.Id != id ) AddStackRoom( kept.Id );
			AddAction( estimateRow, french ? "Effacer le plan" : "Clear plan", () =>
			{
				if ( !Browser.CanActivate() || !SameTarget() ) return;
				firstTarget = secondTarget = null;
				BindEstimate();
			} );
		}
		if ( !AddonMetadata.ValidId( id ) ) return;
		if ( draft is not { Length: >= 1 and <= 4 } || draft.Any( c => c is < '0' or > '9' )
			|| !int.TryParse( draft, NumberStyles.None, CultureInfo.InvariantCulture, out var total ) || total < 1 )
		{
			estimateRow.AddChild<Label>().Text = french ? "Total souhaité de 1 à 9999" : "Desired total from 1 to 9999";
			return;
		}
		AddAction( estimateRow, (french ? "Estimer le réassort" : "Estimate restock") + $" • {id} → {total}", () =>
		{
			if ( !Browser.CanActivate() || !SameTarget() ) return;
			if ( InventoryActions.TryRequestRestockEstimate( id, total, french ) ) ShowReplyHint();
		} );
		if ( firstTarget is not { } first || first.Id == id )
		{
			AddAction( estimateRow, (french ? "Garder en premier" : "Keep first target") + $" • {id} → {total}", () =>
			{
				if ( !Browser.CanActivate() || !SameTarget() ) return;
				firstTarget = (id, total);
				BindEstimate();
			} );
			return;
		}
		if ( secondTarget is { } second && second.Id != id )
		{
			var order = $"{first.Id} → {first.Total} • {second.Id} → {second.Total} • {id} → {total}";
			bool SamePlan() => SameTarget() && firstTarget == first && secondTarget == second && Browser.CanActivate();
			AddAction( estimateRow, (french ? "Estimer les trois dans cet ordre" : "Estimate all three in order") + $" • {order}", () =>
			{
				if ( !SamePlan() ) return;
				if ( InventoryActions.TryRequestRestockTrio( first.Id, first.Total, second.Id, second.Total, id, total, french ) )
					ShowReplyHint();
			} );
			estimateRow.AddChild<Label>().Text = french ? "Estimation uniquement, sans réservation ni achat."
				: "Estimate only. Nothing is reserved or purchased.";
			AddAction( estimateRow, french ? "Quantités suggérées pour les trois articles" : "Check amounts for all three", () =>
			{
				if ( SamePlan() ) ReviewAmounts( first, second, (id, total), SamePlan, staging );
			} );
		}
		AddAction( estimateRow, (french ? "Garder en deuxième" : "Keep second target") + $" • {id} → {total}", () =>
		{
			if ( !Browser.CanActivate() || !SameTarget() || firstTarget != first ) return;
			secondTarget = (id, total);
			BindEstimate();
		} );
		void OfferOrder( string label, (string Id, int Total) a, (string Id, int Total) b )
		{
			AddAction( estimateRow, $"{label} • {a.Id} → {a.Total} • {b.Id} → {b.Total}", () =>
			{
				if ( !Browser.CanActivate() || !SameTarget() ) return;
				if ( InventoryActions.TryRequestRestockList( a.Id, a.Total, b.Id, b.Total, french ) ) ShowReplyHint();
			} );
		}
		OfferOrder( french ? "Estimer les deux dans cet ordre" : "Estimate pair in order", first, (id, total) );
		OfferOrder( french ? "Estimer les deux dans l’ordre inverse" : "Estimate pair in reverse", (id, total), first );

		AddAction( estimateRow, (french ? "Comparer les aliments détenus" : "Compare held foods")
			+ $" • {first.Id} • {id}", () =>
		{
			if ( !Browser.CanActivate() || !SameTarget() || firstTarget != first ) return;
			if ( NeedsActions.TryCompareHeldFood( first.Id, id, french ) ) ShowReplyHint();
		} );

		var pair = new HeldPair( first.Id, id, () => SameTarget() && firstTarget == first );
		AddAction( estimateRow, french ? "Vérifier les protections des deux piles" : "Check both stacks’ protections", () =>
		{
			if ( pair.Current() && Browser.CanActivate() ) CheckPairLocks( pair );
		} );
		AddAction( estimateRow, french ? "Revoir la protection des deux piles" : "Review protection for both stacks", () =>
		{
			if ( pair.Current() ) ReviewProtection( null, pair: pair );
		} );
		AddAction( estimateRow, french ? "Revoir le retrait des protections des deux piles" : "Review removing personal locks on both stacks", () =>
		{
			if ( pair.Current() ) ReviewRemoval( RemovalScope.Pair, pair: pair );
		} );

		// Each cursor change replaces the row and retires its callbacks, even when returning to page one.
		void Sellers( int change )
		{
			if ( !Browser.CanActivate() || !SameTarget() || firstTarget != first ) return;
			if ( change != 0 )
			{
				BindEstimate( sellerPage + change );
				return;
			}
			if ( InventoryActions.TryRequestJointSellers( first.Id, id, sellerPage, french ) ) ShowReplyHint();
		}
		if ( sellerPage > 1 )
			AddAction( estimateRow, french ? "Vendeurs précédents" : "Previous sellers", () => Sellers( -1 ) );
		AddAction( estimateRow, (french ? "Vendeurs communs" : "Joint sellers")
			+ $" • {first.Id} + {id} • Page {sellerPage}", () => Sellers( 0 ) );
		if ( sellerPage < 9999 )
			AddAction( estimateRow, french ? "Vendeurs suivants" : "Next sellers", () => Sellers( 1 ) );

		// A vendor draft belongs to this pair and page. Never derive it from a displayed label.
		var vendor = estimateRow.AddChild<TextEntry>();
		vendor.Multiline = false;
		vendor.MaxLength = 66; // Keep one excess character to reject overlong IDs.
		vendor.Placeholder = french ? "ID exact du vendeur dans F6" : "Exact vendor ID from F6";
		vendor.OnTextEdited = _ =>
		{
			if ( !SameTarget() || !vendor.IsValid() || vendor.IsDeleting || !ReferenceEquals( vendor.Parent, estimateRow ) ) return;
			CancelReview();
			resultHint.Text = "";
		};
		vendor.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		AddAction( estimateRow, (french ? "Vérifier chez ce vendeur" : "Check at this vendor")
			+ $" • {first.Id} + {id}", () =>
		{
			if ( !Browser.CanActivate() || !SameTarget() || firstTarget != first
				|| !vendor.IsValid() || vendor.IsDeleting || vendor.Disabled || !vendor.IsVisible
				|| !ReferenceEquals( vendor.Parent, estimateRow ) ) return;
			if ( InventoryActions.TryRequestVendorStockPair( vendor.Text, first.Id, id, french ) ) ShowReplyHint();
			else resultHint.Text = french ? "ID de vendeur invalide." : "Invalid vendor ID.";
		} );
	}

	private void ReviewAmounts( (string Id, int Total) first, (string Id, int Total)? second,
		(string Id, int Total)? third, Func<bool> samePlan, Panel staging )
	{
		if ( third.HasValue && !second.HasValue ) return;
		var french = Browser.French;
		var started = RealTime.NowDouble;
		BeginReview( french ? "Choisissez une quantité pour remplacer le brouillon local. Aucun achat."
			: "Choose an amount to replace the local draft. No purchase." );
		reviewStarted = started;
		var row = amountReview = review;
		bool CanStage() => samePlan() && staging.IsValid() && !staging.IsDeleting && ReferenceEquals( staging.Parent, estimateRow );
		bool Active() => ReferenceEquals( row, review ) && CanStage() && ReviewCurrent() && WithinReview( started );
		void Offer( string id, int amount )
		{
			if ( amount == 0 ) return;
			AddAction( row, (french ? "Préparer" : "Stage") + $" • {id} × {amount}", () =>
			{
				if ( !Active() ) return;
				CancelReview();
				if ( !CanStage() || review != null ) return;
				staging.DeleteChildren( true );
				staging.AddChild<Label>().Text = (french ? "Brouillon local • unités supplémentaires" : "Local draft • additional units") + $" • {id}";
				var quantity = staging.AddChild<TextEntry>();
				quantity.Multiline = false;
				quantity.MaxLength = 4;
				quantity.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
				quantity.Text = amount.ToString( CultureInfo.InvariantCulture );
				quantity.OnTextEdited = _ =>
				{
					if ( attached && amountReview != null && quantity.IsValid() && !quantity.IsDeleting
						&& ReferenceEquals( quantity.Parent, staging ) && staging.IsValid() && !staging.IsDeleting
						&& ReferenceEquals( staging.Parent, estimateRow ) ) CancelReview();
				};
			} );
		}
		void Show( int a, int b, int c )
		{
			if ( !Active() ) return;
			resultHint.Text = a == 0 && b == 0 && c == 0
				? (french ? "Aucune quantité suggérée." : "No quantities suggested.") : "";
			Offer( first.Id, a );
			if ( second is { } middle ) Offer( middle.Id, b );
			if ( third is { } extra ) Offer( extra.Id, c );
		}
		resultHint.Text = french ? "Estimation demandée…" : "Estimate requested…";
		IDisposable read;
		bool sent;
		if ( second is not { } next )
			sent = InventoryActions.TryRequestRestockSingleAmount( first.Id, first.Total, a => Show( a, 0, 0 ), out read );
		else if ( third is { } item )
			sent = InventoryActions.TryRequestRestockAmounts( first.Id, first.Total, next.Id, next.Total,
				item.Id, item.Total, Show, out read );
		else
			sent = InventoryActions.TryRequestRestockPairAmounts( first.Id, first.Total, next.Id, next.Total,
				(a, b) => Show( a, b, 0 ), out read );
		if ( !ReferenceEquals( row, review ) ) { read?.Dispose(); return; }
		pickerRequest = read;
		if ( sent ) return;
		CancelReview();
		if ( CanStage() ) resultHint.Text = french ? "Estimation indisponible." : "Estimate unavailable.";
	}

	private void PreviewTrioSpace( string first, string second, string third, Func<bool> samePlan )
	{
		var french = Browser.French;
		var started = RealTime.NowDouble;
		BeginReview( (french ? "Une unité de chaque article détenu par lot. Aucun achat ni réservation."
			: "One unit of each held item per set. No order or reservation.") + $"\n{first} • {second} • {third}" );
		var row = amountReview = review;
		reviewStarted = started;
		var status = row.AddChild<Label>();
		status.Text = french ? "Vérification de la place…" : "Checking space…";
		bool Active() => ReferenceEquals( row, review ) && samePlan() && ReviewCurrent() && WithinReview( started )
			&& status.IsValid() && !status.IsDeleting && ReferenceEquals( status.Parent, row );
		var sent = InventoryActions.TryRequestHeldTrioSpace( first, second, third, additional =>
		{
			if ( !Active() ) return;
			reviewStarted = null;
			var count = additional == -1 ? (french ? "sans limite" : "unlimited") : additional.ToString();
			status.Text = french ? $"Lots complets supplémentaires • {count}" : $"Additional complete sets • {count}";
		}, out var read );
		if ( !Active() ) { read?.Dispose(); return; }
		pickerRequest = read;
		if ( sent ) return;
		CancelReview();
		if ( samePlan() ) resultHint.Text = french ? "Place indisponible." : "Space check unavailable.";
	}

	private void BeginReview( string message, string closeLabel = null )
	{
		reviewFrench = Browser.French;
		reviewLanguage = Game.Language?.SelectedCode;
		reviewVersion = Browser.SelectionVersion;
		review = AddChild<Panel>();
		review.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
		var explanation = review.AddChild<Label>();
		explanation.Style.Set( "white-space:normal; flex-shrink:0;" );
		explanation.Tokenize = false;
		explanation.Text = message;
		AddAction( review, closeLabel ?? (reviewFrench ? "Annuler" : "Cancel"), CancelReview );
	}

	private static bool WithinReview( double started )
	{
		var now = RealTime.NowDouble;
		return now >= started && now < started + 10;
	}

	private sealed record HeldPair( string First, string Second, Func<bool> Current );

	private void CheckPairLocks( HeldPair pair )
	{
		var french = Browser.French;
		var started = RealTime.NowDouble;
		BeginReview( french ? "Dernier relevé des protections contre le retrait. Aucune modification."
			: "Discard protections at last check. No changes made.", french ? "Fermer" : "Close" );
		var row = amountReview = review;
		reviewStarted = started;
		var status = row.AddChild<Label>();
		status.Tokenize = false;
		status.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
		status.Text = french ? "Vérification…" : "Checking…";
		bool Active() => ReferenceEquals( row, review ) && pair.Current() && ReviewCurrent() && WithinReview( started )
			&& status.IsValid() && !status.IsDeleting && ReferenceEquals( status.Parent, row );
		string Flag( bool value ) => french ? (value ? "oui" : "non") : (value ? "yes" : "no");
		string Line( string id, int held, bool personal, bool server ) => french
			? $"{id} • Quantité détenue {held} • Protection personnelle {Flag( personal )} • Restriction du serveur {Flag( server )}"
			: $"{id} • Held {held} • Personal lock {Flag( personal )} • Server restriction {Flag( server )}";
		if ( !Active() ) return;
		var sent = InventoryActions.TryRequestPairLockStatus( pair.First, pair.Second, (a, personalA, serverA, b, personalB, serverB) =>
		{
			if ( !Active() ) return;
			reviewStarted = null;
			status.Text = Line( pair.First, a, personalA, serverA ) + "\n" + Line( pair.Second, b, personalB, serverB );
		}, out var read );
		if ( !Active() ) { read?.Dispose(); return; }
		pickerRequest = read;
		if ( sent ) return;
		CancelReview();
		if ( pair.Current() ) resultHint.Text = french ? "État indisponible." : "Protection status unavailable.";
	}

	private enum RemovalScope { Depleted, Quick, Delisted, Pair }

	private void ReviewUnusedProtections() => ReviewRemoval( RemovalScope.Depleted );

	private void ReviewRemoval( RemovalScope scope, string[] slots = null, HeldPair pair = null )
	{
		bool MatchesScope() => scope == RemovalScope.Pair ? pair != null && pair.Current()
			: scope == RemovalScope.Quick ? ReferenceEquals( slots, quickSlots ) : slots == null;
		if ( !Browser.CanActivate() || !MatchesScope() ) return;
		var french = Browser.French;
		var language = Game.Language?.SelectedCode;
		var selection = Browser.SelectionVersion;
		var started = RealTime.NowDouble;
		BeginReview( scope switch
		{
			RemovalScope.Pair => french ? $"Vérification des deux piles détenues • {pair.First}, {pair.Second}"
				: $"Checking both held stacks • {pair.First}, {pair.Second}",
			RemovalScope.Delisted => french ? "Vérification des piles hors catalogue…" : "Checking delisted stacks…",
			RemovalScope.Quick => french ? "Vérification des cases…" : "Checking quick slots…",
			_ => french ? "Vérification des protections inutilisées…" : "Checking unused protections…"
		} );
		if ( pair != null ) amountReview = review;
		reviewStarted = started;
		var row = review;
		bool Active() => attached && Current && MatchesScope() && ReferenceEquals( review, row ) && ReviewCurrent() && WithinReview( started );

		void Receive( Guid token, int count )
		{
			if ( !Active() ) return;
			if ( count == 0 )
			{
				CancelReview();
				if ( !attached || !Current || review != null ) return;
				resultHint.Text = scope switch
				{
					RemovalScope.Pair => french ? "Aucune protection personnelle à retirer sur ces deux piles." : "No personal locks to remove on this pair.",
					RemovalScope.Delisted => french ? "Aucune protection à retirer des piles hors catalogue." : "No locks to remove on delisted stacks.",
					RemovalScope.Quick => french ? "Aucune protection à retirer dans ces cases." : "No locks to remove in these slots.",
					_ => french ? "Aucune protection inutilisée." : "No unused protections."
				};
				return;
			}
			row.DeleteChildren( true );
			if ( !Active() ) return;
			var prompt = row.AddChild<Label>();
			prompt.Style.Set( "white-space:normal; flex-shrink:0;" );
			var products = slots == null ? null : string.Join( ", ", slots.Where( s => s != null ).Distinct() );
			prompt.Text = scope == RemovalScope.Pair
				? (french ? $"{pair.First}, {pair.Second} • Protections personnelles à retirer · {count}. Objets et restrictions du serveur inchangés."
					: $"{pair.First}, {pair.Second} • Personal locks to remove · {count}. Items and server restrictions stay unchanged.")
				: scope == RemovalScope.Delisted
				? (french ? $"Piles détenues hors catalogue uniquement · {count} protections personnelles à retirer. Les objets, les protections des piles vides et les restrictions du serveur restent inchangés."
					: $"Delisted held stacks only · {count} personal locks to remove. Items, empty-stack locks and server restrictions stay unchanged.")
				: slots != null
				? (french ? $"Sélection • {products}. Protections personnelles à retirer · {count}. Aucun objet supprimé."
					: $"Selection • {products}. Personal locks to remove · {count}. No items discarded.")
				: french
				? $"Protections personnelles sur des piles vides · {count}. Seules ces protections seront retirées si les quantités et protections restent identiques."
				: $"Personal protections on empty stacks · {count}. Only these will be removed if quantities and protections still match.";

			void Finish( bool remove )
			{
				if ( !Active() ) return;
				CancelReview();
				if ( !attached || !Current || review != null || !Browser.CanActivate() || Browser.French != french
					|| language != Game.Language?.SelectedCode || !ReferenceEquals( selection, Browser.SelectionVersion )
					|| !WithinReview( started ) || !MatchesScope() ) return;
				if ( !remove )
				{
					if ( scope != RemovalScope.Depleted ) InventoryActions.TryAbandonTaggedUnlock( token );
					else InventoryActions.TryAbandonDepletedRemoval( token );
					return;
				}
				ConfirmProtectionBatch( token, scope, MatchesScope );
			}
			AddAction( row, french ? "Conserver les protections" : "Keep protections", () => Finish( false ) );
			var confirmLabel = scope == RemovalScope.Delisted
				? (french ? "Retirer les protections hors catalogue" : "Remove locks on delisted stacks")
				: (french ? "Confirmer le retrait" : "Confirm removal");
			AddAction( row, confirmLabel, () => Finish( true ) );
		}

		IDisposable read = null;
		var sent = scope switch
		{
			RemovalScope.Pair => InventoryActions.TryRequestPairUnlockReview( pair.First, pair.Second, Receive, out read ),
			RemovalScope.Delisted => InventoryActions.TryRequestDelistedUnlockReview( Receive, out read ),
			RemovalScope.Quick => InventoryActions.TryRequestQuickUnlockReview( slots[0], slots[1], slots[2], Receive, out read ),
			RemovalScope.Depleted => InventoryActions.TryRequestDepletedRemoval( Receive, out read ),
			_ => false
		};
		if ( !ReferenceEquals( row, review ) ) { read?.Dispose(); return; }
		pickerRequest = read;
		if ( !sent && Active() )
		{
			CancelReview();
			resultHint.Text = french ? "Vérification indisponible." : "Review unavailable.";
		}
	}

	private void ReviewDepleted()
	{
		if ( !Browser.CanActivate() ) return;
		var id = Browser.SelectedId;
		var french = Browser.French;
		var version = Browser.SelectionVersion;
		BeginReview( french
			? $"Retirer la protection de {id} seulement si la quantité est nulle ? Si vous en avez à nouveau, le serveur refuse le retrait."
			: $"Remove protection only if {id} is still empty? If you restock before the host checks, protection stays on." );
		AddAction( review, french ? "Confirmer le retrait pour cette pile vide" : "Confirm removal for this empty stack", () =>
		{
			CancelReview();
			if ( !attached || !Current || !Browser.CanActivate() || Browser.French != french
				|| !ReferenceEquals( version, Browser.SelectionVersion ) || Browser.SelectedId != id ) return;
			if ( InventoryActions.TryUnprotectDepletedStack( id, french ) && attached && Current )
				resultHint.Text = french ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).";
		} );
	}

	private IDisposable pickerRequest;

	private enum StackList { Largest, Smallest, Unprotected, Delisted, Tagged, Reclaimable, Restock, High }

	// The four-row pickers page independently of the F6 listings.
	private void BrowseStackChoices( int page, StackList list )
	{
		if ( !Browser.CanActivate() ) return;
		var french = Browser.French;
		var language = Game.Language?.SelectedCode;
		var selection = Browser.SelectionVersion;
		var tag = list == StackList.Tagged ? protectionTag.Text : null;
		var minimum = 0;
		if ( list == StackList.High && !TryStockLimit( out minimum ) ) return;
		bool SameFilter() => list == StackList.High ? TryStockLimit( out var value ) && value == minimum
			: list != StackList.Tagged || (!protectionTag.Disabled && protectionTag.IsVisible && protectionTag.Text == tag);
		if ( !SameFilter() ) return;
		if ( list == StackList.Tagged && !InventoryActions.IsValidProtectionTag( tag ) )
		{
			resultHint.Text = french ? "Étiquette invalide." : "Invalid tag.";
			return;
		}
		BeginReview( list switch
		{
			StackList.High => french ? $"Au moins {minimum} unités · page {page} · Consultation uniquement (F6)"
				: $"At least {minimum} units · page {page} · Inspection only (F6)",
			StackList.Tagged => french ? $"Étiquette exacte • {tag} · page {page} · Détails privés (F6)" : $"Exact tag • {tag} · page {page} · Private details (F6)",
			StackList.Restock => french ? $"Choisir une pile détenue · page {page} · Aucun achat." : $"Choose a held stack · page {page} · No purchase.",
			StackList.Largest => french ? $"Plus grandes piles · page {page} · Détails privés (F6)" : $"Largest stacks · page {page} · Private details (F6)",
			StackList.Smallest => french ? $"Plus petites piles · page {page} · Consultation uniquement (F6)" : $"Smallest stacks · page {page} · Inspection only (F6)",
			StackList.Unprotected => french
				? $"Sans protection personnelle · page {page} · Examinez une pile avant de la protéger (F6). Le serveur peut interdire sa suppression."
				: $"No personal protection · page {page} · Inspect a stack before protecting it (F6). The server may still prevent discard.",
			StackList.Delisted => french ? $"Piles hors catalogue · page {page} · Consultation uniquement (F6)" : $"Delisted stacks · page {page} · Inspection only (F6)",
			_ => french ? $"Piles à réexaminer · page {page} · Aucune suppression." : $"Stacks for fresh review · page {page} · Selection only."
		} );
		var row = review;
		bool Active() => attached && Current && ReferenceEquals( row, review ) && ReviewCurrent() && SameFilter();
		void Leave( Action next )
		{
			if ( !Active() ) return;
			CancelReview();
			if ( attached && Current && review == null && Browser.CanActivate() && Browser.French == french
				&& language == Game.Language?.SelectedCode && ReferenceEquals( selection, Browser.SelectionVersion ) && SameFilter() ) next();
		}

		resultHint.Text = french ? "Lecture demandée…" : "Page requested…";
		void Show( IReadOnlyList<string> ids )
		{
			if ( !Active() ) return;
			resultHint.Text = ids.Count > 0 ? "" : french ? "Aucune pile sur cette page." : "No stacks on this page.";
			foreach ( var id in ids )
			{
				if ( list == StackList.Restock )
				{
					AddAction( row, id, () => Leave( () => Browser.SelectHeldItem( id ) ) );
					continue;
				}
				if ( list != StackList.Reclaimable )
				{
					AddAction( row, french ? $"Examiner • {id}" : $"Inspect • {id}", () => Leave( () =>
					{
						if ( InventoryActions.TryInspectHeldStack( id, french ) && attached && Current )
							resultHint.Text = french ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).";
					} ) );
					continue;
				}
				AddAction( row, id, () => Leave( () =>
				{
					Browser.SelectHeldItem( id );
					if ( attached && Current && Browser.SelectedId == id && Browser.French == french )
						resultHint.Text = french ? $"{id} • Vérifiez la pile avant toute suppression."
							: $"{id} • Review the stack before discarding.";
				} ) );
			}
			if ( page > 1 )
				AddAction( row, french ? "Précédente" : "Previous", () => Leave( () => BrowseStackChoices( page - 1, list ) ) );
			if ( ids.Count == 4 && page < (list is StackList.Tagged or StackList.High ? 9999 : int.MaxValue / 4) )
				AddAction( row, french ? "Suivante" : "Next", () => Leave( () => BrowseStackChoices( page + 1, list ) ) );
		}
		IDisposable read;
		var sent = list switch
		{
			StackList.High => InventoryActions.TryRequestHighStackChoices( minimum, page, Show, out read ),
			StackList.Tagged => InventoryActions.TryRequestTaggedStackChoices( tag, page, Show, out read ),
			StackList.Delisted => InventoryActions.TryRequestDelistedStackChoices( page, Show, out read ),
			StackList.Largest or StackList.Restock => InventoryActions.TryRequestLargestStackChoices( page, Show, out read ),
			StackList.Smallest => InventoryActions.TryRequestSmallestStackChoices( page, Show, out read ),
			StackList.Unprotected => InventoryActions.TryRequestUnprotectedChoices( page, Show, out read ),
			_ => InventoryActions.TryRequestReclaimableChoices( page, Show, out read )
		};
		if ( !ReferenceEquals( row, review ) ) { read?.Dispose(); return; }
		pickerRequest = read;
		if ( !sent && Active() )
		{
			CancelReview();
			if ( attached && Current ) resultHint.Text = french ? "Lecture indisponible." : "Read unavailable.";
		}
	}

	private void SuggestMeal()
	{
		if ( !Browser.CanActivate() ) return;
		var french = Browser.French;
		var language = Game.Language?.SelectedCode;
		var selection = Browser.SelectionVersion;
		BeginReview( french ? "Suggestion de repas · sélection uniquement" : "Meal suggestion · selection only" );
		var row = review;
		bool Active() => attached && Current && ReferenceEquals( row, review ) && ReviewCurrent()
			&& Game.Language?.SelectedCode == language;

		resultHint.Text = french ? "Suggestion demandée…" : "Suggestion requested…";
		if ( !NeedsActions.TryRequestSuggestedMeal( french, (id, gain) =>
		{
			if ( !Active() ) return;
			if ( id == "" )
			{
				resultHint.Text = french ? "Aucune suggestion pour le moment." : "No suggestion right now.";
				return;
			}
			resultHint.Text = "";
			var label = french ? $"Sélectionner {id} (+{gain} de satiété estimés)" : $"Select {id} (estimated +{gain} fullness)";
			AddAction( row, label, () =>
			{
				if ( !Active() ) return;
				CancelReview();
				if ( attached && Current && review == null && Browser.CanActivate() && Browser.French == french
					&& Game.Language?.SelectedCode == language && ReferenceEquals( selection, Browser.SelectionVersion ) )
					Browser.SelectHeldItem( id );
			} );
		}, out pickerRequest ) && Active() )
		{
			CancelReview();
			if ( attached && Current ) resultHint.Text = french ? "Suggestion indisponible." : "Suggestion unavailable.";
		}
	}

	private void AddTagProtection()
	{
		protectionTag = AddChild<TextEntry>();
		protectionTag.Multiline = false;
		protectionTag.MaxLength = 25; // Reject overlong input even if the first 24 characters are valid.
		protectionTag.Placeholder = "Exact tag / Étiquette exacte (fruit)";
		protectionTag.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		protectionTag.OnTextEdited = _ =>
		{
			if ( !attached || !Current ) return;
			CancelReview();
			resultHint.Text = "";
		};
		AddAction( "Browse my tags / Mes étiquettes", () => BrowseTag( 1, directory: true ) );
		AddAction( "Choose held item by tag / Choisir un objet par étiquette", () => BrowseTag( 1, directory: false ) );
		AddAction( "Check tag totals (F6) / Totaux par étiquette (F6)", () => CheckTag( TagAction.Summary ) );
		AddAction( "Inspect holdings by exact tag / Examiner les piles par étiquette exacte",
			() => BrowseStackChoices( 1, StackList.Tagged ) );
		AddAction( "Preview tag protection (F6) / Aperçu de la protection (F6)", () => CheckTag( TagAction.PreviewProtection ) );
		AddAction( "Review tag protection / Revoir la protection par étiquette", () => CheckTag( TagAction.ReviewProtection ) );
	}

	private void BrowseTag( int page, bool directory )
	{
		if ( !Browser.CanActivate() || protectionTag.Disabled || !protectionTag.IsVisible ) return;
		var tag = protectionTag.Text;
		var french = Browser.French;
		if ( !directory && !InventoryActions.IsValidProtectionTag( tag ) )
		{
			resultHint.Text = french ? "Étiquette invalide." : "Invalid tag.";
			return;
		}

		BeginReview( directory
			? (french ? $"Choisir une étiquette · page {page}" : $"Choose a tag · page {page}")
			: (french ? $"Choisir un objet · {tag} · page {page}" : $"Choose a stack · {tag} · page {page}") );
		var row = review;
		bool Active() => attached && Current && ReferenceEquals( row, review ) && ReviewCurrent()
			&& protectionTag.IsValid() && !protectionTag.Disabled && protectionTag.IsVisible && protectionTag.Text == tag;
		void LeavePage( Action next )
		{
			if ( !Active() ) return;
			var version = Browser.SelectionVersion;
			CancelReview();
			if ( attached && Current && review == null && Browser.CanActivate()
				&& ReferenceEquals( version, Browser.SelectionVersion ) && protectionTag.Text == tag ) next();
		}

		void AddPages( int count, int size )
		{
			if ( page > 1 )
				AddAction( row, french ? "Précédente" : "Previous", () => LeavePage( () => BrowseTag( page - 1, directory ) ) );
			if ( count == size && page < int.MaxValue / size )
				AddAction( row, french ? "Suivante" : "Next", () => LeavePage( () => BrowseTag( page + 1, directory ) ) );
		}

		resultHint.Text = french ? "Lecture demandée…" : "Page requested…";
		bool sent = directory
			? InventoryActions.TryRequestHeldTags( page, tags =>
			{
				if ( !Active() ) return;
				resultHint.Text = tags.Count > 0 ? "" : french ? "Aucune étiquette sur cette page." : "No tags on this page.";
				foreach ( var choice in tags )
					AddAction( row, choice, () => LeavePage( () => protectionTag.Text = choice ) );
				AddPages( tags.Count, 3 );
			}, out pickerRequest )
			: InventoryActions.TryRequestHeldByTag( page, false, tag, items =>
			{
				if ( !Active() ) return;
				resultHint.Text = items.Count > 0 ? "" : french ? "Aucune pile reçue." : "No stacks returned.";
				foreach ( var item in items )
					AddAction( row, $"{item.Id} × {item.Count}", () => LeavePage( () => Browser.SelectHeldItem( item.Id ) ) );
				AddPages( items.Count, 4 );
			}, out pickerRequest );
		if ( !sent && Active() )
		{
			CancelReview();
			if ( attached && Current ) resultHint.Text = french ? "Lecture indisponible." : "Read unavailable.";
		}
	}

	private enum TagAction { Summary, PreviewProtection, ReviewProtection }

	private void CheckTag( TagAction action )
	{
		if ( !Browser.CanActivate() || protectionTag.Disabled || !protectionTag.IsVisible ) return;
		var tag = protectionTag.Text;
		var french = Browser.French;
		if ( !InventoryActions.IsValidProtectionTag( tag ) )
		{
			resultHint.Text = french ? "Étiquette invalide (1–24 caractères, a–z, 0–9, - ou _)."
				: "Invalid tag (1–24 characters, a–z, 0–9, - or _).";
			return;
		}
		if ( action == TagAction.Summary )
		{
			InventoryActions.TryRequestHeldTagSummary( tag, french );
			return;
		}
		if ( action == TagAction.PreviewProtection )
		{
			InventoryActions.TryRequestHeldTagProtection( tag, french );
			return;
		}
		if ( action == TagAction.ReviewProtection ) ReviewProtection( tag );
	}

	/// <summary>Pass the exact request from the caller's reviewed operation for the selected item.
	/// This only observes future signals. It never submits, retries or recovers missed receipts.
	/// A successful bind replaces the previous observation. Call StopObservingDiscard if the
	/// caller retires its reviewed operation without changing the selected product.</summary>
	public bool TryObserveReviewedDiscard( Guid request, string productId, int quantity )
	{
		if ( !attached || !Current || !Browser.CanActivate() || Browser.SelectedId != productId ) return false;
		var selection = Browser.SelectionVersion;
		var french = Browser.French;
		bool SameVisit() => attached && Current && ReferenceEquals( selection, Browser.SelectionVersion )
			&& Browser.French == french && Browser.SelectedId == productId;

		void Pending( int removed )
		{
			discardStatus.Text = french
				? $"{productId} • Suppression en cours • {removed}/{quantity} unités confirmées"
				: $"{productId} • Discard pending • {removed}/{quantity} units confirmed";
		}

		void Final( int removed, int remaining )
		{
			discardObserver = null;
			var outcome = removed == 0 ? (french ? "Aucune unité supprimée" : "No units removed")
				: removed < quantity ? (french ? "Suppression partielle" : "Partial discard")
				: (french ? "Suppression complète" : "Discard complete");
			discardStatus.Text = french
				? $"{productId} • {outcome} • {removed}/{quantity} • Stock restant : {remaining}"
				: $"{productId} • {outcome} • {removed}/{quantity} • Remaining stock: {remaining}";
		}

		if ( !InventoryActions.TryObserveReviewedDiscard( request, productId, quantity, SameVisit,
			Pending, Final, out var next ) ) return false;
		discardObserver?.Dispose();
		discardObserver = next;
		discardStatus.Text = french ? $"{productId} • En attente du reçu" : $"{productId} • Waiting for receipt";
		return true;
	}

	private void StopLimitRead()
	{
		discardLimitRead?.Dispose();
		discardLimitRead = null;
	}

	public void StopObservingDiscard()
	{
		discardObserver?.Dispose();
		discardObserver = null;
		if ( discardStatus.IsValid() && !discardStatus.IsDeleting ) discardStatus.Text = "";
	}

	private void ReviewProtection() => ReviewProtection( null );

	private void ReviewProtection( string tag, bool delisted = false, int? threshold = null, bool high = false, HeldPair pair = null )
	{
		if ( !Browser.CanActivate() || (delisted && tag != null) || (threshold.HasValue && (delisted || tag != null))
			|| (high && !threshold.HasValue) ) return;
		var field = protectionTag;
		bool SameScope() => pair != null ? pair.Current() : threshold.HasValue
			? TryStockLimit( out var limit ) && limit == threshold
			: tag is null || (ReferenceEquals( field, protectionTag ) && field.IsValid()
			&& !field.IsDeleting && ReferenceEquals( field.Parent, this ) && !field.Disabled && field.IsVisible && field.Text == tag);
		if ( !SameScope() ) return;
		var french = Browser.French;
		var language = Game.Language?.SelectedCode;
		var selection = Browser.SelectionVersion;
		var started = RealTime.NowDouble;
		var scope = pair != null ? (french ? $"Deux piles détenues • {pair.First}, {pair.Second}" : $"Both held stacks • {pair.First}, {pair.Second}")
			: high ? (french ? $"Toutes les piles d’au moins {threshold} unités" : $"All stacks with at least {threshold} units")
			: threshold.HasValue ? (french ? $"Toutes les piles de 1 à {threshold} unités" : $"All stacks with 1–{threshold} units")
			: delisted ? (french ? "Piles détenues hors catalogue uniquement" : "Delisted held stacks only")
			: tag != null ? (french ? $"Étiquette exacte « {tag} »" : $"Exact tag “{tag}”")
			: (french ? "Toutes les piles détenues" : "All held stacks");
		BeginReview( scope + (french ? " · Vérification…" : " · Checking…") );
		if ( pair != null ) amountReview = review;
		reviewStarted = started;
		var row = review;
		bool SameVisit() => attached && Current && Browser.CanActivate() && Browser.French == french
			&& language == Game.Language?.SelectedCode && ReferenceEquals( selection, Browser.SelectionVersion )
			&& SameScope() && WithinReview( started );
		bool Active() => SameVisit() && ReferenceEquals( row, review ) && ReviewCurrent();

		void Receive( Guid token, int additions, int available )
		{
			if ( !Active() ) return;
			var counts = french ? $"{scope} · Protections à ajouter · {additions} · Places disponibles · {available}"
				: $"{scope} · New protections · {additions} · Free slots · {available}";
			if ( token == Guid.Empty || additions <= 0 || additions > available )
			{
				CancelReview();
				if ( SameVisit() && review == null )
					resultHint.Text = counts + (additions == 0
						? (french ? " · Rien à ajouter." : " · Nothing to add.")
						: (french ? " · Places insuffisantes." : " · Insufficient slots."));
				return;
			}
			row.DeleteChildren( true );
			if ( !Active() ) return;
			var prompt = row.AddChild<Label>();
			prompt.Tokenize = false;
			prompt.Style.Set( "white-space:normal; flex-shrink:0;" );
			prompt.Text = counts + (french
				? " · Empêcher de jeter ces piles pour cette session ? Les protections existantes et la consommation restent inchangées."
				: " · Prevent discarding these stacks this session? Existing protections and consumption stay unchanged.");

			void Finish( bool confirm )
			{
				if ( !Active() ) return;
				CancelReview();
				if ( !SameVisit() || review != null ) return;
				if ( !confirm ) { InventoryActions.TryAbandonHeldProtection( token ); return; }
				ConfirmProtectionBatch( token, null, SameScope, pair != null );
			}
			AddAction( row, french ? "Annuler" : "Cancel", () => Finish( false ) );
			AddAction( row, french ? "Confirmer la protection" : "Confirm protection", () => Finish( true ) );
		}

		IDisposable read;
		var sent = pair != null ? InventoryActions.TryRequestPairProtectionReview( pair.First, pair.Second, Receive, out read )
			: high ? InventoryActions.TryRequestHighStockProtectionReview( threshold.Value, Receive, out read )
			: threshold is int maximum
			? InventoryActions.TryRequestLowStockProtectionReview( maximum, Receive, out read )
			: delisted ? InventoryActions.TryRequestDelistedProtectionReview( Receive, out read )
			: tag != null ? InventoryActions.TryRequestTaggedProtectionReview( tag, Receive, out read )
			: InventoryActions.TryRequestHeldProtectionReview( Receive, out read );
		if ( !ReferenceEquals( row, review ) ) { read?.Dispose(); return; }
		pickerRequest = read;
		if ( !sent && Active() )
		{
			CancelReview();
			if ( SameVisit() && review == null ) resultHint.Text = french ? "Vérification indisponible." : "Review unavailable.";
		}
	}

	private void ConfirmProtectionBatch( Guid token, RemovalScope? removal, Func<bool> sameScope, bool pairProtection = false )
	{
		var french = Browser.French;
		var started = RealTime.NowDouble;
		BeginReview( french ? "Protections personnelles de la session" : "Session personal locks", french ? "Fermer" : "Close" );
		if ( pairProtection || removal == RemovalScope.Pair ) amountReview = review;
		var row = review;
		var status = row.AddChild<Label>();
		status.Style.Set( "white-space:normal; flex-shrink:0;" );
		status.Text = french ? "En attente du serveur…" : "Waiting for the host…";
		reviewStarted = started;
		awaitingProtection = true;
		bool Waiting() => awaitingProtection && ReferenceEquals( row, review ) && attached && Current && ReviewCurrent()
			&& sameScope() && WithinReview( started ) && status.IsValid() && !status.IsDeleting && ReferenceEquals( status.Parent, row );
		void Receive( int changed, int total )
		{
			if ( !Waiting() ) return;
			awaitingProtection = false;
			reviewStarted = null;
			pickerRequest = null;
			if ( changed == -1 )
			{
				status.Text = removal == RemovalScope.Depleted
					? (french ? "Retrait refusé. Vérifiez à nouveau les piles vides." : "Cleanup refused. Review empty stacks again.")
					: (french ? "Modification refusée. Vérifiez à nouveau les protections." : "Change refused. Review protections again.");
				return;
			}
			status.Text = removal switch
			{
				RemovalScope.Depleted => french ? $"Places de protection libérées • {changed} · Protections restantes • {total}"
					: $"Personal lock slots released • {changed} · Locks remaining • {total}",
				null => french ? $"Protections ajoutées • {changed} · Total • {total}" : $"Locks added • {changed} · Total • {total}",
				_ => french ? $"Protections retirées • {changed} · Restantes • {total}" : $"Locks removed • {changed} · Remaining • {total}"
			};
		}
		if ( !Waiting() ) { CancelReview(); return; }
		IDisposable observer;
		var sent = removal switch
		{
			RemovalScope.Depleted => InventoryActions.TryConfirmDepletedRemoval( token, french, Receive, out observer ),
			null => InventoryActions.TryConfirmHeldProtection( token, french, Receive, out observer ),
			_ => InventoryActions.TryConfirmTaggedUnlock( token, french, Receive, out observer )
		};
		if ( !Waiting() ) { observer?.Dispose(); return; }
		if ( sent ) { pickerRequest = observer; return; }
		CancelReview();
		if ( attached && Current ) resultHint.Text = french ? "Confirmation indisponible." : "Confirmation unavailable.";
	}

	private void CancelReview()
	{
		awaitingProtection = false;
		amountReview = null;
		reviewStarted = null;
		if ( pickerRequest != null && resultHint.IsValid() ) resultHint.Text = "";
		pickerRequest?.Dispose();
		pickerRequest = null;
		var old = review;
		review = null;
		reviewVersion = null;
		if ( old.IsValid() && !old.IsDeleting ) old.Delete( true );
	}

	private bool ReviewCurrent() => review.IsValid() && ReferenceEquals( review.Parent, this )
		&& reviewLanguage == Game.Language?.SelectedCode
		&& ReferenceEquals( reviewVersion, Browser.SelectionVersion ) && Browser.French == reviewFrench && Browser.CanActivate()
		&& !review.AncestorsAndSelf.Any( p => p.IsDeleting || !p.IsVisible || p.HasClass( "disabled" ) );

	private void AddAction( string label, Action click ) => AddAction( this, label, click );

	private void AddAction( Panel row, string label, Action click )
	{
		var version = unprotectedVersion;
		var planVersion = estimateVersion;
		var pagerVersion = reclaimableVersion;
		var button = row.AddChild<Button>();
		// A leading # in an authored label must not trigger a language lookup.
		foreach ( var text in button.Descendants.OfType<Label>() ) text.Tokenize = false;
		button.Text = label;
		button.Style.Set( "background-color:#245967; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		button.AddEventListener( "onclick", () =>
		{
			if ( !attached ) return;
			if ( !Current ) { Detach(); return; }
			if ( ReferenceEquals( row, unprotectedRow ) )
			{
				if ( !ReferenceEquals( version, unprotectedVersion )
					|| !ReferenceEquals( unprotectedSelection, Browser.SelectionVersion ) ) return;
			}
			else if ( ReferenceEquals( row, estimateRow ) || ReferenceEquals( row, reclaimableRow ) )
			{
				if ( ReferenceEquals( row, reclaimableRow ) && (!ReferenceEquals( pagerVersion, reclaimableVersion )
					|| !row.IsValid() || !ReferenceEquals( row.Parent, estimateRow )) ) return;
				if ( !ReferenceEquals( planVersion, estimateVersion ) || !ReferenceEquals( estimateSelection, Browser.SelectionVersion )
					|| estimateDraft != target.Text ) return;
			}
			else if ( !ReferenceEquals( row, this ) && !ReferenceEquals( row, review ) ) return;
			if ( !button.IsValid() || button.Disabled || !ReferenceEquals( button.Parent, row )
				|| button.AncestorsAndSelf.Any( p => p.IsDeleting || !p.IsVisible || p.HasClass( "disabled" ) )
				|| CityOverlay.LeavingFocus( button ) || (review != null && !ReviewCurrent()) )
			{
				CancelReview();
				return;
			}
			if ( review != null && !ReferenceEquals( row, review ) )
			{
				// Retire confirmation before a separate read. Deleting the row can end this visit.
				CancelReview();
				if ( !attached || !Current || review != null ) return;
			}
			resultHint.Text = "";
			click();
		} );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !attached ) return;
		if ( !Current ) { Detach(); return; }
		if ( review != null && !ReviewCurrent() ) CancelReview();
		if ( reviewStarted is double started && !WithinReview( started ) )
		{
			var unknown = awaitingProtection;
			CancelReview();
			resultHint.Text = unknown
				? (Browser.French ? "Délai dépassé. État inconnu. Vérifiez à nouveau les protections."
					: "Timed out. State unknown. Check protections again.")
				: (Browser.French ? "Vérification expirée. Réessayez." : "Review expired. Check again.");
		}
		if ( !ReferenceEquals( unprotectedSelection, Browser.SelectionVersion ) ) BindUnprotected();
		if ( !ReferenceEquals( estimateSelection, Browser.SelectionVersion ) || estimateDraft != target.Text )
			BindEstimate();
	}

	private void Release()
	{
		attached = false;
		awaitingProtection = false;
		quickSlots = new string[3];
		amountReview = null;
		reviewStarted = null;
		StopLimitRead();
		pickerRequest?.Dispose();
		pickerRequest = null;
		if ( Browser != null ) Browser.SelectionRetired -= StopObservingDiscard;
		StopObservingDiscard();
		firstTarget = secondTarget = null;
		otherList = null;
		listB = false;
		estimateVersion = estimateSelection = null;
		reclaimableVersion = null;
		reclaimableRow = null;
		unprotectedVersion = unprotectedSelection = null;
		if ( target.IsValid() ) target.OnTextEdited = null;
		if ( protectionTag.IsValid() ) protectionTag.OnTextEdited = null;
		if ( stockLimit.IsValid() ) stockLimit.OnTextEdited = null;
		review = null;
		Browser?.Dispose();
		Browser = null;
		owner = null;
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
}
#endif
