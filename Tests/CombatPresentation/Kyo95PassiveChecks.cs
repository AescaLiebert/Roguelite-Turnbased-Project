using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;

internal static partial class BattlePlaybackChecks
{
    private static void Kyo95PassiveChecks()
    {
        var asset = File.ReadAllText("Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/kyo95_Passive.asset");
        var payload = Regex.Match(asset, "(?ms)^  studioDefinitionJson: (\".*?\"|'.*?')(?=\\r?\\n(?:  [A-Za-z]|\\z)|\\z)").Groups[1].Value;
        payload = Regex.Replace(Regex.Replace(payload, @"\\\r?\n +", ""), @"\r?\n +", " ");
        payload = Regex.Replace(payload, @"(?<!\\)\\x([0-9a-fA-F]{2})", "\\u00$1");
        var json = payload.StartsWith("\"") ? SnapshotJson.Deserialize<string>(payload) : payload.Substring(1, payload.Length - 2).Replace("''", "'");
        var passive = SnapshotJson.Deserialize<PassiveDefinition>(json);

        Check(PassiveRuleValidator.Validate(passive).Count == 0, "Authored Kyo95 passive must validate.");
        Check(passive.Reactions.Count(r => r.Trigger == PassiveEventKind.BeforeDamage) == 1,
            "Kyo must have one current-attack modifier, with no permanent Iori buff.");
        Check(!passive.Reactions.Any(r => r.Trigger == PassiveEventKind.BattleStarted), "Iori bonus must not be a battle-start status.");
        foreach (var category in new[] { CardCategory.Attack, CardCategory.AttackDebuff })
        foreach (var ultimate in new[] { false, true })
        {
            var kyo = Fighter("fighter.pre-release.kyo95", 100000, 1000);
            kyo.Passive = passive.Clone(); kyo.PassiveId = passive.Id;
            kyo.Skills[0].Category = category;
            kyo.Skills[0].TargetScope = EffectTargetScope.AllEnemies;
            kyo.Skills[0].DamageAnimation = new DamageAttackDefinition { HitCount = 6 };
            kyo.Skills[0].Ranks[0].Effect.Target = EffectTargetScope.AllEnemies;
            kyo.HasUltimateCardSettings = true; kyo.UltimateCategory = category;
            kyo.UltimateTargetScope = EffectTargetScope.AllEnemies;
            kyo.UltimateDamageAnimation = new DamageAttackDefinition { HitCount = 6 };
            var iori = Fighter("iori-variant", 100000, 100);
            iori.FamilyId = "family.iori";
            var other = Fighter("non-iori", 100000, 100);
            var state = BattleEngine.Create("kyo95-authored-" + category + ultimate, new[] { kyo }, null,
                new[] { iori, other }, null, 99101);
            var actor = state.Player.Fighters[0];
            var targets = state.Opponent.Fighters;
            var card = new CardState { Kind = ultimate ? CardKind.Ultimate : CardKind.Skill, Category = category, EffectCategory = category, Rank = 1 };
            var before = SnapshotJson.Serialize(actor.Stats);
            var ioriHit = AttackEffectSystem.Prepare(null, state, actor, targets[0], DamageFamily.Normal, card);
            var otherHit = AttackEffectSystem.Prepare(null, state, actor, targets[1], DamageFamily.Normal, card);
            Check(ioriHit.Attacker.Attack == 1200, "Every attack against an Iori-family target must use 120% ATK.");
            Check(otherHit.Attacker.Attack == 1000, "An Iori elsewhere in the enemy team must not boost attacks against other targets.");
            Check(SnapshotJson.Serialize(actor.Stats) == before && actor.Statuses.Instances.Count == 0,
                "Preparing attacks must never grant a persistent ATK status or alter actor stats.");
            var next = PlayArchitectureCard(state, ultimate);
            var primary = next.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == actor.Id && e.DamageFamily == DamageFamily.Normal).ToList();
            Check(primary.Count == 12 && primary.All(e => e.HitCount == 6), "Both skill categories and ultimates must keep their six-hit area attack.");
            var ioriDamage = primary.Where(e => e.TargetId == targets[0].Id).Sum(e => e.Amount);
            var otherDamage = primary.Where(e => e.TargetId == targets[1].Id).Sum(e => e.Amount);
            Check(ioriDamage * 100 == otherDamage * 120, "Only the Iori recipient must receive the 20% ATK bonus across the full combo.");
            var dots = next.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == actor.Id && e.DamageFamily == DamageFamily.DamageOverTime).ToList();
            Check(dots.Count == 2 && dots.All(e => e.Amount == 840 && e.HitIndex == 6),
                "Each recipient must receive one final-hit 70% own-ATK DOT packet with the existing 20% ally DOT aura.");
            var done = next.Player.Fighters[0];
            Check(StatusSystem.GetEffectiveStats(done).Attack == 1000 && done.Statuses.Instances.Count == 0,
                "Kyo ATK must return to its normal stat value after the attack.");
            var replay = state.Clone();
            foreach (var item in next.Events.Skip(state.Events.Count)) BattlePlaybackState.Apply(replay, item);
            Check(replay.Player.Fighters[0].Health == done.Health && replay.Opponent.Fighters[0].Health == next.Opponent.Fighters[0].Health,
                "Playback must reconcile the same Kyo/Iori damage state.");
        }
        Console.WriteLine("PASS: Kyo95 authored passive (" + _assertions + " assertions).");
    }
}
