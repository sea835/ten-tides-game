using System.Collections.Generic;
using TenTides.Audio;
using TenTides.Core.Audio;
using TenTides.Core.Combat;
using TenTides.Core.Fire;
using TenTides.Core.Protocol;
using TenTides.Core.Weapons;
using TenTides.Map;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Âm thanh súng phía WeaponController (NEXT-PLAN B-AUD-3/7/9, A3/A6): phát súng nhiều lớp của mình và người khác, đạn bay
    /// ngang tai theo vận tốc thật (siêu thanh có tiếng nứt, cận âm / giảm thanh chỉ rít), nạp đạn theo pha khớp hoạt ảnh, bolt /
    /// bơm sau phát, tiếng người gần đang nạp đạn; gắn bản đồ âm (khối nhà, cây, địa hình) cho AudioEngine dò môi trường chỗ bắn.
    /// Gọi từ WeaponController.cs qua vài dòng hook (TickWeaponAudio, StartReloadAudio, PlayLocalShotAudio, PlayRemoteShotAudio,
    /// TryPlayRemoteFlyby).
    /// </summary>
    public sealed partial class WeaponController
    {
        /// <summary>Dò người khác đang nạp đạn mỗi chừng này giây.</summary>
        private const double RemoteReloadPollSeconds = 0.1;

        private readonly Dictionary<string, bool> _remoteReloading = new Dictionary<string, bool>(64);
        private readonly List<string> _remoteReloadGone = new List<string>(8);
        private readonly Approach _flybyApproach = new Approach();
        private double _reloadAudioUntil;
        private double _nextRemoteReloadPoll;
        private LoadedMap _acousticMapFor;
        private BoxIndex _acousticBoxesFor;
        private bool _acousticBound;
        private bool _damageLookupSet;

        /// <summary>Hook đầu Update: gắn bản đồ âm, huỷ tiếng nạp khi lần nạp bị ngắt, dò người gần đang nạp.</summary>
        private void TickWeaponAudio(double nowMs)
        {
            FollowLocalReload(nowMs);
            if (!Application.isPlaying) return;
            AudioEngine engine = AudioEngine.Instance;
            if (engine == null) return;

            if (!_damageLookupSet && _tables != null)
            {
                _damageLookupSet = true;
                engine.SetGunDamageLookup(id => id != null && _tables.Catalog.Weapons.TryGetValue(id, out WeaponDef d) ? d.Damage : double.NaN);
            }

            BindGunAcoustics(engine);

            // Lần nạp bị bỏ (đổi súng, băng bó, bắn ngắt nạp từng viên): mốc ReloadUntil đổi thì bỏ tiếng còn lại.
            if (_reloadAudioUntil > 0 && _fireState.Gun.ReloadUntil != _reloadAudioUntil)
            {
                engine.CancelGunFoley(AudioEngine.LocalFoleyOwner);
                _reloadAudioUntil = 0;
            }

            double nowSec = nowMs / 1000.0;
            if (nowSec >= _nextRemoteReloadPoll)
            {
                _nextRemoteReloadPoll = nowSec + RemoteReloadPollSeconds;
                PollRemoteReloads(engine);
            }
        }

        private readonly DualMagTurns _dualMag = new DualMagTurns();
        private readonly GunFoleyEvent[] _reloadBuf = new GunFoleyEvent[GunSoundFoley.MaxEvents];
        private bool _serverReloading;
        private double _reloadStartMs;

        /// <summary>Ghi lượt băng kép; server báo nạp xong sớm hơn hẳn máy đoán thì dừng hoạt ảnh theo server.</summary>
        private void FollowLocalReload(double nowMs)
        {
            FireGun g = _fireState.Gun;
            _dualMag.Sync(g);
            bool server = netClient != null && netClient.IsConnected && netClient.TryGetMyServerPlayer(out PlayerState me) && me?.kit != null && me.kit.reloading;
            // Nửa đầu lần nạp bỏ qua: cờ tắt của lần nạp trước còn đang trên đường về.
            if (_serverReloading && !server && g.ReloadUntil - nowMs > 300 && nowMs - _reloadStartMs > g.ReloadDur * 400)
            {
                g.ReloadUntil = 0;
                g.DualPending = "";
                g.DualFlip = ""; // server vừa nạp nhanh: lượt kế là nạp thường
                _dualMag.Sync(g);
            }

            _serverReloading = server;
        }

        /// <summary>Hook trong TryDoReload: chốt thời lượng thật rồi lên lịch tiếng theo cùng bảng mốc với hoạt ảnh.</summary>
        private void StartReloadAudio(WeaponDef def, AttachmentStats eff)
        {
            if (def == null) return;
            FireGun g = _fireState.Gun;
            _reloadStartMs = _rlNowMs;
            if (eff != null) _dualMag.Begin(g, eff.Reload, _rlNowMs);
            if (!Application.isPlaying) return;
            AudioEngine engine = AudioEngine.Instance;
            if (engine == null) return;
            bool flip = !string.IsNullOrEmpty(g.DualPending) && g.DualFlip == g.DualPending;
            if (GunActTimeline.UsesMagazine(def.Id, def.Class, def.Shell))
            {
                engine.CancelGunFoley(AudioEngine.LocalFoleyOwner);
                ScheduleMagReload(engine, AudioEngine.LocalFoleyOwner, def, g.ReloadDur, g.Mag <= 0, flip, null);
            }
            else
            {
                engine.ScheduleGunReload(AudioEngine.LocalFoleyOwner, def.Class, g.ReloadDur, g.Shells, flip, def.Reload, def.Shell, null);
            }

            _reloadAudioUntil = g.ReloadUntil;
        }

        private void ScheduleMagReload(AudioEngine engine, int owner, WeaponDef def, double seconds, bool empty, bool flip, Vector3? pos)
        {
            ReloadMarks marks = GunActTimeline.Reload(def.Class, empty, flip);
            int n = GunActTimeline.Sounds(in marks, seconds, _reloadBuf);
            for (int i = 0; i < n; i++)
            {
                engine.ScheduleGunFoley(owner, (float)_reloadBuf[i].T, _reloadBuf[i].Kind, (float)_reloadBuf[i].Gain, pos);
            }
        }

        /// <summary>Hook thay PlayGunshot của mình: tiếng nổ nhiều lớp không trễ, rồi bolt / bơm sau phát.</summary>
        private void PlayLocalShotAudio(WeaponDef def, AttachmentStats eff)
        {
            if (!Application.isPlaying || def == null) return;
            AudioEngine engine = AudioEngine.Instance;
            if (engine == null) return;
            engine.PlayGunshotLayered(def.Id, null, true, eff != null && eff.Suppressed, def.Class, def.Damage);
            if (BoltCycle.Applies(def)) ScheduleBoltAudio(engine, AudioEngine.LocalShotFoleyOwner, def, null); // 4 nhịp khớp tay (WeaponController.Bolt.cs)
            else engine.ScheduleGunAfterShot(AudioEngine.LocalShotFoleyOwner, def.Class, def.Pump, null);
        }

        /// <summary>Hook thay PlayGunshot của người khác: tiếng nổ nhiều lớp tại đầu nòng, bolt / bơm nếu ở gần.</summary>
        private void PlayRemoteShotAudio(ShotMessage m, WeaponDef wd, Vector3 origin)
        {
            if (!Application.isPlaying || m == null) return;
            AudioEngine engine = AudioEngine.Instance;
            if (engine == null) return;
            bool suppressed = m.s != 0;
            string cls = wd != null ? wd.Class : null;
            engine.PlayGunshotLayered(m.w, origin, false, suppressed, cls, wd != null ? wd.Damage : double.NaN);
            if (BoltCycle.Applies(wd)) ScheduleBoltAudio(engine, OwnerOf(m.id), wd, origin);
            else if (wd != null) engine.ScheduleGunAfterShot(OwnerOf(m.id), wd.Class, wd.Pump, origin);
        }

        /// <summary>
        /// Hook thay TryComputeWhiz/PlayBulletWhiz: đạn bay ngang tai theo flybyTiming (TS: battle/Effects.tsx dòng 915–927) với vận
        /// tốc của súng và lực cản (Core GunSoundFlyby). Trả true nếu đã có tiếng (chỉ một tiếng mỗi phát).
        /// </summary>
        private bool TryPlayRemoteFlyby(Vector3 origin, Vector3 end, Vector3 listenerPos, float velocity, bool suppressed)
        {
            // Toạ độ Unity dùng thẳng: các phép đo khoảng cách không đổi khi lật trục x.
            Approach a = Acoustics.ClosestApproach(origin.x, origin.y, origin.z, end.x, end.y, end.z, listenerPos.x, listenerPos.y, listenerPos.z, _flybyApproach);
            // Đạn găm vào chính mình đã có tiếng trúng đạn.
            if (Vector3.Distance(end, listenerPos) < 0.9f) return false;
            var plan = new FlybyPlan();
            GunSoundFlyby.Timing(a.T, a.Miss, a.T < a.Len - 0.5, Vector3.Distance(origin, listenerPos), velocity, suppressed, true, ref plan);
            if (plan.Zone == FlybyZone.None) return false;
            if (!Application.isPlaying) return true;
            var closest = new Vector3((float)a.X, (float)a.Y, (float)a.Z);
            AudioEngine.Instance?.PlayBulletFlyby(closest, (float)a.Miss, (float)plan.CrackDelay, (float)plan.SpeedAt, plan.Supersonic);
            // Còn sống: ngoại tuyến luôn coi là sống, trực tuyến theo state máy chủ (TS: Effects.tsx dòng 917–938, `if (!alive) continue`).
            bool alive = netClient == null || !netClient.IsConnected || (netClient.TryGetMyServerPlayer(out PlayerState me) && me != null && me.alive);
            if (alive) TenTides.UI.SuppressionBus.NotifyWhiz((float)a.Miss, (float)plan.CrackDelay); // B-GUN-7: HUD áp chế chỉ khi còn sống
            if (alive) FeelWhizShake(plan.Zone, (float)a.Miss, (float)plan.CrackDelay); // B-GUN-7: rung màn hình khi đạn sượt (WeaponController.WhizShake.cs)
            if (alive && plan.Zone == FlybyZone.Snap) AudioEngine.Instance?.NotifySuppressed((float)a.Miss, (float)plan.CrackDelay); // B-GUN-7: chỉ sượt và còn sống (TS: Effects.tsx dòng 929–937)
            return true;
        }

        private static int OwnerOf(string playerId)
        {
            return string.IsNullOrEmpty(playerId) ? 16 : 16 + (playerId.GetHashCode() & 0x3fffffff);
        }

        /// <summary>Người khác bắt đầu nạp (kit.reloading lên true) trong tầm nghe: phát các pha nạp tại chỗ người đó.</summary>
        private void PollRemoteReloads(AudioEngine engine)
        {
            var players = netClient != null && netClient.IsConnected ? netClient.Room?.State?.players : null;
            if (players == null || _tables == null)
            {
                if (_remoteReloading.Count > 0) _remoteReloading.Clear();
                return;
            }

            string myId = netClient.MyPlayerId;
            Vector3 lp = engine.ListenerPosition;
            foreach (KeyValuePair<string, PlayerState> kv in players)
            {
                PlayerState p = kv.Value;
                if (p == null || kv.Key == myId) continue;
                KitState k = p.kit;
                bool reloading = k != null && k.reloading && p.alive && string.IsNullOrEmpty(p.vehicle);
                _remoteReloading.TryGetValue(kv.Key, out bool was);
                if (reloading == was) continue;
                _remoteReloading[kv.Key] = reloading;
                int owner = OwnerOf(kv.Key);
                if (!reloading)
                {
                    engine.CancelGunFoley(owner);
                    continue;
                }

                var pos = new Vector3(-(float)p.x, (float)p.y + (p.crouching ? 0.9f : 1.3f), (float)p.z);
                if ((pos - lp).sqrMagnitude > AudioEngine.RemoteFoleyHearing * AudioEngine.RemoteFoleyHearing) continue;
                string slot = k.active ?? "";
                string wId = IsGunSlot(slot) ? GetSlotWeapon(k, slot) : "";
                if (string.IsNullOrEmpty(wId) || !_tables.Catalog.Weapons.TryGetValue(wId, out WeaponDef def)) continue;
                int shells = def.Shell > 0 ? Mathf.Max(1, def.Mag - GetSlotMag(k, slot)) : 0;
                double seconds = def.Shell > 0 ? def.Reload + shells * def.Shell : def.Reload;
                if (GunActTimeline.UsesMagazine(def.Id, def.Class, def.Shell))
                {
                    engine.CancelGunFoley(owner);
                    ScheduleMagReload(engine, owner, def, seconds, GetSlotMag(k, slot) <= 0, false, pos);
                }
                else
                {
                    engine.ScheduleGunReload(owner, def.Class, seconds, shells, false, def.Reload, def.Shell, pos);
                }
            }

            // Người rời phòng: bỏ trạng thái.
            if (_remoteReloading.Count > players.Count)
            {
                _remoteReloadGone.Clear();
                foreach (string id in _remoteReloading.Keys)
                {
                    if (!players.ContainsKey(id)) _remoteReloadGone.Add(id);
                }
                for (int i = 0; i < _remoteReloadGone.Count; i++) _remoteReloading.Remove(_remoteReloadGone[i]);
            }
        }

        /// <summary>Gắn bản đồ âm cho AudioEngine khi đổi map: khối nhà (BoxIndex của UnityShotWorld), độ cao địa hình, cây.</summary>
        private void BindGunAcoustics(AudioEngine engine)
        {
            LoadedMap map = roomMapLoader != null ? roomMapLoader.CurrentMap : null;
            BoxIndex boxes = _shotWorld != null ? _shotWorld.Boxes : null;
            if (_acousticBound && map == _acousticMapFor && boxes == _acousticBoxesFor) return;
            _acousticBound = true;
            _acousticMapFor = map;
            _acousticBoxesFor = boxes;
            if (map == null || map.Terrain == null)
            {
                engine.SetGunAcousticMap(null);
                return;
            }

            Terrain terrain = map.Terrain;
            float baseY = terrain.transform.position.y;
            System.Func<double, double, double> heightAt = (x, z) => terrain != null ? terrain.SampleHeight(new Vector3(-(float)x, 0f, (float)z)) + baseY : 0.0;
            TreePlacement[] trees = map.Placements != null ? map.Placements.trees : null;
            int n = trees != null ? trees.Length : 0;
            var tx = new double[n];
            var tz = new double[n];
            for (int i = 0; i < n; i++)
            {
                tx[i] = trees[i].x;
                tz[i] = trees[i].z;
            }
            AcousticMap acoustic = boxes != null
                ? AcousticMap.FromBoxes(boxes, heightAt, tx, tz)
                : new AcousticMap { HeightAt = heightAt, Raycast = (o, d, max) => double.PositiveInfinity, TreeX = tx, TreeZ = tz };
            engine.SetGunAcousticMap(acoustic);
        }
    }
}
