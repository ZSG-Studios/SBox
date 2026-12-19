using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>City guide and explicit player requests for the local play scene.</summary>
public partial class DrnMenuShell : CityOverlay
{
	private TextEntry TopicFinder { get; set; }
	private int finderRevision;

	private void ResetFinder()
	{
		if ( !TopicFinder.IsValid() || string.IsNullOrEmpty( TopicFinder.Text ) ) return;
		TopicFinder.Text = "";
		finderRevision++;
		TopicFinder.ClearUndoHistory();
	}

	// INT-443: the home and topic layouts bind exclusive branches that can flip in one render.
	// Each branch captures its own panel; a retired branch's clearer must not null the live capture.
	private Panel homeCloseButton;
	private Panel topicCloseButton;
	private Panel CloseButton
	{
		get => atHome ? homeCloseButton : topicCloseButton;
		set
		{
			if ( value == null ) return;
			if ( atHome ) homeCloseButton = value; else topicCloseButton = value;
		}
	}
	private Panel JobsLink { get; set; }
	private (TopicVisit Visit, string Id)? paymentRecipient;
	internal enum Link
	{
		Jobs, Notices, Payment, Agenda, ChallengeStatus, Collection, Needs, Rest, StopRest, RestStatus, RestBenefit,
		Food, FoodPreview, FoodSuggestion, ReminderStatus, ReminderOn, ReminderOff, FoodValue, Inspect, ChatRanges, Yell, Whisper, Aside, Activity, Clinic, ClinicDirectory,
		CollectionSources, PreferredTint, LightTint, Uniform, CurrentUniform, ReportBrowse, ReportPersonal, ReportProgress, SavedJob, StaffUpdates
	}
	private Link? restoreLink;
	private const int Jobs = 0, Courier = 1, Inventory = 3, Shop = 4, Property = 5, Voting = 6, Reports = 7, Payments = 8;
	private int lawPage = 1;
	private int jobPage = 1;
	private int inventoryPage = 1;
	private int shopPage = 1;
	private int vehiclePage = 1;
	private bool vehicles;
	private readonly record struct BudgetView( string Price, int Page, int Revision );
	private readonly record struct CombinedFilter( bool Vehicles, InventoryQuery Search, BudgetView Budget, int Page, int Revision );
	private CombinedFilter CombinedDraft => new( vehicles, vehicles ? vehicleQuery : shopQuery,
		vehicles ? budget : shopBudget, combinedPage, combinedRevision );
	private int combinedPage = 1;
	private int combinedRevision;
	private GuideFeedback? combinedHint;
	private Panel CombinedRead { get; set; }
	private BudgetView budget = new( "", 1, 0 );
	private TextEntry BudgetEntry { get; set; }
	private BudgetView shopBudget = new( "", 1, 0 );
	private int Page => topic switch
	{
		Jobs => jobPage,
		Voting => lawPage,
		Inventory => inventoryPage,
		Shop when vehicles => vehiclePage,
		_ => shopPage
	};
	private enum GuideFeedback { Connect, Reconnect, Requested, InvalidId, InvalidBudget, InvalidDoor, DoorSelected, Spawn, NameChanged, FoodExpired, FoodSent, MealTimeout, DepletedTimeout, LockTimeout, BatchResult, CardTimeout, CardExpired, NamePending }
	private GuideFeedback? BrowseHint { get; set; }
	private int topic;
	private Panel ProtectHeldButton { get; set; }
	private Panel ProtectDelistedButton { get; set; }
	private Panel UnlockDelistedButton { get; set; }
	private Panel CancelDelistedUnlock { get; set; }
	private Panel ConfirmDelistedUnlock { get; set; }
	private Panel CancelDelistedButton { get; set; }
	private Panel ConfirmDelistedButton { get; set; }
	private Panel ReviewDepletedButton { get; set; }
	private Panel ConfirmDepletedButton { get; set; }
	private sealed record DepletedPreview( TopicVisit Source, (int Page, int Revision) Cursor, DiscardStack Stack,
		Guid Nonce, double Deadline, Guid Token = default, int? Count = null, int Draft = 0, string Language = null );
	private DepletedPreview depletedReview;
	private (int Page, int Revision) protectedCursor = (1, 0);
	private (int Page, int Revision) unprotectedCursor = (1, 0);
	private Panel UnprotectedPicker { get; set; }
	private GuideFeedback? protectedHint;
	private Panel SeatsButton { get; set; }
	private Panel LocateRideButton { get; set; }
	private Panel LocateParkedButton { get; set; }
	private Panel ParkedCapacityButton { get; set; }
	private bool RideReadButton( Panel button ) => button != null &&
		(button == SeatsButton || button == LocateRideButton || button == LocateParkedButton ||
		 button == ParkedCapacityButton || button == NearestButton || button == NearestParkedButton);
	private enum RideQuery { Seats, Nearest, ActiveLocation, ParkedLocation, ParkedCapacity, NearestParked }
	private RideQuery rideQuery;
	private Panel NearestButton { get; set; }
	private Panel NearestParkedButton { get; set; }
	private Panel ActiveSeatList { get; set; }
	private Panel ParkedSeatList { get; set; }
	private GuideFeedback? seatListHint;
	private (bool Parked, int Page, int Passengers)? seatListScope;
	private bool SeatListButton( Panel button ) => button != null && (button == ActiveSeatList || button == ParkedSeatList);
	private int passengersNeeded = 1;
	private string matchedRide;
	private string rideModel;
	private string rideId = "";
	private int rideRevision;
	private IDisposable rideRequest;
#if !SERVER
	private Func<bool> rideCurrent;
#endif
	private enum RideState { Invalid, Offline, Waiting, Retry, Unavailable, Ready }
	private RideState? rideState;

	private void ClearRide( RideState? next = null )
	{
		ClearTitleChoices();
		rideRevision++;
#if !SERVER
		rideCurrent = null;
#endif
		seatListHint = null;
		seatListScope = null;
		if ( SeatListButton( pendingResultButton ) ) pendingResultButton = resultOrigin = null;
		rideState = next;
		if ( next != RideState.Retry ) rideQuery = default;
		matchedRide = null;
		rideModel = null;
		rideRequest?.Dispose();
		rideRequest = null;
		if ( RideReadButton( pendingResultButton ) || pendingResultButton != null && modelPage?.IsRideButton( pendingResultButton ) == true ) pendingResultButton = resultOrigin = null;
	}

#if !SERVER
#endif

	private Panel GarageRoomButton { get; set; }
	private enum GarageRoomState { Waiting, Ready, Retry, Reconnect }
	private GarageRoomState? garageRoomState;
	private int garageRoomRevision;
	private Func<bool> garageRoomValid;
	private IDisposable garageRoomRequest;
	private double garageRoomDeadline;
	private (int Active, int Parked) garageRoomCounts { get; set; }

	private void ClearGarageRoom( GarageRoomState? next = null )
	{
		garageRoomRevision++;
		garageRoomState = next;
		garageRoomValid = null;
		garageRoomCounts = default;
		garageRoomDeadline = 0;
		if ( pendingResultButton == GarageRoomButton ) pendingResultButton = resultOrigin = null;
		garageRoomRequest?.Dispose();
		garageRoomRequest = null;
	}

#if !SERVER
#endif
	private Panel CapacityButton { get; set; }
	private Panel InventorySpaceButton { get; set; }
	private sealed class InventorySpaceCheck
	{
		internal TopicVisit Source { get; init; }
		internal double Deadline { get; } = RealTime.NowDouble + 10;
		internal IDisposable Request { get; set; }
		internal (long Units, int Stacks, int UnitLimit, int StackLimit, int PerStack)? Values { get; set; }
	}

	private InventorySpaceCheck inventorySpace;
	private int inventorySpaceRevision;
	private bool spaceRetry;
	private bool spaceOffline;

	private Panel HeldSpaceButton { get; set; }
	private Panel PairSpaceButton { get; set; }
	private sealed class HeldSpaceCheck
	{
		internal TopicVisit Source { get; init; }
		internal DiscardStack Stack { get; init; }
		internal int Draft { get; init; }
		internal double Deadline { get; } = RealTime.NowDouble + 10;
		internal IDisposable Request { get; set; }
		internal RestockFirst First { get; init; }
		internal (int? Held, long Additional)? Values { get; set; }
		internal bool Expired { get; set; }
		public Panel CorrectTarget { get; set; }
		public Panel EditExpired { get; set; }
		internal bool Retry { get; set; }
	}

	private HeldSpaceCheck heldSpace;

	private void ClearHeldSpace()
	{
		var old = heldSpace;
		heldSpace = null;
		if ( pendingResultButton == HeldSpaceButton || pendingResultButton == PairSpaceButton ) pendingResultButton = resultOrigin = null;
		old?.Request?.Dispose();
	}

	private void ClearInventorySpace()
	{
		ClearHeldSpace();
		var old = inventorySpace;
		inventorySpace = null;
		inventorySpaceRevision++;
		spaceRetry = spaceOffline = false;
		if ( pendingResultButton == InventorySpaceButton ) pendingResultButton = resultOrigin = null;
		old?.Request?.Dispose();
	}
	private Panel MealChoiceButton { get; set; }
	private sealed class MealChoice
	{
		internal readonly Guid Request = Guid.NewGuid();
		internal readonly double Deadline = RealTime.NowDouble + 10;
		internal TopicVisit Source { get; init; }
		internal string Language { get; init; }
		internal int Draft { get; init; }
		internal TextEntry Field { get; init; }
		internal HeldPage Picker { get; init; }
		internal int SlotRevision { get; init; }
		internal string Id;
		internal int Gain;
	}
	private MealChoice mealChoice;
	private GuideFeedback? mealHint;
	private int suggestionRevision;
	// Inventory paging replaces the visit. Keep the local ID in its editor across page changes.
	private TextEntry InventoryEntry { get; set; }
	private TextEntry InventorySearchEntry { get; set; }
	private sealed class QuickCount
	{
		internal TopicVisit Source;
		internal IDisposable Request;
		internal bool Waiting = true;
		internal bool Unavailable;
		internal int? Value;
	}

	private int quickCountRevision;
	private sealed class AffordableCheck
	{
		internal QuickReview Trio;
		internal IDisposable Request;
		internal double Deadline;
		internal QuickSlot[] Slots;
		internal bool Unavailable;
	}
	private AffordableCheck affordable;
	private int affordableRevision;

	private void RetireAffordable()
	{
		if ( affordable == null ) return;
		var request = affordable.Request;
		affordable = null;
		affordableRevision++;
		request?.Dispose();
	}
	private sealed record EmptyQuickSlot( QuickSlot First, QuickSlot Second, QuickSlot Third, QuickSlot Slot, int Counts );
	private EmptyQuickSlot firstEmpty;
	private QuickCount quickRefresh;
	private sealed record QuickSlot( int Number, string Id = null )
	{
		internal Panel Assign { get; set; }
		internal Panel Clear { get; set; }
		internal Panel Recall { get; set; }
		internal Panel UnlockChoice { get; set; }
		internal Panel ShopButton { get; set; }
		internal Panel Affordable { get; set; }
		internal Panel LowerTotal { get; set; }
		internal Panel RaiseTotal { get; set; }
		internal int DesiredTotal { get; set; } = 1;
		internal Panel Check { get; set; }
		internal QuickCount LastCheck { get; set; }

		internal void ForgetCount()
		{
			var previous = LastCheck;
			LastCheck = null;
			previous?.Request?.Dispose();
		}
		internal Panel CopyToOther { get; set; }
		internal Panel MoveToOther { get; set; }
		internal Panel[] UpdateOther { get; } = new Panel[3];
		internal Panel Move { get; set; }
	}

	private readonly QuickSlot[] quickSlots = [new( 1 ), new( 2 ), new( 3 )];
	// The inactive set stores no live rows, requests, counts or review tokens.
	private readonly (string Id, int Total)[] otherQuickSet = new (string, int)[3];
	private bool secondQuickSet;
	private bool previousQuickPrefill;
	private TopicVisit quickOwner;
	private QuickSlot moveFrom;
	private TopicVisit moveVisit;
	private string confirmedHeldId;
	// Food and protected rows do not create discard drafts. Their last count is display only.
	private (TopicVisit Source, string Id, int Revision, int Count, bool Food, int? UnprotectedPage)? pickedRowDisplay;
	private int quickRevision;
	private sealed record QuickUndo( int Number, string Id, int DesiredTotal, int Revision );
	private QuickUndo quickUndo;
	private sealed record QuickReview( TopicVisit Visit, QuickSlot First, QuickSlot Second, QuickSlot Third, string Language, InventoryQuery Query, int Revision );
	
	private sealed record QuickUnlockSelection( QuickReview Slots, int Mask )
	{
		internal bool Includes( QuickSlot slot ) => (Mask & (1 << (slot.Number - 1))) != 0;
		internal string Product( QuickSlot slot ) => Includes( slot ) ? slot.Id : "";
		internal int Count => (Includes( Slots.First ) ? 1 : 0) + (Includes( Slots.Second ) ? 1 : 0) +
			(Includes( Slots.Third ) ? 1 : 0);
	}
	private QuickUnlockSelection quickUnlock;
	private int quickUnlockRevision;
	private Panel QuickUnlockButton { get; set; }
	private GuideFeedback? quickUnlockHint;
	private int? shortRestockFailedAt;
	private Panel ReviewQuickButton { get; set; }
	private sealed record QuickFoodPair( QuickSlot First, QuickSlot Second )
	{
		internal Panel RoomButton { get; set; }
		internal Panel SellersButton { get; set; }
		internal Panel Previous { get; set; }
		internal Panel Next { get; set; }
		internal int SellerPage { get; set; } = 1;
		internal Panel Button { get; set; }
	}

	private readonly List<QuickFoodPair> foodPairs = new();
	private QuickFoodPair comparedPair { get; set; }
	private readonly record struct InventoryQuery( string Text, int Page, int Revision );
	private InventoryQuery inventoryQuery = new( "", 1, 0 );
	private InventoryQuery lowStock = new( "1", 1, 0 );
	private Panel LabelTotalsButton { get; set; }
	private TextEntry LowStockEntry { get; set; }
	private Panel ProtectLowButton { get; set; }
	private Panel ProtectHighButton { get; set; }
	private Panel UnlockHighButton { get; set; }
	private IDisposable highUnlockRead;
	private Panel UnlockLowButton { get; set; }
	private GuideFeedback? lowStockHint;
	private InventoryQuery shopQuery = new( "", 1, 0 );
	private InventoryQuery vehicleQuery = new( "", 1, 0 );
	private Panel OwnerTitlePick { get; set; }
	private Panel OwnerTitleCounts { get; set; }
	private Panel OwnerTitlePickActive { get; set; }
	private Panel OwnerTitlePickParkedSeats { get; set; }
	private Panel OwnerTitlePickSeats { get; set; }
	private Panel OwnerTitlePickParked { get; set; }

	private bool IsTitlePicker( Panel button ) =>
		button != null && (button == OwnerTitlePickParkedSeats || button == OwnerTitlePickSeats || button == OwnerTitleCounts || button == OwnerTitlePick || button == OwnerTitlePickActive || button == OwnerTitlePickParked);
	private sealed record TitleChoices( TopicVisit Source, InventoryQuery Query, string Language, int RideRevision,
		string Draft, Func<bool> SameGarage, bool? NearestParked = null, int? Passengers = null )
	{
		internal (int Active, int Parked)? Counts;
		internal readonly double Deadline = RealTime.NowDouble + 10;
		internal readonly Panel[] Buttons = new Panel[3];
		internal string[] Ids;
		internal bool Expired;
	}
	private TitleChoices titleChoices;
	private IDisposable titleRead;

	private void ClearTitleChoices()
	{
		titleChoices = null;
		titleRead?.Dispose();
		titleRead = null;
		if ( IsTitlePicker( pendingResultButton ) ) pendingResultButton = resultOrigin = null;
	}

	private TextEntry VehicleSearchEntry { get; set; }
	private string InventoryDraft => InventoryEntry?.Text ?? "";
	private int inventoryRevision;
	private enum HeldMode { Id, Protected, Label, Delisted, ServerProtected, Candidates }
	private HeldMode heldMode;
	private bool labelHeld => heldMode == HeldMode.Label;
	private bool protectedIdFilled;
	private bool serverProtectedIdFilled;
	private string depletedSelection;
	private TextEntry HeldFilterEntry { get; set; }

	private string heldFilter = "";
	private bool CurrentHeldFilter => (HeldFilterEntry?.Text ?? "") == heldFilter;
	private HeldPage currentHeldPage;
	private int stackScopeRevision;
	private HeldPage heldPage
	{
		get => currentHeldPage;
		set
		{
#if !SERVER
			if ( currentHeldPage?.ProtectionDraft != null )
				GameManager.UnprotectedChoicesReply -= ReceiveUnprotectedChoices;
#endif
			if ( !ReferenceEquals( currentHeldPage, value ) )
			{
				stackScopeRevision++;
				ClearStackLocks();
			}
			currentHeldPage = value;
		}
	}

	private sealed class HeldPage
	{
		internal Guid RequestId { get; init; } = Guid.NewGuid();
		internal double Deadline { get; init; } = RealTime.NowDouble + 10;
		internal bool TimedOut;
		internal bool FoodOnly;
		internal bool FilterPaused;
		internal (string Id, string Text, int Revision, bool Retry)? RestockTarget;
		public Panel ResetEmptyFilter { get; set; }
		public Panel BrowseShop { get; set; }
		public Panel CountLink { get; set; }
		internal QuickSlot Slot;
		internal LockPage Reclaim;
		internal int LowMaximum;
		internal InventoryQuery? TagQuery;
		internal (string Id, string Draft, int Revision)? Exact;
		internal (string Id, int Draft, int Protection, DiscardStack Stack)? ProtectionDraft { get; init; }
		internal int ProtectionPageRevision { get; init; }
		internal string ProtectionLanguage { get; init; }
		internal HeldMode Mode;
		internal bool ProtectedOnly => Mode == HeldMode.Protected;
		internal bool? LabelFrench;
		internal TopicVisit Source;
		internal int Page;
		internal HeldItem[] Items;

		// Preserve the original request window but retire the previous row callbacks.
		internal HeldPage Resume( TopicVisit source ) => new()
		{
			Source = source, Page = Page, Items = Items, FoodOnly = FoodOnly, FilterPaused = FilterPaused, RestockTarget = RestockTarget, Exact = Exact, Slot = Slot, LowMaximum = LowMaximum, TagQuery = TagQuery, Mode = Mode, LabelFrench = LabelFrench,
			ProtectionDraft = ProtectionDraft, ProtectionPageRevision = ProtectionPageRevision, ProtectionLanguage = ProtectionLanguage,
			RequestId = RequestId, Deadline = Deadline, TimedOut = TimedOut
		};
	}

	private sealed class HeldItem
	{
		internal string Id;
		internal int Count;
		public Panel Button { get; set; }
	}
	private GuideFeedback? stackDetailsHint;
	private GuideFeedback? protectionHint;
	private int protectionRevision;
	private GuideFeedback? foodHint;
	private (object Editor, int Revision, string Id, int? Count)? foodSnapshot;
	private MealRequest pendingFood;
	private sealed class MealRequest
	{
		internal readonly Guid RequestId = Guid.NewGuid();
		// Start locally before dispatch so transit never extends the host's 30-second window.
		internal readonly double Expires = RealTime.NowDouble + 30;
		internal object Editor;
		internal int Revision;
		internal string ProductId;
		internal Guid Receipt;
		internal int Gain;
	}
	private Panel pendingResultButton;
	private Panel resultOrigin;
	private bool revealBrowse;
	private bool ReadingPage => topic is Inventory or Voting || (topic == Shop && vehicles);
	private Panel browseScrollOrigin;
	private Panel pageReturnFocus;
	private sealed class NominateControls
	{
		public Panel Button { get; set; }
	}
	private int lawIndexPage = 1;

	private sealed record LawChoices( TopicVisit Source, TextEntry Field, string Draft, string Language,
		int Page, double Deadline, string[] Ids = null, LawChoiceIssue? Issue = null );
	private enum LawChoiceIssue { StartFailed, Timeout, Expired }
	private IDisposable lawChoiceRequest;
	private LawChoices lawChoices;
	private int lawChoiceRevision;
	private bool lawChoiceOffline;
	private Panel LawChoiceLoad { get; set; }

	private void ClearLawChoices()
	{
		lawChoices = null;
		var handle = lawChoiceRequest;
		lawChoiceRequest = null;
		handle?.Dispose();
		lawChoiceOffline = false;
		lawChoiceRevision++;
		if ( pendingResultButton == LawChoiceLoad ) pendingResultButton = resultOrigin = null;
	}
	private sealed class UniformCopyControls
	{
		public Panel Copy { get; set; }
	}
	private (int Uniform, int Tint, UniformCopyControls Controls) copyUniformControls;
	private (Func<bool> Current, Func<bool> Open, string Hue, int Tint)? previewCurrentUniform { get; set; }
	private enum UniformFeedback { Checking, Match, Different, Unavailable, Reconnect, Requested, Refused, Accepted, Unconfirmed }
	private UniformFeedback? currentUniformHint;
	private int currentUniformRevision;
	private Func<bool> currentUniformValid;
	private IDisposable currentUniformRequest;
	private Func<bool> pendingUniformWear;

