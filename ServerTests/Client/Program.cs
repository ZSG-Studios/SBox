using DarkRPNext;
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
int checks = 0;
void Check( bool pass, string label )
{
	if ( !pass ) throw new Exception( label );
	checks++;
}

void Tick( params string[] keys )
{
	Application.FrameCount++;
	Input.Suppressed = false;
	Input.Keyboard.Keys = keys;
	Component.ISceneStage active = Game.ActiveScene.Guide ?? (Component.ISceneStage)Game.ActiveScene.Other
		?? Game.ActiveScene.Ballot;
	active.Start();
}

ObserverChecks.Run( Check );
var scene = Game.ActiveScene;
// Retired cb41460: JobPicker toggles, keyboard choices, shortcuts and reconnect (Jobs is the rail page).
GameManager.Current = new();

var localPlayer = Connection.Local = new Connection( 76561198000000001 );
Connection.All = [localPlayer];
GuideShortcut.CheckShortcut( Check );
// Retired (D-29, Client UI): DowntownServices.CheckServices, the Shop wayfinding point; the Shop is store clerk NPCs (Stores a38529c5).
GameManager.Current.CheckJobChoiceReplies( Check );
Application.FrameCount++;

scene = Game.ActiveScene;
var before = GameManager.Requests.Count;
// Retired 2026-12-18 (284e293): the CityNotices window checks (offline nearby, local prompts, filters, sign-ups, venue,
// bulletin, keyboard paging, validation, focus and teardown). City › Notices (DrnCityPage) replaces it.
Networking.IsHost = false;
ResourceLibrary.Mounted = [];
localPlayer.IsActive = true;
{
	before = GameManager.Requests.Count;
	DarkRPNext.Api.CityGuide.RequestCityEvent();
	DarkRPNext.Api.CityGuide.RequestCityEvent( true );
	Check( GameManager.Requests.Skip( before ).SequenceEqual( ["event", "event fr"] ),
		"explicit SDK city event reads use only the selected language" );
	before = GameManager.Requests.Count;
	DarkRPNext.Api.CityGuide.RequestEventAttendance();
	DarkRPNext.Api.CityGuide.JoinCityEvent();
	Check( GameManager.Requests.Skip( before ).SequenceEqual( ["eventstatus", "eventjoin"] ),
		"SDK event join never requests a waitlist place automatically" );
	DarkRPNext.Api.CityGuide.RequestEventWaitlist();
	DarkRPNext.Api.CityGuide.LeaveCityEvent();
	Check( GameManager.Requests.Skip( before + 2 ).SequenceEqual( ["eventwait", "eventleave"] ),
		"SDK wait and leave each send one explicit request" );
	before = GameManager.Requests.Count;
	DarkRPNext.Api.CityGuide.RequestEventAttendance( true );
	DarkRPNext.Api.CityGuide.JoinCityEvent( true );
	DarkRPNext.Api.CityGuide.RequestEventWaitlist( true );
	DarkRPNext.Api.CityGuide.LeaveCityEvent( true );
	Check( GameManager.Requests.Skip( before ).SequenceEqual( ["eventstatus fr", "eventjoin fr", "eventwait fr", "eventleave fr"] ),
		"localized SDK attendance actions stay separate and explicit" );
	before = GameManager.Requests.Count;
	DarkRPNext.Api.CityGuide.RequestEventVenue();
	DarkRPNext.Api.CityGuide.RequestEventVenue( true );
	Check( GameManager.Requests.Skip( before ).SequenceEqual( ["eventvenue", "eventvenue fr"] ),
		"SDK meeting place requests only the selected text without joining" );
	InputFocus.Current = null;
	before = GameManager.Requests.Count;
}
scene.Retiring.Clear();
// 284e293: Api.CityGuide.OpenNotices routes to City › Notices (DrnCityPage.OpenNotices), from idle only, with no request.
var noticeOpens = DrnCityPage.NoticeOpens;
DarkRPNext.Api.CityGuide.OpenNotices();
Check( DrnCityPage.NoticeOpens == noticeOpens + 1 && GameManager.Requests.Count == before,
	"SDK notices opens City › Notices from idle without a host request" );
