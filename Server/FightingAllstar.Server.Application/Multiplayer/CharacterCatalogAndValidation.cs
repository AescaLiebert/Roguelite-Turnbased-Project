using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Server.Application.Battle;

namespace FightingAllstar.Server.Application.Multiplayer
{
    /// <summary>Serialized server-side content catalog exported from Unity authored CharacterObjects.</summary>
    [Serializable]
    public sealed class CharacterCatalogDocument
    {
        public string ContentVersion = "v1";
        public List<CharacterDefinition> Characters = new List<CharacterDefinition>();
    }

    /// <summary>Authoritative server catalog lookup for runtime-ready fighter definitions.</summary>
    public interface ICharacterCatalogProvider
    {
        string ContentVersion { get; }
        bool TryGetRuntimeReady(string definitionId, out CharacterDefinition definition);
        IReadOnlyList<CharacterDefinition> GetStarterDefinitions(int maxCount);
    }

    /// <summary>In-memory/JSON-backed catalog returning deep clones so battle mutations never corrupt shared definitions.</summary>
    public sealed class InMemoryCharacterCatalogProvider : ICharacterCatalogProvider
    {
        private readonly Dictionary<string, CharacterDefinition> _definitions =
            new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);

        public string ContentVersion { get; }

        public InMemoryCharacterCatalogProvider(IEnumerable<CharacterDefinition> definitions, string contentVersion = "v1")
        {
            ContentVersion = string.IsNullOrWhiteSpace(contentVersion) ? "v1" : contentVersion.Trim();
            if (definitions == null) return;
            foreach (var definition in definitions)
            {
                if (definition == null || string.IsNullOrWhiteSpace(definition.Id)) continue;
                _definitions[definition.Id.Trim()] = definition.Clone();
            }
        }

