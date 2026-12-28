using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Sandbox;
using Sandbox.UI;
using DarkRPNext;

namespace Sandbox
{
    // Keep the phrase cache independent of the mounted resource during withdrawal.
    public sealed class LanguageResource
    {
        public string Prefix;
        public Dictionary<string,Dictionary<string,string>> Tokens;
    }
    public static class Language
    {
        public static string SelectedCode = "en";
        public static readonly Dictionary<string,string> Phrases = new();
        public static Action<string> BeforePhrase;
        public static string GetPhrase(string key)
        {
            BeforePhrase?.Invoke(key);
            return Phrases.GetValueOrDefault(key, key);
        }
    }
}

// Scope lookup interruptions to the two linked presentations. Other fixtures use the stock double.
namespace CityExamples
{
    internal static class ResourceLibrary
    {
        internal static Action<string> BeforeLookup;
        public static bool TryGet<T>(string path, out T item)
        {
            BeforeLookup?.Invoke(path);
            return Sandbox.ResourceLibrary.TryGet(path, out item);
        }
        public static IEnumerable<T> GetAll<T>() => Sandbox.ResourceLibrary.GetAll<T>();
    }
}
namespace DarkRPNext
{
    public static partial class NoticeboardPresentation
    {
        private static class ResourceLibrary
        {
            public static bool TryGet<T>(string path, out T item) => CityExamples.ResourceLibrary.TryGet(path, out item);
        }
    }
}

namespace AlderFixture
{
    public static class Checks
    {
        public static void RunPair(string club, string prints, string translations)
        {
            var bell = JsonSerializer.Deserialize<NoticeboardResource>(club);
            var alder = JsonSerializer.Deserialize<NoticeboardResource>(prints);
            var scene = Game.ActiveScene = new Scene();
            ResourceLibrary.Mounted = new[] { bell, alder };
            ResourceLibrary.BellBoard = bell;
            ResourceLibrary.AlderBoard = alder;
            using var json = JsonDocument.Parse(translations);
            var root = json.RootElement;
            var language = new LanguageResource { Prefix = root.GetProperty("@prefix").GetString(), Tokens = new() };
            Language.SelectedCode = "fr";
            foreach (var key in new[] { "heading", "message" })
            {
                var values = language.Tokens[key] = root.GetProperty(key).Deserialize<Dictionary<string,string>>();
                Language.Phrases[language.Prefix + "." + key] = values["fr"];
            }
            ResourceLibrary.AlderLanguage = language;
            string[] french = [language.Tokens["heading"]["fr"], language.Tokens["message"]["fr"]];
            string[] english = [alder.Heading, alder.Message];
            string[] clubCard = [bell.Heading, bell.Message, "Run rp_notice_card again to close"];
            var firstBell = new BellFixture.BellSquareReader(scene);
            var firstAlder = new AlderYardReader(scene);
            var oldBell = firstBell.Tick;
            var oldAlder = firstAlder.Tick;
            bool freshBell = false, freshAlder = false;
            void Frame(string label, string[] expected, params Action[] callbacks)
            {
                scene.Camera.Lines.Clear();
                if (freshBell) NoticeInput.Open("card");
                else if (freshAlder) NoticeInput.Open("alder");
                NoticeboardPresentation.AdvanceFrame();
                foreach (var callback in callbacks) callback();
                if (!scene.Camera.Lines.SequenceEqual(expected)) throw new Exception("Bell/Alder " + label);
            }
            NoticeInput.Open("alder");
            freshBell = freshAlder = true;
            Frame("Bell priority", clubCard, oldAlder, oldBell);
            freshBell = freshAlder = false;
            var reads = 0;
            CityExamples.ResourceLibrary.BeforeLookup = path =>
            {
                if (path == "bellsquare/club.drnboard" && ++reads == 2) throw new InvalidOperationException("Bell lookup");
            };
            Frame("interrupted Bell recheck", [], oldBell);
            CityExamples.ResourceLibrary.BeforeLookup = null;
            Frame("Bell held after fault", [], oldBell);
            freshBell = true;
            Frame("Bell fresh retry", clubCard, oldBell);
            firstBell.Dispose();
            Frame("removed Bell callback", [], oldBell);
            freshBell = false;
            freshAlder = true;
            Frame("Alder survives", french, oldBell, oldAlder);
            freshAlder = false;
            var mounted = ResourceLibrary.Mounted;
            ResourceLibrary.Mounted = ResourceLibrary.Interrupted(alder);
            Frame("interrupted Alder after match", [], oldAlder);
            ResourceLibrary.Mounted = mounted;
            Frame("Alder held after fault", [], oldAlder);
            freshAlder = true;
            Frame("Alder fresh retry", french, oldAlder);
            freshAlder = false;
            CityExamples.ResourceLibrary.BeforeLookup = path =>
            {
                if (path == "alderyard/prints.lang") throw new InvalidOperationException("language lookup");
            };
            Frame("language lookup falls back", english, oldAlder);
            CityExamples.ResourceLibrary.BeforeLookup = null;
            Frame("language lookup held retry", french, oldAlder);
            Language.BeforePhrase = key =>
            {
                if (key == "alderyard.prints.message") throw new InvalidOperationException("second phrase");
            };
            Frame("second phrase falls back", english, oldAlder);
            Language.BeforePhrase = null;
            Frame("second phrase held retry", french, oldAlder);

            const string bodyKey = "alderyard.prints.message";
            Language.BeforePhrase = key =>
            {
                if (key != bodyKey) return;
                Language.SelectedCode = "en";
                Language.Phrases[key] = language.Tokens["message"]["en"];
            };
            Frame("locale changes between French title and English body", english, oldAlder);
            Language.Phrases[bodyKey] = french[1];
            Language.SelectedCode = "fr";
            Language.BeforePhrase = key =>
            {
                if (key == bodyKey) ResourceLibrary.AlderLanguage = null;
            };
            Frame("language withdrawn with both French phrases cached", english, oldAlder);
            Language.BeforePhrase = null;
            ResourceLibrary.AlderLanguage = language;
            Frame("stable locale restored while held", french, oldAlder);
            ResourceLibrary.AlderLanguage = null;
            Frame("missing language", english, oldAlder);
            ResourceLibrary.AlderLanguage = language;
            foreach (var key in new[] { "heading", "message" })
            {
                var values = language.Tokens[key];
                var saved = values["fr"];
                values.Remove("fr");
                Frame("missing French " + key, english, oldAlder);
                values["fr"] = saved;
                Frame("restored French " + key, french, oldAlder);
            }
            ResourceLibrary.AlderBoard = null;
            Frame("missing board", [], oldAlder);
            ResourceLibrary.AlderBoard = alder;
            using var restoredBell = new BellFixture.BellSquareReader(scene);
            freshBell = true;
            Frame("one remounted Bell", clubCard, oldBell, restoredBell.Tick, oldAlder);
            firstAlder.Dispose();
            freshBell = false;
            Frame("Bell survives", clubCard, oldAlder, restoredBell.Tick);
            freshBell = false;
            freshAlder = true;
            Frame("removed Alder callback", [], oldAlder);
            using var restoredAlder = new AlderYardReader(scene);
            Frame("one remounted Alder", french, oldAlder, restoredAlder.Tick, restoredBell.Tick);
            NoticeboardPresentation.CloseAll();
            ResourceLibrary.Mounted = ResourceLibrary.BellBoard = ResourceLibrary.AlderBoard = ResourceLibrary.AlderLanguage = null;
            Language.SelectedCode = "en";
            Language.Phrases.Clear();
        }

