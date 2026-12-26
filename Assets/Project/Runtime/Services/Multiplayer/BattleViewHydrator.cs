using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation.Content;

namespace FightingAllstar.Services.Multiplayer
{
    /// <summary>
    /// Converts a server-redacted recipient BattleView into a local-perspective BattleState so all existing
    /// 3D presentation, camera, VFX, and PlanDraft systems render OwnTeam on Hero anchors and OpponentTeam on Enemy anchors.
    /// </summary>
    public static class BattleViewHydrator
    {
        public const string HiddenCardPrefix = "hidden:";

        private static Dictionary<string, CharacterDefinition> _definitionCache;
        private static Dictionary<string, StatusRecipeDefinition> _statusRecipeCache;

        public static bool IsHiddenPlaceholderCard(CardState card) =>
            card != null && !string.IsNullOrEmpty(card.Id) &&
            card.Id.StartsWith(HiddenCardPrefix, StringComparison.Ordinal);

        public static void InvalidateCatalogCache() => _definitionCache = null;

        public static BattleState ToLocalBattleState(BattleView view,
            Func<string, CharacterDefinition> definitionResolver = null)
        {
            if (view == null) throw new ArgumentNullException(nameof(view));

            var recipientSide = ParseSide(view.RecipientSide, TeamSide.Player);
            var state = new BattleState
            {
                ElementalSchemaVersion = view.ElementalSchemaVersion,
                ElementalRules = ElementalRuleSet.CreateDefault(),
                MatchId = view.MatchId,
                Revision = view.Revision,
                TurnNumber = view.TurnNumber,
                CompletedTurnCount = view.CompletedTurnCount,
                ActingSide = ToLocalSide(view.ActingSide, recipientSide),
                Phase = ParseEnum(view.Phase, BattlePhase.Planning),
                ActionBudget = view.ActionBudget,
                Winner = string.IsNullOrEmpty(view.Winner) ? (TeamSide?)null : ToLocalSide(view.Winner, recipientSide),
                IsDraw = view.IsDraw,
                IsTraining = false,
                Mode = BattleModeMask.PvP
            };

            HydrateTeam(state.Player, view.OwnTeam, TeamSide.Player, includeHand: true, hiddenHandCount: 0, definitionResolver);
            HydrateTeam(state.Opponent, view.OpponentTeam, TeamSide.Opponent, includeHand: false,
                hiddenHandCount: Math.Max(0, view.OpponentHandSize), definitionResolver);

            state.Player.HandCapacity = CardRules.GetHandCapacity(state.Player);
            state.Opponent.HandCapacity = CardRules.GetHandCapacity(state.Opponent);

            if (view.Entities != null)
            {
                foreach (var entityView in view.Entities)
                {
                    if (entityView == null) continue;
                    state.Entities.Add(HydrateEntity(entityView, recipientSide));
                }
            }

            if (view.Events != null)
            {
                foreach (var eventView in view.Events)
                {
                    if (eventView == null) continue;
                    state.Events.Add(HydrateEvent(eventView, recipientSide));
                }
            }

            return state;
        }

        public static List<BattleEvent> ExtractEventsAfter(BattleView view, long afterEventId)
        {
            var result = new List<BattleEvent>();
            if (view?.Events == null) return result;
            var recipientSide = ParseSide(view.RecipientSide, TeamSide.Player);
            foreach (var ev in view.Events)
            {
                if (ev == null || ev.EventId <= afterEventId) continue;
                result.Add(HydrateEvent(ev, recipientSide));
            }
            return result;
        }

        public static EncounterProjection BuildEncounterProjection(BattleState localState)
        {
            var projection = new EncounterProjection { BattleId = localState?.MatchId ?? "online-battle" };
            if (localState == null) return projection;
            PopulateProjectionTeam(localState.Player, projection.PlayerTeam);
            PopulateProjectionTeam(localState.Opponent, projection.EnemyTeam);
            return projection;
        }

        private static void PopulateProjectionTeam(BattleTeamState team, List<EncounterFighterSnapshot> target)
        {
            if (team?.Fighters == null) return;
            foreach (var fighter in team.Fighters)
            {
                if (fighter == null) continue;
                target.Add(new EncounterFighterSnapshot
                {
                    FighterId = fighter.Id,
                    DefinitionId = fighter.Definition?.Id,
                    Definition = fighter.Definition?.Clone(),
                    Stats = fighter.Definition?.BaseStats?.Clone() ?? new StatBlock(),
                    Level = fighter.Level,
                    ConstellationTier = fighter.ConstellationTier,
                    FormationSlot = fighter.FormationSlot,
                    IsReserve = fighter.IsReserve,
                    CurrentHealth = fighter.Health
                });
            }
        }