	private void ClearCurrentUniform()
	{
		currentUniformRevision++;
		copyUniformControls = default;
		currentUniformValid = null;
		pendingUniformWear = null;
		previewCurrentUniform = null;
		currentUniformHint = null;
		currentUniformRequest?.Dispose();
		currentUniformRequest = null;
	}

	private int tintSlot = 1;
	private int tintRevision = 0;

	private DarkRPNext.Api.AppearancePreset? PreferredTint()
	{
#if !SERVER
		if ( DarkRPNext.Api.AppearancePresets.TryGetPreferred( tintSlot, out var preset ) ) return preset;
#endif
		return null;
	}

	private readonly record struct FavoritePair( DarkRPNext.Api.AppearancePreset? First, DarkRPNext.Api.AppearancePreset? Second, int Revision );

#if !SERVER
#endif

	private sealed class FavoriteCheck
	{
		public FavoritePair? Pair { get; init; }
		public bool? SecondAllowed { get; set; }
		public Func<bool> SameOutfit { get; init; }
		public Func<bool> Current { get; init; }
		public IDisposable Request { get; set; }
		public double Deadline { get; } = RealTime.NowDouble + 10;
		public bool? Allowed { get; set; }
		public int Wait { get; set; }
	}

	private FavoriteCheck favoriteCheck;

	private void ClearFavoriteCheck()
	{
		if ( favoriteCheck is not { } check ) return;
		favoriteCheck = null;
		tintRevision++;
		check.Request?.Dispose();
	}

#if !SERVER
#endif
#if !SERVER
#endif
	private GuideFeedback? personalIssue;
	private Panel ReportButton
	{
		get => visit?.ReportButton;
		set { if ( visit != null ) visit.ReportButton = value; }
	}
	private Panel AlertsStatusButton { get; set; }
	private Panel AlertsOnButton { get; set; }
	private Panel AlertsOffButton { get; set; }
	private GuideFeedback? alertsHint;
	private bool AlertButton( Panel button ) => button != null && (button == AlertsStatusButton || button == AlertsOnButton || button == AlertsOffButton);
	private int receiptPage = 1;
	private int pendingReceiptPage = 1;
	private ReportReturn reportReturn;

	// Keep private text out of the bookmark's generated string and out of static state.
	internal sealed class ReportReturn
	{
		private readonly TopicVisit owner;
		private readonly ReceiptDirectory directory;
		private readonly int open, closed, pending, withdrawn;
		private string receipt, note, noteReceipt;
		private readonly bool retained;

		internal ReportReturn( DrnMenuShell guide )
		{
			owner = guide.visit;
			directory = guide.directory;
			open = guide.receiptPage;
			closed = guide.closedReceiptPage;
			withdrawn = guide.withdrawnReceiptPage;
			pending = guide.pendingReceiptPage;
			receipt = guide.ReportProgressEntry.Text ?? "";
			retained = guide.RetainedSelection;
			// A submitted draft belongs only to the mounted receipt editor.
			note = guide.requestedReceipt == null ? guide.ClarificationEntry.Text ?? "" : "";
			noteReceipt = note.Length > 0 ? guide.noteReceipt : null;
		}

		internal bool Current( Scene scene ) => receipt != null && owner.IsCurrent( scene );

		internal bool CanStageReceipt( Scene scene, string id ) =>
			Current( scene ) && ExactReceipt( id ) &&
			((receipt.Length == 0 && string.IsNullOrEmpty( note )) ||
				string.Equals( receipt, id, StringComparison.OrdinalIgnoreCase ));

		internal bool StageReceipt( Scene scene, string id )
		{
			if ( !CanStageReceipt( scene, id ) ) return false;
			receipt = id;
			return true;
		}

		private string advice;

		internal bool StageAdvice( Scene scene, string id, string topic )
		{
			if ( topic is not ("inventory" or "garage" or "appearance" or "jobs") || !StageReceipt( scene, id ) ) return false;
			advice = topic;
			return true;
		}

		internal string TakeAdvice( Scene scene )
		{
			var topic = advice;
			advice = null;
			return Current( scene ) ? topic : null;
		}

		internal void RestoreFields( DrnMenuShell guide )
		{
			var field = guide.ReportProgressEntry;
			var clarification = guide.ClarificationEntry;
			if ( !field.IsValid() || !clarification.IsValid() ) return;
			guide.reportReturn = null;
			if ( Current( guide.Scene ) && guide.visit?.IsCurrent( guide.Scene ) == true &&
				string.IsNullOrEmpty( field.Text ) && string.IsNullOrEmpty( clarification.Text ) )
			{
				guide.directory = directory;
				guide.receiptPage = open;
				guide.closedReceiptPage = closed;
				guide.withdrawnReceiptPage = withdrawn;
				guide.retainedReceipt = retained ? receipt : null;
				guide.pendingReceiptPage = pending;
				field.Text = receipt;
				field.ClearUndoHistory();
				clarification.Text = note;
				clarification.ClearUndoHistory();
				guide.noteReceipt = noteReceipt;
				guide.ResetClarification();
				guide.revealAction = false;
				if ( guide.restoreLink != Link.StaffUpdates ) guide.restoreLink = Link.ReportProgress;
			}
			receipt = note = noteReceipt = null;
		}
	}

	private enum Direction { Inventory, Garage, Appearance, Jobs }

	private enum ReceiptDirectory { Open, Pending, Closed, Withdrawn, Help }
	private ReceiptDirectory directory;
	private int closedReceiptPage = 1;
	private int withdrawnReceiptPage = 1;
	private string retainedReceipt;
	private bool RetainedSelection => retainedReceipt != null &&
		string.Equals( retainedReceipt, ReportProgressEntry?.Text, StringComparison.OrdinalIgnoreCase );
	private sealed class ReceiptChoices
	{
		internal Action StopWatching { get; set; }
		internal bool Latest;
		internal bool WatchesDetails => !Latest && Directory is (ReceiptDirectory.Pending or ReceiptDirectory.Help);
		internal bool Retained => !Latest && Directory is (ReceiptDirectory.Closed or ReceiptDirectory.Withdrawn);
		internal double Deadline;
		internal bool TimedOut;
		internal bool Waiting => Ids == null && !Unavailable && !TimedOut;
		internal void CheckTimeout()
		{
			if ( (!Latest && !Retained && Directory != ReceiptDirectory.Help) || !Waiting || RealTime.NowDouble < Deadline ) return;
			TimedOut = true;
			Detach?.Invoke();
			Detach = null;
		}
		internal bool Unavailable { get; set; }
		internal readonly Panel[] Buttons = new Panel[3];
		internal ReceiptDirectory Directory;
		internal TopicVisit Source;
		internal int Page;
		internal int Revision;
		internal string Language;
		internal string Draft;
		internal string[] Ids;
		internal Action Detach { get; set; }
	}
	private ReceiptChoices receiptChoices;
	private TopicVisit receiptOrigin;
	private GuideFeedback? reportSummaryHint;
	private GuideFeedback? latestReportHint;
	private TextEntry ReportProgressEntry
	{
		get => visit?.ReportProgressEntry;
		set { if ( visit != null ) visit.ReportProgressEntry = value; }
	}
	private Panel ReportProgressButton { get; set; }
	private int progressRevision;
	private GuideFeedback? progressHint;

	private sealed class HelpReviewControls
	{
		internal Panel Result { get; set; }
		internal Panel Cancel { get; set; }
		internal Panel Confirm { get; set; }
	}
	private sealed record HelpReview( string Id, bool Needed, string Language )
	{
		internal HelpReviewControls Controls { get; } = new();
	}
	private HelpReview helpReview;
	private enum HelpState { Waiting, Accepted, Declined, Unconfirmed }
	private sealed record HelpUpdate( HelpReview Review, object Editor, TextEntry Field, Guid Request,
		double Deadline, HelpState State = HelpState.Waiting );
	private HelpUpdate helpUpdate;

	private bool CurrentHelpUpdate( HelpUpdate update ) =>
		topic == Reports && visit != null && visit.EditorKey == update.Editor && visit.IsCurrent( Scene ) &&
		ReferenceEquals( ActiveOverlay( Scene ), this ) && update.Review.Language == Game.Language?.SelectedCode &&
		ReferenceEquals( ReportProgressEntry, update.Field ) && update.Field.IsValid() &&
		update.Field.Text == update.Review.Id;

	private void ClearHelpUpdate()
	{
		if ( helpUpdate == null ) return;
#if !SERVER
		GameManager.ReportHelpResult -= ReceiveHelpResult;
#endif
		helpUpdate = null;
		helpRequestedFrom = null;
		progressRevision++;
	}

	private void ValidateHelpUpdate()
	{
		if ( helpUpdate is not { } update ) return;
		if ( !CurrentHelpUpdate( update ) ) { ClearHelpUpdate(); return; }
		if ( update.State != HelpState.Waiting || RealTime.NowDouble < update.Deadline ) return;
		ClearHelpUpdate();
		helpUpdate = update with { State = HelpState.Unconfirmed };
	}

#if !SERVER
	private void ReceiveHelpResult( Guid request, bool accepted )
	{
		if ( helpUpdate is not { State: HelpState.Waiting } update || request != update.Request ) return;
		ValidateHelpUpdate();
		if ( !ReferenceEquals( update, helpUpdate ) ) return;
		GameManager.ReportHelpResult -= ReceiveHelpResult;
		helpUpdate = update with { State = accepted ? HelpState.Accepted : HelpState.Declined };
		progressRevision++;
	}
#endif
	private Panel HelpOffButton { get; set; }
	private Panel HelpOnButton { get; set; }
	private Panel HelpCancel => helpReview?.Controls.Cancel;
	private Panel HelpConfirm => helpReview?.Controls.Confirm;
	private Panel helpRequestedFrom;
	private bool HelpControl( Panel button ) => button != null &&
		(button == HelpOffButton || button == HelpOnButton || button == HelpCancel || button == HelpConfirm);

#if !SERVER
#endif
	private TextEntry ClarificationEntry
	{
		get => visit?.ClarificationEntry;
		set { if ( visit != null ) visit.ClarificationEntry = value; }
	}
	private Panel ReviewClarificationButton { get; set; }
	private Panel ConfirmClarificationButton { get; set; }
	private Panel ClearClarificationButton { get; set; }
	private string requestedReceipt;
	private enum ClarificationState { Invalid, Review, Requested, Declined, Unconfirmed, Accepted, Edited }
	private sealed class PendingNote
	{
		internal Guid Request = Guid.NewGuid();
		internal double Until = RealTime.NowDouble + 10;
		internal string Language = Game.Language?.SelectedCode;
		internal object Editor;
		internal TextEntry Receipt, Note;
		internal string Id, Text;
	}
	private PendingNote pendingNote;

	private void EndPendingNote()
	{
#if !SERVER
		if ( pendingNote != null ) GameManager.ClarificationDraftResult -= ReceiveNoteResult;
#endif
		pendingNote = null;
	}

	private void CheckPendingNote( string currentId )
	{
		if ( pendingNote is not { } sent ) return;
		if ( topic != Reports || visit == null || sent.Editor != visit.EditorKey ||
			sent.Language != Game.Language?.SelectedCode || !visit.IsCurrent( Scene ) ||
			!sent.Receipt.IsValid() || !sent.Note.IsValid() || sent.Receipt != ReportProgressEntry ||
			sent.Note != ClarificationEntry || sent.Id != currentId )
		{
			EndPendingNote();
			if ( clarification == ClarificationState.Requested ) clarification = null;
			progressRevision++;
			return;
		}
		if ( sent.Note.Text != sent.Text ) sent.Text = null;
		if ( RealTime.NowDouble < sent.Until ) return;
		EndPendingNote();
		clarification = ClarificationState.Unconfirmed;
		progressRevision++;
	}

#if !SERVER
	private void ReceiveNoteResult( Guid request, bool accepted )
	{
		if ( pendingNote is not { } sent || sent.Request != request ) return;
		CheckPendingNote( ReportProgressEntry.IsValid() ? ReportProgressEntry.Text : null );
		if ( sent != pendingNote ) return;
		EndPendingNote();
		if ( accepted && sent.Text != null && sent.Note.Text == sent.Text )
		{
			requestedReceipt = null;
			noteReceipt = null;
			sent.Note.Text = "";
			sent.Note.ClearUndoHistory();
		}
		clarification = !accepted ? ClarificationState.Declined :
			sent.Text == null ? ClarificationState.Edited : ClarificationState.Accepted;
		progressRevision++;
	}
#endif
	private ClarificationState? clarification;
	// Keep the reviewed draft attached to its receipt when the same editor is
	// retained. Changing receipts cancels consent even if the original ID returns.
	private string noteReceipt;
	private string reviewedReceipt;
	private string reviewedClarification;

	private static bool ExactReceipt( string id ) =>
		id?.Length == 32 && Guid.TryParseExact( id, "N", out var parsed ) && parsed != Guid.Empty;

	private bool ClarificationButton( Panel button ) => button != null &&
		(button == ReviewClarificationButton || button == ConfirmClarificationButton || button == ClearClarificationButton);

	private void ResetClarification()
	{
		receiptOrigin = null;
		ClearReceiptChoices();
		alertsHint = null;
		if ( AlertButton( pendingResultButton ) ) pendingResultButton = resultOrigin = null;
		if ( HelpControl( pendingResultButton ) ) pendingResultButton = resultOrigin = null;
		helpReview = null;
		helpRequestedFrom = null;
		reviewedReceipt = reviewedClarification = null;
		clarification = null;
		progressRevision++;
		if ( ClarificationButton( pendingResultButton ) ) pendingResultButton = resultOrigin = null;
	}

#if !SERVER
#endif
#if !SERVER
#endif

	private TopicVisit closingReport;

	private void ClearProgress( bool disconnected = false )
	{
		ClearHelpUpdate();
		receiptOrigin = null;
		EndPendingNote();
		if ( !disconnected ) latestReportHint = reportSummaryHint = null;
		var owner = visit ?? closingReport;
		closingReport = null;
		var field = owner?.ReportProgressEntry;
		var note = owner?.ClarificationEntry;
		if ( owner != null )
		{
			owner.ReportProgressEntry = null;
			owner.ClarificationEntry = null;
		}
		retainedReceipt = null;
		requestedReceipt = null;
		noteReceipt = null;
		ClearReportField( note );
		ResetClarification();
		progressHint = disconnected ? GuideFeedback.Reconnect : null;
		if ( pendingResultButton == ReportProgressButton ) pendingResultButton = resultOrigin = null;
		ClearReportField( field );
	}

	private static void ClearReportField( TextEntry field )
	{
		if ( !field.IsValid() ) return;
		field.Text = "";
		field.ClearUndoHistory();
		if ( (InputFocus.Next ?? InputFocus.Current) == field ) field.Blur();
	}

	private void ClearReceiptChoices()
	{
		var old = receiptChoices;
		receiptChoices = null;
		old?.Detach?.Invoke();
		old?.StopWatching?.Invoke();
	}

#if !SERVER
#endif
#if !SERVER
#endif
	private enum JobRead { Salary, Agenda }
	private JobRead? failedRead;
	private bool revealAction;

	private TextEntry CharacterEntry { get; set; }
	private Panel ReadNameButton { get; set; }
	private Panel SnapshotButton { get; set; }
	private sealed record CardLook( string Job, int Tint, Func<bool> Current, Func<bool> Open );

#if !SERVER
	// Saved per-job tints were kept by the retired appearance editor; the public API no longer offers them
	// (Addons 94ebf35), so no saved look is ever shown.
	private static CardLook CaptureCardLook( TopicVisit source, string job, double deadline ) => null;
#endif

	private Panel FirstCardButton { get; set; }
	private sealed class CardControls
	{
		public Panel Submit { get; set; }
	}

	private sealed class CardCheck
	{
		internal readonly Guid Request = Guid.NewGuid();
		internal readonly double Deadline = RealTime.NowDouble + 10;
		internal CardControls Controls { get; } = new();
		internal Func<bool> Current { get; init; }
		internal int Draft { get; set; }
		internal TextEntry Field;
		internal string Text;
		internal (string Name, string Job, int Tint)? Values;
		internal CardLook SavedLook;
		internal string RenameDraft;
		internal bool RenameUnavailable;
		internal Guid Version { get; set; }
		internal IDisposable PendingReview { get; set; }
	}

	private CardCheck cardCheck;
	private Panel EditCardButton { get; set; }
	private TextEntry RenameEntry { get; set; }

	private void ClearSnapshot()
	{
		if ( cardCheck == null ) return;
		if ( pendingUniformWear != null ) ClearCurrentUniform();
#if !SERVER
		GameManager.CharacterSnapshotReply -= ReceiveSnapshot;
#endif
		var submitButton = cardCheck.Controls.Submit;
		cardCheck.RenameDraft = null;
		cardCheck.Text = null;
		cardCheck.Field = null;
		RenameEntry = null;
		cardCheck.SavedLook = null;
		cardCheck.Values = null;
		cardCheck = null;
		characterCardRevision++;
		if ( pendingResultButton == SnapshotButton || (submitButton != null && pendingResultButton == submitButton) )
			pendingResultButton = resultOrigin = null;
	}

	private void ValidateSnapshot()
	{
		if ( cardCheck is not { } check ) return;
		if ( check.Draft == nameRevision && check.Current() && RealTime.NowDouble < check.Deadline )
		{
			if ( check.SavedLook is { } look && !look.Current() )
			{
				check.SavedLook = null;
				characterCardRevision++;
			}
			return;
		}
		var expired = RealTime.NowDouble >= check.Deadline;
		var received = check.Values.HasValue;
		ClearSnapshot();
		if ( expired ) characterCardHint = received ? GuideFeedback.CardExpired : GuideFeedback.CardTimeout;
	}

#if !SERVER
#endif
#if !SERVER
#endif

	private void ReceiveSnapshot( Guid request, string rpName, string job, int tint )
	{
#if !SERVER
		if ( cardCheck is not { Values: null } check || request != check.Request ||
			(tint != -1 && !DarkRPNext.Api.AppearancePresets.TryGet( tint, out _ )) ) return;
		ValidateSnapshot();
		if ( cardCheck != check ) return;
		GameManager.CharacterSnapshotReply -= ReceiveSnapshot;
		if ( nameStatus == NameStatus.NamePending ) nameStatus = null;
		check.Values = (rpName ?? "", job ?? "", tint);
		check.SavedLook = CaptureCardLook( visit, job, check.Deadline );
		characterCardRevision++;
		if ( removal == check ) ShowRemoval( check );
		else if ( (InputFocus.Next ?? InputFocus.Current) == SnapshotButton ) QueueGuideResult( SnapshotButton );
		else if ( (InputFocus.Next ?? InputFocus.Current) == FirstCardButton ) QueueGuideResult( FirstCardButton );
#endif
	}
	private GuideFeedback? characterCardHint;
	private int characterCardRevision;
	private Panel NameRulesButton { get; set; }
	private Panel NameAvailabilityButton { get; set; }
	private Panel NameCheckButton { get; set; }
	private Panel IdentifyPreferenceButton { get; set; }
	private Panel NameVisibilityButton { get; set; }
	private Panel HideNameButton { get; set; }
	private Panel ShowNameButton { get; set; }
	private Panel DefaultVisibilityButton { get; set; }
	private Panel IdentifyButton { get; set; }
	private Panel SubmitNameButton => cardCheck?.Controls.Submit;
	private Panel ClearNameButton { get; set; }
	private Panel ConfirmClearButton { get; set; }
	private int asideRevision;

	private sealed class ChatTimeCheck
	{
		internal readonly string Language = Game.Language?.SelectedCode;
		internal TopicVisit Source;
		internal readonly Guid Request = Guid.NewGuid();
		internal readonly double Deadline = RealTime.NowDouble + 10;
		internal long? Seconds { get; set; }
		internal double Received { get; set; }
		internal bool TimedOut;
		internal long Remaining => Seconds is > 0
			? Math.Max( 0L, Seconds.Value - (long)Math.Max( 0d, RealTime.NowDouble - Received ) ) : 0L;
	}

	private ChatTimeCheck asideWindow;
	private Panel asideOrigin;

#if !SERVER
#endif

	private void ClearAsideWindow()
	{
		if ( asideWindow == null ) return;
#if !SERVER
		GameManager.AsideWindowReply -= ReceiveAsideWindow;
#endif
		asideWindow = null;
		asideRevision++;
		if ( pendingResultButton == asideOrigin ) pendingResultButton = resultOrigin = null;
		asideOrigin = null;
	}

	private void UpdateAsideWindow()
	{
		if ( asideWindow is not { } check ) return;
		if ( topic != Jobs || check.Source != visit || check.Language != Game.Language?.SelectedCode ||
			!ReferenceEquals( ActiveOverlay( Scene ), this ) || !check.Source.IsCurrent( Scene ) )
		{
			ClearAsideWindow();
			return;
		}
		if ( check.Seconds != null || check.TimedOut || RealTime.NowDouble < check.Deadline ) return;
#if !SERVER
		GameManager.AsideWindowReply -= ReceiveAsideWindow;
#endif
		check.TimedOut = true;
		asideRevision++;
	}

	private void ReceiveAsideWindow( Guid request, int seconds )
	{
#if !SERVER
		if ( seconds is < -2 or > 3600 || asideWindow is not { Seconds: null, TimedOut: false } check ||
			check.Request != request ) return;
		UpdateAsideWindow();
		if ( check != asideWindow || check.TimedOut ) return;
		GameManager.AsideWindowReply -= ReceiveAsideWindow;
		check.Received = RealTime.NowDouble;
		check.Seconds = seconds;
		asideRevision++;
		if ( asideOrigin.IsValid() && (InputFocus.Next ?? InputFocus.Current) == asideOrigin ) QueueGuideResult( asideOrigin );
#endif
	}

