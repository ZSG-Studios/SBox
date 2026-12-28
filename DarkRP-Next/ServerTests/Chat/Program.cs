using DarkRPNext.Client;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	Check( DrnChat.Said( "Sam", "hello", 0 ) is { Tag: "", Name: "Sam", Text: "hello" }, "nearby talk has no tag" );
	Check( DrnChat.Said( "Sam", "/whisper psst", 0 ) is { Tag: "Whisper", Text: "psst" }, "whisper tag" );
	Check( DrnChat.Said( "Sam", "/yell hey", 0 ) is { Tag: "Yell", Text: "hey" }, "yell tag" );
	Check( DrnChat.Said( "Sam", "/team go", 0 ) is { Tag: "Team", Text: "go" }, "team tag" );
	Check( DrnChat.Said( "Sam", "* waves *", 0 ) is { Tag: "Action", Name: "", Text: "Sam waves" }, "an action names who does it" );
	Check( DrnChat.Said( "Sam", "  ", 0 ) == null, "nothing said, nothing shown" );

	var all = DrnChat.Targets( true, true );
	Check( DrnChat.Targets( false, false ).Count == 4 && all.Count == 6, "party and business only when in one" );
	Check( DrnChat.Compose( DrnChat.Nearby, " hi " ) == "hi" && DrnChat.Compose( DrnChat.Party, "hi" ) == "/p hi", "the channel goes in front" );
	Check( DrnChat.Compose( DrnChat.Team, "/me nods" ) == "/me nods" && DrnChat.Compose( DrnChat.Yell, "  " ) == "", "a typed command keeps its channel; blank sends nothing" );
	DrnChat.Target = "business";
	Check( DrnChat.Chosen( DrnChat.Targets( false, false ) ) == DrnChat.Nearby, "a channel no longer on offer falls back to Say" );
	DrnChat.Target = "say";
	DrnChat.Cycle( all );
	Check( DrnChat.Target == "whisper", "Tab moves on" );
	DrnChat.Target = "business";
	DrnChat.Cycle( all );
	Check( DrnChat.Target == "say", "Tab wraps" );

	DrnChat.Clear();
	for ( var i = 0; i < 130; i++ ) DrnChat.Add( "", "Sam", $"line {i}", false, i );
	Check( DrnChat.Lines.Count == DrnChat.Kept && DrnChat.Lines[0].Text == "line 30", "old lines drop off" );
	Check( DrnChat.Visible( false, 130 ).Count == DrnChat.ShownClosed && DrnChat.Visible( false, 300 ).Count == 0, "closed shows recent lines, then fades" );
	Check( DrnChat.Visible( true, 300 ).Count == DrnChat.ShownOpen, "open shows the history" );

	Check( DrnChat.Recall( true ) == null, "no history yet" );
	DrnChat.Remember( "one" ); DrnChat.Remember( "two" ); DrnChat.Remember( "two" );
	Check( DrnChat.Recall( true ) == "two" && DrnChat.Recall( true ) == "one" && DrnChat.Recall( true ) == "one", "up walks back and stops at the oldest" );
	Check( DrnChat.Recall( false ) == "two" && DrnChat.Recall( false ) == "" && DrnChat.Recall( false ) == null, "down returns to an empty box" );
	DrnChat.Clear();
	Check( DrnChat.Lines.Count == 0 && DrnChat.Recall( true ) == null && DrnChat.Target == "say", "leaving forgets" );

	Console.WriteLine( $"Chat box: {checks} checks passed." );
} );
