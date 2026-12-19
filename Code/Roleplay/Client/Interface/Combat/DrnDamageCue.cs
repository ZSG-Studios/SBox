using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>Presentation only. A local owner supplies already approved bearing samples.</summary>
public sealed partial class DrnDamageCue : Panel
{
    public DrnDamageCue()
    {
        Style.PointerEvents = PointerEvents.None;
        StyleSheet.Load( "/Roleplay/Client/Interface/Combat/DrnDamageCue.razor.scss" );
    }

    private readonly record struct CueLayout( int Mask, float X, float Y, float Radius );

    private static string PositionFor( CueLayout layout, int sector )
    {
        var angle = sector * (MathF.PI / 4f);
        var x = layout.X + MathF.Sin( angle ) * layout.Radius - 11f;
        var y = layout.Y - MathF.Cos( angle ) * layout.Radius - 11f;
        return FormattableString.Invariant( $"left:{x:0.###}px;top:{y:0.###}px;" );
    }

#if !SERVER
    // Life is an opaque generation supplied by the HUD owner. No gameplay object is retained.
    internal readonly record struct Ticket( Guid Life, Guid World, Guid Recipient, long Account, Guid Pawn, Guid Camera, ulong Frame );
    private readonly record struct Cue( double Start, float? Bearing );
    private readonly Cue[] cues = new Cue[16];
    private const double Lifetime = 3.0;
    private Ticket? current;
    private double started, lastTime;
    private int count;

    internal void Retire()
    {
        current = null;
        Array.Clear( cues, 0, count );
        count = 0;
    }

    private bool Eligible( out Ticket live, out float yaw )
    {
        live = default;
        yaw = 0;
        if ( !this.IsValid() || IsDeleting || !IsVisible || !Parent.IsValid() || Parent.IsDeleting ||
            !Parent.IsVisible || Application.IsDedicatedServer || !DrnFocus.Has ||
            !Networking.IsActive || Game.IsOnMenu || Game.IsMainMenuVisible ||
            !GamePreferences.DrawHud || !GamePreferences.DrawHealth || Input.Suppressed ||
            InputFocus.Current != null || InputFocus.Next != null || SpawnMenuHost.IsOpen || Inventory.IsOpen )
            return false;

        var world = Game.ActiveScene;
        var viewer = Connection.Local;
        if ( !world.IsValid() || world.IsDestroyed || world.IsEditor || viewer is not { IsActive: true } ||
            viewer.Id == Guid.Empty || !CityOverlay.HasLiveRecipient( GameManager.Current, viewer.Id ) ||
            CityOverlay.ActiveOverlay( world ) != null || CityOverlay.ReportOpen( world ) ||
            world.Get<DrnScoreboard>().IsValid() ||
            world.GetAllComponents<PrivateReplies>().Any( r => r.CoversEditor ) ||
            world.GetAllComponents<PlayerObserver>().Any( o => o.IsValid() && o.Active &&
                ReferenceEquals( o.Network.Owner, viewer ) ) ) return false;

        var layer = world.Get<HudLayer>();
        if ( !layer.IsValid() || !layer.Active || Parent is not HudCanvas canvas ||
            !ReferenceEquals( canvas.Layer, layer ) || !ReferenceEquals( layer.Canvas, canvas ) ) return false;

        var pawn = Player.FindLocalPlayer();
        var lens = world.Camera;
        if ( !pawn.IsValid() || !pawn.Active || !pawn.IsLocalPlayer || pawn.GameObject.IsDestroyed ||
            pawn.Scene != world || !(pawn.Health > 0) || !ReferenceEquals( pawn.Network.Owner, viewer ) ||
            !lens.IsValid() || !lens.Active || lens.GameObject.IsDestroyed || lens.Scene != world ||
            pawn.IsSeated || (pawn.HiddenHud & (HudElement.Vitals | HudElement.Crosshair)) != 0 ) return false;

        yaw = lens.WorldRotation.Angles().yaw;
        live = new Ticket( Guid.Empty, world.Id, viewer.Id, viewer.SteamId.Value, pawn.Id, lens.Id, Application.FrameCount );
        return true;
    }