	private ChatTimeCheck chatTime;
	private Panel ChatTimeButton { get; set; }

	private sealed record ReachCheck( TopicVisit Source, string Language, Guid Request, double Deadline,
		(int Nearby, int Whisper, int Yell, int Team)? Ranges = null, bool TimedOut = false,
		bool YellOnly = false, (int Range, int WaitMs)? Yell = null );
	private ReachCheck chatReach;
	private Panel ChatReachButton { get; set; }
	private Panel YellCheckButton { get; set; }

	private bool CurrentReach( ReachCheck check ) =>
		topic == Jobs && check.Source == visit && check.Language == Game.Language?.SelectedCode &&
		ReferenceEquals( ActiveOverlay( Scene ), this ) && check.Source.IsCurrent( Scene );

	private void UpdateReach()
	{
		if ( chatReach is not { } check ) return;
		if ( !CurrentReach( check ) ) { ClearChatTime(); return; }
		if ( check.TimedOut || check.Ranges.HasValue || check.Yell.HasValue || RealTime.NowDouble < check.Deadline ) return;
#if !SERVER
		DetachReach();
#endif
		chatReach = check with { TimedOut = true };
		chatRangesRevision++;
	}

#if !SERVER
	private void DetachReach()
	{
		GameManager.ChatReachReply -= ReceiveChatReach;
		GameManager.YellAvailabilityReply -= ReceiveYellAvailability;
	}

	private void ReceiveYellAvailability( Guid request, int range, int remainingMs )
	{
		if ( chatReach is not { YellOnly: true, TimedOut: false, Yell: null } check || check.Request != request ) return;
		UpdateReach();
		if ( !ReferenceEquals( check, chatReach ) ) return;
		DetachReach();
		chatReach = check with { Yell = (range, remainingMs) };
		chatRangesRevision++;
		if ( (InputFocus.Next ?? InputFocus.Current) == YellCheckButton ) QueueGuideResult( YellCheckButton );
	}

	private void ReceiveChatReach( Guid request, int nearby, int whisper, int yell, int team )
	{
		if ( chatReach is not { YellOnly: false, TimedOut: false, Ranges: null } check || check.Request != request ) return;
		UpdateReach();
		if ( !ReferenceEquals( check, chatReach ) ) return;
		DetachReach();
		chatReach = check with { Ranges = (nearby, whisper, yell, team) };
		chatRangesRevision++;
		if ( (InputFocus.Next ?? InputFocus.Current) == ChatReachButton ) QueueGuideResult( ChatReachButton );
	}
#endif

	private void ClearChatTime()
	{
		if ( chatReach != null )
		{
#if !SERVER
			DetachReach();
#endif
			chatReach = null;
			chatRangesRevision++;
		}
		if ( chatTime == null ) return;
		chatTime = null;
		chatRangesRevision++;
#if !SERVER
		GameManager.ChatTimeRemainingReply -= ReceiveChatTime;
#endif
	}

#if !SERVER
#endif

	private void UpdateChatTime()
	{
		if ( chatTime is not { } check ) return;
		if ( topic != Jobs || check.Source != visit || !ReferenceEquals( ActiveOverlay( Scene ), this ) ||
			!check.Source.IsCurrent( Scene ) )
		{
			ClearChatTime();
			return;
		}
		if ( check.Seconds != null || check.TimedOut || RealTime.NowDouble < check.Deadline ) return;
#if !SERVER
		GameManager.ChatTimeRemainingReply -= ReceiveChatTime;
#endif
		check.TimedOut = true;
		chatRangesRevision++;
	}

	private void ReceiveChatTime( Guid request, long seconds )
	{
#if !SERVER
		if ( seconds < 0 || chatTime is not { Seconds: null, TimedOut: false } check || check.Request != request ) return;
		UpdateChatTime();
		if ( check != chatTime || check.TimedOut ) return;
		GameManager.ChatTimeRemainingReply -= ReceiveChatTime;
		check.Received = RealTime.NowDouble;
		check.Seconds = seconds;
		chatRangesRevision++;
		if ( (InputFocus.Next ?? InputFocus.Current) == ChatTimeButton ) QueueGuideResult( ChatTimeButton );
#endif
	}
	private int chatRangesRevision;
	private Panel CitizenButton { get; set; }
	private TopicVisit citizenReview;
	private int citizenRevision;
	private GuideFeedback? citizenHint;

	private void ResetCitizen()
	{
		citizenRevision++;
		citizenReview = null;
		citizenHint = null;
		if ( pendingResultButton == CitizenButton ) pendingResultButton = resultOrigin = null;
	}

	internal static bool FrenchSelected()
	{
		var language = Game.Language?.SelectedCode;
		return string.Equals( language, "fr", StringComparison.OrdinalIgnoreCase ) ||
			language?.StartsWith( "fr-", StringComparison.OrdinalIgnoreCase ) == true;
	}
	private int nameRevision;
	private (string Suggestion, string Draft)? suggestedName;
	private enum NameStatus { Requested, NamePending, Invalid, Reconnect, CheckingClear, ConfirmClear, ClearUnavailable, ClearExpired }
	private NameStatus? nameStatus;

	private bool NameButton( Panel button ) => button != null &&
		(button == ReadNameButton || button == NameRulesButton || button == NameAvailabilityButton || button == NameCheckButton || button == SubmitNameButton || button == IdentifyButton ||
			button == ClearNameButton || button == ConfirmClearButton || button == NameVisibilityButton ||
			button == HideNameButton || button == ShowNameButton || button == DefaultVisibilityButton || button == IdentifyPreferenceButton);

	private CardCheck removal;

	private bool CurrentRemoval( CardCheck review ) =>
		review != null && removal == review && cardCheck == review && review.Draft == nameRevision && review.Current() &&
		RealTime.NowDouble < review.Deadline && ReferenceEquals( CharacterEntry, review.Field ) &&
		CharacterEntry.IsValid() && CharacterEntry.Text == review.Text;

	private void ForgetRemoval()
	{
		if ( removal == null ) return;
		var pending = removal.PendingReview;
		removal.PendingReview = null;
		removal.Version = Guid.Empty;
		removal.Text = null;
		removal.Field = null;
		removal = null;
		ClearSnapshot();
		pending?.Dispose();
	}

	private void ShowRemoval( CardCheck review )
	{
#if !SERVER
		if ( !CurrentRemoval( review ) || review.Values is not { } details || nameStatus != NameStatus.CheckingClear ) return;
		var sent = DarkRPNext.Api.SocialActions.TryRequestDisplayedNameClearReview( details.Name, version =>
		{
			if ( !CurrentRemoval( review ) || nameStatus != NameStatus.CheckingClear ) return;
			if ( version == Guid.Empty )
			{
				ResetNameAction();
				nameStatus = NameStatus.ClearUnavailable;
			}
			else
			{
				review.Version = version;
				review.Draft = ++nameRevision;
				nameStatus = NameStatus.ConfirmClear;
			}
			QueueGuideResult( ClearNameButton );
		}, out var pending );
		if ( sent && CurrentRemoval( review ) && nameStatus == NameStatus.CheckingClear )
			review.PendingReview = pending;
		else
			pending?.Dispose();
		if ( !sent && CurrentRemoval( review ) && nameStatus == NameStatus.CheckingClear )
		{
			ResetNameAction();
			nameStatus = NameStatus.ClearUnavailable;
			QueueGuideResult( ClearNameButton );
		}
#endif
	}

#if !SERVER
#endif

	private enum NameCheckIssue { StartFailed, Timeout }
	private sealed class NameDraftCheck
	{
		internal TopicVisit Source { get; init; }
		internal TextEntry Field { get; init; }
		internal string Text { get; set; }
		internal int Revision { get; init; }
		internal double Deadline { get; } = RealTime.NowDouble + 10;
		internal IDisposable Request { get; set; }
		internal (string Status, int Wait)? Result { get; set; }
		internal bool Visibility { get; init; }
		internal (string Mode, bool Hidden, int Range)? Preference { get; set; }
		internal NameCheckIssue? Issue { get; set; }
		internal bool Waiting => Issue == null && !Preference.HasValue && !Result.HasValue;
	}

	private NameDraftCheck nameCheck;

	private void ClearDraftCheck()
	{
		var old = nameCheck;
		nameCheck = null;
		if ( old == null ) return;
		old.Text = null;
		old.Request?.Dispose();
		if ( pendingResultButton == NameCheckButton || pendingResultButton == IdentifyPreferenceButton ) pendingResultButton = resultOrigin = null;
	}

	private void ResetNameAction()
	{
		ForgetRemoval();
		ClearDraftCheck();
		nameRevision++;
		nameStatus = null;
		if ( NameButton( pendingResultButton ) )
			pendingResultButton = resultOrigin = null;
	}

#if !SERVER
#endif

	private string NameDraft => CharacterEntry.Text?.Trim() ?? "";

	private static bool InvalidNameDraft( string draft ) => !DarkRPNext.Api.CivilianNames.IsValidLabel( draft );

#if !SERVER
#endif

	private Panel CancelFirstReviewButton { get; set; }

	private bool NameReviewOpen => removal != null || cardCheck?.RenameDraft != null ||
		(FirstCardCurrent( cardCheck ) && !InvalidNameDraft( NameDraft ));

	private bool CanLeaveNameReview()
	{
		if ( !NameReviewOpen ) return true;
		var target = removal != null ? ClearNameButton : cardCheck?.RenameDraft != null ? EditCardButton : CancelFirstReviewButton;
		if ( target.IsValid() && target.AncestorsAndSelf.Contains( Panel ) && target.Focus() )
		{
			restoreLink = null;
			revealAction = revealBrowse = false;
			reflowTarget = target;
			Sheet?.ScrollIntoView( target.Box.Rect );
		}
		return false;
	}

	private bool FirstCardCurrent( CardCheck card ) =>
		card != null && ReferenceEquals( card, cardCheck ) && removal == null && card.Draft == nameRevision &&
		card.Values is { } values && values.Name.Length == 0 && card.Current() && RealTime.NowDouble < card.Deadline &&
		CharacterEntry.IsValid() && ReferenceEquals( card.Field, CharacterEntry ) && card.Text == CharacterEntry.Text;

#if !SERVER
#endif
	private TextEntry ProductEntry { get; set; }
	private GuideFeedback? shopCountHint;
	private (object Editor, string Id)? shopCountOrigin;
	private sealed class ShopChoicePage
	{
		internal int? VendorRevision { get; init; }
		internal TopicVisit Source;
		internal string Draft;
		internal string Term;
		internal string Language;
		internal int Page;
		internal bool HasNext;
		internal string[] Ids;
		internal bool Sellers;
		internal InventoryQuery? Low { get; init; }
		internal int ReviewRevision { get; init; }
		public Panel EditFilter { get; set; }
		public Panel BrowseMatches { get; set; }
		internal readonly Panel[] Buttons = new Panel[4];
		internal IDisposable Request;
	}

	private ShopChoicePage shopChoices;
	private ShopChoicePage vendorChoices;
	private int vendorChoiceRevision;
	private string vendorProductId;
	private int choiceRevision;
	private sealed class PurchaseControls
	{
		public Panel Approve { get; set; }
		public Panel Cancel { get; set; }
	}

	private sealed record PurchaseReview( TopicVisit Source, string Id, string Language, Guid Request, double Deadline,
		PrivateReplies Inbox, int Receipts, int Cost = 0, Guid Code = default, int PreviousCost = 0, int ChoicesAtReview = -1 )
	{
		// The price reply copies this review. Only a new request gets new button captures.
		internal PurchaseControls Controls { get; } = new();
		internal string BrowsedSeller { get; init; }
	}
	private PurchaseReview purchaseReview;
	private Action detachPurchase;
	private GuideFeedback? purchaseHint;
	private int purchaseRevision;
	private Panel ReviewPurchaseButton { get; set; }
	private bool choicesOffline;
	private Panel SellersButton { get; set; }
	private TextEntry VendorEntry
	{
		get => visit?.VendorEntry;
		set { if ( visit != null ) visit.VendorEntry = value; }
	}
	private string layoutLanguage;
	private Panel reflowTarget;
	private enum VendorStatus { None, Invalid, Reconnect, Requested }
	private GuideFeedback? ActionError { get; set; }
	private TopicVisit visit;
	internal object ReplyTaskKey => visit?.EditorKey;
	internal bool ShowingInventory => !atHome && topic == Inventory && visit != null;
	internal int? InventoryReturnPage => ShowingInventory ? inventoryPage : null;
	private long? guideAccount;

	// Reopening the same page must invalidate callbacks from the previous visit.
	private sealed class TopicVisit
	{
		internal GameManager Manager { get; }
		internal object EditorKey { get; }
		// One return to the new guide. A replacement visit must not inherit this focus request.
		internal bool JobsReturn { get; set; }
		internal int SeatListRevision;
		public Panel SeatListToggle { get; set; }
		internal int InspectionRevision;
		public Panel InspectionMoreButton { get; set; }
		internal int ReportHelpRevision;
		public Panel ReportMoreButton { get; set; }
		public Panel ReportButton { get; set; }
		public TextEntry ReportProgressEntry { get; set; }
		public TextEntry ClarificationEntry { get; set; }
		public Panel BallotButton { get; set; }
		public Panel SharingView { get; set; }
		// Display only. A new selection always starts with its own validated quantity.
		internal System.Collections.Generic.Dictionary<string, int> EditedUnits { get; }
		public Panel EmptyBagBack { get; set; }
		internal (string Id, int UnitPrice, string BrowsedSeller, int? BeforeShop)? LastCheckout;
		internal (string Id, int Selected, int Requested, int Removed, int Remaining)? PagedReceipt;
		internal (string Id, int UnitPrice)? ExpiredCatalogQuote;
		internal string LastCheckoutId => LastCheckout?.Id;
		internal (QuickSlot Slot, int Units, int SlotsRevision, int AmountRevision)? ReturnedPlan;
		internal (string Id, string Language, int Page, InventoryQuery? LowFilter, bool Filtered)? ProductOrigin;
		internal (string Id, int Revision, QuickSlot Slot, string Target)? ShopReturnDraft;
		public Panel PaymentBagBack { get; set; }
		public TextEntry VendorEntry { get; set; }
		private (string Candidate, NominateControls Controls) nominate;
		private Audience audience;
		internal Audience WorkspaceAudience => audience;
		private readonly long visitAccount;

		internal NominateControls NominateControlsFor( string candidate )
		{
			if ( nominate.Controls != null && nominate.Candidate == candidate ) return nominate.Controls;
			var controls = new NominateControls();
			nominate = (candidate, controls);
			return controls;
		}

		internal Panel NominateButtonFor( string candidate ) =>
			nominate.Candidate == candidate ? nominate.Controls?.Button : null;

		internal TopicVisit()
		{
			EditedUnits = new();
			EditorKey = new object();
			Manager = GameManager.Current;
			if ( Connection.Local is { } local && HasSession( Manager, local.Id ) )
			{
				audience = new( Manager, local, local.Id );
				visitAccount = local.SteamId.Value;
			}
		}

		// Retire queued clicks without remounting the editor or rebinding a disconnected draft.
		internal TopicVisit( TopicVisit previous )
		{
			EditedUnits = previous.EditedUnits;
			EditorKey = previous.EditorKey;
			// A receipt page refresh keeps this editor mounted. Copy its controls, never its ref setters.
			ReportProgressEntry = previous.ReportProgressEntry;
			ClarificationEntry = previous.ClarificationEntry;
			ShopReturnDraft = previous.ShopReturnDraft;
			LastCheckout = previous.LastCheckout;
			PagedReceipt = previous.PagedReceipt;
			ReturnedPlan = previous.ReturnedPlan;
			Manager = previous.Manager;
			audience = previous.audience;
			visitAccount = previous.visitAccount;
		}

		internal bool IsCurrent( Scene scene )
		{
			if ( scene == Game.ActiveScene && audience?.IsCurrent == true && audience.Local.SteamId.Value == visitAccount ) return true;
			// Restoring a connection must not make a rejected draft actionable again.
			audience = null;
			return false;
		}
	}

	internal readonly record struct Bookmark( int Topic, int InventoryPage, int ShopPage, int JobPage, int VehiclePage, bool Vehicles, int LawPage )
	{
		internal bool Home { get; init; }
		internal int? PadHomeAction { get; init; }
		internal JobsHistory JobsTrip { get; init; }
		internal (string Term, string Price, int Page)? ModelFilters { get; init; }
		internal int ModelPassengers { get; init; }
		internal bool FitPassengers { get; init; }
		internal bool Laws { get; init; }
		internal Func<string> TakeProduct { get; init; }
		internal Func<string> TakeRecipient { get; init; }
		internal bool Chat { get; init; }
		internal bool Whisper { get; init; }
		internal bool Aside { get; init; }
		internal int TintSlot { get; init; }
		internal string UniformKey { get; init; }
		internal Link? TintReturn { get; init; }
		internal bool Activity { get; init; }
		internal int LawIndexPage { get; init; } = 1;
		internal ReportReturn ReportTrip { get; init; }
		internal int OpenReceiptPage { get; init; } = 1;
		internal int CollectionIndex { get; init; }
		internal Link? InventoryLink { get; init; }
	}
	private bool lawsSection;

	private Bookmark Location => new( topic, inventoryPage, shopPage, jobPage, vehiclePage, vehicles, lawPage )
	{
		Home = atHome, PadHomeAction = padLaunch, TintSlot = tintSlot,
		Laws = topic == Voting && lawsSection,
		LawIndexPage = lawIndexPage
	};

#if !SERVER
	internal static bool TryOpenShop() => TryOpenPage( "shop" );

	private static bool OpenFromIdle<T>( Action open ) where T : CityOverlay
	{
		var scene = Game.ActiveScene;
		// The "First steps" introduction gives way to a menu opener: it is marked seen and closed at once (Addons 270ca3e).
		DrnIntro.YieldToMenu( scene );
		if ( !Networking.IsActive || Game.IsOnMenu || Game.IsMainMenuVisible || Input.EscapePressed ||
			Connection.Local is not { } local || local.Id == Guid.Empty || !HasLiveRecipient( GameManager.Current, local.Id ) ||
			InputFocus.Current is TextEntry || InputFocus.Next is TextEntry || ActiveOverlay( scene ) != null ||
			ReportOpen( scene ) || scene.GetAllComponents<PrivateReplies>().Any( reply => reply.HandlesInput || reply.CoversEditor ) )
			return false;
		open();
		return scene == Game.ActiveScene && scene.IsValid() && !scene.IsDestroyed && ActiveOverlay( scene ) is T;
	}
#endif

	private bool atHome;
	private sealed class ColorSession
	{
		public DrnPreferences Editor { get; set; }
		public ulong? BackFrame { get; set; }
	}

	private ColorSession editingColors;
	private Panel colorButton { get; set; }
	private Panel homeRail { get; set; }

	private static bool HomeInputMoving( Panel destination ) =>
		Input.Keyboard.Pressed( "TAB" ) || Input.Pressed( "Chat" ) || PrivateReplies.KeyPressed ||
		(InputFocus.Next != null && InputFocus.Next != InputFocus.Current && InputFocus.Next != destination);

	private void ToggleColors( TopicVisit source, ColorSession shown, string language )
	{
		if ( !atHome || source != visit || shown != editingColors || language != Game.Language?.SelectedCode ||
			!colorButton.IsValid() || HomeInputMoving( colorButton ) || Input.EscapePressed ||
			!CanNavigate( source ) || !source.IsCurrent( Scene ) ) return;
		if ( shown == null ) { editingColors = new ColorSession(); shell = null; }
		else RetireColors();
	}

	private void RetireColors()
	{
		var editor = editingColors?.Editor;
		editingColors = null;
		if ( !editor.IsValid() ) return;
		// Reset the unsaved palette before deferred teardown, without firing a return callback.
		editor.CanApply = () => false;
		editor.Finished = null;
		editor.Cancel();
	}

	private bool OwnsColorEditor( TopicVisit source, ColorSession shown, Func<bool> binding )
	{
		// A replacement panel can reuse the same session slot. Its callback belongs to that render alone.
		if ( source == null || source != visit || shown == null || shown != editingColors || !atHome ||
			!source.IsCurrent( Scene ) || !ReferenceEquals( ActiveOverlay( Scene ), this ) ) return false;
		var editor = shown.Editor;
		return editor.IsValid() && binding != null && ReferenceEquals( editor.CanApply, binding ) &&
			homeSheet.IsValid() && editor.AncestorsAndSelf.Contains( homeSheet ) && homeSheet.AncestorsAndSelf.Contains( Panel );
	}

	private bool CanApplyColors( TopicVisit source, ColorSession shown, Func<bool> binding )
	{
		if ( !OwnsColorEditor( source, shown, binding ) || !CanNavigate( source ) || Input.EscapePressed ||
			shown.BackFrame == Application.FrameCount || (Input.UsingController && Input.Pressed( "Reload" )) ||
			CityKeyPressed ||
			Input.Keyboard.Pressed( "TAB" ) || PrivateReplies.KeyPressed || Input.Pressed( "Chat" ) ) return false;
		var next = InputFocus.Next;
		return next == null || (next.IsValid() && next.AncestorsAndSelf.Contains( shown.Editor ));
	}

