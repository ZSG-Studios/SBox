#if !SERVER
using System;
using System.Collections.Generic;
using DarkRPNext.Api;
using DarkRPNext.Client;
using Sandbox;

namespace CityExamples;

/// <summary>Create after joining, bind once and dispose on close. Rebuild AddMatchButtons
/// when Matches changes and AddSellerButtons when Sellers changes. Rebuild AddVendorButtons
/// on Vendor or VendorProducts changes. Rebuild AddQuickButtons whenever Quick or Held
/// changes by reference, including after a retry. One or two picks give private estimates for
/// a target of one each. With two picks, page locally and request joint sellers separately.
/// Choose a seller via AddSellerButtons to check both picks at that vendor.
/// Keep picks across searches to check a trio for selectable IDs. Move a pick first
/// to prioritize it in the next estimate. Reordering alone sends nothing.</summary>
public sealed class PaperMillShop : IDisposable
{
	private const string StallId = "papermillvendor.canal";
	public sealed record MatchPage( int Page, bool HasNext, string First, string Second )
	{
		public bool FromStall { get; init; }
	}
	public MatchPage Matches { get; private set; }
	public string SelectedProductId { get; private set; }
	public sealed record HeldSelection( string ProductId, int? Count = null, bool Unavailable = false );
	public HeldSelection Held { get; private set; }
	private IDisposable heldLookup;
	public sealed record SellerPage( string ProductId, int Page, bool HasNext, string FirstVendorId, string SecondVendorId );
	public SellerPage Sellers { get; private set; }
	public sealed record VendorSelection( string ProductId, string VendorId );
	public VendorSelection Vendor { get; private set; }
	public string SelectedVendorId => Vendor?.VendorId;
	public MatchPage VendorProducts { get; private set; }
	public sealed record QuickSelection( string First = null, string Second = null, string Third = null,
		IReadOnlyList<string> Eligible = null )
	{
		public int JointSellerPage { get; init; } = 1;
	}
	public QuickSelection Quick { get; private set; } = new();
	private object quickControls;
	private IDisposable affordability;
	private bool canRetryTrio;
	private IDisposable vendorLookup;
	private IDisposable sellerLookup;
	private IDisposable lookup;
	private bool disposed;
	private bool french;
	private string draft = "";
	private readonly CityOverlay.Audience audience = Connection.Local is { } local
		? new( GameManager.Current, local, local.Id ) : null;
	private bool Current => !disposed && Networking.IsActive && !Game.IsOnMenu && audience?.IsCurrent == true;

	public int Page { get; private set; }
	public int DirectoryPage { get; private set; }
	public bool VendorOnly { get; private set; }
	public bool French
	{
		get => french;
		set { if ( french != value ) { ClearMatches(); french = value; } }
	}
	public int MaximumDraft { get; set; }
	public int? ActiveMaximum { get; private set; }
	public string ActiveTerm { get; private set; }
	public string SearchDraft
	{
		get => draft;
		set { if ( draft != value ) { ClearMatches(); draft = value; } }
	}

	private void ClearMatches()
	{
		lookup?.Dispose();
		lookup = null;
		Matches = null;
		SelectProduct( null );
	}

	private void SelectProduct( string id )
	{
		heldLookup?.Dispose();
		heldLookup = null;
		Held = id == null ? null : new( id );
		ClearSellers();
		SelectedProductId = id;
	}

	private void ClearSellers()
	{
		sellerLookup?.Dispose();
		sellerLookup = null;
		Sellers = null;
		SelectVendor( null );
	}

	private void SelectVendor( VendorSelection selection )
	{
		ResetQuick( Quick with { Eligible = null } );
		vendorLookup?.Dispose();
		vendorLookup = null;
		VendorProducts = null;
		Vendor = selection;
	}

	public void Dispose()
	{
		disposed = true;
		ClearMatches();
		Quick = new();
	}

	private void ResetQuick( QuickSelection next )
	{
		affordability?.Dispose();
		affordability = null;
		canRetryTrio = false;
		Quick = next;
	}

	private void CheckQuick( QuickSelection shown )
	{
		var pending = shown with { Eligible = null };
		ResetQuick( pending );
		// A refused or silent read can be replaced by a fresh click. Never retry on its own.
		canRetryTrio = true;
		InventoryActions.TryRequestAffordableQuickSet( pending.First, pending.Second, pending.Third, French, mask =>
		{
			if ( !Current || !ReferenceEquals( Quick, pending ) ) return;
			affordability = null;
			if ( InventoryActions.TryDecodeAffordableQuickSet( pending.First, pending.Second, pending.Third, mask, out var ids ) )
				ResetQuick( pending with { Eligible = ids } );
		}, out affordability );
	}

