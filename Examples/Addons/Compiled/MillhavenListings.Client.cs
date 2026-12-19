#if !SERVER
using System;
using DarkRPNext.Api;

namespace CityExamples;

/// <summary>One menu per visit. Edits stay local until a listing or search button is pressed.</summary>
public sealed class MillhavenListings : IDisposable
{
	private int? maximumPrice;
	private bool french;
	private bool disposed;
	private Action resetPicker;
	private IDisposable pending;
	public int? MaximumPrice
	{
		get => maximumPrice;
		set { if ( maximumPrice != value ) { maximumPrice = value; resetPicker?.Invoke(); } }
	}
	public bool French
	{
		get => french;
		set { if ( french != value ) { french = value; resetPicker?.Invoke(); } }
	}
	public string Term { get; private set; } = "";
	public int SearchPage { get; private set; }
	public string ActiveTerm { get; private set; }
	public int? ActiveMaximum { get; private set; }

	public void EditTerm( string text )
	{
		if ( Term == (text ?? "") ) return;
		Term = text ?? "";
		resetPicker?.Invoke();
	}

	public void AddButtons( Action<string, Action> addButton )
	{
		bool ready = false;
		void Bind( string title, Action click ) => addButton( title, () => { if ( ready && !disposed ) click(); } );
		Bind( "Read listings", () => RequestPage( 1 ) );
		Bind( "Clear price limit", () => MaximumPrice = null );
		Bind( "Find vehicles", () => Find( Term, null, 1 ) );
		Bind( "Find Market Cleanup Cart", () => Find( "Market Cleanup Cart", null, 1 ) );
		Bind( "Find vehicles within budget", () =>
		{
			if ( MaximumPrice is int limit ) Find( Term, limit, 1 );
		} );
		Bind( "Previous matches", () => Step( -1 ) );
		Bind( "Next matches", () => Step( 1 ) );
		Bind( "Clear search", () => EditTerm( "" ) );
		ready = true;
	}

