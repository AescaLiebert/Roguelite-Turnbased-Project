#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Content;
using UnityEditor;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    /// <summary>Native Vice asset integration checks; all combat fixtures are transient.</summary>
    public static class StudioViceAbilityChecks
    {
        public static string Run()
        {
            const string folder = "Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/";
            var source = AssetDatabase.LoadAssetAtPath<CharacterObject>(folder + "vice96.asset");
            var mature = AssetDatabase.LoadAssetAtPath<CharacterObject>(folder + "mature96.asset");
            var definition = CharacterObjectCatalogBuilder.CreateDefinition(source);
            Require(!definition.Passive.Reactions.Any(r => r.Id == definition.Id + ".ultimate-poison-bonus"),
                "The old global poison listener must be removed to prevent double application.");
            foreach (var tier in definition.UltimateTiers)
            {
                Require(tier.Effect.TargetingRules.Any(r => r.Kind == CardTargetingRuleKind.IgnoreTaunt), "Every ultimate tier needs its targeting rule.");
                Require(tier.Effect.Sequence.Any(s => s.Timing == CardEffectTiming.BeforeDamage &&
                    s.Effect?.Command?.Kind == PassiveCommandKind.IncreaseCurrentDamageDealtPercent && s.Effect.Command.Amount == 3000),
                    "Every ultimate tier needs its own conditional 30% damage command.");
            }
            var session = StudioProductionBridge.OpenSource(source);
            try
            {
                Require(StudioDraftRepository.TryRead(session, out var doc, out var library, out var error), error);
                var compiled = StudioCompiler.Compile(doc, library);
                Require(compiled.Success && compiled.Hashes.Bundle == source.StudioBundleHash, "Studio and the saved native Vice package disagree.");
            }
            finally { UnityEngine.Object.DestroyImmediate(session); }

            foreach (var present in new[] { true, false })
            {
                var state = Create(definition, mature.FamilyId, present, true);
                var card = state.Player.Hand.Single(); var target = state.Opponent.Fighters[1];
                var draft = new PlanDraft(state);
                Require(draft.QueuePlay(card.Id, target.Id, out _) == present, "Mature's presence must control ultimate target selection.");
                if (!present) continue;
                Require(BattleEngine.TryResolvePlan(state, draft.BuildPlan("vice-native-taunt"), out var next, out var error), error);
                Require(next.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.CardId == card.Id).All(e => e.TargetId == target.Id),
                    "The authoritative ultimate must retain the selected non-taunting target.");
                Require(next.Opponent.Fighters[0].Statuses.Instances.Any(s => s.Recipe.HasTaunt), "Bypassing taunt must preserve the taunt status.");
                var skill = new CardState { Id = "vice-native-skill", OwnerFighterId = state.Player.Fighters[0].Id,
                    Kind = CardKind.Skill, SkillId = definition.Skills[0].Id, Rank = 1,
                    Category = CardRules.ResolveCategory(definition.Skills[0]), EffectCategory = CardRules.ResolveCategory(definition.Skills[0]),
                    TargetScope = EffectTargetScope.SelectedEnemy };
                state.Player.Hand.Add(skill);
                Require(!new PlanDraft(state).QueuePlay(skill.Id, target.Id, out _), "The ultimate bypass must not leak into Skill 1.");
            }
            var clean = Damage(definition, mature.FamilyId, false);
            var poison = Damage(definition, mature.FamilyId, true);
            Require(clean.Hits > 0 && clean.Hits == poison.Hits && Math.Abs(poison.Total * 10000L - clean.Total * 13000L) <= clean.Hits * 10000L,
                "Custom poison tags must grant one 30% damage increase under the ultimate's ownership.");
            return "PASS: native Vice C0-C5, Studio roundtrip, conditional taunt bypass, skill isolation, retained taunt status, and ultimate-owned poison damage.";
        }

        private static (long Total, int Hits) Damage(CharacterDefinition definition, string family, bool poison)
        {
            var state = Create(definition, family, true, false); var target = state.Opponent.Fighters[1];
            if (poison) StatusSystem.Apply(target, state.Player.Fighters[0].Id, TeamSide.Player,
                new StatusRecipeDefinition { Id = "check.custom-poison", Tags = new List<string> { CombatTags.Poison } }, "check.poison", "setup", 0);
            var card = state.Player.Hand.Single(); var draft = new PlanDraft(state);
            Require(draft.QueuePlay(card.Id, target.Id, out var queueError), queueError);
            Require(BattleEngine.TryResolvePlan(state, draft.BuildPlan("vice-native-damage"), out var next, out var error), error);
            var hits = next.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.CardId == card.Id && e.SourceId == card.OwnerFighterId).ToList();
            Require(hits.All(e => e.TargetId == target.Id) && next.Player.Fighters[0].Stats.Attack == state.Player.Fighters[0].Stats.Attack,
                "The ability command must stay on its card and leave the owner's stored ATK unchanged.");
            return (hits.Sum(e => (long)e.Amount), hits.Count);
        }

        private static BattleState Create(CharacterDefinition vice, string family, bool mature, bool taunt)
        {
            var partner = Fighter("check.mature"); partner.FamilyId = family;
            var state = BattleEngine.Create("vice-native-check", mature ? new[] { vice, partner } : new[] { vice }, null,
                new[] { Fighter("check.taunter"), Fighter("check.target") }, null, 88991);
            var owner = state.Player.Fighters[0]; owner.PowerGauge = 5; owner.Stats.CritChanceBp = 0;
            state.Player.Hand.Clear(); state.Player.Hand.Add(new CardState { Id = "vice-native-ultimate", OwnerFighterId = owner.Id,
                Kind = CardKind.Ultimate, UltimateTier = 0, Rank = 1, Category = vice.UltimateCategory,
                EffectCategory = vice.UltimateCategory, TargetScope = vice.UltimateTargetScope });
            if (taunt)
            {
                var holder = state.Opponent.Fighters[0];
                StatusSystem.Apply(holder, holder.Id, holder.Side, new StatusRecipeDefinition { Id = "check.taunt", DefaultDuration = 10,
                    Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Taunt }, "check.taunt", "setup", 0);
            }
            return state;
        }

        private static CharacterDefinition Fighter(string id)
        {
            var definition = new CharacterDefinition { Id = id, BaseStats = new StatBlock { MaxHealth = 1000000, Attack = 10 },
                Passive = new PassiveDefinition { Id = id + ".passive" }, PassiveId = id + ".passive" };
            for (var slot = 1; slot <= 2; slot++) definition.Skills.Add(new SkillDefinition { Id = id + ".skill" + slot, Slot = slot,
                Ranks = new List<SkillRankDefinition> { new SkillRankDefinition { Rank = 1, Effect = new EffectDefinition { Scaling = StatScaling.Attack } } } });
            definition.UltimateTiers.Add(new UltimateTierDefinition { Tier = 0, Effect = new EffectDefinition { Scaling = StatScaling.Attack } });
            return definition;
        }
        private static void Require(bool passed, string reason) { if (!passed) throw new InvalidOperationException(reason); }
    }
}
#endif
