using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Combat.AI;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class Program
{
    private static CharacterDefinition NativeJin()
    {
        const string prefix = "Assets/Project/Data/Character/Pre-Release_Phase/PR_Tekken/jin";
        var kit = ReadAsset<CharacterDefinition>(prefix + ".asset", "studioMetadataJson");
        kit.Passive = ReadAsset<PassiveDefinition>(prefix + "_Passive.asset", "studioDefinitionJson");
        kit.Skills = new List<SkillDefinition> { ReadAsset<SkillDefinition>(prefix + "_skilldata1.asset", "studioDefinitionJson"),
            ReadAsset<SkillDefinition>(prefix + "_skilldata2.asset", "studioDefinitionJson") };
        kit.UltimateTiers = ReadAsset<List<UltimateTierDefinition>>(prefix + "_ultdata1.asset", "studioDefinitionJson");
        return kit;
    }

    private static BattleState JinBattle()
    {
        var state = BattleEngine.Create("jin-gauge", new[] { NativeJin(), Character("jin-ally"), Character("jin-reserve") }, null,
            new[] { Character("jin-enemy"), Character("jin-defeated") }, null, 917, TeamSide.Opponent);
        foreach (var f in state.Player.Fighters.Concat(state.Opponent.Fighters)) f.PowerGauge = 0;
        state.Player.Fighters[2].IsReserve = true; state.Player.Fighters[2].PowerGauge = 5;
        state.Opponent.Fighters[1].IsAlive = false; state.Opponent.Fighters[1].Health = 0;
        state.Opponent.Fighters[1].PowerGauge = 5;
        return state;
    }

    private static void JinStart(BattleState state, TeamSide side)
    {
        state.ActingSide = side;
        CharacterPassiveRuntime.EmitFact(state, new PassiveFact { Kind = PassiveEventKind.TeamTurnStarted, TurnSide = side,
            RootActionId = "jin-turn-" + state.Revision });
    }

    private static void JinPassiveChecks()
    {
        var native = NativeJin();
        var document = ReadAsset<StudioDocument>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Tekken/jin.asset", "studioAuthoringJson");
        document.LegacyCharacter = native.Clone(); document.AuthoredCharacter = StudioPassiveEditing.RemoveGenerated(native, document);
        var compiled = StudioCompiler.Compile(document);
        Check(compiled.Success, "Saved Jin Studio graph compiles: " + string.Join(";", compiled.Diagnostics.Select(d => d.Message)));
        Check(native.Passive.Reactions.Any(r => r.Id == JinPassive.CharacterId + ".rage-art"), "The unrelated Rage Art clause remains present.");
        var state = JinBattle();
        Check(!state.PassiveActivations.Any(a => a.Key.Contains(JinPassive.GaugeRuleId)),
            "Jin no longer receives a fixed gauge grant at battle start or the enemy's opening turn.");
        foreach (var amount in Enumerable.Range(0, 6))
        {
            state = JinBattle(); var jin = state.Player.Fighters[0];
            jin.Definition.Passive = compiled.Character.Passive.Clone();
            state.Opponent.Fighters[0].PowerGauge = amount;
            Check(PowerGaugeRules.HighestActiveGauge(state) == amount, "Highest active gauge ignores reserves and defeated fighters.");
            JinStart(state, TeamSide.Player);
            Check(jin.PowerGauge == amount, "Jin gains the current highest gauge amount, including zero and full gauge: " + amount);
            Check(state.Opponent.Fighters[0].PowerGauge == amount, "The source fighter keeps its gauge.");
            jin.PowerGauge = 0; state.Opponent.Fighters[0].PowerGauge = 5; state.Revision++;
            JinStart(state, TeamSide.Player);
            Check(jin.PowerGauge == 0, "The passive only activates once per battle.");
            foreach (var copy in new[] { state.Clone(), Copy(state), AiPlanningObservation.Create(state) })
            {
                JinStart(copy, TeamSide.Player);
                Check(copy.Player.Fighters[0].PowerGauge == 0, "Cloning, JSON and AI planning preserve the once-per-battle limit.");
            }
        }
        state = JinBattle(); state.Player.Fighters[1].PowerGauge = 4;
        JinStart(state, TeamSide.Player);
        Check(state.Player.Fighters[0].PowerGauge == 4 && state.Player.Fighters[1].PowerGauge == 4,
            "The highest-gauge fighter can be an ally and keeps its gauge.");
        state = JinBattle(); state.Player.Fighters[0].PowerGauge = 3; state.Opponent.Fighters[0].PowerGauge = 3;
        JinStart(state, TeamSide.Player);
        Check(state.Player.Fighters[0].PowerGauge == 5, "Gain is additive and stops at the normal five-point cap, including ties.");
        state = JinBattle(); state.Player.Fighters[0].PowerGauge = 4;
        JinStart(state, TeamSide.Player);
        Check(state.Player.Fighters[0].PowerGauge == 5, "Jin himself counts as an active fighter when he has the most gauge.");
        state = JinBattle(); state.Opponent.Fighters[0].PowerGauge = 4;
        JinStart(state, TeamSide.Opponent);
        Check(state.Player.Fighters[0].PowerGauge == 0, "Enemy turn starts cannot activate Jin's passive.");
        JinStart(state, TeamSide.Player);
        Check(state.Player.Fighters[0].PowerGauge == 4, "An ignored enemy turn does not consume the once-per-battle activation.");
        state = JinBattle(); state.Player.Fighters[0].IsReserve = true; state.Opponent.Fighters[0].PowerGauge = 4;
        JinStart(state, TeamSide.Player);
        Check(state.Player.Fighters[0].PowerGauge == 0, "Off-field Jin cannot gain gauge from this on-field passive.");
        state.Player.Fighters[0].IsReserve = false; JinStart(state, TeamSide.Player);
        Check(state.Player.Fighters[0].PowerGauge == 4, "Returning to the field permits the first eligible allied-turn activation.");

        state = JinBattle(); state.Opponent.Fighters[0].PowerGauge = 4;
        // BeginTurn deploys a reserve into an open slot before passive reactions.
        state.Player.Fighters[2].PowerGauge = 0;
        var before = state.Clone(); var start = state.Events.Count;
        state = Pass(state);
        var events = state.Events.Skip(start).Where(e => e.TargetId == state.Player.Fighters[0].Id && e.Kind == BattleEventKind.PowerGaugeChanged).ToList();
        Check(events.Count == 1 && events[0].Amount == 4 && events[0].TargetId == state.Player.Fighters[0].Id,
            "The real turn transition dispatches one +4 gauge event to Jin. Actual gauge events: " +
            string.Join("; ", events.Select(e => e.Amount + " -> " + e.PowerGaugeAfter + " (" + e.Message + ")")));
        foreach (var evt in state.Events.Skip(start)) BattlePlaybackState.Apply(before, evt);
        Check(before.Player.Fighters[0].PowerGauge == state.Player.Fighters[0].PowerGauge,
            "Gauge gain replays through the existing battle playback events.");
        Check(SnapshotJson.Serialize(native.UltimateTiers) == SnapshotJson.Serialize(compiled.Character.UltimateTiers),
            "The passive upgrade does not change Jin's ultimate data.");
    }
}