	/// <summary>Bind beside AddButtons. Give the picker its own results area. Supply a guard for
	/// this exact visit and language, and dispose the menu before replacing the view.</summary>
	public void AddPriceButtons( Action<string, Action> addButton, Action clearRows,
		Action<string, Action> addRow, Action<string> status, Func<bool> currentView )
	{
		if ( disposed ) return;
		resetPicker?.Invoke();
		var ready = false;
		var page = 1;
		object revision = null;
		string selected = null;
		string first = null;
		void ClearPage()
		{
			revision = null;
			selected = null;
			page = 1;
			pending?.Dispose();
			pending = null;
			clearRows();
			status( "" );
		}
		void Reset()
		{
			first = null;
			ClearPage();
		}
		resetPicker = Reset;
		bool Current() => ready && !disposed && resetPicker == Reset && currentView();
		void Load( int number )
		{
			if ( !Current() || number is < 1 or > 9999 ) return;
			ClearPage();
			if ( !Current() ) return;
			if ( MaximumPrice is < 0 )
			{
				status( French ? "Le plafond doit être positif ou nul." : "Use a nonnegative price limit." );
				return;
			}
			page = number;
			var visit = revision = new object();
			bool SamePage() => Current() && ReferenceEquals( revision, visit );
			status( French ? $"Recherche • page {page}…" : $"Loading page {page}…" );
			if ( !SamePage() ) return;
			var sent = VehicleActions.TryRequestListingChoices( Term, MaximumPrice ?? -1, page, French, ids =>
			{
				if ( !SamePage() ) return;
				status( ids.Count == 0 ? (French ? "Aucun modèle sur cette page." : "No models on this page.")
					: (French ? $"Page {page} • Choisissez un modèle." : $"Page {page} • Select a model.") );
				foreach ( var id in ids )
				{
					if ( !SamePage() ) return;
					addRow( id, () =>
					{
						if ( !SamePage() ) return;
						pending?.Dispose();
						pending = null;
						selected = id;
						status( first != null && first != id ? $"{first} ↔ {id}"
							: French ? $"Modèle choisi • {id}" : $"Selected model • {id}" );
					} );
				}
			}, out pending );
			if ( !sent && SamePage() ) status( French ? "Recherche indisponible." : "Search unavailable." );
		}
		addButton( French ? "Lister les modèles" : "List models", () => Load( 1 ) );
		addButton( French ? "Page précédente" : "Previous models", () => Load( page - 1 ) );
		addButton( French ? "Page suivante" : "Next models", () => Load( page + 1 ) );
		addButton( French ? "Vérifier le prix du modèle choisi" : "Check selected model price", () =>
		{
			if ( !Current() || selected == null ) return;
			pending?.Dispose();
			var id = selected;
			var visit = revision;
			bool SameModel() => Current() && ReferenceEquals( revision, visit ) && selected == id;
			status( French ? $"Vérification du prix • {id}…" : $"Checking price • {id}…" );
			if ( !SameModel() ) return;
			var sent = VehicleActions.TryRequestListingPrice( id, price =>
			{
				if ( !SameModel() ) return;
				status( price == -1 ? (French ? $"{id} • Hors catalogue ou indisponible" : $"{id} • Unlisted or unavailable")
					: (French ? $"{id} • Prix catalogue · {price}" : $"{id} • Listed price · {price}") );
			}, out pending );
			if ( !sent && SameModel() ) status( French ? "Vérification indisponible." : "Price check unavailable." );
		} );
		addButton( French ? "Garder ce modèle pour comparer" : "Keep model for comparison", () =>
		{
			if ( !Current() || selected == null ) return;
			pending?.Dispose();
			pending = null;
			first = selected;
			status( French ? $"{first} • Choisissez un autre modèle." : $"{first} • Select another model." );
		} );
		addButton( French ? "Comparer les deux prix" : "Compare both prices", () =>
		{
			if ( !Current() ) return;
			if ( first == null || selected == null || first == selected )
			{
				status( French ? "Gardez un modèle puis choisissez-en un autre." : "Keep one model, then select another." );
				return;
			}
			pending?.Dispose();
			var a = first;
			var b = selected;
			var visit = revision;
			bool SamePair() => Current() && ReferenceEquals( revision, visit ) && first == a && selected == b;
			status( French ? $"Comparaison de {a} et {b}…" : $"Comparing {a} and {b}…" );
			if ( !SamePair() ) return;
			var sent = VehicleActions.TryRequestPricePair( a, b, (left, right) =>
			{
				if ( !SamePair() ) return;
				string Price( int value ) => value == -1 ? (French ? "indisponible" : "unavailable") : value.ToString();
				var result = $"{a} · {Price( left )} • {b} · {Price( right )}";
				if ( left > 0 && right > 0 )
				{
					var difference = Math.Abs( (long)left - right );
					result += French ? $" • Écart · {difference}" : $" • Difference · {difference}";
				}
				status( result );
			}, out pending );
			if ( !sent && SamePair() ) status( French ? "Comparaison indisponible." : "Comparison unavailable." );
		} );
		ready = true;
	}

	public void Dispose()
	{
		disposed = true;
		resetPicker = null;
		pending?.Dispose();
		pending = null;
	}

	private void Step( int delta )
	{
		if ( SearchPage > 0 ) Find( ActiveTerm, ActiveMaximum, SearchPage + delta );
	}

	private void Find( string term, int? maximum, int page )
	{
		var valid = maximum is int limit
			? VehicleActions.TryFindWithinBudget( term, limit, page, French )
			: VehicleActions.TryFind( term, page, French );
		if ( !valid ) return;
		resetPicker?.Invoke();
		ActiveTerm = term;
		ActiveMaximum = maximum;
		SearchPage = page;
	}

	public bool RequestPage( int page )
	{
		if ( disposed ) return false;
		resetPicker?.Invoke();
		return MaximumPrice is int limit
			? VehicleActions.TryRequestBudgetPage( limit, page, French )
			: VehicleActions.TryRequestPage( page, French );
	}
}
#endif
