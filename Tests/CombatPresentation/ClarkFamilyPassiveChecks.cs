using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class BattlePlaybackChecks
{
    private static void ClarkFamilyPassiveChecks()
    {
        var asset = File.ReadAllText("Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/clark98_Passive.asset");
        var payload = Regex.Match(asset, "(?ms)^  studioDefinitionJson: (\".*?\"|'.*?')(?=\\r?\\n(?:  [A-Za-z]|\\z)|\\z)").Groups[1].Value;
        payload = Regex.Replace(Regex.Replace(payload, @"\\\r?\n +", ""), @"\r?\n +", " ");
        var json = payload.StartsWith("\"") ? SnapshotJson.Deserialize<string>(payload) : payload.Substring(1, payload.Length - 2).Replace("''", "'");
        var passive = SnapshotJson.Deserialize<PassiveDefinition>(json);
        var aura = passive.Auras.Single(a => a.Id.EndsWith(".ralf-team-attack"));
        Check(PassiveRuleValidator.Validate(passive).Count == 0, "Clark's saved passive validates.");
        Check(aura.RequireRoster && aura.RosterRequirement.RosterFilter.FamilyId == "family.ralf" && aura.RosterRequirement.Threshold == 1 &&
            aura.Targets.Relation == PassiveRelation.Self && aura.Modifiers.Single().Amount == 3000,
            "Production Clark uses a self-only 30% modifier requiring one Ralf-family ally.");
        var cloned = aura.Clone(); cloned.RosterRequirement.RosterFilter.FamilyId = "family.other";
        Check(aura.RosterRequirement.RosterFilter.FamilyId == "family.ralf", "Aura clone owns its roster condition and filter.");
        var invalid = passive.Clone(); invalid.Auras.Single(a => a.Id == aura.Id).RosterRequirement.Kind = EffectConditionKind.Always;
        Check(PassiveRuleValidator.Validate(invalid).Count > 0, "Continuous roster gate rejects unsupported conditions.");

        CharacterDefinition Member(string id, string family)
        { var member = Fighter(id, 10000, 1000); member.FamilyId = family; member.TraitIds.Add("trait.ikari-team"); return member; }
        BattleState Fixture(bool paired, bool reserve = false, bool duplicate = false, bool enemyRalf = false)
        {
            var clark = Member("fighter.pre-release.clark98", "family.clark98"); clark.Passive = passive.Clone();
            var team = new[] { clark, Member("ally", paired && !reserve ? "family.ralf" : "family.other"),
                Member("ally-two", duplicate ? "family.ralf" : "family.other"), Member("reserve", paired && reserve ? "family.ralf" : "family.other") };
            return BattleEngine.Create("clark-family", team, null, new[] { Member("enemy", enemyRalf ? "family.ralf" : "family.enemy") }, null, 73);
        }
        foreach (var reserve in new[] { false, true })
        {
            var state = Fixture(true, reserve);
            var clark = state.Player.Fighters[0];
            Check(StatusSystem.GetEffectiveStats(clark).Attack == 1300, "Ralf family enables 30% base ATK, including reserve: " + reserve);
            Check(state.Player.Fighters.Skip(1).All(f => StatusSystem.GetEffectiveStats(f).Attack == 1000), "Only Clark receives the modifier.");
            Check(clark.Statuses.Instances.Count == 0 && !state.Events.Any(e => e.Kind == BattleEventKind.StatusApplied), "The passive applies no status.");
            CharacterPassiveRuntime.Refresh(state); CharacterPassiveRuntime.Refresh(state);
            Check(StatusSystem.GetEffectiveStats(clark).Attack == 1300, "Repeated passive refresh does not stack the bonus.");
            var ralf = state.Player.Fighters.Single(f => f.Definition.FamilyId == "family.ralf");
            ralf.Health = 0; ralf.IsAlive = false; CharacterPassiveRuntime.Refresh(state);
            Check(StatusSystem.GetEffectiveStats(clark).Attack == 1000 && clark.Statuses.Instances.Count == 0, "The continuous bonus clears when no living Ralf remains.");
            ralf.Health = 10000; ralf.IsAlive = true; CharacterPassiveRuntime.Refresh(state);
            Check(StatusSystem.GetEffectiveStats(clark).Attack == 1300, "A living Ralf restores the direct modifier.");
        }
        Check(StatusSystem.GetEffectiveStats(Fixture(false).Player.Fighters[0]).Attack == 1000, "Other Ikari-team allies do not satisfy the family condition.");
        Check(StatusSystem.GetEffectiveStats(Fixture(false, enemyRalf: true).Player.Fighters[0]).Attack == 1000, "Enemy Ralf does not satisfy the team condition.");
        Check(StatusSystem.GetEffectiveStats(Fixture(true, duplicate: true).Player.Fighters[0]).Attack == 1300, "Multiple Ralf-family allies grant the bonus only once.");

        // Reopening older Studio documents must replace the status path without dropping the heal.
        var legacy = Member("fighter.pre-release.clark98", "family.clark98");
        legacy.Passive = new PassiveDefinition { Id = legacy.Id + ".passive", Reactions = { new PassiveReactionDefinition {
            Id = legacy.Id + ".ralf-team-turn-buff", Trigger = PassiveEventKind.TeamTurnStarted, OwnTeamTurnOnly = true,
            ActorRelation = PassiveRelation.Self, Commands = {
                new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect, Effect = new CardEffectOperationDefinition {
                    Id = legacy.Id + ".passive-turn-heal", Kind = CardEffectOperationKind.Heal, Target = EffectTargetScope.Self,
                    Value = new EffectValueDefinition { Source = EffectValueSource.TargetMaxHealth, CoefficientBp = 800 } } },
                new PassiveCommandDefinition { Kind = PassiveCommandKind.ExecuteEffect, Effect = new CardEffectOperationDefinition {
                    Id = legacy.Id + ".passive-turn-attack", Kind = CardEffectOperationKind.ApplyStatus, Target = EffectTargetScope.Self,
                    Status = new StatusApplicationRecipe { InlineRecipe = new StatusRecipeDefinition { Id = "legacy.attack", Behavior = StatusBehavior.Stat,
                        Modifiers = { new StatModifierDefinition { Stat = StatId.Attack, Operation = ModifierOperation.PercentOfBase, Amount = 3000 } } } } } }
            } } } };
        legacy.SourceId = "source.synthetic.clark"; legacy.PassiveId = legacy.Passive.Id;
        for (var tier = 1; tier <= 5; tier++) { var ultimate = legacy.UltimateTiers[0].Clone(); ultimate.Tier = tier; legacy.UltimateTiers.Add(ultimate); }
        var document = StudioDocumentService.ImportCharacter(legacy); StudioPassiveEditing.ImportReactions(document);
        Check(StudioPassiveEditing.UpgradeClarkRalfAttack(document), "Older embedded authoring upgrades the attack status to a continuous modifier.");
        Check(!StudioPassiveEditing.UpgradeClarkRalfAttack(document), "Clark authoring upgrade is idempotent.");
        var compiled = StudioCompiler.Compile(document);
        Check(compiled.Success, "Upgraded Clark authoring compiles: " + string.Join("; ", compiled.Diagnostics));
        Check(compiled.Character.Passive.Auras.Single().RosterRequirement.RosterFilter.FamilyId == "family.ralf", "Studio compiler preserves the family gate.");
        Check(document.Actions.Any(a => a.Command?.Effect?.Kind == CardEffectOperationKind.Heal) &&
            !document.Actions.Any(a => a.Command?.Effect?.Kind == CardEffectOperationKind.ApplyStatus), "Upgrade preserves healing and removes the status operation.");
        var roundTrip = SnapshotJson.Deserialize<StudioDocument>(SnapshotJson.Serialize(document));
        Check(StudioCompiler.Compile(roundTrip).Success, "Family-gated authoring survives JSON round-trip.");
        Console.WriteLine("PASS: " + _assertions + " Clark family passive assertions.");
    }
}
