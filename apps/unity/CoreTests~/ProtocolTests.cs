// Đối chiếu Core/Protocol (sinh bởi scripts/unity/messages.ts) với mô tả và mẫu zod trong Vectors/protocol.json
// (scripts/unity/vectors/protocol.ts). System.Text.Json chỉ dùng trong test (Unity không có).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Protocol;

namespace TenTides.Core.Tests
{
    public class ProtocolTests
    {
        private const string Ns = "TenTides.Core.Protocol.";
        private static readonly Assembly Asm = typeof(MessageValidator).Assembly;
        private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions { IncludeFields = true };
        private static readonly Lazy<JsonElement> Root = new Lazy<JsonElement>(() => Vectors.Load("protocol.json"));

        private static JsonElement Messages => Root.Value.GetProperty("messages");

        [Test]
        public void Classes_AreExactlyTheDescribedMessages()
        {
            var described = Messages.EnumerateObject().Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal).ToList();
            // Lớp server→client (ServerMessages.g.cs) cùng namespace nhưng có test riêng (ServerMessagesTests).
            var serverSide = new HashSet<string>(Vectors.Load("serverMessages.json").GetProperty("messages").EnumerateObject().Select(p => p.Value.GetProperty("class").GetString()));
            var actual = Asm.GetTypes()
                .Where(t => t.Namespace == Ns.TrimEnd('.') && t.Name.EndsWith("Message", StringComparison.Ordinal) && t.IsClass && !serverSide.Contains(t.Name))
                .Select(t => t.Name).OrderBy(x => x, StringComparer.Ordinal).ToList();
            Assert.That(actual, Is.EqualTo(described));
            Assert.That(described.Count, Is.GreaterThanOrEqualTo(60));
        }

