# General Animation Style

## Enter Animation

An entrance should tell the player where they landed, what to look at, and what they can do next. Give each screen one focal element. Keep the surrounding UI steady enough to read while it settles.

### Motion reference

In the reference, the opening loading mark clears to a white field. Around the three-second mark, the Character Select composition is visible. The heading anchors the screen, the character art and yellow shape draw the eye, and the portrait rail, stats, and bottom action frame the selection. Use that hierarchy for entrances that need a featured reveal. Start the game UI reveal when the destination is ready and keep loading feedback tied to actual loading. [Character Select motion reference](https://player.vimeo.com/video/902081654)

### Standard screens

Use [ScreenMotion.Enter](../Assets/Project/Runtime/Presentation/ScreenMotion.cs) for routine navigation. The existing entrance takes 320 ms and uses cubic ease-out. The panel fades in, settles from a small translation, and scales from 98.5% to its authored size. For dialogs, use the shared modal entrance, which starts the dialog content after a 35 ms delay. Keep the destination layout stable throughout.

### Featured screens

Use the same 320 ms window as a starting point for a layered reveal. These are authoring targets measured from the start of the destination entrance.

| Start | Beat | Direction |
| --- | --- | --- |
| 0 ms | Establish the destination | Bring in the heading and background plane. Keep persistent navigation fixed. |
| 40 ms | Reveal the focal element | Fade in one piece of hero art or one large object with a short translation toward its resting position. |
| 90 ms | Reveal controls and supporting information | Bring the selector, details, and primary action in as groups. Keep icon and portrait rows together. |
| 320 ms | Settle | Finish at the authored opacity and transforms. Hand off to idle motion. |

Overlap the beats. Use opacity and small transforms on grouped elements. Keep text, focus indicators, and interaction targets stable. A decorative pattern can drift quietly during idle on its own clipped background layer.

For the Dungeon entrance, establish the cassette deck as the focal element, then reveal the Series selector, difficulty, Phase, recommended CC, rewards, lineup, and Confirm. Keep the existing reward ItemIcons and character portraits as icon-only rows. Selecting a different cassette updates the relevant content in place.

### Unity authoring

- Use the shared C# entrance for ordinary screens and dialogs. Use USS transitions for local hover, focus, and selection feedback.
- Consider Timeline for featured reveals that benefit from editable, overlapping tracks. Give each animated property one owner and let the screen controller own route changes, focus, and input. Decorative shader motion can run independently of the entrance.
- Route entry plays once per visit. Data refreshes and selection changes use local feedback. When a screen is interrupted or detached, cancel its entrance and restore its authored styles. If a reduced-motion option is active, settle immediately or use a brief opacity-only reveal with the same focus and input behavior.

### Review in Play Mode

- Open the screen on a fresh visit and again after Back. Confirm the headline, focal element, and action read in that order.
- Test with pointer and keyboard or controller. Back should work during the reveal. A modal should block input behind it as soon as it opens. Bring focus to the intended control when it becomes visible and actionable.
- Switch routes quickly and reopen the screen. Check for stuck opacity, offset, or scale and for duplicate route actions.
- Check the smallest supported viewport and longer localized text. Confirm the motion leaves labels, portrait rows, and the primary action readable throughout.

See [Combat screen motion](../Tests/CombatPresentation/ScreenMotion.md) for combat-specific behavior.