    // The parent calls this before UI hashing and passes the returned ticket only to its local event adapter.
    internal Ticket? BeginFrame( Panel host, Guid life, Player recipient, CameraComponent camera )
    {
        var now = Time.NowDouble;
        if ( life == Guid.Empty || !ReferenceEquals( host, Parent ) || !double.IsFinite( now ) ||
            !Eligible( out var live, out _ ) || !ReferenceEquals( recipient, Player.FindLocalPlayer() ) ||
            !ReferenceEquals( camera, Game.ActiveScene.Camera ) )
        {
            Retire();
            return null;
        }

        var next = live with { Life = life };
        if ( current is not { } old || (old with { Frame = next.Frame }) != next ||
            next.Frame < old.Frame || next.Frame - old.Frame > 1 || now < lastTime )
        {
            Retire();
            started = now;
        }
        lastTime = now;
        current = next;
        Prune( now );
        return next;
    }

    private void Prune( double now )
    {
        var kept = 0;
        for ( var i = 0; i < count; i++ )
        {
            var age = now - cues[i].Start;
            if ( age >= 0 && age < Lifetime ) cues[kept++] = cues[i];
        }
        Array.Clear( cues, kept, count - kept );
        count = kept;
    }

    // World yaw in degrees, never an origin or a target. Null is an authorized nondirectional cue.
    internal void Offer( Ticket ticket, double occurred, float? worldYaw )
    {
        if ( current != ticket || ticket.Frame != Application.FrameCount || !double.IsFinite( occurred ) ) return;
        if ( !Eligible( out var live, out _ ) || (live with { Life = ticket.Life }) != ticket )
        {
            Retire();
            return;
        }
        var now = Time.NowDouble;
        if ( !double.IsFinite( now ) || now < lastTime ) { Retire(); return; }
        if ( occurred < started || occurred > now || now - occurred >= Lifetime ) return;
        Prune( now );
        float? bearing = worldYaw is float angle && float.IsFinite( angle ) ? angle % 360f : null;
        var oldest = 0;
        for ( var i = 0; i < count; i++ )
        {
            if ( cues[i].Bearing == bearing )
            {
                if ( occurred > cues[i].Start ) cues[i] = new Cue( occurred, bearing );
                return;
            }
            if ( cues[i].Start < cues[oldest].Start ) oldest = i;
        }
        if ( count == cues.Length && occurred < cues[oldest].Start ) return;
        var slot = oldest;
        if ( count < cues.Length ) slot = count++;
        cues[slot] = new Cue( occurred, bearing );
    }
#endif

    private CueLayout ReadCues()
    {
#if SERVER
        return default;
#else
        if ( current is not { } ticket ) return default;
        var now = Time.NowDouble;
        if ( !Eligible( out var live, out var yaw ) || (live with { Life = ticket.Life }) != ticket ||
            !double.IsFinite( now ) || now < lastTime )
        {
            Retire();
            return default;
        }
        Prune( now );
        if ( count == 0 ) return default;
        var width = Box.Rect.Width * ScaleFromScreen;
        var height = Box.Rect.Height * ScaleFromScreen;
        if ( !float.IsFinite( width ) || !float.IsFinite( height ) || width < 280 || height < 280 )
            return default;

        var mask = 0;
        for ( var i = 0; i < count; i++ )
        {
            var sector = 8;
            if ( cues[i].Bearing is float bearing && float.IsFinite( yaw ) )
                sector = (int)MathF.Floor( ((yaw % 360f) - bearing) / 45f + 0.5f ) & 7;
            mask |= 1 << sector;
        }
        return new CueLayout( mask, width / 2f, height / 2f, Math.Clamp( Math.Min( width, height ) * 0.18f, 80f, 144f ) );
#endif
    }

    protected override int BuildHash()
    {
        var layout = ReadCues();
        return layout.Mask == 0 ? 0 : HashCode.Combine( layout, DrnTheme.Revision );
    }
}