        [Test]
        public void Fields_MatchDescriptorExactly()
        {
            var failures = new List<string>();
            foreach (JsonProperty msg in Messages.EnumerateObject())
            {
                Type t = Asm.GetType(Ns + msg.Name);
                if (t == null) { failures.Add($"{msg.Name}: không có lớp"); continue; }
                CheckFields(t, msg.Value.GetProperty("fields"), msg.Name, failures);
            }
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void ToWire_KeysAreTheRequiredFieldsWhenEmpty()
        {
            var failures = new List<string>();
            foreach (JsonProperty msg in Messages.EnumerateObject())
            {
                Type t = Asm.GetType(Ns + msg.Name);
                if (t == null) continue;
                // Object rỗng: chỉ field bắt buộc còn trên dây; field optional bị bỏ, không để null (zod từ chối null cho optional).
                var keys = ToWireKeys(Activator.CreateInstance(t));
                var required = msg.Value.GetProperty("fields").EnumerateArray()
                    .Where(f => !f.GetProperty("optional").GetBoolean()).Select(f => f.GetProperty("name").GetString());
                if (!keys.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(required.OrderBy(x => x, StringComparer.Ordinal)))
                    failures.Add($"{msg.Name}: ToWire rỗng = [{string.Join(",", keys)}]");
            }
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void MessageNames_MatchTsConstants()
        {
            var failures = new List<string>();
            foreach (JsonProperty group in Root.Value.GetProperty("names").EnumerateObject())
            {
                Type t = Asm.GetType(Ns + group.Name);
                if (t == null) { failures.Add($"thiếu {group.Name}"); continue; }
                var consts = t.GetFields(BindingFlags.Public | BindingFlags.Static)
                    .Where(f => f.IsLiteral).ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue());
                var want = group.Value.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());
                if (!consts.Keys.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(want.Keys.OrderBy(x => x, StringComparer.Ordinal)))
                    failures.Add($"{group.Name}: tập hằng khác");
                foreach (var kv in want)
                    if (consts.TryGetValue(kv.Key, out var v) && v != kv.Value) failures.Add($"{group.Name}.{kv.Key} = {v}, want {kv.Value}");
            }
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void Samples_ValidateAgreesWithZod()
        {
            var failures = new List<string>();
            int valid = 0, invalid = 0;
            foreach (JsonProperty msg in Messages.EnumerateObject())
            {
                Type t = Asm.GetType(Ns + msg.Name);
                MethodInfo validate = typeof(MessageValidator).GetMethod("Validate", BindingFlags.Public | BindingFlags.Static, null, new[] { t }, null);
                Assert.That(validate, Is.Not.Null, msg.Name);
                int countValid = 0;
                foreach (JsonElement s in msg.Value.GetProperty("valid").EnumerateArray())
                {
                    countValid++;
                    valid++;
                    object obj = JsonSerializer.Deserialize(s.GetRawText(), t, Opts);
                    string err = (string)validate.Invoke(null, new[] { obj });
                    if (err != null) failures.Add($"{msg.Name} valid#{countValid}: C# báo '{err}' nhưng zod nhận");
                    if (!ToWireKeys(obj).SequenceEqual(JsonKeys(s).OrderBy(x => x, StringComparer.Ordinal)))
                        failures.Add($"{msg.Name} valid#{countValid}: ToWire khác các khoá đã gửi");
                }
                Assert.That(countValid, Is.GreaterThanOrEqualTo(1), $"{msg.Name}: thiếu mẫu hợp lệ");
                int countInvalid = 0;
                foreach (JsonElement s in msg.Value.GetProperty("invalid").EnumerateArray())
                {
                    countInvalid++;
                    invalid++;
                    object obj = JsonSerializer.Deserialize(s.GetRawText(), t, Opts);
                    if (validate.Invoke(null, new[] { obj }) == null) failures.Add($"{msg.Name} invalid#{countInvalid}: C# nhận nhưng zod từ chối");
                }
            }
            Assert.That(failures, Is.Empty);
            Assert.That(valid, Is.GreaterThanOrEqualTo(300));
            Assert.That(invalid, Is.GreaterThanOrEqualTo(300));
        }

        [Test]
        public void NonFinite_IsRejectedLikeZod()
        {
            var m = new MoveMessage { x = double.NaN, y = 0, z = 0, rotY = 0, moving = false, sitting = false };
            Assert.That(MessageValidator.Validate(m), Does.Contain("finite"));
            m.x = double.PositiveInfinity;
            Assert.That(MessageValidator.Validate(m), Does.Contain("finite"));
            m.x = 1;
            Assert.That(MessageValidator.Validate(m), Is.Null);
            Assert.That(MessageValidator.Validate((MoveMessage)null), Is.Not.Null);
        }

        [Test]
        public void StringRules_UseJsTrimAndCodePoints()
        {
            // JS trim: bỏ U+FEFF, không bỏ U+0085 (C# char.IsWhiteSpace thì ngược lại).
            Assert.That(WireUtil.JsTrim("﻿ a\u0085 "), Is.EqualTo("a\u0085"));
            // zod đếm code point: một emoji là 1 (hai đơn vị UTF-16).
            Assert.That(WireUtil.CpLength("\U0001F600"), Is.EqualTo(1));
            Assert.That(WireUtil.CpLength("a\U0001F600b"), Is.EqualTo(3));
            Assert.That("\U0001F600".Length, Is.EqualTo(2));
            // Chat: chỉ khoảng trắng JS thì rỗng sau trim (sai), U+0085 vẫn là ký tự (đúng).
            Assert.That(MessageValidator.Validate(new ChatMessage { text = " \t　 " }), Does.Contain("length must be >= 1"));
            Assert.That(MessageValidator.Validate(new ChatMessage { text = "\u0085" }), Is.Null);
        }

        // ---------------------------------------------------------------- tiện ích

        private static void CheckFields(Type t, JsonElement fields, string where, List<string> failures)
        {
            var clr = t.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            var want = fields.EnumerateArray().Select(f => f.GetProperty("name").GetString()).ToList();
            var have = clr.Select(f => f.Name).ToList();
            if (have.Count != want.Count || have.Except(want).Any() || want.Except(have).Any())
            {
                failures.Add($"{where}: field C# [{string.Join(",", have)}] khác mô tả [{string.Join(",", want)}]");
                return;
            }
            foreach (JsonElement node in fields.EnumerateArray())
            {
                string name = node.GetProperty("name").GetString();
                FieldInfo fi = clr.Single(f => f.Name == name);
                string here = $"{where}.{name}";
                CheckType(fi.FieldType, node, t, here, failures);
                if (fi.FieldType.IsValueType)
                {
                    // Kiểu giá trị là T? đúng khi field optional hoặc nullable (zod).
                    bool wantNullable = node.GetProperty("optional").GetBoolean() || node.GetProperty("nullable").GetBoolean();
                    bool isNullable = Nullable.GetUnderlyingType(fi.FieldType) != null;
                    if (isNullable != wantNullable) failures.Add($"{here}: nullable C# {isNullable}, mô tả {wantNullable}");
                }
            }
        }

        private static void CheckType(Type clr, JsonElement node, Type owner, string where, List<string> failures)
        {
            string kind = node.GetProperty("kind").GetString();
            Type u = Nullable.GetUnderlyingType(clr) ?? clr;
            switch (kind)
            {
                case "string":
                    if (u != typeof(string)) failures.Add($"{where}: phải là string, C# {u.Name}");
                    break;
                case "number":
                    if (u != typeof(double)) failures.Add($"{where}: phải là double, C# {u.Name}");
                    break;
                case "int":
                    if (u != typeof(int) && u != typeof(long)) failures.Add($"{where}: phải là int/long, C# {u.Name}");
                    string csKeyword = u == typeof(int) ? "int" : "long";
                    if (csKeyword != node.GetProperty("csharp").GetString()) failures.Add($"{where}: C# {csKeyword}, mô tả {node.GetProperty("csharp").GetString()}");
                    break;
                case "boolean":
                    if (u != typeof(bool)) failures.Add($"{where}: phải là bool, C# {u.Name}");
                    break;
                case "enum":
                    CheckEnum(u, node, owner, where, failures);
                    break;
                case "object":
                    if (u.IsArray || !u.IsClass || u == typeof(string)) { failures.Add($"{where}: phải là lớp, C# {u.Name}"); break; }
                    string actual = u.FullName.Replace('+', '.');
                    string expected = Ns + node.GetProperty("csharp").GetString();
                    if (actual != expected) failures.Add($"{where}: lớp {actual}, mô tả {expected}");
                    CheckFields(u, node.GetProperty("fields"), where, failures);
                    break;
                case "array":
                    if (!u.IsArray) { failures.Add($"{where}: phải là mảng, C# {u.Name}"); break; }
                    CheckType(u.GetElementType(), node.GetProperty("item"), owner, where + "[]", failures);
                    break;
                case "tuple":
                    if (u != typeof(double[])) failures.Add($"{where}: tuple phải là double[], C# {u.Name}");
                    break;
                default:
                    failures.Add($"{where}: kind lạ {kind}");
                    break;
            }
        }

        private static void CheckEnum(Type u, JsonElement node, Type owner, string where, List<string> failures)
        {
            bool numeric = u == typeof(int) || u == typeof(long) || u == typeof(double);
            if (u != typeof(string) && !numeric) { failures.Add($"{where}: enum phải là string/số, C# {u.Name}"); return; }
            string vc = node.GetProperty("valuesClass").GetString();
            Type valuesType = owner.GetNestedType(vc.Substring(vc.LastIndexOf('.') + 1), BindingFlags.Public);
            if (valuesType == null) { failures.Add($"{where}: thiếu lớp {vc}"); return; }
            var all = valuesType.GetField("All", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as Array;
            var want = node.GetProperty("values").EnumerateArray().ToList();
            if (all == null || all.Length != want.Count) { failures.Add($"{where}: All khác số giá trị"); return; }
            for (int i = 0; i < want.Count; i++)
            {
                bool same = u == typeof(string)
                    ? (string)all.GetValue(i) == want[i].GetString()
                    : Convert.ToDouble(all.GetValue(i)) == want[i].GetDouble();
                if (!same) failures.Add($"{where}: All[{i}] = {all.GetValue(i)}");
            }
        }

        private static List<string> ToWireKeys(object obj)
        {
            var dict = (Dictionary<string, object>)obj.GetType().GetMethod("ToWire").Invoke(obj, null);
            return dict.Keys.OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        private static List<string> JsonKeys(JsonElement e) => e.EnumerateObject().Select(p => p.Name).ToList();

    }
}
