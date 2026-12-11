using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using TenTides.Localization;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.UiMeta
{
    /// <summary>Ngôn ngữ vi mặc định cho cả assembly (máy chạy test mặc định en); test cần en tự đặt và trả lại.</summary>
    [SetUpFixture]
    public sealed class LocViFixtureUiMeta
    {
        private string _prev;

        [OneTimeSetUp]
        public void UseVietnamese()
        {
            _prev = Loc.Language;
            Loc.SetLanguage(Loc.Vi, persist: false);
        }

        [OneTimeTearDown]
        public void RestoreLanguage() => Loc.SetLanguage(_prev, persist: false);
    }

    /// <summary>Một UIDocument thật vẽ vào RenderTexture cỡ tuỳ ý (giống PanelSettings của trận) để có bố cục đo được.</summary>
    internal sealed class PanelRig : IDisposable
    {
        private static readonly Type Runtime = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");

        public readonly GameObject Go;
        public readonly UIDocument Doc;
        public readonly PanelSettings Settings;
        public readonly RenderTexture Rt;

        public PanelRig(int w, int h)
        {
            Rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            Rt.Create();
            var asset = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/Hud/BattleHudPanelSettings.asset");
            Settings = Object.Instantiate(asset);
            Settings.targetTexture = Rt;
            Settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            Settings.referenceResolution = new Vector2Int(1920, 1080);
            Settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            Settings.match = 0.5f;
            Go = new GameObject("uimeta-test-panel") { hideFlags = HideFlags.HideAndDontSave };
            Doc = Go.AddComponent<UIDocument>();
            Doc.panelSettings = Settings;
        }

        public VisualElement Root => Doc.rootVisualElement;

        public void Load(string uxmlPath)
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxmlPath);
            Assert.IsNotNull(uxml, uxmlPath);
            Doc.visualTreeAsset = uxml;
        }

        /// <summary>Chạy vài vòng cập nhật panel để có kiểu và bố cục đã giải.</summary>
        public void Layout()
        {
            for (int i = 0; i < 4; i++)
            {
                MethodInfo m = Runtime?.GetMethod("UpdatePanels", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                m?.Invoke(null, null);
            }
        }

        public void Dispose()
        {
            if (Go != null) Object.DestroyImmediate(Go);
            if (Settings != null) Object.DestroyImmediate(Settings);
            if (Rt != null)
            {
                Rt.Release();
                Object.DestroyImmediate(Rt);
            }
        }
    }

    internal static class Paths
    {
        /// <summary>Thư mục dự án Unity (cha của Assets).</summary>
        public static string ProjectRoot => Directory.GetCurrentDirectory();

        public static IEnumerable<string> Files(string relDir, string pattern) =>
            Directory.GetFiles(Path.Combine(ProjectRoot, relDir), pattern, SearchOption.AllDirectories);
    }
}
