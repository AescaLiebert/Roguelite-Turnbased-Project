# Artifact main and substat table

This is the authored artifact balance table used by `ArtifactRules`. “Leather” in the supplied slot list is interpreted as the existing **Feather** slot; Sand and Circlet use the existing **Sand Clock** and **Crown** slots. The minimum main value is the value at **+0** and the maximum is the value at **+20**, with linear growth between those levels. Main stats have no quality or rarity multiplier.

## Fixed main stats

Every main stat is a percentage.

| Slot | Main stat | +0 | +20 |
|---|---|---:|---:|
| Flower | Max HP% | 7.0% | 46.6% |
| Feather | ATK% | 7.0% | 46.6% |
| Sand Clock | DEF% | 8.7% | 58.3% |

## Goblet and Crown main stats

Both slots draw from the same pool below.

| Main stat | +0 | +20 | Combat stat |
|---|---:|---:|---|
| Pierce | 4.35% | 29.15% | Pierce |
| Resistance | 2.35% | 15.55% | Resistance |
| Regenerate | 2.35% | 15.55% | Regeneration |
| Crit Rate | 2.35% | 15.55% | Critical Chance |
| Crit Damage | 4.65% | 31.10% | Critical Damage |
| Crit Resistance | 2.35% | 15.55% | Critical Resistance |
| Crit Defense | 4.65% | 31.10% | Critical Defense |
| Recovery Rate | 2.35% | 15.55% | Recovery |
| Lifesteal | 2.35% | 15.55% | Life Steal |
| Block Chance | 2.35% | 15.55% | Block Chance |
| Block Power | 4.65% | 31.10% | Block Power |
| DOT Dealt | 3.50% | 23.30% | Damage Over Time Dealt |
| Damage Dealt | 3.50% | 23.30% | Global Damage Dealt |

## Shared substat pool: all five slots

The listed base is the maximum value of **one** SSR quality roll after halving. Initial lines and each earned milestone use this same table. Resistance is absent from the substat pool. Additional Damage Dealt is a substat only.

| Substat | Base value per roll | Stored base |
|---|---:|---:|
| HP flat | 149 | 149 |
| ATK flat | 10 | 10 |
| DEF flat | 11.5 | 11.5 |
| HP% | 2.915% | 291.5 bp |
| ATK% | 2.915% | 291.5 bp |
| DEF% | 3.645% | 364.5 bp |
| Pierce | 2.56% | 256 bp |
| Regenerate | 1.945% | 194.5 bp |
| Crit Rate | 1.945% | 194.5 bp |
| Crit Damage | 3.885% | 388.5 bp |
| Crit Resistance | 1.945% | 194.5 bp |
| Crit Defense | 3.885% | 388.5 bp |
| Recovery Rate | 1.945% | 194.5 bp |
| Lifesteal | 1.945% | 194.5 bp |
| Block Chance | 1.945% | 194.5 bp |
| Block Power | 3.885% | 388.5 bp |
| DOT Dealt | 2.56% | 256 bp |
| Damage Dealt | 2.56% | 256 bp |
| Additional Damage Dealt | 2.56% | 256 bp |

One percent is stored as 100 basis points. Basic percentage lines add a percentage of the unequipped basic stat. Secondary rates add percentage points to the corresponding combat rate.

## Quality and rarity

Each initial line and milestone gain rolls quality independently from **0.7 through 1.0**, inclusive. Quality uses a 0.0001 step so the stored calculation remains deterministic. The basic percentage main stats keep their original values. Other main stats, every substat base, and each substat upgrade gain are halved. Substat storage keeps half-basis-point precision through the integer roll calculation, then floors once to the stored whole unit:

`substat roll = floor(original base × quality × rarity multiplier / 2)`

| Rarity | Stars | Rarity multiplier | Initial substat count |
|---|---:|---:|---:|
| Common | 1 | 0.2 | 0 |
| Uncommon | 2 | 0.4 | 1 |
| Rare | 3 | 0.6 | 2 |
| SR | 4 | 0.8 | 3 |
| SSR | 5 | 1.0 | 4 |

For example, one SSR ATK% roll is `floor(583 × quality / 2)`, producing 204–291 bp (2.04%–2.91%). One Uncommon flat ATK roll is `floor(20 × quality × 0.4 / 2)`, producing 2–4 ATK. Rarity scaling applies to substat rolls only; the listed main-stat endpoints are the same across rarities.

## Identity and enhancement rules

- An artifact draws one allowed main stat. Flat main stats are absent from this table.
- A substat cannot repeat the exact main identity or another substat identity. Flat ATK and ATK% are distinct identities.
- At +6, +12 and +18, randomly choose one existing substat and add one independently rolled gain. The same line can improve more than once. Common artifacts have no substats, so they skip these events.
- +20 is the cap and has no additional substat milestone.
- Each artifact seed fixes its quality rolls and milestone choices. Drafting, changing materials, canceling, reopening, and splitting an enhancement preserve the same outcome for each earned milestone.
- The reviewed values and costs are revalidated before materials are spent. Persisting a failed upgrade restores the previous inventory.

DOT Dealt affects Damage Over Time and the existing DOT-to-elemental-reaction bonus bridge. Additional Damage affects only the Additional family. Global Damage Dealt applies once through the correct branch for each damage family. These are separate stats; DOT and Additional are never treated as interchangeable names.

## Existing saved artifacts

Schema 3 updates saved artifacts to this table once. The migration retains instance/source identity, set, slot, seed, level, EXP, equipped owner and Favourite protection. Existing flat basic mains convert to their corresponding basic percentage track. Eligible main and substat identities remain; removed identities, duplicates and exact main/substat overlaps are deterministically replaced from the allowed pool. Substat values are rebuilt using the persisted seed, authored quality and rarity formula, and every earned +6/+12/+18 gain. Normalizing a current-schema artifact preserves its valid rolls.

Combat Class and Reflect Damage still exist for other game systems; they are excluded from the artifact roll table. Existing active dungeon snapshots remain frozen; new account equipment snapshots use the updated table.

## Verification

Run `dotnet run --project Tests/ArtifactEnhancement/ArtifactEnhancementChecks.csproj -c Release` from the project root. The checks cover all main endpoints/slots/rarities, all 19 substat bases, quality limits and integer rounding, generated pool coverage and exclusion, migration, actual stat application, independent DOT/Additional/global damage effects, committed roll persistence, review validation, and resource protection.
