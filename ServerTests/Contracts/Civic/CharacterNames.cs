namespace Sandbox
{
    [Flags] internal enum FindMode { Enabled = 1, InSelf = 2, InAncestors = 4 }
    public partial class GameObject
    {
        internal Actor Resident;
        internal GameObject Components => this;
        internal T Get<T>(FindMode mode) where T : class
        {
            for (var node = mode.HasFlag(FindMode.InSelf) ? this : Parent; node != null;
                node = mode.HasFlag(FindMode.InAncestors) ? node.Parent : null)
                if (node.Resident is T player && (!mode.HasFlag(FindMode.Enabled) || node.Resident.Active))
                    return player;
            return null;
        }
    }
}

public sealed partial class GameManager
{
    private readonly List<(Connection Target,Guid Recipient,string Message)> cards = [];
    private readonly List<(Connection,Guid,Guid,string,string,int)> characterSnapshots = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveMyCharacterCard(Guid recipient,string message,bool capture = true) =>
        cards.Add((Rpc.Recipient,recipient,message));

    private readonly List<(Connection Target,Guid Recipient,Guid Token,string Status,int Wait)> draftReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveNameDraft(Guid recipient,Guid request,string status,int waitSeconds,bool capture = true) =>
        draftReplies.Add((Rpc.Recipient,recipient,request,status,waitSeconds));

    private readonly List<(Connection Target,Guid Recipient,Guid Token,string Mode,bool Hidden,int Range)> preferences = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveIdentifyPreference(Guid recipient,Guid request,string mode,bool hidden,int range,bool capture = true) =>
        preferences.Add((Rpc.Recipient,recipient,request,mode,hidden,range));

    private readonly List<(Connection Target,Guid Recipient,Guid Token,Guid Version)> clearReviews = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveNameClearReview(Guid recipient,Guid request,Guid version,bool capture = true) =>
        clearReviews.Add((Rpc.Recipient,recipient,request,version));

