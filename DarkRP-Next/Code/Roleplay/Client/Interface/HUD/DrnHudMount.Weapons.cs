#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public sealed partial class DrnPlayerHud
{
    // The DarkRP hotbar always owns weapon selection for the live local pawn: our scenes never mount the
    // stock Sandbox weapon menu, so nothing else would switch weapons. Ownership no longer depends on the
    // vitals card being drawn (the camera, hidden HUD choices, a card still waiting for its data).
    internal bool OwnsWeaponBar( Player expected, Connection client ) =>
        Panel.IsValid() && !Panel.IsDeleting && ReferenceEquals( Panel, styledRoot ) &&
        TryLocalPawn( out var live, out var owner, hotbarOnly: true ) &&
        ReferenceEquals( live, expected ) && ReferenceEquals( owner, client ) && live.Health > 0;
}

internal sealed partial class DrnHudMount
{
    private DrnWeaponBar bar;
    private Panel cardRoot;
    private ScreenPanel barScreen;
    private ulong? lastAction;
    private PlayerInventory inventory;
    private int generation=-1;
    private readonly List<BaseCombatWeapon> weaponHistory = new();
    private BaseCombatWeapon[] sources;
    private BaseCombatWeapon equipped;
    private int stamp, marked = -1, themeRevision;
    private bool swapping, pointer, awaitRelease, keyboard;
    private int cursor;
    private string locale;

    private bool CurrentInventory( out PlayerInventory current ) =>
        CurrentBag(out current) && view.OwnsWeaponBar(pawn, recipient);

    // Reading the profile does not require the vitals card to be visible.
    // The bar and gameplay inputs still require the visible card's ownership.
    private bool CurrentBag( out PlayerInventory current )
    {
        current = null;
        if ( !view.IsValid() || !view.Active || !panel.IsValid() || !panel.Active ||
             !ReferenceEquals( panel.GameObject, screen ) || !ReferenceEquals( view.GameObject, screen ) ||
             !ReferenceEquals( manager, GameManager.Current ) || !ReferenceEquals( recipient, Connection.Local ) ||
             recipient == null || recipient.Id != recipientId || recipient.SteamId.Value != account ||
             !CityOverlay.HasSession( manager, recipientId ) || !pawn.IsValid() || !pawn.Active ||
             pawn.GameObject.IsDestroyed || pawn.Scene != Scene || pawn.Health <= 0 ||
             !ReferenceEquals( Player.FindLocalPlayer(), pawn ) || !ReferenceEquals( pawn.Network.Owner, recipient ) ) return false;
        current = pawn.GetComponent<PlayerInventory>();
        return current.IsValid() && current.Active && current.Network.IsOwner &&
            ReferenceEquals( current.Network.Owner, recipient ) && ReferenceEquals( current.Player, pawn ) &&
            current.MaxSlots > 0;
    }

    // Focus gates input only. Losing focus (alt-tab, an unfocused editor) keeps the layout and the bar on
    // screen; dropping them re-read the layout on every refocus and hid the bar in editor play.
    private bool Available() => DrnFocus.Has && Shown();

    // Whether the slots are drawn at all. Shown() is whether they also take input.
    private bool Drawable() => !Game.IsMainMenuVisible && Hud.IsVisible( HudElement.Inventory );

    private bool Shown() =>
        !Game.IsMainMenuVisible && !Scene.Get<DrnScoreboard>().IsValid() && !Input.Suppressed && !Input.EscapePressed && !Input.Pressed( "Chat" ) &&
        !MenuKeyPressed() &&
        !SpawnMenuHost.IsOpen && !Inventory.IsOpen && !Input.Down( "Score" ) &&
        !Input.Down( "ToolMenu" ) && !Input.Down( "SpawnMenu" ) && !Input.Down( "InspectMenu" ) &&
        InputFocus.Current == null && InputFocus.Next == null &&
        CityOverlay.ActiveOverlay( Scene ) == null &&
        !Scene.GetAllComponents<PrivateReplies>().Any( reader => reader.HandlesInput ) &&
        Hud.IsVisible( HudElement.Inventory );

