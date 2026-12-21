using DarkRPNext;

public class GameObjectSystem<T>( Scene scene ) : IDisposable
{
	protected enum Stage { StartUpdate }
	public Scene Scene { get; } = scene;
	private Action tick;

	protected void Listen( Stage stage, int order, Action callback, string name ) => tick = callback;
	internal void RunTick() => tick?.Invoke();
	public virtual void Dispose() => tick = null;
}

internal readonly struct RealTimeSince
{
	private readonly double started;
	private RealTimeSince( double started ) => this.started = started;
	public static implicit operator RealTimeSince( float elapsed ) => new( RealTime.NowDouble - elapsed );
	public static implicit operator float( RealTimeSince timer ) => (float)( RealTime.NowDouble - timer.started );
}

internal static class LimitsSystem
{
	internal static int MaxPropsPerPlayer { get; set; }
}

namespace DarkRPNext
{
	internal static class RpConfig
	{
		internal sealed record Settings( int MaxProps );
		internal static Settings Current { get; set; }
		internal static event Action Applied;
		internal static void NotifyApplied() => Applied?.Invoke();
	}
}

internal static class PropCapChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var host = Networking.IsHost;
		var enabled = BuildLedger.Enabled;
		var native = LimitsSystem.MaxPropsPerPlayer;
		var config = RpConfig.Current;
		var time = RealTime.NowDouble;
		try
		{
			check( DrnPropCap.Stricter( -1, -1 ) == -1 && DrnPropCap.Stricter( -1, 30 ) == 30
				&& DrnPropCap.Stricter( 20, -1 ) == 20 && DrnPropCap.Stricter( 20, 30 ) == 20
				&& DrnPropCap.Stricter( 30, 20 ) == 20 && DrnPropCap.Stricter( 30, 0 ) == 0
				&& DrnPropCap.Stricter( 0, -1 ) == 0, "stricter cap handles finite limits, unlimited and zero" );

			Networking.IsHost = true;
			BuildLedger.Enabled = true;
			LimitsSystem.MaxPropsPerPlayer = -1;
			RpConfig.Current = new( 30 );
			RealTime.NowDouble = 0;
			using ( var system = new DrnPropCap( new Scene() ) )
			{
				check( LimitsSystem.MaxPropsPerPlayer == 30, "host startup applies configured cap to unlimited native limit" );
				RpConfig.Current = new( 50 );
				RpConfig.NotifyApplied();
				check( LimitsSystem.MaxPropsPerPlayer == 50, "reload raises cap without ratcheting the operator limit" );

				LimitsSystem.MaxPropsPerPlayer = 80;
				RealTime.NowDouble = 1;
				system.RunTick();
				check( LimitsSystem.MaxPropsPerPlayer == 80, "operator change waits until the poll interval" );
				RealTime.NowDouble = 2;
				system.RunTick();
				check( LimitsSystem.MaxPropsPerPlayer == 50, "poll reapplies configured cap after operator raises native limit" );

				RpConfig.Current = new( 0 );
				RpConfig.NotifyApplied();
				check( LimitsSystem.MaxPropsPerPlayer == 0, "zero configured cap allows no props" );
				BuildLedger.Enabled = false;
				RpConfig.NotifyApplied();
				check( LimitsSystem.MaxPropsPerPlayer == 80, "disabling protection restores the latest operator limit" );
				BuildLedger.Enabled = true;
				RpConfig.NotifyApplied();
				check( LimitsSystem.MaxPropsPerPlayer == 0, "re-enabling protection reapplies the configured cap" );
			}
			check( LimitsSystem.MaxPropsPerPlayer == 80, "disposal restores the operator limit" );
			RpConfig.NotifyApplied();
			check( LimitsSystem.MaxPropsPerPlayer == 80, "disposing unsubscribes the settings handler" );

			using ( var system = new DrnPropCap( new Scene() ) )
			{
				LimitsSystem.MaxPropsPerPlayer = 12;
			}
			check( LimitsSystem.MaxPropsPerPlayer == 12, "disposal preserves an unsampled operator change" );
			Networking.IsHost = false;
			using ( var system = new DrnPropCap( new Scene() ) )
			{
				RpConfig.NotifyApplied();
				RealTime.NowDouble = 4;
				system.RunTick();
				check( LimitsSystem.MaxPropsPerPlayer == 12, "nonhost never applies the configured cap" );
			}
		}
		finally
		{
			Networking.IsHost = host;
			BuildLedger.Enabled = enabled;
			LimitsSystem.MaxPropsPerPlayer = native;
			RpConfig.Current = config;
			RealTime.NowDouble = time;
		}
	}
}
