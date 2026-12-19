using System;
using System.Collections.Generic;

namespace DarkRPNext;

// Quantities belong to the exact acknowledged layout. A filtered inventory page
// cannot establish that an item is gone. Missing snapshots are never zeroes.
internal static class DrnShortcutStock
{
    internal readonly record struct View(int Count, bool Usable)
    {
        internal string Hint => Count == 0 ? "Out of stock" :
            Usable ? $"Quantity {Count}" : $"Quantity {Count} · Unavailable";
        internal string Badge => Count == 0 ? "0" : !Usable ? "!" : Count > 99 ? "99+" : Count.ToString();
    }

    // Used by the dedicated host and by the editor dev session.
    internal static string Project(DrnLayout layout, IReadOnlyDictionary<string,int> owned, Func<string,bool> usable)
    {
        if(layout==null || owned==null || usable==null)return "";
        var seen=new Dictionary<string,string>(StringComparer.Ordinal);
        var fields=new string[DrnLayout.Size];
        for(int slot=0;slot<DrnLayout.Size;slot++)
        {
            var key=layout[slot];
            if(!key.StartsWith("i:",StringComparison.Ordinal))continue;
            if(!seen.TryGetValue(key,out var value))
            {
                var id=key[2..];
                if(!AddonMetadata.ValidId(id))continue;
                owned.TryGetValue(id,out int count);
                if(count<0)continue;
                value=(count>0 && usable(id) ? "+" : "-")+count;
                seen.Add(key,value);
            }
            fields[slot]=value;
        }
        return seen.Count==0 ? "" : string.Join("|",fields);
    }

    internal static View?[] Decode(DrnLayout layout,string encoded)
    {
        if(layout==null || string.IsNullOrEmpty(encoded) || encoded.Length>360)return [];
        var fields=encoded.Split('|');
        if(fields.Length!=DrnLayout.Size)return [];
        var snapshot=new View?[DrnLayout.Size];
        for(int i=0;i<fields.Length;i++)
        {
            var value=fields[i];
            if(value.Length==0)continue;
            if(!layout[i].StartsWith("i:",StringComparison.Ordinal) || value[0] is not ('+' or '-') ||
                !int.TryParse(value[1..],out int n) || n<0 || value[1..]!=n.ToString() ||
                (n==0 && value[0]=='+'))return [];
            snapshot[i]=new View(n,value[0]=='+');
        }
        return snapshot;
    }
}
