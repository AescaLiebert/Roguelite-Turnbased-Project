using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Run;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>
    /// Owns the Main Menu featured character presentation:
    /// - Full character art (hero-art)
    /// - Attribute-colored flat silhouette shadow (hero-shadow) via GPU blit
    /// - Giant background title watermark looked up from CharacterObject.FighterName (hero-name-backdrop)
    /// - Subtle right-side character dossier copy (hero-lore-backdrop)
    /// </summary>
    public sealed class MainMenuCharacterPresenter : IDisposable
    {
        private const string LastHeroPreferenceKey = "MainMenu.LastHeroDefinitionId";
        private const string SilhouetteShaderResource = "UI/MainMenuCharacterSilhouette";
        private static readonly int SilhouetteColorId = Shader.PropertyToID("_SilhouetteColor");
        private static readonly int SpriteUvId = Shader.PropertyToID("_SpriteUV");

        private readonly Image _heroImage;
        private readonly Image _shadowImage;
        private readonly Label _nameBackdrop;
        private readonly Label _loreBackdrop;

        private CharacterObject _currentCharacter;
        private RenderTexture _silhouetteTexture;
        private Material _silhouetteMaterial;
        private bool _disposed;

        public CharacterObject CurrentCharacter => _currentCharacter;

        public MainMenuCharacterPresenter(VisualElement root)
            : this(root.Q<Image>("hero-art"), root.Q<Image>("hero-shadow"))
        {
            _nameBackdrop = root.Q<Label>("hero-name-backdrop");
            _loreBackdrop = root.Q<Label>("hero-lore-backdrop");
        }

        internal MainMenuCharacterPresenter(Image art, Image shadow)
        {
            _heroImage = art;
            _shadowImage = shadow;
        }

        public void SelectInitialCharacter()
        {
            var candidates = CollectCandidates();
            if (candidates.Count == 0)
            {
                ApplyEmptyState();
                return;
            }

            var previousId = PlayerPrefs.GetString(LastHeroPreferenceKey, string.Empty);
            var pool = candidates;
            if (candidates.Count > 1)
            {
                var withoutPrevious = candidates.Where(c => c.DefinitionId != previousId).ToList();
                if (withoutPrevious.Count > 0) pool = withoutPrevious;
            }

            var chosen = pool[new System.Random().Next(pool.Count)];
            SetCharacter(chosen, persistSelection: true);
        }

        public void SetCharacter(CharacterObject character, bool persistSelection = false)
        {
            _currentCharacter = character;
            if (character == null)
            {
                ApplyEmptyState();
                return;
            }

            var sprite = ResolveHeroSprite(character);
            var palette = MainMenuAttributeTheme.For(character.FighterAttribute);

            if (_heroImage != null)
            {
                _heroImage.sprite = sprite;
                _heroImage.scaleMode = ScaleMode.ScaleToFit;
                _heroImage.tooltip = character.FighterName;
                _heroImage.style.display = sprite != null ? DisplayStyle.Flex : DisplayStyle.None;
            }

            ApplySilhouette(sprite, palette.ShadowColor);
            ApplyNameBackdrop(character);
            ApplyLoreBackdrop(character, palette);

            if (persistSelection && !string.IsNullOrEmpty(character.DefinitionId))
            {
                PlayerPrefs.SetString(LastHeroPreferenceKey, character.DefinitionId);
                PlayerPrefs.Save();
            }
        }

        private void ApplyEmptyState()
        {
            if (_heroImage != null) _heroImage.style.display = DisplayStyle.None;
            if (_shadowImage != null) _shadowImage.style.display = DisplayStyle.None;
            if (_nameBackdrop != null) _nameBackdrop.text = "FIGHTING ALLSTAR";
            if (_loreBackdrop != null) _loreBackdrop.text = string.Empty;
        }

        private void ApplyNameBackdrop(CharacterObject character)
        {
            if (_nameBackdrop == null) return;
            var displayName = string.IsNullOrWhiteSpace(character.FighterName)
                ? character.name
                : character.FighterName.Trim();

            _nameBackdrop.text = displayName;

            var length = displayName.Length;
            float fontSize = length <= 14 ? 250f : length <= 24 ? 225f : length <= 34 ? 190f : 160f;
            _nameBackdrop.style.fontSize = fontSize;
        }

        private void ApplyLoreBackdrop(CharacterObject character, MainMenuAttributeTheme.Palette palette)
        {
            if (_loreBackdrop == null) return;

            var series = string.IsNullOrWhiteSpace(character.SeriesId)
                ? "FIGHTING ALLSTAR"
                : DungeonProfile.SeriesDisplayName(character.SeriesId).ToUpperInvariant();
            var role = string.IsNullOrWhiteSpace(character.Role) ? "COMBATANT" : character.Role.ToUpperInvariant();
            var header = $"{series} // {character.FighterRarity} · {palette.Code} · {role}";

            var passive = (character.PassiveSourceDescription ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(passive))
            {
                _loreBackdrop.text = header + "\n\n" + passive;
            }
            else
            {
                var traits = character.TraitIds != null && character.TraitIds.Length > 0
                    ? string.Join(" · ", character.TraitIds.Where(t => !string.IsNullOrWhiteSpace(t)).Take(6))
                    : "ACTIVE ROSTER FIGHTER";
                _loreBackdrop.text =
                    $"{header}\n\n" +
                    $"DESIGNATION: {character.FighterName}\n" +
                    $"CLASS POWER: {character.Classpower:N0}   ATK: {character.attack:N0}   DEF: {character.defense:N0}   HP: {character.health:N0}\n" +
                    $"TRAITS: {traits}";
            }
        }

        private void ApplySilhouette(Sprite sprite, Color shadowColor)
        {
            if (_shadowImage == null) return;
            if (sprite == null || sprite.texture == null)
            {
                _shadowImage.style.display = DisplayStyle.None;
                return;
            }

            if (TryRenderSilhouette(sprite, shadowColor, out var rt))
            {
                _shadowImage.sprite = null;
                _shadowImage.image = rt;
                _shadowImage.tintColor = Color.white;
            }
            else
            {
                _shadowImage.image = null;
                _shadowImage.sprite = sprite;
                _shadowImage.tintColor = shadowColor;
            }

            _shadowImage.scaleMode = ScaleMode.ScaleToFit;
            _shadowImage.style.display = DisplayStyle.Flex;
        }

        private bool TryRenderSilhouette(Sprite sprite, Color shadowColor, out RenderTexture result)
        {
            result = null;
            if (_silhouetteMaterial == null)
            {
                var shader = Resources.Load<Shader>(SilhouetteShaderResource)
                             ?? Shader.Find("Hidden/FightingAllstar/MainMenuCharacterSilhouette");
                if (shader == null) return false;
                _silhouetteMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            var sourceTex = sprite.texture;
            // UI Toolkit fits the full sprite, including transparent margins. Tight
            // textureRect bounds would stretch the silhouette away from the art.
            var rect = sprite.packed ? sprite.textureRect : sprite.rect;
            float scale = Mathf.Min(1f, 1024f / Mathf.Max(rect.width, rect.height));
            var targetWidth = Mathf.Max(1, Mathf.RoundToInt(rect.width * scale));
            var targetHeight = Mathf.Max(1, Mathf.RoundToInt(rect.height * scale));

            if (_silhouetteTexture == null || _silhouetteTexture.width != targetWidth || _silhouetteTexture.height != targetHeight)
            {
                ReleaseSilhouetteTexture();
                _silhouetteTexture = new RenderTexture(targetWidth, targetHeight, 0, RenderTextureFormat.ARGB32)
                {
                    name = "MainMenuHeroSilhouetteRT",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                _silhouetteTexture.Create();
            }

            var uvRect = new Vector4(
                rect.x / sourceTex.width,
                rect.y / sourceTex.height,
                rect.width / sourceTex.width,
                rect.height / sourceTex.height);

            _silhouetteMaterial.SetColor(SilhouetteColorId, shadowColor);
            _silhouetteMaterial.SetVector(SpriteUvId, uvRect);

            var prevActive = RenderTexture.active;
            try
            {
                RenderTexture.active = _silhouetteTexture;
                GL.Clear(true, true, Color.clear);
                Graphics.Blit(sourceTex, _silhouetteTexture, _silhouetteMaterial);
                result = _silhouetteTexture;
                return true;
            }
            finally
            {
                RenderTexture.active = prevActive;
            }
        }

        private static List<CharacterObject> CollectCandidates()
        {
            var owned = PlayerInventoryService.Instance?.GetOwnedDefinitions()
                .Where(c => c != null && ResolveHeroSprite(c) != null)
                .GroupBy(c => c.DefinitionId)
                .Select(g => g.First())
                .ToList();

            if (owned != null && owned.Count > 0) return owned;

            var registry = CharacterObjectRegistrySO.LoadAll()
                .Where(c => c != null && ResolveHeroSprite(c) != null)
                .GroupBy(c => c.DefinitionId)
                .Select(g => g.First())
                .ToList();

            var taki = registry.FirstOrDefault(c =>
                (c.DefinitionId ?? string.Empty).IndexOf("taki", StringComparison.OrdinalIgnoreCase) >= 0);
            return taki != null ? new List<CharacterObject> { taki } : registry;
        }

        private static Sprite ResolveHeroSprite(CharacterObject character) =>
            character.FighterFull != null ? character.FighterFull :
            character.FighterPic != null ? character.FighterPic :
            character.FighterIcon;

        private void ReleaseSilhouetteTexture()
        {
            if (_silhouetteTexture == null) return;
            _silhouetteTexture.Release();
            UnityEngine.Object.DestroyImmediate(_silhouetteTexture);
            _silhouetteTexture = null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ReleaseSilhouetteTexture();
            if (_silhouetteMaterial != null)
            {
                UnityEngine.Object.DestroyImmediate(_silhouetteMaterial);
                _silhouetteMaterial = null;
            }
        }
    }
}
