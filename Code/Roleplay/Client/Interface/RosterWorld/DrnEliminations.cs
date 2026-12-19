#if !SERVER
using System;
using System.Collections.Generic;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>Passive, single-visit view. The HUD owner supplies a clear vertical band in parent UI units.</summary>
public sealed class DrnEliminations : Panel
{
    private const int Limit = 5;
    private const float RowHeight = 36f, Gap = 4f;
    private const double Lifetime = 7;
    private readonly List<Item> items = new();
    private Scene sourceScene;
    private Panel sourceRoot;
    private Connection viewer;
    private Guid viewerId;
    private long viewerAccount;
    private Func<bool> ownsVisit;
    private Func<(float Top, float Bottom)> clearance;
    private bool retired;

    private sealed record Actor( string Name, bool Npc )
    {
        internal string Caption( bool french )
        {
            if ( Name == null ) return Npc ? (french ? "PNJ inconnu" : "Unknown NPC")
                : (french ? "Joueur inconnu" : "Unknown player");
            return Npc ? (french ? "PNJ · " : "NPC · ") + Name : Name;
        }
    }

    private sealed record Item( double Deadline, Actor Attacker, Actor Victim, string Cause,
        bool Headshot, bool Explosion, bool Mine, Texture Icon )
    {
        internal Panel Row;
        internal int Revision;
        internal bool French;
        internal bool HasIcon;
    }

    public bool Bind( Scene scene, Func<bool> currentVisit, Func<(float Top, float Bottom)> safeBand )
    {
        if ( retired || ownsVisit != null || Application.IsDedicatedServer || IsDeleting ||
            !Parent.IsValid() || Parent.IsDeleting || currentVisit == null || safeBand == null ||
            Connection.Local is not { IsActive: true } local ) return false;
        sourceRoot = Parent;
        sourceScene = scene;
        viewer = local;
        viewerId = local.Id;
        viewerAccount = local.SteamId.Value;
        ownsVisit = currentVisit;
        clearance = safeBand;
        Style.PointerEvents = PointerEvents.None;
        if ( !Current() ) { Retire(); return false; }
        StyleSheet.Load( "/Roleplay/Client/Interface/RosterWorld/DrnEliminations.scss" );
        return true;
    }

    private bool Current() => !retired && !IsDeleting && !Application.IsDedicatedServer &&
        sourceRoot.IsValid() && !sourceRoot.IsDeleting && ReferenceEquals( sourceRoot, Parent ) &&
        sourceScene.IsValid() && !sourceScene.IsDestroyed && sourceScene == Game.ActiveScene &&
        viewer is { IsActive: true } && ReferenceEquals( viewer, Connection.Local ) &&
        viewer.Id == viewerId && viewer.SteamId.Value == viewerAccount &&
        ReferenceEquals( viewer, Connection.Find( viewerId ) ) && ownsVisit?.Invoke() == true;

    private static bool VisibleNow() => GamePreferences.DrawHud && GamePreferences.DrawKillFeed &&
        Hud.IsVisible( HudElement.KillFeed );

    // The host sends the character name when one is set (Server 9ad300d); keep it. Only an empty name falls back to the
    // live Steam name. Names are event snapshots: never re-resolved on later joins.
    private static Actor Resolve( string supplied, long account, bool npc )
    {
        if ( !npc && account > 0 && string.IsNullOrWhiteSpace( supplied ) )
        {
            Connection match = null;
            foreach ( var person in Connection.All )
            {
                if ( !person.IsActive || person.SteamId.Value != account ||
                    !ReferenceEquals( Connection.Find( person.Id ), person ) ) continue;
                if ( match != null ) { match = null; break; }
                match = person;
            }
            if ( !string.IsNullOrWhiteSpace( match?.DisplayName ) ) supplied = match.DisplayName;
        }
        return new Actor( string.IsNullOrWhiteSpace( supplied ) ? null : supplied.Trim(), npc );
    }

    // The host names an NPC only by its display name, so match it against the business NPCs in this scene:
    // DrnBusinessNpc, NPC posts and the fixture-tagged clerks Stores, Medical and Services place.
    private bool BusinessNpc( string name )
    {
        if ( string.IsNullOrWhiteSpace( name ) || !sourceScene.IsValid() ) return false;
        name = name.Trim();
        foreach ( var other in sourceScene.GetAllComponents<Sandbox.Npcs.BaseNpc>() )
        {
            if ( !other.IsValid() || !string.Equals( other.DisplayName?.Trim(), name, StringComparison.OrdinalIgnoreCase ) ) continue;
            var go = other.GameObject;
            if ( other is DrnBusinessNpc || go.Components.Get<DrnNpcPost>( FindMode.EverythingInSelfAndAncestors ) is not null ||
                go.Tags.Has( "drn_fixture" ) || go.Tags.Has( "drn_npc_post" ) || go.Tags.Has( "drn_service" ) ) return true;
        }
        return false;
    }

