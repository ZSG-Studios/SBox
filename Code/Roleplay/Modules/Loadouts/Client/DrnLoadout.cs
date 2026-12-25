using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

// A private mirror. A request cannot change the acknowledged slots before its matching reply.
internal static class DrnLoadout
{
    internal readonly record struct Stack(string Id,int Count,bool Usable);
    internal static DrnLayout Layout { get; private set; } = new();
    internal static Stack[] Items { get; private set; } = [];
    private static bool completePage;
    internal static bool PageAvailable => completePage && Ready;
    internal static int Offset { get; private set; }
    internal static int Count { get; private set; }
    internal static string Query { get; private set; }="";
    internal static bool Meals { get; private set; }
    internal static bool ByQuantity { get; private set; }
    private static DrnShortcutStock.View?[] stock=[];
    internal static DrnShortcutStock.View? Stock(int slot) =>
        Ready && slot>=0 && slot<stock.Length ? stock[slot] : null;
    // Host availability describes the acknowledged layout, independently of item counts.
    private static string availability="";
    internal static char Availability(int slot) =>
        DrnLayout.Valid(slot) && availability.Length==DrnLayout.Size && Ready ? availability[slot] : '?';

    // A push names a layout but carries no keys. Never apply its slots to an older layout.
    private static long latestRevision=-1;
    private static bool refreshQueued;
    internal static void QueueRefresh()
    {
        if(Owner() && !(Busy && op=="read"))refreshQueued=true;
    }

    internal static void PushTools(GameManager source,string tools)
    {
        if(!Owner() || !ReferenceEquals(source,manager) || revision<0 || !SetTools(tools))return;
        Generation++;
    }

    private static bool SetTools(string tools)
    {
        if(toolList==tools)return false;
        toolList=tools??"";
        ToolNames=toolList.Split('|',StringSplitOptions.RemoveEmptyEntries)
            .Where(DrnToolPolicy.Allows).Distinct(StringComparer.Ordinal).ToArray();
        return true;
    }

    internal static void PushAvailability(GameManager source,long version,string projection)
    {
        if(!Owner() || !ReferenceEquals(source,manager) || version<0 || version<latestRevision ||
           projection is not { Length: DrnLayout.Size })return;
        if(version>latestRevision)
        {
            latestRevision=version;
            availability="";
            refreshQueued=true;
            Generation++;
            return;
        }
        if(version!=revision || projection==availability)return;
        availability=projection;
        Generation++;
    }

    internal static string[] ToolNames { get; private set; } = [];
    /// <summary>True when the host's list has this name, also one that is no tool mode (the turret).</summary>
    internal static bool Lists(string name)=>toolList.Split('|').Contains(name,StringComparer.Ordinal);
    private static string toolList = "";
    internal static int Generation { get; private set; }
    internal enum FeedbackKind { Unavailable, Pending, Current, Confirmed, Conflict, Retry, Unconfirmed }
    internal readonly record struct Feedback(FeedbackKind Kind,string Text);
    private static Feedback feedback = new(FeedbackKind.Unavailable,"");
    internal static Feedback Presentation => Owner() ? feedback : new(FeedbackKind.Unavailable,"");
    internal static string Status => Presentation.Text;
    private static int target;

    // Called before replacing the mirror. Compare the complete layout, including off-page
    // keys. Replaying the pure transform checks structure only, never permission to act.
    private static Feedback Describe(DrnLayout next,long version,string result)
    {
        var bar = $"Bar {next.Active+1} active";
        if(result=="Layout changed on another device")
            return new(FeedbackKind.Conflict,$"Layout changed · {bar} · Review first");
        if(result is "Choose an available shortcut" or "Shortcut unavailable" or "Tool unavailable")
            return new(FeedbackKind.Unavailable,result);
        if(op is "read" or "use")
            return result=="" ? new(FeedbackKind.Current,op=="read" ? bar : "")
                              : new(FeedbackKind.Unavailable,"Check layout · Reload");

        if(result=="Saved" && revision>=0 && revision<long.MaxValue && version==revision+1)
        {
            var expected = Layout.Edit(op,target,mode,argument,static _ => true);
            if(expected!=null && expected.Encode()==next.Encode() && Layout.Encode()!=next.Encode())
                return new(FeedbackKind.Confirmed,$"Layout saved · {bar}");
        }
        if(result=="" && version==revision && Layout.Encode()==next.Encode())
            return new(FeedbackKind.Current,$"No change · {bar}");
        return new(FeedbackKind.Unconfirmed,"Save unconfirmed · Reload");
    }
    internal static bool Ready=>revision>=0 && revision==latestRevision && pending==Guid.Empty && Owner();
    internal static bool Busy=>pending!=Guid.Empty;
    internal static PlayerInventory Inventory {get;private set;}
    private static GameManager manager;
    private static Connection owner;
    private static Player pawn;
    private static Guid pending;
    private static Action<string> editCompleted;
    private static long revision=-1;
    private static double deadline,nextRequest;
    // The host drops a read it cannot answer yet. Before the first layout, give up after 1.5 and 3 s instead of 6, so
    // that DrnHudMount.RecoverHotbar asks again soon.
    private static int firstReads;
    private static bool FirstRead=>op=="read" && revision<0 && target==0 && mode==0 && argument=="";
    private static string op,argument;
    private static int mode;
    #if !SERVER
    private static bool Owner()=>owner!=null && ReferenceEquals(Connection.Local,owner) &&
        ReferenceEquals(GameManager.Current,manager) && manager!=null && DrnHudMount.InSession(manager.Scene,owner) &&
        pawn.IsValid() && pawn.Active && pawn.Health>0 && ReferenceEquals(Player.FindLocalPlayer(),pawn) &&
        Inventory.IsValid() && ReferenceEquals(pawn.GetComponent<PlayerInventory>(),Inventory) &&
        ReferenceEquals(pawn.Network.Owner,owner) && ReferenceEquals(Inventory.Network.Owner,owner);

