using System.Reflection;
using DarkRPNext.Client;

namespace DarkRPNext.Client
{
    // The shared fixture logger only exposes Info. Keep all existing clients on its one message list.
    internal static class Log
    {
        internal static List<string> Messages => global::Log.Messages;
        internal static void Info(string text) => global::Log.Info(text);
        internal static void Warning(string text) => global::Log.Info(text);
    }

    public sealed partial class DrnPreferences
    {
        // Use Panel.IsVisible so a hidden or deleting ancestor also vetoes preference edits.
        internal void EditAccent(string accent) => Edit(generation, 4, accent);
        internal string AccentDraft => fields[4];
        internal Action CaptureAccentEdit(string value)
        {
            var epoch = generation;
            return () => Edit(epoch, 4, value);
        }
        internal void RenderAccent(Sandbox.UI.TextEntry entry)
        {
            hexEntries[4] = entry;
            OnAfterTreeRender(false);
        }
    }

    internal sealed class PaletteStore
    {
        private readonly Dictionary<string, bool> onboarding = new();
        private readonly Dictionary<string, string> changes = new();
        private static bool ChangesKey(string key) =>
            Connection.Local is { } owner && key == $"drn.ui.changes.v1.{owner.SteamId}";
        private static string OnboardingKey(string key)
        {
            if (Connection.Local is not { } owner || owner.SteamId.Value <= 0 ||
                key != $"drn.firststeps.v3.{owner.SteamId.Value}")
                throw new InvalidOperationException("Unexpected onboarding account");
            return key;
        }
        internal bool Get(string key, bool fallback) => onboarding.GetValueOrDefault(OnboardingKey(key), fallback);
        internal void Set(string key, bool value) => onboarding[OnboardingKey(key)] = value;

        internal string Saved;
        internal readonly List<string> Writes = [];
        internal Func<string,string> NextRead;

        internal int Reads { get; private set; }

        internal string Get(string key, string fallback)
        {
            if (ChangesKey(key)) return changes.GetValueOrDefault(key, fallback);
            if (key != "drn.ui.v1" || fallback != string.Empty)
                throw new InvalidOperationException("Unexpected DarkRP Next cookie lookup");
            Reads++;
            var read = NextRead;
            NextRead = null;
            var value = Saved ?? fallback;
            return read == null ? value : read(value);
        }

        internal void Set(string key, string text)
        {
            if (ChangesKey(key)) { changes[key] = text; return; }
            if (key != "drn.ui.v1") throw new InvalidOperationException("Unexpected DarkRP Next cookie key");
            Writes.Add(text);
            Saved = text;
        }
    }
}

internal static class DrnPaletteChecks
{
    internal static void Evict()
    {
        // Evict only the lazy cache so Current must use the linked client's real load path.
        var cache = typeof(DrnTheme).GetField("current", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new MissingFieldException("DrnTheme.current");
        cache.SetValue(null, null);
    }

    internal static void Run(Action<bool,string> check)
    {
        var store = Game.Cookies;
        var start = DrnTheme.Revision;
        var original = DrnTheme.Default;
        var custom = original with { Accent = "#71cAFF" };
        var encoded = string.Join("|", custom.Background, custom.Panel, custom.Raised, custom.Text,
            custom.Accent, custom.Success, custom.Warning, custom.Danger);
        var lowText = custom with { Text = custom.Panel };
        var lowIndicator = custom with { Danger = custom.Background };
        var malformed = custom with { Accent = "#71gAFF" };
        var initialReads = store.Reads;
        Evict();
        check(DrnTheme.Current == original && store.Reads == initialReads + 1 && store.Saved == null && store.Writes.Count == 0 && DrnTheme.Revision == start,
            "missing cookie loads the default with an empty fallback and no write");
        foreach (var bad in new[] { encoded[..^1], encoded + "|", encoded.Replace('|', ','),
            encoded.Replace(custom.Accent, malformed.Accent), encoded.Replace(custom.Text, lowText.Text),
            encoded.Replace(custom.Danger, lowIndicator.Danger) })
        {
            store.Saved = bad;
            Evict();
            check(DrnTheme.Current == original && store.Saved == bad && store.Writes.Count == 0
                && DrnTheme.Revision == start, "invalid saved fields or contrast fall back without rewriting");
        }

        check(DrnTheme.TryApply(custom) && store.Writes.Single() == encoded && store.Saved == encoded
            && DrnTheme.Current == custom && DrnTheme.Revision == start + 1,
            "verified eight-field save publishes the exact palette once");
        Evict();
        var loaded = DrnTheme.Current;
        check(loaded == custom && !ReferenceEquals(loaded, custom) && DrnTheme.Revision == start + 1,
            "a fresh preference read preserves channel order and case without publishing another revision");
        foreach (var invalid in new DrnTheme.Palette[] { null, malformed, lowText, lowIndicator })
            check(!DrnTheme.TryApply(invalid) && ReferenceEquals(DrnTheme.Current, loaded)
                && store.Writes.Count == 1 && store.Saved == encoded && DrnTheme.Revision == start + 1,
                "invalid edits never write or replace the active palette");

        // Start cold. A truncated write must restore the saved custom palette, not the default.
        Evict();
        store.Writes.Clear();
        store.NextRead = saved =>
        {
            store.NextRead = written => store.Saved = written[..^1];
            return saved;
        };
        check(!DrnTheme.TryApply(original) && store.Writes.SequenceEqual([string.Join("|", original.Values), encoded])
            && store.Saved == encoded && DrnTheme.Current == custom && DrnTheme.Revision == start + 1,
            "failed readback rolls back to the lazily loaded palette without a revision");
        Evict();
        check(DrnTheme.Current == custom, "rollback survives cache eviction");

        store.Writes.Clear();
        var warnings = global::Log.Messages.Count;
        store.NextRead = _ => throw new IOException("simulated preference readback failure");
        check(!DrnTheme.TryApply(original) && store.Writes.SequenceEqual([string.Join("|", original.Values), encoded])
            && store.Saved == encoded && DrnTheme.Current == custom && DrnTheme.Revision == start + 1
            && global::Log.Messages.Skip(warnings).Single() == "Could not verify local DarkRP Next preferences.",
            "readback exception restores the previous value and reports one generic warning");
        check(DrnTheme.TryApply(original) && DrnTheme.Revision == start + 2 && DrnTheme.Current == original,
            "a verified retry advances revision once after both failures");
    }
}