    // The frame a menu shortcut opens its screen, the bar takes no input. The keys are the player's own
    // bindings (Settings · Controls), never fixed letters.
    private static bool MenuKeyPressed() =>
        DrnControls.Pressed( DrnControl.City ) || DrnControls.Pressed( DrnControl.CityAlternate ) ||
        DrnControls.Pressed( DrnControl.Inventory ) || DrnControls.Pressed( DrnControl.ScoreboardToggle ) ||
        DrnControls.Pressed( DrnControl.PrivateReplies ) || DrnControls.Pressed( DrnControl.PrivateRepliesAlternate );

    private bool Attached() => bar.IsValid() && !bar.IsDeleting && cardRoot.IsValid() &&
        !cardRoot.IsDeleting && ReferenceEquals( panel, barScreen ) && ReferenceEquals( view.Panel, cardRoot ) &&
        bar.Parent.IsValid() && !bar.Parent.IsDeleting && ReferenceEquals( bar.Parent, cardRoot.Parent );

    private BaseCombatWeapon WeaponAt( int source )
    {
        var layout=DrnLoadout.Layout;
        return DrnShortcuts.Owned(inventory,layout[layout.Start+source]);
    }

    private bool SameItems()
    {
        if ( generation!=DrnLoadout.Generation || !ReferenceEquals( equipped, inventory.ActiveWeapon ) ) return false;
        for ( var i = 0; i < sources.Length; i++ )
            if ( !ReferenceEquals( sources[i], WeaponAt( i ) ) ) return false;
        return true;
    }

    private void DetachBar()
    {
        stamp++;
        swapping = pointer = keyboard = false;
        cursor = 0;
        marked = -1;
        ResetBarDisplay();
        var old = bar;
        bar = null;
        cardRoot = null;
        barScreen = null;
        if ( !old.IsValid() || old.IsDeleting ) return;
        old.Pick = null;
        old.SelectBar = null;
        ApplyBarLegend(old, null);
        old.Delete( true );
    }

    // A full mount release retires the owner. A temporary inventory loss
    // (including initial bag acquisition) only retires the rendered state.
    partial void ReleaseWeaponBar()
    {
        barReader.Clear();
        ReleaseBarInventory();
    }

    private void ReleaseBarInventory()
    {
        DetachBar();
        DrnLoadout.Detach(inventory);
        inventory = null;
        weaponHistory.Clear();
        sources = null;
        equipped = null;
        awaitRelease = Mouse.Active || ManageHeld();
    }