	private void FinishColors( TopicVisit source, ColorSession shown, Func<bool> binding )
	{
		if ( !OwnsColorEditor( source, shown, binding ) ) return;

		var focus = InputFocus.Current;
		// A field may finish Cancel as chat takes focus. Retire its draft without reclaiming input.
		var restore = InputFocus.Next == null && !HomeInputMoving( colorButton ) && CanNavigate( source ) &&
			!Input.EscapePressed && !CityKeyPressed &&
			(focus == null || (focus.IsValid() && shown.Editor.IsValid() && focus.AncestorsAndSelf.Contains( shown.Editor )));
		RetireColors();
		// Settings lives in the rail; return focus there.
		if ( restore && colorButton.IsValid() && homeRail.IsValid() &&
			colorButton.AncestorsAndSelf.Contains( homeRail ) && colorButton.Focus() )
			homeRail.ScrollIntoView( colorButton.Box.Rect );
	}

	// Razor binds each branch separately. Keep CityOverlay's arrow-key target on the active branch
	// even when the old layout releases its reference after the new layout has rendered.
	private Panel homeScrollPanel;
	private Panel topicScrollPanel;
	private Panel homeSheet
	{
		get => homeScrollPanel;
		set { homeScrollPanel = value; if ( atHome ) base.Sheet = value; }
	}
	private Panel topicSheet
	{
		get => topicScrollPanel;
		set { topicScrollPanel = value; if ( !atHome ) base.Sheet = value; }
	}
	private protected new Panel Sheet
	{
		get => atHome ? homeSheet : topicSheet;
		set
		{
			if ( value == null ) return;
			if ( atHome ) homeSheet = value; else topicSheet = value;
		}
	}
	private readonly Panel[] homeTiles = new Panel[10];
	private Panel HomeButton { get; set; }

	/// <summary>Opens or dismisses the guide without requesting a roleplay action.</summary>
	[ConCmd( "rp_help", Help = "Toggle the city guide for jobs, sharing, inventory, shop, property, voting, laws, reports and payments." )]
	public static void Toggle()
	{
#if !SERVER
		GuideShortcut.MarkToggle();
#endif
		var scene = Game.ActiveScene;
		var active = scene.IsValid() ? ActiveOverlay( scene ) : null;
		var resume = active == null ? closedJobsCard : null;
		closedJobsCard = null;
		if ( active is DrnMenuShell home ) home.RememberJobsCard();
		var guide = Switch<DrnMenuShell>( "City guide" );
		if ( !guide.IsValid() ) return;
		guide.ShowHome();
		guide.freshHome = (guide.visit, new OpeningScroll());
		if ( resume?.Matches( guide ) == true && InputFocus.Current == null && InputFocus.Next == null &&
			!HomeInputMoving( null ) ) guide.reopenJobs = (guide.visit, resume);
	}

	// Keep only an explicit controller focus choice across a toggle, never a callback or panel.
	private sealed record JobsCardOwner( WeakReference<Scene> World, WeakReference<GameManager> Manager,
		WeakReference<Connection> Local, Guid Recipient, long Account, WeakReference<Player> Pawn, Guid PawnId )
	{
		internal bool Matches( DrnMenuShell home ) => home.visit?.IsCurrent( home.Scene ) == true && MatchesSession( home.Scene );

		internal bool MatchesSession( Scene current ) =>
			World.TryGetTarget( out var scene ) && ReferenceEquals( scene, current ) &&
			Manager.TryGetTarget( out var manager ) && ReferenceEquals( manager, GameManager.Current ) &&
			Local.TryGetTarget( out var local ) && ReferenceEquals( local, Connection.Local ) &&
			local.Id == Recipient && local.SteamId.Value == Account && HasLiveRecipient( manager, Recipient ) &&
			Pawn.TryGetTarget( out var pawn ) && pawn.IsValid() && ReferenceEquals( pawn, Player.FindLocalPlayer() ) &&
			pawn.Scene == scene && ReferenceEquals( pawn.Network.Owner, local ) && pawn.GameObject.IsValid() &&
			!pawn.GameObject.IsDestroyed && pawn.GameObject.Id == PawnId;
	}

	// The picker can forward this same bookmark to a uniform preview. Only one child may return.
	internal sealed class JobsHistory
	{
		private readonly JobsCardOwner owner;
		private bool claimed;

		internal JobsHistory( DrnMenuShell guide ) => owner = guide.CaptureJobsOwner();

		internal bool Claim()
		{
			if ( claimed ) return false;
			claimed = true;
			return true;
		}

		internal bool Current( DrnMenuShell guide ) => owner?.MatchesSession( guide.Scene ) ?? !Player.FindLocalPlayer().IsValid();
	}

	private JobsHistory pendingJobsTrip;
	private static JobsCardOwner closedJobsCard;
	private JobsCardOwner focusedJobs;
	private (TopicVisit Visit, JobsCardOwner Owner)? reopenJobs;

	private JobsCardOwner CaptureJobsOwner()
	{
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || !pawn.GameObject.IsValid() || !visit.IsCurrent( Scene ) ||
			pawn.Scene != Scene || pawn.GameObject.IsDestroyed || !ReferenceEquals( pawn.Network.Owner, Connection.Local ) ) return null;
		var local = Connection.Local;
		return new( new( Scene ), new( visit.Manager ), new( local ), local.Id, local.SteamId.Value, new( pawn ), pawn.GameObject.Id );
	}

	private void RememberJobsCard()
	{
		if ( atHome && editingColors == null && padSelection is { Card: 0 } selected && selected.Visit == visit &&
			selected.Button == InputFocus.Current && selected.Button == PadControl( 0 ) && InputFocus.Next == null &&
			!HomeInputMoving( null ) && focusedJobs?.Matches( this ) == true ) closedJobsCard = focusedJobs;
	}

	// Follow the rendered rail, activity cards, community cards, then Close.
	private const int PadColors = 10, PadClose = 11, PadWorkspace = 13, PadEquipment = 14;
	// The rail follows the F4 destinations in Docs/UI-Plan.md section 8: Inventory, Equipment, Jobs, Shop,
	// Property, Garage, City, Payments, Character, then Help and Settings.
	internal static readonly int[] RailOrder = [1, 0, 2, 3, 4, 6, 8, 7, 5];
	private static readonly int[] HomePadOrder = [1, 0, 2, 3, 4, 6, 8, 7, 5, 9, PadColors, PadWorkspace, PadClose];
	private static bool RailCard( int card ) => card is 0 or 1 or 2 or 3 or 4 or 5 or 6 or 7 or 8 or 9 or PadColors;
	private int? padLaunch, padTopicOrigin;
	private (TopicVisit Visit, int Card)? padReturn;
	private (TopicVisit Visit, int Card, Panel Button)? padSelection;

	private Panel PadControl( int card )
	{
		if ( card == PadWorkspace )
			return editingColors == null && EnglishNavigation( Game.Language?.SelectedCode ) &&
				homeSheet.IsValid() && buildHelpButton.IsValid() && !buildHelpButton.IsDeleting &&
				buildHelpButton.Box.Rect != default && buildHelpButton.AncestorsAndSelf.Contains( homeSheet ) &&
				buildHelpButton.AncestorsAndSelf.Contains( Panel ) ? buildHelpButton : null;
		var button = card == PadColors ? colorButton : card == PadClose ? homeCloseButton : homeTiles[card];
		if ( !button.IsValid() || button.IsDeleting || button is Button { Disabled: true } || button.Box.Rect == default ||
			(RailCard( card ) && (!homeRail.IsValid() || homeRail.IsDeleting || !button.AncestorsAndSelf.Contains( homeRail ))) ||
			!button.AncestorsAndSelf.Contains( Panel ) ) return null;
		return button;
	}

	private bool FocusHomeCard( int card )
	{
		var button = PadControl( card );
		if ( button == null || !button.Focus() ) return false;
		padSelection = (visit, card, button);
		focusedJobs = card == 0 ? CaptureJobsOwner() : null;
		var scroll = RailCard( card ) ? homeRail : card == 7 ? button.Parent : homeSheet;
		if ( scroll.IsValid() && button.AncestorsAndSelf.Contains( scroll ) )
			scroll.ScrollIntoView( button.Box.Rect );
		return true;
	}

	private bool RecoverHomeCard( int preferred )
	{
		var start = Array.IndexOf( HomePadOrder, preferred );
		if ( start < 0 ) return true;
		if ( FocusHomeCard( preferred ) ) return true;
		// Notices is a permanent home action. Its sheet can rebind after the footer.
		if ( preferred == 6 && padReturn?.Card == 6 ) return false;
		// Do not select an arbitrary card while the rail and footer are still mounting.
		if ( PadControl( PadClose ) == null || !homeRail.IsValid() ) return false;
		for ( var offset = 1; offset < HomePadOrder.Length; offset++ )
		{
			if ( FocusHomeCard( HomePadOrder[(start + offset) % HomePadOrder.Length] ) ) return true;
		}
		return false;
	}

	private bool waitingForJobsBackRelease;

	private bool HandleHomePad()
	{
		if ( waitingForJobsBackRelease )
		{
			if ( !Input.Down( "Reload" ) ) waitingForJobsBackRelease = false;
			else if ( Input.UsingController && Input.Pressed( "Reload" ) ) return true;
		}
		if ( padSelection is { } previous && (previous.Visit != visit || !atHome || InputFocus.Next != null ||
			(InputFocus.Current != null && InputFocus.Current != previous.Button)) ) padSelection = null;
		if ( !Input.UsingController ) return false;
		// CityOverlay suppresses pressed actions after this stage. A field can keep Back
		// without allowing a delayed Apply later in that same input frame.
		if ( atHome && editingColors != null && Input.Pressed( "Reload" ) )
			editingColors.BackFrame = Application.FrameCount;
		if ( InputFocus.Current is TextEntry || InputFocus.Next != null )
		{
			return Input.Pressed( "SlotPrev" ) || Input.Pressed( "SlotNext" ) || Input.Pressed( "Reload" ) || Input.Pressed( "Use" );
		}
		if ( !atHome && !Input.Pressed( "Reload" ) ) return false;
		if ( HomeInputMoving( null ) || Input.Keyboard.Pressed( "ENTER" ) || Input.EscapePressed ||
			!CanNavigate( visit ) || !visit.IsCurrent( Scene ) ) return false;

		if ( Input.Pressed( "Reload" ) )
		{
			if ( atHome && editingColors != null ) editingColors.Editor?.Cancel();
			else if ( atHome )
			{
				RememberJobsCard();
				Dismiss();
			}
			return true;
		}
		if ( !atHome || editingColors != null ) return false;

		var current = InputFocus.Current;
		var position = current == null ? -1 : Array.FindIndex( HomePadOrder, card => PadControl( card ) == current );
		var step = Input.Pressed( "SlotNext" ) ? 1 : Input.Pressed( "SlotPrev" ) ? -1 : 0;
		if ( step != 0 )
		{
			var count = HomePadOrder.Length;
			if ( position < 0 && step < 0 ) position = 0;
			for ( var i = 0; i < count; i++ )
			{
				position = (position + count + step) % count;
				if ( FocusHomeCard( HomePadOrder[position] ) ) break;
			}
			return true;
		}
		if ( position < 0 && padSelection is { } lost )
		{
			// A vanished or remounted card may recover focus, never activate its successor.
			RecoverHomeCard( lost.Card );
			return true;
		}
		if ( !Input.Pressed( "Use" ) || position < 0 ) return false;
		var selected = HomePadOrder[position];
		padSelection = null;
		if ( selected == PadClose ) Dismiss();
		else if ( selected == PadWorkspace ) OpenWorkspace( visit, helpEpoch );
		else if ( selected == PadColors ) ToggleColors( visit, null, Game.Language?.SelectedCode );
		else
		{
			HomeAction( visit, selected, Game.Language?.SelectedCode );
		}
		return true;
	}

	// SessionValid also runs from callbacks. Only the scene input step counts measured frames.
	internal sealed class OpeningScroll
	{
		private Panel measured;
		private ulong? frame;
		private int ticks;

		internal bool Finished( Panel pane )
		{
			if ( measured != null && !ReferenceEquals( measured, pane ) ) return true;
			if ( !pane.IsValid() ) return measured != null;
			if ( pane.IsDeleting ) return true;
			if ( !(pane.Box.Rect.Height > 0) || frame == Application.FrameCount ) return false;
			measured = pane;
			frame = Application.FrameCount;
			if ( ++ticks < 3 ) return false;
			pane.ScrollTo( Vector2.Zero );
			return true;
		}
	}

	static partial void CheckOpeningWheel( ref bool moved );

	internal static bool OpeningInputTaken( Scene scene )
	{
		var moved = false;
		CheckOpeningWheel( ref moved );
		return moved || InputFocus.Current != null || InputFocus.Next != null || Input.EscapePressed ||
			HomeInputMoving( null ) || Input.Down( "attack1" ) || Input.Keyboard.Down( "UPARROW" ) ||
			Input.Keyboard.Down( "DOWNARROW" ) || Input.Keyboard.Down( "PAGEUP" ) || Input.Keyboard.Down( "PAGEDOWN" ) ||
			Input.Keyboard.Down( "HOME" ) || Input.Keyboard.Down( "END" ) || Input.Keyboard.Pressed( "ENTER" ) ||
			(Input.UsingController && (Input.Down( "SlotPrev" ) || Input.Down( "SlotNext" ) || Input.Down( "Reload" ))) ||
			ReportOpen( scene ) || scene.GetAllComponents<PrivateReplies>().Any( reply => reply.HandlesInput || reply.CoversEditor );
	}

	// Only Toggle arms this. Bookmark returns and later layouts keep their own scroll.
	private (TopicVisit Visit, OpeningScroll Scroll)? freshHome;

	// Presentation only. Never infer the originating card from the child's current filter.
	private int? homeTrail;
	private static bool EnglishNavigation( string language ) =>
		string.Equals( language, "en", StringComparison.OrdinalIgnoreCase ) ||
		language?.StartsWith( "en-", StringComparison.OrdinalIgnoreCase ) == true;

	private void ShowHome()
	{
		if ( atHome || visit == null || !ReferenceEquals( visit.Manager, GameManager.Current ) ) homeTrail = null;
		atHome = true;
		topicsExpanded = false;
		BrowseHint = null;
		topic = Jobs;
		ResetFinder();
		BeginVisit();
		if ( padTopicOrigin is int card ) padReturn = (visit, card);
		padTopicOrigin = null;
	}

	private bool topicsExpanded;

	// origin is the control that was activated: a rail entry (null, the default) or a Home quick-action tile.
	// Both lead to the same destination and state owner.
	private void HomeAction( TopicVisit source, int index, string language, Panel origin = null )
	{
		if ( index < 0 || index >= homeTiles.Length ) return;
		var from = origin ?? homeTiles[index];
		if ( !atHome || !CanNavigate( source ) ||
			language != Game.Language?.SelectedCode || !from.IsValid() ||
			HomeInputMoving( from ) || LeavingFocus( from ) || InputFocus.Current is TextEntry || InputFocus.Next is TextEntry || Input.EscapePressed ) return;

		BrowseHint = null;
		// Every rail destination opens in the M-menu shell (DrnMenuShell.Shell.cs).
		if ( ShellId( index ) is { } shellId ) Navigate( source, shellId );
	}

	private static string HomeIcon( int index ) => index switch
	{
		0 => "work",
		1 => "inventory_2",
		2 => "shopping_basket",
		3 => "home",
		4 => "directions_car",
		5 => "checkroom",
		6 => "campaign",
		7 => "flag",
		_ => "payments"
	};

	private bool commandsVisible;
	// Picking a row retires its page. Only the selected-item summary survives that transition.
	private (int Draft, int Scope, HeldMode Mode, bool Food, bool Paused, int Page)? inventoryReturnOrigin;

	// The selected row is a snapshot, never a replacement for a fresh inventory page.
	private (string Id, int Count)? CurrentInventoryPick( TopicVisit source )
	{
		if ( topic != Inventory || source == null || source != visit || !InventoryEntry.IsValid() ||
			discard?.NeedsReselection == true || confirmedHeldId == null || InventoryDraft != confirmedHeldId || !source.IsCurrent( Scene ) ) return null;
		if ( discard is { Stage: not DiscardStage.Result } selected && SameStack( selected ) )
			return (selected.Id, selected.Count);
		if ( discard == null && pickedRowDisplay is { } row && row.Source == source &&
			row.Revision == inventoryRevision && row.Id == confirmedHeldId ) return (row.Id, row.Count);
		return null;
	}

	internal static string PropertyAccessReturnHint() =>
		"Owner? Open the menu's Property page to see who has access to this door, without changing it.";

	// Short destination names for the F4 rail (Docs/UI-Plan.md section 8). Other languages keep their translated labels.
	private string RailLabel( int index, bool english ) => !english ? HomeLabel( index ) : index switch
	{
		0 => "Jobs",
		1 => "Inventory",
		2 => "Shop",
		3 => "Property",
		4 => "Garage",
		5 => "Character",
		6 => "City",
		7 => "Reports",
		8 => "Payments",
		9 => "Help",
		_ => HomeLabel( index )
	};

	private static string RailIcon( int index ) => index switch
	{
		0 => "work",
		1 => "inventory_2",
		2 => "storefront",
		3 => "home",
		4 => "directions_car",
		5 => "person",
		6 => "account_balance",
		7 => "flag",
		8 => "payments",
		9 => "help_outline",
		_ => HomeIcon( index )
	};

	private string HomeLabel( int index ) => index switch
	{
		0 => GuideTitle( "menu.jobs", "Browse jobs" ),
		1 => GuideTitle( "menu.items", "My inventory" ),
		2 => GuideTitle( "menu.shop", "Shop products" ),
		3 => GuideTitle( "menu.property", "Check property" ),
		4 => GuideTitle( "menu.garage", "Open garage" ),
		5 => GuideTitle( "menu.look", "Edit appearance" ),
		6 => GuideTitle( "menu.news", "Read notices" ),
		7 => GuideTitle( "menu.reports", "View reports" ),
		8 => GuideTitle( "menu.pay", "Make a payment" ),
		_ => GuideTitle( "home.all", "All topics" )
	};

	private bool HomeReturnInterrupted() =>
		InputFocus.Current != null || InputFocus.Next != null || HomeInputMoving( null ) ||
		ReportOpen( Scene ) || Scene.GetAllComponents<PrivateReplies>().Any( reply => reply.HandlesInput || reply.CoversEditor );

	private protected override bool SessionValid()
	{
		// Chat and outside focus can bypass HandleShortcut for the entire interruption.
		if ( buildReturn != null && (!atHome || buildReturn.Home != visit || editingColors != null || HomeReturnInterrupted()) )
			buildReturn = null;
		ValidateWorkspace();
		if ( freshHome is { } opening && (!atHome || opening.Visit != visit || !opening.Visit.IsCurrent( Scene ) ||
			editingColors != null || !ReferenceEquals( ActiveOverlay( Scene ), this ) || OpeningInputTaken( Scene )) )
			freshHome = null;
		if ( pendingJobsTrip is { } trip )
		{
			if ( !atHome || (restoreLink != Link.Jobs && padReturn?.Card != 0) ) pendingJobsTrip = null;
			else if ( !trip.Current( this ) )
			{
				pendingJobsTrip = null;
				restoreLink = null;
				padReturn = null;
			}
		}
		// A chat handoff can skip HandleShortcut for the entire lifetime of the chat field.
		if ( atHome && (restoreLink is Link.Notices or Link.Jobs || padReturn != null) && HomeReturnInputTaken() )
		{
			restoreLink = null;
			padReturn = null;
		}
		// The overlay can yield to chat before HandleShortcut runs. Never reclaim that focus later.
		if ( reopenJobs is { } waiting && (InputFocus.Current != null || InputFocus.Next != null ||
			HomeInputMoving( null ) || waiting.Visit != visit || !waiting.Owner.Matches( this )) ) reopenJobs = null;
		if ( focusedJobs != null && !focusedJobs.Matches( this ) ) focusedJobs = null;
		// A topic change can replace the visit while keeping its editors. A new account needs a new panel.
		if ( guideAccount is long originalAccount && Connection.Local is { } currentConnection &&
			currentConnection.SteamId.Value != originalAccount ) return false;
		// Old topic state is no longer validated here: only Home, the rail pages and the build workspace render (R-11).
		return true;
	}

	private bool CanNavigate( TopicVisit source ) =>
		source != null && source == visit && CanInteract() && ReferenceEquals( source.Manager, GameManager.Current );

	private void HeaderClick( TopicVisit source, Panel button, Action action )
	{
		if ( source == null || source != visit || LeavingFocus( button ) ) return;
		// ShowHome replaces the inventory visit. A delayed Back click must respect the F6 cover.
		if ( button == HomeButton && !CanNavigate( source ) ) return;
		action();
	}

	private void OpenJobs( TopicVisit source ) => HeaderClick( source, JobsLink, OpenJobs );

	private void OpenJobs()
	{
		if ( CanNavigate( visit ) ) SwitchToPage( "jobs" );
	}

	private static bool HomeReturnInputTaken() =>
		InputFocus.Current is TextEntry || InputFocus.Next is TextEntry || Input.Pressed( "Chat" ) ||
		Input.Keyboard.Pressed( "TAB" ) || PrivateReplies.KeyPressed;

	private void OpenNotices()
	{
		// City · Notices replaces CityNotices; OpenNotices goes through ShowPage, which also works with the menu open.
		if ( CanInteract() ) DrnCityPage.OpenNotices();
	}

	private void ShowPayment( TopicVisit source, bool fromHome = false )
	{
		if ( !CanNavigate( source ) || (fromHome ? !atHome : topic != Payments) || Input.EscapePressed ) return;
		if ( !source.IsCurrent( Scene ) )
		{
			if ( fromHome ) { personalIssue = GuideFeedback.Reconnect; return; }
			ActionError = GuideFeedback.Reconnect;
			revealAction = true;
			return;
		}
		var recipient = fromHome ? null : paymentRecipient;
		if ( !fromHome ) paymentRecipient = null;
		if ( recipient?.Visit == source && long.TryParse( recipient?.Id, out var account ) )
			DrnPaymentsPage.PrefillRecipient( account );
		SwitchToPage( "payments" );
	}

	private protected override bool HandleShortcut()
	{
		if ( HandleWorkspace() || HandleBuildGuide() ) return true;
#if !SERVER
		if ( (!atHome || !HomeInputMoving( null )) && GuideShortcut.TryToggle( Scene, this ) ) return true;
#endif
		if ( reopenJobs is { } pendingJobs )
		{
			if ( !atHome || pendingJobs.Visit != visit || !pendingJobs.Owner.Matches( this ) || editingColors != null ||
				InputFocus.Current != null || InputFocus.Next != null || HomeInputMoving( null ) ||
				Input.Keyboard.Pressed( "ENTER" ) || (Input.UsingController &&
					(Input.Pressed( "SlotPrev" ) || Input.Pressed( "SlotNext" ) || Input.Pressed( "Reload" ))) )
				reopenJobs = null;
			else
			{
				if ( FocusHomeCard( 0 ) || (homeRail.IsValid() && PadControl( PadClose ) != null && !homeTiles[0].IsValid()) ) reopenJobs = null;
				return true;
			}
		}
		if ( freshHome is { } initial && initial.Scroll.Finished( homeSheet ) ) freshHome = null;
		if ( HandleHomePad() ) return true;
		// Home keeps every key; old topic views last at most one frame (RouteRailTopic moves them to the shell).
		return atHome;
	}

	private void Show( int index )
	{
		if ( !CanInteract() ) return;
		// Keep the item reference only for a direct trip to payment guidance.
		var paymentOrigin = index == Payments && topic == Inventory && !atHome &&
			(discard == null || discard.Stage == DiscardStage.Choose && discard.Request == Guid.Empty) &&
			CurrentInventoryPick( visit ) is { } pickedItem && CurrentHeldFilter
			? new EmptyBagTrip( visit, Game.Language?.SelectedCode, heldFilter, labelHeld ? HeldMode.Label : HeldMode.Id, pickedItem.Id )
			: null;
		// Blur clears the engine's pending focus. Leave a newer finder or button target alone.
		if ( index != topic && (InputFocus.Next ?? InputFocus.Current) is TextEntry draft && draft != TopicFinder )
			draft.Blur();
		restoreLink = null;
		BrowseHint = null;
		firstRestock = null;
		if ( index != Reports ) reportReturn = null;
		// Remember a direct Shop to Inventory transition so the copy label discloses replacement.
		if ( index != Inventory ) previousShopDraft = null;
		else if ( topic != Inventory )
			previousShopDraft = topic == Shop && !vehicles && ProductEntry.IsValid() && visit?.IsCurrent( Scene ) == true
				? ProductEntry.Text : null;
		if ( index != Inventory || topic != Inventory )
			previousQuickPrefill = quickTrip != null && previousShopDraft != null && previousShopDraft == quickTrip.Slot.Id;
		topic = index;
		commandsVisible = false;
		topicsExpanded = false;
		lawsSection = false;
		BeginVisit();
		if ( paymentOrigin != null && topic == Payments && CurrentBagTrip( paymentOrigin ) )
			paymentBagTrip = paymentOrigin;
		QueueBrowseScroll( false );
		revealAction = false;
		Sheet?.ScrollTo( Vector2.Zero );
	}

	private void QueueBrowseScroll( bool reveal = true )
	{
		if ( reveal && topic == Voting )
		{
			lawsSection = true;
			revealAction = false;
		}
		revealBrowse = reveal;
		browseScrollOrigin = reveal && ReadingPage ? InputFocus.Next ?? InputFocus.Current : null;
	}

	private void QueueGuideResult( Panel button )
	{
		revealBrowse = false;
		if ( lockPlan?.Quick != null && button != QuickUnlockButton && button != ReviewQuickButton ) ClearQuickUnlock();
		if ( reviewingTag && button != (lockPlan?.Unlock == true ? TagUnlockButton : TagPreviewButton) ) ResetTag();
		if ( lockPlan is { Query: null, Pair: null } && button != ProtectLowButton && button != ProtectHighButton && button != UnlockHighButton && button != UnlockLowButton && button != ProtectHeldButton && button != ProtectDelistedButton && button != UnlockDelistedButton && button != CancelDelistedUnlock && button != ConfirmDelistedUnlock && button != CancelDelistedButton && button != ConfirmDelistedButton && button != CancelHeldButton && button != ConfirmHeldButton ) DropLockPlan();
		if ( rangeProtection is { Sent: false } && button != RangeReviewButton ) ClearRangeProtection();
		if ( (pairReview != null || pairStatus != null) && !PairControl( button ) ) ResetPairProtection();
		if ( depletedReview != null && button != ReviewDepletedButton && button != ConfirmDepletedButton ) CancelDepletedReview();
		QueueResultReveal( button );
	}

	private void QueueResultReveal( Panel button )
	{
		pendingResultButton = button;
		resultOrigin = InputFocus.Next ?? InputFocus.Current;
	}

	private enum DiscardStage { Choose, Review, Waiting, Retry, Result }

	private sealed record DiscardStack( string Id, int Count, object Editor, int Quantity = 1,
		DiscardStage Stage = DiscardStage.Choose, Guid Request = default, double Deadline = 0,
		int Removed = 0, int Remaining = 0, bool OnlyRow = false, bool Processing = false, int LowMaximum = 0,
		int? CheckedLimit = null, bool NeedsReselection = false )
	{
		// Display evidence only. Never change the selected count, limit or request.
		internal (int Held, double Until)? ReviewedCount { get; init; }
		internal Guid ReceiptRefresh { get; init; }
	}

	private DiscardStack discard;
	private Action detachDiscard;
	private (DiscardStack Stack, string Language, int Revision)? giveReturn;

	private TextEntry GiveRecipient { get; set; }
	private Panel GiveCheckButton { get; set; }
	private Panel NearbyGiveButton { get; set; }
	private bool? giveRequested;
	private (string Id, int Units, string Language)? priorGiveRequest;
	private (object Editor, int Revision, string Language, string Id, int Units, string Account)? lastNamedGiveCheck;
	private string givePreviewAccount;
	private string giveCheckLanguage;
	private int giveRevision;
	private RecipientRow[] giveRows;
	private RecipientFilter giveFilter;
	private Participant givePlayer;
	private string pickedGiveLabel;

	private bool giveDeparted;
	private bool selectedGivePlayerLeft;
	private bool giveFilteredOut;
	private int givePage;

	private void CloseGiveSearch()
	{
		var filter = giveFilter;
		giveFilter = null;
		giveFilteredOut = false;
		giveRows = null;
		givePage = 0;
		filter?.Release();
	}

	private void GiveEdited( string text )
	{
		CancelDepletedReview();
		ResetPairProtection();
		if ( lastNamedGiveCheck is { } named && (text ?? (GiveRecipient.IsValid() ? GiveRecipient.Text : null)) != named.Account )
			lastNamedGiveCheck = null;
		if ( text != null && givePlayer != null && text != givePlayer.Account.ToString( System.Globalization.CultureInfo.InvariantCulture ) )
			givePlayer = null;
		if ( givePlayer == null ) pickedGiveLabel = null;
		CloseGiveSearch();
		giveDeparted = false;
		selectedGivePlayerLeft = false;
		priorGiveRequest = null;
		RetireGiveFeedback();
	}

	private void RetireGiveFeedback()
	{
		giveCheckLanguage = null;
		giveRequested = null;
		givePreviewAccount = null;
		giveRevision++;
		if ( pendingResultButton == GiveCheckButton || pendingResultButton == NearbyGiveButton )
			pendingResultButton = resultOrigin = null;
	}

	private void ForgetGiveRecipient()
	{
		givePlayer = null;
		pickedGiveLabel = null;
		lastNamedGiveCheck = null;
		priorGiveRequest = null;
		if ( GiveRecipient == null && giveRequested == null && giveRows == null && !giveDeparted ) return;
		GiveEdited( null );
		var field = GiveRecipient;
		GiveRecipient = null;
		if ( !field.IsValid() ) return;
		field.Text = "";
		field.ClearUndoHistory();
	}
	private string previousShopDraft;
	private (TopicVisit Target, string Id)? pendingShopDraft;

	private sealed record EmptyBagTrip( TopicVisit Owner, string Language, string Filter, HeldMode Mode, string ItemId = null, int? OriginalCount = null, string Target = null );
	private EmptyBagTrip paymentBagTrip;


	private EmptyBagTrip emptyBagTrip;

	private bool CurrentBagTrip( EmptyBagTrip trip ) =>
		trip.Language == Game.Language?.SelectedCode && trip.Owner.IsCurrent( Scene ) && visit?.IsCurrent( Scene ) == true;

	private sealed record QuickShopTrip( TopicVisit Owner, QuickSlot Slot, string Draft, string Confirmed,
		bool Protected, bool ServerProtected, string Depleted, DiscardStack Stack, InventoryQuery Low, RestockFirst First, string Target, bool Recheck = false, int? OriginalCount = null, EmptyBagTrip FilterOrigin = null, int? SlotCountAtEntry = null );

	private QuickShopTrip quickTrip;
	private int shopPlannedUnits;
	private (TopicVisit Visit, QuickShopTrip Trip, int Revision)? returningSlot;
	private bool QuickShopReady => moveFrom == null && lockPlan?.Quick == null && pairReview == null &&
		depletedReview == null && !reviewingTag && pendingFood == null && CanPickExact &&
		(discard == null || discard.Stage == DiscardStage.Choose && SameStack( discard )) &&
		heldPage is not { Items: null, TimedOut: false } && locks is not { Items: null, TimedOut: false } &&
		quickRefresh?.Waiting != true && !quickSlots.Any( slot => slot.LastCheck?.Waiting == true );

	private sealed record RestockFirst( TopicVisit Owner, string Id, int Target );
	private RestockFirst firstRestock;
	private Panel KeepFirstButton { get; set; }
	private Panel EstimateBothButton { get; set; }
	private Panel ReverseRestockButton { get; set; }
	private string restockOrder;

	private bool RestockAction( Panel button ) => button != null && (button == RestockButton ||
		button == KeepFirstButton || button == EstimateBothButton || button == ReverseRestockButton);

	private TextEntry RestockEntry { get; set; }
	private Panel RestockButton { get; set; }
	private Panel RoomButton { get; set; }
	private Panel PairRoomButton { get; set; }
	private (bool Pair, bool Sent)? roomRead;

