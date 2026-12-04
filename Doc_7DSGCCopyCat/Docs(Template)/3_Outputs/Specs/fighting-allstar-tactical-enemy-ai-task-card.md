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

# Tactical enemy AI task card

## Player-facing goal

Make opposing 3v3 teams pressure the player's plan through readable target choices, card sequences, and team synergies. Support the shared character catalog through common battle rules and make the opposing hand visibly settle after a card is spent.

## Source and scope

- Source is the owner's request in this chat for smarter targeting, moves, support, ultimate timing, elemental roles, battle-local adaptation, and enemy Deck Realign.
- Feature design covers the existing tactical planner and the enemy hand presentation, including reserve entry where the battle rules allow it.
- Inspection starts at the shared combat AI, `BattleEngine`, `PlanDraft`, the Unity enemy hand and playback controllers, and the existing combat checks. The GDD's `ai`, `mechanics`, `elemental-reactions`, `actor-camera`, and `tuning` sections provide the design constraints. [Fighting Allstar GDD](../../1_Inputs_Templates/GDD_Fighting_Allstar.md)

## Acceptance criteria

- Specify how the AI evaluates each legal target and sequences attack, move, support, resource control, and conditional effects from the live battle state.
- Specify roster-scale role inference, elemental Burst and Driver behavior, and bounded adaptation to observed outcomes.
- Specify which events drive enemy hand realignment, how chained merges appear, and how the hand and queue behave across fizzle, skip, and terminal resolution.
- Define forced-choice fixtures, replay and observation checks, and a playtest gate for challenge and player counterplay.

## Review checkpoint

The owner approved the design for implementation in this chat. Playtest difficulty and animation timing in the running game. [Tactical enemy AI design spec](fighting-allstar-tactical-enemy-ai-design-spec.md)