    partial void UpdateWeaponBar()
    {
        if ( !CurrentBag( out var current ) )
        {
            if ( inventory != null ) ReleaseBarInventory();
            return;
        }
        if ( !ReferenceEquals( inventory, current ) || sources==null )
        {
            ReleaseBarInventory();
            inventory = current;
            sources = new BaseCombatWeapon[DrnLayout.Width];
        }

        RememberActiveWeapon();
        DrnLoadout.Tick(current);
        if (!view.OwnsWeaponBar(pawn, recipient))
        {
            if (bar != null) DetachBar();
            awaitRelease = Mouse.Active || ManageHeld();
            return;
        }
        var parent = view.Panel.Parent;
        if ( !parent.IsValid() || parent.IsDeleting || !parent.IsVisible ||
             !TryBarBounds(BarArea(parent).Width, BarArea(parent).Height, parent.ScaleFromScreen, out var width, out _) || !Drawable() )
        {
            if ( bar != null ) DetachBar();
            awaitRelease = Mouse.Active || ManageHeld();
            return;
        }

        // The slots are part of the HUD piece: they stay drawn while something else has the keyboard, and take nothing.
        var live = Shown();
        bool fresh = !Attached();
        if ( fresh )
        {
            DetachBar();
            cardRoot = view.Panel;
            barScreen = panel;
            bar = parent.AddChild<DrnWeaponBar>();
            bar.Style.PointerEvents = PointerEvents.None;
            bar.StyleSheet.Load( "/Roleplay/Client/Interface/HUD/DrnWeaponBar.razor.scss" );
            bar.Pick = (epoch, slot) => Activate( epoch, slot, false );
            bar.SelectBar = (epoch, index) => PickBar( epoch, index );
            awaitRelease = Mouse.Active || ManageHeld();
        }
        // Preserve the existing interaction floor until transformed targets are verified.
        // Crossing it with management held must require release on the way back.
        if ( !live ) awaitRelease = true;
        else if ( width < NaturalBarWidth ) awaitRelease = Mouse.Active || ManageHeld();
        else if ( !Mouse.Active && !ManageHeld() ) awaitRelease = false;
        bar.Held = live && ManageHeld();
        var captionFrame = Application.FrameCount;
        var captionRole = GameManager.LocalJobRevision;
        var captionDevice = Input.UsingController;
        var captionBar = bar;
        var nextPointer = width >= NaturalBarWidth && Mouse.Active && !awaitRelease;
        var nextKeyboard = width >= NaturalBarWidth && !awaitRelease && KeyMode();
        var changed = !SameItems();
        var managing = nextPointer || nextKeyboard;
        if ( fresh || managing || !ReferenceEquals( equipped, inventory.ActiveWeapon ) ||
             displayedBar != DrnLoadout.Layout.Active )
            RevealBar();
        displayedBar = DrnLoadout.Layout.Active;
        UpdateBarDisplay( parent, managing );
        if ( !Attached() ) return;
        if ( fresh || changed || pointer != nextPointer || keyboard != nextKeyboard ||
             themeRevision != DrnTheme.Revision || locale != Game.Language?.SelectedCode )
        {
            if ( changed || keyboard != nextKeyboard || pointer != nextPointer )
            {
                swapping = false;
                marked = -1;
            }
            pointer = nextPointer;
            keyboard = nextKeyboard;
            PresentBar();
            OfferBarKeys(captionBar, stamp, captionFrame, captionRole, captionDevice);
            return;
        }
        OfferBarKeys(captionBar, stamp, captionFrame, captionRole, captionDevice);
        if ( !keyboard ) return;
        // The player's own manage keys (Settings · Controls; arrows by default).
        if ( DrnControls.Pressed( DrnControl.HotbarCursorLeft ) ) cursor = (cursor + sources.Length - 1) % sources.Length;
        else if ( DrnControls.Pressed( DrnControl.HotbarCursorRight ) ) cursor = (cursor + 1) % sources.Length;
        else if ( DrnControls.Pressed( DrnControl.HotbarBarUp ) )
        {
            Activate( stamp, -1, true );
            return;
        }
        else if ( DrnControls.Pressed( DrnControl.HotbarBarDown ) )
        {
            Activate( stamp, cursor, true );
            return;
        }
        else return;
        PresentBar();
    }

    internal static bool CanLabelBar(bool capturedPad, bool currentPad, bool managing, bool stock) =>
        !capturedPad && !currentPad && !managing && !stock;

