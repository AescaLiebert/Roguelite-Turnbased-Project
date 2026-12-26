using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Content;

namespace FightingAllstar.Presentation.Navigation
{
    [Serializable]
    public sealed class FriendlyMatchSlot
    {
        public CharacterObject Character;
        public bool Occupied => Character != null;
        public int Level = 1;
        public int Tier;
        public int Hp = 100;
        public int Gauge = -1;
        public int Shield;
        public int StatusDamage = -1;
        public string Status = "None";
        public List<ArtifactInstance> Artifacts = new List<ArtifactInstance>();

        public void Clear()
        {
            Character = null;
            Level = 1;
            Tier = 0;
            Hp = 100;
            Gauge = -1;
            Shield = 0;
            StatusDamage = -1;
            Status = "None";
            Artifacts.Clear();
        }
    }

    /// <summary>Session-persistent Friendly Match team & gear setup backed by BattleLabSimulation. Never writes save data.</summary>
    public sealed class FriendlyMatchSetup
    {
        public const int TeamSize = 4;
        public const int ReservePosition = 3;
        public static readonly string[] PositionLabels = { "POS 1", "POS 2", "POS 3", "SUB" };
        public static readonly string[] FirstTurnLabels = { "Team CC", "Your Squad", "Opponent Squad" };
        public static readonly string[] StageLabels = { "Standard Arena", "Teyvat Grassland", "Battle Lab" };
        public static readonly string[] StageScenes = { "Battle", "BattleTeyvat", "Training" };
        public static readonly string[] TimerLabels = { "Unlimited", "60 Seconds", "30 Seconds" };
        public static readonly int[] TimerValues = { 0, 60, 30 };

        private static FriendlyMatchSetup _current;
        public static FriendlyMatchSetup Current => _current ??= new FriendlyMatchSetup();

        public BattleLabFirstTurn FirstTurn = BattleLabFirstTurn.CombatClass;
        public BattleModeMask PassiveMode = BattleModeMask.PvP;
        public bool ExpertOpponent;
        public int StageIndex;
        public int TurnTimerIndex;
        public List<FriendlyMatchSlot> Allies { get; } = new List<FriendlyMatchSlot>();
        public List<FriendlyMatchSlot> Enemies { get; } = new List<FriendlyMatchSlot>();

        private bool _initialized;

        public string StageScene => StageScenes[Math.Max(0, Math.Min(StageScenes.Length - 1, StageIndex))];
        public int TurnTimerSeconds => TimerValues[Math.Max(0, Math.Min(TimerValues.Length - 1, TurnTimerIndex))];

        public bool CanLaunch =>
            Allies.Take(ReservePosition).Any(slot => slot.Occupied) &&
            Enemies.Take(ReservePosition).Any(slot => slot.Occupied);

        public List<FriendlyMatchSlot> Slots(bool ally) => ally ? Allies : Enemies;

        public void EnsureInitialized(IReadOnlyList<CharacterObject> roster = null)
        {
            if (_initialized && Allies.Count == TeamSize && Enemies.Count == TeamSize) return;
            Reset(roster);
        }

        public void Reset(IReadOnlyList<CharacterObject> roster = null)
        {
            var ready = (roster ?? CharacterObjectRegistrySO.LoadAll())
                .Where(c => c != null && c.RuntimeReady)
                .ToList();

            Allies.Clear();
            Enemies.Clear();
            for (var i = 0; i < TeamSize; i++)
            {
                Allies.Add(new FriendlyMatchSlot());
                Enemies.Add(new FriendlyMatchSlot());
            }

            if (ready.Count > 0)
            {
                Allies[0].Character = ready[0];
                Enemies[0].Character = ready.FirstOrDefault(c => c.DefinitionId == "fighter.kyo98") ?? ready[0];
            }

            FirstTurn = BattleLabFirstTurn.CombatClass;
            PassiveMode = BattleModeMask.PvP;
            ExpertOpponent = false;
            StageIndex = 0;
            TurnTimerIndex = 0;
            _initialized = true;
        }

        public bool CanSwap(bool firstAlly, int firstIndex, bool secondAlly, int secondIndex)
        {
            if (firstIndex < 0 || firstIndex >= TeamSize || secondIndex < 0 || secondIndex >= TeamSize) return false;
            if (firstAlly == secondAlly) return true;

            var source = Slots(firstAlly);
            var destination = Slots(secondAlly);
            return !HasDuplicate(source, firstIndex, destination[secondIndex]) &&
                   !HasDuplicate(destination, secondIndex, source[firstIndex]);
        }

        public bool Swap(bool firstAlly, int firstIndex, bool secondAlly, int secondIndex)
        {
            if (firstAlly == secondAlly && firstIndex == secondIndex) return true;
            if (!CanSwap(firstAlly, firstIndex, secondAlly, secondIndex)) return false;

            var source = Slots(firstAlly);
            var destination = Slots(secondAlly);
            (source[firstIndex], destination[secondIndex]) = (destination[secondIndex], source[firstIndex]);
            return true;
        }

        public bool AssignFighter(bool ally, int index, CharacterObject character)
        {
            if (index < 0 || index >= TeamSize || character == null || !character.RuntimeReady) return false;
            var team = Slots(ally);
            if (team.Where((_, i) => i != index).Any(s => s.Character != null && s.Character.DefinitionId == character.DefinitionId))
                return false;
            team[index].Character = character;
            return true;
        }

