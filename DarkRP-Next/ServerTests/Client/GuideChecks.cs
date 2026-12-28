using DarkRPNext.Api;
using DarkRPNext.Client;
using Sandbox.UI;

public sealed partial class GameManager
{
	internal void RetirePersonalChoices(Guid recipient) => ReceivePendingDetailsInvalidated(recipient);
	internal readonly List<(string Account,Guid Request)> TargetSummaryReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestOwnTargetSummary(string account,Guid request,bool capture = true) =>
		TargetSummaryReads.Add((account,request));
	internal void DeliverTargetSummary(Guid viewer,Guid request,int count,string latest) =>
		ReceiveOwnTargetSummary(viewer,request,count,latest);
	internal readonly List<(string Id,Guid Request)> AdviceReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestOwnGuidance(string id,Guid request,bool capture = true) => AdviceReads.Add((id,request));
	internal void DeliverAdvice(Guid recipient,Guid request,string topic) => ReceiveOwnGuidance(recipient,request,topic);
	internal Guid MeasuredPage;
	internal readonly List<(string First,string Second,string Third,string Fourth,int A,int B,int C,int D,Guid Request)> ReviewedPages = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestHeldPageQuantities(string first,string second,string third,string fourth,Guid request,bool capture = true) =>
		MeasuredPage = request;
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReviewedPageProtection(string first,string second,string third,string fourth,int a,int b,int c,int d,bool french,Guid request,bool capture = true) =>
		ReviewedPages.Add((first,second,third,fourth,a,b,c,d,request));
	internal void DeliverMeasurements() => ReceiveHeldPageQuantities(Connection.Local.Id,MeasuredPage,2,0,3,5);
	internal void DeliverPageResult(Guid nonce) => ReceiveHeldPageProtection(Connection.Local.Id,nonce,2);
	internal readonly List<(string Id,Guid Nonce)> ClaimAdviceReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestClaimGuidance(string id,Guid request,bool capture = true) => ClaimAdviceReads.Add((id,request));
	internal void DeliverClaimAdvice(Guid recipient,Guid nonce,string topic) => ReceiveClaimGuidance(recipient,nonce,topic);
	internal void PublishMalformedAdvice(Guid nonce) => ClaimGuidanceReply?.Invoke(nonce,"Garage");
	internal static readonly List<(bool Enabled,bool French)> AlertChoices = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReportResolutionAlerts(bool enabled,bool french,bool capture = true) => AlertChoices.Add((enabled,french));
	internal static readonly List<(string Draft,bool French)> NameChanges = [];
	internal static int InitialNameCalls, RenameCalls;
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestFirstCharacterName(string draft,bool french,bool capture = true)
	{
		InitialNameCalls++;
		NameChanges.Add((draft,french));
	}
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestDisplayedCharacterRename(string expected,string draft,bool french,bool capture = true) => RenameCalls++;
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestCharacterNameSubmit(string draft,bool french,bool capture = true) => NameChanges.Add((draft,french));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestCharacterNameClear(bool french,bool capture = true) => NameChanges.Add((null,french));
	internal readonly List<(int Page,bool French)> ClosedReads = [];
	internal readonly List<(string Id,bool French)> DetailRequests = [];
	internal readonly List<(string Id,bool French,Guid Request)> ReviewedDetails = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReviewedReportDetails(string id,bool french,Guid request,bool capture = true) =>
		ReviewedDetails.Add((id,french,request));
	internal void DeliverDeskDetails(Guid recipient,Guid request) => ReceiveReportDetailsResult(recipient,request,true);
	internal readonly List<(string Id,string Code,bool French,Guid Request)> ReviewedOutcomes = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReviewedResolution(string id,string outcome,bool french,Guid request,bool capture = true)
	{
		ReviewedOutcomes.Add((id,outcome,french,request));
		DeskResolutions.Add(id);
		if (outcome != "generic") DeskOutcomes.Add((id,outcome,french));
	}
	internal void DeliverDeskResolution(Guid recipient,Guid request) => ReceiveReportResolutionResult(recipient,request,true);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestClaimedReportDetails(string id,bool french,bool capture = true) => DetailRequests.Add((id,french));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestOwnClosedReports(int page,bool french,bool capture = true) => ClosedReads.Add((page,french));
	internal static readonly List<Guid> NoteRequests = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestClarificationDraft(string id,string text,bool french,Guid request,bool capture = true)
	{
		NoteRequests.Add(request);
		Clarifications.Add((id,text,french));
	}
	internal void DeliverNote(Guid recipient,Guid request,bool accepted) => ReceiveClarificationDraftResult(recipient,request,accepted);
	internal static readonly List<(string Id,string Text,bool French)> Clarifications = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReportClarification(string id,string text,bool french,bool capture = true) =>
		Clarifications.Add((id,text,french));
	internal readonly List<(bool French,Guid Request)> MealReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchSuggestedMeal(bool french,Guid request,bool capture = true) => MealReads.Add((french,request));
	internal void DeliverMealChoice(Guid recipient,Guid request,string product,int gain) =>
		ReceiveSuggestedMeal(recipient,request,product,gain);
	internal readonly List<(int Page,string Nonce,bool Quantity,string Tag)> TagReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestHeldTagPage(int page,string nonce,bool byQuantity,string tag,bool capture = true) =>
		TagReads.Add((page,nonce,byQuantity,tag));
	internal readonly List<(int Page,string Nonce,bool Quantity,string Filter,bool French)> LabelReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestHeldLabelPage(int page,string nonce,bool byQuantity,string filter,bool french,bool capture = true) =>
		LabelReads.Add((page,nonce,byQuantity,filter,french));
	internal readonly List<(int Page,string Nonce,bool Quantity,string Filter)> DelistedReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestDelistedHeldPage(int page,string nonce,bool byQuantity,string filter,bool capture = true) =>
		DelistedReads.Add((page,nonce,byQuantity,filter));
	internal static readonly List<bool> HeldProtectionRequests = [];
	internal static readonly List<(string Tag,Guid Nonce)> LockReads = [];
	internal Guid BatchNonce;
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestProtectionBatchConfirmation(Guid token,bool unlock,bool french,Guid request,bool capture = true)
	{
		BatchNonce = request;
		(unlock ? UnlockCommits : LockCommits).Add((token,french));
	}
	internal void DeliverBatch(Guid recipient,Guid request,int changed,int remaining) =>
		ReceiveProtectionBatchResult(recipient,request,changed,remaining);
	internal static readonly List<(Guid Token,bool French)> LockCommits = [];
	internal static readonly List<Guid> LockAbandons = [];
	internal static readonly List<(string Tag,Guid Nonce)> UnlockReads = [];
	internal static readonly List<(Guid Token,bool French)> UnlockCommits = [];
	internal static readonly List<Guid> UnlockAbandons = [];
	internal static readonly List<(string First,string Second,string Third,Guid Request)> QuickProtectionReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestQuickProtectionReview(string first,string second,string third,Guid request,bool capture = true) =>
		QuickProtectionReads.Add((first,second,third,request));
	private readonly List<(int Minimum,Guid Request)> highUnlockReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestHighStockUnlockReview(int minimum,Guid request,bool capture = true) =>
		highUnlockReads.Add((minimum,request));
	internal static readonly List<(string First,string Second,string Third,Guid Request)> QuickUnlockReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestQuickUnlockReview(string first,string second,string third,Guid request,bool capture = true) =>
		QuickUnlockReads.Add((first,second,third,request));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestTaggedUnlockReview(string tag,Guid nonce,bool capture = true) => UnlockReads.Add((tag,nonce));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestTaggedUnlockAbandon(Guid token,bool capture = true) => UnlockAbandons.Add(token);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestTaggedUnlockConfirmation(Guid token,bool french,bool capture = true) => UnlockCommits.Add((token,french));
	internal void DeliverUnlock(Guid target,Guid nonce,Guid token,int count) =>
		ReceiveTaggedUnlockReview(target,nonce,token,count);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestHeldProtectionAbandon(Guid token,bool capture = true) => LockAbandons.Add(token);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestHeldProtectionReview(Guid nonce,bool capture = true) => LockReads.Add((null,nonce));
	internal static readonly List<Guid> DelistedLockReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestDelistedProtectionReview(Guid request,bool capture = true) => DelistedLockReads.Add(request);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestTaggedProtectionReview(string tag,Guid nonce,bool capture = true) => LockReads.Add((tag,nonce));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestHeldProtectionConfirmation(Guid token,bool french,bool capture = true) => LockCommits.Add((token,french));
	internal void DeliverLockReview(Guid target,Guid nonce,Guid token,int additions,int available) =>
		ReceiveHeldProtectionReview(target,nonce,token,additions,available);
    internal static readonly List<(string,bool)> SingleRemovals = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestUnprotectDepletedStack(string id,bool french,bool capture = true) => SingleRemovals.Add((id,french));
	internal static readonly List<bool> DepletedRequests = [];
	internal static readonly List<Guid> CleanupReads = [], CleanupKept = [], CleanupConfirmed = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestDepletedRemoval(Guid request,bool capture = true) => CleanupReads.Add(request);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestDepletedAbandon(Guid token,bool capture = true) => CleanupKept.Add(token);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestDepletedConfirmation(Guid token,bool french,bool capture = true)
	{
		CleanupConfirmed.Add(token);
		DepletedRequests.Add(french);
	}
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestDepletedBatchConfirmation(Guid token,bool french,Guid request,bool capture = true)
	{
		BatchNonce = request;
		CleanupConfirmed.Add(token);
		DepletedRequests.Add(french);
	}
	internal void DeliverCleanup(Guid recipient,Guid request,Guid token,int count) =>
		ReceiveDepletedRemoval(recipient,request,token,count);
	internal void DeliverDepleted(Guid recipient,Guid request,int page,string rows) =>
		ReceiveDepletedLocks(recipient,request,page,rows);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestUnprotectDepletedStacks(bool french,bool capture = true) => DepletedRequests.Add(french);
	internal static int DiscardSubmissions;
	internal static readonly List<(string Id,int Quantity,string Request,int Count)> ReviewedDiscards = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void DiscardReviewedStack(string id,int quantity,string requestId,int expectedCount,bool capture = true)
	{
		DiscardSubmissions++;
		ReviewedDiscards.Add((id,quantity,requestId,expectedCount));
	}
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestProtectHeldStacks(bool french,bool capture = true) => HeldProtectionRequests.Add(french);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void DiscardHeldStack(string id,int quantity,string requestId,bool capture = true) => DiscardSubmissions++;
	internal static readonly List<(int Maximum,int Page,bool French)> LowReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestLowStacks(int maximum,int page,bool french,bool capture = true) => LowReads.Add((maximum,page,french));
	internal static readonly List<bool> SummaryLanguages = [];
	internal static readonly List<(string Id,bool French)> StackReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestHeldStackDetails(string id,bool french,bool capture = true) => StackReads.Add((id,french));
    internal static readonly List<(string Id,string Code,bool French)> DeskOutcomes = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestReportOutcome(string id,string code,bool french,bool capture = true)
    {
        DeskOutcomes.Add((id,code,french));
        DeskResolutions.Add(id);
    }
	internal static readonly List<string> DeskResolutions = [];
	internal static readonly List<(string Id,bool Release,bool French)> DeskClaims = [];
	internal static readonly List<bool> ResolutionLanguages = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestLocalizedReportClaim(string id,bool release,bool french,bool capture = true) => DeskClaims.Add((id,release,french));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReportResolution(string id,bool capture = true) => DeskResolutions.Add(id);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestLocalizedReportResolution(string id,bool french,bool capture = true)
	{
		DeskResolutions.Add(id);
		ResolutionLanguages.Add(french);
	}
	internal static readonly List<(string Kind,string Value,bool? French)> DeskReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReportPage(int page,bool capture = true) => DeskReads.Add(("open",page.ToString(),null));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestMyClaimedReport(int page,bool capture = true) => DeskReads.Add(("claimed",page.ToString(),null));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReportById(string id,bool capture = true) => DeskReads.Add(("exact",id,null));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReportsLocalized(int page,bool french,bool capture = true) => DeskReads.Add(("open",page.ToString(),french));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestClaimedLocalized(int page,bool french,bool capture = true) => DeskReads.Add(("claimed",page.ToString(),french));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestExactLocalized(string id,bool french,bool capture = true) => DeskReads.Add(("exact",id,french));
	// Capture outbound RPCs while exercising the same public wrappers as the guide.
	internal static readonly List<(int Page, bool French)> LargestPages = [];
	internal static readonly List<(string Term,int Page,bool French)> LabelSearches = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestInventoryLabelSearch(string term,int page,bool french,bool capture = true) =>
		LabelSearches.Add((term,page,french));
	internal static readonly List<(int Page, bool French)> LabelPages = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestInventoryByLabel(int page,bool french,bool capture = true) => LabelPages.Add((page,french));
	internal static readonly List<(string Id, bool French)> ProgressReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestInventorySummary(bool french,bool capture = true) => SummaryLanguages.Add(french);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestLargestStacks(int page,bool french,bool capture = true) => LargestPages.Add((page,french));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestOwnReportProgress(string id,bool french,bool capture = true) => ProgressReads.Add((id,french));
    internal void DeliverProgress(Guid recipient,Guid request,string id,int removed) =>
        ReceiveDiscardPending(recipient,request,id,removed);
    internal void DeliverDiscard(Guid recipient,Guid request,string id,int removed,int remaining) =>
        ReceiveInventoryDiscard(recipient,request,id,removed,remaining);

	private readonly List<(string Id,string Nonce)> exactHeldReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestExactHeldPage( string id, string nonce, bool capture = true ) =>
		exactHeldReads.Add( (id,nonce) );

	private readonly List<(string Id,Guid Token)> protectionReviews = [];
	private readonly List<(string,int,bool,bool,bool)> reviewedChanges = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestStackProtection(string id,Guid request,bool capture = true) => protectionReviews.Add((id,request));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReviewedProtection(string id,int count,bool personal,bool enabled,bool french,bool capture = true) =>
		reviewedChanges.Add((id,count,personal,enabled,french));

	internal readonly List<(string Id,int Held,bool Prior,bool Enabled,bool French,Guid Request)> LockChanges = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReviewedProtectionResult(string id,int count,bool personal,bool enabled,bool french,Guid request,bool capture = true) =>
		LockChanges.Add((id,count,personal,enabled,french,request));
	internal void DeliverChangedLock(Guid recipient,Guid request,string id,int held,bool personal,bool policy) =>
		ReceiveReviewedProtectionResult(recipient,request,id,held,personal,policy);

	private void CheckReviewedLock(Action<bool,string> check)
	{
		const string id = "archive.c";
		var recipient = Connection.Local.Id;
		var rows = new List<(int,bool,bool)>();
		void Record(int count,bool personal,bool policy) => rows.Add((count,personal,policy));
		check(!InventoryActions.TryRequestStackProtection("",Record,out var invalid) && invalid == null
			&& !InventoryActions.TrySetReviewedProtection("",1,false,true,true)
			&& !InventoryActions.TrySetReviewedProtection(id,0,true,false,true)
			&& !InventoryActions.TrySetReviewedProtection(id,2,true,true,true)
			&& protectionReviews.Count == 0 && reviewedChanges.Count == 0,"invalid, depleted or unchanged protection cannot dispatch");
		check(InventoryActions.TryRequestStackProtection(id,Record,out var disposed),"explicit protection lookup");
		var old = protectionReviews.Single();
		disposed.Dispose();
		check(InventoryActions.TryRequestStackProtection(id,Record,out var live),"new protection lookup after disposal");
		var current = protectionReviews.Skip(1).Single();
		ReceiveStackProtection(recipient,old.Token,id,1,true,false);
		ReceiveStackProtection(Guid.NewGuid(),current.Token,id,1,true,false);
		check(old.Id == id && current.Id == id && current.Token != old.Token && rows.Count == 0,"disposed and foreign protection replies ignored");
		ReceiveStackProtection(recipient,current.Token,id,2,false,true);
		ReceiveStackProtection(recipient,current.Token,id,3,true,false);
		live.Dispose();
		check(rows.Single() == (2,false,true) && reviewedChanges.Count == 0,"one precise review never mutates protection");
		check(InventoryActions.TrySetReviewedProtection(id,2,false,true,true)
			&& reviewedChanges.Single() == (id,2,false,true,true),"explicit personal change forwards the reviewed count and flag");
	}

	private void CheckExactHeldStack( Action<bool,string> check )
	{
		const string id = "archive.c";
		var local = Connection.Local;
		var values = new List<int?>();
		var issued = new HashSet<Guid>();
		Guid Read( out IDisposable handle, Action<int?> receive = null )
		{
			var before = exactHeldReads.Count;
			check( InventoryActions.TryRequestHeldStack( id, receive ?? values.Add, out handle ) && handle != null,
				"explicit exact stack read binds the current visit" );
			var sent = exactHeldReads.Skip( before ).Single();
			var nonce = Guid.ParseExact( sent.Nonce, "N" );
			check( sent.Id == id && nonce != Guid.Empty && issued.Add( nonce ), "one fresh exact stack request" );
			return nonce;
		}
		var first = Guid.Empty;
		first = Read( out var found, value =>
		{
			values.Add( value );
			if ( values.Count == 1 ) DeliverHeld( local.Id, 1, first, id + ":1" );
		} );
		var missing = Read( out var empty );
		DeliverHeld( local.Id, 1, Guid.NewGuid(), id + ":3" );
		DeliverHeld( local.Id, 2, first, id + ":3" );
		foreach ( var invalid in new[] { "archive.b:3", "archive.C:3", "archive.c:03", "archive.c:0", "archive.c:3\narchive.b:1" } )
			DeliverHeld( local.Id, 1, first, invalid );
		check( values.Count == 0, "wrong request, page, product or malformed count leaves the read pending" );
		DeliverHeld( local.Id, 1, first, id + ":7" );
		DeliverHeld( local.Id, 1, first, "" );
		check( values is [7], "concurrent nonce stays pending and matching callback retires before reentry" );
		found.Dispose();
		DeliverHeld( local.Id, 1, first, id + ":1" );
		DeliverHeld( local.Id, 1, missing, "" );
		empty.Dispose();
		check( values is [7,null], "only an empty matching page reports a missing stack" );
		var stale = Read( out var departed );
		Connection.All = [Connection.Local = new Connection( local.SteamId.Value ) { Id = local.Id }];
		DeliverHeld( local.Id, 1, stale, id + ":4" );
		Connection.All = [Connection.Local = local];
		DeliverHeld( local.Id, 1, stale, id + ":4" );
		departed.Dispose();
		var cancelled = Read( out var closed );
		closed.Dispose();
		DeliverHeld( local.Id, 1, cancelled, id + ":4" );
		check( values is [7,null], "replacement and disposal retire the exact lookup permanently" );
	}

	internal readonly List<(Guid Request,string A,int X,string B,int Y,string C,int Z)> amountReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestRestockAmounts(string a,int x,string b,int y,string c,int z,Guid request,bool capture = true) =>
		amountReads.Add((request,a,x,b,y,c,z));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestRestockPairAmounts(string a,int x,string b,int y,Guid request,bool capture = true) =>
		amountReads.Add((request,a,x,b,y,null,0));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestRestockSingleAmount(string a,int x,Guid request,bool capture = true) =>
		amountReads.Add((request,a,x,null,0,null,0));
	internal void DeliverAmounts(Guid recipient,Guid request,int a,int b,int c) =>
		ReceiveRestockAmounts(recipient,request,a,b,c);

	private readonly List<(Guid Token,string A,string B,string C,bool French)> affordableReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestAffordableQuickSet( Guid request, string first, string second, string third, bool french, bool capture = true ) =>
		affordableReads.Add( (request,first,second,third,french) );

	private readonly List<(string First,string Second,string Third,Guid Request)> quickCountReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestQuickCounts( string first, string second, string third, Guid request, bool capture = true ) =>
		quickCountReads.Add( (first,second,third,request) );

	internal static event Action<Guid,int,bool,string,string> ShopChoicesReply;
	private static readonly List<(int Page,bool French,Guid Request)> shopChoiceReads = [];
	internal static void ReadShopChoices( int page, bool french, Guid request ) => shopChoiceReads.Add( (page,french,request) );

	private static readonly List<(string Term,int Page,bool French,Guid Request)> shopMatchReads = [];
	internal static void ReadShopMatches( string term, int page, bool french, Guid request ) =>
		shopMatchReads.Add( (term,page,french,request) );

	private static readonly List<(string Vendor,int Page,bool French,Guid Request)> vendorChoiceReads = [];
	internal static void ReadVendorChoices( string vendor, int page, bool french, Guid request ) =>
		vendorChoiceReads.Add( (vendor,page,french,request) );

	internal static event Action<Guid,int,bool,string,string> SellerChoicesReply;
	private static readonly List<(string Product,int Page,bool French,Guid Request)> sellerChoiceReads = [];
	internal static void ReadSellerChoices( string product, int page, bool french, Guid request ) =>
		sellerChoiceReads.Add( (product,page,french,request) );

	private static readonly List<(string First,string Second,int Page,bool French,Guid Request)> jointSellerReads = [];
	internal static void ReadJointSellerChoices( string first,string second,int page,bool french,Guid request ) =>
		jointSellerReads.Add( (first,second,page,french,request) );

