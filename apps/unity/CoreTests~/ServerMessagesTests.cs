// Đối chiếu Core/Protocol/ServerMessages.g.cs (sinh bởi scripts/unity/serverMessages.ts) với mô tả và mẫu trong
// Vectors/serverMessages.json (scripts/unity/vectors/serverMessages.ts). System.Text.Json chỉ dùng trong test (Unity không có).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Protocol;

namespace TenTides.Core.Tests
{
    public class ServerMessagesTests
    {
        private const string Ns = "TenTides.Core.Protocol.";
        private static readonly Assembly Asm = typeof(ServerMessageNames).Assembly;
        private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions { IncludeFields = true };
        private static readonly Lazy<JsonElement> Root = new Lazy<JsonElement>(() => Vectors.Load("serverMessages.json"));

        private static JsonElement Messages => Root.Value.GetProperty("messages");

        [Test]
        public void Names_MatchTsConstants()
        {
            var failures = new List<string>();
            var consts = typeof(ServerMessageNames).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral).ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue());
            var want = Root.Value.GetProperty("names").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());
            if (!consts.Keys.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(want.Keys.OrderBy(x => x, StringComparer.Ordinal)))
                failures.Add("tập hằng ServerMessageNames khác mô tả");
            foreach (var kv in want)
                if (consts.TryGetValue(kv.Key, out var v) && v != kv.Value) failures.Add($"{kv.Key} = {v}, want {kv.Value}");
            // Mỗi message trong mô tả có đúng một hằng.
            foreach (JsonProperty msg in Messages.EnumerateObject())
                if (!consts.Values.Contains(msg.Name)) failures.Add($"{msg.Name}: không có hằng");
            Assert.That(failures, Is.Empty);
            Assert.That(want.Count, Is.GreaterThanOrEqualTo(30));
        }

        [Test]
        public void Fields_MatchDescriptorExactly()
        {
            var failures = new List<string>();
            foreach (JsonProperty msg in Messages.EnumerateObject())
            {
                Type t = Asm.GetType(Ns + msg.Value.GetProperty("class").GetString());
                if (t == null) { failures.Add($"{msg.Name}: không có lớp"); continue; }
                CheckObject(t, msg.Value.GetProperty("fields"), variantsOf(msg.Value), msg.Name, failures);
            }
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void Roots_AreObjectOrArrayAsDescribed()
        {
            foreach (JsonProperty msg in Messages.EnumerateObject())
            {
                string root = msg.Value.GetProperty("root").GetString();
                Assert.That(root == "object" || root == "array", msg.Name);
                if (root == "array")
                    Assert.That(Asm.GetType(Ns + msg.Value.GetProperty("class").GetString()), Is.Not.Null, msg.Name);
            }
        }

        [Test]
        public void Samples_DeserializeIntoClassesWithoutLoss()
        {
            var failures = new List<string>();
            foreach (JsonProperty msg in Messages.EnumerateObject())
            {
                Type t = Asm.GetType(Ns + msg.Value.GetProperty("class").GetString());
                bool isArray = msg.Value.GetProperty("root").GetString() == "array";
                Type target = isArray ? t.MakeArrayType() : t;
                string sample = msg.Value.GetProperty("sample").GetRawText();
                object obj = JsonSerializer.Deserialize(sample, target, Opts);
                if (obj == null) { failures.Add($"{msg.Name}: deserialize ra null"); continue; }
                string back = JsonSerializer.Serialize(obj, Opts);
                using var a = JsonDocument.Parse(sample);
                using var b = JsonDocument.Parse(back);
                Equivalent(a.RootElement, b.RootElement, new StringBuilder(msg.Name), failures);
            }
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void Samples_CarryEveryRequiredField()
        {
            // Mẫu phải có đủ field bắt buộc của mô tả (kể cả field lồng), không chỉ "không mất dữ liệu" khi có mặt.
            var failures = new List<string>();
            foreach (JsonProperty msg in Messages.EnumerateObject())
            {
                JsonElement sample = msg.Value.GetProperty("sample");
                if (msg.Value.GetProperty("root").GetString() == "array")
                {
                    Assert.That(sample.ValueKind, Is.EqualTo(JsonValueKind.Array), msg.Name);
                    sample = sample[0];
                }
                RequiredPresent(msg.Value.GetProperty("fields"), variantsOf(msg.Value), sample, msg.Name, failures);
            }
            Assert.That(failures, Is.Empty);
        }

        // ---------------------------------------------------------------- tiện ích

        private static JsonElement? variantsOf(JsonElement msg) =>
            msg.TryGetProperty("variants", out JsonElement v) ? v : (JsonElement?)null;

        private static void CheckObject(Type t, JsonElement fields, JsonElement? variants, string where, List<string> failures)
        {
            var clr = t.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            var want = fields.EnumerateArray().Select(f => f.GetProperty("name").GetString()).ToList();
            var have = clr.Select(f => f.Name).ToList();
            if (have.Count != want.Count || have.Except(want).Any() || want.Except(have).Any())
            {
                failures.Add($"{where}: field C# [{string.Join(",", have)}] khác mô tả [{string.Join(",", want)}]");
                return;
            }
            if (variants.HasValue)
            {
                string field = variants.Value.GetProperty("field").GetString();
                if (!want.Contains(field)) failures.Add($"{where}: thiếu discriminant {field}");
                foreach (JsonProperty m in variants.Value.GetProperty("members").EnumerateObject())
                    foreach (JsonElement n in m.Value.EnumerateArray())
                        if (!want.Contains(n.GetString())) failures.Add($"{where}: biến thể {m.Name} tham chiếu field lạ {n.GetString()}");
            }
            foreach (JsonElement node in fields.EnumerateArray())
            {
                string name = node.GetProperty("name").GetString();
                FieldInfo fi = clr.Single(f => f.Name == name);
                CheckType(fi.FieldType, node, t, $"{where}.{name}", failures);
                // Kiểu giá trị là T? đúng khi field optional hoặc nullable (zod/TS); field trong mảng không có cờ này.
                string kind = node.GetProperty("kind").GetString();
                bool valueType = kind == "number" || kind == "int" || kind == "boolean" || (kind == "enum" && node.GetProperty("csharp").GetString() != "string");
                bool wantNullable = node.GetProperty("optional").GetBoolean() || node.GetProperty("nullable").GetBoolean();
                if (valueType && (Nullable.GetUnderlyingType(fi.FieldType) != null) != wantNullable)
                    failures.Add($"{where}.{name}: nullable C# {Nullable.GetUnderlyingType(fi.FieldType) != null}, mô tả {wantNullable}");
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
                    string cs = node.GetProperty("csharp").GetString();
                    Type want = cs == "long" ? typeof(long) : typeof(int);
                    if (u != want) failures.Add($"{where}: phải là {cs}, C# {u.Name}");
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
                    CheckObject(u, node.GetProperty("fields"), variantsOf(node), where, failures);
                    break;
                case "array":
                    if (!clr.IsArray) { failures.Add($"{where}: phải là mảng, C# {clr.Name}"); break; }
                    CheckType(clr.GetElementType(), node.GetProperty("item"), owner, where + "[]", failures);
                    break;
                case "dictionary":
                    if (!clr.IsGenericType || clr.GetGenericTypeDefinition() != typeof(Dictionary<,>) || clr.GetGenericArguments()[0] != typeof(string))
                    { failures.Add($"{where}: phải là Dictionary<string, _>, C# {clr.Name}"); break; }
                    CheckType(clr.GetGenericArguments()[1], node.GetProperty("item"), owner, where + "{}", failures);
                    break;
                default:
                    failures.Add($"{where}: kind lạ {kind}");
                    break;
            }
        }

        /// <summary>Lớp hằng `valuesClass` lồng trong lớp chứa field: đúng tên và đúng giá trị.</summary>
        private static void CheckEnum(Type u, JsonElement node, Type owner, string where, List<string> failures)
        {
            string @base = node.GetProperty("csharp").GetString();
            Type want = @base == "string" ? typeof(string) : @base == "int" ? typeof(int) : @base == "long" ? typeof(long) : typeof(double);
            if (u != want) failures.Add($"{where}: enum phải là {@base}, C# {u.Name}");
            string cls = node.GetProperty("valuesClass").GetString();
            Type holder = owner.GetNestedType(cls, BindingFlags.Public);
            if (holder == null) { failures.Add($"{where}: thiếu lớp hằng {cls} trong {owner.Name}"); return; }
            var consts = holder.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => Convert.ToString(f.GetRawConstantValue(), System.Globalization.CultureInfo.InvariantCulture)).ToList();
            var values = node.GetProperty("values").EnumerateArray().Select(v => v.ValueKind == JsonValueKind.String ? v.GetString() : Convert.ToString(v.GetDouble(), System.Globalization.CultureInfo.InvariantCulture)).ToList();
            if (!consts.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(values.OrderBy(x => x, StringComparer.Ordinal)))
                failures.Add($"{where}: hằng {cls} [{string.Join(",", consts)}] khác mô tả [{string.Join(",", values)}]");
        }

        /// <summary>Mẫu có đủ mọi field bắt buộc (không optional) của mô tả, và field của biến thể đang chọn.</summary>
        private static void RequiredPresent(JsonElement fields, JsonElement? variants, JsonElement obj, string where, List<string> failures)
        {
            if (obj.ValueKind != JsonValueKind.Object) { failures.Add($"{where}: không phải object"); return; }
            string kind = variants.HasValue ? obj.GetProperty(variants.Value.GetProperty("field").GetString()).GetString() : null;
            var mine = variants.HasValue ? variants.Value.GetProperty("members").TryGetProperty(kind, out JsonElement m) ? m.EnumerateArray().Select(x => x.GetString()).ToHashSet() : new HashSet<string>() : null;
            var inAny = variants.HasValue ? variants.Value.GetProperty("members").EnumerateObject().SelectMany(p => p.Value.EnumerateArray().Select(x => x.GetString())).ToHashSet() : new HashSet<string>();
            foreach (JsonElement f in fields.EnumerateArray())
            {
                string name = f.GetProperty("name").GetString();
                bool allowed = !variants.HasValue || name == variants.Value.GetProperty("field").GetString() || mine.Contains(name) || !inAny.Contains(name);
                if (!allowed) continue;
                bool optional = f.GetProperty("optional").GetBoolean();
                if (!optional && !obj.TryGetProperty(name, out _)) failures.Add($"{where}: mẫu thiếu {name}");
                if (obj.TryGetProperty(name, out JsonElement v))
                {
                    if (f.GetProperty("kind").GetString() == "object" && v.ValueKind == JsonValueKind.Object)
                        RequiredPresent(f.GetProperty("fields"), f.TryGetProperty("variants", out JsonElement nv) ? nv : (JsonElement?)null, v, $"{where}.{name}", failures);
                }
            }
        }

        /// <summary>
        /// So mẫu với bản đọc lại. Mọi khoá của mẫu phải có và bằng nhau; khoá chỉ có khi đọc lại thì phải là null
        /// (field optional không có trong mẫu). Số so theo giá trị (double), không theo chuỗi.
        /// </summary>
        private static bool Equivalent(JsonElement a, JsonElement b, StringBuilder path, List<string> failures)
        {
            int before = failures.Count;
            if (a.ValueKind != b.ValueKind && !(a.ValueKind == JsonValueKind.Null && b.ValueKind == JsonValueKind.Null))
            {
                failures.Add($"{path}: kiểu {a.ValueKind} thành {b.ValueKind}");
                return false;
            }
            switch (a.ValueKind)
            {
                case JsonValueKind.Object:
                    var bKeys = b.EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
                    foreach (JsonProperty p in a.EnumerateObject())
                    {
                        int mark = path.Length;
                        path.Append('.').Append(p.Name);
                        if (!bKeys.TryGetValue(p.Name, out JsonElement bv)) failures.Add($"{path}: mất khoá");
                        else Equivalent(p.Value, bv, path, failures);
                        path.Length = mark;
                    }
                    foreach (var kv in bKeys)
                        if (!a.TryGetProperty(kv.Key, out _) && kv.Value.ValueKind != JsonValueKind.Null) failures.Add($"{path}.{kv.Key}: khoá thêm có giá trị {kv.Value}");
                    break;
                case JsonValueKind.Array:
                    var ai = a.EnumerateArray().ToList();
                    var bi = b.EnumerateArray().ToList();
                    if (ai.Count != bi.Count) { failures.Add($"{path}: mảng {ai.Count} thành {bi.Count}"); break; }
                    for (int i = 0; i < ai.Count; i++)
                    {
                        int mark = path.Length;
                        path.Append('[').Append(i).Append(']');
                        Equivalent(ai[i], bi[i], path, failures);
                        path.Length = mark;
                    }
                    break;
                case JsonValueKind.Number:
                    if (a.GetDouble() != b.GetDouble()) failures.Add($"{path}: {a.GetDouble()} thành {b.GetDouble()}");
                    break;
                case JsonValueKind.String:
                    if (a.GetString() != b.GetString()) failures.Add($"{path}: '{a.GetString()}' thành '{b.GetString()}'");
                    break;
                case JsonValueKind.True:
                case JsonValueKind.False:
                    if (a.GetBoolean() != b.GetBoolean()) failures.Add($"{path}: bool đổi");
                    break;
                case JsonValueKind.Null:
                    break;
            }
            return failures.Count == before;
        }
    }
}
