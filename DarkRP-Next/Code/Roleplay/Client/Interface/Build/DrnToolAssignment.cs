#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

internal sealed class DrnToolAssignment
{
    private sealed record Mode(object Target, string ClassName);
    private sealed record Review(string Key, int Slot, string Caption);
    private readonly Func<bool> owner;
    private readonly DrnLayout layout;
    private readonly Dictionary<string,Mode> modes = new(StringComparer.Ordinal);
    private Review reviewed;
    private bool checking, changing, retired;

    internal int Bar => layout.Active;
    internal string[] Names { get; }

    private DrnToolAssignment(Func<bool> current, DrnLayout state, string[] approved)
    {
        owner = current;
        layout = state;
        foreach (var name in approved)
            if (Resolve(name) is { } mode) modes.TryAdd(name,mode);
        Names = modes.Keys.ToArray();
    }

    private static Mode Resolve(string name)
    {
        if (!DrnToolPolicy.Allows(name)) return null;
        var matches = Game.TypeLibrary.GetTypes<ToolMode>()
            .Where(t => t.TargetType.Name == name).Take(2).ToArray();
        if (matches.Length != 1 || string.IsNullOrWhiteSpace(matches[0].ClassName) ||
            DrnShortcuts.Tool("t:"+name) != matches[0].ClassName) return null;
        return new Mode(matches[0].TargetType,matches[0].ClassName);
    }

    internal static DrnToolAssignment Capture(Func<bool> current)
    {
        if (current == null || !DrnLoadout.Ready) return null;
        var bag = DrnLoadout.Inventory;
        var state = DrnLoadout.Layout;
        var source = DrnLoadout.ToolNames;
        var generation = DrnLoadout.Generation;
        var local = Connection.Local;
        var manager = GameManager.Current;
        if (!bag.IsValid() || !bag.HasWeapon<Toolgun>() || state == null ||
            source is not { Length: > 0 } || local is not { IsActive: true } || manager == null) return null;
        var id = local.Id;
        var account = local.SteamId.Value;
        var scene = manager.Scene;
        var pawn = bag.Player;
        var gun = bag.GetWeapon<Toolgun>();
        var approved = source.ToArray();
        bool SameOwner() => generation == DrnLoadout.Generation && DrnLoadout.Ready &&
            ReferenceEquals(manager,GameManager.Current) && ReferenceEquals(scene,manager.Scene) &&
            ReferenceEquals(local,Connection.Local) && local.IsActive && id != Guid.Empty && id == local.Id &&
            account > 0 && account == local.SteamId.Value &&
            ReferenceEquals(bag,DrnLoadout.Inventory) && bag.IsValid() && ReferenceEquals(pawn,bag.Player) &&
            ReferenceEquals(state,DrnLoadout.Layout) && ReferenceEquals(source,DrnLoadout.ToolNames) &&
            source.SequenceEqual(approved,StringComparer.Ordinal) && bag.HasWeapon<Toolgun>() &&
            gun.IsValid() && !gun.GameObject.IsDestroyed && ReferenceEquals(gun.Inventory,bag) &&
            ReferenceEquals(gun,bag.GetWeapon<Toolgun>()) && bag.Weapons.Any(item => ReferenceEquals(item,gun));
        bool Live() => SameOwner() && current() && SameOwner();
        try
        {
            if (!Live()) return null;
            var result = new DrnToolAssignment(Live,state,approved);
            return result.Names.Length != 0 && result.Current ? result : null;
        }
        catch (Exception) { return null; }
    }

    internal bool Current
    {
        get
        {
            if (retired || checking) return false;
            checking = true;
            try
            {
                if (owner() && Names.SequenceEqual(modes.Keys,StringComparer.Ordinal)) return true;
            }
            catch (Exception) { }
            finally { checking = false; }
            retired = true;
            reviewed = null;
            return false;
        }
    }

    internal bool CanChoose(string mode)
    {
        if (!Current || mode == null || !modes.TryGetValue(mode,out var expected)) return false;
        try
        {
            var actual = Resolve(mode);
            if (actual != null && ReferenceEquals(expected.Target,actual.Target) &&
                expected.ClassName == actual.ClassName) return true;
        }
        catch (Exception) { }
        reviewed = null;
        retired = true;
        return false;
    }

    private string Position(int col) => $"B{Bar+1} · Key {(col+1)%DrnLayout.Width}";

    internal string Caption(int col) => col is >= 0 and < DrnLayout.Width && Current
        ? $"{Position(col)} · {DrnLoadout.Label(layout[layout.Start+col])}" : null;

    private Review Describe(string mode,int col)
    {
        if (col is < 0 or >= DrnLayout.Width || !CanChoose(mode)) return null;
        var slot = layout.Start+col;
        var key = "t:"+mode;
        var previous = layout[slot];
        if (previous == key) return null;
        var next = layout.Edit("assign",slot,0,key,id => id == key && CanChoose(mode));
        if (next == null || next[slot] != key) return null;

        var text = $"{Position(col)} · Assign {DrnLoadout.Label(key)}";
        text += previous == "" ? " · Empty slot" : $" · Replaces {DrnLoadout.Label(previous)} ({previous})";
        for (int i=0; i<DrnLayout.Width; i++)
        {
            var index = layout.Start+i;
            if (layout[index] != "" && next[index] == "") text += $" · Clears {Position(i)}";
        }
        return CanChoose(mode) ? new Review(key,slot,text) : null;
    }

    internal string Preview(string mode,int col)
    {
        if (changing || checking) return null;
        changing = true;
        reviewed = null;
        try
        {
            reviewed = Describe(mode,col);
            return reviewed?.Caption;
        }
        finally { changing = false; }
    }

    internal bool Assign(string mode,int col)
    {
        if (changing || checking || reviewed == null) return false;
        var proposal = reviewed;
        reviewed = null;
        changing = true;
        try
        {
            if (proposal != Describe(mode,col)) return false;
            // Dispatch is not an acknowledgement. Only the mirror publishes the result.
            return DrnLoadout.Send("assign",proposal.Slot,0,proposal.Key);
        }
        finally { changing = false; }
    }
}
#endif
