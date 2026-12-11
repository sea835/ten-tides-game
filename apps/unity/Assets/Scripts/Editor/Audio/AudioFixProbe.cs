// Công cụ đo AUD-FIX (chạy headless: unity_exec.sh <worktree> TenTides.Audio.Editor.AudioFixProbe.Run):
// in định nghĩa tham số của hiệu ứng mixer (đơn vị, thang hiển thị) và giá trị thật của Duck Volume / Compressor trong
// TenTides.mixer, để kiểm đơn vị attack/release. Ghi ra AUDFIX_OUT (mặc định Temp/audfix-probe.txt).
using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio.Editor
{
    public static class AudioFixProbe
    {
        public const string MixerPath = "Assets/Audio/TenTides.mixer";

        public static void Run()
        {
            var sb = new StringBuilder();
            try
            {
                DumpDefinitions(sb, "Duck Volume");
                DumpDefinitions(sb, "Compressor");
                DumpMixerValues(sb);
            }
            catch (Exception e)
            {
                sb.AppendLine("EXCEPTION " + e);
            }

            string outPath = Environment.GetEnvironmentVariable("AUDFIX_OUT");
            if (string.IsNullOrEmpty(outPath)) outPath = Path.Combine(Application.dataPath, "../Temp/audfix-probe.txt");
            File.WriteAllText(outPath, sb.ToString());
            Debug.Log("[AudioFixProbe]\n" + sb);
        }

        private static void DumpDefinitions(StringBuilder sb, string effect)
        {
            Type defs = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Audio.MixerEffectDefinitions");
            MethodInfo get = defs?.GetMethod("GetEffectParameters", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (get == null)
            {
                sb.AppendLine("MixerEffectDefinitions.GetEffectParameters: không thấy");
                return;
            }
            var arr = get.Invoke(null, new object[] { effect }) as Array;
            sb.AppendLine("== " + effect + " (" + (arr?.Length ?? 0) + " tham số)");
            if (arr == null) return;
            foreach (object p in arr)
            {
                Type t = p.GetType();
                string F(string n)
                {
                    FieldInfo f = t.GetField(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    return f != null ? Convert.ToString(f.GetValue(p), System.Globalization.CultureInfo.InvariantCulture) : "?";
                }
                sb.AppendLine($"  {F("name")}: units={F("units")} displayScale={F("displayScale")} displayExponent={F("displayExponent")} min={F("minRange")} max={F("maxRange")} default={F("defaultValue")} desc={F("description")}");
            }
        }

        private static void DumpMixerValues(StringBuilder sb)
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (mixer == null)
            {
                sb.AppendLine("Không nạp được mixer");
                return;
            }
            Type ctl = mixer.GetType();
            sb.AppendLine("== Mixer " + ctl.FullName);
            PropertyInfo snapsProp = ctl.GetProperty("snapshots", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var snaps = snapsProp?.GetValue(mixer) as Array;
            MethodInfo allGroups = ctl.GetMethod("GetAllAudioGroupsSlow", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var groups = allGroups?.Invoke(mixer, null) as System.Collections.IList;
            if (groups == null || snaps == null)
            {
                sb.AppendLine("Không đọc được groups/snapshots");
                return;
            }
            foreach (object g in groups)
            {
                PropertyInfo effectsProp = g.GetType().GetProperty("effects", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var effects = effectsProp?.GetValue(g) as Array;
                if (effects == null) continue;
                foreach (object fx in effects)
                {
                    Type ft = fx.GetType();
                    string name = ft.GetProperty("effectName")?.GetValue(fx) as string;
                    if (name != "Duck Volume" && name != "Compressor" && name != "Send") continue;
                    sb.AppendLine($"-- group {((UnityEngine.Object)g).name}: {name}");
                    if (name == "Send")
                    {
                        object target = ft.GetProperty("sendTarget")?.GetValue(fx);
                        sb.AppendLine("   sendTarget=" + (target != null ? ft.GetProperty("effectName")?.GetValue(target) : "null"));
                    }
                    MethodInfo getVal = ft.GetMethod("GetValueForParameter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    MethodInfo getMix = ft.GetMethod("GetValueForMixLevel", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    Array defs = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Audio.MixerEffectDefinitions")
                        ?.GetMethod("GetEffectParameters", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                        ?.Invoke(null, new object[] { name }) as Array;
                    foreach (object snap in snaps)
                    {
                        var line = new StringBuilder("   " + ((UnityEngine.Object)snap).name + ":");
                        if (getMix != null) line.Append(" mix=" + getMix.Invoke(fx, new[] { mixer, snap }));
                        if (defs != null && getVal != null)
                        {
                            foreach (object d in defs)
                            {
                                string pn = d.GetType().GetField("name")?.GetValue(d) as string;
                                line.Append($" {pn}={getVal.Invoke(fx, new[] { mixer, snap, pn })}");
                            }
                        }
                        sb.AppendLine(line.ToString());
                    }
                }
            }
        }
    }
}