    // A missing key binding says nothing about ownership. Start only with
    // unresolved occupied sources on the acknowledged bar, then rule out
    // ambiguous matches and incomplete inventory data before marking absence.
    private int ConfirmedUnavailable(DrnLayout layout)
    {
        if (sources?.Length != DrnLayout.Width || !ReferenceEquals(equipped, inventory.ActiveWeapon))
            return 0;

        int weapons = 0, tools = 0;
        var names = DrnLoadout.ToolNames;
        for (int i = 0; i < DrnLayout.Width; ++i)
        {
            var key = layout[layout.Start + i];
            if (sources[i] is not null || !DrnLayout.ReferenceValid(key)) continue;
            if (key[0] == 'w') weapons |= 1 << i;
            else if (key[0] == 't' && names is { Length: > 0 } &&
                names.Contains(key[2..], StringComparer.Ordinal)) tools |= 1 << i;
        }
        // A positive mode projection followed by loss of the gun is conclusive.
        // Missing mode data or a failed type lookup alone is not.
        if (tools != 0 && (equipped is Toolgun || inventory.GetWeapon<Toolgun>() is not null))
            tools = 0;
        if ((weapons | tools) == 0) return 0;

        bool activeSeen = equipped is null;
        foreach (var item in inventory.Weapons)
        {
            if (!item.IsValid() || item.GameObject.IsDestroyed || !ReferenceEquals(item.Inventory, inventory))
                return 0;
            if (ReferenceEquals(item, equipped)) activeSeen = true;
            if (item is Toolgun) tools = 0;
            if (weapons == 0) continue;
            var id = DrnShortcuts.Weapon(item);
            if (string.IsNullOrEmpty(id)) { weapons = 0; continue; }
            // Owned returns null for duplicates too. Any match rules out absence.
            for (int i = 0; i < DrnLayout.Width; ++i)
                if ((weapons & (1 << i)) != 0 && layout[layout.Start + i] == id)
                    weapons &= ~(1 << i);
        }
        return activeSeen ? weapons | tools : 0;
    }

    // Called only inside the admitted update, never from a panel hash or input callback.
    // Uses the shared hint helpers (ProjectHints, VerifiedDigit, AssignedShortcutMask) with the same-frame bag,
    // ownership, focus and item checks above, so it never reruns Available or a scene scan.
    private void OfferBarKeys(DrnWeaponBar child, int shown, ulong frame, object role, bool pad)
    {
        if (frame != Application.FrameCount || !ReferenceEquals(child, bar) ||
            shown != stamp || !Attached()) return;

        var stock = Scene.Get<Inventory>().IsValid();
        var layout = DrnLoadout.Layout;
        var current = child.IsVisible && child.Parent.IsVisible &&
            child.Box.Rect.Width > 0 && child.Box.Rect.Height > 0 &&
            float.IsFinite(child.Box.Rect.Width) && float.IsFinite(child.Box.Rect.Height) &&
            SameHintRole(role, GameManager.LocalJobRevision) && generation == DrnLoadout.Generation &&
            ReferenceEquals(inventory, DrnLoadout.Inventory) && DrnLoadout.Ready;
        var unavailable = current && !stock && !swapping && layout != null &&
            child.BarNumber == layout.Active + 1 && CurrentInventory(out var owner) &&
            ReferenceEquals(owner, inventory) ? ConfirmedUnavailable(layout) : 0;
        BarRoutes keys = default;
        if (CanLabelBar(pad, Input.UsingController, keyboard || pointer || swapping || awaitRelease, stock) &&
            !Mouse.Active && lastAction != frame && current &&
            !Input.Down("attack1") && !Input.Down("attack2") &&
            !Input.Down("use") && !Input.Keyboard.Down("CTRL") && !Input.Keyboard.Down("RCTRL") &&
            !Input.Keyboard.Down("SHIFT") && !Input.Keyboard.Down("RSHIFT") &&
            !DrnControls.AltHeld && !ManageHeld() &&
            !Input.Down("Forward") && !Input.Down("Backward") && !Input.Down("Left") &&
            !Input.Down("Right") && !Input.Down("Jump") && !Input.Down("Walk") && !Input.Down("Run"))
        {
            var manage = ManageKey() != null && ManageArrowsReady();
            var assigned = child.Numbers ? AssignedShortcutMask() : 0;
            var digits = 0;
            for (var i = 0; i < DrnLayout.Width; ++i)
            {
                if ((assigned & (1 << i)) == 0) continue;
                var bound = Input.Keyboard.GetBoundActions(["1234567890"[i].ToString()]);
                if (bound.Count == 1 && VerifiedDigit(i, Input.GetButtonOrigin(DrnLayout.Key(i)), bound[0].Name))
                    digits |= 1 << i;
            }
            // No Alt legends on this child. Only the instantaneous routes apply.
            keys = ProjectHints(false, true, manage, digits, assigned, 0,
                DrnLoadout.Layout.Active, inventory.ActiveWeapon is Toolgun, false, false, false).Now;
        }

        if (frame != Application.FrameCount || shown != stamp || !ReferenceEquals(child, bar) ||
            !Attached()) return;
        if (pad != Input.UsingController || !SameHintRole(role, GameManager.LocalJobRevision) ||
            generation != DrnLoadout.Generation || !ReferenceEquals(recipient, Connection.Local) ||
            !ReferenceEquals(manager, GameManager.Current) || !ReferenceEquals(inventory, DrnLoadout.Inventory) ||
            !ReferenceEquals(layout, DrnLoadout.Layout) || !DrnLoadout.Ready)
        {
            keys = default;
            unavailable = 0;
        }
        child.OfferKeys(shown, frame, pad, keys.SlotMask, keys.HoldH, unavailable);
    }


