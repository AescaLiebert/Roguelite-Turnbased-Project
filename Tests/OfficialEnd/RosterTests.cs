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
    private static readonly (string Folder, string Slug, string Id, int CatId, string Rarity, int Growth)[] OfficialEndSpecs =
    {
        ("Official_Genshin-Impact", "venti", "fighter.official.venti", 3401, "rarity.fes", 2135),
        ("Official_Genshin-Impact", "diluc", "fighter.official.diluc", 3402, "rarity.ssr", 2135),
        ("Official_Street-Fighter", "ryu", "fighter.official.ryu", 3403, "rarity.ssr", 2135),
        ("Official_Guilty-Gear", "ggxrd-sol-badguy", "fighter.official.ggxrd-sol-badguy", 3404, "rarity.ssr", 2135),
        ("Official_Soul-Calibur", "sciii-taki", "fighter.official.sciii-taki", 3405, "rarity.ssr", 2135),
        ("Official_Soul-Calibur", "sciii-sophitia", "fighter.official.sciii-sophitia", 3406, "rarity.ssr", 2135),
        ("Official_Soul-Calibur", "sciii-setsuka", "fighter.official.sciii-setsuka", 3407, "rarity.ssr", 2135),
        ("Official_DOA", "doa5lr-leifang", "fighter.official.doa5lr-leifang", 3408, "rarity.ssr", 2135),
        ("Official_DOA", "doa6-tina", "fighter.official.doa6-tina", 3409, "rarity.ssr", 2135),
        ("Official_DOA", "doa5lr-ayane", "fighter.official.doa5lr-ayane", 3410, "rarity.ssr", 2135),
        ("Official_DOA", "doa5lr-nyotengyu", "fighter.official.doa5lr-nyotengyu", 3411, "rarity.ssr", 2135),
        ("Official_DOA", "doa5lr-honoka", "fighter.official.doa5lr-honoka", 3412, "rarity.ssr", 2135),
        ("Official_DOA", "doa5lr-marie-rose", "fighter.official.doa5lr-marie-rose", 3413, "rarity.ssr", 2135),
        ("Official_DOA", "doa5lr-og-kasumi", "fighter.official.doa4-kasumi", 3414, "rarity.ssr", 2135),
        ("Official_KOF", "k9999-2001", "fighter.official.k9999-2001", 3415, "rarity.ssr", 2135)
    };

    private static readonly string[] ExpectedNewVisualPaths =
    {
        "ElementalStatusData/gi-diluc-final-flame.asset",
        "ElementalStatusData/gi-diluc-pyro-infused.asset",
        "sc-setsuka-calamity-dance.asset",
        "sc-setsuka-geisha-blade.asset",
        "DisableCounterFollowUp.asset",
        "doa-leifang-taichi.asset",
        "doa-nyotengyu-tengu-poison.asset",
        "doa-faction-buff.asset"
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
        foreach (var dirName in new[] { "Official_Street-Fighter", "Official_Guilty-Gear", "Official_DOA" })
            Check(File.Exists(Path.Combine(officialRoot, dirName + ".meta")), $"Missing folder meta: {dirName}.meta");

        // Verify all 8 new StatusVisualData assets & StatusVisualDataCatalog registration
        var statusRoot = Path.Combine(root, "Assets", "Project", "Data", "StatusData");
        var statusCatalogText = File.ReadAllText(Path.Combine(root, "Assets", "Resources", "StatusData", "StatusVisualDataCatalog.asset"));
        foreach (var rel in ExpectedNewVisualPaths)
        {
            var full = Path.Combine(statusRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            Check(File.Exists(full) && File.Exists(full + ".meta"), $"Missing StatusVisualData asset/meta: {rel}");
            var guidMatch = Regex.Match(File.ReadAllText(full + ".meta"), @"(?m)^guid:\s*([0-9a-f]{32})");
            Check(guidMatch.Success, $"Missing GUID in {rel}.meta");
            Check(statusCatalogText.Contains(guidMatch.Groups[1].Value, StringComparison.OrdinalIgnoreCase),
                $"StatusVisualDataCatalog.asset missing GUID {guidMatch.Groups[1].Value} for {rel}");
        }

        // Verify CombatKeywordCatalog entries
        var keywordText = File.ReadAllText(Path.Combine(root, "Assets", "Project", "Resources", "UI", "CombatKeywordCatalog.asset"));
        foreach (var kw in new[] { "Final Flame", "Pyro Infused", "Calamity Dance", "Geisha Blade", "Disable Counter & Follow-Up", "Tai' Chi", "Tengu's Poison" })
            Check(keywordText.Contains(kw, StringComparison.Ordinal), $"CombatKeywordCatalog missing keyword: {kw}");

        var registryText = File.ReadAllText(Path.Combine(root, "Assets", "Resources", "CharacterObjectRegistry.asset"));
        var roster = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
        var catalog = new ContentCatalog
        {
            ElementalRules = ElementalRuleSet.CreateDefault(),
            StatusRecipes = StandardEffectDatabase.CreateStatusRecipes(),
            AttackEffectRecipes = StandardEffectDatabase.CreateAttackEffects()
        };

        foreach (var spec in OfficialEndSpecs)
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

            var guidMatch = Regex.Match(File.ReadAllText(charPath + ".meta"), @"(?m)^guid:\s*([0-9a-f]{32})");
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
            Check(def.MainPhase == CharacterMainPhase.OfficialRelease && def.SubPhase == CharacterSubPhase.META,
                $"{spec.Id}: Phase must be OfficialRelease/META.");
            Check(def.RarityId == spec.Rarity, $"{spec.Id}: Rarity mismatch.");
            Check(def.StatGrowth.AttackBp == spec.Growth && def.StatGrowth.DefenseBp == spec.Growth && def.StatGrowth.HealthBp == spec.Growth,
                $"{spec.Id}: Growth expected {spec.Growth}.");
            Check(def.RuntimeReady, $"{spec.Id}: must be RuntimeReady.");

            // Studio reopen round-trip check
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
        Check(catalogErrors.Count == 0, "Official-End ContentCatalog validation failed: " + string.Join("; ", catalogErrors));

        // Live BattleEngine simulations for ALL 15 loaded Official-End characters!
        Sim_Venti(roster["venti"], roster["diluc"]);
        Sim_Diluc(roster["diluc"]);
        Sim_Ryu(roster["ryu"]);
        Sim_SolBadguy(roster["ggxrd-sol-badguy"]);
        Sim_Sc3Taki(roster["sciii-taki"]);
        Sim_Sc3Sophitia(roster["sciii-sophitia"], roster["sciii-setsuka"]);
        Sim_Sc3Setsuka(roster["sciii-setsuka"], roster["doa5lr-marie-rose"], roster["doa5lr-leifang"]);
        Sim_DoaLeifang(roster["doa5lr-leifang"], roster["doa5lr-ayane"], roster["doa5lr-honoka"]);
        Sim_DoaTina(roster["doa6-tina"]);
        Sim_DoaAyane(roster["doa5lr-ayane"]);
        Sim_DoaNyotengyu(roster["doa5lr-nyotengyu"], roster["sciii-sophitia"]);
        Sim_DoaHonoka(roster["doa5lr-honoka"]);
        Sim_DoaMarieRose(roster["doa5lr-marie-rose"], roster["doa5lr-og-kasumi"]);
        Sim_DoaKasumi(roster["doa5lr-og-kasumi"], roster["doa5lr-ayane"]);
        Sim_DoaStatRedistributionHud(roster["doa5lr-ayane"]);
        Sim_PerRankCardTargetOverride();
        Sim_K9999(roster["k9999-2001"]);

        Console.WriteLine("All 15 Official-End assets verified via ContentValidator, Studio round-trip, and live BattleEngine simulations.");
    }

    private static BattleState CreateBattle(CharacterDefinition[] player, CharacterDefinition[] opponent,
        int[] playerTiers = null, int[] oppTiers = null, ulong seed = 7000, TeamSide first = TeamSide.Player,
        BattleModeMask mode = BattleModeMask.PvE, int[] playerPos = null, int[] oppPos = null,
        int[] playerLevels = null, int[] oppLevels = null)
    {
        return BattleEngine.Create("end-" + seed, player,
            playerTiers ?? new int[player.Length],
            opponent,
            oppTiers ?? new int[opponent.Length],
            seed, first, mode: mode, playerLevels: playerLevels, opponentLevels: oppLevels,
            playerPositions: playerPos, opponentPositions: oppPos);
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
                TargetScope = CardRules.ResolveTargetScope(skill, rankDef),
                Rank = rank
            };
        }
        team.Hand.Add(card);
        return card;
    }

    // 3401: [Genshin Impact] Venti
    private static void Sim_Venti(CharacterDefinition venti, CharacterDefinition diluc)
    {
        var mond1 = MakeTestFighter("m1", traits: new List<string> { "trait.genshin-impact", "trait.region.mondstadt" });
        var mondSub = MakeTestFighter("msub", traits: new List<string> { "trait.genshin-impact", "trait.region.mondstadt" });
        var enemy = MakeTestFighter("v.enemy", maxHealth: 60000, defense: 0, critResistBp: 0);
        // Full Mondstadt team including SUB -> Basic Stats +15% & Damage Taken -30%
        var st = CreateBattle(new[] { venti, diluc, mond1, mondSub }, new[] { enemy },
            playerTiers: new[] { 5, 0, 0, 0 }, seed: 7001, playerPos: new[] { 0, 1, 2, 3 });
        var pVenti = st.Player.Fighters[0];
        var oEnemy = st.Opponent.Fighters[0];
        var anemoPol = new DamagePolicy();
        ElementalReactionRules.ApplyElementPolicy(anemoPol, ElementId.Anemo, pVenti, oEnemy, st.ElementalRules);
        Check(anemoPol.ElementResistanceFactorBp == 11500,
            $"Venti aura must reduce enemy Anemo RES by -1500 bp (factor 11500), got {anemoPol.ElementResistanceFactorBp}.");
        var vPol = StatusSystem.BuildDamagePolicy(oEnemy, pVenti, DamageFamily.Normal);
        Check(vPol.IncomingDecreaseBp >= 3000, $"Full Mondstadt team must grant -30% Damage Taken, got {vPol.IncomingDecreaseBp}.");

        // Guarantee crit on Ult C5: deals Additional Anemo 135%, grants team +1 PG and self +2 PG, cancels Stance, applies Anemo RES -15% & Anemo DMG +20%
        StatusSystem.Apply(pVenti, pVenti.Id, TeamSide.Player, new StatusRecipeDefinition
        {
            Id = "test.crit100", Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat, DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.CritChance, Operation = ModifierOperation.PercentagePoints, Amount = 10000 } }
        }, "c100", "init", 1);
        StatusSystem.Apply(oEnemy, oEnemy.Id, TeamSide.Opponent, new StatusRecipeDefinition
        {
            Id = "status.stance.test", Polarity = StatusPolarity.Neutral, Behavior = StatusBehavior.Stance, DefaultDuration = 2
        }, "st0", "init", 1);
        st.Player.Fighters[1].PowerGauge = 0;
        var ult = InjectCard(st, pVenti, 0);
        var afterUlt = PlaySingle(st, ult, oEnemy.Id, "venti-ult");
        Check(!afterUlt.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.stance.test"),
            "Venti Ult C5 must cancel enemy Stance.");
        Check(NewEvents(st, afterUlt).Any(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Additional && e.DamageElement == ElementId.Anemo && e.Amount > 0),
            "Venti Ult Crit must deal Additional Anemo damage (135% ATK).");
        Check(afterUlt.Player.Fighters[1].PowerGauge == 1, $"Venti Ult Crit must grant +1 PG to allies, got {afterUlt.Player.Fighters[1].PowerGauge}.");
        Check(afterUlt.Player.Fighters[0].PowerGauge == 2, $"Venti Ult Crit must grant +2 PG total to Venti, got {afterUlt.Player.Fighters[0].PowerGauge}.");
        Check(afterUlt.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.anemo-res"),
            "Venti Crit must inflict Anemo RES -15% debuff.");
        Check(afterUlt.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.venti.anemo-dmg"),
            "Venti Crit must grant Anemo DMG +20% buff to team.");

        // Skill 1 RemoveCard: removes normal skill first and drains PG
        var back = PassTurn(afterUlt, "venti-p2");
        back.Opponent.Hand.Clear();
        var eUlt = InjectCard(back, back.Opponent.Fighters[0], 0);
        var eSk = InjectCard(back, back.Opponent.Fighters[0], 1, 1);
        back.Opponent.Fighters[0].PowerGauge = 4;
        var s1 = InjectCard(back, back.Player.Fighters[0], 1, 1);
        var afterS1 = PlaySingle(back, s1, back.Opponent.Fighters[0].Id, "venti-s1");
        var vRm = NewEvents(back, afterS1).Where(e => e.Kind == BattleEventKind.CardRemoved && e.Message == "Card removed.").ToList();
        Check(vRm.Count == 1 && vRm[0].CardId == eSk.Id,
            "Venti S1 must remove normal skill card before Ultimate.");
        var vDrain = NewEvents(back, afterS1).FirstOrDefault(e => e.Kind == BattleEventKind.PowerGaugeChanged && e.RootActionId == s1.Id && e.TargetId == back.Opponent.Fighters[0].Id && e.Amount < 0);
        Check(vDrain != null && vDrain.Amount == -1 && vDrain.PowerGaugeAfter == 3,
            $"Venti S1 must drain 1 PG per removed card (4 -> 3), got amt={vDrain?.Amount}, after={vDrain?.PowerGaugeAfter}.");
    }

    // 3402: [Genshin Impact] Diluc
    private static void Sim_Diluc(CharacterDefinition diluc)
    {
        var weakEnemy = MakeTestFighter("d.weak", attack: 400, defense: 0, maxHealth: 200);
        var tankEnemy = MakeTestFighter("d.tank", attack: 400, defense: 0, maxHealth: 80000);
        var st = CreateBattle(new[] { diluc }, new[] { tankEnemy, weakEnemy }, playerTiers: new[] { 5 }, seed: 7002, first: TeamSide.Opponent);

        // Being hit grants Final Flame stack
        var eHit = InjectCard(st, st.Opponent.Fighters[0], 1, 1);
        var afterHit = PlaySingle(st, eHit, st.Player.Fighters[0].Id, "diluc-hit");
        Check(CountStacks(afterHit.Player.Fighters[0], "status.buff.final-flame") == 1,
            $"Diluc must gain 1 Final Flame when hit, got {CountStacks(afterHit.Player.Fighters[0], "status.buff.final-flame")}.");

        // Ult C5 grants 3 Final Flame (capped at 3) and Pyro Infused 3t + deals 30% Additional Pyro (no infinite recursion)
        var ult = InjectCard(afterHit, afterHit.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(afterHit, ult, afterHit.Opponent.Fighters[0].Id, "diluc-ult");
        Check(CountStacks(afterUlt.Player.Fighters[0], "status.buff.final-flame") == 3,
            $"Diluc Ult C5 must cap Final Flame at 3, got {CountStacks(afterUlt.Player.Fighters[0], "status.buff.final-flame")}.");
        Check(afterUlt.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.pyro-infused"),
            "Diluc Ult C5 must grant Pyro Infused.");
        var pyroAddCount = NewEvents(afterHit, afterUlt).Count(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Additional && e.DamageElement == ElementId.Pyro);
        Check(pyroAddCount >= 1 && pyroAddCount <= 2, $"Diluc Pyro card must trigger 30% Additional Pyro without infinite loop, got count={pyroAddCount}.");

        // Skill 2 (3-hit anim) triggers S2 R1 chase ONCE (CastDisallowNested prevents infinite loop -> 3 + 3 = 6 hits)
        var turn2 = PassTurn(afterUlt, "diluc-p2");
        var s2 = InjectCard(turn2, turn2.Player.Fighters[0], 2, 1);
        var afterS2 = PlaySingle(turn2, s2, turn2.Opponent.Fighters[0].Id, "diluc-s2");
        var normalHits = NewEvents(turn2, afterS2).Count(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Normal);
        Check(normalHits == 6, $"Diluc S2 (3 hits) with Final Flame must chase with 1 non-recursive S2 R1 (6 normal hit events total), got {normalHits}.");

        // Kill weak enemy in a fresh battle: Diluc heals 15% Max HP and gains permanent +25% ATK/DEF
        var stKill = CreateBattle(new[] { diluc }, new[] { MakeTestFighter("d.weak2", defense: 0, maxHealth: 200), MakeTestFighter("d.tank2", defense: 0, maxHealth: 80000) }, seed: 7099);
        var pDiluc = stKill.Player.Fighters[0];
        pDiluc.Health = pDiluc.Health / 2;
        var atkBeforeKill = StatusSystem.GetEffectiveStats(pDiluc).Attack;
        var hpBeforeKill = pDiluc.Health;
        var s1Kill = InjectCard(stKill, pDiluc, 1, 1);
        var afterKill = PlaySingle(stKill, s1Kill, stKill.Opponent.Fighters[0].Id, "diluc-kill");
        var atkAfterKill = StatusSystem.GetEffectiveStats(afterKill.Player.Fighters[0]).Attack;
        Check(atkAfterKill > atkBeforeKill, $"Diluc kill must permanently increase ATK (+25%), before={atkBeforeKill}, after={atkAfterKill}.");
        Check(afterKill.Player.Fighters[0].Health > hpBeforeKill, "Diluc kill must heal 15% Max HP.");
    }

    // 3403: [Street Fighter V] Ryu
    private static void Sim_Ryu(CharacterDefinition ryu)
    {
        var greenAlly = MakeTestFighter("ryu.green", attribute: "attribute.green", defense: 500, maxHealth: 10000);
        var greenSub = MakeTestFighter("ryu.gsub", attribute: "attribute.green", defense: 500, maxHealth: 10000);
        var enemy = MakeTestFighter("ryu.enemy", defense: 0, maxHealth: 50000);
        // Ryu in SUB slot (pos 3) still grants Green allies +15% HP/DEF-related
        var stSub = CreateBattle(new[] { greenAlly, greenSub, ryu }, new[] { enemy }, seed: 7003, playerPos: new[] { 0, 1, 3 });
        var gStats = StatusSystem.GetEffectiveStats(stSub.Player.Fighters[0]);
        Check(gStats.Defense == 575 && gStats.MaxHealth == 11500,
            $"Ryu SUB aura must grant Green allies +15% DEF/HP-related (575/11500), got {gStats.Defense}/{gStats.MaxHealth}.");

        // Active Ryu with 1 ally (2 living allies total): dealing damage grants Self -20% Damage Taken 1t + SFV buff (+20% ATK & -30% DOT taken)
        var st = CreateBattle(new[] { ryu, greenAlly }, new[] { enemy }, playerTiers: new[] { 5, 0 }, seed: 7004);
        var s2 = InjectCard(st, st.Player.Fighters[0], 2, 1);
        var afterS2 = PlaySingle(st, s2, st.Opponent.Fighters[0].Id, "ryu-s2");
        Check(afterS2.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.reduce.damage-taken"),
            "Ryu dealing damage must grant Damage Taken Reduction buff to Self.");
        Check(!afterS2.Player.Fighters[1].Statuses.Instances.Any(s => s.RecipeId == "status.reduce.damage-taken"),
            "Ryu Damage Taken Reduction buff must be Self-only (not applied to allies).");
        var ryuPol = StatusSystem.BuildDamagePolicy(afterS2.Opponent.Fighters[0], afterS2.Player.Fighters[0], DamageFamily.Normal);
        Check(ryuPol.IncomingDecreaseBp == 2000, $"Ryu with 2 living allies must gain -20% (2000 bp) Damage Taken, got {ryuPol.IncomingDecreaseBp}.");
        Check(afterS2.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.ryu.sfv-focus"),
            "Using Street Fighter V card must grant Ryu +20% ATK / -30% DOT taken buff.");

        // Ult C5 deals +12% Target Max HP Additional damage (12% of 50000 = 6000)
        var turn2 = PassTurn(afterS2, "ryu-p2");
        var ult = InjectCard(turn2, turn2.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(turn2, ult, turn2.Opponent.Fighters[0].Id, "ryu-ult");
        var maxHpEvt = NewEvents(turn2, afterUlt).FirstOrDefault(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Additional);
        Check(maxHpEvt != null && maxHpEvt.Amount >= 5500, $"Ryu Ult C5 must deal 12% Target Max HP (~6000), got {maxHpEvt?.Amount}.");
    }

    // 3404: [Xrd] Sol Badguy
    private static void Sim_SolBadguy(CharacterDefinition sol)
    {
        var redAlly = MakeTestFighter("sol.red", attribute: "attribute.red", attack: 1000);
        var blueAdvEnemy = MakeTestFighter("sol.blue", attribute: "attribute.blue", attack: 1000, defense: 0, maxHealth: 50000); // Blue beats Red (Advantage vs Sol)
        var greenDisEnemy = MakeTestFighter("sol.green", attribute: "attribute.green", attack: 1000, defense: 0, maxHealth: 50000); // Red beats Green (Disadvantage vs Sol)

        // Sol in SUB grants Red ally +10% ATK-related
        var stSub = CreateBattle(new[] { redAlly, sol }, new[] { blueAdvEnemy }, seed: 7005, playerPos: new[] { 0, 3 });
        Check(StatusSystem.GetEffectiveStats(stSub.Player.Fighters[0]).Attack == 1100,
            $"Sol SUB aura must grant Red ally +10% ATK-related (1100), got {StatusSystem.GetEffectiveStats(stSub.Player.Fighters[0]).Attack}.");

        // Sol vs Advantage (Blue) enemy: +30% Basic Stats during that hit only (does not persist after action)
        var stAdv = CreateBattle(new[] { sol }, new[] { blueAdvEnemy }, seed: 7006, first: TeamSide.Opponent);
        var solBaseAtk = StatusSystem.GetEffectiveStats(stAdv.Player.Fighters[0]).Attack;
        var blueCard = InjectCard(stAdv, stAdv.Opponent.Fighters[0], 1, 1);
        var afterBlue = PlaySingle(stAdv, blueCard, stAdv.Player.Fighters[0].Id, "sol-vs-blue");
        Check(StatusSystem.GetEffectiveStats(afterBlue.Player.Fighters[0]).Attack == solBaseAtk,
            "Sol +30% Basic Stats vs Advantage enemy must apply only for that action, not persist afterward.");

        // Sol attacking his Disadvantage attribute (Blue): +8% Target Max HP Additional damage (8% of 50000 = 4000)
        // + S1 R3 strips buffs BeforeAction and applies 3x Ignite for 3 turns AfterAction
        var stDis = CreateBattle(new[] { sol }, new[] { blueAdvEnemy }, seed: 7007);
        StatusSystem.Apply(stDis.Opponent.Fighters[0], stDis.Opponent.Fighters[0].Id, TeamSide.Opponent, new StatusRecipeDefinition
        {
            Id = "test.sol.ebuff", Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat, DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Defense, Operation = ModifierOperation.PercentOfBase, Amount = 5000 } }
        }, "eb", "init", 1);
        var s1r3 = InjectCard(stDis, stDis.Player.Fighters[0], 1, 3);
        var afterS1 = PlaySingle(stDis, s1r3, stDis.Opponent.Fighters[0].Id, "sol-s1-r3");
        Check(!afterS1.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "test.sol.ebuff"),
            "Sol S1 R3 must strip enemy buffs BeforeAction.");
        var ignites = afterS1.Opponent.Fighters[0].Statuses.Instances.Where(s => s.RecipeId == "status.debuff.ignite").ToList();
        Check(ignites.Sum(s => Math.Max(1, s.StackCount)) == 3 && ignites.All(s => s.RemainingDuration == 3),
            $"Sol S1 R3 must apply 3x Ignite for 3 turns, got count={ignites.Sum(s => Math.Max(1, s.StackCount))}, turns={string.Join(",", ignites.Select(s => s.RemainingDuration))}.");
        var addHpEvt = NewEvents(stDis, afterS1).FirstOrDefault(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Additional);
        Check(addHpEvt != null && addHpEvt.Amount >= 3500, $"Sol attacking Disadvantage (Blue) enemy must deal 8% Target Max HP (~4000), got {addHpEvt?.Amount}.");

        // Gear Strive: Moving a card (even at 5 PG) grants +4% Max HP stack without double-firing
        var turn2 = PassTurn(afterS1, "sol-p2");
        turn2.Player.Fighters[0].PowerGauge = 5;
        turn2.Player.Hand.Clear();
        var c1 = InjectCard(turn2, turn2.Player.Fighters[0], 1, 1);
        var c2 = InjectCard(turn2, turn2.Player.Fighters[0], 2, 1);
        var hpBeforeMove = StatusSystem.GetEffectiveStats(turn2.Player.Fighters[0]).MaxHealth;
        var movePlan = new TurnPlan
        {
            RequestId = "sol-move",
            ExpectedRevision = turn2.Revision,
            Actions = new List<PlannedAction>
            {
                new PlannedAction { IsMove = true, CardId = c1.Id, DestinationIndex = 1 }
            }
        };
        Check(BattleEngine.TryResolvePlan(turn2, movePlan, out var afterMove, out var mErr), $"Sol move failed: {mErr}");
        var hpAfterMove = StatusSystem.GetEffectiveStats(afterMove.Player.Fighters[0]).MaxHealth;
        Check(hpAfterMove > hpBeforeMove, $"Sol Gear Strive must trigger on CardMoved even at 5 PG (hp {hpBeforeMove} -> {hpAfterMove}).");
    }

    // 3405: [SCIII] Taki
    private static void Sim_Sc3Taki(CharacterDefinition taki)
    {
        var blue1 = MakeTestFighter("taki.b1", attribute: "attribute.blue");
        var blue2 = MakeTestFighter("taki.b2", attribute: "attribute.blue");
        var blueSub = MakeTestFighter("taki.bsub", attribute: "attribute.blue");
        var enemy = MakeTestFighter("taki.enemy", attack: 1000, defense: 0, maxHealth: 50000);
        var st = CreateBattle(new[] { taki, blue1, blue2, blueSub }, new[] { enemy }, playerTiers: new[] { 5, 0, 0, 0 }, seed: 7008, playerPos: new[] { 0, 1, 2, 3 });
        // 3 active Blue allies (Taki, blue1, blue2) -> Enemy ATK -12% (-4% per active Blue ally)
        var eAtk = StatusSystem.GetEffectiveStats(st.Opponent.Fighters[0]).Attack;
        Check(eAtk < 1000, $"Taki must reduce enemy ATK per Blue ally, got {eAtk}.");

        // Turn-start stacks +10% ATK-related per turn, capped at +50% (5 stacks)
        var cur = st;
        var atkTurn1 = StatusSystem.GetEffectiveStats(cur.Player.Fighters[0]).Attack;
        for (var i = 0; i < 6; i++)
        {
            cur = PassTurn(cur, $"taki-p-{i}");
            cur = PassTurn(cur, $"taki-e-{i}");
        }
        var atkTurn7 = StatusSystem.GetEffectiveStats(cur.Player.Fighters[0]).Attack;
        var afterOneMore = PassTurn(PassTurn(cur, "taki-p-cap"), "taki-e-cap");
        var atkTurn8 = StatusSystem.GetEffectiveStats(afterOneMore.Player.Fighters[0]).Attack;
        Check(atkTurn7 > atkTurn1 && atkTurn8 == atkTurn7,
            $"Taki full-Blue turn-start ATK-related must stack and cap at 5 stacks (+50%): t1={atkTurn1}, t7={atkTurn7}, t8={atkTurn8}.");

        // S2 Clash drains 1 target PG when Taki has 4+ orbs
        afterOneMore.Player.Fighters[0].PowerGauge = 4;
        afterOneMore.Opponent.Fighters[0].PowerGauge = 4;
        var s2 = InjectCard(afterOneMore, afterOneMore.Player.Fighters[0], 2, 1);
        var afterS2 = PlaySingle(afterOneMore, s2, afterOneMore.Opponent.Fighters[0].Id, "taki-s2");
        Check(afterS2.Opponent.Fighters[0].PowerGauge == 3, $"Taki S2 Clash must drain 1 PG at 4+ hero orbs, got {afterS2.Opponent.Fighters[0].PowerGauge}.");
    }

    // 3406: [SCIII] Sophitia
    private static void Sim_Sc3Sophitia(CharacterDefinition sophitia, CharacterDefinition setsuka)
    {
        var plainEnemy = MakeTestFighter("soph.e", attack: 1000, defense: 0, maxHealth: 50000, critChanceBp: 0, pierceBp: 0);
        var st = CreateBattle(new[] { sophitia, setsuka }, new[] { plainEnemy }, seed: 7009, first: TeamSide.Opponent);
        // Opening Soul Calibur Barrier with BaseDamageReductionBp=10000 on both SC allies + Shielded allies get +20% Damage Dealt
        Check(st.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.barrier"),
            "Sophitia must apply opening Barrier to Soul Calibur allies.");
        Check(st.Player.Fighters[1].Statuses.Instances.Any(s => s.RecipeId == "status.buff.barrier"),
            "Sophitia must apply opening Barrier to ally Setsuka (Soul Calibur).");
        var shieldedPol = StatusSystem.BuildDamagePolicy(st.Player.Fighters[1], st.Opponent.Fighters[0], DamageFamily.Normal);
        Check(shieldedPol.OutgoingIncreaseBp >= 2000, $"Shielded ally must gain +20% Damage Dealt, got {shieldedPol.OutgoingIncreaseBp}.");

        // Plain non-crit, 0-pierce hit against Barrier deals 0 damage
        var eCard = InjectCard(st, st.Opponent.Fighters[0], 1, 1);
        var afterPlain = PlaySingle(st, eCard, st.Player.Fighters[0].Id, "soph-plain");
        var pEvt = NewEvents(st, afterPlain).First(e => e.Kind == BattleEventKind.DamageApplied);
        Check(pEvt.Amount == 0, $"Sophitia Barrier (BaseDamageReductionBp=10000) must reduce plain hit to 0, got {pEvt.Amount}.");

        // Also test via BattleEngine S2: apply 2 debuffs to team, use S2 -> cleanses & grants CritDefense +60% (2 * 30%)
        StatusSystem.Remove(afterPlain.Player.Fighters[0], StatusPolarity.Buff, removeAll: true, recipeId: "status.buff.barrier");
        var pSoph = afterPlain.Player.Fighters[0];
        var pSets = afterPlain.Player.Fighters[1];
        StatusSystem.Apply(pSoph, afterPlain.Opponent.Fighters[0].Id, TeamSide.Opponent,
            StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.ignite"), "ig1", "init", 2);
        StatusSystem.Apply(pSets, afterPlain.Opponent.Fighters[0].Id, TeamSide.Opponent,
            StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.ignite"), "ig2", "init", 2);
        var cdBefore = StatusSystem.GetEffectiveStats(pSoph).CritDefenseBp;
        var s2 = InjectCard(afterPlain, pSoph, 2, 3);
        var afterS2 = PlaySingle(afterPlain, s2, pSoph.Id, "soph-s2");
        var cdAfter = StatusSystem.GetEffectiveStats(afterS2.Player.Fighters[0]).CritDefenseBp;
        Check(!afterS2.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.ignite")
              && !afterS2.Player.Fighters[1].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.ignite"),
            "Sophitia S2 must cleanse debuffs on all allies.");
        Check(cdAfter - cdBefore == 6000, $"Sophitia S2 R3 removing 2 debuffs must grant +60% (6000 bp) Crit Defense, got delta={cdAfter - cdBefore}.");
    }

    // 3407: [SCIII] Setsuka (also tests level-scaled 5k@Lv.1 -> 100k@Lv.90 cap, red UpperSlider HUD, and Disable Counter & Follow-Up!)
    private static void Sim_Sc3Setsuka(CharacterDefinition setsuka, CharacterDefinition marieRose, CharacterDefinition leifang)
    {
        // Lv.1 Setsuka: cap is 5,000, displayed as a red UpperSlider bar (not a normal StatusContainer icon)
        var st = CreateBattle(new[] { setsuka }, new[] { marieRose, leifang }, playerTiers: new[] { 5 }, playerLevels: new[] { 1 }, seed: 7010);
        var pSets = st.Player.Fighters[0];
        var calamityInst = pSets.Statuses.Instances.FirstOrDefault(s => s.RecipeId == "status.buff.setsuka-calamity");
        Check(calamityInst != null, "Setsuka must start battle with grey Calamity Dance.");
        Check(!PassiveHudResolver.ShouldDisplayInMainStatusPanel(pSets, calamityInst),
            "Calamity Dance must render in UpperSlider rather than main StatusContainer.");
        var hudLv1 = PassiveHudResolver.Build(pSets);
        Check(hudLv1.UpperBars.Count == 1 && hudLv1.UpperBars[0].MaxValue == 5000 && hudLv1.UpperBars[0].ColorHex == "#E11D48",
            $"Lv.1 Setsuka UpperSlider expected 1 red bar with MaxValue=5000, got count={hudLv1.UpperBars.Count}, max={hudLv1.UpperBars.FirstOrDefault()?.MaxValue}, color={hudLv1.UpperBars.FirstOrDefault()?.ColorHex}.");

        // Reach 5,000 cumulative damage at Lv.1 -> transforms Calamity Dance into Geisha Blade!
        var calCounter = pSets.PassiveCounters.Find(c => c.Key == "setsuka.calamity-damage");
        if (calCounter == null) pSets.PassiveCounters.Add(new PassiveCounterState { Key = "setsuka.calamity-damage", Value = 4999 });
        else calCounter.Value = 4999;
        var s2Hit = InjectCard(st, pSets, 2, 1);
        var afterThreshold = PlaySingle(st, s2Hit, st.Opponent.Fighters[1].Id, "sets-threshold-lv1");
        Check(afterThreshold.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.setsuka-geisha-blade")
              && !afterThreshold.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.setsuka-calamity"),
            "At Lv.1, reaching 5,000 cumulative damage must transform Calamity Dance into Geisha Blade.");

        // Lv.90 Setsuka: cap is 100,000 -> 50,000 must NOT transform yet, while 100,000 DOES transform!
        var st90 = CreateBattle(new[] { setsuka }, new[] { MakeTestFighter("sets.lv90.e", defense: 0, maxHealth: 200000) },
            playerTiers: new[] { 5 }, playerLevels: new[] { 90 }, seed: 70101);
        var pSets90 = st90.Player.Fighters[0];
        var hudLv90 = PassiveHudResolver.Build(pSets90);
        Check(hudLv90.UpperBars.Count == 1 && hudLv90.UpperBars[0].MaxValue == 100000,
            $"Lv.90 Setsuka UpperSlider expected MaxValue=100000, got {hudLv90.UpperBars.FirstOrDefault()?.MaxValue}.");
        pSets90.PassiveCounters.Add(new PassiveCounterState { Key = "setsuka.calamity-damage", Value = 50000 });
        var hit50k = InjectCard(st90, pSets90, 2, 1);
        var after50k = PlaySingle(st90, hit50k, st90.Opponent.Fighters[0].Id, "sets-50k-lv90");
        Check(after50k.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.setsuka-calamity")
              && !after50k.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.setsuka-geisha-blade"),
            "At Lv.90, ~50k cumulative damage must NOT transform Calamity Dance yet.");
        var p90After = after50k.Player.Fighters[0];
        var c90 = p90After.PassiveCounters.Find(c => c.Key == "setsuka.calamity-damage");
        if (c90 != null) c90.Value = 99999;
        var turn90Next = PassTurn(after50k, "sets-lv90-p2");
        var hit100k = InjectCard(turn90Next, turn90Next.Player.Fighters[0], 2, 1);
        var after100k = PlaySingle(turn90Next, hit100k, turn90Next.Opponent.Fighters[0].Id, "sets-100k-lv90");
        Check(after100k.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.setsuka-geisha-blade"),
            "At Lv.90, reaching 100,000 cumulative damage must transform Calamity Dance into Geisha Blade.");

        // Put Counter Stance on Leifang; Setsuka attacks Leifang with Geisha Blade active ->
        // Deals True Damage (ignores Defense/Shield), inflicts Disable Counter & Follow-Up at FinalHit,
        // blocking BOTH Leifang's Counter Stance AND Marie Rose's passive counter BEFORE they fire, then cycles back to Calamity Dance!
        var turn2 = PassTurn(afterThreshold, "sets-p2");
        // Give Leifang a counter stance and massive shield/defense
        var lfCounter = leifang.Skills.Single(s => s.Slot == 2).Ranks.Single(r => r.Rank == 1).Effect.StatusRecipe;
        StatusSystem.Apply(turn2.Opponent.Fighters[1], turn2.Opponent.Fighters[1].Id, TeamSide.Opponent, lfCounter, "lfst", "init", 2);
        var setsHpBefore = turn2.Player.Fighters[0].Health;
        var s1True = InjectCard(turn2, turn2.Player.Fighters[0], 1, 1);
        var afterTrue = PlaySingle(turn2, s1True, turn2.Opponent.Fighters[1].Id, "sets-true-s1");
        Check(afterTrue.Opponent.Fighters[1].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.disable-counter-followup"),
            "Geisha Blade attack must inflict Disable Counter & Follow-Up on target.");
        Check(!NewEvents(turn2, afterTrue).Any(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == turn2.Opponent.Fighters[1].Id),
            "Disable Counter & Follow-Up must block Leifang stance counter before it fires.");
        Check(afterTrue.Opponent.Fighters[1].Statuses.Instances.Any(s => s.RecipeId == "status.stance.counter"),
            "Blocked Leifang 1-trigger Counter Stance must remain unconsumed.");
        Check(afterTrue.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.setsuka-calamity")
              && !afterTrue.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.setsuka-geisha-blade"),
            "After Geisha Blade attack finishes, Setsuka must cycle back to Calamity Dance.");
        Check(NewEvents(turn2, afterTrue).Any(e => e.Kind == BattleEventKind.DamageApplied && e.DamageFamily == DamageFamily.Additional && e.Amount > 0),
            "Setsuka S1 must deal +20% Target Max HP Additional damage.");

        // Also test Geisha Blade on Ult C5 blocking Marie Rose passive counter on Marie Rose herself (give tanky HP so she survives the 780% True Damage hit)!
        var tankyMr = marieRose.Clone();
        tankyMr.BaseStats.MaxHealth = 80000;
        var stMr = CreateBattle(new[] { setsuka }, new[] { tankyMr }, playerTiers: new[] { 5 }, seed: 7011);
        var ultC5 = InjectCard(stMr, stMr.Player.Fighters[0], 0);
        var setsHpMrBefore = stMr.Player.Fighters[0].Health;
        var afterUltMr = PlaySingle(stMr, ultC5, stMr.Opponent.Fighters[0].Id, "sets-ult-mr");
        Check(afterUltMr.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.disable-counter-followup"),
            "Setsuka Ult C5 grants Geisha Blade BeforeAction and inflicts Disable Counter & Follow-Up.");
        Check(afterUltMr.Player.Fighters[0].Health == setsHpMrBefore,
            "Disable Counter & Follow-Up inflicted by Setsuka must block Marie Rose's passive counter before it fires.");
    }

    // 3408: [DOA5LR] Leifang
    private static void Sim_DoaLeifang(CharacterDefinition leifang, CharacterDefinition ayane, CharacterDefinition honoka)
    {
        var yDoaSub = MakeTestFighter("lf.ysub", attribute: "attribute.yellow", traits: new List<string> { "trait.doa" });
        var enemy = MakeTestFighter("lf.enemy", attack: 1000, defense: 0, maxHealth: 50000);
        // Full Yellow DOA team -> grants Tai' Chi at BattleStart
        var st = CreateBattle(new[] { leifang, ayane, yDoaSub }, new[] { enemy }, seed: 7012, playerPos: new[] { 0, 1, 3 });
        var pLf = st.Player.Fighters[0];
        Check(pLf.Statuses.Instances.Any(s => s.RecipeId == "status.buff.tai-chi"),
            "Full Yellow DOA team must grant Tai' Chi at BattleStart.");

        // Tai' Chi scales +5% Crit Defense per Debuff on holder
        var cd0 = StatusSystem.GetEffectiveStats(pLf).CritDefenseBp;
        var ignite = StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.ignite");
        StatusSystem.Apply(pLf, st.Opponent.Fighters[0].Id, TeamSide.Opponent, ignite, "ig1", "init", 2);
        StatusSystem.Apply(pLf, st.Opponent.Fighters[0].Id, TeamSide.Opponent,
            StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.poison"), "po1", "init", 2);
        var cd2 = StatusSystem.GetEffectiveStats(pLf).CritDefenseBp;
        Check(cd2 - cd0 == 1000, $"Tai' Chi with 2 debuffs must add +10% (1000 bp) Crit Defense, got delta={cd2 - cd0}.");

        // Dispelling Tai' Chi permanently grants +50% Pierce
        var pierceBefore = StatusSystem.GetEffectiveStats(pLf).PierceBp;
        var stripEnemy = MakeTestFighter("lf.strip", s1Effect: new EffectDefinition
        {
            Id = "lf.strip.e", Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy, CoefficientBp = 5000,
            Sequence = { new CardEffectStep { Timing = CardEffectTiming.BeforeAction, Effect = new EffectOperationDefinition { Id = "lf.rmb", Kind = EffectKind.RemoveBuffs, Target = EffectTargetScope.SelectedEnemy } } }
        });
        var stStrip = CreateBattle(new[] { leifang, ayane, yDoaSub }, new[] { stripEnemy }, seed: 7013, first: TeamSide.Opponent, playerPos: new[] { 0, 1, 3 });
        var pBefore = StatusSystem.GetEffectiveStats(stStrip.Player.Fighters[0]).PierceBp;
        var stripCard = InjectCard(stStrip, stStrip.Opponent.Fighters[0], 1, 1);
        var afterStrip = PlaySingle(stStrip, stripCard, stStrip.Player.Fighters[0].Id, "lf-taichi-strip");
        var pAfter = StatusSystem.GetEffectiveStats(afterStrip.Player.Fighters[0]).PierceBp;
        Check(pAfter - pBefore >= 5000, $"Dispelling Tai' Chi must grant permanent +50% Pierce (delta={pAfter - pBefore}).");

        // Leifang S2 1-trigger Counter Stance expires after 1 counter
        var stCnt = CreateBattle(new[] { leifang }, new[] { enemy }, seed: 7014);
        var s2 = InjectCard(stCnt, stCnt.Player.Fighters[0], 2, 1);
        var afterStance = PlaySingle(stCnt, s2, stCnt.Player.Fighters[0].Id, "lf-stance");
        Check(afterStance.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.stance.counter"),
            "Leifang S2 must apply Counter Stance.");
        var eAtk = InjectCard(afterStance, afterStance.Opponent.Fighters[0], 1, 1);
        var afterCounter = PlaySingle(afterStance, eAtk, afterStance.Player.Fighters[0].Id, "lf-counter-hit");
        Check(afterCounter.Opponent.Fighters[0].Health < 50000, "Leifang Counter Stance must counterattack.");
        Check(!afterCounter.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.stance.counter"),
            "Leifang 1-trigger Counter Stance must expire after 1 counter.");
    }

    // 3409: [DOA6] Tina
    private static void Sim_DoaTina(CharacterDefinition tina)
    {
        var blocker = MakeTestFighter("tina.blk", defense: 500, maxHealth: 60000, blockChanceBp: 10000, blockPowerBp: 5000);
        var st = CreateBattle(new[] { tina }, new[] { blocker }, playerTiers: new[] { 5 }, seed: 7015);
        var oBlk = st.Opponent.Fighters[0];
        // Give blocker 2 buffs
        StatusSystem.Apply(oBlk, oBlk.Id, TeamSide.Opponent, new StatusRecipeDefinition
        {
            Id = "test.tina.b1", Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat, DefaultDuration = 3,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Defense, Operation = ModifierOperation.PercentOfBase, Amount = 1000 } }
        }, "b1", "init", 1);
        StatusSystem.Apply(oBlk, oBlk.Id, TeamSide.Opponent, new StatusRecipeDefinition
        {
            Id = "test.tina.b2", Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat, DefaultDuration = 3,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Resistance, Operation = ModifierOperation.PercentagePoints, Amount = 1000 } }
        }, "b2", "init", 1);

        var tinaBasePierce = StatusSystem.GetEffectiveStats(st.Player.Fighters[0]).PierceBp;
        var s1 = InjectCard(st, st.Player.Fighters[0], 1, 1);
        var afterS1 = PlaySingle(st, s1, oBlk.Id, "tina-s1");
        var hitEvt = NewEvents(st, afterS1).First(e => e.Kind == BattleEventKind.DamageApplied);
        Check(!hitEvt.WasBlocked, "Tina PreventCurrentBlock must bypass 100% Block Chance.");
        var remainingBuffs = afterS1.Opponent.Fighters[0].Statuses.Instances.Count(s => s.RecipeId == "test.tina.b1" || s.RecipeId == "test.tina.b2");
        Check(remainingBuffs == 1, $"Tina BeforeAction must strip exactly 1 Buff (leaving 1 intact), remaining={remainingBuffs}.");
        // Temporary +40% Pierce (ActionEnd) must have expired after the action
        Check(StatusSystem.GetEffectiveStats(afterS1.Player.Fighters[0]).PierceBp == tinaBasePierce,
            "Tina +40% Pierce per buff stripped must last for that action only (ActionEnd).");

        // Ult C5 debuffs HP-related -25%, Resistance -30%, Defense -100% BeforeAction
        var turn2 = PassTurn(afterS1, "tina-p2");
        var ult = InjectCard(turn2, turn2.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(turn2, ult, turn2.Opponent.Fighters[0].Id, "tina-ult");
        Check(afterUlt.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.stat.hp-related"),
            "Tina Ult C5 must apply HP-related / Resistance / Defense debuff.");
        Check(StatusSystem.GetEffectiveStats(afterUlt.Opponent.Fighters[0]).Defense == 0,
            $"Tina Ult C5 -100% Defense debuff must drop target Defense to 0, got {StatusSystem.GetEffectiveStats(afterUlt.Opponent.Fighters[0]).Defense}.");
    }

    // 3410: [DOA5LR] Ayane
    private static void Sim_DoaAyane(CharacterDefinition ayane)
    {
        var attacker = MakeTestFighter("ay.atk", attack: 1000, defense: 0, maxHealth: 50000, perceptionBp: 10000);
        // Verify Ayane has +50% Evade (5000+ bp) and evades normal skills on at least 1 seed while NEVER evading Ultimate
        var evadedNormal = false;
        for (ulong seed = 7100; seed < 7120 && !evadedNormal; seed++)
        {
            var st = CreateBattle(new[] { ayane }, new[] { attacker }, seed: seed, first: TeamSide.Opponent);
            Check(StatusSystem.GetEffectiveStats(st.Player.Fighters[0]).EvadeBp >= 5000,
                $"Ayane must have >= 5000 EvadeBp, got {StatusSystem.GetEffectiveStats(st.Player.Fighters[0]).EvadeBp}.");
            var hp0 = st.Player.Fighters[0].Health;
            var eS1 = InjectCard(st, st.Opponent.Fighters[0], 1, 1);
            var after = PlaySingle(st, eS1, st.Player.Fighters[0].Id, "ay-ev-" + seed);
            if (after.Player.Fighters[0].Health == hp0) evadedNormal = true;
        }
        Check(evadedNormal, "Ayane +50% normal Evade must evade normal attacks across deterministic seeds.");

        // Ultimate NEVER evaded
        for (ulong seed = 7100; seed < 7110; seed++)
        {
            var st = CreateBattle(new[] { ayane }, new[] { attacker }, seed: seed, first: TeamSide.Opponent);
            var hp0 = st.Player.Fighters[0].Health;
            var eUlt = InjectCard(st, st.Opponent.Fighters[0], 0);
            var after = PlaySingle(st, eUlt, st.Player.Fighters[0].Id, "ay-ult-" + seed);
            Check(after.Player.Fighters[0].Health < hp0, $"Ayane normal Evade must NEVER evade Ultimate (seed={seed}).");
        }

        // Turn-start undamaged grants team +10% ATK-related 2t; S1 disables card effects except Recovery & Stance
        var st2 = CreateBattle(new[] { ayane }, new[] { attacker }, seed: 7016);
        var turn2 = PassTurn(PassTurn(st2, "ay-p1"), "ay-e1");
        Check(turn2.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.stat.attack-related"),
            "Ayane undamaged at turn start must grant team +10% ATK-related 2t.");
        var s1 = InjectCard(turn2, turn2.Player.Fighters[0], 1, 1);
        var afterS1 = PlaySingle(turn2, s1, turn2.Opponent.Fighters[0].Id, "ay-s1");
        Check(afterS1.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.disable.card-effect"),
            "Ayane S1 must inflict Disable Card Effect (except Recovery & Stance).");
    }

    // 3411: [DOA5LR] Nyotengyu
    private static void Sim_DoaNyotengyu(CharacterDefinition nyotengyu, CharacterDefinition sophitia)
    {
        var enemy = MakeTestFighter("nyo.enemy", attack: 800, defense: 0, maxHealth: 80000);
        var st = CreateBattle(new[] { nyotengyu }, new[] { enemy, sophitia }, playerTiers: new[] { 5 }, seed: 7017);
        var pNyo = st.Player.Fighters[0];

        // Immune to Bleed
        var bleed = StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.bleed");
        StatusSystem.Apply(pNyo, st.Opponent.Fighters[0].Id, TeamSide.Opponent, bleed, "bl1", "init", 2);
        Check(!pNyo.Statuses.Instances.Any(s => s.RecipeId == "status.debuff.bleed"),
            "Nyotengyu must be immune to Bleed.");

        // Ult applies Tengu's Poison (disables Rank 2/3)
        var ult = InjectCard(st, pNyo, 0);
        var afterUlt = PlaySingle(st, ult, st.Opponent.Fighters[0].Id, "nyo-ult");
        var poisoned = afterUlt.Opponent.Fighters[0];
        Check(poisoned.Statuses.Instances.Any(s => s.RecipeId == "status.debuff.tengu-poison"),
            "Nyotengyu Ult must apply Tengu's Poison.");
        Check(StatusSystem.IsCardUseBlocked(poisoned, CardCategory.Attack, 2, false)
              && StatusSystem.IsCardUseBlocked(poisoned, CardCategory.Attack, 3, false)
              && !StatusSystem.IsCardUseBlocked(poisoned, CardCategory.Attack, 1, false),
            "Tengu's Poison must disable Rank 2 and Rank 3 cards while allowing Rank 1.");

        // Case A: Cleanse triggers 300% Nyotengyu ATK Additional damage!
        var hpBeforeCleanse = poisoned.Health;
        var cleanseCard = InjectCard(afterUlt, afterUlt.Opponent.Fighters[1], 2, 1); // Sophitia S2 cleanses all allies
        var afterCleanse = PlaySingle(afterUlt, cleanseCard, afterUlt.Opponent.Fighters[1].Id, "nyo-cleanse-burst");
        Check(afterCleanse.Opponent.Fighters[0].Health < hpBeforeCleanse,
            $"Tengu's Poison must trigger 300% Nyotengyu ATK burst on Cleanse (HP {hpBeforeCleanse} -> {afterCleanse.Opponent.Fighters[0].Health}).");

        // Case B: Natural expiry ALSO triggers 300% Nyotengyu ATK Additional damage!
        var stExp = CreateBattle(new[] { nyotengyu }, new[] { enemy }, playerTiers: new[] { 5 }, seed: 7018);
        var ult2 = InjectCard(stExp, stExp.Player.Fighters[0], 0);
        var cur = PlaySingle(stExp, ult2, stExp.Opponent.Fighters[0].Id, "nyo-ult2");
        var hpAfterUlt2 = cur.Opponent.Fighters[0].Health;
        // Pass 2 opponent turns so 2-turn TargetTurnEnd Tengu's Poison expires naturally
        cur = PassTurn(cur, "nyo-exp-e1");
        cur = PassTurn(cur, "nyo-exp-p2");
        cur = PassTurn(cur, "nyo-exp-e2");
        Check(cur.Opponent.Fighters[0].Health < hpAfterUlt2,
            $"Tengu's Poison must also trigger 300% Nyotengyu ATK burst on natural expiry (HP {hpAfterUlt2} -> {cur.Opponent.Fighters[0].Health}).");
    }

    // 3412: [DOA5LR] Honoka
    private static void Sim_DoaHonoka(CharacterDefinition honoka)
    {
        var weakEnemy = MakeTestFighter("hon.weak", attack: 500, defense: 0, maxHealth: 1500);
        var st = CreateBattle(new[] { honoka }, new[] { weakEnemy }, playerTiers: new[] { 5 }, seed: 7019);
        var pHon = st.Player.Fighters[0];
        StatusSystem.Apply(pHon, st.Opponent.Fighters[0].Id, TeamSide.Opponent,
            StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.ignite"), "ig1", "init", 2);

        // Using Skill 1 triggers BeforeAction cleanse + Additional Damage Immunity + +30% ATK 2t
        var s1 = InjectCard(st, pHon, 1, 1);
        var afterS1 = PlaySingle(st, s1, st.Opponent.Fighters[0].Id, "hon-s1");
        Check(!afterS1.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.debuff.ignite"),
            "Honoka S1 passive must cleanse self BeforeAction.");
        Check(afterS1.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.honoka.s1-guard"),
            "Honoka S1 passive must grant Additional Damage Immunity & +30% ATK.");

        // Ult kill heals self 100% of damage dealt
        var stKill = CreateBattle(new[] { honoka }, new[] { MakeTestFighter("hon.kill", defense: 0, maxHealth: 2000) }, playerTiers: new[] { 5 }, seed: 7020);
        stKill.Player.Fighters[0].Health = 1000;
        var ult = InjectCard(stKill, stKill.Player.Fighters[0], 0);
        var afterUlt = PlaySingle(stKill, ult, stKill.Opponent.Fighters[0].Id, "hon-ult-kill");
        Check(afterUlt.Opponent.Fighters[0].Health == 0, "Honoka Ult must defeat weak target.");
        Check(afterUlt.Player.Fighters[0].Health >= 3000,
            $"Honoka Ult kill must heal self for 100% of damage dealt (1000 -> >=3000), got {afterUlt.Player.Fighters[0].Health}.");
    }

    // 3413: [DOA5LR] Marie Rose
    private static void Sim_DoaMarieRose(CharacterDefinition marieRose, CharacterDefinition kasumi)
    {
        var aoeEnemy = MakeTestFighter("mr.aoe", attack: 500, defense: 0, maxHealth: 80000,
            s1Effect: new EffectDefinition { Id = "mr.aoe.e", Kind = EffectKind.Damage, Target = EffectTargetScope.AllEnemies, CoefficientBp = 10000 });
        var st = CreateBattle(new[] { marieRose, kasumi }, new[] { aoeEnemy }, seed: 7021, first: TeamSide.Opponent);

        // Enemy AOE hits both Marie Rose and Kasumi -> OncePerRootAction ensures Marie Rose counters EXACTLY ONCE!
        var s1Hits = Math.Max(1, marieRose.Skills.Single(s => s.Slot == 1).Ranks.Single(r => r.Rank == 1).Effect.DamageHitCount);
        var defBefore = StatusSystem.GetEffectiveStats(st.Player.Fighters[0]).Defense;
        var aoe1 = InjectCard(st, st.Opponent.Fighters[0], 1, 1);
        var afterAoe1 = PlaySingle(st, aoe1, st.Player.Fighters[0].Id, "mr-aoe-1");
        var counterHits = NewEvents(st, afterAoe1).Count(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == st.Player.Fighters[0].Id);
        Check(counterHits == s1Hits, $"Marie Rose must counter ONCE (S1 {s1Hits}-hit) per enemy AOE attack (OncePerRootAction), got {counterHits} hit events.");
        Check(afterAoe1.Opponent.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.increase.damage-taken"),
            "Marie Rose passive must inflict +10% Damage Taken on attacker.");
        Check(StatusSystem.GetEffectiveStats(afterAoe1.Player.Fighters[0]).Defense > defBefore,
            "Marie Rose passive must grant permanent +5% DEF-related on counter.");

        // Cap at 3 triggers per enemy turn: 3-fighter enemy team (ActionBudget = 3) where action 1 also triggers a follow-up cast -> 4 enemy attacks in 1 turn, Marie Rose caps at 3 counters (6 hits)!
        var aoeChase = MakeTestFighter("mr.chase", attack: 400, defense: 0, maxHealth: 80000,
            s1Effect: new EffectDefinition
            {
                Id = "mr.chase.s1", Kind = EffectKind.Damage, Target = EffectTargetScope.AllEnemies, CoefficientBp = 10000,
                Sequence =
                {
                    new CardEffectStep
                    {
                        Timing = CardEffectTiming.AfterAction,
                        Effect = new EffectOperationDefinition
                        {
                            Id = "mr.chase.fu", Kind = EffectKind.CastAbility, Target = EffectTargetScope.SelectedEnemy,
                            CastMode = CastAbilityMode.OwnSkill, CastSkillSlot = 2, CastCardRank = 1, CastDisallowNested = true
                        }
                    }
                }
            },
            s2Effect: new EffectDefinition { Id = "mr.chase.s2", Kind = EffectKind.Damage, Target = EffectTargetScope.SelectedEnemy, CoefficientBp = 10000 });
        var aoe2 = MakeTestFighter("mr.aoe2", attack: 400, defense: 0, maxHealth: 80000);
        var aoe3 = MakeTestFighter("mr.aoe3", attack: 400, defense: 0, maxHealth: 80000);
        var stCap = CreateBattle(new[] { marieRose, kasumi }, new[] { aoeChase, aoe2, aoe3 }, seed: 7022, first: TeamSide.Opponent);
        var c1 = InjectCard(stCap, stCap.Opponent.Fighters[0], 1, 1); // fires S1 + follow-up S2 (2 attacks)
        var c2 = InjectCard(stCap, stCap.Opponent.Fighters[1], 1, 1); // attack 3
        var c3 = InjectCard(stCap, stCap.Opponent.Fighters[2], 1, 1); // attack 4 (should NOT trigger Marie Rose!)
        var threePlan = new TurnPlan
        {
            RequestId = "mr-cap-3-of-4",
            ExpectedRevision = stCap.Revision,
            Actions = new List<PlannedAction>
            {
                new PlannedAction { CardId = c1.Id, TargetFighterId = stCap.Player.Fighters[0].Id },
                new PlannedAction { CardId = c2.Id, TargetFighterId = stCap.Player.Fighters[0].Id },
                new PlannedAction { CardId = c3.Id, TargetFighterId = stCap.Player.Fighters[0].Id }
            }
        };
        Check(BattleEngine.TryResolvePlan(stCap, threePlan, out var afterThree, out var err3), $"Marie Rose 4-attack cap test failed: {err3}");
        var totalCounters = NewEvents(stCap, afterThree).Count(e => e.Kind == BattleEventKind.DamageApplied && e.SourceId == stCap.Player.Fighters[0].Id);
        var evSummary = string.Join(" | ", NewEvents(stCap, afterThree)
            .Where(e => e.Kind == BattleEventKind.CardPlayed || e.Kind == BattleEventKind.CounterStarted || e.Kind == BattleEventKind.DamageApplied || e.Kind == BattleEventKind.PassiveTriggered)
            .Select(e => $"{e.Kind}:{e.SourceId}->{e.TargetId}({e.CardId},{e.Amount},{e.Message})"));
        Check(totalCounters == s1Hits * 3, $"Marie Rose must cap at 3 counters ({s1Hits * 3} hits) across 4 enemy attacks in one turn, got {totalCounters}. Events: {evSummary}");
        var react = marieRose.Passive.Reactions.Single(r => r.Id == "marie-rose-enemy-turn-counter");
        Check(react.EnemyTeamTurnOnly && react.ExcludeCounter && react.OncePerRootAction && react.MaximumActivations == 3,
            "Marie Rose passive must enforce EnemyTeamTurnOnly, ExcludeCounter, OncePerRootAction, and MaximumActivations=3.");
    }

    // 3414: [DOA4] Kasumi
    private static void Sim_DoaKasumi(CharacterDefinition kasumi, CharacterDefinition ayane)
    {
        Check(kasumi.FamilyId == "family.doa-kasumi", $"DOA4 Kasumi must use distinct FamilyId family.doa-kasumi, got {kasumi.FamilyId}.");
        var enemy = MakeTestFighter("kas.enemy", defense: 0, maxHealth: 50000);
        // Active Kasumi gets +30% self + +15% DOA team = +45% Damage Dealt; SUB Kasumi gives Ayane +15% Damage Dealt
        var st = CreateBattle(new[] { ayane, kasumi }, new[] { enemy }, seed: 7023, playerPos: new[] { 0, 3 });
        var ayPol = StatusSystem.BuildDamagePolicy(st.Player.Fighters[0], st.Opponent.Fighters[0], DamageFamily.Normal);
        Check(ayPol.OutgoingIncreaseBp == 1500, $"Kasumi SUB aura must grant DOA ally +15% Damage Dealt, got {ayPol.OutgoingIncreaseBp}.");

        var stAct = CreateBattle(new[] { kasumi }, new[] { enemy }, seed: 7024);
        var kasPol = StatusSystem.BuildDamagePolicy(stAct.Player.Fighters[0], stAct.Opponent.Fighters[0], DamageFamily.Normal);
        Check(kasPol.OutgoingIncreaseBp == 4500, $"Active Kasumi must have +45% (+30% self + +15% DOA) Damage Dealt, got {kasPol.OutgoingIncreaseBp}.");
    }

    // DOA Side Status Passive HUD (Red=ATK, Yellow=DEF, Green=HP; starts 1/1/1, shifts dynamically when stats are reduced)
    private static void Sim_DoaStatRedistributionHud(CharacterDefinition ayane)
    {
        var enemy = MakeTestFighter("doa.hud.enemy", attack: 500, defense: 0, maxHealth: 50000);
        var st = CreateBattle(new[] { ayane }, new[] { enemy }, seed: 70241);
        var fighter = st.Player.Fighters[0];

        Check(!fighter.Statuses.Instances.Any(s => s.RecipeId == "status.buff.doa-stat"),
            "DOA stat redistribution must render in SideVertical HUD instead of legacy status.buff.doa-stat.");

        var hudStart = PassiveHudResolver.Build(fighter);
        Check(hudStart.SideIndicators.Count == 3, $"DOA fighter expected 3 SideVertical indicators (ATK/DEF/HP), got {hudStart.SideIndicators.Count}.");
        var atk0 = hudStart.SideIndicators[0];
        var def0 = hudStart.SideIndicators[1];
        var hp0 = hudStart.SideIndicators[2];
        Check(atk0.ColorHex == "#EF4444" && atk0.Amount == 1 &&
              def0.ColorHex == "#EAB308" && def0.Amount == 1 &&
              hp0.ColorHex == "#22C55E" && hp0.Amount == 1,
            $"DOA initial SideVertical indicators expected Red ATK=1 / Yellow DEF=1 / Green HP=1, got {atk0.ColorHex}:{atk0.Amount}, {def0.ColorHex}:{def0.Amount}, {hp0.ColorHex}:{hp0.Amount}.");

        // Reduce ATK -> DOA redistribution shifts units to fill ATK (e.g. ATK increases above 1 while budget stays 3!)
        var atkDown = new StatusRecipeDefinition
        {
            Id = "test.atk-down-30", NameKey = "ATK Down", Polarity = StatusPolarity.Debuff,
            DurationClock = StatusDurationClock.TargetTurnEnd, DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Attack, Operation = ModifierOperation.PercentOfBase, Amount = -3000 } }
        };
        StatusSystem.Apply(fighter, enemy.Id, TeamSide.Opponent, atkDown, "atk-dn", "init", 2);
        CharacterPassiveRuntime.Refresh(st);

        var hudAfter = PassiveHudResolver.Build(fighter);
        var atk1 = hudAfter.SideIndicators[0].Amount;
        var def1 = hudAfter.SideIndicators[1].Amount;
        var hp1 = hudAfter.SideIndicators[2].Amount;
        Check(atk1 > 1 && atk1 + def1 + hp1 == 3,
            $"DOA redistribution under -30% ATK must shift units into ATK (total 3), got ATK={atk1}, DEF={def1}, HP={hp1}.");
    }

    // Per-Rank Card Targeting Override (e.g., R1 buffs SelectedAlly -> R2 overrides to AllAllies)
    private static void Sim_PerRankCardTargetOverride()
    {
        var atkBuff = new StatusRecipeDefinition
        {
            Id = "status.increase.attack", NameKey = "Attack Up", Polarity = StatusPolarity.Buff,
            DurationClock = StatusDurationClock.TargetTurnEnd, DefaultDuration = 2,
            Modifiers = { new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Attack, Operation = ModifierOperation.PercentOfBase, Amount = 2000 } }
        };
        var buffer = MakeTestFighter("sim.override.buf", attack: 1000, maxHealth: 20000);
        var skill = buffer.Skills.Single(s => s.Slot == 1);
        skill.Category = CardCategory.Buff;
        skill.TargetScope = EffectTargetScope.SelectedAlly;
        skill.Ranks.Clear();
        skill.Ranks.Add(new SkillRankDefinition
        {
            Rank = 1,
            HasCardKind = true, Category = CardCategory.Buff,
            HasTargetOverride = false, TargetScope = EffectTargetScope.SelectedAlly,
            Effect = new EffectDefinition
            {
                Id = "ovr.r1", Kind = EffectKind.ApplyStatus, Target = EffectTargetScope.SelectedAlly,
                StatusRecipe = atkBuff.Clone(), StatusDurationOverride = 2, StatusPotencyBp = 2000
            }
        });
        skill.Ranks.Add(new SkillRankDefinition
        {
            Rank = 2,
            HasCardKind = true, Category = CardCategory.Buff,
            HasTargetOverride = true, TargetScope = EffectTargetScope.AllAllies,
            Effect = new EffectDefinition
            {
                Id = "ovr.r2", Kind = EffectKind.ApplyStatus, Target = EffectTargetScope.AllAllies,
                StatusRecipe = atkBuff.Clone(), StatusDurationOverride = 2, StatusPotencyBp = 3000
            }
        });
        skill.Ranks.Add(new SkillRankDefinition
        {
            Rank = 3,
            HasCardKind = true, Category = CardCategory.Buff,
            HasTargetOverride = true, TargetScope = EffectTargetScope.AllAllies,
            Effect = new EffectDefinition
            {
                Id = "ovr.r3", Kind = EffectKind.ApplyStatus, Target = EffectTargetScope.AllAllies,
                StatusRecipe = atkBuff.Clone(), StatusDurationOverride = 3, StatusPotencyBp = 4500
            }
        });

        // ApplySharedSkillSettings MUST preserve R2/R3 target overrides while keeping R1 synced to SelectedAlly!
        CardRules.ApplySharedSkillSettings(skill);
        Check(CardRules.ResolveTargetScope(skill, skill.Ranks[0]) == EffectTargetScope.SelectedAlly,
            "Rank 1 without override must inherit skill TargetScope (SelectedAlly).");
        Check(CardRules.ResolveTargetScope(skill, skill.Ranks[1]) == EffectTargetScope.AllAllies,
            "Rank 2 with HasTargetOverride=true must preserve AllAllies target scope.");

        var ally2 = MakeTestFighter("sim.override.a2", attack: 1000, maxHealth: 20000);
        var enemy = MakeTestFighter("sim.override.e", attack: 500, maxHealth: 30000);
        var st = CreateBattle(new[] { buffer, ally2 }, new[] { enemy }, seed: 70242);

        // R1 buffs ONLY the selected ally (ally2), NOT buffer!
        var r1Card = InjectCard(st, st.Player.Fighters[0], 1, 1);
        Check(r1Card.TargetScope == EffectTargetScope.SelectedAlly, "R1 card TargetScope must be SelectedAlly.");
        var afterR1 = PlaySingle(st, r1Card, st.Player.Fighters[1].Id, "ovr-r1-play");
        Check(afterR1.Player.Fighters[1].Statuses.Instances.Any(s => s.RecipeId == "status.increase.attack")
              && !afterR1.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.increase.attack"),
            "R1 buff (SelectedAlly) must buff only the chosen ally.");

        // Ranking up R1 -> R2 via RefreshCardKind MUST dynamically switch card.TargetScope to AllAllies and buff BOTH allies!
        var st2 = CreateBattle(new[] { buffer, ally2 }, new[] { enemy }, seed: 70243);
        var cardToUpgrade = InjectCard(st2, st2.Player.Fighters[0], 1, 1);
        cardToUpgrade.Rank = 2;
        CardRules.RefreshCardKind(cardToUpgrade, st2.Player.Fighters[0].Definition);
        Check(cardToUpgrade.TargetScope == EffectTargetScope.AllAllies,
            "Ranking up a card to R2 with HasTargetOverride=true must update card.TargetScope to AllAllies.");
        var afterR2 = PlaySingle(st2, cardToUpgrade, st2.Player.Fighters[0].Id, "ovr-r2-play");
        Check(afterR2.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.increase.attack")
              && afterR2.Player.Fighters[1].Statuses.Instances.Any(s => s.RecipeId == "status.increase.attack"),
            "R2 buff (AllAllies override) must buff ALL living allies.");
    }

    // 3415: K'9999 2001
    private static void Sim_K9999(CharacterDefinition k9999)
    {
        var e1 = MakeTestFighter("k9.e1", defense: 500, maxHealth: 50000);
        var e2 = MakeTestFighter("k9.e2", defense: 500, maxHealth: 50000);
        var st = CreateBattle(new[] { k9999 }, new[] { e1, e2 }, seed: 7025);

        // Turn 1 start (no debuffs on K'9999): applies 1x Ignite for 3 turns to ALL enemies!
        Check(CountStacks(st.Opponent.Fighters[0], "status.debuff.ignite") == 1
              && CountStacks(st.Opponent.Fighters[1], "status.debuff.ignite") == 1,
            "K'9999 turn start (no debuffs) must apply 1x Ignite to all enemies.");
        Check(st.Opponent.Fighters[0].Statuses.Instances.Single(s => s.RecipeId == "status.debuff.ignite").RemainingDuration == 3,
            "K'9999 turn-start Ignite must last 3 turns.");

        // Add 2 more Ignite stacks on e1 (total 3 stacks), then play S1 R1 ->
        // Consumes all 3 Ignite stacks, grants stackable +15% ATK-related 4t, and applies -15% DEF-related (3 * -5%) 3t!
        var ignite = StandardEffectDatabase.CreateStatusRecipes().Single(r => r.Id == "status.debuff.ignite");
        StatusSystem.Apply(st.Opponent.Fighters[0], st.Player.Fighters[0].Id, TeamSide.Player, ignite, "ig2", "init", 3);
        StatusSystem.Apply(st.Opponent.Fighters[0], st.Player.Fighters[0].Id, TeamSide.Player, ignite, "ig3", "init", 3);
        var e1DefBefore = StatusSystem.GetEffectiveStats(st.Opponent.Fighters[0]).Defense;
        var s1 = InjectCard(st, st.Player.Fighters[0], 1, 1);
        var afterS1 = PlaySingle(st, s1, st.Opponent.Fighters[0].Id, "k9-s1");
        Check(CountStacks(afterS1.Opponent.Fighters[0], "status.debuff.ignite") == 0,
            "K'9999 S1 must consume all Ignite stacks on target.");
        Check(afterS1.Player.Fighters[0].Statuses.Instances.Any(s => s.RecipeId == "status.buff.stat.attack-related" && s.RemainingDuration == 4),
            "K'9999 S1 must grant +15% ATK-related for 4 turns.");
        var e1DefAfter = StatusSystem.GetEffectiveStats(afterS1.Opponent.Fighters[0]).Defense;
        Check(e1DefAfter == 425, $"K'9999 S1 consuming 3 Ignites must apply -15% DEF-related (500 -> 425), got {e1DefAfter} (before={e1DefBefore}).");

        // Full gauge (+20% damage + 30% Max HP heal at turn start)
        var turn2 = PassTurn(afterS1, "k9-e1-pass");
        turn2.Player.Fighters[0].PowerGauge = 5;
        turn2.Player.Fighters[0].Health = 1000;
        var turn3 = PassTurn(PassTurn(turn2, "k9-p2-pass"), "k9-e2-pass");
        var kPol = StatusSystem.BuildDamagePolicy(turn3.Player.Fighters[0], turn3.Opponent.Fighters[0], DamageFamily.Normal);
        Check(kPol.OutgoingIncreaseBp >= 5000, $"K'9999 at full gauge must have +50% (+30% base + +20% full gauge) Damage Dealt, got {kPol.OutgoingIncreaseBp}.");
        Check(turn3.Player.Fighters[0].Health > 1000, $"K'9999 full-gauge turn start must heal 30% Max HP, got {turn3.Player.Fighters[0].Health}.");
    }
}
