

interface IChatEvent { void OnChatMessage(ChatMessageEvent message); }
sealed class ChatMessageEvent
{
    public Connection Sender;
    public string Message;
    public bool Suppress;
    public Func<Connection,bool> RecipientFilter;
}
sealed partial class Actor
{
    internal Actor Network => this;
    internal Connection Owner { get; set; }
    internal bool IsDestroyed { get; set; }
}
public sealed partial class Scene
{
    internal readonly List<Actor> Players = [];
    internal IEnumerable<T> GetAll<T>() => Players.OfType<T>();
}

public sealed partial class GameManager
{
    private readonly List<(Connection,Guid,Guid,long Seconds)> chatRemaining = [];
    private readonly List<(Connection,Guid,Guid,int,int)> yellAnswers = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveYellAvailability(Guid recipient,Guid request,int range,int remainingMs,bool capture = true) =>
        yellAnswers.Add((Rpc.Recipient,recipient,request,range,remainingMs));
    private readonly List<(Connection,Guid,Guid,int,int,int,int)> chatReachAnswers = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveChatReach(Guid recipient,Guid request,int nearby,int whisper,int yell,int team,bool capture = true) =>
        chatReachAnswers.Add((Rpc.Recipient,recipient,request,nearby,whisper,yell,team));
    private readonly List<(Connection,Guid,Guid,int)> asideWindows = [];
    public static void CheckChat(string example)
    {
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        Current.Scene.Manager = Current;
        var clock = Time.NowDouble;
        FileSystem.Data[EmoteMenuConfig.Path] = """{"Enabled":false,"Choices":{"city.greet":{"Label":"Greet","Action":"waves"}}}""";
        Current.CheckOfflineTimeoutStatus();
        Current.CheckDisabledEmotes();
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        Current.Scene.Manager = Current;
        var choices = new Dictionary<string,object>
        {
            ["city.greet"] = new { Label = "Greet", Action = "waves", FrenchLabel = "Saluer", FrenchAction = "salue" },
            ["city.bow"] = new { Label = "Bow", Action = "bows" }
        };
        for (int i = 3; i <= 12; i++)
            choices[LongEmoteId(i)] = new { Label = new string('L',32), Action = new string('A',80) };
        FileSystem.Data[EmoteMenuConfig.Path] = System.Text.Json.JsonSerializer.Serialize(
            new { Enabled = true, Introduction = new string('I',80), Choices = choices });
        Current.ExerciseChat(example);
        FileSystem.Data.Remove(EmoteMenuConfig.Path);
        Time.NowDouble = clock;
    }

    private static string LongEmoteId(int i) => new string('p',32) + "." + new string('a',30) + $"{i:00}";

    private void CheckEmotePages(Connection english, Connection translated)
    {
        foreach (var french in new[] { false, true })
        {
            var player = french ? translated : english;
            var heading = french ? "Expressions de proximité\n" : "Nearby text emotes\n";
            var suffix = french ? " fr" : "";
            string Line(int i) => $"{i}. /emote{(french ? "fr" : "")} " + (i switch
            {
                1 => french ? "city.greet — Saluer — salue" : "city.greet — Greet — waves",
                2 => "city.bow — Bow — bows",
                _ => $"{LongEmoteId(i)} — {new string('L',32)} — {new string('A',80)}"
            });
            for (var page = 1; page <= 6; page++)
            {
                var body = $"{new string('I',80)} | Page {page}/6 | {Line(page*2-1)} | {Line(page*2)}";
                Check(body.Length <= 512 && ReadEmotes(player, $"emotes {page}" + suffix) == heading + body,
                    "complete private emote page " + page + suffix);
                if (page == 1) Check(ReadEmotes(player, "emotes" + suffix) == heading + body, "default emote page" + suffix);
            }
            for (var i = 1; i <= 12; i++)
            {
                var prior = (readerCalls.Count, replies.Count, notices.Count, sessions[player.Id].LastChatAt);
                Check(DarkRPNext.Api.Rp.Emotes.TryGetAt(Scene, i, french, out var id, out var label, out var action)
                    && $"{i}. /emote{(french ? "fr" : "")} {id} — {label} — {action}" == Line(i)
                    && prior == (readerCalls.Count, replies.Count, notices.Count, sessions[player.Id].LastChatAt),
                    "SDK ordered silent emote lookup " + i + suffix);
                Check(ReadEmotes(player, $"emotepreview {i}" + suffix) == heading + Line(i), "private emote preview " + i + suffix);
            }
        }
        foreach (var index in new[] { 0, 13 })
            Check(!DarkRPNext.Api.Rp.Emotes.TryGetAt(Scene, index, false, out var id, out var label, out var action)
                && id == null && label == null && action == null, "SDK ordered emote outside menu " + index);
        foreach (var invalid in new[] { "emotes 7", "emotes 01", "emotepreview 0", "emotepreview 13" })
            Check(ReadEmotes(english, invalid) == "No text emotes available.", "invalid emote index " + invalid);
        var replacement = new Connection { Id = english.Id, SteamId = english.SteamId };
        Connection.All.Remove(english);
        Connection.All.Add(replacement);
        Check(ReadEmotes(english, "emotes 2") == null && ReadEmotes(replacement, "emotepreview 1 fr") == null,
            "stale emote reader and replacement denied");
        Connection.All.Remove(replacement);
        Connection.All.Add(english);
    }

    private string ReadEmotes(Connection player, string command)
    {
        Time.NowDouble++;
        return CaptureRead(player, () => RunRoleplay(player, command, Guid.Empty));
    }

    private static bool EmoteMatches(Scene scene, string id, bool french, string label = null, string action = null) =>
        DarkRPNext.Api.Rp.Emotes.TryGet(scene, id, french, out var title, out var text) == (label != null)
        && label == title && action == text;

