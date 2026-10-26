using System;
using System.Collections.Generic;
using System.Linq;

namespace FightingAllstar.Core.Content
{
    /// <summary>Explicit authoring migration. Runtime combat executes the saved generic definitions.</summary>
    public static class GenshinGeoKits
    {
        public static void Upgrade(CharacterDefinition character)
        {
            if (character?.Id == "fighter.pre-release.ningguang") UpgradeNingguang(character);
            if (character?.Id == "fighter.pre-release.noelle") UpgradeNoelle(character);
        }

        private static void UpgradeNingguang(CharacterDefinition character)
        {
            foreach (var reaction in character.Passive.Reactions)
            {
                if (reaction.RequiredDamageElement == ElementId.Geo)
                {
                    reaction.ExecutionVersion = 1;
                    reaction.ActorRelation = PassiveRelation.Allies;
                    reaction.DamageTiming = PassiveDamageTiming.AfterAction;
                    reaction.LimitScope = PassiveLimitScope.RootActionTarget;
                    reaction.MaximumActivations = 1;
                }
                foreach (var command in reaction.Commands.Concat(reaction.ElseCommands).Concat(ActionCommands(reaction.Actions)))
                {
                    if (command.Effect?.Status != null &&
                        (command.Effect.Status.StatusRecipeId == GenshinSummonKits.StarJadeRecipeId ||
                         command.Effect.Status.StatusRecipeId == "status.jade-star"))
                    {
                        command.Effect.Status.StatusRecipeId = GenshinSummonKits.StarJadeRecipeId;
                        command.Effect.Target = EffectTargetScope.StatusOwner;
                        var jade = command.Effect.Status.InlineRecipe;
                        if (jade != null)
                        {
                            jade.Id = GenshinSummonKits.StarJadeRecipeId;
                            jade.ElementalModifiers.RemoveAll(m => m.Element == ElementId.Geo);
                            jade.ElementalModifiers.Add(new ElementalModifierDefinition { Element = ElementId.Geo, DamageDealtBp = 800 });
                        }
                    }
                    if (command.Effect?.Summon != null &&
                        (command.Effect.Summon.Id == GenshinSummonKits.JadeScreenId ||
                         command.Effect.Summon.Id == "geo.jade-screen"))
                    {
                        var screen = command.Effect.Summon;
                        screen.Id = GenshinSummonKits.JadeScreenId;
                        screen.CapacityIsShield = true;
                        screen.RewardRemovalCauses = new List<BattleEntityRemovalCause> {
                            BattleEntityRemovalCause.Expired, BattleEntityRemovalCause.CapacityDepleted };
                    }
                }
            }
            foreach (var skill in character.Skills.Where(s => s.Slot == 2))
                foreach (var rank in skill.Ranks) ConfigureStackDamage(rank.Effect);
            foreach (var tier in character.UltimateTiers)
            {
                ConfigureStackDamage(tier.Effect);
                foreach (var step in tier.Effect.Sequence)
                    if (step.Effect?.StatusRecipe != null &&
                        (step.Effect.StatusRecipe.Id == GenshinSummonKits.StarJadeRecipeId ||
                         step.Effect.StatusRecipe.Id == "status.jade-star"))
                    {
                        step.Timing = CardEffectTiming.BeforeAction;
                        step.Effect.StatusStackCount = 10;
                        step.Effect.StatusRecipe = GenshinSummonKits.CreateStarJade();
                    }
            }
            Note(character, "Geo kit: allied Geo actions grant Star Jade to Ningguang after action, once per enemy hit regardless of damage hit count; each layer grants 8% Geo damage, up to 80%. Skill 2 and Ultimate apply a (layers x 40% x (1 + explicit DOT Dealt)) multiplier to their base coefficient, then consume all layers after the action. Ultimate first grants 10 layers. Jade Screen uses shield efficiency and rewards natural expiry or capacity depletion.");
        }

        private static void ConfigureStackDamage(EffectDefinition effect)
        {
            effect.SourceStackRecipeId = GenshinSummonKits.StarJadeRecipeId;
            effect.SourceStackDamageBp = 4000;
            effect.SourceStackDotScaleBp = 10000;
            effect.ConsumeSourceStacks = true;
        }

        private static IEnumerable<PassiveCommandDefinition> ActionCommands(IEnumerable<PassiveActionDefinition> actions)
        {
            foreach (var action in actions ?? new List<PassiveActionDefinition>())
            {
                if (action == null) continue;
                foreach (var command in action.Commands) yield return command;
                foreach (var command in ActionCommands(action.Children)) yield return command;
                foreach (var command in ActionCommands(action.ElseChildren)) yield return command;
            }
        }

