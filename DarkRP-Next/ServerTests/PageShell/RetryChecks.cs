// The page contract: an error state offers Retry. Read from the pages' markup, which is not rendered here.
internal static class RetryChecks
{
	internal static void Check( Action<bool, string> check )
	{
		var text = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "markup", "DrnPaymentsPage.razor" ) );
		var tag = text[text.IndexOf( "<DrnPage ", StringComparison.Ordinal )..text.IndexOf( "<Actions>", StringComparison.Ordinal )];
		check( tag.Contains( "State=@PageState" ) && tag.Contains( "Retry=@Refresh" ), "Payments' error state offers Retry" );
	}
}
