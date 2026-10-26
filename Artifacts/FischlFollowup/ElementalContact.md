# Oz passive elemental contact

Root cause: `ApplyPassiveDamageOperation` restricted reaction selection and elemental
contact to `DamageFamily.Normal`. Oz's packet was correctly Additional/Electro, so
it dealt Electro damage but never applied an aura or reacted with remaining fuel.

Normal and Additional recipes now share the elemental-contact path. The packet's
own damage event parents its aura/reaction events. DOT and reaction-output packets
remain terminal, and zero damage from Additional immunity applies no aura. The
existing follow-up dispatch guard prevents another generation of Oz follow-ups.

Verification:

- The new retained-Hydro reaction assertion failed before the fix.
- 544 summon runtime assertions pass, including saved native and reopened Studio
  Fischl, allied/self/Oz Overload, follow-up-owned Electro application, display-state
  playback, retained Hydro, deterministic replay, immunity, and terminal families.
- The focused Unity controller result is recorded in `Review.md`.
- The broader elemental run passes its first 282 assertions, then fails the Swirl
  DOT assertion in `ElementalExpansionChecks.cs:146`. The same failure reproduces
  with this fix disabled in an isolated core copy.
- The Spread run passes 301 accounting assertions and Additional damage checks,
  then fails utility cancellation in `HitReactionChecks.cs:79`. The same failure
  reproduces with this fix disabled in the isolated core copy.

Player check: with Oz active, trigger Overload and observe Electro appear in the
target's elemental row during Oz's follow-up. With Hydro retained, expect
Electro-Charged without an unbounded Oz chain. Repeat with Additional immunity;
the blocked packet must not apply Electro.