    private void ExerciseNames(bool enabled, bool ownOnly, TestJournal disk)
    {
        var first = new Connection { SteamId = 8041, DisplayName = "Resident A" };
        var peer = new Connection { SteamId = 8042, DisplayName = "Resident B" };
        Connection.All.AddRange([first, peer]);
        Check(OpenProfile(first) && OpenProfile(peer), "admit name applicants");
        var writes = LocalStore.Writes.Count;
        void Request(Connection caller, string command, string expected)
        {
            Time.NowDouble++;
            recipients.Clear();
            replies.Clear();
            RunRoleplay(caller, command, sessions[caller.Id].Route.Ticket);
            Check(replies.Single() == ReplyStatus(caller) + expected && recipients.Single() == (caller, caller.Id)
                && Rpc.Recipient == null && notices.Count == 0 && LocalStore.Writes.Count == writes,
                "private name response " + expected);
        }
        Guid ReviewClear(bool eligible = true,string displayed = null,bool nullDisplay = false)
        {
            var prior = (characterNames.Get(peer.Id),replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count);
            clearReviews.Clear();
            var token = Guid.NewGuid();
            Rpc.Caller = peer;
            Time.NowDouble += 0.25;
            if (displayed != null || nullDisplay) ReadDisplayedNameClearReview(displayed,token);
            else ReadNameClearReview(token);
            var row = clearReviews.Single();
            Check(row == (peer,peer.Id,token,row.Version) && (row.Version != Guid.Empty) == eligible
                && Rpc.Recipient == null && prior == (characterNames.Get(peer.Id),replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count),
                "clear review returns only this admission's opaque version or unavailable");
            return row.Version;
        }
        void ConfirmReview(Guid version,string expectedName,string message = "Review the name clear again.",double advance = 0.25)
        {
            Time.NowDouble += advance;
            replies.Clear();
            recipients.Clear();
            Rpc.Caller = peer;
            ConfirmNameClear(version,false);
            Check(characterNames.Get(peer.Id) == expectedName && replies.Single() == ReplyStatus(peer) + message
                && recipients.Single() == (peer,peer.Id) && Rpc.Recipient == null && notices.Count == 0 && LocalStore.Writes.Count == writes,
                "clear confirmation scoped to exact current name version " + message);
        }
        void Preference(Connection caller,string mode,bool hiddenByPolicy,int range,string turnover = null)
        {
            var session = sessions[caller.Id];
            var before = (session.HideFromIdentify,replies.Count,notices.Count,LocalStore.Writes.Count);
            var token = Guid.NewGuid();
            preferences.Clear();
            Rpc.Caller = caller;
            Time.NowDouble += 0.25;
            // A replacement admission has its own request clock. Probe throttling only on stable reads.
            if (turnover == null) ReadIdentifyPreference(Guid.Empty);
            ReadIdentifyPreference(token);
            if (turnover == null) ReadIdentifyPreference(Guid.NewGuid());
            Check((mode == null ? preferences.Count == 0 : preferences.Single() == (caller,caller.Id,token,mode,hiddenByPolicy,range))
                && Rpc.Recipient == null && before == (session.HideFromIdentify,replies.Count,notices.Count,LocalStore.Writes.Count),
                "private effective visibility without override change " + (turnover ?? mode ?? "retired caller"));
        }
        void Draft(Connection caller,string draft,string status,int wait)
        {
            var previous = (characterNames.Get(caller.Id),replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count);
            var token = Guid.NewGuid();
            draftReplies.Clear();
            Rpc.Caller = caller;
            Time.NowDouble += 0.25;
            ReadNameDraft(draft,Guid.Empty);
            ReadNameDraft(draft,token);
            ReadNameDraft(draft,Guid.NewGuid());
            Check((status == null ? draftReplies.Count == 0 : draftReplies.Single() == (caller,caller.Id,token,status,wait))
                && Rpc.Recipient == null && previous == (characterNames.Get(caller.Id),replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count),
                "one private name status, no echo or name mutation " + status);
        }
        void Rules(Connection caller, bool french, string expected, string draft = null)
        {
            Time.NowDouble += 0.25;
            replies.Clear();
            recipients.Clear();
            Rpc.Caller = caller;
            var prior = characterNames.Get(caller.Id);
            if (draft == null) ReadCharacterNameRules(french);
            else CheckCharacterName(draft,french);
            Check((expected == null ? replies.Count == 0 && recipients.Count == 0
                : replies.Single() == ReplyStatus(caller) + expected && recipients.Single() == (caller, caller.Id))
                && Rpc.Recipient == null && notices.Count == 0 && LocalStore.Writes.Count == writes,
                "private name rules without disclosure or profile writes");
            Check(characterNames.Get(caller.Id) == prior,"checking a draft leaves the session name intact");
        }
        void Change(Connection caller,string draft,bool french,string expected,double advance = 0.25,bool firstOnly = false)
        {
            Time.NowDouble += advance;
            replies.Clear();
            recipients.Clear();
            Rpc.Caller = caller;
            if (firstOnly) SetFirstCharacterName(draft,french);
            else if (draft == null) ClearCharacterName(french);
            else SubmitCharacterName(draft,french);
            Check((expected == null ? replies.Count == 0 && recipients.Count == 0
                : replies.Single() == ReplyStatus(caller) + expected && recipients.Single() == (caller,caller.Id))
                && Rpc.Recipient == null && notices.Count == 0 && LocalStore.Writes.Count == writes,
                "private name action " + expected);
        }
        const string ready = "Character names: enabled | Clearing allowed: yes | Rename wait remaining: 0 s";
        const string hidden = "Your RP name is hidden from the player list this session.";
        const string visible = "Your RP name is visible in the player list this session.";
        const string unavailable = "Character name visibility unavailable.";
        const string missing = "Aim at a nearby player with a character name.";
        GameObject Body(Connection player)
        {
            var actor = additionalPlayers[player] = new Actor { Owner = player, Scene = Scene };
            return new GameObject(Scene) { Resident = actor };
        }
        void SnapshotCard(Connection caller,string name,string job,int tint)
        {
            var profile = Accounts.Get(caller.Id);
            var pawn = FindLivePlayer(caller);
            var before = (replies.Count,cards.Count,notices.Count,LocalStore.Writes.Count,pawn.ClothingPreset,sessions[caller.Id].NextAppearance);
            Time.NowDouble++;
            Rpc.Caller = caller;
            var nonce = Guid.NewGuid();
            characterSnapshots.Clear();
            FetchCharacterSnapshot(Guid.Empty);
            FetchCharacterSnapshot(nonce);
            Check((name == null ? characterSnapshots.Count == 0 :
                    characterSnapshots.Single() == (caller,caller.Id,nonce,name,job,tint))
                && Rpc.Recipient == null && ReferenceEquals(profile,Accounts.Get(caller.Id))
                && before == (replies.Count,cards.Count,notices.Count,LocalStore.Writes.Count,pawn.ClothingPreset,sessions[caller.Id].NextAppearance),
                "private character snapshot omits unavailable fields without changing the pawn or profile");
        }
        void Card(Connection caller,string expected,bool french = false)
        {
            var profile = Accounts.Get(caller.Id);
            var pawn = FindLivePlayer(caller);
            var prior = (replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count,
                characterNames.Get(caller.Id),pawn.ClothingPreset,sessions[caller.Id].NextAppearance);
            Time.NowDouble++;
            cards.Clear();
            Rpc.Caller = caller;
            ReadMyCharacterCard(french);
            Check((expected == null ? cards.Count == 0 : cards.Single() == (caller,caller.Id,expected))
                && Rpc.Recipient == null && ReferenceEquals(profile,Accounts.Get(caller.Id))
                && prior == (replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count,
                    characterNames.Get(caller.Id),pawn.ClothingPreset,sessions[caller.Id].NextAppearance),
                "private card uses only the current admission without changing the character " + expected);
        }
        var target = new GameObject(Scene) { Parent = Body(first) };
        Scene.Trace.GameObject = Body(peer);
        Scene.Trace.HitPosition = new(160);
        Request(first, "who", missing);
        Check(Scene.Trace.End.X == (enabled && !ownOnly ? 160 : 0),
            "first rp who respects scene policy before any name command");
        Scene.Trace.GameObject = target;
        const string submit = "name Éloïse Roy";
        if (enabled && !ownOnly)
        {
            var cardAdmission = sessions[first.Id];
            var cardPawn = additionalPlayers[first];
            var nextCardAdmission = new Session { Owner = first };
            var nextCardPawn = new Actor { Owner = first, Scene = Scene };
            try
            {
                Rpc.OnNextRecipient = _ => sessions[first.Id] = nextCardAdmission;
                SnapshotCard(first,null,null,0);
                Check(ReferenceEquals(sessions[first.Id],nextCardAdmission),"same-caller readmission retires the private card snapshot");
                sessions[first.Id] = cardAdmission;
                Rpc.OnNextRecipient = _ => additionalPlayers[first] = nextCardPawn;
                Card(first,null,true);
                Check(ReferenceEquals(additionalPlayers[first],nextCardPawn),"replacement pawn retires the localized card");
            }
            finally
            {
                Rpc.OnNextRecipient = null;
                sessions[first.Id] = cardAdmission;
                additionalPlayers[first] = cardPawn;
            }
        }
        SnapshotCard(first,"","drn.citizen",0);
        Card(first,(enabled ? "RP name: Unnamed\n" : "") + "Job: drn.citizen\nClothing tint: original");
        if (!enabled)
        {
            Rules(first,false,"Character names: disabled | Clearing allowed: no | Rename wait remaining: 0 s");
            Rules(first,true,"Vérification du nom indisponible.","Éloïse Roy");
            Draft(first,"Éloïse Roy","unavailable",-1);
            Preference(first,"unavailable",false,0);
            Change(first,"Ana",true,"Les noms de personnage sont désactivés.");
            Request(first, "namevisibility hide", unavailable);
            Request(first, "namevisibility default", unavailable);
            Request(first, "clearname", "Character names are disabled.");
            Request(first, "name", "Character names are disabled.");
            Request(first, submit, "Character names are disabled.");
        }
        else
        {
            const string accepted = "Character name: Éloïse Roy (this session).";
            Request(first, "name", "No character name yet. Choose one in the city guide.");
            Rules(peer,true,"Nom disponible, sans réservation. Délai restant : 0 s","ÉLOÏSE ROY");
            Draft(peer,"Éloïse Roy","available",0);
            Request(first, submit, accepted);
            var namedAt = Time.NowDouble;
            Rules(first,true,"Noms de personnage : activés | Effacement autorisé : oui | Délai restant : 60 s");
            Rules(peer,false,ready);
            Rules(first,false,"This is already your name. Rename wait remaining: 60 s","Éloïse Roy");
            Rules(first,false,"Name available. No reservation made. Rename wait remaining: 59 s","Ana");
            Rules(peer,false,"That name is already taken. Rename wait remaining: 0 s","ÉLOÏSE ROY");
            Rules(peer,false,"Use 3–32 characters: Latin letters with spaces, hyphens or apostrophes between letters. Rename wait remaining: 0 s","Ana3");
            Draft(first,"Éloïse Roy","unchanged",59);
            Draft(first,"Ana","available",58);
            Draft(peer,"Éloïse Roy","taken",0);
            Draft(peer,"Ana3","invalid",0);
            Request(first, "name", accepted);
            Check(first.DisplayName == "Resident A", "RP name preserves platform identity");
            var resident = additionalPlayers[first];
            resident.ClothingPreset = 6;
            try
            {
                SnapshotCard(first,"Éloïse Roy","drn.citizen",6);
                Card(first,"Nom RP : Éloïse Roy\nMétier : drn.citizen\nTeinte des vêtements : vert sauge (légère)",true);
                if (!ownOnly)
                {
                    const string policyPath = "darkrp/settings.json";
                    var previousPolicy = FileSystem.Data[policyPath];
                    var policyConsole = new Connection { IsHost = true };
                    const string baseCard = "RP name: Éloïse Roy\nJob: drn.citizen";
                    const string retiredTint = " — This tint is no longer available. You can restore the original tint.";
                    try
                    {
                        FileSystem.Data[policyPath] = """{"DisabledClothingHues":["sage"]}""";
                        RpConfig.ReloadCommand(policyConsole);
                        Card(first,"Nom RP : Éloïse Roy\nMétier : drn.citizen\nTeinte des vêtements : vert sauge (légère) — Cette teinte n’est plus disponible. Vous pouvez rétablir la teinte d’origine.",true);
                        FileSystem.Data[policyPath] = """{"Modules":{"FullStrengthTints":false}}""";
                        RpConfig.ReloadCommand(policyConsole);
                        Card(first,baseCard + "\nClothing tint: sage (light)");
                        resident.ClothingPreset = 2;
                        Card(first,baseCard + "\nClothing tint: sage" + retiredTint);
                        resident.ClothingPreset = 12;
                        FileSystem.Data[policyPath] = """{"Modules":{"ExtendedTints":false}}""";
                        RpConfig.ReloadCommand(policyConsole);
                        Card(first,baseCard + "\nClothing tint: plum (light)" + retiredTint);
                        resident.ClothingPreset = 0;
                        Card(first,baseCard + "\nClothing tint: original");
                        resident.ClothingPreset = 6;
                        FileSystem.Data[policyPath] = """{"Modules":{"Appearance":false}}""";
                        RpConfig.ReloadCommand(policyConsole);
                        Card(first,baseCard);
                        SnapshotCard(first,"Éloïse Roy","drn.citizen",-1);
                    }
                    finally
                    {
                        FileSystem.Data[policyPath] = previousPolicy;
                        RpConfig.ReloadCommand(policyConsole);
                    }
                    Card(first,baseCard + "\nClothing tint: sage (light)");
                }
                resident.Owner = peer;
                Card(first,"RP name: Éloïse Roy\nJob: drn.citizen");
                SnapshotCard(first,"Éloïse Roy","drn.citizen",-1);
                var admission = sessions[first.Id];
                var previousJob = admission.CustomJob;
                admission.CustomJob = "archive.retired";
                try
                {
                    Card(first,"RP name: Éloïse Roy");
                    SnapshotCard(first,"Éloïse Roy","",-1);
                    Check(admission.CustomJob == "archive.retired","card does not change a withdrawn role");
                }
                finally { admission.CustomJob = previousJob; }
            }
            finally
            {
                resident.Owner = first;
                resident.ClothingPreset = 0;
            }
            Request(peer, "name ÉLOÏSE ROY", "That character name is already taken.");
            if (ownOnly)
            {
                Request(peer, "who", missing);
                Request(first, "namevisibility show", unavailable);
                Request(first, "namevisibility default", unavailable);
                Check(Scene.Trace.End == default, "zero range skips player trace");
                Request(first, "name", accepted);
                const string wait = "Please wait before changing your character name.";
                const string empty = "You have no character name to clear.";
                Time.NowDouble = namedAt + 57.75;
                Rules(first,false,"Character names: enabled | Clearing allowed: yes | Rename wait remaining: 2 s");
                Request(first, "clearname", wait);
                Request(first, "clearname", "Character name cleared for this session.");
                Request(peer, submit, accepted);
                Request(first, "clearname", empty);
                Request(first, "name Ana", wait + " Remaining wait: 57 s.");
                Request(peer, "name", accepted);
                CloseProfile(first);
                Connection.All.Remove(first);
                var rejoined = new Connection { SteamId = first.SteamId, Id = first.Id };
                Connection.All.Add(rejoined);
                Check(OpenProfile(rejoined), "readmit cleared name session");
                SnapshotCard(first,null,"",-1);
                Card(first,null);
                Card(rejoined,"RP name: Unnamed\nJob: drn.citizen");
                Rules(first,false,null);
                Rules(first,true,null,"Ana");
                Draft(first,"Ana",null,0);
                Preference(first,null,false,0);
                Preference(rejoined,"unavailable",false,0);
                Rules(rejoined,false,ready);
                Request(rejoined, "name Ana", "Character name: Ana (this session).");
                CloseProfile(rejoined);
                CloseProfile(peer);
                Connection.All.Clear();
                return;
            }
            Request(peer, "who", "RP name: Éloïse Roy");
            Check(Scene.Trace.End.X == 160, "default identify ray reaches 160");
            Request(first, "namevisibility", visible);
            Request(first, "namevisibility hide", hidden);
            var visibilityIndex = Connection.All.IndexOf(first);
            var currentOwner = new Connection { Id = first.Id, SteamId = first.SteamId };
            Connection.All[visibilityIndex] = currentOwner;
            try
            {
                Check(ReferenceEquals(Connection.Find(first.Id),currentOwner),"original owner retired before visibility command");
                foreach (var retiredMode in new[] { "show", "default", "status" })
                {
                    var fallback = "unavailable";
                    NameVisibility(first,retiredMode,ref fallback);
                    Check(fallback == "unavailable" && sessions[first.Id].HideFromIdentify == true,
                        "retired visibility command cannot read or change the hidden preference " + retiredMode);
                }
            }
            finally { Connection.All[visibilityIndex] = first; }
            Request(first, "namevisibility", hidden);
            Request(peer, "namevisibility", visible);
            Request(peer, "who", missing);
            Request(first, "name", accepted);
            Request(peer, submit, "That character name is already taken.");
            Request(first, "namevisibility show", visible);
            Request(peer, "who", "RP name: Éloïse Roy");
            Time.NowDouble = namedAt + 60;
            Request(first, "clearname peer", "Unknown command. Enter rp help.");
            Request(first, "name ", "Use 3–32 Latin letters with optional spaces, hyphens or apostrophes between letters.");
            Request(peer, "clearname", "You have no character name to clear.");
            Request(peer, "who", "RP name: Éloïse Roy");
            Request(first, "name", accepted);
            Scene.Trace.GameObject = new GameObject(Scene);
            Request(peer, "who", missing);
            Scene.Trace.GameObject = target;
            Scene.Trace.HitPosition = new(161);
            Request(peer, "who", missing);
            Scene.Trace.HitPosition = new(100);
            Request(first, "namevisibility hide", hidden);
            Connection.All.Remove(first);
            CloseProfile(first);
            Request(peer, "who", missing);
            var fresh = new Connection { SteamId = first.SteamId, Id = first.Id };
            Connection.All.Add(fresh);
            Check(OpenProfile(fresh), "same-ID name admission");
            Request(fresh, "namevisibility", visible);
            var currentBody = Body(fresh);
            Request(fresh, "name Ana", "Character name: Ana (this session).");
            Request(peer, "who", missing);
            Scene.Trace.GameObject = currentBody;
            Request(peer, "who", "RP name: Ana");
            const string followVisible = "Following the server default. Your RP name is visible in the player list.";
            const string followHidden = "Following the server default. Your RP name is hidden from the player list.";
            void ReloadVisibility(bool hide)
            {
                FileSystem.Data[CharacterNameConfig.Path] = hide
                    ? """{"Enabled":true,"HideFromIdentifyByDefault":true}"""
                    : """{"Enabled":true}""";
                Check(characterNamePolicy.TryReload(out _) && characterNamePolicy.HideFromIdentifyByDefault == hide,
                    "reload identification default");
            }
            // Both ranges include the current hit. Only a change during resolution invalidates this read.
            Scene.Trace.OnHit = () =>
            {
                Scene.Trace.OnHit = null;
                FileSystem.Data[CharacterNameConfig.Path] = """{"Enabled":true,"IdentifyRange":200}""";
                Check(characterNamePolicy.TryReload(out _) && characterNamePolicy.IdentifyRange == 200,
                    "replace the effective range while resolving the named player");
            };
            try
            {
                Request(peer,"who",missing);
                Check(Scene.Trace.OnHit == null && Scene.Trace.End.X == 160,"old trace cannot disclose under the new range");
                Request(peer,"who","RP name: Ana");
                Check(Scene.Trace.End.X == 200,"fresh identification uses the new range");
            }
            finally { Scene.Trace.OnHit = null; ReloadVisibility(false); }
            Request(fresh,"namevisibility hide",hidden);
            Request(fresh,"namevisibility default extra","Unknown command. Enter rp help.");
            Request(peer,"who",missing);
            Request(fresh,"namevisibility default",followVisible);
            Request(peer,"who","RP name: Ana");
            Request(peer,"namevisibility show",visible);
            Preference(fresh,"default",false,160);
            var visibilityAdmission = sessions[fresh.Id];
            Rpc.OnNextRecipient = _ => sessions[fresh.Id] = new Session { Owner = fresh };
            try
            {
                Preference(fresh,null,false,0,"admission replacement");
                Check(!ReferenceEquals(visibilityAdmission,sessions[fresh.Id]),"visibility read reached admission turnover");
            }
            finally { Rpc.OnNextRecipient = null; sessions[fresh.Id] = visibilityAdmission; }
            Rpc.OnNextRecipient = _ => ReloadVisibility(true);
            try
            {
                Preference(fresh,null,false,0,"default policy replacement");
                Check(Rpc.OnNextRecipient == null && characterNamePolicy.HideFromIdentifyByDefault,
                    "a changed default cannot be combined with an earlier visibility snapshot");
            }
            finally { Rpc.OnNextRecipient = null; }
            Preference(fresh,"default",true,160);
            Preference(peer,"show",false,160);
            Request(peer,"namevisibility",visible);
            Request(peer,"who",missing);
            Request(fresh,"namevisibility show",visible);
            Request(peer,"who","RP name: Ana");
            Request(fresh,"namevisibility default",followHidden);
            Request(peer,"namevisibility hide",hidden);
            ReloadVisibility(false);
            Preference(peer,"hide",true,160);
            Request(peer,"namevisibility",hidden);
            Request(peer,"who","RP name: Ana");
            Request(peer,"namevisibility default",followVisible);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,peer),"draft review filters to its author");
                FileSystem.Data[CharacterNameConfig.Path] = """{"Enabled":true,"RequireMultipleWords":true}""";
                Check(characterNamePolicy.TryReload(out _) && characterNamePolicy.RequireMultipleWords,"enable multi-word policy after admission");
            };
            try
            {
                Draft(peer,"Cléo",null,0);
                Check(Rpc.OnNextRecipient == null,"changing the word rule retires an available draft during delivery");
            }
            finally { Rpc.OnNextRecipient = null; }
            Request(fresh,"name","Character name: Ana (this session).");
            Request(peer,"who","RP name: Ana");
            const string words = "Use at least two words separated by a space.";
            Rules(peer,false,ready + " | " + words);
            Draft(peer,"Cléo","words",0);
            foreach (var one in new[] { "Anne-Marie", "O'Neil", "Cléo" })
            {
                Rules(peer,false,words + " Rename wait remaining: 0 s",one);
                Change(peer,one,true,"Utilisez au moins deux mots séparés par un espace.");
            }
            Rules(peer,false,"Use 3–32 characters: Latin letters with spaces, hyphens or apostrophes between letters. Rename wait remaining: 0 s","Ana  Roy");
            foreach (var many in new[] { "Anne-Marie Roy", "Éloïse Marot", "Ana De Roy" })
                Rules(peer,false,"Name available. No reservation made. Rename wait remaining: 0 s",many);
            Change(fresh,"Anne-Marie Roy",false,"Character name: Anne-Marie Roy (this session).",60);
            FileSystem.Data[CharacterNameConfig.Path] = """{"Enabled":true}""";
            Check(characterNamePolicy.TryReload(out _) && !characterNamePolicy.RequireMultipleWords,"restore legacy name policy");
            CloseProfile(fresh);
            Request(peer, submit, accepted);
            Change(peer,null,true,"Patientez avant de changer de nom de personnage.");
            Change(peer,null,true,"Nom de personnage effacé pour cette session.",59.75);
            Change(peer,"Ana",false,null,0);
            Change(peer,"Ana",false,"Please wait before changing your character name. Remaining wait: 60 s.");
            Change(peer,"Ana; clearname",true,"Utilisez de 3 à 32 caractères : lettres latines avec espaces, traits d’union ou apostrophes entre les lettres.",59.75);
            Change(peer,"Léa Roy",true,"Nom de personnage : Léa Roy (cette session).");
            Rules(peer,false,"Character names: enabled | Clearing allowed: yes | Rename wait remaining: 60 s");
            FileSystem.Data[CharacterNameConfig.Path] = """{"Enabled":true,"AllowClear":false}""";
            Check(characterNamePolicy.TryReload(out _),"load no-clear policy");
            ReviewClear(false,"Léa Roy");
            Change(peer,null,true,"La suppression du nom de personnage est désactivée.",60);
            Request(peer,"name","Character name: Léa Roy (this session).");
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,peer),"name suggestion feedback selects the caller");
                FileSystem.Data[CharacterNameConfig.Path] = """{"Enabled":true,"ReservedNames":["Léa Roy","Éloïse Marot"]}""";
                Check(characterNamePolicy.TryReload(out _),"reserve the current label and a built-in guide suggestion");
            };
            try
            {
                Rules(peer,false,null,"Éloïse Marot");
                Check(Rpc.OnNextRecipient == null,"a newly reserved suggestion retires pending availability text");
            }
            finally { Rpc.OnNextRecipient = null; }
            const string reserved = "That character name is unavailable.";
            Rules(peer,false,reserved,"Éloïse Marot");
            Draft(peer,"Éloïse Marot","reserved",-1);
            Rules(peer,true,"Ce nom de personnage est indisponible.","ÉLOÏSE MAROT");
            Change(peer,"éloïse marot",true,"Ce nom de personnage est indisponible.");
            Request(peer,"name Éloïse Marot",reserved);
            Request(peer,"name","Character name: Léa Roy (this session).");
            Rules(peer,false,ready);
            Change(peer,null,false,"Character name cleared for this session.");
            Change(peer,"Ana Roy",false,"Character name: Ana Roy (this session).",60);
            var console = new Connection { IsHost = true };
            var account = peer.SteamId.Value.ToString();
            replies.Clear();
            recipients.Clear();
            var logStart = Log.Lines.Count;
            ResetSessionNameCommand(console,account,"Ana Roy");
            Check(Log.Lines.Skip(logStart).SequenceEqual(["Session name check unavailable. No changes made."])
                && characterNames.Get(peer.Id) == "Ana Roy" && replies.Count == 0,"operator reset defaults off");
            FileSystem.Data[CharacterNameConfig.Path] = """{"Enabled":true,"AllowOperatorReset":true}""";
            Check(characterNamePolicy.TryReload(out _) && characterNamePolicy.AllowOperatorReset,"operator reset opt-in");
            Time.NowDouble += 20;
            logStart = Log.Lines.Count;
            CheckSessionNameCommand(peer,account);
            ResetSessionNameCommand(peer,account,"Ana Roy");
            CheckSessionNameCommand(console,account);
            ResetSessionNameCommand(console,account,"ana roy");
            Check(Log.Lines.Skip(logStart).SequenceEqual(["Session RP name set.","Session RP name did not match. No changes made."])
                && characterNames.Get(peer.Id) == "Ana Roy" && replies.Count == 0,"nonhost silent and stale exact-name reset refused");
            ResetSessionNameCommand(console,account,"Ana Roy");
            ResetSessionNameCommand(console,account,"Ana Roy");
            Check(Log.Lines.Skip(logStart+2).SequenceEqual(["Session RP name cleared.","Session RP name did not match. No changes made."])
                && replies.Single() == ReplyStatus(peer) + "An operator cleared your session RP name."
                && recipients.Single() == (peer,peer.Id) && Rpc.Recipient == null && characterNames.Get(peer.Id) == null
                && LocalStore.Writes.Count == writes && notices.Count == 0,"exact reset notifies only that admission once");
            Change(peer,"Ana Roy",true,"Patientez avant de changer de nom de personnage. Délai restant : 40 s.");
            Change(peer,"Ana Roy",false,"Please wait before changing your character name. Remaining wait: 1 s.",39.5);
            Change(peer,"Ana Roy",false,"Character name: Ana Roy (this session).");
            ReviewClear(false,"Ana Roy");
            ReviewClear(false);
            FileSystem.Data[CharacterNameConfig.Path] = """{"Enabled":true,"CooldownSeconds":0,"AllowOperatorReset":true}""";
            Check(characterNamePolicy.TryReload(out _),"allow rapid edits during review");
            const string originalName = "Ana Roy";
            const string restored = "Character name: Ana Roy (this session).";
            const string refreshName = "Refresh your character card before changing the name.";
            void RenameCard(string displayed,string draft,string remaining,string response)
            {
                Time.NowDouble += 0.25;
                Rpc.Caller = peer;
                replies.Clear();
                recipients.Clear();
                RenameDisplayedCharacter(displayed,draft,false);
                Check(characterNames.Get(peer.Id) == remaining && replies.Single() == ReplyStatus(peer) + response
                    && recipients.Single() == (peer,peer.Id) && Rpc.Recipient == null && notices.Count == 0
                    && LocalStore.Writes.Count == writes,"displayed rename checks the current card privately " + response);
            }
            foreach (var stale in new[] { null,""," ","ana Roy","Ána Roy" })
                RenameCard(stale,"Léa Roy",originalName,refreshName);
            RenameCard(originalName,"Léa Roy","Léa Roy","Character name: Léa Roy (this session).");
            RenameCard(originalName,"Other Name","Léa Roy",refreshName);
            characterNamesLoaded = false;
            FileSystem.Data.DuringNameRead = () => characterNames.Leave(peer.Id);
            RenameCard("Léa Roy",originalName,null,refreshName);
            Check(FileSystem.Data.DuringNameRead == null,"policy read removed the name before comparison");
            Change(peer,originalName,false,restored,firstOnly:true);
            Change(peer,"Other Name",true,"Un nom est déjà défini. Actualisez votre fiche de personnage avant de le modifier.",firstOnly:true);
            Check(characterNames.Get(peer.Id) == originalName,"a delayed first-name action cannot rename an occupied card");
            RenameCard(originalName,"Léa Roy","Léa Roy","Character name: Léa Roy (this session).");
            Change(peer,null,false,"Character name cleared for this session.");
            characterNamesLoaded = false;
            FileSystem.Data.DuringNameRead = () => Check(characterNames.TrySet(peer.Id,originalName,Time.NowDouble,0,out _),
                "another name arrives while reading policy");
            Change(peer,"Other Name",false,"A name is already set. Refresh your character card before changing it.",firstOnly:true);
            Check(FileSystem.Data.DuringNameRead == null && characterNames.Get(peer.Id) == originalName,
                "first-name eligibility is checked after loading policy");
            var clearAdmission = sessions[peer.Id];
            var nextClearAdmission = new Session { Owner = peer };
            var clearBeforeSwap = (clearReviews.Count,replies.Count,notices.Count,LocalStore.Writes.Count);
            Time.NowDouble += 0.25;
            Rpc.Caller = peer;
            Rpc.OnNextRecipient = _ => sessions[peer.Id] = nextClearAdmission;
            try
            {
                ReadDisplayedNameClearReview(originalName,Guid.NewGuid());
                Check(ReferenceEquals(sessions[peer.Id],nextClearAdmission) && Rpc.Recipient == null
                    && characterNames.Get(peer.Id) == originalName
                    && clearBeforeSwap == (clearReviews.Count,replies.Count,notices.Count,LocalStore.Writes.Count),
                    "a replacement admission receives no earlier name clear version");
            }
            finally { Rpc.OnNextRecipient = null; sessions[peer.Id] = clearAdmission; }
            ConfirmReview(ReviewClear(),originalName,advance:10);
            ConfirmReview(ReviewClear(displayed:originalName),originalName,advance:10);
            var supersededCard = ReviewClear(displayed:originalName);
            ReviewClear(false,nullDisplay:true);
            ConfirmReview(supersededCard,originalName);
            foreach (var staleName in new[] { "", " ", "ana Roy", "Léa Roy" }) ReviewClear(false,staleName);
            var renamed = ReviewClear(displayed:originalName);
            Change(peer,"Léa Roy",false,"Character name: Léa Roy (this session).");
            Change(peer,originalName,false,restored);
            ConfirmReview(renamed,originalName);
            var beforeReset = ReviewClear();
            void ResetAtDelivery(bool replaceAdmission)
            {
                var resetLog = Log.Lines.Count;
                var resetState = (replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count);
                var resetSuccessor = new Session { Owner = peer };
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,peer) && characterNames.Get(peer.Id) == null,
                        "operator reset precedes the private notice");
                    if (replaceAdmission) sessions[peer.Id] = resetSuccessor;
                    else Check(characterNames.TrySet(peer.Id,originalName,Time.NowDouble,0,out _),
                        "new name assigned before old reset notice");
                };
                try
                {
                    ResetSessionNameCommand(console,account,originalName);
                    Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                        && ReferenceEquals(sessions[peer.Id],replaceAdmission ? resetSuccessor : clearAdmission)
                        && characterNames.Get(peer.Id) == (replaceAdmission ? null : originalName)
                        && Log.Lines.Skip(resetLog).SequenceEqual(["Session RP name cleared."])
                        && resetState == (replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count),
                        "one operator reset cannot notify a successor admission or erase a newly assigned name");
                }
                finally { Rpc.OnNextRecipient = null; sessions[peer.Id] = clearAdmission; }
            }
            ResetAtDelivery(true);
            Check(characterNames.Get(peer.Id) == null,"operator reset during review");
            Change(peer,originalName,false,restored);
            ConfirmReview(beforeReset,originalName);
            ResetAtDelivery(false);
            void ReplaceFeedbackOwner(Action action,string expectedLabel)
            {
                var rosterIndex = Connection.All.IndexOf(peer);
                var nextOwner = new Connection { Id = peer.Id, SteamId = peer.SteamId };
                var feedbackState = (replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count);
                Rpc.Caller = peer;
                Time.NowDouble += 0.25;
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,peer) && characterNames.Get(peer.Id) == expectedLabel,
                        "name decision precedes feedback to the original owner");
                    Connection.All[rosterIndex] = nextOwner;
                };
                try
                {
                    action();
                    Check(ReferenceEquals(Connection.Find(peer.Id),nextOwner) && Rpc.Recipient == null
                        && characterNames.Get(peer.Id) == expectedLabel
                        && feedbackState == (replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count),
                        "recycled owner receives no previous name feedback and cannot roll back the decision");
                }
                finally { Rpc.OnNextRecipient = null; Connection.All[rosterIndex] = peer; }
            }
            ReplaceFeedbackOwner(() => RenameDisplayedCharacter(originalName,"Léa Roy",false),"Léa Roy");
            ReplaceFeedbackOwner(() => RenameDisplayedCharacter(originalName,"Other Name",true),"Léa Roy");
            var retiredClearFeedback = ReviewClear(displayed:"Léa Roy");
            ReplaceFeedbackOwner(() => ConfirmNameClear(retiredClearFeedback,false),null);
            Change(peer,originalName,false,restored,firstOnly:true);
            ConfirmReview(retiredClearFeedback,originalName);
            var departedVersion = ReviewClear();
            var departed = peer;
            CloseProfile(departed);
            Connection.All.Remove(departed);
            peer = new Connection { SteamId = departed.SteamId, Id = departed.Id };
            Connection.All.Add(peer);
            Check(OpenProfile(peer),"replace reviewed admission");
            Change(departed,"Other Name",false,null,firstOnly:true);
            Check(characterNames.Get(peer.Id) == null,"retired caller cannot name a fresh admission with the same ID");
            Change(peer,originalName,false,restored);
            Rpc.Caller = departed;
            Time.NowDouble += 0.25;
            clearReviews.Clear();
            ReadDisplayedNameClearReview(originalName,Guid.NewGuid());
            Check(clearReviews.Count == 0 && characterNames.Get(peer.Id) == originalName,"departed admission cannot review a displayed name");
            ConfirmReview(departedVersion,originalName);
            var abandoned = ReviewClear(displayed:originalName);
            var silentBefore = (sessions[peer.Id].NextRequest,replies.Count,recipients.Count,clearReviews.Count);
            AbandonNameClear(abandoned);
            AbandonNameClear(abandoned);
            Check(silentBefore == (sessions[peer.Id].NextRequest,replies.Count,recipients.Count,clearReviews.Count)
                && characterNames.Get(peer.Id) == originalName,"immediate cancellation and replay are silent and preserve the deadline");
            ConfirmReview(abandoned,originalName);
            var replaced = ReviewClear();
            var latest = ReviewClear(displayed:originalName);
            AbandonNameClear(replaced);
            Rpc.Caller = departed;
            AbandonNameClear(latest);
            Rpc.Caller = peer;
            ConfirmReview(replaced,originalName);
            ConfirmReview(latest,null,"Character name cleared for this session.");
            ConfirmReview(latest,null);
            ReviewClear(false);
            Change(peer,originalName,false,restored);
            var immediate = ReviewClear(displayed:originalName);
            Check(Time.NowDouble < sessions[peer.Id].NextRequest,"confirmation occurs inside the review throttle");
            Rpc.Caller = departed;
            replies.Clear();
            recipients.Clear();
            ConfirmNameClear(immediate,false);
            Check(replies.Count == 0 && recipients.Count == 0 && characterNames.Get(peer.Id) == originalName,
                "departed caller cannot consume the new admission's clear review");
            ConfirmReview(immediate,null,"Character name cleared for this session.",0);
        }
        if (!enabled)
        {
            ExerciseTips(peer, first, disk);
            CloseProfile(first);
        }
        CloseProfile(peer);
        Connection.All.Clear();
    }

    // Reuse the aimed player pair with character names off.
    private void ExerciseTips(Connection sender, Connection recipient, TestJournal disk)
    {
        var from = profiles.Get(sender.Id);
        var to = profiles.Get(recipient.Id);
        var writes = disk.Data.Count;
        bool Unchanged() => disk.Data.Count == writes && profiles.Get(sender.Id) == from
            && profiles.Get(recipient.Id) == to;
        string Request()
        {
            Time.NowDouble++;
            recipients.Clear();
            replies.Clear();
            RunRoleplay(sender, "tip", Guid.Empty);
            RunRoleplay(sender, "tip", Guid.Empty);
            Check(recipients.Single() == (sender, sender.Id) && Unchanged(), "tip reply private and read-only");
            return replies.Single();
        }
        void Configure(int range)
        {
            FileSystem.Data[TipConfig.Path] = $$"""{"Enabled":true,"SuggestedAmount":7,"Range":{{range}}}""";
            Check(tipPolicy.TryReload(out _), "load tip fixture range " + range);
        }
        void Confirm(string code)
        {
            Time.NowDouble++;
            CompletePayment(sender, code);
        }

        FileSystem.Data.Remove(TipConfig.Path);
        Check(Request() == ReplyStatus(sender) + "Tips are unavailable." && Scene.Trace.End == default,
            "tips require opt-in before targeting");
        Configure(180);
        var reply = Request();
        Check(Scene.Trace.End.X == 180 && reply.StartsWith(ReplyStatus(sender)
            + $"Tip $7 to Steam ID {to.Account}? No money has moved."), "nearby tip quotes aimed player");
        var target = Scene.Trace.GameObject;
        Scene.Trace.GameObject = new GameObject(Scene);
        var miss = ReplyStatus(sender) + "Aim at another nearby player to request a tip quote.";
        Check(Request() == miss, "blocked tip aim refuses a quote");
        Confirm(reply.Split(' ').Last());
        Check(Unchanged(), "miss retires prior tip consent");
        Scene.Trace.GameObject = target;
        Configure(159);
        Check(Request() == miss && Scene.Trace.End.X == 159, "reduced tip range excludes hit at 160");
        Configure(160);
        var code = Request().Split(' ').Last();
        Confirm(code);
        Check(profiles.Get(sender.Id).Balance == from.Balance - 7
            && profiles.Get(recipient.Id).Balance == to.Balance + 7, "explicit confirmation settles exact tip once");
        var settled = disk.Data.Count;
        Confirm(code);
        Check(settled > writes && disk.Data.Count == settled && profiles.Get(sender.Id).Balance == from.Balance - 7
            && profiles.Get(recipient.Id).Balance == to.Balance + 7, "tip confirmation replay cannot pay twice");
        FileSystem.Data.Remove(TipConfig.Path);
    }

    public static void CheckCharacterNames()
    {
        var clock = Time.NowDouble;
        foreach (var mode in new[] { "disabled", "default", "own-only" })
        {
            var disk = new TestJournal { PropertyRoster = () => ["8041", "8042"] };
            var manager = Current = mode == "disabled" ? new GameManager(disk) : new GameManager();
            Game.ActiveScene = manager.Scene;
            manager.Scene.Manager = manager;
            Connection.All.Clear();
            if (mode == "own-only") FileSystem.Data[CharacterNameConfig.Path] = """{"Enabled":true,"IdentifyRange":0}""";
            else if (mode == "default") FileSystem.Data[CharacterNameConfig.Path] = """{"Enabled":true}""";
            else FileSystem.Data.Remove(CharacterNameConfig.Path);
            manager.ExerciseNames(mode != "disabled", mode == "own-only", disk);
        }
        Time.NowDouble = clock;
        FileSystem.Data.Remove(CharacterNameConfig.Path);

        var names = new CharacterNames();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        const string first = "Éloïse O'Neil";
        const string second = "Jean-Luc Roy";
        const string source = "qa.residents";
        var starters = CivilianNames.GetAll();
        Check(CivilianNames.TryRegister(source, [first], out var registration)
            && !CivilianNames.TryRegister(source, [second], out _) && names.Get(a) == null,
            "suggestion source registers once without claiming a session name");
        var snapshot = CivilianNames.GetAll();
        Check(names.TrySet(a, first, 10, 60, out var error) && error == null && names.Get(a) == first,
            "character name preserves exact accented spelling");
        registration.Dispose();
        Check(snapshot.Last() == first && CivilianNames.GetAll().SequenceEqual(starters) && names.Get(a) == first,
            "suggestion unload preserves captured choices and accepted character name");
        Check(CivilianNames.TryRegister(source, [second], out var replacement), "suggestion source can re-register");
        registration.Dispose();
        Check(CivilianNames.GetAll().SequenceEqual(starters.Append(second)), "old disposal cannot remove replacement");
        replacement.Dispose();
        Check(!names.TrySet(b, "ÉLOÏSE O'NEIL", 11, 60, out error) && !string.IsNullOrEmpty(error)
            && names.Get(b) == null, "character name collision ignores case");
        Check(!names.TrySet(a, second, 69.99, 60, out _) && names.Get(a) == first
            && names.TrySet(a, second, 70, 60, out _) && names.Get(a) == second
            && names.TrySet(b, first, 70, 60, out _), "rename releases previous name at exact cooldown");
        names.Leave(a);
        Check(names.Get(a) == null && names.TrySet(a, "Léo", 71, 60, out _)
            && names.TrySet(b, second, 130, 60, out _), "leave frees name and same-ID rejoin resets cooldown");
        foreach (var bad in new[] { "Al", new string('a', 33), "E\u0301va", " Ana", "Ana-", "Jo  Lee", "<Ana>", "A\nB" })
            Check(!names.TrySet(a, bad, 140, 0, out _) && names.Get(a) == "Léo",
                "invalid character name leaves current name intact");
    }
}
