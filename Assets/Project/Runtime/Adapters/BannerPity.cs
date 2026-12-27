using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using Random = UnityEngine.Random;

[Serializable]
public sealed class BannerPity
{
    public const int Step = 50, Cycle = 300;
    public const string DefaultBannerId = "a742caf9d72a4d4e8dbf25a7f7d62b45";
    public string bannerId;
    public int pulls;
    // Store outstanding claims separately so crossing 300 never discards a reward.
    public int[] pending = new int[Cycle / Step];

    public static bool IsMilestone(int threshold) =>
        threshold >= Step && threshold <= Cycle && threshold % Step == 0;

    public int Ready(int threshold) => IsMilestone(threshold) ? pending[threshold / Step - 1] : 0;

    public void AddPulls(int count)
    {
        for (int i = 0; i < count; i++)
        {
            pulls++;
            if (pulls % Step == 0) pending[pulls / Step - 1]++;
            if (pulls == Cycle) pulls = 0;
        }
    }

    public static DungeonRewardReceipt MaterialReward(int threshold, IReadOnlyList<CharacterObject> pool)
    {
        var reward = new DungeonRewardReceipt { Id = "pity-" + Guid.NewGuid().ToString("N") };
        if (threshold == 150)
        {
            // Use a series that the banner's fighters actually consume for upgrades.
            var badges = pool.Select(c => ItemCatalog.SeriesId(c.MaterialSeriesId)).Distinct()
                .Where(id => ItemCatalog.Find(id) != null).ToArray();
            if (badges.Length == 0) throw new InvalidOperationException("No matching series badge.");
            reward.Items.Add(new ItemAmount { ItemId = badges[Random.Range(0, badges.Length)], Amount = 5 });
            return reward;
        }
        var kind = threshold == 50 ? ItemKind.SubPhaseMaterial : ItemKind.PhaseMaterial;
        var options = ItemCatalog.UpgradeMaterials().Where(item => item.Kind == kind).ToArray();
        var count = threshold == 50 ? 10 : 7;
        for (int i = 0; i < count; i++)
        {
            var id = options[Random.Range(0, options.Length)].Id;
            var stack = reward.Items.Find(item => item.ItemId == id);
            if (stack == null) reward.Items.Add(new ItemAmount { ItemId = id, Amount = 1 });
            else stack.Amount++;
        }
        return reward;
    }
}

public sealed class FighterGrant
{
    public CharacterObject Character;
    public bool IsNew, EarnedCrest;
    public int ConstellationTier, Coins, Tokens;

    public static int OverflowCoins(FighterRarity rarity) =>
        rarity == FighterRarity.R ? 500 : rarity == FighterRarity.SR ? 1500 :
        rarity == FighterRarity.SSR || rarity == FighterRarity.FES ? 15000 : 0;
}
