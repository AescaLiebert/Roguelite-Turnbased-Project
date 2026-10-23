# Summon playback polish — 2026-10-23

Scope: playback stability and capacity feedback. No models or balance values changed.

The old view stack advanced only its top animation. An outer action ending while another layer remained on top waited indefinitely: its completion clock could no longer reach the clip duration. All layers now advance independent clocks; only the top layer selects the visible pose. Windup and recovery still gate the event stream using actual clip duration.

Absorption is an automatically retired visual overlay. It updates capacity immediately and adds no blocking wait before damage presentation. Removal still cancels pending actions and plays its removal clip. Disabled presenters release waits, and Skip/rebuild clears action tokens.

All entity overhead text, including missing-art fallback text and per-frame label formatting, was removed. Only entities with positive maximum capacity create a world-space capacity bar. Its filled Image uses a valid sprite, clamps its ratio, and does not receive pointer events. Capacity updates on authoritative absorption facts and snapshot synchronization. Other summons have no overhead UI. Owner and lifetime details remain in status inspection.

Verification:

- Unity `BattleEntityPlaybackChecks.Run()` passed: interleaved completion (outer End before inner End), real windup/recovery waits, nonblocking absorption, half-capacity fill, Skip/rebuild, owner removal, Oz playback, missing-profile fallback, and no overhead text. Simulation observed 29 windup frames, 19 remaining recovery frames after overlapping windups, and zero blocking absorption frames at 60 simulation steps/second.
- Focused backend harness: 291 assertions passed; build had zero warnings/errors.
- The first Editor run exposed Unity's requirement to strip clip events using `AnimationUtility`. Editor clip sanitization now uses that API; player builds retain the runtime API. After recompilation, the complete regression rerun passed and the Unity console reported zero errors. Result: `PlaybackPolishChecks.txt`.

Reproduce in Unity via `BattleEntityPlaybackChecks.Run()` (Editor script), or execute it through Unity MCP. The checks use a temporary preview scene and do not enter Play mode or change the active scene. These deterministic playback checks do not replace a full interactive battle playtest.
