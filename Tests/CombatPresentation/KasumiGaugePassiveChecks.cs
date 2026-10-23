using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static void KasumiGaugePassiveChecks()
    {
        var start = _assertions;
        var passive = LoadKasumiPassive();
        var rule = passive.Reactions.Single(r => r.Id == "fighter.pre-release.kasumi96.enemy-gauge-attack-down");
        Check(rule.Trigger == PassiveEventKind.GaugeChanged && rule.ActorRelation == PassiveRelation.Any &&
            rule.TargetRelation == PassiveRelation.Enemies, "Kasumi listens to gauge changes on enemy recipients regardless of event source.");
        var threshold = rule.Conditions.Single();
        Check(threshold.Kind == EffectConditionKind.TargetGaugeAtLeast && threshold.Subject == ConditionSubject.EventTarget &&
            threshold.Threshold == CardRules.UltimateGaugeCost, "The passive checks whether the gauge recipient reached five gauge.");
        var apply = rule.Commands.Single().Effect;
        var recipe = apply.Status.InlineRecipe;
        var modifier = recipe.Modifiers.Single();
        Check(apply.Kind == CardEffectOperationKind.ApplyStatus && apply.Target == EffectTargetScope.TriggerTarget &&
            apply.Window == CardEffectWindow.AfterAction && apply.Status.DurationOverride == 2 &&
            modifier.ResolvedTarget == ModifierTarget.StatBundle && modifier.ResolvedBundle == StatBundleKind.AttackRelated &&
            modifier.Amount == -4000, "The recipient gets a two-turn 40% Attack-related reduction after the action.");

        BattleState Fixture(int gauge)
        {
            var kasumi = Fighter("fighter.pre-release.kasumi96", 20000, 120);
            kasumi.Passive = passive.Clone(); kasumi.PassiveId = passive.Id;
            var enemy = Fighter("gauge-recipient", 20000, 100);
            enemy.BaseStats.PierceBp = 7000; enemy.BaseStats.CritChanceBp = 5000; enemy.BaseStats.CritDamageBp = 9000;
            var state = BattleEngine.Create("kasumi-gauge:" + gauge, new[] { kasumi }, null, new[] { enemy }, null,
                9317, TeamSide.Opponent, capturePassiveTrace: true);
            var recipient = state.Opponent.Fighters[0];
            recipient.PowerGauge = gauge; recipient.PowerGaugeRemainderBp = 0;
            state.Opponent.TrainingDeck = true;
            state.Opponent.Hand.Clear();
            var skill = recipient.Definition.Skills.Single(s => s.Slot == 1);
            state.Opponent.Hand.Add(new CardState { Id = "kasumi-gauge-action", OwnerFighterId = recipient.Id,
                SkillId = skill.Id, Rank = 1, Category = skill.Category, TargetScope = skill.TargetScope, Kind = CardKind.Skill });
            state.ActingSide = TeamSide.Opponent; state.Phase = BattlePhase.Planning;
            state.ActionBudget = 3;
            return state;
        }

        BattleState ResolveEnemyAction(int gauge)
        {
            var state = Fixture(gauge);
            var draft = new PlanDraft(state);
            Check(draft.QueuePlay("kasumi-gauge-action", state.Player.Fighters[0].Id, out var queueError),
                "Queue enemy action: " + queueError);
            Check(BattleEngine.TryResolvePlan(state, draft.BuildPlan("kasumi-gauge-plan:" + gauge), out var next, out var resolveError),
                "Resolve enemy action: " + resolveError);
            return next;
        }

        var below = ResolveEnemyAction(3);
        var belowRecipient = below.Opponent.Fighters[0];
        Check(belowRecipient.PowerGauge == 4 && !belowRecipient.Statuses.Instances.Any(s => s.RecipeId == recipe.Id),
            "An enemy at four gauge does not receive the debuff. gauge=" + belowRecipient.PowerGauge +
            "; statuses=" + string.Join(",", belowRecipient.Statuses.Instances.Select(s => s.RecipeId)) +
            "; trace=" + string.Join(" | ", below.PassiveTrace.Select(t => t.Trigger + ":" + t.RuleId + ":" + t.ConditionsPassed + ":" + t.Fired + ":" + t.Reason)));

        var reached = ResolveEnemyAction(4);
        var recipient = reached.Opponent.Fighters[0];
        Check(recipient.PowerGauge == CardRules.UltimateGaugeCost &&
            recipient.Statuses.Instances.Count(s => s.RecipeId == recipe.Id) == 1,
            "The ordinary skill gauge gain from four to five applies exactly one debuff to the gauge recipient.");
        var stats = StatusSystem.GetEffectiveStats(recipient);
        Check(stats.Attack == 60 && stats.PierceBp == 3000 && stats.CritChanceBp == 1000 && stats.CritDamageBp == 5000,
            "Attack-related low reduces Attack and its related stats by the authored amounts.");
        Check(!reached.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == recipe.Id),
            "Kasumi's passive does not apply the status to its owner.");
        Check(reached.Events.Any(e => e.Kind == BattleEventKind.PowerGaugeChanged && e.TargetId == recipient.Id &&
                e.RootActionId == "kasumi-gauge-action") &&
            reached.PassiveTrace.Any(t => t.RuleId == rule.Id && t.ConditionsPassed && t.Fired),
            "The ordinary action publishes the gauge event and executes Kasumi's passive reaction.");

        Console.WriteLine("PASS: " + (_assertions - start) + " Kasumi96 gauge passive assertions.");
    }

    private static PassiveDefinition LoadKasumiPassive()
    {
        var asset = File.ReadAllText("Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/kasumi96_Passive.asset");
        var payload = Regex.Match(asset, "(?ms)^  studioDefinitionJson: (\".*?\"|'.*?')(?=\\r?\\n(?:  [A-Za-z]|\\z)|\\z)").Groups[1].Value;
        payload = Regex.Replace(Regex.Replace(payload, @"\\\r?\n +", ""), @"\r?\n +", " ");
        payload = Regex.Replace(payload, @"(?<!\\)\\x([0-9a-fA-F]{2})", "\\u00$1");
        var json = payload.StartsWith("\"") ? SnapshotJson.Deserialize<string>(payload) : payload.Substring(1, payload.Length - 2).Replace("''", "'");
        return SnapshotJson.Deserialize<PassiveDefinition>(json);
    }
}
