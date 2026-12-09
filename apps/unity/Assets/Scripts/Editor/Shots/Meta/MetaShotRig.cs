// Dàn chụp ảnh UI Toolkit trong Edit mode: một UIDocument ghi vào RenderTexture 1920 × 1080, vẽ panel bằng tay rồi ghi PNG.
// Dùng chung cho MetaShots (và công cụ chụp Gunsmith). Chạy qua unity_exec.sh, không cần Play mode.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    public sealed class MetaShotRig : IDisposable
    {
        public const int Width = 1920;
        public const int Height = 1080;
        private const string PanelSettingsAsset = "Assets/UI/Hud/BattleHudPanelSettings.asset";

        private static readonly Type Runtime = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");

        private readonly GameObject _go;
        private readonly PanelSettings _ps;
        private readonly RenderTexture _rt;
        private readonly UIDocument _doc;

        public MetaShotRig()
        {
            PanelSettings baseSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsAsset);
            _ps = baseSettings != null ? Object.Instantiate(baseSettings) : ScriptableObject.CreateInstance<PanelSettings>();
            _rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "MetaShotsRT" };
            _rt.Create();
            _ps.targetTexture = _rt;
            _ps.clearColor = true;
            _ps.colorClearValue = new Color(0.07f, 0.075f, 0.063f, 1f);
            _ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _ps.referenceResolution = new Vector2Int(Width, Height);
            _go = new GameObject("MetaShotsDoc") { hideFlags = HideFlags.HideAndDontSave };
            _doc = _go.AddComponent<UIDocument>();
            _doc.panelSettings = _ps;
        }

        public VisualElement Root => _doc.rootVisualElement;

        public VisualElement Load(string uxmlPath)
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxmlPath);
            if (uxml == null) throw new FileNotFoundException(uxmlPath);
            _doc.visualTreeAsset = uxml;
            Pump();
            return _doc.rootVisualElement;
        }

        private static void Call(string method)
        {
            MethodInfo m = Runtime?.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            m?.Invoke(null, null);
        }

        private static void Invoke(string method, params object[] args)
        {
            foreach (MethodInfo m in Runtime.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (m.Name != method || m.GetParameters().Length != args.Length) continue;
                try { m.Invoke(null, args); }
                catch (Exception e) { Debug.Log("[MetaShots] " + method + " lỗi: " + (e.InnerException ?? e).Message); }
                return;
            }
        }

        /// <summary>Chạy vài vòng cập nhật (kiểu, bố cục) rồi vẽ panel ra RenderTexture.</summary>
        public void Pump(int rounds = 4)
        {
            IPanel panel = _doc.rootVisualElement != null ? _doc.rootVisualElement.panel : null;
            for (int i = 0; i < rounds; i++)
            {
                Call("UpdatePanels");
                Call("EnableRenderingAndInputCallbacks");
                if (panel != null)
                {
                    Invoke("RepaintPanel", panel);
                    Invoke("RenderPanel", panel, true);
                }

                Call("RenderOffscreenPanels");
            }
        }

        /// <summary>Vẽ rồi ghi PNG; ghi vào log số điểm ảnh sáng (để biết có vẽ được không).</summary>
        public void Snap(string path, List<string> log)
        {
            Pump();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = _rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Color32[] px = tex.GetPixels32();
            int lit = 0;
            for (int i = 0; i < px.Length; i += 7) if (px[i].r > 40 || px[i].g > 40 || px[i].b > 40) lit++;
            log.Add(Path.GetFileName(path) + " lit=" + lit);
            Object.DestroyImmediate(tex);
        }

        public void Dispose()
        {
            if (_go != null) Object.DestroyImmediate(_go);
            if (_rt != null)
            {
                _rt.Release();
                Object.DestroyImmediate(_rt);
            }

            if (_ps != null) Object.DestroyImmediate(_ps);
        }
    }
}
