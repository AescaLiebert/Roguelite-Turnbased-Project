using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static partial class CharacterPassiveRuntime
    {
        private static string AuraEligibilityKey(FighterState owner, string prefix, PassiveAuraDefinition rule, FighterState target) =>
            owner.Id + "\0" + prefix + "\0" + rule.Id + "\0" + target.Id;

        private static HashSet<string> CaptureAuraEligibility(BattleState state, List<FighterState> fighters)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            void Capture(FighterState owner, string prefix, List<PassiveAuraDefinition> rules)
            {
                if (owner == null || rules == null) return;
                foreach (var rule in rules)
                {
                    if (rule == null || !IsAvailable(state, owner, rule.Gate)) continue;
                    foreach (var target in fighters)
                    {
                        if (!Matches(owner, target, rule.Targets)) continue;
                        var context = new CardEffectContext { Battle = state, Actor = owner, EffectOwner = owner, SelectedTarget = target };
                        if (CardEffectSystem.ConditionsPass(rule.Conditions, context, target))
                            result.Add(AuraEligibilityKey(owner, prefix, rule, target));
                    }
                }
            }
            foreach (var owner in fighters) Capture(owner, owner.Definition?.Passive?.Id, owner.Definition?.Passive?.Auras);
            foreach (var entity in state.Entities ?? new List<BattleEntityInstance>())
                if (BattleEntitySystem.IsAvailable(state, entity))
                    Capture(BattleEntitySystem.FindOwner(state, entity), entity.Id, entity.Definition.Auras);
            return result;
        }
    }
}
