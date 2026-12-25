#if SERVER
namespace DarkRPNext
{
	using System;
	using System.Linq;
	using Sandbox;

	public static partial class AddonReplacements
	{
		// Every catalogue that accepts replacements passes through Apply, so a broken pack set (a dependency cycle, a
		// missing or duplicate pack, an unknown version) rejects those catalogues instead of activating part of a plan.
		static partial void CheckPacks( ref string error )
		{
			var records = ResourceLibrary.GetAll<PackResource>().Where( x => x is not null )
				.Select( x => new PackDependencyRecord( x.SchemaVersion, x.PackId, x.Dependencies ?? Array.Empty<string>() ) );
			if ( !PackDependencyValidator.TryOrder( records, out _, out var reason ) ) error = $"Addon packs: {reason}";
		}
	}
}
#endif
