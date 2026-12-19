public sealed partial class GameManager
{
    private void ExerciseQuotes(Connection host, Connection peer, GameObject stairs, GameObject balcony,
        GameObject studio, PropertyTitleLookup lookup, Action<string> prices, Action<string> configure)
    {
        const string listing = """{"clocklane.loft":{"Price":500}}""";
        additionalPlayers[peer] = new Actor();
        var marker = Scene.GetAllComponents<PropertyDoorMarker>().Single(m => m.GameObject == stairs);
        var buyer = profiles.Get(owner.Id);
        void Aim(GameObject target, int distance = 100)
        {
            Time.NowDouble += 0.5;
            Scene.Trace.HitPosition = new(distance);
            Scene.Trace.GameObject = target;
        }
        Guid Quote(Connection caller)
        {
            Aim(stairs);
            Check(TryQuoteProperty(caller,out var code,out var price) && code != Guid.Empty && price == 500,
                "exact-balance property quote");
            return code;
        }
        bool Denied(Connection caller, Guid code, GameObject target)
        {
            Aim(target);
            using var result = TakePropertyQuote(caller,code,out var terms);
            return result == null && terms == default;
        }

        prices(listing.Replace("500","501"));
        Aim(stairs);
        Check(!TryQuoteProperty(owner,out var none,out var cost) && none == Guid.Empty && cost == 0,
            "no offer above available balance");
        prices(listing);
        Aim(studio);
        Check(ReserveAimedProperty(owner) == null, "unpriced door cannot reserve");
        Aim(stairs,111);
        Check(ReserveAimedProperty(owner) == null, "reservation rejects distant trace");
        var old = Quote(owner);
        var code = Quote(owner);
        var competing = Quote(peer);
        Check(old != code && Denied(owner,old,stairs) && Denied(peer,code,stairs) && Denied(owner,Guid.Empty,stairs),
            "foreign and stale codes do not consume either current offer");
        RealTime.NowDouble += 29.999;
        Aim(stairs);
        using (var hold = TakePropertyQuote(owner,code,out var terms))
        {
            Check(hold != null && hold.IsCurrent(owner,stairs) && terms.Valid && terms.TransactionId != code
                && terms == new PropertyIntent(terms.TransactionId,buyer.Account,"drn.old-town","clocklane.loft",
                    hold.Observation.Title.Revision,500), "exact consent just before deadline returns current terms");
            Check(Denied(peer,competing,stairs), "first confirmed buyer excludes second");
        }
        Check(Denied(owner,code,stairs) && Denied(peer,competing,stairs), "successful and contended consent consumed once");
        code = Quote(peer);
        Aim(stairs);
        using (var retry = TakePropertyQuote(peer,code,out _))
            Check(retry != null && retry.IsCurrent(peer,stairs), "fresh buyer retry succeeds after disposal");
        code = Quote(owner);
        RealTime.NowDouble += 30;
        Check(Denied(owner,code,stairs), "property deadline exclusive at thirty seconds");
        code = Quote(owner);
        Check(Denied(owner,code,balcony) && Denied(owner,code,stairs), "same group different target consumes consent");
        code = Quote(owner);
        Game.ActiveScene = new();
        Check(Denied(owner,code,stairs), "changed active scene blocks offer");
        Game.ActiveScene = Scene;
        code = Quote(owner);
        marker.Active = false;
        Check(Denied(owner,code,stairs), "withdrawn marker blocks offer");
        marker.Active = true;
        PropertyBindings.RefreshCommand(host);
        code = Quote(owner);
        prices(listing.Replace("500","499"));
        Check(Denied(owner,code,stairs), "lower replacement price still requires fresh consent");
        prices(listing);
        code = Quote(owner);
        configure("{}");
        Check(Denied(owner,code,stairs), "equivalent settings replacement blocks offer");
        code = Quote(owner);
        profiles.Close(buyer.Account,owner.Id);
        Check(profiles.Open(buyer.Account,owner.Id,0) && profiles.Get(owner.Id) == buyer
            && !ReferenceEquals(profiles.Get(owner.Id),buyer) && Denied(owner,code,stairs),
            "equal replacement profile under same session blocks offer");
        code = Quote(owner);
        Check(lookup.TryRecover() && Denied(owner,code,stairs), "identical title replay invalidates consent");
        code = Quote(owner);
        Scene.Trace.OnHit = () => { configure("""{"Modules":{"Property":false}}"""); configure("{}"); };
        Check(Denied(owner,code,stairs), "off and on during aim blocks acceptance");
        Scene.Trace.OnHit = null;
        code = Quote(owner);
        var prior = sessions[owner.Id];
        Scene.Trace.OnHit = () => sessions[owner.Id] = new Session { Owner = owner };
        Check(Denied(owner,code,stairs) && sessions[owner.Id] != prior, "session replaced during aim cannot take hold");
        Scene.Trace.OnHit = null;
        sessions[owner.Id] = prior;
        Aim(balcony);
        using var released = ReserveAimedProperty(peer);
        Check(released != null && released.IsCurrent(peer,balcony) && profiles.Get(owner.Id).Balance == 500,
            "failed consent leaves capacity and funds unchanged");
        additionalPlayers.Remove(peer);
    }
}
