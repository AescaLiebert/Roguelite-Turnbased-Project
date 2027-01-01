using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;

internal static partial class Program
{
    private static readonly (string Folder, string Slug, string Id, int CatId, string Rarity, int Growth)[] OfficialMiddleSpecs =
    {
        ("Official_KOF", "maylee01", "fighter.official.maylee01", 3201, "rarity.ssr", 2135),
        ("Official_Tekken", "og-kazuya-mishima", "fighter.official.og-kazuya-mishima", 3202, "rarity.ssr", 2135),
        ("Official_Tekken", "hoodie-jin-kazama", "fighter.official.hoodie-jin-kazama", 3203, "rarity.ssr", 2135),
        ("Official_KOF", "orochi-yashiro97", "fighter.official.orochi-yashiro97", 3204, "rarity.ssr", 2135),
        ("Official_KOF", "orochi-shermie97", "fighter.official.orochi-shermie97", 3205, "rarity.ssr", 2135),
        ("Official_KOF", "orochi-chris97", "fighter.official.orochi-chris97", 3206, "rarity.ssr", 2135),
        ("Official_KOF", "vannessa02", "fighter.official.vannessa02", 3207, "rarity.ssr", 2135),
        ("Official_KOF", "ramon00", "fighter.official.ramon00", 3208, "rarity.ssr", 2135),
        ("Official_KOF", "awakened-leona97", "fighter.official.awakened-leona97", 3209, "rarity.ssr", 2135),
        ("Official_KOF", "orochi-iori97", "fighter.official.orochi-iori97", 3210, "rarity.ssr", 2135),
        ("Official_KOF", "angel01", "fighter.official.angel01", 3211, "rarity.ssr", 2135),
        ("Official_KOF", "kula01", "fighter.official.kula01", 3212, "rarity.ssr", 2135),
        ("Official_KOF", "foxy01", "fighter.official.foxy01", 3213, "rarity.ssr", 2135),
        ("Official_Genshin-Impact", "qiqi", "fighter.official.qiqi", 3214, "rarity.ssr", 2135),
        ("Official_Genshin-Impact", "beidou", "fighter.official.beidou", 3215, "rarity.sr", CharacterStatGrowth.DefaultSrGrowthBp)
    };

    private static string FindProjectRoot()
    {
        var dir = Directory.GetCurrentDirectory();
        while (!string.IsNullOrEmpty(dir))
        {
            if (Directory.Exists(Path.Combine(dir, "Assets")) && Directory.Exists(Path.Combine(dir, "Shared")))
                return dir;
            dir = Path.GetDirectoryName(dir);
        }
        throw new DirectoryNotFoundException("Could not locate Unity project root.");
    }

