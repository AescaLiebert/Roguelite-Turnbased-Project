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
    private static readonly (string Folder, string Slug, string Id, int CatId, string Rarity, int Growth)[] OfficialLateSpecs =
    {
        ("Official_Soul-Calibur", "sciii-ivy", "fighter.official.sciii-ivy", 3301, "rarity.ssr", 2135),
        ("Official_Soul-Calibur", "sciii-tira", "fighter.official.sciii-tira", 3302, "rarity.ssr", 2135),
        ("Official_KOF", "coat-krizalid99", "fighter.official.coat-krizalid99", 3303, "rarity.ssr", 2135),
        ("Official_KOF", "goenitz96", "fighter.official.goenitz96", 3304, "rarity.ssr", 2135),
        ("Official_KOF", "kasumi-todoh2000", "fighter.official.kasumi-todoh2000", 3305, "rarity.ssr", 2135),
        ("Official_KOF", "orochi97", "fighter.official.orochi97", 3306, "rarity.fes", 2135),
        ("Official_KOF", "rugal-berserk94", "fighter.official.rugal-berserk94", 3307, "rarity.ssr", 2135),
        ("Official_Genshin-Impact", "keqing", "fighter.official.keqing", 3308, "rarity.ssr", 2135),
        ("Official_Genshin-Impact", "mona", "fighter.official.mona", 3309, "rarity.ssr", 2135),
        ("Official_OPM", "iarian", "fighter.official.iarian", 3310, "rarity.ssr", 2135),
        ("Official_OPM", "lightning-max", "fighter.official.lightning-max", 3311, "rarity.sr", CharacterStatGrowth.DefaultSrGrowthBp),
        ("Official_OPM", "lily", "fighter.official.lily", 3312, "rarity.sr", CharacterStatGrowth.DefaultSrGrowthBp),
        ("Official_OPM", "mizuki", "fighter.official.mizuki", 3313, "rarity.sr", CharacterStatGrowth.DefaultSrGrowthBp),
        ("Official_OPM", "okamaitachi", "fighter.official.okamaitachi", 3314, "rarity.sr", CharacterStatGrowth.DefaultSrGrowthBp),
        ("Official_OPM", "sneck", "fighter.official.sneck", 3315, "rarity.sr", CharacterStatGrowth.DefaultSrGrowthBp),
        ("Official_OPM", "stinger", "fighter.official.stinger", 3316, "rarity.sr", CharacterStatGrowth.DefaultSrGrowthBp),
        ("Official_OPM", "fukegao", "fighter.official.fukegao", 3317, "rarity.r", CharacterStatGrowth.DefaultRGrowthBp),
        ("Official_OPM", "maiko-plasma", "fighter.official.maiko-plasma", 3318, "rarity.r", CharacterStatGrowth.DefaultRGrowthBp),
        ("Official_OPM", "mumen-rider", "fighter.official.mumen-rider", 3319, "rarity.r", CharacterStatGrowth.DefaultRGrowthBp),
        ("Official_OPM", "sky-king", "fighter.official.sky-king", 3320, "rarity.r", CharacterStatGrowth.DefaultRGrowthBp)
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

    private static void RunAssetAndRosterChecks()
    {
        var root = FindProjectRoot();
        var officialRoot = Path.Combine(root, "Assets", "Project", "Data", "Character", "Official_Phase");
        Check(File.Exists(Path.Combine(officialRoot, "Official_OPM.meta")), "Missing Official_OPM.meta");
        Check(File.Exists(Path.Combine(officialRoot, "Official_Soul-Calibur.meta")), "Missing Official_Soul-Calibur.meta");

        var registryText = File.ReadAllText(Path.Combine(root, "Assets", "Resources", "CharacterObjectRegistry.asset"));
        var roster = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
        var catalog = new ContentCatalog
        {
            ElementalRules = ElementalRuleSet.CreateDefault(),
            StatusRecipes = StandardEffectDatabase.CreateStatusRecipes(),
            AttackEffectRecipes = StandardEffectDatabase.CreateAttackEffects()
        };

        foreach (var spec in OfficialLateSpecs)
        {
            var folder = Path.Combine(officialRoot, spec.Folder);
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
            if (spec.Rarity == "rarity.fes")
                Check(charYaml.Contains("FighterRarity: 3"), $"{spec.Id}: FES rarity enum must be 3.");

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
            Check(def.MainPhase == CharacterMainPhase.OfficialRelease && def.SubPhase == CharacterSubPhase.Late,
                $"{spec.Id}: Phase must be OfficialRelease/Late.");
            Check(def.RarityId == spec.Rarity, $"{spec.Id}: Rarity mismatch.");
            Check(def.StatGrowth.AttackBp == spec.Growth && def.StatGrowth.DefenseBp == spec.Growth && def.StatGrowth.HealthBp == spec.Growth,
                $"{spec.Id}: Growth expected {spec.Growth}.");
            Check(def.RuntimeReady, $"{spec.Id}: must be RuntimeReady.");

            // Verify Studio reopen round-trip compile from saved YAML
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
        Check(catalogErrors.Count == 0, "Official-Late ContentCatalog validation failed: " + string.Join("; ", catalogErrors));

        // Live BattleEngine simulations for ALL 20 loaded Official-Late characters!
        Sim_Sc3Ivy(roster["sciii-ivy"], roster["sciii-tira"]);
        Sim_Sc3Tira(roster["sciii-tira"]);
        Sim_CoatKrizalid99(roster["coat-krizalid99"]);
        Sim_Goenitz96(roster["goenitz96"]);
        Sim_KasumiTodoh2000(roster["kasumi-todoh2000"]);
        Sim_Orochi97(roster["orochi97"]);
        Sim_RugalBerserk94(roster["rugal-berserk94"]);
        Sim_Keqing(roster["keqing"]);
        Sim_Mona(roster["mona"]);
        Sim_Iarian(roster["iarian"]);
        Sim_LightningMax(roster["lightning-max"]);
        Sim_Lily(roster["lily"], roster["mizuki"]);
        Sim_Mizuki(roster["mizuki"], roster["iarian"]);
        Sim_Okamaitachi(roster["okamaitachi"]);
        Sim_Sneck(roster["sneck"]);
        Sim_Stinger(roster["stinger"]);
        Sim_Fukegao(roster["fukegao"]);
        Sim_MaikoPlasma(roster["maiko-plasma"]);
        Sim_MumenRider(roster["mumen-rider"], roster["iarian"]);
        Sim_SkyKing(roster["sky-king"], roster["fukegao"]);

        Console.WriteLine("All 20 Official-Late assets verified via ContentValidator, Studio round-trip, and live BattleEngine simulations.");
    }

    private static BattleState CreateTrainingBattle(CharacterDefinition[] player, CharacterDefinition[] opponent,
        int[] playerTiers = null, int[] oppTiers = null, ulong seed = 6000, TeamSide first = TeamSide.Player,
        BattleModeMask mode = BattleModeMask.PvE, int[] playerPos = null, int[] oppPos = null)
    {
        return BattleEngine.Create("late-" + seed, player,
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
            owner.PowerGauge = Math.Max(owner.PowerGauge, PowerGaugeRules.GetUltimateCost(owner));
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

    // 3301: [SCIII] Ivy
    private static void Sim_Sc3Ivy(CharacterDefinition ivy, CharacterDefinition tira)
    {
        var lowCcEnemy = MakeTestFighter("sim.ivy.e1", combatClass: 1000, maxHealth: 20000);
        var highCcEnemy = MakeTestFighter("sim.ivy.e2", combatClass: 99000, maxHealth: 20000);
        var pve = CreateTrainingBattle(new[] { tira, ivy }, new[] { lowCcEnemy }, playerPos: new[] { 0, 3 }, mode: BattleModeMask.PvE, seed: 6001);
        Check(StatusSystem.GetEffectiveStats(pve.Player.Fighters[0]).Attack > tira.BaseStats.Attack,
            "Ivy PvE SUB passive must boost Soul Calibur ally Basic Stats.");

        var pvpHigh = CreateTrainingBattle(new[] { tira, ivy }, new[] { lowCcEnemy }, playerPos: new[] { 0, 3 }, mode: BattleModeMask.PvP, seed: 6002);
        Check(StatusSystem.GetEffectiveStats(pvpHigh.Player.Fighters[0]).PierceBp == tira.BaseStats.PierceBp + 4000,
            "Ivy PvP Higher-CC must grant +40% Pierce to Soul Calibur ally.");

        var pvpLow = CreateTrainingBattle(new[] { tira, ivy }, new[] { highCcEnemy }, playerPos: new[] { 0, 3 }, mode: BattleModeMask.PvP, seed: 6003);
        Check(StatusSystem.GetEffectiveStats(pvpLow.Player.Fighters[0]).CritDefenseBp == tira.BaseStats.CritDefenseBp + 3000,
            "Ivy PvP Lower-CC must grant +30% Crit Defense to Soul Calibur ally.");

        var st = CreateTrainingBattle(new[] { ivy }, new[] { MakeTestFighter("sim.ivy.ex", attack: 1000, defense: 400, maxHealth: 30000) }, seed: 6004);
        var ult = InjectCard(st, st.Player.Fighters[0], 0);
        var after = PlaySingle(st, ult, st.Opponent.Fighters[0].Id, "ivy-ult");
        Check(after.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.extort"), "Ivy Ult must apply Extort buff.");
        Check(after.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.extort"), "Ivy Ult must apply Extort debuff.");
    }

    // 3302: [SCIII] Tira
    private static void Sim_Sc3Tira(CharacterDefinition tira)
    {
        var dummy = MakeTestFighter("sim.tira.e", maxHealth: 30000, defense: 0, critChanceBp: 5000, critDamageBp: 18000);
        var st = CreateTrainingBattle(new[] { tira }, new[] { dummy }, seed: 6010);
        var pTira = st.Player.Fighters[0];
        StatusSystem.Apply(pTira, pTira.Id, TeamSide.Player, new StatusRecipeDefinition
        {
            Id = "test.crit100", Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat, DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.CritChance, Operation = ModifierOperation.PercentagePoints, Amount = 10000 } }
        }, "c100", "init", 1);
        var s2 = InjectCard(st, pTira, 2, 1);
        var after = PlaySingle(st, s2, st.Opponent.Fighters[0].Id, "tira-s2");
        var bleed = after.Opponent.Fighters[0].Statuses.Instances.FirstOrDefault(s => s.RecipeId == "status.tira.bleed-20");
        Check(bleed != null && bleed.Recipe.PeriodicDamage.CoefficientBp == 2000,
            "Tira crit must apply custom 20% Bleed (2000 bp).");
        var enemyStats = StatusSystem.GetEffectiveStats(after.Opponent.Fighters[0]);
        Check(enemyStats.CritChanceBp == 2000, $"Tira passive must reduce Bleeding enemy CritChance by 30% (5000 -> 2000), got {enemyStats.CritChanceBp}.");
    }

    // 3303: Coat Krizalid 99'
    private static void Sim_CoatKrizalid99(CharacterDefinition kriz)
    {
        var dummy = MakeTestFighter("sim.kriz.e", attack: 500, maxHealth: 20000, defense: 0);
        var st = CreateTrainingBattle(new[] { kriz }, new[] { dummy }, seed: 6020);
        var pKriz = st.Player.Fighters[0];
        // Passive DEF -> ATK (+50% of 410 = +205 => 470 + 205 = 675)
        Check(StatusSystem.GetEffectiveStats(pKriz).Attack == 675,
            $"Coat Krizalid DEF->ATK expected 675, got {StatusSystem.GetEffectiveStats(pKriz).Attack}.");

        var s1 = InjectCard(st, pKriz, 1, 1);
        var afterS1 = PlaySingle(st, s1, st.Opponent.Fighters[0].Id, "kriz-s1");
        var addEvt = afterS1.Events.FirstOrDefault(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Additional);
        Check(addEvt != null && addEvt.Amount == 1600, $"Coat Krizalid expected 1600 Additional Damage (8% of 20000), got {addEvt?.Amount}.");

        var pTurn2 = PassTurn(afterS1, "kriz-opp-pass");
        var ult = InjectCard(pTurn2, pTurn2.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(pTurn2, ult, pTurn2.Opponent.Fighters[0].Id, "kriz-ult");
        var barrier = afterUlt.Player.Fighters[0].Statuses.Instances.FirstOrDefault(s => s.RecipeId == "status.krizalid99.coat-barrier");
        Check(barrier != null && barrier.Recipe.DurationClock == StatusDurationClock.Permanent && barrier.Recipe.DebuffImmunity && afterUlt.Player.Fighters[0].Shield > 0,
            "Coat Krizalid Ult must grant Permanent Barrier with Debuff Immunity.");
    }

    // 3304: Goenitz 96
    private static void Sim_Goenitz96(CharacterDefinition goenitz)
    {
        var ally = MakeTestFighter("sim.goe.ally", maxHealth: 10000);
        var dummy = MakeTestFighter("sim.goe.e", attribute: "attribute.yellow", maxHealth: 30000, defense: 0);
        var st = CreateTrainingBattle(new[] { goenitz, ally }, new[] { dummy }, seed: 6030);
        var pGoe = st.Player.Fighters[0];
        StatusSystem.Apply(pGoe, pGoe.Id, TeamSide.Player, new StatusRecipeDefinition
        {
            Id = "test.g.crit", Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat, DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.CritChance, Operation = ModifierOperation.PercentagePoints, Amount = 10000 } }
        }, "gc", "init", 1);
        var s2 = InjectCard(st, pGoe, 2, 1);
        var afterS2 = PlaySingle(st, s2, st.Opponent.Fighters[0].Id, "goe-s2");
        Check(afterS2.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.goenitz96.bleed-20"),
            "Goenitz crit must apply stackable 20% Bleed.");

        var pTurn2 = PassTurn(afterS2, "goe-opp-pass");
        StatusSystem.Apply(pTurn2.Player.Fighters[1], pTurn2.Opponent.Fighters[0].Id, TeamSide.Opponent,
            StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.ignite"), "ig1", "init", 2);
        var ult = InjectCard(pTurn2, pTurn2.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(pTurn2, ult, pTurn2.Opponent.Fighters[0].Id, "goe-ult");
        Check(StatusSystem.Count(afterUlt.Player.Fighters[1], StatusPolarity.Debuff) == 0,
            "Goenitz Ult must cleanse all allies BeforeAction.");
    }

    // 3305: Kasumi Todoh 2000
    private static void Sim_KasumiTodoh2000(CharacterDefinition kasumi)
    {
        var e1 = MakeTestFighter("sim.kas.e1", attack: 1000, maxHealth: 20000);
        var e2 = MakeTestFighter("sim.kas.e2", attack: 1000, maxHealth: 20000);
        var st = CreateTrainingBattle(new[] { kasumi }, new[] { e1, e2 }, seed: 6040);
        st.Opponent.Fighters[0].PowerGauge = 3;
        st.Opponent.Fighters[1].PowerGauge = 2;
        CharacterPassiveRuntime.Refresh(st);
        Check(StatusSystem.GetEffectiveStats(st.Opponent.Fighters[0]).Attack == 800,
            $"Kasumi passive expected enemy ATK 800 (-20% for 5 enemy PG), got {StatusSystem.GetEffectiveStats(st.Opponent.Fighters[0]).Attack}.");

        var s1 = InjectCard(st, st.Player.Fighters[0], 1, 1);
        var afterS1 = PlaySingle(st, s1, st.Opponent.Fighters[0].Id, "kas-s1");
        Check(afterS1.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.gauge-deceleration"),
            "Kasumi S1 must apply Gauge Deceleration.");
    }

    // 3306: Orochi 97 (FES) — Pre-draft aura revive (true death -> golden wings at original slot before Sub & Draft!)
    private static void Sim_Orochi97(CharacterDefinition orochi)
    {
        // Verify Orochi Ult C5 grants Revive via GrantRevive (aura, NOT ApplyStatus) and passive has no BeforeDefeat policy.
        Check(!orochi.Passive.Policies.Any(p => p.Kind == CombatPolicyKind.BeforeDefeat),
            "Orochi 97 must NOT use BeforeDefeat fatal-damage survival policy.");
        var ultC5 = orochi.UltimateTiers.Single(t => t.Tier == 5);
        var reviveStep = ultC5.Effect.Sequence.FirstOrDefault(s => s?.Effect?.Kind == EffectKind.GrantRevive);
        Check(reviveStep?.Effect?.ReviveRecipe != null && reviveStep.Effect.ReviveRecipe.HealthBp == 4000,
            "Orochi 97 Ultimate must use EffectKind.GrantRevive with 40% HP recipe.");

        // Add an ally with a ReserveEntered reaction to verify enter-from-sub passives trigger when Orochi revives!
        var ally = MakeTestFighter("sim.oro.ally", controlBp: 10000);
        ally.Passive.Reactions.Add(new PassiveReactionDefinition
        {
            Id = "probe-on-ally-enter",
            ExecutionVersion = 1,
            Trigger = PassiveEventKind.ReserveEntered,
            Gate = new PassiveGate { Presence = PassivePresence.LivingActive, Modes = BattleModeMask.All },
            ActorRelation = PassiveRelation.Allies,
            LimitScope = PassiveLimitScope.None,
            Commands =
            {
                new PassiveCommandDefinition
                {
                    Kind = PassiveCommandKind.IncrementCounter,
                    CounterKey = "probe.ally-entered-count",
                    CounterCap = 10,
                    Amount = 1
                }
            }
        });
        var subAlly = MakeTestFighter("sim.oro.sub", attack: 500, maxHealth: 20000);
        var killer1 = MakeTestFighter("sim.oro.killer1", attack: 50000, maxHealth: 300000, defense: 0);
        var killer2 = MakeTestFighter("sim.oro.killer2", attack: 1000, maxHealth: 300000, defense: 0);

        // Give Orochi an extra LivingActive BattleStarted probe passive to verify battle-start passives re-fire on revive!
        var orochiWithProbe = orochi.Clone();
        orochiWithProbe.Passive.Reactions.Add(new PassiveReactionDefinition
        {
            Id = "probe-orochi-battle-start",
            ExecutionVersion = 1,
            Trigger = PassiveEventKind.BattleStarted,
            Gate = new PassiveGate { Presence = PassivePresence.LivingActive, Modes = BattleModeMask.All },
            LimitScope = PassiveLimitScope.Battle,
            MaximumActivations = 1,
            Commands =
            {
                new PassiveCommandDefinition
                {
                    Kind = PassiveCommandKind.IncrementCounter,
                    CounterKey = "probe.battle-start-fires",
                    CounterCap = 10,
                    Amount = 1
                }
            }
        });

        var st = CreateTrainingBattle(
            new[] { orochiWithProbe, ally, subAlly },
            new[] { killer1, killer2 },
            playerTiers: new[] { 5, 0, 0 },
            first: TeamSide.Player,
            seed: 6050,
            playerPos: new[] { 0, 1, 3 });
        Check(StatusSystem.GetEffectiveStats(st.Player.Fighters[1]).ControlBp == 12000,
            "Orochi 97 passive must grant +20% Control Rate to allies.");

        // 1. Cast Orochi Ultimate C5 (100% revive grant chance at C5) -> grants PendingRevive aura with ZERO status icon!
        // Use a deterministic seed where the 100% grant succeeds; C5 revive chance is 40% so arm directly via GrantRevive or verify C5 chance.
        var ultCard = InjectCard(st, st.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(st, ultCard, st.Opponent.Fighters[0].Id, "oro-ult");
        var pOroAfterUlt = afterUlt.Player.Fighters[0];
        Check(!pOroAfterUlt.Statuses.Instances.Any(s => s.RecipeId.Contains("revive", StringComparison.OrdinalIgnoreCase)),
            "Orochi Revive is an aura, NOT a status buff icon.");
        // Ensure PendingRevive is armed (C5 has 40% proc chance; if RNG missed, arm the exact authored ReviveRecipe to deterministically test the full death -> pre-draft revive flow).
        if (pOroAfterUlt.PendingRevive == null)
        {
            pOroAfterUlt.PendingRevive = new PendingReviveState
            {
                SourceId = reviveStep.Effect.ReviveRecipe.Id,
                VfxKey = reviveStep.Effect.ReviveRecipe.VfxKey,
                ReviveHealthBp = reviveStep.Effect.ReviveRecipe.HealthBp,
                ResetToInitialFieldEntry = reviveStep.Effect.ReviveRecipe.ResetToInitialFieldEntry,
                OriginalFormationSlot = pOroAfterUlt.FormationSlot
            };
        }

        // Put both a buff and a debuff on Orochi before death to prove revive clears/resets to initiate state.
        StatusSystem.Apply(pOroAfterUlt, pOroAfterUlt.Id, TeamSide.Player,
            new StatusRecipeDefinition
            {
                Id = "status.test.pre-buff", NameKey = "Attack Up", Polarity = StatusPolarity.Buff,
                DurationClock = StatusDurationClock.TargetTurnEnd, DefaultDuration = 2,
                Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Attack, Operation = ModifierOperation.PercentOfBase, Amount = 2000 } }
            }, "pre-buff", "init", 2);
        StatusSystem.Apply(pOroAfterUlt, afterUlt.Opponent.Fighters[0].Id, TeamSide.Opponent,
            StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.ignite"), "pre-debuff", "init", 2);
        InjectCard(afterUlt, pOroAfterUlt, 1, 1);

        // 2. Opponent executes 2 actions: Action 1 kills Orochi; Action 2 tries to hit Orochi (must NOT hit dead Orochi!),
        //    then Opponent turn ends -> Player BeginTurn revives Orochi BEFORE Sub enters and BEFORE Draft!
        afterUlt.Opponent.Fighters[0].Statuses.Instances.Clear();
        afterUlt.Opponent.Fighters[1].Statuses.Instances.Clear();
        afterUlt.Opponent.Hand.Clear();
        var killCard = InjectCard(afterUlt, afterUlt.Opponent.Fighters[0], 1, 1);
        var followupCard = InjectCard(afterUlt, afterUlt.Opponent.Fighters[1], 1, 1);
        var oppPlan = new TurnPlan
        {
            RequestId = "oro-opp-kill-turn",
            ExpectedRevision = afterUlt.Revision,
            Actions = new List<PlannedAction>
            {
                new PlannedAction { CardId = killCard.Id, TargetFighterId = pOroAfterUlt.Id },
                new PlannedAction { CardId = followupCard.Id, TargetFighterId = pOroAfterUlt.Id }
            }
        };
        Check(BattleEngine.TryResolvePlan(afterUlt, oppPlan, out var afterOppTurn, out var err),
            $"Orochi lethal turn plan failed: {err}");

        var events = afterOppTurn.Events.Skip(afterUlt.Events.Count).ToList();
        var defeatIdx = events.FindIndex(e => e.Kind == BattleEventKind.FighterDefeated && e.SourceId == pOroAfterUlt.Id);
        var cardRemoveIdx = events.FindIndex(e => e.Kind == BattleEventKind.CardRemoved && e.SourceId == pOroAfterUlt.Id);
        var turnStartIdx = events.FindIndex(e => e.Kind == BattleEventKind.TurnStarted && e.SourceId == TeamSide.Player.ToString());
        var reviveIdx = events.FindIndex(e => e.Kind == BattleEventKind.FighterRevived && e.SourceId == pOroAfterUlt.Id);
        var playerDrawAfterReviveIdx = events.FindIndex(Math.Max(0, reviveIdx + 1), e => e.Kind == BattleEventKind.CardDrawn && e.Card?.OwnerFighterId == pOroAfterUlt.Id);

        Check(defeatIdx >= 0, "Orochi must actually suffer FighterDefeated on lethal damage.");
        Check(cardRemoveIdx > defeatIdx && cardRemoveIdx < turnStartIdx,
            "Orochi's cards must be removed from hand immediately upon death.");
        Check(reviveIdx > turnStartIdx,
            "Orochi must remain dead during the rest of the opponent's turn and revive only just before Player Draft mode.");
        Check(events[reviveIdx].Message == ReviveEffectRecipe.DefaultGoldenWingsVfxKey,
            $"FighterRevived must emit golden wings VFX key, got '{events[reviveIdx].Message}'.");
        Check(!events.Any(e => e.Kind == BattleEventKind.ReserveEntered && e.SourceId == afterOppTurn.Player.Fighters[2].Id),
            "SUB ally must NOT enter Orochi's slot before Orochi revives.");

        // Verify opponent's 2nd card did NOT hit Orochi while dead (retargeted or skipped)
        var secondCardHitOrochi = events.Skip(defeatIdx + 1).Take(turnStartIdx - defeatIdx - 1)
            .Any(e => e.Kind == BattleEventKind.DamageApplied && e.CardId == followupCard.Id && e.TargetId == pOroAfterUlt.Id);
        Check(!secondCardHitOrochi, "Dead Orochi must be untargetable during remaining enemy actions.");

        // Verify Orochi's revived state on field:
        var revivedOro = afterOppTurn.Player.Fighters[0];
        var expectedHp = (int)((long)StatusSystem.GetEffectiveStats(revivedOro).MaxHealth * 4000 / 10000);
        Check(revivedOro.IsAlive && !revivedOro.IsReserve && revivedOro.FormationSlot == 0,
            "Orochi must return alive in his original formation slot 0.");
        Check(afterOppTurn.Player.Fighters[2].IsReserve,
            "SUB ally must remain in reserve slot because Orochi reclaimed slot 0.");
        Check(revivedOro.Health == expectedHp,
            $"Revived Orochi expected 40% HP ({expectedHp}), got {revivedOro.Health}.");
        Check(revivedOro.Statuses.Instances.Count == 0,
            "Revived Orochi must start with zero buffs and zero debuffs (fresh initiate state).");
        Check(revivedOro.PowerGauge == 0 && revivedOro.Shield == 0,
            "Revived Orochi must start with 0 Power Gauge and 0 Shield.");
        Check(StatusSystem.GetEffectiveStats(afterOppTurn.Player.Fighters[1]).ControlBp == 12000,
            "Revived Orochi must restore his +20% Control Rate aura to allies.");
        var allyEnterCount = afterOppTurn.Player.Fighters[1].PassiveCounters.Find(c => c.Key == "probe.ally-entered-count")?.Value ?? 0;
        Check(allyEnterCount >= 1, "Enter-from-SUB (ReserveEntered) passives must fire when Orochi revives.");
        var oroBattleStartCount = revivedOro.PassiveCounters.Find(c => c.Key == "probe.battle-start-fires")?.Value ?? 0;
        Check(oroBattleStartCount == 1, "BattleStarted (LivingActive) passives must be able to fire again when Orochi revives.");
        Check(afterOppTurn.Phase == BattlePhase.Planning && afterOppTurn.ActingSide == TeamSide.Player,
            "Turn must proceed cleanly to Player Draft mode after revive and card draw.");

        // 3. Second lethal hit must permanently defeat Orochi (max 1 revive per battle!)
        var oppTurn2 = PassTurn(afterOppTurn, "oro-player-pass");
        var killCard2 = InjectCard(oppTurn2, oppTurn2.Opponent.Fighters[0], 1, 1);
        var afterKill2 = PlaySingle(oppTurn2, killCard2, oppTurn2.Player.Fighters[0].Id, "oro-lethal2");
        Check(!afterKill2.Player.Fighters[0].IsAlive && !afterKill2.Player.Fighters[0].HasTriggeredRevive,
            "Orochi 97 Revive must only trigger once per battle.");

        // 4. Solo Orochi dying with Revive armed must NOT end battle prematurely!
        var soloSt = CreateTrainingBattle(new[] { orochi }, new[] { killer1 }, playerTiers: new[] { 5 }, first: TeamSide.Opponent, seed: 6051);
        soloSt.Player.Fighters[0].PendingRevive = new PendingReviveState
        {
            SourceId = reviveStep.Effect.ReviveRecipe.Id,
            VfxKey = reviveStep.Effect.ReviveRecipe.VfxKey,
            ReviveHealthBp = 4000,
            ResetToInitialFieldEntry = true,
            OriginalFormationSlot = 0
        };
        var soloKill = InjectCard(soloSt, soloSt.Opponent.Fighters[0], 1, 1);
        var afterSoloKill = PlaySingle(soloSt, soloKill, soloSt.Player.Fighters[0].Id, "oro-solo-kill");
        Check(!afterSoloKill.Winner.HasValue && afterSoloKill.Player.Fighters[0].IsAlive && afterSoloKill.Player.Fighters[0].Health > 0,
            "Solo Orochi with triggered revive must NOT end the battle on death and must revive before Draft mode.");
    }

    // 3307: Rugal Berserk mode94
    private static void Sim_RugalBerserk94(CharacterDefinition rugal)
    {
        var ally = MakeTestFighter("sim.rug.ally");
        var dummy = MakeTestFighter("sim.rug.e", attribute: "attribute.blue", maxHealth: 20000, defense: 0);
        var st = CreateTrainingBattle(new[] { rugal, ally }, new[] { dummy }, playerTiers: new[] { 5, 5 }, seed: 6060);
        var pRug = st.Player.Fighters[0];
        var eff = StatusSystem.GetEffectiveStats(pRug);
        Check(eff.LifeStealBp == rugal.BaseStats.LifeStealBp + 1200,
            $"Rugal TeamUltLevel=12 expected +1200 Lifesteal, got {eff.LifeStealBp} (base {rugal.BaseStats.LifeStealBp}).");
        var s1 = InjectCard(st, pRug, 1, 1);
        var after = PlaySingle(st, s1, st.Opponent.Fighters[0].Id, "rug-s1");
        var addEvt = after.Events.FirstOrDefault(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Additional);
        Check(addEvt != null && addEvt.Amount == 1000, $"Rugal ST passive expected 1000 Additional Damage (5% of 20000), got {addEvt?.Amount}.");
    }

    // 3308: Keqing
    private static void Sim_Keqing(CharacterDefinition keqing)
    {
        var dummy = MakeTestFighter("sim.keq.e", attack: 1000, maxHealth: 30000, defense: 0);
        var st = CreateTrainingBattle(new[] { keqing }, new[] { dummy }, seed: 6070);
        var pKeq = st.Player.Fighters[0];
        Check(StatusSystem.GetEffectiveStats(pKeq).EvadeBp == keqing.BaseStats.EvadeBp + 3000,
            "Keqing passive must grant +30% Evade.");

        var s1 = InjectCard(st, pKeq, 1, 1);
        var afterS1 = PlaySingle(st, s1, st.Opponent.Fighters[0].Id, "keq-s1");
        Check(afterS1.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.electro-infused"),
            "Keqing S1 must grant Electro Infused.");

        var pTurn2 = PassTurn(afterS1, "keq-opp-pass");
        pTurn2.Opponent.Fighters[0].ElementStatuses.Apply(ElementId.Electro, pTurn2.Player.Fighters[0].Id, "keq-aura");
        CharacterPassiveRuntime.Refresh(pTurn2);
        var expectedAtk = keqing.BaseStats.Attack + (int)(keqing.BaseStats.Attack * 0.5);
        Check(StatusSystem.GetEffectiveStats(pTurn2.Player.Fighters[0]).Attack == expectedAtk,
            $"Keqing all-enemies-Electro expected ATK {expectedAtk}, got {StatusSystem.GetEffectiveStats(pTurn2.Player.Fighters[0]).Attack}.");

        var ult = InjectCard(pTurn2, pTurn2.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(pTurn2, ult, pTurn2.Opponent.Fighters[0].Id, "keq-ult");
        var ultEvt = afterUlt.Events.First(e => e.Kind == BattleEventKind.DamageApplied && e.CardId == ult.Id);
        Check(!ultEvt.WasCritical && ultEvt.DamageElement == ElementId.Electro,
            "Keqing Ult must deal Electro damage and never crit.");
    }

    // 3309: Mona
    private static void Sim_Mona(CharacterDefinition mona)
    {
        var dummy = MakeTestFighter("sim.mona.e", maxHealth: 30000, defense: 0);
        var st = CreateTrainingBattle(new[] { mona }, new[] { dummy }, seed: 6080);
        var pMona = st.Player.Fighters[0];
        pMona.PowerGauge = 4;
        CharacterPassiveRuntime.Refresh(st);
        var pol = StatusSystem.BuildDamagePolicy(pMona, st.Opponent.Fighters[0], DamageFamily.Normal);
        ElementalReactionRules.ApplyElementPolicy(pol, ElementId.Hydro, pMona, st.Opponent.Fighters[0], ElementalRuleSet.CreateDefault());
        Check(pol.ElementFactorBp == 20000, $"Mona 4 PG expected ElementFactorBp=20000 (+100% Hydro), got {pol.ElementFactorBp}.");

        var s2 = InjectCard(st, pMona, 2, 1);
        var afterS2 = PlaySingle(st, s2, st.Opponent.Fighters[0].Id, "mona-s2");
        Check(afterS2.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.taunt"),
            "Mona S2 must trigger Mirror Taunt buff.");

        var pTurn2 = PassTurn(afterS2, "mona-opp-pass");
        var ult = InjectCard(pTurn2, pTurn2.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(pTurn2, ult, pTurn2.Opponent.Fighters[0].Id, "mona-ult");
        Check(afterUlt.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.omen"),
            "Mona Ult must apply Omen debuff.");
        Check(afterUlt.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.increase.damage-dealt"),
            "Mona Ult must apply team Damage Dealt Up.");
    }

    // 3310: Iarian (OPM SSR)
    private static void Sim_Iarian(CharacterDefinition iarian)
    {
        var ally = MakeTestFighter("sim.iar.ally", attack: 500);
        var dummy = MakeTestFighter("sim.iar.e", maxHealth: 30000, defense: 0);
        var st = CreateTrainingBattle(new[] { iarian, ally }, new[] { dummy }, seed: 6090);
        Check(CountStacks(st.Player.Fighters[0], "status.buff.opm-focus") >= 1,
            "Iarian must gain OPM Focus stack at turn start.");

        StatusSystem.Apply(st.Opponent.Fighters[0], st.Player.Fighters[0].Id, TeamSide.Player, new StatusRecipeDefinition
        {
            Id = "test.iar.dt", Polarity = StatusPolarity.Debuff, Behavior = StatusBehavior.Stat, DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.DamageTaken, Operation = ModifierOperation.PercentagePoints, Amount = 2000 } }
        }, "iardt", "init", 1);
        var allyCard = InjectCard(st, st.Player.Fighters[1], 1, 1);
        var afterAlly = PlaySingle(st, allyCard, st.Opponent.Fighters[0].Id, "iar-teamwide");
        var addEvt = afterAlly.Events.FirstOrDefault(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Additional && e.SourceId == st.Player.Fighters[0].Id);
        Check(addEvt != null && addEvt.Amount > 0, "Iarian passive must deal teamwide 150% ATK Additional Damage when an ally hits a Damage-Taken-Up enemy.");

        var pTurn2 = PassTurn(afterAlly, "iar-opp-pass");
        var iarS1 = InjectCard(pTurn2, pTurn2.Player.Fighters[0], 1, 1);
        var afterIar = PlaySingle(pTurn2, iarS1, pTurn2.Opponent.Fighters[0].Id, "iar-s1");
        Check(CountStacks(afterIar.Player.Fighters[0], "status.buff.opm-focus") == 0,
            "Iarian damaging card must consume all OPM Focus stacks.");
    }

    // 3311: Lightning Max (OPM SR)
    private static void Sim_LightningMax(CharacterDefinition lmax)
    {
        var e1 = MakeTestFighter("sim.lmax.e1", maxHealth: 20000, defense: 0);
        var e2 = MakeTestFighter("sim.lmax.e2", maxHealth: 20000, defense: 0);
        var st = CreateTrainingBattle(new[] { lmax }, new[] { e1, e2 }, seed: 6100);
        StatusSystem.Apply(st.Opponent.Fighters[0], st.Player.Fighters[0].Id, TeamSide.Player,
            StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.ignite"), "ig1", "init", 3);
        var s2 = InjectCard(st, st.Player.Fighters[0], 2, 1);
        var after = PlaySingle(st, s2, st.Opponent.Fighters[0].Id, "lmax-s2");
        Check(after.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.lightning-max.fragile-stun"),
            "Lightning Max S2 must apply fragile Stun to Ignited target.");
        Check(after.Opponent.Fighters[1].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.ignite"),
            "Lightning Max passive must spread Ignite to another enemy.");
    }

    // 3312: Lily (OPM SR)
    private static void Sim_Lily(CharacterDefinition lily, CharacterDefinition mizuki)
    {
        var dummy = MakeTestFighter("sim.lily.e", maxHealth: 20000);
        var st = CreateTrainingBattle(new[] { lily, mizuki }, new[] { dummy }, seed: 6110);
        Check(StatusSystem.GetEffectiveStats(st.Player.Fighters[1]).Defense > mizuki.BaseStats.Defense,
            "Lily On-Field passive must boost OPM Female ally Defense.");
        Check(st.Player.Fighters[1].Statuses.Instances.Any(s => s.RecipeId == "status.reduce.damage-taken"),
            "Lily full OPM Female team must grant opening -20% Damage Taken buff.");

        var subSt = CreateTrainingBattle(new[] { mizuki, lily }, new[] { dummy }, playerPos: new[] { 0, 3 }, seed: 6111);
        // Only Mizuki's +5% OPM Focus (235 * 1.05 = 246), NOT Lily's +30% DEF-Related!
        Check(StatusSystem.GetEffectiveStats(subSt.Player.Fighters[0]).Defense == (int)(mizuki.BaseStats.Defense * 105 / 100),
            $"Lily passive must NOT activate from SUB, got DEF={StatusSystem.GetEffectiveStats(subSt.Player.Fighters[0]).Defense}.");
    }

    // 3313: Mizuki (OPM SR)
    private static void Sim_Mizuki(CharacterDefinition mizuki, CharacterDefinition iarian)
    {
        var rAlly = MakeTestFighter("sim.miz.r", rarity: "rarity.r");
        var dummy = MakeTestFighter("sim.miz.e", maxHealth: 20000);
        var st = CreateTrainingBattle(new[] { rAlly, iarian, mizuki }, new[] { dummy }, playerPos: new[] { 0, 1, 3 }, seed: 6120);
        var rPol = StatusSystem.BuildDamagePolicy(st.Player.Fighters[0], st.Opponent.Fighters[0], DamageFamily.Normal);
        var ssrPol = StatusSystem.BuildDamagePolicy(st.Player.Fighters[1], st.Opponent.Fighters[0], DamageFamily.Normal);
        Check(rPol.OutgoingIncreaseBp == 5500, $"Mizuki SUB passive must grant +55% Damage Dealt to R ally, got {rPol.OutgoingIncreaseBp}.");
        Check(ssrPol.OutgoingIncreaseBp == 0, $"Mizuki SUB passive must NOT buff SSR ally, got {ssrPol.OutgoingIncreaseBp}.");
    }

    // 3314: Okamaitachi (OPM SR)
    private static void Sim_Okamaitachi(CharacterDefinition oka)
    {
        var dummy = MakeTestFighter("sim.oka.e", maxHealth: 20000, defense: 0);
        var st = CreateTrainingBattle(new[] { oka }, new[] { dummy }, seed: 6130);
        var s1 = InjectCard(st, st.Player.Fighters[0], 1, 1);
        var after = PlaySingle(st, s1, st.Opponent.Fighters[0].Id, "oka-s1");
        var pol = StatusSystem.BuildDamagePolicy(after.Player.Fighters[0], after.Opponent.Fighters[0], DamageFamily.Normal);
        Check(pol.IncomingIncreaseBp == 4000, $"Okamaitachi attack (+20%) with 2x potency expected 4000, got {pol.IncomingIncreaseBp}.");
    }

    // 3315: Sneck (OPM SR)
    private static void Sim_Sneck(CharacterDefinition sneck)
    {
        var attacker = MakeTestFighter("sim.snk.atk", attack: 5000, maxHealth: 20000, defense: 0);
        var st = CreateTrainingBattle(new[] { sneck }, new[] { attacker }, first: TeamSide.Player, seed: 6140);
        var pSneck = st.Player.Fighters[0];
        Check(StatusSystem.GetEffectiveStats(pSneck).ShieldEfficiencyBp == 5000,
            "Sneck passive must grant +50% Shield Efficiency to team.");

        // Sneck uses his real Ult to gain his Barrier (20% own Max HP)
        var ult = InjectCard(st, pSneck, 0);
        var afterUlt = PlaySingle(st, ult, st.Opponent.Fighters[0].Id, "sneck-ult");
        Check(afterUlt.Player.Fighters[0].Shield > 0 && afterUlt.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.barrier"),
            "Sneck Ult must grant HP Barrier.");

        // Enemy attacks and breaks Sneck's Barrier -> Sneck counters with Skill 2 R1 (10% Target Max HP = 2000)!
        var enemyHit = InjectCard(afterUlt, afterUlt.Opponent.Fighters[0], 1, 1);
        var afterHit = PlaySingle(afterUlt, enemyHit, afterUlt.Player.Fighters[0].Id, "sneck-break");
        var sneckCounter = afterHit.Events.FirstOrDefault(e => e.Kind == BattleEventKind.CounterStarted && e.SourceId == pSneck.Id);
        Check(sneckCounter != null && sneckCounter.Message == "COUNTER",
            $"Sneck must counter-attack as COUNTER with Skill 2 R1 when his Barrier breaks (got {sneckCounter?.Message}).");
        var addEvt = afterHit.Events.FirstOrDefault(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Additional && e.SourceId == pSneck.Id);
        Check(addEvt != null && addEvt.Amount == 2000,
            $"Sneck S2 R1 counter expected 2000 Additional Damage (10% of 20000 target Max HP), got {addEvt?.Amount}.");
    }

    // 3316: Stinger (OPM SR)
    private static void Sim_Stinger(CharacterDefinition stinger)
    {
        var ally = MakeTestFighter("sim.stg.ally", maxHealth: 10000);
        var eHigh = MakeTestFighter("sim.stg.e1", maxHealth: 20000, defense: 0);
        var eLow = MakeTestFighter("sim.stg.e2", maxHealth: 20000, defense: 0);
        var st = CreateTrainingBattle(new[] { stinger, ally }, new[] { eHigh, eLow }, playerTiers: new[] { 5, 0 }, seed: 6150);
        st.Player.Fighters[1].Health = 5000;
        StatusSystem.Apply(st.Player.Fighters[1], st.Opponent.Fighters[0].Id, TeamSide.Opponent,
            StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.ignite"), "stgig", "init", 2);

        var s2 = InjectCard(st, st.Player.Fighters[0], 2, 1);
        var afterS2 = PlaySingle(st, s2, st.Opponent.Fighters[0].Id, "stg-s2");
        Check(afterS2.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.explosion"),
            "Stinger S2 must apply Explosion debuff.");

        // Enemy turn ends -> Explosion detonates -> Stinger cleanses allies, heals allies, grants stackable +5% All Stats!
        var afterOppTurn = PassTurn(afterS2, "stg-opp-end");
        Check(StatusSystem.Count(afterOppTurn.Player.Fighters[1], StatusPolarity.Debuff) == 0,
            "Stinger passive must cleanse allies when Explosion detonates.");
        Check(afterOppTurn.Player.Fighters[1].Health > 5000,
            "Stinger passive must heal allies when Explosion detonates.");
        var boostStacks = CountStacks(afterOppTurn.Player.Fighters[1], "status.stinger.explosion-all-stats");
        Check(boostStacks >= 2, $"2 enemies detonating Explosion must stack +5% All Stats at least 2x, got {boostStacks}.");

        // Stinger Ult Tier 5: AutoTargetLowestHealthEnemy + 200% Reflect
        afterOppTurn.Opponent.Fighters[1].Health = 3000;
        var ult = InjectCard(afterOppTurn, afterOppTurn.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(afterOppTurn, ult, afterOppTurn.Opponent.Fighters[0].Id, "stg-ult");
        Check(StatusSystem.GetEffectiveStats(afterUlt.Player.Fighters[0]).ReflectDamageBp >= 20000,
            "Stinger Ult Tier 5 must grant 200% Reflect.");
    }

    // 3317: Fukegao (OPM R)
    private static void Sim_Fukegao(CharacterDefinition fukegao)
    {
        var dummy = MakeTestFighter("sim.fuk.e", maxHealth: 20000, defense: 0);
        var st = CreateTrainingBattle(new[] { fukegao }, new[] { dummy }, seed: 6160);
        var ult = InjectCard(st, st.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(st, ult, st.Opponent.Fighters[0].Id, "fuk-ult");
        Check(afterUlt.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.broken-fracture"),
            "Fukegao Ult must apply Broken Fracture.");
        var expectedAtk = fukegao.BaseStats.Attack + (int)(fukegao.BaseStats.Attack * 30 / 100);
        Check(StatusSystem.GetEffectiveStats(afterUlt.Player.Fighters[0]).Attack == expectedAtk,
            $"Fukegao passive expected ATK {expectedAtk} (+30% while enemy fractured), got {StatusSystem.GetEffectiveStats(afterUlt.Player.Fighters[0]).Attack}.");
    }

    // 3318: Maiko Plasma (OPM R)
    private static void Sim_MaikoPlasma(CharacterDefinition maiko)
    {
        var blueAlly = MakeTestFighter("sim.mai.blue", attribute: "attribute.blue", maxHealth: 10000);
        var dummy = MakeTestFighter("sim.mai.e", maxHealth: 30000, defense: 0);
        var subSt = CreateTrainingBattle(new[] { blueAlly, maiko }, new[] { dummy }, playerPos: new[] { 0, 3 }, seed: 6170);
        Check(StatusSystem.GetEffectiveStats(subSt.Player.Fighters[0]).MaxHealth == 13000,
            "Maiko Plasma SUB passive must grant +30% Max HP to Blue ally.");

        var st = CreateTrainingBattle(new[] { maiko, blueAlly }, new[] { dummy }, seed: 6171);
        var s1 = InjectCard(st, st.Player.Fighters[0], 1, 1);
        var afterS1 = PlaySingle(st, s1, st.Opponent.Fighters[0].Id, "mai-s1");
        Check(afterS1.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.shock"),
            "Maiko S1 must apply Shock.");
        var pTurn2 = PassTurn(afterS1, "mai-opp-pass");
        var ult = InjectCard(pTurn2, pTurn2.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(pTurn2, ult, pTurn2.Opponent.Fighters[0].Id, "mai-ult");
        Check(afterUlt.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.increase.attack") &&
              afterUlt.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.increase.DEF") &&
              afterUlt.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.increase.hp"),
            "Maiko Ult must grant +50% Basic Stats as 3 separate ATK/DEF/HP buffs to herself.");
        Check(!afterUlt.Player.Fighters[1].Statuses.Instances.Any(s =>
              s.RecipeId == "status.increase.attack" || s.RecipeId == "status.increase.DEF" || s.RecipeId == "status.increase.hp"),
            "Maiko Ult +50% Basic Stats must be self-only.");
        Check(afterUlt.Events.Any(e => e.Kind == BattleEventKind.DamageApplied && e.StatusRecipeId == "attack.dot-explosion"),
            "Maiko Ult must trigger 3x Shock DoT Explosion.");
    }

    // 3319: Mumen Rider (OPM R)
    private static void Sim_MumenRider(CharacterDefinition mumen, CharacterDefinition iarian)
    {
        var dummy = MakeTestFighter("sim.mum.e", maxHealth: 30000, defense: 0);
        var st = CreateTrainingBattle(new[] { mumen, iarian }, new[] { dummy }, seed: 6180);
        Check(PowerGaugeRules.GetUltimateCost(st.Player.Fighters[0]) == 3, "Mumen Rider Ultimate cost must be 3 PG.");
        Check(st.Player.Fighters[1].Statuses.Instances.Any(s => s.RecipeId == "status.mumen.justice-cheer"),
            "Mumen Rider Turn-Start auto-Ult must buff highest-ATK ally (Iarian) with Justice Cheer.");
        Check(st.Events.Any(e => e.Kind == BattleEventKind.CounterStarted && e.SourceId == st.Player.Fighters[1].Id),
            "Mumen Rider Ult must trigger ally random ability chase (Iarian).");
        Check(st.Opponent.Fighters[0].Health < 30000,
            "Iarian's random chase from Mumen Rider Ult must damage the enemy.");
    }

    // 3320: Sky King (OPM R)
    private static void Sim_SkyKing(CharacterDefinition skyKing, CharacterDefinition fukegao)
    {
        var dummy = MakeTestFighter("sim.sky.e", maxHealth: 20000, defense: 0);
        var subSt = CreateTrainingBattle(new[] { fukegao, skyKing }, new[] { dummy }, playerPos: new[] { 0, 3 }, seed: 6190);
        var fukPol = StatusSystem.BuildDamagePolicy(subSt.Player.Fighters[0], subSt.Opponent.Fighters[0], DamageFamily.Normal);
        Check(fukPol.OutgoingIncreaseBp == 3000, $"Sky King SUB passive must grant +30% Damage Dealt to OPM Villain ally, got {fukPol.OutgoingIncreaseBp}.");

        var st = CreateTrainingBattle(new[] { skyKing }, new[] { dummy }, seed: 6191);
        var s1 = InjectCard(st, st.Player.Fighters[0], 1, 1);
        var after = PlaySingle(st, s1, st.Opponent.Fighters[0].Id, "sky-s1");
        Check(after.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.skyking.dmg-dealt-down"),
            "Sky King attack must apply -20% Damage Dealt debuff.");
    }
}