#if !SERVER
#else
#endif

#if !SERVER
#else
#endif
	private (string Text, int Revision) restock = ("", 0);
	private GuideFeedback? restockHint;

	private void SetRestockTarget( string text )
	{
		ResetPairProtection();
		roomRead = null;
		if ( pendingResultButton != null && (pendingResultButton == RoomButton || pendingResultButton == PairRoomButton) )
			pendingResultButton = resultOrigin = null;
		restock = (text, restock.Revision + 1);
		restockHint = null;
		restockOrder = null;
		if ( RestockAction( pendingResultButton ) )
			pendingResultButton = resultOrigin = null;
	}

	private (TopicVisit Source, DiscardStack Stack, TextEntry Origin, int Revision, string Language)? returnedRestockFocus;

	private Panel PairReviewButton { get; set; }
	private Panel PairUnlockButton { get; set; }
	private Panel PairSummaryButton { get; set; }
	private Panel PairStatusButton { get; set; }
	private sealed record PairLockRow( string Id, int Held, bool Personal, bool Server );
	private sealed record PairStatusCheck( PairReview Draft, Guid Request, double Until, PairLockRow[] Rows = null );
	private PairStatusCheck pairStatus;
	private PairReview pairStatusExpired;

	private void UpdatePairStatus()
	{
		if ( pairStatusExpired != null && !PairDraftCurrent( pairStatusExpired ) ) ResetPairProtection();
		if ( pairStatus is not { } check ) return;
		var draft = check.Draft;
		if ( !PairDraftCurrent( draft ) || !draft.First.Owner.IsCurrent( Scene ) || !SameStack( draft.Second ) ||
			draft.Second.Stage != DiscardStage.Choose || !CurrentHeldFilter || !ReferenceEquals( ActiveOverlay( Scene ), this ) )
		{
			ResetPairProtection();
			return;
		}
		if ( RealTime.NowDouble < check.Until ) return;
		ResetPairProtection();
		pairStatusExpired = draft;
	}

#if !SERVER
	private void ReceivePairStatus( Guid request, int firstHeld, bool firstPersonal, bool firstServer,
		int secondHeld, bool secondPersonal, bool secondServer )
	{
		if ( pairStatus is not { Rows: null } check || check.Request != request || firstHeld < 0 || secondHeld < 0 ) return;
		UpdatePairStatus();
		if ( !ReferenceEquals( check, pairStatus ) ) return;
		GameManager.PairLockStatusReply -= ReceivePairStatus;
		pairStatus = check with { Rows = new PairLockRow[] {
			new( check.Draft.First.Id, firstHeld, firstPersonal, firstServer ),
			new( check.Draft.Second.Id, secondHeld, secondPersonal, secondServer )
		} };
		pairRevision++;
		if ( (InputFocus.Next ?? InputFocus.Current) == PairStatusButton ) QueueGuideResult( PairStatusButton );
	}
#endif
	private Panel PairCancelButton { get; set; }
	private Panel PairConfirmButton { get; set; }
	private sealed record PairReview( TopicVisit Source, RestockFirst First, DiscardStack Second, string Language );
	private PairReview pairReview => lockPlan?.Pair;
	private bool pairExpired;
	private int pairRevision;
	private GuideFeedback? pairSummaryHint;

	private bool PairControl( Panel button ) => button != null && (button == PairReviewButton ||
		button == PairUnlockButton || button == PairStatusButton || button == PairSummaryButton || button == PairCancelButton || button == PairConfirmButton);

	private void ResetPairProtection()
	{
		pairRevision++;
		if ( pairReview != null ) DropLockPlan();
#if !SERVER
		if ( pairStatus != null ) GameManager.PairLockStatusReply -= ReceivePairStatus;
#endif
		pairStatus = null;
		pairStatusExpired = null;
		if ( batchCheck?.Pair != null ) ClearBatchCheck();
		pairExpired = false;
		pairSummaryHint = null;
		if ( PairControl( pendingResultButton ) ) pendingResultButton = resultOrigin = null;
	}

	private bool PairDraftCurrent( PairReview draft ) =>
		draft.Source == visit && ReferenceEquals( draft.First, firstRestock ) &&
		ReferenceEquals( draft.Second, discard ) && draft.Language == Game.Language?.SelectedCode &&
		InventoryDraft == draft.Second.Id && (RestockEntry?.Text ?? "") == restock.Text &&
		(PairVendorEntry?.Text ?? "") == pairVendor.Id;

	private sealed class PairVendorControls
	{
		public TextEntry Entry { get; set; }
	}
	private TextEntry PairVendorEntry
	{
		get => pairVendorEditor.Entry;
		set => pairVendorEditor.Entry = value;
	}
	private Panel PairVendorButton { get; set; }
	private readonly record struct PairVendorDraft( string Id, int Revision, VendorStatus Status = VendorStatus.None );
	private PairVendorDraft pairVendor = new( "", 0 );
	private PairVendorControls pairVendorEditor = new();

	private void ResetJointSellers()
	{
		SetJointPage( 1 );
		pairVendorEditor = new();
		pairVendor = new( "", pairVendor.Revision + 1 );
		if ( pendingResultButton == PairVendorButton ) pendingResultButton = resultOrigin = null;
	}

	private sealed class JointChoices
	{
		internal PairReview Pair { get; init; }
		internal PairVendorDraft Vendor { get; init; }
		internal TextEntry Field { get; init; }
		internal readonly Panel[] Buttons = new Panel[2];
		internal IDisposable Request;
		internal double Deadline = RealTime.NowDouble + 10;
		internal string[] Ids { get; set; }
		internal bool HasNext { get; set; }
		internal bool Retry;
	}

	private Panel LoadJointButton { get; set; }
	private JointChoices jointChoices;
	private (int Page, int Revision) jointCursor = (1, 0);

	private void ClearJointChoices( int page = 1 )
	{
		var old = jointChoices;
		jointChoices = null;
		jointCursor = (page, jointCursor.Revision + 1);
		if ( pendingResultButton == LoadJointButton ) pendingResultButton = resultOrigin = null;
		old?.Request?.Dispose();
	}
	private Panel JointRead { get; set; }
	private (int Page, int Revision, GuideFeedback? Hint) jointSellers = (1, 0, null);

	private void SetJointPage( int page, GuideFeedback? hint = null )
	{
		if ( pairReview != null || pairStatus != null ) ResetPairProtection();
		ClearJointChoices();
		jointSellers = (page, jointSellers.Revision + 1, hint);
		if ( pendingResultButton == JointRead ) pendingResultButton = resultOrigin = null;
	}
	private Panel ReplacementRead { get; set; }
	private (int Page, int Revision) replacementCursor = (1, 0);
	private bool replacementRequested;

	private void SetReplacementPage( int page )
	{
		if ( pairReview != null || pairStatus != null ) ResetPairProtection();
		replacementCursor = (page, replacementCursor.Revision + 1);
		replacementRequested = false;
		if ( pendingResultButton == ReplacementRead ) pendingResultButton = resultOrigin = null;
	}

	private DiscardStack reviewToReveal;
	private Panel reviewOrigin;
	private (DiscardStack Stack, string Text, int Revision) keepDraft;
	private Panel ZeroRemovalButton { get; set; }
	private bool discardDetailsOpen;
	private TopicVisit zeroRemovalVisit;
	private GuideFeedback? zeroRemovalHint;

	private void ClearDiscard()
	{
		if ( giveReturn.HasValue ) pageReturnFocus = null;
		giveReturn = null;
		ClearDiscardLimit();
		reviewToReveal = null;
		reviewOrigin = null;
		keepDraft = default;
		ClearLocks();
		CancelDepletedReview();
		confirmedHeldId = null;
		pickedRowDisplay = null;
		returnedRestockFocus = null;
		RestockEntry = null;
		SetRestockTarget( "" );
		SetReplacementPage( 1 );
		ResetJointSellers();
		zeroRemovalVisit = null;
		zeroRemovalHint = null;
		inventoryReturnOrigin = null;
		discardDetailsOpen = false;
		if ( pendingResultButton == ZeroRemovalButton ) pendingResultButton = resultOrigin = null;
		discard = null;
		ForgetGiveRecipient();
		detachDiscard?.Invoke();
		detachDiscard = null;
	}

	private bool OwnsStack( DiscardStack stack ) => stack != null && ReferenceEquals( discard, stack ) &&
		topic == Inventory && visit?.EditorKey == stack.Editor &&
		stack.Quantity >= 1 && stack.Quantity <= DiscardMaximum( stack ) && visit.IsCurrent( Scene );

	private bool SameStack( DiscardStack stack ) => OwnsStack( stack ) && InventoryDraft == stack.Id &&
		(stack.LowMaximum == 0 || stack.Request != Guid.Empty || stack.Stage == DiscardStage.Result ||
			CurrentLowMaximum( stack.LowMaximum ));

	private sealed record LimitRead( TopicVisit Source, DiscardStack Stack, TextEntry Field, Guid Nonce, double Deadline );
	private LimitRead discardLimitRead;
	private Panel DiscardLimitButton { get; set; }

	private void ClearDiscardLimit()
	{
		if ( discardLimitRead == null ) return;
		discardLimitRead = null;
#if !SERVER
		GameManager.DiscardLimitReply -= ReceiveDiscardLimit;
#endif
	}

	private bool CurrentLimitRead( LimitRead read ) =>
		read.Source == visit && ReferenceEquals( read.Stack, discard ) && read.Stack.Request == Guid.Empty &&
		ReferenceEquals( read.Field, InventoryEntry ) && InventoryEntry.IsValid() && SameStack( read.Stack ) &&
		ReferenceEquals( ActiveOverlay( Scene ), this ) && !serverProtectedIdFilled;

	private void ValidateDiscardLimit()
	{
		if ( discardLimitRead is not { } read ) return;
		if ( !CurrentLimitRead( read ) || RealTime.NowDouble >= read.Deadline ) ClearDiscardLimit();
	}

	private void UpdateDraftLimit( DiscardStack stack, int limit )
	{
		// A limit reply replaces the selection object, but does not edit the player's keep text.
		discard = stack with { Stage = DiscardStage.Choose, CheckedLimit = limit };
		if ( ReferenceEquals( keepDraft.Stack, stack ) )
			keepDraft = (discard, keepDraft.Text, keepDraft.Revision + 1);
	}

