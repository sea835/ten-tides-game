// Port bước chuyển động của mình từ apps/client/src/game/LocalPlayer.tsx (hàm useFrame, dòng ghi trong chú thích).
// Phần thuần: trạng thái, phím, tốc độ, quán tính, chạy, trượt, lao người, nhảy thỏ, trọng lực, bơi, vượt vật cản,
// nghiêng người, và gói move gửi server. Ngoài phạm vi (do Unity lo): camera, âm thanh, HUD, leo cây, tàu chiến,
// xe tăng, súng và hiệu ứng. Vật lý (địa hình, quét khối trụ, tia) đi qua IMovementWorld.
using System;
using TenTides.Core.Combat;
using static TenTides.Core.Movement.LocalKinematics;
using static TenTides.Core.Movement.MoveProtocol;

namespace TenTides.Core.Movement
{
    /// <summary>Vật lý bên ngoài do Unity cung cấp (Rapier trong web): địa hình, quét khối trụ chân, tia.</summary>
    public interface IMovementWorld
    {
        /// <summary>Độ cao địa hình tại (x, z) (world.heightAt).</summary>
        double GroundHeight(double x, double z);

        /// <summary>Quét khối trụ chân đi theo `desired` (computeColliderMovement + computedMovement/computedGrounded).</summary>
        CollisionResult SweepCapsule(V3 desired);

        /// <summary>Bật/tắt bám đất khi đi (enableSnapToGround/disableSnapToGround, :580-581).</summary>
        void SetSnapToGround(bool enabled);

        /// <summary>
        /// Tia từ `origin` theo `dir` (đơn vị), dài tối đa `len`: khoảng cách tới vật cản đầu tiên, hoặc -1 nếu không
        /// trúng. Không tính khối trụ của chính mình (castRay với `col`).
        /// </summary>
        double RayDistance(V3 origin, V3 dir, double len);
    }

    public readonly struct CollisionResult
    {
        public readonly V3 Delta;
        public readonly bool Grounded;
        public CollisionResult(V3 delta, bool grounded) { Delta = delta; Grounded = grounded; }
    }

    /// <summary>Trượt (:244): hướng và tốc độ còn lại.</summary>
    public sealed class Slide
    {
        public double Dir;
        public double Speed;
    }

    /// <summary>Lao người nằm sấp (:247).</summary>
    public sealed class Dive
    {
        public double Dir;
        public double Speed;
        public bool Landed;
        public double Brake;
        public double T;
    }

    /// <summary>Đường cong vượt vật cản Bézier bậc 2 (:288): A là chỗ đứng, C là chỗ đáp.</summary>
    public sealed class VaultCurve
    {
        public double T;
        public V3 A, B, C;
    }

    /// <summary>Trạng thái chuyển động của mình giữa các khung (các trường của `sim.current`). Vị trí là tâm thân.</summary>
    public sealed class KinematicState
    {
        /// <summary>Tâm thân (translation của rigid body). y = chân + FEET_OFFSET.</summary>
        public V3 Pos;
        /// <summary>Điểm xuất phát khi lọt khỏi địa hình (me.x, me.y, me.z, :930).</summary>
        public V3 Spawn;
        /// <summary>Hướng mặt (rotY gửi server).</summary>
        public double Facing;
        public double Vx, Vy, Vz;
        public bool Grounded;
        public bool Sitting, Swimming, Crouching, Prone;
        /// <summary>Dáng nằm sấp của khung trước (stance.prone, dùng ở điều kiện nhảy :813).</summary>
        public bool StanceProne;
        public double Clock, Wobble;
        /// <summary>Thể lực (sức bền), mặc định 100 (:226).</summary>
        public double Energy = 100;
        public bool Exhausted;
        public double SendTimer;
        public double JumpPressAt = -1, JumpAt = -1, LandAt = -1;
        public bool SpaceHeld, AirJump, HopReady, CrouchPressed, PronePressed, DiveHold;
        public double Coyote, Hop;
        public int Jumps;
        public double SlideReadyAt;
        public double Lean, LeanRoom = 1;
        /// <summary>Thời điểm (ms) và độ dài lần đổi tư thế nằm (stance.swapAt/swapDur).</summary>
        public double SwapAt = double.NegativeInfinity, SwapDur;
        /// <summary>Đà bị đánh bật lùi (knock.vx/vz), giảm dần (:936-939).</summary>
        public double KnockVx, KnockVz;
        public Slide Slide;
        public Dive Dive;
        public VaultCurve Vault;
        /// <summary>Giây đã đi/bơi tới mà không nhúc nhích (bị vách, mố cầu, bờ đứng chặn); dùng để tự vượt lên bờ khi đang bơi.</summary>
        public double BlockedT;
    }

