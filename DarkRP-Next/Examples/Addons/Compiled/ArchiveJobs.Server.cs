using System;
using DarkRPNext;
using DarkRPNext.Api;

namespace CityExamples
{
	/// <summary>One instance per loaded module. The host controls when staged metadata is published.</summary>
	public sealed class ArchiveJobs : IDisposable
	{
		private IDisposable _registration;

		public bool TryLoad( out string error )
		{
			if ( _registration != null )
			{
				error = "Archive jobs are already loaded.";
				return false;
			}

			var job = new AddonJob( "archive.sorter", "Archive Sorter" );
			return Rp.Server.TryRegisterJob( job, out _registration, out error );
		}

		public void Dispose()
		{
			_registration?.Dispose();
			_registration = null;
		}
	}
}
