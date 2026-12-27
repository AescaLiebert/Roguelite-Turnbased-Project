using System;

namespace FightingAllstar.Core.Content
{
    /// <summary>Release stage assigned to a fighter. Numeric values align with legacy category IDs.</summary>
    public enum CharacterMainPhase
    {
        Unassigned = 0,
        WIP = 1,
        PreRelease = 2,
        OfficialRelease = 3,
        Season2 = 4,
        Season3 = 5,
        Season4 = 6,
        MidGame = 7,
        LateGame = 8,
        Endgame = 9
    }

    /// <summary>Sub-stage within a fighter's main release phase.</summary>
    public enum CharacterSubPhase
    {
        Unassigned = 0,
        Launch = 1,
        Begin = 2,
        Middle = 3,
        Late = 4,
        META = 5
    }

    public static class CharacterPhaseRules
    {
        public static readonly string[] MainPhaseNames =
        {
            "WIP-Phase", "Pre-Release", "Official-Release", "Season2", "Season3", "Season4", "MidGame", "LateGame", "Endgame"
        };

        public static readonly string[] SubPhaseNames = { "Launch", "Begin", "Middle", "Late", "META" };

        public static bool TryDecodeCategoryId(int categoryId, out CharacterMainPhase mainPhase, out CharacterSubPhase subPhase)
        {
            var mainCode = categoryId / 1000;
            var subCode = categoryId / 100 % 10;
            if (mainCode < 1 || mainCode > MainPhaseNames.Length || subCode < 0 || subCode >= SubPhaseNames.Length)
            {
                mainPhase = CharacterMainPhase.Unassigned;
                subPhase = CharacterSubPhase.Unassigned;
                return false;
            }

            mainPhase = (CharacterMainPhase)mainCode;
            subPhase = (CharacterSubPhase)(subCode + 1);
            return true;
        }

        public static CharacterMainPhase ResolveMainPhase(CharacterMainPhase authored, int categoryId)
        {
            if (Enum.IsDefined(typeof(CharacterMainPhase), authored) && authored != CharacterMainPhase.Unassigned) return authored;
            return TryDecodeCategoryId(categoryId, out var main, out _) ? main : CharacterMainPhase.Unassigned;
        }

        public static CharacterSubPhase ResolveSubPhase(CharacterSubPhase authored, int categoryId)
        {
            if (Enum.IsDefined(typeof(CharacterSubPhase), authored) && authored != CharacterSubPhase.Unassigned) return authored;
            return TryDecodeCategoryId(categoryId, out _, out var sub) ? sub : CharacterSubPhase.Unassigned;
        }

        public static int MainPhaseCode(CharacterMainPhase phase) =>
            Enum.IsDefined(typeof(CharacterMainPhase), phase) && phase != CharacterMainPhase.Unassigned ? (int)phase : 0;

        public static int SubPhaseCode(CharacterSubPhase phase) =>
            Enum.IsDefined(typeof(CharacterSubPhase), phase) && phase != CharacterSubPhase.Unassigned ? (int)phase - 1 : -1;

        public static int CategoryId(CharacterMainPhase mainPhase, CharacterSubPhase subPhase, int characterIndex)
        {
            var mainCode = MainPhaseCode(mainPhase);
            var subCode = SubPhaseCode(subPhase);
            if (mainCode < 1 || subCode < 0 || characterIndex < 1 || characterIndex > 99)
                throw new ArgumentOutOfRangeException(nameof(characterIndex), "A category ID requires valid phase values and a character index from 1 to 99.");
            return mainCode * 1000 + subCode * 100 + characterIndex;
        }

        public static string MainPhaseLabel(CharacterMainPhase phase)
        {
            var code = MainPhaseCode(phase);
            return code > 0 ? MainPhaseNames[code - 1] : "Unassigned";
        }

        public static string SubPhaseLabel(CharacterSubPhase phase)
        {
            var code = SubPhaseCode(phase);
            return code >= 0 ? SubPhaseNames[code] : "Unassigned";
        }

        public static bool TryParseRoadmap(string roadmap, out CharacterMainPhase mainPhase, out CharacterSubPhase subPhase)
        {
            switch ((roadmap ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "PRE-LUNCH":
                case "PRE-LAUNCH": mainPhase = CharacterMainPhase.PreRelease; subPhase = CharacterSubPhase.Launch; return true;
                case "PRE-BEGIN": mainPhase = CharacterMainPhase.PreRelease; subPhase = CharacterSubPhase.Begin; return true;
                case "PRE-MIDDLE": mainPhase = CharacterMainPhase.PreRelease; subPhase = CharacterSubPhase.Middle; return true;
                case "PRE-LATE": mainPhase = CharacterMainPhase.PreRelease; subPhase = CharacterSubPhase.Late; return true;
                case "PRE-END": mainPhase = CharacterMainPhase.PreRelease; subPhase = CharacterSubPhase.META; return true;
                case "OFFICIAL-LAUNCH": mainPhase = CharacterMainPhase.OfficialRelease; subPhase = CharacterSubPhase.Launch; return true;
                case "OFFICIAL-BEGIN": mainPhase = CharacterMainPhase.OfficialRelease; subPhase = CharacterSubPhase.Begin; return true;
                case "OFFICIAL-MIDDLE": mainPhase = CharacterMainPhase.OfficialRelease; subPhase = CharacterSubPhase.Middle; return true;
                case "OFFICIAL-LATE": mainPhase = CharacterMainPhase.OfficialRelease; subPhase = CharacterSubPhase.Late; return true;
                case "OFFICIAL-END": mainPhase = CharacterMainPhase.OfficialRelease; subPhase = CharacterSubPhase.META; return true;
                default:
                    mainPhase = CharacterMainPhase.Unassigned;
                    subPhase = CharacterSubPhase.Unassigned;
                    return false;
            }
        }
    }
}
