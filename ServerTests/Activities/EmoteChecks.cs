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
		// The option lists of citizen.vanmgrph. The new graph ignores a number on an enum parameter, so names must be right.
		var graph = new Dictionary<string, string[]>
		{
			["sit"] = new[] { "not_sitting", "sitting_01", "sitting_02", "sitting_03", "sitting_ground_01", "sitting_ground_02", "sitting_ground_03", "sitting_ground_04" },
			["holdtype"] = new[] { "none", "pistol", "rifle", "shotgun", "holditem", "melee_punch", "melee_weapons", "rpg", "physgun" },
			["face_override"] = new[] { "NO_OVERRIDE", "smile", "frown", "surprise", "sad", "angry", "eyes_closed" }
		};
		Check( DrnEmotes.All.All( e => e.Parameter == "duck" ? e.Option is null : graph[e.Parameter][e.Value] == e.Option ), "emotes: every enum emote names the graph option of its number" );
		Check( graph.All( p => DrnEmotes.Neutral( p.Key ) == p.Value[0] ) && DrnEmotes.Neutral( "duck" ) is null, "emotes: each enum goes back to its first option" );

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
		Check( present.Contains( "Animate( renderer, emote.Parameter, emote.Option, emote.Value );" )
			&& present.Contains( "if ( emote.Parameter == \"sit\" ) renderer.Animation.Parameters.TrySet( \"sit_offset_height\", 0f );" )
			&& present.Contains( "if ( renderer.Animation.Graph is null )" ) && present.Contains( "renderer.Animation.Parameters.TrySet( parameter, option );" ),
			"presenter: the graph gets enum names, an older model numbers, and missing parameters are tolerated" );
		var resetAt = present.IndexOf( "if ( applied[key] is { } renderer && renderer.IsValid() ) Animate( renderer, key.Parameter, DrnEmotes.Neutral( key.Parameter ), 0 );", StringComparison.Ordinal );
		Check( resetAt >= 0 && present.IndexOf( "applied.Remove( key );", resetAt, StringComparison.Ordinal ) > resetAt,
			"presenter: an ended emote tries to reset a live renderer and forgets the tracked entry even if the parameter is missing" );
		Check( presenter.Contains( "presenter.CloseWheel();\n\t\tif ( id == \"stop\" )" ) && presenter.Contains( "if ( sticky && idle > IdleSeconds )" ), "wheel: a command closes it, and an untouched command wheel times out" );
		Check( presenter.Contains( "Listen( Stage.UpdateBones, -10, Pose," ) && present.IndexOf( "Animate( renderer, emote.Parameter", StringComparison.Ordinal ) > present.IndexOf( "private void Pose()", StringComparison.Ordinal ),
			"presenter: poses are written before the animation graph is evaluated, not after" );
		var wheel = Client( "DrnEmoteWheel.razor" );
		Check( wheel.Contains( "@if ( Open && emotes.Count > 0 )" ) && wheel.Contains( "emotes = DrnActivities.Emotes;" ) && !wheel.Contains( "RequestEmote" ),
			"wheel: lists only the server's allowed emotes, nothing when off, and only draws" );
	}
}