    private static bool KeyMode() => !Mouse.Active && !Input.UsingController && ManageHeld() &&
        !Input.Keyboard.Down( "CTRL" ) && !Input.Keyboard.Down( "RCTRL" ) &&
        !Input.Keyboard.Down( "SHIFT" ) && !Input.Keyboard.Down( "RSHIFT" ) &&
        !DrnControls.AltHeld &&
        ManageKey() != null;

    internal static string BarCaption(string key, string label, Func<string,string> resolve)
    {
        if (!string.IsNullOrWhiteSpace(label))
        {
            if (label[0] != '#') return label;
            if (label.StartsWith("##", StringComparison.Ordinal)) return label[1..];

            var phrase = label[1..];
            if (!string.IsNullOrWhiteSpace(phrase))
            {
                var translated = resolve?.Invoke(phrase);
                if (!string.IsNullOrWhiteSpace(translated) && translated != phrase && translated != label)
                    return translated;
            }
        }

        if (key == "") return "Empty";
        if (!DrnLayout.ReferenceValid(key)) return "Unavailable";
        return key[0] switch
        {
            'w' => "Weapon",
            't' => "Tool",
            'i' => "Item",
            _ => "Unavailable"
        };
    }

    private void PresentBar()
    {
        generation=DrnLoadout.Generation;
        equipped = inventory.ActiveWeapon;
        locale = Game.Language?.SelectedCode;
        themeRevision = DrnTheme.Revision;
        var tiles = new DrnWeaponBar.Tile[sources.Length];
        for ( int i = 0; i < sources.Length; i++ )
        {
            var source=i;
            var item = sources[source] = WeaponAt( source );
            var key=DrnLoadout.Layout[DrnLoadout.Layout.Start+i];
            // Label already translates a weapon title. Keep the original phrase key
            // on the resolved source so a missing translation can be recognized.
            var label = item.IsValid() ? item.DisplayName : DrnLoadout.Label(key);
            var name = BarCaption(key, label, static phrase => Game.Language?.GetPhrase(phrase));
            tiles[i] = new( i, name, item?.DisplayIcon, item != null && ReferenceEquals( item, equipped ), key=="" );
        }
        bar.BarNumber=DrnLoadout.Layout.Active+1;
        bar.Present( tiles, DrnTheme.Current, ++stamp, pointer, swapping, marked, keyboard ? cursor : -1 );
    }