        private static void HydrateTeam(BattleTeamState team, BattleTeamView source, TeamSide localSide,
            bool includeHand, int hiddenHandCount, Func<string, CharacterDefinition> definitionResolver)
        {
            team.Side = localSide;
            team.ElementalReactionsEnabled = source?.ElementalReactionsEnabled ?? false;
            team.DeployReserveAfterDefeat = true;
            team.ActiveField = HydrateField(source?.ActiveField, localSide);
            team.Fighters.Clear();
            team.Hand.Clear();

            if (source?.Fighters != null)
            {
                foreach (var fv in source.Fighters)
                {
                    if (fv == null) continue;
                    var def = ResolveDefinition(fv.DefinitionId, definitionResolver);
                    def.BaseStats ??= new StatBlock();
                    if (fv.MaxHealth > 0) def.BaseStats.MaxHealth = fv.MaxHealth;

                    var fighter = new FighterState
                    {
                        Id = fv.FighterId,
                        Side = localSide,
                        Definition = def,
                        TeamIndex = fv.TeamIndex,
                        FormationSlot = fv.FormationSlot,
                        IsReserve = fv.IsReserve,
                        IsAlive = fv.IsAlive,
                        Health = fv.Health,
                        Shield = fv.Shield,
                        PowerGauge = fv.PowerGauge,
                        PowerGaugeRemainderBp = fv.PowerGaugeRemainderBp,
                        Level = Math.Max(1, fv.Level)
                    };

                    if (fv.Statuses != null)
                    {
                        foreach (var sv in fv.Statuses)
                        {
                            if (sv == null) continue;
                            var recipe = ResolveStatusRecipe(sv, fv);
                            fighter.Statuses.Instances.Add(new StatusInstance
                            {
                                InstanceId = sv.InstanceId,
                                RecipeId = sv.RecipeId,
                                Recipe = recipe,
                                StackCount = Math.Max(1, sv.StackCount),
                                RemainingDuration = sv.RemainingDuration,
                                EntityInstanceId = sv.LinkedEntityId
                            });
                        }
                    }

                    if (fv.ElementStatuses != null)
                    {
                        foreach (var ev in fv.ElementStatuses)
                        {
                            if (ev == null) continue;
                            fighter.ElementStatuses.Instances.Add(new ElementStatusInstance
                            {
                                InstanceId = ev.InstanceId,
                                Element = ParseEnum(ev.Element, ElementId.None),
                                RemainingDuration = ev.RemainingDuration
                            });
                        }
                    }

                    if (fv.ElementalReactionStatuses != null)
                    {
                        foreach (var rv in fv.ElementalReactionStatuses)
                        {
                            if (rv == null) continue;
                            fighter.ElementStatuses.ReactionStatuses.Add(new ElementalReactionStatusInstance
                            {
                                InstanceId = rv.InstanceId,
                                Reaction = ParseEnum(rv.Reaction, ElementalReactionId.None),
                                RemainingDuration = rv.RemainingDuration
                            });
                        }
                    }

                    team.Fighters.Add(fighter);
                }
            }

            if (includeHand && source?.Hand != null)
            {
                foreach (var cv in source.Hand)
                {
                    if (cv == null) continue;
                    team.Hand.Add(HydrateCard(cv));
                }
            }
            else if (!includeHand && hiddenHandCount > 0)
            {
                var fallbackOwner = team.Fighters.FirstOrDefault(f => f.IsAlive && !f.IsReserve)?.Id
                    ?? team.Fighters.FirstOrDefault()?.Id
                    ?? string.Empty;
                for (var i = 0; i < hiddenHandCount; i++)
                {
                    team.Hand.Add(new CardState
                    {
                        Id = HiddenCardPrefix + i,
                        OwnerFighterId = fallbackOwner,
                        SkillId = string.Empty,
                        Rank = 1,
                        Kind = CardKind.Skill,
                        Category = CardCategory.Attack,
                        EffectCategory = CardCategory.Attack,
                        TargetScope = EffectTargetScope.SelectedEnemy
                    });
                }
            }
        }