OtherOverlay.Toggle();
var otherOverlay = scene.Other;
DarkRPNext.Api.CityGuide.OpenNotices();
Check( otherOverlay != null && scene.Other == otherOverlay && DrnCityPage.NoticeOpens == noticeOpens + 1,
	"SDK notices never covers another open overlay" );
OtherOverlay.Toggle();
scene.Retiring.Clear();
DarkRPNext.Api.CityGuide.RequestNearbyNotice();
Check( GameManager.Requests.Skip( before ).SequenceEqual( ["nearby"] ), "SDK nearby request is explicit" );
// d202721: rp_notices (CityNotices.Toggle), the guide's Open and OpenAttendance each open City › Notices and nothing else.
// HUD is dropping their unused DrnMenuShell.Bookmark parameter (Client UI, R-11): called by name with default arguments, so the check
// holds for both shapes, before and after that change.
static void InvokeNotices( string name )
{
	var method = typeof( CityNotices ).GetMethod( name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic );
	method.Invoke( null, new object[method.GetParameters().Length] );
}
foreach ( var (name, open) in new (string, Action)[] { ("Toggle", CityNotices.Toggle),
	("Open", () => InvokeNotices( "Open" )), ("OpenAttendance", () => InvokeNotices( "OpenAttendance" )) } )
{
	noticeOpens = DrnCityPage.NoticeOpens;
	open();
	Check( DrnCityPage.NoticeOpens == noticeOpens + 1 && CityOverlay.ActiveOverlay( scene ) == null
		&& GameManager.Requests.Skip( before ).SequenceEqual( ["nearby"] ), "CityNotices." + name + " routes to City › Notices only" );
}
before = GameManager.Requests.Count;
Connection.Local = null;
Connection.All = [];
DrnMenuShell.ToggleTopics();
var guide = scene.Guide;
Check( guide?.OnCourierTopic == true, "guide opens on its default topic" );
// Retired 2026-12-18 (a80a20d): topic carousel through the old Inventory, Shop, Payments and Jobs bodies; see Docs/QA/CityHelpRetirement.md.
DrnMenuShell.ToggleTopics();
Check( scene.Guide == null && GameManager.Requests.Count == before, "read-only toggle" );

Application.IsDedicatedServer = true;
DrnMenuShell.ToggleTopics();
Check( scene.Guide == null, "guide disabled on dedicated process" );
Application.IsDedicatedServer = false;
scene.IsEditor = true;
DrnMenuShell.ToggleTopics();
Check( scene.Guide == null, "guide disabled in editor scene" );
scene.IsEditor = false;
GameManager.Current = null;
DrnMenuShell.ToggleTopics();
guide = scene.Guide;
// Retired 2026-12-18 (a80a20d): arrow-key topic carousel focus, Escape and blur checks (old topic bodies).

guide = scene.Guide;
Game.ActiveScene = new();
DrnMenuShell.ToggleTopics();
var fresh = Game.ActiveScene.Guide;
guide.SelectTopic( 6 );
Check( scene.Guide == null && guide.OnCourierTopic && Game.ActiveScene.Guide == fresh,
	"stale topic click closes only the old guide" );
Game.ActiveScene = null;
Input.Suppressed = false;
((Component.ISceneStage)fresh).Start();
DrnMenuShell.ToggleTopics();
Check( fresh.Scene.Guide == null && !Input.Suppressed, "scene unload without replacement" );
Game.ActiveScene = new();
GameManager.Current = new();

