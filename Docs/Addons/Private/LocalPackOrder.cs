using System.Collections.Generic;
using DarkRPNext;

namespace CityExamples;

// Compiled in memory with the three trusted reader sources by Get-PackOrder.ps1.
public static class LocalPackOrder
{
	public const int MaxBytes = PackManifestReader.MaxBytes;

	public static bool TryRead( byte[] bytes, out IReadOnlyList<string> order, out string error )
		=> PackManifestReader.TryRead( bytes, out order, out error );
}
