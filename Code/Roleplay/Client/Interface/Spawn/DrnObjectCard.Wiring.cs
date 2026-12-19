using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// DarkRP Next wiring (U3-23): lists an object's signal inputs and outputs by name, its existing wires, and links or
/// unlinks them through Sandbox's own signal requests (<see cref="SignalSystem.CreateLink(SignalOutputDescription, SignalInputDescription)"/>
/// and <see cref="SignalSystem.SetConnected"/>). Sandbox's pips stay hidden; this is the presentation. The host refuses a link
/// or unlink unless the player may use both ends (<c>GameObject.HasAccess</c>, Protection's rules), so nothing here
/// grants a right: the local check only catches the obvious cases (same object, city objects) before sending.
/// </summary>
internal static class DrnWireLinks
{
	internal sealed record Port( SignalPortDescription Description, string Label, string Icon );
	internal sealed record Wire( SignalSystem.WireInfo Info, string Label );

	/// <summary>The output waiting for its other end, chosen on the card with "Link".</summary>
	internal static SignalOutputDescription Pending { get; private set; }

	/// <summary>A short line from the last link or unlink attempt (the refusal reason, or what was sent).</summary>
	internal static string Message { get; private set; }
	private static RealTimeSince messageAt;

	/// <summary>Bumps whenever pending or the message changes, for render hashes.</summary>
	internal static int Revision { get; private set; }

	/// <summary>
	/// Advice only, from Protection's wiring status (Building on and the city's wire limit above zero); false until the
	/// host answers. The host still checks every request and sends the refusal reason.
	/// </summary>
	internal static bool Allowed => DrnWiring.Allowed;

	internal static int Limit => DrnWiring.Limit;
	internal static int Used => DrnWiring.Used;

	private static RealTimeSince askedAt = 999f;
	private static bool listening;

	/// <summary>Asks the host for the wiring status, at most every few seconds unless forced (after a link or unlink).</summary>
	internal static void Refresh( bool force = false )
	{
		if ( !listening )
		{
			DrnWiring.StatusChanged += () => Revision++;
			DrnBuildRefusals.Received += Refused;
			listening = true;
		}
		if ( !force && askedAt < 3f ) return;
		askedAt = 0;
		try { DrnWiring.RequestStatus(); } catch ( Exception ) { }
	}

	internal static GameObject PendingRoot => Pending?.Component?.GameObject?.Root;

	internal static string Recent => Message != null && messageAt < 6f ? Message : null;

	private static IEnumerable<Component> Parts( GameObject target ) =>
		target.IsValid() ? target.Root.GetComponentsInChildren<Component>( true ).Where( c => c.IsValid() && c.Active ) : [];

	internal static IReadOnlyList<Port> Outputs( GameObject target ) =>
		Parts( target ).SelectMany( SignalSystem.GetOutputs ).OrderBy( p => p.Order )
			.Select( p => new Port( p, Label( p ), "output" ) ).ToList();

	internal static IReadOnlyList<Port> Inputs( GameObject target ) =>
		Parts( target ).SelectMany( SignalSystem.GetInputs ).OrderBy( p => p.Order )
			.Select( p => new Port( p, Label( p ), "input" ) ).ToList();

	internal static bool HasPorts( GameObject target ) => Outputs( target ).Count > 0 || Inputs( target ).Count > 0;

	/// <summary>Inputs on this object that the pending output can drive.</summary>
	internal static IReadOnlyList<Port> Targets( GameObject target ) =>
		Pending is null ? [] : Inputs( target ).Where( p => p.Description is SignalInputDescription input && SignalSystem.AreCompatible( Pending, input ) ).ToList();

	internal static IReadOnlyList<Wire> Wires( GameObject target )
	{
		if ( !target.IsValid() ) return [];
		try
		{
			return SignalSystem.GetWires( target.Root )
				.Select( w => new Wire( w, $"{PortTitle( w.Source, w.OutputId, true )} → {PortTitle( w.Target, w.InputId, false )}" ) )
				.ToList();
		}
		catch ( Exception ) { return []; }
	}

	internal static void Start( SignalOutputDescription output )
	{
		Pending = output;
		Say( output is null ? null : "Pick the object to link to" );
	}

	internal static void Cancel() { Pending = null; Say( null ); }

	internal static void Link( SignalInputDescription input )
	{
		var output = Pending;
		if ( output is null || input is null ) return;
		if ( Refusal( output.Component?.GameObject, input.Component?.GameObject ) is { } reason ) { Say( reason ); return; }
		Refresh();
		sentAt = 0;
		SignalSystem.CreateLink( output, input );
		Pending = null;
		Say( "Link sent" );
		Refresh( true );
	}

	internal static void Unlink( Wire wire )
	{
		var info = wire.Info;
		if ( Refusal( info.Source?.GameObject, info.Target?.GameObject ) is { } reason ) { Say( reason ); return; }
		var output = SignalSystem.GetOutputs( info.Source ).FirstOrDefault( p => string.Equals( p.Id, info.OutputId, StringComparison.OrdinalIgnoreCase ) );
		var input = SignalSystem.GetInputs( info.Target ).FirstOrDefault( p => string.Equals( p.Id, info.InputId, StringComparison.OrdinalIgnoreCase ) );
		if ( output is null || input is null ) { Say( "That wire is gone." ); return; }
		Refresh();
		sentAt = 0;
		SignalSystem.SetConnected( output, input, false );
		Say( "Unlink sent" );
		Refresh( true );
	}

	/// <summary>The reason the host would refuse, read from the same access rule it uses; null when it may allow it.</summary>
	private static string Refusal( GameObject source, GameObject target )
	{
		if ( !source.IsValid() || !target.IsValid() ) return "That object is gone.";
		if ( source.Root == target.Root ) return "Link two different objects.";
		if ( DrnCityLock.IsCity( source ) || DrnCityLock.IsCity( target ) ) return "City objects can't be wired.";
		// Ownership and grants (friends, party) are known only to the host: it decides those and sends the reason.
		return null;
	}

	private static RealTimeSince sentAt = 999f;

	/// <summary>The host's refusal for a link or unlink just sent: the same line the HUD notice shows, also on the card.</summary>
	private static void Refused( DrnBuildRefusal reason )
	{
		if ( sentAt > 4f ) return;
		if ( reason is not (DrnBuildRefusal.BuildingOff or DrnBuildRefusal.NotYours or DrnBuildRefusal.CityProperty or DrnBuildRefusal.WireLimit) ) return;
#if !SERVER
		if ( DrnBuildRefusals.Text( reason ) is { } text ) Say( text );
#endif
		Refresh( true );
	}

	private static void Say( string text )
	{
		Message = text;
		messageAt = 0;
		Revision++;
	}

	private static string Label( SignalPortDescription port )
	{
		var title = LocalizedText.Resolve( port.Title ?? port.Id );
		var part = LocalizedText.Resolve( port.ComponentTitle ?? "" );
		return string.IsNullOrWhiteSpace( part ) ? title : $"{title} · {part}";
	}

	private static string PortTitle( Component component, string id, bool output )
	{
		if ( !component.IsValid() ) return id;
		IEnumerable<SignalPortDescription> ports = output ? SignalSystem.GetOutputs( component ) : SignalSystem.GetInputs( component );
		var port = ports.FirstOrDefault( p => string.Equals( p.Id, id, StringComparison.OrdinalIgnoreCase ) );
		return port is null ? id : Label( port );
	}
}
