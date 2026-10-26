using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>
    /// Displays a 7DSGC-style glowing target reticle on top of Unity's ScreenSpaceOverlay Canvas.
    /// </summary>
    public sealed class TargetReticle : MonoBehaviour
    {
        [Header("Targeting & Dimensions")]
        [SerializeField] private float heightOffset;
        [SerializeField] private float reticlePixelSize = 95f;
        [SerializeField, Min(1f)] private float tauntSizeMultiplier = 1.75f;
        [SerializeField] private int sortingOrder = 50;

        [Header("Colors")]
        [SerializeField] private Color normalColor = Color.white;
        [SerializeField] private Color attackPulseColor = new Color(1f, 0.45f, 0.45f, 1f);

        private Transform _targetTransform;
        private Renderer[] _targetRenderers = System.Array.Empty<Renderer>();
        private Canvas _canvas;
        private CanvasScaler _scaler;
        private RectTransform _imageRect;
        private Image _reticleImage;
        private Coroutine _animationRoutine;
        private float _popScale = 1f;
        private static Sprite _sharedNormalSprite;
        private static Sprite _sharedTauntSprite;

        public Transform CurrentTarget => _targetTransform;
        public Vector3 TargetWorldPosition
        {
            get
            {
                if (_targetTransform == null) return Vector3.zero;
                var bounds = new Bounds();
                var hasBounds = false;
                foreach (var renderer in _targetRenderers)
                {
                    if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                        !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
                    if (hasBounds) bounds.Encapsulate(renderer.bounds);
                    else { bounds = renderer.bounds; hasBounds = true; }
                }
                return (hasBounds ? bounds.center : _targetTransform.position) + Vector3.up * heightOffset;
            }
        }

        public void SetTauntAppearance(bool activeTaunt)
        {
            SetupOverlayCanvas();
            _imageRect.sizeDelta = Vector2.one * reticlePixelSize * (activeTaunt ? tauntSizeMultiplier : 1f);
            if (activeTaunt && _sharedTauntSprite == null && _sharedNormalSprite != null)
            {
                // Recolor the existing blue/cyan artwork, preserving its white highlights and alpha.
                // A red Image tint alone would multiply the blue glow to black.
                var source = _sharedNormalSprite.texture;
                var pixels = source.GetPixels32();
                for (var i = 0; i < pixels.Length; i++)
                {
                    var pixel = pixels[i];
                    var bright = System.Math.Max(pixel.r, System.Math.Max(pixel.g, pixel.b));
                    var highlight = System.Math.Min(pixel.r, System.Math.Min(pixel.g, pixel.b));
                    pixels[i] = new Color32(bright, highlight, highlight, pixel.a);
                }
                var texture = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
                texture.SetPixels32(pixels);
                texture.Apply();
                _sharedTauntSprite = Sprite.Create(texture, _sharedNormalSprite.rect, new Vector2(.5f, .5f), _sharedNormalSprite.pixelsPerUnit);
                _sharedTauntSprite.name = "ActiveTauntReticle";
            }
            _reticleImage.sprite = activeTaunt ? _sharedTauntSprite : _sharedNormalSprite;
        }

        private void Awake()
        {
            SetupOverlayCanvas();
        }

        private void OnDisable()
        {
            if (_animationRoutine != null) StopCoroutine(_animationRoutine);
            _animationRoutine = null;
            _popScale = 1f;
            if (_reticleImage != null) _reticleImage.color = normalColor;
        }

        private void LateUpdate()
        {
            if (_targetTransform == null || _reticleImage == null) return;

            var cam = Camera.main;
            if (cam == null) return;

            var screenPos = cam.WorldToScreenPoint(TargetWorldPosition);

            // Hide if behind camera
            if (screenPos.z <= 0f)
            {
                if (_reticleImage.enabled) _reticleImage.enabled = false;
                return;
            }

            if (!_reticleImage.enabled) _reticleImage.enabled = true;

            _imageRect.position = screenPos;

            // Idle subtle breathing pulse
            var breath = 1f + Mathf.Sin(Time.time * 3.5f) * 0.035f;
            var currentScale = _popScale * breath;
            _imageRect.localScale = new Vector3(currentScale, currentScale, 1f);
        }

        public void AttachTo(Transform target, float? customHeight = null)
        {
            if (customHeight.HasValue) heightOffset = customHeight.Value;

            var changedTarget = _targetTransform != target;
            _targetTransform = target;
            if (changedTarget)
                _targetRenderers = target != null ? target.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();

            if (_targetTransform != null)
            {
                SetVisible(true);
                if (changedTarget)
                {
                    PlayPopAnimation();
                }
            }
            else
            {
                SetVisible(false);
            }
        }

        public void SetVisible(bool visible)
        {
            if (_reticleImage != null)
            {
                _reticleImage.enabled = visible;
            }
            gameObject.SetActive(visible);
        }

        public void HighlightAttack()
        {
            if (_animationRoutine != null) StopCoroutine(_animationRoutine);
            _animationRoutine = StartCoroutine(DoHighlightAttack());
        }

        private void PlayPopAnimation()
        {
            if (_animationRoutine != null) StopCoroutine(_animationRoutine);
            _animationRoutine = StartCoroutine(DoPopAnimation());
        }

        private IEnumerator DoPopAnimation()
        {
            const float duration = 0.16f;
            var elapsed = 0f;
            _popScale = 1.4f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(elapsed / duration);
                _popScale = Mathf.Lerp(1.4f, 1f, Mathf.Sin(t * Mathf.PI * 0.5f));
                yield return null;
            }

            _popScale = 1f;
            _animationRoutine = null;
        }

        private IEnumerator DoHighlightAttack()
        {
            if (_reticleImage != null) _reticleImage.color = attackPulseColor;
            _popScale = 1.3f;
            yield return new WaitForSeconds(0.2f);
            if (_reticleImage != null) _reticleImage.color = normalColor;
            _popScale = 1f;
            _animationRoutine = null;
        }

        private void SetupOverlayCanvas()
        {
            if (_canvas != null) return;

            // 1. Ensure Canvas in ScreenSpaceOverlay with sortingOrder on top of UnitUICanvas
            _canvas = GetComponent<Canvas>();
            if (_canvas == null) _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = sortingOrder;

            // 2. Ensure CanvasScaler matching 1920x1080 resolution
            _scaler = GetComponent<CanvasScaler>();
            if (_scaler == null) _scaler = gameObject.AddComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = new Vector2(1920f, 1080f);
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            _scaler.matchWidthOrHeight = 0.5f;

            // 3. Child Reticle Image
            var imageObj = new GameObject("ReticleImage", typeof(RectTransform), typeof(Image));
            imageObj.transform.SetParent(transform, false);

            _imageRect = imageObj.GetComponent<RectTransform>();
            _imageRect.sizeDelta = new Vector2(reticlePixelSize, reticlePixelSize);
            _imageRect.pivot = new Vector2(0.5f, 0.5f);

            _reticleImage = imageObj.GetComponent<Image>();
            _reticleImage.raycastTarget = false;
            _reticleImage.color = normalColor;

            var sprite = _sharedNormalSprite != null ? _sharedNormalSprite : (_sharedNormalSprite = LoadReticleSprite());
            if (sprite != null)
            {
                _reticleImage.sprite = sprite;
            }
        }

        private static Sprite LoadReticleSprite()
        {
            var sprite = Resources.Load<Sprite>("TargetReticle");
            if (sprite != null) return sprite;

            var path = Path.Combine(Application.dataPath, "Project", "Art", "UI", "TargetReticle.png");
            if (File.Exists(path))
            {
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    var tex = new Texture2D(512, 512, TextureFormat.RGBA32, false);
                    if (tex.LoadImage(bytes))
                    {
                        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("TargetReticle: Could not load texture from file: " + ex.Message);
                }
            }

            return null;
        }
    }
}
