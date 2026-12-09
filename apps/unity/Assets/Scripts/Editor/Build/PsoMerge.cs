using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using GraphicsState = UnityEngine.Experimental.Rendering.GraphicsStateCollection.GraphicsState;
using ShaderVariant = UnityEngine.Experimental.Rendering.GraphicsStateCollection.ShaderVariant;

namespace TenTides.EditorTools
{
    /// <summary>
    /// Gộp nhiều tệp GraphicsStateCollection (mỗi tệp ghi từ một lần chạy bản build với -recordpso -psofile ...,
    /// vd mỗi thời tiết/giờ một tệp) thành một tệp để gắn vào PsoWarmup trong P2_Battle (P6.4).
    /// Gọi từ execute_code: PsoMerge.Merge(new[]{ "/tmp/a.graphicsstate", "/tmp/b.graphicsstate" }, "Assets/Settings/TenTidesMatch.graphicsstate").
    /// </summary>
    public static class PsoMerge
    {
        /// <summary>Gộp <paramref name="inputs"/> vào <paramref name="outputPath"/>; trả về một dòng thống kê.</summary>
        public static string Merge(string[] inputs, string outputPath)
        {
            var merged = new GraphicsStateCollection();
            var variants = new List<ShaderVariant>();
            var states = new List<GraphicsState>();
            var report = new System.Text.StringBuilder();
            bool first = true;
            foreach (string path in inputs)
            {
                var src = new GraphicsStateCollection();
                if (!src.LoadFromFile(path))
                {
                    return "không đọc được " + path;
                }

                if (first)
                {
                    merged.version = src.version;
                    merged.graphicsDeviceType = src.graphicsDeviceType;
                    merged.runtimePlatform = src.runtimePlatform;
                    merged.qualityLevelName = src.qualityLevelName;
                    first = false;
                }

                src.GetVariants(variants);
                foreach (ShaderVariant v in variants)
                {
                    states.Clear();
                    src.GetGraphicsStatesForVariant(v, states);
                    if (states.Count == 0)
                    {
                        merged.AddVariant(v.shader, v.passId, v.keywords);
                    }

                    foreach (GraphicsState st in states)
                    {
                        merged.AddGraphicsStateForVariant(v, st);
                    }
                }

                report.Append(Path.GetFileName(path)).Append(": ").Append(src.variantCount).Append(" biến thể, ")
                    .Append(src.totalGraphicsStateCount).Append(" trạng thái; ");
            }

            if (!merged.SaveToFile(outputPath))
            {
                return "không ghi được " + outputPath;
            }

            report.Append("=> ").Append(outputPath).Append(": ").Append(merged.variantCount).Append(" biến thể, ")
                .Append(merged.totalGraphicsStateCount).Append(" trạng thái");
            return report.ToString();
        }
    }
}
