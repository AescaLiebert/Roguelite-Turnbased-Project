using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class BattlePlaybackChecks
{
    private static PassiveReactionDefinition BlockReduction() => new PassiveReactionDefinition {
        Id = "test.block-reduction", ExecutionVersion = 1, Trigger = PassiveEventKind.BeforeDamageCommit,
        ActorRelation = PassiveRelation.Enemies, TargetRelation = PassiveRelation.Self, RequireBlocked = true,
        LimitScope = PassiveLimitScope.Event, MaximumActivations = 1, AllowReactionOrigin = true,
        Commands = new List<PassiveCommandDefinition> { new PassiveCommandDefinition {
            Kind = PassiveCommandKind.ExecuteEffect, Effect = new CardEffectOperationDefinition {
                Id = "test.reduce-contact", Kind = CardEffectOperationKind.ReduceCurrentDamage,
                Target = EffectTargetScope.Self, Magnitude = 4500 } } } };

    private static void CurrentDamageReductionChecks()
    {
        var rule = BlockReduction();
        var passive = new PassiveDefinition { Id = "test.block", Reactions = { rule } };
        Check(PassiveRuleValidator.Validate(passive).Count == 0, "Fixed block reduction validates.");
        var invalid = passive.Clone(); invalid.Reactions[0].Trigger = PassiveEventKind.DamageResolved;
        Check(PassiveRuleValidator.Validate(invalid).Count > 0, "A committed damage fact cannot modify a previous hit.");
        invalid = passive.Clone(); invalid.Reactions[0].Commands[0].Effect.Magnitude = 10001;
        Check(PassiveRuleValidator.Validate(invalid).Count > 0, "Damage reduction cannot exceed 100%.");
        invalid = passive.Clone(); invalid.Reactions[0].Commands[0].Effect.Kind = CardEffectOperationKind.ApplyStatus;
        Check(PassiveRuleValidator.Validate(invalid).Count > 0, "Interception does not accept status side effects.");

        BattleState Fixture(bool enabled, int blockChance = 10000, int critChance = 0)
        {
            var attacker = Fighter("contact-attacker", 100000, 1000);
            var defender = Fighter("contact-defender", 100000, 100);
            attacker.BaseStats.PierceBp = 0; attacker.BaseStats.CritChanceBp = critChance;
            defender.BaseStats.Defense = 0; defender.BaseStats.ResistanceBp = 0;
            defender.BaseStats.CritResistanceBp = 0; defender.BaseStats.BlockChanceBp = blockChance;
            defender.BaseStats.BlockPowerBp = 0;
            if (enabled) defender.Passive = passive.Clone();
            return BattleEngine.Create("contact-check", new[] { attacker }, null, new[] { defender }, null, 8401);
        }
        foreach (var outcomes in new[] { (10000, 0, true), (0, 0, false), (10000, 10000, false) })
        {
            var baseline = Fixture(false, outcomes.Item1, outcomes.Item2);
            var reduced = Fixture(true, outcomes.Item1, outcomes.Item2);
            var effect = new EffectDefinition { Kind = EffectKind.Damage, Scaling = StatScaling.Attack,
                CoefficientBp = 10000, Attack = new DamageAttackDefinition { HitCount = 3 } };
            baseline = PlayKind(baseline, CardCategory.Attack, EffectTargetScope.SelectedEnemy, effect.Clone());
            reduced = PlayKind(reduced, CardCategory.Attack, EffectTargetScope.SelectedEnemy, effect.Clone());
            var originalHits = baseline.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.TargetId == baseline.Opponent.Fighters[0].Id).ToArray();
            var modifiedHits = reduced.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.TargetId == reduced.Opponent.Fighters[0].Id).ToArray();
            Check(originalHits.Length == 3 && modifiedHits.Length == 3, "The same three contacts resolve.");
            for (var i = 0; i < 3; i++)
                Check(modifiedHits[i].Amount == (outcomes.Item3 ? (int)((long)originalHits[i].Amount * 5500 / 10000) : originalHits[i].Amount),
                    "Only blocked contacts lose 45% of their resolved damage, including the triggering hit.");
            Check(reduced.Opponent.Fighters[0].Statuses.Instances.Count == 0 && reduced.Player.Fighters[0].Statuses.Instances.Count == 0,
                "Direct reduction leaves no self or enemy status.");
            Check(reduced.RngDrawCount == baseline.RngDrawCount, "Interception consumes no extra RNG rolls.");
        }

        var state = Fixture(true); var source = state.Player.Fighters[0]; var target = state.Opponent.Fighters[0];
        target.Shield = 400;
        var policy = new DamagePolicy { Family = DamageFamily.Normal };
        var damage = new DamageResult { FormulaDamage = 1000, CalculatedDamage = 1000, WasBlocked = true };
        CombatPolicySystem.PrepareIncomingDamage(state, source, target, damage, policy, "shield-contact");
        Check(damage.FormulaDamage == 550 && damage.ShieldLost == 400 && damage.HealthLost == 150,
            "Reduction precedes shield and HP allocation.");
        Check(target.Health == 100000 && target.Shield == 400, "Interception calculates loss before committing HP or shields.");
        damage = new DamageResult { FormulaDamage = 1000, CalculatedDamage = 1000, WasBlocked = false };
        CombatPolicySystem.PrepareIncomingDamage(state, source, target, damage, policy, "next-contact");
        Check(damage.FormulaDamage == 1000, "The next unblocked contact inherits no reduction.");

        var definition = SnapshotJson.Deserialize<CharacterDefinition>(File.ReadAllText("Artifacts/CharacterCreatorStudio/M0/KaeyaLegacyDefinition.json"));
        definition.Passive = passive.Clone();
        var document = StudioDocumentService.ImportCharacter(definition);
        StudioPassiveEditing.ImportReactions(document);
        var compiled = StudioCompiler.Compile(document);
        Check(compiled.Success, "Studio imports and compiles the block-only contact operation: " + string.Join("; ", compiled.Diagnostics));
        var roundtrip = SnapshotJson.Deserialize<CharacterDefinition>(SnapshotJson.Serialize(compiled.Character));
        Check(roundtrip.Passive.Reactions.Single().Trigger == PassiveEventKind.BeforeDamageCommit,
            "The new timing persists through compile and JSON round-trip.");

        var asset = File.ReadAllText("Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/chizuru96_passive.asset");
        var payload = Regex.Match(asset, @"(?ms)^  studioDefinitionJson: '(.*?)'(?=\r?\n|\z)").Groups[1].Value;
        var native = SnapshotJson.Deserialize<PassiveDefinition>(Regex.Replace(payload, @"\r?\n +", " ").Replace("''", "'"));
        var chizuru = native.Reactions.Single(r => r.Id.EndsWith(".blocked-damage-reduction"));
        Check(PassiveRuleValidator.Validate(native).Count == 0 && chizuru.Trigger == PassiveEventKind.BeforeDamageCommit && chizuru.RequireBlocked,
            "The saved Chizuru passive uses valid block-only interception.");
        IEnumerable<PassiveCommandDefinition> ActionCommands(IEnumerable<PassiveActionDefinition> actions)
        {
            foreach (var action in actions)
            {
                foreach (var command in action.Commands) yield return command;
                foreach (var command in ActionCommands(action.Children)) yield return command;
                foreach (var command in ActionCommands(action.ElseChildren)) yield return command;
            }
        }
        var nativeCommands = chizuru.Commands.Concat(ActionCommands(chizuru.Actions)).ToArray();
        Check(nativeCommands.Length == 1 && nativeCommands[0].Effect.Kind == CardEffectOperationKind.ReduceCurrentDamage &&
            nativeCommands[0].Effect.Magnitude == 4500 && nativeCommands[0].Effect.Status == null,
            "The saved Chizuru passive replaces the status workaround with direct 45% reduction.");
        target.Definition.Passive = native;
        CharacterPassiveRuntime.Refresh(state);
        damage = new DamageResult { FormulaDamage = 1000, CalculatedDamage = 1000, WasBlocked = true };
        CombatPolicySystem.PrepareIncomingDamage(state, source, target, damage, policy, "native-chizuru");
        Check(damage.FormulaDamage == 550 && target.Statuses.Instances.Count == 0,
            "The actual saved Chizuru passive reduces the triggering contact without a status.");
        Console.WriteLine("PASS: " + _assertions + " current-damage reduction assertions.");
    }
}