    /// <summary>Đầu vào một khung: phím đang giữ, sự kiện bấm và số liệu của mình (kho/đồ/tư thế) do Unity đưa vào.</summary>
    public struct MoveInput
    {
        /// <summary>Thời gian khung (s), sẽ được chặn ở 0,05 như TS (:455).</summary>
        public double RawDt;
        /// <summary>performance.now() (ms).</summary>
        public double NowMs;
        /// <summary>W/S (+1 tiến, −1 lùi) và D/A (+1 phải, −1 trái) đang giữ (:524-525).</summary>
        public int Forward, Strafe;
        /// <summary>Shift trái/phải đang giữ (:588).</summary>
        public bool Shift;
        /// <summary>Space đang giữ (:521-522).</summary>
        public bool Space;
        /// <summary>C hoặc Ctrl đang giữ, để lặn khi bơi (:780).</summary>
        public bool DiveKey;
        /// <summary>Q / E đang giữ, để nghiêng người (:954).</summary>
        public bool LeanLeft, LeanRight;
        /// <summary>Sự kiện bấm trong khung: C (:338-341, bỏ qua khi bơi) và Z (:344-346, chỉ battle).</summary>
        public bool CKeyDown, ZKeyDown;
        /// <summary>Tạm dừng, đang sự kiện, choáng hoặc gục (frozen, :517).</summary>
        public bool Frozen;
        /// <summary>Battle và đã gục (:510).</summary>
        public bool Dead;
        public bool Battle;
        /// <summary>Mức chóng mặt (:518).</summary>
        public double Dizzy;
        /// <summary>Bị trói ở trại (:729).</summary>
        public bool Tied;
        public double CampX, CampZ;
        /// <summary>Đang ngắm và đang giữ cò (stance.aiming, stance.holdFire).</summary>
        public bool Aiming, HoldFire;
        /// <summary>Hệ số tốc độ của súng đang cầm (gun?.speed ?? 1, :614).</summary>
        public double GunSpeed;
        /// <summary>Đang có adrenaline (gear.boost > 0, :622).</summary>
        public bool GearBoost;
        /// <summary>Đang mặc giáp Juggernaut (gear.jugg, :624).</summary>
        public bool GearJugg;
        /// <summary>Quá tải (sheet.overweight, :625, :784).</summary>
        public bool Overweight;
        /// <summary>Sức mạnh (strength, ?? 3, :597).</summary>
        public double Strength;
        /// <summary>Thể lực tối đa trong ngày (sheet.stamina ?? 100, :605).</summary>
        public double Stamina;
        /// <summary>Hơi thở (sheet.breath ?? 100, :584).</summary>
        public double Breath;
        /// <summary>Mực nước (tide.level, :573).</summary>
        public double WaterLevel;
        /// <summary>Độ lầy của mặt đất dưới chân, 0 (đất cứng, mặc định) đến 1 (bùn); cát ~0,45. Chỉ làm chậm, server không mô phỏng.</summary>
        public double GroundDrag;
        /// <summary>Hướng nhìn mục tiêu (look.yaw, :631).</summary>
        public double LookYaw;
        /// <summary>Hướng camera đã đuổi theo (view.yaw, :860).</summary>
        public double ViewYaw;
        /// <summary>Đang ở góc nhìn thứ nhất (getCameraView() === "first").</summary>
        public bool FirstPersonCam;
        /// <summary>Hướng và thời điểm ngắm/đánh gần nhất (localAim.yaw / localAim.at, :976-977).</summary>
        public double AimYaw, AimAtMs;
        /// <summary>PlayerState.wounds của mình (0 = lành).</summary>
        public int Wounds;
        /// <summary>Đang kéo đồng đội: chậm một nửa, không chạy, không nhảy (server siết cùng hệ số).</summary>
        public bool Dragging;
    }

    /// <summary>Gói move gửi server (MoveMessage). Các trường battle chỉ gửi khi Battle = true (:1243).</summary>
    public struct MoveMessage
    {
        public double X, Y, Z, RotY;
        public bool Moving, Sitting, Swimming;
        public bool Crouching, Prone, Aiming;
        public double Lean;
        public int Gait;
    }

    public struct StepResult
    {
        /// <summary>Tâm thân sau bước, tương đương rb.setNextKinematicTranslation (:948).</summary>
        public V3 Next;
        /// <summary>Đến lúc gửi gói move (15 Hz, :1238-1241).</summary>
        public bool Send;
        public MoveMessage Msg;
    }

    public static class MovementStep
    {
        // Trèo từ nước lên bờ/bục: cao tối đa so với mặt nước, và đợi bị chặn bao lâu thì tự trèo (không phải hằng số web).
        private const double MANTLE_MAX = 1.4;
        private const double MANTLE_MIN = 0.1;
        private const double MANTLE_FRONT_Y = 0.2;
        private const double MANTLE_BLOCK_TIME = 0.25;

        /// <summary>Hệ số tốc độ khi lội: `submerge` là chân chìm dưới mặt nước bao nhiêu mét (gối ~0,5 m, thắt lưng ~0,95 m).</summary>
        public static double WadeFactor(double submerge)
        {
            if (submerge <= 0.3) return 1;
            if (submerge <= 0.5) return 1 - 0.15 * (submerge - 0.3) / 0.2;
            if (submerge <= 0.95) return 0.85 - 0.2 * (submerge - 0.5) / 0.45;
            return 0.65;
        }

        /// <summary>
        /// Hệ số tốc độ theo độ lầy `drag` (0..1): bùn (1) chạy −18 %, đi −12 %; cát (0,45) ≈ −8 % và −5 %.
        /// drag 0 → 1. Nơi gọi tự bỏ qua khi bơi hay nằm bò.
        /// </summary>
        public static double SurfaceFactor(double drag, bool running)
        {
            if (!(drag > 0)) return 1;
            return 1 - (running ? 0.18 : 0.12) * Math.Min(drag, 1);
        }

