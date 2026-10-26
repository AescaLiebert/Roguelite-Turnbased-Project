using System;
using System.Collections.Generic;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed class BattleEntityPresentationCatalog : ScriptableObject
    {
        public List<BattleEntityPresentationProfile> profiles = new List<BattleEntityPresentationProfile>();
        public BattleEntityPresentationProfile Find(string id) => profiles.Find(p => p != null && p.definitionId == id);
        public BattleEntityPresentationProfile FindForStatusMarker(string markerRecipeId)
        {
            if (string.IsNullOrWhiteSpace(markerRecipeId)) return null;
            const string markerSuffix = ".marker";
            var entityId = markerRecipeId.EndsWith(markerSuffix, StringComparison.OrdinalIgnoreCase)
                ? markerRecipeId.Substring(0, markerRecipeId.Length - markerSuffix.Length)
                : markerRecipeId;
            return Find(entityId) ?? profiles.Find(p => p != null &&
                string.Equals(p.statusVisualData?.Id, entityId, StringComparison.OrdinalIgnoreCase));
        }
    }
}