        public void RemoveFighter(bool ally, int index)
        {
            if (index < 0 || index >= TeamSize) return;
            Slots(ally)[index] = new FriendlyMatchSlot();
        }

        public ArtifactInstance EquipOrUpdateArtifact(FriendlyMatchSlot slot, ArtifactSlot artifactSlot, ArtifactSet set,
            ArtifactRarity rarity, StatId mainStat, int level)
        {
            if (slot == null) throw new ArgumentNullException(nameof(slot));
            if (!ArtifactRules.TryMainStatRange(artifactSlot, mainStat, out _, out _))
            {
                mainStat = Enum.GetValues(typeof(StatId)).Cast<StatId>()
                    .First(s => ArtifactRules.TryMainStatRange(artifactSlot, s, out _, out _));
            }
            var clampedLevel = Math.Max(0, Math.Min(ArtifactRules.MaxLevel, level));
            var equipped = slot.Artifacts.FirstOrDefault(a => a.Slot == artifactSlot);
            var samePiece = equipped != null && equipped.Set == set && equipped.Rarity == rarity &&
                            equipped.MainStat?.Stat == mainStat;

            var artifact = samePiece
                ? equipped.Clone()
                : new ArtifactInstance
                {
                    InstanceId = Guid.NewGuid().ToString("N"),
                    ItemId = ArtifactRules.ItemId(set, artifactSlot),
                    Rarity = rarity,
                    Seed = unchecked((int)BattleEntropy.CreateSeed()),
                    MainStat = new ArtifactStatLine { Stat = mainStat, Percent = true },
                    SchemaVersion = ArtifactRules.CurrentSchema
                };

            artifact.Level = clampedLevel;
            artifact.Experience = 0;
            // Derive initial and milestone substat rolls deterministically from the piece seed at the chosen level.
            artifact.Substats.Clear();
            ArtifactRules.Normalize(artifact);
            slot.Artifacts.RemoveAll(a => a.Slot == artifactSlot);
            slot.Artifacts.Add(artifact);
            return artifact;
        }

        public BattleLabFighter TryBuildFighter(bool ally, int index)
        {
            if (index < 0 || index >= TeamSize) return null;
            var slot = Slots(ally)[index];
            if (slot.Character == null || !slot.Character.RuntimeReady) return null;

            var definition = CharacterObjectCatalogBuilder.CreateDefinition(slot.Character);
            if (definition == null) return null;

            definition.ArtifactLoadout = slot.Artifacts.Select(a => a.Clone()).ToList();
            return new BattleLabFighter
            {
                Definition = definition,
                Position = index,
                Level = Math.Max(1, Math.Min(CharacterProgression.MaxLevel, slot.Level)),
                Tier = Math.Max(0, Math.Min(CharacterProgression.MaxConstellationTier, slot.Tier)),
                HealthPercent = Math.Max(1, Math.Min(100, slot.Hp)),
                Gauge = Math.Max(-1, Math.Min(5, slot.Gauge)),
                Shield = Math.Max(0, slot.Shield),
                StatusDamage = Math.Max(-1, slot.StatusDamage),
                StatusRecipeId = string.IsNullOrEmpty(slot.Status) || slot.Status == "None" ? "" : slot.Status
            };
        }

        public StatBlock ResolveSlotStats(bool ally, int index)
        {
            var fighter = TryBuildFighter(ally, index);
            return fighter == null ? null : BattleLabSimulation.ResolveStats(fighter);
        }

        public long TeamCombatClass(bool ally, out bool complete)
        {
            long total = 0;
            complete = true;
            var slots = Slots(ally);
            for (var i = 0; i < slots.Count; i++)
            {
                if (!slots[i].Occupied) continue;
                var stats = ResolveSlotStats(ally, i);
                if (stats == null) { complete = false; continue; }
                total += Math.Max(0, stats.CombatClass);
            }
            return total;
        }

        public BattleLabConfiguration BuildConfiguration()
        {
            EnsureInitialized();
            var config = new BattleLabConfiguration
            {
                Mode = BattleLabMode.RealBattle,
                FirstTurn = FirstTurn,
                PassiveMode = PassiveMode
            };

            for (var teamIndex = 0; teamIndex < 2; teamIndex++)
            {
                var ally = teamIndex == 0;
                var slots = Slots(ally);
                for (var i = 0; i < slots.Count; i++)
                {
                    if (!slots[i].Occupied) continue;
                    var fighter = TryBuildFighter(ally, i);
                    if (fighter == null)
                        throw new InvalidOperationException("Select a runtime-ready fighter for " +
                            (ally ? "Your Squad " : "Opponent Squad ") + PositionLabels[i] + ".");
                    (ally ? config.Actors : config.Targets).Add(fighter);
                }
            }

            BattleLabSimulation.Validate(config);
            return config;
        }

        private static bool HasDuplicate(List<FriendlyMatchSlot> team, int ignoreIndex, FriendlyMatchSlot incoming)
        {
            var id = incoming?.Character?.DefinitionId;
            return !string.IsNullOrEmpty(id) &&
                   team.Where((_, i) => i != ignoreIndex).Any(slot => slot.Character?.DefinitionId == id);
        }
    }
}
