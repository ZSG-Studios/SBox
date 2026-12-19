#if !SERVER
using System;
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class JobActions
{
	private static TintRequest pendingTint;

	/// <summary>Request a suggestion for the caller's current built-in job without changing roles or clothing.
	/// Dispose the handle when the selection or visit ends.</summary>
	public static bool TryRequestSuggestedTint( JobId job, bool french, Action<AppearancePreset?> receive,
		out IDisposable request ) =>
		TryRequestSuggestedTint( Rp.Jobs.GetCanonicalId( job ), french, receive, out request );

	/// <summary>Request the current suggestion for an exact canonical job ID. A matching reply
	/// delivers a preset or null when unavailable. The latest lookup replaces the previous one.
	/// Dispose on menu or selection teardown even if the host sends no reply.</summary>
	public static bool TryRequestSuggestedTint( string id, bool french, Action<AppearancePreset?> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || !AddonMetadata.ValidId( id ) || !Networking.IsActive || Game.IsOnMenu
			|| Connection.Local is not { } local ) return false;
		var audience = new CityOverlay.Audience( GameManager.Current, local, local.Id );
		if ( !audience.IsCurrent ) return false;

		var pending = new TintRequest( id, audience, Game.ActiveScene, receive );
		pendingTint?.Dispose();
		pendingTint = pending;
		request = pending;
		try
		{
			pending.Send( french );
			return true;
		}
		catch
		{
			pending.Dispose();
			request = null;
			return false;
		}
	}

	private sealed class TintRequest( string id, CityOverlay.Audience audience, Scene scene,
		Action<AppearancePreset?> receive ) : IDisposable
	{
		private readonly Guid token = Guid.NewGuid();
		private Action<AppearancePreset?> callback = receive;

		internal void Send( bool french )
		{
			GameManager.SuggestedTintReply += Reply;
			GameManager.ReadSuggestedTint( id, token, french );
		}

		private void Reply( Guid request, string job, int preset )
		{
			if ( callback is null || !ReferenceEquals( pendingTint, this ) ) return;
			if ( !Networking.IsActive || Game.IsOnMenu || !ReferenceEquals( scene, Game.ActiveScene ) || !audience.IsBound )
			{
				Dispose();
				return;
			}
			if ( request != token || job != id ) return;
			var deliver = callback;
			Dispose();
			if ( !AppearancePresets.TryGet( preset, out var exact ) ) return;
			// Unsubscribe before invoking addon code, including callbacks that start another lookup.
			try { deliver( preset == 0 ? null : exact ); }
			catch ( Exception ) { } // Isolate the addon from other subscribers.
		}

		public void Dispose()
		{
			if ( callback is null ) return;
			callback = null;
			if ( ReferenceEquals( pendingTint, this ) ) pendingTint = null;
			GameManager.SuggestedTintReply -= Reply;
		}
	}
}
#endif
