using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using DarkRPNext.Api;
using Sandbox;

namespace Sandbox
{
    static class Application { internal static bool IsDedicatedServer = true; }
    static class Networking { internal static bool IsHost = true; }
}

namespace DarkRPNext
{
    public static class PackChecks
    {
        public static int Run()
        {
            int count = 0;
            void Check(bool ok, string reason)
            {
                if (!ok) throw new Exception(reason);
                count++;
            }
            static byte[] Encode(string text) => Encoding.UTF8.GetBytes(text);
            static PackDependencyRecord Pack(string id, params string[] deps) => new(1,id,deps);
            static byte[] Batch(params PackDependencyRecord[] packs) => JsonSerializer.SerializeToUtf8Bytes(packs);
            void Reject(byte[] bytes, string reason)
            {
                Check(!Rp.Server.TryGetPackOrder(bytes,out var order,out var error) && order.Count == 0
                    && !string.IsNullOrWhiteSpace(error) && !error.Contains("private_sentinel"), reason);
            }

            var valid = Batch(Pack("qa.z"),Pack("qa.a","qa.b"),Pack("qa.b"),Pack("qa.d","qa.a","qa.z"));
            Application.IsDedicatedServer = false;
            Reject(valid,"dedicated host required");
            Application.IsDedicatedServer = true;
            Networking.IsHost = false;
            Reject(valid,"network host required");
            Networking.IsHost = true;
            Check(Rp.Server.TryGetPackOrder(valid,out var result,out var error) && error == null,
                "valid pack batch");
            Array.Clear(valid);
            Check(result.SequenceEqual(["qa.b","qa.a","qa.z","qa.d"])
                && (result is not ICollection<string> list || list.IsReadOnly), "detached ordinal ready-set order");
            Reject(null,"null input");
            Reject([],"empty bytes");
            Reject([91,34,255,34,93],"invalid UTF-8");
            const string one = """[{"SchemaVersion":1,"PackId":"qa.a","Dependencies":[]}]""";
            foreach (var text in new[] { "null","{}", "[null]", "[{}]", one + "[]", "/*comment*/" + one,
                one.Replace("}]", "},]"), one.Replace("SchemaVersion","schemaVersion"),
                one.Replace(":1,",":1.0,"), one.Replace(":1,",":2,"), one.Replace(":1,",":true,"),
                one.Replace("PackId", "private_sentinel"), one.Replace("qa.a","QA.a"),
                one.Replace("[]","null"), one.Replace("[]","[1]"), one.Replace("[]","[[]]"),
                one.Replace("[]","[\"private_sentinel\"]"), one.Replace("[]","[],\"extra\":1"),
                one.Replace("[]","[],\"Dependenc\\u0069es\":[]") })
                Reject(Encode(text),"strict manifest rejection " + text);
            Reject(Batch(Pack("qa.a"),Pack("qa.a")),"duplicate pack");
            Reject(Batch(Pack("qa.a","qa.a")),"self dependency");
            Reject(Batch(Pack("qa.a","qa.b")),"missing dependency");
            Reject(Batch(Pack("qa.a"),Pack("qa.b","qa.a","qa.a")),"duplicate dependency");
            Reject(Batch(Pack("qa.free"),Pack("qa.a","qa.b"),Pack("qa.b","qa.c"),Pack("qa.c","qa.a")),
                "cycle discards partial order");
            Check(Rp.Server.TryGetPackOrder(Encode("[]".PadRight(131072)),out var empty,out _) && empty.Count == 0,
                "explicit empty batch at byte ceiling");
            Reject(Encode("[]".PadRight(131073)),"byte overflow");
            var packs = Enumerable.Range(0,128).Select(i => Pack($"qa.p{i:D3}")).ToArray();
            var first = packs.Take(32).Select(p => p.PackId).ToArray();
            for (int i = 32; i < 64; i++) packs[i] = Pack(packs[i].PackId,first);
            Check(Rp.Server.TryGetPackOrder(Batch(packs.Reverse().ToArray()),out var ordered,out _)
                && ordered.SequenceEqual(packs.Select(p => p.PackId)), "128 packs and 1024 direct edges");
            Reject(Batch([..packs,Pack("qa.extra")]),"pack overflow");
            packs[64] = Pack(packs[64].PackId,first[0]);
            Reject(Batch(packs),"aggregate edge overflow");
            Check(!PackDependencyValidator.TryOrder(packs,out var none,out _) && none.Count == 0,
                "direct graph guard enforces aggregate bound");
            Check(!PackDependencyValidator.TryOrder([new(1,"qa.a",null)],out none,out _) && none.Count == 0,
                "missing dependency list");
            return count;
        }
    }
}
