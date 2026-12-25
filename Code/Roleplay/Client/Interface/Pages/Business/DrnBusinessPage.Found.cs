using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Business page: found a custom business (Docs/Business-Plan.md section 1, "Becoming an owner"). Reads Business's
/// <c>RequestBusinessFoundOptions</c> → <c>BusinessFoundOptionsReply</c> (fee, cap, the owned building at the door the
/// player looks at, foundable types), then <c>RequestBusinessRegister</c>, answered by <c>BusinessResultReply</c>. The
/// host checks the building, the cap, the name and the fee again.
/// </summary>
public partial class DrnBusinessPage
{
	private DrnBusinessFoundOptions foundOptions;
	private Guid foundRequest;
	private bool founding;
	private string foundType;
	private string foundName = "";
	private string foundFor = "";
	private double foundRetryAt;

	private static string OwnedKey => string.Join( ",", Mine.Select( b => b.Owner ? b.Id + "*" : b.Id ) );

	/// <summary>The founding card shows when the player asked for it, or has no business to show instead.</summary>
	private bool ShowFounding => founding || (Mine.Count == 0 && CanOfferFounding);

	private bool CanOfferFounding => foundOptions is { } o && o.Types.Count > 0 && (o.Cap <= 0 || o.Founded < o.Cap);

	private static string FoundSubtitle( DrnBusinessFoundOptions o )
	{
		var parts = new List<string>();
		parts.Add( o.Fee > 0 ? $"Registration {DrnFormat.Money( o.Fee )} from your bank" : "No registration fee" );
		if ( o.Cap > 0 ) parts.Add( $"{o.Founded} of {o.Cap} founded" );
		return string.Join( " · ", parts );
	}

	private IReadOnlyList<DrnTabs.Tab> FoundTypeTabs =>
		(foundOptions?.Types ?? Array.Empty<DrnBusinessFoundType>()).Select( t => new DrnTabs.Tab( t.Id, t.Name ) ).ToList();

	private bool CanFound =>
		!Busy && foundOptions is { } o && !string.IsNullOrEmpty( o.Premises ) && (o.Cap <= 0 || o.Founded < o.Cap)
		&& o.Types.Any( t => t.Id == foundType ) && DrnBusinessRules.CleanName( foundName ) is not null;

	private void LoadFoundOptions()
	{
		Subscribe();
		foundRequest = Guid.NewGuid();
		foundFor = OwnedKey;
		foundRetryAt = 0;
#if !SERVER
		GameManager.RequestBusinessFoundOptions( foundRequest );
#endif
	}

	private void OpenFounding()
	{
		founding = true;
		// The building comes from the door the player looks at now.
		LoadFoundOptions();
	}

	private void Found()
	{
		if ( !CanFound ) return;
#if !SERVER
		GameManager.RequestBusinessRegister( foundType, DrnBusinessRules.CleanName( foundName ), Begin( DrnBusinessAction.Register ) );
#endif
	}

	private void ReceiveFoundOptions( Guid request, DrnBusinessFoundOptions options )
	{
		if ( request != foundRequest || options is null ) return;
		foundOptions = options;
		if ( foundType is null || options.Types.All( t => t.Id != foundType ) ) foundType = options.Types.FirstOrDefault().Id;
	}

	// After a founding: show the new business and forget the draft.
	private void Founded( string business )
	{
		founding = false;
		foundName = "";
		if ( !string.IsNullOrEmpty( business ) ) { businessId = business; ClearBusiness(); }
		LoadFoundOptions();
	}
}
