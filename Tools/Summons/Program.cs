using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Deliberately targets these three five-asset packages only. No Unity roster rebuild,
// object references, artwork fields, GUIDs or source text are rewritten. The focused
// Fischl repair also patches its embedded Studio rule to survive save/reopen.
var root = Path.GetFullPath(args.FirstOrDefault(argument => !argument.StartsWith("--")) ?? Directory.GetCurrentDirectory());
var check = args.Contains("--check");
var passivesOnly = args.Contains("--passives-only");
var repairFischl = args.Contains("--repair-fischl-reaction");
var folder = Path.Combine(root, "Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact");
var pending = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
foreach (var slug in repairFischl ? new[] { "fischl" } : passivesOnly ? new[] { "fischl", "xiangling" } : new[] { "fischl", "xiangling", "ningguang" })
{
    var metadataPath = Path.Combine(folder, slug + ".asset");
    var metadataText = File.ReadAllText(metadataPath);
    var character = Read<CharacterDefinition>(metadataText, "studioMetadataJson");
    if (character.Id != "fighter.pre-release." + slug) throw new InvalidDataException("Unexpected character: " + metadataPath);
    character.Skills = new List<SkillDefinition>();
    var packageFiles = new Dictionary<int, (string path, string text)>();
    foreach (var slot in new[] { 1, 2 })
    {
        var path = Path.Combine(folder, slug + "_skilldata" + slot + ".asset");
        var text = File.ReadAllText(path);
        packageFiles.Add(slot, (path, text));
        character.Skills.Add(Read<SkillDefinition>(text, "studioDefinitionJson"));
    }
    var ultimatePath = Path.Combine(folder, slug + "_ultdata1.asset");
    var ultimateText = File.ReadAllText(ultimatePath);
    character.UltimateTiers = Read<List<UltimateTierDefinition>>(ultimateText, "studioDefinitionJson");
    var passivePath = Path.Combine(folder, slug + "_Passive.asset");
    var passiveText = File.ReadAllText(passivePath);
    character.Passive = Read<PassiveDefinition>(passiveText, "studioDefinitionJson");
    if (repairFischl)
    {
        const string ruleId = "fighter.pre-release.fischl.passive.oz-electro-reaction";
        var passive = Read<JObject>(passiveText, "studioDefinitionJson");
        var originalPassive = passive.DeepClone();
        var reaction = passive["Reactions"]!.OfType<JObject>().Single(r => (string?)r["Id"] == ruleId);
        RepairOzConditionAndDamage(reaction);
        var authoring = Read<JObject>(metadataText, "studioAuthoringJson");
        var originalAuthoring = authoring.DeepClone();
        var rule = authoring["Rules"]!.OfType<JObject>().Single(r => (string?)r["Id"] == ruleId);
        RepairOzConditionAndDamage(rule);
        var conditions = authoring["Conditions"]!.OfType<JObject>().ToDictionary(c => (string)c["Id"]!);
        var actions = authoring["Actions"]!.OfType<JObject>().ToDictionary(a => (string)a["Id"]!);
        var visited = new HashSet<string>();
        void RepairCondition(string? id)
        {
            if (id == null || !visited.Add("condition:" + id) || !conditions.TryGetValue(id, out var condition)) return;
            RepairOzConditionAndDamage(condition);
            foreach (var child in condition["Children"] ?? new JArray()) RepairCondition((string?)child);
        }
        void RepairAction(string? id)
        {
            if (id == null || !visited.Add("action:" + id) || !actions.TryGetValue(id, out var action)) return;
            RepairOzConditionAndDamage(action);
            RepairCondition((string?)action["ConditionRootId"]);
            foreach (var child in (action["Children"] ?? new JArray()).Concat(action["ElseChildren"] ?? new JArray())) RepairAction((string?)child);
        }
        RepairCondition((string?)rule["ConditionRootId"]);
        RepairAction((string?)rule["ActionRootId"]);
        character.Passive = SnapshotJson.Deserialize<PassiveDefinition>(passive.ToString());
        var repairedDocument = SnapshotJson.Deserialize<StudioDocument>(authoring.ToString());
        repairedDocument.LegacyCharacter = character.Clone();
        repairedDocument.AuthoredCharacter = StudioPassiveEditing.RemoveGenerated(character, repairedDocument);
        var library = Read<DescriptionLibrary>(metadataText, "studioLibraryJson");
        StudioPassiveEditing.Normalize(repairedDocument); StudioPassiveEditing.ImportReactions(repairedDocument, library);
        var repairedCompilation = StudioCompiler.Compile(repairedDocument, library);
        if (!repairedCompilation.Success) throw new InvalidDataException(string.Join("; ", repairedCompilation.Diagnostics));
        // Unity rewrites quoted/wrapped YAML on save. Compare the JSON semantics so a
        // successful native save is not reported as a regression due to formatting.
        pending.Add(passivePath, JToken.DeepEquals(originalPassive, passive) ? passiveText : Replace(passiveText, "studioDefinitionJson", passive));
        pending.Add(metadataPath, JToken.DeepEquals(originalAuthoring, authoring) ? metadataText : Replace(metadataText, "studioAuthoringJson", authoring));
        continue;
    }
    if (passivesOnly)
    {
        // Keep current authoring, values and availability. Replace only the passive mechanics
        // previously embedded in Guoba/Oz, plus Xiangling's opening-status approximation.
        var template = character.Clone();
        GenshinSummonKits.Upgrade(template);
        foreach (var aura in template.Passive.Auras.Where(a => !a.Id.EndsWith(".mondstadt-attack")))
        {
            character.Passive.Auras.RemoveAll(a => a.Id == aura.Id);
            character.Passive.Auras.Add(aura);
        }
        character.Passive.Reactions.RemoveAll(r => r.Id == "fighter.pre-release.xiangling.status.passive-pyro.opening");
        foreach (var reaction in template.Passive.Reactions)
        {
            character.Passive.Reactions.RemoveAll(r => r.Id == reaction.Id);
            character.Passive.Reactions.Add(reaction);
        }
        foreach (var skill in character.Skills)
        {
            var file = packageFiles[skill.Slot];
            var cleaned = CleanSummonPassivePayload(Read<JObject>(file.text, "studioDefinitionJson"));
            if (cleaned) pending.Add(file.path, Replace(file.text, "studioDefinitionJson", ReadCleaned<SkillDefinition>(file.text)));
        }
        var ultimate = Read<JArray>(ultimateText, "studioDefinitionJson");
        if (CleanSummonPassivePayload(ultimate))
            pending.Add(ultimatePath, Replace(ultimateText, "studioDefinitionJson", SnapshotJson.Deserialize<List<UltimateTierDefinition>>(ultimate.ToString())));
        pending.Add(passivePath, Replace(passiveText, "studioDefinitionJson", character.Passive));
        if (PassiveRuleValidator.Validate(character.Passive).Count != 0)
            throw new InvalidDataException("Invalid migrated passive: " + slug);
        continue;
    }
    GenshinSummonKits.Upgrade(character);
    foreach (var skill in character.Skills)
    {
        var file = packageFiles[skill.Slot];
        pending.Add(file.path, Replace(file.text, "studioDefinitionJson", skill));
    }
    pending.Add(ultimatePath, Replace(ultimateText, "studioDefinitionJson", character.UltimateTiers));
    pending.Add(passivePath, Replace(passiveText, "studioDefinitionJson", character.Passive));

    // Metadata intentionally owns no native card/passive graph. Preserve that separation.
    var metadata = Read<CharacterDefinition>(metadataText, "studioMetadataJson");
    metadata.ReviewNotes = character.ReviewNotes;
    pending.Add(metadataPath, Replace(metadataText, "studioMetadataJson", metadata));

    // Validate the actual persisted package before any file is written. Reopening a native
    // Studio package reattaches these native definitions to its saved authoring document.
    var document = StudioDocumentService.ImportCharacter(character);
    var compiled = StudioCompiler.Compile(document, DescriptionLibrary.CreateOpeningGaugeLibrary());
    var errors = compiled.Diagnostics.Where(diagnostic => diagnostic.Severity == StudioDiagnosticSeverity.Error).ToList();
    if (errors.Count != 0) throw new InvalidDataException(slug + ": " + string.Join("; ", errors));
}

