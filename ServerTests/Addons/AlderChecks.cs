using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Sandbox;
using Sandbox.UI;
using DarkRPNext;
using Keys = Sandbox.Input.Keyboard;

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
            string[] clubCard = [bell.Heading, bell.Message, "Release F7 to close"];
            var firstBell = new BellFixture.BellSquareReader(scene);
            var firstAlder = new AlderYardReader(scene);
            var oldBell = firstBell.Tick;
            var oldAlder = firstAlder.Tick;
            void Frame(string label, string[] expected, params Action[] callbacks)
            {
                scene.Camera.Lines.Clear();
                foreach (var callback in callbacks) callback();
                if (!scene.Camera.Lines.SequenceEqual(expected)) throw new Exception("Bell/Alder " + label);
            }
            Keys.Held = Keys.FreshBell = Keys.Alder = Keys.FreshAlder = true;
            Frame("F7 priority", clubCard, oldAlder, oldBell);
            Keys.FreshBell = false;
            var reads = 0;
            CityExamples.ResourceLibrary.BeforeLookup = path =>
            {
                if (path == "bellsquare/club.drnboard" && ++reads == 2) throw new InvalidOperationException("Bell lookup");
            };
            Frame("interrupted Bell recheck", [], oldBell);
            CityExamples.ResourceLibrary.BeforeLookup = null;
            Frame("Bell held after fault", [], oldBell);
            Keys.FreshBell = true;
            Frame("Bell fresh retry", clubCard, oldBell);
            firstBell.Dispose();
            Frame("removed F7 callback", [], oldBell);
            Keys.Held = Keys.FreshBell = false;
            Frame("Alder survives", french, oldBell, oldAlder);
            Keys.FreshAlder = false;
            var mounted = ResourceLibrary.Mounted;
            ResourceLibrary.Mounted = ResourceLibrary.Interrupted(alder);
            Frame("interrupted Alder after match", [], oldAlder);
            ResourceLibrary.Mounted = mounted;
            Frame("Alder held after fault", [], oldAlder);
            Keys.FreshAlder = true;
            Frame("Alder fresh retry", french, oldAlder);
            Keys.FreshAlder = false;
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
            Keys.Held = Keys.FreshBell = true;
            Frame("one remounted Bell", clubCard, oldBell, restoredBell.Tick, oldAlder);
            firstAlder.Dispose();
            Keys.FreshBell = false;
            Frame("Bell survives", clubCard, oldAlder, restoredBell.Tick);
            Keys.Held = Keys.FreshBell = false;
            Keys.FreshAlder = true;
            Frame("removed F10 callback", [], oldAlder);
            using var restoredAlder = new AlderYardReader(scene);
            Frame("one remounted Alder", french, oldAlder, restoredAlder.Tick, restoredBell.Tick);
            Keys.Alder = Keys.FreshAlder = false;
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
            Keys.Alder = true;
            void Frame(string label, bool shown = false, bool fresh = false)
            {
                lines.Clear();
                Keys.FreshAlder = fresh;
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
            Keys.Replies = true;
            Frame("F6 wins",fresh:true);
            Keys.Replies = false;
            Frame("held after F6");
            Frame("fresh after F6",true,true);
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
            Keys.Alder = Keys.FreshAlder = false;
            ResourceLibrary.AlderBoard = null;
        }
    }
}
