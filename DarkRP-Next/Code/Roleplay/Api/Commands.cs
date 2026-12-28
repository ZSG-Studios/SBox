namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		/// <summary>
		/// Addon console commands (H2-17). s&amp;box can't add console commands at runtime, so an addon keeps its own
		/// <c>[ConCmd("rp_pack_name")]</c> and forwards it with <see cref="Send"/>; the host runs what the addon registered
		/// with <c>Rp.Commands.TryRegister</c> (server). Names are lowercase <c>rp_&lt;pack&gt;_&lt;name&gt;</c>.
		/// </summary>
		public static partial class Commands
		{
			/// <summary>Client: send one addon command and its arguments to the host. The host checks the name, arguments,
			/// pace and staff capability, runs the handler and answers privately. Does nothing without a host.</summary>
			public static void Send( string name, params string[] arguments ) => GameManager.SendAddonCommand( name, arguments );
		}
	}
}
