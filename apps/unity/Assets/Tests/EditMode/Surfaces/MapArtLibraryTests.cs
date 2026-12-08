using System.IO;
using NUnit.Framework;
using TenTides.Map;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.Surfaces
{
    /// <summary>Bản build không có AssetDatabase: mọi vật liệu bề mặt và prefab đồ vật phải đi qua MapArtLibrary gắn trên RoomMapLoader.</summary>
    public class MapArtLibraryTests
    {
        private const string LibraryPath = "Assets/Settings/MapArtLibrary.asset";

        [Test]
        public void LibraryCoversEverySurfaceMaterialAndPropPrefab()
        {
            var lib = AssetDatabase.LoadAssetAtPath<MapArtLibrary>(LibraryPath);
            Assert.IsNotNull(lib);
            var surfaces = lib.SurfaceMap();
            var props = lib.PropMap();
            foreach (string g in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials/Surfaces" }))
                Assert.IsTrue(surfaces.ContainsKey(Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g))), AssetDatabase.GUIDToAssetPath(g));
            foreach (string g in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Props" }))
                Assert.IsTrue(props.ContainsKey(Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g))), AssetDatabase.GUIDToAssetPath(g));
        }

        [Test]
        public void BattleSceneRoomMapLoaderReferencesLibrary()
        {
            string scene = File.ReadAllText("Assets/Scenes/P2_Battle.unity");
            string guid = AssetDatabase.AssetPathToGUID(LibraryPath);
            Assert.That(scene, Does.Contain($"artLibrary: {{fileID: 11400000, guid: {guid}"));
        }

        [Test]
        public void Place_UsesLibraryPrefab_ForNameAssetDatabaseCannotFind()
        {
            var crate = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Props/crate.prefab");
            var parent = new GameObject("TestBoxesRoot");
            var loaded = new LoadedMap();
            try
            {
                var boxes = new[] { new BoxPlacement { w = 0.55f, h = 0.5f, d = 1.2f, mat = "wood", prop = "only_in_library", solid = true } };
                Assert.IsFalse(BoxProps.Place(parent.transform, boxes, loaded)[0]);
                var library = new System.Collections.Generic.Dictionary<string, GameObject> { { "only_in_library", crate } };
                Assert.IsTrue(BoxProps.Place(parent.transform, boxes, loaded, library)[0]);
            }
            finally
            {
                Object.DestroyImmediate(parent);
                loaded.Dispose();
            }
        }
    }
}
