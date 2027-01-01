#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public sealed partial class CharacterCreatorStudioWindow
    {
        private StudioActionNode NewAction(StudioActionKind kind)
        {
            var node = new StudioActionNode { Id = "action." + Guid.NewGuid().ToString("N"), Kind = kind, Name = kind.ToString(),
                ResourceKey = "resource.new", StatusRecipeId = "status.new" };
            if (kind == StudioActionKind.Branch) node.ConditionRootId = NewLeaf();
            if (kind == StudioActionKind.ForEachTarget) node.Query = NewQuery(EffectTargetScope.AllEnemies);
            _document.Actions.Add(node); return node;
        }

        private void DrawAction(VisualElement parent, string id, HashSet<string> path, int depth, bool inspectorOnly = false)
        {
            if (depth > 64 || !path.Add(id ?? "")) { Body(parent, "Action/module cycle or excessive depth at " + id, "studio-error"); return; }
            var action = _document.Actions.FirstOrDefault(a => a.Id == id);
            if (action == null) { Body(parent, "Missing action " + id, "studio-error"); return; }
            var block = new Foldout { text = ActionFoldoutHeading(action), value = depth == 0, name = action.Id };
            block.AddToClassList("studio-node"); parent.Add(block);
            var nameField = new TextField("Action node name") { value = action.Name ?? "" };
            nameField.tooltip = "A designer-facing label for this node. It does not change the action ID or runtime behavior.";
            nameField.RegisterValueChangedCallback(e => Edit("Rename action node", () => action.Name = e.newValue));
            nameField.RegisterValueChangedCallback(_ => block.text = ActionFoldoutHeading(action));
            block.Add(nameField);
            EnumControl(block, "Action kind", action.Kind, v =>
            {
                action.Kind = (StudioActionKind)v;
                if (action.Kind == StudioActionKind.Module) { action.Children.Clear(); action.ElseChildren.Clear(); PruneActions(); }
                if (action.Kind == StudioActionKind.Branch && string.IsNullOrEmpty(action.ConditionRootId)) action.ConditionRootId = NewLeaf();
                if (action.Kind == StudioActionKind.ForEachTarget && action.Query == null) action.Query = NewQuery(action.Target);
            }, true);
            if (action.Kind == StudioActionKind.Branch)
            {
                Section(block, "IF"); DrawCondition(block, action.ConditionRootId, new HashSet<string>(), 0);
            }
            else
            {
                ToggleControl(block, "Guard this action", !string.IsNullOrEmpty(action.ConditionRootId), v =>
                { action.ConditionRootId = v ? NewLeaf() : null; PruneConditions(); }, true);
                if (!string.IsNullOrEmpty(action.ConditionRootId)) DrawCondition(block, action.ConditionRootId, new HashSet<string>(), 0);
            }
            switch (action.Kind)
            {
                case StudioActionKind.Command: DrawCommand(block, action); break;
                case StudioActionKind.ForEachTarget:
                    IntControl(block, "Maximum targets (1–32)", action.MaximumTargets, v => action.MaximumTargets = v);
                    DrawQuery(block, action.Query); break;
                case StudioActionKind.SpendResource:
                case StudioActionKind.TransferResource:
                    ResourcePicker(block, "Resource", action.ResourceKey, v => action.ResourceKey = v);
                    IntControl(block, "Amount", action.Amount, v => action.Amount = v);
                    ParameterBinding(block, "Amount source", action.AmountParameterId, StudioParameterUnit.Integer, v => action.AmountParameterId = v);
                    if (action.Kind == StudioActionKind.TransferResource)
                    {
                        IntControl(block, "Recipient cap", action.ResourceCap, v => action.ResourceCap = v);
                        Body(block, "Transfers from owner to OperationTarget. Use inside a target loop to choose the recipient. Both values commit before observers run.", "studio-subtle");
                    }
                    else Body(block, "Exact spend from owner. Insufficient funds execute the failure branch without consuming resources.", "studio-subtle");
                    break;
                case StudioActionKind.ConsumeStatusLayers:
                    StatusPicker(block, "Status", action.StatusRecipeId, v => action.StatusRecipeId = v);
                    IntControl(block, "Layer count", action.Amount, v => action.Amount = v);
                    ParameterBinding(block, "Layer source", action.AmountParameterId, StudioParameterUnit.Integer, v => action.AmountParameterId = v);
                    ToggleControl(block, "Only statuses applied by owner", action.StatusOwnerOnly, v => action.StatusOwnerOnly = v);
                    ToggleControl(block, "Require full amount", action.RequireFullAmount, v => action.RequireFullAmount = v);
                    EnumControl(block, "Removal reason", action.RemovalReason, v => action.RemovalReason = (StatusRemovalReason)v);
                    TextControl(block, "Consumed count binding", action.ResultBinding, v => action.ResultBinding = v);
                    Body(block, "Consumes OperationTarget layers, oldest first. Children can read the removal snapshot and bound count.", "studio-subtle"); break;
                case StudioActionKind.Module:
                    ChoiceControl(block, "Module", _document.Modules.Select(m => m.Id).ToList(), action.ModuleId, v => action.ModuleId = v, true);
                    var module = _document.Modules.FirstOrDefault(m => m.Id == action.ModuleId);
                    if (module != null)
                    {
                        Body(block, "Shared module: " + module.Name + ". Editing the module updates every local call.", "studio-subtle");
                        if (inspectorOnly) Button(block, "Edit shared module", () => Navigate("modules", module.Id));
                        else DrawAction(block, module.RootActionId, new HashSet<string>(path), depth + 1);
                    }
                    break;
            }
            if (action.Kind != StudioActionKind.Module && !inspectorOnly)
            {
                var guarded = action.Kind == StudioActionKind.SpendResource || action.Kind == StudioActionKind.TransferResource || action.Kind == StudioActionKind.ConsumeStatusLayers;
                DrawActionChildren(block, action.Children, guarded ? "ON SUCCESS" : action.Kind == StudioActionKind.Branch ? "THEN" : "NEXT · IN ORDER", path, depth);
                if (guarded || action.Kind == StudioActionKind.Branch || !string.IsNullOrEmpty(action.ConditionRootId))
                    DrawActionChildren(block, action.ElseChildren, guarded ? "ON FAILURE" : "ELSE", path, depth);
            }
            Body(block, action.Id, "studio-code");
        }

        private void DrawActionChildren(VisualElement parent, List<string> children, string label, HashSet<string> path, int depth)
        {
            Section(parent, label);
            foreach (var child in children.ToArray())
            {
                DrawAction(parent, child, new HashSet<string>(path), depth + 1);
                var row = Row(parent);
                Button(row, "Remove step", () => Edit("Remove action reference", () => { children.Remove(child); PruneActions(); PruneConditions(); }, true));
                Button(row, "Move up", () => Edit("Reorder action", () => MoveUp(children, child), true));
            }
            var addKind = new EnumField("New step", StudioActionKind.Command); parent.Add(addKind);
            Button(parent, "+ Add step", () => Edit("Add action", () => children.Add(NewAction((StudioActionKind)addKind.value).Id), true));
        }

        private void DrawCommand(VisualElement parent, StudioActionNode node, bool native = false, bool? calculationOverride = null,
            PassiveEventKind? triggerOverride = null)
        {
            var command = node.Command;
            var trigger = triggerOverride ?? _document.Rules.Find(r => r.Id == _selectedRule)?.Trigger;
            var incoming = trigger == PassiveEventKind.BeforeDamageCommit;
            var calculation = calculationOverride ?? (trigger == PassiveEventKind.BeforeDamage);
            bool Local(PassiveCommandKind k) => k == PassiveCommandKind.GuaranteeCurrentCritical || k == PassiveCommandKind.IncreaseCurrentAttackPercent || k == PassiveCommandKind.IncreaseCurrentCritChancePercent ||
                k == PassiveCommandKind.IncreaseCurrentDamageDealtPercent || k == PassiveCommandKind.IgnoreCurrentTargetCritDefensePercent ||
                k == PassiveCommandKind.IncreaseCurrentDamageDealtByBaseStatPercent || k == PassiveCommandKind.IncreaseCurrentDamageDealtByEffectiveStatPercent;
            var kinds = Enum.GetValues(typeof(PassiveCommandKind)).Cast<PassiveCommandKind>()
                .Where(k => (incoming ? k == PassiveCommandKind.ExecuteEffect : Local(k) == calculation) || k == command.Kind).ToArray();
            if (incoming) Body(parent, "Block and critical results are known. Reduce only this incoming hit before shields and HP loss; no status is applied.", "studio-subtle");
            if (calculation) Body(parent, "This stage accepts fixed modifiers for the current hit. State-changing actions are rejected by validation.", "studio-subtle");
            ChoiceControl(parent, "Command", kinds.Select(k => k.ToString()).ToList(), command.Kind.ToString(), v =>
            {
                command.Kind = (PassiveCommandKind)Enum.Parse(typeof(PassiveCommandKind), v);
                if (command.Kind == PassiveCommandKind.GuaranteeCurrentCritical)
                { command.Amount = 1; command.ValueSource = PassiveValueSource.Fixed; }
                if (command.Kind == PassiveCommandKind.ExecuteEffect && command.Effect == null)
                    command.Effect = NewOperation(incoming ? CardEffectOperationKind.ReduceCurrentDamage : CardEffectOperationKind.ChangePowerGauge);
            }, true);
            if (command.Kind == PassiveCommandKind.SetAbilityVariant)
            {
                SkillChoice(parent, node.Command.SkillId, v => command.SkillId = v);
                ChoiceControl(parent, "Variant", _document.AbilityVariants.Where(v => v.SkillId == command.SkillId).Select(v => v.Definition.Id)
                    .Concat(_document.EditingCharacter.Skills.Where(s => s.Id == command.SkillId).SelectMany(s => s.Variants.Select(v => v.Id))).Distinct().ToList(),
                    command.VariantId, v => command.VariantId = v);
                ToggleControl(parent, "Unlocked", command.VariantUnlocked, v => command.VariantUnlocked = v);
                return;
            }
            if (command.Kind == PassiveCommandKind.GuaranteeCurrentCritical)
            {
                Body(parent, "Every qualifying hit critically strikes, regardless of Crit Resistance. Explicit Cannot Crit still applies.", "studio-subtle");
                return;
            }
            if (command.Kind == PassiveCommandKind.ExecuteEffect) DrawOperation(parent, node, native, incoming);
            else
            {
                if (command.Kind == PassiveCommandKind.IncrementCounter || command.Kind == PassiveCommandKind.SetCounter)
                {
                    ResourcePicker(parent, "Resource", command.CounterKey, v => command.CounterKey = v);
                    var sharedResource = _document.Resources.Find(r => r.Id == command.CounterKey);
                    if (sharedResource == null) IntControl(parent, "Resource cap", command.CounterCap, v => command.CounterCap = v);
                    else Body(parent, "Shared maximum: " + sharedResource.Cap + " · edit in Resources & statuses", "studio-subtle");
                }
                var statScaled = command.Kind == PassiveCommandKind.IncreaseCurrentDamageDealtByBaseStatPercent ||
                    command.Kind == PassiveCommandKind.IncreaseCurrentDamageDealtByEffectiveStatPercent;
                if (Local(command.Kind) && !statScaled)
                    BasisPointPercentControl(parent, "Bonus (%)", command.Amount, v => command.Amount = v);
                else if (!statScaled) IntControl(parent, "Amount", command.Amount, v => command.Amount = v);
                if (statScaled)
                {
                    EnumControl(parent, command.Kind == PassiveCommandKind.IncreaseCurrentDamageDealtByEffectiveStatPercent ? "Source effective stat" : "Source base stat", command.ScalingStat, v => command.ScalingStat = (StatId)v);
                    BasisPointPercentControl(parent, "Stat scale (%)", command.ScalingCoefficientBp, v => command.ScalingCoefficientBp = v);
                }
                if (command.Kind == PassiveCommandKind.IncreaseCurrentDamageDealtPercent &&
                    (command.ValueSource == PassiveValueSource.OwnerCounter || command.ValueSource == PassiveValueSource.OwnerStatusStacks))
                    TextControl(parent, command.ValueSource == PassiveValueSource.OwnerCounter ? "Owner counter key" : "Owner status recipe ID",
                        string.IsNullOrEmpty(command.ValueBinding) ? command.CounterKey : command.ValueBinding,
                        v => { command.ValueBinding = v; command.CounterKey = v; });
                if (!native) ParameterBinding(parent, "Amount source", node.AmountParameterId, StudioParameterUnit.Integer, v => node.AmountParameterId = v);
            }
            if (native || incoming) return;
            var expression = new Foldout { text = "Event values and typed bindings", value = false }; parent.Add(expression);
            ChoiceControl(expression, "Value basis", AvailableValueSources(node.Id).Select(v => v.ToString()).ToList(), command.ValueSource.ToString(),
                v => command.ValueSource = (PassiveValueSource)Enum.Parse(typeof(PassiveValueSource), v), true);
            if (command.ValueSource == PassiveValueSource.Binding) BindingPicker(expression, "Value binding", node.Id, command.ValueBinding, false, v => command.ValueBinding = v);
            if (command.Kind == PassiveCommandKind.ExecuteEffect)
            {
                var fields = new List<PassiveEffectBindingField> { PassiveEffectBindingField.None, PassiveEffectBindingField.Magnitude };
                if (command.Effect?.Kind == CardEffectOperationKind.Damage) fields.AddRange(new[] { PassiveEffectBindingField.DamageCoefficientBp, PassiveEffectBindingField.DamageFixedAmount });
                if (command.Effect?.Kind == CardEffectOperationKind.Heal) fields.AddRange(new[] { PassiveEffectBindingField.HealCoefficientBp, PassiveEffectBindingField.HealFixedAmount });
                if (command.Effect?.Kind == CardEffectOperationKind.ApplyStatus) fields.Add(PassiveEffectBindingField.StatusStackCount);
                ChoiceControl(expression, "Computed field", fields.Select(f => f.ToString()).ToList(), command.EffectBinding.ToString(), v => command.EffectBinding = (PassiveEffectBindingField)Enum.Parse(typeof(PassiveEffectBindingField), v));
                IntControl(expression, "Multiplier", command.Amount, v => command.Amount = v);
                ParameterBinding(expression, "Multiplier source", node.MultiplierParameterId, StudioParameterUnit.Integer, v => node.MultiplierParameterId = v);
            }
            IntControl(expression, "Scale (basis points)", command.ScalingCoefficientBp, v => command.ScalingCoefficientBp = v);
            Body(expression, "Computed value = basis × multiplier × scale / 10000. Removed layers and damage/healing values come from committed trigger facts.", "studio-subtle");
        }

        private static CardEffectOperationDefinition NewOperation(CardEffectOperationKind kind) => new CardEffectOperationDefinition {
            Kind = kind, Target = kind == CardEffectOperationKind.Summon ? EffectTargetScope.Self : EffectTargetScope.TriggerTarget, Magnitude = kind == CardEffectOperationKind.ReduceCurrentDamage ? 0 : 1,
            Summon = kind == CardEffectOperationKind.Summon ? new BattleEntityDefinition { Id = "entity." + Guid.NewGuid().ToString("N") } : null,
            Damage = kind == CardEffectOperationKind.Damage ? new DamageEffectRecipe { CoefficientBp = 10000 } : null,
            Value = kind == CardEffectOperationKind.Heal ? new EffectValueDefinition { Source = EffectValueSource.TargetMaxHealth, CoefficientBp = 2000 } : null,
            Status = kind == CardEffectOperationKind.ApplyStatus ? new StatusApplicationRecipe { StatusRecipeId = StandardEffectDatabase.CreateStatusRecipes().FirstOrDefault()?.Id } : null };

        private void DrawOperation(VisualElement parent, StudioActionNode node, bool native = false, bool incoming = false)
        {
            var op = node.Command.Effect;
            ChoiceControl(parent, "Operation", StudioAuthoringCatalog.Operations
                .Where(k => incoming ? k == CardEffectOperationKind.ReduceCurrentDamage : k != CardEffectOperationKind.ReduceCurrentDamage)
                .Select(k => k.ToString()).ToList(), op.Kind.ToString(),
                v => node.Command.Effect = NewOperation((CardEffectOperationKind)Enum.Parse(typeof(CardEffectOperationKind), v)), true);
            if (op.Kind == CardEffectOperationKind.ReduceCurrentDamage)
            {
                ChoiceControl(parent, "Operation target", new List<string> { "Self", "TriggerTarget" }, op.Target.ToString(),
                    v => op.Target = (EffectTargetScope)Enum.Parse(typeof(EffectTargetScope), v));
                BasisPointPercentControl(parent, "Damage reduction (%)", op.Magnitude, v => op.Magnitude = v);
                if (!native) ParameterBinding(parent, "Reduction source", node.AmountParameterId, StudioParameterUnit.BasisPoints, v => node.AmountParameterId = v);
                return;
            }
            EnumControl(parent, "Operation target", op.Target, v => op.Target = (EffectTargetScope)v);
            ToggleControl(parent, "Use target query", op.TargetQuery != null, v => op.TargetQuery = v ? NewQuery(op.Target) : null, true);
            if (op.TargetQuery != null) DrawQuery(parent, op.TargetQuery);
            if (op.Kind == CardEffectOperationKind.ApplyElementalAura)
                EnumControl(parent, "Aura element", op.Element, v => op.Element = (ElementId)v);
            if (op.Kind == CardEffectOperationKind.CastAbility)
            {
                EnumControl(parent, "Cast mode", op.CastMode, v => op.CastMode = (CastAbilityMode)v, true);
                if (op.CastMode == CastAbilityMode.OwnSkill)
                    IntControl(parent, "Skill slot (1 or 2)", op.CastSkillSlot, v => op.CastSkillSlot = Math.Max(1, Math.Min(2, v)));
                if (op.CastMode != CastAbilityMode.OwnUltimate)
                    IntControl(parent, "Card rank (1–3)", op.CastCardRank, v => op.CastCardRank = Math.Max(1, Math.Min(3, v)));
                ToggleControl(parent, "Consume Power Gauge", op.CastConsumePowerGauge, v => op.CastConsumePowerGauge = v);
                if (op.CastMode != CastAbilityMode.OwnUltimate)
                    ToggleControl(parent, "Cast as counter", op.CastAsCounter, v => op.CastAsCounter = v);
            }
            if (op.Kind == CardEffectOperationKind.Damage)
            {
                var damageBased = node.Command.ValueSource == PassiveValueSource.EventDamage &&
                    node.Command.EffectBinding == PassiveEffectBindingField.DamageFixedAmount;
                if (damageBased)
                    BasisPointPercentControl(parent, "Damage dealt used for follow-up (%)", node.Command.ScalingCoefficientBp,
                        v => node.Command.ScalingCoefficientBp = v);
                DrawDamagePacket(parent, op.Damage, node.Id, damageBased);
            }
            else if (op.Kind == CardEffectOperationKind.Heal)
            {
                var damageBased = node.Command.ValueSource == PassiveValueSource.EventDamage && node.Command.EffectBinding == PassiveEffectBindingField.HealFixedAmount;
                if (damageBased)
                {
                    BasisPointPercentControl(parent, "Damage dealt healed (%)", node.Command.ScalingCoefficientBp,
                        v => node.Command.ScalingCoefficientBp = v);
                    BasisPointPercentControl(parent, "Heal value multiplier (%)", op.Value.CoefficientBp,
                        v => op.Value.CoefficientBp = v);
                    Body(parent, "Recovery combines the configured damage-dealt share × heal value multiplier and the added source-stat term in one heal.", "studio-subtle");
                }
                else
                {
                    EnumControl(parent, "Healing basis", op.Value.Source, v => op.Value.Source = (EffectValueSource)v);
                    IntControl(parent, "Heal coefficient (bp)", op.Value.CoefficientBp, v => op.Value.CoefficientBp = v);
                    IntControl(parent, "Fixed healing", op.Value.FixedAmount, v => op.Value.FixedAmount = v);
                }
                IntControl(parent, "Maximum healing", op.Value.MaximumAmount, v => op.Value.MaximumAmount = v);
                EnumControl(parent, "Add source stat", op.Value.AdditiveSourceStat, v => op.Value.AdditiveSourceStat = (StatId)v);
                BasisPointPercentControl(parent, "Added source stat (%)", op.Value.AdditiveSourceStatCoefficientBp, v => op.Value.AdditiveSourceStatCoefficientBp = v);
                ToggleControl(parent, "Multiply by owner stat", op.Value.UseMultiplyByOwnerStat, v => op.Value.UseMultiplyByOwnerStat = v, true);
                if (op.Value.UseMultiplyByOwnerStat)
                {
                    EnumControl(parent, "Multiplier stat", op.Value.MultiplyByOwnerStat, v => op.Value.MultiplyByOwnerStat = (StatId)v);
                    BasisPointPercentControl(parent, "Multiplier base (%)", op.Value.MultiplyByOwnerStatBaseBp, v => op.Value.MultiplyByOwnerStatBaseBp = v);
                    Body(parent, "Multiplies the resolved heal by (base% + owner's stat%).", "studio-subtle");
                }
            }
            else if (op.Kind == CardEffectOperationKind.ApplyStatus) DrawStatusApplication(parent, op.Status);
            else if (op.Kind == CardEffectOperationKind.Summon)
            {
                op.Target = EffectTargetScope.Self;
                op.TargetQuery = null;
                if (op.Summon == null) Button(parent, "Configure entity", () => Edit("Configure entity", () =>
                    op.Summon = new BattleEntityDefinition { Id = "entity." + Guid.NewGuid().ToString("N") }, true));
                else DrawBattleEntityDefinition(parent, op.Summon, "operation." + op.Id + ".entity");
            }
            else if (op.Kind == CardEffectOperationKind.Cleanse || op.Kind == CardEffectOperationKind.RemoveStatus)
            {
                EnumControl(parent, "Remove polarity", op.RemovePolarity, v => op.RemovePolarity = (StatusPolarity)v);
                TextControl(parent, "Only recipe (empty = any)", op.RemoveRecipeId, v => op.RemoveRecipeId = v);
                if (op.Kind == CardEffectOperationKind.RemoveStatus)
                    TextControl(parent, "Only tag (empty = any)", op.RemoveTag, v => op.RemoveTag = v);
                ToggleControl(parent, "Remove all matches", op.RemoveAll, v => op.RemoveAll = v, true);
                if (!op.RemoveAll)
                    IntControl(parent, "Max removals per target (0 = 1)", op.RemoveMaxCount, v => op.RemoveMaxCount = Math.Max(0, v));
            }
            else IntControl(parent, op.Kind == CardEffectOperationKind.ChangePowerGauge ? "Gauge change (-5…5)" : "Rank change (-2…2)", op.Magnitude, v => op.Magnitude = v);
            if (!native && op.Kind != CardEffectOperationKind.Cleanse && op.Kind != CardEffectOperationKind.RemoveStatus)
                ParameterBinding(parent, "Fixed amount / layer binding", node.AmountParameterId, StudioParameterUnit.Integer, v => node.AmountParameterId = v);
            if (!native && (op.Kind == CardEffectOperationKind.Damage || op.Kind == CardEffectOperationKind.Heal))
                ParameterBinding(parent, "Coefficient binding", node.CoefficientParameterId, StudioParameterUnit.BasisPoints, v => node.CoefficientParameterId = v);
        }

        private void DrawDamagePacket(VisualElement parent, DamageEffectRecipe damage, string id, bool eventDamage = false)
        {
                TextControl(parent, "Acting summon (definition or presentation key)", damage.ActingEntityKey, v => damage.ActingEntityKey = v);
                EnumControl(parent, "Damage element", damage.DamageElement, v => damage.DamageElement = (ElementId)v);
                DamageFamilyControl(parent, damage.Family, StandardDotRules.TypeFor(damage, id), (family, type) => {
                    damage.Family = family; damage.DotType = type;
                });
                EnumControl(parent, "Scaling stat", damage.Scaling, v => damage.Scaling = (StatScaling)v);
                EnumControl(parent, "Stat source", damage.StatSource, v => damage.StatSource = (DamageStatSource)v);
                if (damage.Scaling == StatScaling.SpecificStat) EnumControl(parent, "Specific stat", damage.ScalingStat, v => damage.ScalingStat = (StatId)v);
                IntControl(parent, "Damage coefficient (bp)", damage.CoefficientBp, v => damage.CoefficientBp = v);
                if (!eventDamage) IntControl(parent, "Fixed damage", damage.FixedAmount, v => damage.FixedAmount = v);
                IntControl(parent, "Chance (basis points)", damage.ProcChanceBp, v => damage.ProcChanceBp = v);
                ToggleControl(parent, "Cannot crit", damage.CannotCrit, v => damage.CannotCrit = v);
                ToggleControl(parent, "Cannot block", damage.CannotBlock, v => damage.CannotBlock = v);
                ToggleControl(parent, "Delayed after-action follow-up", damage.AfterActionFollowUp, v => damage.AfterActionFollowUp = v);
                ToggleControl(parent, "Explicit damage profile", damage.Profile != null, v => damage.Profile = v ? new DamageProfileDefinition { Id = id + ".profile" } : null, true);
                if (damage.Profile != null) DrawDamageProfile(parent, damage.Profile);
        }

        private void DrawStatusApplication(VisualElement parent, StatusApplicationRecipe app, bool definitionOnly = false)
        {
            if (!definitionOnly) ToggleControl(parent, "Author inline status", app.InlineRecipe != null, v =>
            {
                if (v)
                    app.InlineRecipe = ResolveStatusApplicationRecipe(app.StatusRecipeId)?.Clone() ??
                        new StatusRecipeDefinition { Id = "status." + Guid.NewGuid().ToString("N"), Stacking = StatusStackingPolicy.AddStacks, MaxStacks = 6 };
                else app.InlineRecipe = null;
            }, true);
            if (app.InlineRecipe == null)
            {
                StatusPicker(parent, "Shared / standard status", app.StatusRecipeId, v => app.StatusRecipeId = v);
                var sharedRecipe = ResolveStatusApplicationRecipe(app.StatusRecipeId);
                if (sharedRecipe?.PeriodicDamage != null && (sharedRecipe.Behavior & StatusBehavior.DamageOverTime) != 0)
                    Body(parent, DescribeStatusDamage(sharedRecipe), "studio-subtle");
            }
            else
            {
                var s = app.InlineRecipe;
                var path = "status." + s.Id;
                DrawAbilityStatusBasics(parent, s, path);
                DrawAbilityStatusDefinition(parent, s, path);
                DrawGrantedReactions(parent, s, path);
                if ((s.Behavior & StatusBehavior.Stance) != 0 || s.StanceChildren.Count > 0)
                    DrawStanceChildren(parent, s, path);
            }
            Body(parent, "The matching StatusVisualData asset is resolved by this ID; the asset supplies presentation while the recipe supplies gameplay behavior.", "studio-subtle");
            if (definitionOnly) return;
            IntControl(parent, "Layers", app.StackCount, v => app.StackCount = v);
            IntControl(parent, "Chance (basis points)", app.ProcChanceBp, v => app.ProcChanceBp = v);
            IntControl(parent, "Duration override (0 = recipe)", app.DurationOverride, v => app.DurationOverride = v);
        }

        private StatusRecipeDefinition ResolveStatusApplicationRecipe(string recipeId)
        {
            var authored = _document?.Statuses?.FirstOrDefault(status => status?.Id == recipeId)?.Definition;
            return authored ?? StandardEffectDatabase.CreateStatusRecipes().FirstOrDefault(status => status?.Id == recipeId);
        }

        private static string DescribeStatusDamage(StatusRecipeDefinition recipe)
        {
            var damage = recipe.PeriodicDamage;
            var basis = damage.Scaling switch
            {
                StatusSnapshotScaling.SourceAttack => (damage.CoefficientBp / 100.0).ToString("0.##") + "% of source Attack",
                StatusSnapshotScaling.TargetMaxHealth => (damage.CoefficientBp / 100.0).ToString("0.##") + "% of target Max Health",
                StatusSnapshotScaling.TriggeringHealthDamage => (damage.CoefficientBp / 100.0).ToString("0.##") + "% of triggering damage",
                _ => damage.FixedAmount.ToString("N0") + " fixed base × " + (damage.CoefficientBp / 100.0).ToString("0.##") + "%"
            };
            return "This shared status also deals " + basis + " as " + damage.Family + " damage at " + damage.Timing + " per stack.";
        }

        private static TargetQueryDefinition NewQuery(EffectTargetScope scope) => new TargetQueryDefinition {
            BaseScope = scope, Filter = new PassiveTargetFilter { Relation = PassiveRelation.Any, IncludeReserve = false }, Limit = 16 };
        private void DrawQuery(VisualElement parent, TargetQueryDefinition q)
        {
            var fold = new Foldout { text = "Target selector", value = true }; parent.Add(fold);
            EnumControl(fold, "Candidate scope", q.BaseScope, v => q.BaseScope = (EffectTargetScope)v);
            EnumControl(fold, "Scope anchor", q.Anchor, v => q.Anchor = (TargetQueryAnchor)v);
            Body(fold, "Owner is the fighter providing this effect. Actor is the fighter who caused the event. Ally/enemy scopes are relative to this anchor.", "studio-subtle");
            ToggleControl(fold, "Filter candidates", q.Filter != null, v => q.Filter = v
                ? new PassiveTargetFilter { Relation = PassiveRelation.Any, IncludeReserve = false } : null, true);
            if (q.Filter != null) DrawFilter(fold, q.Filter);
            ToggleControl(fold, "Exclude actor", q.ExcludeActor, v => q.ExcludeActor = v);
            ToggleControl(fold, "Exclude owner", q.ExcludeOwner, v => q.ExcludeOwner = v);
            ToggleControl(fold, "Exclude event target", q.ExcludeEventTarget, v => q.ExcludeEventTarget = v);
            ToggleControl(fold, "Adjacent logical slots only", q.AdjacentToEventTarget, v => q.AdjacentToEventTarget = v);
            EnumControl(fold, "Order", q.Sort, v => q.Sort = (TargetQuerySort)v, true);
            if (q.Sort == TargetQuerySort.LowestRecipeLayers) TextControl(fold, "Layer recipe", q.RecipeId, v => q.RecipeId = v);
            IntControl(fold, "Result limit (1–32)", q.Limit, v => q.Limit = v);
            IntControl(fold, "Sample without replacement (0 = all)", q.SampleCount, v => q.SampleCount = v);
            BindingPicker(fold, "Reuse saved targets", _selectedNode, q.ReuseBinding, true, v => q.ReuseBinding = v, true);
            BindingPicker(fold, "Exclude saved targets", _selectedNode, q.ExcludeBinding, true, v => q.ExcludeBinding = v, true);
            TextControl(fold, "Store target binding", q.StoreBinding, v => q.StoreBinding = v);
        }

        private void DrawModules()
        {
            var fold = new Foldout { text = "Reusable local modules (" + _document.Modules.Count + ")", value = false }; _host.Add(fold);
            foreach (var m in _document.Modules.ToArray())
            {
                TextControl(fold, "Module name", m.Name, v => m.Name = v); Body(fold, m.Id, "studio-code");
                DrawAction(fold, m.RootActionId, new HashSet<string>(), 0);
                Button(fold, "Remove module", () => Edit("Remove module", () => { _document.Modules.Remove(m); PruneActions(); PruneConditions(); }, true));
            }
            Button(fold, "+ Module", () => Edit("Add module", () => _document.Modules.Add(new StudioModule {
                Id = "module." + Guid.NewGuid().ToString("N"), Name = "New module", RootActionId = NewAction(StudioActionKind.Sequence).Id }), true));
        }

        private void DrawDamageProfile(VisualElement parent, DamageProfileDefinition p)
        {
            ToggleControl(parent, "Guaranteed critical", p.GuaranteedCritical, v => p.GuaranteedCritical = v);
            ToggleControl(parent, "Cannot crit", p.CannotCrit, v => p.CannotCrit = v);
            ToggleControl(parent, "Cannot block", p.CannotBlock, v => p.CannotBlock = v);
            ToggleControl(parent, "Explicit true damage", p.ExplicitTrueDamage, v => p.ExplicitTrueDamage = v);
            IntControl(parent, "True damage bonus (bp)", p.TrueDamageBonusBp, v => p.TrueDamageBonusBp = v);
            ToggleControl(parent, "Bypass defense", p.BypassDefense, v => p.BypassDefense = v);
            ToggleControl(parent, "Bypass resistance", p.BypassResistance, v => p.BypassResistance = v);
            ToggleControl(parent, "Bypass normal damage reduction", p.BypassGenericReduction, v => p.BypassGenericReduction = v);
            ToggleControl(parent, "Bypass final damage reduction", p.BypassFinalReduction, v => p.BypassFinalReduction = v);
            ToggleControl(parent, "Bypass shield", p.BypassShield, v => p.BypassShield = v);
            ToggleControl(parent, "Bypass bypassable cap", p.BypassDamageCap, v => p.BypassDamageCap = v);
            ToggleControl(parent, "Bypass bypassable fatal save", p.BypassFatalSave, v => p.BypassFatalSave = v);
        }

        private void PruneActions()
        {
            var keep = new HashSet<string>(); Action<string> visit = null;
            visit = id => {
                if (id == null || !keep.Add(id)) return;
                var node = _document.Actions.FirstOrDefault(a => a.Id == id); if (node == null) return;
                foreach (var child in node.Children.Concat(node.ElseChildren)) visit(child);
                var module = _document.Modules.FirstOrDefault(m => m.Id == node.ModuleId);
                if (node.Kind == StudioActionKind.Module && module != null) visit(module.RootActionId);
            };
            foreach (var rule in _document.Rules) { visit(rule.ActionRootId); visit(rule.ElseActionRootId); }
            foreach (var module in _document.Modules) visit(module.RootActionId);
            _document.Actions.RemoveAll(a => !keep.Contains(a.Id));
        }
    }
}
#endif
