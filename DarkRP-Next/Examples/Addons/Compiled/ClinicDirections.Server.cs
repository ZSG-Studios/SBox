using DarkRPNext.Api;

namespace CityExamples;

/// <summary>Read on demand for a map legend. Clear the previous line when the result is null.</summary>
public static class ClinicDirections
{
	public static string Read( Scene scene, bool french )
	{
		if ( Rp.Clinics.TryGetDirections( scene, french, out var directions ) )
			return directions;

		if ( !Rp.Clinics.TryGet( scene, french, out var label, out var position, out var radius ) )
			return null;

		return Format( label, position, radius, french );
	}

	/// <summary>On a nearest-clinic click, use the current map cursor. Primary directions may point elsewhere.</summary>
	public static string ReadNearest( Scene scene, Vector3 origin, bool french ) =>
		Rp.Clinics.TryGetNearest( scene, origin, french, out var label, out var position, out var radius )
			? Format( label, position, radius, french ) : null;

	private static string Format( string label, Vector3 position, int radius, bool french )
	{
		var range = french ? $"rayon de {radius} unités" : $"radius {radius} units";
		return $"{label} — {position} ({range})";
	}
}
