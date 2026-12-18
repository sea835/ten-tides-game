using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.UI;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class OutfitLookTests
    {
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";
        private const string BlueSuitPath = "Assets/Materials/Soldier/Soldier_Suit_Blue.mat";
        private const string RedSuitPath = "Assets/Materials/Soldier/Soldier_Suit_Red.mat";
        private const int SuitMaterialIndex = 4;

        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                Object obj = _created[i];
                if (obj == null) continue;
                if (obj is GameObject go)
                {
                    SoldierAnimator[] anims = go.GetComponentsInChildren<SoldierAnimator>(true);
                    for (int j = 0; j < anims.Length; j++)
                    {
                        anims[j].ResetAnimatorState();
                    }
                }
                Object.DestroyImmediate(obj);
            }

            _created.Clear();
        }

        [Test]
        public void SuitKey_MapsDefaultAndUnknownToTeam_AndKnownOutfitsToOutfit()
        {
            Assert.AreEqual("blue", OutfitLook.SuitKey("blue", "woodland"));
            Assert.AreEqual("red", OutfitLook.SuitKey("red", ""));
            Assert.AreEqual("red", OutfitLook.SuitKey("red", null));
            Assert.AreEqual("snow", OutfitLook.SuitKey("blue", "snow"));
            Assert.AreEqual("ghillie", OutfitLook.SuitKey("red", "ghillie"));
            Assert.AreEqual("blue", OutfitLook.SuitKey("blue", "bogus"));
            Assert.AreEqual("desert", OutfitLook.SuitKey(null, "desert"));

            Assert.IsNull(OutfitLook.SuitMaterial("blue"));
            Assert.IsNull(OutfitLook.SuitMaterial("red"));
        }

        [Test]
        public void BuyCatalogOutfits_ExceptWoodland_MatchesBakedOutfits()
        {
            int nonDefaultCount = 0;
            foreach (KeyValuePair<string, string> entry in BattleShopData.Outfits)
            {
                if (entry.Key == "woodland") continue;
                nonDefaultCount++;
                CollectionAssert.Contains(OutfitLook.BakedOutfits, entry.Key);
            }

            Assert.AreEqual(nonDefaultCount, OutfitLook.BakedOutfits.Length);
        }

        [Test]
        public void BakedResources_ExistWithBaseMap()
        {
            foreach (string outfit in OutfitLook.BakedOutfits)
            {
                Material suit = Resources.Load<Material>("Soldier_Suit_" + outfit);
                Assert.IsNotNull(suit, "Missing baked suit material: Soldier_Suit_" + outfit);
                Assert.IsNotNull(suit.GetTexture("_BaseMap"), "Missing _BaseMap on Soldier_Suit_" + outfit);
            }

            var sleeveKeys = new List<string> { "blue", "red" };
            sleeveKeys.AddRange(OutfitLook.BakedOutfits);
            foreach (string key in sleeveKeys)
            {
                Material sleeve = Resources.Load<Material>("Soldier_Sleeve_" + key);
                Assert.IsNotNull(sleeve, "Missing baked sleeve material: Soldier_Sleeve_" + key);
                Assert.IsNotNull(sleeve.GetTexture("_BaseMap"), "Missing _BaseMap on Soldier_Sleeve_" + key);
            }
        }

        [Test]
        public void RemotePlayers_AppliesOutfitSuit_AndRestoresTeamSuitOnWoodland()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            Assert.IsNotNull(prefab, SoldierPrefabPath);
            var blueSuit = AssetDatabase.LoadAssetAtPath<Material>(BlueSuitPath);
            var redSuit = AssetDatabase.LoadAssetAtPath<Material>(RedSuitPath);
            Assert.IsNotNull(blueSuit, BlueSuitPath);
            Assert.IsNotNull(redSuit, RedSuitPath);

            Material snowSuit = OutfitLook.SuitMaterial("snow");
            Assert.IsNotNull(snowSuit, "Soldier_Suit_snow must exist in Resources");

            var netGo = new GameObject("RemotePlayers");
            _created.Add(netGo);
            var rp = netGo.AddComponent<RemotePlayers>();
            rp.SetTestContext(prefab, null, "local-1");
            rp.SetTestSuitMaterials(blueSuit, redSuit);

            var state = new IslandState();
            var player = new PlayerState
            {
                alive = true,
                hp = 100,
                maxHp = 100,
                team = "red",
                kit = new KitState { outfit = "snow" },
            };
            state.players["remote-1"] = player;

            rp.TestNotifyPlayerAdded("remote-1", player);
            Assert.AreEqual(1, rp.RemoteCount);

            SkinnedMeshRenderer smr = rp.transform.GetChild(0).GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.IsNotNull(smr);
            Assert.AreSame(snowSuit, smr.sharedMaterials[SuitMaterialIndex]);

            player.kit.outfit = "woodland";
            rp.TestStep(state, 1f / 60f, 1.0);
            Assert.AreSame(redSuit, smr.sharedMaterials[SuitMaterialIndex]);
        }

        [Test]
        public void WeaponViewModel_ApplySleeve_SwapsOnlySleeveMaterial()
        {
            var baseMat = AssetDatabase.LoadAssetAtPath<Material>(BlueSuitPath);
            Assert.IsNotNull(baseMat, BlueSuitPath);

            var armsRoot = new GameObject("SoldierArms");
            _created.Add(armsRoot);

            var sleeveGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sleeveGo.name = "Sleeve";
            sleeveGo.transform.SetParent(armsRoot.transform, false);
            Object.DestroyImmediate(sleeveGo.GetComponent<Collider>());
            var sleeveMat = new Material(baseMat) { name = "Human.male_casualsuit05" };
            _created.Add(sleeveMat);
            var sleeveRend = sleeveGo.GetComponent<Renderer>();
            sleeveRend.sharedMaterial = sleeveMat;

            var glovesGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            glovesGo.name = "Gloves";
            glovesGo.transform.SetParent(armsRoot.transform, false);
            Object.DestroyImmediate(glovesGo.GetComponent<Collider>());
            var glovesMat = new Material(baseMat) { name = "Human.toigo_gloves_short" };
            _created.Add(glovesMat);
            var glovesRend = glovesGo.GetComponent<Renderer>();
            glovesRend.sharedMaterial = glovesMat;

            var replacement = new Material(baseMat) { name = "Soldier_Sleeve_snow" };
            _created.Add(replacement);

            int swapped = WeaponViewModel.ApplySleeve(armsRoot, replacement);

            Assert.AreEqual(1, swapped);
            Assert.AreSame(replacement, sleeveRend.sharedMaterial);
            Assert.AreSame(glovesMat, glovesRend.sharedMaterial);
        }
    }
}
