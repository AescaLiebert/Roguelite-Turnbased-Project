using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    /// <summary>Facts available to card and passive conditions. It contains IDs and resolved outcomes, never presentation state.</summary>
    public sealed partial class CardEffectContext
    {
        public BattleState Battle;
        public FighterState EffectOwner;
        public FighterState Actor;
        public FighterState SelectedTarget;
        /// <summary>Original attack target, retained when a sequence operation applies to another recipient.</summary>
        public FighterState ActionTarget;
        public string RootActionId;
        public string SkillId;
        public int UltimateTier;
        public CardEffectTiming Phase;
        public EffectProvenance Provenance;
        public CardCategory CardCategory;
        public int CardRank;
        public bool IsUltimate;
        public bool WasCritical;
        /// <summary>Owner Crit Chance used for the critical hit that unlocked this sequence, before target resistance.</summary>
        public int? ActionCritChanceBp;
        public bool WasBlocked;
        /// <summary>The primary attack landed positive damage against an advantage target in this action.</summary>
        public bool ActionHitAttributeAdvantage;
        public int HitIndex;
        public int HitCount;
        public bool IsFinalHit;
        public int ActualHealthDamage;
        public int ActualShieldDamage;
        public DamageFamily DamageFamily;
        public StatBlock SourceStatsOverride;
        // Opt-in observer used only by diagnostics. It does not enter battle authority.
        public List<PassiveConditionTrace> ConditionTrace;
    }

    public sealed class ResolvedCardEffect
    {
        public CardEffectOperationDefinition Operation;
        public FighterState Target;
    }

    /// <summary>Resolves ordered recipe operations and ownership-aware conditions without mutating battle state.</summary>
    public static class CardEffectSystem
    {
        public static List<ResolvedCardEffect> ResolveWindow(CardEffectRecipeDefinition recipe,
            CardEffectWindow window, CardEffectContext context)
        {
            var result = new List<ResolvedCardEffect>();
            if (recipe?.Operations == null || context?.Battle == null || context.Actor == null) return result;
            var operations = new List<CardEffectOperationDefinition>();
            foreach (var operation in recipe.Operations)
                if (operation != null && operation.Window == window) operations.Add(operation);
            operations.Sort((left, right) => left.Order != right.Order
                ? left.Order.CompareTo(right.Order) : string.CompareOrdinal(left.Id, right.Id));

            foreach (var operation in operations)
                foreach (var target in operation.Kind == CardEffectOperationKind.Summon ||
                    operation.Kind == CardEffectOperationKind.ApplyField
                    ? new List<FighterState> { context.EffectOwner ?? context.Actor }
                    : operation.TargetQuery != null ? TargetQuerySystem.Resolve(operation.TargetQuery, context) : ResolveTargets(operation.Target, context))
                    if (AllConditionsPass(operation.Conditions, context, target))
                        result.Add(new ResolvedCardEffect { Operation = operation.Clone(), Target = target });
            return result;
        }

        public static bool ConditionsPass(List<EffectConditionDefinition> conditions,
            CardEffectContext context, FighterState target) => AllConditionsPass(conditions, context, target);

        public static int ResolveValue(EffectValueDefinition value, CardEffectContext context, FighterState target)
        {
            if (value == null) return 0;
            long basis = value.Source switch
            {
                EffectValueSource.ActualHealthDamage => context?.ActualHealthDamage ?? 0,
                EffectValueSource.ActualShieldDamage => context?.ActualShieldDamage ?? 0,
                EffectValueSource.SourceAttack => context?.SourceStatsOverride != null
                    ? context.SourceStatsOverride.Attack
                    : (context?.Actor == null ? 0 : StatusSystem.GetEffectiveStats(context.Actor).Attack),
                EffectValueSource.TargetMaxHealth => target == null ? 0 : StatusSystem.GetEffectiveStats(target).MaxHealth,
                EffectValueSource.TargetMissingHealth => target == null ? 0 :
                    Math.Max(0, StatusSystem.GetEffectiveStats(target).MaxHealth - target.Health),
                _ => value.FixedAmount
            };
            var resolved = Math.Max(0L, basis) * Math.Max(0, value.CoefficientBp) / 10000;
            var valueOwner = context?.EffectOwner ?? context?.Actor;
            if (value.AdditiveSourceStatCoefficientBp > 0 && (context?.SourceStatsOverride != null || valueOwner != null))
            {
                var statValue = context?.SourceStatsOverride != null
                    ? context.SourceStatsOverride.Get(value.AdditiveSourceStat)
                    : StatusSystem.GetEffectiveStats(valueOwner).Get(value.AdditiveSourceStat);
                resolved += (long)Math.Max(0, statValue) * value.AdditiveSourceStatCoefficientBp / 10000;
            }
            if (value.UseMultiplyByOwnerStat && (context?.SourceStatsOverride != null || valueOwner != null))
            {
                var multStat = context?.SourceStatsOverride != null
                    ? context.SourceStatsOverride.Get(value.MultiplyByOwnerStat)
                    : StatusSystem.GetEffectiveStats(valueOwner).Get(value.MultiplyByOwnerStat);
                var factorBp = Math.Max(0L, (long)value.MultiplyByOwnerStatBaseBp + Math.Max(0, multStat));
                resolved = resolved * factorBp / 10000;
            }
            return (int)Math.Min(Math.Max(0, value.MaximumAmount), Math.Min(int.MaxValue, resolved));
        }

        public static DamagePacket CreateDamagePacket(DamageEffectRecipe recipe, FighterState source,
            FighterState target, AttackEffectRecipeDefinition attackEffect = null, BattleState battle = null)
        {
            if (recipe == null) throw new ArgumentNullException(nameof(recipe));
            var calculation = AttackEffectSystem.Prepare(attackEffect, battle, source, target, recipe.Family, dotType: recipe.DotType);
            return CreateDamagePacket(recipe, calculation, source, target);
        }

        internal static DamagePacket CreateDamagePacket(DamageEffectRecipe recipe, AttackEffectCalculation calculation,
            FighterState source = null, FighterState target = null)
        {
            var useTarget = recipe.StatSource == DamageStatSource.Target || recipe.ScaleFromTargetMaxHealth;
            var stats = useTarget ? calculation.Defender : calculation.Attacker;
            var scaling = recipe.ScaleFromTargetMaxHealth ? StatScaling.MaxHealth : recipe.Scaling;
            var baseAmount = scaling switch
            {
                StatScaling.Attack => stats.Attack,
                StatScaling.Defense => stats.Defense,
                StatScaling.MaxHealth => stats.MaxHealth,
                StatScaling.CurrentHealth => Math.Max(0, (useTarget ? target : source)?.Health ?? 0),
                StatScaling.MissingHealth => Math.Max(0, stats.MaxHealth - ((useTarget ? target : source)?.Health ?? 0)),
                StatScaling.SpecificStat => stats.Get(recipe.ScalingStat),
                _ => recipe.FixedAmount
            };
            var policy = calculation.Policy;
            policy.CannotCrit |= recipe.CannotCrit || recipe.Family == DamageFamily.Additional;
            policy.CannotBlock |= recipe.CannotBlock || recipe.Family == DamageFamily.Additional;
            CombatPolicySystem.ApplyProfile(policy, recipe.Profile);
            return new DamagePacket { BaseAmount = Math.Max(0, baseAmount),
                CoefficientBp = Math.Max(0, recipe.CoefficientBp), KeywordFactorBp = Math.Max(0,
                    (int)Math.Min(int.MaxValue, (long)recipe.KeywordFactorBp * calculation.KeywordFactorBp / 10000)),
                Policy = policy };
        }

        private static bool AllConditionsPass(List<EffectConditionDefinition> conditions,
            CardEffectContext context, FighterState target)
        {
            if (conditions == null) return true;
            foreach (var condition in conditions)
            {
                if (condition == null) continue;
                if (!EvaluateCondition(condition, context, target)) return false;
            }
            return true;
        }

        private static bool EvaluateCondition(EffectConditionDefinition condition, CardEffectContext context,
            FighterState target)
        {
            if (condition == null) return true;
            bool passed;
            int? observed = null;
            var evaluatedChildren = 0;
            switch (condition.Logic)
            {
                case ConditionLogic.All:
                    passed = true;
                    if (condition.Children != null)
                        foreach (var child in condition.Children)
                        {
                            evaluatedChildren++;
                            if (!EvaluateCondition(child, context, target)) { passed = false; break; }
                        }
                    break;
                case ConditionLogic.Any:
                    passed = false;
                    if (condition.Children != null)
                        foreach (var child in condition.Children)
                        {
                            evaluatedChildren++;
                            if (EvaluateCondition(child, context, target)) { passed = true; break; }
                        }
                    break;
                case ConditionLogic.Not:
                    evaluatedChildren = condition.Children?.Count > 0 ? 1 : 0;
                    passed = condition.Children == null || condition.Children.Count == 0 ||
                        !EvaluateCondition(condition.Children[0], context, target);
                    break;
                default:
                    passed = Evaluate(condition, context, target, out observed);
                    break;
            }
            passed = condition.Negate ? !passed : passed;
            if (context?.ConditionTrace != null)
            {
                var declared = condition.Children?.Count ?? 0;
                var explanation = condition.Logic == ConditionLogic.Leaf
                    ? observed.HasValue ? condition.Kind + ": observed " + observed.Value + ", threshold " + condition.Threshold + " → " + passed
                        : condition.Kind + " → " + passed
                    : condition.Logic + ": " + evaluatedChildren + "/" + declared + " children evaluated" +
                        (evaluatedChildren < declared ? " (short-circuited)" : "") + " → " + passed;
                context.ConditionTrace.Add(new PassiveConditionTrace { NodeId = condition.StudioNodeId,
                    Logic = condition.Logic.ToString(), Kind = condition.Kind.ToString(), Passed = passed,
                    HasObservedValue = observed.HasValue, ObservedValue = observed ?? 0, Threshold = condition.Threshold,
                    EvaluatedChildren = evaluatedChildren, DeclaredChildren = declared, Explanation = explanation });
            }
            return passed;
        }

        private static bool Evaluate(EffectConditionDefinition condition, CardEffectContext context,
            FighterState target, out int? observed)
        {
            observed = null;
            var source = context.Actor;
            var subject = ResolveSubject(condition.Subject, context, target);
            switch (condition.Kind)
            {
                case EffectConditionKind.Always: return true;
                case EffectConditionKind.TargetHasShield: return StatusSystem.HasShield(context.Battle, subject);
                case EffectConditionKind.ActorAttackedTargetEarlierThisTurn:
                    return TurnLedger.AttackedTargetEarlierThisTurn(context.Battle, source, EventTarget(context), context.RootActionId);
                case EffectConditionKind.TargetHasElementalAura:
                    return Enum.TryParse<ElementId>(condition.StringValue, true, out var aura) &&
                        aura != ElementId.None && subject?.ElementStatuses?.Has(aura) == true;
                case EffectConditionKind.TeamHasField:
                {
                    var field = BattleFieldSystem.ActiveFieldFor(context.Battle, subject ?? context.EffectOwner ?? source);
                    if (field == null) return false;
                    return string.IsNullOrWhiteSpace(condition.StringValue) ||
                        string.Equals(field.Definition?.Id, condition.StringValue, StringComparison.Ordinal);
                }
                case EffectConditionKind.SourceHasStatusTag:
                    return StatusSystem.Count(source, requiredTag: condition.Tag) >= Math.Max(1, condition.Threshold);
                case EffectConditionKind.TargetHasStatusTag:
                    return StatusSystem.Count(subject, requiredTag: condition.Tag) >= Math.Max(1, condition.Threshold);
                case EffectConditionKind.TargetHasBuff:
                    return StatusSystem.Count(subject, StatusPolarity.Buff) >= Math.Max(1, condition.Threshold);
                case EffectConditionKind.TargetHasDebuff:
                    return StatusSystem.Count(subject, StatusPolarity.Debuff) >= Math.Max(1, condition.Threshold);
                case EffectConditionKind.TargetHasRecipe:
                    return StatusSystem.Count(subject, recipeId: condition.RecipeId) >= Math.Max(1, condition.Threshold);
                case EffectConditionKind.TargetHasRecipeFromEffectOwner:
                    return StatusSystem.HasRecipeFromSource(subject, condition.RecipeId,
                        (context.EffectOwner ?? context.Actor)?.Id);
                case EffectConditionKind.ActorIsEffectOwner:
                    return context.EffectOwner != null && context.Actor.Id == context.EffectOwner.Id;
                case EffectConditionKind.ActorIsAllyOfEffectOwner:
                    return context.EffectOwner != null && context.Actor.Id != context.EffectOwner.Id &&
                        context.Actor.Side == context.EffectOwner.Side;
                case EffectConditionKind.ActorIsEnemyOfEffectOwner:
                    return context.EffectOwner != null && context.Actor.Side != context.EffectOwner.Side;
                case EffectConditionKind.TargetAttributeIs:
                    return MatchesContentId(subject?.Definition?.AttributeId, condition.StringValue, "attribute.");
                case EffectConditionKind.ActorHasAttributeAdvantage:
                    return subject != null && AttributeRules.GetAffinity(source?.Definition?.AttributeId,
                        subject.Definition?.AttributeId) == AttributeAffinity.Advantage;
                case EffectConditionKind.ActionHitAttributeAdvantage: return context.ActionHitAttributeAdvantage;
                case EffectConditionKind.ActorHasAttributeDisadvantage:
                    return subject != null && AttributeRules.GetAffinity(source?.Definition?.AttributeId,
                        subject.Definition?.AttributeId) == AttributeAffinity.Disadvantage;
                case EffectConditionKind.WasCritical: return context.WasCritical;
                case EffectConditionKind.WasBlocked: return context.WasBlocked;
                case EffectConditionKind.SourceGaugeAtLeast:
                    observed = source.PowerGauge;
                    return observed.Value >= condition.Threshold;
                case EffectConditionKind.TargetGaugeAtLeast: return subject != null && subject.PowerGauge >= condition.Threshold;
                case EffectConditionKind.SourceHealthAtMost:
                    observed = HealthRatioBp(source);
                    return observed.Value <= condition.Threshold;
                case EffectConditionKind.TargetHealthAtMost: return HealthRatioBp(subject) <= condition.Threshold;
                case EffectConditionKind.CounterAtLeast:
                {
                    var owner = context.EffectOwner ?? source;
                    observed = CharacterPassiveRuntime.Counter(owner,
                        FirstValue(condition.StringValue, condition.Tag, condition.RecipeId));
                    return observed >= condition.ResolveThreshold(owner?.Level ?? 1);
                }
                case EffectConditionKind.ResourceEnteredAtLeast:
                case EffectConditionKind.ResourceExitedBelow:
                {
                    observed = context.ResourceValue;
                    if (context.EventFact?.Kind != PassiveEventKind.ResourceChanged ||
                        !string.IsNullOrEmpty(condition.StringValue) && condition.StringValue != context.ResourceKey) return false;
                    var threshold = condition.ResolveThreshold((context.EffectOwner ?? source)?.Level ?? 1);
                    return condition.Kind == EffectConditionKind.ResourceEnteredAtLeast
                        ? TurnLedger.CrossedAtLeast(context.PreviousResourceValue, context.ResourceValue, threshold)
                        : TurnLedger.CrossedBelow(context.PreviousResourceValue, context.ResourceValue, threshold);
                }
                case EffectConditionKind.RemovedLayersAtLeast:
                    observed = context.RemovedStatus?.RemovedLayers ?? 0;
                    return context.RemovedStatus != null && (string.IsNullOrEmpty(condition.RecipeId) ||
                        condition.RecipeId == context.RemovedStatus.Status?.RecipeId) && observed >= condition.Threshold;
                case EffectConditionKind.RemovedStatusFromEffectOwner:
                    return context.RemovedStatus?.Status != null &&
                        context.RemovedStatus.Status.SourceFighterId == (context.EffectOwner ?? source)?.Id;
                case EffectConditionKind.BindingValueAtLeast:
                    observed = context.Values.TryGetValue(condition.StringValue ?? "", out var bound) ? bound : 0;
                    return observed >= condition.Threshold;
                case EffectConditionKind.OwnerCardsPlayedThisTurnAtLeast:
                    observed = TurnLedger.CardsPlayedDuringCurrentOwnerTurn(context.Battle, context.EffectOwner ?? source);
                    return observed >= condition.Threshold;
                case EffectConditionKind.OwnerCardsPlayedPreviousTurnAtLeast:
                    observed = TurnLedger.CardsPlayedDuringPreviousOwnerTurn(context.Battle, context.EffectOwner ?? source);
                    return observed >= condition.Threshold;
                case EffectConditionKind.OwnerLevelAtLeast:
                    observed = (context.EffectOwner ?? source)?.Level ?? 0;
                    return observed >= condition.Threshold;
                case EffectConditionKind.OwnerTierAtLeast:
                    observed = (context.EffectOwner ?? source)?.ConstellationTier ?? 0;
                    return observed >= condition.Threshold;
                case EffectConditionKind.CardRankAtLeast:
                    observed = context.CardRank;
                    return observed >= condition.Threshold;
                case EffectConditionKind.TargetTraitIs:
                    return subject?.HasTrait(FirstValue(condition.StringValue, condition.Tag)) == true;
                case EffectConditionKind.TargetSeriesIs:
                    return MatchesContentId(subject?.Definition?.SeriesId,
                        FirstValue(condition.StringValue, condition.Tag), "series.");
                case EffectConditionKind.TargetFamilyIs:
                    return MatchesContentId(subject?.Definition?.FamilyId,
                        FirstValue(condition.StringValue, condition.Tag), "family.");
                case EffectConditionKind.RosterCountAtLeast:
                    observed = RosterCount(context, condition);
                    return observed.Value >= Math.Max(1, condition.Threshold);
                case EffectConditionKind.TargetIsAlive:
                    return subject != null && subject.IsAlive && subject.Health > 0;
                case EffectConditionKind.TargetIsLowestHealthEnemy:
                    return IsLowestHealthEnemy(context?.Battle, source, subject);
                case EffectConditionKind.ActorWasNotDamagedSincePreviousTurnStart:
                    return !WasDamagedSincePreviousTeamTurnStart(context?.Battle, source);
                case EffectConditionKind.ActorWasDamagedDuringPreviousEnemyTurn:
                    return WasDamagedDuringPreviousEnemyTurn(context?.Battle, source);
                case EffectConditionKind.ActorWasNotDamagedDuringPreviousEnemyTurn:
                    return !WasDamagedDuringPreviousEnemyTurn(context?.Battle, source);
                case EffectConditionKind.OwnerHasHighestCombatClass:
                    return OwnerHasHighestCombatClass(context?.Battle, context?.EffectOwner ?? source, out observed);
                case EffectConditionKind.TeamElementalAuraCountAtLeast:
                    observed = CountTeamElementalAura(context, condition);
                    return observed.Value >= Math.Max(1, condition.Threshold);
                case EffectConditionKind.AllAlliesMatchFilter:
                    return AllAlliesMatchFilter(context, condition);
                case EffectConditionKind.TeamCombatClassHigherThanEnemy:
                    return CompareTeamCombatClass(context?.Battle, context?.EffectOwner ?? source, higher: true, out observed);
                case EffectConditionKind.TeamCombatClassLowerThanEnemy:
                    return CompareTeamCombatClass(context?.Battle, context?.EffectOwner ?? source, higher: false, out observed);
                case EffectConditionKind.AllEnemiesHaveElementalAura:
                    return AllEnemiesHaveElementalAura(context?.Battle, context?.EffectOwner ?? source, condition.StringValue);
                case EffectConditionKind.TargetHasDamageTakenDebuff:
                    return HasDamageTakenDebuff(subject);
                default: return false;
            }
        }

        private static FighterState ResolveSubject(ConditionSubject selection, CardEffectContext context,
            FighterState operationTarget)
        {
            return selection switch
            {
                ConditionSubject.Owner => context?.EffectOwner ?? context?.Actor,
                ConditionSubject.Actor => context?.Actor,
                ConditionSubject.EventTarget => EventTarget(context),
                _ => operationTarget
            };
        }

        private static bool OwnerHasHighestCombatClass(BattleState battle, FighterState owner, out int? observed)
        {
            observed = null;
            if (battle == null || owner == null || !owner.IsAlive || owner.Health <= 0 || owner.IsReserve) return false;
            var ownerCc = owner.Stats?.CombatClass ?? 0;
            observed = ownerCc;
            var maxCc = ownerCc;
            foreach (var team in new[] { battle.Player, battle.Opponent })
                foreach (var fighter in team.Fighters)
                    if (fighter != null && fighter.IsAlive && fighter.Health > 0 && !fighter.IsReserve)
                        maxCc = Math.Max(maxCc, fighter.Stats?.CombatClass ?? 0);
            return ownerCc > 0 && ownerCc >= maxCc;
        }

        private static bool CompareTeamCombatClass(BattleState battle, FighterState owner, bool higher, out int? observed)
        {
            observed = null;
            if (battle == null || owner == null) return false;
            long ownCc = 0, enemyCc = 0;
            foreach (var fighter in battle.Team(owner.Side).Fighters)
                if (fighter != null) ownCc += Math.Max(0, fighter.Stats?.CombatClass ?? 0);
            foreach (var fighter in battle.OtherTeam(owner.Side).Fighters)
                if (fighter != null) enemyCc += Math.Max(0, fighter.Stats?.CombatClass ?? 0);
            observed = (int)Math.Min(int.MaxValue, ownCc);
            return higher ? ownCc > enemyCc : ownCc < enemyCc;
        }

        private static bool AllEnemiesHaveElementalAura(BattleState battle, FighterState owner, string elementName)
        {
            if (battle == null || owner == null || !Enum.TryParse<ElementId>(elementName, true, out var aura) ||
                aura < ElementId.Pyro || aura > ElementId.Dendro) return false;
            var enemies = battle.OtherTeam(owner.Side).LivingActive();
            if (enemies == null || enemies.Count == 0) return false;
            foreach (var enemy in enemies)
                if (enemy == null || enemy.ElementStatuses?.Has(aura) != true) return false;
            return true;
        }

        private static bool HasDamageTakenDebuff(FighterState subject)
        {
            if (subject?.Statuses?.Instances == null) return false;
            foreach (var status in subject.Statuses.Instances)
            {
                if (status?.Recipe == null || status.Recipe.Polarity != StatusPolarity.Debuff || status.Recipe.Modifiers == null) continue;
                foreach (var modifier in status.Recipe.Modifiers)
                    if (modifier != null && modifier.ResolvedTarget == ModifierTarget.DamageTaken && modifier.Amount > 0)
                        return true;
            }
            return false;
        }

        private static int CountTeamElementalAura(CardEffectContext context, EffectConditionDefinition condition)
        {
            if (context?.Battle == null || !Enum.TryParse<ElementId>(condition.StringValue, true, out var aura) ||
                aura < ElementId.Pyro || aura > ElementId.Dendro) return 0;
            var owner = context.EffectOwner ?? context.Actor;
            var relation = condition.RosterFilter?.Relation ?? PassiveRelation.Enemies;
            var includeReserve = condition.RosterFilter?.IncludeReserve == true;
            var count = 0;
            foreach (var team in new[] { context.Battle.Player, context.Battle.Opponent })
                foreach (var fighter in team.Fighters)
                {
                    if (fighter == null || !fighter.IsAlive || fighter.Health <= 0 || (!includeReserve && fighter.IsReserve)) continue;
                    var related = relation == PassiveRelation.Any || owner != null &&
                        (relation == PassiveRelation.Self ? fighter.Id == owner.Id :
                         relation == PassiveRelation.Allies ? fighter.Side == owner.Side : fighter.Side != owner.Side);
                    if (related && fighter.ElementStatuses?.Has(aura) == true) count++;
                }
            return count;
        }

        private static bool AllAlliesMatchFilter(CardEffectContext context, EffectConditionDefinition condition)
        {
            if (context?.Battle == null) return false;
            var owner = context.EffectOwner ?? context.Actor;
            if (owner == null) return false;
            var team = context.Battle.Team(owner.Side);
            if (team?.Fighters == null || team.Fighters.Count == 0) return false;
            var filter = condition.RosterFilter ?? new PassiveTargetFilter { Relation = PassiveRelation.Allies, IncludeOwner = true, IncludeReserve = true };
            var checkedCount = 0;
            foreach (var fighter in team.Fighters)
            {
                if (fighter == null) continue;
                if (!condition.InitialRoster && (!fighter.IsAlive || fighter.Health <= 0)) continue;
                if (!filter.IncludeReserve && fighter.IsReserve) continue;
                if (!filter.IncludeOwner && fighter.Id == owner.Id) continue;
                checkedCount++;
                if (!string.IsNullOrEmpty(filter.AttributeId) && fighter.Definition?.AttributeId != filter.AttributeId ||
                    !string.IsNullOrEmpty(filter.SeriesId) && fighter.Definition?.SeriesId != filter.SeriesId ||
                    !string.IsNullOrEmpty(filter.FamilyId) && fighter.Definition?.FamilyId != filter.FamilyId ||
                    !string.IsNullOrEmpty(filter.TraitId) && !fighter.HasTrait(filter.TraitId) ||
                    filter.RarityIds != null && filter.RarityIds.Count > 0 &&
                        !filter.RarityIds.Exists(r => string.Equals(r, fighter.Definition?.RarityId, StringComparison.OrdinalIgnoreCase)))
                    return false;
            }
            return checkedCount > 0;
        }

        private static bool IsLowestHealthEnemy(BattleState battle, FighterState actor, FighterState target)
        {
            if (battle == null || actor == null || target == null || target.Side == actor.Side ||
                !target.IsAlive || target.Health <= 0) return false;
            var enemies = battle.OtherTeam(actor.Side).LivingActive();
            if (enemies == null || enemies.Count == 0) return false;
            var lowestHealth = int.MaxValue;
            foreach (var enemy in enemies)
                if (enemy != null && enemy.IsAlive && enemy.Health > 0)
                    lowestHealth = Math.Min(lowestHealth, enemy.Health);
            return target.Health == lowestHealth;
        }

        private static string FirstValue(params string[] values)
        {
            foreach (var value in values)
                if (!string.IsNullOrWhiteSpace(value)) return value;
            return string.Empty;
        }

        private static bool MatchesContentId(string actual, string authored, string prefix)
        {
            if (string.IsNullOrWhiteSpace(actual) || string.IsNullOrWhiteSpace(authored)) return false;
            var expected = authored.Trim();
            if (!expected.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) expected = prefix + expected;
            return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        }

        private static int RosterCount(CardEffectContext context, EffectConditionDefinition condition)
        {
            if (context?.Battle == null) return 0;
            var owner = context.EffectOwner ?? context.Actor;
            var filter = condition.RosterFilter ?? new PassiveTargetFilter { Relation = PassiveRelation.Any };
            var count = 0;
            CountRoster(context.Battle.Player, owner, filter, condition.InitialRoster, ref count);
            CountRoster(context.Battle.Opponent, owner, filter, condition.InitialRoster, ref count);
            return count;
        }

        private static void CountRoster(BattleTeamState team, FighterState owner, PassiveTargetFilter filter,
            bool initialRoster, ref int count)
        {
            if (team?.Fighters == null) return;
            foreach (var fighter in team.Fighters)
            {
                if (fighter == null || !initialRoster && (!fighter.IsAlive || fighter.Health <= 0) ||
                    !filter.IncludeReserve && fighter.IsReserve || !filter.IncludeOwner && fighter.Id == owner?.Id)
                    continue;
                var related = filter.Relation == PassiveRelation.Any || owner != null &&
                    (filter.Relation == PassiveRelation.Self ? fighter.Id == owner.Id :
                     filter.Relation == PassiveRelation.Allies ? fighter.Side == owner.Side : fighter.Side != owner.Side);
                if (!related || !string.IsNullOrEmpty(filter.AttributeId) && fighter.Definition?.AttributeId != filter.AttributeId ||
                    !string.IsNullOrEmpty(filter.SeriesId) && fighter.Definition?.SeriesId != filter.SeriesId ||
                    !string.IsNullOrEmpty(filter.FamilyId) && fighter.Definition?.FamilyId != filter.FamilyId ||
                    !string.IsNullOrEmpty(filter.TraitId) && !fighter.HasTrait(filter.TraitId) ||
                    filter.RarityIds != null && filter.RarityIds.Count > 0 &&
                        !filter.RarityIds.Exists(r => string.Equals(r, fighter.Definition?.RarityId, StringComparison.OrdinalIgnoreCase)))
                    continue;
                count++;
            }
        }

        private static bool WasDamagedSincePreviousTeamTurnStart(BattleState battle, FighterState actor)
        {
            if (battle?.Events == null || actor == null) return false;
            var sideKey = actor.Side.ToString();
            var foundCurrentStart = false;
            for (var i = battle.Events.Count - 1; i >= 0; i--)
            {
                var item = battle.Events[i];
                if (item == null) continue;
                if (item.Kind == BattleEventKind.TurnStarted && item.SourceId == sideKey)
                {
                    if (foundCurrentStart) break;
                    foundCurrentStart = true;
                    continue;
                }
                if (foundCurrentStart && item.Kind == BattleEventKind.DamageApplied && item.TargetId == actor.Id && item.Amount > 0)
                    return true;
            }
            return false;
        }

        private static bool WasDamagedDuringPreviousEnemyTurn(BattleState battle, FighterState actor)
        {
            if (battle?.Events == null || actor == null) return false;
            var enemySideKey = (actor.Side == TeamSide.Player ? TeamSide.Opponent : TeamSide.Player).ToString();
            var endIndex = -1;
            for (var i = battle.Events.Count - 1; i >= 0; i--)
            {
                var item = battle.Events[i];
                if (item?.Kind == BattleEventKind.TurnEnded && item.SourceId == enemySideKey)
                { endIndex = i; break; }
            }
            if (endIndex < 0) return false;
            for (var i = endIndex - 1; i >= 0; i--)
            {
                var item = battle.Events[i];
                if (item?.Kind != BattleEventKind.TurnStarted || item.SourceId != enemySideKey) continue;
                for (var j = i + 1; j < endIndex; j++)
                    if (battle.Events[j]?.Kind == BattleEventKind.DamageApplied &&
                        battle.Events[j].TargetId == actor.Id && battle.Events[j].Amount > 0)
                        return true;
                return false;
            }
            return false;
        }

        internal static List<FighterState> ResolveTargets(EffectTargetScope scope, CardEffectContext context)
        {
            var result = new List<FighterState>();
            var actorTeam = context.Battle.Team(context.Actor.Side);
            var enemyTeam = context.Battle.OtherTeam(context.Actor.Side);
            switch (scope)
            {
                case EffectTargetScope.Self: AddAlive(result, context.Actor); break;
                case EffectTargetScope.SelectedEnemy:
                    if (context.SelectedTarget != null && context.SelectedTarget.Side != context.Actor.Side)
                        AddAlive(result, context.SelectedTarget);
                    break;
                case EffectTargetScope.SelectedAlly:
                    if (context.SelectedTarget != null && context.SelectedTarget.Side == context.Actor.Side)
                        AddAlive(result, context.SelectedTarget);
                    break;
                case EffectTargetScope.AllEnemies: AddAllActive(result, enemyTeam); break;
                case EffectTargetScope.AllAllies: AddAllActive(result, actorTeam); break;
                case EffectTargetScope.TriggerActor: AddAlive(result, context.Actor); break;
                case EffectTargetScope.TriggerTarget: AddAlive(result, EventTarget(context)); break;
                case EffectTargetScope.OperationTarget: AddAlive(result, context.SelectedTarget); break;
                case EffectTargetScope.StatusOwner: AddAlive(result, context.EffectOwner); break;
            }
            return result;
        }

        private static void AddAllActive(List<FighterState> result, BattleTeamState team)
        {
            if (team == null) return;
            foreach (var fighter in team.LivingActive()) result.Add(fighter);
        }

        public static FighterState EventTarget(CardEffectContext context)
        {
            var id = context?.EventFact?.TargetId;
            if (string.IsNullOrEmpty(id)) return context?.ActionTarget ?? context?.SelectedTarget;
            return context.Battle?.Player.FindFighter(id) ?? context.Battle?.Opponent.FindFighter(id);
        }

        private static void AddAlive(List<FighterState> result, FighterState fighter)
        {
            if (fighter != null && fighter.IsAlive) result.Add(fighter);
        }

        private static int HealthRatioBp(FighterState fighter)
        {
            var maxHealth = fighter == null ? 0 : Math.Max(1, StatusSystem.GetEffectiveStats(fighter).MaxHealth);
            return fighter == null ? 0 : (int)Math.Max(0L, Math.Min(10000L, (long)fighter.Health * 10000 / maxHealth));
        }
    }
}
