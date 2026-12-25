// U4-29: identity and rename on the Character page.
namespace DarkRPNext.Client;

public partial class DrnCharacterPage
{
	internal static void CheckRename( Action<bool, string> check )
	{
		RealTime.NowDouble = 100;
		Connection.Local = new() { DisplayName = "steamy", SteamId = new( 7 ) };
		var page = new DrnCharacterPage();
		page.Tick();
		check( Api.SocialActions.Reads == 1, "the page reads the character name once" );
		check( page.IdentityLine( page.Snapshot() ) == "No character name yet", "no name yet is said" );
		Api.SocialActions.Pending( "Ada Lane", "drn.citizen", 0 );
		check( page.characterName == "Ada Lane" && page.IdentityLine( page.Snapshot() ) == "steamy", "with a name the Steam name shows under it" );

		page.StartRename();
		check( page.renaming && page.draft == "Ada Lane" && !page.CanSaveName, "rename starts from the current name, nothing to save" );
		page.draft = "x1";
		check( page.NameError() != null && !page.CanSaveName, "an invalid draft explains itself and can't be saved" );
		page.SaveName();
		check( GameManager.Renames.Count == 0, "and sends nothing" );

		page.draft = "Ada Byron";
		GameManager.Accepts = false;
		page.SaveName();
		check( DrnNotify.Shown[^1].Title == "The name can't be sent right now." && !page.nameBusy, "a send that fails is said and can be retried" );
		GameManager.Accepts = true;
		page.SaveName();
		check( GameManager.Renames.Count == 1 && GameManager.Renames[0].Was == "Ada Lane" && GameManager.Renames[0].Next == "Ada Byron", "Save sends the old and new name" );
		page.SaveName();
		check( page.nameBusy && GameManager.Renames.Count == 1, "a second press waits for the answer" );
		GameManager.Answer( Guid.NewGuid(), true, DrnNameRefusal.None, 0 );
		check( page.nameBusy && page.characterName == "Ada Lane", "another request's answer is ignored" );
		var reads = Api.SocialActions.Reads;
		GameManager.Answer( GameManager.Renames[0].Request, false, DrnNameRefusal.Cooldown, 4200 );
		check( DrnNotify.Shown[^1].Title == "You can rename again in 5s." && page.renaming && Api.SocialActions.Reads == reads + 1,
			"a cooldown refusal rounds up, keeps the field and reads the name back" );
		page.SaveName();
		GameManager.Answer( GameManager.Renames[1].Request, true, DrnNameRefusal.None, 0 );
		check( page.characterName == "Ada Byron" && !page.renaming && DrnNotify.Shown[^1].Title == "Your name is now Ada Byron.", "an accepted name is shown" );

		page.StartRename();
		page.draft = "Ada Lovelace";
		page.SaveName();
		RealTime.NowDouble += 7;
		page.Tick();
		check( !page.nameBusy && DrnNotify.Shown[^1].Title == "The server didn't answer.", "a silent host releases Save" );
		var late = GameManager.Renames[^1].Request;
		GameManager.Answer( late, true, DrnNameRefusal.None, 0 );
		check( page.characterName == "Ada Byron", "its late answer changes nothing" );

		page.OnDeleted();
		check( GameManager.Listeners == 0 && Api.SocialActions.LastDisposed, "closing the page drops its listener and pending read" );
	}
}
