using System;

namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		public static partial class Server
		{
			/// <summary>Stage metadata on the dedicated game thread. Refresh shop approvals separately.</summary>
			public static bool TryRegisterProduct( ProductDefinition product, out IDisposable registration, out string error )
				=> CompiledProducts.TryRegister( product, out registration, out error );
		}
	}
}
