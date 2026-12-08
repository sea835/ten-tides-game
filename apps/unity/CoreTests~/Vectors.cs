using System.IO;
using System.Text.Json;
using NUnit.Framework;

namespace TenTides.Core.Tests
{
    /// <summary>Đọc vector đối chiếu do script TS (scripts/unity/vectors/*.ts) ghi vào CoreTests~/Vectors/.</summary>
    public static class Vectors
    {
        public static JsonElement Load(string name) =>
            JsonDocument.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "Vectors", name))).RootElement;
    }
}