    private void Activate( int displayed, int index, bool fromKeys )
    {
        if ( displayed != stamp || lastAction == Application.FrameCount || awaitRelease || (fromKeys ? !keyboard || !KeyMode() : !pointer || !Mouse.Active) ||
             !CurrentInventory( out var current ) || !ReferenceEquals( current, inventory ) ||
             !Attached() || !bar.IsVisible || bar.Box.Rect.Width <= 0 || bar.Box.Rect.Height <= 0 ||
             !TryBarBounds(BarArea(bar.Parent).Width, BarArea(bar.Parent).Height,
                 bar.Parent.ScaleFromScreen, out var width, out _) || width < NaturalBarWidth ||
             !Available() || !SameItems() ) return;
        lastAction = Application.FrameCount;
        if ( index == -1 )
        {
            swapping = !swapping;
            marked = -1;
        }
        else if ( index<0 || index>=DrnLayout.Width || !DrnLoadout.Ready ) return;
        else if ( !swapping )
        {
            Choose(index);
            return;
        }
        else if ( marked < 0 ) { if(DrnLoadout.Layout[DrnLoadout.Layout.Start+index]!="")marked=index; }
        else
        {
            var start=DrnLoadout.Layout.Start;
            if(marked!=index && !DrnLoadout.Send("swap",start+marked,start+index))return;
            marked = -1;
            swapping = false;
        }
        PresentBar();
    }

    // Pointer fallback for Alt+1–3. Same guards as a slot click; a bar switch never equips.
    private void PickBar( int displayed, int index )
    {
        if ( displayed != stamp || lastAction == Application.FrameCount || awaitRelease || swapping ||
             !pointer || !Mouse.Active || index < 0 || index >= DrnLayout.Bars || !DrnLoadout.Ready ||
             !CurrentInventory( out var current ) || !ReferenceEquals( current, inventory ) ||
             !Attached() || !bar.IsVisible || !Available() || !SameItems() ||
             DrnLoadout.Layout.Active == index ) return;
        lastAction = Application.FrameCount;
        RevealBar();
        DrnLoadout.Send( "select", index );
    }

    private bool CanChoose() => CurrentInventory(out var owner) && ReferenceEquals(owner,inventory) &&
        Available() && DrnLoadout.Ready && !Scene.Get<Inventory>().IsValid() &&
        !Input.Down("attack1") && !Input.Down("attack2") && !Input.Down("use");

    // Track actual equips, including changes while the bar is hidden. A dropped weapon
    // loses its place even if the same object is later picked up again.
    private void RememberActiveWeapon()
    {
        var active = inventory.ActiveWeapon;
        for ( int i = weaponHistory.Count - 1; i >= 0; i-- )
        {
            var weapon = weaponHistory[i];
            if ( !weapon.IsValid() || !ReferenceEquals( weapon.Inventory, inventory ) ||
                 (i != weaponHistory.Count - 1 && ReferenceEquals( weapon, active )) )
                weaponHistory.RemoveAt( i );
        }
        if ( active.IsValid() && ReferenceEquals( active.Inventory, inventory ) &&
             (weaponHistory.Count == 0 || !ReferenceEquals( weaponHistory[^1], active )) )
            weaponHistory.Add( active );
    }

    private bool OwnsWeapon( BaseCombatWeapon weapon ) =>
        weapon.IsValid() && ReferenceEquals( weapon.Inventory, inventory ) &&
        inventory.Weapons.Any( item => ReferenceEquals( item, weapon ) );

    private bool TryRequestWeapon( BaseCombatWeapon weapon )
    {
        if ( !CanChoose() || !OwnsWeapon( weapon ) || ReferenceEquals( weapon, inventory.ActiveWeapon ) ) return false;
        // True means a request was issued. The inventory owns the veto and may defer the switch.
        inventory.SwitchWeapon( weapon );
        return true;
    }