        public static StepResult Step(KinematicState s, MoveInput i, IMovementWorld world)
        {
            double dt = Math.Min(i.RawDt, 0.05);                          // :455
            double now = i.NowMs;
            bool battle = i.Battle;
            bool frozen = i.Frozen;
            bool dead = i.Dead;

            // Sự kiện bấm (keydown trong TS, :336-347) áp dụng trước khi chạy khung.
            if (i.CKeyDown && !s.Swimming) s.CrouchPressed = true;        // :338-341
            if (i.ZKeyDown && battle) s.PronePressed = true;              // :344-346

            if (dead)                                                     // :511-516
            {
                s.Crouching = false;
                s.CrouchPressed = false;
                s.Slide = null;
                s.Vault = null;
                s.KnockVx = 0;
                s.KnockVz = 0;
            }
            s.Clock += dt;                                                // :519
            if (i.Space && !s.SpaceHeld && !frozen) s.JumpPressAt = s.Clock; // :521
            s.SpaceHeld = i.Space;                                        // :522

            int forward = i.Forward;                                      // :524-525
            int strafe = i.Strafe;
            double inputScale = frozen ? 0 : 1;                           // :526
            bool moveKey = forward != 0 || strafe != 0;
            bool canSprint = WoundState.CanSprint(i.Wounds) && !i.Dragging;
            bool canJump = WoundState.CanJump(i.Wounds) && !i.Dragging;
            bool canClimb = WoundState.CanClimb(i.Wounds) && !i.Dragging;
            bool shift = i.Shift && canSprint;

            // Bấm đi, nhảy hay Shift khi đang ngồi thì đứng dậy (:528). Ngồi xổm trong battle giữ đến khi bấm Space (:529).
            if (s.Sitting && !frozen && (moveKey || i.Space)) s.Sitting = false;
            if (s.Crouching && (i.Space || !battle)) s.Crouching = false;

            // Nằm sấp: đổi tư thế mất một lúc (:532-541). Phần hạ súng (shooterGun.readyAt) do Unity lo.
            void SetProne(bool on)
            {
                if (s.Prone == on) return;
                s.Prone = on;
                if (on) s.Crouching = false;
                s.SwapAt = now;
                s.SwapDur = PRONE_TIME;
            }

            // Đang chạy nước rút bấm Z thì lao người (:543).
            double hvx = Math.Sqrt(s.Vx * s.Vx + s.Vz * s.Vz);
            bool diveReady = !s.Prone && shift && !i.Aiming && !i.HoldFire && !s.Crouching && hvx > BATTLE_WALK + 0.5;
            if (s.PronePressed)                                           // :544-560
            {
                s.PronePressed = false;
                if (battle && !frozen && !s.Swimming && s.Slide == null && s.Vault == null && s.Dive == null && s.Grounded)
                {
                    if (diveReady)
                    {
                        SetProne(true);
                        s.SwapDur = DIVE_TIME;                            // :551 (hạ súng suốt cú lao)
                        s.Dive = new Dive
                        {
                            Dir = Math.Atan2(s.Vx, s.Vz),
                            Speed = Math.Min(TOP_SPEED, hvx * DIVE_BOOST),
                            Landed = false,
                            Brake = 0,
                            T = 0,
                        };                                                // :553
                        s.Vy = DIVE_LIFT;                                 // :554
                        s.Coyote = 0;                                     // :555
                        s.AirJump = false;                                // :556
                        s.DiveHold = true;                                // :557
                    }
                    else SetProne(!s.Prone);                              // :558
                }
            }
            if (s.Prone && (!battle || s.Swimming || dead)) s.Prone = false; // :561
            if (!s.Prone) s.Dive = null;                                  // :562
            if (s.DiveHold && !shift) s.DiveHold = false;                 // :563
            if (s.Prone && s.Dive == null && !frozen && i.Space)          // :564-567
            {
                SetProne(false);
                s.JumpPressAt = -1;
            }

            // Bơi (:569-583). Hải chiến (boong tàu) do Unity lo, nên không có mức nước của tàu.
            double feetNow = s.Pos.Y - FEET_OFFSET;                       // :570
            double waterDepth = i.WaterLevel - world.GroundHeight(s.Pos.X, s.Pos.Z); // :573
            bool wasSwimming = s.Swimming;
            if (!s.Swimming && waterDepth > SWIM_ENTER_DEPTH && feetNow < i.WaterLevel - 0.5) s.Swimming = true; // :576
            else if (s.Swimming && (waterDepth < SWIM_EXIT_DEPTH || (s.Grounded && feetNow > i.WaterLevel - 0.45))) s.Swimming = false; // :577 (+ đứng trên sàn cầu/bục nổi trên vực sâu thì thôi bơi, không thì kẹt ở trạng thái bơi trên cạn)
            if (s.Swimming != wasSwimming)                                // :578-583
            {
                world.SetSnapToGround(!s.Swimming);
                s.Sitting = false;
            }
            double breath = i.Breath;                                     // :584

            // Sức bền (:588-605).
            if (battle && shift && s.Crouching && moveKey) s.Crouching = false;                       // :590
            if (battle && shift && s.Prone && s.Dive == null && !s.DiveHold && moveKey) SetProne(false); // :591
            bool wantsRun = shift && moveKey && !frozen && !s.Prone && !(battle && (i.Aiming || i.HoldFire || s.Crouching)); // :592
            bool running = wantsRun && (battle || (!s.Exhausted && s.Energy > 0));                    // :593
            bool runAndGun = battle && shift && i.HoldFire && !i.Aiming && moveKey && !frozen && !s.Prone && !s.Crouching; // :596
            if (running && !battle)                                       // :598-604
            {
                s.Energy = Math.Max(0, s.Energy - (SPRINT_DRAIN_BASE - SPRINT_DRAIN_PER_STRENGTH * i.Strength) * dt);
                if (s.Energy == 0) s.Exhausted = true;
            }
            else
            {
                s.Energy += SPRINT_REGEN * (s.Sitting ? SIT_REGEN_BONUS : 1) * (s.Swimming ? 0.5 : 1) * dt;
                if (s.Exhausted && s.Energy >= SPRINT_RECOVER_AT) s.Exhausted = false;
            }
            s.Energy = Math.Min(s.Energy, i.Stamina);                     // :605

            // Tốc độ mục tiêu (:608-625).
            bool proneMoving = now - s.SwapAt < PRONE_TIME * 1000 && s.SwapDur == PRONE_TIME; // :610
            double landSpeed;                                             // :611-617
            if (battle)
            {
                if (s.Prone)
                    landSpeed = PRONE_SPEED * (i.Aiming ? 0.6 : 1) * (proneMoving ? 0.2 : 1);
                else
                    landSpeed = (running ? BATTLE_RUN : runAndGun ? BATTLE_RUN_GUN : s.Crouching ? BATTLE_CROUCH : BATTLE_WALK)
                        * i.GunSpeed * (i.Aiming ? 0.68 : 1);
            }
            else landSpeed = running ? MAX_RUN_SPEED : WALK_SPEED;
            // Lội nước: ngập gối ~85 %, ngập thắt lưng ~65 % (không có ở web; nước nông không còn chạy như trên cạn).
            if (!s.Swimming) landSpeed *= WadeFactor(i.WaterLevel - feetNow);
            // Bùn/cát lầy: chậm hơn, tăng tốc ì hơn, nhảy thấp hơn. Không áp khi bơi hay nằm bò (đứng trên hộp/nhà thì nơi gọi đưa drag 0).
            double drag = s.Swimming || s.Prone ? 0 : Math.Max(0, Math.Min(1, i.GroundDrag));
            landSpeed *= SurfaceFactor(drag, running || runAndGun);
            double baseSpeed = s.Swimming ? (running ? SWIM_SPRINT_SPEED : SWIM_SPEED) : landSpeed; // :618
            if (s.Swimming || !canJump) s.Hop = 0;                        // :619
            if (battle) s.Hop = Math.Min(s.Hop, 0.3);                     // :620
            double adrenaline = battle && !s.Swimming && i.GearBoost ? ADRENALINE_SPEED : 1; // :622
            double heavy = battle && i.GearJugg ? JUGGERNAUT_SPEED : 1;   // :624
            double speed = Math.Min(TOP_SPEED, baseSpeed * (1 + s.Hop)) * adrenaline * heavy * (i.Overweight ? OVERWEIGHT_SPEED : 1); // :625
            speed *= WoundState.WoundSpeed(i.Wounds) * (i.Dragging ? WoundState.DragSpeed : 1); // server nhân cùng hệ số

            // Hướng đi theo hướng camera; chóng mặt thì hướng bị lắc (:629-650).
            s.Wobble += dt;                                               // :629
            double reel = i.Dizzy > 0 ? Math.Sin(s.Wobble * 2.3) * 0.9 + Math.Sin(s.Wobble * 5.1) * 0.35 : 0; // :630
            double heading = i.LookYaw + reel;                            // :631
            double mx = -Math.Sin(heading) * forward + Math.Cos(heading) * strafe; // :632
            double mz = -Math.Cos(heading) * forward - Math.Sin(heading) * strafe; // :633
            mx *= inputScale;                                             // :634
            mz *= inputScale;                                             // :635
            double len = Math.Sqrt(mx * mx + mz * mz);                    // :636
            bool moving = len > 0;                                        // :637
            // Vận tốc thật đuổi theo vận tốc muốn có (:638-646).
            double wantX = moving ? (mx / len) * speed : 0;               // :640
            double wantZ = moving ? (mz / len) * speed : 0;               // :641
            bool inAir = !s.Grounded && !s.Swimming;                      // :642
            double rate = s.Swimming ? 3.5
                : inAir ? (moving ? AIR_CONTROL : 0)
                : moving ? (battle ? GROUND_ACCEL : STORY_ACCEL)
                : battle ? GROUND_BRAKE : STORY_BRAKE;                    // :643
            if (moving && !inAir) rate *= 1 - 0.2 * drag;                 // bùn: tăng tốc chậm hơn (×0,8)
            double follow = 1 - Math.Exp(-dt * rate);                     // :644
            s.Vx += (wantX - s.Vx) * follow;                              // :645
            s.Vz += (wantZ - s.Vz) * follow;                              // :646
            if (frozen && !inAir) { s.Vx = 0; s.Vz = 0; }                 // :647
            mx = s.Vx * dt;                                               // :648
            mz = s.Vz * dt;                                               // :649
            if (moving) s.Facing = Math.Atan2(wantX, wantZ);              // :650

            // Trượt (:652-680) và nhấn C lần nữa để bật dậy (:659-666).
            void EndSlide()
            {
                s.Slide = null;
                s.SlideReadyAt = s.Clock + SLIDE_COOLDOWN;
            }
            if (s.CrouchPressed)                                          // :657
            {
                s.CrouchPressed = false;
                if (s.Slide != null && battle && !frozen)
                {
                    double keep = Math.Min(s.Slide.Speed, TOP_SPEED);     // :662
                    s.Vx = Math.Sin(s.Slide.Dir) * keep;                  // :663
                    s.Vz = Math.Cos(s.Slide.Dir) * keep;                  // :664
                    EndSlide();                                           // :665
                    s.Crouching = false;                                  // :666
                }
                else if (running && moving && s.Grounded && s.Slide == null && !s.Swimming && s.Clock >= s.SlideReadyAt) // :667
                {
                    double cur = Math.Max(speed, Math.Sqrt(s.Vx * s.Vx + s.Vz * s.Vz)); // :668
                    s.Slide = new Slide
                    {
                        Dir = Math.Atan2(wantX, wantZ),
                        Speed = Math.Min(TOP_SPEED, cur * (battle ? BATTLE_SLIDE_BOOST : SLIDE_BOOST)),
                    };                                                    // :669
                    s.Energy = Math.Max(0, s.Energy - SLIDE_COST);        // :671
                    s.Sitting = false;                                    // :672
                }
                else if (s.Slide == null && !s.Swimming)                  // :673
                {
                    if (battle && s.Prone)                                // :674-676
                    {
                        SetProne(false);
                        s.Crouching = true;
                    }
                    else if (battle) s.Crouching = !s.Crouching;          // :677
                    else s.Sitting = !s.Sitting;                          // :678
                }
            }
            if (s.Slide != null && (frozen || s.Swimming || !canSprint)) s.Slide = null; // :681

            if (s.Dive != null)                                           // :682-706 (lao người)
            {
                Dive dv = s.Dive;
                if (moving)
                {
                    double target = Math.Atan2(wantX, wantZ);
                    double turn = Math.Atan2(Math.Sin(target - dv.Dir), Math.Cos(target - dv.Dir)); // :686
                    dv.Dir += Math.Max(-SLIDE_TURN * 0.5 * dt, Math.Min(SLIDE_TURN * 0.5 * dt, turn)); // :687
                }
                dv.T += dt;                                               // :689
                if (!dv.Landed && dv.T > 0.6)                             // :691-695
                {
                    dv.Landed = true;
                    dv.Speed = Math.Min(dv.Speed, DIVE_SLIDE_SPEED);
                    dv.Brake = (dv.Speed * dv.Speed) / (2 * DIVE_SLIDE);
                }
                if (dv.Landed) dv.Speed = Math.Max(0, dv.Speed - dv.Brake * dt); // :696
                s.Vx = Math.Sin(dv.Dir) * dv.Speed;                       // :697
                s.Vz = Math.Cos(dv.Dir) * dv.Speed;                       // :698
                mx = s.Vx * dt;                                           // :699
                mz = s.Vz * dt;                                           // :700
                s.Facing = dv.Dir;                                        // :701
                if (dv.Landed && dv.Speed < 0.3)                          // :702-705
                {
                    s.Dive = null;
                    s.Vx = 0;
                    s.Vz = 0;
                }
            }
            if (s.Slide != null)                                          // :707-725 (trượt)
            {
                Slide sl = s.Slide;
                if (moving)
                {
                    double target = Math.Atan2(mx, mz);
                    double turn = Math.Atan2(Math.Sin(target - sl.Dir), Math.Cos(target - sl.Dir)); // :711
                    sl.Dir += Math.Max(-SLIDE_TURN * dt, Math.Min(SLIDE_TURN * dt, turn));          // :712
                }
                sl.Speed -= (battle ? BATTLE_SLIDE_FRICTION : SLIDE_FRICTION) * dt;             // :714
                s.Vx = Math.Sin(sl.Dir) * sl.Speed;                       // :715
                s.Vz = Math.Cos(sl.Dir) * sl.Speed;                       // :716
                mx = s.Vx * dt;                                           // :717
                mz = s.Vz * dt;                                           // :718
                s.Facing = sl.Dir;                                        // :719
                if (sl.Speed < (battle ? BATTLE_SLIDE_END : SLIDE_END_SPEED)) // :720-724
                {
                    EndSlide();
                    if (battle) s.Crouching = true;
                }
            }
            bool sliding = s.Slide != null;                               // :726

            // Bị trói thì không ra khỏi trại (:729-736).
            double px = s.Pos.X;
            double pz = s.Pos.Z;
            double CampDist(double x, double z) => Math.Sqrt((x - i.CampX) * (x - i.CampX) + (z - i.CampZ) * (z - i.CampZ));
            bool leavingCamp = i.Tied && CampDist(px + mx, pz + mz) > CAMP_RADIUS - 0.5 && CampDist(px + mx, pz + mz) > CampDist(px, pz); // :731
            if (leavingCamp)
            {
                mx = 0;
                mz = 0;
                s.Vx = 0;
                s.Vz = 0;
            }

            // Vị trí kế tiếp (:754-935; nhánh leo cây bỏ qua).
            V3 next;
            {
                if (s.Swimming)                                           // :777-796
                {
                    double surface = i.WaterLevel - SWIM_FLOAT;           // :779
                    bool diving = !frozen && breath > 0 && i.DiveKey;     // :780
                    bool ascending = !frozen && i.Space;                  // :781
                    bool heavy2 = i.Overweight;                           // :784
                    bool sinking = !diving && (s.Exhausted || heavy2);    // :785
                    double target;                                        // :786-791
                    if (diving) target = -DIVE_SPEED;
                    else if (breath == 0) target = ascending ? SINK_ASCEND : 0.5;
                    else if (sinking) target = ascending ? SINK_ASCEND : -SINK_SPEED;
                    else if (ascending) target = ASCEND_SPEED;
                    else target = feetNow < surface - 0.05 ? 1.6 : (surface - feetNow) * 4;
                    if (heavy2 && ascending) s.Energy = Math.Max(0, s.Energy - HEAVY_PADDLE_DRAIN * dt); // :792
                    s.Vy += (target - s.Vy) * Math.Min(1, dt * 6);        // :794
                    // Không nhô khỏi mặt nước khi đang bơi (:796).
                    if (feetNow + s.Vy * dt > surface + 0.05 && s.Vy > 0) s.Vy = Math.Max(0, (surface + 0.05 - feetNow) / dt);
                    // Bờ đứng, bục, mố cầu cao hơn mặt nước thì bơi tới đâu cũng không lên được (Vy bị chặn ở mặt nước, quét
                    // trụ chỉ trượt dọc vách): bị chặn một lúc hoặc bấm Space thì chống tay trèo lên như vượt vật cản.
                    bool heave = i.Space && s.JumpPressAt == s.Clock;
                    if (canClimb && !frozen && moveKey && s.Vault == null && (heave || s.BlockedT > MANTLE_BLOCK_TIME))
                    {
                        VaultCurve m = TryVault(world, s.Pos, i.WaterLevel, i.LookYaw, MANTLE_FRONT_Y, MANTLE_MIN, MANTLE_MAX, allowThick: true);
                        if (m != null)
                        {
                            s.Vault = m;
                            s.Vx *= 0.4;
                            s.Vz *= 0.4;
                            s.BlockedT = 0;
                        }
                    }
                }
                else
                {
                    // Vượt vật cản: chống tay thay vì nhảy (:798-810).
                    if (canJump && canClimb && battle && s.Grounded && !frozen && s.Vault == null && s.Slide == null && i.Space && s.JumpPressAt == s.Clock)
                    {
                        VaultCurve v = TryVault(world, s.Pos, feetNow, i.LookYaw);
                        if (v != null)
                        {
                            s.Vault = v;
                            s.Vx *= 0.4;                                  // :803
                            s.Vz *= 0.4;                                  // :804
                            s.Crouching = false;                          // :805
                            s.SwapAt = now;                               // :806
                            s.SwapDur = VAULT_TIME + 0.15;                // :807
                        }
                    }
                    if (s.Vault != null) { /* đang vượt: không nhảy (:812) */ }
                    else if (canJump && (s.Grounded || s.Coyote > 0) && !frozen && i.Space && !s.StanceProne && now - s.SwapAt > 150) // :813
                    {
                        // Nhảy thỏ: bấm lại đúng lúc vừa đáp đất thì được thêm đà (:815-820).
                        bool timed = s.HopReady && s.Clock - s.LandAt <= BHOP_WINDOW && s.JumpPressAt >= s.LandAt - BHOP_BUFFER; // :815
                        if (s.Slide != null)                              // :816-818
                        {
                            s.Hop = Math.Max(0, Math.Min(BHOP_MAX, s.Slide.Speed / Math.Max(1, baseSpeed) - 1));
                            EndSlide();
                        }
                        else if (timed && moving && s.Grounded) s.Hop = Math.Min(BHOP_MAX, s.Hop + BHOP_GAIN); // :819
                        else s.Hop = 0;                                   // :820
                        s.Vy = (battle ? BATTLE_JUMP : JUMP_SPEED) * (1 - 0.1 * drag); // :821 (+ bùn nhảy thấp ~10 %)
                        s.Jumps++;                                        // :822
                        s.AirJump = true;                                 // :823
                        s.JumpAt = s.Clock;                               // :824
                        s.HopReady = false;                               // :825
                        s.Coyote = 0;                                     // :828 (Space giữ không được nhảy liên tục trên không)
                    }
                    s.Vy -= (battle ? (s.Vy > 0 ? BATTLE_GRAVITY_UP : BATTLE_GRAVITY_DOWN) : GRAVITY) * dt; // :830
                    if (s.Vy < -MAX_FALL) s.Vy = -MAX_FALL;               // :833
                }

                // Vượt vật cản: đường Bézier bậc 2 (:837-857).
                bool hasVaultNext = false;
                V3 vaultNext = default;
                if (s.Vault != null)
                {
                    VaultCurve vt = s.Vault;
                    vt.T = Math.Min(1, vt.T + dt / VAULT_TIME);           // :841
                    double u = vt.T;
                    double w0 = (1 - u) * (1 - u);
                    double w1 = 2 * u * (1 - u);
                    double w2 = u * u;
                    double ex = w0 * vt.A.X + w1 * vt.B.X + w2 * vt.C.X;  // :846
                    double ey = w0 * vt.A.Y + w1 * vt.B.Y + w2 * vt.C.Y;  // :847
                    double ez = w0 * vt.A.Z + w1 * vt.B.Z + w2 * vt.C.Z;  // :848
                    if (u >= 1)                                           // :849-855
                    {
                        s.Vault = null;
                        s.Vy = 0;
                        s.Grounded = false;
                        s.Vx = Math.Sin(s.Facing) * 2.5;
                        s.Vz = Math.Cos(s.Facing) * 2.5;
                    }
                    hasVaultNext = true;
                    vaultNext = new V3(ex, ey, ez);
                }

                // Nằm sấp: sát tường thì lùi ra (:859-868).
                if (s.Prone)
                {
                    double fx = -Math.Sin(i.ViewYaw);
                    double fz = -Math.Cos(i.ViewYaw);
                    double ahead = world.RayDistance(new V3(s.Pos.X, feetNow + 0.3, s.Pos.Z), new V3(fx, 0, fz), 1.05); // :862
                    if (ahead >= 0)
                    {
                        double push = (1.05 - ahead) * Math.Min(1, dt * 10); // :864
                        mx -= fx * push;                                  // :865
                        mz -= fz * push;                                  // :866
                    }
                }
                mx += s.KnockVx * dt;                                     // :870
                mz += s.KnockVz * dt;                                     // :871

                // Quét khối trụ (:878-879). Khi vượt thì không quét.
                V3 desired = hasVaultNext ? new V3(0, 0, 0) : new V3(mx, s.Vy * dt, mz);
                CollisionResult col = world.SweepCapsule(desired);
                V3 delta = col.Delta;
                bool wasGrounded = s.Grounded;                            // :881
                double fallSpeed = -s.Vy;                                 // :882
                s.Grounded = col.Grounded;                                // :883

                // Bị chặn khi đang bơi/lội nước (bờ đứng, cọc, mố cầu): cộng dồn để tự trèo lên bờ.
                bool inWater = s.Swimming || feetNow < i.WaterLevel - 0.3;
                if (inWater && moveKey && !frozen && !hasVaultNext)
                {
                    double gotH = Math.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
                    if (gotH < 0.35 * speed * dt) s.BlockedT += dt;
                    else s.BlockedT = Math.Max(0, s.BlockedT - dt * 2);
                }
                else s.BlockedT = 0;
                // Đâm vào tường thì mất đà theo hướng đó (:885-888).
                if (dt > 0)
                {
                    if (Math.Abs(delta.X) < Math.Abs(s.Vx * dt) * 0.5) s.Vx = delta.X / dt;
                    if (Math.Abs(delta.Z) < Math.Abs(s.Vz * dt) * 0.5) s.Vz = delta.Z / dt;
                }
                // Đáp đất mạnh: chậm lại (battle) (:890-898). Nhún camera và tiếng chân không ported.
                if (!wasGrounded && s.Grounded && fallSpeed > LAND_SOFT && !s.Swimming)
                {
                    double hard = Math.Min(1, (fallSpeed - LAND_SOFT) / 9); // :891
                    if (battle)
                    {
                        double keep = 1 - 0.45 * hard;                    // :895
                        s.Vx *= keep;
                        s.Vz *= keep;
                    }
                }
                // Lao người chạm đất: khuỷu tay trượt (:902-910).
                if (s.Dive != null && !s.Dive.Landed && s.Grounded && !wasGrounded)
                {
                    Dive dv = s.Dive;
                    dv.Landed = true;
                    dv.Speed = Math.Min(dv.Speed, DIVE_SLIDE_SPEED);
                    dv.Brake = (dv.Speed * dv.Speed) / (2 * DIVE_SLIDE);
                }
                if (s.Grounded && s.Vy < 0) s.Vy = 0;                     // :911
                s.Coyote = s.Grounded ? COYOTE_TIME : Math.Max(0, s.Coyote - dt); // :913
                if (s.AirJump && s.Grounded && s.Clock - s.JumpAt > 0.1)  // :914-918
                {
                    s.AirJump = false;
                    s.LandAt = s.Clock;
                    s.HopReady = true;
                }
                // Đáp đất mà không nhảy tiếp kịp thì đà mất dần (:920).
                if (s.Hop > 0 && s.Grounded && !s.AirJump && (!moving || s.Clock - s.LandAt > BHOP_WINDOW))
                    s.Hop = Math.Max(0, s.Hop - BHOP_DECAY * dt);
                // Trượt qua mép dốc thì rơi, giữ đà trượt (:922-925).
                if (s.Slide != null && !s.Grounded && s.Vy < -2)
                {
                    s.Hop = Math.Max(s.Hop, Math.Min(BHOP_MAX, s.Slide.Speed / Math.Max(1, baseSpeed) - 1));
                    EndSlide();
                }

                next = hasVaultNext ? vaultNext : new V3(s.Pos.X + delta.X, s.Pos.Y + delta.Y, s.Pos.Z + delta.Z); // :927
                if (next.Y < world.GroundHeight(next.X, next.Z) - 5)     // :928-934
                {
                    // Giữ nguyên như TS: Spawn là chân (me.y), không phải tâm thân nên lệch FEET_OFFSET.
                    next = s.Spawn;
                    s.Vy = 0;
                }
            }

            // Đà bị đánh bật lùi giảm dần (:936-939).
            double fade = Math.Exp(-dt * 6);
            s.KnockVx *= fade;
            s.KnockVz *= fade;
            if (Math.Abs(s.KnockVx) + Math.Abs(s.KnockVz) < 0.05) { s.KnockVx = 0; s.KnockVz = 0; }

            // Nghiêng người (:953-972): chỉ battle, không bơi, không nằm, không trượt, không đang chạy.
            bool leanOk = battle && !dead && !frozen && !s.Swimming && !s.Prone && !s.Sitting && !sliding && s.Vault == null && !(running && moving);
            double leanWant = leanOk ? (i.LeanRight ? 1 : 0) - (i.LeanLeft ? 1 : 0) : 0;
            s.Lean += (leanWant - s.Lean) * Math.Min(1, dt * 9);          // :955
            if (Math.Abs(s.Lean) < 0.002 && leanWant == 0) s.Lean = 0;    // :956
            double leanRoom = 1;                                          // :957
            if (s.Lean != 0)
            {
                double sign = Math.Sign(s.Lean);
                var origin = new V3(next.X, next.Y - FEET_OFFSET + (s.Crouching ? EYE_HEIGHT_CROUCH : EYE_HEIGHT), next.Z); // :960
                var dir = new V3(Math.Cos(i.ViewYaw) * sign, 0, -Math.Sin(i.ViewYaw) * sign); // :961
                double reach = LEAN_SIDE + LEAN_CLEARANCE;                // :962
                double hit = world.RayDistance(origin, dir, reach);       // :963
                if (hit >= 0) leanRoom = Math.Max(0, (hit - LEAN_CLEARANCE) / LEAN_SIDE); // :964
            }
            // Co lại ngay khi vướng, nới ra từ từ (:967).
            s.LeanRoom = leanRoom < s.LeanRoom ? leanRoom : s.LeanRoom + (leanRoom - s.LeanRoom) * Math.Min(1, dt * 6);
            double leanAbs = Math.Min(Math.Abs(s.Lean), s.LeanRoom);      // :969
            double leanNow = Math.Sign(s.Lean) * leanAbs * leanAbs * (3 - 2 * leanAbs); // :970

            // Quay mặt theo đòn đánh/ném hay góc nhìn thứ nhất (:976-977).
            if (i.FirstPersonCam || (battle && i.Aiming) || leanNow != 0 || now - i.AimAtMs < AIM_FACE_MS * (battle ? 2 : 1))
                s.Facing = (i.FirstPersonCam || battle ? i.ViewYaw : i.AimYaw) + Math.PI;

            // Trạng thái đi đứng cho gói gửi (:1034, :1133).
            double hSpeed = Math.Sqrt(s.Vx * s.Vx + s.Vz * s.Vz);         // :1034
            bool movingFlag = battle ? hSpeed > 0.35 || sliding : moving || sliding; // :1133
            bool airborne = !s.Grounded && !s.Swimming && s.Vault == null; // :1153

            // Gói move, 15 Hz (:1238-1261). Bỏ khử trùng lặp (key) của TS: gửi lại gói giống nhau chỉ tốn băng thông.
            s.SendTimer += dt;                                            // :1238
            bool send = false;
            if (s.SendTimer >= SEND_INTERVAL)                             // :1239-1241 (trừ, không đặt 0)
            {
                s.SendTimer -= SEND_INTERVAL;
                send = true;
            }
            var msg = new MoveMessage
            {
                X = next.X,
                Y = next.Y - FEET_OFFSET,                                 // :1242 (feetY)
                Z = next.Z,
                RotY = s.Facing,
                Moving = movingFlag,
                Sitting = s.Sitting,
                Swimming = s.Swimming,
            };
            if (battle)                                                   // :1243-1250
            {
                msg.Crouching = s.Crouching;
                msg.Prone = s.Prone;
                msg.Aiming = i.Aiming;
                msg.Lean = JsMath.Round(leanNow * 8) / 8;
                msg.Gait = (s.Dive != null ? GAIT_DIVE : sliding ? GAIT_SLIDE : 0) | (airborne ? GAIT_AIR : 0);
            }

            // Cuối khung: nhớ tư thế cho khung sau, và vị trí đã đặt (:1158, :948; Rapier cập nhật ở khung sau).
            s.StanceProne = s.Prone;                                      // :1158
            s.Pos = next;
            return new StepResult { Next = next, Send = send, Msg = msg };
        }

