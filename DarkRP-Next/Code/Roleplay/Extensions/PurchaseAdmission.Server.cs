using System;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Api
{
	/// <summary>Server-resolved inputs for a one-unit purchase. HeldCount is the count before buying.</summary>
	public readonly record struct PurchaseAdmission( long Account, string ProductId, int Cost, int HeldCount );

	public static partial class Rp
	{
		public static partial class Server
		{
			/// <summary>Register a scene-local purchase veto on the dedicated game thread. Dispose on unload.</summary>
			public static bool TryRegisterPurchaseRule( Scene scene, string ruleId, int order,
				Predicate<PurchaseAdmission> denies, out IDisposable registration )
				=> PurchaseAdmissionRules.TryRegister( scene, ruleId, order, denies, out registration );
		}
	}
}

namespace DarkRPNext
{
	using DarkRPNext.Api;

	internal sealed class PurchaseAdmissionRules : GameObjectSystem<PurchaseAdmissionRules>
	{
		private readonly DenyRuleRegistry<PurchaseAdmission> rules = new();
		private bool disposed;
		private bool evaluating;
		private bool reentered;

		public PurchaseAdmissionRules( Scene scene ) : base( scene ) { }

		private static PurchaseAdmissionRules For( Scene scene )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor
				|| scene != Game.ActiveScene ) return null;

			var system = Get( scene );
			return system != null && !system.disposed && system.Scene == scene ? system : null;
		}

		internal static bool TryRegister( Scene scene, string ruleId, int order,
			Predicate<PurchaseAdmission> denies, out IDisposable registration )
		{
			registration = null;
			var system = For( scene );
			if ( system is null || denies is null ) return false;

			// An earlier veto can retire this scene's rule owner mid-evaluation.
			// CanBuy rejects the purchase if the owner changes.
			return system.rules.TryRegister( ruleId, order,
				request => For( scene ) == system && denies( request ), out registration );
		}

		/// <summary>Extra veto only. Revalidate the quote, buyer, listing and inventory after callbacks.</summary>
		internal static bool CanBuy( Scene scene, Connection actor, string productId, int cost, int heldCount )
		{
			var system = For( scene );
			if ( system is null ) return false;
			if ( system.evaluating )
			{
				system.reentered = true;
				return false;
			}
			if ( cost <= 0 || heldCount < 0 || !AddonMetadata.ValidId( productId ) || !IsCurrentBuyer( actor ) )
				return false;

			var request = new PurchaseAdmission( actor.SteamId.Value, productId, cost, heldCount );
			system.evaluating = true;
			system.reentered = false;
			try
			{
				return system.rules.Evaluate( request ) is null && !system.reentered
					&& For( scene ) == system && IsCurrentBuyer( actor ) && actor.SteamId.Value == request.Account;
			}
			finally
			{
				system.evaluating = false;
			}
		}

		private static bool IsCurrentBuyer( Connection actor ) =>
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
