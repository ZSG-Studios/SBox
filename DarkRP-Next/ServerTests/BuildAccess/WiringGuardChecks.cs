// U3-23 wiring guard (Protection f1b75191) asked through our HasAccess hook (Tools/Sandbox/hooks). It needs the engine scene, BuildLedger
// and ManualLink, so it is pinned as source: who it ignores, that a refusal cancels and names the reason, that a failure
// cancels, and the order Decide checks in. The two-player flow is LocalRun row 93.
static class WiringGuardChecks
{
	static string Source( string name ) =>
		File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).ReplaceLineEndings( "\n" );

	static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var next = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( next < 0 ) return false;
			at = next + part.Length;
		}
		return true;
	}

	internal static void Run( Action<bool, string> check )
	{
		var guard = Source( "DrnWiringGuard.Server.cs" );

		var hooks = Source( "DrnSandboxHooks.Server.cs" );
		check( hooks.Contains( "\"CreateLinkRpc\" or \"SetConnectionRpc\" => \"wire\"," )
			&& hooks.Contains( "\"ClearPort\" or \"UnlinkOnHost\" or \"FindEditableWire\" => \"unwire\"," )
			&& hooks.Contains( "DrnWiringGuard.Refuses( caller, target, asking == \"CreateLinkRpc\" )" ) && hooks.Contains( "DrnWiringGuard.Refuses( caller, target, false )" )
			&& InOrder( guard, "internal static bool Refuses( Connection caller, GameObject end, bool connecting )",
				"if ( Decide( end.Scene, caller, end, connecting ) is not { } reason ) return false;",
				"DrnBuildRefusals.Send( caller, reason );", "return true;" )
			&& Source( "DrnSandboxHooks.cs" ).Contains( "answer = false;" ),
			"U3-23: wiring and unwiring ask the guard; a refusal sends its reason and refuses; a failure refuses; the host is never asked" );

		check( InOrder( guard, "internal static DrnBuildRefusal? Decide( Scene scene, Connection caller, GameObject end, bool connecting )",
				"if ( !DrnBuildAccess.BuildingEnabled() ) return DrnBuildRefusal.BuildingOff;",
				"if ( DrnWiring.MaxLinks <= 0 ) return DrnBuildRefusal.WireLimit;",
				"DrnCityLock.IsCity( end.Root ) ) return DrnBuildRefusal.CityProperty;",
				"if ( connecting && DrnWiring.LinksOf( scene, (long)caller.SteamId ) >= DrnWiring.MaxLinks ) return DrnBuildRefusal.WireLimit;",
				"return null;" ),
			"U3-23: Decide checks Building, then MaxWireLinks 0, then the end (city fixture), then the caller's link count" );

		check( guard.Split( "DrnWiring.LinksOf(" ).Length == 2 && guard.Contains( "if ( connecting && DrnWiring.LinksOf(" ),
			"U3-23: only a new link counts against MaxWireLinks; unlinks skip the limit but keep the access checks" );

		var host = Source( "DrnWiring.Server.cs" );
		check( host.Contains( "internal static int MaxLinks => 0;" )
			&& host.Contains( "internal static bool WiringOn => false;" )
			&& host.Contains( "internal static (bool Allowed, int Limit, int Used) StatusFor( Connection caller ) => (false, 0, 0);" ),
			"U3-23: retired Wiring has no positive link budget and advertises no capability even to the host" );
		check( InOrder( host, "internal static int LinksOf( Scene scene, long account )",
				"if ( account <= 0 || BuildLedger.Get( scene ) is not { } protection ) return 0;",
				"foreach ( var link in scene.GetAllComponents<ManualLink>() )",
				"if ( !link.IsValid() || !link.HasWire || link.SignalSource is not { } source || !source.IsValid() ) continue;",
				"var root = source.GameObject.Root;", "if ( link.GameObject.Root != root ) continue;",
				"if ( protection.OwnerAccount( root ) == account ) count++;" ),
			"U3-23: a link counts once, on the half under the source's root, for that root's ledger owner; unwired or broken halves never count" );
		var shared = Source( "DrnWiring.cs" );
		check( InOrder( shared, "[Rpc.Host]", "public static void RequestStatus()", "#if SERVER", "var caller = Rpc.Caller;",
				"if ( !Networking.IsHost || caller is null ) return;", "var (allowed, limit, used) = StatusFor( caller );",
				"using ( Rpc.FilterInclude( caller ) ) RpcStatus( allowed, limit, used );", "#endif",
				"[Rpc.Broadcast( NetFlags.HostOnly )]", "private static void RpcStatus( bool allowed, int limit, int used )",
				"Limit = Math.Max( 0, limit );", "Used = Math.Max( 0, used );", "try { StatusChanged?.Invoke(); } catch" ),
			"U3-23: the wiring status goes to the caller only, from the host; the client clamps it and a listener failure is contained" );
	}
}
