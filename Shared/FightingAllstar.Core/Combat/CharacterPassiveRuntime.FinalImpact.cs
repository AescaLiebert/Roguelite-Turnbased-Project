using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;

namespace FightingAllstar.Core.Combat
{
    public static partial class CharacterPassiveRuntime
    {
        // An on-attack additional-damage program is atomic, including its branches and resource costs.
        // Promote the program rather than extracting damage commands and evaluating conditions twice.
        private static PassiveDamageTiming ImpactDamageTiming(PassiveReactionDefinition rule)
        {
            bool Additional(IEnumerable<PassiveCommandDefinition> commands) => commands?.Any(c =>
                c?.Kind == PassiveCommandKind.ExecuteEffect && c.Effect?.Kind == CardEffectOperationKind.Damage &&
                c.Effect.Damage?.Family == DamageFamily.Additional && !c.Effect.Damage.AfterActionFollowUp) == true;
            bool Program(IEnumerable<PassiveActionDefinition> actions) => actions?.Any(a => a != null &&
                (Additional(a.Commands) || Program(a.Children) || Program(a.ElseChildren))) == true;
            return rule.Trigger == PassiveEventKind.DamageResolved &&
                (Additional(rule.Commands) || Additional(rule.ElseCommands) || Program(rule.Actions))
                ? PassiveDamageTiming.FinalHit : rule.DamageTiming;
        }
    }
}
