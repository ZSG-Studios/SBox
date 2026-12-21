#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

internal sealed partial class DrnHudMount
{
    // One private channel per complete, mutually exclusive source visit.
    internal sealed record EliminationRoute( Connection Viewer, Player Pawn, Panel Canvas, object Visit,
        bool Players, bool Npcs, Func<object, bool> OwnsBoth, Func<Panel, (float Top, float Bottom)> ClearBand );

    internal delegate void EliminationSink( string victimName, long victimSteamId, string attackerName,
        long attackerSteamId, string damageTags, string attackerTags, string victimTags, Texture weaponIcon );

    private EliminationRoute eliminationRoute;
    private DrnEliminations eliminationView;
    private EliminationSink eliminationSink;
    private ScreenPanel eliminationScreen;
    private DrnPlayerHud eliminationHud;
    private bool eliminationLost;

    internal static bool ExclusiveFeed( bool players, bool npcs, bool stock ) => players && npcs && !stock;

    // No default subscription. The producer must stop the old channel before changing visits.
    internal EliminationSink OpenEliminations( EliminationRoute route )
    {
        if ( route?.Visit == null || route.OwnsBoth == null || route.ClearBand == null ) return null;
        if ( eliminationRoute != null && !ReferenceEquals( eliminationRoute, route ) ) return null;
        if ( eliminationRoute == null )
        {
            eliminationRoute = route;
            eliminationScreen = panel;
            eliminationHud = view;
        }
        UpdateEliminations( route.Canvas );
        return ReferenceEquals( eliminationRoute, route ) ? eliminationSink : null;
    }

    internal void StopEliminations( EliminationSink sink )
    {
        if ( sink != null && ReferenceEquals( sink, eliminationSink ) ) ReleaseEliminations();
    }

    private bool EliminationOwner( EliminationRoute route, Panel canvas )
    {
        if ( eliminationLost || !ReferenceEquals( route, eliminationRoute ) || route == null ||
            !ReferenceEquals( route.Canvas, canvas ) || !canvas.IsValid() || canvas.IsDeleting || !canvas.IsVisible ||
            Application.IsDedicatedServer || !InSession( Scene, recipient ) || Scene.IsEditor ||
            !ReferenceEquals( route.Viewer, recipient ) || !ReferenceEquals( recipient, Connection.Local ) ||
            recipient.Id != recipientId || recipient.SteamId.Value != account ||
            !ReferenceEquals( Connection.Find( recipientId ), recipient ) ||
            !ReferenceEquals( manager, GameManager.Current ) || !CityOverlay.HasLiveRecipient( manager, recipientId ) ||
            !ReferenceEquals( eliminationScreen, panel ) || !ReferenceEquals( eliminationHud, view ) ||
            !view.IsValid() || !view.Active || !panel.IsValid() || !panel.Active ||
            !ReferenceEquals( view.GameObject, screen ) || !ReferenceEquals( panel.GameObject, screen ) || !KeepsSlot() ||
            !pawn.IsValid() || !pawn.Active || pawn.GameObject.IsDestroyed || pawn.Scene != Scene ||
            !ReferenceEquals( pawn, route.Pawn ) || !ReferenceEquals( Player.FindLocalPlayer(), pawn ) ||
            !ReferenceEquals( pawn.Network.Owner, recipient ) ||
            !GamePreferences.DrawHud || !GamePreferences.DrawKillFeed || !Hud.IsVisible( HudElement.KillFeed ) ||
            !ExclusiveFeed( route.Players, route.Npcs, Scene.Get<Sandbox.Feed>().IsValid() ) ) return false;

        var layer = Scene.Get<HudLayer>();
        if ( !layer.IsValid() || !layer.Active || !ReferenceEquals( layer.Canvas, canvas ) ) return false;
        foreach ( var child in canvas.Children )
            if ( child is DrnEliminations && !ReferenceEquals( child, eliminationView ) && child.IsValid() ) return false;
        try { return route.OwnsBoth( route.Visit ) && ReferenceEquals( route, eliminationRoute ); }
        catch { return false; }
    }

