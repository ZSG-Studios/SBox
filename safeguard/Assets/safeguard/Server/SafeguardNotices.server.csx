/// <summary>Tells owners what was frozen or removed and why: one notice for each owner and cause, not one for
/// each prop, and not again for a while.</summary>
public sealed class SafeguardFreezeNotices
{
	const float Quiet = 20;
	readonly Dictionary<Connection, int> counts = new();
	readonly Dictionary<Connection, string> names = new();
	readonly Dictionary<string, double> told = new();

	/// <summary>How many owners the last <see cref="Send"/> told.</summary>
	public int Told { get; private set; }

	/// <summary>One frozen or removed build or prop.</summary>
	public void Add( List<GameObject> group )
	{
		var seen = new HashSet<Connection>();
		foreach ( var part in group )
		{
			if ( SafeguardUse.Owner( part ) is not { } owner || !seen.Add( owner ) ) continue;
			counts[owner] = counts.GetValueOrDefault( owner ) + 1;
			if ( !names.ContainsKey( owner ) ) names[owner] = part.Name;
		}
	}

	/// <summary>Send what was added under one cause, a key of safeguard.lang's page texts.</summary>
	public void Send( string cause )
	{
		Told = 0;
		foreach ( var owner in counts.Keys )
		{
			var key = $"{owner.Id}:{cause}";
			if ( told.TryGetValue( key, out var until ) && RealTime.Now < until ) continue;
			if ( told.Count >= 512 ) told.Clear();
			told[key] = RealTime.Now + Quiet;
			Told++;
			Notices.SendLocalizedNotice( owner, "block", Color.Red, $"#safeguard.page.{cause}",
				new Dictionary<string, string> { ["count"] = counts[owner].ToString(), ["name"] = names[owner] }, 8 );
		}
		counts.Clear();
		names.Clear();
	}
}