var changed = pending.Where(item => File.ReadAllText(item.Key) != item.Value).ToList();
foreach (var item in changed)
{
    if (!check) File.WriteAllText(item.Key, item.Value, new UTF8Encoding(false));
    Console.WriteLine((check ? "Needs migration: " : "Migrated: ") + Path.GetRelativePath(root, item.Key));
}
Console.WriteLine($"{(check ? "Check" : "Migration")} complete: {changed.Count} of {pending.Count} targeted files differ.");
Environment.ExitCode = check && changed.Count != 0 ? 1 : 0;

static void RepairOzConditionAndDamage(JObject root)
{
    foreach (var node in new[] { root }.Concat(root.Descendants().OfType<JObject>()))
    {
        if ((string?)node["Tag"] == "summon.oz")
        {
            node["Kind"] = (int)EffectConditionKind.TargetHasStatusTag;
            node["Subject"] = (int)ConditionSubject.Owner;
        }
        if (node["Damage"] is not JObject damage || (int?)damage["Family"] != (int)DamageFamily.Additional ||
            (int?)damage["DamageElement"] != (int)ElementId.Electro) continue;
        var profile = damage["Profile"] as JObject ?? JObject.FromObject(new DamageProfileDefinition { Id = "fighter.pre-release.fischl.passive.electro-additional" });
        profile["BypassDefense"] = true; profile["BypassResistance"] = true;
        damage["Profile"] = profile;
        damage["ActingEntityKey"] = GenshinSummonKits.OzId;
        damage["CannotCrit"] = true; damage["CannotBlock"] = true;
    }
}

