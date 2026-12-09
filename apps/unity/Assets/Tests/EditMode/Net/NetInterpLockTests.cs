using System;
using System.IO;
using NUnit.Framework;
using TenTides.Net;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>
    /// Khoá hằng trễ nội suy: client vẽ người khác lùi NetInterp.INTERP_DELAY, server dò trúng lùi LAG_INTERP.
    /// Hai số phải bằng nhau, nếu không dò trúng lệch khỏi chỗ người chơi thấy. Vector sinh từ lagComp.ts
    /// bằng scripts/unity/vectors/netLag.ts.
    /// </summary>
    public class NetInterpLockTests
    {
        private const double Tolerance = 1e-9;

        [Serializable]
        private sealed class LagVectorDto
        {
            public string source;
            public double lagInterp;
        }

        /// <summary>Đọc vector LAG_INTERP của server; thiếu tệp thì test đỏ để nhắc sinh lại.</summary>
        private static LagVectorDto LoadServerLag()
        {
            string path = Path.Combine(Application.dataPath, "Tests/EditMode/Data/netLag.json");
            Assert.IsTrue(File.Exists(path), $"Thiếu netLag.json ({path}). Chạy: npx tsx scripts/unity/vectors/netLag.ts");
            LagVectorDto dto = JsonUtility.FromJson<LagVectorDto>(File.ReadAllText(path));
            Assert.IsNotNull(dto, "Không đọc được netLag.json");
            return dto;
        }

        [Test]
        public void InterpDelay_EqualsServerLagInterp()
        {
            LagVectorDto server = LoadServerLag();
            Assert.Greater(server.lagInterp, 0.0, "LAG_INTERP phải dương");
            Assert.AreEqual(server.lagInterp, NetInterp.INTERP_DELAY, Tolerance,
                $"NetInterp.INTERP_DELAY lệch LAG_INTERP của server ({server.source}); sửa cả hai cho khớp.");
        }

        [Test]
        public void RenderTime_UsesServerLagInterp()
        {
            LagVectorDto server = LoadServerLag();
            Assert.AreEqual(12.5 - server.lagInterp, NetInterp.RenderTime(12.5), Tolerance);
        }
    }
}