    private bool CurrentEliminations( EliminationRoute route, DrnEliminations child )
    {
        if ( !ReferenceEquals( child, eliminationView ) || !ReferenceEquals( route, eliminationRoute ) ) return false;
        if ( child.IsValid() && !child.IsDeleting && ReferenceEquals( child.Parent, route.Canvas ) &&
             EliminationOwner( route, route.Canvas ) ) return true;
        if ( ReferenceEquals( child, eliminationView ) ) eliminationLost = true;
        return false;
    }

    // Coordinator calls from the retained world-hints update and teardown.
    private void UpdateEliminations( Panel canvas )
    {
        var route = eliminationRoute;
        if ( route == null ) return;
        if ( eliminationView is not null )
        {
            if ( !ReferenceEquals( canvas, route.Canvas ) || !CurrentEliminations( route, eliminationView ) )
                ReleaseEliminations();
            return;
        }
        if ( !EliminationOwner( route, canvas ) ) { ReleaseEliminations(); return; }
        var child = canvas.AddChild<DrnEliminations>();
        eliminationView = child;
        if ( !child.IsValid() || !child.Bind( Scene, () => CurrentEliminations( route, child ),
            () => EliminationBand( route ) ) )
        {
            ReleaseEliminations();
            return;
        }
        eliminationSink = (victim, victimId, attacker, attackerId, damage, attackerTags, victimTags, icon) =>
        {
            if ( !ReferenceEquals( child, eliminationView ) || !ReferenceEquals( route, eliminationRoute ) ) return;
            if ( !CurrentEliminations( route, child ) ) { ReleaseEliminations(); return; }
            child.Present( victim, victimId, attacker, attackerId, damage, attackerTags, victimTags, icon );
        };
    }

    internal static (float Top, float Bottom) ClipEliminationBand( float height, float top, float bottom,
        float badgeBottom )
    {
        if ( !float.IsFinite( height ) || !float.IsFinite( top ) || !float.IsFinite( bottom ) ||
            !float.IsFinite( badgeBottom ) || top < 0 || badgeBottom < 0 || bottom > height ) return default;
        if ( badgeBottom > 0 ) top = MathF.Max( top, badgeBottom + 8f );
        return bottom - top >= 36f ? (top, bottom) : default;
    }

    private (float Top, float Bottom) EliminationBand( EliminationRoute route )
    {
        var canvas = route.Canvas;
        var scale = canvas.ScaleFromScreen;
        var rect = canvas.Box.Rect;
        if ( !float.IsFinite( scale ) || scale <= 0 || !float.IsFinite( rect.Top ) ) return default;
        float edge = 0;
        foreach ( var inbox in Scene.GetAllComponents<StaffInbox>() )
        {
            if ( !inbox.IsValid() || !inbox.Active ) continue;
            var root = inbox.Panel;
            if ( !root.IsValid() || root.IsDeleting ) return default;
            if ( !root.IsVisible || !root.HasChildren ) continue;
            var badge = root.Box.Rect;
            if ( !float.IsFinite( badge.Height ) || badge.Height <= 0 || !float.IsFinite( badge.Bottom ) )
                return default;
            edge = MathF.Max( edge, (badge.Bottom - rect.Top) * scale );
        }
        try
        {
            var band = route.ClearBand( canvas );
            return ClipEliminationBand( rect.Height * scale, band.Top, band.Bottom, edge );
        }
        catch { return default; }
    }

    partial void ReleaseKills();

    private void ReleaseEliminations()
    {
        ReleaseKills();
        var child = eliminationView;
        eliminationView = null;
        eliminationRoute = null;
        eliminationSink = null;
        eliminationScreen = null;
        eliminationHud = null;
        eliminationLost = false;
        if ( !child.IsValid() ) return;
        child.Retire();
        if ( !child.IsDeleting ) child.Delete( true );
    }
}
#endif