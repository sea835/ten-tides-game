using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TenTides.Core.Protocol;
using TenTides.Voice;
using UnityEngine;

namespace TenTides.Tests.EditMode.Voice
{
    /// <summary>
    /// Mã hoá gói giọng nói khớp bản TS: vector sinh từ zod (Vectors~/voiceWire.ts → Data/voiceWire.json) cho gói gửi đi
    /// (dict ToWire, kết luận hợp lệ) và gói nhận (chuẩn hoá VoiceSignalRelay).
    /// </summary>
    public sealed class VoiceSignalsTests
    {
        private static JObject LoadVectors()
        {
            string path = Path.Combine(Application.dataPath, "Tests/EditMode/Voice/Data/voiceWire.json");
            return JObject.Parse(File.ReadAllText(path));
        }

        private static VoiceSignalMessage Build(JObject input)
        {
            string to = (string)input["to"];
            switch ((string)input["kind"])
            {
                case "offer": return VoiceSignals.Offer(to, (string)input["sdp"]);
                case "answer": return VoiceSignals.Answer(to, (string)input["sdp"]);
                case "hello": return VoiceSignals.Hello(to);
                case "bye": return VoiceSignals.Bye(to);
                case "ice":
                    return VoiceSignals.Ice(to, new VoiceIceCandidate(
                        (string)input["candidate"],
                        input["sdpMid"] != null ? (string)input["sdpMid"] : null,
                        input["sdpMLineIndex"] != null ? (int?)(int)input["sdpMLineIndex"] : null));
                default: throw new System.InvalidOperationException("kind lạ trong vector: " + input["kind"]);
            }
        }

        [Test]
        public void SendVectors_WireDictAndValidityMatchZod()
        {
            JObject v = LoadVectors();
            int n = 0;
            foreach (JObject c in v["sends"])
            {
                string name = (string)c["name"];
                VoiceSignalMessage m = Build((JObject)c["input"]);
                Dictionary<string, object> wire = VoiceSignals.ToWire(m);

                var expected = (JObject)c["wire"];
                var actualKeys = new List<string>(wire.Keys);
                var expectedKeys = new List<string>();
                foreach (var p in expected.Properties()) expectedKeys.Add(p.Name);
                actualKeys.Sort();
                expectedKeys.Sort();
                Assert.AreEqual(expectedKeys, actualKeys, name + ": khoá dict gửi đi");
                foreach (var p in expected.Properties())
                {
                    object actual = wire[p.Name];
                    if (p.Value.Type == JTokenType.Integer) Assert.AreEqual((long)p.Value, System.Convert.ToInt64(actual), name + "." + p.Name);
                    else Assert.AreEqual((string)p.Value, (string)actual, name + "." + p.Name);
                }

                bool valid = VoiceSignals.Validate(m) == null;
                Assert.AreEqual((bool)c["valid"], valid, name + ": kết luận hợp lệ của validator C# phải bằng zod (lỗi: " + VoiceSignals.Validate(m) + ")");
                n++;
            }
            Assert.GreaterOrEqual(n, 20);
        }

        [Test]
        public void RelayVectors_ParseLikeWeb()
        {
            JObject v = LoadVectors();
            foreach (JObject c in v["relays"])
            {
                string name = (string)c["name"];
                var r = new VoiceSignalRelay();
                var relay = (JObject)c["relay"];
                if (relay["kind"] != null) r.kind = (string)relay["kind"];
                if (relay["from"] != null) r.from = (string)relay["from"];
                if (relay["sdp"] != null) r.sdp = (string)relay["sdp"];
                if (relay["candidate"] != null) r.candidate = (string)relay["candidate"];
                if (relay["sdpMid"] != null && relay["sdpMid"].Type != JTokenType.Null) r.sdpMid = (string)relay["sdpMid"];
                if (relay["sdpMLineIndex"] != null && relay["sdpMLineIndex"].Type != JTokenType.Null) r.sdpMLineIndex = (double)relay["sdpMLineIndex"];

                bool ok = VoiceSignals.TryParse(r, out VoiceSignal s);
                JToken e = c["expect"];
                if (e.Type == JTokenType.Null)
                {
                    Assert.IsFalse(ok, name + ": bản web bỏ qua gói này");
                    continue;
                }
                Assert.IsTrue(ok, name);
                Assert.AreEqual((string)e["kind"], s.Kind, name);
                Assert.AreEqual((string)e["from"], s.From, name);
                if (e["sdp"] != null) Assert.AreEqual((string)e["sdp"], s.Sdp, name);
                if (e["candidate"] != null)
                {
                    Assert.AreEqual((string)e["candidate"], s.Ice.Candidate, name);
                    Assert.AreEqual(e["sdpMid"] == null || e["sdpMid"].Type == JTokenType.Null ? null : (string)e["sdpMid"], s.Ice.SdpMid, name);
                    int? line = e["sdpMLineIndex"] == null || e["sdpMLineIndex"].Type == JTokenType.Null ? (int?)null : (int)e["sdpMLineIndex"];
                    Assert.AreEqual(line, s.Ice.SdpMLineIndex, name);
                }
            }
        }

        [Test]
        public void TalkVectors_ValidAndWireKeys()
        {
            JObject v = LoadVectors();
            foreach (JObject c in v["talks"])
            {
                VoiceTalkMessage m = VoiceSignals.Talk((bool)c["on"], (bool)c["radio"]);
                Dictionary<string, object> wire = m.ToWire();
                CollectionAssert.AreEquivalent(new[] { "on", "radio" }, wire.Keys);
                Assert.AreEqual((bool)c["on"], (bool)wire["on"]);
                Assert.AreEqual((bool)c["radio"], (bool)wire["radio"]);
                Assert.AreEqual((bool)c["valid"], MessageValidator.Validate(m) == null);
            }
        }

        [Test]
        public void Limits_MatchProtocolConstants()
        {
            JObject v = LoadVectors();
            Assert.AreEqual((int)v["limits"]["sdpMax"], VoiceConstants.SdpMax);
            Assert.AreEqual((int)v["limits"]["candidateMax"], VoiceConstants.CandidateMax);
            Assert.AreEqual(40f, VoiceConstants.Range);
            Assert.AreEqual(8, VoiceConstants.MaxPeers);
        }

        [Test]
        public void MessageNames_MatchWeb()
        {
            Assert.AreEqual("voiceSignal", VoiceMessageNames.Signal);
            Assert.AreEqual("voiceTalk", VoiceMessageNames.Talk);
        }

        [Test]
        public void TryParse_RejectsNull()
        {
            Assert.IsFalse(VoiceSignals.TryParse(null, out _));
        }

        [Test]
        public void TryParse_NegativeOrHugeLineIndex_Rejected()
        {
            var r = new VoiceSignalRelay { kind = "ice", from = "x", candidate = "c", sdpMLineIndex = -1 };
            Assert.IsFalse(VoiceSignals.TryParse(r, out _));
            r.sdpMLineIndex = 1e12;
            Assert.IsFalse(VoiceSignals.TryParse(r, out _));
        }
    }
}
