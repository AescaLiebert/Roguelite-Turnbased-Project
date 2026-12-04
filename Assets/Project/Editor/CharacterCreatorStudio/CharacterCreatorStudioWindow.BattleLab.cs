#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.Content;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public sealed partial class CharacterCreatorStudioWindow
    {
        [Serializable]
        private sealed class LabSlot
        {
            public CharacterObject Character;
            public bool UseDraft;
            public bool Occupied => Character != null || UseDraft;
            public GameObject Model;
            public ActorPresentationProfile Profile;
            public float ModelScale = 1, ModelYaw;
            public int Level = 1, Tier, Hp = 100, Gauge = -1, Shield, StatusDamage = -1;
            public string Status = "None";
            public List<ArtifactInstance> Artifacts = new List<ArtifactInstance>();
        }
        [SerializeField] private BattleLabFirstTurn _labFirst;
        [SerializeField] private int _labActorCount = 1, _labTargetCount = 1;
        [SerializeField] private bool _labDraft = true;
        [SerializeField] private bool _labFormationMigrated;
        [SerializeField] private List<LabSlot> _labActors = new List<LabSlot>(), _labTargets = new List<LabSlot>();
        [SerializeField] private bool _labInspectActors = true;
        [SerializeField] private int _labPosition;
        [SerializeField] private int _labRosterPhase, _labRosterSubPhase, _labRosterSort;
        private bool _labArtifactTab, _labPickingFighter;
        private ArtifactSlot? _labArtifactSlot;
        private ArtifactSet _labArtifactSet;
        private ArtifactRarity _labArtifactRarity;
        private StatId _labArtifactMain;
        private int _labArtifactLevel;
        private VisualElement _labActorRow, _labEnemyRow, _labSlotInspector;
        private const float LabDragThreshold = 8;
        private const int LabReservePosition = 3;
        private const float LabIconSize = 124;
        private static readonly string[] LabPositions = { "POS 1", "POS 2", "POS 3", "SUB" };
        private static readonly string[] LabFirstTurns = { "Team CC", "Actors", "Enemies" };
        private Label _labLiveStatus;
        private VisualElement _labLiveControls;
        private ScrollView _labFacts;
        private string _labCard, _labTarget, _labInspect;
        private bool _labWasReady, _labWasPaused;
        private int _labLiveController;
        private long _labLiveRevision = -1;
        [NonSerialized] private BattleState _labAuthoritative, _labDisplayed;
        private void BuildLabEvidence()
        {
            if (_labAuthoritative == null) { Body(_problems, "Launch a 3D lab to inspect committed facts, passive decisions and displayed state."); return; }
            if (_evidenceTab == "trace")
            {
                foreach (var trace in _labAuthoritative.PassiveTrace.AsEnumerable().Reverse().Take(80))
                {
                    var t = trace;
                    Button(_problems, "#" + t.FactSequence + " " + t.Trigger + " · " + t.RuleId + " · " + (t.Outcome ?? t.Reason) + "\n" + t.Reason + (string.IsNullOrEmpty(t.ResourceKey) ? "" : " · " + t.ResourceKey + " " + t.ResourceBefore + " → " + t.ResourceAfter),
                        () => { if (_document.Rules.Any(r => r.Id == t.RuleId)) SelectSource(t.RuleId); else SetStatus(t.RuleId + ": " + t.Reason); });
                }
                if (_labAuthoritative.PassiveTrace.Count == 0) Body(_problems, "No authored passive-rule decisions in this runtime session yet.");
            }
            else if (_evidenceTab == "state")
            {
                Body(_problems, "Authoritative state versus current 3D playback projection. Authority may be ahead while animations play.", "studio-code");
                foreach (var fighter in _labAuthoritative.Player.Fighters.Concat(_labAuthoritative.Opponent.Fighters))
                {
                    var visual = _labDisplayed?.Player.FindFighter(fighter.Id) ?? _labDisplayed?.Opponent.FindFighter(fighter.Id);
                    Body(_problems, fighter.Id + " · HP " + (visual?.Health.ToString() ?? "—") + " displayed / " + fighter.Health + " committed · gauge " + (visual?.PowerGauge.ToString() ?? "—") + " / " + fighter.PowerGauge, "studio-code");
                }
            }
            else Body(_problems, "Runtime session active · " + _labAuthoritative.Phase + " · " + _labAuthoritative.Events.Count + " committed facts. Full FCT, animation, audio, VFX and inspection run in Game View. Setup changes require restart.", "studio-success");
        }
        private void BuildBattleLab()
        {
            EnsureLabSlots();
            var layout = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(StudioDraftRepository.Root + "/UI/BattleLab.uxml");
            var setup = layout.Instantiate();
            // Add routes the template to the ScrollView content that Rebuild clears on workspace changes.
            _host.Add(setup);
            setup.Q<Button>("lab-challenge-boss").SetEnabled(false);
            _labActorRow = setup.Q("lab-actors");
            _labEnemyRow = setup.Q("lab-enemies");
            var controls = setup.Q("lab-actions");
            var first = new DropdownField("First turn", LabFirstTurns.ToList(), (int)_labFirst);
            first.RegisterValueChangedCallback(_ => _labFirst = (BattleLabFirstTurn)first.index);
            controls.Add(first);
            var launch = Button(controls, EditorApplication.isPlaying ? "Apply setup & restart" : "Launch battle",
                () => Guard(() => LaunchBattleLab()));
            launch.name = "lab-launch";
            launch.AddToClassList("studio-primary");

            _labSlotInspector = new VisualElement { name = "lab-slot-inspector" };
            _inspector.Add(_labSlotInspector);
            ArtifactItemView.AttachStyle(_labSlotInspector);
            RefreshLabFormation();
            RefreshLabSlotInspector();

            if (!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                _labAuthoritative = _labDisplayed = null;
                _labLiveStatus = null;
                return;
            }
            var live = new Foldout { text = "Live battle", value = false };
            _inspector.Add(live);
            _labLiveStatus = Body(live, "", "studio-code");
            var liveActions = Row(live);
            Button(liveActions, "Open Game View", OpenLabGameView);
            Button(liveActions, "Stop lab", StudioBattleLabBridge.Stop);
            _labLiveControls = new VisualElement(); live.Add(_labLiveControls);
            Section(live, "Committed contacts & status facts");
            _labFacts = new ScrollView(); _labFacts.style.maxHeight = 320; live.Add(_labFacts);
            _labLiveRevision = -1;
            RefreshLabLive(true);
            live.schedule.Execute(() => { if (_page == "lab") RefreshLabLive(false); }).Every(300);
        }
        private void EnsureLabSlots()
        {
            if (_labFormationMigrated) return;
            var ready = CharacterObjectRegistrySO.LoadAll().Where(c => c != null && c.RuntimeReady).ToList();
            while (_labActors.Count < 4) _labActors.Add(new LabSlot { Character = _labActors.Count == 0 ? _draft?.SourceCharacter ?? ready.FirstOrDefault() : ready.FirstOrDefault(c => !_labActors.Any(s => s.Character == c)) });
            while (_labTargets.Count < 4) _labTargets.Add(new LabSlot { Character = _labTargets.Count == 0 ? ready.FirstOrDefault(c => c.DefinitionId == "fighter.kyo98") ?? ready.FirstOrDefault() : ready.FirstOrDefault(c => !_labTargets.Any(s => s.Character == c)) });
            for (var position = 0; position < 4; position++)
            {
                if (position >= _labActorCount) _labActors[position] = new LabSlot();
                if (position >= _labTargetCount) _labTargets[position] = new LabSlot();
            }
            _labActors[0].UseDraft = _labActorCount > 0 && _labDraft;
            _labFormationMigrated = true;
        }
        private List<LabSlot> LabSlots(bool actor) => actor ? _labActors : _labTargets;

        private void RefreshLabFormation()
        {
            DrawLabTeam(_labActorRow, true);
            DrawLabTeam(_labEnemyRow, false);
            var canLaunch = _labActors.Take(LabReservePosition).Any(slot => slot.Occupied) &&
                _labTargets.Take(LabReservePosition).Any(slot => slot.Occupied);
            var launch = _host.Q<Button>("lab-launch");
            launch.SetEnabled(canLaunch);
            launch.tooltip = canLaunch ? null : "Choose at least one active fighter per team.";
        }

        private void DrawLabTeam(VisualElement parent, bool actor)
        {
            parent.Clear();
            var header = new VisualElement(); header.AddToClassList("studio-lab-header"); parent.Add(header);
            var teamName = actor ? "Actors" : "Enemies";
            var title = new Label(teamName); title.AddToClassList("studio-lab-team-title"); header.Add(title);
            var cc = new Label { name = actor ? "lab-actor-cc" : "lab-enemy-cc" };
            cc.AddToClassList("studio-lab-cc"); header.Add(cc);
            var formation = new VisualElement(); formation.AddToClassList("studio-lab-formation"); parent.Add(formation);
            long total = 0;
            bool complete = true;
            for (var i = 0; i < 4; i++)
            {
                var position = i;
                var cell = new VisualElement(); cell.AddToClassList("studio-lab-cell");
                cell.EnableInClassList("studio-lab-reserve", i == LabReservePosition); formation.Add(cell);
                var label = new Label(LabPositions[i]); label.AddToClassList("studio-subtle"); cell.Add(label);
                var slot = LabSlots(actor)[i];
                var tile = Button(cell, slot.Occupied ? "" : "+", () => SelectLabSlot(actor, position));
                tile.name = (actor ? "lab-actor-" : "lab-enemy-") + i;
                tile.userData = (actor, position);
                tile.AddToClassList("studio-lab-slot");
                tile.EnableInClassList("studio-lab-selected", _labInspectActors == actor && _labPosition == i);
                if (!slot.Occupied) { tile.tooltip = "Choose fighter"; continue; }
                BindLabDrag(tile, actor, position);

                var draft = slot.UseDraft;
                var character = draft ? _draft?.SourceCharacter ?? slot.Character : slot.Character;
                var icon = CharacterIconView.Create(character, LabIconSize, $"Lv {slot.Level}\nC{slot.Tier}");
                icon.AddToClassList("studio-lab-character-icon");
                tile.Add(icon);
                var badge = icon.Q<Label>("slot-label");
                tile.RegisterCallback<GeometryChangedEvent>(_ =>
                {
                    var size = Mathf.Min(LabIconSize, Mathf.Floor(tile.contentRect.width));
                    if (size <= 0 || Mathf.Approximately(icon.layout.width, size)) return;
                    icon.style.width = icon.style.height = size;
                    if (badge != null) badge.style.fontSize = Mathf.Clamp(Mathf.RoundToInt(size * .1f), 9, 12);
                });
                if (badge != null) badge.style.fontSize = 12;
                tile.tooltip = draft ? (_document.Name + " · Current draft") : character?.FighterName;
                var fighter = TryBuildLabFighter(actor, i);
                if (fighter == null) complete = false;
                else
                {
                    var stats = BattleLabSimulation.ResolveStats(fighter);
                    total += Math.Max(0, stats.CombatClass);
                    AddLabStat(tile, "ATK", stats.Attack);
                    AddLabStat(tile, "DEF", stats.Defense);
                    AddLabStat(tile, "HP", stats.MaxHealth);
                }
            }
            cc.text = complete ? $"CC {total:N0}" : "CC —";
        }

        private static void AddLabStat(VisualElement tile, string name, int value)
        {
            var row = new VisualElement(); row.AddToClassList("studio-lab-stat");
            row.Add(new Label(name)); row.Add(new Label(value.ToString("N0"))); tile.Add(row);
        }

        private void SelectLabSlot(bool actor, int position)
        {
            _labInspectActors = actor;
            _labPosition = position;
            _labArtifactSlot = null;
            _labPickingFighter = !LabSlots(actor)[position].Occupied;
            if (_labPickingFighter) _labArtifactTab = false;
            RefreshLabFormation();
            RefreshLabSlotInspector();
            if (_labPickingFighter) _labSlotInspector.Q<TextField>("lab-fighter-search")?.Focus();
            else _host.Q<Button>((actor ? "lab-actor-" : "lab-enemy-") + position)?.Focus();
        }

        private void BindLabDrag(Button tile, bool actor, int position)
        {
            var pointer = -1;
            Vector2 start = default;
            var dragging = false;
            VisualElement highlighted = null;

            VisualElement PickSlot(Vector2 point)
            {
                var target = tile.panel?.Pick(point);
                while (target != null && !target.ClassListContains("studio-lab-slot")) target = target.parent;
                return target;
            }

            void Highlight(VisualElement target)
            {
                if (target == highlighted) return;
                highlighted?.RemoveFromClassList("studio-lab-drop");
                highlighted = target;
                highlighted?.AddToClassList("studio-lab-drop");
            }

            tile.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || pointer >= 0) return;
                start = e.position;
                dragging = false;
                pointer = e.pointerId;
                tile.Focus();
                tile.CapturePointer(pointer);
                e.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            tile.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (e.pointerId != pointer) return;
                dragging |= Vector2.Distance(start, e.position) >= LabDragThreshold;
                if (!dragging) return;
                var target = PickSlot(e.position);
                Highlight(target != tile && target?.userData is ValueTuple<bool, int> destination &&
                    CanSwapLabSlots(actor, position, destination.Item1, destination.Item2) ? target : null);
                e.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            tile.RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.button != 0 || e.pointerId != pointer) return;
                var target = PickSlot(e.position);
                var wasDrag = dragging || Vector2.Distance(start, e.position) >= LabDragThreshold;
                pointer = -1;
                Highlight(null);
                tile.ReleasePointer(e.pointerId);
                e.StopImmediatePropagation();
                if (!wasDrag && target == tile) SelectLabSlot(actor, position);
                else if (wasDrag && target != tile && target?.userData is ValueTuple<bool, int> destination)
                    SwapLabSlots(actor, position, destination.Item1, destination.Item2);
            }, TrickleDown.TrickleDown);
            tile.RegisterCallback<PointerCaptureOutEvent>(e =>
            {
                if (e.pointerId != pointer) return;
                pointer = -1;
                Highlight(null);
            });
            tile.RegisterCallback<PointerCancelEvent>(e =>
            {
                if (e.pointerId == pointer) tile.ReleasePointer(e.pointerId);
            });
        }

        private string LabFighterId(LabSlot slot) => slot.UseDraft
            ? _compiled?.Character?.Id ?? _draft?.SourceCharacter?.DefinitionId : slot.Character?.DefinitionId;

        private bool CanSwapLabSlots(bool firstActor, int first, bool secondActor, int second)
        {
            if (firstActor == secondActor) return true;
            var source = LabSlots(firstActor);
            var destination = LabSlots(secondActor);
            bool HasDuplicate(List<LabSlot> team, int position, LabSlot incoming)
            {
                var id = LabFighterId(incoming);
                return !string.IsNullOrEmpty(id) && team.Where((_, index) => index != position).Any(slot => LabFighterId(slot) == id);
            }
            return !HasDuplicate(source, first, destination[second]) && !HasDuplicate(destination, second, source[first]);
        }

        private void SwapLabSlots(bool firstActor, int first, bool secondActor, int second)
        {
            if (firstActor == secondActor && first == second) return;
            if (!CanSwapLabSlots(firstActor, first, secondActor, second))
            {
                SetStatus("That swap would put the same fighter on one team twice.");
                return;
            }
            var source = LabSlots(firstActor);
            var destination = LabSlots(secondActor);
            (source[first], destination[second]) = (destination[second], source[first]);
            SelectLabSlot(secondActor, second);
        }

        private void RefreshLabSlotInspector()
        {
            var pane = _labSlotInspector;
            pane.Clear();
            var actor = _labInspectActors;
            var index = _labPosition;
            var slot = LabSlots(actor)[index];
            var occupied = slot.Occupied;
            Heading(pane, (actor ? "Actors" : "Enemies") + " · " + LabPositions[index]);
            var tabs = Row(pane);
            Button(tabs, "Fighter", () => { _labArtifactTab = false; RefreshLabSlotInspector(); })
                .EnableInClassList("studio-active", !_labArtifactTab);
            var gearTab = Button(tabs, "Artifacts", () => { _labArtifactTab = true; _labPickingFighter = false; RefreshLabSlotInspector(); });
            gearTab.EnableInClassList("studio-active", _labArtifactTab);
            gearTab.SetEnabled(occupied);
            if (_labArtifactTab && occupied) { DrawLabArtifacts(pane, slot); return; }

            Button(pane, occupied ? "Change fighter" : "Choose fighter", () =>
            {
                _labPickingFighter = !_labPickingFighter;
                RefreshLabSlotInspector();
                pane.Q<TextField>("lab-fighter-search")?.Focus();
            });
            if (_labPickingFighter) DrawLabFighterPicker(pane, actor, index);
            if (!occupied) return;

            var progression = Row(pane);
            progression.AddToClassList("studio-lab-progression");
            LabNumber(progression, "Level", slot.Level, v => { slot.Level = v; RefreshLabFormation(); }, 1, CharacterProgression.MaxLevel);
            var tiers = Enumerable.Range(0, 6).Select(i => "C" + i).ToList();
            var tier = new DropdownField("Ultimate tier", tiers, slot.Tier);
            tier.RegisterValueChangedCallback(_ => { slot.Tier = tier.index; RefreshLabFormation(); });
            progression.Add(tier);

            var position = new DropdownField("Position", LabPositions.ToList(), index);
            position.RegisterValueChangedCallback(_ => SwapLabSlots(actor, index, actor, position.index));
            pane.Add(position);
            DrawLabOverrides(pane, slot);
            Button(pane, "Remove fighter", () =>
            {
                LabSlots(actor)[index] = new LabSlot();
                SelectLabSlot(actor, index);
            });
        }

        private void DrawLabFighterPicker(VisualElement pane, bool actor, int index)
        {
            var search = new TextField("Search") { name = "lab-fighter-search" }; pane.Add(search);
            var phases = Enum.GetValues(typeof(CharacterMainPhase)).Cast<CharacterMainPhase>().ToList();
            var subPhases = Enum.GetValues(typeof(CharacterSubPhase)).Cast<CharacterSubPhase>().ToList();
            var filters = Row(pane); filters.AddToClassList("studio-lab-roster-filters");
            var phase = new DropdownField("Phase", phases.Select(CharacterPhaseRules.MainPhaseLabel).Prepend("All phases").ToList(), _labRosterPhase)
                { name = "lab-fighter-phase" };
            var subPhase = new DropdownField("Sub-phase", subPhases.Select(CharacterPhaseRules.SubPhaseLabel).Prepend("All sub-phases").ToList(), _labRosterSubPhase)
                { name = "lab-fighter-sub-phase" };
            var sort = new DropdownField("Sort", new List<string> { "Name", "Phase (earliest first)", "Phase (latest first)" }, _labRosterSort)
                { name = "lab-fighter-sort" };
            filters.Add(phase);
            filters.Add(subPhase);
            filters.Add(sort);

            var grid = new VisualElement(); grid.AddToClassList("studio-lab-roster"); pane.Add(grid);
            var draftId = _compiled?.Character?.Id ?? _draft?.SourceCharacter?.DefinitionId;
            var used = LabSlots(actor).Select((slot, i) => i == index ? null : LabFighterId(slot))
                .Where(id => !string.IsNullOrEmpty(id)).ToHashSet();
            if (actor && !used.Contains(draftId) && !LabSlots(actor).Where((_, i) => i != index).Any(slot => slot.UseDraft))
                Button(pane, "Current draft", () => AssignLabFighter(actor, index, _draft?.SourceCharacter, true));
            var available = CharacterObjectRegistrySO.LoadAll().Where(c => c != null && c.RuntimeReady && !used.Contains(c.DefinitionId)).ToList();
            void Refresh()
            {
                var query = search.value?.Trim() ?? "";
                var visible = available.Where(c => (phase.index == 0 || c.MainPhase == phases[phase.index - 1]) &&
                    (subPhase.index == 0 || c.SubPhase == subPhases[subPhase.index - 1]) &&
                    (query.Length == 0 ||
                        (c.FighterName ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (c.DefinitionId ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
                var direction = sort.index == 2 ? -1 : 1;
                var ordered = sort.index == 0 ? visible.OrderBy(c => c.FighterName) : visible
                    .OrderBy(c => c.MainPhase == CharacterMainPhase.Unassigned ? int.MaxValue : direction * (int)c.MainPhase)
                    .ThenBy(c => c.SubPhase == CharacterSubPhase.Unassigned ? int.MaxValue : direction * (int)c.SubPhase)
                    .ThenBy(c => c.FighterName);
                CharacterGridView.Populate(grid, ordered, c => AssignLabFighter(actor, index, c),
                    emptyMessage: available.Count == 0 ? "No fighters available." : "No fighters match these filters.",
                    iconSize: 56, showNames: false);
            }
            search.RegisterValueChangedCallback(_ => Refresh());
            phase.RegisterValueChangedCallback(_ => { _labRosterPhase = phase.index; Refresh(); });
            subPhase.RegisterValueChangedCallback(_ => { _labRosterSubPhase = subPhase.index; Refresh(); });
            sort.RegisterValueChangedCallback(_ => { _labRosterSort = sort.index; Refresh(); });
            Refresh();
        }

        private void AssignLabFighter(bool actor, int index, CharacterObject character, bool draft = false)
        {
            var slot = LabSlots(actor)[index];
            slot.UseDraft = draft;
            slot.Character = character;
            _labPickingFighter = false;
            RefreshLabFormation();
            RefreshLabSlotInspector();
            _host.Q<Button>((actor ? "lab-actor-" : "lab-enemy-") + index)?.Focus();
        }

        private static void DrawLabOverrides(VisualElement pane, LabSlot slot)
        {
            var setup = new Foldout { text = "Opening state", value = false }; pane.Add(setup);
            LabNumber(setup, "Starting HP %", slot.Hp, v => slot.Hp = v, 1, 100);
            var gauge = new DropdownField("Gauge", new List<string> { "Default", "0", "1", "2", "3", "4", "5" }, slot.Gauge + 1);
            gauge.RegisterValueChangedCallback(_ => slot.Gauge = gauge.index - 1); setup.Add(gauge);
            LabNumber(setup, "Extra shield", slot.Shield, v => slot.Shield = v, 0);
            LabNumber(setup, "Status damage (-1 = source ATK)", slot.StatusDamage, v => slot.StatusDamage = v, -1);
            var options = StandardEffectDatabase.CreateStatusRecipes().Select(s => s.Id).Prepend("None").ToList();
            var status = new PopupField<string>("Starting status", options, options.Contains(slot.Status) ? slot.Status : "None");
            status.RegisterValueChangedCallback(e => slot.Status = e.newValue); setup.Add(status);

            var visual = new Foldout { text = "Presentation", value = false }; pane.Add(visual);
            var profile = new ObjectField("Actor profile") { objectType = typeof(ActorPresentationProfile), allowSceneObjects = false, value = slot.Profile };
            profile.RegisterValueChangedCallback(e => slot.Profile = e.newValue as ActorPresentationProfile); visual.Add(profile);
            var model = new ObjectField("Model / rig prefab") { objectType = typeof(GameObject), allowSceneObjects = false, value = slot.Model };
            model.RegisterValueChangedCallback(e => slot.Model = e.newValue as GameObject); visual.Add(model);
            var scale = new FloatField("Model scale") { value = slot.ModelScale };
            scale.RegisterValueChangedCallback(e => slot.ModelScale = Mathf.Clamp(e.newValue, .01f, 100)); visual.Add(scale);
            var yaw = new FloatField("Model yaw") { value = slot.ModelYaw };
            yaw.RegisterValueChangedCallback(e => slot.ModelYaw = e.newValue); visual.Add(yaw);
        }

        private void DrawLabArtifacts(VisualElement pane, LabSlot fighter)
        {
            var slots = Row(pane); slots.AddToClassList("studio-lab-artifact-strip");
            foreach (ArtifactSlot slot in Enum.GetValues(typeof(ArtifactSlot)))
            {
                var artifact = fighter.Artifacts.FirstOrDefault(a => a.Slot == slot);
                var cell = new VisualElement(); cell.AddToClassList("studio-lab-artifact-cell"); slots.Add(cell);
                var button = Button(cell, artifact == null ? "+" : "", () =>
                {
                    _labArtifactSlot = slot;
                    _labArtifactSet = artifact?.Set ?? ArtifactSet.Striker;
                    _labArtifactRarity = artifact?.Rarity ?? ArtifactRarity.SSR;
                    _labArtifactMain = artifact?.MainStat?.Stat ?? StatId.MaxHealth;
                    _labArtifactLevel = artifact?.Level ?? 0;
                    RefreshLabSlotInspector();
                });
                button.name = "lab-artifact-" + slot;
                button.tooltip = artifact != null ? $"{ArtifactItemView.Name(artifact)} +{artifact.Level}" : ArtifactRules.SlotName(slot);
                button.EnableInClassList("studio-lab-selected", _labArtifactSlot == slot);
                if (artifact != null) button.Add(ArtifactItemView.CreateFrame(artifact, showOwner: false, iconSize: 34));
                cell.Add(new Label(slot == ArtifactSlot.SandClock ? "Sand" : ArtifactRules.SlotName(slot)));
            }
            if (!_labArtifactSlot.HasValue) return;

            var selectedSlot = _labArtifactSlot.Value;
            var equipped = fighter.Artifacts.FirstOrDefault(a => a.Slot == selectedSlot);
            Section(pane, ArtifactRules.SlotName(selectedSlot) + " catalog");
            var catalog = Row(pane);
            foreach (var item in ItemCatalog.Artifacts())
            {
                if (!ArtifactRules.TryIdentity(item.Id, out var set, out var slot) || slot != selectedSlot) continue;
                var preview = new ArtifactInstance { Set = set, Slot = slot, Rarity = _labArtifactRarity };
                var button = Button(catalog, "", () => { _labArtifactSet = set; RefreshLabSlotInspector(); });
                button.name = "lab-artifact-set-" + set;
                button.tooltip = item.Name;
                button.AddToClassList("studio-lab-catalog-tile");
                button.EnableInClassList("studio-lab-selected", set == _labArtifactSet);
                button.Add(ArtifactItemView.CreateFrame(preview, showOwner: false, iconSize: 51));
            }
            Body(pane, ArtifactRules.SetName(_labArtifactSet) + " · " + _labArtifactRarity, "studio-subtle");
            var rarities = Row(pane);
            foreach (ArtifactRarity rarity in Enum.GetValues(typeof(ArtifactRarity)))
            {
                var text = rarity == ArtifactRarity.Common ? "C" : rarity == ArtifactRarity.Uncommon ? "UC" : rarity.ToString();
                var button = Button(rarities, text, () => { _labArtifactRarity = rarity; RefreshLabSlotInspector(); });
                button.name = "lab-artifact-rarity-" + rarity;
                button.tooltip = rarity.ToString();
                button.EnableInClassList("studio-lab-selected", rarity == _labArtifactRarity);
            }
            var mainStats = Enum.GetValues(typeof(StatId)).Cast<StatId>()
                .Where(s => ArtifactRules.TryMainStatRange(selectedSlot, s, out _, out _)).ToList();
            if (!mainStats.Contains(_labArtifactMain)) _labArtifactMain = mainStats[0];
            string MainLabel(StatId stat)
            {
                var line = new ArtifactStatLine { Stat = stat, Percent = true };
                line.Value = ArtifactRules.MainValue(new ArtifactInstance { Slot = selectedSlot, Level = _labArtifactLevel, MainStat = line });
                return ArtifactItemView.StatText(line);
            }
            var main = new PopupField<StatId>("Main stat", mainStats, _labArtifactMain, MainLabel, MainLabel);
            var level = new IntegerField("Artifact level") { name = "lab-artifact-level", value = _labArtifactLevel };
            pane.Add(level);
            pane.Add(main);
            var actions = Row(pane);
            bool SamePiece() => equipped != null && equipped.Set == _labArtifactSet && equipped.Rarity == _labArtifactRarity &&
                equipped.MainStat?.Stat == _labArtifactMain;
            var create = Button(actions, "", () =>
            {
                var artifact = SamePiece() ? equipped.Clone() : new ArtifactInstance
                {
                    InstanceId = Guid.NewGuid().ToString("N"),
                    ItemId = ArtifactRules.ItemId(_labArtifactSet, selectedSlot),
                    Rarity = _labArtifactRarity,
                    Seed = unchecked((int)BattleEntropy.CreateSeed()),
                    MainStat = new ArtifactStatLine { Stat = _labArtifactMain, Percent = true },
                    SchemaVersion = ArtifactRules.CurrentSchema
                };
                artifact.Level = _labArtifactLevel;
                artifact.Experience = 0;
                // Derive the initial and milestone rolls from the instance seed at its selected level.
                artifact.Substats.Clear();
                ArtifactRules.Normalize(artifact);
                fighter.Artifacts.RemoveAll(a => a.Slot == selectedSlot);
                fighter.Artifacts.Add(artifact);
                RefreshLabFormation(); RefreshLabSlotInspector();
            });
            create.name = "lab-artifact-equip";
            create.AddToClassList("studio-primary");
            void UpdateCreateAction()
            {
                var samePiece = SamePiece();
                create.text = equipped == null ? "Create & equip" : samePiece ? "Apply level" : "Replace";
                create.SetEnabled(!samePiece || equipped.Level != _labArtifactLevel);
            }
            UpdateCreateAction();
            level.RegisterValueChangedCallback(e =>
            {
                _labArtifactLevel = Mathf.Clamp(e.newValue, 0, ArtifactRules.MaxLevel);
                level.SetValueWithoutNotify(_labArtifactLevel);
                main.formatSelectedValueCallback = MainLabel;
                UpdateCreateAction();
            });
            main.RegisterValueChangedCallback(e => { _labArtifactMain = e.newValue; UpdateCreateAction(); });
            if (equipped != null)
            {
                Button(actions, "Remove piece", () => { fighter.Artifacts.Remove(equipped); RefreshLabFormation(); RefreshLabSlotInspector(); });
                var details = new VisualElement(); details.AddToClassList("artifact-details"); pane.Add(details);
                ArtifactItemView.FillDetails(details, equipped, showSetBonuses: false, showMetadata: false, showOwner: false);
            }
            var setDetails = new VisualElement(); setDetails.AddToClassList("artifact-details"); pane.Add(setDetails);
            ArtifactItemView.FillSetDetails(setDetails, _labArtifactSet, ArtifactRules.SetCount(fighter.Artifacts, _labArtifactSet));
        }

        private static void LabNumber(VisualElement parent, string label, int value, Action<int> assign, int minimum, int maximum = int.MaxValue)
        {
            var field = new IntegerField(label) { value = value, isDelayed = true };
            field.RegisterValueChangedCallback(e =>
            {
                var clamped = Mathf.Clamp(e.newValue, minimum, maximum);
                field.SetValueWithoutNotify(clamped);
                assign(clamped);
            });
            parent.Add(field);
        }

        internal void LaunchBattleLab(BattleLabMode mode = BattleLabMode.RealBattle)
        {
            Compile();
            var config = BuildLabConfiguration(mode);
            StudioBattleLabBridge.Launch(config, BuildLabVisuals(config));
        }

        private BattleLabFighter TryBuildLabFighter(bool actor, int index)
        {
            var slot = LabSlots(actor)[index];
            var definition = slot.UseDraft ? _compiled?.Character?.Clone() :
                slot.Character != null && slot.Character.RuntimeReady ? CharacterObjectCatalogBuilder.CreateDefinition(slot.Character) : null;
            if (definition == null || slot.UseDraft && _compiled?.Success != true) return null;
            definition.ArtifactLoadout = slot.Artifacts.Select(artifact => artifact.Clone()).ToList();
            return new BattleLabFighter
            {
                Definition = definition, Position = index, Level = slot.Level, Tier = slot.Tier, HealthPercent = slot.Hp,
                Gauge = slot.Gauge, Shield = slot.Shield, StatusDamage = slot.StatusDamage,
                StatusRecipeId = slot.Status == "None" ? "" : slot.Status
            };
        }

        private IEnumerable<int> LabFormationIndices(bool actor, BattleLabMode mode)
        {
            var slots = LabSlots(actor);
            var occupied = Enumerable.Range(0, slots.Count).Where(index => slots[index].Occupied);
            return mode == BattleLabMode.TrainingBattle
                ? occupied.Where(index => slots[index].UseDraft || index < LabReservePosition)
                    .OrderByDescending(index => slots[index].UseDraft).Take(1)
                : occupied;
        }

        public BattleLabConfiguration BuildLabConfiguration(BattleLabMode mode = BattleLabMode.RealBattle)
        {
            EnsureLabSlots();
            var config = new BattleLabConfiguration
            {
                Mode = mode, FirstTurn = _labFirst,
                PassiveMode = mode == BattleLabMode.TrainingBattle ? BattleModeMask.PvE : BattleModeMask.PvP
            };
            for (var team = 0; team < 2; team++)
            {
                var actor = team == 0;
                foreach (var i in LabFormationIndices(actor, mode))
                {
                    var fighter = TryBuildLabFighter(actor, i);
                    if (fighter == null) throw new InvalidOperationException(LabSlots(actor)[i].UseDraft
                        ? "Repair the current draft or choose a runtime-ready fighter."
                        : "Select a runtime-ready fighter for " + (actor ? "Actors " : "Enemies ") + LabPositions[i] + ".");
                    if (mode == BattleLabMode.TrainingBattle) fighter.Position = null;
                    (actor ? config.Actors : config.Targets).Add(fighter);
                }
            }
            return config;
        }
        private static void OpenLabGameView() => EditorApplication.ExecuteMenuItem("Window/General/Game");
        private List<StudioBattleLabBridge.VisualSelection> BuildLabVisuals(BattleLabConfiguration config)
        {
            var result = new List<StudioBattleLabBridge.VisualSelection>();
            for (var team = 0; team < 2; team++)
            {
                var actor = team == 0;
                var fighters = actor ? config.Actors : config.Targets;
                var sourceSlots = LabFormationIndices(actor, config.Mode).Select(index => LabSlots(actor)[index]).ToList();
                for (var i = 0; i < fighters.Count; i++)
                {
                    var slot = sourceSlots[i];
                    if (slot.Profile != null || slot.Model != null || slot.ModelScale != 1 || slot.ModelYaw != 0)
                        result.Add(new StudioBattleLabBridge.VisualSelection { FighterId = (team == 0 ? TeamSide.Player : TeamSide.Opponent) + ":" + i + ":" + fighters[i].Definition.Id,
                            AssetPath = AssetDatabase.GetAssetPath(slot.Model), ProfilePath = AssetDatabase.GetAssetPath(slot.Profile), Scale = slot.ModelScale, Yaw = slot.ModelYaw });
                }
            }
            return result;
        }
        private void RefreshLabLive(bool force)
        {
            if (_labLiveStatus == null || _labLiveStatus.panel == null) return;
            var controller = StudioBattleLabBridge.Controller;
            if (controller == null) { _labLiveControls.Clear(); _labFacts.Clear(); _labLiveRevision = -1; _labAuthoritative = _labDisplayed = null; _labLiveStatus.text = EditorApplication.isPlaying ? "Waiting for Battle Lab scene startup…" : "Lab stopped. Launch a disposable session to inspect state."; RefreshProblems(); return; }
            var state = controller.LabSnapshot;
            if (state == null) { _labLiveStatus.text = "Creating the runtime session…"; return; }
            var displayed = controller.LabDisplaySnapshot;
            _labAuthoritative = state; _labDisplayed = displayed; RefreshProblems();
            _labLiveStatus.text = BattleLabContext.Mode + " · seed " + BattleLabContext.Seed + "\nTurn " + state.TurnNumber + " / revision " + state.Revision + " · " + state.Phase + "\nPresentation: " + controller.PresentationPhase + " · " + controller.LabPresentedFacts.Count + " presented facts\nCombat RNG " + state.RngState + " (" + state.RngDrawCount + " draws)\nCard RNG " + state.CardRngState + " (" + state.CardRngDrawCount + " draws)\n" + string.Join("\n", state.Player.Fighters.Concat(state.Opponent.Fighters).Select(f => f.Id + " · HP " + f.Health + " · shield " + f.Shield + " · gauge " + f.PowerGauge + (f.IsReserve ? " · reserve" : "") + " · " + f.Statuses.Instances.Count + " statuses"));
            var ready = controller.LabCanAct && !EditorApplication.isPaused;
            if (!force && _labLiveRevision == state.Revision && _labWasReady == ready && _labWasPaused == EditorApplication.isPaused && _labLiveController == controller.GetInstanceID() && _labLiveControls.childCount > 0) return;
            _labWasReady = ready; _labWasPaused = EditorApplication.isPaused; _labLiveController = controller.GetInstanceID();
            _labLiveRevision = state.Revision; _labLiveControls.Clear(); _labFacts.Clear();
            var cards = state.Player.Hand.Select(c => c.Id).ToList();
            if (cards.Count > 0)
            {
                if (!cards.Contains(_labCard)) _labCard = cards[0];
                var card = new PopupField<string>("Runtime hand", cards, _labCard);
                Func<string, string> display = id => { var c = state.Player.Hand.First(x => x.Id == id); var f = state.Player.FindFighter(c.OwnerFighterId) ?? state.Opponent.FindFighter(c.OwnerFighterId); return f.Definition.Id + " · " + (c.Kind == CardKind.Ultimate ? "Ultimate" : c.SkillId) + " · rank " + c.Rank; };
                card.formatListItemCallback = display; card.formatSelectedValueCallback = display; card.RegisterValueChangedCallback(e => _labCard = e.newValue); _labLiveControls.Add(card);
                var targets = state.Player.LivingActive().Concat(state.Opponent.LivingActive()).Select(f => f.Id).ToList();
                if (!targets.Contains(_labTarget)) _labTarget = state.Opponent.LivingActive().FirstOrDefault()?.Id ?? targets.FirstOrDefault();
                if (targets.Count > 0) { var target = new PopupField<string>("Action target", targets, _labTarget); target.RegisterValueChangedCallback(e => _labTarget = e.newValue); _labLiveControls.Add(target); }
                Button(_labLiveControls, "Play selected card & commit turn", () => { if (!controller.LabPlayCard(_labCard, _labTarget, out var error)) SetStatus(error); }).SetEnabled(ready);
            }
            Button(_labLiveControls, "Pass turn / advance status clocks", () => { if (!controller.LabPassTurn(out var error)) SetStatus(error); }).SetEnabled(ready);
            Button(_labLiveControls, EditorApplication.isPaused ? "Resume simulation" : "Pause simulation", () => { EditorApplication.isPaused = !EditorApplication.isPaused; RefreshLabLive(true); });
            var fighters = state.Player.Fighters.Concat(state.Opponent.Fighters).Select(f => f.Id).ToList();
            if (!fighters.Contains(_labInspect)) _labInspect = fighters.First();
            var inspect = new PopupField<string>("Inspect fighter", fighters, _labInspect); inspect.RegisterValueChangedCallback(e => _labInspect = e.newValue); _labLiveControls.Add(inspect);
            Button(_labLiveControls, "Open runtime character inspector", () => { if (!controller.LabInspect(_labInspect)) SetStatus("Wait for planning or close the current inspector."); }).SetEnabled(ready);
            foreach (var item in state.Events.Where(e => e.Kind == BattleEventKind.DamageApplied || e.Kind == BattleEventKind.HealApplied || e.Kind == BattleEventKind.StatusApplied || e.Kind == BattleEventKind.StatusRemoved).Reverse().Take(40))
                Body(_labFacts, "#" + item.Id + " " + item.Kind + " · " + item.SourceId + " → " + item.TargetId + "\n" + (item.HitCount > 0 ? "hit " + item.HitIndex + "/" + item.HitCount + " · " : "") + item.DamageOrigin + " · amount " + item.Amount + " · HP after " + item.HealthAfter, "studio-code");
        }
    }
}
#endif


