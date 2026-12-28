using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Editor dev session only: force a page part into its loading or error state, so screen checks can see states the dev
/// host never produces. <c>rp_dev_page_state &lt;key&gt; &lt;loading|error|off&gt;</c>; <c>rp_dev_page_state clear</c> ends
/// every force; no arguments lists the keys. A forced load sends nothing (loading never times out) or fails at once
/// (error), and every open page reloads when a force changes, so Retry is seen working after <c>off</c>.
/// Outside the editor dev session <see cref="For"/> is always <see cref="Forced.None"/>. Any page owner may add keys.
/// </summary>
public static class DrnDevPageState
{
	public enum Forced { None, Loading, Error }

	/// <summary>Known keys, for the console listing. Pages use these names.</summary>
	public static readonly string[] Keys = { "business", "business.overview", "business.log", "business.contracts", "atm", "receipts", "jobs.detail", "business.applications", "property", "property.access", "home", "character", "party", "garage", "messages", "messages.board", "shop", "jobs", "payments", "services", "reports" };

	private static readonly Dictionary<string, Forced> forced = new( StringComparer.OrdinalIgnoreCase );

	/// <summary>Bumped on every change; open pages reload when it moves.</summary>
	public static int Revision { get; private set; }

	public static Forced For( string key ) =>
		DrnDevSession.Active && key != null && forced.TryGetValue( key, out var f ) ? f : Forced.None;

	[ConCmd( "rp_dev_page_state", Help = "Editor dev session: rp_dev_page_state <key> <loading|error|off>, clear, or no arguments to list keys." )]
	public static void Set( string key = "", string state = "" )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_page_state needs the editor dev session (rp_dev_session 1)." ); return; }
		if ( string.IsNullOrWhiteSpace( key ) )
		{
			Log.Info( $"Keys: {string.Join( ", ", Keys )}. Forced now: {(forced.Count == 0 ? "none" : string.Join( ", ", forced.Select( x => $"{x.Key} {x.Value}" ) ))}" );
			return;
		}
		if ( key.Equals( "clear", StringComparison.OrdinalIgnoreCase ) )
			forced.Clear();
		else
		{
			Forced? value = state?.ToLowerInvariant() switch
			{
				"loading" => Forced.Loading,
				"error" or "fail" => Forced.Error,
				"off" or "ok" or "" or null => Forced.None,
				_ => null,
			};
			if ( value is null ) { Log.Info( "State is loading, error or off." ); return; }
			if ( value == Forced.None ) forced.Remove( key );
			else forced[key] = value.Value;
		}
		Revision++;
		Log.Info( $"Dev page state: {(forced.Count == 0 ? "nothing forced" : string.Join( ", ", forced.Select( x => $"{x.Key} {x.Value}" ) ))}" );
	}
}