        private static CardState HydrateCard(CardView cv)
        {
            return new CardState
            {
                Id = cv.CardId,
                OwnerFighterId = cv.OwnerFighterId,
                SkillId = cv.SkillId,
                Rank = Math.Max(1, cv.Rank),
                Kind = ParseEnum(cv.Kind, CardKind.Skill),
                Category = ParseEnum(cv.Category, CardCategory.Attack),
                EffectCategory = ParseEnum(cv.EffectCategory, ParseEnum(cv.Category, CardCategory.Attack)),
                TargetScope = ParseEnum(cv.TargetScope, EffectTargetScope.SelectedEnemy),
                UltimateTier = cv.UltimateTier
            };
        }

        private static BattleEntityInstance HydrateEntity(BattleEntityView view, TeamSide recipientSide)
        {
            return new BattleEntityInstance
            {
                Id = view.EntityId,
                OwnerFighterId = view.OwnerFighterId,
                MarkerStatusInstanceId = view.MarkerStatusInstanceId,
                Side = ToLocalSide(view.Side, recipientSide),
                SpawnOrder = view.SpawnOrder,
                Capacity = view.Capacity,
                MaximumCapacity = view.MaximumCapacity,
                Definition = new BattleEntityDefinition
                {
                    Id = view.DefinitionId,
                    NameKey = view.Name,
                    Category = ParseEnum(view.Category, BattleEntityCategory.Summon),
                    Placement = ParseEnum(view.Placement, BattleEntityPlacement.OwnerRelativeFixed),
                    PresentationKey = view.PresentationKey
                }
            };
        }

        private static BattleFieldInstance HydrateField(BattleFieldView view, TeamSide localSide)
        {
            if (view == null || string.IsNullOrEmpty(view.FieldId)) return null;
            return new BattleFieldInstance
            {
                Id = view.FieldId,
                OwnerFighterId = view.OwnerFighterId,
                Side = localSide,
                RemainingDuration = view.RemainingDuration,
                Definition = new BattleFieldDefinition
                {
                    Id = view.DefinitionId,
                    NameKey = view.Name,
                    Description = view.Description,
                    PresentationKey = view.PresentationKey,
                    ImmuneStatusTags = view.ImmuneStatusTags == null ? new List<string>() : new List<string>(view.ImmuneStatusTags),
                    ImmuneReactions = view.ImmuneReactions == null
                        ? new List<ElementalReactionId>()
                        : view.ImmuneReactions.Select(r => ParseEnum(r, ElementalReactionId.None)).Where(r => r != ElementalReactionId.None).ToList()
                }
            };
        }