#if !SERVER
#endif

	private void ReceiveDiscardLimit( Guid request, int limit )
	{
		if ( discardLimitRead is not { } read || request != read.Nonce || limit is < 0 or > 8 ) return;
		ValidateDiscardLimit();
		if ( !ReferenceEquals( discardLimitRead, read ) ) return;
		ClearDiscardLimit();
		UpdateDraftLimit( read.Stack, limit );
		if ( (InputFocus.Next ?? InputFocus.Current) == DiscardLimitButton ) QueueGuideResult( DiscardLimitButton );
	}

	private static int DiscardMaximum( DiscardStack stack ) => Math.Min( stack.Count, 8 );

	private bool CurrentLowMaximum( int maximum ) =>
		LowStockEntry.IsValid() && LowStockEntry.Text == lowStock.Text &&
		TryStackLimit( lowStock.Text, out var current ) && current == maximum;

	private bool MatchesHeldPage( HeldPage displayed ) => displayed.Reclaim is { } origin
		? displayed.Exact != null && displayed.Page == 1 && CurrentReclaimChoices( origin )
		: displayed.TagQuery is { } query
		? query == inventoryQuery && displayed.Page == query.Page && InventorySearchEntry.IsValid() &&
			InventorySearchEntry.Text == query.Text && CanPickExact
		: displayed.Exact is { } exact
		? displayed.Page == 1 && (displayed.Slot is { } slot
			? CurrentSlot( slot ) && slot.Id == exact.Id && quickOwner?.IsCurrent( Scene ) == true
			: exact.Id == inventoryQuery.Text && InventorySearchEntry.IsValid() &&
			InventorySearchEntry.Text == exact.Id) && InventoryDraft == exact.Draft && inventoryRevision == exact.Revision &&
			CanPickExact
		: displayed.ProtectionDraft is { } draft
		? (displayed.Page, displayed.ProtectionPageRevision) == unprotectedCursor &&
			displayed.ProtectionLanguage == Game.Language?.SelectedCode && MatchesProtectionDraft( draft )
		: displayed.LowMaximum > 0
		? displayed.Page == lowStock.Page && CurrentLowMaximum( displayed.LowMaximum )
		: displayed.Page == Page && MatchesHeldMode( displayed );

	private bool MatchesHeldMode( HeldPage displayed ) =>
		displayed.Mode == heldMode &&
		(!labelHeld || displayed.LabelFrench == FrenchSelected()) && CurrentHeldFilter;


	private void ClearProtectedSelection()
	{
		if ( serverProtectedIdFilled )
		{
			ForgetFood();
			foodHint = null;
			foodSnapshot = null;
			protectionHint = stackDetailsHint = null;
		}
		personalSelection = null;
		depletedSelection = null;
		serverProtectedIdFilled = false;
		if ( !protectedIdFilled ) return;
		confirmedHeldId = null;
		pickedRowDisplay = null;
		protectedIdFilled = false;
		if ( !InventoryEntry.IsValid() ) return;
		InventoryEntry.Text = "";
		InventoryEntry.ClearUndoHistory();
		inventoryRevision++;
	}

	private sealed class StackLockCheck
	{
		internal bool Reviewed { get; init; }
		internal TextEntry Field { get; init; }
		internal bool ChangeTimedOut;
		internal bool ReadUnavailable { get; set; }
		internal bool ReadTimedOut;
		internal int SlotRevision { get; init; }
		internal bool SetB { get; init; }
		internal Guid Request { get; } = Guid.NewGuid();
		internal double Deadline { get; } = RealTime.NowDouble + 10;
		internal TopicVisit Source { get; init; }
		internal string Id, Language;
		internal int Draft, Revision;
		internal DiscardStack Stack;
		internal HeldPage Page;
		internal Action Detach;
		internal (int Held, bool Personal, bool Server)? Result;
		internal bool Expired;
	}

	private StackLockCheck stackLocks;
	private Panel StackLocksButton { get; set; }

	private void ClearStackLocks()
	{
		var old = stackLocks;
		stackLocks = null;
		old?.Detach?.Invoke();
		if ( pendingResultButton != null && pendingResultButton == StackLocksButton )
			pendingResultButton = resultOrigin = null;
	}

#if !SERVER
#else
#endif

	partial void RetireMealControls();


	private void ForgetFood( bool offline = false )
	{
		ResetMealChoice( offline && (mealChoice != null || mealHint.HasValue) ? GuideFeedback.Reconnect : null );
		RetireMealControls();
		if ( pendingFood != null ) pendingFood.Receipt = Guid.Empty;
		pendingFood = null;
	}

	private protected override void Close()
	{
		ClearWorkspace();
		ClearBuildGuide();
		RetireColors();
		ClearFavoriteCheck();
		ClearLawChoices();
		ClearChatTime();
		ClearAsideWindow();
		ClearSnapshot();
		ClearCurrentUniform();
		ForgetRemoval();
		ClearDraftCheck();
		ClearGarageRoom();
		ClearRide();
		rideId = "";
		passengersNeeded = 1;
		if ( modelFit ) SetCombinedPage( 1 );
		else ClearModelPage();
		modelFit = false;
		ClearFinderRead();
		ClearInventorySpace();
		ClearLockCount();
		paymentRecipient = null;
		suggestedName = null;
		ClearPurchaseReview();
		ClearVendorChoices( true );
		ClearShopChoices();
		firstRestock = null;
		ClearBatchCheck();
		ClearProgress();
		heldMode = HeldMode.Id;
		ClearProtectedSelection();
		ClearDiscard();
		ResetCitizen();
		heldPage = null;
		ForgetFood();
		foodSnapshot = null;
		previousShopDraft = null;
		pendingShopDraft = null;
		reportReturn = null;
		ClearQuickSlots();
		ResetTag();
		base.Close();
	}

	protected override void OnDestroy()
	{
		ClearWorkspace();
		ClearBuildGuide();
		RetireColors();
		ClearFavoriteCheck();
		ClearLawChoices();
		ClearChatTime();
		ClearAsideWindow();
		ClearSnapshot();
		ClearCurrentUniform();
		ForgetRemoval();
		ClearDraftCheck();
		ClearGarageRoom();
		ClearRide();
		rideId = "";
		passengersNeeded = 1;
		if ( modelFit ) SetCombinedPage( 1 );
		else ClearModelPage();
		modelFit = false;
		ClearFinderRead();
		ClearInventorySpace();
		ClearLockCount();
		paymentRecipient = null;
		suggestedName = null;
		ClearPurchaseReview();
		ClearVendorChoices( true );
		ClearShopChoices();
		firstRestock = null;
		ClearBatchCheck();
		ClearProgress();
		heldMode = HeldMode.Id;
		ClearProtectedSelection();
		ClearDiscard();
		ResetCitizen();
		heldPage = null;
		ForgetFood();
		foodSnapshot = null;
		previousShopDraft = null;
		pendingShopDraft = null;
		reportReturn = null;
		ResetTag();
		ClearQuickSlots();
		base.OnDestroy();
	}

	private bool EmptyMealDraft => InventoryDraft.Length == 0 && pendingFood == null && discard == null;

	private void DetachMealChoice()
	{
#if !SERVER
		GameManager.SuggestedMealReply -= ReceiveMealChoice;
#endif
	}

	private void ResetMealChoice( GuideFeedback? hint = null )
	{
		if ( mealChoice == null && mealHint == hint ) return;
		DetachMealChoice();
		mealChoice = null;
		mealHint = hint;
		suggestionRevision++;
		if ( pendingResultButton == MealChoiceButton ) pendingResultButton = resultOrigin = null;
	}

	private bool CurrentMealChoice( MealChoice choice ) =>
		choice != null && choice == mealChoice && topic == Inventory && choice.Source == visit &&
		choice.Draft == inventoryRevision && choice.Language == Game.Language?.SelectedCode &&
		ReferenceEquals( choice.Field, InventoryEntry ) && choice.Field.IsValid() && choice.Picker == heldPage &&
		EmptyMealDraft && choice.Source.IsCurrent( Scene ) && ReferenceEquals( ActiveOverlay( Scene ), this );

	private void ReceiveMealChoice( Guid request, string id, int gain )
	{
		if ( mealChoice is not { Id: null } choice || request != choice.Request ||
			RealTime.NowDouble >= choice.Deadline || !CurrentMealChoice( choice ) ||
			(id == "" ? gain != 0 : id == null || !AddonMetadata.ValidId( id ) || gain is < 1 or > 100) ) return;

		DetachMealChoice();
		choice.Id = id;
		choice.Gain = gain;
		suggestionRevision++;
		if ( (InputFocus.Next ?? InputFocus.Current) == MealChoiceButton ) QueueGuideResult( MealChoiceButton );
	}

	private Panel BoundLocksButton { get; set; }
	private Panel PersonalLocksButton { get; set; }
	private (int Page, int Revision) personalCursor = (1, 0);
	private LockPage personalLocks;
	private string personalSelection;
	private IDisposable personalRead;
	private GuideFeedback? personalLocksHint;

	private void ClearPersonalLocks()
	{
		personalCursor = (personalCursor.Page, personalCursor.Revision + 1);
		personalLocks = null;
		personalLocksHint = null;
		if ( pendingResultButton == PersonalLocksButton || pendingResultButton == BoundLocksButton ) pendingResultButton = resultOrigin = null;
		personalRead?.Dispose();
		personalRead = null;
	}

	private Panel DepletedPickerButton { get; set; }
	private LockPage locks;

	private sealed class LockPage
	{
		internal string Language { get; } = Game.Language?.SelectedCode;
		internal Guid Request { get; } = Guid.NewGuid();
		internal double Deadline { get; } = RealTime.NowDouble + 10;
		internal TopicVisit Source;
		internal (int Page, int Revision) Cursor;
		internal StackDirectory Directory { get; init; }
		internal bool Largest => Directory == StackDirectory.Largest;
		internal bool Smallest => Directory == StackDirectory.Smallest;
		internal InventoryQuery? Minimum;
		internal InventoryQuery? RangeMaximum;
		internal bool Delisted => Directory == StackDirectory.Delisted;
		internal HeldItem FailedInspection;
		internal (string Id, int Draft, int Protection, DiscardStack Stack) Draft;
		internal HeldItem[] Items;
		internal bool TimedOut;
	}

	private bool LockDraftCurrent( (string Id, int Draft, int Protection, DiscardStack Stack) shown ) =>
		MatchesProtectionDraft( shown ) && heldPage is not { Items: null, TimedOut: false };

	private bool MatchesProtectionDraft( (string Id, int Draft, int Protection, DiscardStack Stack) shown ) =>
		InventoryEntry.IsValid() && shown.Id == InventoryDraft && shown.Draft == inventoryRevision &&
		shown.Protection == protectionRevision && ReferenceEquals( shown.Stack, discard ) &&
		(discard == null || discard.Stage == DiscardStage.Choose) && depletedReview == null && pendingFood == null;

	private bool CurrentLocks( LockPage page ) => page != null && page == locks && topic == Inventory &&
		page.Source == visit && page.Cursor == protectedCursor && page.Source.IsCurrent( Scene ) && LockDraftCurrent( page.Draft );

	private void StopLockRead()
	{
#if !SERVER
		GameManager.DepletedLocksReply -= ReceiveLocks;
#endif
	}

	private void ClearLocks()
	{
		ClearLabelChoices();
		ClearPersonalLocks();
		if ( heldPage?.ProtectionDraft != null ) heldPage = null;
		ClearReclaimChoices();
		ClearDepletedRows();
	}

	private void ClearDepletedRows()
	{
		if ( locks == null ) return;
		StopLockRead();
		locks = null;
		if ( pendingResultButton == DepletedPickerButton ) pendingResultButton = resultOrigin = null;
	}

	private void ReceiveLocks( Guid request, int page, string rows )
	{
		if ( locks is not { Items: null, TimedOut: false } pending || request != pending.Request ||
			page != pending.Cursor.Page || RealTime.NowDouble >= pending.Deadline || !CurrentLocks( pending ) ||
			rows == null || rows.Length > 263 ) return;
		var items = new List<HeldItem>();
		if ( rows.Length > 0 )
		{
			foreach ( var id in rows.Split( '\n' ) )
			{
				if ( items.Count == 4 || !AddonMetadata.ValidId( id ) || items.Any( item => item.Id == id ) ) return;
				items.Add( new() { Id = id } );
			}
		}
		StopLockRead();
		pending.Items = items.ToArray();
		if ( (InputFocus.Next ?? InputFocus.Current) == DepletedPickerButton ) QueueGuideResult( DepletedPickerButton );
	}

#if !SERVER
	private void ReceiveUnprotectedChoices( Guid nonce, string first, string second, string third, string fourth )
	{
		if ( heldPage is not { ProtectionDraft: not null, Items: null, TimedOut: false } rows ||
			rows.RequestId != nonce || topic != Inventory || rows.Source != visit || !rows.Source.IsCurrent( Scene ) ||
			!ReferenceEquals( ActiveOverlay( Scene ), this ) || !MatchesHeldPage( rows ) ||
			RealTime.NowDouble >= rows.Deadline || !TryStackChoiceIds( first, second, third, fourth, out var items ) ) return;
		GameManager.UnprotectedChoicesReply -= ReceiveUnprotectedChoices;
		rows.Items = items;
		if ( (InputFocus.Next ?? InputFocus.Current) == UnprotectedPicker ) QueueGuideResult( UnprotectedPicker );
	}

#endif

	private enum StackDirectory { Eligible, Largest, Delisted, Smallest, High }
	private Panel HighChoicesButton { get; set; }
	private Panel RangeButton { get; set; }
	private TextEntry RangeEntry { get; set; }
	private InventoryQuery rangeMaximum = new( "9999", 1, 0 );
	private StackDirectory activeDirectory;
	private Panel SmallestChoicesButton { get; set; }

	private Panel DelistedChoicesButton { get; set; }
	private Panel LargestChoicesButton { get; set; }
	private Panel ReclaimChoicesButton { get; set; }
	private Panel StackChoiceOrigin( StackDirectory directory ) => directory switch
	{
		StackDirectory.Delisted => DelistedChoicesButton,
		StackDirectory.Largest => LargestChoicesButton,
		StackDirectory.Smallest => SmallestChoicesButton,
		StackDirectory.High => reclaimChoices?.RangeMaximum != null ? RangeButton : HighChoicesButton,
		_ => ReclaimChoicesButton
	};
	private LockPage reclaimChoices;
	private (int Page, int Revision) reclaimChoiceCursor = (1, 0);

	private void DetachReclaimChoices()
	{
#if !SERVER
		GameManager.ReclaimableChoicesReply -= ReceiveReclaimChoices;
		GameManager.LargestStackChoicesReply -= ReceiveReclaimChoices;
		GameManager.SmallestStackChoicesReply -= ReceiveReclaimChoices;
		GameManager.HighStackChoicesReply -= ReceiveReclaimChoices;
		GameManager.StackRangeReply -= ReceiveReclaimChoices;
		GameManager.DelistedStackChoicesReply -= ReceiveReclaimChoices;
#endif
	}

	private Panel RangeReviewButton { get; set; }
	private Panel RangeConfirmButton { get; set; }
	private sealed record RangeProtection( LockPage Page, string[] Ids, PageQuantities Snapshot, int[] Quantities,
		bool Sent = false, int? Added = null )
	{
		internal string Selection => string.Join( ", ", Ids.Select( (id, index) => $"{id} × {Quantities[index]}" ) );
	}
	private RangeProtection rangeProtection;
	private int rangeReviewRevision;
	private IDisposable rangeObserver;
	private Panel RangeCountButton { get; set; }
	private sealed record PageQuantities( LockPage Page, string[] Ids, int[] Values = null, bool Failed = false, int Selected = 0 )
	{
		internal Panel[] Picks { get; } = new Panel[4];
		internal bool Includes( int index ) => (Selected & (1 << index)) != 0;
	}
	private PageQuantities rangeCounts;
	private IDisposable rangeCountObserver;
	private Panel RangeLocksButton { get; set; }
	private sealed record RangeLockRow( string Id, bool Present, bool Personal, bool Server );
	private sealed record RangeLockRead( PageQuantities Source, string[] Ids, RangeLockRow[] Rows = null, bool Failed = false );
	private RangeLockRead rangeLockRead;
	private IDisposable rangeLockObserver;

	private void ForgetRangeLocks()
	{
		rangeLockRead = null;
		rangeLockObserver?.Dispose();
		rangeLockObserver = null;
		if ( pendingResultButton == RangeLocksButton ) pendingResultButton = resultOrigin = null;
	}

	private void ForgetRangeCounts()
	{
		ForgetRangeLocks();
		rangeCounts = null;
		rangeCountObserver?.Dispose();
		rangeCountObserver = null;
		if ( pendingResultButton == RangeCountButton ) pendingResultButton = resultOrigin = null;
	}

#if !SERVER
#endif

	private void ClearRangeProtection()
	{
		rangeReviewRevision++;
		rangeProtection = null;
		rangeObserver?.Dispose();
		rangeObserver = null;
		if ( pendingResultButton == RangeReviewButton || pendingResultButton == RangeConfirmButton )
			pendingResultButton = resultOrigin = null;
	}

#if !SERVER
#endif

	private void ClearReclaimChoices()
	{
		if ( reclaimChoices == null ) return;
		ForgetRangeCounts();
		ClearRangeProtection();
		DetachReclaimChoices();
		if ( heldPage?.Reclaim != null ) heldPage = null;
		reclaimChoices = null;
		reclaimChoiceCursor = (reclaimChoiceCursor.Page, reclaimChoiceCursor.Revision + 1);
		if ( pendingResultButton == RangeButton || pendingResultButton == HighChoicesButton || pendingResultButton == ReclaimChoicesButton || pendingResultButton == LargestChoicesButton || pendingResultButton == SmallestChoicesButton || pendingResultButton == DelistedChoicesButton ) pendingResultButton = resultOrigin = null;
	}

	private bool CurrentReclaimChoices( LockPage rows ) =>
		rows != null && rows == reclaimChoices && rows.Source == visit && topic == Inventory &&
		(rows.Directory == StackDirectory.High
			? rows.Minimum == lowStock && LowStockEntry.IsValid() && LowStockEntry.Text == lowStock.Text &&
				(rows.RangeMaximum == null || (rows.RangeMaximum == rangeMaximum && RangeEntry.IsValid() && RangeEntry.Text == rangeMaximum.Text))
			: rows.Directory == activeDirectory) &&
		rows.Cursor == reclaimChoiceCursor && (!rows.Delisted || CurrentHeldFilter) && rows.Language == Game.Language?.SelectedCode &&
		rows.Source.IsCurrent( Scene ) && MatchesProtectionDraft( rows.Draft ) &&
		ReferenceEquals( ActiveOverlay( Scene ), this );

	private static bool TryStackChoiceIds( string first, string second, string third, string fourth, out HeldItem[] choices )
	{
		choices = null;
		var items = new List<HeldItem>();
		var empty = false;
		foreach ( var id in new[] { first, second, third, fourth } )
		{
			if ( id == "" ) { empty = true; continue; }
			if ( empty || !AddonMetadata.ValidId( id ) || items.Any( item => item.Id == id ) ) return false;
			items.Add( new() { Id = id } );
		}
		choices = items.ToArray();
		return true;
	}

	private void ReceiveReclaimChoices( Guid nonce, string first, string second, string third, string fourth )
	{
		if ( reclaimChoices is not { } rows || rows.Request != nonce || rows.Items != null ||
			!CurrentReclaimChoices( rows ) || rows.TimedOut || RealTime.NowDouble >= rows.Deadline ) return;
		if ( !TryStackChoiceIds( first, second, third, fourth, out var items ) ) return;
		DetachReclaimChoices();
		rows.Items = items;
		if ( (InputFocus.Next ?? InputFocus.Current) == StackChoiceOrigin( rows.Directory ) ) QueueGuideResult( StackChoiceOrigin( rows.Directory ) );
	}

	private void CancelDepletedReview()
	{
		if ( lockPlan is { Query: null } ) DropLockPlan();
		if ( depletedReview == null ) return;
#if !SERVER
		GameManager.DepletedRemovalReply -= ReceiveDepletedRemoval;
#endif
		depletedReview = null;
		protectedCursor = (protectedCursor.Page, protectedCursor.Revision + 1);
		if ( pendingResultButton == ReviewDepletedButton || pendingResultButton == ConfirmDepletedButton )
			pendingResultButton = resultOrigin = null;
	}

	private void ValidateDepletedReview()
	{
		if ( depletedReview is not { } review ) return;
		if ( topic != Inventory || review.Source != visit || review.Cursor != protectedCursor ||
			review.Draft != inventoryRevision || review.Language != Game.Language?.SelectedCode ||
			!ReferenceEquals( review.Stack, discard ) || !ReferenceEquals( ActiveOverlay( Scene ), this ) )
		{
			CancelDepletedReview();
			return;
		}
		if ( !review.Source.IsCurrent( Scene ) ) protectedHint = GuideFeedback.Reconnect;
		else if ( RealTime.NowDouble >= review.Deadline ) protectedHint = GuideFeedback.DepletedTimeout;
		else return;
		CancelDepletedReview();
	}

	private void ReceiveDepletedRemoval( Guid request, Guid token, int count )
	{
#if !SERVER
		if ( depletedReview is not { Count: null } review || request != review.Nonce ||
			count is < 0 or > 64 || (token == Guid.Empty) != (count == 0) ) return;
		ValidateDepletedReview();
		if ( !ReferenceEquals( review, depletedReview ) ) return;
		GameManager.DepletedRemovalReply -= ReceiveDepletedRemoval;
		depletedReview = review with { Token = token, Count = count };
		if ( (InputFocus.Next ?? InputFocus.Current) == ReviewDepletedButton ) QueueGuideResult( ReviewDepletedButton );
#endif
	}

