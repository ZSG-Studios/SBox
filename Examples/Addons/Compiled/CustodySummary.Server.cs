#if SERVER
namespace CityExamples
{
	using System;
	using DarkRPNext.Api;
	using Sandbox;

	/// <summary>One optional duration veto and anonymous outcome totals for the current scene.</summary>
	internal sealed class CustodySummary : IDisposable
	{
		private Scene attached;
		private IDisposable rule;
		private IDisposable listener;
		private bool disposed;

		internal long Detained { get; private set; }
		internal long Released { get; private set; }
		internal long Expired { get; private set; }

		internal bool TryAttach( Scene scene )
		{
			if ( disposed ) return false;
			if ( attached is not null )
			{
				if ( attached == Game.ActiveScene && attached.IsValid() && !attached.IsDestroyed ) return false;
				Detach();
			}

			if ( !Rp.Server.TryRegisterCustodyRule( scene, "harbor.term_limit", 10,
				static proposal => proposal.DurationSeconds > 60, out rule ) ) return false;

			try
			{
				if ( !Rp.Server.TryObserveCustodyChanges( scene, "harbor.custody_totals", 10,
					Count, out listener ) ) return false;

				attached = scene;
				return true;
			}
			finally
			{
				if ( attached is null ) Detach();
			}
		}

		private void Count( CustodyChanged change )
		{
			switch ( change.Outcome )
			{
				case CustodyOutcome.Detained: Detained++; break;
				case CustodyOutcome.Released: Released++; break;
				case CustodyOutcome.Expired: Expired++; break;
			}
		}

		private void Detach()
		{
			listener?.Dispose();
			listener = null;
			rule?.Dispose();
			rule = null;
			attached = null;
			Detained = Released = Expired = 0;
		}

		public void Dispose()
		{
			disposed = true;
			Detach();
		}
	}
}
#endif