        public static void Run(string json)
        {
            var board = JsonSerializer.Deserialize<NoticeboardResource>(json);
            ResourceLibrary.AlderBoard = board;
            var mounted = new[] { board };
            ResourceLibrary.Mounted = mounted;
            var scene = Game.ActiveScene = new Scene();
            Networking.IsActive = false;
            var reader = new AlderYardReader(scene);
            var draw = reader.Tick;
            var lines = scene.Camera.Lines;
            NoticeboardPresentation.CloseAll();
            void Frame(string label, bool shown = false, bool fresh = false)
            {
                lines.Clear();
                if (fresh) NoticeInput.Open("alder");
                NoticeboardPresentation.AdvanceFrame();
                draw();
                if (shown ? !lines.SequenceEqual(new[] { board.Heading, board.Message }) : lines.Count != 0)
                    throw new Exception("Alder " + label);
            }
            Frame("offline",fresh:true);
            Networking.IsActive = true;
            Frame("held through connection");
            Frame("fresh",true,true);
            Frame("continued",true);
            Connection.Local.IsActive = false;
            Frame("disconnect");
            Connection.Local.IsActive = true;
            Frame("held through rejoin");
            Frame("rejoined",true,true);
            InputFocus.Next = new object();
            Frame("pending chat");
            InputFocus.Current = InputFocus.Next;
            InputFocus.Next = null;
            Frame("typing",fresh:true);
            InputFocus.Current = null;
            Frame("held after chat");
            Frame("fresh after chat",true,true);
            NoticeInput.Replies = true;
            Frame("private replies wins",fresh:true);
            NoticeInput.Replies = false;
            Frame("held after private replies");
            Frame("fresh after private replies",true,true);
            IEnumerable<NoticeboardResource> DuringScan(Action change)
            {
                yield return board;
                change();
            }
            ResourceLibrary.Mounted = DuringScan(() => Connection.Host.IsActive = false);
            Frame("host lost during lookup");
            Connection.Host.IsActive = true;
            ResourceLibrary.Mounted = DuringScan(() => ResourceLibrary.AlderBoard = null);
            Frame("withdrawal during lookup",fresh:true);
            ResourceLibrary.AlderBoard = board;
            ResourceLibrary.Mounted = DuringScan(reader.Dispose);
            Frame("disposal during lookup",fresh:true);
            ResourceLibrary.Mounted = mounted;
            using var replacement = new AlderYardReader(scene);
            Frame("queued disposed callback",fresh:true);
            draw = replacement.Tick;
            Frame("replacement held");
            Frame("replacement fresh",true,true);
            NoticeboardPresentation.CloseAll();
            ResourceLibrary.AlderBoard = null;
        }
    }
}
