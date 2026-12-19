using System;
using System.Linq;

namespace DarkRPNext;

// Independent of the engine's six inventory categories. The codec stores preferences only.
internal sealed class DrnLayout
{
    internal const int Bars = 3, Width = 10, Size = Bars * Width;
    private readonly string[] slots;
    internal int Active { get; }
    internal int Start => Active * Width;
    internal string this[int index] => Valid(index) ? slots[index] : "";
    internal static bool Valid(int index) => index >= 0 && index < Size;
    internal static string Key(int column) => column is >= 0 and < Width ? $"Slot{(column+1)%Width}" : "";
    internal DrnLayout() : this(0, Enumerable.Repeat("",Size).ToArray()) { }
    private DrnLayout(int active, string[] values) { Active=active; slots=values; }

    internal static bool ReferenceValid(string id) =>
        id is { Length: >= 3 and <= 128 } && id[0] is 'w' or 'i' or 't' or 'g' && id[1]==':' &&
        id[2..].All(c=>char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.') && !id.Contains("..");

    internal string Encode() => $"1|{Active}|" + string.Join("|", slots);
    internal static DrnLayout Decode(string raw)
    {
        if(raw is null || raw.Length>4096) return null;
        var p=raw.Split('|');
        if(p.Length!=Size+2 || p[0]!="1" || p[1] is not ("0" or "1" or "2")) return null;
        var state = new DrnLayout(p[1][0]-'0',p[2..]);
        return state.Canonical() ? state : null;
    }

    private bool Canonical()
    {
        for(int i=0;i<Size;i++)
        {
            if(slots[i]=="") continue;
            if(!ReferenceValid(slots[i])) return false;
            for(int j=i-i%Width;j<i;j++) if(slots[j]==slots[i]) return false;
        }
        return true;
    }

    // Relocate a shortcut only inside its receiving bar. A separate binding on
    // another bar remains valid even when the same item is assigned here.
    private static void Place(string[] values, int destination, string key)
    {
        int first = destination - destination % Width;
        if (key != "")
            for (int i = first; i < first + Width; i++)
                if (values[i] == key) values[i] = "";
        values[destination] = key;
    }

    // All paths return a fresh snapshot or reject the whole mutation. Unknown saved
    // definitions survive unrelated edits and are never used as authorization.
    internal DrnLayout Edit(string op, int a, int b, string id, Func<string,bool> eligible)
    {
        if(id is null || eligible==null || (op!="assign" && id!="")) return null;
        var n=slots.ToArray();
        var bar=Active;
        switch(op)
        {
            case "select" when a is >=0 and <Bars && b==0: bar=a; break;
            case "assign" when Valid(a) && b==0 && ReferenceValid(id) && eligible(id):
                Place(n,a,id); break;
            case "swap" when Valid(a) && Valid(b) && n[a]!="" && eligible(n[a]) && (n[b]=="" || eligible(n[b])):
                // Read both keys from the immutable snapshot, even on the same bar.
                Place(n,a,slots[b]);
                Place(n,b,slots[a]);
                break;
            case "clear" when Valid(a) && b==0: n[a]=""; break;
            case "reset" when a is >=0 and <Bars && b==0: Array.Fill(n,"",a*Width,Width);break;
            case "reset-all" when a==0 && b==0: Array.Fill(n,"");bar=0;break;
            default: return null;
        }
        var result=new DrnLayout(bar,n);
        return result.Canonical() ? result : null;
    }
}
