using System;
using FightingAllstar.Core.Content;
using UnityEngine;

namespace FightingAllstar.Presentation.VFX
{
    /// <summary>
    /// Gameplay importance tier governing visual brightness, scale, and budget ceilings.
    /// Lower tiers must never outshine higher tiers.
    /// </summary>
    public enum AnimeVfxTier
    {
        StatusIdle = 0,
        BasicAttack = 1,
        SkillCard = 2,
        ElementalReaction = 3,
        UltimateBurst = 4
    }

    /// <summary>
    /// Canonical 4-color Anime / Toon VFX palette:
    /// Blazing HDR core -> saturated elemental mid -> deep rim -> dark ink contrast stroke.
    /// Designed to pop on both bright daylight stages (TeyvatGrassland) and dark arenas (OsakaNight).
    /// </summary>
    [Serializable]
    public struct AnimeVfxElementPalette
    {
        public Color coreColor;
        public Color midColor;
        public Color rimColor;
        public Color inkColor;

        public AnimeVfxElementPalette(Color core, Color mid, Color rim, Color ink)
        {
            coreColor = core;
            midColor = mid;
            rimColor = rim;
            inkColor = ink;
        }

        public AnimeVfxElementPalette WithIntensity(float multiplier)
        {
            var m = Mathf.Max(0.1f, multiplier);
            return new AnimeVfxElementPalette(
                new Color(coreColor.r * m, coreColor.g * m, coreColor.b * m, coreColor.a),
                new Color(midColor.r * m, midColor.g * m, midColor.b * m, midColor.a),
                new Color(rimColor.r * m, rimColor.g * m, rimColor.b * m, rimColor.a),
                inkColor);
        }

        public static AnimeVfxElementPalette ForElement(ElementId element)
        {
            switch (element)
            {
                case ElementId.Pyro:
                    return new AnimeVfxElementPalette(
                        new Color(2.40f, 2.05f, 0.85f, 1f),
                        new Color(1.55f, 0.52f, 0.06f, 1f),
                        new Color(0.95f, 0.09f, 0.02f, 1f),
                        new Color(0.07f, 0.015f, 0.01f, 1f));

                case ElementId.Hydro:
                    return new AnimeVfxElementPalette(
                        new Color(1.85f, 2.35f, 2.60f, 1f),
                        new Color(0.14f, 0.92f, 1.55f, 1f),
                        new Color(0.03f, 0.16f, 0.72f, 1f),
                        new Color(0.01f, 0.04f, 0.14f, 1f));

                case ElementId.Electro:
                    return new AnimeVfxElementPalette(
                        new Color(2.35f, 1.85f, 2.75f, 1f),
                        new Color(0.85f, 0.24f, 1.75f, 1f),
                        new Color(0.34f, 0.04f, 0.82f, 1f),
                        new Color(0.04f, 0.01f, 0.09f, 1f));

                case ElementId.Cryo:
                    return new AnimeVfxElementPalette(
                        new Color(2.10f, 2.45f, 2.65f, 1f),
                        new Color(0.48f, 1.18f, 1.55f, 1f),
                        new Color(0.12f, 0.42f, 0.92f, 1f),
                        new Color(0.03f, 0.08f, 0.18f, 1f));

                case ElementId.Dendro:
                    return new AnimeVfxElementPalette(
                        new Color(2.15f, 2.55f, 1.15f, 1f),
                        new Color(0.42f, 1.38f, 0.24f, 1f),
                        new Color(0.07f, 0.52f, 0.14f, 1f),
                        new Color(0.02f, 0.09f, 0.03f, 1f));

                case ElementId.Anemo:
                    return new AnimeVfxElementPalette(
                        new Color(2.05f, 2.55f, 2.25f, 1f),
                        new Color(0.26f, 1.42f, 1.12f, 1f),
                        new Color(0.05f, 0.62f, 0.58f, 1f),
                        new Color(0.02f, 0.10f, 0.11f, 1f));

                case ElementId.Geo:
                    return new AnimeVfxElementPalette(
                        new Color(2.50f, 2.25f, 1.20f, 1f),
                        new Color(1.45f, 0.92f, 0.14f, 1f),
                        new Color(0.68f, 0.34f, 0.04f, 1f),
                        new Color(0.09f, 0.05f, 0.015f, 1f));

                default: // Physical / Crimson Fury
                    return new AnimeVfxElementPalette(
                        new Color(2.50f, 2.35f, 2.25f, 1f),
                        new Color(1.35f, 0.18f, 0.28f, 1f),
                        new Color(0.62f, 0.05f, 0.14f, 1f),
                        new Color(0.04f, 0.02f, 0.03f, 1f));
            }
        }

        public static float DefaultTierIntensity(AnimeVfxTier tier)
        {
            switch (tier)
            {
                case AnimeVfxTier.StatusIdle: return 0.72f;
                case AnimeVfxTier.BasicAttack: return 0.92f;
                case AnimeVfxTier.SkillCard: return 1.05f;
                case AnimeVfxTier.ElementalReaction: return 1.15f;
                case AnimeVfxTier.UltimateBurst: return 1.32f;
                default: return 1.0f;
            }
        }
    }
}
