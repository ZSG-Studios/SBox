// U4-29, U2-19, R-35, U6-40: the Character page's appearance card. The real DrnAppearanceCard.razor.cs and the
// Razor file's @code block; only the host and the pawn are stand-ins.
namespace DarkRPNext.Client;

public partial class DrnAppearanceCard
{
	public static void CheckCard( Action<bool, string> check )
	{
		RealTime.NowDouble = 5000;
		CityOverlay.Session++;
		var local = Connection.Local = new() { SteamId = new( 7 ) };
		var data = new PlayerData();
		data.Network.Owner = local;
		var pawn = Player.Current = new() { PlayerData = data };
		pawn.Network.Owner = local;
		GameManager.LocalJobTitle = "Citizen";
		GameManager.LocalJobRevision = new();
		var permitted = new[] { 1, 2, 3 }.Select( id => new Api.AppearancePreset( id, "h", 1 ) ).ToList();

		var card = new DrnAppearanceCard();
		void Tick( double seconds = 0.1 ) { RealTime.NowDouble += seconds; card.Tick(); }
		void Palette( int wait = 0 ) => Api.AppearancePresets.Waiting( permitted, wait );
		void Answer( bool ok ) => GameManager.Applied( pawn.Applies[^1].Request, ok );
		void Wear( int tint ) => data.ClothingPreset = tint;

		Tick();
		check( card.State == View.Loading && !card.previewReady, "the card shows loading, and the preview waits until the page is up" );
		Tick(); Tick();
		check( card.previewReady, "the preview then starts" );
		Palette();
		check( card.State == View.Ready && card.choice == 0 && !card.CanApply, "ready, showing what is worn, nothing to apply" );
		check( card.Hues().SequenceEqual( new[] { 0, 1, 2, 3 } ), "only permitted colours are offered" );

		card.Choose( 9 );
		card.ChooseHue( 2 );
		check( card.choice == 2 && card.CanApply && pawn.Applies.Count == 0 && card.Shown == 2 && card.PreviewCaption() == "Preview: Sage. Apply to wear it.",
			"picking only previews; nothing is sent" );
		card.CancelPick();
		check( card.choice == 0 && !card.CanApply && card.PreviewCaption() == "Wearing Original", "Cancel returns to what is worn" );
		card.ChooseHue( 2 );
		card.Apply();
		check( pawn.Applies.Count == 1 && pawn.Applies[0].Preset == 2 && pawn.Applies[0].Worn == 0 && card.Busy, "Apply sends the pick with what was worn" );
		card.Apply();
		check( pawn.Applies.Count == 1, "a second Apply waits for the answer" );
		Wear( 2 ); Answer( true ); Palette();
		check( DrnNotify.Shown[^1] is { Kind: DrnNotifyKind.Success, Title: "Now wearing Sage.", Key: "appearance" } && card.status == "" && card.CanUndo, "an accepted change is confirmed and can be undone" );
		card.Undo();
		check( pawn.Applies[^1].Preset == 0, "Undo asks for the previous colour" );
		Wear( 0 ); Answer( true ); Palette();
		check( !card.CanUndo, "one step of Undo" );

		card.ChooseHue( 1 );
		card.Apply();
		GameManager.Refused( pawn.Applies[^1].Request, DrnAppearanceRefusal.Cooldown, 2500 );
		Answer( false ); Palette();
		check( DrnNotify.Shown[^1] is { Kind: DrnNotifyKind.Warning, Title: "Wait 3 s before changing colour again." } && !card.CanUndo, "a refusal says why: " + DrnNotify.Shown[^1].Title );
		card.Choose( 1 );
		card.Apply();
		Tick( ReplySeconds + 1 );
		check( !card.Busy && DrnNotify.Shown[^1] is { Kind: DrnNotifyKind.Error, Title: "The server didn't answer." }, "a silent host releases the button and says so" );

		card.ChooseHue( 3 );
		card.Apply();
		Wear( 3 ); Answer( true ); Palette( 4000 );
		check( DrnNotify.Shown[^1].Title == "Now wearing Terracotta." && card.status == "You can change colour again in 4 s.", "the confirmation is a notification and the wait stays on the card: " + card.status );
		Wear( 0 );
		card.ChooseHue( 1 ); card.SaveFavourite( false );
		check( Favourite( false ) == 1, "a favourite is saved" );
		card.SaveFavourite( true );
		check( Favourite( true ) == 1 && Favourite( false ) == 0, "saving it in the other slot moves it" );

		// Uniform required (R-35): only the uniform colour can be picked, and the lock lifts with the job.
		GameManager.LocalJobTitle = "Police";
		GameManager.LocalJobRevision = new();
		Tick();
		GameManager.Uniform( GameManager.UniformAsks[^1], 3 );
		GameManager.Required( GameManager.RequiredAsks[^1], true, true, 3 );
		check( Locked && card.uniform == 3 && card.UniformTitle() == "Police uniform", "a required uniform locks the colours up front" );
		card.choice = 0;
		card.Choose( 1 );
		card.Apply();
		var sent = pawn.Applies.Count;
		check( card.choice == 0 && !card.CanApply, "another colour cannot be picked while locked" );
		card.Choose( 3 );
		card.Apply();
		check( pawn.Applies.Count == sent + 1 && pawn.Applies[^1].Preset == 3, "the uniform colour can still be applied" );
		Wear( 3 ); Answer( true ); Palette();
		GameManager.LocalJobTitle = "Citizen";
		GameManager.LocalJobRevision = new();
		Tick();
		card.Choose( 1 );
		check( !Locked && card.choice == 1, "leaving the job lifts the lock" );

		pawn.Tintable = false;
		card.Read();
		check( card.State == View.NoOutfit, "clothes that take no colour say so" );
		pawn.Tintable = true;
		DrnDevSession.Active = true;
		DrnDevPageState.Set( "character", "error" );
		Tick();
		check( card.State == View.Error, "rp_dev_page_state character error" );
		DrnDevPageState.Set( "character", "off" );
		Tick(); Palette();
		check( card.State == View.Ready, "and off reads again" );
		DrnDevSession.Active = false;

		Player.Current = new() { PlayerData = data };
		Tick();
		check( card.State == View.Error && !card.CanApply && GameManager.AppearanceListeners == 0, "a replaced pawn drops the card's requests" );
		card.OnDeleted();
		Player.Current = null;
	}
}
