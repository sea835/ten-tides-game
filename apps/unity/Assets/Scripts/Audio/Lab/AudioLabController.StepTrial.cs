using TenTides.Audio.Footsteps;
using UnityEngine;

namespace TenTides.Audio.Lab
{
    /// <summary>Bài thử "đoán hướng bước chân" của AudioLab: T bật/tắt, phím 1–8 trả lời, Space nghe lại.</summary>
    public sealed partial class AudioLabController
    {
        private const int TrialSteps = 3;
        private const float TrialStepGap = 0.45f;

        private StepTrial _trial;
        private int _trialStepsLeft;
        private float _trialStepAt;
        private string _trialFeedback = "";

        private bool HandleTrialKey(KeyCode key)
        {
            if (key == KeyCode.T)
            {
                _trial = _trial == null ? new StepTrial(new System.Random()) : null;
                _trialFeedback = "";
                _trialStepsLeft = _trial == null ? 0 : TrialSteps;
                _trialStepAt = 0f;
                _sweep = Sweep.None;
                StopAmbience();
                return true;
            }

            if (_trial == null) return false;

            int answer = key - KeyCode.Alpha1;
            if (answer >= 0 && answer < AudioLabCatalog.DirectionCount && !_trial.Done)
            {
                string truth = AudioLabCatalog.DirectionName(_trial.Direction) + ", " + (int)_trial.Distance + " m";
                _trialFeedback = (_trial.Answer(answer) ? "ĐÚNG: " : "SAI: ") + truth;
                _trialStepsLeft = _trial.Done ? 0 : TrialSteps;
                _trialStepAt = Time.unscaledTime + 1f;
            }
            else if (key == KeyCode.Space && !_trial.Done)
            {
                _trialStepsLeft = TrialSteps;
                _trialStepAt = 0f;
            }

            return true; // đang thử thì khoá các phím khác
        }

        private void TrialStep()
        {
            if (_trial == null || _trialStepsLeft <= 0 || Time.unscaledTime < _trialStepAt) return;
            _trialStepsLeft--;
            _trialStepAt = Time.unscaledTime + TrialStepGap;
            Transform t = transform;
            Vector3 feet = AudioLabCatalog.PositionFor(t.position, t.forward, _trial.Direction, _trial.Distance);
            feet.y = t.position.y - FootstepSpatial.EyeHeight;
            audioEngine.EmitFootstep(feet, FootstepKind.Walk, FootstepSurface.Grass, FootstepRelation.Enemy, _trialStepsLeft);
        }

        private void DrawTrial(float x, float y, float w)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.78f);
            GUI.DrawTexture(new Rect(x, y, w, 260f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            float ly = y + 6f;
            GUI.Label(new Rect(x + 8f, ly, w - 16f, 22f), "ĐOÁN HƯỚNG BƯỚC CHÂN (đeo tai nghe, nhắm mắt)   T: thoát", _title);
            ly += 28f;
            for (int i = 0; i < AudioLabCatalog.DirectionCount; i++, ly += 18f)
            {
                GUI.Label(new Rect(x + 8f, ly, w - 16f, 18f), "[" + (i + 1) + "] " + AudioLabCatalog.DirectionName(i), _label);
            }

            ly += 6f;
            GUI.Label(new Rect(x + 8f, ly, w - 16f, 18f), _trial.Done
                ? "Xong: <b>" + _trial.Score + "/" + StepTrial.Rounds + "</b> " + (_trial.Score >= StepTrial.Pass ? "ĐẠT" : "CHƯA ĐẠT") + " (cần " + StepTrial.Pass + ")   T hai lần: làm lại"
                : "Lượt " + (_trial.Round + 1) + "/" + StepTrial.Rounds + "   Đúng " + _trial.Score + "   Space: nghe lại", _label);
            GUI.Label(new Rect(x + 8f, ly + 18f, w - 16f, 18f), _trialFeedback, _label);
        }
    }
}
