#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Combat;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public sealed partial class CharacterCreatorStudioWindow
    {
        private void DrawAbilityConditions(VisualElement parent, List<EffectConditionDefinition> conditions, string path)
        {
            var box = Node(parent, "IF · " + (conditions.Count == 0 ? "Always" : "All conditions"));
            box.name = path;
            foreach (var condition in conditions.ToArray())
            {
                if (condition == null) continue;
                DrawAbilityCondition(box, condition, path + "." + conditions.IndexOf(condition), 0);
                Button(box, "Remove condition", () => Edit("Remove condition", () => conditions.Remove(condition), true));
            }
            Button(box, "+ Condition", () => Edit("Add condition", () => conditions.Add(new EffectConditionDefinition()), true));
        }

        private void DrawAbilityCondition(VisualElement parent, EffectConditionDefinition condition, string path, int depth)
        {
            if (depth > 32) { Body(parent, "Condition depth exceeds the supported limit.", "studio-error"); return; }
            var box = Node(parent, Humanize(condition.Logic == ConditionLogic.Leaf ? condition.Kind.ToString() : condition.Logic.ToString()));
            EnumControl(box, "Group", condition.Logic, v => {
                condition.Logic = (ConditionLogic)v;
                if (condition.Logic == ConditionLogic.Leaf) condition.Children.Clear();
                else if (condition.Children.Count == 0) condition.Children.Add(new EffectConditionDefinition());
                if (condition.Logic == ConditionLogic.Not && condition.Children.Count > 1)
                    condition.Children.RemoveRange(1, condition.Children.Count - 1);
            }, true);
            ToggleControl(box, "Negate result", condition.Negate, v => condition.Negate = v);
            if (condition.Logic == ConditionLogic.Leaf)
            {
                var node = new StudioConditionNode { Id = path, Logic = condition.Logic, Kind = condition.Kind,
                    Subject = condition.Subject, Threshold = condition.Threshold, Tag = condition.Tag,
                    RecipeId = condition.RecipeId, StringValue = condition.StringValue,
                    RosterFilter = condition.RosterFilter ?? new PassiveTargetFilter(), InitialRoster = condition.InitialRoster };
                DrawConditionPredicate(box, node, () => {
                    condition.Kind = node.Kind; condition.Subject = node.Subject; condition.Threshold = node.Threshold;
                    condition.Tag = node.Tag; condition.RecipeId = node.RecipeId; condition.StringValue = node.StringValue;
                    condition.RosterFilter = node.RosterFilter; condition.InitialRoster = node.InitialRoster;
                }, true);
            }
            else
            {
                foreach (var child in condition.Children.ToArray())
                {
                    DrawAbilityCondition(box, child, path + "." + condition.Children.IndexOf(child), depth + 1);
                    Button(box, "Remove child", () => Edit("Remove condition child", () => condition.Children.Remove(child), true));
                }
                if (condition.Logic != ConditionLogic.Not || condition.Children.Count == 0)
                    Button(box, "+ Child condition", () => Edit("Add child condition", () => condition.Children.Add(new EffectConditionDefinition()), true));
            }
        }

        private void DrawStanceChildren(VisualElement parent, StatusRecipeDefinition status, string path)
        {
            var children = Node(parent, "STANCE CHILDREN"); children.name = path + ".children";
            foreach (var child in status.StanceChildren.ToArray())
            {
                if (child == null) continue;
                var childPath = path + ".child." + child.Id;
                var box = Node(children, child.NameKey ?? child.Id); box.name = childPath;
                DrawStatusIdentity(box, child.Id, child.NameKey, "STATUS");
                TextControl(box, "Status ID", child.Id, v => child.Id = v);
                TextControl(box, "Name", child.NameKey, v => child.NameKey = v);
                EnumControl(box, "Recipients", child.Target, v => child.Target = (EffectTargetScope)v);
                KitFold(box, "Child shield", childPath + ".barrier", p => DrawStatusFields(p, child, childPath,
                    "BarrierSourceStat", "BarrierCoefficientBp", "BarrierMaxHealthCapBp"));
                Body(box, "This child is applied with its root stance and ends when the root ends. Set the lifetime on the root stance.", "studio-subtle");
                DrawStanceSettings(box, child, childPath, child.Taunt, v => child.Taunt = v);
                KitFold(box, "Stat & damage modifiers", childPath + ".modifiers", p => DrawStatusModifiers(p, child.Modifiers, childPath));
                DrawGrantedReactions(box, child.Id, child.NameKey, child.Reactions, childPath);
                Button(box, "Remove child status", () => Edit("Remove stance child", () => status.StanceChildren.Remove(child), true));
            }
            Button(children, "+ Child status", () => Edit("Add stance child", () => status.StanceChildren.Add(new StanceChildDefinition {
                Id = status.Id + ".child." + Guid.NewGuid().ToString("N"), NameKey = "New stance effect" }), true));
        }

        private void DrawStatusFields(VisualElement parent, object model, string path, params string[] names)
        {
            var contract = KitContracts.ResolveContract(model.GetType()) as Newtonsoft.Json.Serialization.JsonObjectContract;
            if (contract == null) return;
            foreach (var name in names)
            {
                var member = contract.Properties.FirstOrDefault(p => p.PropertyName == name && !p.Ignored && p.Readable && p.Writable);
                if (member != null)
                    KitValue(parent, Humanize(name), member.PropertyType, member.ValueProvider.GetValue(model),
                        v => member.ValueProvider.SetValue(model, v), path + "." + name);
            }
        }

        // Both root stances and owned children use the same stance and counter controls.
        private void DrawStanceSettings(VisualElement parent, object stance, string path, bool taunt, Action<bool> setTaunt)
        {
            var root = stance as StatusRecipeDefinition;
            var child = stance as StanceChildDefinition;
            KitFold(parent, "Stance settings", path + ".stance", p => {
                DrawStatusFields(p, stance, path, "DebuffImmunity", "AdditionalDamageImmunity", "DamageImmunity", "EvadeAttacks");
                ToggleControl(p, "Taunt", taunt, setTaunt, true);
                DrawStatusFields(p, stance, path, "RecoverDamageTakenBp");
                var redirectReduction = root != null ? root.AllyDamageRedirectReductionBp : child?.AllyDamageRedirectReductionBp ?? 0;
                var ownerShare = root != null ? root.OwnerRedirectedDamageBp : child?.OwnerRedirectedDamageBp ?? 0;
                BasisPointPercentControl(p, "Ally damage reduction (%)", redirectReduction, v => {
                    if (root != null) root.AllyDamageRedirectReductionBp = v;
                    else if (child != null) child.AllyDamageRedirectReductionBp = v;
                });
                BasisPointPercentControl(p, "Owner redirected damage (%)", ownerShare, v => {
                    if (root != null) root.OwnerRedirectedDamageBp = v;
                    else if (child != null) child.OwnerRedirectedDamageBp = v;
                });
                Body(p, "Shared stance: when Ally damage reduction > 0% and this holder is active and not frozen, incoming damage to other allies is reduced by that % and this holder takes Owner redirected damage % of the reduced damage.", "studio-subtle");
                DrawStatusCounter(p, stance, path);
            });
        }

        private void DrawStatusCounter(VisualElement parent, object stance, string path)
        {
            var root = stance as StatusRecipeDefinition;
            var child = stance as StanceChildDefinition;
            var enabled = root != null ? root.CounterEnabled : child.CounterEnabled;
            ToggleControl(parent, "Counter enabled", enabled, v => {
                if (root != null) root.CounterEnabled = v; else child.CounterEnabled = v;
            }, true);
            if (!enabled) return;

            var teamWide = root != null ? root.CounterTriggersOnAllyAttacked : child.CounterTriggersOnAllyAttacked;
            const string selfChoice = "Self attacked";
            const string teamWideChoice = "Team-wide (any ally attacked)";
            ChoiceControl(parent, "Counter trigger", new List<string> { selfChoice, teamWideChoice },
                teamWide ? teamWideChoice : selfChoice, value => {
                    var next = value == teamWideChoice;
                    if (root != null) root.CounterTriggersOnAllyAttacked = next; else child.CounterTriggersOnAllyAttacked = next;
                }, true);
            Body(parent, teamWide
                ? "Triggers when any active ally (including self) is attacked. Camera pulls back to the Team-wide rest position."
                : "Triggers only when this stance holder is directly attacked. Camera stays on the defending side without overriding.",
                "studio-subtle");
            DrawStatusFields(parent, stance, path, "CounterCategory", "CounterTarget", "CounterConditions", "CounterEffect");
        }

        private void DrawStanceCounterOperation(VisualElement parent, CounterOperationDefinition operation, string path)
        {
            EnumControl(parent, "Action", operation.Kind, v => operation.Kind = (EffectKind)v, true);
            EnumControl(parent, "Affects", operation.Target, v => operation.Target = (EffectTargetScope)v);
            if (!(operation is CounterEffectDefinition))
                EnumControl(parent, "Run", operation.Timing, v => operation.Timing = (CardEffectTiming)v);
            if (operation is CounterEffectDefinition counterEffect)
                DrawCounterAnimationSettings(parent, counterEffect, path + ".counterAnimation");
            switch (operation.Kind)
            {
                case EffectKind.Damage:
                    if (operation is CounterEffectDefinition) DrawSpreadSettings(parent, operation.Spread, value => operation.Spread = value, path);
                    EnumControl(parent, "Damage element", operation.DamageElement, v => operation.DamageElement = (ElementId)v);
                    DamageFamilyControl(parent, operation.Family, operation.DotType, (family, type) => {
                        operation.Family = family; operation.DotType = type;
                    });
                    EnumControl(parent, "Scale from", operation.Scaling, v => operation.Scaling = (StatScaling)v, true);
                    DrawStatusFields(parent, operation, path, operation.Scaling == StatScaling.Fixed ? "Magnitude" : "CoefficientBp", "KeywordId");
                    break;
                case EffectKind.ApplyStatus:
                    DrawStatusFields(parent, operation, path, "StatusRecipeId", "StatusPolarity", "StatusApplyChanceBp",
                        "StatusDurationOverride", "StatusStackCount", "StatusPotencyBp");
                    break;
                case EffectKind.Heal:
                    EnumControl(parent, "Recover from", operation.HealSource, v => operation.HealSource = (EffectValueSource)v, true);
                    DrawStatusFields(parent, operation, path, operation.HealSource == EffectValueSource.Fixed ? "HealAmount" : "HealCoefficientBp");
                    break;
                case EffectKind.ChangePowerGauge:
                    DrawStatusFields(parent, operation, path, "PowerGaugeAmount");
                    break;
                case EffectKind.ModifyCardRank:
                    DrawStatusFields(parent, operation, path, "Magnitude");
                    break;
            }
            if (operation is CounterEffectDefinition)
                DrawStatusFields(parent, operation, path, "Sequence");
        }

        private void DrawCounterAnimationSettings(VisualElement parent, CounterEffectDefinition counter, string path)
        {
            var anim = counter.CounterAnimation ?? (counter.CounterAnimation = new CounterAnimationDefinition());
            var box = Node(parent, "COUNTER ANIMATION");
            box.name = path;
            Body(box, "Dedicated counter choreography (does not override into actor card WindUp/Attack camera).", "studio-subtle");
            EnumControl(box, "Counter style", anim.Style, v => anim.Style = (CounterAnimationStyle)v);
            TextControl(box, "Animator trigger", string.IsNullOrWhiteSpace(anim.TriggerName) ? "Counter" : anim.TriggerName,
                v => anim.TriggerName = string.IsNullOrWhiteSpace(v) ? "Counter" : v.Trim());
            ToggleControl(box, "Step in (close range)", anim.StepIn, v => anim.StepIn = v);
            if (counter.Kind == EffectKind.Damage)
            {
                var attack = counter.Attack ?? (counter.Attack = new DamageAttackDefinition());
                var hits = new SliderInt("Hits", 1, 10) { value = attack.ResolvedHitCount, showInputField = true, name = path + ".hits" };
                hits.RegisterValueChangedCallback(e => Edit("Edit counter hit count", () => attack.HitCount = Mathf.Clamp(e.newValue, 1, 10)));
                box.Add(hits);
                EnumControl(box, "Range", attack.Range, v => attack.Range = (AttackRange)v);
                EnumControl(box, "Hit reaction", attack.Reaction, v => attack.Reaction = (HitReaction)v);
                EnumControl(box, "Reaction on", attack.ReactionTiming, v => attack.ReactionTiming = (HitReactionTiming)v);
                KitLiveLabel(box, () => Humanize(anim.Style.ToString()) + "  ·  " + attack.ResolvedHitCount + " hits  ·  " +
                    Humanize(attack.Range.ToString()) + "  ·  " + Humanize(attack.Reaction.ToString()) + " / " +
                    Humanize(attack.ReactionTiming.ToString()), "studio-ability-animation-summary");
            }
        }

        private void DrawStatusIdentity(VisualElement parent, string id, string name, string prefix, StatusPolarity polarity = StatusPolarity.Neutral)
        {
            var visual = FindStatusVisualAssets().FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase) && v.Polarity == polarity)
                ?? StatusVisualData.Get(id, polarity);
            var row = Row(parent); row.name = "studio-status-identity." + id;
            var icon = new Image { sprite = visual?.Icon ?? StatusVisualData.GetSprite(id, polarity), scaleMode = ScaleMode.ScaleToFit, tooltip = id };
            icon.name = "studio-status-icon." + id; icon.style.width = 28; icon.style.height = 28;
            row.Add(icon);
            Body(row, prefix + " · " + (string.IsNullOrWhiteSpace(name) ? visual?.DisplayName ?? id : name), "studio-subtle");
        }

        private void DrawGrantedReactions(VisualElement parent, StatusRecipeDefinition status, string path)
            => DrawGrantedReactions(parent, status.Id, status.NameKey, status.Reactions, path);

        private void DrawGrantedReactions(VisualElement parent, string statusId, string statusName, List<PassiveReactionDefinition> reactions, string path)
        {
            var box = Node(parent, "REACTIONS WHILE ACTIVE"); box.name = path + ".reactions";
            foreach (var reaction in reactions.ToArray())
            {
                var view = new Foldout { text = "WHEN " + Humanize(reaction.Trigger.ToString()) + " · " + reaction.Id, value = true };
                box.Add(view);
                DrawStatusIdentity(view, statusId, statusName, "WHILE");
                EnumControl(view, "WHEN", reaction.Trigger, v => reaction.Trigger = (PassiveEventKind)v, true);
                var who = Node(view, "WHO · event participants");
                EnumControl(who, "Event actor", reaction.ActorRelation, v => reaction.ActorRelation = (PassiveRelation)v);
                EnumControl(who, "Event target", reaction.TargetRelation, v => reaction.TargetRelation = (PassiveRelation)v);
                Body(who, "Owner is the status holder. For an incoming attack, Actor is the attacker and Event target is the holder.", "studio-subtle");
                var filters = new Foldout { text = "Event filters", value = false }; view.Add(filters);
                DrawEventFilters(filters, new StudioRule { Trigger = reaction.Trigger, RuntimeVersion = reaction.ExecutionVersion, Settings = reaction });
                DrawAbilityConditions(view, reaction.Conditions, path + "." + reaction.Id + ".if");
                var actions = Node(view, "DO · ordered actions");
                foreach (var command in reaction.Commands.ToArray())
                {
                    DrawCommand(actions, new StudioActionNode { Id = path + "." + reaction.Id + ".command" + reaction.Commands.IndexOf(command), Command = command },
                        true, reaction.Trigger == PassiveEventKind.BeforeDamage, reaction.Trigger);
                    Button(actions, "Remove action", () => Edit("Remove status action", () => reaction.Commands.Remove(command), true));
                }
                Button(actions, "+ Action", () => Edit("Add status action", () => reaction.Commands.Add(new PassiveCommandDefinition {
                    Kind = PassiveCommandKind.ExecuteEffect, Effect = NewOperation(CardEffectOperationKind.ApplyStatus) }), true));
                if (reaction.Actions.Count > 0 || reaction.ElseCommands.Count > 0)
                    KitFold(view, "Preserved action program / else branch", path + reaction.Id + ".program", p => {
                        KitValue(p, "Actions", typeof(List<PassiveActionDefinition>), reaction.Actions, v => reaction.Actions = (List<PassiveActionDefinition>)v, path + ".actions");
                        KitValue(p, "Else actions", typeof(List<PassiveCommandDefinition>), reaction.ElseCommands, v => reaction.ElseCommands = (List<PassiveCommandDefinition>)v, path + ".else");
                    });
                if (reaction.ExecutionVersion == 1)
                {
                    EnumControl(view, "Activation scope", reaction.LimitScope, v => reaction.LimitScope = (PassiveLimitScope)v);
                    IntControl(view, "Maximum activations", reaction.MaximumActivations, v => reaction.MaximumActivations = v);
                    IntControl(view, "Cooldown owner turns", reaction.CooldownOwnerTurns, v => reaction.CooldownOwnerTurns = v);
                }
                else Body(view, "Imported reaction: existing activation frequency is preserved.", "studio-subtle");
                Button(view, "Remove reaction", () => Edit("Remove granted reaction", () => reactions.Remove(reaction), true));
            }
            Button(box, "+ Reaction while active", () => Edit("Add granted reaction", () => reactions.Add(new PassiveReactionDefinition {
                Id = statusId + ".reaction." + Guid.NewGuid().ToString("N"), ExecutionVersion = 1,
                Trigger = PassiveEventKind.DamageResolved, ActorRelation = PassiveRelation.Enemies, TargetRelation = PassiveRelation.Self,
                CardOriginOnly = true, LimitScope = PassiveLimitScope.RootAction, MaximumActivations = 1 }), true));
        }
    }
}
#endif
