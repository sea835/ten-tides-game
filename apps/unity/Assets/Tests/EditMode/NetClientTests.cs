using NUnit.Framework;
using TenTides.Net;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class NetClientTests
    {
        [Test]
        public void CoordinateConversion_RoundTripsUxNegated()
        {
            const double wx = 12.5;
            const double wy = 4.25;
            const double wz = -33.75;
            const double rotY = 1.2;

            Vector3 uPos = NetClient.WebToUnityPosition(wx, wy, wz);
            Quaternion uRot = NetClient.WebToUnityRotation(rotY);

            Assert.AreEqual(-12.5f, uPos.x, 1e-4f);
            Assert.AreEqual(4.25f, uPos.y, 1e-4f);
            Assert.AreEqual(-33.75f, uPos.z, 1e-4f);

            NetClient.UnityToWebPose(uPos, uRot.eulerAngles.y, out double rx, out double ry, out double rz, out double rRotY);
            Assert.AreEqual(wx, rx, 1e-4);
            Assert.AreEqual(wy, ry, 1e-4);
            Assert.AreEqual(wz, rz, 1e-4);
            Assert.AreEqual(Mathf.DeltaAngle(0f, (float)(rotY * Mathf.Rad2Deg)), Mathf.DeltaAngle(0f, (float)(rRotY * Mathf.Rad2Deg)), 1e-3f);
        }

        [Test]
        public void GuestToken_Is32LowercaseHex()
        {
            string token = NetClient.GetOrCreateGuestToken();
            Assert.IsTrue(NetClient.IsValidHex32(token), $"Expected 32-char lowercase hex token, got '{token}'");
            Assert.AreEqual(token, NetClient.GetOrCreateGuestToken(), "Guest token should persist across calls");
        }

        [Test]
        public void MoveConstants_MatchProtocolAndClient()
        {
            Assert.AreEqual("move", NetClient.MoveMessageName);
            Assert.AreEqual("correct", NetClient.CorrectMessageName);
            Assert.AreEqual(1f / 15f, NetClient.MoveSendInterval, 1e-6f);
        }
    }
}