    // Presentation only. No event subscription or network endpoint.
    public void Present( string victimName, long victimSteamId, string attackerName, long attackerSteamId,
        string damageTags, string attackerTags, string victimTags, Texture weaponIcon )
    {
        if ( !Current() ) { Retire(); return; }
        if ( !VisibleNow() ) { ClearItems(); return; }

        damageTags ??= "";
        var suicide = damageTags.Contains( "suicide" );
        var npc = attackerTags?.Contains( "npc" ) == true;
        var attacker = suicide || (!npc && attackerSteamId <= 0 && string.IsNullOrWhiteSpace( attackerName ))
            ? null : Resolve( attackerName, attackerSteamId, npc );
        var victimNpc = victimTags?.Contains( "npc" ) == true;
        // Business NPCs (clerks, doctors, tellers, greeters…) are city fixtures, never part of the feed.
        if ( (npc && BusinessNpc( attackerName )) || (victimNpc && BusinessNpc( victimName )) ) return;
        var victim = Resolve( victimName, victimSteamId, victimNpc );
        var cause = suicide ? "self" : damageTags.Contains( DamageTags.Fall ) ? "fall"
            : damageTags.Contains( DamageTags.Crush ) ? "crush" : attacker == null ? "death" : "kill";

        if ( items.Count >= Limit ) RemoveFirst();
        items.Add( new Item( RealTime.NowDouble + Lifetime, attacker, victim, cause,
            damageTags.Contains( DamageTags.Headshot ), damageTags.Contains( DamageTags.Explosion ),
            attacker != null && !npc && attackerSteamId > 0 && attackerSteamId == viewerAccount, weaponIcon ) );
        RefreshRows();
    }

    public override void Tick()
    {
        base.Tick();
        if ( !retired && ownsVisit != null ) RefreshRows();
    }

    private void RefreshRows()
    {
        if ( !Current() ) { Retire(); return; }
        if ( !VisibleNow() ) { ClearItems(); return; }
        while ( items.Count > 0 && items[0].Deadline <= RealTime.NowDouble ) RemoveFirst();
        if ( items.Count == 0 ) return;

        var (top, bottom) = clearance();
        if ( !Current() ) { Retire(); return; }
        float scale = ScaleFromScreen;
        float width = sourceRoot.Box.Rect.Width * scale;
        float height = sourceRoot.Box.Rect.Height * scale;
        bool usable = float.IsFinite( width ) && float.IsFinite( height ) && width >= 400 &&
            float.IsFinite( top ) && float.IsFinite( bottom ) && top >= 0 && bottom <= height && top < bottom;
        if ( usable )
        {
            Style.Top = Length.Pixels( top );
            Style.Right = Length.Pixels( 10 );
            Style.Width = Length.Pixels( MathF.Min( width - 20, 560 ) );
        }

        var french = Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;
        for ( int i = 0; i < items.Count; ++i )
        {
            var item = items[i];
            int depth = items.Count - i;
            bool fits = usable && depth * (RowHeight + Gap) - Gap <= bottom - top;
            bool icon = item.Icon.IsValid() && item.Icon.Width > 0 && item.Icon.Height > 0;
            if ( !item.Row.IsValid() ) item.Row = Passive( AddChild<Panel>( "elimination" ) );
            item.Row.Style.Display = fits ? DisplayMode.Flex : DisplayMode.None;
            if ( !fits ) continue;
            if ( item.Row.HasChildren && item.Revision == DrnTheme.Revision &&
                item.French == french && item.HasIcon == icon ) continue;
            DrawItem( item, french, icon );
        }
    }

    private static T Passive<T>( T child ) where T : Panel
    {
        child.Style.PointerEvents = PointerEvents.None;
        return child;
    }

    private static void Caption( Panel row, string css, string text, string ink )
    {
        var label = Passive( row.AddChild<Label>( css ) );
        label.Tokenize = false;
        label.Text = text;
        label.Style.Set( $"color: {ink}; pointer-events: none;" );
    }

    private static void DrawItem( Item item, bool french, bool hasIcon )
    {
        item.French = french;
        item.Revision = DrnTheme.Revision;
        item.HasIcon = hasIcon;
        var colors = DrnTheme.Current;
        var row = item.Row;
        row.DeleteChildren( true );
        row.Style.Set( $"background-color: {colors.Panel}; border-left-color: {(item.Mine ? colors.Accent : colors.Raised)}; pointer-events: none;" );
        if ( item.Attacker != null ) Caption( row, "actor", item.Attacker.Caption( french ), colors.Text );
        if ( hasIcon )
            Passive( row.AddChild<Panel>( "weapon" ) ).Style.SetBackgroundImage( item.Icon );
        var action = item.Cause switch
        {
            "self" => french ? "Suicide" : "Self-inflicted",
            "fall" => french ? "Chute" : "Fall",
            "crush" => french ? "Écrasement" : "Crush",
            "death" => french ? "Décès" : "Died",
            _ => "→"
        };
        if ( item.Headshot ) action += french ? " · Tête" : " · Headshot";
        if ( item.Explosion ) action += " · Explosion";
        Caption( row, "cause", action, colors.Text );
        Caption( row, "actor", item.Victim.Caption( french ), colors.Text );
    }

    private void RemoveFirst()
    {
        if ( items[0].Row.IsValid() ) items[0].Row.Delete( true );
        items.RemoveAt( 0 );
    }

    private void ClearItems()
    {
        while ( items.Count > 0 ) RemoveFirst();
    }

    public void Retire()
    {
        if ( retired ) return;
        retired = true;
        clearance = null;
        ownsVisit = null;
        viewer = null;
        sourceScene = null;
        sourceRoot = null;
        ClearItems();
    }

    public override void OnDeleted()
    {
        Retire();
        base.OnDeleted();
    }
}
#endif
