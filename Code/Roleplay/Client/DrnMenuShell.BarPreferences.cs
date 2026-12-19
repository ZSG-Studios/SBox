using System;
using Sandbox;
using Sandbox.UI;
using Binding = DarkRPNext.Client.DrnPreferences.HotbarBinding;

namespace DarkRPNext.Client;

public partial class DrnMenuShell
{
#if !SERVER
    private sealed record BarReader(Func<Scene,GameManager,Connection,long,Binding> Read);
    private BarReader barPreferencesReader;

    // Install the common HUD owner's CurrentBarBinding method group once per attachment.
    internal Action BindBarPreferences(Func<Scene,GameManager,Connection,long,Binding> read)
    {
        if (read == null) throw new ArgumentNullException(nameof(read));
        var mine = new BarReader(read);
        barPreferencesReader = mine;
        RefreshBarPreferences();
        return () =>
        {
            if (!ReferenceEquals(mine,barPreferencesReader)) return;
            barPreferencesReader = null;
            RefreshBarPreferences();
        };
    }

    // The HUD owner calls this after admission, replacement or loss even without a Home redraw.
    internal void RefreshBarPreferences()
    {
        var shown = editingColors;
        var editor = shown?.Editor;
        if (!editor.IsValid() || editor.IsDeleting) return;
        var reader = barPreferencesReader;
        var home = visit;
        var next = BarPreferencesFor(home,shown);
        if (!ReferenceEquals(reader,barPreferencesReader) || !ReferenceEquals(home,visit) ||
            !ReferenceEquals(shown,editingColors) || !ReferenceEquals(editor,shown.Editor) ||
            !editor.IsValid() || editor.IsDeleting) return;
        if (!ReferenceEquals(editor.Hotbar,next)) editor.Hotbar = next;
    }
#endif

    private Binding BarPreferencesFor(TopicVisit home, ColorSession shown)
    {
#if !SERVER
        var reader = barPreferencesReader;
        if (reader == null || home?.WorkspaceAudience is not { } actor || shown == null) return null;
        var world = Scene;
        var manager = home.Manager;
        var local = actor.Local;
        if (local is not { IsActive: true }) return null;
        var account = local.SteamId.Value;

        bool Current() => ReferenceEquals(reader,barPreferencesReader) && ReferenceEquals(home,visit) &&
            ReferenceEquals(shown,editingColors) && atHome &&
            workspaceVisit == null && buildHelp == null && EnglishNavigation(Game.Language?.SelectedCode) &&
            world.IsValid() && !world.IsDestroyed && !world.IsLoading && ReferenceEquals(world,Scene) &&
            ReferenceEquals(world,Game.ActiveScene) && manager != null && ReferenceEquals(manager.Scene,world) &&
            ReferenceEquals(manager,GameManager.Current) && ReferenceEquals(manager,actor.Owner) &&
            ReferenceEquals(actor,home.WorkspaceAudience) && actor.Id != Guid.Empty &&
            ReferenceEquals(local,Connection.Local) && local.Id == actor.Id && account > 0 &&
            local.SteamId.Value == account && actor.IsCurrent && home.IsCurrent(world) &&
            ReferenceEquals(ActiveOverlay(world),this);

        try
        {
            if (!Current()) return null;
            var binding = reader.Read(world,manager,local,account);
            return binding?.Read != null && binding.Publish != null && Current() ? binding : null;
        }
        catch (Exception) { return null; }
#else
        return null;
#endif
    }
}