        public static InMemoryCharacterCatalogProvider FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new InMemoryCharacterCatalogProvider(Array.Empty<CharacterDefinition>());
            var doc = SnapshotJson.Deserialize<CharacterCatalogDocument>(json);
            return new InMemoryCharacterCatalogProvider(doc?.Characters, doc?.ContentVersion ?? "v1");
        }

        public bool TryGetRuntimeReady(string definitionId, out CharacterDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(definitionId)) return false;
            if (!_definitions.TryGetValue(definitionId.Trim(), out var stored)) return false;
            definition = stored.Clone();
            return true;
        }

        public IReadOnlyList<CharacterDefinition> GetStarterDefinitions(int maxCount)
        {
            var limit = Math.Max(0, maxCount);
            return _definitions.Values
                .OrderBy(d => d.Id, StringComparer.Ordinal)
                .Take(limit)
                .Select(d => d.Clone())
                .ToList();
        }
    }

    /// <summary>Server-owned fighter instance stored under profiles/{uid}.</summary>
    [Serializable]
    public sealed class OwnedCharacterProfileRecord
    {
        public string InstanceId;
        public string DefinitionId;
        public int Level = 1;
        public int ConstellationTier;
        public List<ArtifactInstance> EquippedArtifacts = new List<ArtifactInstance>();

        public OwnedCharacterProfileRecord Clone() => new OwnedCharacterProfileRecord
        {
            InstanceId = InstanceId,
            DefinitionId = DefinitionId,
            Level = Level,
            ConstellationTier = ConstellationTier,
            EquippedArtifacts = EquippedArtifacts?.ConvertAll(a => a?.Clone()) ?? new List<ArtifactInstance>()
        };
    }

    /// <summary>Server-owned account profile loaded from Firestore profiles/{uid} for real-inventory PvP.</summary>
    [Serializable]
    public sealed class PlayerProfileRecord
    {
        public string SubjectId;
        public string DisplayName;
        public string AuthProvider;
        public long ProfileRevision = 1;
        public PvpStatsView PvpStats = new PvpStatsView();
        public List<string> SavedPvpFormation = new List<string>();
        public List<string> SavedFormation = new List<string>();
        public List<OwnedCharacterProfileRecord> OwnedCharacters = new List<OwnedCharacterProfileRecord>();
        public long CreatedAtUnixSeconds;
        public long UpdatedAtUnixSeconds;

        public PlayerProfileRecord Clone() => new PlayerProfileRecord
        {
            SubjectId = SubjectId,
            DisplayName = DisplayName,
            AuthProvider = AuthProvider,
            ProfileRevision = ProfileRevision,
            PvpStats = PvpStats == null ? new PvpStatsView() : PvpStats.Clone(),
            SavedPvpFormation = SavedPvpFormation == null ? new List<string>() : new List<string>(SavedPvpFormation),
            SavedFormation = SavedFormation == null ? new List<string>() : new List<string>(SavedFormation),
            OwnedCharacters = OwnedCharacters?.ConvertAll(c => c?.Clone()) ?? new List<OwnedCharacterProfileRecord>(),
            CreatedAtUnixSeconds = CreatedAtUnixSeconds,
            UpdatedAtUnixSeconds = UpdatedAtUnixSeconds
        };

        public PlayerProfileView ToView()
        {
            var stats = PvpStats == null ? new PvpStatsView() : PvpStats.Clone();
            if (stats.Rating < PvpStatsView.MinimumRating) stats.Rating = PvpStatsView.DefaultRating;
            if (stats.PeakRating < stats.Rating) stats.PeakRating = stats.Rating;

            return new PlayerProfileView
            {
                SchemaVersion = 1,
                SubjectId = SubjectId,
                DisplayName = string.IsNullOrWhiteSpace(DisplayName) ? "Player" : DisplayName,
                AuthProvider = AuthProvider ?? "firebase",
                ProfileRevision = ProfileRevision,
                PvpStats = stats,
                SavedPvpFormation = SavedPvpFormation != null && SavedPvpFormation.Count > 0
                    ? new List<string>(SavedPvpFormation)
                    : (SavedFormation == null ? new List<string>() : new List<string>(SavedFormation)),
                OwnedFighters = (OwnedCharacters ?? new List<OwnedCharacterProfileRecord>())
                    .Where(c => c != null)
                    .Select(c => new ProfileOwnedFighterView
                    {
                        InstanceId = c.InstanceId,
                        DefinitionId = c.DefinitionId,
                        Level = CharacterProgression.NormalizeLevel(c.Level),
                        ConstellationTier = Math.Max(0, Math.Min(CharacterProgression.MaxConstellationTier, c.ConstellationTier)),
                        EquippedArtifactCount = c.EquippedArtifacts == null ? 0 : c.EquippedArtifacts.Count
                    }).ToList(),
                UpdatedAtUnixSeconds = UpdatedAtUnixSeconds
            };
        }

        public static PlayerProfileRecord CreateStarter(string subjectId, string displayName, string authProvider,
            IReadOnlyList<CharacterDefinition> starterRoster, long nowUnixSeconds)
        {
            var owned = new List<OwnedCharacterProfileRecord>();
            var formation = new List<string>();
            if (starterRoster != null)
            {
                for (var i = 0; i < Math.Min(4, starterRoster.Count); i++)
                {
                    var def = starterRoster[i];
                    if (def == null || string.IsNullOrWhiteSpace(def.Id)) continue;
                    var instId = "starter:" + def.Id;
                    owned.Add(new OwnedCharacterProfileRecord
                    {
                        InstanceId = instId,
                        DefinitionId = def.Id,
                        Level = 1,
                        ConstellationTier = 0
                    });
                    formation.Add(instId);
                }
            }

            return new PlayerProfileRecord
            {
                SubjectId = subjectId,
                DisplayName = MultiplayerConstants.SanitizeDisplayName(displayName, "Player"),
                AuthProvider = string.IsNullOrWhiteSpace(authProvider) ? "firebase" : authProvider,
                ProfileRevision = 1,
                PvpStats = new PvpStatsView(),
                SavedPvpFormation = formation,
                SavedFormation = new List<string>(formation),
                OwnedCharacters = owned,
                CreatedAtUnixSeconds = nowUnixSeconds,
                UpdatedAtUnixSeconds = nowUnixSeconds
            };
        }
    }

    public interface IPlayerProfileRepository
    {
        Task<PlayerProfileRecord> ReadProfileAsync(string subjectId, CancellationToken cancellationToken);

        Task<PlayerProfileRecord> BootstrapOrReadProfileAsync(string subjectId, string displayName, string authProvider,
            IReadOnlyList<CharacterDefinition> starterRoster, long nowUnixSeconds, CancellationToken cancellationToken);

        Task<PlayerProfileRecord> SavePvpFormationAsync(string subjectId, List<string> formationInstanceIds,
            string displayName, long nowUnixSeconds, CancellationToken cancellationToken);
    }

    /// <summary>Materialized, server-validated fighter entry ready for BattleEngine.Create.</summary>
    [Serializable]
    public sealed class ValidatedFighterEntry
    {
        public int Position;
        public string DefinitionId;
        public int Level;
        public int ConstellationTier;
        public CharacterDefinition ResolvedDefinition;
        public StatBlock ResolvedStats;
    }

    /// <summary>Materialized, server-validated 1-4 fighter team loadout with computed Combat Class.</summary>
    [Serializable]
    public sealed class ValidatedTeamLoadout
    {
        public List<ValidatedFighterEntry> Fighters = new List<ValidatedFighterEntry>();
        public long TeamCombatClass;
    }

    /// <summary>Validates both real-inventory PvP teams and sandbox Friendly Match teams (strictly without Opening State).</summary>
    public static class TeamLoadoutValidator
    {
        public static bool TryValidateOwnedTeam(PlayerProfileRecord profile, IReadOnlyList<string> requestedInstanceIds,
            ICharacterCatalogProvider catalog, out ValidatedTeamLoadout loadout, out string error)
        {
            loadout = null;
            error = null;
            if (profile == null) { error = "Player profile was not found."; return false; }
            if (catalog == null) { error = "Character catalog is unavailable."; return false; }

            var slotSource = requestedInstanceIds != null && requestedInstanceIds.Any(id => !string.IsNullOrWhiteSpace(id))
                ? requestedInstanceIds
                : (profile.SavedPvpFormation != null && profile.SavedPvpFormation.Any(id => !string.IsNullOrWhiteSpace(id))
                    ? (IReadOnlyList<string>)profile.SavedPvpFormation
                    : profile.SavedFormation);

            if (slotSource == null || slotSource.Count == 0)
            {
                error = "Select 1 to 4 owned fighters before entering PvP.";
                return false;
            }
            if (slotSource.Count > 4)
            {
                error = "A PvP formation supports at most 4 slots (3 active + 1 reserve).";
                return false;
            }

            var seenInstances = new HashSet<string>(StringComparer.Ordinal);
            var seenDefinitions = new HashSet<string>(StringComparer.Ordinal);
            var entries = new List<ValidatedFighterEntry>();

            for (var position = 0; position < slotSource.Count; position++)
            {
                var rawId = slotSource[position];
                if (string.IsNullOrWhiteSpace(rawId)) continue;
                var instanceId = rawId.Trim();
                if (!seenInstances.Add(instanceId))
                {
                    error = "Duplicate owned fighter instance in formation.";
                    return false;
                }

                var owned = profile.OwnedCharacters?.Find(c => c != null && string.Equals(c.InstanceId, instanceId, StringComparison.Ordinal));
                if (owned == null)
                {
                    error = "Fighter instance '" + instanceId + "' is not owned by this account.";
                    return false;
                }
                if (!catalog.TryGetRuntimeReady(owned.DefinitionId, out var definition))
                {
                    error = "Fighter definition '" + owned.DefinitionId + "' is not runtime-ready.";
                    return false;
                }
                if (!seenDefinitions.Add(definition.Id))
                {
                    error = "Duplicate character '" + definition.Id + "' in PvP formation.";
                    return false;
                }

                var level = CharacterProgression.NormalizeLevel(owned.Level);
                var tier = Math.Max(0, Math.Min(CharacterProgression.MaxConstellationTier, owned.ConstellationTier));
                var artifacts = new List<ArtifactInstance>();
                if (owned.EquippedArtifacts != null)
                {
                    foreach (var artifact in owned.EquippedArtifacts)
                    {
                        if (artifact == null) continue;
                        var copy = artifact.Clone();
                        ArtifactRules.Normalize(copy);
                        artifacts.Add(copy);
                    }
                }

                entries.Add(MaterializeFighter(definition, position, level, tier, artifacts));
            }

            return FinalizeLoadout(entries, out loadout, out error);
        }

        public static bool TryValidateFriendlyTeam(FriendlyTeamConfigDto config, ICharacterCatalogProvider catalog,
            out ValidatedTeamLoadout loadout, out FriendlyTeamConfigDto normalizedConfig, out string error)
        {
            loadout = null;
            normalizedConfig = null;
            error = null;
            if (catalog == null) { error = "Character catalog is unavailable."; return false; }
            if (config == null || config.Fighters == null || config.Fighters.Count < 1 || config.Fighters.Count > 4)
            {
                error = "Configure 1 to 4 fighters for Friendly Match (3 active + 1 reserve).";
                return false;
            }

            var seenPositions = new HashSet<int>();
            var seenDefinitions = new HashSet<string>(StringComparer.Ordinal);
            var entries = new List<ValidatedFighterEntry>();
            var cleanSlots = new List<FriendlyFighterSlotDto>();

            foreach (var slot in config.Fighters)
            {
                if (slot == null) { error = "Friendly Match team contains an empty slot entry."; return false; }
                if (slot.Position < 0 || slot.Position > 3)
                {
                    error = "Fighter position must be between 0 (POS 1) and 3 (SUB).";
                    return false;
                }
                if (!seenPositions.Add(slot.Position))
                {
                    error = "Duplicate formation position " + slot.Position + ".";
                    return false;
                }
                if (slot.Level < 1 || slot.Level > CharacterProgression.MaxLevel)
                {
                    error = "Fighter level must be between 1 and " + CharacterProgression.MaxLevel + ".";
                    return false;
                }
                if (slot.ConstellationTier < 0 || slot.ConstellationTier > CharacterProgression.MaxConstellationTier)
                {
                    error = "Constellation tier must be between 0 and " + CharacterProgression.MaxConstellationTier + ".";
                    return false;
                }
                if (!catalog.TryGetRuntimeReady(slot.DefinitionId, out var definition))
                {
                    error = "Unknown or non-runtime-ready fighter '" + (slot.DefinitionId ?? string.Empty) + "'.";
                    return false;
                }
                if (!seenDefinitions.Add(definition.Id))
                {
                    error = "Duplicate fighter '" + definition.Id + "' in Friendly Match team.";
                    return false;
                }

                if (!TryValidateFriendlyArtifacts(slot.Artifacts, out var artifacts, out var cleanArtifacts, out error))
                    return false;

                entries.Add(MaterializeFighter(definition, slot.Position, slot.Level, slot.ConstellationTier, artifacts));
                cleanSlots.Add(new FriendlyFighterSlotDto
                {
                    Position = slot.Position,
                    DefinitionId = definition.Id,
                    Level = slot.Level,
                    ConstellationTier = slot.ConstellationTier,
                    Artifacts = cleanArtifacts
                });
            }

            entries.Sort((a, b) => a.Position.CompareTo(b.Position));
            cleanSlots.Sort((a, b) => a.Position.CompareTo(b.Position));
            if (!FinalizeLoadout(entries, out loadout, out error)) return false;
            normalizedConfig = new FriendlyTeamConfigDto { Fighters = cleanSlots };
            return true;
        }

        private static bool TryValidateFriendlyArtifacts(List<FriendlyArtifactDto> input,
            out List<ArtifactInstance> artifacts, out List<FriendlyArtifactDto> normalized, out string error)
        {
            artifacts = new List<ArtifactInstance>();
            normalized = new List<FriendlyArtifactDto>();
            error = null;
            if (input == null || input.Count == 0) return true;
            if (input.Count > 5) { error = "A fighter can equip at most 5 artifacts (one per slot)."; return false; }

            var seenSlots = new HashSet<ArtifactSlot>();
            var index = 0;
            foreach (var dto in input)
            {
                if (dto == null) continue;
                if (!Enum.TryParse<ArtifactSet>(dto.Set ?? string.Empty, true, out var set) || !Enum.IsDefined(typeof(ArtifactSet), set))
                { error = "Unknown artifact set '" + (dto.Set ?? string.Empty) + "'."; return false; }
                if (!Enum.TryParse<ArtifactSlot>(dto.Slot ?? string.Empty, true, out var slot) || !Enum.IsDefined(typeof(ArtifactSlot), slot))
                { error = "Unknown artifact slot '" + (dto.Slot ?? string.Empty) + "'."; return false; }
                if (!seenSlots.Add(slot))
                { error = "Duplicate artifact slot '" + slot + "'."; return false; }
                if (dto.Rarity < 1 || dto.Rarity > 5)
                { error = "Artifact rarity must be between 1 and 5."; return false; }
                if (dto.Level < 0 || dto.Level > ArtifactRules.MaxLevel)
                { error = "Artifact level must be between 0 and " + ArtifactRules.MaxLevel + "."; return false; }
                if (dto.MainStat == null || !Enum.TryParse<StatId>(dto.MainStat.Stat ?? string.Empty, true, out var mainStatId) ||
                    !Enum.IsDefined(typeof(StatId), mainStatId) || !ArtifactRules.TryMainStatRange(slot, mainStatId, out _, out _))
                { error = "Invalid main stat for artifact slot '" + slot + "'."; return false; }

                var rarity = (ArtifactRarity)dto.Rarity;
                var instance = new ArtifactInstance
                {
                    InstanceId = "friendly-art:" + index++,
                    ItemId = ArtifactRules.ItemId(set, slot),
                    SchemaVersion = ArtifactRules.CurrentSchema,
                    Rarity = rarity,
                    Level = dto.Level,
                    Set = set,
                    Slot = slot,
                    MainStat = new ArtifactStatLine { Stat = mainStatId, Percent = true }
                };
                instance.MainStat.Value = ArtifactRules.MainValue(instance);

                var maxSubstats = dto.Rarity - 1;
                var rawSubstats = dto.Substats ?? new List<FriendlyArtifactStatLineDto>();
                if (rawSubstats.Count > maxSubstats)
                { error = "Artifact rarity " + dto.Rarity + " allows at most " + maxSubstats + " substats."; return false; }

                var seenLineKeys = new HashSet<string>(StringComparer.Ordinal) { mainStatId + ":True" };
                var maxRollsPerSubstat = 1 + dto.Level / 6;
                var cleanSubstats = new List<FriendlyArtifactStatLineDto>();
                foreach (var sub in rawSubstats)
                {
                    if (sub == null) { error = "Artifact substat cannot be null."; return false; }
                    if (!Enum.TryParse<StatId>(sub.Stat ?? string.Empty, true, out var subStatId) || !Enum.IsDefined(typeof(StatId), subStatId))
                    { error = "Unknown artifact substat '" + (sub.Stat ?? string.Empty) + "'."; return false; }
                    var line = new ArtifactStatLine { Stat = subStatId, Percent = sub.Percent, Value = sub.Value };
                    if (ArtifactRules.SubstatBaseValue(line) == 0)
                    { error = "Artifact substat '" + subStatId + "' (percent=" + sub.Percent + ") is outside the legal pool."; return false; }
                    if (!seenLineKeys.Add(subStatId + ":" + sub.Percent))
                    { error = "Duplicate substat or substat matching main stat on artifact '" + slot + "'."; return false; }

                    var minVal = ArtifactRules.SubstatRollValue(line, rarity, ArtifactRules.MinimumQualityBp);
                    var maxVal = ArtifactRules.SubstatRollValue(line, rarity, ArtifactRules.MaximumQualityBp) * maxRollsPerSubstat;
                    if (sub.Value < minVal || sub.Value > maxVal)
                    {
                        error = "Artifact substat '" + subStatId + "' value " + sub.Value +
                                " is outside legal bounds [" + minVal + ".." + maxVal + "].";
                        return false;
                    }
                    instance.Substats.Add(line);
                    cleanSubstats.Add(new FriendlyArtifactStatLineDto { Stat = subStatId.ToString(), Percent = sub.Percent, Value = sub.Value });
                }

                artifacts.Add(instance);
                normalized.Add(new FriendlyArtifactDto
                {
                    Set = set.ToString(),
                    Slot = slot.ToString(),
                    Rarity = dto.Rarity,
                    Level = dto.Level,
                    MainStat = new FriendlyArtifactStatLineDto
                    {
                        Stat = mainStatId.ToString(),
                        Percent = true,
                        Value = instance.MainStat.Value
                    },
                    Substats = cleanSubstats
                });
            }
            return true;
        }

        private static ValidatedFighterEntry MaterializeFighter(CharacterDefinition catalogDefinition, int position,
            int level, int tier, List<ArtifactInstance> artifacts)
        {
            var definition = catalogDefinition.Clone();
            definition.ArtifactLoadout = artifacts?.ConvertAll(a => a.Clone()) ?? new List<ArtifactInstance>();
            var levelStats = CharacterProgression.StatsAtLevel(definition.BaseStats, definition.StatGrowth, level, tier);
            var resolvedStats = ArtifactRules.ApplyStats(levelStats, definition.ArtifactLoadout);
            definition.BaseStats = resolvedStats.Clone();
            return new ValidatedFighterEntry
            {
                Position = position,
                DefinitionId = definition.Id,
                Level = level,
                ConstellationTier = tier,
                ResolvedDefinition = definition,
                ResolvedStats = resolvedStats
            };
        }

        private static bool FinalizeLoadout(List<ValidatedFighterEntry> entries, out ValidatedTeamLoadout loadout, out string error)
        {
            loadout = null;
            error = null;
            if (entries.Count < 1 || entries.Count > 4)
            {
                error = "Select 1 to 4 fighters per team.";
                return false;
            }
            var positions = entries.Select(e => e.Position).ToArray();
            try
            {
                BattleEngine.ValidateFormationPositions(positions, entries.Count);
            }
            catch (ArgumentException ex)
            {
                error = ex.Message;
                return false;
            }

            long totalCc = 0;
            foreach (var entry in entries)
                totalCc += Math.Max(0, entry.ResolvedStats?.CombatClass ?? 0);

            loadout = new ValidatedTeamLoadout
            {
                Fighters = entries,
                TeamCombatClass = totalCc
            };
            return true;
        }

        /// <summary>Creates a fresh authoritative PvP/Friendly BattleState with server entropy and dual redacted views.</summary>
        public static BattleMatchCreationRecord CreateAuthoritativeMatch(string matchId, string matchMode, string stageScene,
            string playerSubjectId, string playerDisplayName, ValidatedTeamLoadout playerTeam,
            string opponentSubjectId, string opponentDisplayName, ValidatedTeamLoadout opponentTeam,
            long nowUnixSeconds, int turnDurationSeconds = MultiplayerConstants.DefaultTurnDurationSeconds,
            string friendlyRoomCode = null, ulong? combatSeedOverride = null, ulong? cardSeedOverride = null)
        {
            var combatSeed = combatSeedOverride ?? BattleEntropy.CreateSeed();
            var cardSeed = cardSeedOverride ?? BattleEntropy.CreateSeed();
            var firstSide = playerTeam.TeamCombatClass > opponentTeam.TeamCombatClass
                ? TeamSide.Player
                : opponentTeam.TeamCombatClass > playerTeam.TeamCombatClass
                    ? TeamSide.Opponent
                    : ((combatSeed & 1UL) == 0UL ? TeamSide.Player : TeamSide.Opponent);

            var state = BattleEngine.Create(
                matchId,
                playerTeam.Fighters.Select(f => f.ResolvedDefinition).ToList(),
                playerTeam.Fighters.Select(f => f.ConstellationTier).ToList(),
                opponentTeam.Fighters.Select(f => f.ResolvedDefinition).ToList(),
                opponentTeam.Fighters.Select(f => f.ConstellationTier).ToList(),
                combatSeed,
                firstSide: firstSide,
                mode: BattleModeMask.PvP,
                cardDrawSeed: cardSeed,
                training: false,
                playerLevels: playerTeam.Fighters.Select(f => f.Level).ToList(),
                opponentLevels: opponentTeam.Fighters.Select(f => f.Level).ToList(),
                playerPositions: playerTeam.Fighters.Select(f => f.Position).ToArray(),
                opponentPositions: opponentTeam.Fighters.Select(f => f.Position).ToArray());

            var effectiveTurnSeconds = turnDurationSeconds < 0
                ? MultiplayerConstants.DefaultTurnDurationSeconds
                : turnDurationSeconds;
            var turnDeadline = state.Phase == BattlePhase.Planning && effectiveTurnSeconds > 0
                ? nowUnixSeconds + effectiveTurnSeconds
                : 0;
            var normalizedStage = MultiplayerConstants.NormalizeStageScene(stageScene) ?? MultiplayerConstants.DefaultStageScene;

            var metadata = new BattleProjectionMetadata
            {
                MatchMode = matchMode,
                StageScene = normalizedStage,
                PlayerDisplayName = playerDisplayName,
                OpponentDisplayName = opponentDisplayName,
                PlayerCombatClass = playerTeam.TeamCombatClass,
                OpponentCombatClass = opponentTeam.TeamCombatClass,
                TurnDeadlineUnixSeconds = turnDeadline,
                ServerTimeUnixSeconds = nowUnixSeconds
            };

            var playerView = BattleProjectionBuilder.Build(state, TeamSide.Player, playerSubjectId, 0, metadata);
            var opponentView = BattleProjectionBuilder.Build(state, TeamSide.Opponent, opponentSubjectId, 0, metadata);

            return new BattleMatchCreationRecord
            {
                MatchId = matchId,
                MatchMode = matchMode,
                StageScene = normalizedStage,
                PlayerSubjectId = playerSubjectId,
                OpponentSubjectId = opponentSubjectId,
                PlayerDisplayName = playerDisplayName,
                OpponentDisplayName = opponentDisplayName,
                PlayerCombatClass = playerTeam.TeamCombatClass,
                OpponentCombatClass = opponentTeam.TeamCombatClass,
                TurnDurationSeconds = effectiveTurnSeconds,
                TurnDeadlineUnixSeconds = turnDeadline,
                FriendlyRoomCode = friendlyRoomCode,
                CreatedAtUnixSeconds = nowUnixSeconds,
                InitialState = state,
                PlayerView = playerView,
                OpponentView = opponentView
            };
        }
    }
}
