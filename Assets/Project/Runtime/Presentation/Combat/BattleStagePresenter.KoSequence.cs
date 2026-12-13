using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class BattleStagePresenter
    {
        private const int KoCharacterLayer = 29;
        private static readonly Color KoWhiteFlashColor = new Color(1f, 0.99f, 0.96f, 1f);

        private readonly List<(Transform Transform, int Layer)> _koOriginalLayers = new List<(Transform, int)>();
        private bool _koCameraSaved;
        private CameraClearFlags _koSavedClearFlags;
        private Color _koSavedBackgroundColor;
        private int _koSavedCullingMask;
        private Pose _koSavedCameraPose;
        private float _koSavedCameraFov;

        public bool KoSequenceActive { get; private set; }

        /// <summary>
        /// Isolates active character models onto a dedicated layer over a pure white flash backdrop
        /// layered behind characters and FCT, and applies an instant dramatic zoom-in.
        /// </summary>
        public void BeginKoSequence(string attackerId, IReadOnlyList<string> victimIds, bool zoom)
        {
            if (KoSequenceActive) return;
            KoSequenceActive = true;
            CancelCameraTransition();
            _followAttackerCamera = false;

            if (_camera != null)
            {
                _koCameraSaved = true;
                _koSavedClearFlags = _camera.clearFlags;
                _koSavedBackgroundColor = _camera.backgroundColor;
                _koSavedCullingMask = _camera.cullingMask;
                _koSavedCameraPose = new Pose(_camera.transform.position, _camera.transform.rotation);
                _koSavedCameraFov = _camera.fieldOfView;

                IsolateKoCharacters();
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = KoWhiteFlashColor;
                _camera.cullingMask = 1 << KoCharacterLayer;

                if (zoom) ApplyKoInstantZoom(attackerId, victimIds);
            }
        }

        private void IsolateKoCharacters()
        {
            _koOriginalLayers.Clear();
            var visited = new HashSet<Transform>();
            if (_views != null)
            {
                foreach (var obj in _views.Values)
                {
                    if (obj == null || !obj.activeInHierarchy) continue;
                    MoveHierarchyToKoLayer(obj.transform, visited);
                }
            }
            foreach (var burst in _bursts)
            {
                if (burst == null || !burst.activeInHierarchy) continue;
                MoveHierarchyToKoLayer(burst.transform, visited);
            }
        }

        private void MoveHierarchyToKoLayer(Transform root, HashSet<Transform> visited)
        {
            if (root == null) return;
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child == null || !visited.Add(child)) continue;
                // Never bring world-space HUD canvases onto the isolated character layer.
                if (child.GetComponentInParent<CoreFighterHud>(true) != null ||
                    child.GetComponentInParent<Canvas>(true) != null)
                    continue;
                _koOriginalLayers.Add((child, child.gameObject.layer));
                child.gameObject.layer = KoCharacterLayer;
            }
        }

        private void ApplyKoInstantZoom(string attackerId, IReadOnlyList<string> victimIds)
        {
            if (_camera == null) return;
            var focus = _arenaCenter + Vector3.up * 1.1f;
            var focusCount = 0;
            var sum = Vector3.zero;
            if (victimIds != null)
            {
                foreach (var id in victimIds)
                {
                    if (!TryView(id, out var victim) || !victim.gameObject.activeInHierarchy) continue;
                    sum += FighterBounds(victim).center;
                    focusCount++;
                }
            }
            if (TryView(attackerId, out var attacker) && attacker.gameObject.activeInHierarchy)
            {
                // Weight slightly toward the victim while keeping the attacker in frame.
                var attackerCenter = FighterBounds(attacker).center;
                if (focusCount > 0)
                    focus = (sum + attackerCenter * 0.5f) / (focusCount + 0.5f);
                else
                    focus = attackerCenter;
            }
            else if (focusCount > 0)
            {
                focus = sum / focusCount;
            }

            var currentPos = _camera.transform.position;
            var toFocus = focus - currentPos;
            var dist = toFocus.magnitude;
            if (dist > 0.25f)
            {
                var pushIn = Mathf.Clamp(dist * 0.14f, 0f, Mathf.Max(0f, dist - 3.2f));
                var nextPos = currentPos + toFocus.normalized * pushIn;
                nextPos.y = Mathf.Max(0.8f, nextPos.y);
                var lookRot = Quaternion.LookRotation((focus - nextPos).normalized, Vector3.up);
                var blendedRot = Quaternion.Slerp(_camera.transform.rotation, lookRot, 0.35f) * Quaternion.Euler(0f, 0f, -2.5f);
                _camera.transform.SetPositionAndRotation(nextPos, blendedRot);
            }
            _camera.fieldOfView = Mathf.Clamp(_koSavedCameraFov * 0.78f, 26f, Mathf.Max(26f, _koSavedCameraFov - 6f));
        }

        /// <summary>Restores the 3D arena background and original character layers after the white flash.</summary>
        public void RestoreKoBackgroundAndLayers()
        {
            for (var i = 0; i < _koOriginalLayers.Count; i++)
            {
                var entry = _koOriginalLayers[i];
                if (entry.Transform != null) entry.Transform.gameObject.layer = entry.Layer;
            }
            _koOriginalLayers.Clear();

            if (_koCameraSaved && _camera != null)
            {
                _camera.clearFlags = _koSavedClearFlags;
                _camera.backgroundColor = _koSavedBackgroundColor;
                _camera.cullingMask = _koSavedCullingMask;
            }
        }

        /// <summary>Smoothly eases camera back to its pre-KO action shot so Card Execution and Camera recovery continue seamlessly.</summary>
        public IEnumerator EaseOutKoCamera(float duration = 0.28f)
        {
            if (_camera == null || !_koCameraSaved) yield break;
            var fromPos = _camera.transform.position;
            var fromRot = _camera.transform.rotation;
            var fromFov = _camera.fieldOfView;
            var targetPos = _koSavedCameraPose.position;
            var targetRot = _koSavedCameraPose.rotation;
            var targetFov = _koSavedCameraFov;
            yield return Tween(duration, t =>
            {
                if (_camera == null) return;
                _camera.transform.SetPositionAndRotation(Vector3.Lerp(fromPos, targetPos, t),
                    Quaternion.Slerp(fromRot, targetRot, t));
                _camera.fieldOfView = Mathf.Lerp(fromFov, targetFov, t);
            });
            _koCameraSaved = false;
            KoSequenceActive = false;
        }

        public void EndKoSequenceImmediate()
        {
            RestoreKoBackgroundAndLayers();
            if (_koCameraSaved && _camera != null)
            {
                _camera.transform.SetPositionAndRotation(_koSavedCameraPose.position, _koSavedCameraPose.rotation);
                _camera.fieldOfView = _koSavedCameraFov;
            }
            _koCameraSaved = false;
            KoSequenceActive = false;
        }
    }
}