    #else
    private static bool Owner()=>false;
    #endif
    internal static void Detach(PlayerInventory expected)
    {
        if(!ReferenceEquals(Inventory,expected))return;
        latestRevision=-1;refreshQueued=false;firstReads=0;
        nextRequest=0;owner=null;manager=null;pawn=null;Inventory=null;pickupSession=null;pending=Guid.Empty;editCompleted=null;
        Layout=new();ClearPage();Query="";feedback=new(FeedbackKind.Unavailable,"");Meals=false;revision=-1;Generation++;
        ToolNames=[];toolList="";stock=[];availability="";ByQuantity=false;
    }

    internal static void Tick(PlayerInventory bag)
    {
        if(!ReferenceEquals(Inventory,bag) || !Owner())
        {
            Detach(Inventory);
            pawn=bag.Player;manager=GameManager.Current;owner=Connection.Local;Inventory=bag;
            Read();
        }
        if(Busy && RealTime.NowDouble>=deadline)
        {
            if(FirstRead && firstReads<2)firstReads++;
            revision=-1;availability="";feedback=new(FeedbackKind.Unconfirmed,"No reply · Reload");
            FinishRequest();
        }
        if(refreshQueued && !Busy && RealTime.NowDouble>=nextRequest)Read();
        else PlacePickup();
    }
    private static readonly DrnHotbarPickups pickups=new();
    private static GameManager pickupSession;

    // A newly picked-up weapon goes to the first free cell of the active bar, as an ordinary assign the host validates.
    private static void PlacePickup()
    {
        if(!ReferenceEquals(pickupSession,manager)){pickupSession=manager;pickups.Reset();}
        if(!Ready || RealTime.NowDouble<nextRequest)return;
        var carried=Inventory.Weapons.Select(DrnShortcuts.Weapon);
        if(pickups.Next(Layout,carried,RealTime.NowDouble) is { } add && Send("assign",add.Slot,0,add.Key))
            pickups.Sent(add.Key);
    }
    internal static bool Read(int start=0,string query="",bool meals=false,bool byQuantity=false) =>
        Send("read",start,(meals?1:0)|(byQuantity?2:0),query);
    // Clear before notifying Inventory so a synchronous follow-up owns its own request.
    private static void FinishRequest()
    {
        var notify=editCompleted;
        editCompleted=null;
        pending=Guid.Empty;
        Generation++;
        notify?.Invoke(feedback.Text);
    }

    internal static bool Send(string operation,int a,int b=0,string id="",Action<string> completed=null)
    {
        if(!Owner() || Busy || (operation!="read" && !Ready))return false;
        if(RealTime.NowDouble<nextRequest){feedback=new(FeedbackKind.Retry,"Try again in a moment");Generation++;return false;}
        // Any accepted read covers the queue. Consume before dispatch, including local replies.
        if(operation=="read")refreshQueued=false;
        nextRequest=RealTime.NowDouble+0.12;
        completePage=false;
        op=operation;argument=id;mode=b;target=a;
        editCompleted=operation is "assign" or "clear" or "swap" or "select" or "reset" or "reset-all" ? completed : null;
        pending=Guid.NewGuid();deadline=RealTime.NowDouble+(FirstRead ? Math.Min(1.5*(1<<firstReads),6) : 6);
        feedback=new(FeedbackKind.Pending,operation switch
        {
            "read" => "Loading…",
            "use" => "Pending…",
            "select" when a>=0 && a<DrnLayout.Bars => $"Switch to bar {a+1} pending…",
            _ => "Layout change pending…"
        });
        Generation++;
        manager.LayoutRequest(pending,revision,operation,a,b,id);
        return true;
    }
    internal static void Receive(GameManager source,Guid token,long version,string raw,string status,string list,int offset,int count,string tools,string quantities,string projection="")
    {
        if(!Owner() || !ReferenceEquals(source,manager) || !Busy || token!=pending || RealTime.NowDouble>=deadline)return;
        var next=DrnLayout.Decode(raw);
        ClearPage();
        if(next==null || version<0 || version<revision)
        {
            revision=-1;
            availability="";
            feedback=status switch
            {
                "Storage unavailable" or "Unknown saved layout" => new(FeedbackKind.Unavailable,status+" · Reload"),
                "Save unconfirmed · Reload before editing" => new(FeedbackKind.Unconfirmed,status),
                _ => new(FeedbackKind.Unconfirmed,"No confirmation · Reload")
            };
            FinishRequest();
            return;
        }
        if(version<latestRevision)
        {
            // Resolve the pending edit once, without installing superseded keys or stock.
            feedback=op is not ("read" or "use")
                ? new(FeedbackKind.Conflict,"Layout changed · Review first")
                : new(FeedbackKind.Unconfirmed,"Layout changed · Reload");
            FinishRequest();
            return;
        }
        latestRevision=version;
        refreshQueued=false;
        firstReads=0;
        feedback=Describe(next,version,status);
        Layout=next;revision=version;
        availability=projection ?? "";
        stock=DrnShortcutStock.Decode(next,quantities);
        SetTools(tools);
        if(op=="read")
        {
            Query=argument;Meals=(mode&1)!=0;ByQuantity=(mode&2)!=0;
            var emptyRead=status=="Inventory page empty" && list=="" && offset==0 && count==0 &&
                (quantities=="" || stock.Length!=0);
            if((status=="" || emptyRead) && TryPage(list,offset,count,emptyRead,out var rows))
            {
                if(emptyRead)feedback=Describe(next,version,"");
                Items=rows;Offset=offset;Count=count;completePage=true;
            }
        }
        FinishRequest();
    }

