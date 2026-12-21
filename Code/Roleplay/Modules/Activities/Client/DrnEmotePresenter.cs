#if !SERVER
namespace DarkRPNext.Client;

/// <summary>
/// Client: shows emotes on every player and runs the local emote wheel. Each frame, after Sandbox's controller and
/// weapons have animated the citizen, it sets the emote's animgraph parameter on each emoting pawn's renderer, and
/// puts the parameter back once the emote ends. The local player sees their own pose in third person and stands up by
/// moving or jumping. The wheel opens while the Emotes key (Settings · Controls, I by default) is held, or with rp_emotes.
/// Nothing here decides anything: the host validates every emote.
/// </summary>
internal sealed class DrnEmotePresenter : GameObjectSystem<DrnEmotePresenter>
{
	private const string WheelSheet = "/Roleplay/Modules/Activities/Client/DrnEmoteWheel.razor.scss";
	private const float DeadZone = 4f, Reach = 12f;

	private readonly Dictionary<(Guid Pawn, string Parameter), SkinnedModelRenderer> applied = new();
	private readonly HashSet<(Guid, string)> seen = new();
	private DrnEmoteWheel wheel;
	private Vector2 pointer;
	private bool open, sticky;
	private bool? thirdPersonBefore;
	private Guid thirdPersonPawn;