	private static void CheckShopChoices( Action<bool,string> check )
	{
		const string book = "papermill.notebook", card = "papermill.postcard";
		var quotes = PurchaseQuotes.Count;
		var start = shopChoiceReads.Count;
		var results = new List<(bool,string,string)>();
		void Receive( bool next, string first, string second ) => results.Add( (next,first,second) );
		check( !ShopActions.TryRequestChoices( 0, false, Receive, out _ )
			&& !ShopActions.TryRequestChoices( 10000, false, Receive, out _ )
			&& shopChoiceReads.Count == start, "invalid picker pages stay local" );
		check( ShopActions.TryRequestChoices( 1, false, Receive, out var old ), "bind English choices" );
		var stale = shopChoiceReads.Last().Request;
		old.Dispose();
		check( ShopActions.TryRequestChoices( 1, true, Receive, out var current ), "replace picker language" );
		var token = shopChoiceReads.Last().Request;
		ShopChoicesReply?.Invoke( stale, 1, false, book, card );
		ShopChoicesReply?.Invoke( token, 2, false, book, card );
		ShopChoicesReply?.Invoke( token, 1, false, book, book );
		ShopChoicesReply?.Invoke( token, 1, false, "bad id", card );
		ShopChoicesReply?.Invoke( token, 1, false, book, "bad id" );
		ShopChoicesReply?.Invoke( token, 1, false, "", card );
		ShopChoicesReply?.Invoke( token, 1, true, book, "" );
		check( results.Count == 0 && token != Guid.Empty && stale != token
			&& shopChoiceReads.Skip( start ).SequenceEqual([(1,false,stale),(1,true,token)]),
			"retired nonce, wrong page, malformed or duplicate products cannot settle current choices" );
		ShopChoicesReply?.Invoke( token, 1, false, book, card );
		ShopChoicesReply?.Invoke( token, 1, false, "", "" );
		current.Dispose();
		check( results.SequenceEqual([(false,book,card)]) && quotes == PurchaseQuotes.Count,
			"one ordered pair is delivered once without quoting" );
		var searches = shopMatchReads.Count;
		check( !ShopActions.TryRequestMatches( "two  words", 1, false, Receive, out _ )
			&& shopChoiceReads.Count == start + 2 && shopMatchReads.Count == searches,
			"an invalid search cannot fall back to all products" );
		check( ShopActions.TryRequestMatches( "Livre bleu", 2, true, Receive, out var match ), "explicit localized search" );
		var search = shopMatchReads.Skip( searches ).Single();
		ShopChoicesReply?.Invoke( token, 2, false, book, "" );
		ShopChoicesReply?.Invoke( search.Request, 2, false, card, "" );
		match.Dispose();
		check( search == ("Livre bleu",2,true,search.Request) && search.Request != Guid.Empty && search.Request != token
			&& results.SequenceEqual([(false,book,card),(false,card,"")]) && quotes == PurchaseQuotes.Count,
			"search retains the literal phrase and delivers only the fresh last page" );

		const string vendor = "papermillvendor.canal";
		var vendors = vendorChoiceReads.Count;
		results.Clear();
		check( !ShopActions.TryRequestVendorChoices( vendor, 0, false, Receive, out _ )
			&& !ShopActions.TryRequestVendorChoices( vendor, 9, false, Receive, out _ )
			&& !ShopActions.TryRequestVendorChoices( "Bad vendor", 1, false, Receive, out _ )
			&& vendorChoiceReads.Count == vendors, "invalid vendor and page never dispatch" );
		check( ShopActions.TryRequestVendorChoices( vendor, 1, false, Receive, out var english ), "bind vendor choices" );
		var retired = vendorChoiceReads.Last().Request;
		english.Dispose();
		check( ShopActions.TryRequestVendorChoices( vendor, 1, true, Receive, out var french ), "replace vendor language" );
		var active = vendorChoiceReads.Last().Request;
		ShopChoicesReply?.Invoke( retired, 1, false, book, card );
		ShopChoicesReply?.Invoke( active, 2, false, "", "" );
		ShopChoicesReply?.Invoke( active, 1, false, card, book );
		french.Dispose();
		check( ShopActions.TryRequestVendorChoices( vendor, 8, true, Receive, out var lastPage ), "bind last vendor page" );
		var last = vendorChoiceReads.Last().Request;
		ShopChoicesReply?.Invoke( last, 8, true, book, card );
		ShopChoicesReply?.Invoke( last, 8, false, "", "" );
		lastPage.Dispose();
		check( vendorChoiceReads.Skip( vendors ).SequenceEqual([(vendor,1,false,retired),(vendor,1,true,active),(vendor,8,true,last)])
			&& results.SequenceEqual([(false,card,book),(false,"","")]) && shopChoiceReads.Count == start + 2
			&& shopMatchReads.Count == searches + 1 && quotes == PurchaseQuotes.Count,
			"vendor order and empty final page survive language turnover without fallback or quote" );

		results.Clear();
		var sellers = sellerChoiceReads.Count;
		check( !ShopActions.TryRequestSellerChoices( "Bad ID", 1, false, Receive, out _ )
			&& !ShopActions.TryRequestSellerChoices( book, 10000, false, Receive, out _ )
			&& sellerChoiceReads.Count == sellers, "seller choices validate the product and page before sending" );
		check( ShopActions.TryRequestSellerChoices( book, 1, false, Receive, out var oldProduct ), "bind original product" );
		var oldToken = sellerChoiceReads.Last().Request;
		oldProduct.Dispose();
		check( ShopActions.TryRequestSellerChoices( card, 2, true, Receive, out var newProduct ), "replace seller product" );
		var seller = sellerChoiceReads.Last().Request;
		ShopChoicesReply?.Invoke( seller, 2, false, card, book );
		SellerChoicesReply?.Invoke( oldToken, 2, false, vendor, "" );
		SellerChoicesReply?.Invoke( seller, 1, false, vendor, "" );
		SellerChoicesReply?.Invoke( seller, 2, false, vendor, vendor );
		check( results.Count == 0 && seller != Guid.Empty && seller != oldToken,
			"wrong channel, previous product, wrong page and duplicate sellers leave the request pending" );
		SellerChoicesReply?.Invoke( seller, 2, false, vendor, "" );
		SellerChoicesReply?.Invoke( seller, 2, false, "", "" );
		newProduct.Dispose();
		check( results.SequenceEqual([(false,vendor,"")]) && quotes == PurchaseQuotes.Count
			&& sellerChoiceReads.Skip( sellers ).SequenceEqual([(book,1,false,oldToken),(card,2,true,seller)]),
			"only the current product delivers a seller once and never starts a quote" );
		results.Clear();
		var pairsBefore = jointSellerReads.Count;
		check( !ShopActions.TryRequestJointSellerChoices( book,book,1,false,Receive,out _ )
			&& !ShopActions.TryRequestJointSellerChoices( book,"Bad ID",1,false,Receive,out _ )
			&& !ShopActions.TryRequestJointSellerChoices( book,card,10000,false,Receive,out _ )
			&& jointSellerReads.Count == pairsBefore, "only distinct exact products and valid pages dispatch" );
		check( ShopActions.TryRequestJointSellerChoices( book,card,2,true,Receive,out var pairRead ), "explicit joint vendor request" );
		var pairToken = jointSellerReads.Skip( pairsBefore ).Single().Request;
		SellerChoicesReply?.Invoke( seller, 2,false,vendor,"" );
		SellerChoicesReply?.Invoke( pairToken, 1,false,vendor,"" );
		SellerChoicesReply?.Invoke( pairToken, 2,true,"qa.bottom","qa.lower" );
		pairRead.Dispose();
		check( jointSellerReads.Last() == (book,card,2,true,pairToken) && results.Single() == (true,"qa.bottom","qa.lower")
			&& quotes == PurchaseQuotes.Count, "joint seller response uses its own token and page without a purchase" );
	}

	private void CheckInventoryRoom( Action<bool,string> check )
	{
		var local = Connection.Local;
		var rows = new List<(long,int,int,int,int)>();
		Guid Begin( out IDisposable handle )
		{
			var before = inventoryRoomReads.Count;
			check( InventoryActions.TryRequestInventoryRoom( (units,held,limit,stacks,perStack) =>
				rows.Add( (units,held,limit,stacks,perStack) ), out handle ) && handle != null, "request inventory room" );
			var sent = inventoryRoomReads.Skip( before ).Single();
			check( sent != Guid.Empty, "inventory room uses one fresh nonce" );
			return sent;
		}
		var old = Begin( out var retired );
		retired.Dispose();
		var invalid = Begin( out var rejected );
		ReceiveInventoryRoom( local.Id, invalid, 1, 1, 0, 1025, 0 );
		ReceiveInventoryRoom( local.Id, invalid, 1, 1, 0, 0, 0 );
		rejected.Dispose();
		var token = Begin( out var pending );
		ReceiveInventoryRoom( local.Id, old, 1, 1, 0, 0, 0 );
		ReceiveInventoryRoom( Guid.NewGuid(), token, 1, 1, 0, 0, 0 );
		ReceiveInventoryRoom( local.Id, token, 1, 2, 0, 0, 0 );
		ReceiveInventoryRoom( local.Id, token, 4294967294L, 2, 1, 1, 2 );
		ReceiveInventoryRoom( local.Id, token, 0, 0, 0, 0, 0 );
		pending.Dispose();
		check( rows.Single() == (4294967294L,2,1,1,2), "only the current wide overage reaches the caller once" );
	}

	private void CheckPairSpace( Action<bool,string> check )
	{
		const string first = "archive.retired", second = "archive.second";
		var local = Connection.Local.Id;
		var results = new List<long>();
		Guid Begin( out IDisposable handle )
		{
			var before = pairSpaceReads.Count;
			check( InventoryActions.TryRequestHeldPairSpace( first, second, results.Add, out handle ) && handle != null,
				"explicit paired space estimate" );
			var sent = pairSpaceReads.Skip( before ).Single();
			check( sent == (first,second,sent.Token) && sent.Token != Guid.Empty, "two exact products in requested order" );
			return sent.Token;
		}
		check( !InventoryActions.TryRequestHeldPairSpace( first, first, results.Add, out _ )
			&& !InventoryActions.TryRequestHeldPairSpace( first, "bad id", results.Add, out _ )
			&& pairSpaceReads.Count == 0, "invalid pairs stay local" );
		var stale = Begin( out var closed );
		closed.Dispose();
		var reverse = Begin( out var swapped );
		ReceiveHeldPairSpace( local, reverse, second, first, 2 );
		ReceiveHeldPairSpace( local, reverse, first, second, 2 );
		swapped.Dispose();
		foreach ( var value in new[] { -1L, 0L, 2L } )
		{
			var fresh = Begin( out var pending );
			ReceiveHeldPairSpace( local, stale, first, second, 9 );
			ReceiveHeldPairSpace( Guid.NewGuid(), fresh, first, second, 9 );
			ReceiveHeldPairSpace( local, fresh, first, second, value );
			ReceiveHeldPairSpace( local, fresh, first, second, 9 );
			pending.Dispose();
		}
		check( results.SequenceEqual( new[] { -1L, 0L, 2L } ), "only one fresh ordered pair estimate per request" );
	}

	private readonly List<(string First,string Second,Guid Token)> pairSpaceReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestHeldPairSpace( string first, string second, Guid request, bool capture = true ) =>
		pairSpaceReads.Add( (first,second,request) );

	private readonly List<(string Product,Guid Token)> heldRoomReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestHeldRoom( string id, Guid request, bool capture = true ) => heldRoomReads.Add( (id,request) );

	private void CheckHeldRoom( Action<bool,string> check )
	{
		const string product = "archive.retired";
		var local = Connection.Local.Id;
		var rows = new List<(int,long)>();
		Guid Begin( out IDisposable handle )
		{
			var before = heldRoomReads.Count;
			check( InventoryActions.TryRequestHeldRoom( product, (held,room) => rows.Add( (held,room) ), out handle )
				&& handle != null, "request one exact held product" );
			var sent = heldRoomReads.Skip( before ).Single();
			check( sent.Product == product && sent.Token != Guid.Empty, "exact held room request and nonce" );
			return sent.Token;
		}
		check( !InventoryActions.TryRequestHeldRoom( "bad id", (_,_) => { }, out _ )
			&& heldRoomReads.Count == 0, "invalid product does not dispatch" );
		var old = Begin( out var closed );
		closed.Dispose();
		var wrong = Begin( out var rejected );
		ReceiveHeldRoom( local, wrong, "archive.other", 1, 0 );
		ReceiveHeldRoom( local, wrong, product, 2, 0 );
		rejected.Dispose();
		var current = Begin( out var active );
		ReceiveHeldRoom( local, old, product, 2, 7 );
		ReceiveHeldRoom( Guid.NewGuid(), current, product, 2, 7 );
		ReceiveHeldRoom( local, current, product, 0, 7 );
		ReceiveHeldRoom( local, current, product, 2, -2 );
		ReceiveHeldRoom( local, current, product, 2, -1 );
		ReceiveHeldRoom( local, current, product, 2, 7 );
		active.Dispose();
		var fresh = Begin( out var lowered );
		ReceiveHeldRoom( local, fresh, product, 2, 0 );
		lowered.Dispose();
		check( rows.SequenceEqual( new[] { (2,-1L), (2,0L) } ), "unlimited and no room remain distinct across stale held stack replies" );
	}

	private readonly List<(int Page,bool Withdrawn,bool French,Guid Request)> retainedReads = [];
	internal (int Page,bool Withdrawn,bool French,Guid Request) LastRetainedRead => retainedReads.Last();
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchOwnRetainedChoices( int page,bool withdrawn,bool french,Guid request,bool capture = true ) =>
		retainedReads.Add( (page,withdrawn,french,request) );

	private void CheckRetainedChoices( Action<bool,string> check )
	{
		var local = Connection.Local.Id;
		var pages = new List<IReadOnlyList<string>>();
		check( !ReportActions.TryRequestOwnRetainedChoices( 0,false,true,pages.Add,out _ )
			&& !ReportActions.TryRequestOwnRetainedChoices( 23,true,false,pages.Add,out _ )
			&& retainedReads.Count == 0, "retained page bounds precede dispatch" );
		check( ReportActions.TryRequestOwnRetainedChoices( 22,false,true,pages.Add,out var resolved ), "resolved receipt scope" );
		var old = retainedReads.Single().Request;
		resolved.Dispose();
		check( ReportActions.TryRequestOwnRetainedChoices( 1,true,false,pages.Add,out var withdrawn ), "withdrawn receipt scope" );
		var current = retainedReads.Last().Request;
		check( retainedReads.Count == 2 && retainedReads.First() == (22,false,true,old)
			&& retainedReads.Last() == (1,true,false,current) && old != current, "distinct retained scope requests" );
		var id = Guid.NewGuid().ToString( "N" );
		DeliverOwnChoices( local, old, id );
		DeliverOwnChoices( Guid.NewGuid(), current, id );
		DeliverOwnChoices( local, current, "" );
		DeliverOwnChoices( local, current, id );
		withdrawn.Dispose();
		check( pages.Single().Count == 0, "empty personal page retires the current request exactly once" );
	}

	private readonly List<(int Page,bool French,Guid Request)> reviewInboxReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchReviewRequestChoices( int page, bool french, Guid request, bool capture = true ) =>
		reviewInboxReads.Add( (page,french,request) );

	private void CheckHistoryChoices( Action<bool,string> check )
	{
		var local = Connection.Local.Id;
		var pages = new List<IReadOnlyList<string>>();
		var ids = Enumerable.Range( 0, 4 ).Select( _ => Guid.NewGuid().ToString( "N" ) ).ToArray();
		Guid Begin( string scope, out IDisposable handle )
		{
			var before = historyChoiceReads.Count;
			check( ReportActions.TryRequestHistoryChoices( 16, scope, true, pages.Add, out handle ) && handle != null,
				"request history choices" );
			var sent = historyChoiceReads.Skip( before ).Single();
			check( sent == (16,scope,true,sent.Request) && sent.Request != Guid.Empty, "one exact history page and scope" );
			return sent.Request;
		}
		check( !ReportActions.TryRequestHistoryChoices( 0, "all", false, pages.Add, out _ )
			&& !ReportActions.TryRequestHistoryChoices( 17, "claimed", false, pages.Add, out _ )
			&& !ReportActions.TryRequestHistoryChoices( 1, "All", false, pages.Add, out _ )
			&& historyChoiceReads.Count == 0, "unsupported history requests stay local" );
		var inbox = new List<IReadOnlyList<string>>();
		Guid BeginInbox( out IDisposable handle )
		{
			var offset = reviewInboxReads.Count;
			check( ReportActions.TryRequestReviewRequestChoices( 2, true, inbox.Add, out handle ) && handle != null,
				"request review inbox choices" );
			var sent = reviewInboxReads.Skip( offset ).Single();
			check( sent == (2,true,sent.Request) && sent.Request != Guid.Empty, "one localized review inbox read" );
			return sent.Request;
		}
		var blurredHistory = Begin( "all", out var lostHistory );
		var blurredInbox = BeginInbox( out var lostInbox );
		var retainedInbox = BeginInbox( out var liveInbox );
		var retainedHistory = Begin( "claimed", out var liveHistory );
		var dispatches = (historyChoiceReads.Count,reviewInboxReads.Count);
		Application.IsFocused = false;
		try
		{
			check( !ReportActions.TryRequestHistoryChoices( 1, "all", false, pages.Add, out _ )
				&& !ReportActions.TryRequestReviewRequestChoices( 1, false, inbox.Add, out _ )
				&& dispatches == (historyChoiceReads.Count,reviewInboxReads.Count), "blur blocks both staff reads" );
			ReceiveHistoryChoices( local, blurredHistory, ids[0], "", "", "" );
			ReceiveReviewRequestChoices( local, blurredInbox, ids[0], "", "" );
		}
		finally { Application.IsFocused = true; }
		ReceiveHistoryChoices( local, blurredHistory, ids[0], "", "", "" );
		ReceiveReviewRequestChoices( local, blurredInbox, ids[0], "", "" );
		ReceiveHistoryChoices( local, retainedHistory, "", "", "", "" );
		ReceiveReviewRequestChoices( local, retainedInbox, ids[0], ids[1], ids[2] );
		check( pages.Single().Count == 0 && inbox.Single().SequenceEqual( ids.Take( 3 ) ),
			"blur retires only matching reads and preserves unrelated empty history and ordered inbox replies" );
		lostHistory.Dispose();
		lostInbox.Dispose();
		liveHistory.Dispose();
		liveInbox.Dispose();
		pages.Clear();
		var oldInbox = BeginInbox( out var retiredInbox );
		var old = Begin( "all", out var retired );
		ReceiveStaffChoicesInvalidated( local );
		ReceiveReviewRequestChoices( local, oldInbox, "", "", "" );
		retiredInbox.Dispose();
		check( inbox.Count == 1, "staff invalidation retires the inbox read" );
		ReceiveHistoryChoices( local, old, ids[0], "", "", "" );
		retired.Dispose();
		var fresh = Begin( "resolved", out var current );
		ReceiveHistoryChoices( local, old, ids[0], "", "", "" );
		ReceiveHistoryChoices( Guid.NewGuid(), fresh, ids[0], "", "", "" );
		ReceiveHistoryChoices( local, fresh, ids[0], "", ids[1], "" );
		ReceiveHistoryChoices( local, fresh, ids[0], ids[1], ids[2], ids[0] );
		check( pages.Count == 0, "staff reload, stale nonce, foreign recipient, gap and duplicate yield no choices" );
		ReceiveHistoryChoices( local, fresh, ids[0], ids[1], ids[2], ids[3] );
		ReceiveHistoryChoices( local, fresh, "", "", "", "" );
		current.Dispose();
		check( pages.Single().SequenceEqual( ids ), "four distinct current history choices arrive once in host order" );
	}

	private readonly List<(int Page,string Filter,bool French,Guid Request)> historyChoiceReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchHistoryChoices( int page, string filter, bool french, Guid request, bool capture = true ) =>
		historyChoiceReads.Add( (page,filter,french,request) );
	internal readonly List<(int Page,string Filter,bool French)> filteredHistoryReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestFilteredReportHistory( int page, string filter, bool french, bool capture = true ) =>
		filteredHistoryReads.Add( (page,filter,french) );

	private readonly List<Guid> inventoryRoomReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestInventoryRoom( Guid request, bool capture = true ) => inventoryRoomReads.Add( request );

    internal readonly List<(Guid Request,bool French)> TriageReads = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestQueueSnapshot(Guid request,bool french,bool capture = true) => TriageReads.Add((request,french));
    internal void DeliverQueue(Guid recipient,Guid request,int open,int available,int help,int age) =>
        ReceiveQueueSnapshot(recipient,request,open,available,help,age);
    internal void RetireQueue(Guid recipient) => ReceiveStaffChoicesInvalidated(recipient);

	internal readonly List<Guid> ReporterReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReporterOptions(Guid request,bool capture = true) => ReporterReads.Add(request);
	internal void DeliverReporterOptions(Guid recipient,Guid request,bool enabled,bool lookup,bool help,bool clarify,bool withdraw) =>
		ReceiveReporterOptions(recipient,request,enabled,lookup,help,clarify,withdraw);

	private readonly List<(bool French,Guid Request)> ownRoomReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchOwnReportRoom( bool french, Guid request, bool capture = true ) => ownRoomReads.Add( (french,request) );

	private readonly List<(Guid Report, bool French, Guid Request)> selectedProgressReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestSelectedReportProgress( Guid report, bool french, Guid request, bool capture = true ) =>
		selectedProgressReads.Add( (report,french,request) );

	private void CheckSelectedReportProgress( Action<bool,string> check )
	{
		var local = Connection.Local;
		var roster = Connection.All;
		var report = Guid.NewGuid();
		var first = Guid.NewGuid();
		var second = Guid.NewGuid();
		var retired = Guid.NewGuid();
		var received = new List<(Guid Request,Guid Report,string Text,bool Withdraw)>();
		void Observe( Guid request, Guid id, string text, bool withdraw ) => received.Add( (request,id,text,withdraw) );

		var before = selectedProgressReads.Count;
		OwnReportProgressReply += Observe;
		try
		{
			check( ReportActions.TryRequestOwnProgress( report.ToString( "N" ), false, first )
				&& ReportActions.TryRequestOwnProgress( report.ToString( "N" ), true, second )
				&& selectedProgressReads.Skip( before ).SequenceEqual( [(report,false,first),(report,true,second)] ),
				"personal progress sends a distinct request for each read of the same report" );
			ReceiveOwnReportProgress( local.Id, first, report, "old", true );
			ReceiveOwnReportProgress( Guid.NewGuid(), second, report, "foreign recipient", true );
			ReceiveOwnReportProgress( local.Id, second, Guid.NewGuid(), "wrong report", true );
			ReceiveOwnReportProgress( local.Id, second, report, "current", false );
			ReceiveOwnReportProgress( local.Id, second, report, "duplicate", true );
			check( received.SequenceEqual( [(second,report,"current",false)] ),
				"only the exact current recipient, request and report can receive one atomic progress result" );

			check( ReportActions.TryRequestOwnProgress( report.ToString( "N" ), false, retired ),
				"progress request pending when the connection turns over" );
			Connection.All = [Connection.Local = new Connection( local.SteamId.Value ) { Id = local.Id }];
			ReceiveOwnReportProgress( local.Id, retired, report, "retired admission", true );
			check( received.Count == 1, "replacement connection with identical IDs cannot inherit a progress reply" );
		}
		finally
		{
			Connection.Local = local;
			Connection.All = roster;
			progressReader = null;
			progressReadRequest = progressReadReport = Guid.Empty;
			OwnReportProgressReply -= Observe;
		}
	}

	private static void CheckLegacyProgressBusy( Action<bool,string> check )
	{
		const string busy = "Busy. Wait a moment and send again.";
		const string staffAnswer = "Report claimed.";
		var priorScene = Game.ActiveScene;
		var priorManager = Current;
		var priorFocus = InputFocus.Current;
		var priorNext = InputFocus.Next;
		var priorRetry = DrnStaffReplies.BusyTaker;
		var priorDraft = DrnReportsPage.FormTakesReplies;
		var ownCount = DrnReportsPage.OwnSeen.Count;
		var formCount = DrnReportsPage.RepliesOffered.Count;
		var retried = new List<string>();
		var staffPending = true;
		var staffOffers = 0;
		string staffResult = null;
		Func<string,bool> retry = message =>
		{
			retried.Add( message );
			return message == busy;
		};

		var scene = Game.ActiveScene = new();
		var manager = Current = new();
		InputFocus.Clear();
		try
		{
			DrnStaffReplies.BusyTaker = retry;
			DrnReportsPage.FormTakesReplies = false;
			// A pending staff action accepts the next unkeyed reply, as the queue page does.
			using var reply = DrnStaffReplies.Listen( (report,message) =>
			{
				staffOffers++;
				if ( report != Guid.Empty || !staffPending ) return false;
				staffPending = false;
				staffResult = message;
				return true;
			} );

			manager.ReceiveReportReply( Connection.Local.Id, busy, ownProgress: true );
			var progress = ReportPanel.Shown;
			check( progress != null && retried.Count == 0 && staffOffers == 0 && staffPending
				&& DrnReportsPage.RepliesOffered.Count == formCount
				&& ReferenceEquals( DrnStaffReplies.BusyTaker, retry ),
				"marked legacy Busy opens private progress without offering it to retry, draft or pending staff action" );
			check( progress.Descendants.Single().ReportParts().OfType<Label>()
				.Any( label => label.Selectable && label.Text == busy ),
				"marked Busy text remains visible in the private progress panel" );

			var markedOwnCount = DrnReportsPage.OwnSeen.Count;
			manager.ReceiveReportReply( Connection.Local.Id, busy );
			check( retried.SequenceEqual( [busy] ) && staffOffers == 0 && staffPending && ReportPanel.Shown == progress
				&& DrnReportsPage.OwnSeen.Count == markedOwnCount && DrnReportsPage.RepliesOffered.Count == formCount,
				"unmarked Busy reaches the generic retry once without consuming the staff action or changing private progress" );

			manager.ReceiveReportReply( Connection.Local.Id, staffAnswer );
			check( retried.SequenceEqual( [busy,staffAnswer] ) && staffOffers == 1 && !staffPending
				&& staffResult == staffAnswer && ReportPanel.Shown == progress,
				"the genuine staff answer resolves the still-pending action without replacing private progress" );
		}
		finally
		{
			ReportPanel.Shown?.Delete( true );
			Game.ActiveScene = priorScene;
			Current = priorManager;
			InputFocus.Current = priorFocus;
			InputFocus.Next = priorNext;
			DrnStaffReplies.BusyTaker = priorRetry;
			DrnReportsPage.FormTakesReplies = priorDraft;
			DrnReportsPage.OwnSeen.RemoveRange( ownCount, DrnReportsPage.OwnSeen.Count - ownCount );
			DrnReportsPage.RepliesOffered.RemoveRange( formCount, DrnReportsPage.RepliesOffered.Count - formCount );
		}
	}

