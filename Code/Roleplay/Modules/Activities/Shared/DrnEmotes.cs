namespace DarkRPNext;

/// <summary>How an emote behaves.</summary>
public enum DrnEmoteKind
{
	/// <summary>A body pose (sitting, crouching, guard): ends when the player moves away, jumps, dies or sits in a seat.</summary>
	Pose,
	/// <summary>A facial expression: lasts <see cref="DrnEmoteRules.FaceSeconds"/> and never stops movement.</summary>
	Face
}

/// <summary>One emote: the citizen animgraph parameter it drives and the value it holds while active.</summary>
public sealed record DrnEmote( string Id, string Label, string Icon, DrnEmoteKind Kind, string Parameter, int Value, string Option = null );

/// <summary>
/// The emotes DarkRP Next offers. Every one drives a parameter of Sandbox's own citizen animgraph
/// (models/citizen/citizen.vanmgrph, read 2026-12-18): <c>sit</c> (ground poses), <c>duck</c>, <c>holdtype</c> and
/// <c>face_override</c>. Nothing is added to the model or to Sandbox; the client presenter sets the parameter on each
/// player's renderer after Sandbox's controller has animated it.
/// </summary>
public static class DrnEmotes
{
	public static IReadOnlyList<DrnEmote> All { get; } = Array.AsReadOnly( new DrnEmote[]
	{
		// sit enum: not_sitting, sitting_01..03 (chair poses), sitting_ground_01..04 (on the floor).
		new( "sit", "Sit", "event_seat", DrnEmoteKind.Pose, "sit", 4, "sitting_ground_01" ),
		new( "sit2", "Sit back", "chair", DrnEmoteKind.Pose, "sit", 5, "sitting_ground_02" ),
		new( "sit3", "Sit low", "airline_seat_recline_normal", DrnEmoteKind.Pose, "sit", 6, "sitting_ground_03" ),
		new( "sit4", "Sit wide", "weekend", DrnEmoteKind.Pose, "sit", 7, "sitting_ground_04" ),
		new( "crouch", "Crouch", "keyboard_double_arrow_down", DrnEmoteKind.Pose, "duck", 1 ),
		// holdtype enum: none, pistol, rifle, shotgun, holditem, melee_punch, ...
		new( "guard", "Fists up", "sports_mma", DrnEmoteKind.Pose, "holdtype", 5, "melee_punch" ),
		// face_override enum: NO_OVERRIDE, smile, frown, surprise, sad, angry, eyes_closed.
		new( "smile", "Smile", "sentiment_satisfied", DrnEmoteKind.Face, "face_override", 1, "smile" ),
		new( "frown", "Frown", "sentiment_dissatisfied", DrnEmoteKind.Face, "face_override", 2, "frown" ),
		new( "surprise", "Surprised", "sentiment_very_satisfied", DrnEmoteKind.Face, "face_override", 3, "surprise" ),
		new( "sad", "Sad", "sentiment_sad", DrnEmoteKind.Face, "face_override", 4, "sad" ),
		new( "angry", "Angry", "mood_bad", DrnEmoteKind.Face, "face_override", 5, "angry" ),
		new( "eyes_closed", "Eyes closed", "visibility_off", DrnEmoteKind.Face, "face_override", 6, "eyes_closed" ),
	} );

	/// <summary>The enum option that puts a parameter back, or null for a number (duck goes back to 0).</summary>
	public static string Neutral( string parameter ) => parameter switch
	{
		"sit" => "not_sitting",
		"holdtype" => "none",
		"face_override" => "NO_OVERRIDE",
		_ => null
	};

	public static DrnEmote Find( string id ) => id is null ? null : All.FirstOrDefault( e => e.Id == id );

	/// <summary>The emotes a server allows: all, or the listed ids in catalogue order.</summary>
	public static IEnumerable<DrnEmote> Allowed( string[] allowed ) =>
		allowed is null ? All : All.Where( e => allowed.Contains( e.Id ) );
}
