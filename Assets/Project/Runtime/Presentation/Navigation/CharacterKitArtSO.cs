using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using UnityEngine;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>Authored card frames, card badges, tooltip glyphs and passive condition artwork.</summary>
    public sealed class CharacterKitArtSO : ScriptableObject
    {
        public Texture2D rankOne, rankTwo, rankThree;
        public Sprite attack, buff, debuff, attackDebuff, recovery, stance;
        public Sprite skillSingleTarget, skillAoe, skillBuff, skillRecovery, skillStance, skillUltimate;
        public Sprite passiveOnField, passiveSub, passiveAll, passivePvp, passivePve;
        public Texture2D Rank(int rank) => rank <= 1 ? rankOne : rank == 2 ? rankTwo : rankThree;
        public Sprite Type(SkillType type) => type switch
        {
            SkillType.Buff => buff, SkillType.Debuff => debuff, SkillType.DebuffAtk => attackDebuff,
            SkillType.Heal => recovery, SkillType.Stance => stance, SkillType.Ultimate => null, _ => attack
        };

        public Sprite SkillIcon(CardState card, FighterState owner)
        {
            if (card?.Kind == CardKind.Ultimate) return skillUltimate;
            var skill = owner?.Definition?.Skills?.FirstOrDefault(s => s.Id == card?.SkillId);
            var rank = skill?.Ranks?.FirstOrDefault(r => r.Rank == card?.Rank);
            var category = rank?.HasCardKind == true ? rank.Category : skill != null ? CardRules.ResolveCategory(skill) : CardRules.GetEffectCategory(card);
            var target = skill != null ? CardRules.ResolveTargetScope(skill, rank) : card?.TargetScope ?? EffectTargetScope.SelectedEnemy;
            return category switch
            {
                CardCategory.Buff => skillBuff,
                CardCategory.Recovery => skillRecovery,
                CardCategory.Stance => skillStance,
                _ => target == EffectTargetScope.AllEnemies || target == EffectTargetScope.AllAllies ? skillAoe : skillSingleTarget
            };
        }

        public IEnumerable<(Sprite icon, string label)> PassiveConditions(string sourceType, string restriction = null)
        {
            var passiveSource = CharacterPassiveMetadata.ParseSourceType(sourceType);
            if (passiveSource == PassiveSourceType.Sub || passiveSource == PassiveSourceType.SubPvpOnly)
                yield return (passiveSub, "Off-Field");
            else if (passiveSource == PassiveSourceType.OnField)
                yield return (passiveOnField, "Active on the field");

            var passiveRestriction = CharacterPassiveMetadata.ParseRestriction(restriction);
            if (passiveRestriction == PassiveRestriction.PvP ||
                passiveRestriction == PassiveRestriction.Unknown && (passiveSource == PassiveSourceType.SubPvpOnly || string.Equals(sourceType?.Trim(), "PVP", StringComparison.OrdinalIgnoreCase)))
                yield return (passivePvp, "PVP only");
            else if (passiveRestriction == PassiveRestriction.PvE ||
                     passiveRestriction == PassiveRestriction.Unknown && string.Equals(sourceType?.Trim(), "PVE", StringComparison.OrdinalIgnoreCase))
                yield return (passivePve, "PVE only");
            else yield return (passiveAll, "All battle modes");
        }
    }
}
