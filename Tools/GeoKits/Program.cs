using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using Newtonsoft.Json;

// Deliberately targets only the two Geo five-asset packages. No Unity roster rebuild,
// object references, artwork fields, GUIDs or source text are rewritten. The saved
// Star Jade rule is updated alongside its native definition so reopening Studio preserves the correction.
var root = Path.GetFullPath(args.FirstOrDefault(argument => !argument.StartsWith("--", StringComparison.Ordinal)) ?? Directory.GetCurrentDirectory());
var check = args.Contains("--check");
var slugs = args.Contains("--ningguang-only") ? new[] { "ningguang" } :
    args.Contains("--noelle-only") ? new[] { "noelle" } : new[] { "ningguang", "noelle" };
var folder = Path.Combine(root, "Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact");
var pending = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
foreach (var slug in slugs)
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
    GenshinGeoKits.Upgrade(character);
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
    var updatedMetadata = Replace(metadataText, "studioMetadataJson", metadata);
    var authoring = Read<StudioDocument>(metadataText, "studioAuthoringJson");
    if (slug == "ningguang")
    {
        foreach (var rule in authoring.Rules.Where(r => r.Id == character.Id + ".passive.star-jade"))
        {
            rule.RuntimeVersion = rule.Settings.ExecutionVersion = 1;
            rule.Settings.DamageTiming = PassiveDamageTiming.AfterAction;
            rule.Settings.LimitScope = PassiveLimitScope.RootActionTarget;
            rule.Settings.MaximumActivations = 1;
            rule.Settings.ActorRelation = PassiveRelation.Allies;
            rule.Settings.TargetRelation = PassiveRelation.Enemies;
            rule.Settings.RequiredDamageElement = ElementId.Geo;
        }
        foreach (var command in authoring.Actions.Select(a => a.Command).Concat(authoring.Rules.SelectMany(r =>
            r.Settings.Commands.Concat(r.Settings.ElseCommands))))
            if (command?.Effect?.Status?.StatusRecipeId == GenshinSummonKits.StarJadeRecipeId)
                command.Effect.Target = EffectTargetScope.StatusOwner;
        updatedMetadata = Replace(updatedMetadata, "studioAuthoringJson", authoring);
    }
    else
    {
        var rule = authoring.Rules.FirstOrDefault(r => r.Id == character.Id + ".low-health-team-barrier");
        if (rule?.RuntimeVersion == 0)
        {
            var current = character.Passive.Reactions.Single(r => r.Id == rule.Id);
            rule.RuntimeVersion = 1; rule.Trigger = current.Trigger; rule.Settings = current.Clone(); rule.Gate = current.Gate.Clone();
            var rootCondition = authoring.Conditions.Single(c => c.Id == rule.ConditionRootId);
            var threshold = authoring.Conditions.Single(c => rootCondition.Children.Contains(c.Id) &&
                (c.Kind == EffectConditionKind.TargetHealthAtMost || c.Kind == EffectConditionKind.SourceHealthAtMost));
            threshold.Kind = EffectConditionKind.TargetHealthAtMost; threshold.Subject = ConditionSubject.EventTarget;
            var livingId = rule.Id + ".eligibility.living-target";
            authoring.Conditions.Add(new StudioConditionNode { Id = livingId, Kind = EffectConditionKind.TargetIsAlive, Subject = ConditionSubject.EventTarget });
            rootCondition.Children.Add(livingId);
            foreach (var action in authoring.Actions.Where(a => a.Command?.Effect?.Id == character.Id + ".passive-team-barrier"))
                action.Command.Effect = current.Commands.Single().Effect.Clone();
        }
    }
    pending.Add(metadataPath, updatedMetadata);

    // Validate the actual persisted package before any file is written. Reopening a native
    // Studio package reattaches these native definitions to its saved authoring document.
    var document = StudioDocumentService.ImportCharacter(character);
    var compiled = StudioCompiler.Compile(document, DescriptionLibrary.CreateOpeningGaugeLibrary());
    var errors = compiled.Diagnostics.Where(diagnostic => diagnostic.Severity == StudioDiagnosticSeverity.Error).ToList();
    if (errors.Count != 0) throw new InvalidDataException(slug + ": " + string.Join("; ", errors));
    // Match the native source bridge: frozen source data is rebased before saved editable rules are compiled.
    authoring.LegacyCharacter = character.Clone();
    authoring.AuthoredCharacter = StudioPassiveEditing.RemoveGenerated(character, authoring);
    var library = Read<DescriptionLibrary>(metadataText, "studioLibraryJson");
    StudioPassiveEditing.Normalize(authoring);
    StudioPassiveEditing.ImportReactions(authoring, library);
    var reopened = StudioCompiler.Compile(authoring, library);
    if (!reopened.Success) throw new InvalidDataException(slug + " saved Studio document: " + string.Join("; ", reopened.Diagnostics));
    if (slug == "noelle")
    {
        authoring.LegacyCharacter = null; authoring.AuthoredCharacter = null;
        pending[metadataPath] = Replace(updatedMetadata, "studioAuthoringJson", authoring);
    }
}

var changed = pending.Where(item => File.ReadAllText(item.Key) != item.Value).ToList();
foreach (var item in changed)
{
    if (!check) File.WriteAllText(item.Key, item.Value, new UTF8Encoding(false));
    Console.WriteLine((check ? "Needs migration: " : "Migrated: ") + Path.GetRelativePath(root, item.Key));
}
Console.WriteLine($"{(check ? "Check" : "Migration")} complete: {changed.Count} of {pending.Count} targeted files differ.");
Environment.ExitCode = check && changed.Count != 0 ? 1 : 0;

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
    if (SnapshotJson.Serialize(Read<T>(text, field)) == SnapshotJson.Serialize(value)) return text;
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