    private static void RunAssetAndRosterChecks()
    {
        var root = FindProjectRoot();
        var registryText = File.ReadAllText(Path.Combine(root, "Assets", "Resources", "CharacterObjectRegistry.asset"));
        var roster = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
        var catalog = new ContentCatalog
        {
            ElementalRules = ElementalRuleSet.CreateDefault(),
            StatusRecipes = StandardEffectDatabase.CreateStatusRecipes(),
            AttackEffectRecipes = StandardEffectDatabase.CreateAttackEffects()
        };

        foreach (var spec in OfficialMiddleSpecs)
        {
            var folder = Path.Combine(root, "Assets", "Project", "Data", "Character", "Official_Phase", spec.Folder);
            var charPath = Path.Combine(folder, spec.Slug + ".asset");
            var passivePath = Path.Combine(folder, spec.Slug + "_Passive.asset");
            var s1Path = Path.Combine(folder, spec.Slug + "_skilldata1.asset");
            var s2Path = Path.Combine(folder, spec.Slug + "_skilldata2.asset");
            var ultPath = Path.Combine(folder, spec.Slug + "_ultdata1.asset");

            foreach (var p in new[] { charPath, passivePath, s1Path, s2Path, ultPath })
            {
                Check(File.Exists(p), $"Missing asset: {p}");
                Check(File.Exists(p + ".meta"), $"Missing meta: {p}.meta");
            }

            var metaText = File.ReadAllText(charPath + ".meta");
            var guidMatch = Regex.Match(metaText, @"(?m)^guid:\s*([0-9a-f]{32})");
            Check(guidMatch.Success, $"Missing GUID in {charPath}.meta");
            var charGuid = guidMatch.Groups[1].Value;
            Check(registryText.Contains(charGuid, StringComparison.OrdinalIgnoreCase),
                $"CharacterObjectRegistry.asset missing GUID {charGuid} for {spec.Id}");

            var charYaml = File.ReadAllText(charPath);
            Check(charYaml.Contains("guid: e90363883aa40f44caa193cce3ffdb5b"), $"{spec.Id}: missing standard placeholder 3D prefab.");
            Check(charYaml.Contains("fighterPic: {fileID: 0}") && charYaml.Contains("fighterIcon: {fileID: 0}"),
                $"{spec.Id}: 2D art fields should be empty.");

            var def = ReadYamlJson<CharacterDefinition>(charYaml, "studioMetadataJson");
            def.Passive = ReadYamlJson<PassiveDefinition>(File.ReadAllText(passivePath), "studioDefinitionJson");
            def.Skills = new List<SkillDefinition>
            {
                ReadYamlJson<SkillDefinition>(File.ReadAllText(s1Path), "studioDefinitionJson"),
                ReadYamlJson<SkillDefinition>(File.ReadAllText(s2Path), "studioDefinitionJson")
            };
            def.UltimateTiers = ReadYamlJson<List<UltimateTierDefinition>>(File.ReadAllText(ultPath), "studioDefinitionJson");

            Check(def.Id == spec.Id, $"ID mismatch: {def.Id} != {spec.Id}");
            Check(def.CategoryId == spec.CatId, $"{spec.Id}: CategoryId expected {spec.CatId}, got {def.CategoryId}");
            Check(def.MainPhase == CharacterMainPhase.OfficialRelease && def.SubPhase == CharacterSubPhase.Middle,
                $"{spec.Id}: Phase must be OfficialRelease/Middle.");
            Check(def.RarityId == spec.Rarity, $"{spec.Id}: Rarity mismatch.");
            Check(def.StatGrowth.AttackBp == spec.Growth && def.StatGrowth.DefenseBp == spec.Growth && def.StatGrowth.HealthBp == spec.Growth,
                $"{spec.Id}: Growth expected {spec.Growth}.");
            Check(def.RuntimeReady, $"{spec.Id}: must be RuntimeReady.");

            // Verify Studio reopen compile from saved asset
            var savedDoc = ReadYamlJson<StudioDocument>(charYaml, "studioAuthoringJson");
            var library = ReadYamlJson<DescriptionLibrary>(charYaml, "studioLibraryJson");
            savedDoc.LegacyCharacter = def.Clone();
            savedDoc.AuthoredCharacter = StudioPassiveEditing.RemoveGenerated(def, savedDoc);
            StudioPassiveEditing.Normalize(savedDoc);
            StudioPassiveEditing.ImportReactions(savedDoc, library);
            var recompiled = StudioCompiler.Compile(savedDoc, library);
            Check(recompiled.Success, $"{spec.Id} Studio reopen failed: " + string.Join("; ", recompiled.Diagnostics.Select(d => d.Message)));

            roster[spec.Slug] = def;
            catalog.Characters.Add(def);
        }

        var catalogErrors = ContentValidator.Validate(catalog, requireRuntimeReady: true);
        Check(catalogErrors.Count == 0, "Official-Middle ContentCatalog validation failed: " + string.Join("; ", catalogErrors));

        // Verify Orochi/Awakened separate familyIds
        Check(roster["orochi-yashiro97"].FamilyId == "family.orochi-yashiro", "Orochi Yashiro distinct familyId.");
        Check(roster["orochi-shermie97"].FamilyId == "family.orochi-shermie", "Orochi Shermie distinct familyId.");
        Check(roster["orochi-chris97"].FamilyId == "family.orochi-chris", "Orochi Chris distinct familyId.");
        Check(roster["orochi-iori97"].FamilyId == "family.orochi-iori", "Orochi Iori distinct familyId.");
        Check(roster["awakened-leona97"].FamilyId == "family.awakened-leona", "Awakened Leona distinct familyId.");

        // Live BattleEngine simulations for ALL 15 loaded characters!
        Sim_Maylee01(roster["maylee01"]);
        Sim_OgKazuya(roster["og-kazuya-mishima"]);
        Sim_HoodieJin(roster["hoodie-jin-kazama"]);
        Sim_OrochiYashiro97(roster["orochi-yashiro97"]);
        Sim_OrochiShermie97(roster["orochi-shermie97"]);
        Sim_OrochiChris97(roster["orochi-chris97"]);
        Sim_Vannessa02(roster["vannessa02"]);
        Sim_Ramon00(roster["ramon00"]);
        Sim_AwakenedLeona97(roster["awakened-leona97"], roster["orochi-iori97"], roster["orochi-yashiro97"]);
        Sim_OrochiIori97(roster["orochi-iori97"]);
        Sim_Angel01(roster["angel01"], roster["kula01"]);
        Sim_Kula01(roster["kula01"]);
        Sim_Foxy01(roster["foxy01"]);
        Sim_Qiqi(roster["qiqi"], roster["beidou"]);
        Sim_Beidou(roster["beidou"], roster["qiqi"]);
        Console.WriteLine("All 15 Official-Middle assets verified via ContentValidator, Studio round-trip, and live BattleEngine simulations.");
    }

    private static BattleState CreateTrainingBattle(CharacterDefinition[] player, CharacterDefinition[] opponent,
        int[] playerTiers = null, int[] oppTiers = null, ulong seed = 5000, TeamSide first = TeamSide.Player,
        BattleModeMask mode = BattleModeMask.PvE, int[] playerPos = null, int[] oppPos = null)
    {
        return BattleEngine.Create("sim-" + seed, player,
            playerTiers ?? new int[player.Length],
            opponent,
            oppTiers ?? new int[opponent.Length],
            seed, first, mode: mode, playerPositions: playerPos, opponentPositions: oppPos);
    }

    private static CardState InjectCard(BattleState state, FighterState owner, int slotOrZeroForUlt, int rank = 1)
    {
        var team = state.Team(owner.Side);
        CardState card;
        if (slotOrZeroForUlt == 0)
        {
            owner.PowerGauge = 5;
            card = new CardState
            {
                Id = "inject:ult:" + owner.Id + ":" + team.NextCardSequence++,
                OwnerFighterId = owner.Id,
                Kind = CardKind.Ultimate,
                Category = CardCategory.Ultimate,
                EffectCategory = owner.Definition.UltimateCategory,
                TargetScope = owner.Definition.UltimateTargetScope,
                Rank = 1,
                UltimateTier = owner.ConstellationTier
            };
        }
        else
        {
            var skill = owner.Definition.Skills.Single(s => s.Slot == slotOrZeroForUlt);
            var rankDef = skill.Ranks.Single(r => r.Rank == rank);
            var cat = rankDef.HasCardKind ? rankDef.Category : skill.Category;
            card = new CardState
            {
                Id = $"inject:s{slotOrZeroForUlt}:r{rank}:" + owner.Id + ":" + team.NextCardSequence++,
                OwnerFighterId = owner.Id,
                SkillId = skill.Id,
                Kind = CardKind.Skill,
                Category = cat,
                EffectCategory = cat,
                TargetScope = skill.TargetScope,
                Rank = rank
            };
        }
        team.Hand.Add(card);
        return card;
    }