    private void SelectPreviousWeapon()
    {
        for ( int i = weaponHistory.Count - 1; i >= 0; i-- )
        {
            if ( ReferenceEquals( weaponHistory[i], equipped ) ) continue;
            if ( TryRequestWeapon( weaponHistory[i] ) ) return;
            if ( !CanChoose() || !SameItems() ) return;
        }
    }
    private void Choose(int column)
    {
        if(!CanChoose() || column<0 || column>=DrnLayout.Width)return;
        var state=DrnLoadout.Layout;
        var slot=state.Start+column;
        var key=state[slot];
        if(key=="")return;
        if ( key.StartsWith( "w:", StringComparison.Ordinal ) ) TryRequestWeapon( WeaponAt( column ) );
        else if ( key.StartsWith( "t:", StringComparison.Ordinal ) || key.StartsWith( "g:", StringComparison.Ordinal ) ||
                  key.StartsWith( "i:", StringComparison.Ordinal ) )
            DrnLoadout.Send( "use", slot, 0, key );
    }
    // Player controls (Settings · DrnControls) own the bar chords and the manage key.
    // A control that is off, conflicting or unavailable has no key here.
    internal static DrnControl BarControl(int bar) => DrnControl.HotbarSelect1 + bar;

    private static string ManageKey()
    {
        if (DrnControls.State(DrnControl.HotbarManage) != DrnControlState.Ready) return null;
        var chord = DrnControls.Binding(DrnControl.HotbarManage);
        // Management is hold-to-use with Alt released, so an Alt chord cannot serve.
        return chord.IsOff || chord.Alt ? null : chord.Key;
    }

    private static bool ManageHeld() => ManageKey() is { } key && Input.Keyboard.Down(key);

    private void ReadShortcut()
    {
        if(inventory==null || keyboard || pointer || swapping || Mouse.Active || lastAction==Application.FrameCount ||
           !CanChoose() || !SameItems() || Input.Keyboard.Down("CTRL") || Input.Keyboard.Down("RCTRL") ||
           Input.Keyboard.Down("SHIFT") || Input.Keyboard.Down("RSHIFT"))return;
        bool alt=DrnControls.AltHeld;
        // An active tool owns Alt (construction Snap). The clickable bar markers still work.
        if(alt && (inventory.ActiveWeapon is Toolgun || Input.Down("ToolMenu")))return;
        for(int b=0;b<DrnLayout.Bars;b++)
        {
            if(!DrnControls.Pressed(BarControl(b)))continue;
            RevealBar();
            // Switching bars never equips, uses or fires anything.
            if(DrnLoadout.Layout.Active!=b)DrnLoadout.Send("select",b);
            return;
        }
        // With Alt held a digit is never a slot: Alt+1 must not use slot 1.
        if(alt)return;
        for(int i=0;i<DrnLayout.Width;i++)
        {
            if(!Input.Pressed(DrnLayout.Key(i)))continue;
            RevealBar();
            Choose(i);return;
        }
        if(Input.Pressed("invprev")) { RevealBar(); SelectPreviousWeapon();return; }
        int direction=Input.Pressed("SlotNext")?1:Input.Pressed("SlotPrev")?-1:0;
        if(direction==0)return;
        RevealBar();
        // SameItems verified this exact bar and active weapon. A prior shortcut
        // may now contain a tool, food or a different weapon after an edit.
        int next = WheelTarget( sources, equipped, direction );
        if ( next >= 0 ) Choose( next );
    }

    internal static int WheelTarget( BaseCombatWeapon[] slots, BaseCombatWeapon active, int direction )
    {
        if ( direction != 1 && direction != -1 ) return -1;
        int start = direction > 0 ? -1 : 0;
        if ( active.IsValid() )
        {
            for ( int i = 0; i < slots.Length; i++ )
                if ( ReferenceEquals( slots[i], active ) ) { start = i; break; }
        }
        for ( int step = 1; step <= slots.Length; step++ )
        {
            int index = (start + direction * step + slots.Length) % slots.Length;
            if ( slots[index].IsValid() && !ReferenceEquals( slots[index], active ) ) return index;
        }
        return -1;
    }
}
#endif
