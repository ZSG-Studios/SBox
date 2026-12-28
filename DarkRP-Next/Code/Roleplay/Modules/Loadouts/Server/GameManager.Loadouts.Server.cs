using DarkRPNext;
using System;
using System.Linq;

public sealed partial class GameManager
{
    private sealed partial class Session
    {
        internal double LayoutNext;
        internal Guid LayoutRequestId;
        internal DrnLayout InitialShortcuts;
        internal string PushedAvailability;
        internal long PushedLayoutRevision=-1;
        internal string PushedTools;
    }

    private bool LayoutMeal(Session session,Profile profile,string product)=>
        RpConfig.Current.Enabled("Inventory") && IsApprovedMeal(session,profile,product);

    /// <summary>
    /// One character per slot for the HUD and editor: '.' empty, '+' available, 'e' equipped gear,
    /// '-' not currently held (lost on death, exhausted, not owned), 'r' restricted by job, permission or
    /// tool policy, '?' saved identity without a current definition. A null bag (no live pawn) makes
    /// weapons and tools '-'. Never a permission: use rechecks eligibility.
    /// </summary>
    private string LayoutAvailability(Connection owner,Session session,Profile profile,PlayerInventory bag,DrnLayout layout)
    {
        if(layout==null || profile==null)return "";
        var live=bag.IsValid();
        char Of(string key)
        {
            if(key=="")return '.';
            var target=key[2..];
            switch(key[0])
            {
                case 'w': return live && DrnShortcuts.Owned(bag,key).IsValid() ? '+' : '-';
                case 't':
                    if(DrnShortcuts.Tool(key)==null || !DrnToolAccess.Allows(target,owner))return 'r';
                    return live && RpConfig.Current.Enabled("Building") && bag.HasWeapon<Toolgun>() ? '+' : '-';
                case 'i':
                    if(!AddonMetadata.ValidId(target))return '?';
                    return LayoutMeal(session,profile,target) ? '+' : profile.Inventory.GetValueOrDefault(target)>0 ? 'r' : '-';
                case 'g':
                    if(!AddonMetadata.ValidId(target))return '?';
                    var item=ItemFor(session,profile,target);
                    if(!item.CanEquip)return '?';
                    if(profile.Inventory.GetValueOrDefault(target)<=0)return '-';
                    if(ItemRestricted(owner,session,profile,item))return 'r';
                    return session.Equipment?.InSlot(item.Slot)?.Product==target ? 'e' : '+';
            }
            return '?';
        }
        return new string(Enumerable.Range(0,DrnLayout.Size).Select(i=>Of(layout[i])).ToArray());
    }

    /// <summary>
    /// Retire g: shortcuts whose gear is permanently gone: a registered equippable definition and zero units in
    /// the complete saved inventory. Pages, filters, deaths, exhausted consumables, lost weapons, restricted
    /// items and unknown definitions never retire a shortcut.
    /// </summary>
    private static bool RetireGoneGear(Session session,Profile profile,DrnLayout layout,out DrnLayout retired,out int count)
    {
        retired=DrnLayoutReconcile.RetireGoneGear(layout,profile?.Inventory,
            product=>DrnItems.TryGet(product,out var item) && DrnItems.Resolve(product,false).CanEquip,out count);
        return retired!=null;
    }

    /// <summary>
    /// Host push of the availability projection after spawn, death, job or inventory change, so the HUD's
    /// active bar stays current without a client read. Retires confirmed-gone gear first. Unchanged
    /// projections are not resent.
    /// </summary>
    private void PushShortcutAvailability(Connection owner,Session session)
    {
        if(!Application.IsDedicatedServer || !Networking.IsHost || owner is null || !owner.IsActive || !ProfileReady(owner)
           || !ReferenceEquals(sessions[owner.Id],session) || !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled("Characters")
           || Accounts.Get(owner.Id) is not { } profile)return;
        var account=owner.SteamId.Value;
        if(!DrnLayoutStore.TryRead(account,out var current,out var raw))return;
        var layout=current==0 && raw=="" ? session.InitialShortcuts : DrnLayout.Decode(raw);
        if(layout==null)return;
        if(current>0 && RetireGoneGear(session,profile,layout,out var retired,out _))
        {
            if(!DrnLayoutStore.TryCommit(account,current,retired.Encode(),out var saved))return;
            current=saved;layout=retired;
        }
        // A job change can open or close tools (darkrp/building-tools.json). Before the first layout reply there is nothing to correct.
        var tools=LayoutTools(owner);
        if(session.PushedTools is { } shown && shown!=tools)
        {
            session.PushedTools=tools;
            using(Rpc.FilterInclude(owner))ReceiveLayoutTools(owner.Id,tools);
        }
        var bag=LivePawn(owner)?.GetComponent<PlayerInventory>();
        var availability=LayoutAvailability(owner,session,profile,bag,layout);
        if(availability==session.PushedAvailability && current==session.PushedLayoutRevision)return;
        session.PushedAvailability=availability;
        session.PushedLayoutRevision=current;
        using(Rpc.FilterInclude(owner))
            ReceiveLayoutAvailability(owner.Id,current,availability);
    }

