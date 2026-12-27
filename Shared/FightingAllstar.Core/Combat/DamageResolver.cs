using System;
using System.Numerics;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static class DamageResolver
    {
        /// <summary>Uses exact basis-point fractions and floors once, after all calculation stages.</summary>
        public static DamageResult Resolve(DamagePacket packet, StatBlock attacker, StatBlock defender,
            int currentHealth, int currentShield, int critRollBp, int blockRollBp, bool surviveAtOne = false)
        {
            if (packet == null || packet.Policy == null) throw new ArgumentNullException(nameof(packet));
            if (attacker == null || defender == null) throw new ArgumentNullException("Stats cannot be null.");
            var policy = packet.Policy;
            var family = policy.Family;
            var isTrue = family == DamageFamily.True;
            var profile = policy.AuthoredProfile;
            var explicitTrue = isTrue && profile?.ExplicitTrueDamage == true;
            var legacyTrue = isTrue && !explicitTrue;
            var normalFormula = family == DamageFamily.Normal || isTrue || family == DamageFamily.Destructive;
            var numerator = new BigInteger(Math.Max(0, packet.BaseAmount));
            var denominator = BigInteger.One;
            var critical = false;
            var blocked = false;

            if (family == DamageFamily.Spread)
            {
                // Copied settled damage: no second offense/crit/defense/element formula.
                if (!policy.BypassGenericReduction)
                    Multiply(ref numerator, ref denominator, Math.Max(0, 10000L - policy.IncomingDecreaseBp), 10000);
            }
            else if (normalFormula)
            {
                var baseAmount = Math.Max(0, packet.BaseAmount);
                var coeffBp = Math.Max(0, packet.CoefficientBp);
                var keywordFactorBp = Math.Max(0, packet.KeywordFactorBp);
                var pierceBp = Math.Max(0L, attacker.PierceBp);
                var defense = (!policy.BypassDefense && !legacyTrue) ? Math.Max(0, defender.Defense) : 0L;
                var resistanceBp = (policy.BypassResistance || legacyTrue) ? 0L : Math.Max(0L, defender.ResistanceBp);

                // 7DS Grand Cross order:
                // Crit and Block apply to the offensive skill multiplier before defense subtraction
                var critOrBlockBp = 10000L;
                if (family != DamageFamily.Destructive)
                {
                    var critChance = Clamp(attacker.CritChanceBp - defender.CritResistanceBp, 0, 10000);
                    if (!policy.CannotCrit && (policy.GuaranteedCritical || critRollBp >= 0 && critRollBp < critChance))
                    {
                        critOrBlockBp = Math.Max(10000L, (long)attacker.CritDamageBp - defender.CritDefenseBp);
                        critical = true;
                    }
                    else
                    {
                        var blockChance = Clamp(defender.BlockChanceBp - attacker.PierceBp, 0, 10000);
                        if (!policy.CannotBlock && blockRollBp >= 0 && blockRollBp < blockChance)
                        {
                            critOrBlockBp = Math.Max(0L, 10000L - defender.BlockPowerBp);
                            blocked = true;
                        }
                    }
                }

                var attributeBp = Math.Max(0L, (long)policy.AttributeFactorBp);

                // Skill Offensive Power = ATK * Card% * KeywordFactor * Crit/Block * Attribute
                // Base denominator scale for skill power is 10^16 (10000^4)
                var skillPowerNumerator = new BigInteger(baseAmount)
                    * coeffBp
                    * keywordFactorBp
                    * critOrBlockBp
                    * attributeBp;

                // Pierce Damage = ATK * max(0, Pierce% - Resistance%)
                // Scale is 10,000. Bring to 10^16 scale by multiplying by 10^12 (1_000_000_000_000L)
                var netPierceBp = Math.Max(0L, pierceBp - resistanceBp);
                var piercePowerNumerator = new BigInteger(baseAmount) * netPierceBp * 1_000_000_000_000L;

                // Total Offense = Skill Damage + Pierce Damage
                var totalOffenseNumerator = skillPowerNumerator + piercePowerNumerator;

                // Attacker bonus damage (e.g. Joe95 aura passive, damage dealt buffs) calculates first on attacker's attack
                var trueBonus = explicitTrue ? Math.Max(0, profile.TrueDamageBonusBp) : legacyTrue ? 3000 : 0;
                var conditionalOutgoing = critical ? 0 : Math.Max(0, policy.NonCriticalOutgoingIncreaseBp);
                var outgoingBp = Math.Max(0L, 10000L + policy.OutgoingIncreaseBp - policy.OutgoingDecreaseBp +
                    conditionalOutgoing + trueBonus);
                var finalOffenseNumerator = totalOffenseNumerator * outgoingBp;

                // Barrier base-damage reduction (e.g. Sophitia's Barrier): strips the un-bonused base
                // skill damage (ATK * Card% * Attribute) by BaseDamageReductionBp, preserving crit,
                // keyword, outgoing bonus multipliers, pierce excess, and Additional/DOT/True families.
                if (policy.BaseDamageReductionBp > 0 && !legacyTrue && !policy.BypassGenericReduction)
                {
                    var reductionBp = Math.Min(10000L, policy.BaseDamageReductionBp);
                    var baseSkillAtScale20 = new BigInteger(baseAmount)
                        * coeffBp
                        * attributeBp
                        * 1_000_000_000_000L;
                    var baseReduction = baseSkillAtScale20 * reductionBp / 10000L;
                    finalOffenseNumerator = BigInteger.Max(BigInteger.Zero, finalOffenseNumerator - baseReduction);
                }

                // In-contact with target defense: ATK-anchored ratio mitigation ATK / (ATK + DEF)
                // so low-ATK hits never clamp to zero, while high Card%/Crit/Outgoing multipliers
                // do not erode the defender's DEF mitigation curve.
                var scale20 = new BigInteger(10_000_000_000_000_000L) * 10000;
                if (finalOffenseNumerator <= 0)
                {
                    numerator = BigInteger.Zero;
                    denominator = BigInteger.One;
                }
                else if (defense <= 0)
                {
                    numerator = finalOffenseNumerator;
                    denominator = scale20;
                }
                else
                {
                    var defenseAnchor = attacker.Attack > 0 ? (long)attacker.Attack : baseAmount;
                    if (defenseAnchor <= 0)
                    {
                        numerator = BigInteger.Zero;
                        denominator = BigInteger.One;
                    }
                    else
                    {
                        numerator = finalOffenseNumerator * defenseAnchor;
                        denominator = scale20 * (defenseAnchor + defense);
                    }
                }
                // Excess Resistance (above attacker Pierce) mitigates damage via 10000 / (10000 + excessResBp),
                // so high Resistance remains meaningful even against Charge (DEF=0) and is countered by Shatter (RES=0).
                var excessResistanceBp = Math.Max(0L, resistanceBp - pierceBp);
                if (excessResistanceBp > 0 && numerator > 0)
                    Multiply(ref numerator, ref denominator, 10000L, 10000L + excessResistanceBp);
                if (legacyTrue || policy.BypassGenericReduction)
                    Multiply(ref numerator, ref denominator, Math.Max(0, 10000L + policy.IncomingIncreaseBp + (policy.Element == ElementId.None ? policy.PhysicalReceivedIncreaseBp : 0)), 10000);
                else
                    Multiply(ref numerator, ref denominator,
                        Math.Max(0, 10000L + policy.IncomingIncreaseBp - policy.IncomingDecreaseBp +
                            (policy.Element == ElementId.None ? policy.PhysicalReceivedIncreaseBp : 0)), 10000);

                Multiply(ref numerator, ref denominator, Math.Max(0, packet.VarianceBp), 10000);
                numerator = BigInteger.Max(BigInteger.Zero, numerator);
            }
            else
            {
                // Additional starts with its own authored percentage of the selected stat.
                // Periodic DOT packets carry a snapshotted amount and neutral coefficient;
                // direct DOT recipes retain their coefficient until the shared final floor.
                if (family == DamageFamily.Additional || family == DamageFamily.ElementalReaction || family == DamageFamily.DamageOverTime)
                    Multiply(ref numerator, ref denominator, Math.Max(0, packet.CoefficientBp), 10000);
                Multiply(ref numerator, ref denominator,
                    Math.Max(0, 10000L + policy.FamilyDealtIncreaseBp - policy.FamilyDealtDecreaseBp), 10000);
                var familyReceivedNet = policy.BypassGenericReduction
                    ? 10000L + policy.FamilyReceivedIncreaseBp
                    : 10000L + policy.FamilyReceivedIncreaseBp - policy.FamilyReceivedDecreaseBp;
                Multiply(ref numerator, ref denominator, Math.Max(0, familyReceivedNet), 10000);
            }

            if (!normalFormula && family != DamageFamily.Spread && policy.Element == ElementId.None)
                Multiply(ref numerator, ref denominator, Math.Max(0, 10000L + policy.PhysicalReceivedIncreaseBp), 10000);

            // Element stages remain exact until the shared final floor/cap; legacy packets use neutral factors.
            Multiply(ref numerator, ref denominator, Math.Max(0, policy.DotBridgeFactorBp), 10000);
            Multiply(ref numerator, ref denominator, Math.Max(0, policy.ElementFactorBp), 10000);
            Multiply(ref numerator, ref denominator, Math.Max(0, policy.ElementResistanceFactorBp), 10000);
            Multiply(ref numerator, ref denominator, Math.Max(0, policy.AmplificationBp), 10000);
            Multiply(ref numerator, ref denominator, Math.Max(0, policy.ExplosionFactorBp), 10000);
            // Final tier gate: applies to all damage families as the last formula stage before rounding and DamageCap.
            Multiply(ref numerator, ref denominator,
                Math.Max(0L, 10000L + policy.FinalDealtIncreaseBp - policy.FinalDealtDecreaseBp), 10000);
            var bypassFinal = legacyTrue || profile?.BypassFinalReduction == true;
            var finalTakenNet = bypassFinal
                ? 10000L + policy.FinalTakenIncreaseBp
                : 10000L + policy.FinalTakenIncreaseBp - policy.FinalTakenDecreaseBp - Math.Max(0, policy.FinalReductionBp);
            Multiply(ref numerator, ref denominator, Math.Max(0L, finalTakenNet), 10000);
            var unbounded = numerator <= 0 ? BigInteger.Zero : BigInteger.Divide(numerator, denominator);
            var familyIgnoresCap = family == DamageFamily.Additional || family == DamageFamily.DamageOverTime;
            var capped = !policy.BypassDamageCap && !familyIgnoresCap && unbounded >= Math.Max(0, policy.DamageCap);
            if (capped) unbounded = BigInteger.Min(unbounded, Math.Max(0, policy.DamageCap));
            var damage = (int)BigInteger.Min(int.MaxValue, unbounded);
            // Split the completed formula, including defense/pierce/cap, rather than charging
            // defense once per slice. Remainder allocation preserves the exact integer total
            // when rolls/stats match. Each packet still owns its independent crit/block roll.
            var hits = Math.Max(1, Math.Min(10, packet.HitCount));
            var hit = Math.Max(1, Math.Min(hits, packet.HitIndex));
            damage = (int)((long)damage * hit / hits - (long)damage * (hit - 1) / hits);

            var result = new DamageResult { FormulaDamage = damage, CalculatedDamage = damage,
                WasCritical = critical, WasBlocked = blocked, WasEndured = damage == 0,
                WasCapped = capped, AllocationSurviveAtOne = surviveAtOne };
            Allocate(result, policy, currentHealth, currentShield);
            return result;
        }

        /// <summary>Allocates the already rounded contact; never repeats formula stages or random rolls.</summary>
        public static void Allocate(DamageResult result, DamagePolicy policy, int currentHealth, int currentShield)
        {
            if (result == null || policy == null) throw new ArgumentNullException();
            var damage = Math.Max(0, result.FormulaDamage - result.ConstructAbsorbed);
            var shield = Math.Max(0, currentShield);
            var health = Math.Max(0, currentHealth);
            var efficiency = Math.Max(1, policy.ShieldEfficiencyBp);
            var absorbed = policy.BypassShield ? 0 : (int)Math.Min(damage, (long)shield * efficiency / 10000);
            var shieldLost = policy.BypassShield || damage == 0 ? 0 : absorbed >= (long)shield * efficiency / 10000
                ? shield : (int)Math.Min(shield, ((long)absorbed * 10000 + efficiency - 1) / efficiency);
            shield -= shieldLost;
            var hpDirected = Math.Max(0, damage - absorbed);
            var executes = policy.Family == DamageFamily.Destructive && hpDirected >= health && health > 0;
            var healthLost = executes ? health : Math.Min(health, hpDirected);
            if (result.AllocationSurviveAtOne && !policy.BypassSurviveAtOne && health > 0 && healthLost >= health)
                healthLost = health - 1;
            health -= healthLost;
            if (executes && policy.BypassSurviveAtOne) health = 0;

            result.ShieldAbsorbed = absorbed;
            result.HpDirectedDamage = hpDirected;
            result.ShieldLost = shieldLost;
            result.HealthLost = healthLost;
            result.RemainingHealth = health;
            result.RemainingShield = shield;
            result.Executed = executes && health == 0;
        }

        private static void Multiply(ref BigInteger numerator, ref BigInteger denominator, long factor, long scale)
        {
            if (numerator <= 0 || factor <= 0) { numerator = BigInteger.Zero; return; }
            numerator *= factor;
            denominator *= scale;
        }

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