#if !SERVER
#endif

	private Panel LockCountButton { get; set; }
	private sealed class LockCountCheck
	{
		public TopicVisit Source { get; init; }
		public double Deadline { get; } = RealTime.NowDouble + 10;
		public IDisposable Request { get; set; }
		public (int Used, int Limit, int Depleted)? Counts { get; set; }
	}

	private LockCountCheck lockCount;
	private int lockCountRevision;
	private bool lockCountRetry { get; set; }
	private bool lockCountOffline { get; set; }

	private void ClearLockCount( bool keepStack = false )
	{
		if ( !keepStack ) ClearStackLocks();
		var old = lockCount;
		lockCount = null;
		lockCountRevision++;
		lockCountRetry = lockCountOffline = false;
		if ( pendingResultButton == LockCountButton ) pendingResultButton = resultOrigin = null;
		old?.Request?.Dispose();
	}

#if !SERVER
#endif

	private sealed record LockPlan( TopicVisit Source, string Language, (int Page, int Revision) Cursor,
		DiscardStack Stack, InventoryQuery? Query, Guid Request, double Deadline,
		Guid Token = default, int? Additions = null, int Available = 0, bool Unlock = false, int? Removals = null, QuickUnlockSelection Quick = null, bool Delisted = false, InventoryQuery? Low = null, bool High = false, PairReview Pair = null );
	private LockPlan lockPlan;
	private sealed record BatchCheck( Guid Request, TopicVisit Source, string Language, double Deadline,
		int Revision, int Cursor, int Slots, int Tags, InventoryQuery Low, bool Unlock, DiscardStack Stack, int Draft,
		(int Changed, int Remaining)? Counts = null, PairReview Pair = null );
	private BatchCheck batchCheck;

#if !SERVER
#endif

	private void ClearBatchCheck()
	{
		if ( batchCheck == null ) return;
#if !SERVER
		GameManager.ProtectionBatchResult -= ReceiveBatchResult;
#endif
		batchCheck = null;
		if ( protectedHint == GuideFeedback.BatchResult ) protectedHint = null;
		if ( lowStockHint == GuideFeedback.BatchResult ) lowStockHint = null;
		if ( quickUnlockHint == GuideFeedback.BatchResult ) quickUnlockHint = null;
		if ( tagHint == GuideFeedback.BatchResult ) tagHint = null;
	}

	private void ValidateBatchCheck()
	{
		if ( batchCheck is not { } check ) return;
		if ( topic != Inventory || check.Source != visit || check.Language != Game.Language?.SelectedCode ||
			check.Revision != protectionRevision || check.Cursor != protectedCursor.Revision ||
			check.Draft != inventoryRevision || !ReferenceEquals( check.Stack, discard ) ||
			check.Slots != quickRevision || check.Tags != tagRevision || check.Low != lowStock ||
			!ReferenceEquals( ActiveOverlay( Scene ), this ) || !check.Source.IsCurrent( Scene ) ||
			(check.Pair != null && (!PairDraftCurrent( check.Pair ) || !check.Pair.First.Owner.IsCurrent( Scene ))) ||
			(check.Pair == null && protectedHint != GuideFeedback.BatchResult && lowStockHint != GuideFeedback.BatchResult &&
				quickUnlockHint != GuideFeedback.BatchResult && tagHint != GuideFeedback.BatchResult) )
		{
			ClearBatchCheck();
			return;
		}
		if ( RealTime.NowDouble < check.Deadline ) return;
		if ( check.Counts.HasValue ) ClearBatchCheck();
		else FinishBatchCheck( check, -1, -1 );
	}

	private void FinishBatchCheck( BatchCheck check, int changed, int remaining )
	{
#if !SERVER
		GameManager.ProtectionBatchResult -= ReceiveBatchResult;
#endif
		batchCheck = check with { Counts = (changed, remaining), Deadline = RealTime.NowDouble + 10 };
	}

#if !SERVER
	private void ReceiveBatchResult( Guid request, int changed, int remaining )
	{
		if ( batchCheck is not { } check || check.Request != request || check.Counts.HasValue ) return;
		ValidateBatchCheck();
		if ( ReferenceEquals( batchCheck, check ) ) FinishBatchCheck( check, changed, remaining );
	}
#endif
	private Panel ConfirmHeldButton { get; set; }
	private Panel CancelHeldButton { get; set; }

	private void DropLockPlan()
	{
		if ( lockPlan == null ) return;
#if !SERVER
		GameManager.HeldProtectionReviewReply -= ReceiveLockPlan;
		GameManager.TaggedUnlockReviewReply -= ReceiveTagUnlock;
#endif
		highUnlockRead?.Dispose();
		highUnlockRead = null;
		if ( lockPlan.Pair != null ) pairRevision++;
		if ( lockPlan.Quick != null ) quickUnlockRevision++;
		if ( lockPlan.Query == null ) protectedCursor = (protectedCursor.Page, protectedCursor.Revision + 1);
		lockPlan = null;
	}

	private void ValidateLockPlan()
	{
		if ( lockPlan is not { } plan ) return;
		var expired = RealTime.NowDouble >= plan.Deadline;
		if ( !expired && topic == Inventory && plan.Source == visit && plan.Language == Game.Language?.SelectedCode &&
			plan.Cursor == protectedCursor && ReferenceEquals( plan.Stack, discard ) &&
			(plan.Pair == null || (PairDraftCurrent( plan.Pair ) && plan.Pair.First.Owner.IsCurrent( Scene ))) &&
			(plan.Low is not { } threshold || (threshold == lowStock && LowStockEntry.IsValid() && LowStockEntry.Text == threshold.Text)) &&
			(plan.Quick == null || (ReferenceEquals( plan.Quick, quickUnlock ) && CurrentUnlockSlots( plan.Quick.Slots ))) &&
			ReferenceEquals( ActiveOverlay( Scene ), this ) && plan.Source.IsCurrent( Scene ) &&
			(plan.Query is not { } query || (query == inventoryQuery && InventorySearchEntry.IsValid() &&
				InventorySearchEntry.Text == query.Text)) ) return;
		if ( plan.Pair != null )
		{
			ResetPairProtection();
			pairExpired = expired && PairDraftCurrent( plan.Pair );
		}
		else if ( plan.Quick != null )
		{
			ClearQuickUnlock();
			if ( expired ) quickUnlockHint = GuideFeedback.LockTimeout;
		}
		else if ( plan.Query != null ) ResetTag( expired ? GuideFeedback.LockTimeout : null );
		else
		{
			DropLockPlan();
			if ( plan.Low != null ) lowStockHint = expired ? GuideFeedback.LockTimeout : null;
			else protectedHint = expired ? GuideFeedback.LockTimeout : null;
		}
	}

#if !SERVER
#endif

#if !SERVER
	private void ReceiveTagUnlock( Guid request, Guid token, int count )
	{
		if ( lockPlan is not { Unlock: true, Removals: null } plan || request != plan.Request ||
			(plan.Query == null && !plan.Delisted && plan.Low == null && plan.Pair == null) ||
			(plan.Pair != null && count > 2) ||
			count is < 0 or > 64 || (count == 0) != (token == Guid.Empty) ||
			(plan.Quick != null && count > plan.Quick.Count) ) return;
		ValidateLockPlan();
		if ( !ReferenceEquals( plan, lockPlan ) ) return;
		GameManager.TaggedUnlockReviewReply -= ReceiveTagUnlock;
		lockPlan = plan with { Token = token, Removals = count };
		var origin = plan.Pair != null ? PairUnlockButton : plan.High ? UnlockHighButton : plan.Low != null ? UnlockLowButton : plan.Delisted ? UnlockDelistedButton : plan.Quick == null ? TagUnlockButton : QuickUnlockButton;
		if ( (InputFocus.Next ?? InputFocus.Current) == origin ) QueueGuideResult( origin );
	}

	private void ReceiveLockPlan( Guid request, Guid token, int additions, int available )
	{
		if ( lockPlan is not { Unlock: false, Additions: null } plan || request != plan.Request ||
			additions < 0 || available is < 0 or > 64 || (plan.Pair != null && additions > 2) || (plan.Quick != null && additions > plan.Quick.Count) ||
			(token != Guid.Empty && (additions == 0 || additions > available)) ) return;
		ValidateLockPlan();
		if ( !ReferenceEquals( plan, lockPlan ) ) return;
		GameManager.HeldProtectionReviewReply -= ReceiveLockPlan;
		GameManager.TaggedUnlockReviewReply -= ReceiveTagUnlock;
		lockPlan = plan with { Token = token, Additions = additions, Available = available };
		var origin = plan.Pair != null ? PairReviewButton : plan.High ? ProtectHighButton : plan.Low != null ? ProtectLowButton : plan.Quick != null ? ReviewQuickButton : plan.Delisted ? ProtectDelistedButton : plan.Query == null ? ProtectHeldButton : TagPreviewButton;
		if ( (InputFocus.Next ?? InputFocus.Current) == origin ) QueueGuideResult( origin );
	}

#endif

	private void ForgetQuickCounts()
	{
		CancelQuickRefresh();
		foreach ( var slot in quickSlots ) slot.ForgetCount();
	}

	// A new menu visit: retire Settings and the build-guide return, then start a fresh visit for this account.
	// Old topic state is no longer reset here: only Home, the rail pages and the build workspace render (R-11 step 4).
	private void BeginVisit( bool pagingVehicles = false )
	{
		RetireColors();
		visit = new TopicVisit();
		if ( Connection.Local is { } ownerConnection && HasSession( visit.Manager, ownerConnection.Id ) )
			guideAccount ??= ownerConnection.SteamId.Value;
	}

	// The old Reports receipts view is gone (R-11): a report never returns to it.
	internal static bool RememberReceiptFocus( Scene scene ) => false;

	// Remembers the focused menu control before private replies cover the menu (ResumeAfterCover returns to it).
	internal static void RememberPageFocus( Scene scene )
	{
		if ( ActiveOverlay( scene ) is not DrnMenuShell guide ) return;
		var target = InputFocus.Next ?? InputFocus.Current;
		guide.pageReturnFocus = target.IsValid() && target.AncestorsAndSelf.Contains( guide.Panel ) ? target : null;
	}

	// After private replies or a report covered the menu: put focus back on the menu control that had it, if the
	// reader still holds focus. Pages keep their own state, so nothing else is restored (R-11 step 5).
	internal static void ResumeAfterCover( Scene scene, Panel replyRoot = null )
	{
		if ( !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene ||
			ActiveOverlay( scene ) is not DrnMenuShell guide || guide.visit == null ) return;
		var target = guide.pageReturnFocus;
		guide.pageReturnFocus = null;
		if ( replyRoot.IsValid() && target.IsValid() && target.AncestorsAndSelf.Contains( guide.Panel ) &&
			(InputFocus.Next ?? InputFocus.Current)?.AncestorsAndSelf.Contains( replyRoot ) == true &&
			guide.visit.IsCurrent( scene ) )
			target.Focus();
	}

	// Returning to the same ID or page must not revive callbacks from an earlier edit.
	private static bool TryStackLimit( string text, out int count ) =>
		TryBudgetPrice( text, out count ) && text.Length <= 4 && count is >= 1 and <= 9999;

	private Panel LabelPickButton { get; set; }
	private TagChoices labelChoices;
	private IDisposable labelObserver;

	private void ClearLabelChoices()
	{
		labelChoices = null;
		labelObserver?.Dispose();
		labelObserver = null;
		if ( pendingResultButton == LabelPickButton || pendingResultButton == LabelTotalsButton ) pendingResultButton = resultOrigin = null;
	}

	private Panel RangeTotalsButton { get; set; }
	private Panel RoomiestButton { get; set; }
	private Panel CheapestButton { get; set; }
	private Panel SuitablePriceButton { get; set; }
	private IDisposable suitablePriceRequest;
	// Only one finder can be open. A second bound identifies the inventory range.
	private sealed record FinderRead( TopicVisit Source, InventoryQuery Query, InventoryQuery? Upper, string Language,
		Guid Request, double Deadline, string Result = null, int Passengers = 0, string Listing = null, BudgetView? Ceiling = null );
	private FinderRead finderRead;

	private void ClearFinderRead()
	{
		if ( finderRead == null ) return;
		suitablePriceRequest?.Dispose();
		suitablePriceRequest = null;
#if !SERVER
		GameManager.StackRangeTotalsReply -= ReceiveRangeTotals;
		GameManager.CheapestVehicleReply -= ReceiveCheapest;
#endif
		finderRead = null;
		if ( pendingResultButton == RoomiestButton || pendingResultButton == RangePageButton || pendingResultButton == RangeTotalsButton || pendingResultButton == LockedStockRangeButton || pendingResultButton == CheapestButton || pendingResultButton == SuitablePriceButton )
			pendingResultButton = resultOrigin = null;
	}

	private bool CurrentFinderRead( FinderRead check ) =>
		check.Source == visit && check.Source.IsCurrent( Scene ) && ReferenceEquals( ActiveOverlay( Scene ), this ) &&
		check.Language == Game.Language?.SelectedCode && (check.Upper is { } upper
			? topic == Inventory && check.Query == lowStock && upper == rangeMaximum && LowStockEntry.IsValid() &&
				RangeEntry.IsValid() && LowStockEntry.Text == check.Query.Text && RangeEntry.Text == upper.Text
			: topic == Shop && vehicles && check.Query == vehicleQuery && VehicleSearchEntry.IsValid() &&
				(check.Passengers == 0 || check.Passengers == passengersNeeded) &&
				(check.Ceiling is not { } cap || (cap == budget && BudgetEntry.IsValid() && (BudgetEntry.Text ?? "") == cap.Price)) &&
				(VehicleSearchEntry.Text ?? "") == check.Query.Text);

	private void UpdateFinderRead()
	{
		if ( finderRead is not { } check ) return;
		if ( !CurrentFinderRead( check ) ) { ClearFinderRead(); return; }
		if ( check.Result != null || RealTime.NowDouble < check.Deadline ) return;
		ClearFinderRead();
		finderRead = check with { Result = check.Ceiling.HasValue
			? GuideTitle( "vehicleSearch.roomiestRetry", "No result received. Check again." )
			: check.Upper.HasValue
			? GuideTitle( "inventory.rangeRetry", "Totals unavailable. Check again." )
			: GuideTitle( "vehicleSearch.priceRetry", "Price unconfirmed. Check again." ) };
	}

	private Panel RangePageButton { get; set; }
	private Panel LockedStockRangeButton { get; set; }

#if !SERVER
	private void ReceiveRangeTotals( Guid request, int stacks, long units )
	{
		if ( finderRead is not { Upper: { } upper, Result: null } check || check.Request != request ) return;
		// IsCurrent retires the visit when unfocused. Drop only this read if its reply
		// arrives before the overlay handles focus loss, leaving both bounds editable.
		if ( !DrnFocus.Has )
		{
			ClearFinderRead();
			return;
		}
		if ( !TryStackLimit( check.Query.Text, out var min ) || !TryStackLimit( upper.Text, out var max ) ||
			stacks < 0 || units < (long)stacks * min || units > (long)stacks * max ) return;
		UpdateFinderRead();
		if ( !ReferenceEquals( check, finderRead ) ) return;
		GameManager.StackRangeTotalsReply -= ReceiveRangeTotals;
		finderRead = check with { Result = stacks == 0 ? GuideTitle( "range.noStacks", "No held stacks in this range across all pages. Try a lower minimum or a higher maximum." ) : $"{GuideTitle( "inventory.rangeStacks", "Slots used by matching stacks" )} · {stacks} · {GuideTitle( "inventory.rangeUnits", "Units in those stacks" )} · {units}" };
		if ( (InputFocus.Next ?? InputFocus.Current) == RangeTotalsButton ) QueueGuideResult( RangeTotalsButton );
	}

	private void ReceiveCheapest( Guid request, string id, int price )
	{
		if ( finderRead is not { Upper: null, Ceiling: null, Result: null } check || check.Request != request ||
			(id == "" ? price != -1 : price <= 0 || !AddonMetadata.ValidId( id )) ) return;
		UpdateFinderRead();
		if ( !ReferenceEquals( check, finderRead ) ) return;
		GameManager.CheapestVehicleReply -= ReceiveCheapest;
		finderRead = check with { Listing = check.Passengers > 0 && id != "" ? id : null, Result = id == "" ? GuideTitle( "vehicleSearch.cheapestEmpty", "No matching listing." ) :
			$"{id} · {GuideTitle( "vehicleSearch.priceAmount", "Catalog price" )} · {price}" };
		var origin = check.Passengers > 0 ? SuitablePriceButton : CheapestButton;
		if ( (InputFocus.Next ?? InputFocus.Current) == origin ) QueueGuideResult( origin );
	}