        private static BattleEvent HydrateEvent(BattleEventView view, TeamSide recipientSide)
        {
            var kind = ParseEnum(view.Kind, BattleEventKind.ActionCompleted);
            var sourceId = view.SourceId;
            if ((kind == BattleEventKind.TurnStarted || kind == BattleEventKind.TurnEnded || kind == BattleEventKind.LateGameWarning) &&
                (string.Equals(sourceId, "Player", StringComparison.Ordinal) ||
                 string.Equals(sourceId, "Opponent", StringComparison.Ordinal)))
            {
                sourceId = ToLocalSide(sourceId, recipientSide).ToString();
            }

            var ev = new BattleEvent
            {
                Id = view.EventId,
                Kind = kind,
                SourceId = sourceId,
                TargetId = view.TargetId,
                CardId = view.CardId,
                ConsumedCardId = view.ConsumedCardId,
                DestinationIndex = view.DestinationIndex,
                Timing = ParseEnum(view.Timing, CardEffectTiming.Damaging),
                ResolvedInDraft = view.ResolvedInDraft,
                Card = view.Card == null ? null : HydrateCard(view.Card),
                TargetIds = view.TargetIds == null ? new List<string>() : new List<string>(view.TargetIds),
                Amount = view.Amount,
                FormulaDamage = view.FormulaDamage,
                ConstructAbsorbed = view.ConstructAbsorbed,
                HealthAfter = view.HealthAfter,
                ShieldAfter = view.ShieldAfter,
                ShieldLost = view.ShieldLost,
                EffectiveMaxHealth = view.EffectiveMaxHealth,
                PowerGaugeAfter = view.PowerGaugeAfter,
                PowerGaugeRemainderAfter = view.PowerGaugeRemainderAfter,
                GaugeDeltaBp = view.GaugeDeltaBp,
                RootActionId = view.RootActionId,
                WasCritical = view.WasCritical,
                WasBlocked = view.WasBlocked,
                WasEndured = view.WasEndured,
                WasDamageImmune = view.WasDamageImmune,
                CounterIsTeamWide = view.CounterIsTeamWide,
                CounterAnimation = !string.IsNullOrEmpty(view.CounterAnimationStyle) || !string.IsNullOrEmpty(view.CounterTriggerName)
                    ? new CounterAnimationDefinition
                    {
                        Style = ParseEnum(view.CounterAnimationStyle, CounterAnimationStyle.QuickStrike),
                        TriggerName = string.IsNullOrEmpty(view.CounterTriggerName) ? "Counter" : view.CounterTriggerName,
                        StepIn = view.CounterStepIn
                    }
                    : null,
                Message = view.Message,
                ImpactBatchId = view.ImpactBatchId,
                ImpactOriginId = view.ImpactOriginId,
                SpreadBasisAmount = view.SpreadBasisAmount,
                DamageFamily = ParseEnum(view.DamageFamily, DamageFamily.Normal),
                DotType = ParseEnum(view.DotType, DotType.None),
                Entity = view.Entity == null ? null : HydrateEntity(view.Entity, recipientSide),
                EntityId = view.EntityId,
                EntityOwnerFighterId = view.EntityOwnerFighterId,
                EntityDefinitionId = view.EntityDefinitionId,
                EntityRemovalCause = ParseEnum(view.EntityRemovalCause, BattleEntityRemovalCause.Expired),
                EntityRemainingDuration = view.EntityRemainingDuration,
                FieldId = view.FieldId,
                FieldDefinitionId = view.FieldDefinitionId,
                FieldOwnerFighterId = view.FieldOwnerFighterId,
                FieldRemovalCause = ParseEnum(view.FieldRemovalCause, BattleFieldRemovalCause.Expired),
                EntityOccurrence = view.EntityOccurrence,
                EntityCapacityAfter = view.EntityCapacityAfter,
                EntityMaximumCapacity = view.EntityMaximumCapacity,
                EntityAbsorbedAmount = view.EntityAbsorbedAmount,
                DamageElement = ParseEnum(view.DamageElement, ElementId.None),
                TriggerElement = ParseEnum(view.TriggerElement, ElementId.None),
                ReactionOutputBlocked = view.ReactionOutputBlocked,
                ElementalReactionStatusApplied = view.ElementalReactionStatusApplied,
                ElementalReactionStatusAlreadyActive = view.ElementalReactionStatusAlreadyActive,
                ElementalReaction = ParseEnum(view.ElementalReaction, ElementalReactionId.None),
                DamageOrigin = ParseEnum(view.DamageOrigin, default(ElementalDamageOrigin)),
                EffectOrigin = ParseEnum(view.EffectOrigin, EffectOrigin.Unspecified),
                EffectId = view.EffectId,
                GrantingAbilityId = view.GrantingAbilityId,
                GrantingRank = view.GrantingRank,
                GrantingTier = view.GrantingTier,
                ParentEventId = view.ParentEventId,
                HitIndex = view.HitIndex,
                HitCount = view.HitCount,
                AttackRange = ParseEnum(view.AttackRange, default(AttackRange)),
                HasHitReaction = view.HasHitReaction,
                Reaction = ParseEnum(view.Reaction, default(HitReaction)),
                WasReactionResisted = view.WasReactionResisted,
                WasStanceCancelled = view.WasStanceCancelled,
                ConsumedStatusInstanceIds = view.ConsumedStatusInstanceIds == null
                    ? new List<string>()
                    : new List<string>(view.ConsumedStatusInstanceIds)
            };

            if (view.ReflectionContributions != null)
            {
                ev.ReflectionContributions = view.ReflectionContributions.ConvertAll(c => new ReflectionDamageContribution
                {
                    SourceId = c.SourceId,
                    Amount = c.Amount,
                    FormulaDamage = c.FormulaDamage,
                    HealthLost = c.HealthLost,
                    ShieldLost = c.ShieldLost,
                    ConstructAbsorbed = c.ConstructAbsorbed
                });
            }

            if (view.ElementStatusesAfter != null)
            {
                ev.ElementStatusesAfter = view.ElementStatusesAfter.ConvertAll(a => new ElementStatusInstance
                {
                    InstanceId = a.InstanceId,
                    Element = ParseEnum(a.Element, ElementId.None),
                    RemainingDuration = a.RemainingDuration
                });
            }

            if (view.ElementalReactionStatusesAfter != null)
            {
                ev.ElementalReactionStatusesAfter = view.ElementalReactionStatusesAfter.ConvertAll(r => new ElementalReactionStatusInstance
                {
                    InstanceId = r.InstanceId,
                    Reaction = ParseEnum(r.Reaction, ElementalReactionId.None),
                    RemainingDuration = r.RemainingDuration
                });
            }

            return ev;
        }

