using DarkRPNext;

var failures = 0;
void Check( bool ok, string name ) { Console.WriteLine( (ok ? "ok   " : "FAIL ") + name ); if ( !ok ) failures++; }

var m = GameManager.Current;
void Set( string name, bool on ) => GameManager.DevBusinessToggle( name, on ? "1" : "0" );
foreach ( var t in new[] { "owner", "employee", "duty", "mayor" } ) Set( t, false );
Set( "funded", true );

DrnMyBusiness[] Mine() { GameManager.DevBusinessToggle(); return DrnBusinessWire.UnpackMine( (string)m.Got["BusinessMine"][2] ).ToArray(); }
DrnBusinessOverview? Overview( string id )
{
	m.Got.Clear();
	m.Read( DrnBusinessAction.Overview, id );
	return m.Got.TryGetValue( "BusinessOverview", out var a ) && DrnBusinessWire.UnpackOverview( (string)a[2] ) is { } o ? o : null;
}
DrnCityBudget Budget()
{
	m.Got.Clear();
	m.Read( DrnBusinessAction.Budget, "" );
	return DrnBusinessWire.UnpackBudget( (string)m.Got["CityBudget"][2] ).Value;
}

Check( Mine().Length == 0 && Overview( "dev.store" ) is null, "all off: no business of yours, and the store's page is refused" );

Set( "owner", true );
Check( Mine() is [{ Id: "dev.store", Owner: true, OnDuty: false }], "owner: the dev store is yours, as its owner" );
Check( Overview( "dev.store" ) is { MyRole: "Owner", Balance: >= 0 } own && own.MyPermissions == DrnBusinessPermission.All && !own.CityOwned, "owner: every permission and the account" );

Set( "owner", false );
Set( "employee", true );
Check( Mine() is [{ Id: "dev.store", Owner: false, RoleId: "clerk" }], "employee: you are its clerk" );
Check( Overview( "dev.store" ) is { MyRole: "Clerk", Balance: -1 } clerk && clerk.MyPermissions == DrnBusinessPermission.Sell, "employee: may sell, sees no account" );

Set( "duty", true );
Check( Mine() is [{ OnDuty: true }] && Overview( "dev.store" ) is { MyOnDuty: true } && GameManager.DevBusinessState.OnDuty, "duty: on duty on the page and for the stores" );
Set( "employee", false );
Check( !GameManager.DevBusinessState.OnDuty && Mine().Length == 0, "duty alone, with no job there, is not on duty" );
Set( "duty", false );

Check( Budget() is { } citizen && citizen.Mayor == 0 && citizen.IsDefault && !citizen.CanEdit, "not Mayor: the default budget, no editing" );
Set( "mayor", true );
Check( Budget() is { } mayor && mayor.Mayor == Connection.Local.SteamId.Value && !mayor.IsDefault && mayor.CanEdit, "mayor: you set the budget" );
Check( Mine() is [{ Id: "drn.hospital", Owner: true }], "mayor: you head the Hospital" );

bool Hospital( DrnCityBudget b ) => b.Lines.Any( l => l.Target == "drn.hospital" );
var funded = Budget();
Check( funded.Treasury == 25000 && Hospital( funded ) && Overview( "drn.hospital" ) is { FundingPerTick: > 0, WageWarning: false }, "funded: treasury and Hospital have money" );
Set( "funded", false );
var broke = Budget();
Check( broke.Treasury == 0 && !Hospital( broke ) && Overview( "drn.hospital" ) is { FundingPerTick: 0, WageWarning: true }, "unfunded: empty treasury, no Hospital line, warning on the page" );

DarkRPNext.DrnDevSession.Active = false;
Set( "mayor", false );
DarkRPNext.DrnDevSession.Active = true;
Check( Budget().Mayor != 0, "outside a dev session the command changes nothing" );

Console.WriteLine( failures == 0 ? "DevToggles passed" : $"DevToggles: {failures} failed" );
return failures == 0 ? 0 : 1;
