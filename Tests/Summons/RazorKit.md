Razor kit contract
==================

Values come from the user's kit specification. The user clarified that Wolf Within
prevents new card-disable debuffs without suppressing existing disables, and LV.5 healing happens once on casting
the ultimate. LV.5 maps to the existing tier-5 ultimate slot.

An attack against an existing Electro aura grants one permanent Electro Sigil,
worth +10% base Attack. A critical contact against Electro grants one gauge.
Both trigger once per action, including multi-hit and area attacks. There is no
specified stack cap. Reaction packets and wolf packets cannot trigger either rule.
The contact condition is evaluated before this attack consumes or applies an aura.

Ultimate consumes all Sigils, then grants one independent +20% physical damage buff
per Sigil consumed (three Sigils = three buffs = +60%), and Wolf Within for four
complete owner turns, skipping the casting turn's expiry clock. Zero Sigils grant no
physical damage buff. The form adds
25% Basic Stats, rejects newly applied card-use restrictions, and grants an Electro Additional
packet against each attacked target, based on 30% of that target's aggregate primary
damage (50% at tier 5). It uses the existing Additional damage and elemental pipeline.
Tier 5 heals 15% effective max HP once after form entry. Basic Stats follows the
existing HP-ratio preservation rule when maximum HP changes.

Form exit: natural expiry, ordinary buff removal, or defeat ends its reactions and
immunity. Recasting refreshes one form instance. Casting uses the normal ultimate
gauge cost. Each physical bonus is a separate passive-granted buff with its own clock;
recasting does not refresh bonuses from an earlier cast.

Player experience checks:

- Clarity: status names and Sigil stack count expose the active rules; the Electro
  packet carries its element and ultimate/status provenance in combat receipts.
- Motivation: build Attack through Electro setup, then trade the stacks for a timed
  transformation. No new economy or numeric balancing is introduced.
- Response: new category disables are rejected during the form. Disables present
  before casting remain effective until their normal expiry; the form neither cleanses
  nor suppresses them. The form does not grant immunity to ordinary debuffs.
- Satisfaction: existing status HUD, damage text, hit effects and combat audio consume
  normal status/damage events; no new art or custom wolf model is included.
- Fit: uses the project's elemental aura, Additional damage, gauge and turn systems.

Automated verification:

    dotnet run --project Tests/Summons/SummonChecks.csproj -- --razor-only
    dotnet run --project Tools/Razor/MigrateRazor.csproj -- --check

In Unity, call `RazorKitStudioChecks.Run()` to verify the native adapter and visible
Studio controls. The migration touches only Razor metadata, passive and ultimate JSON;
it preserves object references, artwork, source descriptions and skill assets.

Manual playtest:

1. Use physical attacks on neutral and Electro targets. Only Electro grants Sigils.
   Force a critical Electro hit: one extra gauge, once even for multiple hits.
2. Accumulate Sigils and cast ultimate at tiers 0 and 5. All stacks disappear; Basic
   Stats and physical damage increase. Only tier 5 emits one healing event.
3. During the form, apply stun, seal, freeze and each category/rank/card-effect disable.
   Razor remains able to act; an ordinary Attack Down debuff still applies.
   Also apply Attack Disable before casting: ultimate remains available, but attacks
   stay blocked after transformation until that debuff expires. A rejected reapplication
   must not refresh the old debuff's duration.
4. Attack multiple enemies with a multi-hit card. Each gets one Electro follow-up,
   with no recursive packets. Skill use does not heal again.
5. Pass four owner turns or dispel the form. Follow-ups and disable immunity stop.
   An observer should identify Sigils, form duration, and Electro damage from the HUD.
6. Spam/recast form in the lab: one live form and one follow-up per target. Confirm
   ordinary attack feedback and audio still play without duplicate reactions.
