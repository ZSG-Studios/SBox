#if !SERVER
using System;
using System.Collections.Generic;
using Entry = DarkRPNext.Client.DrnBarPreferences.Entry;

namespace DarkRPNext.Client;

// Retain one instance per owning UI service. Synchronous UI thread only.
// The backend must have no independent writers and must distinguish absence from failure.
internal sealed class DrnBarDisplayStore : DrnBarPreferences.IStore
{
    internal delegate bool ReadString(string key, out string value);
    internal enum Result { Present, Missing, Malformed, Unavailable, Conflict }
    private const string Prefix = "drn.ui.hotbar.v1.";
    private readonly ReadString read;
    private readonly Action<string,string> write;
    private readonly Func<long,object> resolve;
    private readonly Dictionary<long,Entry> latest = new();
    private long admittedAccount;
    private object admission;
    private Entry issued;
    private bool busy, interrupted;

    internal DrnBarDisplayStore(Func<long,object> currentSession, ReadString readString,
        Action<string,string> writeString)
    {
        resolve = currentSession;
        read = readString;
        write = writeString;
    }

    private static bool Positive(string text, int start, int length, out long value)
    {
        value = 0;
        if (length < 1 || length > 19 || text[start] == '0') return false;
        for (var i = start; i < start + length; i++)
        {
            int digit = text[i] - '0';
            if (digit < 0 || digit > 9 || value > (long.MaxValue - digit) / 10) return false;
            value = value * 10 + digit;
        }
        return true;
    }

    private static bool Account(string key, out long id)
    {
        id = 0;
        return key != null && key.StartsWith(Prefix,StringComparison.Ordinal) &&
            Positive(key,Prefix.Length,key.Length - Prefix.Length,out id);
    }

    // Validate the CFG-3136 wire format. CFG-3137 controls which switches are editable.
    // 'C' is the removed Compact mode: still read, so the rest of a saved record is kept (it reads as Always).
    private static bool Supported(string data) => data is { Length: 5 } && data[0] == '1' &&
        data[1] is 'A' or 'S' or 'C' && data[2] is '0' or '1' && data[3] is '0' or '1' &&
        data[4] is 'S' or 'M' or 'L';

    private static Result Decode(string raw, out Entry row)
    {
        row = null;
        if (raw == null)
        {
            row = new Entry(0,null);
            return Result.Missing;
        }
        // 1|<positive canonical revision>|<five-character display payload>
        if (raw.Length is < 9 or > 27 || raw[0] != '1' || raw[1] != '|' || raw[^6] != '|' ||
            !Positive(raw,2,raw.Length - 8,out var revision)) return Result.Malformed;
        var payload = raw.Substring(raw.Length - 5);
        if (!Supported(payload)) return Result.Malformed;
        row = new Entry(revision,payload);
        return Result.Present;
    }

    private bool Begin()
    {
        if (busy) { interrupted = true; return false; }
        busy = true;
        interrupted = false;
        return true;
    }

    private bool Current(long account, object token) => token != null && !interrupted &&
        ReferenceEquals(resolve(account),token) && !interrupted;

    private Result Fetch(string key, long account, object token, out Entry row)
    {
        row = null;
        if (!Current(account,token) || !read(key,out var raw) || !Current(account,token))
            return Result.Unavailable;
        var result = Decode(raw,out var next);
        if (next == null) return result;
        if (latest.TryGetValue(account,out var previous) &&
            (next.Revision < previous.Revision || (next.Revision == previous.Revision && next != previous)))
            return Result.Conflict;
        if (account != admittedAccount || !ReferenceEquals(admission,token) || issued != next)
        {
            admittedAccount = account;
            admission = token;
            issued = next;
            latest[account] = next;
        }
        row = issued;
        return result;
    }

    public Entry Read(string key)
    {
        Inspect(key,out var row);
        return row;
    }

    internal Result Inspect(string key, out Entry row)
    {
        row = null;
        if (!Account(key,out var account) || resolve == null || read == null || !Begin())
            return Result.Unavailable;
        try { return Fetch(key,account,resolve(account),out row); }
        catch (Exception) { row = null; return Result.Unavailable; }
        finally { busy = false; }
    }

    public bool TryReplace(string key, Entry expected, string payload, Func<bool> owns)
    {
        if (!Account(key,out var account) || !Supported(payload) || expected == null ||
            expected.Revision == long.MaxValue || expected.Payload == payload || owns == null ||
            resolve == null || read == null || write == null || !Begin()) return false;
        try
        {
            var token = admission;
            if (account != admittedAccount || !ReferenceEquals(issued,expected) ||
                !Current(account,token) || !owns() || interrupted) return false;
            var revision = expected.Revision + 1;
            var encoded = FormattableString.Invariant($"1|{revision}|{payload}");
            Fetch(key,account,token,out var prior);
            if (!ReferenceEquals(prior,expected) || !owns() || !Current(account,token)) return false;
            write(key,encoded);
            if (!Current(account,token) || !owns() || interrupted) return false;
            return Fetch(key,account,token,out var after) == Result.Present &&
                after.Revision == revision && after.Payload == payload &&
                owns() && Current(account,token);
        }
        catch (Exception) { return false; }
        finally { busy = false; }
    }
}
#endif