        private static CharacterDefinition ResolveDefinition(string definitionId, Func<string, CharacterDefinition> resolver)
        {
            if (resolver != null && !string.IsNullOrWhiteSpace(definitionId))
            {
                var custom = resolver(definitionId);
                if (custom != null) return custom.Clone();
            }

            EnsureDefinitionCache();
            if (!string.IsNullOrWhiteSpace(definitionId) && _definitionCache.TryGetValue(definitionId, out var cached))
                return cached.Clone();

            return new CharacterDefinition
            {
                Id = string.IsNullOrWhiteSpace(definitionId) ? "fighter.unknown" : definitionId,
                DisplayName = string.IsNullOrWhiteSpace(definitionId) ? "Unknown Fighter" : definitionId,
                BaseStats = new StatBlock { MaxHealth = 1000, Attack = 100, Defense = 100 }
            };
        }

        private static void EnsureDefinitionCache()
        {
            if (_definitionCache != null) return;
            _definitionCache = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
            var assets = CharacterObjectRegistrySO.LoadAll();
            if (assets == null) return;
            foreach (var asset in assets)
            {
                if (asset == null || !asset.RuntimeReady || string.IsNullOrWhiteSpace(asset.DefinitionId)) continue;
                try
                {
                    var def = CharacterObjectCatalogBuilder.CreateDefinition(asset);
                    if (def != null) _definitionCache[def.Id] = def;
                }
                catch
                {
                    // Skip incomplete authoring assets without breaking valid matches.
                }
            }
        }

        private static StatusRecipeDefinition ResolveStatusRecipe(PublicStatusView sv, FighterView fighterView)
        {
            if (_statusRecipeCache == null)
            {
                _statusRecipeCache = new Dictionary<string, StatusRecipeDefinition>(StringComparer.Ordinal);
                foreach (var recipe in StandardEffectDatabase.CreateStatusRecipes())
                    if (recipe != null && !string.IsNullOrEmpty(recipe.Id)) _statusRecipeCache[recipe.Id] = recipe;
            }

            if (!string.IsNullOrEmpty(sv.RecipeId) && _statusRecipeCache.TryGetValue(sv.RecipeId, out var found))
                return found.Clone();

            return new StatusRecipeDefinition
            {
                Id = sv.RecipeId ?? sv.InstanceId ?? "status.remote",
                NameKey = string.IsNullOrWhiteSpace(sv.Name) ? sv.RecipeId : sv.Name,
                Polarity = ParseEnum(sv.Polarity, StatusPolarity.Neutral),
                Color = ParseEnum(sv.Color, StatusColor.Normal),
                Taunt = fighterView.HasTaunt && (sv.RecipeId?.IndexOf("taunt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                 sv.Name?.IndexOf("taunt", StringComparison.OrdinalIgnoreCase) >= 0),
                EvadeAttacks = fighterView.EvadesAttacks && (sv.RecipeId?.IndexOf("evade", StringComparison.OrdinalIgnoreCase) >= 0),
                DebuffImmunity = fighterView.DebuffImmune && (sv.RecipeId?.IndexOf("immun", StringComparison.OrdinalIgnoreCase) >= 0)
            };
        }

        private static TeamSide ToLocalSide(string rawServerSide, TeamSide recipientSide)
        {
            var serverSide = ParseSide(rawServerSide, TeamSide.Player);
            if (recipientSide == TeamSide.Player) return serverSide;
            return serverSide == TeamSide.Player ? TeamSide.Opponent : TeamSide.Player;
        }

        private static TeamSide ParseSide(string value, TeamSide fallback) =>
            string.Equals(value, "Opponent", StringComparison.OrdinalIgnoreCase) ? TeamSide.Opponent
            : string.Equals(value, "Player", StringComparison.OrdinalIgnoreCase) ? TeamSide.Player
            : fallback;

        private static TEnum ParseEnum<TEnum>(string value, TEnum fallback) where TEnum : struct
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            return Enum.TryParse<TEnum>(value, true, out var parsed) ? parsed : fallback;
        }
    }
}