        /// <summary>Thử vượt vật cản phía trước (:382-428). Trả về đường cong hoặc null.</summary>
        private static VaultCurve TryVault(IMovementWorld world, V3 pos, double feet, double lookYaw,
            double frontY = 0.55, double minH = VAULT_MIN, double maxH = VAULT_MAX, bool allowThick = false)
        {
            double fx = -Math.Sin(lookYaw);
            double fz = -Math.Cos(lookYaw);
            // Vật cản ngay trước mặt ở tầm gối.
            double front = world.RayDistance(new V3(pos.X, feet + frontY, pos.Z), new V3(fx, 0, fz), 1.1); // :389
            if (front < 0) return null;
            double d = front;
            // Mặt trên của vật cản: dò từ trên xuống ngay sau mép gần (:393-397).
            double px = pos.X + fx * (d + 0.12);
            double pz = pos.Z + fz * (d + 0.12);
            double topHit = world.RayDistance(new V3(px, feet + maxH + 0.3, pz), new V3(0, -1, 0), maxH + 0.3); // :395
            if (topHit < 0) return null;
            double top = feet + maxH + 0.3 - topHit;                      // :397
            double h = top - feet;                                        // :398
            if (h < minH || h > maxH) return null;                        // :399
            // Phía trên mặt vật cản phải trống (ô cửa sổ) (:401).
            if (world.RayDistance(new V3(pos.X, top + 0.35, pos.Z), new V3(fx, 0, fz), d + 1.2) >= 0) return null;
            // Bề dày vật cản: đi tới khi mặt trên hết (tối đa 1,2 m) (:403-410).
            double far = 0.3;
            for (; far <= 1.2; far += 0.15)
            {
                double qx = pos.X + fx * (d + far);
                double qz = pos.Z + fz * (d + far);
                double under = world.RayDistance(new V3(qx, top + 0.25, qz), new V3(0, -1, 0), 0.4); // :407
                if (under < 0) break;
            }
            if (far > 1.2)                                                // :410
            {
                if (!allowThick) return null;
                far = 0.3;                                                // bờ/bục dày: đáp ngay sau mép
            }
            double land = d + far + 0.45;                                 // :411
            double lx = pos.X + fx * land;
            double lz = pos.Z + fz * land;
            if (world.RayDistance(new V3(lx, top + 0.3, lz), new V3(0, 1, 0), 1.4) >= 0) return null; // :414
            double lift = top + FEET_OFFSET + 0.08;                       // :415
            return new VaultCurve
            {
                T = 0,
                A = pos,
                B = new V3(pos.X + fx * (d + far * 0.5), lift + 0.35, pos.Z + fz * (d + far * 0.5)), // :421-423
                C = new V3(lx, lift, lz),
            };
        }
    }
}