	private void CheckOwnReportRoom( Action<bool,string> check )
	{
		var local = Connection.Local;
		var roster = Connection.All;
		var rows = new List<(bool,int,int)>();
		Guid Begin( out IDisposable handle )
		{
			var before = ownRoomReads.Count;
			check( ReportActions.TryRequestOwnReportRoom( true, (enabled,slots,wait) =>
				rows.Add( (enabled,slots,wait) ), out handle ) && handle != null, "personal capacity request" );
			var sent = ownRoomReads.Skip( before ).Single();
			check( sent.French && sent.Request != Guid.Empty, "one localized personal capacity read" );
			return sent.Request;
		}
		var stale = Begin( out var retired );
		try
		{
			Connection.All = [Connection.Local = new Connection( local.SteamId.Value ) { Id = local.Id }];
			ReceiveOwnReportRoom( local.Id, stale, true, 2, 25 );
			check( rows.Count == 0, "a replacement with identical IDs cannot inherit pending personal capacity" );
		}
		finally { retired.Dispose(); Connection.Local = local; Connection.All = roster; }
		var pending = Begin( out var active );
		ReceiveStaffChoicesInvalidated( local.Id );
		ReceiveOwnReportRoom( Guid.NewGuid(), pending, true, 3, 0 );
		ReceiveOwnReportRoom( local.Id, stale, true, 3, 0 );
		ReceiveOwnReportRoom( local.Id, pending, true, 2, 25 );
		ReceiveOwnReportRoom( local.Id, pending, false, 0, -1 );
		active.Dispose();
		var paused = Begin( out var disabled );
		ReceiveOwnReportRoom( local.Id, paused, false, 0, -1 );
		disabled.Dispose();
		check( rows.SequenceEqual( new[] { (true,2,25), (false,0,-1) } ),
			"staff retirement preserves private cooldown and a fresh disabled result without duplicates" );
	}

	private readonly List<(bool French,Guid Request)> claimRoomReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchClaimRoom( bool french, Guid request, bool capture = true ) => claimRoomReads.Add( (french,request) );

	private void CheckClaimRoom( Action<bool,string> check )
	{
		var local = Connection.Local.Id;
		var rows = new List<(int,int,int,int)>();
		Guid Begin( out IDisposable handle )
		{
			var before = claimRoomReads.Count;
			check( ReportActions.TryRequestClaimRoom( true, (count,limit,lifetime,next) =>
				rows.Add( (count,limit,lifetime,next) ), out handle ) && handle != null, "request private claim capacity" );
			var sent = claimRoomReads.Skip( before ).Single();
			check( sent.French && sent.Request != Guid.Empty, "one localized claim capacity read" );
			return sent.Request;
		}
		var stale = Begin( out var retired );
		ReceiveStaffChoicesInvalidated( local );
		ReceiveClaimRoom( local, stale, 1, 0, 0, -1 );
		retired.Dispose();
		var malformed = Begin( out var bad );
		ReceiveClaimRoom( local, malformed, 0, 0, 0, 60 );
		bad.Dispose();
		var fresh = Begin( out var current );
		ReceiveClaimRoom( Guid.NewGuid(), fresh, 2, 3, 120, 60 );
		ReceiveClaimRoom( local, fresh, 1, 0, 0, -1 );
		ReceiveClaimRoom( local, fresh, 2, 3, 120, 60 );
		current.Dispose();
		check( rows.Single() == (1,0,0,-1), "unlimited untimed claim survives while revoked, impossible and replayed results stay silent" );
	}

	private readonly List<(int Page,bool Help,int Minutes,bool French,Guid Request)> waitingReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchWaitingMinutes(int page,bool help,int minutes,bool french,Guid request,bool capture = true) =>
		waitingReads.Add((page,help,minutes,french,request));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchWaitingChoices(int page,bool help,bool french,Guid request,bool capture = true) =>
		waitingReads.Add((page,help,5,french,request));