    /// <summary>
    /// Approved, uniquely named modes this player may choose, sent whether or not a toolgun is held: selecting one is how a
    /// player gets a toolgun (HostSetToolMode checks building access first, then the mode). Advice only; every operation
    /// is rechecked.
    /// </summary>
    private static string LayoutTools(Connection owner)
    {
        if(!RpConfig.Current.Enabled("Building"))return "";
        var tools=string.Join("|",Game.TypeLibrary.GetTypes<ToolMode>()
            .Select(t => t.TargetType.Name).Where(DrnToolPolicy.Allows)
            .GroupBy(n => n, StringComparer.Ordinal).Where(g => g.Count() == 1)
            .Select(g => g.Key).Where(n => DrnToolAccess.Allows(n,owner)).OrderBy(n => n, StringComparer.Ordinal));
        // Not a tool, but the same list tells the Q menu whether to show it.
        ListTurret(owner,ref tools);
        return tools;
    }

    static partial void ListTurret(Connection owner,ref string tools);

    private void HandleLayout(Connection owner, Guid request, long expected, string operation,int a,int b,string id)
    {
        if(!Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady(owner) ||
           request==Guid.Empty || id is null || id.Length>128 || operation is not {Length:>0 and <=12} ||
           operation is not ("read" or "assign" or "clear" or "swap" or "select" or "reset" or "reset-all" or "use")) return;
        var session=sessions[owner.Id];
        var now=RealTime.NowDouble;
        if(!double.IsFinite(now) || session.LayoutRequestId==request)return;
        if(now<session.LayoutNext)return;
        session.LayoutNext=now+0.10;
        session.LayoutRequestId=request;
        var account=owner.SteamId.Value;
        var player=Player.FindForConnection(owner);
        var profile=Accounts.Get(owner.Id);
        bool CurrentOwner()=>owner.IsActive && ProfileReady(owner) && ReferenceEquals(Connection.Find(owner.Id),owner)
            && ReferenceEquals(sessions[owner.Id],session) && ReferenceEquals(Accounts.Get(owner.Id),profile)
            && player.IsValid() && player.Active && player.Scene==Scene && player.Health>0 &&
            ReferenceEquals(player.Network.Owner,owner) && ReferenceEquals(Player.FindForConnection(owner),player);
        if(profile==null || !CurrentOwner() || !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled("Characters"))return;
        var bag=player.GetComponent<PlayerInventory>();
        if(!bag.IsValid() || !ReferenceEquals(bag.Player,player))return;
        bool Food(string product)=>RpConfig.Current.Enabled("Inventory") && session.Needs!=null &&
            profile.Inventory.TryGetValue(product,out var n) && n>0 && (needsSetup.Food.TryGetPoints(product,out _) || IsConsumable(product)) &&
            ShopStartup.Get(Scene)?.ApprovalIdentity(product)!=null;
        bool Tool(string key)=>RpConfig.Current.Enabled("Building") && bag.HasWeapon<Toolgun>() && DrnShortcuts.Tool(key)!=null;
        bool Gear(string product)=>EquipmentEnabled() && EquipmentShortcutEligible(owner,session,profile,product);
        bool Eligible(string key)=>key.StartsWith("w:",StringComparison.Ordinal) ? DrnShortcuts.Owned(bag,key).IsValid() :
            key.StartsWith("i:",StringComparison.Ordinal) ? Food(key[2..]) :
            key.StartsWith("g:",StringComparison.Ordinal) ? Gear(key[2..]) : Tool(key);
        void Send(long version, DrnLayout state,string status)
        {
            if(!CurrentOwner())return;
            var start=0;
            var page="";var total=0;
            if(operation=="read" && state!=null && RpConfig.Current.Enabled("Inventory") && b is >=0 and <=3)
            {
                // A missing inventory and an enabled empty projection otherwise look identical.
                if(profile.Inventory is { } inventory)
                {
                    (page,start,total)=DrnBagPage.Read(inventory,a,id,b,Food);
                    if(status=="" && page=="" && start==0 && total==0)
                        status="Inventory page empty";
                }
            }
            var tools = state != null ? LayoutTools(owner) : "";
            var stock = RpConfig.Current.Enabled("Inventory")
                ? DrnShortcutStock.Project(state,profile.Inventory,Food) : "";
            var availability = LayoutAvailability(owner,session,profile,bag,state);
            if(state!=null){session.PushedAvailability=availability;session.PushedLayoutRevision=version;session.PushedTools=tools;}
            if(!CurrentOwner())return;
            using(Rpc.FilterInclude(owner))
                ReceiveLayout(owner.Id,request,version,state?.Encode()??"",status,page,start,total,tools,stock,availability);
        }
        if(!DrnLayoutStore.TryRead(account,out var current,out var raw)){Send(-1,null,"Storage unavailable");return;}
        var layout=current==0 && raw=="" ? new DrnLayout() : DrnLayout.Decode(raw);
        if(current==0 && layout!=null && session.InitialShortcuts==null)
        {
            var column=0;
            foreach(var weapon in bag.Weapons)
            {
                var key=DrnShortcuts.Weapon(weapon);
                if(key=="" || !Eligible(key))continue;
                layout=layout.Edit("assign",column,0,key,Eligible)??layout;
                if(++column>=DrnLayout.Width)break;
            }
            session.InitialShortcuts=layout;
        }
        if(current==0)layout=session.InitialShortcuts;
        if(layout==null){Send(-1,null,"Unknown saved layout");return;}
        // Reconcile against the complete authoritative inventory before any read or edit.
        var retiredStatus="";
        if(current>0 && RetireGoneGear(session,profile,layout,out var retired,out var count) && CurrentOwner())
        {
            if(DrnLayoutStore.TryCommit(account,current,retired.Encode(),out var retiredRevision))
            {
                current=retiredRevision;layout=retired;
                retiredStatus=count==1 ? "Removed 1 shortcut for gear you no longer own" : $"Removed {count} shortcuts for gear you no longer own";
                if(operation!="read"){Send(current,layout,retiredStatus+" · Review and try again");return;}
            }
            else {Send(-1,null,"Save unconfirmed · Reload before editing");return;}
        }
        if(operation=="read"){Send(current,layout,retiredStatus);return;}
        if(expected!=current){Send(current,layout,"Layout changed on another device");return;}
        if(operation=="use")
        {
            if(!DrnLayout.Valid(a)||a/DrnLayout.Width!=layout.Active||layout[a]!=id||!Eligible(id)||!CurrentOwner())
            {Send(current,layout,"Shortcut unavailable");return;}
            // Never use PlayerInventory.SetToolMode, which can grant a missing toolgun.
            if(id.StartsWith("t:",StringComparison.Ordinal) && Tool(id))
            {
                var gun=bag.GetWeapon<Toolgun>();
                if(!gun.IsValid()){Send(current,layout,"Tool unavailable");return;}
                var mode=DrnShortcuts.Tool(id);
                if(mode==null || !CurrentOwner())return;
                bag.SwitchWeapon(gun);
                if(ReferenceEquals(bag.ActiveWeapon,gun) && CurrentOwner())gun.SetToolMode(mode);
            }
            // Food and drink: one held unit through Survival's host-validated consume path.
            if(id.StartsWith("i:",StringComparison.Ordinal))
            {TryConsumeItem(owner,id[2..],out var consumed);Send(current,layout,consumed);return;}
            // Gear shortcuts toggle the item in its slot through the same validated equipment path.
            if(id.StartsWith("g:",StringComparison.Ordinal))
            {Send(current,layout,ToggleEquipmentShortcut(owner,session,id[2..]));return;}
            Send(current,layout,"");return;
        }
        var edited=layout.Edit(operation,a,b,id,Eligible);
        if(edited==null || !CurrentOwner()){Send(current,layout,"Choose an available shortcut");return;}
        if(edited.Encode()==layout.Encode()){Send(current,layout,"");return;}
        if(!DrnLayoutStore.TryCommit(account,current,edited.Encode(),out var saved))
        {Send(-1,null,"Save unconfirmed · Reload before editing");return;}
        Send(saved,edited,"Saved");
    }
}
