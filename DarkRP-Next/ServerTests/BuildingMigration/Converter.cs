using DarkRPNext;

/// <summary>The plug-in point: Doors' converter (PropertyConversion), taken from the tree Rp names in the project.</summary>
static class Converter
{
	internal static List<PropertyConversion.Converted> Run( PropertyJournal titles, IEnumerable<PropertyKey> retired,
		Func<long, Guid, int?> pricePaid, Func<long, int, Guid, bool> credit ) =>
		PropertyConversion.Run( titles, retired, pricePaid, credit );
}