	internal readonly List<(string Id,bool Asking,bool French,Guid Request)> InvitationChanges = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReviewDispatch( string id, bool french, Guid request, bool capture = true ) =>
		InvitationChanges.Add( (id,true,french,request) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestSingleReviewCancellation( string id, bool french, Guid request, bool capture = true ) =>
		InvitationChanges.Add( (id,false,french,request) );
	internal void DeliverInvitationChange( Guid request, bool asking )
	{
		if ( asking ) ReceiveReviewDispatch( Connection.Local.Id, request, 1 );
		else ReceiveReviewCancellationResult( Connection.Local.Id, request, 1 );
	}

	internal readonly List<(int Page,bool Answered,bool French,Guid Request)> FollowupReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchClaimFollowups( int page, bool answered, bool french, Guid request, bool capture = true ) =>
		FollowupReads.Add( (page,answered,french,request) );
	internal void DeliverFollowup( Guid request, string first ) =>
		ReceiveMyClaimChoices( Connection.Local.Id, request, first, "", "" );

	private readonly List<(int Page,bool French,Guid Request)> dueClaimReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchDueClaimChoices( int page, bool french, Guid request, bool capture = true ) =>
		dueClaimReads.Add( (page,french,request) );

	private readonly List<(bool Staff,bool French,Guid Request)> singleReportReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchNextExpiringClaimChoice( bool french, Guid request, bool capture = true ) =>
		singleReportReads.Add( (true,french,request) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchLatestOwnOpenChoice( bool french, Guid request, bool capture = true ) =>
		singleReportReads.Add( (false,french,request) );

	internal long? ImmediateTrioSpace { get; set; }
	internal readonly List<(string First,string Second,string Third,Guid Request)> TrioSpaceReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestHeldTrioSpace(string first,string second,string third,Guid request,bool capture = true)
	{
		TrioSpaceReads.Add((first,second,third,request));
		if (ImmediateTrioSpace is long value)
			ReceiveHeldTrioSpace(Connection.Local.Id,request,first,second,third,value);
	}

	private readonly List<(int Page,bool Claimed,bool French,Guid Request)> ownStateReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchOwnClaimStateChoices(int page,bool claimed,bool french,Guid request,bool capture = true) =>
		ownStateReads.Add((page,claimed,french,request));

	private readonly List<(int Page,bool French,Guid Request)> ownChoiceReads = [];
	internal (int Count,Guid Request) OwnChoiceDispatch => (ownChoiceReads.Count,ownChoiceReads.LastOrDefault().Request);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchOwnReportChoices( int page, bool french, Guid request, bool capture = true ) =>
		ownChoiceReads.Add( (page,french,request) );
	internal void DeliverOwnChoices( Guid recipient, Guid request, string first, string second = "" ) =>
		ReceiveOwnReportChoices( recipient, request, first, second, "" );

	private readonly List<(int Page,Guid Request)> unacknowledgedReads = [];
	internal int HistoryChoiceReadCount => historyChoiceReads.Count;
	internal (int Inbox,int Unacknowledged) DeskListReads => (reviewInboxReads.Count,unacknowledgedReads.Count);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchUnacknowledgedClaims( int page, Guid request, bool capture = true ) =>
		unacknowledgedReads.Add( (page,request) );

	private void CheckUnacknowledgedPages( Action<bool,string> check, Guid local, string first, string second )
	{
		var delivered = new List<IReadOnlyList<string>>();
		Guid Start( out IDisposable handle )
		{
			var offset = unacknowledgedReads.Count;
			check( ReportActions.TryRequestUnacknowledgedClaims( 2, delivered.Add, out handle ),
				"explicit unacknowledged claim page dispatches" );
			var sent = unacknowledgedReads.Skip( offset ).Single();
			check( sent.Page == 2 && sent.Request != Guid.Empty, "one correlated staff page request" );
			return sent.Request;
		}
		foreach ( var malformed in new[] { (first,"",second), (first,second,first) } )
		{
			var token = Start( out var pending );
			ReceiveUnacknowledgedClaims( local, token, malformed.Item1, malformed.Item2, malformed.Item3 );
			ReceiveUnacknowledgedClaims( local, token, first, second, "" );
			pending.Dispose();
			check( delivered.Count == 0, "gaps and duplicate IDs retire the matching page without partial delivery or replay" );
		}
		var old = Start( out var replaced );
		var fresh = Start( out var current );
		var sentCount = unacknowledgedReads.Count;
		Application.IsFocused = false;
		try
		{
			check( !ReportActions.TryRequestUnacknowledgedClaims( 2, delivered.Add, out _ )
				&& unacknowledgedReads.Count == sentCount, "unfocused read cannot supersede pending claims" );
		}
		finally { Application.IsFocused = true; }
		ReceiveUnacknowledgedClaims( local, old, first, "", "" );
		ReceiveUnacknowledgedClaims( Guid.NewGuid(), fresh, first, "", "" );
		ReceiveUnacknowledgedClaims( local, fresh, second, first, "" );
		ReceiveUnacknowledgedClaims( local, fresh, "", "", "" );
		replaced.Dispose();
		current.Dispose();
		check( delivered.Single().SequenceEqual( new[] { second, first } ),
			"only the current private page delivers ordered claim IDs once" );
	}

	private void CheckPrivateIdPages( Action<bool,string> check )
	{
		var local = Connection.Local.Id;
		var id = Guid.NewGuid().ToString( "N" );
		var second = Guid.NewGuid().ToString( "N" );
		var pages = new List<IReadOnlyList<string>>();
		CheckUnacknowledgedPages( check, local, id, second );
		check( !ReportActions.TryRequestDueClaimChoices( 0, false, pages.Add, out _ )
			&& !ReportActions.TryRequestDueClaimChoices( 343, true, pages.Add, out _ ) && dueClaimReads.Count == 0,
			"invalid due claim pages never leave the client" );
		check( ReportActions.TryRequestDueClaimChoices( 2, true, pages.Add, out var dueHandle ), "request due claims explicitly" );
		var dueToken = dueClaimReads.Single().Request;
		ReceiveMyClaimChoices( Guid.NewGuid(), dueToken, id, "", "" );
		ReceiveMyClaimChoices( local, dueToken, "", "", "" );
		ReceiveMyClaimChoices( local, dueToken, second, "", "" );
		check( dueToken != Guid.Empty && dueClaimReads.Single() == (2,true,dueToken) && pages.Single().Count == 0,
			"French due claim request accepts an empty page once for this reader" );
		dueHandle.Dispose();
		pages.Clear();
		check( !ReportActions.TryRequestWaitingChoices( 1, true, 0, false, pages.Add, out _ )
			&& !ReportActions.TryRequestWaitingChoices( 1, false, 61, true, pages.Add, out _ )
			&& waitingReads.Count == 0, "invalid waiting durations stay local" );
		check( ReportActions.TryRequestWaitingChoices( 1, false, false, pages.Add, out var shortcut ),
			"five-minute shortcut remains available" );
		check( ReportActions.TryRequestWaitingChoices( 2, true, 1, true, pages.Add, out var minutePage ),
			"request one-minute help in French" );
		var oldWait = waitingReads.First().Request;
		var newWait = waitingReads.Last().Request;
		shortcut.Dispose();
		ReceiveUnclaimedChoices( local, oldWait, second, "", "" );
		ReceiveUnclaimedChoices( local, newWait, id, "", "" );
		minutePage.Dispose();
		check( waitingReads.Count == 2 && waitingReads.First() == (1,false,5,false,oldWait)
			&& waitingReads.Last() == (2,true,1,true,newWait) && oldWait != newWait
			&& pages.Single().Single() == id, "only the current waiting filter delivers an ID" );
		pages.Clear();
		GameManager.RequestNextExpiringClaimChoice( true, Guid.Empty );
		GameManager.RequestLatestOwnOpenChoice( false, Guid.Empty );
		check( singleReportReads.Count == 0, "empty singleton requests stay local" );
		foreach ( var staff in new[] { true, false } )
		{
			Guid StartChoice( out IDisposable handle )
			{
				var before = singleReportReads.Count;
				var ok = staff ? ReportActions.TryRequestNextExpiringClaimChoice( true, pages.Add, out handle )
					: ReportActions.TryRequestLatestOwnOpenChoice( false, pages.Add, out handle );
				var sent = singleReportReads.Skip( before ).Single();
				check( ok && handle != null && sent == (staff,staff,sent.Request) && sent.Request != Guid.Empty,
					"one explicit singleton read on the requested channel and language" );
				return sent.Request;
			}
			void ReplyChoice( bool claim, Guid token, string value, string extra = "" )
			{
				if ( claim ) ReceiveMyClaimChoices( local, token, value, extra, "" );
				else ReceiveOwnReportChoices( local, token, value, extra, "" );
			}
			var stale = StartChoice( out var closedChoice );
			closedChoice.Dispose();
			var token = StartChoice( out var liveChoice );
			ReplyChoice( staff, stale, id );
			ReplyChoice( !staff, token, id );
			ReplyChoice( staff, token, id, second );
			check( pages.Count == 0, "disposed, sibling and multi-ID replies cannot fill a singleton" );
			ReplyChoice( staff, token, second );
			ReplyChoice( staff, token, id );
			liveChoice.Dispose();
			check( pages.Single().Single() == second, "one current receipt delivered once" );
			pages.Clear();
			var absent = StartChoice( out var emptyChoice );
			ReplyChoice( staff, absent, "" );
			emptyChoice.Dispose();
			check( pages.Single().Count == 0, "no eligible report yields an empty choice" );
			pages.Clear();
		}
		check( ReportActions.TryRequestLatestOwnOpenChoice( false, pages.Add, out var personalHandle ),
			"personal request remains pending across staff changes" );
		var personalToken = singleReportReads.Last().Request;
		check( ReportActions.TryRequestNextExpiringClaimChoice( true, pages.Add, out var staffHandle ),
			"staff choice pending before reload" );
		var staffToken = singleReportReads.Last().Request;
		ReceiveStaffChoicesInvalidated( local );
		ReceiveMyClaimChoices( local, staffToken, id, "", "" );
		ReceiveOwnReportChoices( local, personalToken, second, "", "" );
		personalHandle.Dispose();
		staffHandle.Dispose();
		check( pages.Single().Single() == second, "reload retires only the pending staff choice before a late reply" );
		pages.Clear();
		check( ReportActions.TryRequestNextExpiringClaimChoice( false, pages.Add, out var retryHandle ),
			"fresh claim request after reload" );
		ReceiveStaffChoicesInvalidated( Guid.NewGuid() );
		ReceiveMyClaimChoices( local, singleReportReads.Last().Request, id, "", "" );
		retryHandle.Dispose();
		check( pages.Single().Single() == id, "another recipient's reload does not cancel a fresh staff read" );
		pages.Clear();
		var reads = ModelReads.Count;
		check( !GarageActions.TryRequestGarageModelChoices( "", false, 1, false, pages.Add, out _ )
			&& !GarageActions.TryRequestGarageModelChoices( "cart", true, 0, false, pages.Add, out _ )
			&& ModelReads.Count == reads, "invalid garage searches stay local" );
		check( GarageActions.TryRequestGarageModelChoices( "cart", false, 1, false, pages.Add, out var retired ), "request active model IDs" );
		var old = ModelReads.Last().Request;
		retired.Dispose();
		check( GarageActions.TryRequestGarageModelChoices( "equipe", true, 2, true, pages.Add, out var fresh ), "request parked model IDs" );
		var nonce = ModelReads.Last().Request;
		DeliverModels( local, old, id );
		DeliverModels( Guid.NewGuid(), nonce, id );
		DeliverModels( local, nonce, id, id );
		DeliverModels( local, nonce, "", second );
		DeliverModels( local, nonce, "invalid" );
		check( pages.Count == 0 && ModelReads.Last() == ("equipe",true,2,true,nonce), "disposed, wrong audience or malformed roots cannot settle a page" );
		DeliverModels( local, nonce, second, id );
		DeliverModels( local, nonce, id );
		fresh.Dispose();
		check( pages.Single().SequenceEqual( [second,id] ), "one private garage page in host order" );
		pages.Clear();
		check( !GarageActions.TryRequestLockedGarageChoices( 0,false,pages.Add,out _ )
			&& !GarageActions.TryRequestLockedGarageChoices( int.MaxValue,true,pages.Add,out _ )
			&& lockedReads.Count == 0, "invalid locked page never leaves the client" );
		check( GarageActions.TryRequestLockedGarageChoices( 1,true,pages.Add,out var lockedPage ), "locked choices requested" );
		var lockedToken = lockedReads.Single().Token;
		DeliverModels( local, nonce, id );
		DeliverModels( Guid.NewGuid(), lockedToken, id );
		DeliverModels( local, lockedToken, second, id );
		lockedPage.Dispose();
		check( lockedReads.Single() == (1,true,lockedToken) && lockedToken != Guid.Empty
			&& pages.Single().SequenceEqual( [second,id] ), "locked picker ignores retired model and foreign replies" );
		pages.Clear();
		foreach ( var issued in new[] { false, true } )
		{
			IDisposable NextPass()
			{
				var before = NextPassReads.Count;
				IDisposable request;
				var sent = issued
					? GarageActions.TryRequestNextIssuedPassChoice( true, pages.Add, out request )
					: GarageActions.TryRequestNextBorrowedPassChoice( false, pages.Add, out request );
				check( sent && request != null && NextPassReads.Count == before + 1
					&& NextPassReads.Last().Issued == issued && NextPassReads.Last().French == issued
					&& NextPassReads.Last().Request != Guid.Empty, "explicit next pass request preserves type and language" );
				return request;
			}
			void DeliverPass( Guid token, string value, string extra = "" )
			{
				if ( issued ) ReceiveGarageModelChoices( local, token, value, extra, "" );
				else ReceiveBorrowedPassChoices( local, token, value, extra, "" );
			}
			using ( NextPass() )
			{
				var token = NextPassReads.Last().Request;
				DeliverPass( token, id, second );
				DeliverPass( token, id, null );
				DeliverPass( token, "invalid" );
				if ( issued ) DeliverBorrowed( local, token, id );
				else DeliverModels( local, token, id );
				check( pages.Count == 0, "wrong pass channel, multiple IDs and malformed rows cannot settle a singleton" );
				DeliverPass( token, second );
				DeliverPass( token, id );
				check( pages.Single().Single() == second, "one exact pass reference or vehicle root arrives once" );
			}
			pages.Clear();
			using ( NextPass() ) DeliverPass( NextPassReads.Last().Request, "" );
			check( pages.Single().Count == 0, "no timed pass delivers an empty choice" );
			pages.Clear();
		}
		check( GarageActions.TryRequestGarageModelChoices( "cart", false, 1, false, pages.Add, out var pendingGarage ),
			"begin a private read before assignment turnover" );
		var staleGarage = ModelReads.Last().Request;
		check( ReportActions.TryRequestOwnReportChoices( 1, false, pages.Add, out var prior ), "request own open receipts" );
		var priorRequest = ownChoiceReads.Last().Request;
		prior.Dispose();
		check( ReportActions.TryRequestOwnReportChoices( 2, true, pages.Add, out var latest ), "switch receipt page" );
		var current = ownChoiceReads.Last().Request;
		AssignmentChanged( local );
		DeliverModels( local, staleGarage, id );
		pendingGarage.Dispose();
		check( pages.Count == 0, "garage revision retires pending model results independently of private receipts" );
		privateReplies?.ForceDestroy();
		DeliverOwnChoices( local, priorRequest, id );
		DeliverOwnChoices( Guid.NewGuid(), current, id );
		DeliverOwnChoices( local, current, second );
		DeliverOwnChoices( local, current, id );
		latest.Dispose();
		check( ownChoiceReads.Last() == (2,true,current) && pages.Single().Single() == second,
			"only the fresh open receipt page reaches the requesting player" );
		var byState = new List<IReadOnlyList<string>>();
		check( !ReportActions.TryRequestOwnClaimStateChoices( 0, true, false, byState.Add, out _ )
			&& ownStateReads.Count == 0, "explicit claim-state route retains its page guard" );
		check( ReportActions.TryRequestOwnClaimedChoices( 1, false, byState.Add, out var assigned ),
			"request own claimed receipts" );
		check( ReportActions.TryRequestOwnWaitingChoices( 2, true, byState.Add, out var waiting ),
			"replace claimed receipts with waiting page two" );
		assigned.Dispose();
		var earlierState = ownStateReads.First().Request;
		var latestState = ownStateReads.Last().Request;
		DeliverOwnChoices( local, earlierState, id );
		DeliverOwnChoices( Guid.NewGuid(), latestState, id );
		DeliverOwnChoices( local, latestState, "" );
		waiting.Dispose();
		check( ownStateReads.Count == 2 && ownStateReads.First() == (1,true,false,earlierState)
			&& ownStateReads.Last() == (2,false,true,latestState) && earlierState != latestState
			&& byState.Single().Count == 0, "only the fresh own waiting page accepts an empty reply" );
		check( ReportActions.TryRequestOwnReportChoices( 1, false, pages.Add, out var blurred ), "request receipts before focus loss" );
		using ( blurred )
		{
			var interrupted = ownChoiceReads.Last().Request;
			Application.IsFocused = false;
			try { DeliverOwnChoices( local, interrupted, id ); }
			finally { Application.IsFocused = true; }
			DeliverOwnChoices( local, interrupted, id );
			check( pages.Single().Single() == second, "focus loss retires a matching receipt reply even after focus returns" );
		}
	}

	private readonly List<(int Maximum,int Page,Guid Token)> lowChoiceReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestLowStackChoices( int maximum, int page, Guid request, bool capture = true ) =>
		lowChoiceReads.Add( (maximum,page,request) );

	private readonly List<(string Draft,Guid Token)> nameDraftReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestNameDraft( string draft, Guid request, bool capture = true ) => nameDraftReads.Add( (draft,request) );

	internal readonly List<Guid> ClearReviewReads = [];
	internal Guid SnapshotNonce => characterSnapshotRequest;
	internal void DeliverSnapshot( Guid request, string name ) =>
		ReceiveCharacterSnapshot( Connection.Local.Id, request, name, "drn.citizen", 0 );
	internal readonly List<(string Expected,Guid Token)> displayedClearReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestDisplayedNameClearReview( string expected, Guid request, bool capture = true ) =>
		displayedClearReads.Add( (expected,request) );
	internal readonly List<(Guid Version,bool French)> ClearConfirmations = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestNameClearReview( Guid request, bool capture = true ) => ClearReviewReads.Add( request );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestNameClearConfirmation( Guid version, bool french, bool capture = true ) => ClearConfirmations.Add( (version,french) );
	internal void DeliverClearReview( Guid token, Guid version ) => ReceiveNameClearReview( Connection.Local.Id, token, version );

	private readonly List<Guid> preferenceReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestIdentifyPreference( Guid request, bool capture = true ) => preferenceReads.Add( request );

	private readonly List<(string Term,int Maximum,int Page,bool French,Guid Token)> listingReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestVehicleListingChoicePage( string term,int maximum,int page,bool french,Guid request,bool capture = true ) =>
		listingReads.Add( (term,maximum,page,french,request) );

	internal readonly List<(string First,string Second,Guid Request)> PriceComparisons = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestVehiclePricePair(string first,string second,Guid request,bool capture = true) =>
		PriceComparisons.Add((first,second,request));
	internal void DeliverPrices(Guid recipient,Guid request,int first,int second) =>
		ReceiveVehiclePricePair(recipient,request,first,second);

	private readonly List<(string Model,bool French)> activeModelReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestNearestActiveModel(string model,bool french,bool capture = true) =>
		activeModelReads.Add((model,french));
	private readonly List<(string First,string Second,Guid Request)> walletReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestVehicleAffordabilityPair(string first,string second,Guid request,bool capture = true) =>
		walletReads.Add((first,second,request));
	private readonly List<(string First,string Second,Guid Request)> comparisonReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestVehicleComparison(string first,string second,Guid request,bool capture = true) =>
		comparisonReads.Add((first,second,request));
	private readonly List<(string Term,int Maximum,bool French,Guid Token)> roomiestReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestRoomiestVehicle(string term,int maximum,bool french,Guid request,bool capture = true) =>
		roomiestReads.Add((term,maximum,french,request));

	private void CheckListingChoices( Action<bool,string> check )
	{
		var pages = new List<IReadOnlyList<string>>();
		var local = Connection.Local.Id;
		check(!VehicleActions.TryRequestNearestActiveModel(null,false)
			&& !VehicleActions.TryRequestNearestActiveModel("Fleet.Alpha",true)
			&& VehicleActions.TryRequestNearestActiveModel("fleet.alpha",true)
			&& activeModelReads.Single() == ("fleet.alpha",true),"one private exact active model request with the selected language");
		var matches = new List<(string,int,int)>();
		void Match(string id,int price,int seats) => matches.Add((id,price,seats));
		check(!VehicleActions.TryRequestRoomiestVehicle("",-2,false,Match,out _),"invalid budget stays local");
		check(VehicleActions.TryRequestRoomiestVehicle("Shuttle",9,true,Match,out var bestRide),
			"explicit roomiest search dispatches");
		var ride = roomiestReads.Single();
		ReceiveRoomiestVehicle(local,Guid.NewGuid(),"party.car9",9,3);
		ReceiveRoomiestVehicle(local,ride.Token,"party.car9",9,3);
		ReceiveRoomiestVehicle(local,ride.Token,"party.car3",3,2);
		check(ride == ("Shuttle",9,true,ride.Token) && matches.Single() == ("party.car9",9,3),
			"only the correlated roomiest vehicle at the inclusive ceiling arrives once");
		bestRide.Dispose();
		var comparisons = new List<(int,int,int,int)>();
		void Compared(int left,int leftSeats,int right,int rightSeats) => comparisons.Add((left,leftSeats,right,rightSeats));
		check(!VehicleActions.TryRequestComparison("party.car2","party.car2",Compared,out _),
			"comparison refuses duplicate model IDs");
		check(VehicleActions.TryRequestComparison("party.car2","party.car1",Compared,out var comparisonHandle),
			"distinct models share one comparison request");
		var comparisonToken = comparisonReads.Single().Request;
		ReceiveVehicleComparison(local,Guid.NewGuid(),2,0,1,-1);
		ReceiveVehicleComparison(local,comparisonToken,2,0,-1,2);
		ReceiveVehicleComparison(local,comparisonToken,2,0,1,-1);
		ReceiveVehicleComparison(local,comparisonToken,1,-1,2,0);
		check(comparisonToken != Guid.Empty && comparisonReads.Single() == ("party.car2","party.car1",comparisonToken)
			&& comparisons.Single() == (2,0,1,-1),"one ordered price and seat result separates driver-only and unknown layouts");
		comparisonHandle.Dispose();
		var walletRows = new List<(int,int,int,int)>();
		void QuotedPair(int price,int gap,int other,int otherGap) => walletRows.Add((price,gap,other,otherGap));
		check(VehicleActions.TryRequestAffordabilityPair("fleet.a","fleet.b",QuotedPair,out var firstWallet),
			"request both model shortfalls");
		check(VehicleActions.TryRequestAffordabilityPair("fleet.b","fleet.a",QuotedPair,out var lastWallet),
			"reverse the exact models before delivery");
		var walletRequest = walletReads.Last().Request;
		firstWallet.Dispose();
		ReceiveVehicleAffordabilityPair(local,walletReads.First().Request,400,0,600,100);
		ReceiveVehicleAffordabilityPair(local,walletRequest,600,601,400,0);
		ReceiveVehicleAffordabilityPair(local,walletRequest,600,100,400,0);
		ReceiveVehicleAffordabilityPair(local,walletRequest,-1,-1,400,0);
		lastWallet.Dispose();
		check(walletReads.Count == 2 && walletReads.Last() == ("fleet.b","fleet.a",walletRequest)
			&& walletRows.Single() == (600,100,400,0),"one ordered current affordability callback");
		check( !VehicleActions.TryRequestListingChoices( "", -2, 1, false, pages.Add, out _ )
			&& !VehicleActions.TryRequestListingChoices( "", -1, 10000, false, pages.Add, out _ )
			&& listingReads.Count == 0, "invalid vehicle choice filters stay local" );
		check( VehicleActions.TryRequestListingChoices( "", -1, 1, false, pages.Add, out var old ), "unfiltered model choices" );
		var prior = listingReads.Single().Token;
		old.Dispose();
		check( VehicleActions.TryRequestListingChoices( "ecole", 12500, 2, true, pages.Add, out var current ), "filtered model choices" );
		var token = listingReads.Last().Token;
		check( listingReads.Count == 2 && listingReads.First() == ("",-1,1,false,prior)
			&& listingReads.Last() == ("ecole",12500,2,true,token) && prior != token, "exact language, budget and page" );
		ReceiveVehicleListingChoices( local, prior, "fleet.old", "", "" );
		ReceiveVehicleListingChoices( Guid.NewGuid(), token, "fleet.other", "", "" );
		ReceiveVehicleListingChoices( local, token, "fleet.b", "fleet.c", "fleet.a" );
		ReceiveVehicleListingChoices( local, token, "fleet.old", "", "" );
		current.Dispose();
		check( pages.Single().SequenceEqual( new[] { "fleet.b","fleet.c","fleet.a" } ), "current listing order once" );
		var prices = new List<(int,int)>();
		var language = Game.Language;
		void Compare(int page,out IDisposable listing,out IDisposable pair)
		{
			check(VehicleActions.TryRequestListingChoices("",-1,page,false,pages.Add,out listing),"concurrent listing request");
			check(VehicleActions.TryRequestPricePair("fleet.a","fleet.b",(a,b) => prices.Add((a,b)),out pair),"concurrent price request");
		}
		void Deliver(int index)
		{
			ReceiveVehicleListingChoices(local,listingReads[^index].Token,"fleet.new","","");
			DeliverPrices(local,PriceComparisons[^index].Request,11,22);
		}
		foreach (var blur in new[] { true,false })
		{
			Compare(1,out var oldPage,out var oldPair);
			Compare(2,out var newPage,out var newPair);
			try
			{
				var count = (pages.Count,prices.Count);
				if (blur) Application.IsFocused = false;
				else Game.Language = new(new()) { SelectedCode = language?.SelectedCode == "fr" ? "en" : "fr" };
				Deliver(2);
				Application.IsFocused = true;
				Game.Language = language;
				Deliver(2);
				check(count == (pages.Count,prices.Count),"matching interrupted vehicle replies cannot revive");
				Deliver(1);
				Deliver(1);
				check(pages.Count == count.Item1+1 && pages.Last().Single() == "fleet.new"
					&& prices.Count == count.Item2+1 && prices.Last() == (11,22),"unrelated pending vehicle requests survive once");
			}
			finally
			{
				Application.IsFocused = true;
				Game.Language = language;
				oldPage.Dispose(); oldPair.Dispose(); newPage.Dispose(); newPair.Dispose();
			}
		}
	}

    internal readonly List<(bool Smallest,int Page,Guid Request)> DirectoryReads = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestSmallestStackChoices(int page,Guid request,bool capture = true) => DirectoryReads.Add((true,page,request));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestUnprotectedChoices(int page,Guid request,bool capture = true) => DirectoryReads.Add((false,page,request));
    internal void DeliverDirectory(Guid recipient,Guid request,bool smallest)
    {
        if (smallest) ReceiveSmallestStackChoices(recipient,request,"archive.sample","","","");
        else ReceiveUnprotectedChoices(recipient,request,"archive.sample","","","");
    }

	private readonly List<(int Page,Guid Token)> reclaimReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReclaimableChoices( int page,Guid request,bool capture = true ) => reclaimReads.Add( (page,request) );

	private void CheckReclaimablePages( Action<bool,string> check )
	{
		var local = Connection.Local.Id;
		var pages = new List<IReadOnlyList<string>>();
		Guid Begin( int page,out IDisposable handle )
		{
			check( InventoryActions.TryRequestReclaimableChoices( page,pages.Add,out handle )
				&& reclaimReads.Last().Page == page, "explicit reclaimable page" );
			return reclaimReads.Last().Token;
		}
		var prior = Begin( 1,out var old );
		var nonce = Begin( 2,out var current );
		ReceiveReclaimableChoices( local,prior,"archive.old","","","" );
		ReceiveReclaimableChoices( Guid.NewGuid(),nonce,"archive.foreign","","","" );
		ReceiveReclaimableChoices( local,nonce,"archive.c","","","" );
		old.Dispose();
		current.Dispose();
		var empty = Begin( 3,out var last );
		ReceiveReclaimableChoices( local,empty,"","","","" );
		last.Dispose();
		var gap = Begin( 1,out var malformed );
		ReceiveReclaimableChoices( local,gap,"archive.a","","archive.b","" );
		malformed.Dispose();
		check( pages.Count == 2 && pages[0].Single() == "archive.c" && pages[1].Count == 0,
			"reclaimable pages trim empty tails, preserve empty pages and reject interior gaps" );
	}

	private readonly List<Guid> discardLimitReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestDiscardLimit( Guid request,bool capture = true ) => discardLimitReads.Add( request );

	private void CheckCleanupPreview( Action<bool,string> check )
	{
		var id = Connection.Local.Id;
		var rows = new List<(Guid,int)>();
		var kept = CleanupKept.Count;
		var sent = CleanupConfirmed.Count;
		Guid Begin( out IDisposable handle )
		{
			var before = CleanupReads.Count;
			check( InventoryActions.TryRequestDepletedRemoval( (token,count) => rows.Add((token,count)),out handle )
				&& CleanupReads.Count == before+1,"one explicit cleanup review request" );
			return CleanupReads.Last();
		}
		var stale = Begin( out var disposed );
		disposed.Dispose();
		var changed = Begin( out var localized );
		var language = Game.Language;
		try
		{
			Game.Language = new( new() ) { SelectedCode = language?.SelectedCode == "fr" ? "en" : "fr" };
			ReceiveDepletedRemoval( id,changed,Guid.NewGuid(),1 );
		}
		finally { Game.Language = language; }
		ReceiveDepletedRemoval( id,changed,Guid.NewGuid(),1 );
		localized.Dispose();
		var empty = Begin( out var noLocks );
		ReceiveDepletedRemoval( id,empty,Guid.Empty,0 );
		noLocks.Dispose();
		var current = Begin( out var fresh );
		var token = Guid.NewGuid();
		ReceiveDepletedRemoval( id,stale,token,1 );
		ReceiveDepletedRemoval( Guid.NewGuid(),current,token,1 );
		ReceiveDepletedRemoval( id,current,token,65 );
		ReceiveDepletedRemoval( id,current,token,64 );
		ReceiveDepletedRemoval( id,current,token,2 );
		fresh.Dispose();
		check( rows.SequenceEqual( new[] { (Guid.Empty,0),(token,64) } )
			&& !InventoryActions.TryConfirmDepletedRemoval( Guid.Empty,true )
			&& !InventoryActions.TryAbandonDepletedRemoval( Guid.Empty )
			&& InventoryActions.TryAbandonDepletedRemoval( token ) && CleanupKept.Skip( kept ).Single() == token
			&& CleanupConfirmed.Count == sent,"scoped depleted preview accepts empty and maximum counts and Keep never removes locks" );
	}

	private void CheckDiscardLimit( Action<bool,string> check )
	{
		var id = Connection.Local.Id;
		var limits = new List<int>();
		Guid Read( out IDisposable handle )
		{
			check( InventoryActions.TryRequestDiscardLimit( limits.Add,out handle ), "request private discard limit" );
			return discardLimitReads.Last();
		}
		var old = Read( out var cancelled );
		cancelled.Dispose();
		var token = Read( out var fresh );
		ReceiveDiscardLimit( id,old,1 );
		ReceiveDiscardLimit( Guid.NewGuid(),token,2 );
		ReceiveDiscardLimit( id,token,9 );
		ReceiveDiscardLimit( id,token,8 );
		ReceiveDiscardLimit( id,token,1 );
		fresh.Dispose();
		var stale = Read( out var localized );
		var language = Game.Language;
		try
		{
			Game.Language = new( new() ) { SelectedCode = language?.SelectedCode == "fr" ? "en" : "fr" };
			ReceiveDiscardLimit( id,stale,4 );
		}
		finally { Game.Language = language; }
		ReceiveDiscardLimit( id,stale,5 );
		localized.Dispose();
		var disabled = Read( out var current );
		ReceiveDiscardLimit( id,disabled,0 );
		current.Dispose();
		check( limits is [8,0], "discard limits reject disposed, stale locale, foreign, invalid and repeated responses" );
	}

	private readonly List<Guid> dismissalReads = [];
	private readonly List<(Guid Token,bool French)> dismissalConfirmations = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestInboxDismissalReview( Guid request,bool capture = true ) => dismissalReads.Add( request );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestInboxDismissalConfirmation( Guid token,bool french,bool capture = true ) =>
		dismissalConfirmations.Add( (token,french) );

	private readonly List<Guid> outgoingReads = [];
	private readonly List<(Guid,bool)> outgoingConfirms = [];
	private readonly List<(Guid,bool)> keptReviews = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestOutgoingReviewPreview( Guid request,bool capture = true ) => outgoingReads.Add( request );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestOutgoingReviewConfirmation( Guid token,bool french,bool capture = true ) => outgoingConfirms.Add( (token,french) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestAbandonReviewPreview( Guid token,bool outgoing,bool capture = true ) => keptReviews.Add( (token,outgoing) );

	private readonly List<Guid> releaseReads = [], releaseAbandons = [];
	private readonly List<(Guid,bool)> releaseConfirmations = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestClaimReleasePreview( Guid request,bool capture = true ) => releaseReads.Add( request );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestClaimReleaseAbandon( Guid token,bool capture = true ) => releaseAbandons.Add( token );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestClaimReleaseConfirmation( Guid token,bool french,bool capture = true ) =>
		releaseConfirmations.Add( (token,french) );

	private readonly List<(Guid Token,bool Outgoing,bool French,Guid Nonce)> batchConfirmations = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReviewBatchConfirmation(Guid token,bool outgoing,bool french,Guid request,bool capture = true) =>
		batchConfirmations.Add((token,outgoing,french,request));

	private void CheckReviewDismissal( Action<bool,string> check )
	{
		var local = Connection.Local.Id;
		var token = Guid.NewGuid();
		var rows = new List<(Guid,int)>();
		void Receive( Guid reviewToken,int count ) => rows.Add( (reviewToken,count) );
		check( ReportActions.TryRequestReviewDismissal( Receive,out var revoked ), "request private inbox count" );
		var stale = dismissalReads.Last();
		ReceiveStaffChoicesInvalidated( local );
		ReceiveReviewDismissal( local,stale,token,1 );
		revoked.Dispose();
		check( ReportActions.TryRequestReviewDismissal( Receive,out var current ), "fresh dismissal review" );
		var nonce = dismissalReads.Last();
		ReceiveReviewDismissal( Guid.NewGuid(),nonce,token,2 );
		ReceiveReviewDismissal( local,stale,token,2 );
		ReceiveReviewDismissal( local,nonce,Guid.Empty,1 );
		ReceiveReviewDismissal( local,nonce,token,0 );
		ReceiveReviewDismissal( local,nonce,token,3 );
		ReceiveReviewDismissal( local,nonce,token,4 );
		current.Dispose();
		check( nonce != stale && rows.Single() == (token,3) && dismissalConfirmations.Count == 0
			&& !ReportActions.TryConfirmReviewDismissal( Guid.Empty,false )
			&& ReportActions.TryConfirmReviewDismissal( token,true ) && dismissalConfirmations.Single() == (token,true),
			"only a fresh private count reaches the caller and confirmation requires a separate token action" );
		rows.Clear();
		check( ReportActions.TryRequestReviewCancellation( Receive,out var outgoing ), "request outgoing count" );
		var request = outgoingReads.Last();
		var key = Guid.NewGuid();
		ReceiveReviewDismissal( local,request,token,1 );
		ReceiveReviewCancellation( Guid.NewGuid(),request,token,1 );
		ReceiveReviewCancellation( local,nonce,token,1 );
		ReceiveReviewCancellation( local,request,key,2 );
		ReceiveReviewCancellation( local,request,key,3 );
		outgoing.Dispose();
		check( rows.Single() == (key,2) && outgoingConfirms.Count == 0 && keptReviews.Count == 0
			&& !ReportActions.TryConfirmReviewCancellation( Guid.Empty,true )
			&& ReportActions.TryConfirmReviewCancellation( key,false ) && outgoingConfirms.Single() == (key,false)
			&& ReportActions.TryAbandonReviewCancellation( key ) && ReportActions.TryAbandonReviewDismissal( token )
			&& keptReviews.SequenceEqual( new[] { (key,true), (token,false) } ),
			"outgoing counts ignore incoming replies and Keep routes each exact token independently" );
		rows.Clear();
		var batchReplies = new List<(Guid,int)>();
		void CaptureBatch(Guid requestId,int changed) => batchReplies.Add((requestId,changed));
		ReviewBatchResult += CaptureBatch;
		try
		{
			var incomingId = Guid.NewGuid();
			var outgoingId = Guid.NewGuid();
			ConfirmReviewDismissal(token,true,incomingId);
			ConfirmReviewCancellation(key,false,outgoingId);
			ReceiveReviewBatchResult(local,incomingId,1);
			ReceiveReviewBatchResult(Guid.NewGuid(),outgoingId,1);
			ReceiveReviewBatchResult(local,outgoingId,-2);
			ReceiveReviewBatchResult(local,outgoingId,0);
			ReceiveReviewBatchResult(local,outgoingId,1);
			check(batchConfirmations.SequenceEqual(new[] { (token,false,true,incomingId),(key,true,false,outgoingId) })
				&& batchReplies.Single() == (outgoingId,0),"switching direction retires late inbox success and consumes only the current count");
			var retiredBatch = Guid.NewGuid();
			ConfirmReviewDismissal(token,false,retiredBatch);
			ReceiveStaffChoicesInvalidated(local);
			ReceiveReviewBatchResult(local,retiredBatch,1);
			check(batchReplies.Count == 1,"staff reload retires pending dismissal results");
		}
		finally { ReviewBatchResult -= CaptureBatch; }
		check( ReportActions.TryRequestClaimRelease( Receive,out var retiredRelease ), "request staff release preview" );
		var oldRelease = releaseReads.Last();
		ReceiveStaffChoicesInvalidated( local );
		ReceiveClaimRelease( local,oldRelease,key,1 );
		retiredRelease.Dispose();
		check( ReportActions.TryRequestClaimRelease( Receive,out var release ), "request after staff reload" );
		var claimRequest = releaseReads.Last();
		var claimKey = Guid.NewGuid();
		ReceiveReviewCancellation( local,claimRequest,key,1 );
		ReceiveClaimRelease( Guid.NewGuid(),claimRequest,key,1 );
		ReceiveClaimRelease( local,oldRelease,key,1 );
		ReceiveClaimRelease( local,claimRequest,claimKey,2 );
		ReceiveClaimRelease( local,claimRequest,key,1 );
		release.Dispose();
		check( rows.Single() == (claimKey,2) && releaseConfirmations.Count == 0 && releaseAbandons.Count == 0
			&& !ReportActions.TryAbandonClaimRelease( Guid.Empty ) && ReportActions.TryAbandonClaimRelease( claimKey )
			&& releaseAbandons.Single() == claimKey && releaseConfirmations.Count == 0,
			"only fresh private claim previews reach the caller and Keep never confirms release" );
		check( ReportActions.TryRequestClaimRelease( Receive,out var retry ), "fresh release after Keep" );
		var retryKey = Guid.NewGuid();
		ReceiveClaimRelease( local,releaseReads.Last(),retryKey,1 );
		retry.Dispose();
		check( rows.Count == 2 && rows.Last() == (retryKey,1) && !ReportActions.TryConfirmClaimRelease( Guid.Empty,true )
			&& ReportActions.TryConfirmClaimRelease( retryKey,true ) && releaseConfirmations.Single() == (retryKey,true),
			"explicit release dispatches only the newly reviewed token and language" );
	}

	private readonly List<Guid> incomingModeReads = [];
	private readonly List<bool> timedPassCalls = [];
	private readonly List<bool> shortPassCalls = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestShortIncomingGaragePasses( bool french,bool capture = true ) => shortPassCalls.Add( french );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestIncomingPassSnapshot( Guid request,bool capture = true ) => incomingModeReads.Add( request );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestTimedIncomingGaragePasses( bool french,bool capture = true ) => timedPassCalls.Add( french );

	private void CheckIncomingMode( Action<bool,string> check )
	{
		var local = Connection.Local.Id;
		var modes = new List<string>();
		check( GarageActions.TryRequestIncomingPassChoice( modes.Add,out var old ), "request incoming pass mode" );
		var oldToken = incomingModeReads.Last();
		old.Dispose();
		GarageActions.AcceptTimedPasses( true );
		check( GarageActions.TryRequestIncomingPassChoice( modes.Add,out var fresh ), "read after explicit timed preference" );
		var token = incomingModeReads.Last();
		ReceiveIncomingPassChoice( local,oldToken,"all" );
		ReceiveIncomingPassChoice( Guid.NewGuid(),token,"none" );
		ReceiveIncomingPassChoice( local,token,"Timed" );
		ReceiveIncomingPassChoice( local,token,"timed" );
		ReceiveIncomingPassChoice( local,token,"all" );
		fresh.Dispose();
		check( oldToken != token && token != Guid.Empty && modes.Single() == "timed" && timedPassCalls is [true],
			"mode read ignores disposed, foreign, invalid and repeated replies" );
		GarageActions.AcceptShortPasses( false );
		check( GarageActions.TryRequestIncomingPassChoice( modes.Add,out var brief ), "read short preference" );
		ReceiveIncomingPassChoice( local,incomingModeReads.Last(),"short" );
		brief.Dispose();
		check( modes is ["timed","short"] && shortPassCalls is [false] && timedPassCalls is [true],
			"two-minute choice uses its own setter and exact response" );
	}

	private readonly List<(bool Change,bool Enabled,bool French)> incomingCalls = [];
	private readonly List<(int Page,bool French,Guid Token)> lockedReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestLockedGarageChoicePage( int page,bool french,Guid request,bool capture = true ) =>
		lockedReads.Add( (page,french,request) );

	private readonly List<(string Channel,bool French)> staffAlertCalls = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestStopStaffAlerts( bool french,bool capture = true ) => staffAlertCalls.Add( ("both",french) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestStaffQueueAlerts( bool enabled,bool french,bool capture = true ) => staffAlertCalls.Add( ("queue",french) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestClaimAnswerAlerts( bool enabled,bool french,bool capture = true ) => staffAlertCalls.Add( ("answer",french) );
	internal readonly List<Guid> PauseReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReviewPause(Guid request,bool capture = true) => PauseReads.Add(request);
	internal void DeliverPause(Guid recipient,Guid request,int seconds) => ReceiveReviewPause(recipient,request,seconds);
	private readonly List<(int Minutes,bool French)> reviewBreakCalls = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestFiveMinuteReviewBreak( bool french,bool capture = true ) => reviewBreakCalls.Add( (5,french) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestFifteenMinuteReviewBreak( bool french,bool capture = true ) => reviewBreakCalls.Add( (15,french) );
	internal readonly List<(bool? Available,bool French)> reviewAvailabilityCalls = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReviewAvailability( bool available,bool french,bool capture = true ) =>
		reviewAvailabilityCalls.Add( (available,french) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReviewAvailabilityStatus( bool french,bool capture = true ) =>
		reviewAvailabilityCalls.Add( (null,french) );
	private readonly List<bool> resolutionStatusReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReportResolutionAlertStatus( bool french,bool capture = true ) => resolutionStatusReads.Add( french );
	private readonly List<bool> answerStatusReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestIncomingGaragePasses( bool change,bool enabled,bool french,bool capture = true ) =>
		incomingCalls.Add( (change,enabled,french) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestClaimAnswerAlertStatus( bool french,bool capture = true ) => answerStatusReads.Add( french );

	private void CheckIdentifyPreferences( Action<bool,string> check )
	{
		var local = Connection.Local.Id;
		var before = Requests.Count;
		var seen = new List<(string,bool,int)>();
		foreach ( var expected in new[] { ("default",true,160), ("hide",true,1), ("show",false,320), ("unavailable",false,0) } )
		{
			var offset = preferenceReads.Count;
			check( SocialActions.TryRequestIdentifyPreference( (mode,hidden,range) => seen.Add( (mode,hidden,range) ), out var read ),
				"explicit identify preference read" );
			var token = preferenceReads.Skip( offset ).Single();
			ReceiveIdentifyPreference( Guid.NewGuid(), token, "default", false, 160 );
			ReceiveIdentifyPreference( local, Guid.NewGuid(), "default", false, 160 );
			ReceiveIdentifyPreference( local, token, "hide", false, 160 );
			ReceiveIdentifyPreference( local, token, "show", true, 160 );
			ReceiveIdentifyPreference( local, token, "unavailable", false, 1 );
			ReceiveIdentifyPreference( local, token, "default", true, 321 );
			ReceiveIdentifyPreference( local, token, expected.Item1, expected.Item2, expected.Item3 );
			ReceiveIdentifyPreference( local, token, "default", false, 160 );
			read.Dispose();
			check( token != Guid.Empty && seen.Single() == expected && Requests.Count == before,
				"one exact local preference response without changing visibility" );
			seen.Clear();
		}
	}

	private Guid asideWindowNonce;
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestAsideWindow( Guid request, bool capture = true ) => asideWindowNonce = request;

	private void CheckPersonalSnapshots( Action<bool,string> check )
	{
		var local = Connection.Local;
		var windows = new List<int>();
		check( SocialActions.TryRequestAsideWindow( windows.Add, out var closed ), "bind aside window" );
		var expired = asideWindowNonce;
		closed.Dispose();
		foreach ( var seconds in new[] { -2,-1,0,60 } )
		{
			check( SocialActions.TryRequestAsideWindow( windows.Add, out var active ), "fresh aside window" );
			ReceiveAsideWindow( local.Id, expired, 5 );
			ReceiveAsideWindow( Guid.NewGuid(), asideWindowNonce, 10 );
			ReceiveAsideWindow( local.Id, asideWindowNonce, seconds );
			ReceiveAsideWindow( local.Id, asideWindowNonce, 20 );
			active.Dispose();
		}
		check( windows.SequenceEqual( new[] { -2,-1,0,60 } ), "one private reply per aside window visit" );
		var cards = new List<(string,string,int)>();
		void Capture( string name, string job, int tint ) => cards.Add( (name,job,tint) );
		check( SocialActions.TryRequestCharacterSnapshot( Capture, out var old ), "bind character snapshot" );
		var previous = characterSnapshotRequest;
		check( SocialActions.TryRequestCharacterSnapshot( Capture, out var fresh ), "replace character snapshot" );
		old.Dispose();
		var current = characterSnapshotRequest;
		ReceiveCharacterSnapshot( local.Id, previous, "", "", -1 );
		ReceiveCharacterSnapshot( Guid.NewGuid(), current, "", "", -1 );
		ReceiveCharacterSnapshot( local.Id, current, "Ada Reed", "drn.citizen", 6 );
		ReceiveCharacterSnapshot( local.Id, current, "", "", -1 );
		fresh.Dispose();
		check( cards.Single() == ("Ada Reed","drn.citizen",6), "exact character snapshot once after replacement" );
		check( SocialActions.TryRequestCharacterSnapshot( Capture, out var retired ), "bind closing character visit" );
		retired.Dispose();
		ReceiveCharacterSnapshot( local.Id, characterSnapshotRequest, "", "", -1 );
		check( cards.Count == 1, "closed visit drops a delayed character reply" );
		var versions = new List<Guid>();
		check( SocialActions.TryRequestNameClearReview( versions.Add, out var legacyReview ), "legacy name review remains available" );
		DeliverClearReview( ClearReviewReads.Last(), Guid.Empty );
		legacyReview.Dispose();
		check( versions.Single() == Guid.Empty, "legacy unavailable result is private" );
		versions.Clear();
		var confirmationCount = ClearConfirmations.Count;
		check( !SocialActions.TryRequestDisplayedNameClearReview( " ", versions.Add, out _ )
			&& displayedClearReads.Count == 0, "blank card cannot open a clear review" );
		check( SocialActions.TryRequestDisplayedNameClearReview( "Ada Reed", versions.Add, out var firstCard ), "review current card" );
		var staleCard = displayedClearReads.Single();
		firstCard.Dispose();
		check( SocialActions.TryRequestDisplayedNameClearReview( "Léa Roy", versions.Add, out var nextCard ), "review edited name" );
		var newCard = displayedClearReads.Last();
		var opaque = Guid.NewGuid();
		DeliverClearReview( staleCard.Token, Guid.NewGuid() );
		ReceiveNameClearReview( Guid.NewGuid(), newCard.Token, Guid.NewGuid() );
		DeliverClearReview( newCard.Token, opaque );
		DeliverClearReview( newCard.Token, Guid.NewGuid() );
		nextCard.Dispose();
		check( staleCard.Expected == "Ada Reed" && newCard.Expected == "Léa Roy" && newCard.Token != staleCard.Token
			&& versions.Single() == opaque && ClearConfirmations.Count == confirmationCount,
			"only the latest literal name review delivers a version and no review clears automatically" );
	}

	private void CheckNameDrafts( Action<bool,string> check )
	{
		var local = Connection.Local.Id;
		var changes = NameChanges.Count;
		var results = new List<(string Status,int Wait)>();
		void Reply( string status, int wait ) => results.Add( (status,wait) );
		check( !SocialActions.TryRequestNameDraft( "Ana3", Reply, out _ ) && nameDraftReads.Count == 0, "invalid name stays local" );
		check( SocialActions.TryRequestNameDraft( "Ana", Reply, out var old ), "first name read" );
		old.Dispose();
		check( SocialActions.TryRequestNameDraft( "Éloïse Roy", Reply, out var current ), "edited name read" );
		var token = nameDraftReads.Last().Token;
		check( nameDraftReads.Select( row => row.Draft ).SequenceEqual( new[] { "Ana", "Éloïse Roy" } )
			&& token != Guid.Empty && token != nameDraftReads.First().Token, "exact draft and fresh nonce" );
		ReceiveNameDraft( local, nameDraftReads.First().Token, "available", 0 );
		ReceiveNameDraft( Guid.NewGuid(), token, "available", 0 );
		ReceiveNameDraft( local, token, "reserved", 0 );
		ReceiveNameDraft( local, token, "available", -1 );
		ReceiveNameDraft( local, token, "taken", 9 );
		ReceiveNameDraft( local, token, "available", 0 );
		current.Dispose();
		check( results.Single() == ("taken",9) && NameChanges.Count == changes, "only current draft status, no submit" );
	}

	private readonly List<(string Tag,int Page,Guid Token)> taggedReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestTaggedStackChoices( string tag, int page, Guid request, bool capture = true ) =>
		taggedReads.Add( (tag,page,request) );

	private void CheckTaggedChoices( Action<bool,string> check )
	{
		var local = Connection.Local.Id;
		var pages = new List<IReadOnlyList<string>>();
		Guid Begin( string tag, int page, out IDisposable handle )
		{
			var prior = taggedReads.Count;
			check( InventoryActions.TryRequestTaggedStackChoices( tag, page, pages.Add, out handle ) && handle != null,
				"bind a held tag page" );
			var sent = taggedReads.Skip( prior ).Single();
			check( sent == (tag,page,sent.Token) && sent.Token != Guid.Empty, "one exact tag request" );
			return sent.Token;
		}
		check( !InventoryActions.TryRequestTaggedStackChoices( "Bad", 1, pages.Add, out _ )
			&& !InventoryActions.TryRequestTaggedStackChoices( "set", 10000, pages.Add, out _ )
			&& taggedReads.Count == 0, "invalid tag or page stays local" );
		var old = Begin( "set", 1, out var retired );
		retired.Dispose();
		var fresh = Begin( "item1-kit", 2, out var active );
		ReceiveTaggedStackChoices( local, old, "archive.old", "", "", "" );
		ReceiveTaggedStackChoices( Guid.NewGuid(), fresh, "archive.other", "", "", "" );
		ReceiveTaggedStackChoices( local, fresh, "archive.item1", "archive.item3", "", "" );
		ReceiveTaggedStackChoices( local, fresh, "archive.other", "", "", "" );
		active.Dispose();
		check( pages.Single().SequenceEqual( new[] { "archive.item1", "archive.item3" } ),
			"only the current recipient and tag visit receive one compact page" );
		var tail = Begin( "set", 9999, out var last );
		ReceiveTaggedStackChoices( local, tail, "", "", "", "" );
		last.Dispose();
		check( pages.Count == 2 && pages.Last().Count == 0, "empty held tag page completes once" );
		var plans = new List<(Guid,int,int)>();
		void RecordPlan(Guid token,int count,int free) => plans.Add((token,count,free));
		check(InventoryActions.TryRequestHeldProtectionReview(RecordPlan,out var all),"SDK all-held preview");
		var previous = LockReads.Last();
		check(InventoryActions.TryRequestTaggedProtectionReview("set",RecordPlan,out var tagged),"SDK replaces with exact tag");
		var latest = LockReads.Last();
		DeliverLockReview(local,previous.Nonce,Guid.NewGuid(),1,1);
		DeliverLockReview(local,latest.Nonce,Guid.Empty,2,1);
		DeliverLockReview(local,latest.Nonce,Guid.NewGuid(),1,1);
		all.Dispose();
		tagged.Dispose();
		check(previous.Tag == null && latest.Tag == "set" && plans.Single() == (Guid.Empty,2,1),
			"SDK current tag overflow completes once without a confirmable token");
		var removals = new List<(Guid,int)>();
		void Removed(Guid token,int count) => removals.Add((token,count));
		check(!InventoryActions.TryRequestTaggedUnlockReview("Bad",Removed,out _)
			&& !InventoryActions.TryConfirmTaggedUnlock(Guid.Empty,false)
			&& !InventoryActions.TryAbandonTaggedUnlock(Guid.Empty),"invalid unlock requests stay local");
		check(InventoryActions.TryRequestHeldProtectionReview(RecordPlan,out var priorPlan),"open prior protection review");
		var priorNonce = LockReads.Last().Nonce;
		check(InventoryActions.TryRequestTaggedUnlockReview("set",Removed,out var removal),"review personal lock removal");
		var query = UnlockReads.Last();
		var key = Guid.NewGuid();
		DeliverLockReview(local,priorNonce,key,1,1);
		DeliverUnlock(Guid.NewGuid(),query.Nonce,key,1);
		DeliverUnlock(local,query.Nonce,key,0);
		DeliverUnlock(local,query.Nonce,key,2);
		DeliverUnlock(local,query.Nonce,key,1);
		priorPlan.Dispose();
		removal.Dispose();
		check(query.Tag == "set" && plans.Count == 1 && removals.Single() == (key,2),
			"SDK unlock supersedes protection and accepts one correctly addressed count");
		var priorCommits = UnlockCommits.Count;
		check(!InventoryActions.TryRequestHighStockUnlockReview(0,Removed,out _)
			&& !InventoryActions.TryRequestHighStockUnlockReview(10000,Removed,out _)
			&& InventoryActions.TryRequestHighStockUnlockReview(8,Removed,out _),"high unlock sends only a valid minimum");
		var highRead = highUnlockReads.Single();
		var highKey = Guid.NewGuid();
		DeliverUnlock(local,highRead.Request,highKey,2);
		check(highRead.Minimum == 8 && highRead.Request != Guid.Empty && removals.Skip(1).Single() == (highKey,2)
			&& UnlockCommits.Count == priorCommits,"high unlock returns a review without confirmation");
	}

	private readonly List<(string Term,int Page,bool French,Guid Request)> labelChoiceReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestInventoryLabelChoices(string term,int page,bool french,Guid request,bool capture = true) =>
		labelChoiceReads.Add((term,page,french,request));

	internal void DeliverFilteredTotals(Guid request,int stacks,long units) =>
		ReceiveStackRangeTotals(Connection.Local.Id,request,stacks,units);
	internal readonly List<(int Min,int Max,Guid Token)> rangeTotalQueries = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestStackRangeTotals(int minimum,int maximum,Guid request,bool capture = true)
	{
		rangeTotalQueries.Add((minimum,maximum,request));
		var send = nextRangeSend;
		nextRangeSend = null;
		send?.Invoke(request);
	}
	private Action<Guid> nextRangeSend;

	private void CheckRangeReplacement(Action<bool,string> check)
	{
		var local = Connection.Local.Id;
		var values = new List<long>();
		IDisposable handle = null;
		void Record(int count,long units) => values.Add(units);
		nextRangeSend = _ => throw new InvalidOperationException("simulated range dispatch failure");
		check(!InventoryActions.TryRequestStackRangeTotals(2,5,Record,out handle) && handle == null
			&& nextRangeSend == null,"failed dispatch clears its own range observer");
		StackRangeTotalsReply?.Invoke(rangeTotalQueries.Last().Token,2,6);
		check(values.Count == 0,"failed observer was detached");

		foreach (var cancel in new[] { false,true })
		{
			values.Clear();
			var offset = rangeTotalQueries.Count;
			IDisposable replacement = null;
			nextRangeSend = token =>
			{
				ReceiveStackRangeTotals(local,token,2,7);
				throw new InvalidOperationException("dispatch failed after synchronous range reply");
			};
			var sent = InventoryActions.TryRequestStackRangeTotals(2,5,(count,units) =>
			{
				Record(count,units);
				if (InventoryActions.TryRequestStackRangeTotals(2,5,Record,out handle)) replacement = handle;
			},out handle);
			check(!sent && values.SequenceEqual(new long[] { 7 }) && rangeTotalQueries.Count == offset + 2
				&& replacement != null && ReferenceEquals(handle,replacement),
				"outer failure preserves the synchronous replacement in the same out variable");
			var current = rangeTotalQueries.Last().Token;
			StackRangeTotalsReply?.Invoke(rangeTotalQueries[offset].Token,2,6);
			check(values.Count == 1,"unrelated nonce cannot complete the replacement");
			if (cancel) handle.Dispose();
			ReceiveStackRangeTotals(local,current,2,8);
			handle.Dispose();
			check(cancel ? values.Count == 1 : values.SequenceEqual(new long[] { 7,8 }),
				"replacement remains independently disposable or completes once");
		}
	}

	private void CheckRangeTotalFocus(Action<bool,string> check)
	{
		var local = Connection.Local.Id;
		var totals = new List<(int,long)>();
		Guid Begin(out IDisposable handle)
		{
			var offset = rangeTotalQueries.Count;
			check(InventoryActions.TryRequestStackRangeTotals(2,5,(count,units) => totals.Add((count,units)),out handle)
				&& handle != null,"focused range total dispatch");
			var query = rangeTotalQueries.Skip(offset).Single();
			check(query.Min == 2 && query.Max == 5 && query.Token != Guid.Empty,"exact range total request");
			return query.Token;
		}
		var stale = Begin(out var first);
		Application.IsFocused = false;
		try { ReceiveStackRangeTotals(local,stale,2,7); }
		finally { Application.IsFocused = true; }
		ReceiveStackRangeTotals(local,stale,2,7);
		first.Dispose();
		check(totals.Count == 0,"focus loss retires a valid range total through refocus");
		var fresh = Begin(out var second);
		ReceiveStackRangeTotals(local,fresh,2,7);
		second.Dispose();
		check(fresh != stale && totals.Single() == (2,7L),"deliberate fresh range read succeeds after focus returns");
	}

	private void CheckLowChoices( Action<bool,string> check )
	{
		var local = Connection.Local.Id;
		var pages = new List<IReadOnlyList<string>>();
		Guid Begin( int maximum, int page, out IDisposable handle )
		{
			var before = lowChoiceReads.Count;
			check( InventoryActions.TryRequestLowStackChoices( maximum, page, pages.Add, out handle ) && handle != null,
				"explicit low stack read" );
			var sent = lowChoiceReads.Skip( before ).Single();
			check( sent == (maximum,page,sent.Token) && sent.Token != Guid.Empty, "one exact threshold and page" );
			return sent.Token;
		}
		check( !InventoryActions.TryRequestLowStackChoices( 0, 1, pages.Add, out _ )
			&& !InventoryActions.TryRequestLowStackChoices( 1, 10000, pages.Add, out _ )
			&& lowChoiceReads.Count == 0, "low stack bounds precede dispatch" );
		var old = Begin( 4, 2, out var retired );
		retired.Dispose();
		var current = Begin( 5, 2, out var active );
		ReceiveLowStackChoices( local, old, "archive.old", "", "", "" );
		ReceiveLowStackChoices( Guid.NewGuid(), current, "archive.other", "", "", "" );
		ReceiveLowStackChoices( local, current, "archive.item5", "", "", "" );
		ReceiveLowStackChoices( local, current, "archive.old", "", "", "" );
		active.Dispose();
		check( pages.Single().Single() == "archive.item5", "one fresh low stock result after threshold replacement" );
	}

	private readonly List<(int Minimum,int Maximum,int Page,bool French)> lockedRangeReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestLockedStockRange(int minimum,int maximum,int page,bool french,bool capture = true) =>
		lockedRangeReads.Add((minimum,maximum,page,french));

	private readonly List<(int Minimum,int Maximum,int Page,Guid Token)> rangedLockReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestLockedStockChoices(int minimum,int maximum,int page,Guid request,bool capture = true) =>
		rangedLockReads.Add((minimum,maximum,page,request));

	private readonly List<(int Page, Guid Token)> personalLockReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestPersonalLockChoices( int page, Guid request, bool capture = true ) => personalLockReads.Add( (page, request) );

	private void CheckPersonalLockPages( Action<bool,string> check )
	{
		var local = Connection.Local;
		var pages = new List<IReadOnlyList<string>>();
		var start = personalLockReads.Count;
		check( !InventoryActions.TryRequestLockedStockRange(-1,1,1,false)
			&& !InventoryActions.TryRequestLockedStockRange(0,10000,1,false)
			&& !InventoryActions.TryRequestLockedStockRange(2,1,1,true)
			&& !InventoryActions.TryRequestLockedStockRange(0,0,0,false)
			&& !InventoryActions.TryRequestLockedStockRange(0,0,17,true)
			&& lockedRangeReads.Count == 0, "invalid lock ranges and pages stay local" );
		local.IsActive = false;
		try { check( !InventoryActions.TryRequestLockedStockRange(0,9999,1,true), "inactive recipient cannot inspect locks" ); }
		finally { local.IsActive = true; }
		check( InventoryActions.TryRequestLockedStockRange(0,0,1,true)
			&& InventoryActions.TryRequestLockedStockRange(9999,9999,16,false)
			&& lockedRangeReads.SequenceEqual(new[] { (0,0,1,true),(9999,9999,16,false) }),
			"depleted and maximum-only reads preserve both ends, page and language" );
		check( !InventoryActions.TryRequestPersonalLockChoices( 0, pages.Add, out _ )
			&& !InventoryActions.TryRequestPersonalLockChoices( 17, pages.Add, out _ )
			&& personalLockReads.Count == start, "personal lock page bounds before dispatch" );
		Guid Begin( int page, out IDisposable handle )
		{
			var before = personalLockReads.Count;
			check( InventoryActions.TryRequestPersonalLockChoices( page, pages.Add, out handle )
				&& handle != null, "explicit personal lock read" );
			var sent = personalLockReads.Skip( before ).Single();
			check( sent.Page == page && sent.Token != Guid.Empty, "one scoped personal lock request" );
			return sent.Token;
		}
		var first = Begin( 1, out var old );
		var last = Begin( 16, out var current );
		old.Dispose();
		ReceivePersonalLockChoices( local.Id, first, "archive.old", "", "", "" );
		ReceivePersonalLockChoices( Guid.NewGuid(), last, "archive.other", "", "", "" );
		check( pages.Count == 0 && first != last, "stale and foreign pages cannot replace current choices" );
		ReceivePersonalLockChoices( local.Id, last, "archive.empty9", "archive.retired", "orchardtray.apple", "orchardtray.pear" );
		ReceivePersonalLockChoices( local.Id, last, "", "", "", "" );
		current.Dispose();
		check( pages.Single().SequenceEqual( new[] { "archive.empty9", "archive.retired", "orchardtray.apple", "orchardtray.pear" } ),
			"last personal page retains ordered depleted IDs and ignores replay" );
		var retired = Begin( 1, out var closed );
		closed.Dispose();
		ReceivePersonalLockChoices( local.Id, retired, "archive.old", "", "", "" );
		var malformed = Begin( 1, out var bad );
		ReceivePersonalLockChoices( local.Id, malformed, "", "archive.hole", "", "" );
		bad.Dispose();
		var empty = Begin( 2, out var end );
		ReceivePersonalLockChoices( local.Id, empty, "", "", "", "" );
		end.Dispose();
		check( pages.Count == 2 && pages.Last().Count == 0, "only the valid empty page follows disposal and malformed padding" );
		check( !InventoryActions.TryRequestLockedStockChoices( 1, 0, 1, pages.Add, out _ )
			&& !InventoryActions.TryRequestLockedStockChoices( 0, 0, 17, pages.Add, out _ )
			&& rangedLockReads.Count == 0, "invalid filtered lock choices stay local" );
		var replaced = Begin( 1, out var prior );
		check( InventoryActions.TryRequestLockedStockChoices( 0, 0, 16, pages.Add, out var filtered ),
			"explicit depleted-only picker request" );
		var rangeToken = rangedLockReads.Single().Token;
		prior.Dispose();
		ReceivePersonalLockChoices( local.Id, replaced, "archive.old", "", "", "" );
		ReceivePersonalLockChoices( local.Id, rangeToken, "archive.empty9", "orchardtray.pear", "", "" );
		filtered.Dispose();
		check( rangeToken != Guid.Empty && rangeToken != replaced && rangedLockReads.Single() == (0,0,16,rangeToken)
			&& pages.Skip( 2 ).Single().SequenceEqual( new[] { "archive.empty9", "orchardtray.pear" } ),
			"only the new range page can answer on the shared lock channel" );
	}

	private readonly List<Guid> capacityReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestProtectionCapacity( Guid request, bool capture = true ) => capacityReads.Add( request );

	private void CheckLockCapacity( Action<bool,string> check )
	{
		var local = Connection.Local;
		var snapshots = new List<(int,int,int)>();
		IDisposable Begin()
		{
			var before = capacityReads.Count;
			check( InventoryActions.TryRequestProtectionCapacity( (total,limit,depleted) =>
			{
				snapshots.Add( (total,limit,depleted) );
				if ( snapshots.Count == 1 ) ReceiveProtectionCapacity( local.Id, capacityReads.Last(), 0, 1, 0 );
			}, out var handle ) && capacityReads.Count == before + 1 && capacityReads.Last() != Guid.Empty,
				"explicit capacity lookup has one new request" );
			return handle;
		}
		using ( Begin() )
		{
			var token = capacityReads.Last();
			ReceiveProtectionCapacity( Guid.NewGuid(), token, 1, 1, 0 );
			ReceiveProtectionCapacity( local.Id, Guid.NewGuid(), 1, 1, 0 );
			foreach ( var (total,limit,depleted) in new[] { (-1,1,0), (65,64,0), (1,0,0), (1,65,0), (1,1,-1), (1,1,2) } )
				ReceiveProtectionCapacity( local.Id, token, total, limit, depleted );
			ReceiveProtectionCapacity( local.Id, token, 64, 1, 64 );
			check( snapshots.Single() == (64,1,64), "only valid overage reaches the exact audience once, even on callback replay" );
		}
		Begin().Dispose();
		ReceiveProtectionCapacity( local.Id, capacityReads.Last(), 1, 1, 1 );
		using ( Begin() )
		{
			var roster = Connection.All;
			var replacement = new Connection( local.SteamId.Value ) { Id = local.Id };
			try
			{
				Connection.Local = replacement;
				Connection.All = [replacement];
				ReceiveProtectionCapacity( local.Id, capacityReads.Last(), 2, 2, 2 );
			}
			finally { Connection.Local = local; Connection.All = roster; }
		}
		using ( Begin() ) ReceiveProtectionCapacity( local.Id, capacityReads.Last(), 0, 1, 0 );
		check( snapshots.SequenceEqual( [(64,1,64),(0,1,0)] ), "disposed and same-ID replacement reads stay silent before fresh retry" );
	}

	internal void CheckQuickCountLookup( Action<bool,string> check )
	{
		var local = Connection.Local;
		const string a = "archive.c", b = "archive.empty", c = "archive.b";
		var results = new List<(int,int,int)>();
		void Receive( int x, int y, int z ) => results.Add( (x,y,z) );
		Guid Read( out IDisposable handle )
		{
			var before = quickCountReads.Count;
			check( InventoryActions.TryRequestQuickCounts( a, b, c, Receive, out handle ) && handle != null,
				"explicit quick count lookup" );
			var sent = quickCountReads.Skip( before ).Single();
			check( sent.Request != Guid.Empty && sent == (a,b,c,sent.Request), "one ordered quick count request" );
			return sent.Request;
		}
		var system = new DiscardReceipts( Scene );
		Scene.ReceiptSystem = system;
		try
		{
			CheckShopChoices( check );
			CheckPrivateIdPages( check );
			CheckClaimRoom( check );
			CheckHistoryChoices( check );
			CheckRetainedChoices( check );
			CheckSelectedReportProgress( check );
			CheckLegacyProgressBusy( check );
			CheckOwnReportRoom( check );
			CheckInventoryRoom( check );
			CheckHeldRoom( check );
			CheckPairSpace( check );
			CheckLockCapacity( check );
			CheckPersonalLockPages( check );
			CheckLowChoices( check );
			CheckRangeTotalFocus( check );
			CheckRangeReplacement( check );
			var labelResults = new List<IReadOnlyList<string>>();
			check( !InventoryActions.TryRequestLabelChoices( " ", 1, true, labelResults.Add, out _ )
				&& !InventoryActions.TryRequestLabelChoices( "item", 0, false, labelResults.Add, out _ )
				&& labelChoiceReads.Count == 0, "invalid picker request stays local" );
			check( InventoryActions.TryRequestLabelChoices( "Aide", 1, true, labelResults.Add, out var oldLabel ),
				"request localized label matches" );
			check( InventoryActions.TryRequestLabelChoices( "item", 2, false, labelResults.Add, out var newLabel ),
				"replace term, page and language" );
			var labelNonce = labelChoiceReads.Last().Request;
			oldLabel.Dispose();
			ReceiveInventoryLabelChoices( Connection.Local.Id, labelChoiceReads.First().Request, "archive.item1", "", "", "" );
			ReceiveInventoryLabelChoices( Guid.NewGuid(), labelNonce, "archive.item1", "", "", "" );
			ReceiveInventoryLabelChoices( Connection.Local.Id, labelNonce, "archive.item2", "", "", "" );
			ReceiveInventoryLabelChoices( Connection.Local.Id, labelNonce, "", "", "", "" );
			newLabel.Dispose();
			check( labelChoiceReads.Count == 2 && labelChoiceReads.Last() == ("item",2,false,labelNonce)
				&& labelResults.Single().Single() == "archive.item2", "only one current private label choice page delivers" );
			CheckTaggedChoices( check );
			CheckPersonalSnapshots( check );
			CheckNameDrafts( check );
			CheckIdentifyPreferences( check );
			CheckListingChoices( check );
			CheckIncomingMode( check );
			CheckReviewDismissal( check );
			CheckDiscardLimit( check );
			CheckCleanupPreview( check );
			CheckReclaimablePages( check );
			GarageActions.RequestIncomingPasses( true );
			GarageActions.SetIncomingPasses( false, false );
			GarageActions.SetIncomingPasses( true, true );
			ReportActions.RequestClaimAnswerAlerts( true );
			var alertChanges = AlertChoices.Count;
			ReportActions.RequestReportResolutionAlerts( false );
			check( resolutionStatusReads is [false] && AlertChoices.Count == alertChanges,
				"one personal status request without subscription changes" );
			var staffBefore = staffAlertCalls.Count;
			ReportActions.StopStaffAlerts( true );
			check( staffAlertCalls.Skip( staffBefore ).Single() == ("both",true) && AlertChoices.Count == alertChanges,
				"one combined staff stop without a personal toggle or separate requests" );
			var reviewOffset = reviewAvailabilityCalls.Count;
			var breakOffset = reviewBreakCalls.Count;
			check( ReportActions.TryPauseReviewRequestsForFiveMinutes( false )
				&& ReportActions.TryPauseReviewRequestsForFifteenMinutes( true )
				&& ReportActions.TryPauseReviewRequestsForFifteenMinutes( false )
				&& reviewBreakCalls.Skip( breakOffset ).SequenceEqual( [(5,false),(15,true),(15,false)] )
				&& reviewAvailabilityCalls.Count == reviewOffset, "timed review breaks use distinct routes without toggling availability" );
			ReportActions.RequestReviewAvailability( true );
			ReportActions.SetReviewAvailability( false,false );
			ReportActions.SetReviewAvailability( true,true );
			check( reviewAvailabilityCalls.Skip( reviewOffset ).SequenceEqual( new (bool?,bool)[] { (null,true),(false,false),(true,true) } )
				&& staffAlertCalls.Count == staffBefore + 1 && AlertChoices.Count == alertChanges,
				"review status, pause and resume each dispatch once without touching alert subscriptions" );
			check( incomingCalls.SequenceEqual( new[] { (false,false,true), (true,false,false), (true,true,true) } )
				&& answerStatusReads.Single(), "private pass preference reads and writes stay distinct from answer alert status" );
			var masks = new List<int>();
			check( !InventoryActions.TryRequestAffordableQuickSet( a,b,a,true,masks.Add,out _ )
				&& !InventoryActions.TryRequestAffordableQuickSet( a,"bad id",c,true,masks.Add,out _ )
				&& affordableReads.Count == 0, "invalid affordable sets never leave the client" );
			check( InventoryActions.TryDecodeAffordableQuickSet( a,b,c,0,out var none ) && none.Count == 0
				&& InventoryActions.TryDecodeAffordableQuickSet( a,b,c,5,out var some ) && some.SequenceEqual([a,c])
				&& InventoryActions.TryDecodeAffordableQuickSet( a,b,c,7,out var all ) && all.SequenceEqual([a,b,c])
				&& !InventoryActions.TryDecodeAffordableQuickSet( a,b,c,8,out _ ), "affordability bits preserve slot order" );
			var abandoned = InventoryActions.TryRequestAffordableQuickSet( a,b,c,false,masks.Add );
			var retiredToken = affordableReads.Single().Token;
			abandoned.Dispose();
			IDisposable activeOffer = null;
			activeOffer = InventoryActions.TryRequestAffordableQuickSet( a,b,c,true,mask => { activeOffer.Dispose(); masks.Add(mask); } );
			var offerToken = affordableReads.Last().Token;
			ReceiveAffordableQuickSet( local.Id, retiredToken, 7 );
			ReceiveAffordableQuickSet( Guid.NewGuid(), offerToken, 1 );
			ReceiveAffordableQuickSet( local.Id, offerToken, -1 );
			ReceiveAffordableQuickSet( local.Id, offerToken, 8 );
			ReceiveAffordableQuickSet( local.Id, offerToken, 5 );
			ReceiveAffordableQuickSet( local.Id, offerToken, 7 );
			check( offerToken != Guid.Empty && offerToken != retiredToken && affordableReads.Last() == (offerToken,a,b,c,true)
				&& masks is [5], "matching affordable reply settles once even with callback disposal" );
			using var retiringOffer = InventoryActions.TryRequestAffordableQuickSet( a,b,c,false,masks.Add );
			var start = quickCountReads.Count;
			check( !InventoryActions.TryRequestQuickCounts( a, b, a, Receive, out _ ) && quickCountReads.Count == start,
				"duplicate quick slots stay local" );
			var old = Read( out var stale );
			stale.Dispose();
			var current = Read( out var fresh );
			ReceiveQuickCounts( local.Id, old, 1, 1, 1 );
			ReceiveQuickCounts( Guid.NewGuid(), current, 1, 1, 1 );
			ReceiveQuickCounts( local.Id, current, 8, -1, 2 );
			check( current != old && results.Count == 0, "stale, foreign or negative counts cannot settle the fresh request" );
			ReceiveQuickCounts( local.Id, current, 8, 0, 2 );
			ReceiveQuickCounts( local.Id, current, 0, 0, 0 );
			fresh.Dispose();
			var last = Read( out var unanswered );
			system.Dispose();
			ReceiveAffordableQuickSet( local.Id, affordableReads.Last().Token, 0 );
			check( retiringOffer != null && masks is [5], "scene disposal retires the affordable lookup" );
			ReceiveQuickCounts( local.Id, last, 3, 2, 1 );
			unanswered.Dispose();
			check( results.SequenceEqual([(8,0,2)]) && !InventoryActions.TryRequestQuickCounts( a, b, c, Receive, out _ )
				&& quickCountReads.Count == start + 3, "scene retirement disposes pending requests and never retries" );
		}
		finally { Scene.ReceiptSystem = null; }
	}

	internal void CheckDiscardObserver( Action<bool,string> check )
	{
		var local = Connection.Local;
		var system = new DiscardReceipts( Scene );
		Scene.ReceiptSystem = system;
		var sends = DiscardSubmissions;
		const string item = "archive.c";
		var token = Guid.NewGuid();
		var visit = true;
		var progress = new List<int>();
		var results = new List<(int,int)>();
		IDisposable rebound = null;
		bool Observe( Action<int,int> finish, out IDisposable handle ) =>
			InventoryActions.TryObserveReviewedDiscard( token, item, 4, () => visit, progress.Add, finish, out handle );
		void Record( int removed, int remaining ) => results.Add( (removed,remaining) );
		try
		{
			CheckReviewedLock( check );
			CheckExactHeldStack( check );
			check( Observe( (removed,remaining) =>
			{
				Record( removed, remaining );
				Observe( Record, out rebound );
			}, out var original ) && !Observe( Record, out _ ), "one discard observer per scene request" );
			DeliverProgress( local.Id, Guid.NewGuid(), item, 1 );
			DeliverProgress( local.Id, token, item, 0 );
			DeliverProgress( local.Id, token, item, 4 );
			DeliverDiscard( local.Id, token, "archive.b", 0, 8 );
			DeliverDiscard( local.Id, token, item, 1, -1 );
			DeliverProgress( local.Id, token, item, 2 );
			DeliverProgress( local.Id, token, item, 1 );
			DeliverDiscard( local.Id, token, item, 1, 7 );
			DeliverProgress( local.Id, token, item, 2 );
			check( progress.SequenceEqual([2,2]) && results.Count == 0 && rebound == null,
				"out-of-order progress and lower final preserve the confirmed prefix and accept equal progress" );
			DeliverDiscard( local.Id, token, item, 3, 5 );
			check( results.SequenceEqual([(3,5)]) && rebound != null,
				"matching partial final unsubscribes before callback and permits reentrant binding" );
			original.Dispose();
			DeliverDiscard( local.Id, token, item, 0, 5 );
			check( results.SequenceEqual([(3,5),(0,5)]), "fresh observer accepts zero replay without prior progress" );
			DeliverProgress( local.Id, token, item, 2 );
			DeliverDiscard( local.Id, token, item, 2, 5 );
			rebound.Dispose();
			token = Guid.NewGuid();
			check( Observe( Record, out var stale ), "bind fresh review" );
			visit = false;
			DeliverProgress( local.Id, token, item, 1 );
			visit = true;
			DeliverDiscard( local.Id, token, item, 1, 7 );
			stale.Dispose();
			token = Guid.NewGuid();
			check( Observe( Record, out var departed ), "bind before same-ID turnover" );
			Connection.All = [Connection.Local = new Connection( local.SteamId.Value ) { Id = local.Id }];
			DeliverDiscard( local.Id, token, item, 1, 7 );
			Connection.All = [Connection.Local = local];
			DeliverDiscard( local.Id, token, item, 1, 7 );
			departed.Dispose();
			token = Guid.NewGuid();
			check( Observe( Record, out var retired ), "bind unanswered review" );
			system.Dispose();
			DeliverDiscard( local.Id, token, item, 2, 6 );
			retired.Dispose();
			check( !Observe( Record, out _ ) && results.SequenceEqual([(3,5),(0,5)])
				&& progress.SequenceEqual([2,2]) && sends == DiscardSubmissions,
				"late events, stale visits and scene teardown cannot replay a result or submit a discard" );
		}
		finally
		{
			Connection.All = [Connection.Local = local];
			Scene.ReceiptSystem = null;
		}
	}

	internal void CheckDiscardNotice( Action<bool,string> check )
	{
		var local = Connection.Local;
		var prior = Game.Language;
		var previousView = privateReplies;
		const string item = "archive.c";
		var first = Guid.NewGuid();
		var latest = Guid.NewGuid();
		try
		{
			Game.Language = new( LocaleChecks.Read( "en" ) );
			RequestReviewedDiscard( item, 2, first.ToString( "N" ), 8 );
			RequestReviewedDiscard( item, 2, latest.ToString( "N" ), 8 );
			ReceiveInventoryDiscard( local.Id, first, item, 0, 8, (int)DarkRPNext.DrnDiscardRefusal.Disabled );
			ReceiveInventoryDiscard( Guid.NewGuid(), latest, item, 0, 8, (int)DarkRPNext.DrnDiscardRefusal.Disabled );
			ReceiveInventoryDiscard( local.Id, latest, "archive.b", 0, 8, (int)DarkRPNext.DrnDiscardRefusal.Disabled );
			check( ReferenceEquals( previousView, privateReplies ) && discardNotice?.Request == latest,
				"stale request, foreign recipient and wrong item cannot retire the new notice" );
			Connection.All = [Connection.Local = new Connection( local.SteamId.Value ) { Id = local.Id }];
			ReceiveInventoryDiscard( local.Id, latest, item, 0, 8, (int)DarkRPNext.DrnDiscardRefusal.Disabled );
			check( ReferenceEquals( previousView, privateReplies ) && discardNotice == null,
				"a replacement connection retires the old notice without displaying it" );
			Connection.All = [Connection.Local = local];
			latest = Guid.NewGuid();
			RequestReviewedDiscard( item, 2, latest.ToString( "N" ), 8 );
			ReceiveInventoryDiscard( local.Id, latest, item, 1, 7, (int)DarkRPNext.DrnDiscardRefusal.Disabled );
			var notice = privateReplies.Entries.Single();
			ReceiveInventoryDiscard( local.Id, latest, item, 1, 7, (int)DarkRPNext.DrnDiscardRefusal.Disabled );
			check( notice.Text == "Inventory discard is disabled on this server."
				&& ReferenceEquals( notice, privateReplies.Entries.Single() ) && discardNotice == null,
				"only the matching partial receipt displays one disabled notice" );
			var complete = Guid.NewGuid();
			RequestReviewedDiscard( item, 1, complete.ToString( "N" ), 7 );
			ReceiveInventoryDiscard( local.Id, complete, item, 1, 6 );
			ReceiveInventoryDiscard( local.Id, complete, item, 0, 7, (int)DarkRPNext.DrnDiscardRefusal.Disabled );
			check( ReferenceEquals( notice, privateReplies.Entries.Single() ) && discardNotice == null,
				"a settled receipt cannot be followed by a delayed disable notice" );
			Game.Language = new( LocaleChecks.Read( "fr" ) ) { SelectedCode = "fr-CA" };
			var protectedRequest = Guid.NewGuid();
			RequestReviewedDiscard( item, 2, protectedRequest.ToString( "N" ), 6 );
			ReceiveInventoryDiscard( local.Id, complete, item, 0, 6, (int)DarkRPNext.DrnDiscardRefusal.Protected );
			check( discardNotice?.Request == protectedRequest && privateReplies.Entries.Count() == 1,
				"an earlier protection refusal cannot replace the pending request" );
			ReceiveInventoryDiscard( local.Id, protectedRequest, item, 1, 5, (int)DarkRPNext.DrnDiscardRefusal.Protected );
			ReceiveInventoryDiscard( local.Id, protectedRequest, item, 1, 5, (int)DarkRPNext.DrnDiscardRefusal.Protected );
			check( discardNotice == null && privateReplies.Entries.Count( entry =>
				entry.Text == "Le serveur protège cet objet contre la suppression." ) == 1,
				"a matching server-protected prefix gets one private localized notice" );
			var unknown = Guid.NewGuid();
			var shown = privateReplies.Entries.Count();
			RequestReviewedDiscard( item, 1, unknown.ToString( "N" ), 5 );
			ReceiveInventoryDiscard( local.Id, unknown, item, 0, 5, 99 );
			check( discardNotice?.Request == unknown && privateReplies.Entries.Count() == shown,
				"an undefined discard reason code (83d30ccf) is ignored: no notice, and the request stays pending" );
			privateReplies.ForceDestroy();
		}
		finally
		{
			Connection.All = [Connection.Local = local];
			Game.Language = prior;
		}
	}

	internal void CheckGestureDelivery( Action<bool,string> check )
	{
		var local = Connection.Local;
		var peer = new Connection( 912 );
		var prior = Game.Language;
		var logs = Log.Messages.Count;
		var requests = Requests.Count;
		Connection.All = [local, peer];
		Game.Language = new( LocaleChecks.Read( "en" ) );
		ReceiveGesture( Guid.NewGuid(), peer.Id, "wave" );
		ReceiveGesture( local.Id, local.Id, "wave" );
		ReceiveGesture( local.Id, peer.Id, "custom" );
		ReceiveDieRoll( local.Id, peer.Id, 0 );
		ReceiveDieRoll( local.Id, peer.Id, 7 );
		ReceiveDieRoll( local.Id, peer.Id, 3, 7 );
		ReceiveDieRoll( local.Id, peer.Id, 0, 20 );
		ReceiveDieRoll( local.Id, peer.Id, 5, 4 );
		ReceiveDieRoll( Guid.NewGuid(), peer.Id, 10, 20 );
		Connection.All = [peer];
		ReceiveDieRoll( local.Id, peer.Id, 10, 20 );
		Connection.All = [local, peer];
		check( privateReplies == null, "sized dice reject invalid face, size, foreign and departed recipients" );
		ReceiveDieRoll( peer.Id, local.Id, 4 );
		ReceiveDieRoll( local.Id, local.Id, 4 );
		peer.IsActive = false;
		ReceiveDieRoll( local.Id, peer.Id, 4 );
		ReceiveGesture( local.Id, peer.Id, "wave" );
		peer.IsActive = true;
		local.IsActive = false;
		ReceiveGesture( local.Id, peer.Id, "wave" );
		local.IsActive = true;
		check( privateReplies == null, "gesture rejects wrong recipient, self, unsupported and inactive peers" );
		// Retired (R-11 step 3, Client UI): hiding nearby dice needed the old Jobs topic toggle (ToggleNearbyRolls).
		// 913483c: a plain receipt over the M menu is dropped, so the own roll arrives with the menu closed.
		DrnMenuShell.Toggle();
		ReceiveRoleplay( local.Id, Guid.NewGuid(), "You rolled 2." );
		DrnMenuShell.Toggle();
		check( privateReplies.Entries[0].Text == "You rolled 2.", "hiding nearby rolls preserves own private result" );
		// Retired (R-11 step 6, Client UI c04abdb; Docs/QA/CityHelpRetirement.md): "inactive session drops nearby preference". HideNearbyRolls is gone with the old Jobs toggle.
		foreach ( var code in new[] { "en", "fr" } )
		{
			var phrases = LocaleChecks.Read( code );
			Game.Language = new( phrases ) { SelectedCode = code };
			ReceiveDieRoll( local.Id, peer.Id, 6 );
			var result = privateReplies.Entries[0];
			check( result.Text == phrases["drn.social.roll.nearby"].Replace( "{face}", "6" )
				&& !result.Receipt && result.Confirmation == null, "private social die face " + code );
			ReceiveDieRoll( local.Id, peer.Id, 17, 20 );
			var sized = privateReplies.Entries[0];
			check( sized.Text == phrases["drn.social.roll.sized"].Replace( "{face}", "17" ).Replace( "{sides}", "20" )
				&& !sized.Receipt && sized.Confirmation == null, "private sized die face " + code );
			foreach ( var id in DarkRPNext.Api.CivilianGestures.GetAll() )
			{
				ReceiveGesture( local.Id, peer.Id, id );
				var entry = privateReplies.Entries[0];
				check( phrases.TryGetValue( "drn.cityguide.gestures." + id, out var button ) && !string.IsNullOrWhiteSpace( button )
					&& phrases.TryGetValue( CivilianGestures.GetPhraseKey( id ), out var text )
					&& entry.Text == text && !entry.Receipt && entry.Confirmation == null,
					"private gesture localization " + code + "/" + id );
			}
		}
		Game.Language = new( new() );
		ReceiveGesture( local.Id, peer.Id, "nod" );
		check( privateReplies.Entries[0].Text == "Someone nearby nods." && Log.Messages.Count == logs
			&& Requests.Count == requests, "gesture fallback stays out of chat and sends no commands" );
		privateReplies.ForceDestroy();
		Game.Language = prior;
		Connection.All = [local];
	}

	internal void DeliverHeld( Guid recipient, int page, Guid request, string rows ) =>
		ReceiveHeldItems( recipient, page, request, rows );

	// Retired (Server 83d30ccf, DrnMenuShell step 6): DeliverOffer, an unused helper for ReceiveFoodOffer, which Server removed.

	internal void CheckNeedsReply( Action<bool,string> check )
	{
		const string status = "Citizen | $500 | Fullness: 98/100.";
		var logs = Log.Messages.Count;
		var ticket = Guid.NewGuid();
		ReceiveRoleplay( Guid.NewGuid(), ticket, status );
		check( privateReplies == null, "another player's Needs reply stays private" );
		ReceiveRoleplay( Connection.Local.Id, ticket, status );
		check( privateReplies.Entries.Single().Text == status && Scene.Guide != null
			&& Log.Messages.Count == logs, "private Needs status stays alongside guide without logging" );
		privateReplies.ForceDestroy();
	}

	internal void DeliverJobDetail( string text ) => ReceiveRoleplay( Connection.Local.Id, Guid.NewGuid(), text );
	internal static void ReadJobAgenda() => Requests.Add( "agenda" );
	internal static void ReadLocalizedJobAgenda( bool french ) => Requests.Add( french ? "agenda fr" : "agenda" );
	internal static void PreviewSalary() => Requests.Add( "salary" );
	internal static void PreviewSalaryLocalized( bool french ) => Requests.Add( french ? "salary fr" : "salary" );
	internal static readonly List<(string Section, int Page)> Pages = [];
	internal static readonly List<string> GuideActions = [];
	internal static void ReadPetition( string id, bool french ) => GuideActions.Add( $"read {id} {french}" );
	internal static void SupportPetition( string id, bool french ) => GuideActions.Add( $"support {id} {french}" );
	internal static void SetPollReminder( bool enabled, bool french ) => GuideActions.Add( $"reminder {enabled} {french}" );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestAsideReception( bool enabled, bool french, bool capture = true ) => GuideActions.Add( $"aside {enabled} {french}" );
	internal Guid AsideChangeNonce;
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestAsideChange(bool enabled,bool french,bool minuteOnly,Guid request,bool capture = true)
	{
		AsideChangeNonce = request;
		GuideActions.Add(minuteOnly ? $"minute {french}" : $"aside {enabled} {french}");
	}
	internal void DeliverAsideChange(Guid recipient,Guid request,int seconds) => ReceiveAsideWindow(recipient,request,seconds);
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestAsideStatus( bool french, bool capture = true ) => GuideActions.Add( $"status {french}" );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestMinuteAsides( bool french, bool capture = true ) => GuideActions.Add( $"minute {french}" );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestChatRanges( bool french, bool capture = true ) => GuideActions.Add( $"ranges {french}" );
	internal readonly List<Guid> chatTimeReads = [];
	internal void DeliverChatTime( Guid recipient, Guid request, long seconds ) =>
		ReceiveChatTimeRemaining( recipient, request, seconds );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestChatTimeRemaining( Guid request, bool capture = true ) => chatTimeReads.Add( request );
	internal static void ReadRecentPoll( int index, bool french ) => GuideActions.Add( $"recent {index} {french}" );
	internal static void ReadPollTurnout( bool french ) => GuideActions.Add( $"turnout {french}" );
	internal static void ReadPollReminder( bool french ) => GuideActions.Add( $"status {french}" );
	internal static void ReadMyPetition( bool french ) => GuideActions.Add( $"mine {french}" );
	internal static void WithdrawPetition( bool french ) => GuideActions.Add( $"withdraw petition {french}" );
	internal static void BrowseProposals( int page, bool french ) => GuideActions.Add( $"proposals {page} {french}" );
	internal static void InspectProperty() => GuideActions.Add( "inspect" );
	internal static void BrowsePropertyBudget( int maximum, int page, bool french ) => GuideActions.Add( $"property budget {maximum} {page} {french}" );
	internal static void BrowseProperties( int page, bool french ) => GuideActions.Add( $"properties {page} {french}" );
	internal static void InspectLocalizedProperty( bool french ) => GuideActions.Add( $"inspect {french}" );
	internal static void StandForElection() => GuideActions.Add( "nominate" );
	internal static void BrowseNearbyVendor( int page ) => GuideActions.Add( $"nearby {page}" );
	internal static void BrowseVendor( string id, int page ) => GuideActions.Add( $"{id} {page}" );
	internal static readonly List<string> PurchaseQuotes = [];
	internal static readonly List<(string Id,Guid Request)> ShopReviews = [];
	internal static readonly List<string> ShopConfirmations = [];
	internal static readonly List<Guid> ShopCancellations = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReviewCancellation( Guid code, bool capture = true ) => ShopCancellations.Add( code );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestPurchaseQuote( string id, bool capture = true ) => PurchaseQuotes.Add( id );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestPurchaseReview( string id, Guid request, bool capture = true ) => ShopReviews.Add( (id,request) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestPurchaseConfirmation( string code, bool capture = true ) => ShopConfirmations.Add( code );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestScreenPurchaseConfirmation( string code, bool capture = true ) => ShopConfirmations.Add( code );
	internal void DeliverShopReview( Guid recipient, Guid request, string id, int cost, Guid code ) =>
		ReceiveShopReview( recipient, request, id, cost, code );
	internal static readonly List<string> Applications = [];
	internal static readonly List<(string Action,string Id,bool French)> WatchRequests = [];
	internal static void RequestJobWatch( string action, string id, bool french ) =>
		WatchRequests.Add( (action,id,french) );
	private static readonly List<(string Id, bool French)> localizedApplications = [];
	internal static void ApplyJobLocalized( string id, bool french )
	{
		localizedApplications.Add( (id, french) );
		Applications.Add( id );
	}
	internal static void RequestJob( string id )
	{
		if ( int.TryParse( id, out var page ) ) Pages.Add( ("jobs", page) );
		else Applications.Add( id );
	}
	internal static void BrowseCourierSeats() => Requests.Add( "rp_courier_seats" );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestJobBrief( string id, bool french, bool capture = true ) =>
		GuideActions.Add( "brief " + id + (french ? " fr" : "") );

	internal void DeliverEmptyJobPage( int page )
	{
		if ( jobChoicesPage != page || jobChoicesRequest == Guid.Empty )
			throw new InvalidOperationException( "No matching private job page " + page );
		ReceiveJobChoices( Connection.Local.Id, jobChoicesRequest, page, "" );
	}

	internal void CheckJobChoiceReplies( Action<bool, string> check )
	{
		var local = Connection.Local;
		var first = Guid.NewGuid();
		var latest = Guid.NewGuid();
		var received = new List<(Guid, int, string)>();
		var applications = Applications.Count;
		var rejoinReads = GuideActions.Count;
		var beforeJob = LocalJobRevision;
		ReceiveJobRevision( Guid.Empty );
		ReceiveJobRevision( Guid.NewGuid() );
		local.IsActive = false;
		try
		{
			ReceiveJobRevision( local.Id );
			check( !JobActions.TryRequestMyJobRejoins( true ), "inactive recipient cannot request a return countdown" );
		}
		finally { local.IsActive = true; }
		check( beforeJob != null && ReferenceEquals( beforeJob, LocalJobRevision ), "nonrecipient and inactive local keep the job revision" );
		ReceiveJobRevision( local.Id );
		check( LocalJobRevision != null && !ReferenceEquals( beforeJob, LocalJobRevision ) && applications == Applications.Count,
			"only the current local recipient invalidates job previews without applying" );
		check( !JobActions.TryRequestMyJobRejoins( 0, false ) && !JobActions.TryRequestMyJobRejoins( 10000, true )
			&& JobActions.TryRequestMyJobRejoins( false ) && JobActions.TryRequestMyJobRejoins( 9999, true )
			&& GuideActions.Skip( rejoinReads ).SequenceEqual( ["job_rejoins 1", "job_rejoins 9999 fr"] )
			&& Applications.Count == applications, "explicit job return pages validate bounds and never apply" );
		var exactStart = GuideActions.Count;
		check( !JobActions.TryRequestMyJobRejoin( "drn.Courier", false )
			&& JobActions.TryRequestMyJobRejoin( "drn.courier", false )
			&& JobActions.TryRequestMyJobRejoin( "harbor.dock_clerk", true )
			&& GuideActions.Skip( exactStart ).SequenceEqual( ["job_rejoin drn.courier", "job_rejoin harbor.dock_clerk fr"] )
			&& Applications.Count == applications, "SDK exact delay reads do not apply for a job" );
		void Capture( Guid request, int page, string payload ) => received.Add( (request, page, payload) );
		JobChoicesReply += Capture;
		try
		{
			ReadJobChoices( 1, first, false );
			ReadOpenJobChoices( 2, latest, true );
			ReceiveJobChoices( local.Id, first, 1, "city.alpha\tPort" );
			ReceiveJobChoices( Guid.NewGuid(), latest, 2, "city.delta\tDelta" );
			ReceiveJobChoices( local.Id, latest, 1, "city.delta\tDelta" );
			check( received.Count == 0, "job choices reject stale request, wrong recipient and wrong page" );
			ReceiveJobChoices( local.Id, latest, 2, "city.delta\tQuai" );
			ReceiveJobChoices( local.Id, latest, 2, "city.delta\tReplay" );
			var oversized = Guid.NewGuid();
			ReadJobChoices( 1, oversized, false );
			ReceiveJobChoices( local.Id, oversized, 1, new string( 'x', 345 ) );
			check( received.SequenceEqual( [(latest, 2, "city.delta\tQuai"), (oversized, 1, "")] )
				&& Applications.Count == applications, "only current job choices arrive once and oversized payload clears without admission" );
		}
		finally { JobChoicesReply -= Capture; }
		// Retired cb41460: JobPicker returned draft, opening and travel checks.
		var offset = localizedApplications.Count;
		check( !DarkRPNext.Api.JobActions.TryApply( "2", true ) && !DarkRPNext.Api.JobActions.TryApply( "drn.citizen", false )
			&& DarkRPNext.Api.JobActions.TryApply( "city.delta", true ) && DarkRPNext.Api.JobActions.TryApply( "city.alpha", false )
			&& localizedApplications.Skip( offset ).SequenceEqual( [("city.delta", true), ("city.alpha", false)] )
			&& Applications.Count == applications + 2, "explicit application forwards only exact optional IDs and requested language" );
	}
	internal static void ReadJobWait() => GuideActions.Add( "job_wait" );
	internal static void ReadMyJobRejoin( string jobId, bool french ) =>
		GuideActions.Add( $"job_rejoin {jobId}" + (french ? " fr" : "") );
	internal static void ReadMyJobRejoins( int page, bool french ) =>
		GuideActions.Add( $"job_rejoins {page}" + (french ? " fr" : "") );
	internal static void BrowseJobsLocalized( int page, bool french ) => Pages.Add( (french ? "jobs fr" : "jobs", page) );
	internal static void BrowseOpenJobs( int page ) => Pages.Add( ("open", page) );
	internal static void BrowseOpenJobsLocalized( int page, bool french ) => Pages.Add( (french ? "open fr" : "open", page) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestLawIndex( int page, bool capture = true ) => Pages.Add( ("lawIndex", page) );
	internal static void ReadLawById( string id ) => GuideActions.Add( $"law {id}" );
	internal static void Vote() => GuideActions.Add( "poll" );
	internal static void ReadPollResult() => GuideActions.Add( "pollResult" );
	internal static void ReadElectionStatus() => GuideActions.Add( "election" );
	internal static void WithdrawFromElection() => GuideActions.Add( "withdraw" );
	internal static void BrowseLaws( int page ) => Pages.Add( ("laws", page) );
	internal static void BrowsePropertyAccess( int page ) => Pages.Add( ("access", page) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestInventoryPage( int page, bool capture = true ) => Pages.Add( ("inventory", page) );
	internal static readonly List<(int Page, bool French)> LocalizedInventoryPages = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestLocalizedInventoryPage( int page, bool french, bool capture = true )
	{
		LocalizedInventoryPages.Add( (page, french) );
		Pages.Add( ("inventory", page) );
	}
	internal static void InspectMyPropertyRights() => Requests.Add( "rp_my_rights" );
	internal static void BrowseVehicleBudget( int maximumPrice, int page ) => Pages.Add( ($"budget {maximumPrice}", page) );
	internal static readonly List<(int Page, int? Maximum, bool French)> VehicleReads = [];
	internal static readonly List<(string Kind, int Page, bool French)> PrivatePages = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestBorrowedVehicles(int page,bool french,bool capture = true) => PrivatePages.Add(("borrowed",page,french));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestSharedVehicles(int page,bool french,bool capture = true) => PrivatePages.Add(("shared",page,french));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestDelistedStacks(int page,bool french,bool capture = true) => PrivatePages.Add(("delisted",page,french));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestVehicleSearch( string term, int page, bool french, bool capture = true ) => GuideActions.Add( $"vehicle {term} {page} {french}" );
	internal static readonly List<(bool Vehicles,string Term,int Maximum,int Page,bool French)> CombinedReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestVehicleBudgetSearch(string term,int maximum,int page,bool french,bool capture = true) =>
		CombinedReads.Add((true,term,maximum,page,french));
	public static void SearchShopBudget(string term,int maximum,int page = 1,bool french = false) =>
		CombinedReads.Add((false,term,maximum,page,french));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestLocalizedVehicles( int page, bool french, bool capture = true )
	{
		VehicleReads.Add( (page, null, french) );
		BrowseVehicles( page );
	}
	internal static void BrowseLocalizedVehicleBudget( int maximumPrice, int page, bool french )
	{
		VehicleReads.Add( (page, maximumPrice, french) );
		BrowseVehicleBudget( maximumPrice, page );
	}
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestVehiclePage( int page, bool capture = true ) => Pages.Add( ("vehicles", page) );
	internal static void BrowseShop( int page ) => Pages.Add( ("shop", page) );
	internal static void FindSellers( string id, int page, bool french ) => GuideActions.Add( $"sellers {id} {page} {french}" );
	internal static void ReadJointSellers( string first, string second, int page, bool french ) =>
		GuideActions.Add( $"joint {first} {second} {page} {french}" );
	internal static void ReadVendorStockPair( string vendorId, string first, string second, bool french ) =>
		GuideActions.Add( $"stockpair {vendorId} {first} {second} {french}" );
	internal static void BrowseVendors( int page, bool french ) => GuideActions.Add( $"vendors {page} {french}" );
	internal static void BrowseFeaturedShop( int page, bool french ) => GuideActions.Add( $"featured {page} {french}" );
	internal static void SearchShop( string term, int page, bool french ) => GuideActions.Add( $"find {term} {page} {french}" );
	internal static void BrowseShopBudget( int maximum, int page, bool french ) => GuideActions.Add( $"budget {maximum} {page} {french}" );
}

namespace DarkRPNext.Client
{
	public partial class DrnMenuShell
	{
		// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the favourite tint slots (SelectTintSlot, InspectDisplayedTint),
		// RenderLightAlternative and RenderProduct (TakeProductId).

		// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the old Voting petitions, proposals and law index (PetitionEdited,
		// SelectRecentPoll, SelectProposalsPage, LawEdited, ReadExactLaw), postcards (ComposePostcard, RequestPostcard) and clinic (RequestClinic).

		// Retired (R-11 step 4, Client UI: BeginVisit no longer resets old topic state; Docs/QA/CityHelpRetirement.md): the old Jobs topic's release-job
		// review (ReturnToCitizen, citizenReview, citizenHint, CitizenButton). It never renders now: DrnJobsPage sends "citizen" once per click.

		// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the old Jobs chat help (finder OpenResult, RequestMinuteReception,
		// CheckChatTime) and the job opening alert (JobEdited, WatchJob, StopJobAlert).

		private void CheckGoalPages( Action<bool,string> check )
		{
			var before = GameManager.Requests.Count;
			check( !DarkRPNext.Api.InventoryActions.TryRequestGoals( 0, false )
				&& !DarkRPNext.Api.InventoryActions.TryRequestGoals( 5, true )
				&& DarkRPNext.Api.InventoryActions.TryRequestGoals( 1, false )
				&& DarkRPNext.Api.InventoryActions.TryRequestGoals( 4, true )
				&& GameManager.Requests.Skip( before ).SequenceEqual( ["goals 1", "goalsfr 4"] ),
				"goal directory SDK dispatches only bounded pages" );
			// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the old Inventory goal collection paging and tracking (SelectCollection, ReadCollection).
		}

		// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the old Inventory search, protection and tag unlock reviews (SearchInventory,
		// DecideLockPlan, DecideProtection, TagUnlock*), food info (RequestFoodInfo) and stack range reviews (ReviewRange, DecideRange).

		internal static void CheckPageLanguage( Action<bool,string> check, Action<string[]> tick )
		{
			var english = LocaleChecks.Read( "en" );
			var french = LocaleChecks.Read( "fr" );
			var scene = Game.ActiveScene = new();
			GameManager.Current = new();
			Connection.Local = new( 911 );
			Connection.All = [Connection.Local];
			InputFocus.Current = InputFocus.Next = null;
			ToggleTopics();
			// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the old Reports body (ReadMyReports, report progress and receipts,
			// LoadReceiptChoices, SwitchDirectory, resolution alerts and clarifications). The Reports rail page replaces it.
			scene.Guide.CheckGoalPages( check );
			// Retired (R-11 step 2, Client UI): paging the old Jobs, Inventory, Shop, Vehicles and Laws topic views with PGDN and B,
			// their localized page feedback, catalog switch, private inventory and vehicle reads, budget, vehicle search and model
			// comparison drafts (Docs/QA/CityHelpRetirement.md). DrnJobsPage, DrnInventoryPage, DrnShopPage, DrnGaragePage and
			// DrnCityPage own these now.
		}

		private void CheckCivicTab( Action<bool,string> check, string action )
		{
			var count = GameManager.GuideActions.Count;
			Show( Voting );
			// Synthetic keyed replacement. Keep the old button valid until the new visit binds.
			var retiredBallot = action == "ballot" ? visit : null;
			if ( retiredBallot != null )
			{
				retiredBallot.BallotButton = new Button { Parent = Panel };
				Show( Voting );
				check( visit != null && visit != retiredBallot && visit.BallotButton == null,
					"replacement ballot starts with its own unbound control" );
			}
			var source = visit;
			var expected = action;
			var control = new Button { Parent = Panel };
			source.BallotButton = control;
			void Click()
			{
				OpenBallot( source );
			}
			if ( retiredBallot != null )
			{
				InputFocus.Clear();
				OpenBallot( retiredBallot );
				check( Game.ActiveScene.Guide == this && visit == source && GameManager.GuideActions.Count == count,
					"an unused retired ballot click cannot consume the current visit even before its control clears" );
				retiredBallot.BallotButton = null;
				OpenBallot( retiredBallot );
				check( ReferenceEquals( source.BallotButton, control ) && visit == source
					&& Game.ActiveScene.Guide == this && GameManager.GuideActions.Count == count,
					"a late retired ballot clear and replay leave the replacement button bound" );
			}
			control.Focus();
			InputFocus.Next = new Button { Parent = Panel };
			Click();
			check( Game.ActiveScene.Guide == this && GameManager.GuideActions.Count == count && visit == source,
				"displaced guide action suppressed " + action );
			InputFocus.Next = null;
			if ( retiredBallot != null )
			{
				check( InputFocus.Current == control && ReferenceEquals( source.BallotButton, control ),
					"displaced ballot click preserves its focused control and current binding" );
				InputFocus.Clear();
			}
			Click();
			if ( retiredBallot != null )
				check( visit == null && Game.ActiveScene.Guide == null && GameManager.GuideActions.Count == count,
					"first neutral ballot click consumes the visit before replay" );
			Click();
			check( Game.ActiveScene.Guide == null && (action == "ballot" ? GameManager.GuideActions.Count == count
				: GameManager.GuideActions.Count == count + 1 && GameManager.GuideActions.Last() == expected),
				"settled civic action closes once " + action );
		}

		// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the old Property access preview and budget (AccessEdited, ChooseAccess,
		// property budget pages, LockButton). DrnPropertyPage replaces it.

		private static void CheckCourierActions( Action<bool,string> check )
		{
			var start = GameManager.Requests.Count;
			// Retired (Client UI, after R-11 step 7): JobsBookmark and InventoryBookmark; no game entry point reaches them.
			DarkRPNext.Api.CourierActions.RequestStart();
			DarkRPNext.Api.CourierActions.RequestDelivery();
			DarkRPNext.Api.CourierActions.RequestCancel();
			DarkRPNext.Api.CourierActions.RequestStatus();
			DarkRPNext.Api.CourierActions.RequestSeats();
			DarkRPNext.Api.CourierActions.RequestShiftSummary();
			check( GameManager.Requests.Skip( start ).SequenceEqual( ["start", "deliver", "cancel", "status", "rp_courier_seats", "shift"] ),
				"typed Courier requests each route to the matching command once" );
			var language = Game.Language;
			foreach ( var french in new[] { false, true } )
			{
				var code = french ? "fr" : "en";
				Game.Language = new( LocaleChecks.Read( code ) ) { SelectedCode = code };
				var suffix = french ? " fr" : "";
				var before = GameManager.Requests.Count;
				CourierActions.RequestRunRules( french );
				CourierActions.RequestRunBest( french );
				CourierActions.StartRun( french );
				CourierActions.RequestRunStatus( french );
				CourierActions.CancelRun( french );
				check( GameManager.Requests.Skip( before ).SequenceEqual( ["runrules" + suffix, "runbest" + suffix, "runstart" + suffix, "runstatus" + suffix, "runcancel" + suffix] ),
					"localized distance run SDK " + code );
				// Retired (R-11 step 3): the old Courier topic run buttons (RequestCourier); the typed run SDK above stays.
			}
			Game.Language = language;
			// Retired (R-11 step 3, Client UI): the old Courier topic buttons (RequestCourier, CourierAction) and their displaced-click guards.
		}

		// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the old Jobs gesture buttons (RequestGesture, SocialAction) and the
		// nearby-rolls toggle (ToggleNearbyRolls).

		// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the old Character draft (name choice, availability, rules, first look and
		// activity) and the Jobs page tab (SelectPage, ApplyForJob). DrnCharacterPage and DrnJobsPage replace them.

		// c41d3af retired the old Shop body drivers (budget, search, featured, directory, sellers, product prefill).
		// The Api.ShopActions and InventoryActions SDK bounds they carried still hold without any guide open.
		private static void CheckShopSdk( Action<bool,string> check )
		{
			var quotes = GameManager.PurchaseQuotes.Count;
			var start = GameManager.GuideActions.Count;
			check( !ShopActions.TryFind( "bad  term", 1, true ) && !ShopActions.TryFind( "pen", 0, false )
				&& !ShopActions.TryFind( "pen", 10000, true ) && ShopActions.TryFind( "École", 9999, true )
				&& GameManager.GuideActions.Skip( start ).SequenceEqual( ["find École 9999 True"] ),
				"shop SDK checks search term and page before sending" );
			start = GameManager.GuideActions.Count;
			check( !ShopActions.TryBrowseFeatured( 0, false ) && !ShopActions.TryBrowseFeatured( 5, true )
				&& ShopActions.TryBrowseFeatured( 1, false ) && ShopActions.TryBrowseFeatured( 4, true )
				&& GameManager.GuideActions.Skip( start ).SequenceEqual( ["featured 1 False", "featured 4 True"] ),
				"featured SDK sends only pages one through four" );
			start = GameManager.GuideActions.Count;
			check( !ShopActions.TryBrowseVendors( 0, true ) && !ShopActions.TryBrowseVendors( 10000, false )
				&& ShopActions.TryBrowseVendors( 1, false ) && ShopActions.TryBrowseVendors( 9999, true )
				&& GameManager.GuideActions.Skip( start ).SequenceEqual( ["vendors 1 False", "vendors 9999 True"] ),
				"directory SDK bounds and language" );
			start = GameManager.GuideActions.Count;
			check( !ShopActions.TryFindSellers( " pack.item", 1, false ) && !ShopActions.TryFindSellers( "pack.item", 0, false )
				&& !ShopActions.TryFindSellers( "pack.item", 10000, true ) && ShopActions.TryFindSellers( "pack.item", 9999, true )
				&& GameManager.GuideActions.Skip( start ).SequenceEqual( ["sellers pack.item 9999 True"] ), "seller SDK exact ID and pages" );
			var jointStart = GameManager.GuideActions.Count;
			check( !DarkRPNext.Api.InventoryActions.TryRequestJointSellers( "pack.item", "pack.item", 1, false )
				&& !DarkRPNext.Api.InventoryActions.TryRequestJointSellers( "pack.item", "pack.other", 10000, true )
				&& DarkRPNext.Api.InventoryActions.TryRequestJointSellers( "pack.item", "pack.other", 2, true )
				&& GameManager.GuideActions.Skip( jointStart ).SequenceEqual( ["joint pack.item pack.other 2 True"] )
				&& GameManager.PurchaseQuotes.Count == quotes, "joint seller SDK sends only an explicit valid pair and page" );
		}

		internal static void CheckPageFeedback( Action<bool,string> check, Action<string[]> tick )
		{
			Game.ActiveScene = new();
			GameManager.Current = new();
			Connection.Local = new( 910 );
			Connection.All = [Connection.Local];
			InputFocus.Current = InputFocus.Next = null;
			// Retired (Client UI, after R-11 step 7): the old Payments topic tip button (TipButton, RequestNearbyTip) in en, fr
			// and fr-CA. SocialActions.RequestNearbyTip stays covered below.
			var actions = GameManager.GuideActions.Count;
			var reads = GameManager.Pages.Count;
			const int lastShop = int.MaxValue / 3;
			check( !ShopActions.TryBrowse( 0 ) && !ShopActions.TryBrowse( lastShop + 1 )
				&& ShopActions.TryBrowse( lastShop ) && GameManager.Pages.Skip( reads ).SequenceEqual( [("shop", lastShop)] )
				&& !ShopActions.TryBrowseVendor( " pack.stall", 1 ) && !ShopActions.TryBrowseVendor( "pack.stall", 0 )
				&& !ShopActions.TryBrowseVendor( "pack.stall", 9 ) && ShopActions.TryBrowseVendor( "pack.stall", 8 )
				&& !ShopActions.TryBrowseBudget( 0, 1, false ) && !ShopActions.TryBrowseBudget( 1, lastShop + 1, true )
				&& ShopActions.TryBrowseBudget( 1, lastShop, true )
				&& GameManager.GuideActions.Skip( actions ).SequenceEqual( ["pack.stall 8", $"budget 1 {lastShop} True"] ),
				"shop SDK dispatches only exact vendor and bounded page requests" );
			CheckShopSdk( check );
			// c41d3af: CityGuide openers open M-menu rail pages; CityGuideOpenerChecks.cs pins them.
			CheckGuideOpeners( check );
			var pagesBefore = GameManager.Pages.Count;
			var reminderBefore = GameManager.Requests.Count;
			ActivityActions.RequestReminderStatus();
			check( GameManager.Requests.Skip( reminderBefore ).SequenceEqual( ["activitystatus"] ),
				"SDK reminder status requests no acknowledgement" );
			reminderBefore = GameManager.Requests.Count;
			NeedsActions.RequestReminderStatus();
			NeedsActions.RequestReminderStatus( true );
			NeedsActions.SetReminder( true, true );
			NeedsActions.SetReminder( false, true );
			NeedsActions.SetReminder( true );
			NeedsActions.SetReminder( false );
			check( GameManager.Requests.Skip( reminderBefore ).SequenceEqual(
				["remindstatus", "remindstatus fr", "remindon fr", "remindoff fr", "remindon", "remindoff"] ),
				"SDK reminder reads and explicit preference changes retain language and intent" );
			var benefitBefore = GameManager.Requests.Count;
			ActivityActions.RequestRestBenefitStatus();
			check( GameManager.Requests.Skip( benefitBefore ).SequenceEqual( ["restbenefit"] ),
				"explicit SDK benefit status never starts rest" );
			var infoBefore = GameManager.Requests.Count;
			check( !NeedsActions.TryRequestFoodInfo( null ) && !NeedsActions.TryRequestFoodInfo( "Orchardtray.apple" )
				&& !NeedsActions.TryRequestFoodInfo( "orchardtray.apple extra" ) && NeedsActions.TryRequestFoodInfo( "orchardtray.apple" )
				&& !NeedsActions.TryRequestFoodInfo( "orchardtray.apple extra", true )
				&& NeedsActions.TryRequestFoodInfo( "orchardtray.apple", false ) && NeedsActions.TryRequestFoodInfo( "orchardtray.apple", true )
				&& GameManager.Requests.Skip( infoBefore ).SequenceEqual(
					["foodinfo orchardtray.apple", "foodinfo orchardtray.apple", "foodinfofr orchardtray.apple"] ),
				"SDK requests only base food information for one exact ID" );
			var suggestionBefore = GameManager.Requests.Count;
			NeedsActions.RequestFoodSuggestion();
			NeedsActions.RequestFoodSuggestion( false );
			NeedsActions.RequestFoodSuggestion( true );
			check( GameManager.Requests.Skip( suggestionBefore ).SequenceEqual( ["foodsuggest", "foodsuggest", "foodsuggest fr"] ),
				"legacy and explicit SDK suggestions dispatch only the chosen language" );
			var previewBefore = GameManager.Requests.Count;
			check( !NeedsActions.TryRequestFoodPreview( "Apple" ) && !NeedsActions.TryRequestFoodPreview( "orchardtray.apple " + Guid.NewGuid().ToString( "N" ) )
				&& NeedsActions.TryRequestFoodPreview( "orchardtray.apple" )
				&& GameManager.Requests.Skip( previewBefore ).SequenceEqual( ["food orchardtray.apple"] ),
				"SDK food preview accepts only the exact ID without receipt or use" );
			var needsBefore = GameManager.Requests.Count;
			NeedsActions.RequestStatus();
			check( Game.ActiveScene.Guide == null
				&& GameManager.Requests.Skip( needsBefore ).SequenceEqual( ["needs"] ) && GameManager.Pages.Count == pagesBefore,
				"explicit Needs status sends only one command and opens nothing" );
			NeedsActions.RequestStatus( false );
			NeedsActions.RequestStatus( true );
			check( GameManager.Requests.Skip( needsBefore ).SequenceEqual( ["needs", "needs", "needs fr"] ),
				"SDK preserves legacy English and explicit language routing" );
			const int last = int.MaxValue / 4;
			var localizedBefore = GameManager.LocalizedInventoryPages.Count;
			var byLabelBefore = GameManager.LabelPages.Count;
			foreach ( var page in new[] { int.MinValue, -1, 0, last + 1, int.MaxValue } )
				check( !PropertyActions.TryRequestAccessPage( page ) && !CityGuide.TryRequestInventoryPage( page )
					&& !CityGuide.TryRequestInventoryPage( page, true ) && !InventoryActions.TryRequestByLabel( page, true )
					&& GameManager.Pages.Count == pagesBefore, $"invalid SDK page {page} dispatches nothing" );
			foreach ( var page in new[] { 1, last } )
			{
				var prior = GameManager.Pages.Count;
				check( PropertyActions.TryRequestAccessPage( page ) && CityGuide.TryRequestInventoryPage( page )
					&& GameManager.Pages.Skip( prior ).SequenceEqual( [("access", page), ("inventory", page)] )
					&& Game.ActiveScene.Guide == null, $"explicit SDK page {page} dispatches once per endpoint" );
			}
			check( GameManager.LocalizedInventoryPages.Count == localizedBefore
				&& CityGuide.TryRequestInventoryPage( 1, false ) && CityGuide.TryRequestInventoryPage( last, true )
				&& GameManager.LocalizedInventoryPages.Skip( localizedBefore ).SequenceEqual( [(1,false), (last,true)] ),
				"localized SDK pages respect bounds and legacy calls remain separate" );
			check( GameManager.LabelPages.Count == byLabelBefore && InventoryActions.TryRequestByLabel( 1, false )
				&& InventoryActions.TryRequestByLabel( last, true )
				&& GameManager.LabelPages.Skip( byLabelBefore ).SequenceEqual( [(1,false),(last,true)] )
				&& GameManager.LocalizedInventoryPages.Count == localizedBefore + 2,
				"label pages dispatch once per explicit request without also reading ordinal pages" );
			var searchStart = GameManager.LabelSearches.Count;
			var longTerm = new string( 'x', 64 );
			foreach ( var badTerm in new[] { null, "", "  ", "abc\t", longTerm + "x" } )
				check( !InventoryActions.TrySearchByLabel( badTerm, 1, true ), "invalid label query stays local" );
			Application.IsFocused = false;
			try { check( !InventoryActions.TrySearchByLabel( "Aide", 1, true ), "unfocused search stays local" ); }
			finally { Application.IsFocused = true; }
			check( !InventoryActions.TrySearchByLabel( "Aide", 0, true )
				&& !InventoryActions.TrySearchByLabel( "Aide", last + 1, true )
				&& InventoryActions.TrySearchByLabel( "École +", 1, true )
				&& InventoryActions.TrySearchByLabel( longTerm, last, false )
				&& GameManager.LabelSearches.Skip( searchStart ).SequenceEqual( [("École +",1,true),(longTerm,last,false)] )
				&& GameManager.LabelPages.Count == byLabelBefore + 2,
				"literal localized searches preserve page and language without an unfiltered fallback" );
			var lawPages = GameManager.Pages.Count;
			var lawReads = GameManager.GuideActions.Count;
			const int lastIndex = int.MaxValue / 4;
			check( !CivicActions.TryRequestLawIndex( 0 ) && !CivicActions.TryRequestLawIndex( lastIndex + 1 )
				&& !CivicActions.TryRequestLawPage( -1 ) && CivicActions.TryRequestLawIndex( 1 )
				&& CivicActions.TryRequestLawIndex( lastIndex ) && CivicActions.TryRequestLawPage( int.MaxValue )
				&& GameManager.Pages.Skip( lawPages ).SequenceEqual( [("lawIndex",1), ("lawIndex",lastIndex), ("laws",int.MaxValue)] ),
				"law directory bounds are independent of single-law pages" );
			check( !CivicActions.TryRequestLaw( null ) && !CivicActions.TryRequestLaw( "Law" )
				&& !CivicActions.TryRequestLaw( "pack.Law" ) && !CivicActions.TryRequestLaw( " pack.law" )
				&& CivicActions.TryRequestLaw( "pack.law" ) && GameManager.GuideActions.Skip( lawReads ).SequenceEqual( ["law pack.law"] ),
				"only an exact namespaced law ID dispatches once" );
			var jobPages = GameManager.Pages.Count;
			var applications = GameManager.Applications.Count;
			var commands = GameManager.Requests.Count;
			foreach ( var invalid in new[] { 0, -1, last + 1, int.MaxValue } )
				check( !JobActions.TryRequestPage( invalid ) && !JobActions.TryRequestOpenings( invalid )
					&& !JobActions.TryRequestOpenings( invalid, true ) && !JobActions.TryRequestPage( invalid, true )
					&& GameManager.Pages.Count == jobPages, $"invalid optional job page {invalid} rejected" );
			check( JobActions.TryRequestPage( last ) && JobActions.TryRequestOpenings( 1 )
				&& JobActions.TryRequestOpenings( last ) && JobActions.TryRequestOpenings( 1, false )
				&& JobActions.TryRequestOpenings( last, true ) && JobActions.TryRequestPage( 1, false )
				&& JobActions.TryRequestPage( last, true ) && GameManager.Applications.Count == applications
				&& GameManager.Pages.Skip( jobPages ).SequenceEqual(
					[("jobs", last), ("open", 1), ("open", last), ("open", 1), ("open fr", last), ("jobs", 1), ("jobs fr", last)] ), "typed job pages route to distinct endpoints" );
			var briefBefore = GameManager.GuideActions.Count;
			check( !JobActions.TryRequestBrief( "drn.courier" ) && !JobActions.TryRequestBrief( "drn.citizen" )
				&& !JobActions.TryRequestBrief( "harbor.dock_clerk extra" ) && JobActions.TryRequestBrief( "harbor.dock_clerk" )
				&& !JobActions.TryRequestBrief( "drn.citizen", true ) && JobActions.TryRequestBrief( "harbor.dock_clerk", false )
				&& JobActions.TryRequestBrief( "harbor.dock_clerk", true )
				&& GameManager.GuideActions.Skip( briefBefore ).SequenceEqual(
					["brief harbor.dock_clerk", "brief harbor.dock_clerk", "brief harbor.dock_clerk fr"] )
				&& GameManager.Applications.Count == applications, "SDK job brief validates optional ID without applying" );
			var waitBefore = GameManager.GuideActions.Count;
			JobActions.RequestSwitchWait();
			check( GameManager.GuideActions.Skip( waitBefore ).SequenceEqual( ["job_wait"] )
				&& GameManager.Applications.Count == applications && GameManager.Pages.Count == jobPages + 7,
				"explicit SDK wait read does not apply or request another page" );
			JobActions.ReadJobAgenda();
			JobActions.ReadLocalizedJobAgenda( false );
			JobActions.ReadLocalizedJobAgenda( true );
			check( GameManager.Applications.Count == applications && GameManager.Requests.Skip( commands ).SequenceEqual( ["agenda", "agenda", "agenda fr"] ),
				"explicit job reads never apply or automatically request another agenda" );
			var watchBefore = GameManager.Requests.Count;
			check( !JobActions.TryWatchOpening( "drn.citizen" ) && !JobActions.TryWatchOpening( "drn.courier" )
				&& !JobActions.TryWatchOpening( "harbor.dock_clerk extra" ) && JobActions.TryWatchOpening( "harbor.dock_clerk" ),
				"job alert accepts only exact optional IDs" );
			JobActions.RequestOpeningWatch();
			JobActions.CancelOpeningWatch();
			check( GameManager.Requests.Skip( watchBefore ).SequenceEqual( ["watchjob harbor.dock_clerk", "jobwatch", "unwatchjob"] )
				&& GameManager.Applications.Count == applications, "SDK watch and cancellation never apply" );
			var watchOffset = GameManager.WatchRequests.Count;
			foreach ( var invalidJob in new[] { "", "drn.citizen", "drn.courier", "city.job extra", "CITY.job" } )
				check( !JobActions.TryRequestWatchOptions( invalidJob, true ) && !JobActions.TryWatchOpening( invalidJob, false ),
					"localized watches reject invalid and built-in IDs " + invalidJob );
			check( JobActions.TryRequestWatchOptions( "city.job", false ) && JobActions.TryWatchOpening( "city.job", true ),
				"localized options and watch accept an exact optional job" );
			JobActions.RequestOpeningWatch( true );
			JobActions.CancelOpeningWatch( false );
			check( GameManager.WatchRequests.Skip( watchOffset ).SequenceEqual( [
				("options","city.job",false), ("start","city.job",true), ("status","",true), ("stop","",false)] )
				&& GameManager.Applications.Count == applications && GameManager.Requests.Count == watchBefore + 3,
				"localized job watch forwards the exact action and language without legacy fallback or application" );
			var timedBefore = GameManager.Requests.Count;
			check( !JobActions.TryRequestWatchOptions( "drn.citizen" ) && !JobActions.TryWatchFor( "city.job", 0 )
				&& !JobActions.TryWatchFor( "city.job", 3601 ) && !JobActions.TryWatchFor( "city.job extra", 60 )
				&& JobActions.TryRequestWatchOptions( "city.job" ) && JobActions.TryWatchFor( "city.job", 1 )
				&& JobActions.TryWatchFor( "city.job", 3600 ) && GameManager.Requests.Skip( timedBefore ).SequenceEqual(
					["watchoptions city.job", "timedwatch 1 city.job", "timedwatch 3600 city.job"] ),
				"SDK options and timed watch accept only valid IDs and durations" );
			var rightsBefore = GameManager.Requests.Count;
			Connection.Local.IsActive = false;
			check( !PropertyActions.TryRequestMyRights() && GameManager.Requests.Count == rightsBefore,
				"inactive local cannot request property rights" );
			Connection.Local.IsActive = true;
			check( PropertyActions.TryRequestMyRights() && GameManager.Requests.Skip( rightsBefore ).SequenceEqual( ["rp_my_rights"] ),
				"active local requests own rights once" );

			const int maxPage = int.MaxValue / 3;
			var vehicleSearch = GameManager.GuideActions.Count;
			check( !VehicleActions.TryFind( "two  words", 1, false ) && !VehicleActions.TryFind( "van", 0, false )
				&& !VehicleActions.TryFind( "van", 10000, true ) && VehicleActions.TryFind( "École", 9999, true )
				&& GameManager.GuideActions.Skip( vehicleSearch ).SequenceEqual( ["vehicle École 9999 True"] ),
				"vehicle search SDK dispatches only valid terms and pages" );
			var combinedStart = GameManager.CombinedReads.Count;
			check(!VehicleActions.TryFindWithinBudget("cart",-1,1,false)
				&& !VehicleActions.TryFindWithinBudget("cart",0,10000,true)
				&& !ShopActions.TryFindWithinBudget("book",0,1,false)
				&& !ShopActions.TryFindWithinBudget("two  words",1,1,false)
				&& VehicleActions.TryFindWithinBudget("École",0,9999,true)
				&& ShopActions.TryFindWithinBudget("book",1,2,false)
				&& GameManager.CombinedReads.Skip(combinedStart).SequenceEqual([(true,"École",0,9999,true),(false,"book",1,2,false)]),
				"combined search SDK preserves distinct minima and exact localized page arguments");
            var atLimit = new string('é',46) + " x";
            var beforePhrases = GameManager.GuideActions.Count;
            var beforeCombined = GameManager.CombinedReads.Count;
            var purchasesBefore = GameManager.PurchaseQuotes.Count;
            foreach (var invalidPhrase in new[] { " a", "a ", "a  b", "a\tb", "a\nb", "a\u00a0b", "a\"b", atLimit+"x" })
                check(!ShopActions.TryFind(invalidPhrase,1,false) && !VehicleActions.TryFind(invalidPhrase,1,false)
                    && !ShopActions.TryFindWithinBudget(invalidPhrase,1,1,true)
                    && !VehicleActions.TryFindWithinBudget(invalidPhrase,1,1,true),"malformed phrase rejected before sending");
            check(!DarkRPNext.Api.InventorySearch.IsValidTerm(atLimit) && ShopActions.TryFind(atLimit,2,true)
                && VehicleActions.TryFind("Market Cart",3,false) && ShopActions.TryFindWithinBudget("Livre bleu",12,2,true)
                && VehicleActions.TryFindWithinBudget("Market Cart",0,3,false)
                && GameManager.GuideActions.Skip(beforePhrases).SequenceEqual([$"find {atLimit} 2 True","vehicle Market Cart 3 False"])
                && GameManager.CombinedReads.Skip(beforeCombined).SequenceEqual([(false,"Livre bleu",12,2,true),(true,"Market Cart",0,3,false)])
                && GameManager.PurchaseQuotes.Count == purchasesBefore,"catalog phrases retain language, page and ceiling without quoting");
			var fleet = GameManager.VehicleReads.Count;
			check( !VehicleActions.TryRequestBudgetPage( -1, 1, true ) && !VehicleActions.TryRequestPage( 0, false )
				&& VehicleActions.TryRequestPage( 1, false ) && VehicleActions.TryRequestBudgetPage( 0, 2, true )
				&& GameManager.VehicleReads.Skip( fleet ).SequenceEqual( [(1,null,false), (2,0,true)] ),
				"localized vehicle SDK sends language and zero ceiling" );
			var vehiclesBefore = GameManager.Pages.Count;
			foreach ( var invalid in new[] { -1, 0, maxPage + 1, int.MaxValue } )
				check( !VehicleActions.TryRequestBudgetPage( 1, invalid ) && !VehicleActions.TryRequestPage( invalid )
					&& GameManager.Pages.Count == vehiclesBefore, $"SDK rejects invalid vehicle page {invalid}" );
			check( !VehicleActions.TryRequestBudgetPage( -1, 1 ) && GameManager.Pages.Count == vehiclesBefore,
				"negative vehicle budget cannot dispatch" );
			check( VehicleActions.TryRequestBudgetPage( 0, 1 ) && VehicleActions.TryRequestBudgetPage( 4200, maxPage )
				&& VehicleActions.TryRequestPage( maxPage ) && GameManager.Pages.Skip( vehiclesBefore ).SequenceEqual(
					[("budget 0", 1), ("budget 4200", maxPage), ("vehicles", maxPage)] ),
				"SDK vehicle endpoints each dispatch exact budget and page once" );
			CheckCourierActions( check );
			var socialStart = GameManager.Requests.Count;
			check( !DarkRPNext.Api.SocialActions.TryRequestGesture( "wave extra" )
				&& !DarkRPNext.Api.SocialActions.TryRequestCharacterName( " Ana" )
				&& GameManager.Requests.Count == socialStart, "typed social actions reject invalid inputs locally" );
			SocialActions.RequestAvailableGestures();
			check( GameManager.Requests.Skip( socialStart ).SequenceEqual( ["gestures"] ),
				"typed gesture listing sends one read and performs nothing" );
			socialStart = GameManager.Requests.Count;
			SocialActions.RequestNameVisibility();
			SocialActions.SetNameHidden( true );
			SocialActions.SetNameHidden( false );
			SocialActions.UseDefaultNameVisibility();
			check( GameManager.Requests.Skip( socialStart ).SequenceEqual( ["namevisibility", "namevisibility hide", "namevisibility show", "namevisibility default"] ),
				"visibility status, explicit overrides and reset each send their exact command once" );
			socialStart = GameManager.Requests.Count;
			SocialActions.RequestClearCharacterName();
			SocialActions.RequestDieRoll();
			DarkRPNext.Api.SocialActions.RequestNearbyIdentity();
			DarkRPNext.Api.SocialActions.RequestMyCharacterName();
			DarkRPNext.Api.SocialActions.RequestNearbyTip();
			check( DarkRPNext.Api.SocialActions.TryRequestGesture( "wave" )
				&& DarkRPNext.Api.SocialActions.TryRequestCharacterName( "Éloïse Roy" )
				&& GameManager.Requests.Skip( socialStart ).SequenceEqual(
					["clearname", "roll", "who", "name", "tip", "gesture wave", "name Éloïse Roy"] ),
				"typed social requests send exact commands without payment confirmation" );
			ToggleTopics();
			GameManager.Current.CheckGestureDelivery( check );
			GameManager.Current.CheckDiscardNotice( check );
			GameManager.Current.CheckQuickCountLookup( check );
			GameManager.Current.CheckDiscardObserver( check );
			var inspectionStart = GameManager.GuideActions.Count;
			PropertyActions.RequestInspection();
			PropertyActions.RequestInspection( false );
			PropertyActions.RequestInspection( true );
			check( GameManager.GuideActions.Skip( inspectionStart ).SequenceEqual( ["inspect", "inspect False", "inspect True"] ),
				"legacy inspection and explicit SDK languages use distinct requests" );
			var budgetStart = GameManager.GuideActions.Count;
			check( !PropertyActions.TryBrowseBudget( 0, 1, false ) && !PropertyActions.TryBrowseBudget( 1, 9, true )
				&& PropertyActions.TryBrowseBudget( 50, 8, true )
				&& GameManager.GuideActions.Skip( budgetStart ).SequenceEqual( ["property budget 50 8 True"] ),
				"property budget SDK permits only positive ceilings and bounded pages" );
			var listStart = GameManager.GuideActions.Count;
			check( !PropertyActions.TryBrowseProperties( 0, false ) && !PropertyActions.TryBrowseProperties( 9, true )
				&& PropertyActions.TryBrowseProperties( 1, false ) && PropertyActions.TryBrowseProperties( 8, true )
				&& GameManager.GuideActions.Skip( listStart ).SequenceEqual( ["properties 1 False", "properties 8 True"] ),
				"property directory SDK validates before dispatch" );
			// Retired (R-11 step 3, Client UI): the English and French Property inspection click (InspectDoor) on the old Property topic.
			// Retired (Client UI, after R-11 step 7): the nominate half (Nominate, NominateButton); no game entry point reaches it.
			foreach ( var action in new[] { "ballot" } )
			{
				if ( Game.ActiveScene.Guide == null ) ToggleTopics(); // R-11 step 3: the retired calls above no longer leave it open
				Game.ActiveScene.Guide.CheckCivicTab( check, action );
			}
			// Retired (R-11 step 2, Client UI): keyboard browse on the old Inventory, Vehicles and Laws topic pages (B, PGDN), its
			// finder-focus block, requested and reconnect feedback, and retry after a lost session (Docs/QA/CityHelpRetirement.md).
			// The shell pages read their own data; the old topic views last one frame before RouteRailTopic moves them.
		}

		internal bool ReconnectHint => ActionError == GuideFeedback.Reconnect;

		// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the old Shop purchase review and quote (ReviewPurchase, FinishPurchase,
		// QuoteProduct, catalogue switch, restock limits) and CaptureShop. DrnShopPage owns buying.
		// Retired (Client UI, after R-11 step 7): CaptureFirstPage and its CanRequestPage gate on the old Voting topic page.

		// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the header Notices link, the payment link, the command list toggle,
		// CaptureReport and RenderInspection.
	}
}

static class GuideChecks
{
	internal static void Run( Action<bool, string> check, Action<string[]> tick )
	{
		var scene = Game.ActiveScene;
		// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the old Shop product draft (RenderProduct, TakeProductId) and the
		// Property inspection click (RenderInspection, TakeInspection), with their Enter, Escape, focus and session guards.

		// Retired c82e051: the Inventory, Property and Shop topic bodies these source checks pinned were deleted;
		// DrnInventoryPage, DrnPropertyPage and DrnShopPage replace them (Docs/QA/CityHelpRetirement.md).
		// d4baa0a: the Reports body (report button, Reports3160 bindings) is deleted with the topic.
		// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): CaptureReport drove DrnMenuShell.OpenReport;
		// new reports are a form on the Reports rail page (DrnReportsPage).

		// Retired c82e051: the Inventory, Shop, Property, Payments and Voting body checks that stood here (bag tiles, restock,
		// discard receipts, sellers, quick slots, vehicle and property budgets, keyed body controls); see CityHelpRetirement.md.
		// Retired e2f965e: the old Shop body (product quote form and typed confirmation markup) was deleted from DrnMenuShell.razor.
		// Pin that no old Shop body can quote or confirm a purchase; the Shop rail page (DrnShopPage) owns buying now.
		var guideMarkup = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnMenuShell.razor" ) );
		check( !guideMarkup.Contains( "GameManager.QuotePurchase" ) && !guideMarkup.Contains( "GameManager.ConfirmPurchase" )
			&& !guideMarkup.Contains( "QuoteProduct(" ) && !guideMarkup.Contains( "FinishPurchase(" ),
			"DrnMenuShell.razor draws no old Shop quote or purchase confirmation" );
		CheckNavigation( check, tick );
	}

	private static void CheckNavigation( Action<bool, string> check, Action<string[]> tick )
	{
		var scene = Game.ActiveScene;
		// Retired (R-11 step 3, Client UI): CheckPurchaseReview, CheckQuoteTab and CheckHeaderTab (old Shop review and header links).
		var before = (GameManager.Requests.Count, GameManager.Quotes.Count);
		bool NoChild() => scene.Other == null; // 284e293: a plain OtherOverlay stands in for the retired CityNotices (itself the JobPicker stand-in)
		DrnMenuShell.ToggleTopics();
		scene.Guide.GameObject.DuringDestroy = () => GameManager.Current = new();
		OtherOverlay.Toggle();
		check( scene.Guide == null && NoChild(), "direct menu rejects replacement during teardown" );
		var owner = Connection.Local;
		var identity = (owner.Id, owner.SteamId, owner.IsActive);
		check( CityOverlay.HasLiveRecipient( GameManager.Current, owner.Id ), "navigation begins with an admitted guide owner" );
		// The editor dev session lets only the editor host stand in for a client; it never admits a host elsewhere.
		var devSaved = (DarkRPNext.DrnDevSession.Enabled, Application.IsEditor, Networking.IsHost);
		Networking.IsHost = true;
		foreach ( var (enabled, editor) in new[] { (false, false), (true, false), (false, true) } )
		{
			DarkRPNext.DrnDevSession.Enabled = enabled;
			Application.IsEditor = editor;
			check( !DarkRPNext.DrnDevSession.Active && !CityOverlay.HasSession( GameManager.Current, owner.Id ),
				$"a host is no client without the editor dev session (enabled {enabled}, editor {editor})" );
		}
		DarkRPNext.DrnDevSession.Enabled = Application.IsEditor = true;
		check( DarkRPNext.DrnDevSession.Active && CityOverlay.HasSession( GameManager.Current, owner.Id ),
			"the editor host with rp_dev_session 1 stands in for the client" );
		check( !CityOverlay.HasSession( GameManager.Current, Guid.NewGuid() ),
			"the editor dev session still admits only the local recipient" );
		Application.IsDedicatedServer = true;
		check( !DarkRPNext.DrnDevSession.Active && !CityOverlay.HasSession( GameManager.Current, owner.Id ),
			"the editor dev session is off on a dedicated server" );
		Application.IsDedicatedServer = false;
		(DarkRPNext.DrnDevSession.Enabled, Application.IsEditor, Networking.IsHost) = devSaved;
		check( CityOverlay.HasLiveRecipient( GameManager.Current, owner.Id ), "the admitted owner is restored after the dev session checks" );
		foreach ( var change in new[] { "account", "recipient", "inactive" } )
		{
			void ChangeOwner()
			{
				if ( change == "account" ) owner.SteamId = new( identity.SteamId.Value + 1 );
				else if ( change == "recipient" ) owner.Id = Guid.NewGuid();
				else owner.IsActive = false;
			}
			// Retired 7414953: the guide Jobs link opens the Jobs rail page, so its JobPicker Back and Escape paths are gone.
			foreach ( var path in new[] { "switch" } )
			{
				try
				{
					DrnMenuShell.ToggleTopics();
					scene.Guide.GameObject.DuringDestroy = ChangeOwner;
					OtherOverlay.Toggle();
					check( ReferenceEquals( Connection.Local, owner ) && (owner.Id, owner.SteamId, owner.IsActive) != identity
						&& scene.Guide == null && NoChild() && !Input.EscapePressed,
						path + " cannot transfer navigation after same-connection change of " + change );
				}
				finally { (owner.Id, owner.SteamId, owner.IsActive) = identity; }
			}
		}

		// Retired 7414953: "new notices overlay wins during navigation"; the Jobs link now stays in the menu (rail page).
		check( before == (GameManager.Requests.Count, GameManager.Quotes.Count), "navigation sends no job or payment request" );
	}
}
