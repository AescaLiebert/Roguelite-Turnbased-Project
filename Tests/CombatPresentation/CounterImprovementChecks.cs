using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static void CounterImprovementChecks()
    {
        var startAssertions = _assertions;

        // 1. Self counter vs Team-wide counter trigger & dedicated CounterAnimation metadata + projection.
        {
            var selfState = Create(9401);
            var stanceHolder = selfState.Opponent.Fighters[0];
            var protectedAlly = selfState.Opponent.Fighters[1];
            var selfCounterRecipe = new StatusRecipeDefinition
            {
                Id = "test.self-counter",
                DefaultDuration = 2,
                Behavior = StatusBehavior.Stance,
                CounterEnabled = true,
                CounterTriggersOnAllyAttacked = false,
                CounterCategory = CardCategory.Attack,
                CounterTarget = EffectTargetScope.SelectedEnemy,
                CounterEffect = new CounterEffectDefinition
                {
                    Kind = EffectKind.Damage,
                    Target = EffectTargetScope.SelectedEnemy,
                    Scaling = StatScaling.Fixed,
                    Magnitude = 200,
                    CounterAnimation = new CounterAnimationDefinition
                    {
                        Style = CounterAnimationStyle.Slash,
                        TriggerName = "CounterSlash",
                        StepIn = true
                    }
                }
            };
            StatusSystem.Apply(stanceHolder, stanceHolder.Id, stanceHolder.Side, selfCounterRecipe, "self-counter", "fixture", 1);

            // Attacking the ally does NOT trigger a self-only counter.
            var allyHit = PlayKind(selfState, CardCategory.Attack, EffectTargetScope.SelectedEnemy,
                new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Fixed, Magnitude = 100 }, protectedAlly.Id);
            Check(!allyHit.Events.Skip(selfState.Events.Count).Any(e => e.Kind == BattleEventKind.CounterStarted),
                "Self-only counter must not trigger when an ally is attacked.");

            // Directly attacking the stance holder triggers self counter with CounterIsTeamWide == false.
            var directHit = PlayKind(selfState, CardCategory.Attack, EffectTargetScope.SelectedEnemy,
                new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Fixed, Magnitude = 100 }, stanceHolder.Id);
            var selfStart = directHit.Events.Skip(selfState.Events.Count).Single(e => e.Kind == BattleEventKind.CounterStarted);
            Check(!selfStart.CounterIsTeamWide, "Direct single-target counter must keep CounterIsTeamWide false.");
            Check(selfStart.CounterAnimation != null &&
                selfStart.CounterAnimation.Style == CounterAnimationStyle.Slash &&
                selfStart.CounterAnimation.TriggerName == "CounterSlash" &&
                selfStart.CounterAnimation.StepIn,
                "CounterStarted must preserve authored CounterAnimation settings.");

            // Team-wide counter (Takuma-style) triggers when an ally is attacked and marks CounterIsTeamWide == true.
            var teamState = Create(9402);
            var takuma = teamState.Opponent.Fighters[0];
            var teammate = teamState.Opponent.Fighters[1];
            var teamCounterRecipe = new StatusRecipeDefinition
            {
                Id = "test.team-counter",
                DefaultDuration = 2,
                Behavior = StatusBehavior.Stance,
                CounterEnabled = true,
                CounterTriggersOnAllyAttacked = true,
                CounterCategory = CardCategory.Attack,
                CounterTarget = EffectTargetScope.SelectedEnemy,
                CounterEffect = new CounterEffectDefinition
                {
                    Kind = EffectKind.Damage,
                    Target = EffectTargetScope.SelectedEnemy,
                    Scaling = StatScaling.Fixed,
                    Magnitude = 250,
                    CounterAnimation = new CounterAnimationDefinition
                    {
                        Style = CounterAnimationStyle.HeavyBlow,
                        TriggerName = "CounterHeavy",
                        StepIn = false
                    }
                }
            };
            StatusSystem.Apply(takuma, takuma.Id, takuma.Side, teamCounterRecipe, "team-counter", "fixture", 1);
            var teamHit = PlayKind(teamState, CardCategory.Attack, EffectTargetScope.SelectedEnemy,
                new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Fixed, Magnitude = 100 }, teammate.Id);
            var teamStart = teamHit.Events.Skip(teamState.Events.Count).Single(e => e.Kind == BattleEventKind.CounterStarted);
            Check(teamStart.SourceId == takuma.Id && teamStart.CounterIsTeamWide,
                "Team-wide counter triggered on ally attack must set CounterIsTeamWide = true.");
            Check(teamStart.CounterAnimation?.Style == CounterAnimationStyle.HeavyBlow &&
                teamStart.CounterAnimation.TriggerName == "CounterHeavy" &&
                !teamStart.CounterAnimation.StepIn,
                "Team-wide counter must carry dedicated CounterAnimation settings.");

            var projection = BattleProjectionBuilder.Build(teamHit, TeamSide.Player, "counter-proj");
            var projectedStart = projection.Events.Single(e => e.EventId == teamStart.Id);
            Check(projectedStart.CounterIsTeamWide &&
                projectedStart.CounterAnimationStyle == CounterAnimationStyle.HeavyBlow.ToString() &&
                projectedStart.CounterTriggerName == "CounterHeavy" &&
                !projectedStart.CounterStepIn,
                "BattleProjectionBuilder must preserve CounterIsTeamWide and CounterAnimation fields.");
        }

        // 2. Counter resolves at AfterAction BEFORE opponent AfterAction debuffs (e.g. Stun/Disable), Lifesteal, and Reflect.
        {
            var state = Create(9403);
            var attacker = state.Player.Fighters[0];
            attacker.Stats.MaxHealth = 2000;
            attacker.Stats.LifeStealBp = 5000;
            attacker.Stats.RecoveryBp = 10000;
            attacker.Health = 1500;
            var defender = state.Opponent.Fighters[0];
            defender.Stats.MaxHealth = 2000;
            defender.Health = 2000;
            defender.Stats.ReflectDamageBp = 5000;
            StatusSystem.Apply(defender, defender.Id, defender.Side, new StatusRecipeDefinition
            {
                Id = "test.order-counter",
                DefaultDuration = 2,
                Behavior = StatusBehavior.Stance,
                CounterEnabled = true,
                CounterCategory = CardCategory.Attack,
                CounterTarget = EffectTargetScope.SelectedEnemy,
                CounterEffect = new CounterEffectDefinition
                {
                    Kind = EffectKind.Damage,
                    Target = EffectTargetScope.SelectedEnemy,
                    Scaling = StatScaling.Fixed,
                    Magnitude = 120
                }
            }, "order-counter", "fixture", 1);

            // Opponent attack applies a Stun/Attack-disable debuff at AfterAction.
            var attackWithAfterActionStun = new EffectDefinition
            {
                Kind = EffectKind.Damage,
                Target = EffectTargetScope.SelectedEnemy,
                Scaling = StatScaling.Fixed,
                Magnitude = 300
            };
            attackWithAfterActionStun.Sequence.Add(new CardEffectStep
            {
                Timing = CardEffectTiming.AfterAction,
                Effect = new EffectOperationDefinition
                {
                    Id = "after-action-disable",
                    Kind = EffectKind.ApplyStatus,
                    Target = EffectTargetScope.SelectedEnemy,
                    StatusRecipe = new StatusRecipeDefinition
                    {
                        Id = "status.debuff.test-after-action-stun",
                        NameKey = "After Action Stun",
                        Polarity = StatusPolarity.Debuff,
                        DefaultDuration = 2,
                        DisableMask = CardCategoryMask.Attack
                    }
                }
            });

            var next = PlayKind(state, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, attackWithAfterActionStun, defender.Id);
            var events = next.Events.Skip(state.Events.Count).ToList();
            var afterActionIdx = events.FindIndex(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterAction && e.SourceId == attacker.Id);
            var counterStartIdx = events.FindIndex(e => e.Kind == BattleEventKind.CounterStarted);
            var counterEndIdx = events.FindIndex(e => e.Kind == BattleEventKind.CounterEnded);
            var debuffIdx = events.FindIndex(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == "status.debuff.test-after-action-stun");
            var lifestealIdx = events.FindIndex(e => e.Kind == BattleEventKind.HealApplied && e.Message == "Lifesteal.");
            var reflectIdx = events.FindIndex(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Reflection);
            var completedIdx = events.FindIndex(e => e.Kind == BattleEventKind.ActionCompleted);

            Check(afterActionIdx >= 0 && counterStartIdx > afterActionIdx && counterEndIdx > counterStartIdx,
                "Counter must execute inside AfterAction.");
            Check(debuffIdx > counterEndIdx,
                "Counter must execute BEFORE opponent AfterAction debuffs (so an AfterAction stun cannot block the counter).");
            Check(lifestealIdx > counterEndIdx && reflectIdx > counterEndIdx,
                "Counter must execute BEFORE Lifesteal and Reflect.");
            Check(completedIdx > reflectIdx && completedIdx > lifestealIdx && completedIdx > debuffIdx,
                "ActionCompleted must follow Counter, AfterAction debuffs, Lifesteal, and Reflect.");
        }

        // 3. Death handling: Counter killing attacker prevents Lifesteal, Reflect, and post-death AfterAction debuffs;
        //    Follow-up killing defender prevents dead defender from countering.
        {
            var counterKillState = Create(9404);
            var attacker = counterKillState.Player.Fighters[0];
            attacker.Health = 50;
            attacker.Stats.LifeStealBp = 10000;
            attacker.Stats.RecoveryBp = 10000;
            var defender = counterKillState.Opponent.Fighters[0];
            defender.Stats.ReflectDamageBp = 10000;
            StatusSystem.Apply(defender, defender.Id, defender.Side, new StatusRecipeDefinition
            {
                Id = "test.lethal-counter-kill",
                DefaultDuration = 2,
                Behavior = StatusBehavior.Stance,
                CounterEnabled = true,
                CounterCategory = CardCategory.Attack,
                CounterTarget = EffectTargetScope.SelectedEnemy,
                CounterEffect = new CounterEffectDefinition
                {
                    Kind = EffectKind.Damage,
                    Target = EffectTargetScope.SelectedEnemy,
                    Scaling = StatScaling.Fixed,
                    Magnitude = 500
                }
            }, "lethal-counter-kill", "fixture", 1);

            var attack = new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Fixed, Magnitude = 200 };
            attack.Sequence.Add(new CardEffectStep
            {
                Timing = CardEffectTiming.AfterAction,
                Effect = new EffectOperationDefinition
                {
                    Id = "post-death-debuff",
                    Kind = EffectKind.ApplyStatus,
                    Target = EffectTargetScope.SelectedEnemy,
                    StatusRecipe = new StatusRecipeDefinition { Id = "status.debuff.post-death", Polarity = StatusPolarity.Debuff, DefaultDuration = 2 }
                }
            });
            var counterKillNext = PlayKind(counterKillState, CardCategory.AttackDebuff, EffectTargetScope.SelectedEnemy, attack, defender.Id);
            var counterKillEvents = counterKillNext.Events.Skip(counterKillState.Events.Count).ToList();
            Check(!counterKillNext.Player.FindFighter(attacker.Id).IsAlive, "Lethal counter must defeat the attacker.");
            Check(!counterKillEvents.Any(e => e.Kind == BattleEventKind.HealApplied && e.Message == "Lifesteal."),
                "Attacker defeated by Counter must not trigger Lifesteal.");
            Check(!counterKillEvents.Any(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Reflection),
                "Attacker defeated by Counter must not take Reflect damage.");
            Check(!counterKillEvents.Any(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == "status.debuff.post-death"),
                "Attacker defeated by Counter must not apply remaining AfterAction debuffs.");

            // Follow-up killing defender before counter prevents dead defender from countering.
            var followUpKillState = Create(9405);
            var victim = followUpKillState.Opponent.Fighters[0];
            victim.Health = 150;
            StatusSystem.Apply(victim, victim.Id, victim.Side, new StatusRecipeDefinition
            {
                Id = "test.dead-before-counter",
                DefaultDuration = 2,
                Behavior = StatusBehavior.Stance,
                CounterEnabled = true,
                CounterCategory = CardCategory.Attack,
                CounterTarget = EffectTargetScope.SelectedEnemy,
                CounterEffect = new CounterEffectDefinition
                {
                    Kind = EffectKind.Damage,
                    Target = EffectTargetScope.SelectedEnemy,
                    Scaling = StatScaling.Fixed,
                    Magnitude = 500
                }
            }, "dead-before-counter", "fixture", 1);
            var followUpAttack = new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Fixed, Magnitude = 100 };
            followUpAttack.Sequence.Add(new CardEffectStep
            {
                Timing = CardEffectTiming.AfterAction,
                Effect = new EffectOperationDefinition
                {
                    Id = "lethal-followup",
                    Kind = EffectKind.Damage,
                    Target = EffectTargetScope.SelectedEnemy,
                    DamageRecipe = new DamageEffectRecipe
                    {
                        Family = DamageFamily.Additional,
                        Scaling = StatScaling.Fixed,
                        FixedAmount = 200,
                        AfterActionFollowUp = true,
                        CannotCrit = true,
                        CannotBlock = true
                    }
                }
            });
            var followUpNext = PlayKind(followUpKillState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, followUpAttack, victim.Id);
            var followUpEvents = followUpNext.Events.Skip(followUpKillState.Events.Count).ToList();
            Check(!followUpNext.Opponent.FindFighter(victim.Id).IsAlive, "Lethal follow-up must defeat the defender.");
            Check(!followUpEvents.Any(e => e.Kind == BattleEventKind.CounterStarted),
                "Defender defeated by AfterAction follow-up must not counter.");
        }

        // 4. Batched Entity (Summon) Follow-up (Fischl Oz): waits until AfterAction (before Lifesteal/Reflect),
        //    attacks ALL 3 met targets ONCE in a single EntityActionStarted..EntityActionEnded envelope, and handles lethal deaths!
        {
            var fischlDef = Fighter("fischl", 10000, 100);
            fischlDef.Id = "fighter.pre-release.fischl";
            fischlDef.TraitIds.Add(ElementalRuleSet.GenshinTrait);
            GenshinSummonKits.Upgrade(fischlDef);

            var pyroAlly = Fighter("pyro-ally", 10000, 100);
            pyroAlly.TraitIds.Add(ElementalRuleSet.GenshinTrait);
            pyroAlly.BaseStats.LifeStealBp = 5000;
            pyroAlly.BaseStats.RecoveryBp = 10000;
            var enemies = new[] { Fighter("enemy-a", 10000, 10), Fighter("enemy-b", 10000, 10), Fighter("enemy-c", 10000, 10) };
            foreach (var e in enemies) e.BaseStats.ReflectDamageBp = 5000;

            var state = BattleEngine.Create("oz-batched-followup", new[] { pyroAlly, fischlDef }, null, enemies, null, 9406,
                elementalRules: ElementalRuleSet.CreateDefault());
            var ally = state.Player.Fighters[0];
            var fischl = state.Player.Fighters[1];
            ally.Health = 5000;
            BattleEntitySystem.CreateOrReplace(state, fischl, GenshinSummonKits.CreateOz());
            foreach (var enemy in state.Opponent.LivingActive())
            {
                enemy.Stats.Defense = 0;
                enemy.ElementStatuses.Apply(ElementId.Electro, fischl.Id, "aura-" + enemy.Id);
            }

            var aoePyro = new EffectDefinition
            {
                Kind = EffectKind.Damage,
                Target = EffectTargetScope.AllEnemies,
                Scaling = StatScaling.Fixed,
                Magnitude = 200,
                DamageElement = ElementId.Pyro
            };
            var next = PlayKind(state, CardCategory.Attack, EffectTargetScope.AllEnemies, aoePyro, state.Opponent.Fighters[0].Id);
            var events = next.Events.Skip(state.Events.Count).ToList();

            var afterActionIdx = events.FindIndex(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterAction);
            var ozStarts = events.Where(e => e.Kind == BattleEventKind.EntityActionStarted && e.EntityDefinitionId == GenshinSummonKits.OzId &&
                e.RootActionId.Contains(":followup:")).ToList();
            var ozEnds = events.Where(e => e.Kind == BattleEventKind.EntityActionEnded && e.EntityDefinitionId == GenshinSummonKits.OzId &&
                e.RootActionId.Contains(":followup:")).ToList();
            var ozHits = events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.EntityDefinitionId == GenshinSummonKits.OzId &&
                e.EffectId == fischlDef.Id + ".passive.oz-electro-reaction").ToList();
            var lifestealIdx = events.FindIndex(e => e.Kind == BattleEventKind.HealApplied && e.Message == "Lifesteal.");
            var reflectIdx = events.FindIndex(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Reflection);

            Check(ozStarts.Count == 1 && ozEnds.Count == 1,
                "Oz passive follow-up must execute ONCE for all 3 met targets (not 3 sequential EntityActionStarted/Ended pairs); got starts=" + ozStarts.Count + ", ends=" + ozEnds.Count);
            Check(ozStarts[0].TargetIds.Count == 3 && ozHits.Count == 3,
                "Oz single batched follow-up must hit all 3 met targets once each.");
            Check(ozHits.Select(h => h.ImpactBatchId).Distinct().Count() == 1 && ozHits[0].ImpactBatchId == ozStarts[0].Id,
                "All 3 Oz hits in the batched follow-up must share one ImpactBatchId for simultaneous presentation.");
            var ozStartIdx = events.IndexOf(ozStarts[0]);
            var ozEndIdx = events.IndexOf(ozEnds[0]);
            Check(ozStartIdx > afterActionIdx && ozEndIdx < lifestealIdx && ozEndIdx < reflectIdx,
                $"Oz follow-up must resolve at AfterAction BEFORE Lifesteal and Reflect (afterAction={afterActionIdx}, ozStart={ozStartIdx}, ozEnd={ozEndIdx}, lifesteal={lifestealIdx}, reflect={reflectIdx}).");

            // Lethal Oz batched follow-up defeats all 3 low-HP targets cleanly and ends the battle.
            var lethalOzState = BattleEngine.Create("oz-batched-lethal", new[] { pyroAlly.Clone(), fischlDef.Clone() }, null,
                new[] { Fighter("e1", 500, 10), Fighter("e2", 500, 10), Fighter("e3", 500, 10) }, null, 9407,
                elementalRules: ElementalRuleSet.CreateDefault());
            var lethalFischl = lethalOzState.Player.Fighters[1];
            lethalFischl.Stats.Attack = 2000;
            BattleEntitySystem.CreateOrReplace(lethalOzState, lethalFischl, GenshinSummonKits.CreateOz());
            foreach (var enemy in lethalOzState.Opponent.LivingActive())
            {
                enemy.Stats.Defense = 0;
                enemy.Health = 500;
                enemy.ElementStatuses.Apply(ElementId.Electro, lethalFischl.Id, "lethal-aura-" + enemy.Id);
            }
            var lethalOzNext = PlayKind(lethalOzState, CardCategory.Attack, EffectTargetScope.AllEnemies, aoePyro, lethalOzState.Opponent.Fighters[0].Id);
            var lethalEvents = lethalOzNext.Events.Skip(lethalOzState.Events.Count).ToList();
            Check(lethalOzNext.Winner == TeamSide.Player && lethalOzNext.Opponent.LivingActive().Count == 0,
                "Lethal batched Oz follow-up must cleanly defeat all targets and win the battle.");
            Check(lethalEvents.Count(e => e.Kind == BattleEventKind.FighterDefeated) == 3,
                "Lethal batched Oz follow-up must emit FighterDefeated for all 3 defeated targets.");
            Check(lethalOzNext.Opponent.Fighters.All(f => f.Health == 0 && !f.IsAlive),
                "No zero-HP target may remain alive after Oz follow-up.");
        }

        // 5. Counter owns a normal card: receives Reflect (including lethal Reflect), triggers card-origin ally passives
        //    (AfterAction + DamageResolved stack/counter gain), and NEVER triggers enemy Counter Stance (no counter-to-counter).
        {
            var watcherDef = Fighter("counter-watcher", 2000, 100);
            watcherDef.Passive = new PassiveDefinition
            {
                Id = "passive.team-card-action-counter",
                Reactions = new List<PassiveReactionDefinition>
                {
                    new PassiveReactionDefinition
                    {
                        Id = "rule.ally-card-after-action",
                        ExecutionVersion = 1,
                        Trigger = PassiveEventKind.AfterAction,
                        ActorRelation = PassiveRelation.Allies,
                        TargetRelation = PassiveRelation.Any,
                        CardOriginOnly = true,
                        Commands = new List<PassiveCommandDefinition>
                        {
                            new PassiveCommandDefinition
                            {
                                Kind = PassiveCommandKind.IncrementCounter,
                                CounterKey = "team_card_actions",
                                Amount = 1
                            }
                        }
                    },
                    new PassiveReactionDefinition
                    {
                        Id = "rule.ally-card-damage-stack",
                        ExecutionVersion = 1,
                        Trigger = PassiveEventKind.DamageResolved,
                        ActorRelation = PassiveRelation.Allies,
                        TargetRelation = PassiveRelation.Enemies,
                        CardOriginOnly = true,
                        Commands = new List<PassiveCommandDefinition>
                        {
                            new PassiveCommandDefinition
                            {
                                Kind = PassiveCommandKind.IncrementCounter,
                                CounterKey = "team_card_damage_hits",
                                Amount = 1
                            }
                        }
                    }
                }
            };
            watcherDef.PassiveId = watcherDef.Passive.Id;
            var counterHolderDef = Fighter("counter-holder", 2000, 100);
            var enemyAttackerDef = Fighter("enemy-attacker", 2000, 100);
            enemyAttackerDef.BaseStats.ReflectDamageBp = 5000;

            var cardState = BattleEngine.Create("counter-normal-card",
                new[] { enemyAttackerDef }, null,
                new[] { counterHolderDef, watcherDef }, null, 9408);
            var attacker = cardState.Player.Fighters[0];
            var defender = cardState.Opponent.Fighters[0];
            var watcher = cardState.Opponent.Fighters[1];

            // Both attacker and defender have Counter Stances active.
            StatusRecipeDefinition MakeCounterStance(string id, int magnitude) => new StatusRecipeDefinition
            {
                Id = id,
                DefaultDuration = 2,
                Behavior = StatusBehavior.Stance,
                CounterEnabled = true,
                CounterCategory = CardCategory.Attack,
                CounterTarget = EffectTargetScope.SelectedEnemy,
                CounterEffect = new CounterEffectDefinition
                {
                    Kind = EffectKind.Damage,
                    Target = EffectTargetScope.SelectedEnemy,
                    Scaling = StatScaling.Fixed,
                    Magnitude = magnitude
                }
            };
            StatusSystem.Apply(attacker, attacker.Id, attacker.Side, MakeCounterStance("test.attacker-counter", 250), "atk-counter", "fixture", 1);
            StatusSystem.Apply(defender, defender.Id, defender.Side, MakeCounterStance("test.defender-counter", 300), "def-counter", "fixture", 1);

            var next = PlayKind(cardState, CardCategory.Attack, EffectTargetScope.SelectedEnemy,
                new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Fixed, Magnitude = 100 }, defender.Id);
            var events = next.Events.Skip(cardState.Events.Count).ToList();

            var counterStarts = events.Where(e => e.Kind == BattleEventKind.CounterStarted).ToList();
            Check(counterStarts.Count == 1 && counterStarts[0].SourceId == defender.Id,
                "Counter hitting an enemy with Counter Stance must NOT trigger enemy counter (expected 1 CounterStarted, got " + counterStarts.Count + ").");
            Check(counterStarts[0].Card != null && counterStarts[0].Card.Kind == CardKind.Skill && counterStarts[0].Card.Rank == 1,
                "CounterStarted must own a normal skill card (Rank 1).");

            var counterId = counterStarts[0].CardId;
            var counterReflect = events.Where(e => e.Kind == BattleEventKind.DamageApplied &&
                e.DamageOrigin == ElementalDamageOrigin.Reflection &&
                e.TargetId == defender.Id &&
                e.RootActionId == counterId).ToList();
            Check(counterReflect.Count == 1 && counterReflect[0].Amount > 0,
                "Counter action must receive Reflect damage from the countered enemy.");

            var watcherAfter = next.Opponent.FindFighter(watcher.Id);
            var actionCounter = watcherAfter.PassiveCounters.Find(c => c.Key == "team_card_actions")?.Value ?? 0;
            var damageCounter = watcherAfter.PassiveCounters.Find(c => c.Key == "team_card_damage_hits")?.Value ?? 0;
            Check(actionCounter == 1,
                "Counter action must trigger CardOriginOnly AfterAction ally passives (team_card_actions == 1, got " + actionCounter + ").");
            Check(damageCounter == 1,
                "Counter action must trigger CardOriginOnly DamageResolved ally passives (team_card_damage_hits == 1, got " + damageCounter + ").");

            // Lethal Reflect on Counter defeats the counterer cleanly.
            var lethalReflectState = BattleEngine.Create("counter-lethal-reflect",
                new[] { enemyAttackerDef.Clone() }, null,
                new[] { Fighter("fragile-counterer", 250, 100) }, null, 9409);
            var lrAttacker = lethalReflectState.Player.Fighters[0];
            lrAttacker.Stats.ReflectDamageBp = 10000;
            var lrDefender = lethalReflectState.Opponent.Fighters[0];
            lrDefender.Health = 250;
            StatusSystem.Apply(lrDefender, lrDefender.Id, lrDefender.Side, MakeCounterStance("test.lr-counter", 400), "lr-counter", "fixture", 1);
            var lrNext = PlayKind(lethalReflectState, CardCategory.Attack, EffectTargetScope.SelectedEnemy,
                new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Fixed, Magnitude = 50 }, lrDefender.Id);
            var lrEvents = lrNext.Events.Skip(lethalReflectState.Events.Count).ToList();
            Check(!lrNext.Opponent.FindFighter(lrDefender.Id).IsAlive && lrNext.Winner == TeamSide.Player,
                "Lethal Reflect triggered by Counter must defeat the counterer cleanly.");
            Check(lrEvents.Any(e => e.Kind == BattleEventKind.FighterDefeated && e.SourceId == lrDefender.Id),
                "Lethal Reflect on Counter must emit FighterDefeated for the counterer.");
        }

        // 6. Takuma revive (CombatPolicyKind.BeforeDefeat) & general fatal-damage effects (PassiveEventKind.BeforeDefeat)
        //    must revive AFTER the final hit / final impact, never mid-combo.
        {
            var takumaDef = Fighter("takuma-revive", 800, 100);
            takumaDef.BaseStats.Defense = 400;
            takumaDef.Passive = new PassiveDefinition
            {
                Id = "passive.takuma-revive",
                Policies = new List<CombatPolicyDefinition>
                {
                    new CombatPolicyDefinition
                    {
                        Id = "policy.takuma.revive",
                        Kind = CombatPolicyKind.BeforeDefeat,
                        ResourceKey = "revive_charge",
                        ResourceCost = 1,
                        HealScalingStat = StatId.Defense,
                        HealStatCoefficientBp = 10000,
                        Bypassable = true
                    }
                }
            };
            takumaDef.PassiveId = takumaDef.Passive.Id;

            var attackerDef = Fighter("multi-hit-attacker", 2000, 100);
            var reviveState = BattleEngine.Create("takuma-revive-after-final-hit",
                new[] { attackerDef }, null, new[] { takumaDef }, null, 9410);
            var takuma = reviveState.Opponent.Fighters[0];
            takuma.PassiveCounters.Add(new PassiveCounterState { Key = "revive_charge", Value = 1 });
            StatusSystem.Apply(takuma, takuma.Id, takuma.Side, new StatusRecipeDefinition
            {
                Id = "test.takuma-counter-after-revive",
                DefaultDuration = 2,
                Behavior = StatusBehavior.Stance,
                CounterEnabled = true,
                CounterCategory = CardCategory.Attack,
                CounterTarget = EffectTargetScope.SelectedEnemy,
                CounterEffect = new CounterEffectDefinition
                {
                    Kind = EffectKind.Damage,
                    Target = EffectTargetScope.SelectedEnemy,
                    Scaling = StatScaling.Fixed,
                    Magnitude = 150
                }
            }, "takuma-stance", "fixture", 1);

            // 4-hit attack where Hit 1 alone (1000 dmg) kills 800-HP Takuma.
            var fourHitLethal = new EffectDefinition
            {
                Kind = EffectKind.Damage,
                Target = EffectTargetScope.SelectedEnemy,
                Scaling = StatScaling.Fixed,
                Magnitude = 4000,
                Attack = new DamageAttackDefinition { HitCount = 4 }
            };
            var reviveNext = PlayKind(reviveState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, fourHitLethal, takuma.Id);
            var reviveEvents = reviveNext.Events.Skip(reviveState.Events.Count).ToList();

            var directHits = reviveEvents.Where(e => e.Kind == BattleEventKind.DamageApplied &&
                e.TargetId == takuma.Id && e.DamageOrigin == ElementalDamageOrigin.Card).ToList();
            var lastHitIdx = reviveEvents.IndexOf(directHits.Last());
            var beforeDefeatIdx = reviveEvents.FindIndex(e => e.Kind == BattleEventKind.PassiveTriggered && e.Message == "BeforeDefeat");
            var reviveHealIdx = reviveEvents.FindIndex(e => e.Kind == BattleEventKind.HealApplied && e.TargetId == takuma.Id);
            var afterDamageIdx = reviveEvents.FindIndex(e => e.Kind == BattleEventKind.ActionTiming && e.Timing == CardEffectTiming.AfterDamage);
            var counterStartIdx = reviveEvents.FindIndex(e => e.Kind == BattleEventKind.CounterStarted && e.SourceId == takuma.Id);

            Check(directHits.Count == 4, "Multi-hit lethal attack must complete all 4 hits.");
            Check(beforeDefeatIdx > lastHitIdx && reviveHealIdx > lastHitIdx && reviveHealIdx < afterDamageIdx,
                "Takuma revive must trigger AFTER the final hit (Hit 4) and before AfterDamage.");
            var takumaAfter = reviveNext.Opponent.FindFighter(takuma.Id);
            Check(takumaAfter.IsAlive && takumaAfter.Health == 400 &&
                CharacterPassiveRuntime.Counter(takumaAfter, "revive_charge") == 0,
                "Takuma must survive after final hit with full 100% DEF (400 HP) and 0 remaining revive charge.");
            Check(!reviveEvents.Any(e => e.Kind == BattleEventKind.FighterDefeated && e.SourceId == takuma.Id),
                "Saved Takuma must not emit FighterDefeated.");
            Check(counterStartIdx > reviveHealIdx,
                "Revived Takuma with Counter Stance must still counter in AfterAction.");

            // General PassiveEventKind.BeforeDefeat reaction revive on a 3-hit attack with FinalHit DOT.
            var reactionDef = Fighter("general-before-defeat", 500, 100);
            reactionDef.Passive = new PassiveDefinition
            {
                Id = "passive.general-fatal-save",
                Reactions = new List<PassiveReactionDefinition>
                {
                    new PassiveReactionDefinition
                    {
                        Id = "rule.general-revive",
                        ExecutionVersion = 1,
                        Trigger = PassiveEventKind.BeforeDefeat,
                        ActorRelation = PassiveRelation.Any,
                        TargetRelation = PassiveRelation.Self,
                        AllowReactionOrigin = true,
                        LimitScope = PassiveLimitScope.Battle,
                        MaximumActivations = 1,
                        Commands = new List<PassiveCommandDefinition>
                        {
                            new PassiveCommandDefinition
                            {
                                Kind = PassiveCommandKind.ExecuteEffect,
                                Effect = new CardEffectOperationDefinition
                                {
                                    Id = "general-revive-heal",
                                    Kind = CardEffectOperationKind.Heal,
                                    Target = EffectTargetScope.StatusOwner,
                                    Value = new EffectValueDefinition { FixedAmount = 320 }
                                }
                            }
                        }
                    }
                }
            };
            reactionDef.PassiveId = reactionDef.Passive.Id;

            var dotAttackerDef = Fighter("dot-multi-attacker", 2000, 1000);
            dotAttackerDef.Passive = new PassiveDefinition
            {
                Id = "passive.final-hit-dot",
                Reactions = new List<PassiveReactionDefinition>
                {
                    new PassiveReactionDefinition
                    {
                        Id = "rule.final-hit-dot",
                        ExecutionVersion = 1,
                        Trigger = PassiveEventKind.DamageResolved,
                        DamageTiming = PassiveDamageTiming.FinalHit,
                        ActorRelation = PassiveRelation.Self,
                        TargetRelation = PassiveRelation.Enemies,
                        CardOriginOnly = true,
                        Commands = new List<PassiveCommandDefinition>
                        {
                            new PassiveCommandDefinition
                            {
                                Kind = PassiveCommandKind.ExecuteEffect,
                                Effect = new CardEffectOperationDefinition
                                {
                                    Id = "final-dot-packet",
                                    Kind = CardEffectOperationKind.Damage,
                                    Target = EffectTargetScope.TriggerTarget,
                                    Window = CardEffectWindow.AfterDamage,
                                    Damage = new DamageEffectRecipe { Family = DamageFamily.DamageOverTime, Scaling = StatScaling.Fixed, FixedAmount = 400 }
                                }
                            }
                        }
                    }
                }
            };
            dotAttackerDef.PassiveId = dotAttackerDef.Passive.Id;

            var generalState = BattleEngine.Create("general-revive-after-final-impact",
                new[] { dotAttackerDef }, null, new[] { reactionDef }, null, 9411);
            var generalTarget = generalState.Opponent.Fighters[0];
            var threeHit = new EffectDefinition
            {
                Kind = EffectKind.Damage,
                Target = EffectTargetScope.SelectedEnemy,
                Scaling = StatScaling.Fixed,
                Magnitude = 1800,
                Attack = new DamageAttackDefinition { HitCount = 3 }
            };
            var generalNext = PlayKind(generalState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, threeHit, generalTarget.Id);
            var generalEvents = generalNext.Events.Skip(generalState.Events.Count).ToList();
            var finalDotIdx = generalEvents.FindIndex(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.DamageOverTime);
            var generalHealIdx = generalEvents.FindIndex(e => e.Kind == BattleEventKind.HealApplied && e.TargetId == generalTarget.Id);
            Check(finalDotIdx >= 0 && generalHealIdx > finalDotIdx,
                "General BeforeDefeat passive revive must run AFTER final hit AND final-impact DOT.");
            var generalAfter = generalNext.Opponent.FindFighter(generalTarget.Id);
            Check(generalAfter.IsAlive && generalAfter.Health == 320,
                "General BeforeDefeat target must survive with full 320 HP after final impact.");

            // Multi-hit attack with BypassFatalSave still bypasses bypassable revive after final hit without spending charge.
            var bypassState = BattleEngine.Create("takuma-bypass-after-final-hit",
                new[] { attackerDef.Clone() }, null, new[] { takumaDef.Clone() }, null, 9412);
            var bypassTakuma = bypassState.Opponent.Fighters[0];
            bypassTakuma.PassiveCounters.Add(new PassiveCounterState { Key = "revive_charge", Value = 1 });
            var bypassAttack = new EffectDefinition
            {
                Kind = EffectKind.Damage,
                Target = EffectTargetScope.SelectedEnemy,
                Scaling = StatScaling.Fixed,
                Magnitude = 4000,
                Attack = new DamageAttackDefinition { HitCount = 3 },
                DamageProfile = new DamageProfileDefinition { BypassFatalSave = true }
            };
            var bypassNext = PlayKind(bypassState, CardCategory.Attack, EffectTargetScope.SelectedEnemy, bypassAttack, bypassTakuma.Id);
            var bypassAfter = bypassNext.Opponent.FindFighter(bypassTakuma.Id);
            Check(!bypassAfter.IsAlive && CharacterPassiveRuntime.Counter(bypassAfter, "revive_charge") == 1,
                "Multi-hit BypassFatalSave must still bypass fatal save after final hit without spending charge.");
        }

        // 7. Single-Target vs AoE Counter buffing (Paul Phoenix +50% Single-Target Damage),
        //    Summon (Entity) attack triggering Counter, and Stance-damaging card triggering Counter.
        {
            var paulDef = Fighter("paul", 2000, 100);
            paulDef.Id = PaulPhoenixKit.CharacterId;
            PaulPhoenixKit.Upgrade(paulDef);

            StatusRecipeDefinition MakeScopedCounter(string id, EffectTargetScope counterTarget, EffectTargetScope effectTarget) =>
                new StatusRecipeDefinition
                {
                    Id = id,
                    DefaultDuration = 2,
                    Behavior = StatusBehavior.Stance,
                    CounterEnabled = true,
                    CounterCategory = CardCategory.Attack,
                    CounterTarget = counterTarget,
                    CounterEffect = new CounterEffectDefinition
                    {
                        Kind = EffectKind.Damage,
                        Target = effectTarget,
                        Scaling = StatScaling.Fixed,
                        Magnitude = 200
                    }
                };

            // 7a. Single-Target Counter (including TriggerActor normalized to SelectedEnemy) receives Paul's +50% ST buff.
            var stState = BattleEngine.Create("counter-st-paul",
                new[] { Fighter("enemy-a", 2000, 100), Fighter("enemy-b", 2000, 100) }, null,
                new[] { Fighter("counter-st", 2000, 100), paulDef.Clone() }, null, 9413);
            stState.Player.Fighters[0].Stats.Defense = 0;
            stState.Player.Fighters[1].Stats.Defense = 0;
            var stHolder = stState.Opponent.Fighters[0];
            StatusSystem.Apply(stHolder, stHolder.Id, stHolder.Side,
                MakeScopedCounter("test.st-counter", EffectTargetScope.TriggerActor, EffectTargetScope.SelectedEnemy),
                "st-stance", "fixture", 1);
            var stNext = PlayKind(stState, CardCategory.Attack, EffectTargetScope.SelectedEnemy,
                new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Fixed, Magnitude = 50 }, stHolder.Id);
            var stEvents = stNext.Events.Skip(stState.Events.Count).ToList();
            var stStart = stEvents.Single(e => e.Kind == BattleEventKind.CounterStarted);
            var stHits = stEvents.Where(e => e.Kind == BattleEventKind.DamageApplied && e.CardId == stStart.CardId).ToList();
            Check(stStart.Card != null && stStart.Card.TargetScope == EffectTargetScope.SelectedEnemy,
                "Single-target counter must normalize Card.TargetScope to SelectedEnemy.");
            Check(stHits.Count == 1 && stHits[0].Amount == 300,
                "Paul Phoenix +50% single-target aura must boost ST counter from 200 to 300; got " + (stHits.Count > 0 ? stHits[0].Amount : -1));

            // 7b. AoE Counter does NOT receive Paul's ST buff and hits all enemies.
            var aoeState = BattleEngine.Create("counter-aoe-paul",
                new[] { Fighter("enemy-a", 2000, 100), Fighter("enemy-b", 2000, 100) }, null,
                new[] { Fighter("counter-aoe", 2000, 100), paulDef.Clone() }, null, 9414);
            aoeState.Player.Fighters[0].Stats.Defense = 0;
            aoeState.Player.Fighters[1].Stats.Defense = 0;
            var aoeHolder = aoeState.Opponent.Fighters[0];
            StatusSystem.Apply(aoeHolder, aoeHolder.Id, aoeHolder.Side,
                MakeScopedCounter("test.aoe-counter", EffectTargetScope.SelectedEnemy, EffectTargetScope.AllEnemies),
                "aoe-stance", "fixture", 1);
            var aoeNext = PlayKind(aoeState, CardCategory.Attack, EffectTargetScope.SelectedEnemy,
                new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Fixed, Magnitude = 50 }, aoeHolder.Id);
            var aoeEvents = aoeNext.Events.Skip(aoeState.Events.Count).ToList();
            var aoeStart = aoeEvents.Single(e => e.Kind == BattleEventKind.CounterStarted);
            var aoeHits = aoeEvents.Where(e => e.Kind == BattleEventKind.DamageApplied && e.CardId == aoeStart.CardId).ToList();
            Check(aoeStart.Card != null && aoeStart.Card.TargetScope == EffectTargetScope.AllEnemies,
                "AoE counter must set Card.TargetScope to AllEnemies.");
            Check(aoeHits.Count == 2 && aoeHits.All(h => h.Amount == 200),
                "Paul Phoenix ST aura must NOT boost AoE counter (expected 2 hits of 200).");

            // 7c. Summon (Entity) turn-end attack triggers Counter Stance against entity's owner.
            var fischlDef = Fighter("fischl-counter-test", 3000, 100);
            fischlDef.Id = "fighter.pre-release.fischl";
            fischlDef.TraitIds.Add(ElementalRuleSet.GenshinTrait);
            GenshinSummonKits.Upgrade(fischlDef);
            var summonTargetDef = Fighter("summon-counter-holder", 3000, 100);
            var summonState = BattleEngine.Create("summon-triggers-counter",
                new[] { fischlDef }, null, new[] { summonTargetDef }, null, 9415,
                elementalRules: ElementalRuleSet.CreateDefault());
            var summonFischl = summonState.Player.Fighters[0];
            var summonDefender = summonState.Opponent.Fighters[0];
            BattleEntitySystem.CreateOrReplace(summonState, summonFischl, GenshinSummonKits.CreateOz());
            StatusSystem.Apply(summonDefender, summonDefender.Id, summonDefender.Side,
                MakeScopedCounter("test.summon-counter", EffectTargetScope.SelectedEnemy, EffectTargetScope.SelectedEnemy),
                "summon-stance", "fixture", 1);
            var emptyPlan = new PlanDraft(summonState).BuildPlan("pass-turn-for-oz");
            Check(BattleEngine.TryResolvePlan(summonState, emptyPlan, out var summonNext, out var summonErr), summonErr);
            var summonEvents = summonNext.Events.Skip(summonState.Events.Count).ToList();
            var ozEndIdx = summonEvents.FindIndex(e => e.Kind == BattleEventKind.EntityActionEnded && e.EntityDefinitionId == GenshinSummonKits.OzId);
            var summonCounterIdx = summonEvents.FindIndex(e => e.Kind == BattleEventKind.CounterStarted &&
                e.SourceId == summonDefender.Id && e.TargetId == summonFischl.Id);
            Check(ozEndIdx >= 0 && summonCounterIdx > ozEndIdx,
                "Summon (Entity) turn-end attack must proc enemy Counter Stance against the entity's owner.");

            // 7d. Stance card that deals damage via sequence triggers enemy Counter Stance.
            var stanceState = Create(9416);
            var stanceUser = stanceState.Player.Fighters[0];
            var stanceTarget = stanceState.Opponent.Fighters[0];
            StatusSystem.Apply(stanceTarget, stanceTarget.Id, stanceTarget.Side,
                MakeScopedCounter("test.stance-dmg-counter", EffectTargetScope.SelectedEnemy, EffectTargetScope.SelectedEnemy),
                "stance-dmg-counter", "fixture", 1);
            var damagingStanceEffect = new EffectDefinition
            {
                Kind = EffectKind.ApplyStatus,
                Target = EffectTargetScope.Self,
                StatusRecipe = new StatusRecipeDefinition
                {
                    Id = "test.offensive-stance",
                    Behavior = StatusBehavior.Stance,
                    DefaultDuration = 2
                }
            };
            damagingStanceEffect.Sequence.Add(new CardEffectStep
            {
                Timing = CardEffectTiming.AfterDamage,
                Effect = new EffectOperationDefinition
                {
                    Id = "stance-burst-damage",
                    Kind = EffectKind.Damage,
                    Target = EffectTargetScope.AllEnemies,
                    DamageRecipe = new DamageEffectRecipe
                    {
                        Family = DamageFamily.Additional,
                        Scaling = StatScaling.Fixed,
                        FixedAmount = 120,
                        CannotCrit = true,
                        CannotBlock = true
                    }
                }
            });
            var stanceNext = PlayKind(stanceState, CardCategory.Stance, EffectTargetScope.Self, damagingStanceEffect, stanceUser.Id);
            var stanceEvents = stanceNext.Events.Skip(stanceState.Events.Count).ToList();
            Check(stanceEvents.Any(e => e.Kind == BattleEventKind.CounterStarted &&
                e.SourceId == stanceTarget.Id && e.TargetId == stanceUser.Id),
                "A Stance card that deals damage to an enemy must proc enemy Counter Stance.");
        }

        // 8. ULT Supremacy: ULT ignores Evade (damage + debuff); ULT attacks, ULT-origin summons (Xiangling Pyronado),
        //    and ULT-triggered follow-ups never trigger Counter.
        {
            var evadeRecipe = new StatusRecipeDefinition
            {
                Id = "test.evade",
                Polarity = StatusPolarity.Buff,
                DefaultDuration = 2,
                EvadeAttacks = true
            };
            var counterRecipe = new StatusRecipeDefinition
            {
                Id = "test.ult-immune-counter",
                DefaultDuration = 2,
                Behavior = StatusBehavior.Stance,
                CounterEnabled = true,
                CounterCategory = CardCategory.Attack,
                CounterTarget = EffectTargetScope.SelectedEnemy,
                CounterEffect = new CounterEffectDefinition
                {
                    Kind = EffectKind.Damage,
                    Target = EffectTargetScope.SelectedEnemy,
                    Scaling = StatScaling.Fixed,
                    Magnitude = 200
                }
            };

            // 8a. Normal skill is evaded by EvadeAttacks; Ultimate ignores Evade (both damage and debuff) and does NOT trigger Counter.
            var ultState = Create(9417);
            var ultActor = ultState.Player.Fighters[0];
            var ultTarget = ultState.Opponent.Fighters[0];
            ultTarget.Stats.Defense = 0;
            StatusSystem.Apply(ultTarget, ultTarget.Id, ultTarget.Side, evadeRecipe, "evade-1", "fixture", 1);
            StatusSystem.Apply(ultTarget, ultTarget.Id, ultTarget.Side, counterRecipe, "counter-1", "fixture", 1);

            var skillNext = PlayKind(ultState, CardCategory.Attack, EffectTargetScope.SelectedEnemy,
                new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Fixed, Magnitude = 200 }, ultTarget.Id);
            var skillEvents = skillNext.Events.Skip(ultState.Events.Count).ToList();
            Check(skillEvents.Any(e => e.Kind == BattleEventKind.AttackEvaded && e.Message == "Evade"),
                "Normal skill attack must still be evaded by EvadeAttacks.");

            var ultEffect = new EffectDefinition { Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy, Scaling = StatScaling.Fixed, Magnitude = 300 };
            ultEffect.Sequence.Add(new CardEffectStep
            {
                Timing = CardEffectTiming.AfterDamage,
                Effect = new EffectOperationDefinition
                {
                    Id = "ult-debuff",
                    Kind = EffectKind.ApplyStatus,
                    Target = EffectTargetScope.SelectedEnemy,
                    StatusRecipe = new StatusRecipeDefinition { Id = "test.ult-debuff", Polarity = StatusPolarity.Debuff, DefaultDuration = 2 }
                }
            });
            ultActor.Definition.UltimateCategory = CardCategory.AttackDebuff;
            ultActor.Definition.UltimateTargetScope = EffectTargetScope.SelectedEnemy;
            ultActor.Definition.UltimateTiers[0].Category = CardCategory.AttackDebuff;
            ultActor.Definition.UltimateTiers[0].Effect = ultEffect;
            ultActor.PowerGauge = 5;
            var ultCard = new CardState
            {
                Id = "ult-supremacy-card",
                OwnerFighterId = ultActor.Id,
                Kind = CardKind.Ultimate,
                Category = CardCategory.Ultimate,
                EffectCategory = CardCategory.AttackDebuff,
                TargetScope = EffectTargetScope.SelectedEnemy,
                UltimateTier = 0
            };
            ultState.Player.Hand.Clear();
            ultState.Player.Hand.Add(ultCard);
            var ultDraft = new PlanDraft(ultState);
            Check(ultDraft.QueuePlay(ultCard.Id, ultTarget.Id, out var ultQErr), ultQErr);
            Check(BattleEngine.TryResolvePlan(ultState, ultDraft.BuildPlan("ult-supremacy-plan"), out var ultNext, out var ultErr), ultErr);
            var ultEvents = ultNext.Events.Skip(ultState.Events.Count).ToList();
            Check(!ultEvents.Any(e => e.Kind == BattleEventKind.AttackEvaded),
                "Ultimate must ignore Evade (no AttackEvaded).");
            Check(ultEvents.Any(e => e.Kind == BattleEventKind.DamageApplied && e.CardId == ultCard.Id && e.Amount > 0),
                "Ultimate must deal damage through Evade.");
            Check(ultEvents.Any(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == "test.ult-debuff"),
                "Ultimate debuff must ignore Evade.");
            Check(!ultEvents.Any(e => e.Kind == BattleEventKind.CounterStarted),
                "Ultimate attack must NOT trigger enemy Counter Stance.");

            // 8b. Xiangling Pyronado (ULT-origin summon) ignores Evade and does NOT trigger Counter.
            var xianglingDef = Fighter("xiangling-ult-test", 3000, 500);
            xianglingDef.Id = "fighter.pre-release.xiangling";
            xianglingDef.TraitIds.Add(ElementalRuleSet.GenshinTrait);
            GenshinSummonKits.Upgrade(xianglingDef);
            var pyroTargetDef = Fighter("pyronado-target", 3000, 100);
            var pyroState = BattleEngine.Create("pyronado-ult-supremacy",
                new[] { xianglingDef }, null, new[] { pyroTargetDef }, null, 9418,
                elementalRules: ElementalRuleSet.CreateDefault());
            var xiangling = pyroState.Player.Fighters[0];
            var pyroTarget = pyroState.Opponent.Fighters[0];
            pyroTarget.Stats.Defense = 0;
            BattleEntitySystem.CreateOrReplace(pyroState, xiangling, GenshinSummonKits.CreatePyronado(false));
            StatusSystem.Apply(pyroTarget, pyroTarget.Id, pyroTarget.Side, evadeRecipe, "evade-pyro", "fixture", 1);
            StatusSystem.Apply(pyroTarget, pyroTarget.Id, pyroTarget.Side, counterRecipe, "counter-pyro", "fixture", 1);
            var pyroPlan = new PlanDraft(pyroState).BuildPlan("pass-turn-for-pyronado");
            Check(BattleEngine.TryResolvePlan(pyroState, pyroPlan, out var pyroNext, out var pyroErr), pyroErr);
            var pyroEvents = pyroNext.Events.Skip(pyroState.Events.Count).ToList();
            Check(pyroEvents.Any(e => e.Kind == BattleEventKind.DamageApplied && e.EntityDefinitionId == GenshinSummonKits.PyronadoId && e.Amount > 0),
                "Pyronado (ULT summon) must ignore Evade and deal damage.");
            Check(!pyroEvents.Any(e => e.Kind == BattleEventKind.AttackEvaded),
                "Pyronado (ULT summon) must not be evaded.");
            Check(!pyroEvents.Any(e => e.Kind == BattleEventKind.CounterStarted),
                "Pyronado (ULT summon) must NOT trigger enemy Counter Stance.");
        }

        Console.WriteLine("PASS: " + (_assertions - startAssertions) + " counter improvement, ULT supremacy, ST/AoE, summon/stance triggers, normal-card ownership, after-action ordering, death handling, revive-after-final-hit and batched Oz follow-up assertions.");
    }
}
