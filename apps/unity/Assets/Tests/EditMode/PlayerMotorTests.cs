using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core;
using TenTides.Core.Movement;
using TenTides.Net;
using TenTides.Player;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class PlayerMotorTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }
            _created.Clear();
        }

        private GameObject CreateBox(string name, Vector3 center, Vector3 size)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = center;
            go.transform.localScale = size;
            _created.Add(go);
            return go;
        }

        private static MoveInput BaseInput(double nowMs, double dt = 1.0 / 60.0)
        {
            return new MoveInput
            {
                RawDt = dt,
                NowMs = nowMs,
                Battle = true,
                GunSpeed = 1.0,
                Strength = 3.0,
                Stamina = 100.0,
                Breath = 100.0,
                WaterLevel = -1000.0,
                LookYaw = Math.PI, // Unity +Z
                ViewYaw = Math.PI,
                FirstPersonCam = true,
                AimYaw = Math.PI,
                AimAtMs = -10000.0,
            };
        }

        [Test]
        public void WalkIntoWall_IsBlockedAndDoesNotPenetrate()
        {
            CreateBox("Ground", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            // Tường có mặt trước ở z = 4.5 (tâm z = 5.0, bề dày 1.0).
            CreateBox("Wall", new Vector3(0f, 1.5f, 5.0f), new Vector3(10f, 3f, 1f));
            Physics.SyncTransforms();

            using var world = new UnityMovementWorld();
            var state = new KinematicState
            {
                Pos = new V3(0.0, LocalKinematics.FEET_OFFSET + 0.02, 0.0),
                Spawn = new V3(0.0, LocalKinematics.FEET_OFFSET + 0.02, 0.0),
            };
            world.SetPosition(state.Pos);

            double now = 1000.0;
            for (int step = 0; step < 300; step++)
            {
                now += 1000.0 / 60.0;
                MoveInput input = BaseInput(now);
                input.Forward = 1;

                world.SetPosition(state.Pos);
                MovementStep.Step(state, input, world);
            }

            double frontFaceZ = 4.5;
            double maxAllowedCenterZ = frontFaceZ - LocalKinematics.CAPSULE_RADIUS;
            Assert.IsTrue(state.Grounded, "Player should remain grounded while walking into wall");
            Assert.LessOrEqual(state.Pos.Z, maxAllowedCenterZ + 0.005, "Player penetrated into wall");
            Assert.Greater(state.Pos.Z, maxAllowedCenterZ - 0.1, "Player stopped too far before wall");
            Assert.Less(Math.Abs(state.Vz), 0.5, "Forward velocity should drop on wall impact");
        }

        [Test]
        public void StandOnBox_AndJump_FallsBackOntoBoxAndGround()
        {
            CreateBox("Ground", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            // Hộp có mặt trên ở y = 1.0 (tâm y = 0.5, cao 1.0).
            CreateBox("Platform", new Vector3(0f, 0.5f, 0f), new Vector3(6f, 1f, 6f));
            Physics.SyncTransforms();

            using var world = new UnityMovementWorld();
            var state = new KinematicState
            {
                Pos = new V3(0.0, 1.05 + LocalKinematics.FEET_OFFSET, 0.0),
                Spawn = new V3(0.0, 1.05 + LocalKinematics.FEET_OFFSET, 0.0),
            };
            world.SetPosition(state.Pos);

            double now = 1000.0;
            for (int i = 0; i < 60; i++)
            {
                now += 1000.0 / 60.0;
                world.SetPosition(state.Pos);
                MovementStep.Step(state, BaseInput(now), world);
            }

            double feetOnBox = state.Pos.Y - LocalKinematics.FEET_OFFSET;
            Assert.IsTrue(state.Grounded, "Player should stand grounded on top of box");
            Assert.That(feetOnBox, Is.InRange(0.99, 1.05), $"Feet Y on box unexpected: {feetOnBox:F3}");

            // Nhảy từ trên hộp.
            double peakFeetY = feetOnBox;
            for (int i = 0; i < 180; i++)
            {
                now += 1000.0 / 60.0;
                MoveInput input = BaseInput(now);
                input.Space = i == 0;
                world.SetPosition(state.Pos);
                MovementStep.Step(state, input, world);
                peakFeetY = Math.Max(peakFeetY, state.Pos.Y - LocalKinematics.FEET_OFFSET);
            }

            double landedFeetY = state.Pos.Y - LocalKinematics.FEET_OFFSET;
            Assert.Greater(peakFeetY, 1.7, "Jump should lift player well above box");
            Assert.IsTrue(state.Grounded, "Player should land back on box");
            Assert.That(landedFeetY, Is.InRange(0.99, 1.05), $"Landed feet Y unexpected: {landedFeetY:F3}");

            // Bước ra khỏi hộp (ra phía +Z ngoài mép z = 3) và rơi xuống mặt đất y = 0.
            for (int i = 0; i < 240; i++)
            {
                now += 1000.0 / 60.0;
                MoveInput input = BaseInput(now);
                input.Forward = i < 90 ? 1 : 0;
                world.SetPosition(state.Pos);
                MovementStep.Step(state, input, world);
            }

            double groundFeetY = state.Pos.Y - LocalKinematics.FEET_OFFSET;
            Assert.IsTrue(state.Grounded, "Player should land on ground after walking off box");
            Assert.That(groundFeetY, Is.InRange(-0.01, 0.05), $"Ground feet Y unexpected: {groundFeetY:F3}");
        }

        [Test]
        public void CrouchAndProne_ProduceLowerEyeHeightAndStanceFlags()
        {
            CreateBox("Ground", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            Physics.SyncTransforms();

            using var world = new UnityMovementWorld();
            var state = new KinematicState
            {
                Pos = new V3(0.0, LocalKinematics.FEET_OFFSET + 0.02, 0.0),
                Spawn = new V3(0.0, LocalKinematics.FEET_OFFSET + 0.02, 0.0),
            };
            world.SetPosition(state.Pos);

            double now = 1000.0;
            StepResult standRes = default;
            for (int i = 0; i < 30; i++)
            {
                now += 1000.0 / 60.0;
                world.SetPosition(state.Pos);
                standRes = MovementStep.Step(state, BaseInput(now), world);
            }

            float standEye = (float)LocalKinematics.EYE_HEIGHT;
            Assert.IsFalse(standRes.Msg.Crouching);
            Assert.IsFalse(standRes.Msg.Prone);

            // Nhấn C để ngồi.
            StepResult crouchRes = default;
            for (int i = 0; i < 30; i++)
            {
                now += 1000.0 / 60.0;
                MoveInput input = BaseInput(now);
                input.CKeyDown = i == 0;
                world.SetPosition(state.Pos);
                crouchRes = MovementStep.Step(state, input, world);
            }

            float crouchEye = (float)LocalKinematics.EYE_HEIGHT_CROUCH;
            Assert.IsTrue(state.Crouching);
            Assert.IsTrue(crouchRes.Msg.Crouching);
            Assert.Less(crouchEye, standEye, "Crouch eye height must be lower than standing eye height");

            // Nhấn Z để nằm sấp.
            StepResult proneRes = default;
            for (int i = 0; i < 30; i++)
            {
                now += 1000.0 / 60.0;
                MoveInput input = BaseInput(now);
                input.ZKeyDown = i == 0;
                world.SetPosition(state.Pos);
                proneRes = MovementStep.Step(state, input, world);
            }

            Assert.IsTrue(state.Prone);
            Assert.IsFalse(state.Crouching);
            Assert.IsTrue(proneRes.Msg.Prone);
            Assert.Less(PlayerMotor.EyeHeightProne, crouchEye, "Prone eye height must be lower than crouch eye height");
        }

        [Test]
        public void SprintSlideDiveAndLean_SetExpectedGaitAndLeanValues()
        {
            CreateBox("Ground", new Vector3(0f, -0.5f, 0f), new Vector3(80f, 1f, 80f));
            // Tường bên phải người chơi (Unity +X = 0.55 => web x = -0.55) để kiểm tra giới hạn nghiêng người.
            CreateBox("RightWall", new Vector3(0.75f, 1.5f, 0f), new Vector3(0.4f, 3f, 20f));
            Physics.SyncTransforms();

            using var world = new UnityMovementWorld();
            var state = new KinematicState
            {
                Pos = new V3(0.0, LocalKinematics.FEET_OFFSET + 0.02, 0.0),
                Spawn = new V3(0.0, LocalKinematics.FEET_OFFSET + 0.02, 0.0),
            };
            world.SetPosition(state.Pos);

            double now = 1000.0;
            // Đứng tại chỗ nghiêng phải (E) sát tường.
            StepResult leanRes = default;
            for (int i = 0; i < 60; i++)
            {
                now += 1000.0 / 60.0;
                MoveInput input = BaseInput(now);
                input.LeanRight = true;
                world.SetPosition(state.Pos);
                leanRes = MovementStep.Step(state, input, world);
            }

            Assert.Less(state.LeanRoom, 1.0, "Wall on the right should limit lean room");
            Assert.Greater(leanRes.Msg.Lean, 0.0);
            Assert.Less(leanRes.Msg.Lean, 1.0);

            // Chạy nước rút rồi trượt (C).
            state.Pos = new V3(5.0, LocalKinematics.FEET_OFFSET + 0.02, 0.0);
            for (int i = 0; i < 90; i++)
            {
                now += 1000.0 / 60.0;
                MoveInput input = BaseInput(now);
                input.Forward = 1;
                input.Shift = true;
                world.SetPosition(state.Pos);
                MovementStep.Step(state, input, world);
            }

            MoveInput slideIn = BaseInput(now + 1000.0 / 60.0);
            slideIn.Forward = 1;
            slideIn.Shift = true;
            slideIn.CKeyDown = true;
            world.SetPosition(state.Pos);
            StepResult slideRes = MovementStep.Step(state, slideIn, world);
            Assert.AreEqual(MoveProtocol.GAIT_SLIDE, slideRes.Msg.Gait & MoveProtocol.GAIT_KIND);

            // Hồi tư thế đứng rồi chạy nước rút + bấm Z để lao người (dive).
            state.Slide = null;
            state.Crouching = false;
            for (int i = 0; i < 90; i++)
            {
                now += 1000.0 / 60.0;
                MoveInput input = BaseInput(now);
                input.Forward = 1;
                input.Shift = true;
                world.SetPosition(state.Pos);
                MovementStep.Step(state, input, world);
            }

            MoveInput diveIn = BaseInput(now + 1000.0 / 60.0);
            diveIn.Forward = 1;
            diveIn.Shift = true;
            diveIn.ZKeyDown = true;
            world.SetPosition(state.Pos);
            StepResult diveRes = MovementStep.Step(state, diveIn, world);
            Assert.IsTrue(diveRes.Msg.Prone);
            Assert.AreEqual(MoveProtocol.GAIT_DIVE, diveRes.Msg.Gait & MoveProtocol.GAIT_KIND);
        }

        [Test]
        public void PlayerMotor_ApplyCorrection_ResetsPositionAndZeroesVelocity()
        {
            var go = new GameObject("PlayerMotorTest");
            _created.Add(go);
            var motor = go.AddComponent<PlayerMotor>();

            motor.State.Vx = 5.5;
            motor.State.Vy = -3.2;
            motor.State.Vz = 4.1;
            motor.State.Slide = new Slide { Dir = 0.5, Speed = 10.0 };

            motor.ApplyCorrection(new CorrectMessage { x = -12.0, y = 3.5, z = 8.0 });

            Assert.AreEqual(1, motor.CorrectCount);
            Assert.AreEqual(-12.0, motor.State.Pos.X, 1e-4);
            Assert.AreEqual(3.5 + LocalKinematics.FEET_OFFSET, motor.State.Pos.Y, 1e-4);
            Assert.AreEqual(8.0, motor.State.Pos.Z, 1e-4);
            Assert.AreEqual(0.0, motor.State.Vx, 1e-6);
            Assert.AreEqual(0.0, motor.State.Vy, 1e-6);
            Assert.AreEqual(0.0, motor.State.Vz, 1e-6);
            Assert.IsNull(motor.State.Slide);
            Assert.AreEqual(new Vector3(12f, 3.5f, 8f), motor.transform.position);
        }
    }
}