	private void FindHeldStack( string productId )
	{
		heldLookup?.Dispose();
		var pending = Held = new HeldSelection( productId );
		if ( !InventoryActions.TryRequestHeldStack( productId, count =>
		{
			if ( !ReferenceEquals( pending, Held ) ) return;
			heldLookup = null;
			if ( !Current || SelectedProductId != productId ) return;
			// A missing row can also mean unavailable inventory. Never infer zero or inspect on reply.
			Held = count is > 0 ? new( productId, count ) : new( productId, Unavailable: true );
		}, out heldLookup ) && ReferenceEquals( pending, Held ) )
			Held = new( productId, Unavailable: true );
	}

	public void AddQuickButtons( Action<string, Action> addButton )
	{
		var shown = Quick;
		var controls = quickControls = new object();
		bool ready = false;
		void Bind( string label, Action click ) => addButton( label, () =>
		{
			if ( ready && Current && ReferenceEquals( quickControls, controls ) && ReferenceEquals( Quick, shown ) ) click();
		} );

		if ( Held is { } held )
		{
			var productId = held.ProductId;
			bool Selected() => ReferenceEquals( held, Held ) && SelectedProductId == productId;
			Bind( French ? $"Vérifier la quantité détenue (F6) · {productId}" : $"Check held quantity (F6) · {productId}", () =>
			{
				if ( Selected() ) InventoryActions.TryRequestCount( productId, French );
			} );
			var find = held.Unavailable
				? (French ? "Pile indisponible · Réessayer" : "Stack unavailable · Retry")
				: (French ? "Chercher la pile détenue" : "Find held stack");
			Bind( $"{find} · {productId}", () =>
			{
				if ( Selected() ) FindHeldStack( productId );
			} );
			if ( held.Count is > 0 )
				Bind( (French ? "Inspecter la pile détenue (F6)" : "Inspect held stack (F6)") + $" · {productId}", () =>
				{
					if ( Selected() ) InventoryActions.TryInspectHeldStack( productId, French );
				} );
		}

		// Only rows from the current catalog reply can enter a vacant slot.
		if ( Matches is { } rows && SelectedProductId is { Length: > 0 } id &&
			(id == rows.First || id == rows.Second) && shown.Third == null && id != shown.First && id != shown.Second )
		{
			Bind( French ? $"Ajouter à la sélection · {id}" : $"Add to picks · {id}", () =>
				ResetQuick( shown.First == null ? new( id ) : shown.Second == null
					? new( shown.First, id ) : new( shown.First, shown.Second, id ) ) );
		}
		if ( shown.First != null )
		{
			var picks = shown.First + (shown.Second == null ? "" : $" · {shown.Second}") + (shown.Third == null ? "" : $" · {shown.Third}");
			Bind( French ? $"Effacer · {picks}" : $"Clear · {picks}", () => ResetQuick( new() ) );
		}
		// Fresh selections retire the previous mask and restart joint sellers on page one.
		if ( shown.Second != null )
			Bind( French ? $"Mettre en premier · {shown.Second}" : $"Move to first · {shown.Second}",
				() => ResetQuick( new( shown.Second, shown.First, shown.Third ) ) );
		if ( shown.Third != null )
			Bind( French ? $"Mettre en premier · {shown.Third}" : $"Move to first · {shown.Third}",
				() => ResetQuick( new( shown.Third, shown.First, shown.Second ) ) );
		if ( shown.Second != null && shown.Third == null )
		{
			Bind( French ? "Estimation seulement · 1 de chaque" : "Estimate only · 1 of each",
				() => InventoryActions.TryRequestRestockList( shown.First, 1, shown.Second, 1, French ) );
			var page = shown.JointSellerPage;
			if ( page > 1 )
				Bind( French ? "Page précédente des vendeurs communs" : "Previous joint seller page",
					() => ResetQuick( shown with { JointSellerPage = page - 1 } ) );
			Bind( French ? $"Voir les vendeurs communs · Page {page}" : $"Check joint sellers · Page {page}",
				() => InventoryActions.TryRequestJointSellers( shown.First, shown.Second, page, French ) );
			if ( page < 9999 )
				Bind( French ? "Page suivante des vendeurs communs" : "Next joint seller page",
					() => ResetQuick( shown with { JointSellerPage = page + 1 } ) );
			if ( Vendor is { } selected && Sellers is { } sellers && selected.ProductId == sellers.ProductId &&
				(selected.VendorId == sellers.FirstVendorId || selected.VendorId == sellers.SecondVendorId) )
			{
				Bind( French ? $"Vérifier les deux produits chez {selected.VendorId}" : $"Check both items at {selected.VendorId}", () =>
				{
					if ( !ReferenceEquals( Vendor, selected ) || !ReferenceEquals( Sellers, sellers ) ||
						SelectedProductId != selected.ProductId ) return;
					InventoryActions.TryRequestVendorStockPair( selected.VendorId, shown.First, shown.Second, French );
				} );
			}
		}
		else if ( shown.First != null && shown.Second == null )
		{
			Bind( French ? "Estimation seulement · 1 unité" : "Estimate only · 1 unit",
				() => InventoryActions.TryRequestRestockEstimate( shown.First, 1, French ) );
		}
		else if ( shown.Third != null && Matches != null )
		{
			var label = French ? "Voir les choix abordables du trio" : "Show affordable trio picks";
			if ( canRetryTrio ) label = French ? "Réessayer la vérification du trio" : "Retry trio check";
			else if ( shown.Eligible is { Count: 0 } )
				label = French ? "Aucun choix admissible · Revérifier" : "No eligible picks · Check again";
			Bind( label, () => CheckQuick( shown ) );
		}
		if ( shown.Eligible != null )
			foreach ( var product in shown.Eligible )
				Bind( French ? $"Choisir · {product}" : $"Select · {product}", () => SelectProduct( product ) );
		ready = true;
	}