#endif

	private Panel HeldTagsButton { get; set; }
	private sealed class TagChoices
	{
		internal bool TotalsOnly { get; init; }
		internal (int Stacks, long Units)? LabelTotals;
		internal (string Id, int Draft, int Protection, DiscardStack Stack)? StackDraft { get; init; }
		internal readonly Guid Request = Guid.NewGuid();
		internal readonly double Deadline = RealTime.NowDouble + 10;
		internal readonly Panel[] Buttons = new Panel[4];
		internal TopicVisit Source { get; init; }
		internal InventoryQuery Query { get; init; }
		internal string Language { get; init; }
		internal TextEntry Field { get; init; }
		internal string[] Items;
		internal bool TimedOut;
	}

	private TagChoices tagChoices;
	private Panel TaggedStacksButton { get; set; }
	private Panel TagSummaryButton { get; set; }
	private Panel TagBrowseButton { get; set; }
	private Panel TagPreviewButton { get; set; }
	private Panel TagUnlockButton { get; set; }
	private int tagRevision;
	private bool reviewingTag;
	private string tagLanguage;
	private GuideFeedback? tagHint;

	private void DetachTags()
	{
#if !SERVER
		GameManager.HeldTagsReply -= ReceiveTags;
		GameManager.TaggedStackChoicesReply -= ReceiveTaggedStacks;
#endif
	}

	private bool CurrentTags( TagChoices page ) =>
		page != null && page == tagChoices && topic == Inventory && page.Source == visit &&
		(page.StackDraft is not { } draft || MatchesProtectionDraft( draft )) &&
		page.Query == inventoryQuery && page.Language == Game.Language?.SelectedCode &&
		ReferenceEquals( page.Field, InventorySearchEntry ) && page.Field.IsValid() &&
		(page.Field.Text ?? "") == page.Query.Text && page.Source.IsCurrent( Scene ) &&
		ReferenceEquals( ActiveOverlay( Scene ), this );

	private void ReceiveTaggedStacks( Guid request, string first, string second, string third, string fourth )
	{
		if ( tagChoices is not { StackDraft: not null, Items: null, TimedOut: false } page || request != page.Request ||
			RealTime.NowDouble >= page.Deadline || !CurrentTags( page ) ) return;
		var ids = new[] { first, second, third, fourth };
		var items = ids.TakeWhile( id => id != "" ).ToArray();
		if ( ids.Skip( items.Length ).Any( id => id != "" ) || items.Any( id => !AddonMetadata.ValidId( id ) ) ||
			items.Distinct( StringComparer.Ordinal ).Count() != items.Length ) return;
		DetachTags();
		page.Items = items;
		tagRevision++;
		if ( (InputFocus.Next ?? InputFocus.Current) == TaggedStacksButton ) QueueGuideResult( TaggedStacksButton );
	}

	private void ReceiveTags( Guid request, string first, string second, string third )
	{
		if ( tagChoices is not { StackDraft: null, Items: null, TimedOut: false } page || request != page.Request ||
			RealTime.NowDouble >= page.Deadline || !CurrentTags( page ) ) return;

		var tags = new[] { first, second, third }.Where( tag => !string.IsNullOrEmpty( tag ) ).ToArray();
		if ( !tags.All( ValidInventoryTag ) || tags.Distinct( StringComparer.Ordinal ).Count() != tags.Length ) return;
		DetachTags();
		page.Items = tags;
		tagRevision++;
		if ( (InputFocus.Next ?? InputFocus.Current) == HeldTagsButton ) QueueGuideResult( HeldTagsButton );
	}

	private void ResetTag( GuideFeedback? hint = null )
	{
		tagRevision++;
		if ( lockPlan?.Query != null ) DropLockPlan();
		reviewingTag = false;
		tagLanguage = null;
		tagHint = hint;
		if ( tagChoices != null )
		{
			DetachTags();
			tagChoices = null;
		}
		if ( heldPage?.TagQuery != null ) heldPage = null;
		if ( pendingResultButton == HeldTagsButton || pendingResultButton == TaggedStacksButton || pendingResultButton == TagPreviewButton || pendingResultButton == TagUnlockButton || pendingResultButton == TagBrowseButton || pendingResultButton == TagSummaryButton ) pendingResultButton = resultOrigin = null;
	}

	private static bool ValidInventoryTag( string tag ) => tag is { Length: >= 1 and <= 24 } &&
		tag.All( c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' );

	private bool CanPickExact => discard == null || (discard.Request == Guid.Empty && discard.Stage != DiscardStage.Result);

	private bool CurrentUnlockSlots( QuickReview slots ) =>
		slots != null && topic == Inventory && slots.Visit == visit && slots.Revision == quickRevision &&
		slots.Language == Game.Language?.SelectedCode && slots.Query == inventoryQuery &&
		CurrentSlot( slots.First ) && CurrentSlot( slots.Second ) && CurrentSlot( slots.Third ) &&
		quickOwner?.IsCurrent( Scene ) == true && slots.Visit.IsCurrent( Scene ) &&
		moveFrom == null && pairReview == null && depletedReview == null &&
		pendingFood == null && CanPickExact && (discard == null || discard.Stage == DiscardStage.Choose);

	private void ClearQuickUnlock()
	{
		if ( lockPlan?.Quick != null ) DropLockPlan();
		quickUnlock = null;
		quickUnlockHint = null;
		quickUnlockRevision++;
		if ( pendingResultButton == QuickUnlockButton || pendingResultButton == ReviewQuickButton ) pendingResultButton = resultOrigin = null;
	}

	private bool CurrentTrio( QuickReview trio ) =>
		trio != null && ReferenceEquals( trio.Visit, visit ) && trio.Revision == quickRevision && trio.Language == Game.Language?.SelectedCode &&
		trio.Query == inventoryQuery && moveFrom == null && foodPairs.Count == 3 &&
		ReferenceEquals( quickSlots[0], trio.First ) && ReferenceEquals( quickSlots[1], trio.Second ) &&
		ReferenceEquals( quickSlots[2], trio.Third ) && trio.First.Id != trio.Second.Id &&
		trio.First.Id != trio.Third.Id && trio.Second.Id != trio.Third.Id;

	private void CancelQuickRefresh()
	{
		ClearTrioSpace();
		RetireAffordable();
		ClearAmounts();
		firstEmpty = null;
		if ( quickRefresh == null ) return;
		var request = quickRefresh.Request;
		quickRefresh = null;
		quickCountRevision++;
		request?.Dispose();
	}

	private sealed record RestockTargets( QuickReview Slots, int First, int Second, int Third );

	private bool SameTargets( RestockTargets targets )
	{
		if ( targets?.Slots == null || !CanPickExact ) return false;
		if ( targets.Slots.Third == null )
		{
			// One or two products use their first physical slots, including gaps.
			var pair = ShortRestockPlan();
			var captured = targets.Slots;
			if ( targets.Third != 0 || moveFrom != null || captured.Revision != quickRevision ||
				captured.Language != Game.Language?.SelectedCode || captured.Query != inventoryQuery || captured.Visit != visit ||
				!ReferenceEquals( pair.First, captured.First ) || !ReferenceEquals( pair.Second, captured.Second ) ||
				!CurrentSlot( captured.First ) ) return false;
			if ( captured.Second == null ? targets.Second != 0 :
				!CurrentSlot( captured.Second ) || captured.First.Id == captured.Second.Id ) return false;
		}
		else if ( !CurrentTrio( targets.Slots ) ) return false;
		var slots = targets.Slots;
		return slots.Visit != null && slots.Visit.IsCurrent( Scene ) && quickOwner?.IsCurrent( Scene ) == true &&
			topic == Inventory && ReferenceEquals( ActiveOverlay( Scene ), this ) && InventorySearchEntry.IsValid() &&
			(InventorySearchEntry.Text ?? "") == slots.Query.Text && Valid( slots.First, targets.First ) &&
			(slots.Second == null || Valid( slots.Second, targets.Second )) &&
			(slots.Third == null || Valid( slots.Third, targets.Third ));

		static bool Valid( QuickSlot slot, int total ) =>
			AddonMetadata.ValidId( slot.Id ) && total is >= 1 and <= 8 && slot.DesiredTotal == total;
	}

	private sealed record AmountChoice( QuickSlot Slot, int Units )
	{
		internal Panel Button { get; set; }
	}

	private sealed class AmountCheck
	{
		internal readonly Guid Request = Guid.NewGuid();
		internal readonly double Deadline = RealTime.NowDouble + 10;
		internal RestockTargets Targets { get; init; }
		internal AmountChoice[] Rows { get; set; }
	}
	private AmountCheck amountCheck;
	private int amountRevision;
	private bool amountExpired;

	private enum TrioSpaceNotice { Unavailable, Timeout, Expired }

	private sealed class TrioSpaceCheck
	{
		internal QuickReview Slots { get; init; }
		internal double Deadline { get; } = RealTime.NowDouble + 10;
		internal long? Additional { get; set; }
		internal TrioSpaceNotice? Notice { get; set; }
		internal IDisposable Observer { get; set; }

		internal void Detach()
		{
			var observer = Observer;
			Observer = null;
			observer?.Dispose();
		}
	}

	private Panel TrioSpaceButton { get; set; }
	private TrioSpaceCheck trioSpace;
	private int trioSpaceRevision;

	private void ClearTrioSpace()
	{
		var old = trioSpace;
		trioSpace = null;
		if ( old != null ) trioSpaceRevision++;
		if ( pendingResultButton != null && pendingResultButton == TrioSpaceButton ) pendingResultButton = resultOrigin = null;
		old?.Detach();
	}

	private void ClearAmounts( bool expired = false )
	{
#if !SERVER
		if ( amountCheck != null ) GameManager.RestockAmountsReply -= ReceiveAmounts;
#endif
		if ( amountCheck != null || amountExpired != expired ) amountRevision++;
		amountCheck = null;
		amountExpired = expired;
	}

	private bool CurrentAmounts( AmountCheck check ) => check != null && ReferenceEquals( amountCheck, check ) &&
		RealTime.NowDouble < check.Deadline && SameTargets( check.Targets ) && QuickShopReady && lockPlan == null;

#if !SERVER
	private void ReceiveAmounts( Guid request, int a, int b, int c )
	{
		if ( amountCheck is not { Rows: null } check || check.Request != request || !CurrentAmounts( check ) ) return;
		var targets = check.Targets;
		if ( a < 0 || a > targets.First || b < 0 || b > targets.Second || c < 0 || c > targets.Third ) return;
		GameManager.RestockAmountsReply -= ReceiveAmounts;
		var slots = targets.Slots;
		// Missing targets have a zero bound, so both unused reply values must be zero for a single.
		check.Rows = slots.Second == null ? [new( slots.First, a )] : slots.Third == null
			? [new( slots.First, a ), new( slots.Second, b )]
			: [new( slots.First, a ), new( slots.Second, b ), new( slots.Third, c )];
		amountRevision++;
	}
#endif

	private (QuickSlot First, QuickSlot Second) ShortRestockPlan()
	{
		// RefreshFoodPairs deduplicates products in physical slot order, including gaps.
		if ( foodPairs.Count == 1 ) return (foodPairs[0].First, foodPairs[0].Second);
		if ( foodPairs.Count == 0 )
			foreach ( var slot in quickSlots )
				if ( AddonMetadata.ValidId( slot.Id ) ) return (slot, null);
		return default;
	}


	private (QuickReview Slots, bool Restock)? quickReadFailure;

	private void RetireQuickSet()
	{
		quickReadFailure = null;
		shortRestockFailedAt = null;
		ClearStackLocks();
		ClearQuickUnlock();
		ForgetQuickCounts();
		if ( heldPage?.Slot != null ) heldPage = null;
		CancelQuickMove();
		quickTrip = null;
		shopPlannedUnits = 0;
		returningSlot = null;
		
		quickUndo = null;
		
		foodPairs.Clear();
		comparedPair = null;
		quickRevision++;
	}

	private void ClearQuickSlots()
	{
		RetireQuickSet();
		quickOwner = null;
		confirmedHeldId = null;
		pickedRowDisplay = null;
		secondQuickSet = false;
		if ( previousQuickPrefill ) previousShopDraft = null;
		previousQuickPrefill = false;
		for ( int i = 0; i < quickSlots.Length; i++ )
		{
			quickSlots[i] = new( i + 1 );
			otherQuickSet[i] = default;
		}
	}

	private bool CurrentSlot( QuickSlot slot ) => slot != null && slot.Number is >= 1 and <= 3 &&
		ReferenceEquals( quickSlots[slot.Number - 1], slot );

	private void CancelQuickMove()
	{
		if ( moveFrom == null ) return;
		moveFrom = null;
		moveVisit = null;
		quickRevision++;
	}

	private sealed class ModelPage
	{
		internal Panel[] Prices = new Panel[3];
		internal Panel[] Affordability = new Panel[3];
		internal Panel[] OwnedCounts = new Panel[3];
		internal Panel[] ActiveIds = new Panel[3];
		internal Panel[] ParkedIds = new Panel[3];
		internal Panel[] ActiveTitles = new Panel[3];
		internal Panel[] ParkedTitles = new Panel[3];
		internal Panel[] ActiveLocations = new Panel[3];
		internal Panel[] ParkedLocations = new Panel[3];
		internal Panel PrivateResult { get; set; }
		internal int PrivateRow = -1;
		internal GuideFeedback? PrivateHint { get; set; }
		internal bool IsPrivateButton( Panel button ) => button != null &&
			(ActiveIds.Contains( button ) || ParkedIds.Contains( button ) || ActiveTitles.Contains( button ) ||
			 ParkedTitles.Contains( button ) || ActiveLocations.Contains( button ) || ParkedLocations.Contains( button ));
		internal Panel[] Capacities = new Panel[3];
		internal Panel[] CapacityPairs = new Panel[3];
		internal Panel[] CombinedPairs = new Panel[3];
		internal Panel[] FundsPairs = new Panel[3];
		internal Panel[] Rides = new Panel[3];
		internal Panel[] ParkedRides = new Panel[3];
		internal bool IsRideButton( Panel button ) => button != null && (Rides.Contains( button ) || ParkedRides.Contains( button ));
		internal Panel[] Comparisons = new Panel[3];
		internal Panel ComparisonToggle { get; set; }
		internal int ComparisonRevision;
		internal bool Comparing;
		internal bool IsComparison( Panel target ) => target != null &&
			(Comparisons.Contains( target ) || CapacityPairs.Contains( target ) || CombinedPairs.Contains( target ) || FundsPairs.Contains( target ));
		internal TopicVisit Visit;
		internal CombinedFilter Filter;
		internal int Passengers;
		internal string Locale;
		internal IDisposable Request;
		internal double Deadline = RealTime.NowDouble + 10;
		internal string[] Ids;
		internal Panel[] Buttons = new Panel[3];
		internal bool Retry;
	}
	private ModelPage modelPage;
	private sealed record ListingPrice( ModelPage Page, int Row, string Id, Guid Request, double Deadline,
		int? Amount = null, bool TimedOut = false, int OtherRow = -1, string OtherId = null, int? OtherAmount = null, bool Funds = false, int? Shortfall = null,
		Func<bool> GarageVisit = null, (int Owned, int Parked)? Counts = null )
	{
		internal int Party { get; init; }
		internal int? Capacity { get; init; }
		internal int? OtherCapacity { get; init; }
		internal bool IncludePrices { get; init; }
		internal int? OtherShortfall { get; init; }
		internal bool StartFailed { get; init; }
		internal int PairRevision { get; init; }
		internal Panel Origin => Funds && OtherId != null ? Page.FundsPairs[Row + OtherRow - 1] :
			IncludePrices ? Page.CombinedPairs[Row + OtherRow - 1] :
			Party > 0 ? (OtherId == null ? Page.Capacities[Row] : Page.CapacityPairs[Row + OtherRow - 1]) :
			GarageVisit != null ? Page.OwnedCounts[Row] : Funds ? Page.Affordability[Row] : OtherId == null ? Page.Prices[Row] : Page.Comparisons[Row + OtherRow - 1];
	}
	private ListingPrice listingPrice;
	private IDisposable modelObserver;

	private void ClearListingPrice()
	{
		if ( listingPrice == null ) return;
		modelObserver?.Dispose();
		modelObserver = null;
#if !SERVER
		GameManager.VehiclePricePairReply -= ReceivePricePair;
#endif
#if !SERVER
		GameManager.VehicleListingPriceReply -= ReceiveListingPrice;
#endif
		if ( pendingResultButton == listingPrice.Origin )
			pendingResultButton = resultOrigin = null;
		listingPrice = null;
	}

	private bool CurrentListingPrice( ListingPrice check ) =>
		CurrentModels( check.Page ) && (!check.Funds || check.OtherId == null ||
			(check.Page.Comparing && check.Page.ComparisonRevision == check.PairRevision)) &&
		(check.Party == 0 || check.Party == passengersNeeded) && check.GarageVisit?.Invoke() != false && ReferenceEquals( ActiveOverlay( Scene ), this ) &&
		check.Page.Ids != null && (uint)check.Row < check.Page.Ids.Length && check.Page.Ids[check.Row] == check.Id &&
		(check.OtherId == null || ((uint)check.OtherRow < check.Page.Ids.Length && check.Page.Ids[check.OtherRow] == check.OtherId)) &&
		VehicleSearchEntry.IsValid() && (VehicleSearchEntry.Text ?? "") == check.Page.Filter.Search.Text &&
		BudgetEntry.IsValid() && (BudgetEntry.Text ?? "") == check.Page.Filter.Budget.Price;

#if !SERVER
#endif

	private void UpdateListingPrice()
	{
		if ( listingPrice is not { } check ) return;
		if ( !CurrentListingPrice( check ) ) { ClearListingPrice(); return; }
		if ( check.Amount.HasValue || check.Counts.HasValue || check.StartFailed || check.TimedOut || RealTime.NowDouble < check.Deadline ) return;
		ClearListingPrice();
		listingPrice = check with { TimedOut = true, Capacity = null, OtherCapacity = null };
	}

#if !SERVER
	private void ReceivePricePair( Guid request, int firstPrice, int secondPrice )
	{
		if ( listingPrice is not { Amount: null, TimedOut: false, OtherId: not null, Party: 0, Funds: false } check || check.Request != request ||
			firstPrice == 0 || secondPrice == 0 || firstPrice < -1 || secondPrice < -1 ) return;
		UpdateListingPrice();
		if ( !ReferenceEquals( listingPrice, check ) ) return;
		GameManager.VehiclePricePairReply -= ReceivePricePair;
		listingPrice = check with { Amount = firstPrice, OtherAmount = secondPrice };
		if ( (InputFocus.Next ?? InputFocus.Current) == check.Origin ) QueueGuideResult( check.Origin );
	}

	private void ReceiveListingPrice( Guid request, string id, int price )
	{
		if ( listingPrice is not { Amount: null, TimedOut: false, OtherId: null, Funds: false, GarageVisit: null, Party: 0 } check || check.Request != request ||
			id != check.Id || price == 0 || price < -1 ) return;
		UpdateListingPrice();
		if ( !ReferenceEquals( listingPrice, check ) ) return;
		GameManager.VehicleListingPriceReply -= ReceiveListingPrice;
		listingPrice = check with { Amount = price };
		var origin = check.Page.Prices[check.Row];
		if ( (InputFocus.Next ?? InputFocus.Current) == origin ) QueueGuideResult( origin );
	}
#endif
	private Panel ModelLoad { get; set; }
	private bool modelFit;

	private void ClearModelPage()
	{
		ClearListingPrice();
		if ( rideModel != null ) ClearRide();
		var old = modelPage;
		modelPage = null;
		if ( pendingResultButton == ModelLoad || old?.IsPrivateButton( pendingResultButton ) == true )
			pendingResultButton = resultOrigin = null;
		old?.Request?.Dispose();
	}

	private bool CurrentModels( ModelPage page ) =>
		page != null && page == modelPage && page.Visit == visit && topic == Shop && vehicles &&
		page.Locale == Game.Language?.SelectedCode && page.Filter == CombinedDraft && page.Visit.IsCurrent( Scene ) &&
		page.Passengers == (modelFit ? passengersNeeded : 0);

#if !SERVER
#endif

	private void SetCombinedPage( int page )
	{
		ClearModelPage();
		combinedPage = page;
		combinedRevision++;
		combinedHint = null;
		if ( pendingResultButton == CombinedRead ) pendingResultButton = resultOrigin = null;
	}

	private static bool TryBudgetPrice( string text, out int maximum )
	{
		maximum = 0;
		return text is { Length: >= 1 and <= 10 } && text.All( c => c is >= '0' and <= '9' ) &&
			int.TryParse( text, out maximum );
	}

	private void ClearVendorChoices( bool clearProduct = false )
	{
		if ( shopChoices?.Sellers == true ) ClearShopChoices();
		var retired = vendorChoices;
		vendorChoices = null;
		if ( clearProduct ) vendorProductId = null;
		vendorChoiceRevision++;
		retired?.Request?.Dispose();
	}

	private bool CanStartTopicAction( TopicVisit source, int section )
	{
		if ( source == null || source != visit || topic != section || !CanInteract() ) return false;
		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			Close();
			return false;
		}
		return InputFocus.Current is not TextEntry && InputFocus.Next is not TextEntry;
	}

	private void ShowTopicReconnect( JobRead? read )
	{
		failedRead = read;
		ActionError = GuideFeedback.Reconnect;
		revealAction = true;
	}

	private bool TakeTopicAction( TopicVisit source, int section, JobRead? read = null )
	{
		if ( !CanStartTopicAction( source, section ) ) return false;
		if ( !source.IsCurrent( Scene ) )
		{
			ShowTopicReconnect( read );
			return false;
		}

		CloseTopicAction();
		return CanFinishRequest( source );
	}

	private void CloseTopicAction()
	{
		// Retire callbacks before Close, but still clear the departing fields and their undo history.
		if ( topic == Reports ) closingReport = visit;
		visit = null;
		Close();
	}

	// Closing the guide can synchronously open another panel before dispatch.
	private static bool CanFinishRequest( TopicVisit source )
	{
		var scene = Game.ActiveScene;
		return source.IsCurrent( scene ) && ActiveOverlay( scene ) == null &&
			!ReportOpen( scene ) && !PrivateReplies.CoversQuote( scene );
	}

#if !SERVER
#endif

#if !SERVER
#endif
#if !SERVER
#endif

	private enum PurchaseStep { Sent, Cancelled, Expired, Unavailable }
	private sealed record PurchaseNotice( TopicVisit Source, string Id, string Language, PurchaseStep Step, int? ReviewedCost = null )
	{
		internal int ChoicesAtReview { get; init; } = -1;
		internal string BrowsedSeller { get; init; }
	}
	private PurchaseNotice purchaseNotice;

	// Catalog rows contain IDs only. Keep a comparison price, never the old approval.
	private (TopicVisit Source, string Id, string Language, int Cost)? relistedPrice;

	private void ClearPurchaseReview( GuideFeedback? hint = null, PurchaseStep? step = null )
	{
		relistedPrice = null;
		if ( step == PurchaseStep.Sent )
		{
			shopCountHint = null;
			shopCountOrigin = null;
			// Display only. Keep the submitted quote together without retaining the approval code or inferring delivery.
			if ( purchaseReview is { } submitted && submitted.Source == visit && visit != null )
			{
				// Keep zero as evidence for this product only. The shortcut and the draft can point to different IDs.
				int? beforeShop = null;
				if ( quickTrip is { } origin && origin.Owner.IsCurrent( Scene ) &&
					CurrentSlot( origin.Slot ) && quickOwner?.IsCurrent( Scene ) == true )
				{
					if ( origin.Slot.Id == submitted.Id ) beforeShop = origin.SlotCountAtEntry;
					if ( beforeShop == null && origin.Draft == submitted.Id ) beforeShop = origin.OriginalCount;
				}
				else if ( emptyBagTrip is { } bag && bag.ItemId == submitted.Id && CurrentBagTrip( bag ) )
					beforeShop = bag.OriginalCount;
				visit.LastCheckout = (submitted.Id, submitted.Cost, submitted.BrowsedSeller, beforeShop);
			}
		}
		// A sent order may change this stack even if no receipt arrives before Back.
		if ( step == PurchaseStep.Sent && purchaseReview is { } sent && quickTrip is { } trip &&
			sent.Source == visit && sent.Id == trip.Draft )
		{
			quickTrip = trip with
			{
				Confirmed = null, Protected = false, ServerProtected = false, Depleted = null, Stack = null, Recheck = true
			};
		}
		// Keep the reviewed price for comparison only. Never retain the approval code or receipt text.
		purchaseNotice = step is { } status && purchaseReview is { } old
			? new( old.Source, old.Id, old.Language, status,
				status switch
				{
					PurchaseStep.Cancelled => null,
					_ when old.Cost > 0 => old.Cost,
					PurchaseStep.Unavailable when old.Code == Guid.Empty && old.PreviousCost > 0 => old.PreviousCost,
					_ => null
				} ) { ChoicesAtReview = old.ChoicesAtReview, BrowsedSeller = status == PurchaseStep.Cancelled ? old.BrowsedSeller : null } : null;
		purchaseReview = null;
		purchaseHint = hint;
		purchaseRevision++;
		var detach = detachPurchase;
		detachPurchase = null;
		detach?.Invoke();
		if ( pendingResultButton == ReviewPurchaseButton ) pendingResultButton = resultOrigin = null;
	}

	private void ClearShopChoices( bool offline = false )
	{
		var old = shopChoices;
		relistedPrice = null;
		shopChoices = null;
		choicesOffline = offline;
		choiceRevision++;
		old?.Request?.Dispose();
	}
}
