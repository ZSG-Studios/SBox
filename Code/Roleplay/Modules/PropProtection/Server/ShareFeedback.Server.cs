using Sandbox.UI;

namespace DarkRPNext;

/// <summary>Only the result of the current request is formatted for the inspector.</summary>
internal readonly record struct ShareReply( ShareResult Result, PropAction Action = default, ShareWindow Window = default )
{
	internal bool Succeeded => Result is ShareResult.Granted or ShareResult.Renewed or ShareResult.Revoked
		or ShareResult.Inactive or ShareResult.Cleared;

	internal string Message()
	{
		var name = Action == PropAction.AxisLocks ? "Axis lock access" : "Collision access";
		var duration = Window.Seconds == 1 ? "1 second" : $"{Window.Seconds} seconds";
		return Result switch
		{
			ShareResult.Granted => $"{name} granted for {duration}.",
			ShareResult.Renewed => $"{name} renewed for {duration}.",
			ShareResult.Revoked => $"{name} revoked.",
			ShareResult.Inactive => $"{name} was already inactive.",
			ShareResult.Cleared => "All shared access to this prop revoked.",
			ShareResult.Disabled => "Prop sharing is disabled on this server.",
			ShareResult.Full => $"Recipient limit reached ({Window.Limit}). Revoke access or wait for a share to expire.",
			ShareResult.Offline => "That player is offline. Reopen the prop menu to refresh the list.",
			_ => "Sharing could not be changed for this prop."
		};
	}
}

internal sealed partial class PropProtection
{
	internal void InspectShare( Connection actor, GameObject target, Guid recipient, PropAction action, bool allow )
	{
		if ( InspectedPolicy( actor, target ) is not { } policy ) return;
		var reply = ChangeGrant( actor, target, Connection.Find( recipient ), action, allow, policy );
		SendReply( actor, target, policy, reply );
	}

	internal void InspectRevokeAll( Connection actor, GameObject target )
	{
		if ( InspectedPolicy( actor, target ) is not { } policy ) return;
		policy.RevokeAll( (long)actor.SteamId );
		SendReply( actor, target, policy, new( ShareResult.Cleared ) );
	}

	// An admin override or a delegated action does not confer ownership of the inspector.
	// Require the selected object's own component, never fall back to an ancestor on removal.
	private PropPolicy InspectedPolicy( Connection actor, GameObject target )
	{
		if ( !Enabled || !Active( actor ) || departed.Offline( (long)actor.SteamId )
			|| !Scene.IsValid() || Scene.IsDestroyed || Scene != Game.ActiveScene
			|| !target.IsValid() || target.IsDestroyed || target.Scene != Scene
			|| !target.Root.IsValid() || target.Root.IsDestroyed || Protected( target ) || target.FindPlayer().IsValid() ) return null;

		var item = target.GetComponent<Ownable>( true );
		if ( !item.IsValid() || item.Owner != actor || !policies.TryGetValue( item, out var policy ) ) return null;
		return policy.Owner == (long)actor.SteamId ? policy : null;
	}

	private void SendReply( Connection actor, GameObject target, PropPolicy expected, ShareReply reply )
	{
		if ( InspectedPolicy( actor, target ) != expected ) return;
		Notices.SendNotice( actor, reply.Succeeded ? "group" : "info",
			reply.Succeeded ? Notices.DefaultColor : Color.Red, reply.Message() );
	}
}