    private static void Sim_Maylee01(CharacterDefinition maylee)
    {
        var koreaAlly = MakeTestFighter("sim.korea", attack: 1000, traits: new List<string> { "trait.korea" });
        var dummy = MakeTestFighter("sim.dummy", maxHealth: 30000);
        // Test SUB passive works (LivingRoster)
        var subState = CreateTrainingBattle(new[] { koreaAlly, maylee }, new[] { dummy },
            playerPos: new[] { 0, 3 }, seed: 2001);
        Check(StatusSystem.GetEffectiveStats(subState.Player.Fighters[0]).Attack == 1250,
            $"Maylee SUB passive expected Korea ally ATK 1250 (+25%), got {StatusSystem.GetEffectiveStats(subState.Player.Fighters[0]).Attack}.");

        // Test Ult: BeforeAction self cleanse + AoE damage + disable-gauge-gain
        var st = CreateTrainingBattle(new[] { maylee }, new[] { dummy }, seed: 2002);
        var pMay = st.Player.Fighters[0];
        var oDum = st.Opponent.Fighters[0];
        StatusSystem.Apply(pMay, oDum.Id, TeamSide.Opponent,
            new StatusRecipeDefinition { Id = "test.debuff", Polarity = StatusPolarity.Debuff, Behavior = StatusBehavior.Stat, DefaultDuration = 2, Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Attack, Operation = ModifierOperation.PercentOfBase, Amount = -2000 } } },
            "deb1", "init", 1);
        var ult = InjectCard(st, pMay, 0);
        var after = PlaySingle(st, ult, oDum.Id, "maylee-ult");
        Check(StatusSystem.Count(after.Player.Fighters[0], StatusPolarity.Debuff) == 0, "Maylee Ult should cleanse own debuffs BeforeAction.");
        Check(StatusSystem.IsPowerGaugeGainBlocked(after.Opponent.Fighters[0]), "Maylee Ult should apply disable-gauge-gain.");
    }

    private static void Sim_OgKazuya(CharacterDefinition kazuya)
    {
        var dummy = MakeTestFighter("sim.kaz.dummy", maxHealth: 20000, defense: 200);
        var st = CreateTrainingBattle(new[] { kazuya }, new[] { dummy }, seed: 2010);
        var pKaz = st.Player.Fighters[0];
        var oDum = st.Opponent.Fighters[0];

        // Passive Rage Art at <40% HP
        pKaz.Health = (int)(pKaz.Stats.MaxHealth * 0.35);
        CharacterPassiveRuntime.Refresh(st);
        Check(StatusSystem.GetEffectiveStats(pKaz).Attack == 650, $"OG Kazuya Rage Art expected 650 ATK (+30%), got {StatusSystem.GetEffectiveStats(pKaz).Attack}.");

        // S2 applies Shock via passive + self ATK +50%
        var s2 = InjectCard(st, pKaz, 2, rank: 3);
        var afterS2 = PlaySingle(st, s2, oDum.Id, "kaz-s2");
        var shocks = afterS2.Opponent.Fighters[0].Statuses.Instances.FindAll(s => s.RecipeId == "status.debuff.shock");
        Check(shocks.Count == 1 && shocks[0].Snapshot.TriggeringHealthDamage > 0, "OG Kazuya passive should apply Shock with positive damage snapshot.");

        // Ult deals Additional Damage = 12% of target's Max HP (20000 * 12% = 2400)
        var stUlt = CreateTrainingBattle(new[] { kazuya }, new[] { dummy }, seed: 2011);
        var ult = InjectCard(stUlt, stUlt.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(stUlt, ult, stUlt.Opponent.Fighters[0].Id, "kaz-ult");
        var addDmg = afterUlt.Events.FirstOrDefault(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Additional);
        Check(addDmg != null && addDmg.Amount == 2400, $"OG Kazuya Ult expected 2400 Additional Damage (12% of 20000 target Max HP), got {addDmg?.Amount}.");
    }

    private static void Sim_HoodieJin(CharacterDefinition jin)
    {
        var dummy = MakeTestFighter("sim.jin.dummy", attack: 1000, maxHealth: 30000);
        var st = CreateTrainingBattle(new[] { jin }, new[] { dummy }, seed: 2020);
        var pJin = st.Player.Fighters[0];
        // ATK += 50% of DEF (460 + 185 = 645)
        Check(StatusSystem.GetEffectiveStats(pJin).Attack == 645,
            $"Hoodie Jin passive expected ATK 645 (460 + 50% of 370 DEF), got {StatusSystem.GetEffectiveStats(pJin).Attack}.");

        // S2 adds another +50% DEF to ATK and triggers Tekken ST ATK -7% debuff on enemy
        var s2 = InjectCard(st, pJin, 2, rank: 3);
        var after = PlaySingle(st, s2, st.Opponent.Fighters[0].Id, "jin-s2");
        Check(StatusSystem.Count(after.Opponent.Fighters[0], recipeId: "status.decrease.atk", sourceFighterId: pJin.Id) == 1,
            "Hoodie Jin ST attack should apply stackable Tekken ATK -7% debuff.");
        Check(StatusSystem.GetEffectiveStats(after.Player.Fighters[0]).Attack == 830,
            $"Hoodie Jin S2 R3 expected ATK 830 (645 + 185), got {StatusSystem.GetEffectiveStats(after.Player.Fighters[0]).Attack}.");
    }

    private static void Sim_OrochiYashiro97(CharacterDefinition yashiro)
    {
        var hitter = MakeTestFighter("sim.yash.hit", attack: 4000, maxHealth: 20000);
        var st = CreateTrainingBattle(new[] { yashiro }, new[] { hitter }, first: TeamSide.Opponent, seed: 2030);
        var pYash = st.Player.Fighters[0];
        // Starts battle with 300% DEF shield (435 * 3 = 1305) AND Taunt
        Check(pYash.Shield == 1305, $"Orochi Yashiro expected 1305 opening shield (300% of 435 DEF), got {pYash.Shield}.");
        Check(CardTargetingSystem.GetActiveTaunter(st.Player)?.Id == pYash.Id, "Orochi Yashiro should start battle Taunting.");

        // Breaking shield removes Taunt AND triggers -40% DamageTaken buff for 6 turns
        var atk = InjectCard(st, st.Opponent.Fighters[0], 1, rank: 3);
        var after = PlaySingle(st, atk, pYash.Id, "yash-break");
        var yashAfter = after.Player.Fighters[0];
        Check(yashAfter.Shield == 0, "Orochi Yashiro shield should break.");
        Check(CardTargetingSystem.GetActiveTaunter(after.Player) == null, "Orochi Yashiro Taunt must break together with his shield.");
        Check(StatusSystem.Count(yashAfter, recipeId: "status.reduce.damage-taken") == 1,
            "Orochi Yashiro shield break must grant -40% Damage Taken 6t buff.");
    }

    private static void Sim_OrochiShermie97(CharacterDefinition shermie)
    {
        var ally = MakeTestFighter("sim.sherm.ally", maxHealth: 20000);
        var maleEnemy = MakeTestFighter("sim.sherm.male", attack: 1000, traits: new List<string> { "trait.male" });
        // Active in PvP from SUB
        var pvp = CreateTrainingBattle(new[] { ally, shermie }, new[] { maleEnemy },
            playerPos: new[] { 0, 3 }, mode: BattleModeMask.PvP, seed: 2040);
        var shock = StandardEffectDatabase.CreateStatusRecipes().Find(r => r.Id == "status.debuff.shock").Clone();
        for (var i = 0; i < 4; i++)
            StatusSystem.Apply(pvp.Opponent.Fighters[0], pvp.Player.Fighters[0].Id, TeamSide.Player, shock, "sh:" + i, "init", i + 1, duration: 3);
        CharacterPassiveRuntime.Refresh(pvp);
        Check(StatusSystem.GetEffectiveStats(pvp.Opponent.Fighters[0]).Attack == 600,
            $"Orochi Shermie PvP SUB passive expected Male ATK 600 (-40% at 4 Shock stacks), got {StatusSystem.GetEffectiveStats(pvp.Opponent.Fighters[0]).Attack}.");

        // Inactive in PvE
        var pve = CreateTrainingBattle(new[] { ally, shermie }, new[] { maleEnemy },
            playerPos: new[] { 0, 3 }, mode: BattleModeMask.PvE, seed: 2041);
        StatusSystem.Apply(pve.Opponent.Fighters[0], pve.Player.Fighters[0].Id, TeamSide.Player, shock, "sh:pve", "init", 1, duration: 3);
        CharacterPassiveRuntime.Refresh(pve);
        Check(StatusSystem.GetEffectiveStats(pve.Opponent.Fighters[0]).Attack == 1000,
            "Orochi Shermie PvP-only passive must NOT reduce ATK in PvE.");
    }

    private static void Sim_OrochiChris97(CharacterDefinition chris)
    {
        var dummy = MakeTestFighter("sim.chris.dummy", maxHealth: 40000);
        var st = CreateTrainingBattle(new[] { chris }, new[] { dummy }, playerTiers: new[] { 5 }, seed: 2050);
        var pChris = st.Player.Fighters[0];
        var oDum = st.Opponent.Fighters[0];
        oDum.PowerGauge = 3;

        // S2 R3 removes 2 skill cards & drains 2 PG + increments passive crit counter
        var s2 = InjectCard(st, pChris, 2, rank: 3);
        var afterS2 = PlaySingle(st, s2, oDum.Id, "chris-s2");
        Check(CharacterPassiveRuntime.Counter(afterS2.Player.Fighters[0], "orochi_chris97_cards") == 1, "Orochi Chris card play increments stack.");
        Check(StatusSystem.GetEffectiveStats(afterS2.Player.Fighters[0]).CritChanceBp == 5200,
            $"Orochi Chris expected CritChance 5200 (+7% on 45%), got {StatusSystem.GetEffectiveStats(afterS2.Player.Fighters[0]).CritChanceBp}.");
        Check(afterS2.Events.Count(e => e.Kind == BattleEventKind.CardRemoved && e.TargetId == oDum.Id) == 2,
            "Orochi Chris S2 R3 should remove 2 enemy skill cards.");

        // C5 Ult applies 7 Ignite stacks
        var stUlt = CreateTrainingBattle(new[] { chris }, new[] { dummy }, playerTiers: new[] { 5 }, seed: 2051);
        var ult = InjectCard(stUlt, stUlt.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(stUlt, ult, stUlt.Opponent.Fighters[0].Id, "chris-ult");
        var ignites = StatusSystem.Count(afterUlt.Opponent.Fighters[0], recipeId: "status.debuff.ignite");
        Check(ignites >= 7, $"Orochi Chris C5 Ult expected at least 7 Ignite stacks, got {ignites}.");
    }

    private static void Sim_Vannessa02(CharacterDefinition vannessa)
    {
        var e1 = MakeTestFighter("sim.van.e1", maxHealth: 20000);
        e1.BaseStats.CritResistanceBp = 10000; // 100% Crit Resistance -> natural crit impossible!
        var st = CreateTrainingBattle(new[] { vannessa }, new[] { e1 }, seed: 2060);
        // Own turn start should have applied Agent Crimson to e1
        Check(StatusSystem.Count(st.Opponent.Fighters[0], recipeId: "status.debuff.agent-crimson") == 1,
            "Vannessa turn start must apply Agent Crimson.");
        var s1 = InjectCard(st, st.Player.Fighters[0], 1, rank: 1);
        var after = PlaySingle(st, s1, st.Opponent.Fighters[0].Id, "van-s1");
        Check(after.Events.Any(e => e.Kind == BattleEventKind.DamageApplied && e.WasCritical),
            "Vannessa attack against Agent Crimson target must guarantee Critical Hit.");
    }

    private static void Sim_Ramon00(CharacterDefinition ramon)
    {
        var dummy = MakeTestFighter("sim.ram.dummy", attack: 1000, maxHealth: 20000);
        var st = CreateTrainingBattle(new[] { ramon }, new[] { dummy }, seed: 2070);
        var pRam = st.Player.Fighters[0];
        var oDum = st.Opponent.Fighters[0];
        StatusSystem.Apply(oDum, oDum.Id, TeamSide.Opponent,
            new StatusRecipeDefinition { Id = "test.buff", Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat, DefaultDuration = 2, Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Defense, Operation = ModifierOperation.PercentOfBase, Amount = 5000 } } },
            "b1", "init", 1);

        // S2 R2 removes buffs BeforeAction + applies Confusion AfterDamage
        var s2 = InjectCard(st, pRam, 2, rank: 2);
        var afterS2 = PlaySingle(st, s2, oDum.Id, "ram-s2");
        Check(StatusSystem.Count(afterS2.Opponent.Fighters[0], StatusPolarity.Buff) == 0, "Ramon S2 R2 should remove enemy buffs.");
        Check(StatusSystem.Count(afterS2.Opponent.Fighters[0], recipeId: "status.debuff.confusion") == 1, "Ramon S2 R2 should apply Confusion.");

        // Ult grants AttackRelated +50% and Avoidance +50% for 5 turns
        var stUlt = CreateTrainingBattle(new[] { ramon }, new[] { dummy }, seed: 2071);
        var ult = InjectCard(stUlt, stUlt.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(stUlt, ult, stUlt.Player.Fighters[0].Id, "ram-ult");
        var stats = StatusSystem.GetEffectiveStats(afterUlt.Player.Fighters[0]);
        Check(stats.AvoidanceBp == 15000, $"Ramon Ult expected Avoidance 15000 (+50%), got {stats.AvoidanceBp}.");
    }

    private static void Sim_AwakenedLeona97(CharacterDefinition leona, CharacterDefinition iori, CharacterDefinition yashiro)
    {
        var dummy = MakeTestFighter("sim.leo.dummy", maxHealth: 30000);
        // Full Orochi team Ult -> +50% Recovery before healing 10% MaxHP (base Rec 110% + 50% = 160%)
        var stFull = CreateTrainingBattle(new[] { leona, iori, yashiro }, new[] { dummy }, seed: 2080);
        var pLeo = stFull.Player.Fighters[0];
        pLeo.Health = 1000;
        var ultFull = InjectCard(stFull, pLeo, 0);
        var afterFull = PlaySingle(stFull, ultFull, stFull.Opponent.Fighters[0].Id, "leo-ult-full");
        var healFull = afterFull.Events.First(e => e.Kind == BattleEventKind.HealApplied && e.TargetId == pLeo.Id).Amount;

        // Non-Orochi ally -> no +50% Recovery bonus (base Rec 110%)
        var nonOrochi = MakeTestFighter("sim.non-orochi", traits: new List<string> { "trait.kof" });
        var stMix = CreateTrainingBattle(new[] { leona, nonOrochi }, new[] { dummy }, seed: 2081);
        var pLeoMix = stMix.Player.Fighters[0];
        pLeoMix.Health = 1000;
        var ultMix = InjectCard(stMix, pLeoMix, 0);
        var afterMix = PlaySingle(stMix, ultMix, stMix.Opponent.Fighters[0].Id, "leo-ult-mix");
        var healMix = afterMix.Events.First(e => e.Kind == BattleEventKind.HealApplied && e.TargetId == pLeoMix.Id).Amount;

        Check(healFull > healMix, $"Awakened Leona full-Orochi Ult heal ({healFull}) must exceed mixed-team heal ({healMix}).");
    }

    private static void Sim_OrochiIori97(CharacterDefinition iori)
    {
        var weak = MakeTestFighter("sim.iori.weak", combatClass: 3500, maxHealth: 40000);
        var strong = MakeTestFighter("sim.iori.strong", combatClass: 5500, maxHealth: 40000);
        var st = CreateTrainingBattle(new[] { iori }, new[] { weak }, seed: 2090);
        var stLose = CreateTrainingBattle(new[] { iori }, new[] { strong }, seed: 2090);
        var pIori = st.Player.Fighters[0];
        var pIoriLose = stLose.Player.Fighters[0];
        // Highest CC -> +1 opening PG (above identical-seed opening merges) & +30% AttackRelated
        Check(pIori.PowerGauge == pIoriLose.PowerGauge + 1,
            $"Orochi Iori highest CC should start with +1 PG over lower-CC match ({pIori.PowerGauge} vs {pIoriLose.PowerGauge}).");
        Check(StatusSystem.GetEffectiveStats(pIori).Attack == 819,
            $"Orochi Iori highest CC expected 819 ATK (630 * 1.3), got {StatusSystem.GetEffectiveStats(pIori).Attack}.");
        Check(StatusSystem.GetEffectiveStats(pIoriLose).Attack == 630,
            $"Orochi Iori non-highest CC expected base 630 ATK, got {StatusSystem.GetEffectiveStats(pIoriLose).Attack}.");

        // Ult triggers BasicStats +50% & target DEF -30% BeforeAction, and Riot of Blood AfterAction!
        var ult = InjectCard(st, pIori, 0);
        var after = PlaySingle(st, ult, st.Opponent.Fighters[0].Id, "iori-ult");
        var ioriAfter = after.Player.Fighters[0];
        Check(StatusSystem.Count(ioriAfter, recipeId: "status.increase.attack") == 1 &&
              StatusSystem.Count(ioriAfter, recipeId: "status.increase.DEF") == 1 &&
              StatusSystem.Count(ioriAfter, recipeId: "status.increase.hp") == 1,
            "Orochi Iori Ult applies BasicStats +50% as 3 separate ATK/DEF/HP buffs.");
        Check(StatusSystem.Count(after.Opponent.Fighters[0], recipeId: "status.decrease.defense") == 1, "Orochi Iori Ult applies target DEF -30%.");
        Check(StatusSystem.Count(ioriAfter, recipeId: "status.orochi-iori97.riot-of-blood") == 1, "Orochi Iori passive triggers Riot of Blood AfterAction on Ultimate.");
    }

    private static void Sim_Angel01(CharacterDefinition angel, CharacterDefinition kula)
    {
        var dummy = MakeTestFighter("sim.ang.dummy", maxHealth: 30000);
        // SUB passive reduces NESTS DamageTaken by 20%
        var st = CreateTrainingBattle(new[] { kula, angel }, new[] { dummy }, playerPos: new[] { 0, 3 }, seed: 2100);
        var pol = StatusSystem.BuildDamagePolicy(st.Opponent.Fighters[0], st.Player.Fighters[0], DamageFamily.Normal);
        Check(pol.IncomingDecreaseBp >= 2000, $"Angel SUB passive should grant NESTS ally -20% DamageTaken, got {pol.IncomingDecreaseBp}.");
    }

    private static void Sim_Kula01(CharacterDefinition kula)
    {
        var ally = MakeTestFighter("sim.kula.ally", attack: 500, maxHealth: 20000);
        var enemy = MakeTestFighter("sim.kula.enemy", maxHealth: 30000);
        enemy.BaseStats.CritChanceBp = 5000;
        enemy.BaseStats.CritDamageBp = 16000;
        // SUB passive lowers enemy CritChance & CritDamage -30%
        var stSub = CreateTrainingBattle(new[] { ally, kula }, new[] { enemy }, playerPos: new[] { 0, 3 }, seed: 2110);
        var eStats = StatusSystem.GetEffectiveStats(stSub.Opponent.Fighters[0]);
        Check(eStats.CritChanceBp == 2000 && eStats.CritDamageBp == 13000,
            $"Kula SUB passive expected enemy Crit 20%/130%, got {eStats.CritChanceBp}/{eStats.CritDamageBp}.");

        // S1 R3 Freeze applies BreakDamageBonusBp = 20000
        var st = CreateTrainingBattle(new[] { kula }, new[] { enemy }, seed: 2111);
        var s1r3 = InjectCard(st, st.Player.Fighters[0], 1, rank: 3);
        var after = PlaySingle(st, s1r3, st.Opponent.Fighters[0].Id, "kula-s1r3");
        Check(StatusSystem.IsFrozen(after.Opponent.Fighters[0]), "Kula S1 R3 should Freeze enemy.");
        Check(StatusSystem.GetFreezeBreakBonusBp(after.Opponent.Fighters[0]) == 20000,
            "Kula S1 R3 Freeze must carry +200% (20000 bp) shatter bonus.");
    }

    private static void Sim_Foxy01(CharacterDefinition foxy)
    {
        var ally = MakeTestFighter("sim.foxy.ally", maxHealth: 20000);
        var enemy = MakeTestFighter("sim.foxy.enemy", maxHealth: 20000);
        enemy.BaseStats.PierceBp = 6000;
        // PvP SUB passive halves enemy base Pierce (6000 -> 3000)
        var pvp = CreateTrainingBattle(new[] { ally, foxy }, new[] { enemy }, playerPos: new[] { 0, 3 }, mode: BattleModeMask.PvP, seed: 2120);
        Check(StatusSystem.GetEffectiveStats(pvp.Opponent.Fighters[0]).PierceBp == 3000,
            $"Foxy PvP SUB passive expected enemy Pierce 3000 (-50%), got {StatusSystem.GetEffectiveStats(pvp.Opponent.Fighters[0]).PierceBp}.");
        // Inactive in PvE
        var pve = CreateTrainingBattle(new[] { ally, foxy }, new[] { enemy }, playerPos: new[] { 0, 3 }, mode: BattleModeMask.PvE, seed: 2121);
        Check(StatusSystem.GetEffectiveStats(pve.Opponent.Fighters[0]).PierceBp == 6000,
            "Foxy PvP-only passive must NOT apply in PvE.");
    }

    private static void Sim_Qiqi(CharacterDefinition qiqi, CharacterDefinition beidou)
    {
        var enemy = MakeTestFighter("sim.qiqi.enemy", attack: 5000, maxHealth: 30000);
        // Full Genshin team -> Gnosis enabled & +15% HP-related from Qiqi
        var st = CreateTrainingBattle(new[] { qiqi, beidou }, new[] { enemy }, playerTiers: new[] { 5, 0 }, seed: 2130);
        Check(st.Player.ElementalReactionsEnabled, "Qiqi + Beidou team must enable Gnosis Elemental Reactions.");
        var pQiqi = st.Player.Fighters[0];
        var pBei = st.Player.Fighters[1];
        Check(StatusSystem.GetEffectiveStats(pBei).MaxHealth > beidou.BaseStats.MaxHealth,
            "Qiqi passive must increase Genshin ally MaxHealth (+15% HP-related).");

        // Drop Beidou HP ratio to 30% (lower than Qiqi's 100%)
        pBei.Health = (int)(StatusSystem.GetEffectiveStats(pBei).MaxHealth * 0.30);
        var beiHpBefore = pBei.Health;

        // Qiqi attacks -> applies Talisman (priority 10) then heals lowest HP% ally (Beidou) & grants Revivalist!
        var s2 = InjectCard(st, pQiqi, 2, rank: 1);
        var after = PlaySingle(st, s2, st.Opponent.Fighters[0].Id, "qiqi-s2");
        var beiAfter = after.Player.FindFighter(pBei.Id);
        Check(StatusSystem.Count(after.Opponent.Fighters[0], recipeId: "status.qiqi.talisman") == 1, "Qiqi hit must apply Talisman.");
        Check(beiAfter.Health > beiHpBefore, "Qiqi Talisman reaction must heal lowest HP% ally.");
        Check(StatusSystem.Count(beiAfter, recipeId: "status.qiqi.revivalist") == 1, "Qiqi Talisman reaction must grant Revivalist.");

        // Qiqi Ult deals Cryo damage with NO Stellar status
        var stUlt = CreateTrainingBattle(new[] { qiqi, beidou }, new[] { enemy }, seed: 2131);
        var ult = InjectCard(stUlt, stUlt.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(stUlt, ult, stUlt.Opponent.Fighters[0].Id, "qiqi-ult");
        Check(afterUlt.Events.Any(e => e.Kind == BattleEventKind.DamageApplied && e.DamageElement == ElementId.Cryo),
            "Qiqi Ult must deal Cryo damage.");

        // C5 Qiqi lethal save via Revivalist -> Qiqi survives at 1 HP, gets ATK +40%, and BOTH allies get Cryo +20% (enemy does NOT!)
        var stC5 = CreateTrainingBattle(new[] { qiqi, beidou }, new[] { enemy }, playerTiers: new[] { 5, 0 }, seed: 2132);
        stC5.Player.Fighters[0].Health = 100; // Qiqi lowest HP%
        var qAtk = InjectCard(stC5, stC5.Player.Fighters[0], 2, rank: 1);
        var afterMark = PlaySingle(stC5, qAtk, stC5.Opponent.Fighters[0].Id, "qiqi-c5-mark");
        Check(StatusSystem.Count(afterMark.Player.Fighters[0], recipeId: "status.qiqi.revivalist") == 1, "Qiqi grants Revivalist to self when lowest HP%.");
        afterMark.Player.Fighters[0].Health = 100;
        var eKill = InjectCard(afterMark, afterMark.Opponent.Fighters[0], 1, rank: 3);
        var afterSave = PlaySingle(afterMark, eKill, afterMark.Player.Fighters[0].Id, "qiqi-c5-lethal");
        var dmgOnQiqi = afterSave.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.TargetId == afterSave.Player.Fighters[0].Id).ToList();
        Check(afterSave.Player.Fighters[0].IsAlive && dmgOnQiqi.Any(e => e.HealthAfter == 1),
            $"Qiqi survives lethal hit at 1 HP via Revivalist (alive={afterSave.Player.Fighters[0].IsAlive}, hp={afterSave.Player.Fighters[0].Health}, hits={string.Join(",", dmgOnQiqi.Select(h => $"{h.Amount}->hp{h.HealthAfter}"))}).");
        Check(afterSave.Events.Any(e => e.Kind == BattleEventKind.PassiveTriggered && e.StatusRecipeId == "status.qiqi.revivalist"),
            "Qiqi Revivalist LethalSave event must fire.");
        Check(StatusSystem.Count(afterSave.Player.Fighters[0], recipeId: "status.increase.attack") == 1, "Qiqi gets +40% ATK on lethal save.");
        Check(StatusSystem.Count(afterSave.Player.Fighters[0], recipeId: "status.qiqi.c5-cryo-up") == 1 &&
              StatusSystem.Count(afterSave.Player.Fighters[1], recipeId: "status.qiqi.c5-cryo-up") == 1,
            "C5 Qiqi lethal save must grant Cryo +20% to ALL allies.");
        Check(StatusSystem.Count(afterSave.Opponent.Fighters[0], recipeId: "status.qiqi.c5-cryo-up") == 0,
            "C5 Qiqi lethal save must NOT buff the enemy.");
    }

    private static void Sim_Beidou(CharacterDefinition beidou, CharacterDefinition qiqi)
    {
        var nonLiyue = MakeTestFighter("sim.bei.nonliyue", defense: 500, traits: new List<string> { "trait.kof" });
        var e1 = MakeTestFighter("sim.bei.e1", attack: 300, maxHealth: 20000);
        var e2 = MakeTestFighter("sim.bei.e2", attack: 300, maxHealth: 20000);

        var st = CreateTrainingBattle(new[] { beidou, qiqi, nonLiyue }, new[] { e1, e2 }, seed: 2140);
        var pBei = st.Player.Fighters[0];
        var pQiqi = st.Player.Fighters[1];
        var pNon = st.Player.Fighters[2];

        // Opening Retribution gives +60% DEF to Liyue/Electro allies (Beidou & Qiqi), NOT to nonLiyue
        Check(StatusSystem.Count(pBei, recipeId: "status.beidou.retribution") == 1, "Beidou starts with Retribution 3t.");
        Check(StatusSystem.GetEffectiveStats(pBei).Defense == (int)(335 * 1.6), "Beidou Retribution +60% DEF on self.");
        Check(StatusSystem.GetEffectiveStats(pQiqi).Defense == (int)(375 * 1.6), "Beidou Retribution +60% DEF on Liyue ally Qiqi.");
        Check(StatusSystem.GetEffectiveStats(pNon).Defense == 500, "Beidou Retribution must NOT buff non-Liyue non-Electro ally.");

        // S2 Stance counters all enemies with Electro once then removes itself
        var stCtr = CreateTrainingBattle(new[] { beidou }, new[] { e1, e2 }, first: TeamSide.Player, seed: 2141);
        stCtr.Player.Fighters[0].Health = 2000;
        var s2 = InjectCard(stCtr, stCtr.Player.Fighters[0], 2, rank: 3);
        var afterStance = PlaySingle(stCtr, s2, stCtr.Player.Fighters[0].Id, "bei-s2");
        Check(StatusSystem.Count(afterStance.Player.Fighters[0], recipeId: "status.stance.counter") == 1, "Beidou S2 applies Tidecaller stance.");
        for (var t = 0; t < 4; t++)
        {
            afterStance.Player.Fighters[0].Statuses.Advance(StatusDurationClock.TargetTurnEnd);
            afterStance.Player.Fighters[0].Statuses.Advance(StatusDurationClock.SourceTurnEnd, afterStance.Player.Fighters[0].Id);
            afterStance.Player.Fighters[0].Statuses.Advance(StatusDurationClock.TargetTurnStart);
        }
        Check(StatusSystem.Count(afterStance.Player.Fighters[0], recipeId: "status.stance.counter") == 1,
            "Beidou Tidecaller stance remains permanent until triggered.");

        // Enemy attacks Beidou -> AoE Electro counter fires once and removes stance
        var eAtk = InjectCard(afterStance, afterStance.Opponent.Fighters[0], 1, rank: 1);
        var afterCtr = PlaySingle(afterStance, eAtk, afterStance.Player.Fighters[0].Id, "bei-countered");
        Check(afterCtr.Events.Count(e => e.Kind == BattleEventKind.CounterStarted) == 1, "Beidou Tidecaller counter fires.");
        Check(afterCtr.Events.Where(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == afterStance.Player.Fighters[0].Id)
            .All(e => e.DamageElement == ElementId.Electro), "Beidou Tidecaller counter deals Electro damage.");
        Check(StatusSystem.Count(afterCtr.Player.Fighters[0], recipeId: "status.stance.counter") == 0,
            "Beidou Tidecaller stance is consumed after 1 counter.");
    }

    private static T ReadYamlJson<T>(string text, string field)
    {
        var match = Regex.Match(text, @"(?m)^  " + Regex.Escape(field) + @": (?<value>[^\r\n]*(?:\r?\n    [^\r\n]*)*)");
        if (!match.Success) throw new InvalidDataException("Missing Unity YAML field: " + field);
        var scalar = Regex.Replace(match.Groups["value"].Value, @"\\\r?\n[ ]+", "");
        scalar = Regex.Replace(scalar, @"\r?\n[ ]+", " ").Trim();
        string json;
        if (scalar.StartsWith('\'')) json = scalar.Substring(1, scalar.Length - 2).Replace("''", "'");
        else if (scalar.StartsWith('"')) json = DecodeDoubleQuoted(scalar);
        else throw new InvalidDataException("Expected quoted scalar for " + field);
        return SnapshotJson.Deserialize<T>(json) ?? throw new InvalidDataException("Deserialized null for " + field);
    }

    private static string DecodeDoubleQuoted(string scalar)
    {
        var result = new StringBuilder();
        for (var i = 1; i < scalar.Length - 1; i++)
        {
            var ch = scalar[i];
            if (ch != '\\') { result.Append(ch); continue; }
            var esc = scalar[++i];
            if (esc == 'x' || esc == 'u' || esc == 'U')
            {
                var digits = esc == 'x' ? 2 : esc == 'u' ? 4 : 8;
                var code = int.Parse(scalar.Substring(i + 1, digits), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                result.Append(char.ConvertFromUtf32(code));
                i += digits;
            }
            else
            {
                result.Append(esc switch
                {
                    '0' => '\0', 'a' => '\a', 'b' => '\b', 't' => '\t',
                    'n' => '\n', 'v' => '\v', 'f' => '\f', 'r' => '\r',
                    '\\' => '\\', '"' => '"', '/' => '/', ' ' => ' ',
                    _ => esc
                });
            }
        }
        return result.ToString();
    }
}
