# Current-contact damage reduction

In Character Creator Studio, use **Before Damage Commit**, event actor **Enemies**, event target **Self**, and **Blocked required**. Add an **Execute Effect** command with operation **Reduce Current Damage**, target **Self**, and **Damage reduction (%) = 45** for Chizuru's authored passive.

Block and critical rolls have already resolved at this stage. The operation reduces that contact's rounded damage before construct absorption, shields, incoming HP caps, and HP loss. It does not apply a status, consume another RNG roll, or affect a later unblocked contact. Event activation scope permits each blocked hit of a multiple-hit attack to receive the reduction. Amounts must be between 0% and 100%; several eligible reductions compose in their authored order.

Run `Tests/CombatPresentation/Run.ps1 -CurrentDamageOnly` from the repository root. The checks cover blocked/nonblocked/critical multiple-hit attacks, first-contact reduction, shield allocation, absence of statuses, unchanged RNG usage, validation, Studio compilation, JSON round-trip, and the saved Chizuru passive.

For an editor smoke test, inspect Chizuru's passive and confirm 45% is shown directly. In Battle Lab, compare otherwise identical blocked and unblocked attacks: only blocked hits should receive the extra reduction, with no status icon added to either fighter.
