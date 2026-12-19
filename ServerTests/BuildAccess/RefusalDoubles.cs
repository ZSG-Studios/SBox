// Engine doubles for the building refusal reason files (DrnBuildRefusal.cs, DrnBuildRefusals.Server.cs,
// BuildingModels.Refusals.Server.cs). The RPC attribute does nothing here; Rpc.FilterInclude records who a
// reason was sent to, so a direct RpcRefused call stands for the delivery to that player.
public sealed class Connection
{
	public Guid Id { get; init; } = Guid.NewGuid();
}

public static class Networking
{
	public static bool IsHost { get; set; } = true;
}

public static class RealTime
{
	public static double NowDouble { get; set; }
	public static float Now => (float)NowDouble;
}

public enum NetFlags { HostOnly = 1 }

public static class Rpc
{
	[AttributeUsage( AttributeTargets.Method )]
	public sealed class BroadcastAttribute( NetFlags flags = default ) : Attribute
	{
		public NetFlags Flags { get; } = flags;
	}

	/// <summary>Every actor a reason was addressed to, in order.</summary>
	public static readonly List<Connection> Filtered = [];

	public static IDisposable FilterInclude( Connection actor )
	{
		Filtered.Add( actor );
		return new Scope();
	}

	private sealed class Scope : IDisposable { public void Dispose() { } }
}

namespace DarkRPNext
{
	// Stand-in for the PropProtection half of BuildingModels (not compiled here). Its Refusal enum is checked
	// name for name against BuildingModels.Server.cs, so a new production reason fails until mapped and tested.
	internal sealed partial class BuildingModels
	{
		internal enum Refusal { None, ProhibitedPart, PrefabLink, ModelPolicy, BurstLimit, SettingInvalid, PropLimit }

		internal static void Report( Connection actor, Refusal reason ) => Refused( actor, reason );

		// Same hook as production (d38aa77): DrnBuildRules.Install sets it, so no install means no notice.
		internal static Action<Connection, Refusal> RefusalSink { get; set; }

		private static void Refused( Connection actor, Refusal reason ) => RefusalSink?.Invoke( actor, reason );
	}
}
