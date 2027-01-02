using System;
using TenTides.AtmosphereView;
using TenTides.Core.Air;
using TenTides.Core.Naval;
using TenTides.Core.Vehicles;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.AirView
{
    /// <summary>
    /// <c>-tt-jet park|roll|fly|cockpit|dive</c>: cho máy bay tự bay trong bản build để chụp ảnh, không cần server có luật jet và
    /// không gửi gói jet nào. Đi cùng đường mã lái, camera và HUD như lúc chơi.
    /// </summary>
    public sealed partial class JetController
    {
        // Đường băng Mường Thanh (packages/content warDienBien.ts); map khác thì đỗ gần người chơi.
        private const double StripX = -120, StripZ1 = 100;
        private const float PreviewDelay = 4f;

        public string Preview { get; private set; } = "";
        private VehicleState _previewState;
        private JetView _previewOwn, _previewEnemy;
        private float _previewWait, _previewTime;
        private bool _previewDropped;

        public static string ParsePreview(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] != "-tt-jet") continue;
                string m = args[i + 1].ToLowerInvariant();
                if (m == "park" || m == "roll" || m == "fly" || m == "cockpit" || m == "dive") return m;
            }
            return "";
        }

        private void ReadPreviewFlag() => Preview = ParsePreview(Environment.GetCommandLineArgs());

        private void StepPreview(float dt, double now)
        {
            var loader = _world.MapLoader;
            if (loader == null || loader.CurrentMap == null || loader.IsLoading) return;
            _previewWait += dt;
            if (_previewWait < PreviewDelay) return;

            VehicleMap map = _world.CurrentVehicleMap;
            if (_previewOwn == null) StartPreview(loader.CurrentMap.MapId, map);
            _previewTime += dt;
            AtmosphereController.FlightView = true;
            if (_motor != null)
            {
                _motor.InVehicle = true;
                _motor.PreviewSeated = true; // server không biết đang ngồi (me.vehicle rỗng): ẩn tay súng và HUD bộ binh
            }

            float yawDeg = (float)(-PreviewYaw() * Mathf.Rad2Deg), pitchDeg = 0f;
            _cmd = new JetCommand { Lever = 0.35 };
            switch (Preview)
            {
                case "park":
                    _cmd.Lever = 0;
                    break;
                case "roll":
                    _cmd.Lever = JetFlight.LeverMax;
                    if (_body.Pose.Speed >= WarJetSpec.LiftSpeed) pitchDeg = -20f;
                    break;
                case "dive":
                    _cmd.Afterburner = true;
                    pitchDeg = 24f;
                    break;
                default:
                    // Lượn trái nhẹ, đốt tăng lực ngắt quãng để ảnh nào cũng có chuyển động.
                    if (Preview == "fly") yawDeg -= 20f; // khoang lái nhìn thẳng theo mũi
                    pitchDeg = -3f;
                    _cmd.Afterburner = _previewTime % 8f > 4f;
                    break;
            }
            if (_look != null) _look.SetAngles(yawDeg, pitchDeg, snap: true);
            _cmd.WantYaw = -yawDeg * Mathf.Deg2Rad;
            _cmd.WantPitch = -pitchDeg * Mathf.Deg2Rad;
            _cockpit = Preview == "cockpit";

            if (Preview != "park") Fly(map, dt);
            UnitPose p = _body.Pose;
            if (Preview == "dive" && !_previewDropped && _previewTime > 0.6f && JetFlight.BombImpact(map, in p, out Core.V3 hit))
            {
                _previewDropped = true;
                _world.DropBomb(new Core.V3(p.X, p.Y - 0.5, p.Z), hit, JetFlight.ReleaseSpeed(p.Speed) * Math.Sin(p.Pitch));
            }
            // Hết chỗ thì bay lại từ đầu.
            if (_crashed || (Preview == "roll" && _previewTime > 14f) || (Preview == "dive" && p.Y - HeliFlight.Ground(map, p.X, p.Z) < 45) || (_body.Airborne && _previewTime > (Preview == "roll" ? 20f : 5f)))
            {
                Restart(map);
                return;
            }

            _contacts.Clear();
            if (_previewEnemy != null) StepPreviewEnemy(map, dt);
            _target = JetFlight.PickTarget(map, in p, _contacts);
            _lock = _target.Length == 0 ? null : TenTides.Core.Air.MissileMath.AdvanceLock(_lock, _target, now);

            if (_previewOwn.IsCockpitActive != _cockpit) _previewOwn.SetCockpitActive(_cockpit);
            ApplyPose(_previewOwn, 2, 2, 1f, dt);
            SetCamera(map, dt);
        }

        private string _previewMapId = "";

        private void StartPreview(string mapId, VehicleMap map)
        {
            _previewMapId = mapId;
            _previewState = new VehicleState { kind = "jet", hp = (short)WarJetSpec.Hp, team = "blue", bombs = 2, rockets = 2, flares = 2 };
            _previewOwn = JetView.Build("blue", 900);
            if (Preview == "fly" || Preview == "cockpit") _previewEnemy = JetView.Build("red", 901);
            _vid = "preview";
            Restart(map);
        }

        private double PreviewYaw() => Preview == "park" || Preview == "roll" ? Math.PI : 0;

        private void Restart(VehicleMap map)
        {
            ResetFlight();
            _previewTime = 0f;
            _previewDropped = false;
            bool ground = Preview == "park" || Preview == "roll";
            double x = 0, z = -280, y = Preview == "dive" ? 210 : 100;
            if (ground)
            {
                var me = (PlayerState)null;
                bool strip = _previewMapId == "dienbien";
                if (!strip && _net != null) _net.TryGetMyServerPlayer(out me);
                (x, z, _) = WarJet.RunwayPark(strip ? StripX : me?.x ?? 0, strip ? StripZ1 : (me?.z ?? 0) + 30);
                y = HeliFlight.Ground(map, x, z);
            }
            double pitch = Preview == "dive" ? -0.4 : 0;
            _body = new JetBody { Airborne = !ground, Pose = new UnitPose(x, y, z, PreviewYaw(), pitch, 0, ground ? 0 : WarJetSpec.EntrySpeed) };
            _camRot = Quaternion.Euler(0f, (float)(-PreviewYaw() * Mathf.Rad2Deg), 0f);
        }

        private void StepPreviewEnemy(VehicleMap map, float dt)
        {
            UnitPose p = _body.Pose;
            double ahead = 190 + Math.Sin(_previewTime * 0.5) * 40;
            double yaw = p.Yaw + 0.08;
            double x = p.X + Math.Sin(yaw) * ahead, z = p.Z + Math.Cos(yaw) * ahead, y = p.Y + 12 + Math.Sin(p.Pitch) * ahead;
            JetFlight.ViewTransform(x, y, z, p.Yaw, -p.Pitch, -p.Roll, out Vector3 pos, out Quaternion rot);
            var jp = new JetPose { Position = pos, Rotation = rot, Speed = (float)p.Speed, Throttle = 0.7f, Bombs = 2, Missiles = 2, Health = 1f };
            _previewEnemy.Apply(in jp, dt);
            _contacts.Add(new JetContact { Id = "enemy", X = x, Y = y, Z = z, RotY = p.Yaw, Team = "red", Enemy = true, Jet = true, Airborne = true });
        }
    }
}
