namespace DarkRPNext.Client;

/// <summary>
/// One icon and colour for each job, shared by the HUD card and the Jobs page. <c>Color</c> fills a circle and <c>Glyph</c>
/// is readable on it (HUD); <c>Ink</c> is the icon on the dark <c>Plate</c> (job cards). A job is known by the last part of
/// its id, so an addon's medic looks like a medic; one this list does not know keeps a colour of its own.
/// </summary>
public static class DrnJobIcons
{
	public readonly record struct Look( string Icon, string Color, string Glyph = "#FFFFFF", string Ink = "#C9D4E8", string Plate = "#333B4A" );

	/// <summary>The look of a job by its id. On duty, <paramref name="duty"/> ("Role · Business") picks a staff role's icon.</summary>
	public static Look For( string jobId, string duty = null )
	{
		if ( duty is not null )
		{
			if ( Role( duty, "Paramedic" ) ) return new( "emergency", "#D9484F" );
			if ( Role( duty, "Doctor" ) || Role( duty, "Nurse" ) ) return new( "medical_services", "#D9484F" );
		}

		if ( string.IsNullOrEmpty( jobId ) ) return new( "work", "#5D6470" );

		return jobId[(jobId.LastIndexOf( '.' ) + 1)..] switch
		{
			"citizen" => new( "person", "#3F9E5A", "#FFFFFF", "#80DA9C", "#24402E" ),
			"courier" => new( "local_shipping", "#C8701F", "#FFFFFF", "#F0C27A", "#4A3A22" ),
			"police" => new( "local_police", "#2F58C4", "#FFFFFF", "#7FA6FF", "#1F2D55" ),
			"mechanic" => new( "build", "#7E55C4", "#FFFFFF", "#DFB2FF", "#3A3052" ),
			"taxi" => new( "local_taxi", "#E8B923", "#1A1A1A", "#FFCA68", "#4C3A20" ),
			"mayor" => new( "account_balance", "#97801F", "#FFFFFF", "#F2DC7A", "#453D18" ),
			"medic" or "doctor" or "ems" or "paramedic" => new( "medical_services", "#D9484F", "#FFFFFF", "#FF8585", "#57252A" ),
			"chef" or "cook" => new( "restaurant", "#C45A2A", "#FFFFFF", "#FFAD70", "#493526" ),
			"guard" or "security" => new( "security", "#4A63B8", "#FFFFFF", "#9DB8FF", "#2B3654" ),
			_ => Others[Sum( jobId ) % Others.Length],
		};
	}

	private static readonly Look[] Others =
	{
		new( "badge", "#1F8F86", "#FFFFFF", "#63D6C2", "#1F403C" ),
		new( "badge", "#B04A86", "#FFFFFF", "#FF9BD0", "#4A2540" ),
		new( "badge", "#6C8F2A", "#FFFFFF", "#C6DE86", "#35421F" ),
		new( "badge", "#2C7FB0", "#FFFFFF", "#72CFFF", "#1D3A4C" ),
		new( "badge", "#A5623A", "#FFFFFF", "#E8B190", "#45301F" ),
	};

	// The same number on every run, unlike string.GetHashCode.
	private static int Sum( string id )
	{
		var sum = 0;
		foreach ( var c in id ) sum += c;
		return sum;
	}

	private static bool Role( string duty, string role ) => duty.StartsWith( role, System.StringComparison.OrdinalIgnoreCase );
}