Game.ActiveScene = scene = new();
GameManager.Current = new();
// Retired 2026-12-18 (a80a20d): J/N links, rapid overlay switching and controller paging from the old topic pages.
scene = Game.ActiveScene;
GameManager.Current = new();
// Retired 93261a9: the PaymentForm quote flow; payments are the Payments rail page (DrnPaymentsPage).
var sender = Connection.Local = new Connection( 76561198000000001 );
Connection.All = [sender, new Connection( 76561198000000009 )];
LocaleChecks.Run( Check );
LocaleChecks.CheckGameplay( Check );
GuideChecks.Run( Check, Tick );
DarkRPNext.Client.DrnPaymentsPage.Run( Check );
DarkRPNext.Client.DrnShopPage.Run( Check );
BallotPanelChecks.Run( Check, Tick );
GameManager.CheckReportPanel( Check );
AppearanceChecks.Run( Check );
GameManager.CheckStaffPanel( Check );
GameManager.CheckPrivateDelivery( Check );
GameManager.CheckCourierDestination( Check );
GameManager.CheckReader( Check );
GameManager.CheckTransientReplies( Check );
DarkRPNext.Client.DrnControls.Overrides.Clear();
// Retired (R-11 step 3, Client UI): CoveredShopChecks (old Shop vendor and product drafts under a reader or report cover:
// VendorEdited, SelectVendorPage, SelectNearbyPage, CaptureShop, CancelDraft). DrnShopPage owns buying (Docs/QA/CityHelpRetirement.md).
DrnMenuShell.CheckFinder( Check, Tick );
// Retired 2026-12-18: ShortcutProjectionChecks (the old key-guide screen DrnShortcutGuide, unreachable; Settings · Controls replaces it).
DrnMenuShell.CheckBusinessRail( Check );
DrnMenuShell.CheckKeyCapture( Check );
DrnAtmScreen.CheckAtmScreen( Check );
// Retired 2026-12-18 (a80a20d): DrnMenuShell.CheckNeeds (old Inventory topic needs, rest and food).
DrnMenuShell.CheckPageFeedback( Check, Tick );
// Retired 2026-12-18 (a80a20d): DrnMenuShell.CheckJobReads (salary and agenda reads on the old Jobs topic).
// Retired 2026-12-18 (a80a20d): DrnMenuShell.CheckDelayedApply (job listing ID on the old Jobs topic).
DrnMenuShell.CheckPageLanguage( Check, Tick );
// Retired (R-11 step 3, Client UI): GuideCoverChecks.cs. CheckReplyFocus (reply and report covers over the old Inventory,
// Vehicles and Laws topic views: SwitchCatalog, the Give player picker, SelectPage) and CheckCoveredPages (covered Jobs,
// Inventory and Voting topic pages: SelectPage, ForVisit, TakeListingId, CancelDraft). Docs/QA/CityHelpRetirement.md.
// Retired (R-11 step 2): DrnMenuShell.CheckDeferredScroll (deferred scroll on the old topic views).
DrnMenuShell.CheckDoorGuide( Check );
// 20edc55: DrnMenuShell's OpenDesk and DeskButton are deleted and nothing opens the old ReportDesk; the Reports rail page and the
// staff pages replace it. Its 587 desk checks (ReportDeskChecks.cs) are retired (Docs/QA/CityHelpRetirement.md); pin that the
// guide can't reach it again.
{
	var guideSource = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnMenuShell.razor" ) )
		+ File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnMenuShell.Callbacks.cs" ) );
	Check( !guideSource.Contains( "ReportDesk.Open(" ) && !guideSource.Contains( "OpenDesk(" ) && !guideSource.Contains( "DeskButton" )
		&& typeof( DrnMenuShell ).GetMethod( "OpenDesk", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
			| System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic ) == null,
		"DrnMenuShell has no way into the retired ReportDesk (no OpenDesk, DeskButton or ReportDesk.Open)" );
}
DrnPaletteChecks.Run( Check );
CrosshairChecks.Run( Check );
BarLaneChecks.Run( Check );
ServerTitleChecks.Run( Check );
ReportFormTextChecks.Run( Check );
StaffCaseTextChecks.Run( Check );
AddonUiChecks.Run( Check );
ReturningChecks.Run( Check );
InventoryBrowserChecks.Run( Check );
InventoryRefreshRaceChecks.Run( Check );
MoneySnapshotChecks.Run( Check );
CategoryChecks.Run( Check );
CapacityChecks.Run( Check );
Console.WriteLine( $"Client passed {checks} checks including 16 Razor source checks" );
}
