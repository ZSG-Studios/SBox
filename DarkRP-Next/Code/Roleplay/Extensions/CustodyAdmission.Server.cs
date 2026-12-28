#if SERVER
using System;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Api
{
	/// <summary>Only the verified account IDs and proposed duration reach custody rules.</summary>
	public readonly record struct CustodyAdmission( long ActorAccount, long TargetAccount, int DurationSeconds );

	public static partial class Rp
	{
		public static partial class Server
		{
			/// <summary>Register a scene-local veto on the dedicated game thread. Dispose on unload.</summary>
			public static bool TryRegisterCustodyRule( Scene scene, string ruleId, int order,
				Predicate<CustodyAdmission> denies, out IDisposable registration )
				=> CustodyAdmissionRules.TryRegister( scene, ruleId, order, denies, out registration );
		}
	}
}

namespace DarkRPNext
{
	using DarkRPNext.Api;

	internal sealed class CustodyAdmissionRules : GameObjectSystem<CustodyAdmissionRules>
	{
		private readonly DenyRuleRegistry<CustodyAdmission> rules = new();
		private bool disposed;
		private bool evaluating;
		private bool reentered;

		public CustodyAdmissionRules( Scene scene ) : base( scene ) { }

		private static CustodyAdmissionRules For( Scene scene )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| !scene.IsValid() || scene.IsDestroyed || scene.IsEditor || scene != Game.ActiveScene ) return null;

			var system = Get( scene );
			return system != null && !system.disposed && system.Scene == scene ? system : null;
		}

		internal static bool TryRegister( Scene scene, string ruleId, int order,
			Predicate<CustodyAdmission> denies, out IDisposable registration )
		{
			registration = null;
			var system = For( scene );
			return system != null && system.rules.TryRegister( ruleId, order, denies, out registration );
		}

		/// <summary>Extra veto only. The host must independently validate authority, sessions and policy.</summary>
		internal static bool CanDetain( Scene scene, Connection actor, Connection target, int durationSeconds )
		{
			var system = For( scene );
			if ( system is null ) return false;
			if ( system.evaluating )
			{
				system.reentered = true;
				return false;
			}

			if ( durationSeconds is < 1 or > 900 || !IsCurrent( actor ) || !IsCurrent( target )
				|| actor.SteamId.Value == target.SteamId.Value ) return false;

			var request = new CustodyAdmission( actor.SteamId.Value, target.SteamId.Value, durationSeconds );
			system.evaluating = true;
			system.reentered = false;
			try
			{
				return system.rules.Evaluate( request ) is null && !system.reentered && For( scene ) == system
					&& IsCurrent( actor ) && actor.SteamId.Value == request.ActorAccount
					&& IsCurrent( target ) && target.SteamId.Value == request.TargetAccount;
			}
			finally
			{
				system.evaluating = false;
			}
		}

		private static bool IsCurrent( Connection player ) =>
			player is not null && player.SteamId.Value > 0 && ReferenceEquals( Connection.Find( player.Id ), player )
			&& Connection.All.Contains( player );

		public override void Dispose()
		{
			disposed = true;
			rules.Clear();
			base.Dispose();
		}
	}
}
#endif