    private void CheckOfflineTimeoutStatus()
    {
        var host = new Connection { IsHost = true };
        const string path = ChatTimeoutConfig.Path;
        const long key = 76561198000000809;
        const string account = "76561198000000809";
        const string until = "2099-01-01T00:00:00Z";
        var at = new DateTimeOffset(2099,1,1,0,0,0,TimeSpan.Zero);
        Check(!Connection.All.Any(c => c.SteamId == key),"timeout inspection fixture account is offline");
        void Status(string file,string effective = "inactive",string temporary = "inactive",bool canShorten = false)
        {
            var logs = Log.Lines.Count;
            var actions = temporary == "inactive" ? "" :
                $" · Temporary pause: shorten {(canShorten ? "yes" : "no")}, extend no (maximum 60 min)";
            var before = (chatTimeouts.SnapshotState,chatTimeouts.Inspect(key,at.AddMinutes(-1)),replies.Count,notices.Count);
            ChatTimeoutStatus(owner,account);
            Check(Log.Lines.Count == logs,"nonhost cannot inspect pause status");
            ChatTimeoutStatus(host,account);
            Check(Log.Lines.Count == logs + 1 && Log.Lines.Last() ==
                $"Public chat UTC · Temporary {temporary} · File {file} · Effective now {effective}{actions}"
                && before == (chatTimeouts.SnapshotState,chatTimeouts.Inspect(key,at.AddMinutes(-1)),replies.Count,notices.Count),
                "offline status has fixed anonymous output without mutation " + file);
        }
        void PausePage(int page,params string[] expected) => VerifyPauseList(ListChatPauses,page,expected);
        void VerifyPauseList(Action<Connection,int> list,int page,params string[] expected)
        {
            var offset = Log.Lines.Count;
            var state = (replies.Count,notices.Count,chatTimeouts.SnapshotState,chatPauseNumbers.Count);
            list(owner,page);
            Check(Log.Lines.Count == offset,"pause list requires host");
            list(host,page);
            Check(Log.Lines.Skip(offset).SequenceEqual(expected)
                && state == (replies.Count,notices.Count,chatTimeouts.SnapshotState,chatPauseNumbers.Count),
                "private operator pause list page " + page);
        }
        VerifyPauseList(ListChatPauseHistory,1,"No temporary public chat pause changes this session.");
        var historyLog = Log.Lines.Count;
        try
        {
            Application.IsDedicatedServer = false;
            ListChatPauseHistory(host);
            Application.IsDedicatedServer = true;
            Networking.IsHost = false;
            ListChatPauseHistory(host);
            Check(Log.Lines.Count == historyLog,"pause history requires both dedicated and host authority");
        }
        finally { Application.IsDedicatedServer = Networking.IsHost = true; }
        PausePage(1,"No active temporary public chat pauses. New pause maximum 60 min.");
        FileSystem.Data[path] = "{";
        Status("unavailable (not loaded)");
        Check(!chatTimeouts.TryReload(out _),"bad initial timeout file");
        Status("unavailable (load failed, no accepted list)");
        VerifyPauseList(ListOverlappingChatPauses,1,"Cannot check overlaps. File unavailable (load failed, no accepted list).");
        FileSystem.Data.Remove(path);
        Check(chatTimeouts.TryReload(out _),"absent timeout file");
        Status("inactive (optional file absent at load)");
        FileSystem.Data[path] = "{}";
        Check(chatTimeouts.TryReload(out _),"empty timeout file");
        Status("inactive");
        FileSystem.Data[path] = """{"76561198000000809":"2099-01-01T00:00:00Z"}""";
        Check(chatTimeouts.TryReload(out _),"load future operator deadline");
        // Reverse insertion order, with one expired entry in the middle of the host numbering.
        var sample = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()-20);
        for (int number = 10; number >= 1; number--)
        {
            var accountKey = key + 10 - number;
            chatPauseNumbers.Add(accountKey,number);
            Check(chatTimeouts.TryPause(accountKey,number == 4 ? 1 : 2,
                number == 4 ? sample.AddMinutes(-1) : number == 10 ? sample.AddSeconds(-5) : sample),"seed offline temporary pause");
        }
        string PauseRow(int n) => $"Pause #{n} · 2 min remaining · File " + (n == 10 ? "timeout would remain after manual resume until " + until : "inactive");
        PausePage(1,["Temporary public chat pauses · 9 active · Page 1/2 · New pause maximum 60 min", .. new[] {1,2,3,5,6,7,8,9}.Select(PauseRow)]);
        PausePage(2,"Temporary public chat pauses · 9 active · Page 2/2 · New pause maximum 60 min",PauseRow(10));
        VerifyPauseList(ListExpiringChatPauses,1,["Temporary public chat pauses · 9 active · Page 1/2 · New pause maximum 60 min",
            .. new[] {10,1,2,3,5,6,7,8}.Select(PauseRow)]);
        VerifyPauseList(ListExpiringChatPauses,2,"Temporary public chat pauses · 9 active · Page 2/2 · New pause maximum 60 min",PauseRow(9));
        VerifyPauseList(ListExpiringChatPauses,3,"Choose a pause list page from 1 to 2.");
        const string overlaps = "Temporary public chat pauses with file timeouts";
        const string laterFile = " · File expires later than the temporary pause";
        VerifyPauseList(ListOverlappingChatPauses,1,$"{overlaps} · 1 active · Page 1/1 · New pause maximum 60 min",PauseRow(10)+laterFile);
        var priorTimeouts = FileSystem.Data[path];
        var deadlines = Enumerable.Range(1,10).ToDictionary(n => key+10-n,
            n => ChatDeadline(sample.AddSeconds(n == 1 ? 90 : n == 2 ? 120 : 150)));
        FileSystem.Data[path] = System.Text.Json.JsonSerializer.Serialize(deadlines);
        Check(chatTimeouts.TryReload(out _),"load overlapping offline deadlines");
        string OverlapRow(int n) => $"Pause #{n} · 2 min remaining · File timeout would remain after manual resume until {deadlines[key+10-n]}"
            + (n == 1 ? " · File expires earlier than the temporary pause" : n == 2 ? " · Both expire together" : laterFile);
        VerifyPauseList(ListOverlappingChatPauses,1,[$"{overlaps} · 9 active · Page 1/2 · New pause maximum 60 min",
            .. new[] {1,2,3,5,6,7,8,9}.Select(OverlapRow)]);
        VerifyPauseList(ListOverlappingChatPauses,2,$"{overlaps} · 9 active · Page 2/2 · New pause maximum 60 min",OverlapRow(10));
        FileSystem.Data[path] = "{";
        Check(!chatTimeouts.TryReload(out _),"failed overlap reload retains deadlines");
        VerifyPauseList(ListOverlappingChatPauses,2,$"{overlaps} · 9 active · Page 2/2 · New pause maximum 60 min",
            OverlapRow(10).Replace(laterFile," (reload failed, last valid list retained)"+laterFile));
        FileSystem.Data[path] = """{"76561198000000809":"2000-01-01T00:00:00Z"}""";
        Check(chatTimeouts.TryReload(out _),"load expired file deadline");
        VerifyPauseList(ListOverlappingChatPauses,1,"No active temporary pauses overlap a file timeout.");
        FileSystem.Data[path] = priorTimeouts;
        Check(chatTimeouts.TryReload(out _),"restore single overlap before operator actions");
        foreach (var invalid in new[] { 0,3,int.MaxValue }) PausePage(invalid,"Choose a pause list page from 1 to 2.");
        var previewOffset = Log.Lines.Count;
        var previewState = (chatTimeouts.Inspect(key,sample),chatPauseNumbers[key],replies.Count,notices.Count);
        CheckChatResume(owner,"10");
        CheckChatDuration(owner,"10",1);
        Check(Log.Lines.Count == previewOffset,"nonhost cannot preview pause changes");
        CheckChatResume(host,"1");
        CheckChatDuration(host,"10",0);
        CheckChatDuration(host,"10",60);
        CheckChatResume(host,"010");
        CheckChatDuration(host,"4",1);
        Check(Log.Lines.Skip(previewOffset).SequenceEqual(new[] {
            "Resume preview · No active public chat timeout would remain. · File UTC inactive",
            "Preview unavailable. Choose 1 to 60 whole minutes from now.",
            "Extension unavailable. Requires loaded chat settings and one active player with a current profile.",
            "Enter the exact pause number without # from rp_chat_pause_list.",
            "Pause no longer current. Check rp_chat_pause_list." }),"offline pause previews enforce number, duration and admission");
        CheckChatDuration(host,"10",1);
        Check(Log.Lines.Last().StartsWith("Preview UTC · Temporary pause would shorten · Proposed ")
            && Log.Lines.Last().EndsWith($" · File {until} · Effective if applied {until}"),
            "shortening preview does not override a longer accepted file deadline");
        CheckChatResume(host,"10");
        Check(Log.Lines.Last().StartsWith("Resume preview · Public chat timeout would remain for ")
            && Log.Lines.Last().EndsWith($" s. · File UTC {until}")
            && previewState == (chatTimeouts.Inspect(key,sample),chatPauseNumbers[key],replies.Count,notices.Count),
            "preview keeps original number, deadlines and private feedback unchanged");
        var resumeOffset = Log.Lines.Count;
        ResumeChatNumber(owner,"10");
        foreach (var invalid in new[] { "#10","010","0" }) ResumeChatNumber(host,invalid);
        ResumeChatNumber(host,"4");
        Check(Log.Lines.Skip(resumeOffset).SequenceEqual(Enumerable.Repeat(
                "Enter the exact pause number without # from rp_chat_pause_list.",3)
                .Append("Pause no longer current. Check rp_chat_pause_list."))
            && chatTimeouts.Inspect(key,DateTimeOffset.UtcNow).Temporary.HasValue,
            "only the host with a current canonical number can remove the pause");
        ResumeChatNumber(host,"10");
        var afterResume = chatTimeouts.Inspect(key,DateTimeOffset.UtcNow);
        Check(Log.Lines.Last() == "Temporary chat pause removed. File timeouts still apply."
            && afterResume.Temporary == null && afterResume.File == at && afterResume.Effective == at,
            "resuming the listed number preserves the loaded UTC deadline");
        ResumeChatNumber(host,"10");
        Check(Log.Lines.Last() == "Pause no longer current. Check rp_chat_pause_list."
            && chatTimeouts.Inspect(key,DateTimeOffset.UtcNow) == afterResume,"retired pause number has no effect");
        PausePage(1,["Temporary public chat pauses · 8 active · Page 1/1 · New pause maximum 60 min", .. new[] {1,2,3,5,6,7,8,9}.Select(PauseRow)]);
        PausePage(2,"Choose a pause list page from 1 to 1.");
        foreach (var offline in chatPauseNumbers.Keys.ToArray()) ResumeChat(host,offline.ToString());
        PausePage(1,"No active temporary public chat pauses. New pause maximum 60 min.");
        lastChatPauseNumber = Math.Max(lastChatPauseNumber,10);
        var originalNumber = ++lastChatPauseNumber;
        chatPauseNumbers.Add(key,originalNumber);
        var start = DateTimeOffset.UtcNow;
        Check(chatTimeouts.TryPause(key,3,start) && !chatTimeouts.TryShorten(key,3,start),
            "equal duration cannot shorten the original deadline");
        var originalDeadline = chatTimeouts.Inspect(key,start);
        var priorHistoryCount = chatPauseHistory.Count;
        Status(until,until,start.AddMinutes(3).ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
            System.Globalization.CultureInfo.InvariantCulture),canShorten:true);
        foreach (var minutes in new[] { 0,3,61 })
        {
            ShortenChatNumber(host,originalNumber.ToString(),minutes);
            Check(Log.Lines.Last() == "Choose 1 to 60 minutes strictly below the remaining temporary pause."
                && chatPauseNumbers[key] == originalNumber && chatTimeouts.Inspect(key,start) == originalDeadline,
                "invalid or longer pause preserves the original number and deadlines");
        }
        ShortenChatNumber(host,originalNumber.ToString(),1);
        var rotated = chatPauseNumbers[key];
        var shortened = chatTimeouts.Inspect(key,start);
        Check(chatPauseHistory.Count == priorHistoryCount + 1 && chatPauseHistory.Last().Action == PauseAction.Shorten
            && chatPauseHistory.Last().Number == rotated && chatPauseHistory.Last().Deadline == shortened.Temporary,
            "only the successful offline shorten records its replacement number and deadline");
        Check(rotated > originalNumber && shortened.Temporary >= start.AddMinutes(1)
            && shortened.Temporary <= DateTimeOffset.UtcNow.AddMinutes(1) && shortened.Temporary < originalDeadline.Temporary
            && shortened.File == at && shortened.Effective == at,"shortening rotates only the temporary pause");
        Status(until,until,shortened.Temporary.Value.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
            System.Globalization.CultureInfo.InvariantCulture));
        ResumeChatNumber(host,originalNumber.ToString());
        ShortenChatNumber(host,originalNumber.ToString(),1);
        Check(Log.Lines.TakeLast(2).All(line => line == "Pause no longer current. Check rp_chat_pause_list.")
            && chatTimeouts.Inspect(key,start) == shortened,"old number can neither clear nor change the shortened pause");
        var offlineEdits = (replies.Count,notices.Count);
        ExtendChatNumber(host,rotated.ToString(),60);
        Check(Log.Lines.Last() == "Expected one active player with a current profile."
            && chatPauseNumbers[key] == rotated && chatTimeouts.Inspect(key,start) == shortened
            && offlineEdits == (replies.Count,notices.Count),"offline extension cannot change the reviewed pause");
        ResumeChatNumber(host,rotated.ToString());
        Check(chatTimeouts.Inspect(key,start) == (at,(DateTimeOffset?)null,at),"new number clears only the temporary layer");
        Check(chatPauseHistory.Count == priorHistoryCount + 2 && chatPauseHistory.Last().Action == PauseAction.Resume
            && chatPauseHistory.Last().Number == rotated && chatPauseHistory.Last().Deadline == shortened.Temporary,
            "stale references and failed extension leave only the successful offline resume");
        var historyRows = new List<string>();
        for (var n = 1; n <= 33; n++)
        {
            var number = 1000L + n;
            var issuedAt = DateTimeOffset.UtcNow;
            Check(chatTimeouts.TryPause(key,1,issuedAt),"seed offline pause for bounded history");
            chatPauseNumbers.Add(key,number);
            ResumeChatNumber(host,number.ToString());
            var entry = chatPauseHistory.Last();
            Check(entry.Number == number && entry.Action == PauseAction.Resume && entry.Deadline == issuedAt.AddMinutes(1),
                "history records the removed deadline once");
            historyRows.Insert(0,$"{ChatDeadline(entry.At)} · Resume #{number} · Removed deadline {ChatDeadline(entry.Deadline)}");
        }
        var retainedEdits = chatPauseHistory.ToArray();
        Check(retainedEdits.Length == 32 && retainedEdits[0].Number == 1002,"only the latest 32 successful edits remain");
        for (var page = 1; page <= 4; page++)
            VerifyPauseList(ListChatPauseHistory,page,[$"Temporary public chat pause history · 32 changes · Page {page}/4 · Newest first (UTC)",
                .. historyRows.Skip((page-1)*8).Take(8)]);
        VerifyPauseList(ListChatPauseHistory,5,"Choose a pause history page from 1 to 4.");
        foreach (var malformed in new[] { "", "01002", "#1002", "1002 ", "0", "9223372036854775808" })
            VerifyPauseList((caller,page) => ListChatPauseHistory(caller,page,malformed),1,
                "Enter an exact pause history number without # or leading zeros.");
        VerifyPauseList((caller,page) => ListChatPauseHistory(caller,page,"1001"),1,
            "No retained history for that pause number.");
        VerifyPauseList((caller,page) => ListChatPauseHistory(caller,page,"1002"),1,
            "Temporary public chat pause history · 1 changes · Page 1/1 · Newest first (UTC) · Resumed",historyRows[31]);
        VerifyPauseList((caller,page) => ListChatPauseHistory(caller,page,"1002"),2,
            "Choose a pause history page from 1 to 1.");
        Check(chatPauseHistory.SequenceEqual(retainedEdits),"operator paging cannot edit pause history");
        Check(chatTimeouts.TryPause(key,1,at.AddMinutes(-2)),"shorter temporary pause");
        Status(until,until,"2098-12-31T23:59:00Z");
        Check(chatTimeouts.TryPause(key,2,at.AddMinutes(-1)),"longer temporary pause");
        FileSystem.Data.Remove(path);
        Check(!chatTimeouts.TryReload(out _),"retain file after deletion");
        Status(until + " (reload failed, last valid list retained)","2099-01-01T00:01:00Z","2099-01-01T00:01:00Z");
        var exact = chatTimeouts.Inspect(key,at);
        Check(exact.File == null && exact.Effective == at.AddMinutes(1)
            && chatTimeouts.Inspect(key,at.AddMinutes(1)).Effective == null,"each deadline expires independently at equality");
    }

    private void CheckDisabledEmotes()
    {
        Connection.All.Clear();
        Connection.All.Add(owner);
        actor.Owner = owner;
        Scene.Players.Add(actor);
        Check(OpenProfile(owner) && ReadEmotes(owner, "emotes") == "No text emotes available."
            && ReadEmotes(owner, "emotes fr") == "Aucune expression disponible.", "disabled emote menu replies privately");
        Check(ReadEmotes(owner, "emotes 6") == "No text emotes available."
            && ReadEmotes(owner, "emotepreview 12 fr") == "Aucune expression disponible.", "disabled emote pages and previews");
        Check(EmoteMatches(Scene, "city.greet", false), "disabled emote SDK lookup returns no text");
        var disabled = new ChatMessageEvent { Sender = owner, Message = "/emote city.greet" };
        ((IChatEvent)this).OnChatMessage(disabled);
        Check(disabled.Suppress && sessions[owner.Id].LastChatAt == null, "disabled emote cannot relay as plain chat");
        CloseProfile(owner);
    }

    private void CheckBulletin(Connection caller)
    {
        const string body = "Market open. rp_pay_confirm 0123456789abcdef0123456789abcdef";
        var writes = LocalStore.Writes.Count;
        string Read(string command = "bulletin")
        {
            Time.NowDouble++;
            return CaptureRead(caller, () => RunRoleplay(caller, command, Guid.Empty));
        }

        FileSystem.Data.Remove(CityBulletinConfig.Path);
        Check(Read() == "No city announcement available." && readerCalls.Count == 0,
            "missing bulletin returns only a private unavailable reply");
        const string french = "Marché ouvert. rp_pay_confirm 0123456789abcdef0123456789abcdef";
        Check(Read("bulletin fr") == "Aucune annonce municipale disponible.", "missing French announcement is private");
        FileSystem.Data[CityBulletinConfig.Path] = $$"""{"Enabled":true,"Message":"{{body}}","FrenchMessage":"{{french}}"}""";
        Check(cityBulletin.TryReload(out _) && Read("bulletin fr") == "Annonce municipale\n" + french,
            "French bulletin goes to requester reader only");
        FileSystem.Data[CityBulletinConfig.Path] = """{"Enabled":true,"Message":"Changed","FrenchMessage":""}""";
        Check(!cityBulletin.TryReload(out _) && Read() == "City announcement\n" + body
            && Read("bulletin fr") == "Annonce municipale\n" + french, "invalid translation retains both announcements");
        FileSystem.Data[CityBulletinConfig.Path] = $$"""{"Enabled":true,"Message":"{{body}}"}""";
        Check(cityBulletin.TryReload(out _) && Read("bulletin fr") == "Annonce municipale\n" + body
            && notices.Count == 0 && LocalStore.Writes.Count == writes,
            "bulletin remains literal in one private reader without ordinary reply or broadcast");
        FileSystem.Data.Remove(CityBulletinConfig.Path);
    }

    private Action onEventReply;
    partial void AfterReply()
    {
        var callback = onEventReply;
        onEventReply = null;
        callback?.Invoke();
    }

    private void CheckCityEvent(Connection host, Connection caller, Connection peer, Connection fourth)
    {
        const string path = CityEventConfig.Path;
        const string none = "No current city event.";
        const string bilingual = """{"Enabled":true,"DurationSeconds":30,"Message":"Market","FrenchMessage":"Marché"}""";
        const string fallback = """{"Enabled":true,"DurationSeconds":30,"Message":"Harbor"}""";
        var writes = LocalStore.Writes.Count;
        var clock = RealTime.NowDouble;
        string Read(Connection who, string action = "event")
        {
            Time.NowDouble++;
            return CaptureRead(who, () => RunRoleplay(who, action, Guid.Empty));
        }
        void InspectEvent(string expected)
        {
            var offset = Log.Lines.Count;
            var outputBefore = (readerCalls.Count,replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count);
            var state = (cityEvent,eventStarted,lastEventSample,selectedVolunteer,volunteerDrawComplete);
            var seats = eventAttendees.ToArray();
            var queue = eventWaitlist.ToArray();
            var willingBefore = eventVolunteers.ToArray();
            var languages = eventWaitLanguages.ToArray();
            CityEventStatus(peer);
            Check(Log.Lines.Count == offset,"event status is host-only");
            CityEventStatus(host);
            Check(Log.Lines.Skip(offset).Single() == expected
                && outputBefore == (readerCalls.Count,replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count)
                && state == (cityEvent,eventStarted,lastEventSample,selectedVolunteer,volunteerDrawComplete)
                && eventAttendees.SetEquals(seats) && eventWaitlist.SequenceEqual(queue)
                && eventVolunteers.SequenceEqual(willingBefore) && eventWaitLanguages.SequenceEqual(languages),
                "anonymous host status leaves event, queue and volunteer selection unchanged " + expected);
        }
        RealTime.NowDouble = 100.25;
        var promotions = new CityEventConfig();
        var alertPolicy = bilingual.Replace("{", "{\"MaxAttendees\":1,\"WaitlistCapacity\":2,\"NotifyPromotions\":true,");
        FileSystem.Data[path] = alertPolicy;
        Check(promotions.TryReload(out _) && promotions.NotifyPromotions, "event promotion notices explicitly enabled");
        FileSystem.Data[path] = alertPolicy.Replace("\"WaitlistCapacity\":2", "\"WaitlistCapacity\":0");
        Check(!promotions.TryReload(out _) && promotions.NotifyPromotions && promotions.WaitlistCapacity == 2,
            "notification without waitlist retains previous event settings");
        FileSystem.Data[path] = bilingual;
        Check(promotions.TryReload(out _) && !promotions.NotifyPromotions, "omission disables promotion notices");
        Check(Read(caller) == none && Read(peer, "event fr") == "Aucun événement en cours.",
            "city event configuration alone never activates");
        StartCityEvent(caller);
        Check(Read(peer) == none, "player cannot start city event");
        InspectEvent("City event idle.");
        var sent = (readerCalls.Count, replies.Count);
        Check(typeof(DarkRPNext.Api.CityEventInfo).GetProperties().Select(p => p.Name).Order()
            .SequenceEqual(["Message", "RemainingSeconds"]), "city event SDK exposes text and time only");
        StartCityEvent(host);
        Check(sent == (readerCalls.Count, replies.Count) && notices.Count == 0, "city event starts silently");
        InspectEvent("City event active · 30 s left · Attending 0/0 · Waiting 0/0 · Willing 0 · Draw disabled.");
        Check(Read(caller) == "City event\nMarket (30s)" && Read(peer, "event fr") == "Événement en ville\nMarché (30s)",
            "city event reaches only the requesting reader in either language");
        bool Venue(Scene scene, bool french, string expected) =>
            DarkRPNext.Api.Rp.CityEvents.TryGetVenue(scene, french, out var text) == (expected != null) && text == expected;
        const string noVenue = "No event venue available.";
        Check(Venue(Scene, false, null) && Read(peer, "eventvenue") == noVenue, "city event missing venue");
        const string unavailable = "Event attendance unavailable.";
        Check(Read(caller, "eventjoin") == unavailable && Read(peer, "eventstatus") == unavailable,
            "city event default zero permits reading only");
        FileSystem.Data[path] = fallback;
        RealTime.NowDouble += 1.25;
        StartCityEvent(host);
        StopCityEvent(peer);
        Check(Read(peer, "event fr") == "Événement en ville\nMarché (29s)", "active city event resists overwrite and player stop");
        StopCityEvent(host);
        Check(Read(caller) == none, "host stops city event");
        StartCityEvent(host);
        Check(Read(caller, "event fr") == "Événement en ville\nHarbor (30s)", "city event fallback keeps localized heading");
        StopCityEvent(host);
        FileSystem.Data[path] = """{"Enabled":true,"Message":"Bad","DurationSeconds":29}""";
        StartCityEvent(host);
        Check(Read(peer) == none, "invalid city event start never reuses prior snapshot");
        FileSystem.Data[path] = bilingual;
        var start = RealTime.NowDouble;
        StartCityEvent(host);
        var replacement = new Connection { Id = caller.Id, SteamId = caller.SteamId };
        Connection.All.Remove(caller);
        Connection.All.Add(replacement);
        Check(Read(caller) == null && Read(replacement) == null, "same-ID caller replacement cannot inherit city event reader");
        Connection.All.Remove(replacement);
        Connection.All.Add(caller);
        RealTime.NowDouble = Math.BitDecrement(start + 30);
        Check(!DarkRPNext.Api.Rp.CityEvents.TryGet(new Scene(), false, out var foreign) && foreign == null
            && DarkRPNext.Api.Rp.CityEvents.TryGet(Scene, false, out var final)
            && final == new DarkRPNext.Api.CityEventInfo("Market", 1), "city event SDK current scene final second");
        Check(Read(peer) == "City event\nMarket (1s)", "city event final fraction rounds up");
        RealTime.NowDouble = start + 30;
        Check(!DarkRPNext.Api.Rp.CityEvents.TryGet(Scene, false, out var expired) && expired == null,
            "city event SDK exact expiry");
        Check(Read(caller) == none, "city event expires at exact deadline");
        StartCityEvent(host);
        RealTime.NowDouble += 5;
        Check(Read(caller) == "City event\nMarket (25s)", "fresh city event after expiry");
        RealTime.NowDouble--;
        Check(Read(caller) == none, "rollback retires city event");
        RealTime.NowDouble += 2;
        Check(Read(peer) == none, "corrected clock cannot restore retired city event");
        const string attending = "Event attendance: 1/1. You are attending.";
        const string vacant = "Event attendance: 0/1. You are not attending.";
        FileSystem.Data[path] = bilingual.Replace("{", "{\"MaxAttendees\":1,");
        StartCityEvent(host);
        Check(Read(caller, "eventjoin") == attending && Read(caller, "eventjoin") == attending
            && Read(peer, "eventjoin") == "Event full (1/1)."
            && Read(peer, "eventstatus") == "Event attendance: 1/1. You are not attending.",
            "city event one seat is idempotent and private");
        Check(Read(peer, "eventwait") == "Event waitlist unavailable.", "city event default waitlist disabled");
        const string frenchSeat = "Participation à l’événement — 1/1. Vous participez.";
        const string frenchOut = "Participation à l’événement — 1/1. Vous ne participez pas.";
        Check(Read(caller, "eventstatus fr") == frenchSeat && Read(peer, "eventjoin fr") == "Événement complet (1/1)."
            && Read(peer, "eventwait fr") == "Liste d’attente indisponible." && Read(peer, "eventleave fr") == frenchOut,
            "French attendance status, full, unavailable wait and leave are private");
        Check(Read(caller, "volunteer") == "Event volunteering unavailable."
            && Read(caller, "volunteerstatus") == "Event volunteering unavailable." && Read(caller, "eventstatus") == attending,
            "volunteer draw disabled by default even for seated caller");
        foreach (var french in new[] { false, true })
        {
            var prior = (readerCalls.Count, replies.Count);
            Check(DarkRPNext.Api.Rp.CityEvents.TryGet(Scene, french, out var info)
                && info.Message == (french ? "Marché" : "Market") && info.RemainingSeconds == 30
                && prior == (readerCalls.Count, replies.Count)
                && Read(peer, french ? "event fr" : "event") == (french ? "Événement en ville" : "City event")
                    + $"\n{info.Message} ({info.RemainingSeconds}s)", "city event SDK private reader parity French=" + french);
        }
        Check(Read(caller, "eventstatus") == attending && Read(peer, "eventjoin") == "Event full (1/1).",
            "city event SDK reads leave membership intact");
        Check(Read(caller, "eventleave") == vacant && Read(peer, "eventjoin") == attending,
            "city event leave releases only seat");
        CloseProfile(peer);
        Check(OpenProfile(peer) && Read(peer, "eventstatus") == vacant && Read(caller, "eventjoin") == attending,
            "city event recycled connection starts without previous seat");
        StopCityEvent(host);
        StartCityEvent(host);
        Check(Read(caller, "eventstatus") == vacant, "city event restart clears seats");
        Connection.All.Remove(caller);
        Connection.All.Add(replacement);
        Check(Read(caller, "eventjoin") == null && Read(replacement, "eventjoin") == null
            && Read(peer, "eventstatus") == vacant, "city event stale sessions cannot take seats");
        Connection.All.Remove(replacement);
        Connection.All.Add(caller);
        StopCityEvent(host);
        FileSystem.Data[path] = """{"Enabled":false,"Message":"Market","MaxAttendees":1,"Venue":"Dock"}""";
        StartCityEvent(host);
        Check(Read(caller, "eventjoin") == unavailable && Read(peer) == none && Venue(Scene, false, null),
            "city event disabled despite capacity and venue");
        const string first = "Event attendance: 1/1. Your waitlist position: 1.";
        const string second = "Event attendance: 1/1. Your waitlist position: 2.";
        const string outside = "Event attendance: 1/1. You are not attending.";
        FileSystem.Data[path] = bilingual.Replace("{", "{\"MaxAttendees\":1,\"WaitlistCapacity\":2,\"Venue\":\"Dock\",");
        StartCityEvent(host);
        Check(Read(peer, "eventwait") == "Space available. Join the event directly."
            && Read(caller, "eventjoin") == attending && Read(owner, "eventjoin") == "Event full (1/1)."
            && Read(owner, "eventstatus") == outside, "city event rejected join never queues");
        Check(Read(peer, "eventwait") == first && Read(owner, "eventwait") == second
            && Read(caller, "eventleave") == outside && Read(caller, "eventjoin") == "Event full (1/1)."
            && Read(peer, "eventstatus") == attending && Read(owner, "eventstatus") == first,
            "city event FIFO promotion precedes competing rejoin");
        Check(Read(owner, "eventwait") == first && Read(caller, "eventwait") == second
            && Read(owner, "eventleave") == outside && Read(caller, "eventstatus") == first
            && Read(owner, "eventwait") == second, "city event waitlist deduplicates and cancellation releases position");
        CloseProfile(caller);
        Check(OpenProfile(caller) && Read(caller, "eventstatus") == outside && Read(owner, "eventstatus") == first,
            "city event waitlist discards recycled session before promotion");
        StopCityEvent(host);
        StartCityEvent(host);
        Check(Read(owner, "eventstatus") == vacant && Read(peer, "eventstatus") == vacant,
            "city event restart clears waitlist and attendance");
        Check(Read(caller, "eventjoin") == attending && Read(peer, "eventwait") == first
            && Read(peer, "eventvenue") == "Event venue\nDock", "city event fresh waitlist before expiry");
        var priorOutput = (replies.Count, readerCalls.Count);
        Connection.All.Remove(caller);
        Check(Venue(Scene, true, "Dock") && eventAttendees.SetEquals([sessions[caller.Id]])
            && eventWaitlist.SequenceEqual([sessions[peer.Id]]) && priorOutput == (replies.Count, readerCalls.Count),
            "city event SDK venue fallback neither prunes nor promotes during transient departure");
        Connection.All.Add(caller);
        RealTime.NowDouble += 30;
        Check(Venue(Scene, false, null) && Read(peer, "eventstatus") == unavailable, "city event waitlist expires at deadline");
        StartCityEvent(host);
        Check(Read(peer, "eventvenue") == "Event venue\nDock" && Read(peer, "eventstatus") == vacant
            && Read(caller, "eventstatus") == vacant, "city event same venue never restores expired seats or waitlist");
        StopCityEvent(host);
        FileSystem.Data[path] = bilingual.Replace("{", "{\"MaxAttendees\":1,\"Venue\":\"Dock\",\"FrenchVenue\":\"Quai\",");
        StartCityEvent(host);
        FileSystem.Data[path] = fallback.Replace("{", "{\"Venue\":\"Gate\",");
        Check(Venue(new Scene { Manager = this }, false, null), "city event SDK venue denies unrelated scene with same manager");
        Application.IsDedicatedServer = false;
        Check(Venue(Scene, false, null), "city event SDK venue denies listen host");
        Application.IsDedicatedServer = true;
        Networking.IsHost = false;
        Check(Venue(Scene, false, null), "city event SDK venue denies nonhost");
        Networking.IsHost = true;
        Check(Venue(Scene, false, "Dock") && Venue(Scene, true, "Quai"), "city event SDK venue uses current bilingual snapshot");
        Check(Read(peer, "eventjoin") == attending && Read(caller, "eventvenue") == "Event venue\nDock"
            && Read(peer, "eventvenue fr") == "Lieu de rendez-vous\nQuai"
            && Read(peer, "eventstatus") == attending && Read(caller, "eventstatus") == outside,
            "city event venue uses active snapshot without attendance change");
        StopCityEvent(host);
        Check(Read(peer, "eventvenue") == noVenue, "city event stopped venue unavailable");
        var previousVenue = FileSystem.Data[path];
        FileSystem.Data[path] = alertPolicy;
        StartCityEvent(host);
        const string promoted = "Une place s’est libérée. Vous participez à l’événement.";
        Check(Read(caller, "eventjoin fr") == frenchSeat && Read(owner, "eventwait") == first
            && Read(peer, "eventwait fr") == "Participation à l’événement — 1/1. Votre position sur la liste d’attente est 2.",
            "opt-in event records distinct waiting languages");
        Connection.All.Remove(owner);
        var beforePromotion = replies.Count;
        Time.NowDouble++;
        RunRoleplay(caller, "eventleave fr", Guid.Empty);
        Connection.All.Add(owner);
        Check(replies.Skip(beforePromotion).SequenceEqual([ReplyStatus(peer) + promoted, ReplyStatus(caller) + frenchOut])
            && recipients.TakeLast(2).SequenceEqual([(peer,peer.Id), (caller,caller.Id)])
            && Read(peer, "eventstatus") == attending && Read(owner, "eventstatus") == outside,
            "skip departed waiter and notify first eligible once in original language");
        Check(Read(owner,"eventwait") == first,"returning player explicitly joins the waitlist");
        var promotedAdmission = sessions[owner.Id];
        var promotionOutput = (replies.Count,recipients.Count);
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,owner) && eventAttendees.SetEquals([promotedAdmission])
                && eventWaitlist.Count == 0 && !eventWaitLanguages.ContainsKey(promotedAdmission),
                "promotion consumes the exact admission's waiting entry before notification");
            sessions[owner.Id] = new Session { Owner = owner };
        };
        try
        {
            Time.NowDouble++;
            RunRoleplay(peer,"eventleave",Guid.Empty);
            Check(!ReferenceEquals(sessions[owner.Id],promotedAdmission) && Rpc.Recipient == null
                && replies.Skip(promotionOutput.Item1).Single() == ReplyStatus(peer) + outside
                && recipients.Skip(promotionOutput.Item2).Single() == (peer,peer.Id),
                "replaced waiter gets no promotion notice while the departing attendee receives one response");
            Check(Read(peer,"eventstatus") == vacant && eventAttendees.Count == 0 && eventWaitlist.Count == 0,
                "refresh retires the old seat without promoting the replacement");
        }
        finally { Rpc.OnNextRecipient = null; sessions[owner.Id] = promotedAdmission; }
        Check(Read(owner,"eventstatus") == vacant && replies.Count == promotionOutput.Item1 + 3,
            "restoring the original admission cannot replay a consumed promotion");
        StopCityEvent(host);
        FileSystem.Data[path] = alertPolicy.Replace("\"MaxAttendees\":1", "\"MaxAttendees\":2");
        StartCityEvent(host);
        Read(caller, "eventjoin");
        Read(fourth, "eventjoin");
        Read(peer, "eventwait");
        Read(owner, "eventwait fr");
        Connection.All.Remove(caller);
        Connection.All.Remove(fourth);
        beforePromotion = replies.Count;
        var committed = false;
        onEventReply = () =>
        {
            committed = eventAttendees.SetEquals([sessions[peer.Id], sessions[owner.Id]]) && eventWaitlist.Count == 0;
            StopCityEvent(host);
            StartCityEvent(host);
        };
        Time.NowDouble++;
        RunRoleplay(owner, "eventstatus", Guid.Empty);
        Connection.All.Add(caller);
        Connection.All.Add(fourth);
        Check(committed && replies.Count == beforePromotion + 2 && recipients[^2] == (peer,peer.Id)
            && replies[^2] == ReplyStatus(peer) + "A seat opened up. You are attending the event."
            && recipients.Last() == (owner,owner.Id) && replies.Last() == ReplyStatus(owner) + unavailable
            && eventAttendees.Count == 0 && eventWaitlist.Count == 0, "restart inside first promotion cancels old second alert");
        StopCityEvent(host);
        var limited = bilingual.Replace("{", "{\"SignupSeconds\":5,\"MaxAttendees\":1,\"WaitlistCapacity\":2,");
        FileSystem.Data[path] = limited;
        Check(promotions.SignupSeconds == 0 && promotions.TryReload(out _) && promotions.SignupSeconds == 5,
            "signup optional shorter than event");
        foreach (var invalid in new[] { limited.Replace(":5,", ":30,"), limited.Replace(":5,", ":-1,"),
            bilingual.Replace("{", "{\"SignupSeconds\":1,") })
        {
            FileSystem.Data[path] = invalid;
            Check(!promotions.TryReload(out _) && promotions.SignupSeconds == 5, "bad signup retains window " + invalid);
        }
        bool Signup(int? expected) => DarkRPNext.Api.Rp.CityEvents.TryGetSignupRemaining(Scene, out var left)
            == expected.HasValue && left == expected.GetValueOrDefault();
        FileSystem.Data[path] = limited;
        StartCityEvent(host);
        var opened = RealTime.NowDouble;
        Check(Signup(5) && Read(caller, "eventjoin") == attending, "signup begins at configured duration");
        RealTime.NowDouble = Math.BitDecrement(opened + 5);
        Check(Read(peer, "eventwait") == first && Read(caller, "eventstatus fr") == frenchSeat + " Inscriptions — 1 s.",
            "wait accepted just before cutoff with rounded status");
        Connection.All.Remove(caller);
        var unchanged = replies.Count;
        Check(Signup(1) && eventAttendees.SetEquals([sessions[caller.Id]]) && eventWaitlist.SequenceEqual([sessions[peer.Id]])
            && replies.Count == unchanged, "SDK countdown does not prune, promote or reply");
        Connection.All.Add(caller);
        RealTime.NowDouble = opened + 5;
        Check(Signup(0) && Read(owner, "eventjoin fr") == "Les inscriptions sont closes."
            && Read(caller, "eventjoin") == attending && Read(peer, "eventwait") == first
            && Read(peer, "eventstatus") == first + " Signup — 0s.", "exact cutoff blocks newcomers only");
        RealTime.NowDouble++;
        Check(Read(owner, "eventwait") == "Event signup closed." && Read(caller, "eventleave") == outside
            && Read(peer, "eventstatus") == attending + " Signup — 0s." && Read(peer, "eventleave") == vacant
            && Read(owner, "eventjoin") == "Event signup closed.", "late leave and promotion never reopen enrollment");
        RealTime.NowDouble = opened + 30;
        Check(Signup(null), "expired event has no public signup time");
        FileSystem.Data[path] = alertPolicy;
        StartCityEvent(host);
        Check(Signup(30) && Read(caller, "eventjoin") == attending, "replacement uses full event duration by default");
        RealTime.NowDouble--;
        Check(Signup(null) && eventAttendees.Contains(sessions[caller.Id]) && Read(caller, "eventstatus") == unavailable,
            "SDK rollback unavailable without roster mutation, host retires event");
        RealTime.NowDouble++;
        Check(Signup(null), "corrected clock cannot revive retired signup");
        FileSystem.Data[path] = previousVenue;
        StartCityEvent(host);
        Check(Read(caller, "eventvenue fr") == "Lieu de rendez-vous\nGate", "city event new venue French fallback");
        Connection.All.Remove(caller);
        Connection.All.Add(replacement);
        Check(Read(caller, "eventvenue") == null && Read(replacement, "eventvenue") == null
            && Read(peer, "eventvenue") == "Event venue\nGate", "city event venue requires current session");
        Connection.All.Remove(replacement);
        Connection.All.Add(caller);
        RealTime.NowDouble += 30;
        Check(Read(peer, "eventvenue fr") == "Aucun lieu de rendez-vous disponible.", "city event venue exact expiry");
        StopCityEvent(host);
        const string willing = "You are volunteering for this event.";
        const string declined = "You are not volunteering for this event.";
        const string inactive = declined + " Minimum volunteers: 1.";
        const string joinFirst = "Join the event before volunteering.";
        FileSystem.Data[path] = bilingual.Replace("{", "{\"AllowVolunteerDraw\":true,\"MaxAttendees\":1,\"WaitlistCapacity\":1,");
        StartCityEvent(host);
        Check(Read(caller, "volunteer") == joinFirst && Read(caller, "eventjoin") == attending
            && Read(caller, "volunteerstatus") == inactive && Read(peer, "eventwait") == first
            && Read(peer, "volunteer") == joinFirst, "volunteer requires explicit consent and a seat");
        Check(Read(caller, "volunteer") == willing && Read(caller, "unvolunteer") == declined
            && Read(caller, "eventstatus") == attending, "volunteer withdrawal preserves seat");
        Check(Read(caller, "volunteer") == willing && Read(caller, "eventleave") == outside
            && Read(peer, "volunteerstatus") == inactive && Read(peer, "volunteer") == willing,
            "volunteer consent never transfers on promotion");
        StopCityEvent(host);
        StartCityEvent(host);
        Check(Read(peer, "eventjoin") == attending && Read(peer, "volunteerstatus") == inactive,
            "volunteer consent resets for fresh event");
        const string won = "You were selected as the event volunteer.";
        Check(Read(peer, "volunteer") == willing && Read(caller, "eventwait") == first, "volunteer and waiting observer");
        var output = (replies.Count, readerCalls.Count, recipients.Count);
        Check(DarkRPNext.Api.Rp.CityEvents.IsVolunteerDrawOpen(Scene)
            && !DarkRPNext.Api.Rp.CityEvents.IsVolunteerDrawOpen(new Scene { Manager = this })
            && (replies.Count, readerCalls.Count, recipients.Count) == output
            && eventVolunteers.SequenceEqual([sessions[peer.Id]]) && eventWaitlist.SequenceEqual([sessions[caller.Id]]),
            "volunteer SDK open flag neither discloses nor changes participants");
        InspectEvent("City event active · 30 s left · Attending 1/1 · Waiting 1/1 · Willing 1 · Draw ready.");
        var eventClock = RealTime.NowDouble;
        try
        {
            peer.IsActive = false;
            InspectEvent("City event active · 30 s left · Attending 0/1 · Waiting 1/1 · Willing 0 · Draw below minimum (1).");
            RealTime.NowDouble = lastEventSample - 1;
            InspectEvent("City event clock unavailable.");
            RealTime.NowDouble = eventStarted + 30;
            InspectEvent("City event expired · 0 s left.");
        }
        finally { RealTime.NowDouble = eventClock; peer.IsActive = true; }
        var drawLogs = Log.Lines.Count;
        DrawCityEventVolunteer(peer);
        Check(Log.Lines.Count == drawLogs && (replies.Count, readerCalls.Count, recipients.Count) == output && IsVolunteerDrawOpen(),
            "volunteer cannot draw without host");
        onEventReply = () => DrawCityEventVolunteer(host);
        DrawCityEventVolunteer(host);
        DrawCityEventVolunteer(host);
        Check(onEventReply == null && selectedVolunteer == sessions[peer.Id]
            && Log.Lines.Skip(drawLogs).SequenceEqual(["Volunteer draw completed.","Volunteer draw already completed.",
                "Volunteer draw already completed."]),"selection commits before result callbacks and rejects both retries");
        InspectEvent("City event active · 30 s left · Attending 1/1 · Waiting 1/1 · Willing 1 · Draw complete.");
        Check(replies.Count == output.Item1 + 1 && recipients.Count == output.Item3 + 1
            && recipients.Last() == (peer, peer.Id) && replies.Last() == ReplyStatus(peer) + won
            && readerCalls.Count == output.Item2 && !DarkRPNext.Api.Rp.CityEvents.IsVolunteerDrawOpen(Scene)
            && Read(peer, "volunteerstatus") == won
            && Read(caller, "volunteerstatus") == joinFirst, "host draw once privately selects sole consenting volunteer");
        StopCityEvent(host);
        FileSystem.Data[path] = bilingual.Replace("{", "{\"MaxAttendees\":2,\"AllowVolunteerDraw\":true,\"MinimumVolunteers\":2,");
        StartCityEvent(host);
        Read(caller, "eventjoin");
        Read(peer, "eventjoin");
        Check(Read(caller, "volunteer") == willing && Read(peer, "volunteer") == willing
            && Read(peer, "unvolunteer") == declined
            && Read(caller, "volunteerstatus") == willing + " Minimum volunteers: 2.", "volunteer minimum after withdrawal");
        var beforeDraw = replies.Count;
        DrawCityEventVolunteer(host);
        Check(replies.Count == beforeDraw && IsVolunteerDrawOpen() && selectedVolunteer == null
            && Log.Lines.Last() == "Volunteer draw below minimum · 1/2 willing.", "insufficient volunteer pool retains draw");
        Check(Read(peer, "volunteer") == willing, "withdrawn volunteer can deliberately rejoin");
        beforeDraw = replies.Count;
        DrawCityEventVolunteer(host);
        DrawCityEventVolunteer(host);
        const string lost = "You were not selected as the event volunteer.";
        var results = replies.Skip(beforeDraw).Zip(recipients.TakeLast(2),
            (text, target) => (target, text)).ToArray();
        Check(replies.Count == beforeDraw + 2 && results.Length == 2 && new[] { caller, peer }.All(p => results.Count(r => r.target == (p,p.Id)) == 1)
            && results.Count(r => r.text == ReplyStatus(r.target.Item1) + won) == 1
            && results.Count(r => r.text == ReplyStatus(r.target.Item1) + lost) == 1,
            "draw at minimum returns one anonymous result each without replay");
        StopCityEvent(host);
        Check(notices.Count == 0 && LocalStore.Writes.Count == writes, "city event never broadcasts or writes");
        FileSystem.Data.Remove(path);
        RealTime.NowDouble = clock;
    }

    private void ExerciseChat(string example)
    {
        const string path = RoleplayChatConfig.Path;
        var policy = new RoleplayChatConfig();
        Check(policy.Current.MaxChatPauseMinutes == 60, "chat pause ceiling defaults to one hour");
        foreach (var ceiling in new[] { 60, 1 })
        {
            FileSystem.Data[path] = $$"""{"MaxChatPauseMinutes":{{ceiling}},"TeamRange":12}""";
            Check(policy.TryReload(out _) && policy.Current.MaxChatPauseMinutes == ceiling, "inclusive chat pause ceiling " + ceiling);
        }
        var pausePolicy = policy.Current;
        foreach (var badCeiling in new[] { "0", "61", "1.5", "true", "null", "\"5\"", "5,\"MaxChatPauseMinutes\":6" })
        {
            FileSystem.Data[path] = $$"""{"TeamRange":7,"MaxChatPauseMinutes":{{badCeiling}}}""";
            Check(!policy.TryReload(out _) && ReferenceEquals(policy.Current,pausePolicy)
                && policy.Current.MaxChatPauseMinutes == 1 && policy.Current.TeamRange == 12,
                "invalid pause ceiling retains complete published policy " + badCeiling);
        }
        FileSystem.Data[path] = "{}";
        Check(policy.TryReload(out _) && policy.Current.MaxChatPauseMinutes == 60, "omitted pause ceiling restores one hour");
        Check(policy.Current.TeamRange == 0, "team delivery defaults to job-wide");
        Check(!policy.Current.AllowSceneDescriptions, "scene descriptions off by default");
        FileSystem.Data[path] = """{"AllowSceneDescriptions":true}""";
        Check(policy.TryReload(out _) && policy.Current.AllowSceneDescriptions && !policy.Current.AllowLocalActions,
            "scene descriptions opt in independently of actions");
        var descriptions = policy.Current;
        FileSystem.Data[path] = """{"AllowSceneDescriptions":"true"}""";
        Check(!policy.TryReload(out _) && policy.Current == descriptions, "nonboolean description flag retains policy");
        foreach (var range in new[] { 0, 1, 5000 })
        {
            FileSystem.Data[path] = $$"""{"TeamRange":{{range}},"ProximityRange":10}""";
            Check(policy.TryReload(out _) && policy.Current.TeamRange == range && policy.Current.ProximityRange == 10,
                "team reach independent of ordinary distance " + range);
        }
        var teamPolicy = policy.Current;
        foreach (var invalid in new[] { "-1", "1.5", "true", "5001" })
        {
            FileSystem.Data[path] = $$"""{"TeamRange":{{invalid}}}""";
            Check(!policy.TryReload(out _) && policy.Current == teamPolicy, "retain team reach on " + invalid);
        }
        FileSystem.Data[path] = "{}";
        Check(policy.TryReload(out _) && policy.Current.TeamRange == 0, "omitted team range restores job-wide delivery");
        Check(policy.Current.WhisperRange == 0, "whispers default off");
        Check(policy.Current.YellRange == 0 && policy.Current.YellCooldownSeconds == 10, "yell off by default with ten second wait");
        foreach (var (range, wait) in new[] { (0,10), (601,1), (5000,120) })
        {
            FileSystem.Data[path] = $$"""{"YellRange":{{range}},"YellCooldownSeconds":{{wait}},"ProximityRange":600}""";
            Check(policy.TryReload(out _) && policy.Current.YellRange == range && policy.Current.YellCooldownSeconds == wait
                && !policy.Current.InRange(601), "yell never extends normal chat " + range);
        }
        var loudest = policy.Current;
        foreach (var (range, wait) in new[] { (600,10), (599,10), (5001,10), (601,0), (601,121) })
        {
            FileSystem.Data[path] = $$"""{"YellRange":{{range}},"YellCooldownSeconds":{{wait}}}""";
            Check(!policy.TryReload(out _) && policy.Current == loudest, "invalid yell retains policy " + (range, wait));
        }
        Check(!policy.Current.AllowAsides, "wide chat never opts into asides");
        FileSystem.Data[path] = """{"AllowAsides":true}""";
        Check(policy.TryReload(out _) && policy.Current.AllowAsides && policy.Current.ProximityRange == 600
            && policy.Current.YellRange == 0 && policy.Current.WhisperRange == 0, "aside policy independent of channel ranges");
        Check(policy.Current.AsideReceptionSeconds == 0, "untimed consent by default");
        foreach (var duration in new[] { 30, 3600 })
        {
            FileSystem.Data[path] = $$"""{"AsideReceptionSeconds":{{duration}},"AllowAsides":true}""";
            Check(policy.TryReload(out _) && policy.Current.AsideReceptionSeconds == duration, "valid consent window " + duration);
        }
        var enabledAsides = policy.Current;
        foreach (var invalid in new[] { """{"AllowAsides":"true"}""", """{"AllowAsides":false,"AllowAsides":true}""",
            """{"AsideReceptionSeconds":30}""", """{"AllowAsides":true,"AsideReceptionSeconds":29}""",
            """{"AllowAsides":true,"AsideReceptionSeconds":3601}""" })
        {
            FileSystem.Data[path] = invalid;
            Check(!policy.TryReload(out _) && policy.Current == enabledAsides, "aside policy rejects malformed or duplicate flags");
        }
        FileSystem.Data[path] = "{}";
        Check(policy.TryReload(out _) && !policy.Current.AllowAsides, "omission disables asides");
        foreach (var limit in new[] { 0, 1, 10 })
        {
            FileSystem.Data[path] = $$"""{"WhisperRange":{{limit}},"ProximityRange":10}""";
            Check(policy.TryReload(out _) && policy.Current.WhisperRange == limit, "inclusive whisper limit " + limit);
        }
        var approved = policy.Current;
        foreach (var invalid in new[] { "-1", "1.5", "true", "11" })
        {
            FileSystem.Data[path] = $$"""{"ProximityRange":10,"WhisperRange":{{invalid}}}""";
            Check(!policy.TryReload(out _) && policy.Current == approved, "retain approved whisper range on " + invalid);
        }
        FileSystem.Data[path] = example;
        var host = new Connection { IsHost = true };
        Connection.All.Clear();
        Connection.All.Add(owner);
        actor.Owner = owner;
        Scene.Players.Add(actor);
        Actor Add(long account, float distance)
        {
            var peer = new Connection { SteamId = account };
            Connection.All.Add(peer);
            var player = new Actor { Owner = peer, Position = new(distance) };
            additionalPlayers.Add(peer, player);
            Scene.Players.Add(player);
            return player;
        }
        const long chatAccount = 76561198000000800;
        owner.SteamId = chatAccount;
        var expiry = new DateTimeOffset(2099,1,1,0,0,0,TimeSpan.Zero);
        var deadlines = new ChatTimeoutConfig();
        var startPause = expiry.AddHours(-1);
        Check(!deadlines.TryPause(chatAccount,0,startPause) && !deadlines.TryPause(chatAccount,61,startPause)
            && deadlines.TryPause(chatAccount,60,startPause) && deadlines.TryPause(chatAccount,1,startPause)
            && deadlines.ActiveUntil(chatAccount,expiry.AddTicks(-1)) == expiry
            && !deadlines.IsTimedOut(chatAccount,expiry) && !deadlines.Resume(chatAccount,expiry),
            "temporary pause bounds, no shortening and exact expiry");
        const string timeoutFile = ChatTimeoutConfig.Path;
        const string timeoutJson = """{"76561198000000800":"2099-01-01T00:00:00Z"}""";
        Check(deadlines.TryReload(out _) && !deadlines.IsTimedOut(chatAccount,expiry.AddTicks(-1)), "missing timeout defaults empty");
        FileSystem.Data[timeoutFile] = timeoutJson;
        Check(deadlines.TryReload(out _) && deadlines.ActiveUntil(chatAccount,expiry.AddTicks(-1)) == expiry
            && !deadlines.IsTimedOut(chatAccount,expiry) && !deadlines.IsTimedOut(chatAccount,expiry.AddTicks(1)),
            "public timeout expires at UTC deadline");
        FileSystem.Data[timeoutFile] = """{"76561198000000807":"2099-01-01T00:00:00Z","76561198000000800":"2099-02-30T00:00:00Z"}""";
        Check(!deadlines.TryReload(out _) && deadlines.IsTimedOut(chatAccount,expiry.AddTicks(-1))
            && !deadlines.IsTimedOut(76561198000000807,expiry.AddTicks(-1)), "malformed late row retains exact previous set");
        FileSystem.Data[timeoutFile] = """{"76561198000000807":"2099-01-01T00:00:00Z"}""";
        Check(deadlines.TryReload(out _) && !deadlines.IsTimedOut(chatAccount,expiry.AddTicks(-1))
            && deadlines.IsTimedOut(76561198000000807,expiry.AddTicks(-1)), "replacement drops previous timeout");
        FileSystem.Data.Remove(timeoutFile);
        Check(!deadlines.TryReload(out _) && deadlines.IsTimedOut(76561198000000807,expiry.AddTicks(-1)), "deletion retains accepted timeout");
        var edge = Add(801, 600);
        var far = Add(802, 600.01f);
        var near = Add(803, 10);
        var dead = Add(804, 20);
        dead.Health = 0;
        var removed = Add(805, 30);
        removed.IsDestroyed = true;
        var unready = Add(806, 40);
        Check(OpenProfile(owner) && OpenProfile(edge.Owner) && OpenProfile(near.Owner)
            && OpenProfile(far.Owner) && OpenProfile(dead.Owner) && OpenProfile(removed.Owner), "chat profiles");
        CheckBulletin(near.Owner);
        CheckCityEvent(host, near.Owner, edge.Owner, far.Owner);
        CheckEmotePages(near.Owner, edge.Owner);
        var beforeLookup = (readerCalls.Count, replies.Count, notices.Count, sessions[owner.Id].LastChatAt);
        Check(EmoteMatches(Scene, "city.greet", false, "Greet", "waves")
            && EmoteMatches(Scene, "city.greet", true, "Saluer", "salue")
            && EmoteMatches(Scene, "city.bow", true, "Bow", "bows")
            && EmoteMatches(Scene, "city.Greet", false) && EmoteMatches(Scene, "city.greet ", true)
            && EmoteMatches(new Scene { Manager = this }, "city.greet", false), "emote SDK exact ID, language and scene");
        Application.IsDedicatedServer = false;
        Check(EmoteMatches(Scene, "city.greet", false), "emote SDK denies listen host");
        Application.IsDedicatedServer = true;
        Networking.IsHost = false;
        Check(EmoteMatches(Scene, "city.greet", true), "emote SDK denies non-host");
        Networking.IsHost = true;
        Check(beforeLookup == (readerCalls.Count, replies.Count, notices.Count, sessions[owner.Id].LastChatAt),
            "emote SDK sends nothing and leaves chat cooldown intact");
        IChatEvent listener = this;
        ChatMessageEvent Send(Connection sender, string text = "hello", Func<Connection,bool> prior = null, bool suppressed = false)
        {
            var message = new ChatMessageEvent { Sender = sender, Message = text, RecipientFilter = prior, Suppress = suppressed };
            listener.OnChatMessage(message);
            return message;
        }
        bool Delivered(ChatMessageEvent message, Connection to) =>
            !message.Suppress && message.RecipientFilter?.Invoke(to) == true;

        var recipient = Add(76561198000000807, 600);
        var listenerId = recipient.Owner.Id;
        Check(OpenProfile(recipient.Owner) && !sessions[listenerId].AcceptAsides, "aside reception starts off");
        var firstListener = sessions[listenerId];
        var savedCaller = Rpc.Caller;
        Rpc.Caller = recipient.Owner;
        void Preference(bool? accept, bool french, string expected, bool minute = false)
        {
            var count = replies.Count;
            Time.NowDouble++;
            if (minute) AcceptAsidesForMinute(french);
            else if (accept is bool choice) SetAsideReception(choice, french);
            else ReadAsideReception(french);
            Check(replies.Count == count + 1 && recipients.Last() == (recipient.Owner, listenerId)
                && replies.Last() == ReplyStatus(recipient.Owner) + expected, "private preference " + expected);
        }
        FileSystem.Data[path] = "{}";
        ReloadChatPolicy(host);
        Preference(true, false, "Asides unavailable.");
        RealTime.NowDouble = 390;
        const string aside = "/aside 76561198000000807 hello";
        Check(Send(owner, aside).Suppress, "disabled aside suppressed");
        Check(!firstListener.AcceptAsides, "disabled policy rejects opt-in");
        FileSystem.Data[path] = """{"AllowAsides":true,"YellRange":800,"WhisperRange":10}""";
        ReloadChatPolicy(host);
        Preference(null, false, "Aside reception off.");
        Preference(true, true, "Réception des apartés activée.");
        Preference(null, false, "Aside reception on.");
        Check(firstListener.AcceptAsides && !sessions[owner.Id].AcceptAsides, "opt-in only affects requesting listener");
        Preference(false, true, "Réception des apartés désactivée.");
        Check(!firstListener.AcceptAsides, "explicit withdrawal");
        Check(Send(owner, aside).Suppress, "withdrawn listener receives nothing");
        Preference(true, false, "Aside reception on.");
        foreach (var bad in new[] { "/aside", "/ASIDE 76561198000000807 hello", "/aside 807 hello",
            "/aside 76561198000000808 hello", "/aside 76561198000000807  hello", "/aside 76561198000000807 /team hi",
            "/team " + aside, "/whisper " + aside, "/yell " + aside })
            Check(Send(owner, bad).Suppress, "aside cannot fall through " + bad);
        recipient.Position = new(600.01f);
        Check(Send(owner, aside).Suppress, "yell range does not widen aside");
        recipient.Position = new(600);
        var deferredPublic = Send(owner);
        var beforeTimeout = replies.Count;
        FileSystem.Data[timeoutFile] = timeoutJson;
        Check(!deferredPublic.Suppress && chatTimeouts.TryReload(out _) && !Delivered(deferredPublic,near.Owner)
            && !Delivered(deferredPublic,edge.Owner) && replies.Count == beforeTimeout,
            "timeout imposed during public fanout drops recipients without feedback");
        RealTime.NowDouble++;
        ReloadChatPolicy(host);
        void Remaining(Connection who,DateTimeOffset? deadline,bool silent = false)
        {
            Rpc.Caller = who;
            Time.NowDouble++;
            var before = (replies.Count,notices.Count,chatTimeouts.SnapshotState);
            var nonce = Guid.NewGuid();
            chatRemaining.Clear();
            long Seconds() => deadline is DateTimeOffset end ? (long)Math.Ceiling((end-DateTimeOffset.UtcNow).TotalSeconds) : 0L;
            var upper = Seconds();
            ReadChatTimeRemaining(Guid.Empty);
            ReadChatTimeRemaining(nonce);
            ReadChatTimeRemaining(Guid.NewGuid());
            Check((silent ? chatRemaining.Count == 0 : chatRemaining.Count == 1
                && chatRemaining[0] == (who,who.Id,nonce,chatRemaining[0].Seconds)
                && chatRemaining[0].Seconds >= Seconds() && chatRemaining[0].Seconds <= upper)
                && Rpc.Recipient == null && before == (replies.Count,notices.Count,chatTimeouts.SnapshotState),
                "only the active caller gets one private effective chat countdown");
        }
        void TimeoutStatus(Connection caller,bool french,string expected)
        {
            Rpc.Caller = caller;
            Time.NowDouble++;
            var count = replies.Count;
            ReadMyChatTimeout(french);
            Check(replies.Count == count + 1 && recipients.Last() == (caller,caller.Id)
                && replies.Last() == ReplyStatus(caller) + expected,"private timeout read " + expected);
        }
        const string senderAccount = "76561198000000800";
        const string fileNotice = "Discussion publique suspendue jusqu’au 2099-01-01T00:00:00Z (UTC).";
        var timeoutAdmission = sessions[owner.Id];
        foreach (var typedTimeout in new[] { false,true })
        {
            Time.NowDouble++;
            Rpc.Caller = owner;
            var timeoutOutput = (replies.Count,recipients.Count,chatRemaining.Count,chatTimeouts.SnapshotState);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,owner),"timeout read selects the original caller");
                sessions[owner.Id] = new Session { Owner = owner };
            };
            try
            {
                if (typedTimeout) ReadChatTimeRemaining(Guid.NewGuid());
                else ReadMyChatTimeout(true);
                Check(!ReferenceEquals(sessions[owner.Id],timeoutAdmission) && Rpc.Recipient == null
                    && timeoutOutput == (replies.Count,recipients.Count,chatRemaining.Count,chatTimeouts.SnapshotState),
                    "replacement admission inherits neither private timeout text nor remaining seconds");
            }
            finally { Rpc.OnNextRecipient = null; sessions[owner.Id] = timeoutAdmission; }
        }
        TimeoutStatus(owner,true,fileNotice);
        Remaining(owner,expiry);
        var reloadReplies = replies.Count;
        FileSystem.Data[timeoutFile] = "{}";
        LoadChatPolicy();
        Check(replies.Count == reloadReplies && !chatTimeouts.IsTimedOut(chatAccount,DateTimeOffset.UtcNow),
            "silent startup load applies the empty set without notifying an online sender");
        void CheckReload(string content,string expected = null)
        {
            if (content == null) FileSystem.Data.Remove(timeoutFile);
            else FileSystem.Data[timeoutFile] = content;
            ReloadChatPolicy(host);
            if (expected != null) reloadReplies++;
            Check(replies.Count == reloadReplies && (expected == null ||
                (recipients.Last() == (owner,owner.Id) && Rpc.Recipient == null
                && replies.Last() == ReplyStatus(owner) + "Restriction de discussion mise à jour. " + expected)),
                "only an effective accepted timeout change reaches its current admission");
        }
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,owner),"file change selects the original timeout recipient");
            sessions[owner.Id] = new Session { Owner = owner };
        };
        try
        {
            CheckReload(timeoutJson.Replace("2099","2098"));
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && !ReferenceEquals(sessions[owner.Id],timeoutAdmission)
                && chatTimeouts.ActiveUntil(chatAccount,DateTimeOffset.UtcNow) == expiry.AddYears(-1),
                "file timeout commits without notifying the replacement admission");
        }
        finally { Rpc.OnNextRecipient = null; sessions[owner.Id] = timeoutAdmission; }
        CheckReload(timeoutJson,fileNotice);
        CheckReload(timeoutJson);
        CheckReload("{");
        CheckReload(null);
        Check(chatTimeouts.ActiveUntil(chatAccount,DateTimeOffset.UtcNow) == expiry,
            "invalid or missing timeout file retains the accepted deadline silently");
        CheckReload(timeoutJson.Replace("2099","2098"),fileNotice.Replace("2099","2098"));
        CheckReload("{}","Aucune restriction temporaire de discussion publique.");
        CheckReload("{}");
        CheckReload(timeoutJson,fileNotice);
        var editCount = replies.Count;
        void VerifyEdit(string change)
        {
            Check(replies.Count == ++editCount && recipients.Last() == (owner,owner.Id) && Rpc.Recipient == null
                && replies.Last() == ReplyStatus(owner) + change + " " + fileNotice,
                "private pause edit shows the effective operator deadline " + change);
        }
        PauseChat(host,senderAccount,3);
        VerifyEdit("Pause temporaire activée.");
        Remaining(new Connection { Id = owner.Id, SteamId = owner.SteamId },null,true);
        Remaining(owner,expiry);
        Remaining(recipient.Owner,null);
        var startedNumber = chatPauseNumbers[chatAccount];
        PauseChat(host,senderAccount,1);
        Check(replies.Count == editCount && chatPauseNumbers[chatAccount] == startedNumber,"no-op pause sends nothing");
        PauseChat(host,senderAccount,5);
        VerifyEdit("Pause temporaire prolongée.");
        var reviewedNumber = chatPauseNumbers[chatAccount];
        var reviewedAt = DateTimeOffset.UtcNow;
        var reviewedPause = chatTimeouts.Inspect(chatAccount,reviewedAt);
        CheckChatDuration(host,reviewedNumber.ToString(),60);
        Check(Log.Lines.Last().StartsWith("Preview UTC · Temporary pause would extend · Proposed ")
            && Log.Lines.Last().EndsWith(" · File 2099-01-01T00:00:00Z · Effective if applied 2099-01-01T00:00:00Z")
            && chatPauseNumbers[chatAccount] == reviewedNumber && replies.Count == editCount
            && chatTimeouts.Inspect(chatAccount,reviewedAt) == reviewedPause,"extension preview has no editing or notification effect");
        foreach (var minutes in new[] { 0, 1, 61 })
        {
            ExtendChatNumber(host,reviewedNumber.ToString(),minutes);
            Check(chatPauseNumbers[chatAccount] == reviewedNumber && replies.Count == editCount
                && chatTimeouts.Inspect(chatAccount,reviewedAt) == reviewedPause,"extension must increase time within the cap");
        }
        ExtendChatNumber(host,reviewedNumber.ToString(),60);
        VerifyEdit("Pause temporaire prolongée.");
        var extendedNumber = chatPauseNumbers[chatAccount];
        var extendedPause = chatTimeouts.Inspect(chatAccount,reviewedAt);
        Check(extendedNumber > reviewedNumber && extendedPause.Temporary >= reviewedAt.AddMinutes(60)
            && extendedPause.Temporary <= DateTimeOffset.UtcNow.AddMinutes(60)
            && extendedPause.File == expiry && extendedPause.Effective == expiry && FileSystem.Data[timeoutFile] == timeoutJson,
            "maximum numbered extension rotates the reference and preserves the operator deadline");
        ExtendChatNumber(host,reviewedNumber.ToString(),60);
        Check(Log.Lines.Last() == "Pause no longer current. Check rp_chat_pause_list."
            && chatPauseNumbers[chatAccount] == extendedNumber && replies.Count == editCount
            && chatTimeouts.Inspect(chatAccount,reviewedAt) == extendedPause,"a superseded reference cannot extend again");
        ShortenChatNumber(host,chatPauseNumbers[chatAccount].ToString(),1);
        VerifyEdit("Pause temporaire raccourcie.");
        var activeNumber = chatPauseNumbers[chatAccount];
        void PauseTrail(long number,bool resumed)
        {
            var before = Log.Lines.Count;
            var state = (replies.Count,chatTimeouts.SnapshotState,chatPauseHistory.Count);
            ListChatPauseHistory(host,1,number.ToString());
            var rows = Log.Lines.Skip(before).ToArray();
            var scope = resumed ? "Resumed" : "Temporary pause active";
            var expected = new[] { $"Shorten #{activeNumber}", $"Extend #{extendedNumber}", $"Extend #{reviewedNumber}", $"Pause #{startedNumber}" };
            if (resumed) expected = [$"Resume #{activeNumber}", .. expected];
            Check(rows.First() == $"Temporary public chat pause history · {expected.Length} changes · Page 1/1 · Newest first (UTC) · {scope}"
                && rows.Skip(1).Select(row => row.Split(" · ")[1]).SequenceEqual(expected)
                && rows.All(row => !row.Contains(senderAccount))
                && state == (replies.Count,chatTimeouts.SnapshotState,chatPauseHistory.Count),
                "retained numbers select the same anonymous rotation history without changing it");
        }
        PauseTrail(startedNumber,false);
        ResumeChatNumber(host,startedNumber.ToString());
        ShortenChatNumber(host,startedNumber.ToString(),1);
        Check(replies.Count == editCount && chatPauseNumbers[chatAccount] == activeNumber,"stale edits send no notices");
        ResumeChat(host,senderAccount);
        VerifyEdit("Pause temporaire levée.");
        PauseTrail(reviewedNumber,true);
        PauseTrail(activeNumber,true);
        Check(chatTimeouts.ActiveUntil(chatAccount,DateTimeOffset.UtcNow) == expiry && FileSystem.Data[timeoutFile] == timeoutJson,
            "temporary release cannot clear the operator file or its longer deadline");
        TimeoutStatus(owner,true,"Discussion publique suspendue jusqu’au 2099-01-01T00:00:00Z (UTC).");
        TimeoutStatus(recipient.Owner,false,"No active public chat timeout.");
        var beforeFeedback = replies.Count;
        const string feedback = "Discussion publique suspendue jusqu’au 2099-01-01T00:00:00Z (UTC). rp_help → Communication → Vérifier ma suspension de discussion.";
        var previousChat = sessions[owner.Id].LastChatAt;
        foreach (var text in new[] { "hello", "/team hello", "/whisper hello", "/yell hello", "/me waves", "/do hello", "/emote city.greet" })
            Check(Send(owner,text).Suppress && sessions[owner.Id].LastChatAt == previousChat,"timeout blocks public channel " + text);
        Check(replies.Count == beforeFeedback + 1 && recipients.Last() == (owner,owner.Id)
            && replies.Last() == ReplyStatus(owner) + feedback,"one localized timeout hint only to sender");
        RealTime.NowDouble += 9.99;
        Check(Send(owner).Suppress && replies.Count == beforeFeedback + 1,"timeout feedback remains throttled below ten seconds");
        RealTime.NowDouble = 401;
        Check(Send(owner).Suppress && replies.Count == beforeFeedback + 2 && recipients.Last() == (owner,owner.Id)
            && replies.Last() == ReplyStatus(owner) + feedback,"exact ten-second feedback deadline");
        var pair = Send(owner, aside);
        Check(pair.Sender == owner && pair.Message == "/aside hello" && Delivered(pair, owner)
            && Delivered(pair, recipient.Owner) && !Delivered(pair, near.Owner) && !Delivered(pair, edge.Owner)
            && !Delivered(pair, far.Owner), "only exact consenting pair at inclusive edge, no rendered account");
        FileSystem.Data[timeoutFile] = "{}";
        ReloadChatPolicy(host);
        TimeoutStatus(owner,false,"No active public chat timeout.");
        Rpc.Caller = recipient.Owner;
        FileSystem.Data.Remove(timeoutFile);
        Check(Send(owner).Suppress, "aside consumes ordinary chat cooldown");
        RealTime.NowDouble++;
        var restricted = Send(owner, aside, c => c != recipient.Owner);
        Check(Delivered(restricted, owner) && !Delivered(restricted, recipient.Owner), "platform denial narrows aside");
        RealTime.NowDouble++;
        var shifted = Send(owner, aside, _ => { recipient.Position = new(601); return true; });
        Check(!shifted.Suppress && !Delivered(shifted, recipient.Owner), "listener moves during prior filter");
        recipient.Position = new(600);
        RealTime.NowDouble++;
        var revoked = Send(owner, aside, _ => { Preference(false, false, "Aside reception off."); return true; });
        Check(!revoked.Suppress && !Delivered(revoked, recipient.Owner) && !firstListener.AcceptAsides,
            "withdrawal inside prior filter prevents delivery");
        Preference(true, false, "Aside reception on.");
        RealTime.NowDouble++;
        var pending = Send(owner, aside);
        Check(!pending.Suppress, "aside selected before turnover");
        CloseProfile(recipient.Owner);
        Check(OpenProfile(recipient.Owner) && sessions[listenerId] != firstListener && !sessions[listenerId].AcceptAsides,
            "same connection fresh session cannot inherit reception");
        Preference(null, false, "Aside reception off.");
        Preference(true, false, "Aside reception on.");
        RealTime.NowDouble++;
        Check(!Delivered(pending, owner) && !Delivered(pending, recipient.Owner) && Delivered(Send(owner, aside), recipient.Owner),
            "new opt-in never revives old pair, fresh selection works");
        FileSystem.Data[path] = """{"AllowAsides":true,"AsideReceptionSeconds":30}""";
        ReloadChatPolicy(host);
        var timed = sessions[listenerId];
        Check(!timed.AcceptAsides, "window change retires existing consent");
        RealTime.NowDouble = 410;
        Preference(true, false, "Aside reception on. 30s remaining.");
        RealTime.NowDouble = 439.5;
        Preference(null, true, "Réception des apartés activée. Temps restant : 1 s.");
        Check(timed.AsidesStartedAt == 410, "status never renews consent");
        var expiring = Send(owner, aside, _ => { RealTime.NowDouble = 440; return true; });
        Check(!expiring.Suppress && !Delivered(expiring, recipient.Owner) && !timed.AcceptAsides
            && timed.AsidesStartedAt == null, "exact expiry inside prior filter withdraws pending aside");
        Preference(null, false, "Aside reception off.");
        RealTime.NowDouble = 442;
        Preference(true, false, "Aside reception on. 30s remaining.");
        RealTime.NowDouble = 445;
        Preference(null, false, "Aside reception on. 27s remaining.");
        RealTime.NowDouble = 444;
        Preference(null, false, "Aside reception off.");
        RealTime.NowDouble = 446;
        Check(Send(owner, aside).Suppress && timed.AsidesStartedAt == null, "clock recovery cannot revive consent");
        var consentOutput = (replies.Count,recipients.Count,notices.Count,asideWindows.Count);
        Time.NowDouble++;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,recipient.Owner) && timed.AcceptAsides && timed.AsidesStartedAt == RealTime.NowDouble,
                "timed consent is committed before private confirmation");
            sessions[listenerId] = new Session { Owner = recipient.Owner };
        };
        try
        {
            SetAsideReception(true,false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && !sessions[listenerId].AcceptAsides
                && timed.AcceptAsides && timed.AsidesStartedAt == RealTime.NowDouble
                && consentOutput == (replies.Count,recipients.Count,notices.Count,asideWindows.Count),
                "replacement receives neither consent nor its confirmation while the original preference survives");
        }
        finally { Rpc.OnNextRecipient = null; sessions[listenerId] = timed; }
        Preference(null, false, "Aside reception on. 30s remaining.");
        var beforeOff = replies.Count;
        SetAsideReception(false, false);
        Check(!timed.AcceptAsides && timed.AsidesStartedAt == null && replies.Count == beforeOff,
            "immediate withdrawal even when reply throttled");
        void Window(int expected)
        {
            var nonce = Guid.NewGuid();
            var before = (replies.Count,notices.Count,timed.AsidesStartedAt,timed.AcceptAsides);
            Time.NowDouble++;
            asideWindows.Clear();
            ReadAsideWindow(Guid.Empty);
            ReadAsideWindow(nonce);
            ReadAsideWindow(Guid.NewGuid());
            Check(asideWindows.Single() == (recipient.Owner,listenerId,nonce,expected) && Rpc.Recipient == null
                && before == (replies.Count,notices.Count,timed.AsidesStartedAt,timed.AcceptAsides),
                "private aside window neither starts nor renews reception " + expected);
        }
        Window(0);
        void ChangeWindow(bool enabled,bool minute,int seconds)
        {
            Time.NowDouble++;
            var nonce = Guid.NewGuid();
            var before = (replies.Count,notices.Count);
            asideWindows.Clear();
            var current = recipient.Owner;
            Rpc.Caller = new Connection { Id = listenerId, SteamId = current.SteamId };
            try { AcceptAsidesForMinute(true,Guid.NewGuid()); }
            finally { Rpc.Caller = current; }
            if (minute) AcceptAsidesForMinute(true,nonce);
            else SetAsideReception(enabled,true,nonce);
            Check(asideWindows.Single() == (current,listenerId,nonce,seconds)
                && timed.AcceptAsides == (seconds is -1 or > 0)
                && Rpc.Recipient == null && before == (replies.Count,notices.Count),
                "aside change privately confirms effective duration without text " + seconds);
            if (!timed.AcceptAsides) return;
            SetAsideReception(false,false,Guid.Empty);
            Check(timed.AcceptAsides && asideWindows.Count == 1,"empty request cannot cancel active reception");
            SetAsideReception(false,false,Guid.NewGuid());
            Check(!timed.AcceptAsides && timed.AsidesStartedAt == null && asideWindows.Count == 1
                && before == (replies.Count,notices.Count),"throttled off is immediate without an extra result");
        }
        var originalAsideRules = FileSystem.Data[path];
        var asideClock = RealTime.NowDouble;
        try
        {
            foreach (var (limit,seconds) in new[] { (0,60), (30,30), (60,60), (300,60) })
            {
                FileSystem.Data[path] = $$"""{"AllowAsides":true,"AsideReceptionSeconds":{{limit}}}""";
                ReloadChatPolicy(host);
                if (limit == 0)
                {
                    ChangeWindow(true,false,-1);
                    ChangeWindow(false,false,0);
                    Preference(true,false,"Aside reception on.");
                    Window(-1);
                }
                ChangeWindow(true,true,seconds);
                var began = RealTime.NowDouble;
                Preference(true,false,$"Aside reception on. {seconds}s remaining.",minute:true);
                Window(seconds);
                RealTime.NowDouble = began + seconds - 0.5;
                ReloadChatPolicy(host);
                Preference(null,true,"Réception des apartés activée. Temps restant : 1 s.");
                Window(1);
                Check(timed.AsidesStartedAt == began,"unchanged reload cannot renew a short aside visit");
                if (limit == 30)
                {
                    var asideStatusOutput = (replies.Count,recipients.Count,asideWindows.Count);
                    var windowState = (timed.AcceptAsides,timed.AsidesStartedAt,AsideDuration(timed),lastAsideTime);
                    Time.NowDouble++;
                    Rpc.OnNextRecipient = viewer =>
                    {
                        Check(ReferenceEquals(viewer,recipient.Owner),"temporary aside status selects the listener");
                        RealTime.NowDouble = began + seconds;
                    };
                    try
                    {
                        ReadAsideReception(true);
                        Check(RealTime.NowDouble == began + seconds && Rpc.Recipient == null
                            && asideStatusOutput == (replies.Count,recipients.Count,asideWindows.Count)
                            && windowState == (timed.AcceptAsides,timed.AsidesStartedAt,AsideDuration(timed),lastAsideTime),
                            "expiry in the status filter suppresses the last second without clearing consent or advancing its clock");
                    }
                    finally { Rpc.OnNextRecipient = null; }
                }
                RealTime.NowDouble = began + seconds;
                Preference(null,false,"Aside reception off.");
                Window(0);
                Check(!timed.AcceptAsides && timed.AsidesStartedAt == null,"short reception expires at its exact limit");
            }
            Preference(true,true,"Réception des apartés activée. Temps restant : 60 s.",minute:true);
            Preference(true,false,"Aside reception on. 300s remaining.");
            Preference(true,false,"Aside reception on. 60s remaining.",minute:true);
            var priorOff = replies.Count;
            SetAsideReception(false,false);
            Check(!timed.AcceptAsides && timed.AsidesStartedAt == null && replies.Count == priorOff,
                "immediate off retires minute consent even when the receipt is throttled");
            Preference(true,false,"Aside reception on. 60s remaining.",minute:true);
            FileSystem.Data[path] = originalAsideRules;
            ReloadChatPolicy(host);
            Preference(null,false,"Aside reception off.");
            Preference(true,false,"Aside reception on. 30s remaining.",minute:true);
            FileSystem.Data[path] = "{}";
            ReloadChatPolicy(host);
            Window(-2);
            ChangeWindow(true,true,-2);
            Check(!timed.AcceptAsides && timed.AsidesStartedAt == null,"disabled asides retire minute consent");
        }
        finally
        {
            FileSystem.Data[path] = originalAsideRules;
            ReloadChatPolicy(host);
            RealTime.NowDouble = asideClock;
        }
        Rpc.Caller = savedCaller;
        CloseProfile(recipient.Owner);
        Scene.Players.Remove(recipient);
        additionalPlayers.Remove(recipient.Owner);
        Connection.All.Remove(recipient.Owner);
        const string targetAccount = "76561198000000807";
        const long targetKey = 76561198000000807;
        bool Paused() => chatTimeouts.IsTimedOut(targetKey,DateTimeOffset.UtcNow);
        PauseChat(host,targetAccount,1);
        Check(!Paused(),"offline target cannot be paused");
        var target = Add(targetKey,10);
        PauseChat(host,targetAccount,1);
        Check(!Paused() && OpenProfile(target.Owner),"unadmitted target refused");
        var pauseLogs = Log.Lines.Count;
        PauseChat(owner,targetAccount,1);
        Application.IsDedicatedServer = false;
        PauseChat(host,targetAccount,1);
        Application.IsDedicatedServer = true;
        Networking.IsHost = false;
        PauseChat(host,targetAccount,1);
        Networking.IsHost = true;
        target.Owner.IsActive = false;
        PauseChat(host,targetAccount,1);
        target.Owner.IsActive = true;
        var duplicateTarget = new Connection { SteamId = targetKey };
        Connection.All.Add(duplicateTarget);
        PauseChat(host,targetAccount,1);
        Connection.All.Remove(duplicateTarget);
        PauseChat(host,targetAccount + " ",1);
        PauseChat(host,targetAccount,0);
        PauseChat(host,targetAccount,61);
        Check(!Paused(),"only dedicated host, unique active target, exact account and bounded duration");
        PauseChat(host,targetAccount,60);
        ResumeChat(owner,targetAccount);
        var hintOutput = (replies.Count,recipients.Count,notices.Count);
        var hintAdmission = sessions[target.Owner.Id];
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,target.Owner),"blocked-send hint targets only the paused sender");
            AsideFeedback(hintAdmission).French = true;
        };
        try
        {
            Check(Paused() && !chatTimeouts.IsTimedOut(chatAccount,DateTimeOffset.UtcNow)
                && Send(target.Owner).Suppress,"nonhost release denied and pause scoped to exact account");
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && AsideFeedback(hintAdmission).French
                && AsideFeedback(hintAdmission).LastTimeoutNotice == RealTime.NowDouble && Send(target.Owner).Suppress
                && hintOutput == (replies.Count,recipients.Count,notices.Count),
                "language turnover retires the blocked-send hint without resetting its throttle or retrying");
        }
        finally { Rpc.OnNextRecipient = null; }
        void Depart(Actor player)
        {
            CloseProfile(player.Owner);
            Scene.Players.Remove(player);
            additionalPlayers.Remove(player.Owner);
            Connection.All.Remove(player.Owner);
        }
        Depart(target);
        var returning = Add(targetKey,10);
        Check(OpenProfile(returning.Owner) && Send(returning.Owner).Suppress,"temporary pause survives a fresh same-account connection");
        Rpc.Caller = returning.Owner;
        var beforeHelp = replies.Count;
        Time.NowDouble++;
        ReadChatRanges(false);
        Check(replies.Count == beforeHelp + 1 && recipients.Last() == (returning.Owner,returning.Owner.Id)
            && replies.Last() == ReplyStatus(returning.Owner) + "Nearby chat: 600 units | /whisper: off | /team: job-wide",
            "private range help remains available under temporary pause");
        Rpc.Caller = savedCaller;
        var beforeResume = replies.Count;
        ResumeChat(host,targetAccount);
        Check(replies.Count == beforeResume + 1 && recipients.Last() == (returning.Owner,returning.Owner.Id)
            && replies.Last() == ReplyStatus(returning.Owner) + "Temporary pause removed. No active public chat timeout.",
            "release notice reaches only the current replacement admission");
        Check(!Paused() && Delivered(Send(returning.Owner),owner)
            && !Log.Lines.Skip(pauseLogs).Any(line => line.Contains(targetAccount)),"release restores ordinary delivery without logging account");
        Depart(returning);

        RealTime.NowDouble = 450;
        const string description = "/do Rain falls on the quay.";
        Check(Send(owner, description).Suppress, "scene description disabled without opt-in");
        FileSystem.Data[path] = """{"AllowSceneDescriptions":true,"WhisperRange":10,"YellRange":800}""";
        ReloadChatPolicy(host);
        Check(Send(owner, "/me waves").Suppress, "scene opt-in does not enable free actions");
        foreach (var invalid in new[] { "/do", "/do ", "/DO rain", "/doing laundry", "/do  rain", "/do <rain>",
            "/do /team rain", "/do /me waves", "/team " + description, "/whisper " + description, "/yell " + description })
            Check(Send(owner, invalid).Suppress, "malformed or nested description cannot relay " + invalid);
        var sceneText = Send(owner, description);
        Check(sceneText.Message == description && sceneText.Sender == owner && Delivered(sceneText, owner)
            && Delivered(sceneText, edge.Owner) && !Delivered(sceneText, far.Owner),
            "scene keeps native player attribution at ordinary range only");
        Check(Send(owner).Suppress && Send(owner, "/team test").Suppress, "description spends shared cooldown");
        RealTime.NowDouble++;
        var moving = Send(owner, description, _ => { edge.Position = new(601); return true; });
        Check(!moving.Suppress && !Delivered(moving, edge.Owner) && edge.Position == new Vector3(601),
            "scene listener leaves ordinary range during filter");
        edge.Position = new(600);

        RealTime.NowDouble = 460;
        const string whisper = "/whisper hello";
        FileSystem.Data[path] = "{}";
        ReloadChatPolicy(host);
        Check(Send(owner, whisper).Suppress, "disabled whisper never reaches ordinary chat");
        var previousCaller = Rpc.Caller;
        Rpc.Caller = owner;
        void CheckReach(int quietRange,int loudRange,int jobRange)
        {
            var nonce = Guid.NewGuid();
            var offset = chatReachAnswers.Count;
            var before = (replies.Count,notices.Count);
            Time.NowDouble++;
            ReadChatReach(Guid.Empty);
            ReadChatReach(nonce);
            ReadChatReach(Guid.NewGuid());
            Check(chatReachAnswers.Skip(offset).Single() == (owner,owner.Id,nonce,600,quietRange,loudRange,jobRange)
                && Rpc.Recipient == null && before == (replies.Count,notices.Count),"private current chat reach and immediate throttle");
        }
        void YellStatus(string branch,int range,int wait,bool stale = false)
        {
            var current = sessions[owner.Id];
            var before = (current.LastChatAt,current.LastYellAt,replies.Count,notices.Count);
            var offset = yellAnswers.Count;
            var nonce = Guid.NewGuid();
            var priorCaller = Rpc.Caller;
            Rpc.Caller = stale ? new Connection { Id = owner.Id, SteamId = owner.SteamId } : owner;
            try
            {
                Time.NowDouble++;
                ReadYellAvailability(Guid.Empty);
                ReadYellAvailability(nonce);
                ReadYellAvailability(Guid.NewGuid());
                var received = yellAnswers.Count-offset;
                var actual = received == 1 ? $"{yellAnswers[offset].Item4}/{yellAnswers[offset].Item5}" : $"{received} replies";
                Check((stale ? received == 0 : received == 1 && yellAnswers[offset] == (owner,owner.Id,nonce,range,wait))
                    && Rpc.Recipient == null && before == (current.LastChatAt,current.LastYellAt,replies.Count,notices.Count),
                    $"private yell {branch}: expected {(stale ? "silence" : $"{range}/{wait}")}, got {actual}, " +
                    $"owner and request match {received == 1 && yellAnswers[offset].Item1 == owner && yellAnswers[offset].Item2 == owner.Id && yellAnswers[offset].Item3 == nonce}, " +
                    $"before {before}, after {(current.LastChatAt,current.LastYellAt,replies.Count,notices.Count)}, filter cleared {Rpc.Recipient == null}");
            }
            finally { Rpc.Caller = priorCaller; }
        }
        CheckReach(0,0,0);
        YellStatus("disabled",0,-1);
        var replyStart = replies.Count;
        Time.NowDouble++;
        ReadChatRanges(false);
        ReadChatRanges(true);
        Check(replies.Count == replyStart + 1 && recipients.Last() == (owner, owner.Id)
            && replies.Last() == ReplyStatus(owner) + "Nearby chat: 600 units | /whisper: off | /team: job-wide", "private ranges and immediate throttle");
        var priorRanges = chatConfig.Current;
        var rangeOutput = (replies.Count,recipients.Count,chatReachAnswers.Count,yellAnswers.Count,notices.Count);
        Time.NowDouble++;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,owner) && priorRanges.WhisperRange == 0,"plain range read starts with whisper disabled");
            FileSystem.Data[path] = """{"WhisperRange":10}""";
            ReloadChatPolicy(host);
        };
        try
        {
            ReadChatRanges(false);
            ReadChatRanges(true);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && !ReferenceEquals(priorRanges,chatConfig.Current)
                && chatConfig.Current.WhisperRange == 10
                && rangeOutput == (replies.Count,recipients.Count,chatReachAnswers.Count,yellAnswers.Count,notices.Count),
                "whisper policy change suppresses the old range text and preserves the immediate retry throttle");
        }
        finally { Rpc.OnNextRecipient = null; }
        Time.NowDouble++;
        ReadChatRanges(true);
        Check(replies.Count == replyStart + 2 && recipients.Last() == (owner, owner.Id)
            && replies.Last() == ReplyStatus(owner) + "Discussion de proximité : 600 unités | /whisper : 10 unités | /team : tout le métier", "French distances only");
        Rpc.Caller = previousCaller;
        foreach (var invalid in new[] { "/whisper", "/whisper ", "/Whisper hello", "/whispering hello",
            "/whisper  hello", "/whisper\thello", "/team /whisper hello" })
            Check(Send(owner, invalid).Suppress, "reserved whisper never falls through " + invalid);
        edge.Position = new(10.01f);
        var quiet = Send(owner, whisper);
        Check(quiet.Message == whisper && Delivered(quiet, owner) && Delivered(quiet, near.Owner)
            && !Delivered(quiet, edge.Owner) && !Delivered(quiet, far.Owner), "whisper inclusive edge and no wider audience");
        edge.Position = new(5);
        Check(!Delivered(quiet, edge.Owner), "arrival after selection cannot widen whisper audience");
        edge.Position = new(600);
        RealTime.NowDouble += 0.999;
        Check(Send(owner).Suppress && Send(owner, "/team test").Suppress, "whisper throttles plain and team");
        RealTime.NowDouble = 461;
        Check(Delivered(Send(owner), edge.Owner) && Send(owner, whisper).Suppress, "plain resumes at deadline and throttles whisper");
        void WithdrawWhisper(Func<Connection,bool> filter, string reason)
        {
            RealTime.NowDouble++;
            var sent = Send(owner, whisper, filter);
            Check(!sent.Suppress && !Delivered(sent, near.Owner), "whisper withdrawn by " + reason);
        }
        WithdrawWhisper(_ => false, "prior denial");
        WithdrawWhisper(_ => { near.Position = new(11); return true; }, "listener movement");
        near.Position = new(10);
        WithdrawWhisper(_ => { actor.Position = new(25); return true; }, "sender movement");
        actor.Position = new(0);
        WithdrawWhisper(_ => Connection.All.Remove(near.Owner), "listener disconnect");
        Connection.All.Add(near.Owner);
        WithdrawWhisper(_ => Connection.All.Remove(owner), "sender disconnect");
        Connection.All.Add(owner);
        WithdrawWhisper(_ => { ReloadChatPolicy(host); return true; }, "policy replacement");
        RealTime.NowDouble = 470;
        const string action = "/me waves";
        Check(!chatConfig.Current.AllowLocalActions && Send(owner, action).Suppress, "whisper alone cannot enable local actions");
        FileSystem.Data[path] = """{"AllowLocalActions":true,"MaxMessageLength":9}""";
        ReloadChatPolicy(host);
        Check(chatConfig.Current.WhisperRange == 0 && Send(owner, whisper).Suppress, "actions independent of whisper");
        foreach (var malformed in new[] { "/me", "/Me abc", "/meet", "/me  wave", "/me\twave", "/me <a>", "/me waves!" })
            Check(Send(owner, malformed).Suppress, "reserved malformed or oversized action " + malformed);
        var gesture = Send(owner, action);
        Check(gesture.Sender == owner && gesture.Message == "* waves *" && Delivered(gesture, edge.Owner)
            && !Delivered(gesture, far.Owner) && !Delivered(gesture, dead.Owner), "exact final length and ordinary inclusive range");
        Check(Send(owner).Suppress, "action consumes ordinary cooldown");
        FileSystem.Data[path] = """{"AllowLocalActions":true,"WhisperRange":10}""";
        ReloadChatPolicy(host);
        var both = chatConfig.Current;
        foreach (var bad in new[] { """{"AllowLocalActions":1}""", """{"AllowLocalActions":true,"AllowLocalActions":false}""" })
        {
            FileSystem.Data[path] = bad;
            ReloadChatPolicy(host);
            Check(chatConfig.Current == both && both.AllowLocalActions && both.WhisperRange == 10, "invalid flag retains both chat options");
        }
        RealTime.NowDouble++;
        foreach (var nested in new[] { "/me /team hi", "/me /emote city.greet", "/me /whisper hi", "/team /me waves", "/whisper /me waves" })
            Check(Send(owner, nested).Suppress, "no nested local action " + nested);
        var filtered = Send(owner, action, c => c != near.Owner);
        Check(Delivered(filtered, edge.Owner) && !Delivered(filtered, near.Owner) && !Delivered(filtered, far.Owner),
            "prior filter narrows local action without applying whisper range");
        RealTime.NowDouble++;
        var original = sessions[owner.Id];
        var stale = Send(owner, action, _ => { sessions[owner.Id] = new Session { Owner = owner }; return true; });
        Check(!stale.Suppress && !Delivered(stale, near.Owner), "replacement sender session withdraws pending action");
        sessions[owner.Id] = original;
        RealTime.NowDouble++;
        var predefined = Send(owner, "/emote city.bow");
        Check(predefined.Message == "* bows *" && Delivered(predefined, edge.Owner) && Send(owner, action).Suppress,
            "predefined emote still resolves and throttles free text");
        RealTime.NowDouble++;
        var teamOnly = Send(owner, "/team waves");
        Check(teamOnly.Message == "/team waves" && Delivered(teamOnly, far.Owner) && Send(owner, action).Suppress,
            "team stays independent of action range and formatting");
        RealTime.NowDouble = 476;
        const string yell = "/yell hello";
        Check(Send(owner, yell).Suppress, "disabled yell cannot fall through");
        FileSystem.Data[path] = """{"WhisperRange":10,"TeamRange":900,"YellRange":800,"YellCooldownSeconds":4,"AllowLocalActions":true,"AllowSceneDescriptions":true}""";
        ReloadChatPolicy(host);
        foreach (var bad in new[] { "/yell", "/Yell hi", "/yelling hi", "/yell  hi", "/yell /team hi",
            "/yell /whisper hi", "/whisper /yell hi", "/team /yell hi", "/me /yell hi" })
            Check(Send(owner, bad).Suppress, "no malformed or nested yell " + bad);
        Rpc.Caller = owner;
        CheckReach(10,800,900);
        foreach (var french in new[] { false, true })
        {
            Time.NowDouble++;
            var count = replies.Count;
            ReadChatRanges(french);
            var ranges = french
                ? "Discussion de proximité : 600 unités | /whisper : 10 unités | /me : activé | /do : activé | /yell : 800 unités, délai de 4 s | /team : 900 unités"
                : "Nearby chat: 600 units | /whisper: 10 units | /me: on | /do: on | /yell: 800 units, 4s cooldown | /team: 900 units";
            Check(replies.Count == count + 1 && recipients.Last() == (owner, owner.Id)
                && replies.Last() == ReplyStatus(owner) + ranges, "private mixed range reply " + french);
        }
        Rpc.Caller = previousCaller;
        far.Position = new(800);
        edge.Position = new(800.01f);
        var loud = Send(owner, yell, c => c != near.Owner);
        Check(loud.Message == yell && loud.Sender == owner && Delivered(loud, far.Owner)
            && !Delivered(loud, edge.Owner) && !Delivered(loud, near.Owner), "yell exact edge and prior denial");
        Check(Send(owner).Suppress && Send(owner, whisper).Suppress && Send(owner, teamOnly.Message).Suppress,
            "yell also consumes shared cooldown");
        RealTime.NowDouble++;
        Check(!Delivered(Send(owner), far.Owner) && Delivered(Send(near.Owner, yell), owner),
            "ordinary range unchanged and yell clock per sender");
        RealTime.NowDouble++;
        var quietAgain = Send(owner, whisper);
        Check(Delivered(quietAgain, near.Owner) && !Delivered(quietAgain, far.Owner), "whisper during yell cooldown stays local");
        RealTime.NowDouble = 478.5;
        YellStatus("yell cooldown",800,1500);
        YellStatus("same ID different caller",800,-1,stale:true);
        RealTime.NowDouble = 475;
        YellStatus("rollback",800,-1);
        RealTime.NowDouble = double.NaN;
        YellStatus("nonfinite",800,-1);
        RealTime.NowDouble = 479.9995;
        YellStatus("fractional millisecond",800,1);
        RealTime.NowDouble = 480;
        var yellSession = sessions[owner.Id];
        var savedChatAt = yellSession.LastChatAt;
        try
        {
            yellSession.LastChatAt = 479.75;
            YellStatus("ordinary cooldown",800,750);
        }
        finally { yellSession.LastChatAt = savedChatAt; }
        // Delivery's FindLivePlayer falls back to actor even when Scene.Players no longer contains it.
        var actorIndex = Scene.Players.IndexOf(actor);
        Check(actorIndex >= 0 && additionalPlayers.TryAdd(owner,null),"simulate absent pawn in both lookup paths");
        Scene.Players.RemoveAt(actorIndex);
        try
        {
            Check(FindLivePlayer(owner) == null && ReferenceEquals(Connection.Find(owner.Id),owner),"only the pawn is absent");
            YellStatus("missing live pawn",800,-1);
        }
        finally
        {
            additionalPlayers.Remove(owner);
            Scene.Players.Insert(actorIndex,actor);
        }
        Check(chatTimeouts.TryPause(owner.SteamId.Value,1,DateTimeOffset.UtcNow),"pause before yell availability");
        try { YellStatus("temporary pause",800,-1); }
        finally { Check(chatTimeouts.Resume(owner.SteamId.Value,DateTimeOffset.UtcNow),"restore chat after availability"); }
        YellStatus("exact expiry",800,0);
        RealTime.NowDouble = 479.999;
        Check(Send(owner, yell).Suppress, "yell still cooling after ordinary wait");
        RealTime.NowDouble = 480;
        var moved = Send(owner, yell, _ => { far.Position = new(801); return true; });
        Check(!moved.Suppress && !Delivered(moved, far.Owner) && far.Position == new Vector3(801),
            "exact yell deadline rechecks movement after prior filter");
        RealTime.NowDouble = 484;
        var oldPolicy = chatConfig.Current;
        var staleYell = Send(owner, yell, _ => { ReloadChatPolicy(host); return true; });
        Check(!staleYell.Suppress && !Delivered(staleYell, near.Owner) && chatConfig.Current != oldPolicy,
            "equivalent policy turnover inside prior filter withdraws yell");
        far.Position = new(600.01f);
        edge.Position = new(600);
        FileSystem.Data[path] = example;
        ReloadChatPolicy(host);

        RealTime.NowDouble = 485;
        foreach (var message in new[] { "hello", "/emote city.greet" })
        {
            void RejectAfter(Action change, string reason)
            {
                RealTime.NowDouble++;
                var changed = false;
                var sent = Send(owner, message, _ => { change(); changed = true; return true; });
                Check(!sent.Suppress && !Delivered(sent, near.Owner) && changed, message + " withdrawn after " + reason);
            }
            RejectAfter(() => near.Position = new(601), "listener movement");
            near.Position = new(10);
            RejectAfter(() => Connection.All.Remove(owner), "sender departure");
            Connection.All.Add(owner);
            var current = sessions[near.Owner.Id];
            RejectAfter(() => sessions[near.Owner.Id] = new Session { Owner = near.Owner }, "listener session replacement");
            sessions[near.Owner.Id] = current;
        }
        RealTime.NowDouble = 492;
        Func<Connection,bool> prior = c => c != near.Owner;
        foreach (var invalid in new[] { "/emote", "/EMOTE city.greet", "/emotefr city.missing", "/emote city.greet extra" })
            Check(Send(owner, invalid).Suppress, "invalid emote suppressed " + invalid);
        Check(Send(owner, "/emote city.greet", suppressed: true).Suppress, "prior emote suppression respected");
        var wave = Send(owner, "/emote city.greet", prior);
        Check(wave.Message == "* waves *" && Delivered(wave, owner) && Delivered(wave, edge.Owner)
            && !Delivered(wave, near.Owner) && !Delivered(wave, far.Owner) && !Delivered(wave, dead.Owner),
            "emote intersects existing filter and live inclusive proximity");
        RealTime.NowDouble = 492.999;
        Check(Send(owner).Suppress && Send(owner, "/emotefr city.greet").Suppress, "emote shares ordinary chat cooldown");
        RealTime.NowDouble = 493;
        var frenchWave = Send(owner, "/emotefr city.greet");
        Check(frenchWave.Message == "* salue *" && Delivered(frenchWave, near.Owner) && !Delivered(frenchWave, far.Owner),
            "French emote at exact deadline");
        RealTime.NowDouble++;
        var bow = Send(owner, "/emotefr city.bow");
        Check(bow.Message == "* bows *" && Delivered(bow, near.Owner), "French emote falls back to approved English");
        RealTime.NowDouble = 500;
        var blocked = Send(owner, prior: prior, suppressed: true);
        Check(blocked.Suppress && blocked.RecipientFilter == prior, "existing suppression preserved");
        Check(!Send(null).Suppress, "native system messages untouched");
        Check(Send(unready.Owner).Suppress, "unready sender suppressed");
        Networking.IsHost = false;
        Check(Send(owner).Suppress, "no relay without host");
        Networking.IsHost = true;
        Check(Send(owner, "<b>no</b>").Suppress && Send(owner, new string('x', 257)).Suppress,
            "invalid chat cannot consume cooldown");
        var accepted = Send(owner, prior: prior);
        Check(Delivered(accepted, owner) && Delivered(accepted, edge.Owner) && !Delivered(accepted, far.Owner),
            "inclusive 600-unit edge and outside exclusion");
        Check(!Delivered(accepted, near.Owner) && !Delivered(accepted, dead.Owner) && !Delivered(accepted, removed.Owner),
            "existing filter intersects live players");
        edge.Position = new(900);
        Check(!Delivered(accepted, edge.Owner), "movement removes formerly eligible listener");
        far.Position = new(20);
        Check(!Delivered(accepted, far.Owner), "late arrival cannot join ordinary chat");
        far.Position = new(600.01f);
        Check(Delivered(Send(near.Owner), owner), "sender clocks independent");
        RealTime.NowDouble = 500.999;
        Check(Send(owner).Suppress, "below cooldown");
        RealTime.NowDouble = 501;
        actor.Health = 0;
        Check(Send(owner).Suppress, "dead sender");
        actor.Health = 100;
        Scene.Players.Remove(actor);
        Check(Send(owner).Suppress, "absent source cannot relay");
        Scene.Players.Add(actor);
        var boundary = Send(owner);
        Check(Delivered(boundary, near.Owner) && !Delivered(boundary, edge.Owner), "exact cooldown uses current positions");

        FileSystem.Data[path] = """{"ProximityRange":10,"MessageCooldownMilliseconds":250,"MaxMessageLength":5}""";
        ReloadChatPolicy(near.Owner);
        RealTime.NowDouble += 0.25;
        Check(Send(owner).Suppress, "non-host reload ignored");
        ReloadChatPolicy(host);
        Check(Send(owner, "longer").Suppress, "new length limit");
        var local = Send(owner);
        Check(Delivered(local, near.Owner) && !Delivered(local, far.Owner), "shorter range and cooldown apply immediately");
        near.Position = new(11);
        RealTime.NowDouble += 0.25;
        var outside = Send(owner);
        Check(Delivered(outside, owner) && !Delivered(outside, near.Owner), "one unit beyond reloaded range");
        FileSystem.Data[path] = """{"ProximityRange":600,"MaxMessageLength":0}""";
        ReloadChatPolicy(host);
        RealTime.NowDouble += 0.25;
        var retained = Send(owner);
        Check(Delivered(retained, owner) && !Delivered(retained, near.Owner), "invalid reload retains whole policy");
        FileSystem.Data[path] = "{}";
        ReloadChatPolicy(host);
        RealTime.NowDouble++;
        Check(Delivered(Send(owner, "longer"), near.Owner), "explicit reset restores defaults");
        const string team = "/team meeting at the quay";
        void Change(Connection player, string role)
        {
            Time.NowDouble++;
            RunRoleplay(player,role,sessions[player.Id].Route.Ticket);
        }
        ChatMessageEvent Team(Func<Connection,bool> filter = null)
        {
            RealTime.NowDouble++;
            return Send(owner,team,filter);
        }
        Change(near.Owner,"courier");
        Check(Send(owner,team).Suppress, "proximity cooldown also blocks team");
        RealTime.NowDouble++;
        foreach (var invalid in new[] { "/team", "/team ", "/Team text", "/teamwork", "/team  extra",
            "/team\tbody", "/team <invalid>", "/team " + new string('x',251) })
            Check(Send(owner,invalid).Suppress, "reserved malformed team message never falls back");
        var group = Send(owner,team);
        Check(!group.Suppress && group.Message == team && group.Sender == owner && Delivered(group,owner)
            && Delivered(group,far.Owner) && !Delivered(group,near.Owner), "team preserves native text and exact role across distance");
        Check(!Delivered(group,dead.Owner) && !Delivered(group,removed.Owner) && !Delivered(group,unready.Owner)
            && !Delivered(group,null), "team excludes dead, destroyed and unready members");
        Check(Send(owner).Suppress, "team consumes proximity cooldown");
        var intersection = Team(c => c != far.Owner);
        Check(Delivered(intersection,owner) && !Delivered(intersection,far.Owner) && !Delivered(intersection,near.Owner),
            "prior filter intersects team without widening");
        Change(near.Owner,"citizen");
        Check(!Delivered(group,near.Owner) && Delivered(Team(),near.Owner), "late job match only joins a new message");
        var remote = far.Owner;
        Check(!Delivered(Team(_ => { Change(remote,"courier"); return true; }),remote),
            "recipient job change inside prior filter withdraws delivery");
        Check(!Delivered(group,remote), "captured teammate excluded while in another job");
        Change(remote,"citizen");
        Check(Delivered(group,remote), "captured teammate eligible after returning within the same session");
        Check(!Delivered(Team(_ => { Change(owner,"courier"); return true; }),remote),
            "sender job change inside prior filter withdraws delivery");
        Change(owner,"citizen");
        Check(!Delivered(Team(_ => { far.Health = 0; return true; }),remote), "recipient death during filter");
        far.Health = 100;
        Check(!Delivered(Team(_ => { actor.IsDestroyed = true; return true; }),remote), "destroyed sender during filter");
        actor.IsDestroyed = false;
        Check(!Delivered(Team(_ => { far.Owner = near.Owner; return true; }),remote), "recipient ownership changed during filter");
        far.Owner = remote;
        Check(!Delivered(Team(_ => { additionalPlayers[remote] = new Actor { Owner = remote }; return true; }),remote),
            "replacement player data cannot receive stale team message");
        additionalPlayers[remote] = far;
        var old = Team();
        CloseProfile(remote);
        Check(OpenProfile(remote) && !Delivered(old,remote) && !Delivered(group,remote) && Delivered(Team(),remote),
            "same connection replacement recipient session requires fresh team selection");
        old = Team();
        CloseProfile(owner);
        Check(OpenProfile(owner) && !Delivered(old,remote) && !Delivered(old,near.Owner) && Delivered(Team(),remote),
            "same connection replacement sender invalidates old filter for all teammates");
        var alias = new Connection { SteamId = remote.SteamId, Id = remote.Id };
        Check(!Delivered(Team(),alias), "replacement connection identity excluded");

        const string scopedTeam = """{"TeamRange":11,"ProximityRange":5}""";
        FileSystem.Data[path] = scopedTeam;
        ReloadChatPolicy(host);
        var scoped = Team();
        Check(Delivered(scoped, owner) && Delivered(scoped, near.Owner) && !Delivered(scoped, remote),
            "team includes same job at eleven beyond plain range and excludes remote teammate");
        far.Position = new(10);
        Check(!Delivered(scoped, remote) && Delivered(Team(), remote), "late teammate needs a fresh selection");
        far.Position = new(600.01f);
        FileSystem.Data[path] = """{"TeamRange":-1}""";
        ReloadChatPolicy(host);
        Check(Delivered(scoped, near.Owner) && !Delivered(Team(), remote), "invalid edit keeps scoped policy and existing selection");
        FileSystem.Data[path] = "{}";
        ReloadChatPolicy(host);
        Check(!Delivered(scoped, near.Owner) && Delivered(Team(), remote), "omission restores job-wide for new messages only");
        FileSystem.Data[path] = scopedTeam;
        ReloadChatPolicy(host);
        void WithdrawTeam(Action change, string reason)
        {
            var ran = false;
            var selected = Team(_ => { change(); ran = true; return true; });
            Check(!selected.Suppress && !Delivered(selected, near.Owner) && ran, "scoped team withdrawal after " + reason);
        }
        WithdrawTeam(() => near.Position = new(11.01f), "listener leaves range");
        near.Position = new(11);
        WithdrawTeam(() => actor.Position = new(23), "sender leaves range");
        actor.Position = new(0);
        WithdrawTeam(() => Change(near.Owner, "courier"), "recipient switches job");
        Check(!Delivered(Team(), near.Owner), "different job excluded even at exact boundary");
        Change(near.Owner, "citizen");
        var beforeReload = chatConfig.Current;
        WithdrawTeam(() => ReloadChatPolicy(host), "equivalent policy replacement");
        Check(chatConfig.Current != beforeReload && Delivered(Team(), near.Owner), "fresh team selection uses new policy");
        FileSystem.Data[path] = "{}";
        ReloadChatPolicy(host);
        const string settings = "darkrp/settings.json";
        var saved = FileSystem.Data[settings];
        var active = Team();
        FileSystem.Data[settings] = """{"Modules":{"Jobs":false}}""";
        RpConfig.ReloadCommand(host);
        Check(!Delivered(active,remote) && Team().Suppress, "jobs shutdown cannot turn team into global delivery");
        FileSystem.Data[settings] = saved;
        RpConfig.ReloadCommand(host);
        foreach (var module in new[] { "Characters", "Communication" })
        {
            bool Pause(Connection _)
            {
                FileSystem.Data[settings] = "{\"Modules\":{\"" + module + "\":false}}";
                RpConfig.ReloadCommand(host);
                return true;
            }
            void Restore()
            {
                FileSystem.Data[settings] = saved;
                RpConfig.ReloadCommand(host);
            }
            Check(!Delivered(Team(Pause),remote) && !RpConfig.Current.Enabled(module),
                module + " shutdown inside prior team filter withdraws recipient");
            Restore();
            RealTime.NowDouble++;
            Check(!Delivered(Send(owner, prior: Pause),near.Owner) && !RpConfig.Current.Enabled(module),
                module + " shutdown inside prior proximity filter withdraws recipient");
            Check(Team().Suppress && Send(owner).Suppress, module + " pause suppresses team and proximity");
            Restore();
            Check(Delivered(Team(),remote), module + " resumes with prior role membership");
            RealTime.NowDouble++;
            var resumed = Send(owner);
            Check(Delivered(resumed,near.Owner) && !Delivered(resumed,remote), module + " resumes without global fallback");
        }
        Application.IsDedicatedServer = false;
        Check(Team().Suppress, "team stays suppressed outside dedicated host");
        Application.IsDedicatedServer = true;
        Scene.Players.Remove(actor);
        Check(Team().Suppress, "missing live team source stays suppressed");
        Scene.Players.Add(actor);
        Check(Delivered(Team(),remote) && !Log.Lines.Any(line => line.Contains(team)), "team recovers without host text logging");
        var catalog = new JobCatalogStartup(Scene);
        var mounts = ResourceLibrary.Mounted;
        const string optional = "harbor.dock_clerk";
        ResourceLibrary.Mounted = [new JobResource { SchemaVersion = 1, JobId = optional, DisplayName = "Clerk" }];
        FileSystem.Data[JobApprovals.Path] = """{"harbor.dock_clerk":{"MaxOccupants":2}}""";
        ((ISceneStartup)catalog).OnHostInitialize();
        Time.NowDouble++;
        foreach (var member in new[] {owner,remote})
        {
            Rpc.Caller = member;
            RequestJob(optional);
        }
        var clerks = Team();
        Check(Delivered(clerks,remote) && !Delivered(clerks,near.Owner) && sessions[owner.Id].CustomJob == optional,
            "approved optional team distinct from underlying Citizen");
        FileSystem.Data[JobApprovals.Path] = "{}";
        JobCatalogStartup.RefreshCommand(host);
        Check(!Delivered(clerks,remote) && Team().Suppress, "optional revocation closes existing and new team delivery");
        ResourceLibrary.Mounted = mounts;
        catalog.Dispose();
        CloseProfile(owner);
        RealTime.NowDouble++;
        Check(Send(owner).Suppress, "departed session cannot send");
    }
}
