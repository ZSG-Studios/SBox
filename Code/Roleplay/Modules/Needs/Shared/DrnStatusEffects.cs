#if !SERVER
using System;
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>How serious a status effect is: Info (good or neutral), Warning, Danger.</summary>
public enum DrnStatusSeverity { Info, Warning, Danger }

/// <summary>
/// One active status effect on the local player, for the HUD's status chips.
/// <para><see cref="Id"/> is stable and namespaced by its module (<c>survival.hungry</c>, <c>medical.bleeding</c>).
/// <see cref="SecondsLeft"/> is time until it ends, or NaN when open-ended. <see cref="Icon"/> is a Material icon
/// name; <see cref="Title"/> (a few words) and <see cref="Detail"/> (one short sentence) are English.
/// <see cref="Order"/> breaks ties within a severity (lower first).</para>
/// </summary>
public readonly record struct DrnStatusEffect( string Id, DrnStatusSeverity Severity, float SecondsLeft, string Icon,
	string Title, string Detail, int Order = 0 );

/// <summary>
/// The shared list of status effects shown on the HUD. Client only. Any module or addon adds to it in one of two ways:
/// <list type="bullet">
/// <item><b>Provider</b> (pull): <see cref="Register"/> a function that returns the module's current effects. It is
/// called on every read, so remaining times stay current. Survival uses this.</item>
/// <item><b>Pushed</b>: <see cref="Set"/> an effect with an optional duration when the host tells the client about it,
/// and <see cref="Clear"/> it when it ends. The countdown is computed from the duration. Suits server-driven states.</item>
/// </list>
/// Read <see cref="Active"/> (most serious first) and put <see cref="Hash"/> in BuildHash. Pushed effects are dropped
/// on disconnect. Never trust this list for gameplay: the host decides every effect.
/// </summary>
public static class DrnStatusEffects
{
	private const int MaxPushed = 32, MaxTitle = 40, MaxDetail = 120;

	private static readonly Dictionary<string, Func<IEnumerable<DrnStatusEffect>>> providers = new( StringComparer.Ordinal );
	private static readonly Dictionary<string, (DrnStatusEffect Effect, double Until)> pushed = new( StringComparer.Ordinal );
	private static readonly HashSet<string> warned = new( StringComparer.Ordinal );

	/// <summary>Raised when a provider is added or removed or a pushed effect changes. Countdowns do not raise it.</summary>
	public static event Action Changed;

	/// <summary>
	/// Add or replace the provider for <paramref name="source"/> (a module name such as <c>survival</c>). Pass null to
	/// remove it. A provider that throws is skipped (logged once).
	/// </summary>
	public static void Register( string source, Func<IEnumerable<DrnStatusEffect>> provider )
	{
		if ( string.IsNullOrWhiteSpace( source ) ) return;
		if ( provider is null ) providers.Remove( source );
		else providers[source] = provider;
		Changed?.Invoke();
	}

	/// <summary>
	/// Show an effect until <see cref="Clear"/>, or for <paramref name="seconds"/> when it is positive and finite. The
	/// effect's own SecondsLeft is replaced by the countdown. Setting the same Id again replaces it. Bounded to 32.
	/// </summary>
	public static void Set( DrnStatusEffect effect, float seconds = float.NaN )
	{
		if ( string.IsNullOrWhiteSpace( effect.Id ) ) return;
		if ( !pushed.ContainsKey( effect.Id ) && pushed.Count >= MaxPushed ) return;
		var until = float.IsFinite( seconds ) && seconds > 0 ? RealTime.NowDouble + seconds : double.PositiveInfinity;
		pushed[effect.Id] = (effect, until);
		Changed?.Invoke();
	}

	/// <summary>Remove a pushed effect by Id. False when it was not shown.</summary>
	public static bool Clear( string id )
	{
		if ( id is null || !pushed.Remove( id ) ) return false;
		Changed?.Invoke();
		return true;
	}

	/// <summary>Remove every pushed effect whose Id starts with <paramref name="prefix"/> (e.g. <c>medical.</c>).</summary>
	public static void ClearAll( string prefix = "" )
	{
		prefix ??= "";
		List<string> gone = null;
		foreach ( var id in pushed.Keys )
			if ( id.StartsWith( prefix, StringComparison.Ordinal ) ) (gone ??= new()).Add( id );
		if ( gone is null ) return;
		foreach ( var id in gone ) pushed.Remove( id );
		Changed?.Invoke();
	}

	/// <summary>Every active effect, Danger first, then Warning, then Info; within one, by Order then Id.</summary>
	public static IReadOnlyList<DrnStatusEffect> Active
	{
		get
		{
			var list = new List<DrnStatusEffect>( 8 );
			foreach ( var (source, provider) in providers )
			{
				try
				{
					var effects = provider();
					if ( effects is null ) continue;
					foreach ( var effect in effects ) Add( list, effect );
				}
				catch ( Exception error )
				{
					if ( warned.Add( source ) ) Log.Warning( $"[drn.status] provider {source} failed: {error.Message}" );
				}
			}

			var now = RealTime.NowDouble;
			List<string> expired = null;
			foreach ( var (id, entry) in pushed )
			{
				if ( now >= entry.Until ) { (expired ??= new()).Add( id ); continue; }
				var left = double.IsPositiveInfinity( entry.Until ) ? entry.Effect.SecondsLeft : (float)(entry.Until - now);
				Add( list, entry.Effect with { SecondsLeft = left } );
			}
			if ( expired is not null ) foreach ( var id in expired ) pushed.Remove( id );

			list.Sort( static ( a, b ) =>
			{
				var c = b.Severity.CompareTo( a.Severity );
				if ( c == 0 ) c = a.Order.CompareTo( b.Order );
				return c != 0 ? c : string.CompareOrdinal( a.Id, b.Id );
			} );
			return list;
		}
	}

	/// <summary>Changes when an effect starts or ends, its text changes, or a countdown crosses a whole second.</summary>
	public static int Hash
	{
		get
		{
			var hash = new HashCode();
			foreach ( var e in Active )
				hash.Add( HashCode.Combine( e.Id, e.Severity, float.IsFinite( e.SecondsLeft ) ? (int)MathF.Ceiling( e.SecondsLeft ) : -1, e.Title, e.Detail, e.Icon ) );
			return hash.ToHashCode();
		}
	}

	// Drop malformed entries and trim long text, so one bad provider can't break the HUD layout.
	private static void Add( List<DrnStatusEffect> list, DrnStatusEffect effect )
	{
		if ( string.IsNullOrWhiteSpace( effect.Id ) || string.IsNullOrWhiteSpace( effect.Title ) ) return;
		if ( effect.Severity is < DrnStatusSeverity.Info or > DrnStatusSeverity.Danger ) return;
		list.Add( effect with
		{
			Title = Trim( effect.Title, MaxTitle ),
			Detail = Trim( effect.Detail ?? "", MaxDetail ),
			Icon = effect.Icon ?? "",
			SecondsLeft = float.IsFinite( effect.SecondsLeft ) && effect.SecondsLeft >= 0 ? effect.SecondsLeft : float.NaN,
		} );
	}

	private static string Trim( string text, int max ) => text.Length <= max ? text : text[..(max - 1)] + "…";

	/// <summary>Forget pushed effects (disconnect or a new session). Providers stay registered.</summary>
	internal static void ResetSession()
	{
		if ( pushed.Count == 0 ) return;
		pushed.Clear();
		Changed?.Invoke();
	}
}
#endif