        private static void UpgradeNoelle(CharacterDefinition character)
        {
            var prefix = character.Id;
            var passive = character.Passive ??= new PassiveDefinition { Id = prefix + ".passive" };
            passive.Auras.RemoveAll(a => a.Id == prefix + ".shield-efficiency");
            passive.Auras.Add(new PassiveAuraDefinition {
                Id = prefix + ".shield-efficiency", Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                Targets = new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = false },
                Modifiers = new List<StatModifierDefinition> { new StatModifierDefinition { Target = ModifierTarget.Stat,
                    Stat = StatId.ShieldEfficiency, Operation = ModifierOperation.PercentagePoints, Amount = 5000 } } });
            passive.Reactions.RemoveAll(r => r.Id == prefix + ".low-health-team-barrier" || r.Id == prefix + ".shielded-healing");
            passive.Reactions.Add(new PassiveReactionDefinition {
                Id = prefix + ".low-health-team-barrier", ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved, ActorRelation = PassiveRelation.Any, TargetRelation = PassiveRelation.Allies,
                DamageTiming = PassiveDamageTiming.OnContact,
                Gate = new PassiveGate { Presence = PassivePresence.LivingActive }, AllowReactionOrigin = true,
                LimitScope = PassiveLimitScope.Battle,
                Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition {
                    Kind = EffectConditionKind.TargetHealthAtMost, Subject = ConditionSubject.EventTarget, Threshold = 4000 },
                    new EffectConditionDefinition { Kind = EffectConditionKind.TargetIsAlive, Subject = ConditionSubject.EventTarget } },
                Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect,
                    Effect = new CardEffectOperationDefinition { Id = prefix + ".passive-team-barrier", Kind = CardEffectOperationKind.ApplyStatus,
                        Target = EffectTargetScope.TriggerTarget,
                        Status = new StatusApplicationRecipe {
                            StatusRecipeId = prefix + ".status.passive-team-barrier",
                            InlineRecipe = Barrier(prefix + ".status.passive-team-barrier", 30000), DurationOverride = 2 } } } } });
            passive.Reactions.Add(new PassiveReactionDefinition {
                Id = prefix + ".shielded-healing", ExecutionVersion = 1, Trigger = PassiveEventKind.DamageResolved,
                ActorRelation = PassiveRelation.Self, TargetRelation = PassiveRelation.Enemies, CardOriginOnly = true,
                DamageTiming = PassiveDamageTiming.FinalHit, Gate = new PassiveGate { Presence = PassivePresence.LivingActive },
                LimitScope = PassiveLimitScope.Event,
                Conditions = new List<EffectConditionDefinition> { new EffectConditionDefinition {
                    Kind = EffectConditionKind.TargetHasShield, Subject = ConditionSubject.Owner } },
                Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition {
                    Kind = PassiveCommandKind.ExecuteEffect, ValueSource = PassiveValueSource.EventDamage,
                    EffectBinding = PassiveEffectBindingField.HealFixedAmount, Amount = 1, ScalingCoefficientBp = 1000,
                    Effect = new CardEffectOperationDefinition { Id = prefix + ".shielded-healing.team", Kind = CardEffectOperationKind.Heal,
                        Target = EffectTargetScope.AllAllies,
                        TargetQuery = new TargetQueryDefinition { BaseScope = EffectTargetScope.AllAllies, Anchor = TargetQueryAnchor.Owner },
                        Value = new EffectValueDefinition {
                            AdditiveSourceStat = StatId.Defense, AdditiveSourceStatCoefficientBp = 2500 } } } } });
            foreach (var skill in character.Skills.Where(s => s.Slot == 2))
            foreach (var rank in skill.Ranks)
            {
                var root = rank.Effect;
                var stance = root.StatusRecipe;
                if (stance == null || (stance.Behavior & StatusBehavior.Stance) == 0)
                    throw new InvalidOperationException("Noelle Skill 2 requires its authored root stance.");
                var barrierStep = root.Sequence.FirstOrDefault(s => s.Effect?.StatusRecipe != null &&
                    (s.Effect.StatusRecipe.Behavior & StatusBehavior.Barrier) != 0);
                var coefficient = barrierStep?.Effect.StatusRecipe.BarrierCoefficientBp ?? 60000;
                root.Sequence.RemoveAll(s => s.Effect?.StatusRecipe != null && (s.Effect.StatusRecipe.Behavior & StatusBehavior.Barrier) != 0);
                stance.DefaultDuration = 2;
                root.StatusDurationOverride = 2;
                stance.StanceChildren.RemoveAll(c => c.Id == prefix + ".status.stance-team-shield" ||
                    c.Id == "status.stance.barrier");
                stance.StanceChildren.Add(new StanceChildDefinition { Id = prefix + ".status.stance-team-shield", NameKey = "Breastplate Shield",
                    Target = EffectTargetScope.AllAllies, BarrierSourceStat = BarrierSourceStat.Defense, BarrierCoefficientBp = coefficient });
                var entryId = prefix + ".skill2-entry-geo.r" + rank.Rank;
                root.Sequence.RemoveAll(s => s.Effect?.Id == entryId);
                root.Sequence.Add(new CardEffectStep { Timing = CardEffectTiming.AfterAction, Effect = new EffectStepDefinition {
                    Id = entryId, Kind = EffectKind.Damage, Family = DamageFamily.Normal, Scaling = StatScaling.Defense,
                    CoefficientBp = rank.Rank * 10000, Target = EffectTargetScope.AllEnemies,
                    DamageRecipe = new DamageEffectRecipe { Family = DamageFamily.Normal, Scaling = StatScaling.Defense,
                        CoefficientBp = rank.Rank * 10000, DamageElement = ElementId.Geo } } });
                var entryText = "เมื่อใช้สกิล สร้างความเสียหาย Geo " + rank.Rank * 100 + "% ของพลังป้องกันแก่ศัตรูทั้งหมด 1 ครั้ง";
                if (!(rank.Description ?? "").Contains(entryText)) rank.Description = (rank.Description ?? "") + "\n" + entryText;
                if (rank.Wording != null && !(rank.Wording.Text ?? "").Contains(entryText))
                    rank.Wording.Text = (rank.Wording.Text ?? "") + "\n" + entryText;
            }
            foreach (var tier in character.UltimateTiers)
            foreach (var step in tier.Effect.Sequence)
            {
                var status = step.Effect?.StatusRecipe;
                if (status?.Id != prefix + ".status.ultimate-execution-girl") continue;
                step.Timing = CardEffectTiming.BeforeAction;
                status.DamageInfusionElement = ElementId.Geo;
                status.Modifiers ??= new List<StatModifierDefinition>();
                status.Modifiers.RemoveAll(m => m.ResolvedTarget == ModifierTarget.AnyDamageDealt);
                var attackFromDefense = status.Modifiers.FirstOrDefault(m => m.ResolvedTarget == ModifierTarget.Stat &&
                    m.ResolvedStat == StatId.Attack && m.AdditiveSourceStat == StatId.Defense && m.AdditiveSourceStatCoefficientBp != 0);
                if (attackFromDefense == null)
                {
                    attackFromDefense = new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Attack,
                        Operation = ModifierOperation.Flat, AdditiveSourceStat = StatId.Defense };
                    status.Modifiers.Add(attackFromDefense);
                }
                attackFromDefense.Target = ModifierTarget.Stat;
                attackFromDefense.Stat = StatId.Attack;
                attackFromDefense.Operation = ModifierOperation.Flat;
                attackFromDefense.Amount = 0;
                attackFromDefense.AdditiveSourceStat = StatId.Defense;
                attackFromDefense.AdditiveSourceStatCoefficientBp = 10000;
                status.ElementalModifiers.RemoveAll(m => m.Element == ElementId.Geo);
                status.ElementalModifiers.Add(new ElementalModifierDefinition { Element = ElementId.Geo, DamageDealtBp = 2000 });
                var bonusText = "เพิ่ม ATK เท่ากับ 100% ของ DEF ของตน";
                if (!(tier.Description ?? "").Contains(bonusText)) tier.Description = (tier.Description ?? "") + "\n※ " + bonusText;
                if (tier.Wording != null && !(tier.Wording.Text ?? "").Contains(bonusText))
                    tier.Wording.Text = (tier.Wording.Text ?? "") + "\n※ " + bonusText;
            }
            Note(character, "Geo kit: +50% team shield efficiency includes shield-capacity constructs. When a living ally is at or below 40% HP after damage, that ally receives the once-per-battle 300% source-DEF barrier. Shielded attacks heal each active ally by 10% damage dealt + 25% source DEF per resolved target. Skill 2 shields are children of the two-turn owner stance; each cast then deals one Geo hit to all enemies at 100/200/300% DEF for ranks 1/2/3. Execution Girl applies before Ultimate damage, adds flat ATK equal to 100% of Noelle's DEF at cast, and infuses owned damage with Geo, with +20% Geo damage.");
        }

        private static StatusRecipeDefinition Barrier(string id, int coefficient) => new StatusRecipeDefinition {
            Id = id, NameKey = "Shield", Behavior = StatusBehavior.Barrier, Polarity = StatusPolarity.Buff,
            DurationClock = StatusDurationClock.TargetTurnEnd, DefaultDuration = 2, Stacking = StatusStackingPolicy.RefreshDuration,
            BarrierCoefficientBp = coefficient, BarrierSourceStat = BarrierSourceStat.Defense, Tags = new List<string> { "status.barrier" } };

        private static void Note(CharacterDefinition character, string text)
        {
            character.ReviewNotes.RemoveAll(n => n?.StartsWith("Geo kit:", StringComparison.Ordinal) == true);
            character.ReviewNotes.Add(text);
        }
    }
}
