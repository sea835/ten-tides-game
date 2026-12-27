using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace TenTides.Tests.EditMode.Map
{
    public class PlayerCameraNearTests
    {
        /// <summary>Mắt đứng cao 1,72 m, trần hầm thấp nhất 1,8 m: mặt cắt gần phải dưới 8 cm, không thì ngước lên nhìn xuyên trần.</summary>
        [Test]
        public void BattleCamera_DoesNotCutThroughLowCeilings()
        {
            string[] near = File.ReadAllLines(Path.Combine(Application.dataPath, "Scenes/P2_Battle.unity"))
                .Where(l => l.TrimStart().StartsWith("near clip plane:")).ToArray();
            Assert.IsNotEmpty(near);
            foreach (string l in near)
                Assert.Less(float.Parse(l.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture), 0.08f);
        }
    }
}
