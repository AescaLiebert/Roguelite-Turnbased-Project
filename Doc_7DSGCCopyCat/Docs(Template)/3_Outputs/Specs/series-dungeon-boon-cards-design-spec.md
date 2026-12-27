---
slug: series-dungeon-boon-cards
status: draft
source: manual
gdd_tags:
  - dungeons
owner: game-design-agent
human_checkpoint: required
next_agent: architect-agent
blocked_by: []
---

# Dungeon Boon Cards

Boon Cards give players a reason to spend Fragments before a difficult encounter. A General Boon fixes a common problem such as low HP, a weak opening hand, or an enemy's burst turn. A series Boon rewards a plan the roster already supports.

| Pool | What you build around | When it pays off |
| --- | --- | --- |
| General | Stats, buffs, debuffs, CRIT, healing, survival, and basic card play | Any roster or encounter type |
| KOF | Ignite, Block, Stun, and stat reduction | You prepare a target for a follow-up or turn a Block into pressure |
| Tekken | Single-target attacks and Pierce | You remove a guarded threat or finish a wounded target |
| Soul Calibur | Tankiness, AoE, and team stats | You weather the opener or gain value from attacking a group |
| Genshin Impact | Elemental Reactions and Power Gauge | You sequence aura application and reactions to accelerate an Ultimate |

## How Boons appear and get used