	public DrnEmotePresenter( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer ) return;
		Listen( Stage.StartUpdate, 5, BeforeInput, "DarkRP emote wheel" );
		Listen( Stage.FinishUpdate, 30, Present, "DarkRP emotes" );
	}

	private bool LiveScene => Scene.IsValid() && !Scene.IsDestroyed && !Scene.IsEditor && ReferenceEquals( Scene, Game.ActiveScene );

	[ConCmd( "rp_emotes", Help = "Open the emote wheel, or perform an emote by id (rp_emotes sit). rp_emotes stop stands up." )]
	internal static void EmotesCommand( string id = "" )
	{
		if ( Current is not { } presenter || !DrnActivities.EmotesOn ) return;
		if ( id == "stop" ) DrnActivities.StopEmote();
		else if ( id.Length > 0 ) DrnActivities.RequestEmote( id );
		else presenter.OpenWheel( true );
	}

	[ConCmd( "rp_draw_enter", Help = "Enter the open prize draw." )]
	internal static void EnterDrawCommand()
	{
		if ( DrnActivities.Draw is not { } draw ) Log.Info( "No prize draw is open." );
		else if ( draw.Entered ) Log.Info( "You've already entered." );
		else if ( !draw.CanEnter ) Log.Info( draw.Refusal );
		else DrnActivities.EnterDraw();
	}

	[ConCmd( "rp_event_register", Help = "Register for the event that takes registrations (the running one, else the next)." )]
	internal static void RegisterEventCommand()
	{
		var view = new[] { DrnActivities.Event, DrnActivities.NextEvent }.FirstOrDefault( e => e is { Registration: true } );
		if ( view is null ) Log.Info( "No event is taking registrations." );
		else if ( view.Registered ) Log.Info( $"You're already registered for {view.Title}." );
		else if ( !view.CanRegister ) Log.Info( view.Refusal );
		else DrnActivities.RegisterEvent( view );
	}

	[ConCmd( "rp_event_cancel", Help = "Cancel your registration for an event that hasn't started yet." )]
	internal static void CancelEventCommand()
	{
		var view = new[] { DrnActivities.Event, DrnActivities.NextEvent }.FirstOrDefault( e => e is { Registered: true } );
		if ( view is null ) Log.Info( "You aren't registered for an event." );
		else if ( !view.CanCancel ) Log.Info( "You can't cancel once the event has started." );
		else DrnActivities.CancelEvent( view );
	}

	private void OpenWheel( bool keepOpen )
	{
		if ( open ) return;
		open = true;
		sticky = keepOpen;
		pointer = default;
	}

	private void CloseWheel()
	{
		open = false;
		sticky = false;
		pointer = default;
	}

	// Before the controller reads input: the wheel takes the mouse while it is open.
	private void BeforeInput()
	{
		if ( !LiveScene ) return;
		var local = Player.FindLocalPlayer();
		var usable = DrnActivities.EmotesOn && local.IsValid() && local.Health > 0;
		const DrnControl key = DrnControl.Emotes;

		if ( !usable )
		{
			CloseWheel();
			return;
		}
		if ( !open && DrnControls.Pressed( key ) ) OpenWheel( false );
		if ( !open ) return;

		var look = Input.AnalogLook;
		pointer += new Vector2( -look.yaw, look.pitch );
		pointer = pointer.ClampLength( Reach );
		Input.AnalogLook = default;

		var hovered = Hovered();
		var release = sticky ? Input.Pressed( "attack1" ) : !DrnControls.Held( key );
		var cancel = sticky && (Input.Pressed( "attack2" ) || Input.EscapePressed);
		Input.Clear( "attack1" );
		Input.Clear( "attack2" );
		if ( cancel )
		{
			if ( Input.EscapePressed ) Input.EscapePressed = false;
			CloseWheel();
			return;
		}
		if ( !release ) return;

		var list = DrnActivities.Emotes;
		if ( hovered >= 0 && hovered < list.Count ) DrnActivities.RequestEmote( list[hovered].Id );
		else if ( Posing( local ) ) DrnActivities.StopEmote();
		CloseWheel();
	}

	private int Hovered()
	{
		var count = DrnActivities.Emotes.Count;
		if ( count == 0 || pointer.Length < DeadZone ) return -1;
		var angle = MathF.Atan2( pointer.x, -pointer.y ).RadianToDegree();
		var slice = 360f / count;
		return ((int)MathF.Round( angle / slice ) % count + count) % count;
	}

	private static bool Posing( Player local ) =>
		local.IsValid() && DrnActivities.EmoteOf( local.GameObject.Id, DrnEmoteKind.Pose ) is not null;

	private void Present()
	{
		if ( !LiveScene ) return;
		if ( !Networking.IsActive && DrnActivities.Available ) DrnActivities.Reset();
		MountWheel();

		var local = Player.FindLocalPlayer();
		// Standing up: any movement or a jump ends the local pose at once, and the host is told.
		if ( Posing( local ) && !open && (Input.AnalogMove.Length > 0.1f || Input.Pressed( "jump" )) )
			DrnActivities.StopEmote();

		seen.Clear();
		foreach ( var (pawn, emote) in DrnActivities.ActiveEmotes() )
		{
			if ( Scene.Directory.FindByGuid( pawn ) is not { } go || go.Components.Get<Player>() is not { } player
				|| !player.Controller.IsValid() || player.Controller.Renderer is not { } renderer || !renderer.IsValid() ) continue;
			renderer.Animation.Parameters.TrySet( emote.Parameter, emote.Value );
			if ( emote.Parameter == "sit" ) renderer.Animation.Parameters.TrySet( "sit_offset_height", 0f );
			applied[(pawn, emote.Parameter)] = renderer;
			seen.Add( (pawn, emote.Parameter) );
		}
		// Ended emotes: put the parameter back once. Sandbox's controller and weapons set their own values again next frame.
		foreach ( var key in applied.Keys.ToArray() )
		{
			if ( seen.Contains( key ) ) continue;
			if ( applied[key] is { } renderer && renderer.IsValid() ) renderer.Animation.Parameters.TrySet( key.Parameter, 0 );
			applied.Remove( key );
		}

		ThirdPerson( local );
		if ( wheel.IsValid() )
		{
			wheel.Open = open;
			wheel.Hovered = open ? Hovered() : -1;
			wheel.Posing = Posing( local );
		}
	}

	// The local player sees their own pose from behind, then the view goes back to what it was.
	private void ThirdPerson( Player local )
	{
		var posing = Posing( local ) && local.Controller.IsValid();
		if ( posing && thirdPersonBefore is null )
		{
			thirdPersonBefore = local.Controller.ThirdPerson;
			thirdPersonPawn = local.GameObject.Id;
			local.Controller.ThirdPerson = true;
		}
		else if ( !posing && thirdPersonBefore is { } before )
		{
			if ( local.IsValid() && local.GameObject.Id == thirdPersonPawn && local.Controller.IsValid() ) local.Controller.ThirdPerson = before;
			thirdPersonBefore = null;
		}
	}

	private void MountWheel()
	{
		var canvas = Scene.Get<HudLayer>()?.Canvas;
		if ( !canvas.IsValid() ) return;
		if ( wheel.IsValid() && !wheel.IsDeleting && wheel.Parent == canvas ) return;
		wheel?.Delete( true );
		wheel = canvas.AddChild<DrnEmoteWheel>();
		try { wheel.StyleSheet.Load( WheelSheet ); }
		catch ( Exception ) { Log.Warning( "DarkRP Next emote wheel could not load its stylesheet." ); }
	}

	public override void Dispose()
	{
		wheel?.Delete( true );
		base.Dispose();
	}
}
#endif
