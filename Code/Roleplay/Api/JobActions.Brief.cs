#if !SERVER
using System;
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class JobActions
{
	private static UniformRequest pendingUniform;

	/// <summary>Capture the current local session and job visit. Check before using a
	/// delayed result. An invalid capture always returns false. No role data is exposed.</summary>
	public static Func<bool> CaptureCurrentJobVisit()
	{
		if ( !Networking.IsActive || Game.IsOnMenu || Connection.Local is not { } local || local.Id == Guid.Empty )
			return static () => false;
		var scene = Game.ActiveScene;
		var audience = new CityOverlay.Audience( GameManager.Current, local, local.Id );
		if ( !audience.IsBound ) return static () => false;
		var account = local.SteamId.Value;
		var revision = GameManager.LocalJobRevision;
		return () => Networking.IsActive && !Game.IsOnMenu && ReferenceEquals( scene, Game.ActiveScene )
			&& audience.IsBound && local.SteamId.Value == account
			&& ReferenceEquals( revision, GameManager.LocalJobRevision );
	}

	/// <summary>Request the exact job and tint displayed in a current uniform preview.
	/// Check the captured job visit before calling. The host rechecks the suggestion
	/// and replies privately. True indicates local dispatch only.</summary>
	public static bool TryApplyCurrentUniform( string expectedJob, int expectedTint, bool french )
	{
		if ( !AddonMetadata.ValidId( expectedJob ) || expectedTint == Appearance.Original
			|| !Appearance.Valid( expectedTint ) || !DrnFocus.Has || !CaptureCurrentJobVisit()() ) return false;
		GameManager.ApplyCurrentUniform( expectedJob, expectedTint, french );
		return true;
	}

	/// <summary>Request the uniform reviewed during the same job visit. Pass the worn preset
	/// captured before preview. True indicates dispatch only. The host rechecks all three values.</summary>
	public static bool TryApplyReviewedUniform( string job, int tint, int expectedWorn, bool french )
	{
		var sameJob = CaptureCurrentJobVisit();
		if ( !AddonMetadata.ValidId( job ) || tint <= 0 || !Appearance.Valid( tint ) || tint == expectedWorn
			|| !Appearance.Valid( expectedWorn ) || !DrnFocus.Has
			|| !AppearancePresets.TryGetApplied( out var applied ) || applied.Id != expectedWorn || !sameJob() ) return false;
		GameManager.ApplyReviewedUniform( job, tint, expectedWorn, french );
		return true;
	}

	/// <summary>Submit the reviewed uniform once. Only a matching host reply indicates acceptance.
	/// Dispose on preview change, timeout or close. A newer uniform submission replaces the observer.</summary>
	public static bool TryApplyReviewedUniform( string job, int tint, int expectedWorn, bool french,
		Action<bool> receive, out IDisposable request ) =>
		TryApplyJobTint( job, expectedWorn, tint, french, true, receive, out request );

	/// <summary>Wear a personal job preview after checking its captured job visit.
	/// True only indicates dispatch. The host rechecks the role, worn tint and policy.</summary>
	public static bool TryApplyRoleTint( string expectedJob, int expectedWorn, int chosenTint, bool french )
	{
		if ( !ValidRoleTint( expectedJob, expectedWorn, chosenTint ) || !CaptureCurrentJobVisit()() ) return false;
		GameManager.ApplyRoleTint( expectedJob, expectedWorn, chosenTint, french );
		return true;
	}

	private static bool ValidRoleTint( string job, int worn, int chosen ) =>
		AddonMetadata.ValidId( job ) && Appearance.Valid( worn ) && chosen > 0
		&& Appearance.Valid( chosen ) && chosen != worn && DrnFocus.Has;

	/// <summary>Submit the reviewed personal look once. Only the matching host reply indicates
	/// acceptance. Dispose on preview change, timeout or close. A newer submission supersedes
	/// the observer. Disposing cannot retract a submitted change.</summary>
	public static bool TryApplyRoleTint( string expectedJob, int expectedWorn, int chosenTint, bool french,
		Action<bool> receive, out IDisposable request ) =>
		TryApplyJobTint( expectedJob, expectedWorn, chosenTint, french, false, receive, out request );

	private static bool TryApplyJobTint( string expectedJob, int expectedWorn, int chosenTint, bool french, bool uniform,
		Action<bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidRoleTint( expectedJob, expectedWorn, chosenTint ) ) return false;
		var visit = CaptureCurrentJobVisit();
		if ( !AppearancePresets.TryGetApplied( out var applied ) || applied.Id != expectedWorn || !visit() ) return false;
		return new RoleTintRequest( expectedJob, expectedWorn, chosenTint, french, uniform, visit, receive ).TrySend( out request );
	}

	private sealed class RoleTintRequest( string job, int worn, int chosen, bool french, bool uniform, Func<bool> visit,
		Action<bool> receive ) : InventoryActions.InventoryLookup<bool>( receive )
	{
		private static RoleTintRequest pending;
		private static RoleTintRequest pendingReviewedUniform;
		private readonly Player pawn = Player.FindLocalPlayer();
		private readonly PlayerData owner = Player.FindLocalPlayer()?.PlayerData;

		protected override void Send( Guid token )
		{
			if ( uniform )
			{
				pendingReviewedUniform?.Dispose();
				pendingReviewedUniform = this;
				GameManager.ReviewedUniformResult += Reply;
				GameManager.ApplyReviewedUniform( job, chosen, worn, french, token );
				return;
			}
			pending?.Dispose();
			pending = this;
			GameManager.RoleTintResult += Reply;
			GameManager.ApplyRoleTint( job, worn, chosen, french, token );
		}

		protected override void Unsubscribe()
		{
			if ( uniform )
			{
				GameManager.ReviewedUniformResult -= Reply;
				if ( ReferenceEquals( pendingReviewedUniform, this ) ) pendingReviewedUniform = null;
				return;
			}
			GameManager.RoleTintResult -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid token, bool accepted )
		{
			if ( !Matches( token ) ) return;
			if ( !visit() || !DrnFocus.Has || !pawn.IsValid() || !ReferenceEquals( pawn, Player.FindLocalPlayer() )
				|| !owner.IsValid() || !ReferenceEquals( owner, pawn.PlayerData ) )
			{
				Dispose();
				return;
			}
			Complete( accepted );
		}
	}

	/// <summary>Request the current job's suggested tint. A matching reply delivers a preset
	/// or null when unavailable. Only the latest request in the same job visit can deliver. Dispose on teardown
	/// even if the host sends no reply. This does not change clothing.</summary>
	public static bool TryRequestCurrentUniformTint( bool french, Action<AppearancePreset?> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has ) return false;
		var sameJob = CaptureCurrentJobVisit();
		if ( !sameJob() ) return false;

		pendingUniform?.Dispose();
		var pending = new UniformRequest( sameJob, receive );
		request = pendingUniform = pending;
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

	private sealed class UniformRequest( Func<bool> sameJob, Action<AppearancePreset?> receive ) : IDisposable
	{
		private readonly Guid token = Guid.NewGuid();
		private Action<AppearancePreset?> callback = receive;

		internal void Send( bool french )
		{
			GameManager.CurrentUniformTintReply += Reply;
			GameManager.ReadCurrentUniformTint( token, french );
		}

		private void Reply( Guid request, int preset )
		{
			if ( !ReferenceEquals( pendingUniform, this ) ) return;
			if ( !sameJob() )
			{
				Dispose();
				return;
			}
			if ( request != token ) return;
			var deliver = callback;
			Dispose();
			if ( !AppearancePresets.TryGet( preset, out var exact ) ) return;
			try { deliver( preset == Appearance.Original ? null : exact ); }
			catch ( Exception ) { } // Isolate addon callbacks from other subscribers.
		}

		public void Dispose()
		{
			if ( callback is null ) return;
			callback = null;
			if ( ReferenceEquals( pendingUniform, this ) ) pendingUniform = null;
			GameManager.CurrentUniformTintReply -= Reply;
		}
	}

	/// <summary>Request public details for an exact optional job ID without applying.
	/// True means local dispatch only. The host checks current approval.</summary>
	public static bool TryRequestBrief( string id )
	{
		if ( !ValidOptionalId( id ) || !CanReadJobInfo() ) return false;

		GameManager.ReadJobBrief( id );
		return true;
	}

	/// <summary>Request an approved public brief in English or French without applying.
	/// True means local dispatch only. The host checks current approval.</summary>
	public static bool TryRequestBrief( string id, bool french )
	{
		if ( !ValidOptionalId( id ) || !CanReadJobInfo() ) return false;

		GameManager.ReadLocalizedJobBrief( id, french );
		return true;
	}
}
#endif
