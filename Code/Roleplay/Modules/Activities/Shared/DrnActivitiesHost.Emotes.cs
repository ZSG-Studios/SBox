namespace DarkRPNext;

// Emotes on the host: validate the request, remember it, and tell every client which pawn shows what. Poses end when
// the player walks away from where they started, dies, respawns or sits in a seat; expressions time out.
public sealed partial class DrnActivitiesHost
{
	private void StartEmote( Visitor visitor, string id )
	{
		var emote = DrnEmotes.Find( id );
		if ( emote is null ) return;
		if ( !EmotesAllowed() || !DrnEmotes.Allowed( rules.Emotes.Allowed ).Contains( emote ) )
		{
			Notice( visitor.Owner, "block", "Emotes are off on this server.", 1, 3 );
			return;
		}
		var now = RealTime.NowDouble;
		if ( now < visitor.NextEmote ) return;
		var pawn = PawnOf( visitor.Owner );
		if ( !pawn.IsValid() || pawn.Health <= 0 || !pawn.Controller.IsValid() ) return;
		if ( emote.Kind == DrnEmoteKind.Pose && (pawn.IsSeated || pawn.IsDriving || !pawn.Controller.IsOnGround) )
		{
			Notice( visitor.Owner, "block", "Stand on the ground to do that.", 1, 3 );
			return;
		}

		visitor.NextEmote = now + rules.Emotes.CooldownSeconds;
		MarkActive( visitor, now );
		if ( visitor.EmotePawn != pawn.GameObject.Id ) ClearEmotes( visitor );
		visitor.EmotePawn = pawn.GameObject.Id;
		if ( emote.Kind == DrnEmoteKind.Pose )
		{
			visitor.Pose = emote.Id;
			visitor.PoseOrigin = pawn.WorldPosition;
			ReceiveEmote( visitor.EmotePawn, emote.Id, 0 );
		}
		else
		{
			visitor.Face = emote.Id;
			visitor.FaceUntil = now + rules.Emotes.FaceSeconds;
			ReceiveEmote( visitor.EmotePawn, emote.Id, rules.Emotes.FaceSeconds );
		}
	}

	private void EmoteTick( Visitor visitor, double now )
	{
		if ( visitor.Pose is null && visitor.Face is null ) return;
		var pawn = PawnOf( visitor.Owner );
		if ( !pawn.IsValid() || pawn.Health <= 0 || pawn.GameObject.Id != visitor.EmotePawn )
		{
			ClearEmotes( visitor );
			return;
		}
		if ( visitor.Face is not null && now >= visitor.FaceUntil ) visitor.Face = null;
		if ( visitor.Pose is not null && (pawn.IsSeated || pawn.IsDriving
			|| pawn.WorldPosition.Distance( visitor.PoseOrigin ) > rules.Emotes.CancelDistance) )
		{
			visitor.Pose = null;
			ReceiveEmoteEnd( visitor.EmotePawn, (int)DrnEmoteKind.Pose );
		}
	}

	private void ClearEmotes( Visitor visitor )
	{
		if ( visitor.Pose is null && visitor.Face is null ) return;
		var pawn = visitor.EmotePawn;
		visitor.Pose = visitor.Face = null;
		ReceiveEmoteEnd( pawn, -1 );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveEmote( Guid pawn, string id, float seconds )
	{
		if ( Application.IsDedicatedServer || pawn == Guid.Empty || DrnEmotes.Find( id ) is not { } emote ) return;
		DrnActivities.SetEmote( pawn, emote.Kind, emote.Id, emote.Kind == DrnEmoteKind.Face ? Math.Clamp( seconds, 0.5f, 120f ) : 0 );
	}

	/// <summary>kind -1 ends both the pose and the expression.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveEmoteEnd( Guid pawn, int kind )
	{
		if ( Application.IsDedicatedServer || pawn == Guid.Empty ) return;
		if ( kind is -1 or (int)DrnEmoteKind.Pose ) DrnActivities.SetEmote( pawn, DrnEmoteKind.Pose, null, 0 );
		if ( kind is -1 or (int)DrnEmoteKind.Face ) DrnActivities.SetEmote( pawn, DrnEmoteKind.Face, null, 0 );
	}
}
