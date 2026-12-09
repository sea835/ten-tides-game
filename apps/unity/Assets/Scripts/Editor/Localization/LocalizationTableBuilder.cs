using System;
using System.Collections.Generic;
using System.IO;
using TenTides.Localization;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace TenTides.EditorTools.Localization
{
    /// <summary>
    /// Sinh asset <see cref="LocalizationTable"/> (đóng vào build) từ apps/unity/Localization/strings.csv và các tệp chờ gộp
    /// Localization/pending/*.csv. strings.csv thắng khi trùng khoá; tệp chờ chỉ bổ sung khoá mới. Test EditMode kiểm asset khớp CSV;
    /// build tự sinh lại trước khi đóng gói. Chạy tay: menu TenTides/Localization/Rebuild table hoặc
    /// <c>unity_exec.sh $PWD TenTides.EditorTools.Localization.LocalizationTableBuilder.Rebuild</c>.
    /// </summary>
    public static class LocalizationTableBuilder
    {
        public static string LocalizationDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Localization"));

        public static string StringsCsvPath => Path.Combine(LocalizationDir, "strings.csv");

        public static string PendingDir => Path.Combine(LocalizationDir, "pending");

        /// <summary>Đọc strings.csv rồi các tệp pending (theo tên tệp); trả danh sách đã gộp. Ném FormatException nếu CSV hỏng.</summary>
        public static List<LocEntry> ReadAll(out List<string> notes)
        {
            notes = new List<string>();
            var all = new List<LocEntry>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            AddFile(StringsCsvPath, all, seen, notes, isMain: true);
            if (Directory.Exists(PendingDir))
            {
                string[] files = Directory.GetFiles(PendingDir, "*.csv");
                Array.Sort(files, StringComparer.Ordinal);
                foreach (string f in files) AddFile(f, all, seen, notes, isMain: false);
            }

            return all;
        }

        private static void AddFile(string path, List<LocEntry> all, HashSet<string> seen, List<string> notes, bool isMain)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("thiếu " + path);
            List<LocEntry> rows = CsvReader.ParseEntries(File.ReadAllText(path), Path.GetFileName(path));
            foreach (LocEntry e in rows)
            {
                if (!seen.Add(e.key))
                {
                    // Trùng khoá: trong cùng strings.csv là lỗi (check-strings bắt); với tệp chờ thì strings.csv thắng.
                    if (isMain) throw new FormatException("strings.csv trùng khoá " + e.key);
                    notes.Add(Path.GetFileName(path) + ": khoá " + e.key + " đã có ở bảng chính, bỏ qua");
                    continue;
                }

                all.Add(e);
            }
        }

        /// <summary>Asset hiện có khớp với CSV không (so từng khoá, vi, en, source theo thứ tự).</summary>
        public static bool IsInSync(out string why)
        {
            why = null;
            List<LocEntry> want = ReadAll(out _);
            var asset = AssetDatabase.LoadAssetAtPath<LocalizationTable>(LocalizationTable.AssetPath);
            if (asset == null)
            {
                why = "chưa có " + LocalizationTable.AssetPath + " (chạy menu TenTides/Localization/Rebuild table)";
                return false;
            }

            IReadOnlyList<LocEntry> have = asset.Entries;
            if (have.Count != want.Count)
            {
                why = "asset có " + have.Count + " dòng, CSV có " + want.Count;
                return false;
            }

            for (int i = 0; i < want.Count; i++)
            {
                LocEntry a = have[i];
                LocEntry b = want[i];
                if (a.key != b.key || a.vi != b.vi || a.en != b.en || a.source != b.source)
                {
                    why = "dòng " + (i + 1) + " lệch: asset '" + a.key + "' ≠ CSV '" + b.key + "'";
                    return false;
                }
            }

            return true;
        }

        [MenuItem("TenTides/Localization/Rebuild table")]
        public static void Rebuild()
        {
            List<LocEntry> entries = ReadAll(out List<string> notes);
            foreach (string n in notes) Debug.LogWarning("[Loc] " + n);

            var asset = AssetDatabase.LoadAssetAtPath<LocalizationTable>(LocalizationTable.AssetPath);
            if (asset == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(Path.Combine(Application.dataPath, "..", LocalizationTable.AssetPath))));
                asset = LocalizationTable.Create(entries);
                AssetDatabase.CreateAsset(asset, LocalizationTable.AssetPath);
            }
            else
            {
                var so = new SerializedObject(asset);
                SerializedProperty list = so.FindProperty("entries");
                list.arraySize = entries.Count;
                for (int i = 0; i < entries.Count; i++)
                {
                    SerializedProperty p = list.GetArrayElementAtIndex(i);
                    p.FindPropertyRelative("key").stringValue = entries[i].key;
                    p.FindPropertyRelative("vi").stringValue = entries[i].vi;
                    p.FindPropertyRelative("en").stringValue = entries[i].en;
                    p.FindPropertyRelative("source").stringValue = entries[i].source;
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Loc] đã sinh " + LocalizationTable.AssetPath + ": " + entries.Count + " dòng");
        }

        /// <summary>Trước khi build: asset lệch CSV thì sinh lại (bản build luôn có bảng mới nhất).</summary>
        private sealed class PreBuild : IPreprocessBuildWithReport
        {
            public int callbackOrder => -100;

            public void OnPreprocessBuild(BuildReport report)
            {
                if (!IsInSync(out string why))
                {
                    Debug.Log("[Loc] bảng chuỗi lệch (" + why + "), sinh lại trước khi build");
                    Rebuild();
                }
            }
        }
    }
}
