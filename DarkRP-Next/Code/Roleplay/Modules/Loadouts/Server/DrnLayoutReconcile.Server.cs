#if SERVER
using System;
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>Pure layout reconciliation against the complete saved inventory. No storage or engine access.</summary>
internal static class DrnLayoutReconcile
{
	/// <summary>
	/// Clear g: shortcuts whose gear is permanently gone: the product has a known equippable definition and
	/// zero units in the complete inventory. Everything else is preserved: w: (lost on death), t: (permission
	/// can return), i: (exhausted consumables) and g: without a current definition. Null means nothing changed.
	/// </summary>
	internal static DrnLayout RetireGoneGear( DrnLayout layout, IReadOnlyDictionary<string, int> owned,
		Func<string, bool> knownEquippable, out int count )
	{
		count = 0;
		if ( layout is null || owned is null || knownEquippable is null ) return null;
		var result = layout;
		for ( int i = 0; i < DrnLayout.Size; i++ )
		{
			var key = result[i];
			if ( !key.StartsWith( "g:", StringComparison.Ordinal ) ) continue;
			var product = key[2..];
			if ( !AddonMetadata.ValidId( product ) || (owned.TryGetValue( product, out var n ) && n > 0)
				|| !knownEquippable( product ) ) continue;
			var next = result.Edit( "clear", i, 0, "", _ => true );
			if ( next is null ) { count = 0; return null; }
			result = next;
			count++;
		}
		return count > 0 ? result : null;
	}
}
#endif
