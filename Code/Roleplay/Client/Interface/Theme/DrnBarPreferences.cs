#if !SERVER
using System;
using System.Linq;
using Bar = DarkRPNext.Client.DrnBarOptions;

namespace DarkRPNext.Client;

// Per admitted owner session. No backend, HUD registration or loadout access.
internal sealed class DrnBarPreferences : IDisposable
{
    internal sealed record Entry(long Revision, string Payload);
    internal interface IStore
    {
        // Null entry means unavailable. A null payload means confirmed absence.
        Entry Read(string key);
        // Compare the entire entry and check owns immediately before atomic replacement.
        // On success advance Revision strictly, including after deletion and recreation.
        bool TryReplace(string key, Entry expected, string payload, Func<bool> owns);
    }

    internal sealed record Support(Bar.Values Defaults, bool SelectionOnly = false, bool Compact = false,
        bool Numbers = false, bool Indicator = false, bool Small = false, bool Large = false);

    private readonly IStore store;
    private readonly string key;
    private readonly Support support;
    private readonly object identity = new();
    private readonly long account;
    private readonly object session;
    private Func<long,object,bool> current;
    private Bar.Snapshot published;
    private Entry observed;
    private bool reading, applying, disposed;

    internal DrnBarPreferences(long account, object session, Func<long,object,bool> current,
        Support support, IStore store)
    {
        this.account = account;
        this.session = session;
        this.current = current;
        this.support = support;
        this.store = store;
        key = FormattableString.Invariant($"drn.ui.hotbar.v1.{account}");
        if (account <= 0 || session == null || current == null || support == null ||
            store == null || !Supported(support.Defaults)) Dispose();
    }

    private bool Supported(Bar.Values value) => value != null && support.Defaults != null &&
        (value.Mode == "Always" || (support.SelectionOnly && value.Mode == "On selection") ||
         (support.Compact && value.Mode == "Compact")) &&
        (value.Percent == 100 || (support.Small && value.Percent == 80) ||
         (support.Large && value.Percent == 150)) &&
        (support.Numbers || value.Numbers == support.Defaults.Numbers) &&
        (support.Indicator || value.Indicator == support.Defaults.Indicator);

    // Five ASCII characters. Only approved display axes can enter this record.
    private static string Encode(Bar.Values value)
    {
        var mode = value.Mode switch { "Always" => 'A', "On selection" => 'S', "Compact" => 'C',
            _ => throw new ArgumentOutOfRangeException(nameof(value)) };
        var size = value.Percent switch { 80 => 'S', 100 => 'M', 150 => 'L',
            _ => throw new ArgumentOutOfRangeException(nameof(value)) };
        return $"1{mode}{(value.Numbers ? '1' : '0')}{(value.Indicator ? '1' : '0')}{size}";
    }

    private Bar.Values Decode(string text)
    {
        if (text == null) return support.Defaults;
        if (text.Length != 5 || text[0] != '1' || text[2] is not ('0' or '1') ||
            text[3] is not ('0' or '1')) return null;
        var mode = text[1] switch { 'A' => "Always", 'S' => "On selection", 'C' => "Compact", _ => null };
        var size = text[4] switch { 'S' => 80, 'M' => 100, 'L' => 150, _ => 0 };
        var value = new Bar.Values(mode,text[2] == '1',text[3] == '1',size);
        return Supported(value) ? value : null;
    }

    private bool Owns()
    {
        if (disposed) return false;
        try { if (current(account,session) && !disposed) return true; }
        catch (Exception) { }
        Dispose();
        return false;
    }

    internal Bar.Snapshot Read()
    {
        if (disposed || reading) return null;
        reading = true;
        try
        {
            if (!Owns()) return null;
            var row = store.Read(key);
            if (!Owns()) return null;
            if (row == null || row.Revision < 0) return published = null;
            if (observed != null && (row.Revision < observed.Revision ||
                (row.Revision == observed.Revision && row != observed)))
            {
                Dispose();
                return null;
            }
            if (row == observed && published != null) return published;
            published = null;
            if (row.Payload is { Length: > 5 }) { Dispose(); return null; }
            observed = row;
            var value = Decode(row.Payload);
            if (value == null) return null;
            var modes = new[] { "Always", "On selection", "Compact" }
                .Where(mode => Supported(value with { Mode = mode })).ToArray();
            var scales = new[] { 80,100,150 }
                .Where(percent => Supported(value with { Percent = percent })).ToArray();
            return published = new Bar.Snapshot(identity,row.Revision,value,support.Defaults,
                Array.AsReadOnly(modes),Array.AsReadOnly(scales),support.Numbers,support.Indicator);
        }
        catch (Exception) { return published = null; }
        finally { reading = false; }
    }

    private bool Commit(Bar.Snapshot expected, Bar.Values next)
    {
        if (expected == null || !ReferenceEquals(expected,published) || !Supported(next) ||
            expected.Saved == next || expected.Revision == long.MaxValue ||
            !ReferenceEquals(expected,Read())) return false;
        var prior = observed;
        var encoded = Encode(next);
        var open = true;
        bool StillCurrent() => open && Owns() && ReferenceEquals(expected,published);
        try
        {
            if (!store.TryReplace(key,prior,encoded,StillCurrent)) return false;
        }
        finally { open = false; }
        var verified = Read();
        return verified != null && ReferenceEquals(verified.Identity,expected.Identity) &&
            verified.Revision > expected.Revision && verified.Saved == next && observed.Payload == encoded;
    }

    // Method group for DrnPreferences.HotbarBinding.Publish. Reply once, synchronously.
    internal void Publish(Bar.Snapshot expected, Bar.Values proposed, Action<bool> reply)
    {
        if (reply == null) return;
        if (disposed || applying || reading) { reply(false); return; }
        applying = true;
        try
        {
            bool accepted;
            try { accepted = Commit(expected,proposed); }
            catch (Exception) { accepted = false; }
            reply(accepted);
        }
        finally { applying = false; }
    }

    public void Dispose()
    {
        disposed = true;
        current = null;
        observed = null;
        published = null;
    }
}
#endif