	public void AddButtons( Action<string, Action> addButton )
	{
		bool ready = false;
		BuildButtons( (title, click) => addButton( title, () => { if ( ready && Current ) click(); } ) );
		ready = true;
	}

	private void FindMatches( int page, bool fromStall = false )
	{
		ClearMatches();
		void Receive( bool more, string first, string second )
		{
			lookup = null;
			if ( !Current ) return;
			Matches = new( page, more, first, second ) { FromStall = fromStall };
			ResetQuick( Quick with { Eligible = null } );
		}
		if ( fromStall ) ShopActions.TryRequestVendorChoices( StallId, page, French, Receive, out lookup );
		else ShopActions.TryRequestMatches( SearchDraft, page, French, Receive, out lookup );
	}

	public void AddMatchButtons( Action<string, Action> addButton )
	{
		if ( Matches is not { } shown ) return;
		bool ready = false;
		void Bind( string label, Action click ) => addButton( label, () =>
		{
			if ( ready && Current && ReferenceEquals( Matches, shown ) ) click();
		} );
		if ( shown.Page > 1 ) Bind( French ? "Précédente" : "Previous matches", () => FindMatches( shown.Page - 1, shown.FromStall ) );
		if ( shown.First != "" ) Bind( shown.First, () => SelectProduct( shown.First ) );
		if ( shown.Second != "" ) Bind( shown.Second, () => SelectProduct( shown.Second ) );
		Bind( French ? "Voir dans la boutique de la ville" : "Review in city shop", () =>
		{
			if ( SelectedProductId is { } product ) CityGuide.TryOpenShopProduct( product );
		} );
		if ( shown.HasNext ) Bind( French ? "Suivante" : "Next matches", () => FindMatches( shown.Page + 1, shown.FromStall ) );
		ready = true;
	}

	private void FindSellers( int page )
	{
		if ( Matches is not { } shown || SelectedProductId is not { } product ) return;
		ClearSellers();
		ShopActions.TryRequestSellerChoices( product, page, French, ( more, first, second ) =>
		{
			sellerLookup = null;
			if ( Current && ReferenceEquals( Matches, shown ) && SelectedProductId == product )
				Sellers = new( product, page, more, first, second );
		}, out sellerLookup );
	}

	public void AddSellerButtons( Action<string, Action> addButton )
	{
		if ( Sellers is not { } shown ) return;
		bool ready = false;
		void Bind( string label, Action click ) => addButton( label, () =>
		{
			if ( ready && Current && ReferenceEquals( Sellers, shown ) && SelectedProductId == shown.ProductId ) click();
		} );
		if ( shown.Page > 1 ) Bind( French ? "Vendeurs précédents" : "Previous sellers", () => FindSellers( shown.Page - 1 ) );
		if ( shown.FirstVendorId != "" ) Bind( shown.FirstVendorId, () => SelectVendor( new( shown.ProductId, shown.FirstVendorId ) ) );
		if ( shown.SecondVendorId != "" ) Bind( shown.SecondVendorId, () => SelectVendor( new( shown.ProductId, shown.SecondVendorId ) ) );
		if ( shown.HasNext ) Bind( French ? "Vendeurs suivants" : "Next sellers", () => FindSellers( shown.Page + 1 ) );
		ready = true;
	}

