// U3-23 wiring guard (Protection f1b75191) on Sandbox patch 0004's OnWiring event. It needs the engine scene, PropProtection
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

		check( InOrder( guard, "void ISignalWiringEvents.OnWiring( SignalWiringEvent e )",
				"if ( e is null || e.Cancelled || !Networking.IsHost || e.Caller is null || e.Caller.IsHost ) return;",
				"try", "if ( Decide( Scene, e.Caller, e.Source, e.Target, e.Connecting ) is { } reason )",
				"e.Cancel();", "DrnBuildRefusals.Send( e.Caller, reason );",
				"catch ( Exception ex )", "e.Cancel();" ),
			"U3-23: the wiring guard skips cancelled events, clients and the host; a refusal cancels and sends its reason; a failure cancels" );

		check( InOrder( guard, "internal static DrnBuildRefusal? Decide( Scene scene, Connection caller, Component source, Component target, bool connecting )",
				"if ( !DrnBuildAccess.BuildingEnabled() ) return DrnBuildRefusal.BuildingOff;",
				"if ( DrnWiring.MaxLinks <= 0 ) return DrnBuildRefusal.WireLimit;",
				"foreach ( var end in new[] { source, target } )",
				"if ( !end.IsValid() ) continue;",
				"if ( !admin && DrnCityLock.IsCity( root ) ) return DrnBuildRefusal.CityProperty;",
				"if ( protection is null || protection.OwnerAccount( root ) is null ) continue;",
				"if ( !protection.Can( caller, root, PropAction.Edit ) ) return DrnBuildRefusal.NotYours;",
				"if ( connecting && DrnWiring.LinksOf( scene, (long)caller.SteamId ) >= DrnWiring.MaxLinks ) return DrnBuildRefusal.WireLimit;",
				"return null;" ),
			"U3-23: Decide checks Building, then MaxWireLinks 0, then each end (city fixture, then edit access), then the caller's link count" );

		check( guard.Split( "DrnWiring.LinksOf(" ).Length == 2 && guard.Contains( "if ( connecting && DrnWiring.LinksOf(" ),
			"U3-23: only a new link counts against MaxWireLinks; unlinks skip the limit but keep the access checks" );

		var host = Source( "DrnWiring.Server.cs" );
		check( host.Contains( "internal static int MaxLinks => RpConfig.EnsureLoaded() ? Math.Max( 0, RpConfig.Current.MaxWireLinks ) : 0;" )
			&& host.Contains( "internal static bool WiringOn => DrnBuildAccess.BuildingEnabled() && MaxLinks > 0;" )
			&& InOrder( host, "internal static (bool Allowed, int Limit, int Used) StatusFor( Connection caller )",
				"var used = caller is null || scene is null ? 0 : LinksOf( scene, (long)caller.SteamId );",
				"return (WiringOn || caller?.IsHost == true, MaxLinks, used);" ),
			"U3-23: the limit is MaxWireLinks clamped at 0 (0 when settings are missing); status is allowed when Building is on and the limit is above 0, or for the host" );
		check( InOrder( host, "internal static int LinksOf( Scene scene, long account )",
				"if ( account <= 0 || PropProtection.Get( scene ) is not { } protection ) return 0;",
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
