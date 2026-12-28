using DarkRPNext.Api;

namespace CityExamples;

/// <summary>Preview one approved ID in both languages on demand. Never sends chat.</summary>
/// <example>Call TryReadSample( scene, out var english, out var french ) for the starter preview.</example>
public static class EmotePreview
{
	/// <summary>Prefer city.greet. If absent, preview the first approved choice in menu order.</summary>
	public static bool TryReadSample( Scene scene, out string english, out string french )
	{
		if ( TryRead( scene, "city.greet", out english, out french ) ) return true;

		return Rp.Emotes.TryGetAt( scene, 1, false, out var id, out _, out _ )
			&& TryRead( scene, id, out english, out french );
	}

	public static bool TryRead( Scene scene, string id, out string english, out string french )
	{
		english = french = null;
		if ( !Rp.Emotes.TryGet( scene, id, false, out var enLabel, out var enAction )
			|| !Rp.Emotes.TryGet( scene, id, true, out var frLabel, out var frAction ) )
			return false;

		english = $"{enLabel} — {enAction}";
		french = $"{frLabel} — {frAction}";
		return true;
	}
}
