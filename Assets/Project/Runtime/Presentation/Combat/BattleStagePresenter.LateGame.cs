using System.Collections;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class BattleStagePresenter
    {
        public void PlayLateGameWarningCue(bool majorWarning) =>
            PlayCue(majorWarning ? SfxCue.LateGameWarning : SfxCue.LateGameEscalation);

        public IEnumerator PlayLateGameWarningCameraPulse(bool majorWarning)
        {
            if (_camera == null) yield break;
            var basePosition = _camera.transform.position;
            var baseRotation = _camera.transform.rotation;
            var baseFov = _camera.fieldOfView;
            var duration = majorWarning ? .85f : .35f;
            var shakeAmplitude = majorWarning ? .22f : .11f;
            var fovPunch = majorWarning ? -3.2f : -1.6f;

            try
            {
                yield return Tween(duration, t =>
                {
                    if (_camera == null) return;
                    var envelope = Mathf.Sin(t * Mathf.PI) * Mathf.Exp(-t * 1.8f);
                    var offset = new Vector3(
                        Mathf.Sin(t * 54f) * shakeAmplitude * envelope,
                        Mathf.Cos(t * 46f) * shakeAmplitude * .65f * envelope,
                        0f);
                    _camera.transform.position = basePosition + baseRotation * offset;
                    _camera.fieldOfView = baseFov + fovPunch * envelope;
                }, smooth: false);
            }
            finally
            {
                if (_camera != null)
                {
                    _camera.transform.SetPositionAndRotation(basePosition, baseRotation);
                    _camera.fieldOfView = baseFov;
                }
            }
        }
    }
}
