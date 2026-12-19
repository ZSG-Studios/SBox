using System;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Api
{
	/// <summary>Immutable server-resolved inputs for a map notice read veto.</summary>
	public readonly record struct NoticeAdmission( long Account, string BoardId );

	public static partial class Rp
	{
		public static partial class Server
		{
			/// <summary>Register a scene-local veto on the dedicated game thread. Dispose on module unload.</summary>
			public static bool TryRegisterNoticeRule( Scene scene, string ruleId, int order,
				Predicate<NoticeAdmission> denies, out IDisposable registration )
			{
				return NoticeAdmissionRules.TryRegister( scene, ruleId, order, denies, out registration );
			}
		}
	}
}

namespace DarkRPNext
{
	using DarkRPNext.Api;

	internal sealed class NoticeAdmissionRules : GameObjectSystem<NoticeAdmissionRules>
	{
		private readonly DenyRuleRegistry<NoticeAdmission> rules = new();
		private bool evaluating;
		private bool reentered;
		private bool disposed;

		public NoticeAdmissionRules( Scene scene ) : base( scene ) { }

		private static NoticeAdmissionRules For( Scene scene )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor
				|| scene != Game.ActiveScene ) return null;

			var system = Get( scene );
			return system != null && !system.disposed && system.Scene == scene ? system : null;
		}

		internal static bool TryRegister( Scene scene, string ruleId, int order,
			Predicate<NoticeAdmission> denies, out IDisposable registration )
		{
			registration = null;
			var system = For( scene );
			return system != null && system.rules.TryRegister( ruleId, order, denies, out registration );
		}

		/// <summary>Additional veto only. The host must validate the player, trace and exact map binding.</summary>
		internal static bool CanRead( Scene scene, Connection actor, string boardId )
		{
			var system = For( scene );
			if ( system is null ) return false;
			if ( system.evaluating )
			{
				system.reentered = true;
				return false;
			}
			if ( !AddonMetadata.ValidId( boardId ) || !IsCurrentActor( actor ) ) return false;

			var context = new NoticeAdmission( actor.SteamId.Value, boardId );
			system.evaluating = true;
			system.reentered = false;
			try
			{
				// A callback can synchronously disconnect the reader or tear down this scene.
				return system.rules.Evaluate( context ) is null && !system.reentered && For( scene ) == system
					&& IsCurrentActor( actor ) && actor.SteamId.Value == context.Account;
			}
			finally
			{
				system.evaluating = false;
			}
		}

		private static bool IsCurrentActor( Connection actor ) =>
			actor is not null && actor.SteamId.Value > 0 && Connection.Find( actor.Id ) == actor
			&& Connection.All.Contains( actor );

		public override void Dispose()
		{
			disposed = true;
			rules.Clear();
			base.Dispose();
		}
	}
}
