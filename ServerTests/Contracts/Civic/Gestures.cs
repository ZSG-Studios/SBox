public sealed partial class GameManager
{
    private readonly List<(Connection Recipient, Guid Sender, string Action)> gestures = new();
    private readonly List<(Connection Recipient, Guid Sender, int Face, int Sides)> rolls = new();
    private void SendDieRoll(Connection recipient, Guid senderId, int face, int sides = 6) => rolls.Add((recipient, senderId, face, sides));
    private Action<Connection> duringGesture;
    private void SendGesture(Connection recipient, Guid senderId, string action)
    {
        gestures.Add((recipient, senderId, action));
        duringGesture?.Invoke(recipient);
    }

    private void ExerciseGestures(bool enabled)
    {
        Connection Join(long account, float x)
        {
            var player = new Connection { SteamId = account };
            Connection.All.Add(player);
            additionalPlayers[player] = new Actor { Owner = player, Scene = Scene, Position = new(x) };
            if (!OpenProfile(player)) throw new Exception("gesture admission");
            return player;
        }
        var sender = Join(8051, 0);
        var near = Join(8052, 160);
        var far = Join(8053, 161);
        var writes = LocalStore.Writes.Count;
        void Send(double now, string action, string expected)
        {
            Time.NowDouble = now;
            gestures.Clear();
            recipients.Clear();
            replies.Clear();
            RunRoleplay(sender, "gesture " + action, Guid.Empty);
            Check(replies.Single() == ReplyStatus(sender) + expected && recipients.Single() == (sender, sender.Id)
                && notices.Count == 0 && LocalStore.Writes.Count == writes, "private gesture result " + expected);
        }
        void ListGestures(double now, string expected)
        {
            Time.NowDouble = now;
            var deadline = sessions[sender.Id].NextGesture;
            var before = replies.Count;
            var sent = gestures.Count;
            RunRoleplay(sender, "gestures", Guid.Empty);
            Check(replies.Count == before + 1 && replies.Last() == ReplyStatus(sender) + expected
                && recipients.Last() == (sender, sender.Id) && Rpc.Recipient == null && notices.Count == 0
                && gestures.Count == sent && sessions[sender.Id].NextGesture == deadline
                && LocalStore.Writes.Count == writes, "private gesture list without performance " + expected);
        }
        const string available = "Gestures: wave, nod, cheer, bow, clap. Cooldown: 17s.";
        ListGestures(9.5, enabled ? available : "Gestures unavailable.");
        if (!enabled)
        {
            Send(10, "wave", "Gestures are unavailable.");
            Check(gestures.Count == 0, "gesture disabled without a policy");
            return;
        }
        var deadline = sessions[sender.Id].NextGesture;
        Send(9.75, "shrug", "Gestures are unavailable.");
        Check(gestures.Count == 0 && sessions[sender.Id].NextGesture == deadline,
            "disabled shrug neither broadcasts nor spends gesture cooldown");
        Send(10, "wave", "Gesture performed.");
        Check(gestures.Single() == (near, sender.Id, "wave") && sessions[sender.Id].NextGesture == 27,
            "allowed gesture immediately after denied shrug reaches only peer at 160 and starts normal cooldown");
        ListGestures(10.25, available);
        Send(26.5, "nod", "Please wait before gesturing again.");
        Check(gestures.Count == 0, "gesture cooldown blocks alternate action");
        additionalPlayers[far].Position = new(80);
        duringGesture = recipient =>
        {
            duringGesture = null;
            var departing = recipient == near ? far : near;
            CloseProfile(departing);
            Connection.All.Remove(departing);
        };
        Send(27, "nod", "Gesture performed.");
        Check(gestures.Count == 1 && gestures[0].Sender == sender.Id && gestures[0].Action == "nod"
            && Connection.All.Contains(gestures[0].Recipient), "gesture skips peer retired during delivery");

        var remaining = gestures.Single().Recipient;
        FileSystem.Data[GestureConfig.Path] = """{"Enabled":true,"CooldownSeconds":17,"Range":80}""";
        Check(gesturePolicy.TryReload(out _), "reload custom gesture radius");
        additionalPlayers[remaining].Position = new(80);
        Send(44, "cheer", "Gesture performed.");
        Check(gestures.Single() == (remaining, sender.Id, "cheer"), "custom gesture range includes exact boundary");
        additionalPlayers[remaining].Position = new(MathF.BitIncrement(80));
        Send(61, "cheer", "Gesture performed.");
        Check(gestures.Count == 0, "custom gesture range rejects first float beyond boundary");
        FileSystem.Data[GestureConfig.Path] = System.Text.Json.JsonSerializer.Serialize(
            new { Enabled = true, DisabledGestures = CivilianGestures.GetAll() });
        Check(gesturePolicy.TryReload(out _), "disable all gesture IDs while policy enabled");
        ListGestures(62, "Gestures unavailable.");
        var outside = Join(8054, MathF.BitIncrement(80));
        additionalPlayers[remaining].Position = new(80);
        var before = LocalStore.Writes.Count;
        var balances = Connection.All.Select(p => profiles.Get(p.Id).Balance).ToArray();
        var ticket = sessions[sender.Id].Route.Ticket;
        void Roll(double now, string command = "roll")
        {
            Time.NowDouble = now;
            replies.Clear();
            recipients.Clear();
            rolls.Clear();
            RunRoleplay(sender, command, ticket);
        }
        Roll(78);
        Check(rolls.Count == 0 && replies.Single() == ReplyStatus(sender) + "Dice unavailable."
            && sessions[sender.Id].NextGesture == 78, "enabled gestures alone do not authorize dice");
        FileSystem.Data[GestureConfig.Path] = """{"Enabled":true,"AllowDice":true,"CooldownSeconds":17,"Range":80}""";
        Check(gesturePolicy.TryReload(out _), "opt in to private social die");
        Roll(78.25);
        var roll = rolls.Single();
        Check(roll.Recipient == remaining && roll.Sender == sender.Id && roll.Sides == 6 && roll.Face is >= 1 and <= 6
            && recipients.Single() == (sender, sender.Id) && replies.Single() == ReplyStatus(sender) + $"You rolled {roll.Face}."
            && notices.Count == 0 && sessions[sender.Id].NextGesture == 95.25,
            "one host die face matches private sender and exact range peer only");
        const string wait = "Please wait before gesturing again.";
        Roll(78.5, "gesture wave");
        Check(gestures.Count == 0 && replies.Single() == ReplyStatus(sender) + wait, "die blocks gesture during shared cooldown");
        Roll(95.25, "roll 6 6");
        Check(rolls.Count == 0 && replies.Single() == ReplyStatus(sender) + "Unknown command. Enter rp help."
            && sessions[sender.Id].NextGesture == 95.25, "client cannot supply a face or consume the die cooldown");
        Roll(95.5, "gesture wave");
        Check(gestures.Single().Recipient == remaining && sessions[sender.Id].NextGesture == 112.5,
            "gesture reaches only exact boundary peer after die cooldown");
        Roll(112.25);
        Check(rolls.Count == 0 && replies.Single() == ReplyStatus(sender) + wait, "gesture blocks die during shared cooldown");
        additionalPlayers[remaining].Position = new(MathF.BitIncrement(80));
        additionalPlayers[outside].Position = new(80);
        Roll(112.5);
        Check(rolls.Single().Recipient == outside && rolls[0].Face is >= 1 and <= 6
            && replies.Single() == ReplyStatus(sender) + $"You rolled {rolls[0].Face}.",
            "die recomputes range at exact cooldown boundary");
        Roll(129.5, "roll 20");
        Check(rolls.Count == 0 && replies.Single() == ReplyStatus(sender) + "Dice unavailable."
            && sessions[sender.Id].NextGesture == 129.5, "default social dice only allow d6");
        FileSystem.Data[GestureConfig.Path] = """{"Enabled":true,"AllowDice":true,"AllowedDiceSides":[4,20,100],"CooldownSeconds":17,"Range":80}""";
        Check(gesturePolicy.TryReload(out _), "opt in to sized dice");
        Roll(130, "roll 6");
        Check(rolls.Count == 0 && replies.Single() == ReplyStatus(sender) + "Dice unavailable."
            && sessions[sender.Id].NextGesture == 129.5, "removed d6 leaves cooldown intact");
        var now = 131d;
        foreach (var sides in new[] { 4, 20, 100 })
        {
            Roll(now, $"roll {sides}");
            var result = rolls.Single();
            Check(result.Recipient == outside && result.Sender == sender.Id && result.Sides == sides
                && result.Face >= 1 && result.Face <= sides && recipients.Single() == (sender, sender.Id)
                && replies.Single() == ReplyStatus(sender) + $"You rolled {result.Face} on a d{sides}.",
                $"private sized die matches exact nearby recipient d{sides}");
            gestures.Clear();
            Roll(now + 1, "gesture wave");
            Check(gestures.Count == 0 && replies.Single() == ReplyStatus(sender) + wait, "sized die blocks gesture d" + sides);
            now += 17;
        }
        Check(LocalStore.Writes.Count == before && balances.SequenceEqual(Connection.All.Select(p => profiles.Get(p.Id).Balance)),
            "social roll leaves all balances and journal unchanged");
        CloseProfile(sender);
        Roll(now, "roll 20");
        Check(replies.Count == 0 && recipients.Count == 0 && rolls.Count == 0 && notices.Count == 0
            && LocalStore.Writes.Count == before, "retired sender still in roster cannot roll");
    }

    public static void CheckGestures()
    {
        var ids = CivilianGestures.GetAll();
        Check(ids.SequenceEqual(["wave", "nod", "cheer", "bow", "shrug", "clap"]) && ids.All(id => CivilianGestures.IsSupported(id)
            && CivilianGestures.GetPhraseKey(id) == "drn.gesture." + id)
            && ids.Select(CivilianGestures.GetFallback).SequenceEqual(["waves", "nods", "cheers", "bows", "shrugs", "claps"]),
            "fixed civilian gesture IDs and presentation");
        Check(new[] { null, "", "WAVE", "wave ", "custom" }.All(id => !CivilianGestures.IsSupported(id)
            && CivilianGestures.GetPhraseKey(id) == null && CivilianGestures.GetFallback(id) == null),
            "unsupported gesture has no presentation");
        var clock = Time.NowDouble;
        foreach (var enabled in new[] { false, true })
        {
            var manager = Current = new GameManager();
            Game.ActiveScene = manager.Scene;
            manager.Scene.Manager = manager;
            Connection.All.Clear();
            if (enabled) FileSystem.Data[GestureConfig.Path] = """{"Enabled":true,"CooldownSeconds":17,"DisabledGestures":["shrug"]}""";
            else FileSystem.Data.Remove(GestureConfig.Path);
            manager.ExerciseGestures(enabled);
            foreach (var player in Connection.All.ToArray()) manager.CloseProfile(player);
        }
        Connection.All.Clear();
        FileSystem.Data.Remove(GestureConfig.Path);
        Time.NowDouble = clock;
    }
}
