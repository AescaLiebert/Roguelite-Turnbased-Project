using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using Newtonsoft.Json;

var root = Path.GetFullPath(args.FirstOrDefault(a => !a.StartsWith("--")) ?? Directory.GetCurrentDirectory());
var folder = Path.Combine(root, "Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact");
var prefix = Path.Combine(folder, "razor");
var metadataText = File.ReadAllText(prefix + ".asset");
var character = Read<CharacterDefinition>(metadataText, "studioMetadataJson");
character.Skills = new List<SkillDefinition> { Read<SkillDefinition>(File.ReadAllText(prefix + "_skilldata1.asset"), "studioDefinitionJson"),
    Read<SkillDefinition>(File.ReadAllText(prefix + "_skilldata2.asset"), "studioDefinitionJson") };
character.UltimateTiers = Read<List<UltimateTierDefinition>>(File.ReadAllText(prefix + "_ultdata1.asset"), "studioDefinitionJson");
character.Passive = Read<PassiveDefinition>(File.ReadAllText(prefix + "_Passive.asset"), "studioDefinitionJson");
var oldDocument = Read<StudioDocument>(metadataText, "studioAuthoringJson");
if (args.Contains("--inspect"))
{
    Console.WriteLine(JsonConvert.SerializeObject(new { character.Id, character.RuntimeReady, character.ReviewNotes,
        character.PassiveSource, Tiers = character.UltimateTiers.Select(t => new { t.Tier, t.Description }),
        Document = oldDocument }, Formatting.Indented));
    return;
}
GenshinRazorKit.Upgrade(character);
var document = StudioDocumentService.ImportCharacter(character);
document.Id = oldDocument.Id;
document.Name = oldDocument.Name;
document.Description = oldDocument.Description;
document.Presentation = oldDocument.Presentation;
StudioDocumentService.BeginKitEditing(document);
StudioPassiveEditing.ImportReactions(document);
var compiled = StudioCompiler.Compile(document);
if (!compiled.Success) throw new InvalidDataException(string.Join("; ", compiled.Diagnostics.Select(d => d.Message)));
var pending = new Dictionary<string, string>();
foreach (var suffix in new[] { "_Passive.asset", "_ultdata1.asset" })
{
    var path = prefix + suffix;
    pending[path] = suffix == "_Passive.asset" ? Replace(File.ReadAllText(path), "studioDefinitionJson", character.Passive) :
        Replace(File.ReadAllText(path), "studioDefinitionJson", character.UltimateTiers);
}
var metadata = Read<CharacterDefinition>(metadataText, "studioMetadataJson");
metadata.ReviewNotes = character.ReviewNotes;
var updated = Replace(metadataText, "studioMetadataJson", metadata);
updated = Replace(updated, "studioAuthoringJson", document);
pending[prefix + ".asset"] = updated;
foreach (var pair in pending)
{
    if (File.ReadAllText(pair.Key) == pair.Value) continue;
    if (!args.Contains("--check")) File.WriteAllText(pair.Key, pair.Value, new UTF8Encoding(false));
    else Environment.ExitCode = 1;
    Console.WriteLine((args.Contains("--check") ? "Needs migration: " : "Migrated: ") + Path.GetRelativePath(root, pair.Key));
}
Console.WriteLine("Razor native package and editable Studio rules compile successfully.");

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