	public void AddVendorButtons( Action<string, Action> addButton )
	{
		if ( Vendor is not { } selected ) return;
		var shown = VendorProducts;
		bool ready = false;
		bool Active() => Current && ReferenceEquals( Vendor, selected ) && SelectedProductId == selected.ProductId;
		void Bind( string label, int page ) => addButton( label, () =>
		{
			if ( !ready || !Active() || !ReferenceEquals( VendorProducts, shown ) ) return;
			vendorLookup?.Dispose();
			ShopActions.TryRequestVendorChoices( selected.VendorId, page, French, ( more, first, second ) =>
			{
				vendorLookup = null;
				if ( Active() ) VendorProducts = new( page, more, first, second );
			}, out vendorLookup );
		} );
		Bind( French ? "Voir les produits du vendeur" : "View seller products", 1 );
		if ( shown is { Page: > 1 } ) Bind( French ? "Produits précédents" : "Previous products", shown.Page - 1 );
		if ( shown is { HasNext: true } ) Bind( French ? "Produits suivants" : "Next products", shown.Page + 1 );
		ready = true;
	}

	private void BuildButtons( Action<string, Action> addButton )
	{
		addButton( "Vendor directory", () => ReadDirectory( 1 ) );
		addButton( "Previous vendors", () => ReadDirectory( DirectoryPage - 1 ) );
		addButton( "Next vendors", () => ReadDirectory( DirectoryPage + 1 ) );
		addButton( "Find notebook sellers", () => ShopActions.TryFindSellers( "papermill.notebook", 1, French ) );
		addButton( "Find sellers for selection / Vendeurs du produit sélectionné", () => FindSellers( 1 ) );
		addButton( "PaperMill stall", () => Browse( true, 1 ) );
		addButton( "Choose from PaperMill / Choisir au stand PaperMill", () => FindMatches( 1, fromStall: true ) );
		addButton( "Search shop", () => Browse( false, 1, term: SearchDraft ?? "" ) );
		addButton( "Find selectable IDs / Rechercher des ID à sélectionner", () => FindMatches( 1 ) );
		addButton( "Search shop within budget", () => Browse( false, 1, MaximumDraft, SearchDraft ?? "" ) );
		addButton( "Find market goods", () => Browse( false, 1, term: "market" ) );
		addButton( "Find Pocket notebook", () => Browse( false, 1, term: "Pocket notebook" ) );
		addButton( "Find postcard by ID", () => Browse( false, 1, term: "papermill.postcard" ) );
		addButton( "Apply price limit", () => Browse( false, 1, MaximumDraft ) );
		addButton( "All shop items", () => Browse( false, 1 ) );
		addButton( "Previous", () => Step( -1 ) );
		addButton( "Next", () => Step( 1 ) );
		for ( int page = 1; page <= 4; page++ )
		{
			int number = page;
			addButton( $"Featured {number}", () => ShopActions.TryBrowseFeatured( number, French ) );
		}
	}

	private void ReadDirectory( int page )
	{
		if ( ShopActions.TryBrowseVendors( page, French ) ) DirectoryPage = page;
	}

	private void Step( int delta )
	{
		if ( Page > 0 ) Browse( VendorOnly, Page + delta, ActiveMaximum, ActiveTerm );
	}

	private void Browse( bool vendorOnly, int page, int? maximum = null, string term = null )
	{
		bool valid;
		if ( vendorOnly ) valid = ShopActions.TryBrowseVendor( StallId, page );
		else if ( term != null && maximum is int ceiling )
			valid = ShopActions.TryFindWithinBudget( term, ceiling, page, French );
		else if ( term != null ) valid = ShopActions.TryFind( term, page, French );
		else if ( maximum is int limit ) valid = ShopActions.TryBrowseBudget( limit, page, French );
		else valid = ShopActions.TryBrowse( page );
		if ( !valid ) return;
		ResetQuick( Quick with { Eligible = null } );
		ActiveTerm = term;
		ActiveMaximum = maximum;
		VendorOnly = vendorOnly;
		Page = page;
	}
}
#endif
