using System;
using System.Collections.Generic;
using FightingAllstar.Core.Content;
using UnityEngine;
using UnityEngine.Serialization;

[Serializable]
public sealed class SummonBannerRarityPool
{
    [SerializeField] private FighterRarity rarity = FighterRarity.R;
    [SerializeField, Min(1), Tooltip("Chance for this rarity in basis points. 100 basis points equals 1%.")]
    private int rateBasisPoints = 1;
    [SerializeField, Tooltip("Banner-specific characters for SSR and higher. R and SR use the shared roster.")]
    private List<CharacterObject> characters = new List<CharacterObject>();

    public FighterRarity Rarity => rarity;
    public int RateBasisPoints => rateBasisPoints;
    public bool UsesSharedCharacters => rarity == FighterRarity.R || rarity == FighterRarity.SR;
    public IReadOnlyList<CharacterObject> Characters => UsesSharedCharacters
        ? Array.FindAll(CharacterObjectRegistrySO.LoadAll(), character => character != null && character.FighterRarity == rarity)
        : characters;
}

[CreateAssetMenu(fileName = "SummonBanner", menuName = "Fighting Allstar/Summon Banner Configuration")]
public sealed class SummonBannerConfigurationSO : ScriptableObject
{
    [SerializeField, HideInInspector] private string bannerId;
    public string BannerId => bannerId;

#if UNITY_EDITOR
    // Copying a banner asset must create a separate track, even within one franchise.
    private void OnValidate()
    {
        if (UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(this, out string guid, out long _) &&
            !string.IsNullOrEmpty(guid) && bannerId != guid)
        {
            bannerId = guid;
            UnityEditor.EditorUtility.SetDirty(this);
        }
    }
#endif

    [SerializeField] private string bannerName = "KOF Fighters";
    [FormerlySerializedAs("seriesId")]
    [SerializeField, Tooltip("Franchise trait required for banner-specific characters.")]
    private string traitId = "trait.kof";
    [SerializeField, Tooltip("Full promotional artwork. If empty, the UI uses a fighter from this banner's pool.")]
    private Texture2D bannerArtwork;
    [SerializeField, Tooltip("Optional artwork for the left banner list; falls back to promotional art or a pool fighter.")]
    private Texture2D thumbnail;
    [SerializeField, TextArea] private string description;
    [SerializeField, Min(1), Tooltip("The sum of all rarity rates. 10000 basis points equals 100%.")]
    private int totalRateBasisPoints = 10000;
    [SerializeField] private List<SummonBannerRarityPool> rarityPools = new List<SummonBannerRarityPool>();

    public string BannerName => bannerName;
    public string TraitId => FranchiseTraits.FromSeriesId(traitId);
    public Texture2D BannerArtwork => bannerArtwork;
    public Texture2D Thumbnail => thumbnail;
    public string Description => description;
    public int TotalRateBasisPoints => totalRateBasisPoints;
    public IReadOnlyList<SummonBannerRarityPool> RarityPools => rarityPools;

    public int GetRarityRateBasisPoints(FighterRarity rarity)
    {
        if (rarityPools == null) return 0;
        foreach (var pool in rarityPools)
            if (pool != null && pool.Rarity == rarity)
                return pool.RateBasisPoints;
        return 0;
    }

    public bool Validate(out string error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(bannerName)) { error = "Banner name is required."; return false; }
        var requiredTraitId = TraitId;
        if (string.IsNullOrWhiteSpace(requiredTraitId)) { error = "Banner trait ID is required."; return false; }
        if (totalRateBasisPoints != 10000) { error = "Total banner rate must be 10000 basis points (100%)."; return false; }
        if (rarityPools == null || rarityPools.Count == 0) { error = "Banner has no rarity pools."; return false; }

        var seenRarities = new HashSet<FighterRarity>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var total = 0;
        foreach (var pool in rarityPools)
        {
            if (pool == null) { error = "Every rarity pool needs a configuration."; return false; }
            if (!Enum.IsDefined(typeof(FighterRarity), pool.Rarity))
            { error = "Rarity " + pool.Rarity + " is unsupported by this banner."; return false; }
            if (!seenRarities.Add(pool.Rarity)) { error = "Banner has more than one pool for rarity " + pool.Rarity + "."; return false; }
            if (pool.RateBasisPoints <= 0) { error = pool.Rarity + " needs a positive rarity rate."; return false; }
            var poolCharacters = pool.Characters;
            if (poolCharacters == null || poolCharacters.Count == 0) { error = pool.Rarity + " pool is empty."; return false; }
            total += pool.RateBasisPoints;

            foreach (var character in poolCharacters)
            {
                if (character == null) { error = "Every banner pool entry needs a Character asset."; return false; }
                if (string.IsNullOrWhiteSpace(character.DefinitionId)) { error = character.name + " has no Definition ID."; return false; }
                if (!pool.UsesSharedCharacters && !FranchiseTraits.Matches(character.TraitIds, requiredTraitId))
                { error = character.DefinitionId + " is missing banner trait " + requiredTraitId + "."; return false; }
                if (pool.Rarity != character.FighterRarity) { error = character.DefinitionId + " rarity does not match its rarity pool."; return false; }
                if (!ids.Add(character.DefinitionId)) { error = "Banner contains duplicate fighter " + character.DefinitionId + "."; return false; }
            }
        }

        if (total != totalRateBasisPoints)
        {
            error = "Rarity rates total " + total + " basis points; expected " + totalRateBasisPoints + ".";
            return false;
        }
        return true;
    }
}
