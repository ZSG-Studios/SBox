namespace DarkRPNext
{
	using Sandbox;

	/// <summary>
	/// Open and close local noticeboard previews with console commands a player can bind (F-keys never reach game
	/// input). One preview is open at a time: opening one closes the others. Readers check <see cref="IsOpen"/> each
	/// frame and start a card only on <see cref="OpenedThisFrame"/>, so an interrupted card waits for a fresh open.
	/// </summary>
	public static partial class NoticeboardPresentation
	{
		/// <summary>The Bell Square card (was F7).</summary>
		public const string Card = "card";
		/// <summary>The scene's scripted previews, one at a time (was F8).</summary>
		public const string Preview = "preview";

		private static string open;
		private static int frame, openedFrame = -1, nextFrame = -1;

		/// <summary>True while the named preview is open.</summary>
		public static bool IsOpen( string name ) => name is not null && open == name;

		/// <summary>True only on the first frame after the named preview was opened.</summary>
		public static bool OpenedThisFrame( string name ) => IsOpen( name ) && openedFrame == frame;

		/// <summary>True on the frame after rp_notice_next while scripted previews are open.</summary>
		internal static bool NextThisFrame => IsOpen( Preview ) && nextFrame == frame;

		/// <summary>Closes every preview, for example when a reader leaves.</summary>
		public static void CloseAll() => open = null;

		/// <summary>Called once per frame at the start of the update by the scene's preview system.</summary>
		internal static void AdvanceFrame() => frame++;

		[ConCmd( "rp_notice_card", Help = "Open or close the Bell Square notice card. Bind it to a key: bind <key> rp_notice_card" )]
		private static void ToggleCard() => Toggle( Card );

		[ConCmd( "rp_notice_preview", Help = "Open or close the scripted notice previews. Bind it to a key: bind <key> rp_notice_preview" )]
		private static void TogglePreview() => Toggle( Preview );

		[ConCmd( "rp_notice_next", Help = "Show the next scripted notice preview while previews are open" )]
		private static void NextPreview()
		{
			if ( IsOpen( Preview ) ) nextFrame = frame + 1;
		}

		[ConCmd( "rp_notice_toggle", Help = "Open or close an addon's notice preview by name, for example rp_notice_toggle alder" )]
		private static void ToggleNamed( string name )
		{
			if ( name is { Length: >= 1 and <= 65 } && name[0] is >= 'a' and <= 'z'
				&& System.Linq.Enumerable.All( name, c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '.' ) )
				Toggle( name );
		}

		private static void Toggle( string name )
		{
			if ( open == name ) { open = null; return; }
			open = name;
			openedFrame = frame + 1;
		}
	}
}
