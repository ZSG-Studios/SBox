namespace DarkRPNext.Client
{
	// U4-24: no reply text shows an F-key; the player's own keys, or "Read replies", take its place.
	public sealed partial class PrivateReplies
	{
		internal readonly record struct Bindings( string Preferred );
		internal static string Bound = "";
		internal static Bindings Shortcuts => new( Bound );

		internal static void CheckKeys( Action<bool, string> check )
		{
			var lines = new[]
			{
				"Press F6 or Esc", "press F6 to read it", "Press F6 to read it", "Open F6", "open F6", "Listed in F6", "Read with F6",
				"Replies (F6)", "Replies [F6]", "Keys (F6, Esc)", "Press it. Use P or F6 only if unbound.", "Bind it or use P or F6 if unbound", "F6",
			};
			RealTime.NowDouble = 500;
			Bound = "";
			foreach ( var line in lines )
				check( !WithReplyKeys( line ).Contains( "F6" ), "unbound: no F6 in " + line );
			check( WithReplyKeys( "Press F6 or Esc" ) == "Press Esc" && WithReplyKeys( "Open F6" ) == "Open private replies", "unbound text still reads as a sentence" );
			Bound = "K";
			RealTime.NowDouble += 1;
			check( WithReplyKeys( "Press P or F6" ) == "Press K" && WithReplyKeys( "Open F6" ) == "Open K", "the player's reply key replaces it" );
			check( WithReplyKeys( "Nothing to change" ) == "Nothing to change", "other text is untouched" );
		}
	}

	// U4-04: the catalogue waits for its item pictures, one decoded a frame.
	public partial class DrnShopPage
	{
		private readonly List<(string Id, string Name)> incoming = new();
		private double requestedAt;
		private int shown;
		private void ShowCatalogue() => shown++;
		partial void HoldForIcons( ref bool hold );
		partial void StepIcons();
		partial void DropIcons();

		internal static void CheckIcons( Action<bool, string> check )
		{
			var page = new DrnShopPage();
			Texture.Loaded["ready.png"] = new();
			foreach ( var id in new[] { "ready", "a", "a", "missing", "glyph" } ) page.incoming.Add( (id, id) );
			var hold = false;
			page.HoldForIcons( ref hold );
			check( hold && Texture.Decoded.Count == 0, "new pictures hold the catalogue, none decoded in the reply frame" );
			page.StepIcons();
			check( Texture.Decoded.SequenceEqual( new[] { "a.png" } ) && page.shown == 0, "one picture a frame, each only once" );
			page.StepIcons();
			check( page.shown == 1, "a missing picture doesn't block the catalogue" );
			page.HoldForIcons( ref hold );
			check( !hold, "a refresh with known pictures swaps in at once" );
			page.icons.Clear();
			Texture.Loaded.Clear();
			page.HoldForIcons( ref hold );
			page.DropIcons();
			page.StepIcons();
			check( page.shown == 1, "a closed page decodes nothing more" );
		}
	}

	public static class DrnItemLook
	{
		public readonly record struct Look( string Image );
		public static Look Product( string id ) => new( id == "glyph" ? "" : id + ".png" );
	}
}