    private static void ClearPage()
    {
        completePage=false;
        Items=[];
        Count=Offset=0;
    }

    // DrnBagPage resets an out-of-range request to zero against the new total.
    // Never combine rows from different reads or publish a partially decoded page.
    private static bool TryPage(string list,int offset,int count,bool emptyRead,out Stack[] rows)
    {
        rows=[];
        const int size=24;
        if(mode is <0 or >3 || argument==null || list==null || count<0 ||
            offset!=(target>=0 && target<count ? target : 0))return false;
        var term=argument.Trim();
        if(count==0)
        {
            // Older replies need an item field to establish that inventory was enabled.
            // Neither signal overrides an explicit contradictory holding.
            if(list!="")return false;
            var enabled=emptyRead;
            for(int i=0;i<stock.Length;i++)
            {
                if(stock[i] is not { } held)continue;
                var id=Layout[i][2..]; // Decode only supplies a value for i: slots.
                if(!AddonMetadata.ValidId(id))return false;
                enabled=true;
                if(held.Count>0 && (!Meals || held.Usable) && Matches(id,term))return false;
            }
            return enabled;
        }

        var expected=Math.Min(size,count-offset);
        // 65 ID characters, two separators, ten quantity digits, flag and row delimiter.
        if(list.Length>expected*79-1)return false;
        var entries=list.Split('|');
        if(entries.Length!=expected)return false;
        var parsed=new Stack[expected];
        var seen=new HashSet<string>(StringComparer.Ordinal);
        for(int i=0;i<entries.Length;i++)
        {
            var data=entries[i].Split(':');
            if(data.Length!=3 || !AddonMetadata.ValidId(data[0]) || !seen.Add(data[0]) ||
                !int.TryParse(data[1],out var n) || n<=0 || data[1]!=n.ToString() ||
                data[2] is not ("0" or "1") || (Meals && data[2]!="1") ||
                !Matches(data[0],term))return false;
            parsed[i]=new(data[0],n,data[2]=="1");
        }
        rows=parsed;
        return true;
    }

    private static bool Matches(string id,string term) =>
        term.Length==0 || id.Contains(term,StringComparison.OrdinalIgnoreCase) ||
        id.Replace('_',' ').Contains(term,StringComparison.OrdinalIgnoreCase) ||
        DrnItemPresentation.Name(id).Contains(term,StringComparison.OrdinalIgnoreCase);

    internal static string Label(string key)
    {
        if(key=="")return "Empty";
        if(!DrnLayout.ReferenceValid(key))return "Unavailable";
        if(key[0] is 'i' or 'g')return DrnItemPresentation.Name(key[2..]);
        if(key[0]=='t')
        {
            var name=key[2..].Replace("Tool","").Replace("Inflator","Resize");
            return string.IsNullOrWhiteSpace(name) ? "Tool" : name;
        }
        var item=DrnShortcuts.Owned(Inventory,key);
        if(!item.IsValid())return "Unavailable";

        // Match the bar's literal escape and missing-phrase behavior without requiring a HUD.
        var title=item.DisplayName;
        if(string.IsNullOrWhiteSpace(title))return "Weapon";
        if(title[0]!='#')return title;
        if(title.StartsWith("##",StringComparison.Ordinal))return title[1..];
        var phrase=title[1..];
        if(string.IsNullOrWhiteSpace(phrase))return "Weapon";
        var translated=Game.Language?.GetPhrase(phrase);
        return string.IsNullOrWhiteSpace(translated) || translated==phrase || translated==title
            ? "Weapon" : translated;
    }
}
