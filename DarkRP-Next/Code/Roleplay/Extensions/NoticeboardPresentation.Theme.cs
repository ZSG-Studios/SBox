namespace DarkRPNext
{
	using Sandbox;

	public static partial class NoticeboardPresentation
	{
		static partial void Theme( ref Color fill, ref Color title, ref Color ink )
		{
			var palette = DarkRPNext.Client.DrnTheme.Current;
			fill = Color.Parse( palette.Panel )?.WithAlpha( 0.97f ) ?? fill;
			title = Color.Parse( palette.Accent ) ?? title;
			ink = Color.Parse( palette.Text ) ?? ink;
		}
	}
}
