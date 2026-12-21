using DarkRPNext;
using Sandbox;

// Emote gaps (QA Modules, after 172e6d2): face emotes end on their own, death and driving clear or refuse a pose, an
// unknown id does nothing, and the wheel uses the rebindable Emotes control and asks the host for every emote.
static partial class Checks
{
	static void EmoteGaps()
	{
		var w = new World( Rules() );
		var a = w.Join( "Ann", 101, "drn.courier", local: true );
		w.Run( 2 );
		var id = w.Pawn( a ).GameObject.Id;
		w.As( a, () => DrnActivitiesHost.RequestEmote( "smile" ) );
		Check( DrnActivities.EmoteOf( id, DrnEmoteKind.Face )?.Id == "smile", "emotes: a face emote is shown" );
		w.Run( 2 );
		w.As( a, () => DrnActivitiesHost.RequestEmote( "sit" ) );
		Check( DrnActivities.EmoteOf( id, DrnEmoteKind.Face )?.Id == "smile" && DrnActivities.EmoteOf( id, DrnEmoteKind.Pose )?.Id == "sit", "emotes: a face and a pose at once" );
		w.Run( 8 );
		Check( DrnActivities.EmoteOf( id, DrnEmoteKind.Face ) is null && DrnActivities.EmoteOf( id, DrnEmoteKind.Pose )?.Id == "sit", "emotes: the face ends after FaceSeconds, the pose stays" );
		w.Pawn( a ).Health = 0;
		w.Run( 1 );
		Check( DrnActivities.EmoteOf( id, DrnEmoteKind.Pose ) is null, "emotes: dying ends the pose" );
		w.Pawn( a ).Health = 100;
		w.Pawn( a ).IsDriving = true;
		w.Run( 2 );
		w.As( a, () => DrnActivitiesHost.RequestEmote( "crouch" ) );
		Check( DrnActivities.EmoteOf( id, DrnEmoteKind.Pose ) is null, "emotes: no pose while driving" );
		w.Pawn( a ).IsDriving = false;
		w.Run( 2 );
		w.As( a, () => DrnActivitiesHost.RequestEmote( "nope" ) );
		Check( DrnActivities.EmoteOf( id, DrnEmoteKind.Pose ) is null && DrnActivities.EmoteOf( id, DrnEmoteKind.Face ) is null, "emotes: an unknown id does nothing" );

		string Client( string name ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "client", name ) ).ReplaceLineEndings( "\n" );
		var presenter = Client( "DrnEmotePresenter.cs" );
		Check( presenter.Contains( "const DrnControl key = DrnControl.Emotes;" ) && presenter.Contains( "DrnControls.Pressed( key )" ) && presenter.Contains( "!DrnControls.Held( key )" )
			&& !System.Text.RegularExpressions.Regex.IsMatch( presenter, @"Input\.(Pressed|Down|Released)\(\s*""(?!attack1""|attack2""|jump"")" ),
			"wheel: opened by the rebindable Emotes control; only engine actions (attack1/2 pick and cancel, jump stands up) are read directly" );
		Check( presenter.Contains( "var usable = DrnActivities.EmotesOn && local.IsValid() && local.Health > 0;" ) && presenter.Contains( "if ( Application.IsDedicatedServer ) return;" ),
			"wheel: client only, closed while emotes are off or the player is dead" );
		Check( presenter.Contains( "if ( hovered >= 0 && hovered < list.Count ) DrnActivities.RequestEmote( list[hovered].Id );" )
			&& presenter.Contains( "else if ( Posing( local ) ) DrnActivities.StopEmote();" ), "wheel: a slot asks the host; the middle stops a pose" );
		var presentAt = presenter.IndexOf( "\tprivate void Present()", StringComparison.Ordinal );
		var thirdPersonAt = presenter.IndexOf( "\tprivate void ThirdPerson(", StringComparison.Ordinal );
		var present = presentAt >= 0 && thirdPersonAt > presentAt ? presenter[presentAt..thirdPersonAt] : "";
		Check( present.Contains( "renderer.Animation.Parameters.TrySet( emote.Parameter, emote.Value );" )
			&& present.Contains( "if ( emote.Parameter == \"sit\" ) renderer.Animation.Parameters.TrySet( \"sit_offset_height\", 0f );" )
			&& !present.Contains( "renderer.Set(" ), "presenter: active emotes and sit offset tolerate missing animation parameters" );
		var resetAt = present.IndexOf( "if ( applied[key] is { } renderer && renderer.IsValid() ) renderer.Animation.Parameters.TrySet( key.Parameter, 0 );", StringComparison.Ordinal );
		Check( resetAt >= 0 && present.IndexOf( "applied.Remove( key );", resetAt, StringComparison.Ordinal ) > resetAt,
			"presenter: an ended emote tries to reset a live renderer and forgets the tracked entry even if the parameter is missing" );
		var wheel = Client( "DrnEmoteWheel.razor" );
		Check( wheel.Contains( "@if ( Open && emotes.Count > 0 )" ) && wheel.Contains( "emotes = DrnActivities.Emotes;" ) && !wheel.Contains( "RequestEmote" ),
			"wheel: lists only the server's allowed emotes, nothing when off, and only draws" );
	}
}