The current stage map charges **60 Fragments** for the visible Boon and reveals another offer after purchase. Normal, Elite, and Boss victories award **80, 110, and 125 Fragments**. The catalog proposes what the purchased effects do and how players take them into combat. [Fighting Allstar GDD — Dungeon](../../1_Inputs_Templates/GDD_Fighting_Allstar.md#dungeon)

- **Open Circuit** draws from General. On a series tape, the first offer on each Normal/Elite stage is General. The first offer on a Boss stage comes from that tape's series pool. Subsequent purchases alternate between the two pools on that stage. This gives every tape regular access to General Boons and makes the series signature visible at Boss stages.
- Each pool uses a seeded shuffled rotation. Draw through it before reshuffling and avoid a back-to-back repeat when another eligible offer exists. Skip requirements that the eligible owned roster cannot meet, such as a two-fighter setup with only one eligible fighter. Fall back to General if the series pool has no compatible card. Current HP, hand draws, and enemy immunity can affect value in battle. Show those as preview hints where known.
- **Draft assumption.** A Boon is a single-use encounter reward. Start with **two stored copies and one equipped per attempt**. Buy the displayed card, then equip it in team preparation. Buying keeps the stage's combat choices open. Full storage or insufficient Fragments leaves the offer in place.
- A successful launch consumes the equipped copy and closes that stage's shop. A failed launch leaves the copy available. A resumed attempt restores its current trigger state. Defeat or draw ends the effect, and a retry can use another stored Boon. Run completion or abandonment clears stored copies. A victory effect pays out when the result is saved.
- This draft covers stage-card versions of Series Dungeon and Open Circuit. Existing stage-card runs can start with empty Boon storage while retaining their route progress and Fragments. Legacy branching routes and standalone Series Challenge Boss retain their existing flow.

## Reading the card effects

**All new values and limits are starting values for playtesting.** The current shop price, victory rewards, and native combat rules are described separately from proposed tuning.

- **Skill** means a committed player Skill card. An Ultimate qualifies only where it is named. **Direct hit** means a qualifying hit from the resolving card itself. A Block or barrier can still intercept a connected hit. Evaded, immune, or zero-damage packets cannot trigger a hit-based Boon. Check eligibility on the direct packet before barrier absorption. Counters, summons, periodic damage, reflection, and detached reaction damage cannot trigger ordinary Skill or hit conditions.
- A **single-target Skill** has authored single-target damage. An **AoE Skill** has authored area damage, even with one survivor. Cards that ask to hit multiple targets count distinct living enemies at the time of each eligible hit. A reduction or bonus described for one hit affects one packet. A bonus for a whole Skill covers its eligible direct packets. Percentage damage bonuses multiply direct damage before barriers. Pierce and CRIT Chance bonuses use **percentage points** and follow the existing hit formula.
- The **lead** is the first living active ally in formation order. **Lowest HP** compares current HP as a percentage of max HP. Break target ties by formation order. Healing respects caps and recovery restrictions. Gauge bonuses respect gain rules and caps. If a trigger requires a gain or application, it spends only when that result succeeds, except for a fixed opening, victory, or expressly stated resolution window.
- A timed buff or debuff uses the target's turn count and normal expiry. If a card grants a benefit **through the next player turn**, it expires at the end of the upcoming player turn when triggered on the enemy turn, or at the end of the following player turn when triggered on the player turn. A defeated fighter loses attached Boon effects. A reserve takes the slot with its own state.
- Unless specified, a Boon activates once per attempt. A setup can reset on expiry while the Boon stays ready. An effect already granted still expires normally if the player misses its window. Generic stat buffs and debuffs use ordinary dispel, cleanse, and immunity rules. Temporary hit modifiers apply only to qualifying hits.

## General Boons

General Boons appear on every tape. Pick recovery if carried HP is the problem, a defensive Boon if the first enemy turn is dangerous, or a card-play Boon when a stronger opening would help you win before taking damage.

| Boon | Role | Card effect | Pick it when |
| --- | --- | --- | --- |
| Field Rations | Healing | At battle start, heal the lowest-HP injured active ally who can recover by **12% max HP**. | One wounded starter needs to survive the opening. |
| Clean Finish | Run recovery | On victory, each surviving ally who participated heals **8% max HP** in the run after ordinary recovery. | Several fighters need healing and the team is healthy enough to win first. |
| Frontline Drill | Defense stat | At battle start, the lead gains **+15% DEF for 2 turns**. | Your lead already has a workable plan for drawing enemy attacks. |
| Rally Banner | Buff | When a Skill successfully buffs another active ally, give the first such recipient in formation order **+12% ATK for 1 turn** after the Skill resolves. | A support Skill can set up your damage dealer's next play. |
| Suppressing Strike | Debuff | After a Skill's first eligible direct hit on a surviving enemy, apply **−12% ATK for 1 turn** to that target. If the debuff is blocked, the Boon can try on a later qualifying Skill. | One enemy threatens a big damage turn. |
| Clear Head | Cleanse | At the start of a player turn, remove the oldest removable debuff from the lowest-HP living active ally with a removable debuff. | A cleanse can give a vulnerable fighter their cards back or reopen healing. |
| Steady Aim | CRIT | The first eligible direct hit of a Skill that can CRIT gains **+15 percentage points CRIT Chance** for that hit. | You can lead with a high-value hit and your attacker has room below the CRIT cap. |
| Second Wind | Survival | The first opposing direct Skill or Ultimate hit that would defeat a living active ally leaves them at **1 HP**. Resolve after barrier absorption and after existing lethal-hit prevention has had its chance. Later hits can still defeat the ally. | A single heavy hit is the main danger and you have a follow-up heal planned. |
| Opening Drill | Card rank | After normal opening draws and merges, upgrade the leftmost **Rank 1 Skill to Rank 2**. The upgrade itself gives no merge gauge. Run ordinary merge rules afterward. | A stronger opening hand is worth more than defensive insurance. |
| Opening Read | Power Gauge | At battle start, after normal opening gauge is applied, give **1 Power Gauge** to the earliest active ally in formation who can gain it. | A specific fighter can turn an earlier Ultimate into an advantage. |

## KOF — Ignite, Block, and control

Choose whether to open with Ignite or wait for the enemy to swing. In this project's standard rules, Ignite raises damage taken per stack and has no periodic HP tick. A Boon that applies Ignite uses the normal recipe, stack cap, and immunity checks. A **Block** means the native hit outcome. Barrier absorption alone gives no Block credit. [Fighting Allstar GDD — combat and status rules](../../1_Inputs_Templates/GDD_Fighting_Allstar.md)

| Boon | Role | Card effect | Pick it when |
| --- | --- | --- | --- |
| Ember Seal | Ignite setup | After a Skill's first eligible direct hit on a surviving enemy, apply **1 Ignite stack for 2 turns**. A later qualifying Skill can try again if the application fails. | You want a reliable Ignite opener for a follow-up Skill. |
| Heat Check | Ignite payoff | The first direct Skill hit against an enemy that already has Ignite gains **+20% damage**. Check Ignite before the hit. | Your roster can apply Ignite and follow with a heavy hit. |
| Corner Trap | Stun | After a single-target Skill hits a surviving enemy that had **2 or more Ignite stacks** when the Skill began, attempt **1 turn of Stun** after the Skill resolves. If Stun fails, attempt **−15% ATK for 1 turn** on the same target. Spend only if an application succeeds. | You can stack Ignite before a high-threat enemy acts. |
| Guard Training | Block stat | At battle start, the lead gains **+15 percentage points Block Chance for 2 turns**. Use the native chance calculation for each incoming hit. | Your lead is likely to take several blockable hits. |
| Hot Counter | Block into Ignite | When an ally Blocks an enemy Skill or Ultimate hit, apply **1 Ignite stack for 2 turns** to that living attacker after the enemy card finishes. The first Block in that card is the only attempt. | A blocker can mark an attacker for your counterattack. |
| Break Rhythm | Block into stat reduction | When an ally Blocks a Skill or Ultimate hit, apply **−15% ATK and −15% DEF for 1 turn** to the living attacker after that card finishes. Use one bundled debuff application. | You need to weaken the enemy's next attack and make the attacker easier to focus. |
| Cinder Guard | Ignite defense | Reduce the first connected opposing Skill or Ultimate hit from an attacker who already has Ignite by **30%**. | An Ignited attacker is still dangerous enough to warrant a defensive pick. |
| Team Relay | Follow-up | After one ally hits an already-Ignited enemy with a Skill, the first hit by a different ally's Skill on that same enemy this player turn gains **+25% damage** if the target still has Ignite. The first eligible hit sets the target and opener. Clear the setup at turn end. | Two active allies can coordinate hits on the same target. |

A boss keeps its native Stun immunity. Corner Trap shows the ATK Down fallback in the preview and remains ready if both effects are denied. Its value comes from landing a planned interrupt against a vulnerable enemy or softening a resistant boss's next attack.

## Tekken — Single-target damage and Pierce

Decide which enemy is worth committing a strong card to. Pierce modifies the game's native Block and Resistance calculations. These cards put most of their power into one chosen target and retain normal target legality, including Taunt. [Shared damage resolver](../../../../Shared/FightingAllstar.Core/Combat/DamageResolver.cs)

| Boon | Role | Card effect | Pick it when |
| --- | --- | --- | --- |
| Needle Point | Pierce opener | The first single-target Skill that connects gains **+15 percentage points Pierce** on its direct hits. | You need dependable pressure against a guard or a high-Resistance target. |
| Wall Carry | Ranked finisher | The first direct hit of a **Rank 2 or 3 single-target Skill** deals **+25% damage**. | You can prepare a ranked attack for a priority enemy. |
| Focus Fire | Repeated targeting | After a single-target Skill hits a surviving enemy, the next single-target Skill that hits the same enemy this player turn deals **+20% damage** on its first eligible hit. The opening Skill fixes the target until turn end. | Two attacks on one threat are worth leaving the others alone. |
| Perfect Spacing | Hand setup | After a paid manual move that creates no merge, the moved single-target Skill's first direct hit gains **+20 percentage points Pierce** if that exact card is your next paid action this turn. Another paid action or turn end clears the setup. | The hand has a powerful attack and moving it is worth an action slot. |
| Guard Breaker | Block adaptation | When an enemy Blocks a single-target Skill and survives the card, mark that blocker through the next player turn. Your next single-target Skill that hits the marked target gains **+25 percentage points Pierce** on its first eligible hit. Mark the first eligible blocker. | The enemy's guard has already held, and you can hit them again soon. |
| Closing Strike | Execute pressure | The first direct hit of a single-target Skill against an enemy at or below **35% HP** deals **+30% damage**. Check HP just before the hit. | A wounded threat needs to be removed before it can act. |
| Armor Break | Pierce support | After a single-target Skill hits a surviving enemy whose Resistance was higher than the attacker's Pierce on impact, apply **−15 percentage points Resistance for 1 turn** after the card resolves. Use the first qualifying hit in that Skill. | Your team can concentrate several attacks on a resistant target. |
| Threat Assessment | Ultimate denial through damage | The first direct hit of a single-target Skill against an enemy tied for highest Power Gauge deals **+20% damage** if that enemy is at full gauge. | A ready enemy Ultimate makes one target urgent. |

## Soul Calibur — Tankiness, AoE, and team stats

Choose who takes the opening pressure and when to commit a sweep. The strongest group payoffs require multiple enemies. Defensive and formation picks also serve a solo boss fight.

| Boon | Role | Card effect | Pick it when |
| --- | --- | --- | --- |
| Iron Ward | Barrier | At battle start, grant the lead a barrier worth **15% of their max HP for 2 turns**. Use normal barrier rules. | The front fighter needs protection even if early hits come from several enemies. |
| Hold the Line | Heavy-hit mitigation | Reduce the lead's first opposing direct Skill or Ultimate hit by **35%** through the end of the first opposing turn. | One large opening hit matters more than several small hits. |
| Vanguard Standard | Team stats | At battle start, living active allies gain **+10% ATK and +10% DEF for 2 turns**. | You want team-wide value across a short opening window. |
| Sweeping Edge | AoE damage | The first AoE Skill played while **at least 2 enemies are alive** deals **+18% direct damage** to each enemy it hits. Activate on its first eligible hit. | Multiple enemies are healthy enough for a stronger sweep to matter. |
| Broad Guard | AoE defense | After an AoE Skill hits **at least 2 distinct enemies**, living active allies gain **+12% DEF for 1 turn**. Resolve after that Skill. | You can sweep a group before its counterattack. |
| Take the Line | Tank cleanse | The first Skill that successfully applies Taunt to a living active ally with a removable debuff clears their oldest removable debuff after the Skill resolves. | You want your taunter to take over while slowed by a harmful effect. |
| Bulwark Blade | Tank into AoE | When an opposing Skill or Ultimate's direct hit deals HP damage to the living lead while they have an active DEF Up buff or defensive stance, arm that fighter through the next player turn. Their next AoE Skill gains **+20% direct damage** across its targets. | Your tank can absorb an attack and answer with an AoE. |
| Battle Line | Formation support | When an opposing AoE Skill or Ultimate hits **at least 2 allies**, heal the lowest-HP injured active ally who can recover by **10% max HP** after the card resolves. | You expect enemy AoE to leave one survivor vulnerable to the next play. |

## Genshin Impact — Elemental Reactions and Power Gauge

Choose the aura, then choose who triggers the reaction. Use the encounter's existing eligibility, contact, reaction, and Power Gauge rules. Plan around reaction confirmations from the shared engine. A denied output or a secondary spread hit does not qualify as a new primary reaction. Crystallize qualifies when its barrier is successfully granted. [Elemental reaction design](genshin-element-system-design-spec.md)

| Boon | Role | Card effect | Pick it when |
| --- | --- | --- | --- |
| Leyline Spark | Reactor gauge | The first confirmed primary reaction from an ally's Skill gives that ally **1 Power Gauge** if they can gain it. | You can set up an early reaction for the fighter whose Ultimate you want. |
| Aura Survey | Setup and healing | When an ally's Skill places an aura on an enemy that had no reaction-ready aura immediately before that contact, heal the lowest-HP injured active ally who can recover by **8% max HP**. | The first aura application can do double duty as recovery. |
| Crystal Cache | Reaction barrier | The first successfully granted Crystallize barrier from a Skill gets **+25% capacity** at grant time. Keep the native recipient, replacement rules, duration, and cap. | Your team can trigger Crystallize before incoming burst damage. |
| Reaction Weave | Reaction diversity | Record the first confirmed primary reaction type from an allied Skill. On the first different confirmed type from a later Skill, heal the lowest-HP injured active ally by **15% max HP**. Resolve at that second reaction even if the team cannot recover. | Your team can plan two distinct reactions across a longer fight. |
| Star Echo | Ultimate recovery | After an ally's Ultimate confirms a primary reaction, return **1 Power Gauge** to that caster after the card resolves. | You can reserve the right aura for an elemental Ultimate. |
| Swirl Circuit | Gauge distribution | When a Skill's first successful Swirl spreads an aura to another enemy, give **1 Power Gauge** to the active ally other than the caster with the lowest gauge among those who can gain it. | You face a group and want Swirl to charge a second fighter. |
| Thermal Rhythm | Amplifying reaction payoff | After a Skill confirms Melt or Vaporize, arm its caster through the next player turn. Their next elemental Skill's first direct hit gains **+20% damage**. That hit uses normal reaction rules. | One fighter can trigger an amplifying reaction and follow with another strong elemental hit. |
| Elemental Handoff | Setup fighter gauge | Track the first enemy and aura instance successfully placed by an allied Skill. If a different ally's Skill uses that instance as fuel for a confirmed primary reaction this turn, give the aura setter **1 Power Gauge** if eligible. Clear the setup at turn end or when the tracked aura is removed without qualifying. | Your aura setter needs gauge and a teammate can trigger the reaction immediately. |

## Example picks

- **General.** At a Normal/Elite fork, take Field Rations if the wounded starter has to live through the opener. Take Clean Finish if the immediate fight is manageable and several fighters are carrying damage.
- **KOF.** Equip Corner Trap, use natural Ignite skills to reach two stacks, then send a single-target Skill into the enemy that is about to act. On a Stun-immune boss, use the same setup for ATK Down or pick Heat Check for damage.
- **Tekken.** Use Guard Breaker to pressure an enemy that actually Blocks. Use Needle Point if you need Pierce on the opening card without waiting for a Block.
- **Soul Calibur.** Use Broad Guard in an Elite fight with several enemies. Equip Hold the Line before a solo boss with a punishing first swing and put its likely target in the lead slot.
- **Genshin Impact.** With Reaction Weave equipped, a confirmed Melt followed by Crystallize heals the team. With Elemental Handoff, apply an aura with the fighter who needs gauge, then have a different fighter react that turn.

## Combat feedback and edge cases

- Show **Ready**, **Armed** with target or remaining condition, and **Spent** on the Boon indicator. Highlight decisive preview details such as who receives the barrier, whether a Skill is single-target, the tracked reaction type, and visible Stun immunity. Use text and icons alongside color.
- Confirm the payoff with one Boon callout and a short audio cue paired with the ordinary combat result. Use the status icon for Ignite or Stun, the hit marker for Pierce or an AoE bonus, the shield animation for a barrier, and the gauge pips for reaction charge. Multi-hit cards get one Boon callout per activation.
- Evaluate triggers at committed battle events. Planning, undo, replay, and animation skips leave trigger state untouched. Save purchase and offer advancement together. Save consumption with the launched attempt, and apply victory recovery once per result. Boon effects use normal combat checks and never create extra paid actions or new elemental contact packets.
- For a hit-based setup that attempts an after-card effect, finish the card first, then check the named target's survival and eligibility. Once-per-Skill checks follow native packet order. Spend a whole-Skill bonus on the first qualifying hit and carry it only through that card. Keep the block-based Boon ready if the card's attacker is defeated or the status application fails.

## Playtest and tuning

| Scenario | Pass condition | Adjustment if it fails |
| --- | --- | --- |
| First purchase | A player can identify the pool, effect, target, and whether the copy expires after launch. An observer can identify an activation from the HUD and combat result. | Clarify offer text and armed-state cues before changing numbers. |
| General and offer fit | An early and a mature roster each find a usable card in their first General and first compatible series offer. Basic options remain useful when an encounter gives no opening for the signature combo. | Improve eligibility hints and broaden a narrow trigger. If General consistently crowds out series picks, lower its easiest payouts. |
| KOF control | With a fixed hand, the player can deliberately set up Corner Trap. A vulnerable target can be stunned once, an immune boss can receive only the permitted fallback, and barriers alone never count as Blocks. | Fix eligibility and shown feedback first. If control erases too much enemy tempo, raise the Ignite threshold or reduce the fallback stat penalty. |
| Tekken target choice | In a fight with a blocker and an unguarded threat, Pierce can make focusing the blocker worthwhile. In a low-Resistance fight, a finisher or ranked attack should sometimes win the comparison. Multi-hit cards receive the declared packet scope. | Lower open-ended Pierce bonuses or improve the more conditional focus payoff. |
| Soul Calibur group versus boss | Play an Elite wave and a solo boss with the same roster. AoE has clear value in the wave. A defensive pick remains attractive against the boss, and consecutive hits can still threaten a warded lead. | Lower group damage if sweeps trivialize waves, or reduce barrier and mitigation if boss pressure disappears. |
| Genshin sequencing | From a fixed hand, a player can plan the aura and then deliberately charge the intended fighter. Repeated reactions, denied outputs, full gauge, and secondary spread award only what the card says. | Fix reaction attribution and gauge preview first. If an early Ultimate decides too many fights, tighten the quickest gauge trigger. |
| Economy and retries | Run matched Easy and Nightmare routes with no purchases, spend-as-you-go purchases, and saving for the boss. Spending and saving both have useful windows. Reload, defeat, double purchase, and multi-hit tests resolve each purchase and activation exactly once. | Fix save and timing errors before tuning. If players routinely hoard, test the storage limit or an easier trigger. If every purchase is automatic, reduce the strongest low-setup payout before revisiting price. |
