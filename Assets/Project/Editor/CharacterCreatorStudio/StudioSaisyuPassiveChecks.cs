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
    /// <summary>Exercises the saved native asset through Unity's loaded runtime assembly without changing a scene or save.</summary>
    public static class StudioSaisyuPassiveChecks
    {
        private const string CharacterPath = "Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/saisyu95.asset";
        private const string RuleId = "fighter.pre-release.saisyu95.low-health-burn";

        public static string Run()
        {
            var source = AssetDatabase.LoadAssetAtPath<CharacterObject>(CharacterPath);
            Require(source != null, "Saisyu's native CharacterObject is missing.");
            var definition = CharacterObjectCatalogBuilder.CreateDefinition(source);
            var before = SnapshotJson.Serialize(definition);
            var rule = definition.Passive.Reactions.Single(r => r.Id == RuleId);
            var operation = Actions(rule.Actions).SelectMany(a => a.Commands)
                .Single(c => c.Effect?.Kind == CardEffectOperationKind.ApplyStatus).Effect;
            Require(operation.Status.InlineRecipe?.Id == "status.debuff.ignite" &&
                operation.Status.InlineRecipe.PeriodicDamage == null,
                "Use standard Ignite without the old Burning damage packet.");

            var session = StudioProductionBridge.OpenSource(source);
            try
            {
                Require(StudioDraftRepository.TryRead(session, out var document, out var library, out var error), error);
                var compiled = StudioCompiler.Compile(document, library);
                Require(compiled.Success && compiled.Hashes.Bundle == source.StudioBundleHash,
                    "Saved Studio source and the native runtime package must compile to the same bundle.");
            }
            finally { UnityEngine.Object.DestroyImmediate(session); }

            var scenarios = new[] { "owner", "teammate", "enemy", "enemy-targets-teammate", "enemy-crosses-threshold",
                "exactly-50-percent", "healthy-owner-low-hp-enemy", "opponent-side-owner" };
            foreach (var scenario in scenarios) RunScenario(definition, scenario);
            Require(SnapshotJson.Serialize(definition) == before, "Checks must not mutate the native character definition.");
            return "PASS: Saisyu native asset, Studio bundle roundtrip, 8 action/HP scenarios, enemy recipients, and once-per-battle snapshot persistence.";
        }

        private static void RunScenario(CharacterDefinition definition, string scenario)
        {
            var ownerSide = scenario == "opponent-side-owner" ? TeamSide.Opponent : TeamSide.Player;
            var enemyAction = scenario.StartsWith("enemy", StringComparison.Ordinal) ||
                scenario == "healthy-owner-low-hp-enemy" || scenario == "opponent-side-owner";
            var side = enemyAction ? OtherSide(ownerSide) : ownerSide;
            var owners = new[] { definition, Other(definition, "check.ally") };
            var enemies = new[] { Other(definition, "check.enemy"), Other(definition, "check.enemy2") };
            var state = BattleEngine.Create("saisyu-native-check:" + scenario,
                ownerSide == TeamSide.Player ? owners : enemies, null,
                ownerSide == TeamSide.Player ? enemies : owners, null, 1234, side, capturePassiveTrace: true);
            var owner = state.Team(ownerSide).Fighters[0];
            var maximum = StatusSystem.GetEffectiveStats(owner).MaxHealth;
            var healthy = scenario == "healthy-owner-low-hp-enemy";
            owner.Health = maximum * (healthy || scenario == "enemy-crosses-threshold" ? 51 :
                scenario == "exactly-50-percent" ? 50 : 49) / 100;
            if (healthy) state.OtherTeam(ownerSide).Fighters[0].Health = 1000;
            CharacterPassiveRuntime.Refresh(state);
            var actor = enemyAction ? state.OtherTeam(ownerSide).Fighters[0] :
                scenario == "teammate" ? state.Team(ownerSide).Fighters[1] : owner;
            var target = enemyAction ? state.Team(ownerSide).Fighters[healthy || scenario == "enemy-targets-teammate" ? 1 : 0] :
                state.OtherTeam(ownerSide).Fighters[0];
            var skill = actor.Definition.Skills[0];
            var card = new CardState { Id = "check:" + scenario, OwnerFighterId = actor.Id, Kind = CardKind.Skill,
                SkillId = skill.Id, Rank = 1, Category = CardRules.ResolveCategory(skill),
                EffectCategory = CardRules.ResolveCategory(skill), TargetScope = CardRules.ResolveTargetScope(skill) };
            state.Team(side).Hand.Clear(); state.Team(side).Hand.Add(card);
            var draft = new PlanDraft(state);
            Require(draft.QueuePlay(card.Id, target.Id, out var queueError), scenario + ": " + queueError);
            Require(BattleEngine.TryResolvePlan(state, draft.BuildPlan("plan:" + scenario), out var next, out var resolveError),
                scenario + ": " + resolveError);
            Func<BattleEvent, bool> applied = e => e.Kind == BattleEventKind.StatusApplied && e.SourceId == owner.Id &&
                e.EffectId == RuleId && e.StatusRecipeId == "status.debuff.ignite";
            var applications = next.Events.Where(applied).ToList();
            var expected = healthy ? 0 : enemies.Length;
            Require(applications.Count == expected, scenario + ": wrong number of passive Ignite applications.");
            Require(applications.All(e => next.OtherTeam(ownerSide).FindFighter(e.TargetId) != null),
                scenario + ": Ignite must target Saisyu's enemies, independently of the event actor's side.");
            Require(applications.All(e => next.Events.IndexOf(e) > next.Events.FindIndex(t =>
                t.Kind == BattleEventKind.ActionTiming && t.Timing == CardEffectTiming.AfterAction)),
                scenario + ": Ignite must follow the action-end event.");

            var clone = SnapshotJson.Deserialize<BattleState>(SnapshotJson.Serialize(next));
            var clonedOwner = clone.Team(ownerSide).Fighters[0];
            if (!healthy) clonedOwner.Health = maximum * 40 / 100;
            foreach (var nextActor in new[] { clonedOwner, clone.Team(ownerSide).Fighters[1], clone.OtherTeam(ownerSide).Fighters[0] })
                CharacterPassiveRuntime.NotifyAction(clone, PassiveEventKind.AfterAction, nextActor,
                    clone.OtherTeam(nextActor.Side).Fighters[0], "another-action:" + nextActor.Id);
            Require(clone.Events.Count(applied) == expected,
                scenario + ": once-per-battle limit must survive changing actors and reloading the battle snapshot.");
        }

        private static CharacterDefinition Other(CharacterDefinition basis, string id)
        {
            var result = basis.Clone(); result.Id = result.SourceId = id;
            result.BaseStats = new StatBlock { MaxHealth = 100000, Attack = 1000 };
            result.Passive = new PassiveDefinition { Id = id + ".passive" }; result.PassiveId = result.Passive.Id;
            foreach (var skill in result.Skills)
                foreach (var rank in skill.Ranks)
                    rank.Effect = new EffectDefinition { Scaling = StatScaling.Attack, CoefficientBp = 10000 };
            return result;
        }

        private static IEnumerable<PassiveActionDefinition> Actions(IEnumerable<PassiveActionDefinition> actions)
        {
            foreach (var action in actions)
            {
                yield return action;
                foreach (var child in Actions(action.Children)) yield return child;
            }
        }

        private static TeamSide OtherSide(TeamSide side) => side == TeamSide.Player ? TeamSide.Opponent : TeamSide.Player;
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
