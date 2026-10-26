using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class Program
{
    private static CharacterDefinition NativePaul()
    {
        const string prefix = "Assets/Project/Data/Character/Pre-Release_Phase/PR_Tekken/paul-phoenix";
        var kit = ReadAsset<CharacterDefinition>(prefix + ".asset", "studioMetadataJson");
        kit.Passive = ReadAsset<PassiveDefinition>(prefix + "_Passive.asset", "studioDefinitionJson");
        kit.Skills = new List<SkillDefinition> { ReadAsset<SkillDefinition>(prefix + "_skilldata1.asset", "studioDefinitionJson"),
            ReadAsset<SkillDefinition>(prefix + "_skilldata2.asset", "studioDefinitionJson") };
        kit.UltimateTiers = ReadAsset<List<UltimateTierDefinition>>(prefix + "_ultdata1.asset", "studioDefinitionJson");
        return kit;
    }

    private static CharacterDefinition PaulFixture(CharacterDefinition kit = null, int hits = 1)
    {
        kit = kit?.Clone() ?? NativePaul();
        kit.AttributeId = "attribute.speed";
        kit.BaseStats = new StatBlock { MaxHealth = 10000, Attack = 100, Defense = 100,
            ResistanceBp = 1000, CritResistanceBp = 1000, CritDefenseBp = 1000, CritChanceBp = 0, BlockChanceBp = 0 };
        kit.StatGrowth = new CharacterStatGrowth();
        foreach (var skill in kit.Skills)
        {
            skill.Category = CardCategory.Attack;
            skill.TargetScope = skill.Slot == 1 ? EffectTargetScope.SelectedEnemy : EffectTargetScope.AllEnemies;
            skill.DamageAnimation = new DamageAttackDefinition { HitCount = hits };
            foreach (var rank in skill.Ranks) rank.Effect = new EffectDefinition {
                Kind = EffectKind.Damage, Target = skill.TargetScope, Scaling = StatScaling.Attack,
                CoefficientBp = 10000, Attack = new DamageAttackDefinition { HitCount = hits } };
        }
        return kit;
    }

    private static BattleState PaulBattle(int hits = 1, int enemies = 2, CharacterDefinition kit = null)
    {
        var ally = PaulFixture(Character("paul-ally"));
        return BattleEngine.Create("paul-kit", new[] { PaulFixture(kit, hits), ally, PaulFixture(Character("paul-second-ally")) }, null,
            Enumerable.Range(0, enemies).Select(i => Character("paul-enemy-" + i, 100000)).ToArray(),
            null, 917, TeamSide.Player);
    }

    private static BattleState PaulTurn(BattleState state, params (int owner, int slot, int rank, int target)[] attacks)
    {
        var plan = new TurnPlan { RequestId = "paul-plan-" + state.Revision, ExpectedRevision = state.Revision };
        state.Player.Hand.Clear();
        for (var i = 0; i < attacks.Length; i++)
        {
            var attack = attacks[i]; var owner = state.Player.Fighters[attack.owner];
            var skill = owner.Definition.Skills.Single(s => s.Slot == attack.slot);
            var card = new CardState { Id = "paul-card-" + state.Revision + "-" + i, OwnerFighterId = owner.Id,
                SkillId = skill.Id, Rank = attack.rank, Kind = CardKind.Skill, Category = skill.Category,
                EffectCategory = skill.Category, TargetScope = skill.TargetScope };
            state.Player.Hand.Add(card);
            plan.Actions.Add(new PlannedAction { CardId = card.Id, TargetFighterId = state.Opponent.Fighters[attack.target].Id });
        }
        Check(BattleEngine.TryResolvePlan(state, plan, out var next, out var error), error ?? "Paul test plan resolves.");
        return next;
    }

    private static List<BattleEvent> PaulExtra(BattleState state) => state.Events.Where(e =>
        e.Kind == BattleEventKind.DamageApplied && e.EffectId == PaulPhoenixKit.RepeatId).ToList();

    private static void PaulPhoenixChecks()
    {
        var native = NativePaul();
        Check(native.Passive.Auras.Count == 2 && native.Passive.Reactions.Count == 1,
            "Saved passive contains the two continuous auras and one complete repeat-target rule.");
        var document = ReadAsset<StudioDocument>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Tekken/paul-phoenix.asset", "studioAuthoringJson");
        document.LegacyCharacter = native.Clone();
        document.AuthoredCharacter = StudioPassiveEditing.RemoveGenerated(native, document);
        var compiled = StudioCompiler.Compile(document);
        Check(compiled.Success, "Saved Paul Studio graph compiles: " + string.Join(";", compiled.Diagnostics.Select(d => d.Message)));
        Check(!native.ReviewNotes.Any(n => n.Contains("does not track")), "Old approximation warning is removed.");

        foreach (var owner in new[] { 0, 1 })
        foreach (var slot in new[] { 1, 2 })
        {
            var state = PaulTurn(PaulBattle(), (owner, slot, 1, 0));
            var primary = state.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.DamageOrigin == ElementalDamageOrigin.Card).ToList();
            Check(primary.Count == (slot == 1 ? 1 : 2) && primary.All(e => e.Amount == (slot == 1 ? 150 : 100)),
                "Paul and teammates gain +50% on single-target attacks, without boosting AoE.");
            Check(PaulExtra(state).Count == 0, "First attacks do not trigger the repeat package.");
        }
        var soloArea = PaulTurn(PaulBattle(enemies: 1), (1, 2, 1, 0));
        Check(soloArea.Events.Single(e => e.Kind == BattleEventKind.DamageApplied).Amount == 100,
            "An AoE with one surviving enemy remains AoE for the aura.");
        var unavailable = PaulBattle(); unavailable.Player.Fighters[0].IsReserve = true;
        CharacterPassiveRuntime.Refresh(unavailable);
        var policy = AttackEffectSystem.Prepare(null, unavailable, unavailable.Player.Fighters[1], unavailable.Opponent.Fighters[0],
            DamageFamily.Normal, new CardState { TargetScope = EffectTargetScope.SelectedEnemy });
        Check(policy.Policy.OutgoingIncreaseBp == 0, "The on-field team aura stops while Paul is in reserve.");
        var skillSequence = PaulBattle();
        skillSequence.Player.Fighters[1].Definition.Skills[0].Ranks[0].Effect.Sequence.Add(new CardEffectStep {
            Timing = CardEffectTiming.AfterDamage, Effect = new EffectStepDefinition { Id = "single-target-additional", Kind = EffectKind.Damage,
                Target = EffectTargetScope.SelectedEnemy, DamageRecipe = new DamageEffectRecipe { Family = DamageFamily.Additional,
                    Scaling = StatScaling.Attack, CoefficientBp = 10000, CannotCrit = true, CannotBlock = true } } });
        skillSequence = PaulTurn(skillSequence, (1, 1, 1, 0));
        Check(skillSequence.Events.Where(e => e.Kind == BattleEventKind.DamageApplied).All(e => e.Amount == 150),
            "The aura follows single-target card-owned damage sequences, while passive damage keeps its own formula.");

        foreach (var hits in new[] { 1, 3 })
        {
            var state = PaulBattle(hits); state.Player.Fighters[0].Health = 5000;
            var before = state.Clone(); var start = state.Events.Count;
            state = PaulTurn(state, (0, 1, 1, 0), (0, 1, 2, 0), (0, 1, 3, 0));
            var extras = PaulExtra(state);
            Check(extras.Count == 2 && extras.All(e => e.DamageFamily == DamageFamily.Additional && e.Amount == 16000),
                "Second and third attacks each deal 16% enemy Max HP as Additional damage, once per action regardless of hit count.");
            var heals = state.Events.Where(e => e.Kind == BattleEventKind.HealApplied && e.EffectId == PaulPhoenixKit.RepeatId).ToList();
            Check(heals.Count == 2 && heals.All(e => e.Amount == 1600) && state.Player.Fighters[0].Health == 8200,
                "Both repeat activations heal Paul for 16% of his own Max HP.");
            Check(state.Events.Count(e => e.Kind == BattleEventKind.StatusApplied && e.StatusRecipeId == PaulPhoenixKit.DefenseId) == 6,
                "Every repeat activation grants the Defense-related buff to the entire active team.");
            foreach (var fighter in state.Player.Fighters)
            {
                var stats = StatusSystem.GetEffectiveStats(fighter);
                Check(stats.Defense == 110 && stats.ResistanceBp == 2000 && stats.CritResistanceBp == 2000 && stats.CritDefenseBp == 2000,
                    "Defense-related +10% includes DEF, Resistance, Crit Resistance, and Crit Defense; reapplication refreshes. Actual=" +
                    stats.Defense + "," + stats.ResistanceBp + "," + stats.CritResistanceBp + "," + stats.CritDefenseBp);
                Check(fighter.Statuses.Instances.Single(s => s.RecipeId == PaulPhoenixKit.DefenseId).RemainingDuration == 2,
                    "The team buff retains two turns at the end of its applying turn.");
            }
            GeoReplay(before, state, start);
            Check(Json(before.Player.Fighters[0].TurnAttackContacts) == Json(state.Player.Fighters[0].TurnAttackContacts),
                "Playback reconstructs the compact per-target attack history.");
            state = Pass(state); state = Pass(state);
            Check(StatusSystem.Count(state.Player.Fighters[0], recipeId: PaulPhoenixKit.DefenseId) == 1, "Team buff remains for its first owner turn.");
            state = Pass(state); state = Pass(state);
            Check(StatusSystem.Count(state.Player.Fighters[0], recipeId: PaulPhoenixKit.DefenseId) == 0, "Team buff expires after two owner turns.");
        }
        var alternating = PaulTurn(PaulBattle(), (0, 1, 1, 0), (0, 1, 2, 1), (0, 1, 3, 0));
        Check(PaulExtra(alternating).Count == 1 && PaulExtra(alternating)[0].TargetId == alternating.Opponent.Fighters[0].Id,
            "A-B-A triggers only when returning to A, including nonconsecutive attacks.");
        var distinct = PaulTurn(PaulBattle(enemies: 3), (0, 1, 1, 0), (0, 1, 2, 1), (0, 1, 3, 2));
        Check(PaulExtra(distinct).Count == 0, "Different enemies do not satisfy the same-target condition.");
        var area = PaulBattle(hits: 3); area.Player.Fighters[0].Health = 5000;
        area = PaulTurn(area, (0, 2, 1, 0), (0, 2, 2, 0));
        Check(PaulExtra(area).Count == 2 && PaulExtra(area).Select(e => e.TargetId).Distinct().Count() == 2 &&
            area.Player.Fighters[0].Health == 8200, "Repeating an AoE triggers the whole package once for each repeated enemy, regardless of hit count.");
        var patience = PaulBattle();
        foreach (var enemy in patience.Opponent.Fighters) enemy.Definition.BaseStats.Defense = 1000000;
        patience = PaulTurn(patience, (0, 1, 1, 0), (0, 1, 2, 0));
        Check(PaulExtra(patience).Count == 0 && patience.Player.Fighters[0].TurnAttackContacts.Count == 0,
            "Zero-damage contacts do not create repeat-target history or trigger the package.");
        var allies = PaulTurn(PaulBattle(), (0, 1, 1, 0), (1, 1, 1, 0), (1, 1, 2, 0));
        Check(PaulExtra(allies).Count == 0, "Allied attacks neither trigger nor count as Paul's repeat attacks.");
        var reset = PaulTurn(PaulBattle(), (0, 1, 1, 0)); reset = Pass(reset);
        reset = PaulTurn(reset, (0, 1, 1, 0));
        Check(PaulExtra(reset).Count == 0, "Target history resets on a new turn.");

        var snapshot = PaulBattle(); var actor = snapshot.Player.Fighters[0]; var target = snapshot.Opponent.Fighters[0];
        TurnLedger.RecordAttackContact(snapshot, actor, target.Id, "earlier-card");
        var clone = snapshot.Clone(); var json = Copy(snapshot); var ai = AiPlanningObservation.Create(snapshot);
        foreach (var copy in new[] { clone, json, ai })
            Check(TurnLedger.AttackedTargetEarlierThisTurn(copy, copy.Player.Fighters[0], copy.Opponent.Fighters[0], "next-card"),
                "Clones, JSON snapshots and AI preserve target history without requiring the event log.");
        clone.Player.Fighters[0].TurnAttackContacts[0].TargetId = "changed";
        Check(actor.TurnAttackContacts[0].TargetId == target.Id && ai.Events.Count == 0, "Target history is detached and does not expose the event log to AI.");

        var rage = PaulBattle(); actor = rage.Player.Fighters[0];
        foreach (var health in new[] { 4000, 3999, 6000, 2000, 4000 })
        {
            actor.Health = health; CharacterPassiveRuntime.Refresh(rage);
            Check(StatusSystem.GetEffectiveStats(actor).Attack == (health < 4000 ? 130 : 100),
                "Rage Art follows current HP strictly below 40%, including repeated entry and healing above the threshold.");
        }
        rage.Player.Fighters[0].Health = 3000; CharacterPassiveRuntime.Refresh(rage);
        rage = PaulTurn(rage, (0, 1, 1, 0), (0, 1, 2, 0));
        Check(rage.Player.Fighters[0].Health == 4600 && StatusSystem.GetEffectiveStats(rage.Player.Fighters[0]).Attack == 100,
            "The repeat heal immediately turns Rage Art off when it crosses 40% HP.");
    }
}
