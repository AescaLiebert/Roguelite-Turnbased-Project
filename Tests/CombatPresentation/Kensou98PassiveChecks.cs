using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static void Kensou98PassiveChecks()
    {
        var asset = File.ReadAllText("Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/kensou98_Passive.asset");
        var payload = Regex.Match(asset, "(?ms)^  studioDefinitionJson: (\".*?\"|'.*?')(?=\\r?\\n(?:  [A-Za-z]|\\z)|\\z)").Groups[1].Value;
        payload = Regex.Replace(Regex.Replace(payload, @"\\\r?\n +", ""), @"\r?\n +", " ");
        payload = Regex.Replace(payload, @"(?<!\\)\\x([0-9a-fA-F]{2})", "\\u00$1");
        var json = payload.StartsWith("\"") ? SnapshotJson.Deserialize<string>(payload) : payload.Substring(1, payload.Length - 2).Replace("''", "'");
        var passive = SnapshotJson.Deserialize<PassiveDefinition>(json);
        var reaction = passive.Reactions.Single(r => r.Id == "fighter.pre-release.kensou98.ultimate-team-reduction");
        var commands = reaction.Commands.Concat(ActionCommands(reaction.Actions)).ToArray();
        var operation = commands.Single().Effect;
        var recipe = operation.Status.InlineRecipe;
        Check(reaction.ExecutionVersion == 1, "Kensou's saved Ultimate hook must use the production lifecycle version.");
        Check(PassiveRuleValidator.Validate(passive).Count == 0, "Kensou's saved passive validates.");
        Check(reaction.Trigger == PassiveEventKind.AfterAction && reaction.FilterCategory && reaction.Category == CardCategory.Ultimate &&
            operation.Target == EffectTargetScope.AllAllies && recipe.DefaultDuration == 3 &&
            recipe.Modifiers.Single().ResolvedTarget == ModifierTarget.NormalDamageReduction && recipe.Modifiers.Single().Amount == 3500,
            "The Ultimate reaction grants 35% damage reduction to allies for three turns.");

        var kensou = Fighter("fighter.pre-release.kensou98", 100000, 1000);
        kensou.Passive = passive.Clone();
        kensou.PassiveId = passive.Id;
        kensou.UltimateTiers[0].Effect = new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Fixed,
            Magnitude = 1, Target = EffectTargetScope.SelectedEnemy };
        var ally = Fighter("kensou-ally", 100000, 1000);
        var enemy = Fighter("kensou-enemy", 100000, 1000);
        var state = BattleEngine.Create("kensou98-passive", new[] { kensou, ally }, null, new[] { enemy }, null, 9852,
            capturePassiveTrace: true);
        var next = PlayOwned(state, TeamSide.Player, 1, 0, state.Opponent.Fighters[0].Id, ultimate: true);
        var applied = next.Player.Fighters.SelectMany(f => f.Statuses.Instances.Select(s => new { Fighter = f, Status = s }))
            .Where(item => item.Status.RecipeId == recipe.Id).ToArray();
        Check(applied.Length == 2 && applied.All(item => item.Status.RemainingDuration == 3),
            "Using Kensou's Ultimate grants the three-turn reduction status to both living allies.");
        Check(next.Events.Count(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == recipe.Id) == 2,
            "The passive emits one status application for each ally.");
        Check(StatusSystem.BuildDamagePolicy(next.Opponent.Fighters[0], next.Player.Fighters[0], DamageFamily.Normal).IncomingDecreaseBp == 3500,
            "The granted status contributes 35% incoming damage reduction.");
        Console.WriteLine("PASS: " + _assertions + " Kensou98 passive assertions.");
    }

    private static IEnumerable<PassiveCommandDefinition> ActionCommands(IEnumerable<PassiveActionDefinition> actions)
    {
        foreach (var action in actions ?? Array.Empty<PassiveActionDefinition>())
        {
            foreach (var command in action.Commands ?? new List<PassiveCommandDefinition>()) yield return command;
            foreach (var command in ActionCommands(action.Children)) yield return command;
            foreach (var command in ActionCommands(action.ElseChildren)) yield return command;
        }
    }
}
