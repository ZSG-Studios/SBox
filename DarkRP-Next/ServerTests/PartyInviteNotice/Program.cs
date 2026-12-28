// D-51, D-52: a party invite reaches the invitee as a notice, once per invite.
using System.Runtime.CompilerServices;
using DarkRPNext;
using DarkRPNext.Client;

return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}
	DrnPartyInvite Invite( string id, long expires ) => new( id, "The Crew", "Moe", expires );
	void Push( params DrnPartyInvite[] invites )
	{
		GameManager.LocalPartyState = new() { Invites = invites.ToList() };
		GameManager.Changed();
	}

	GameManager.LocalPartyState = new() { Invites = new() { Invite( "a", 100 ) } };
	DrnHudMount.Hear();
	Check( DrnNotify.Shown is [{ Title: "Party invite", Detail: "Moe invited you to The Crew. Open Party in the menu to answer.", Key: "party-invite:a", Icon: "group_add", Seconds: 12 }],
		"an invite already waiting is shown: " + string.Join( ";", DrnNotify.Shown ) );
	DrnHudMount.Hear();
	Push( Invite( "a", 100 ) );
	Check( DrnNotify.Shown.Count == 1, "the same invite is not shown again, and hearing twice adds one handler" );
	DrnControls.Key = "P";
	Push( Invite( "a", 100 ), Invite( "b", 100 ) );
	Check( DrnNotify.Shown.Count == 2 && DrnNotify.Shown[1].Detail.Contains( "Press P to answer." ), "a second party's invite is shown, with the bound key" );
	Push();
	Push( Invite( "a", 160 ) );
	Check( DrnNotify.Shown.Count == 3, "a new invite from the same party is shown" );
	GameManager.LocalPartyState = null;
	GameManager.Changed();
	Check( DrnNotify.Shown.Count == 3, "no state, no notice" );

	static string Root( [CallerFilePath] string here = "" ) => Path.GetFullPath( Path.Combine( Path.GetDirectoryName( here ), "..", ".." ) );
	Check( File.ReadAllText( Path.Combine( Root(), "Code/Roleplay/Client/Interface/HUD/DrnHudMount.World.cs" ) ).Contains( "HearPartyInvites();" ),
		"the HUD starts listening" );

	Console.WriteLine( $"PartyInviteNotice: {passed} checks passed" );
} );
