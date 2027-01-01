using TenTides.Map;
using TenTides.Net;
using TenTides.Weapons;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Những thứ lính và súng chỉ tạo ở lần gặp đầu (lưới trang bị theo vai/phe/biến thể, vật liệu nướng của từng khẩu, UV hộp cho lưới
    /// súng thiếu UV) được tạo sẵn dưới màn tải, thay vì rơi vào lúc bot vừa xuất hiện hay lần đầu thấy khẩu đó.
    /// </summary>
    public static class SoldierPrewarm
    {
        private static bool s_done;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
            s_done = false;
            RoomMapLoader.Prewarming -= Run;
            RoomMapLoader.Prewarming += Run;
        }

        private static void Run()
        {
            if (s_done || !Application.isPlaying) return;
            var players = Object.FindFirstObjectByType<RemotePlayers>();
            var weapons = Object.FindFirstObjectByType<WeaponController>();
            WeaponDatabase db = weapons != null ? weapons.Database : null;
            if (players == null || db == null) return;
            var timer = System.Diagnostics.Stopwatch.StartNew();

            int guns = 0;
            foreach (PrefabAssetEntry e in db.gunPrefabs)
            {
                if (e.prefab == null) continue;
                Resources.Load<Material>("GunMats/gun_" + e.id);
                foreach (MeshFilter mf in e.prefab.GetComponentsInChildren<MeshFilter>(true)) GunMeshUvCache.GetOrBuildBoxUvMesh(mf.sharedMesh);
                guns++;
            }

            // Một lính tạm (dưới đất, huỷ ngay): dựng lưới trang bị cần rig đã gắn xương.
            GameObject go = players.SpawnPreview("PrewarmSoldier", new Vector3(0f, -1000f, 0f), Quaternion.identity, "blue", "", "m416");
            if (go == null) return;
            var rig = go.GetComponent<SoldierRig>();
            if (rig != null && rig.AllBonesValid)
            {
                foreach (SoldierRole role in (SoldierRole[])System.Enum.GetValues(typeof(SoldierRole)))
                    for (int variant = 0; variant < SoldierGearLayout.Variants; variant++)
                    {
                        SoldierGear.MeshFor(role, rig, false, variant);
                        SoldierGear.MeshFor(role, rig, true, variant);
                    }
                s_done = true;
            }
            Object.Destroy(go);
            Debug.Log($"[Prewarm] lính/súng: {guns} khẩu, lưới trang bị {(s_done ? "xong" : "thiếu rig")}, {timer.ElapsedMilliseconds} ms");
        }
    }
}
