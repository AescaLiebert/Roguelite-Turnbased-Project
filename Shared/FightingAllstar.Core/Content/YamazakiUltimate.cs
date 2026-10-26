using System.Linq;

namespace FightingAllstar.Core.Content
{
    /// <summary>Authoring helper; the ultimate's saved status owns both bonuses.</summary>
    public static class YamazakiUltimate
    {
        public const string CharacterId = "fighter.pre-release.yamazaki97";
        public const string StatusId = "status.orochi-blood";
        public const string EffectId = CharacterId + ".ultimate-orochi-blood";

        public static void Upgrade(CharacterDefinition character)
        {
            if (character?.Id != CharacterId) return;
            var tier = character.UltimateTiers.Single(t => t.Tier == 5);
            tier.Effect.Sequence.RemoveAll(s => s.Effect?.Id == EffectId);
            tier.Effect.Sequence.Insert(0, new CardEffectStep { Timing = CardEffectTiming.BeforeAction,
                Effect = new EffectStepDefinition { Id = EffectId, Kind = EffectKind.ApplyStatus,
                    Target = EffectTargetScope.Self, StatusDurationOverride = 2,
                    StatusRecipe = new StatusRecipeDefinition { Id = StatusId, NameKey = "Orochi Blood",
                        Polarity = StatusPolarity.Buff, Behavior = StatusBehavior.Stat,
                        DurationClock = StatusDurationClock.TargetTurnEnd, DefaultDuration = 2, SkipApplyingTurnEnd = true,
                        Modifiers = {
                            new StatModifierDefinition { Target = ModifierTarget.AttributeAdvantageDamageDealt,
                                Operation = ModifierOperation.PercentagePoints, Amount = 6000 },
                            new StatModifierDefinition { Target = ModifierTarget.Stat, Stat = StatId.Attack,
                                Operation = ModifierOperation.PercentOfBase, Amount = 80, MissingHealthStepBp = 100 } } } } });
        }
    }
}