static T ReadCleaned<T>(string text)
{
    var graph = Read<JObject>(text, "studioDefinitionJson");
    CleanSummonPassivePayload(graph);
    return SnapshotJson.Deserialize<T>(graph.ToString())!;
}

static bool CleanSummonPassivePayload(JToken graph)
{
    var changed = false;
    foreach (var entity in ((JContainer)graph).Descendants().OfType<JObject>())
    {
        if ((string?)entity["Id"] == GenshinSummonKits.GuobaId || (string?)entity["PresentationKey"] == GenshinSummonKits.GuobaId)
        {
            foreach (var field in new[] { "Auras", "OnHitStatuses" })
                if (entity[field] is JArray list && list.Count > 0) { entity[field] = new JArray(); changed = true; }
            if ((int?)entity["AttackCoefficientPerDotDealtBp"] != 0)
            { entity["AttackCoefficientPerDotDealtBp"] = 0; changed = true; }
        }
        if (((string?)entity["Id"] == GenshinSummonKits.OzId || (string?)entity["PresentationKey"] == GenshinSummonKits.OzId) &&
            entity["ReactionFollowUp"] != null && entity["ReactionFollowUp"]!.Type != JTokenType.Null)
        { entity["ReactionFollowUp"] = JValue.CreateNull(); changed = true; }
    }
    return changed;
}

static T Read<T>(string text, string field)
{
    var scalar = Scalar(text, field).Groups["value"].Value;
    // Unity wraps quoted strings across indented YAML lines; YAML folds those to spaces.
    scalar = Regex.Replace(scalar, @"\\\r?\n[ ]+", "");
    scalar = Regex.Replace(scalar, @"\r?\n[ ]+", " ").Trim();
    string json;
    if (scalar.StartsWith('\'')) json = scalar[1..^1].Replace("''", "'");
    else if (scalar.StartsWith('"')) json = DecodeDoubleQuoted(scalar);
    else throw new InvalidDataException("Expected quoted Unity YAML scalar: " + field);
    return SnapshotJson.Deserialize<T>(json) ?? throw new InvalidDataException("Missing " + field);
}

static Match Scalar(string text, string field)
{
    var match = Regex.Match(text, @"(?m)^  " + Regex.Escape(field) + @": (?<value>[^\r\n]*(?:\r?\n    [^\r\n]*)*)");
    if (!match.Success) throw new InvalidDataException("Missing Unity YAML field: " + field);
    return match;
}

static string Replace<T>(string text, string field, T value)
{
    var match = Scalar(text, field);
    var scalar = JsonConvert.SerializeObject(SnapshotJson.Serialize(value), new JsonSerializerSettings {
        StringEscapeHandling = StringEscapeHandling.EscapeNonAscii });
    return text[..match.Index] + "  " + field + ": " + scalar + text[(match.Index + match.Length)..];
}

static string DecodeDoubleQuoted(string scalar)
{
    if (!scalar.EndsWith('"')) throw new InvalidDataException("Unterminated Unity YAML quoted scalar.");
    var result = new StringBuilder();
    for (var index = 1; index < scalar.Length - 1; index++)
    {
        var character = scalar[index];
        if (character != '\\') { result.Append(character); continue; }
        var escape = scalar[++index];
        if (escape is 'x' or 'u' or 'U')
        {
            var digits = escape == 'x' ? 2 : escape == 'u' ? 4 : 8;
            var codepoint = int.Parse(scalar.Substring(index + 1, digits), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            result.Append(char.ConvertFromUtf32(codepoint)); index += digits;
        }
        else result.Append(escape switch { '0' => '\0', 'a' => '\a', 'b' => '\b', 't' => '\t',
            'n' => '\n', 'v' => '\v', 'f' => '\f', 'r' => '\r', 'e' => '\x1B',
            'N' => '\u0085', '_' => '\u00A0', 'L' => '\u2028', 'P' => '\u2029',
            ' ' => ' ', '\\' => '\\', '"' => '"', '/' => '/', _ => throw new InvalidDataException("Unsupported YAML escape: " + escape) });
    }
    return result.ToString();
}
