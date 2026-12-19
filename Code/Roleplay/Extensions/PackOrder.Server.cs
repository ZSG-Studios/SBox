#if SERVER
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class Rp
{
	public static partial class Server
	{
		/// <summary>Validate supplied v1 manifests on a dedicated host. Returns detached prerequisite-first IDs only.</summary>
		public static bool TryGetPackOrder( byte[] utf8, out IReadOnlyList<string> order, out string error )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost )
			{
				order = Array.Empty<string>();
				error = "Pack validation requires a dedicated host.";
				return false;
			}

			return PackManifestReader.TryRead( utf8, out order, out error );
		}
	}
}
#endif
