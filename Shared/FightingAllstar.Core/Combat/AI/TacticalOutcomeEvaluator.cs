using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat.AI
{
    /// <summary>Measures resolved outcomes from a single side's observation, in fighter-health units.</summary>
    public sealed class TacticalOutcomeEvaluator
    {
        private const double TerminalValue = 10000;
        private readonly TeamSide _perspective;
        private readonly AiPersonalityProfile _profile;
        private readonly Dictionary<string, double> _startingPressure = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly double _startingValue;

        public TacticalOutcomeEvaluator(BattleState initial, TeamSide perspective, AiPersonalityProfile profile)
        {
            _perspective = perspective;
            _profile = profile ?? new AiPersonalityProfile();
            RecordStartingPressure(initial.Team(perspective));
            RecordStartingPressure(initial.OtherTeam(perspective));
            _startingValue = PositionValue(initial);
        }

        public double Evaluate(BattleState result)
        {
            if (result.Winner.HasValue) return result.Winner.Value == _perspective ? TerminalValue : -TerminalValue;
            if (result.IsDraw) return -_startingValue;
            return PositionValue(result) - _startingValue;
        }

        private double PositionValue(BattleState state)
        {
            var own = state.Team(_perspective);
            var opposing = state.OtherTeam(_perspective);
            return TeamValue(state, own, opposing, true) - TeamValue(state, opposing, own, false) +
                HandValue(own) * _profile.MergeValue;
        }

        private void RecordStartingPressure(BattleTeamState team)
        {
            foreach (var fighter in team.Fighters)
            {
                if (!fighter.IsAlive || fighter.IsReserve) continue;
                var stats = StatusSystem.GetEffectiveStats(fighter);
                var pressure = Math.Max(0, (double)stats.Attack / Math.Max(1, fighter.Stats.Attack) - 1);
                pressure += Math.Max(0, stats.DamageDealtBp - (double)fighter.Stats.DamageDealtBp) / 10000d;
                if (!fighter.PowerGaugeDisabled && fighter.PowerGauge >= CardRules.UltimateGaugeCost &&
                    !StatusSystem.IsCardUseBlocked(fighter, CardCategory.Ultimate, 1, true, true))
                    pressure += .65;
                _startingPressure[fighter.Id] = Math.Min(1.4, pressure);
            }
        }

        private double TeamValue(BattleState state, BattleTeamState team, BattleTeamState opposing, bool own)
        {
            var active = 0;
            var elements = 0;
            var attackSum = 0d;
            foreach (var fighter in team.Fighters)
            {
                attackSum += fighter.Stats.Attack;
                if (!fighter.IsAlive || fighter.Health <= 0 || fighter.IsReserve) continue;
                active++;
                if (team.ElementalReactionsEnabled) elements |= TacticalKitInference.GetElements(fighter);
            }
            var averageAttack = Math.Max(1d, attackSum / Math.Max(1, team.Fighters.Count));
            var healthWeight = own ? Math.Max(.95, _profile.HealValue) : _profile.DamageDealt;
            var survivalWeight = own ? Math.Abs(_profile.SurvivePenalty) : _profile.KillPotential;
            var statusWeight = own ? .7 + _profile.BuffValue * .35 : .7 + _profile.DebuffValue * .35;
            var value = 0d;
            foreach (var fighter in team.Fighters)
            {
                if (!fighter.IsAlive || fighter.Health <= 0) continue;
                var stats = StatusSystem.GetEffectiveStats(fighter);
                var maxHealth = Math.Max(1, stats.MaxHealth);
                var health = Math.Min(1d, (double)fighter.Health / maxHealth);
                var pressure = Math.Min(2d, fighter.Stats.Attack / averageAttack);
                if (fighter.IsReserve)
                {
                    value += (2.3 + survivalWeight * .35) * health;
                    continue;
                }

                var kit = TacticalKitInference.Infer(fighter, stats);
                var threat = pressure * .26 + kit.Support * .38;
                value += 2.0 + survivalWeight * .8 + threat;
                // Health near zero is especially valuable when it keeps a fighter and an action slot in play.
                var effectiveHealth = health * .75 + Math.Sqrt(health) * .25;
                _startingPressure.TryGetValue(fighter.Id, out var imminentThreat);
                value += healthWeight * (5.0 + threat + imminentThreat * _profile.ThreatReduction) * effectiveHealth;
                value += healthWeight * 2.2 * Math.Min(1.0, (double)Math.Max(0, fighter.Shield) / maxHealth);
                value += GaugeValue(state, fighter, kit, opposing, own);
                value += EffectiveStatValue(fighter, stats, kit, opposing, averageAttack) * statusWeight;
                value += StatusValue(fighter, stats, kit, active) * statusWeight;
            }

            if (elements != 0 && state.ElementalRules != null)
                value += AuraOpportunity(state.ElementalRules, opposing, elements, averageAttack);
            if (state.Entities == null) return value;
            foreach (var entity in state.Entities)
            {
                if (entity == null || entity.Side != team.Side || !BattleEntitySystem.IsAvailable(state, entity)) continue;
                value += entity.MaximumCapacity > 0
                    ? .75 * Math.Max(0d, (double)entity.Capacity / entity.MaximumCapacity)
                    : .55;
            }
            return value;
        }

        private double GaugeValue(BattleState state, FighterState fighter, TacticalKitInference kit,
            BattleTeamState opponents, bool own)
        {
            if (fighter.PowerGaugeDisabled || kit.Ultimate == null) return 0;
            var gauge = Math.Min(CardRules.UltimateGaugeCost,
                Math.Max(0d, fighter.PowerGauge + fighter.PowerGaugeRemainderBp / 10000d));
            var averageEnemyHealth = 0d;
            var targetCount = 0;
            foreach (var target in opponents.Fighters)
            {
                if (!target.IsAlive || target.Health <= 0 || target.IsReserve) continue;
                averageEnemyHealth += Math.Max(1, target.Stats.MaxHealth);
                targetCount++;
            }
            averageEnemyHealth = Math.Max(1d, averageEnemyHealth / Math.Max(1, targetCount));
            var ultimateImpact = Math.Min(2.2, kit.UltimateDamage * 2.2 / averageEnemyHealth + kit.UltimateSupport * .60);
            var value = gauge * gauge * (.023 + .020 * ultimateImpact);
            if (fighter.PowerGauge >= CardRules.UltimateGaugeCost)
            {
                var ready = .50 + ultimateImpact * .85;
                var isSealed = StatusSystem.IsCardUseBlocked(fighter, CardCategory.Ultimate, 1, true, true);
                if (isSealed) ready *= .25;
                if (!own && state.ActingSide != _perspective) ready *= 1.12;
                value += ready;
            }
            return value * (own ? .82 + _profile.GaugeEfficiency * .25 : .82 + _profile.ThreatReduction * .28);
        }

        private static double EffectiveStatValue(FighterState fighter, StatBlock stats, TacticalKitInference kit,
            BattleTeamState opposing, double averageAttack)
        {
            var baseline = fighter.Stats;
            var offense = 0d;
            var defense = 0d;
            var count = 0;
            foreach (var other in opposing.Fighters)
            {
                if (!other.IsAlive || other.Health <= 0 || other.IsReserve) continue;
                // Start from the actual affinities so attack gain is more valuable for a current favorable matchup.
                offense += AttributeRules.GetFactorBp(AttributeRules.GetAffinity(fighter.Definition.AttributeId,
                    other.Definition.AttributeId)) / 10000d;
                defense += Math.Max(1, other.Stats.Attack);
                count++;
            }
            var matchup = count > 0 ? offense / count : 1d;
            var defenseScale = count > 0 ? Math.Max(averageAttack, defense / count) : averageAttack;
            var offensiveRole = Math.Max(.55, Math.Min(1.6, .55 + .45 * baseline.Attack / averageAttack));
            var offenseChange = Math.Max(-1.8, Math.Min(2.5, kit.RegularDamageChange / averageAttack)) * offensiveRole;
            var defenseChange = Math.Max(-1.8, Math.Min(2.5, (stats.Defense - (double)baseline.Defense) / defenseScale));
            var hitBonus = ((double)stats.PierceBp - baseline.PierceBp + stats.DamageDealtBp - baseline.DamageDealtBp +
                (stats.CritChanceBp - (double)baseline.CritChanceBp) * .45 +
                (stats.CritDamageBp - (double)baseline.CritDamageBp) * .20) / 10000d;
            var defensiveBonus = ((double)stats.ResistanceBp - baseline.ResistanceBp + stats.EvadeBp - baseline.EvadeBp +
                (stats.BlockChanceBp - (double)baseline.BlockChanceBp) * .35) / 10000d;
            return (offenseChange * .76 + Math.Max(-1, Math.Min(1, hitBonus)) * .8 * kit.Offense) * matchup +
                defenseChange * .55 + Math.Max(-1, Math.Min(1, defensiveBonus)) * .65 +
                Math.Max(-.5, Math.Min(1, (stats.MaxHealth - (double)baseline.MaxHealth) / Math.Max(1, baseline.MaxHealth))) * .75;
        }

        private static double StatusValue(FighterState fighter, StatBlock stats, TacticalKitInference kit, int active)
        {
            var value = 0d;
            var futureDamage = 0d;
            var maxHealth = Math.Max(1, stats.MaxHealth);
            var health = Math.Min(1d, (double)fighter.Health / maxHealth);
            var remainingDefensiveValue = 0d;
            foreach (var status in fighter.Statuses.Instances)
            {
                var recipe = status?.Recipe;
                if (recipe == null || recipe.StructuralEntityMarker) continue;
                var duration = DurationWeight(status.RemainingDuration, recipe.DurationClock);
                if (duration == 0) continue;

                if (recipe.DisableMask != CardCategoryMask.None)
                    value -= duration * kit.DisabledRegularSkillFraction(recipe.DisableMask) * (1.0 + kit.Offense * .45);
                if ((recipe.Behavior & StatusBehavior.PreventsRecovery) != 0)
                    value -= duration * (1 - health) * .5;
                if (recipe.DamageImmunity || recipe.EvadeAttacks) remainingDefensiveValue = Math.Max(remainingDefensiveValue, duration * 1.1);
                if (recipe.Taunt || (recipe.Behavior & StatusBehavior.Taunt) != 0)
                    remainingDefensiveValue = Math.Max(remainingDefensiveValue, duration * health * (active > 1 ? .72 : .12));
                if (recipe.CounterEnabled || recipe.Retaliation?.IsConfigured == true)
                    value += duration * .55;
                if (recipe.SurviveLethalCharges > 0)
                    value += duration * Math.Min(2, recipe.SurviveLethalCharges) * (.23 + (1 - health) * .35);
                if (recipe.DebuffImmunity || recipe.CardDisableImmunityMask != CardCategoryMask.None)
                    value += duration * .28;
                if (recipe.PeriodicHealing != null || recipe.RecoverDamageTakenBp > 0)
                    value += duration * (1 - health) * .55;
                if (recipe.NaturalExpiryAttack?.IsConfigured == true)
                    futureDamage += (status.Snapshot?.SourceAttack ?? 0) * (Math.Max(0, recipe.NaturalExpiryAttack.AttackCoefficientBp) / 10000d) /
                        Math.Max(1, status.RemainingDuration);
                if (recipe.EndTurnPowerGaugeLoss > 0 && !fighter.PowerGaugeDisabled && kit.Ultimate != null)
                    value -= duration * Math.Min(3, recipe.EndTurnPowerGaugeLoss) * (fighter.PowerGauge >= CardRules.UltimateGaugeCost ? .07 : .15);
                if (recipe.PowerGaugeGainBp != 0 && !fighter.PowerGaugeDisabled && kit.Ultimate != null)
                    value += duration * Math.Max(-1, Math.Min(1, recipe.PowerGaugeGainBp / 10000d)) * .34;
                if (recipe.PhysicalDamageDealtBp != 0 || recipe.PhysicalDamageReceivedBp != 0)
                    value += duration * Math.Max(-1, Math.Min(1, (recipe.PhysicalDamageDealtBp - (double)recipe.PhysicalDamageReceivedBp) *
                        Math.Max(1, status.StackCount) / 10000d)) * .42;
                if (recipe.Modifiers != null)
                    foreach (var modifier in recipe.Modifiers)
                        value += duration * PolicyModifierValue(modifier, status);

                var tick = recipe.PeriodicDamage;
                if (tick == null || (recipe.Behavior & StatusBehavior.DamageOverTime) == 0 || tick.Timing == StatusTickTiming.None) continue;
                var basis = tick.Scaling switch
                {
                    StatusSnapshotScaling.TriggeringHealthDamage => status.Snapshot?.TriggeringHealthDamage ?? 0,
                    StatusSnapshotScaling.SourceAttack => status.Snapshot?.SourceAttack ?? 0,
                    StatusSnapshotScaling.TargetMaxHealth => status.Snapshot?.TargetMaxHealth ?? 0,
                    _ => tick.FixedAmount > 0 ? tick.FixedAmount : status.Snapshot?.FixedAmount ?? 0
                };
                futureDamage += Math.Max(0, basis) * (Math.Max(0, tick.CoefficientBp) / 10000d) * Math.Max(1, status.StackCount) *
                    (tick.ConsumeOnTrigger || tick.Timing == StatusTickTiming.OnExpire ? Math.Min(1, duration) : duration);
            }
            foreach (var status in fighter.ElementStatuses.ReactionStatuses)
            {
                if (status == null || status.RemainingDuration <= 0) continue;
                var duration = DurationWeight(status.RemainingDuration, StatusDurationClock.TargetTurnEnd);
                if (status.Reaction == ElementalReactionId.Burning || status.Reaction == ElementalReactionId.ElectroCharged)
                {
                    var basis = status.FixedDamageSnapshot;
                    futureDamage += Math.Max(0, basis) * (Math.Max(0, status.DamageCoefficientBp) / 10000d) * duration;
                }
                value -= duration * Math.Max(0, status.NonElementalDamageTakenBp) / 10000d;
            }
            // Forecast damage is discounted and capped by remaining HP. Actual ticks are captured by HP change.
            return value + remainingDefensiveValue - 2.8 * Math.Min(health, futureDamage / maxHealth);
        }

        private static double PolicyModifierValue(StatModifierDefinition modifier, StatusInstance status)
        {
            if (modifier == null) return 0;
            var amount = StatusSystem.ResolveModifierAmount(modifier, status);
            if (modifier.ResolvedOperation == ModifierOperation.Multiplier) amount -= 10000;
            var strength = Math.Max(-1, Math.Min(1, amount / 10000d));
            switch (modifier.ResolvedTarget)
            {
                case ModifierTarget.DamageDealt: return (modifier.ResolvedFamily == DamageFamily.Normal ? .9 : .38) * strength;
                case ModifierTarget.DamageTaken: return (modifier.ResolvedFamily == DamageFamily.Normal ? -.9 : -.38) * strength;
                case ModifierTarget.NormalDamageReduction: return (modifier.ResolvedFamily == DamageFamily.Normal ? .75 : .38) * strength;
                case ModifierTarget.FinalDamageDealt: return 1.15 * strength;
                case ModifierTarget.FinalDamageTaken: return -1.15 * strength;
                case ModifierTarget.FinalDamageReduction: return 1.15 * strength;
                case ModifierTarget.SingleTargetDamageDealt:
                case ModifierTarget.ElementalDamageDealt: return .38 * strength;
            }
            return 0;
        }

        private static double DurationWeight(int remaining, StatusDurationClock clock)
        {
            if (clock == StatusDurationClock.Permanent) return 1.65;
            if (remaining <= 0) return 0;
            var turns = clock == StatusDurationClock.ActionEnd ? remaining / 2.5d : remaining;
            return Math.Min(1.65, .46 + .30 * turns);
        }

        private static double AuraOpportunity(ElementalRuleSet rules, BattleTeamState targets, int availableElements, double attack)
        {
            var value = 0d;
            foreach (var target in targets.Fighters)
            {
                if (!target.IsAlive || target.Health <= 0 || target.IsReserve) continue;
                var best = 0d;
                foreach (var reaction in rules.Reactions)
                {
                    if (reaction.IncomingElement == ElementId.None || (availableElements & (1 << (int)reaction.IncomingElement)) == 0 ||
                        !target.ElementStatuses.Has(reaction.ExistingElement)) continue;
                    // A future draw may never deliver the trigger. Keep retained setup below a
                    // comparable conversion already realized during the simulated turn.
                    var futureDamage = attack * (reaction.AmplificationBp - 10000) / 10000d;
                    var valueOfSetup = futureDamage > 0
                        ? Math.Min(.20, futureDamage / Math.Max(1, target.Stats.MaxHealth))
                        : .06;
                    best = Math.Max(best, valueOfSetup);
                }
                value += best;
            }
            return value;
        }

        private static double HandValue(BattleTeamState team)
        {
            var value = 0d;
            foreach (var card in team.Hand)
            {
                // The pending ultimate's value is already represented by the owner's gauge.
                if (card.Kind == CardKind.Ultimate) continue;
                var owner = team.FindFighter(card.OwnerFighterId);
                if (owner == null || !owner.IsAlive || owner.IsReserve) continue;
                var blocked = StatusSystem.IsCardUseBlocked(owner, CardRules.GetEffectCategory(card), card.Rank, false, true);
                // A spent slot gets an ordinary draw at the next owner turn. Most of the
                // value of keeping a card comes from carrying a rank above that refill.
                var rankValue = card.Rank >= 3 ? .48 : card.Rank == 2 ? .26 : .04;
                value += blocked ? .4 * rankValue : rankValue;
            }
            return value;
        }
    }

    /// <summary>Recognizes offensive, support, control and elemental capabilities from typed skills and passives.</summary>
    internal readonly struct TacticalKitInference
    {
        public readonly double Offense;
        public readonly double Support;
        public readonly double RegularDamageChange;
        public readonly EffectDefinition Ultimate;
        public readonly double UltimateDamage;
        public readonly double UltimateSupport;
        private readonly CardCategoryMask _firstSkillMask;
        private readonly CardCategoryMask _secondSkillMask;

        private TacticalKitInference(double offense, double support, double regularDamageChange, EffectDefinition ultimate, double ultimateDamage,
            double ultimateSupport, CardCategoryMask firstSkillMask, CardCategoryMask secondSkillMask)
        {
            Offense = offense;
            Support = support;
            RegularDamageChange = regularDamageChange;
            Ultimate = ultimate;
            UltimateDamage = ultimateDamage;
            UltimateSupport = ultimateSupport;
            _firstSkillMask = firstSkillMask;
            _secondSkillMask = secondSkillMask;
        }

        public static TacticalKitInference Infer(FighterState fighter, StatBlock stats)
        {
            var offense = 0d;
            var baseOffense = 0d;
            var support = 0d;
            var first = CardCategoryMask.None;
            var second = CardCategoryMask.None;
            foreach (var skill in fighter.Definition.Skills)
            {
                var rank = skill?.Ranks?.Find(item => item?.Rank == 1);
                if (rank?.Effect == null) continue;
                var category = rank.HasCardKind ? rank.Category : CardRules.ResolveCategory(skill);
                var mask = CategoryMask(category);
                if (first == CardCategoryMask.None) first = mask;
                else if (second == CardCategoryMask.None) second = mask;
                offense = Math.Max(offense, DamagePotential(rank.Effect, stats));
                baseOffense = Math.Max(baseOffense, DamagePotential(rank.Effect, fighter.Stats));
                support = Math.Max(support, SupportPotential(rank.Effect));
            }
            var passive = fighter.Definition.Passive;
            if (passive?.Support?.DamageHealLowestAllyBp > 0) support = Math.Max(support, .55);
            if (passive?.Auras.Exists(a => a?.Targets?.Relation == PassiveRelation.Allies) == true)
                support = Math.Max(support, .45);

            var tiers = fighter.Definition.UltimateTiers;
            var ultimate = (tiers.Find(tier => tier?.Tier == fighter.ConstellationTier) ?? tiers.Find(tier => tier?.Tier == 0))?.Effect;
            var potential = Math.Max(.45, Math.Min(1.85, offense * .65 / Math.Max(1, stats.Attack)));
            return new TacticalKitInference(potential, support, offense - baseOffense,
                ultimate, DamagePotential(ultimate, stats), SupportPotential(ultimate), first, second);
        }

        public double DisabledRegularSkillFraction(CardCategoryMask mask)
        {
            if ((mask & CardCategoryMask.CardEffects) != 0) return 1;
            var blocked = ((mask & _firstSkillMask) != 0 ? 1 : 0) + ((mask & _secondSkillMask) != 0 ? 1 : 0);
            var count = (_firstSkillMask != CardCategoryMask.None ? 1 : 0) + (_secondSkillMask != CardCategoryMask.None ? 1 : 0);
            return blocked / (double)Math.Max(1, count);
        }

        public static int GetElements(FighterState fighter)
        {
            var elements = 0;
            foreach (var skill in fighter.Definition.Skills)
            {
                if (skill?.Ranks == null) continue;
                foreach (var rank in skill.Ranks)
                    elements |= Elements(rank?.Effect, fighter);
            }
            foreach (var tier in fighter.Definition.UltimateTiers)
                if (tier?.Tier == fighter.ConstellationTier) elements |= Elements(tier.Effect, fighter);
            return elements;
        }

        private static int Elements(EffectDefinition effect, FighterState fighter)
        {
            if (effect == null) return 0;
            var elements = ElementsForOperation(effect, fighter);
            if (effect.Sequence != null)
                foreach (var step in effect.Sequence) elements |= ElementsForOperation(step?.Effect, fighter);
            return elements;
        }

        private static int ElementsForOperation(EffectOperationDefinition effect, FighterState fighter)
        {
            if (effect == null) return 0;
            var elements = 0;
            var damage = effect.DamageRecipe;
            if (effect.Kind == EffectKind.Damage && (damage?.Family ?? effect.Family) == DamageFamily.Normal)
            {
                var element = effect.DamageElement != ElementId.None ? effect.DamageElement :
                    damage?.DamageElement ?? effect.ElementalApplication?.Element ?? ElementId.None;
                elements |= ElementFlag(StatusSystem.ResolveDamageElement(fighter, element));
            }
            elements |= ElementFlag(effect.StatusRecipe?.NaturalExpiryAttack?.Element ?? ElementId.None);
            elements |= ElementFlag(effect.StatusRecipe?.Retaliation?.Element ?? ElementId.None);
            elements |= ElementFlag(effect.Summon?.TurnEndAttack?.Element ?? ElementId.None);
            return elements;
        }

        private static int ElementFlag(ElementId element) => element == ElementId.None ? 0 : 1 << (int)element;

        private static double DamagePotential(EffectDefinition effect, StatBlock stats)
        {
            if (effect == null) return 0;
            var value = DamagePotentialForOperation(effect, stats);
            if (effect.Sequence != null)
                foreach (var step in effect.Sequence) value += DamagePotentialForOperation(step?.Effect, stats);
            return value;
        }

        private static double DamagePotentialForOperation(EffectOperationDefinition effect, StatBlock stats)
        {
            if (effect == null || effect.Kind != EffectKind.Damage) return 0;
            var damage = effect.DamageRecipe;
            var basis = (damage?.Scaling ?? effect.Scaling) switch
            {
                StatScaling.Defense => stats.Defense,
                StatScaling.MaxHealth => stats.MaxHealth,
                StatScaling.SpecificStat => stats.Get(damage?.ScalingStat ?? effect.ScalingStat),
                StatScaling.Fixed => damage?.FixedAmount ?? effect.Magnitude,
                _ => stats.Attack
            };
            var scope = effect.Target == EffectTargetScope.AllEnemies ? 1.50 : 1;
            return Math.Max(0, basis) * Math.Max(0, damage?.CoefficientBp ?? effect.CoefficientBp) / 10000d * scope;
        }

        private static double SupportPotential(EffectDefinition effect)
        {
            if (effect == null) return 0;
            var result = SupportForOperation(effect);
            if (effect.Sequence != null)
                foreach (var step in effect.Sequence) result = Math.Max(result, SupportForOperation(step?.Effect));
            return result;
        }

        private static double SupportForOperation(EffectOperationDefinition effect)
        {
            if (effect == null) return 0;
            if (effect.Kind == EffectKind.Heal || effect.Kind == EffectKind.Cleanse || effect.Kind == EffectKind.RemoveStance)
                return effect.Target == EffectTargetScope.AllAllies || effect.Target == EffectTargetScope.AllEnemies ? .95 : .65;
            var recipe = effect.StatusRecipe;
            if (recipe == null || string.IsNullOrEmpty(recipe.Id) || recipe.StructuralEntityMarker) return 0;
            if (recipe.Taunt || recipe.CounterEnabled || (recipe.Behavior & StatusBehavior.Stance) != 0) return .8;
            if (recipe.Polarity == StatusPolarity.Buff || recipe.DisableMask != CardCategoryMask.None) return .55;
            return 0;
        }

        private static CardCategoryMask CategoryMask(CardCategory category) => category switch
        {
            CardCategory.Attack => CardCategoryMask.Attack,
            CardCategory.AttackDebuff => CardCategoryMask.Debuff,
            CardCategory.Buff => CardCategoryMask.Buff,
            CardCategory.Debuff => CardCategoryMask.Debuff,
            CardCategory.Recovery => CardCategoryMask.Recovery,
            CardCategory.Stance => CardCategoryMask.Stance,
            _ => CardCategoryMask.None
        };
    }
}
