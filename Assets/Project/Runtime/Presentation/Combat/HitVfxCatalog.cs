using System;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public enum HitStyle { General, Tekken, SoulCalibur, GenshinImpact }
    public enum HitShape { GoldBurst, CrossFlare, Electric, Launcher, Sword, Guard }

    [Serializable]
    public sealed class HitVfxPreset
    {
        public HitShape shape;
        public Color mid, rim, ink;
        [Range(.2f, 2f)] public float radius;
        [Range(1, 32)] public int sparks;
    }

    [CreateAssetMenu(menuName = "Fighting Allstar/VFX/Hit VFX Catalog")]
    public sealed class HitVfxCatalog : ScriptableObject
    {
        public HitVfxBurst prefab;
        public HitVfxPreset[] presets;

        public static HitStyle StyleOf(CharacterDefinition source)
        {
            if (source == null) return HitStyle.General;
            var series = source.SeriesId;
            if (series == "series.tekken7" || series == "series.tekken" || FranchiseTraits.Matches(source.TraitIds, "trait.tekken"))
                return HitStyle.Tekken;
            if (series == "series.scii" || series == "series.sc" || series == "series.soulcalibur" || FranchiseTraits.Matches(source.TraitIds, "trait.soul-calibur"))
                return HitStyle.SoulCalibur;
            if (series == "series.genshin-impact" || FranchiseTraits.Matches(source.TraitIds, "trait.genshin-impact"))
                return HitStyle.GenshinImpact;
            return HitStyle.General;
        }

        public HitVfxPreset Resolve(HitStyle source, BattleEvent hit)
        {
            var heavy = hit.WasCritical || (hit.HitCount > 1 && hit.HitIndex == hit.HitCount) ||
                (hit.HasHitReaction && (hit.Reaction == HitReaction.KnockUp || hit.Reaction == HitReaction.KnockBack));
            var shape = hit.WasBlocked ? HitShape.Guard :
                source == HitStyle.SoulCalibur ? HitShape.Sword :
                source == HitStyle.Tekken ? (heavy ? HitShape.Launcher : HitShape.Electric) :
                heavy ? HitShape.CrossFlare : HitShape.GoldBurst;
            foreach (var preset in presets) if (preset.shape == shape) return preset;
            return null;
        }
    }
}
