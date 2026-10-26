#if UNITY_EDITOR
using FightingAllstar.Core.Content;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public sealed partial class CharacterCreatorStudioWindow
    {
        private void DrawBattleEntityDefinition(VisualElement parent, BattleEntityDefinition entity, string path)
        {
            var basics = Node(parent, "SUMMON / GEO CONSTRUCT"); basics.name = path;
            DrawStatusFields(basics, entity, path, "Id", "NameKey", "PresentationKey", "Category", "Placement", "Duration");
            KitFold(parent, "Absorption & shields", path + ".absorption", p => {
                DrawStatusFields(p, entity, path, "CapacitySourceStat", "CapacityCoefficientBp", "CapacityIsShield", "ProtectionPriority");
                Body(p, "Shield capacity uses the protected ally's current shield efficiency. Capacity is shared by the team.", "studio-subtle");
            });
            KitFold(parent, "Removal reward", path + ".reward", p => {
                DrawStatusFields(p, entity, path, "RewardRemovalCauses", "DepletedTargets");
                ToggleControl(p, "Grant status on configured removal", entity.DepletedStatus != null,
                    v => entity.DepletedStatus = v ? new StatusRecipeDefinition { Id = entity.Id + ".removal-reward", Behavior = StatusBehavior.Stat } : null, true);
                if (entity.DepletedStatus != null)
                {
                    DrawAbilityStatusBasics(p, entity.DepletedStatus, path + ".reward.status");
                    DrawAbilityStatusDefinition(p, entity.DepletedStatus, path + ".reward.status");
                }
            });
            KitFold(parent, "Actions & auras", path + ".actions", p => DrawStatusFields(p, entity, path,
                "MarkerRecipe", "TurnEndAttack", "ActionTarget", "ActOnBothSidesTurnEnd", "AttackCoefficientPerDotDealtBp",
                "OnHitStatuses", "Auras", "ReactionFollowUp"));
        }
    }
}
#endif
