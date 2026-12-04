---
slug: fighting-allstar-tactical-enemy-ai
status: approved
source: manual
gdd_tags: [ai, mechanics, elemental-reactions, actor-camera, tuning]
owner: game-design-agent
human_checkpoint: required
next_agent: qa-agent
blocked_by: []
---

# Tactical enemy AI and enemy deck realignment

## Player experience

The enemy should make the player reconsider a plan they can see coming. A team might deny a dangerous ultimate, protect its own carry with a stance, or build elemental setup across two turns. The player can respond by protecting the threatened fighter, cleansing the setup, taking away the payoff card's gauge, or putting the enemy under enough pressure to abandon its setup. A low-HP fighter can still be the right target when a kill meaningfully cuts into the next turn. Position matters through targeting, formation effects, and reserve entry.

The AI plays the same card and combat rules as the player. Use a single planner for all lineups. The strength of a plan comes from the live roster, cards, statuses, and legal sequences. Optional encounter preferences give a team a recognizable style when several good lines are available. [GDD tactical AI](../../1_Inputs_Templates/GDD_Fighting_Allstar.md#tactical-ai-and-measurable-intelligence)

## Planner before the redesign

| Reported behavior | Cause in the prior implementation |
| --- | --- |
| Pos1 or the lowest-HP fighter keeps getting hit | The finisher and attack templates prefer the weakest or first fighter marked killable. The beam has a weakest-target bonus. The opening board drives many later choices. An AoE can also record Pos1 as its anchor while hitting the full valid target set. [Candidate builder](../../../../Shared/FightingAllstar.Core/Combat/AI/CandidateBuilder.cs) · [Board analyzer](../../../../Shared/FightingAllstar.Core/Combat/AI/BoardAnalyzer.cs) · [Battle engine](../../../../Shared/FightingAllstar.Core/Combat/BattleEngine.cs) |
| Move is often the opener | A candidate template starts with a move, and several scoring stages reward merges and PG. A play that opens a free merge has to compete against those explicit bonuses. [Candidate builder](../../../../Shared/FightingAllstar.Core/Combat/AI/CandidateBuilder.cs) · [Utility scorer](../../../../Shared/FightingAllstar.Core/Combat/AI/UtilityScorer.cs) |
| Drain, dispel, heal, and stance timing feel off | The general scorer estimates damage and support from category, rank, and the opening board. The primary planner's full outcome shortlist is limited to elemental-enabled teams. Draft simulation mostly validates projected card legality, ranks, and hand changes. [Utility scorer](../../../../Shared/FightingAllstar.Core/Combat/AI/UtilityScorer.cs) · [Enemy planner](../../../../Shared/FightingAllstar.Core/Combat/AI/EnemyAiPlanner.cs) · [Plan simulator](../../../../Shared/FightingAllstar.Core/Combat/AI/PlanSimulator.cs) |
| Enemy cards shift but a rank-up can be hard to see | The HUD already removes the played back and compacts the row. The engine emits the play's adjacency merges later, and playback redraws merges instantly inside its hit window. [Enemy hand](../../../../Assets/Project/Runtime/Presentation/Combat/CoreBattleSceneController.EnemyHand.cs) · [Playback](../../../../Assets/Project/Runtime/Presentation/Combat/CoreBattleSceneController.Playback.cs) |

## How the AI chooses a turn

```mermaid
flowchart LR
    A["Visible board and own hand"] --> B["Generate legal plays, targets and moves"]
    B --> C["Simulate each prefix and update the board and hand"]
    C --> D["Compare complete turns and likely replies"]
    D --> E["Commit one ordered queue"]
    E --> F["Play back action and hand events"]
    F --> G["Update battle memory for the next turn"]
```

1. Start from a detached view of the acting side's actual hand and authorized state, both teams' public board, visible combat modifiers, and observed action history. Explicitly project opponent-visible facts when extending the current observation, which clones full fighter internals. Carry applicable encounter rules such as reserve deployment. Use search-only random samples isolated from the combat and draw streams. [Planning observation](../../../../Shared/FightingAllstar.Core/Combat/AI/AiPlanningObservation.cs)
2. At each simulated step, generate plays with every legal single-target choice, one candidate for a fixed group or self effect, and strategically distinct legal moves. Compare a short turn or pass where allowed. Avoid spending work on equivalent moves and preserve candidates for kills, denial, survival, rank-up, and setup through the first pruning pass. Use the same authoritative targeting and hand rules for either side.
3. Resolve plausible prefixes using shared combat rules up to the next action boundary. Read the updated hand IDs and ranks, statuses, legal targets, effective stats, gauge, stance links, and reserve state before expanding the next slot. Read the resolved ability variant, effect steps, and passive timing from the current state. Prefixes stop before end-of-turn effects and refill. Complete turns apply the real turn transition once per sample. Reuse the detached elemental evaluator as a starting point for both ordinary and elemental plans. [Elemental evaluator](../../../../Shared/FightingAllstar.Core/Combat/AI/ElementalPlanEvaluator.cs) · [Battle engine](../../../../Shared/FightingAllstar.Core/Combat/BattleEngine.cs)
4. Score short-listed turns on resolved outcomes and, at higher difficulty, one plausible opponent reply. Build reply hands from legal public roster possibilities and visible information. Use shared sample seeds across competing lines and compare average outcomes and risk of a severe reply. Keep a legal validated fallback available if search stops early. Require the selected sequence to pass the existing draft and commit checks from the opening snapshot. A target or card that appears only in one forecast is an outcome to value, and the draft still determines whether it can be selected. The engine revalidates each action during playback, and the chosen plan stays fixed. [GDD planning and PG](../../1_Inputs_Templates/GDD_Fighting_Allstar.md#cards-planning-and-pg)

Evaluate battle result first, then the expected tactical swing. Score actual HP and shield changes, surviving roles, prevented next-turn actions, expiring statuses and entities, hand quality, and ultimate access. Value an effect once through its consequence where possible. For example, PG lost and the ultimate denied should contribute one coherent denial value. Give ready ultimates value based on what they can accomplish, when they can resolve, and how likely the owner is to survive or stay ready.

| Choice | What makes it worth the action |
| --- | --- |
| Attack and focus fire | Compare lethal probability, the threat removed, reserve entry, overkill, and retaliation. Pressure a healthy Pos2 or Pos3 when stopping their next action matters more than chipping Pos1 or finishing a low-impact fighter. Follow the targeting rules when Guard or taunt intervenes. |
| Move or play the separator | Compare the best complete move line against the best play line. Credit the resulting card rank, meaningful PG breakpoint, and whether the upgrade is usable before a threat or expiry. Both lines get credit for their actual free merges. A move that gains rank while giving up lethal or critical denial loses that comparison. |
| Deplete and ultimate rush | Apply the authored amount at its authored timing. Immediate drain from 5 PG is valuable when it removes a pending ultimate or prevents generation for a dangerous next turn. A target-end drain can land after the enemy already used it. Check gauge-loss protection, recovery or refill paths, and stronger denial from lethal or control. On the AI's side, concentrate PG on the fighter whose ready ultimate has the best forecasted swing and usable timing, then switch focus if that fighter is disabled, exposed, or no longer the best payoff. |
| Buff and stance removal | Evaluate which removable effects matter, whether their impact persists into the reply, and which line opens after removal. Cancel a counter or taunt before committing an attack when that unlocks a higher-value hit. Evaluate protected or expiring buffs through their real remaining value. |
| Healing, cleanse, and stance | Use effective healing and survival through the expected reply. Cleanse Infect before healing when legal. Prefer a stance when it redirects a dangerous hit, protects a critical ally, or creates a credible counter window. These lines remain candidates at every difficulty. |
| Conditional attacks and passives | Evaluate requirements at the action's actual resolution point. Weakpoint checks a qualifying target debuff, Amplify uses eligible caster buffs, and Co-Destruction uses eligible target debuff count. Order a setup before the payoff when it beats immediate pressure. If setup can be cleansed or expires first, discount the future payoff. [Attack effect rules](../../../../Shared/FightingAllstar.Core/Combat/AttackEffectSystem.cs) |

**Example turn.** Pos1 is low HP. Pos2 is at 5 PG with a dangerous ultimate, and Pos3's removable stance redirects single-target attacks. A legal line can cancel Pos3's stance, immediately drain Pos2, then land a conditional hit on the newly exposed target. If the same board offers a reliable kill on Pos2 after stance cancel, value the kill against the drain line using the remaining action and the incoming reserve. A player who protects the stance, gauges, or payoff target changes which line wins.

## Roles across the roster

Infer each fighter's current opportunities from typed ranks, targeting, effects and their timing, passive triggers and conditions, effective stats, and current hand. A fighter can provide setup in one turn and become the finisher in the next. Keep cached descriptors tied to the content version, with optional data hints for unusual interactions that are hard to surface during pruning. Hints help generate candidates. The resolved combat value decides which line wins. Each new effect family needs a shared evaluator or coverage fixture that works across every fighter using it. [GDD content contract](../../1_Inputs_Templates/GDD_Fighting_Allstar.md#target-architecture-direction)

- **Burst** reserves actions or PG for a high-impact window. It chooses the relevant target, prepares the required buff or aura, and cashes in while that setup is still live. Razor gives a useful fixture because attacks into Electro can build Sigils and his ultimate converts them into a follow-up window. Holding that ultimate only pays if the additional setup is worth the risk of losing the window. [Razor kit](../../../../Shared/FightingAllstar.Core/Content/GenshinRazorKit.cs)
- **Driver** repeatedly enables contacts, applications, and linked effects. Kaeya can apply Frost Bite, then Barbara's Hydro hit can trigger Freeze and heal an ally through her passive. Anemo Lumine can spread eligible setup with Swirl. Kaeya's direct drain and Barbara's target-end Dissolve illustrate why the effect deadline matters alongside the role. [Genshin kits](../../../../Shared/FightingAllstar.Core/Content/GenshinStarterRoster.cs)
- **Elemental eligibility and timing** come from the battle rules, including the full Genshin roster requirement with SUB. Evaluate which source owns the contact, which valid aura stacks will be consumed or preserved, how much remaining setup would be lost, and whether a second or third action can use the result. Include authored delayed summons and retaliation contacts. Ordinary DOT, generic reflect, and reaction output follow their existing eligibility rules. [GDD elemental reactions](../../1_Inputs_Templates/GDD_Fighting_Allstar.md#genshin-inspired-elemental-reactions)

## What the AI learns during battle

Keep a small per-battle record of forecast versus outcome for resolved effects. Index it by fighter, skill or variant, rank, effect, and relevant conditions such as target mitigation, the caster's effective attack band, and whether the keyword requirement held. Attribute results to the card's event lineage, including delayed effects when they resolve. Compare like with like. Cap any adjustment, shrink estimates with little evidence, and decay older evidence. Tune those parameters in Battle Lab. Discard this memory after the match.

Use the memory to correct uncertain estimates and improve candidate ordering on the next AI turn. Exact mechanics take effect immediately in every simulation. If Attack Down explains the lower damage, the effective stat already changes the forecast. If a debuff now enables Weakpoint, the active condition gets its full modeled value immediately. Repeated unexplained underperformance can lower the estimate in that specific context. Skip canceled actions, deterministic fizzles, overkill clipping, and ordinary random variance as negative evidence. Keep lethal, survival, and rule legality ahead of any learned adjustment.

## Enemy Deck Realign

| Playback step | Required behavior |
| --- | --- |
| Queue committed | Create the existing rank-only ghosts from the committed queue. Selected cards can dim in hand. Queue ghosts represent intent, and hand cards retain their live identities until authority consumes or removes them. |
| Card played | On authoritative `CardPlayed`, identify the hand card by ID, fly its back out, and close the gap. Keep the remaining order, card size, capacity-based spacing, and existing right anchor. An action spent on a Move uses its own movement feedback. |
| Merge at the action boundary | Apply all authoritative hand events to the playback model in event order. Carry an action/batch identifier on play-caused adjacency merges so the visual layer can stage them through the hit window. At the post-action presentation barrier, show merges in recorded order, update ranks, and settle before the next queue entry begins. Preserve the engine's existing merge, passive, gauge, and effect timing. Draw-, effect-, and KO-driven changes retain their own causes. |
| Fizzle, discard, and skip | A fizzle with no removal advances only its queue slot. A disabled card's `CardRemoved` closes its gap and may trigger a merge, with its real PG and rank changes. A merge-consumed or defeated card cannot be replaced in the committed queue. On skip or reconnect, snap both rows to the supplied authoritative playback state and clear staged motion. If combat ends, resolve the final hand facts and pending-slot cancellations before leaving playback. |

Start from the existing 120 ms hand reflow, horizontal motion, and rank flash. Use a brief merge cue in the card row with the existing sound and reduced-motion behavior. On narrow landscape and PC layouts, the player should be able to follow the disappearing card and the surviving rank, while camera and actor timing remain driven by the action. The realignment phase adds no draw or action. Draw and ultimate readiness follow the real turn transition. [Deck feedback contract](../../../../Tests/CombatPresentation/DeckFeedback.md) · [GDD actor and camera](../../1_Inputs_Templates/GDD_Fighting_Allstar.md#actor-and-camera-state-architecture)

**Chain fixture.** Start with `[A R2, A R1, B R1, A R1, C R1]`, where the A cards share owner and skill. Play B. The R1 pair merges, then its R2 survivor merges with the original leftmost R2. The hand settles as `[A R3, C R1]`, with the original leftmost A ID surviving. Queue that survivor as the next play in a fixture where the ability is legal. Verify the R3 resolves, only the recorded PG changes occur, the animation preserves order and privacy, and skipping converges on the same snapshot.

## Challenge and verification

| Area | Acceptance |
| --- | --- |
| Target and timing | Put a dangerous 5-PG target in Pos2 or Pos3 and permute the slots. Verify the AI chooses between direct drain, lethal, and control based on the projected reply. Cover taunt removal, important versus expiring buffs, disabled cards, Infect before healing, and stance interception. |
| Hand and sequencing | Cover free separator merges versus move-first, a move that is best because it unlocks a stronger rank or PG breakpoint, merge survivor IDs, same-turn cleanse, upgraded or variant ranks, reserve entry, and terminal queue cancellation. Confirm visible enemy merge chains, fizzle/discard distinction, and skip/reconnect parity in normal playback. |
| Kit and adaptation | Cover Weakpoint, Amplify, and Co-Destruction conditions before and after setup. Exercise directional reactions, delayed contacts, preserved and consumed fuel, and a mixed roster. Verify that repeated contextual residuals can change close choices and that a restored condition or stat can immediately make a card valuable again. |
| Fairness and replay | With the same observation and fixed seed and work budget, permute the opposing private hand and live RNG. Require identical chosen plans and untouched live RNG. Replay the accepted command. Check the projected target, rank, and hand transition against authoritative event traces. |
| Difficulty and feel | Use the same legal choices for every tier. Start with shallow search on Standard and widen the beam and reply forecast on Expert. Add variety by choosing among similarly good plans with different purposes, while retaining decisive lines. In Battle Lab, capture the chosen order, target, rank, PG pivot, and plain-language reason. Use paired side swaps and playtests to check that stronger teams feel purposeful and that players can identify and use a counter on their next attempt. |

The GDD's Expert gate is at least 20 forced-choice fixtures, at least 65% wins versus the baseline across 200 paired-side games, a beam width of 32, one opponent-turn lookahead, and server planning p95 at or below 250 ms. Use fixed work budgets for reproducibility and separately measure latency under a full hand with several legal targets. The existing 24-turn desktop baseline measured 483 ms mean planning time and 1,612 ms maximum in this checkout under .NET 10. Cache validated content and equivalent prefixes, then reserve sampled reply evaluation for the final shortlist. Measure server p95 on the reference tier. [GDD tuning](../../1_Inputs_Templates/GDD_Fighting_Allstar.md#tuning-register--source-values-and-starting-hypotheses) · [Prototype test plan](../TestPlans/fighting-allstar-prototype-test-plan.md)

### Delivery order

1. Ship shared outcome evaluation, legal target enumeration, and enemy hand realignment together. Validate against the current planner and record reasons for the selected actions.
2. Add bounded reply search and roster-role inference, then tune ultimate rush, support, and elemental teams in paired Battle Lab sessions.
3. Add battle-local corrections after validating predicted versus actual outcomes. Review game feel on landscape touch and PC, especially reaction-heavy teams and chain-merge pacing.

### Runtime tuning

The local dungeon session uses Standard search on Easy through Hard and enables Expert search on Extreme and Nightmare. Expert expands the beam and evaluates a sampled opponent reply. Battle-local memory corrects comparable resolved damage and recovery contacts. Tactical search also evaluates status, gauge, and elemental outcomes through the shared resolver.

### Existing rules to reconcile separately

The GDD describes lowest-valid-slot fallback and one refill batch. The inspected runtime uses seeded random fallback after taunt and can merge between draws in a refill loop. Forecast the executable rules for this proposal so it stays in sync with battle playback. Changing either rule needs its own mechanics decision and fixtures. [GDD card rules](../../1_Inputs_Templates/GDD_Fighting_Allstar.md#cards-planning-and-pg) · [Battle engine](../../../../Shared/FightingAllstar.Core/Combat/BattleEngine.cs) · [Card rules](../../../../Shared/FightingAllstar.Core/Combat/CardRules.cs)
