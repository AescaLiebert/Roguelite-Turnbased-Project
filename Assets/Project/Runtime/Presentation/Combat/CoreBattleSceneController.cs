using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FightingAllstar.Adapters;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation.Route;
using FightingAllstar.Presentation.Navigation;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using CoreBattleState = FightingAllstar.Core.Combat.BattleState;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>Renders the Core battle in the existing 3D scene without owning combat rules.</summary>
    [DefaultExecutionOrder(-10000)]
    public sealed partial class CoreBattleSceneController : MonoBehaviour
    {
        private const string RecoveryBlockedMessage = "Can't Recovery";
        private const string HealingCardBlockedMessage = "Can't Use Healing Card";

        [SerializeField] private string returnScene = "Combat";
        [SerializeField, Range(0f, 1f)] private float eventDelay = 0.25f;
        [SerializeField] private UIDocument battleDocument;
        [SerializeField] private VisualTreeAsset cardTemplate;
        [SerializeField] private Texture2D rankOneFrameTexture;
        [SerializeField] private Texture2D rankTwoFrameTexture;
        [SerializeField] private Texture2D rankThreeFrameTexture;
        [SerializeField] private GameObject damageTotalPanel;
        [SerializeField] private TMP_Text damageTotalValue;
        [Header("Floating Combat Text")]
        [SerializeField] private FloatingCombatTextSettingsSO fctSettings;

        public FloatingCombatTextSettingsSO FctSettings => fctSettings != null ? fctSettings : FloatingCombatTextSettingsSO.GetDefault();

        private IBattleSession _session;
        private bool _trainingMode;
        [NonSerialized] private CoreBattleState _snapshot;
        private PlanDraft _draft;
        private VisualElement _handRow;
        private VisualElement _actionRow;
        private VisualElement _tooltipContainer;
        private Image _tooltipCharacterIcon;
        private Image _tooltipTypeIcon;
        private Label _tooltipCardTitle;
        private VisualElement _tooltipStatusGrid;
        private Label _tooltipCardDesc;
        private Label _tooltipKeywordsDesc;
        private Label _tooltipText;
        private Button _resetButton;
        private readonly List<VisualElement> _actionSlots = new List<VisualElement>();
        private readonly List<VisualElement> _actionContents = new List<VisualElement>();
        private readonly List<Label> _actionMarkers = new List<Label>();
        private sealed class ActionSlotCardEntry
        {
            public VisualElement View;
            public CardState Card;
            public string TargetId;
            public int ActionIndex;
        }
        private readonly List<ActionSlotCardEntry> _actionSlotCardEntries = new List<ActionSlotCardEntry>();
        private readonly Dictionary<string, VisualElement> _handCardViews = new Dictionary<string, VisualElement>();
        private string _tooltipCardId;
        private string _preferredTargetId;
        private bool _targetPointerStarted;
        private Vector2 _targetPointerOrigin;
        private TargetReticle _targetReticle;
        private TargetReticle _opponentTauntReticle;
        private bool _isPlayingEvents;
        private int _requestSequence;
        private readonly Dictionary<string, GameObject> _fighterViews = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, float> _fighterGroundOffsets = new Dictionary<string, float>();
        private readonly Dictionary<string, CoreFighterHud> _fighterBillboards = new Dictionary<string, CoreFighterHud>();
        private bool _openingSequenceComplete;
        private string _damageTotalOwnerId;
        private long _damageTotalAmount;
        private Coroutine _damageTotalHideCoroutine;
        // Match the authored face; a wider wrapper creates invisible gaps in the hand.
        private const float CardWidth = 76f;
        private const float CardHeight = 126f;

        private void Awake()
        {
            EnableBattlePresentation();
            EnsureTargetReticle();
        }

        private void Update()
        {
            HandleInspectorInput();
            HandleTargetSelectionInput();
            UpdateTargetVisual();
            UpdateTauntVisuals();
            UpdateAllyTargetPicker();
            if (_onlineMode) TickOnlineTurnTimer();
            else TickOfflineFriendlyTurnTimer();
        }

        private void EnsureTargetReticle()
        {
            if (_targetReticle == null)
            {
                _targetReticle = FindFirstObjectByType<TargetReticle>(FindObjectsInactive.Include);
                if (_targetReticle == null)
                {
                    var obj = new GameObject("BattleTargetReticle");
                    _targetReticle = obj.AddComponent<TargetReticle>();
                }
            }
            _opponentTauntReticle = CreateTauntReticle("OpponentActiveTauntReticle");
            _targetReticle.SetVisible(false);
        }

        private TargetReticle CreateTauntReticle(string reticleName)
        {
            var obj = new GameObject(reticleName);
            obj.transform.SetParent(transform, false);
            var reticle = obj.AddComponent<TargetReticle>();
            reticle.SetTauntAppearance(true);
            reticle.SetVisible(false);
            return reticle;
        }

        private void UpdateTauntVisuals()
        {
            // Reticles belong to the local player's planning UI, including taunt indicators.
            var show = CanPlan;
            UpdateTauntVisual(_opponentTauntReticle, show ? _snapshot.Opponent : null);
        }

        private void UpdateTauntVisual(TargetReticle reticle, BattleTeamState team)
        {
            if (reticle == null) return;
            var taunter = CardTargetingSystem.GetActiveTaunter(team);
            if (taunter != null && _fighterViews.TryGetValue(taunter.Id, out var view) && view != null && view.activeInHierarchy)
                reticle.AttachTo(view.transform);
            else
                reticle.AttachTo(null);
        }

        private void Start()
        {
            if (TryStartOnlineBattle()) return;
            var sceneName = SceneManager.GetActiveScene().name;
            _battleLab = BattleLabContext.IsReady && (sceneName == "Training" ||
                BattleLabContext.IsFriendlyMatch && (sceneName == "Battle" || sceneName == "BattleTeyvat"));
            if (_battleLab && !BattleLabContext.IsFriendlyMatch) EnableLabBackgroundSimulation();
            _trainingMode = _battleLab ? BattleLabContext.Mode == FightingAllstar.Core.Studio.BattleLabMode.TrainingBattle : sceneName == "Training";
            FightingAllstar.Core.Combat.AI.EnemyAiPlanner.LogCallback = msg => Debug.Log(msg, this);
            BindBattleHud();
            if (_battleLab) BindLabControls(); else if (_trainingMode) BindTrainingControls();
            if (damageTotalPanel != null) damageTotalPanel.SetActive(false);
            if (damageTotalValue != null)
            {
                damageTotalValue.enableAutoSizing = true;
                damageTotalValue.fontSizeMin = 18f;
                damageTotalValue.fontSizeMax = Mathf.Max(18f, damageTotalValue.fontSizeMax);
                damageTotalValue.textWrappingMode = TextWrappingModes.NoWrap;
                damageTotalValue.overflowMode = TextOverflowModes.Truncate;
            }
            EncounterProjection encounter = null;
            ulong seed = 0;
            var hasEncounter = _battleLab ? true : _trainingMode ? TrainingContext.TryCreateEncounter(out encounter, out seed) :
                LocalEncounterContext.TryConsumeEncounter(out encounter, out seed);
            if (!hasEncounter)
            {
                Debug.LogWarning("No battle encounter is pending. Open Gacha, set CharacterLoadOut, then enter a Dungeon.", this);
                SetControls(false);
                return;
            }

            try
            {
                var labInitial = _battleLab ? BattleLabContext.CreateBattle(out encounter) : null;
                EnsureFighterAttributes(encounter);
                var playerCC = DungeonEnemyFactory.TeamCombatClass(encounter.PlayerTeam);
                var opponentCC = DungeonEnemyFactory.TeamCombatClass(encounter.EnemyTeam);
                var playerFirst = _battleLab ? labInitial.ActingSide == TeamSide.Player : _trainingMode || playerCC >= opponentCC;
                var firstSide = playerFirst ? TeamSide.Player : TeamSide.Opponent;
                var initialState = labInitial ?? (_trainingMode || LocalEncounterContext.IsPreview
                    ? RunBattleBridge.CreateLocalBattle(encounter, seed, firstSide, training: _trainingMode,
                        mode: _trainingMode ? TrainingContext.PassiveMode : BattleModeMask.PvE)
                    : RunBattleBridge.CreateLocalBattle(encounter, firstSide));
                var expertOpponent = _battleLab ? BattleLabContext.ExpertOpponent : DungeonDifficulty.Level(encounter.DifficultyBonusPercent) >= 4;
                _session = new LocalBattleSession(initialState, passiveOpponent: _battleLab && _trainingMode,
                    expertOpponent: expertOpponent);
                // LocalBattleSession may already have resolved an enemy-first turn. Display the opening state first.
                _snapshot = initialState.Clone();
                _displayState = BattlePlaybackState.BeforeOpeningDeal(initialState);
                SpawnFighterViews(_snapshot, encounter);
                _stage = gameObject.AddComponent<BattleStagePresenter>();
                _stage.Initialize(_fighterViews, _snapshot);
                InitializeProfilePlayback();
                SetBattleHudVisible(false);
                RefreshView();
                PlayOpeningSequence(playerCC, opponentCC, playerFirst, encounter);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception, this);
                SetControls(false);
            }
        }

        private static void EnableBattlePresentation()
        {
            SetActive("UnitUICanvas");
            SetActive("MasterUICanvas");
        }

        private static void SetActive(string name)
        {
            var target = GameObject.Find(name);
            if (target != null) target.SetActive(true);
        }

        private void PlayOpeningSequence(long playerCC, long opponentCC, bool playerFirst, EncounterProjection encounter)
        {
            var openingPresenter = FindFirstObjectByType<BattleOpeningPresenter>(FindObjectsInactive.Include);
            openingPresenter?.HideCoreIntro();
            StartCoroutine(CompareCombatClass(playerCC, opponentCC, playerFirst,
                LoadOpeningArt(encounter.PlayerTeam), LoadOpeningArt(encounter.EnemyTeam)));
        }

        private static Sprite LoadOpeningArt(IReadOnlyList<EncounterFighterSnapshot> team)
        {
            if (team == null || team.Count == 0) return null;
            // FormationSlot is zero-based. An empty POS 1 falls back to the first occupied active slot.
            var first = team.Where(fighter => fighter != null && !fighter.IsReserve)
                .OrderBy(fighter => fighter.FormationSlot).FirstOrDefault();
            var character = LoadCharacter(first?.DefinitionId ?? first?.Definition?.Id);
            return character != null ? character.FighterIcon ?? character.FighterPic ?? character.FighterFull : null;
        }

        private static void EnsureFighterAttributes(EncounterProjection encounter)
        {
            if (encounter == null) return;
            if (encounter.PlayerTeam != null)
            {
                foreach (var f in encounter.PlayerTeam)
                {
                    if (f?.Definition != null && string.IsNullOrEmpty(f.Definition.AttributeId))
                    {
                        var co = LoadCharacter(f.Definition.Id);
                        if (co != null) f.Definition.AttributeId = "attribute." + co.FighterAttribute.ToString().ToLowerInvariant();
                    }
                }
            }
            if (encounter.EnemyTeam != null)
            {
                foreach (var f in encounter.EnemyTeam)
                {
                    if (f?.Definition != null && string.IsNullOrEmpty(f.Definition.AttributeId))
                    {
                        var co = LoadCharacter(f.Definition.Id);
                        if (co != null) f.Definition.AttributeId = "attribute." + co.FighterAttribute.ToString().ToLowerInvariant();
                    }
                }
            }
        }

        private void SpawnFighterViews(CoreBattleState state, EncounterProjection encounter)
        {
            _fighterViews.Clear();
            _fighterGroundOffsets.Clear();
            _fighterBillboards.Clear();
            SpawnTeamViews(state.Player, "Hero", encounter?.PlayerTeam, isPlayerTeam: true);
            SpawnTeamViews(state.Opponent, "Enemy", encounter?.EnemyTeam, isPlayerTeam: false);
        }

        private void SpawnTeamViews(BattleTeamState team, string anchorPrefix,
            IReadOnlyList<EncounterFighterSnapshot> encounterTeam, bool isPlayerTeam)
        {
            foreach (var fighter in team.Fighters)
            {
                var character = LoadCharacter(fighter.Definition.Id);
                if (character != null && string.IsNullOrEmpty(fighter.Definition?.AttributeId))
                    fighter.Definition.AttributeId = "attribute." + character.FighterAttribute.ToString().ToLowerInvariant();
                var slot = fighter.IsReserve ? 3 : fighter.FormationSlot;
                var anchorName = anchorPrefix == "Hero" ? "CharHeroPosition" : "EnemyHeroPosition";
                var anchor = GameObject.Find(anchorName + (Mathf.Clamp(slot, 0, 2) + 1));
                var position = anchor == null ? new Vector3(anchorPrefix == "Hero" ? -3f : 3f, 0f, 0f) : anchor.transform.position;
                var rotation = BattleFighterView.FormationRotation(fighter.Side);
                var labVisual = _battleLab ? BattleLabContext.VisualFor(fighter.Id) : null;
                var prefab = labVisual?.Profile?.Prefab != null ? labVisual.Profile.Prefab : labVisual?.Prefab != null ? labVisual.Prefab : character?.Fighter3DPrefab;
                var view = prefab != null
                    ? BattleFighterView.Create(prefab, position, rotation,
                        (labVisual?.Profile != null ? labVisual.Profile.Yaw : character?.FighterModelYawOffset ?? 0) + (labVisual?.Yaw ?? 0), labVisual?.Profile?.Prefab != null || labVisual?.Prefab != null ? null : character?.Fighter3DMesh, labVisual?.Profile?.Prefab != null || labVisual?.Prefab != null ? null : character?.Fighter3DMaterial)
                    : CreatePlaceholder(fighter, position, rotation);
                if (labVisual != null) view.transform.localScale *= labVisual.Scale;
                if (labVisual?.Profile != null) view.transform.localScale *= Mathf.Max(.01f,labVisual.Profile.Scale);
                FightingAllstar.Rendering.MapRenderContext.Active?.PrepareActor(view);
                var groundOffset = CalculateGroundOffset(view, position.y);
                view.transform.position += Vector3.up * groundOffset;
                _fighterGroundOffsets[fighter.Id] = groundOffset;
                view.name = "CoreFighter_" + fighter.Id;
                var draftStance = view.GetComponent<ActorDraftStanceController>() ?? view.AddComponent<ActorDraftStanceController>();
                draftStance.Configure(fighter.Definition?.Id, labVisual?.Profile,
                    character?.IdleAnimationClip, character?.StanceReadyAnimationClip, character?.UltStanceReadyAnimationClip,
                    UltimateAccent(character?.FighterAttribute ?? FighterAttribute.Purple));
                WireOpponentTarget(view, fighter.Id);
                if (fighter.IsReserve) view.SetActive(false);
                _fighterViews[fighter.Id] = view;
                CreateCoreBillboard(fighter, view.transform, encounterTeam, isPlayerTeam);
            }
        }

        private static float CalculateGroundOffset(GameObject view, float groundY)
        {
            if (view == null) return 0f;
            var foundRenderer = false;
            var lowestPoint = groundY;
            foreach (var renderer in view.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer is ParticleSystemRenderer || renderer is LineRenderer) continue;
                if (!foundRenderer || renderer.bounds.min.y < lowestPoint) lowestPoint = renderer.bounds.min.y;
                foundRenderer = true;
            }
            return foundRenderer ? groundY - lowestPoint : 0f;
        }

        private void WireOpponentTarget(GameObject view, string fighterId)
        {
            var collider = view.GetComponentInChildren<Collider>();
            if (collider == null)
            {
                var box = view.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 1f, 0f);
                box.size = new Vector3(1.6f, 2.2f, 1.6f);
            }

            var target = view.GetComponent<CoreFighterTarget>();
            if (target == null) target = view.AddComponent<CoreFighterTarget>();
            target.Initialize(fighterId, SelectTarget);
        }

        private void CreateCoreBillboard(FighterState fighter, Transform target,
            IReadOnlyList<EncounterFighterSnapshot> encounterTeam, bool isPlayerTeam)
        {
            var factory = FindFirstObjectByType<FighterWorldHudFactory>(FindObjectsInactive.Include);
            if (factory == null) return;
            var attrId = fighter.Definition?.AttributeId;
            var level = 0;
            if (isPlayerTeam)
                level = PlayerInventoryService.Instance?.FindOwnedByDefinition(fighter.Definition?.Id)?.level ?? 0;
            var character = LoadCharacter(fighter.Definition?.Id);
            if (level <= 0 && encounterTeam != null)
                foreach (var encounterFighter in encounterTeam)
                    if (encounterFighter != null && encounterFighter.FighterId == fighter.Id && encounterFighter.Level > 0)
                    {
                        level = encounterFighter.Level;
                        break;
                    }
            if (character != null)
            {
                if (level <= 0 && character.FighterLevel > 0) level = character.FighterLevel;
                if (string.IsNullOrEmpty(attrId))
                {
                    attrId = "attribute." + character.FighterAttribute.ToString().ToLowerInvariant();
                    if (fighter.Definition != null) fighter.Definition.AttributeId = attrId;
                }
            }
            if (level <= 0) level = 1;
            var currentMaxHealth = StatusSystem.GetEffectiveStats(fighter).MaxHealth;
            var hud = factory.CreateFighterHud(target, ShortId(fighter.Definition.Id), fighter.Health,
                currentMaxHealth, BattleCharacterInspector.EffectiveShield(fighter), fighter.PowerGauge, attrId, level);
            if (hud != null)
            {
                hud.SetTeamSide(fighter.Side);
                _fighterBillboards[fighter.Id] = hud;
            }
        }

        private void RefreshView()
        {
            if (_session == null) return;
            if (_openingSequenceComplete && !_isPlayingEvents && !_isAnimatingCards)
            {
                _snapshot = _session.GetSnapshot();
                _displayState = _draft?.GetPreviewSnapshot() ?? _snapshot.Clone();
            }
            RefreshWorldViews();
            SyncUltimateReady();
            RenderHand();
            RenderEnemyHand();
            RenderActionField();
            RenderTooltip();
            UpdateTargetVisual();

            var playerPlanning = _openingSequenceComplete && !_isPlayingEvents && !_isAnimatingCards &&
                _snapshot.Phase == BattlePhase.Planning && _snapshot.ActingSide == TeamSide.Player;
            SetControls(playerPlanning);
            if (_resetButton != null) _resetButton.SetEnabled(playerPlanning && _draft != null && _draft.Actions.Count > 0);

            if (_snapshot.Phase == BattlePhase.Complete)
                Debug.Log(_snapshot.IsDraw ? "Battle draw." : _snapshot.Winner == TeamSide.Player ? "Battle victory." : "Battle defeat.", this);
        }

        private void RenderHand()
        {
            if (_handRow == null) return;
            if (!_hudRevealed || _snapshot == null)
            {
                ClearHandViews();
                return;
            }

            var team = _isPlayingEvents || _isAnimatingCards || !_openingSequenceComplete
                ? _displayState.Player : _draft == null ? _snapshot.Player : _draft.Preview;
            var cleansedForHand = ComputeCleansedFightersForPlayerHand(team);
            var presentIds = new HashSet<string>();
            for (var index = team.Hand.Count - 1; index >= 0; index--)
            {
                var card = team.Hand[index];
                var capturedId = card.Id;
                presentIds.Add(capturedId);
                var owner = team.FindFighter(card.OwnerFighterId);
                var bypassed = StatusSystem.WillCleanseUnlockCard(card, owner, cleansedForHand);
                if (_handCardViews.TryGetValue(capturedId, out var view) && view != null)
                {
                    UpdateCardButton(view, card, owner, bypassed);
                }
                else
                {
                    view = AddCardButton(_handRow, card, owner,
                        () => QueueCard(capturedId), () => ShowTooltip(capturedId), HideTooltip,
                        destination => QueueMoveTo(capturedId, destination), bypassed);
                    if (view != null) _handCardViews[capturedId] = view;
                }
            }

            var removedIds = _handCardViews.Keys.Where(id => !presentIds.Contains(id)).ToList();
            foreach (var id in removedIds)
            {
                if (_handCardViews[id] != null) _handCardViews[id].RemoveFromHierarchy();
                _handCardViews.Remove(id);
            }
            // Later appended cards appear on the left; existing card views stay stable.
            for (var index = team.Hand.Count - 1; index >= 0; index--)
            {
                var view = _handCardViews[team.Hand[team.Hand.Count - 1 - index].Id];
                if (_dragCardId == null && (view.parent != _handRow || _handRow.IndexOf(view) != index)) _handRow.Insert(index, view);
            }
            if (!string.IsNullOrEmpty(_tooltipCardId) && !presentIds.Contains(_tooltipCardId)) HideTooltip();
            LayoutHandCards();
            RefreshMergeAvailability(team);
        }

        private void ClearHandViews()
        {
            foreach (var view in _handCardViews.Values)
                if (view != null) view.RemoveFromHierarchy();
            _handCardViews.Clear();
        }

        private void LayoutHandCards()
        {
            if (_handRow == null) return;
            var count = _handRow.childCount;
            if (count == 0) return;
            var rowWidth = _handRow.resolvedStyle.width;
            if (rowWidth <= 0f) return;

            var team = _isPlayingEvents || _isAnimatingCards || !_openingSequenceComplete
                ? _displayState?.Player : _draft?.Preview ?? _snapshot?.Player;
            var capacity = Mathf.Max(count, team?.HandCapacity ?? 7);
            var step = HandStep(rowWidth, CardWidth, capacity, 20f);
            var totalWidth = CardWidth + (count - 1) * step;
            var left = Mathf.Max(12f, rowWidth - totalWidth - 8f);

            for (var index = 0; index < count; index++)
            {
                // Z-order changes during a hold must not move logical hand slots.
                var id = team != null && index < team.Hand.Count ? team.Hand[team.Hand.Count - 1 - index].Id : null;
                var card = id != null && _handCardViews.TryGetValue(id, out var view) ? view : _handRow[index];
                card.style.position = Position.Absolute;
                card.style.left = left + index * step;
                card.style.width = CardWidth;
                card.style.height = CardHeight;
            }
        }

        private void RenderActionField()
        {
            if (_actionRow == null) return;
            if (_isPlayingEvents) return;
            _actionRow.style.flexDirection = FlexDirection.RowReverse;
            _actionSlotCardEntries.Clear();
            foreach (var contents in _actionContents) contents.Clear();
            foreach (var marker in _actionMarkers) marker.style.display = DisplayStyle.Flex;
            if (_snapshot == null) return;

            var actions = _draft == null ? new List<PlannedAction>() : _draft.Actions.ToList();
            var cleansedBeforeSlot = new HashSet<string>[actions.Count];
            var cleansedSoFar = new HashSet<string>(StringComparer.Ordinal);
            for (var a = 0; a < actions.Count; a++)
            {
                cleansedBeforeSlot[a] = new HashSet<string>(cleansedSoFar, StringComparer.Ordinal);
                if (actions[a].IsMove) continue;
                var queuedCard = a < _draftCards.Count ? _draftCards[a] :
                    _snapshot.Player.Hand.Find(item => item.Id == actions[a].CardId);
                StatusSystem.AccumulateCleansedFighters(_snapshot.Player, queuedCard, actions[a].TargetFighterId, cleansedSoFar);
            }
            var visibleSlotCount = _snapshot.ActingSide == TeamSide.Player && _snapshot.ActionBudget > 0
                ? _snapshot.ActionBudget
                : (_snapshot.Player.LivingActive().Count > 2 ? 3 : 2);
            for (var index = 0; index < _actionSlots.Count; index++)
            {
                var slot = _actionSlots[index];
                var actionIndex = _actionSlots.Count - 1 - index;
                slot.style.display = actionIndex < visibleSlotCount ? DisplayStyle.Flex : DisplayStyle.None;
                if (index < _actionMarkers.Count)
                {
                    _actionMarkers[index].text = (actionIndex + 1).ToString();
                    _actionMarkers[index].RemoveFromClassList("move-marker");
                }
                if (actionIndex >= visibleSlotCount) continue;
                if (actionIndex >= actions.Count)
                {
                    continue;
                }

                if (actions[actionIndex].IsMove)
                {
                    if (index < _actionMarkers.Count)
                    {
                        _actionMarkers[index].text = "MOVE";
                        _actionMarkers[index].AddToClassList("move-marker");
                    }
                    continue;
                }

                var card = actionIndex < _draftCards.Count ? _draftCards[actionIndex] :
                    _snapshot.Player.Hand.Find(item => item.Id == actions[actionIndex].CardId);
                var owner = card == null ? null : _snapshot.Player.FindFighter(card.OwnerFighterId);
                if (card != null)
                {
                    var bypassed = StatusSystem.WillCleanseUnlockCard(card, owner, cleansedBeforeSlot[actionIndex]);
                    var view = AddCardButton(_actionContents[index], card, owner, null, null, null,
                        disableBypassed: bypassed);
                    if (view != null)
                        _actionSlotCardEntries.Add(new ActionSlotCardEntry
                        {
                            View = view,
                            Card = card,
                            TargetId = actions[actionIndex].TargetFighterId,
                            ActionIndex = actionIndex
                        });
                    _actionMarkers[index].style.display = DisplayStyle.None;

                }
            }
        }

        private void RenderTooltip()
        {
            var hand = _draft == null ? _snapshot?.Player : _draft.Preview;
            var card = string.IsNullOrEmpty(_tooltipCardId) || hand == null
                ? null : hand.Hand.Find(item => item.Id == _tooltipCardId);
            if (card == null)
            {
                if (_tooltipContainer != null) _tooltipContainer.style.display = DisplayStyle.None;
                if (_tooltipText != null) _tooltipText.style.display = DisplayStyle.None;
                return;
            }

            var owner = hand.FindFighter(card.OwnerFighterId);
            if (_tooltipContainer != null)
            {
                PopulateTooltipView(card, owner);
                _tooltipContainer.style.display = DisplayStyle.Flex;
            }
            else if (_tooltipText != null)
            {
                _tooltipText.text = GetTooltip(card, owner);
                _tooltipText.style.display = DisplayStyle.Flex;
            }
        }

        private void ShowTooltip(string id)
        {
            _tooltipCardId = id;
            RenderTooltip();
            UpdateTargetVisual();
        }

        private void HideTooltip()
        {
            _tooltipCardId = null;
            RenderTooltip();
            UpdateTargetVisual();
        }

        private AllyTargetPickerView _allyPicker;

        private void DismissAllyTargetPicker()
        {
            if (_allyPicker != null)
            {
                _allyPicker.RemoveFromHierarchy();
                _allyPicker = null;
            }
            if (_tray != null && _hudRevealed)
                _tray.style.visibility = Visibility.Visible;
        }

        private void UpdateAllyTargetPicker()
        {
            if (_allyPicker == null) return;
            _allyPicker.UpdateProjection(world =>
            {
                var ok = TryProjectCombatText(world, out var point, out var layerSize);
                return (ok, point, layerSize);
            }, Time.unscaledTime);
        }

        private void QueueCard(string cardId) => QueueCardTarget(cardId, null);

        private void QueueCardTarget(string cardId, string allyId)
        {
            if (!CanPlan) return;
            if (_draft == null) _draft = new PlanDraft(_snapshot);
            var card = _draft.Preview.Hand.Find(c => c.Id == cardId);
            if (card == null) return;
            if (card.TargetScope == EffectTargetScope.SelectedAlly && allyId == null)
            {
                DismissAllyTargetPicker();
                HideTooltip();
                var cardOwner = _snapshot.Player.FindFighter(card.OwnerFighterId);
                var cardCharacter = cardOwner == null ? null : LoadCharacter(cardOwner.Definition?.Id);
                var skillTypeSprite = LoadSkillTypeSprite(GetCardSkillType(card, cardOwner));
                var title = GetCardTitle(card, cardOwner, cardCharacter);
                var (desc, _, _) = ExtractCardDetails(card, cardOwner, cardCharacter);

                var allyEntries = new List<AllyTargetPickerView.AllyEntry>();
                foreach (var ally in _snapshot.Player.LivingActive())
                {
                    _fighterViews.TryGetValue(ally.Id, out var view);
                    allyEntries.Add(new AllyTargetPickerView.AllyEntry
                    {
                        FighterId = ally.Id,
                        DisplayName = ally.Definition?.DisplayName ?? ally.Id,
                        Portrait = LoadCharacter(ally.Definition?.Id)?.FighterIcon,
                        WorldTarget = view != null ? view.transform : null
                    });
                }

                VisualElement cardPreview = null;
                if (cardTemplate != null)
                {
                    var previewHost = new VisualElement { pickingMode = PickingMode.Ignore };
                    cardPreview = AddCardButton(previewHost, card, cardOwner, null, null, null);
                    cardPreview?.RemoveFromHierarchy();
                }

                _allyPicker = new AllyTargetPickerView(
                    allyEntries,
                    skillTypeSprite,
                    title,
                    desc,
                    cardPreview,
                    selectedId =>
                    {
                        DismissAllyTargetPicker();
                        QueueCardTarget(cardId, selectedId);
                    },
                    DismissAllyTargetPicker);
                if (_tray != null) _tray.style.visibility = Visibility.Hidden;
                _effectsLayer?.Add(_allyPicker);
                UpdateAllyTargetPicker();
                return;
            }
            DismissAllyTargetPicker();
            var target = card.TargetScope == EffectTargetScope.SelectedAlly ? _snapshot.Player.FindFighter(allyId) :
                card.TargetScope == EffectTargetScope.Self || card.TargetScope == EffectTargetScope.AllAllies ?
                    _snapshot.Player.FindFighter(card.OwnerFighterId) :
                    _snapshot.Opponent.LivingActive().FirstOrDefault(fighter => fighter.Id == _preferredTargetId)
                    ?? _snapshot.Opponent.LivingActive().FirstOrDefault();
            if (target == null)
            {
                Debug.LogWarning("No living opponent can receive this card.", this);
                return;
            }
            if (!_draft.QueuePlay(cardId, target.Id, out var error))
            {
                if (error == HealingCardBlockedMessage)
                    FloatText(card.OwnerFighterId, HealingCardBlockedMessage, "status");
                Debug.LogWarning(error, this);
                return;
            }
            _tooltipCardId = null;
            var queuedCard = _draft.LastEvents[0].Card.Clone();
            _draftCards.Add(queuedCard);
            ApplyPlayerDraftStance(queuedCard.OwnerFighterId, flashModel: true);
            StartCoroutine(AnimateDraft(_draft.LastEvents.Select(e => e.Clone()).ToList()));
        }

        private void SelectTarget(string targetId)
        {
            if (!CanPlan) return;
            var fighter = _snapshot.Opponent.LivingActive().FirstOrDefault(item => item.Id == targetId);
            if (fighter == null) return;
            _preferredTargetId = targetId;
            UpdateTargetVisual();
            if (!string.IsNullOrEmpty(_tooltipCardId)) RenderTooltip();
            Debug.Log("Preferred opponent target changed to " + targetId + " (Pos " + (fighter.FormationSlot + 1) + ").", this);
        }

        private void HandleTargetSelectionInput()
        {
            if (!CanPlan || _allyPicker != null) { _targetPointerStarted = false; return; }
            if (_snapshot.Phase != BattlePhase.Planning || _snapshot.ActingSide != TeamSide.Player) return;

            var livingOpponents = _snapshot.Opponent.LivingActive().ToList();
            if (livingOpponents.Count == 0) return;

            // Ensure a valid target is selected by default during drafting
            if (string.IsNullOrEmpty(_preferredTargetId) || !livingOpponents.Any(f => f.Id == _preferredTargetId))
            {
                SelectTarget(livingOpponents[0].Id);
            }

            var pointerPos = Input.touchCount > 0 ? (Vector3)Input.GetTouch(0).position : Input.mousePosition;
            if (Input.GetMouseButtonDown(0) || (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began))
            {
                _targetPointerOrigin = pointerPos;
                _targetPointerStarted = pointerPos.y >= Screen.height * .40f;
            }
            if (Input.touchCount > 1 || Vector2.Distance(pointerPos, _targetPointerOrigin) > 24f)
                _targetPointerStarted = false;
            var isPointerUp = Input.GetMouseButtonUp(0) || (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Ended);
            if (!isPointerUp) return;
            var tap = _targetPointerStarted;
            _targetPointerStarted = false;
            if (!tap) return;

            // Ignore input if tapping within the bottom card tray
            if (pointerPos.y < Screen.height * 0.40f) return;

            var mainCam = Camera.main;
            if (mainCam == null) return;

            // 1. Raycast for 3D physics colliders
            var ray = mainCam.ScreenPointToRay(pointerPos);
            if (Physics.Raycast(ray, out var hit, 100f))
            {
                var targetComp = hit.collider.GetComponentInParent<CoreFighterTarget>();
                if (targetComp != null && !string.IsNullOrEmpty(targetComp.FighterId))
                {
                    SelectTarget(targetComp.FighterId);
                    return;
                }
            }

            // 2. Screen-space proximity fallback to allow comfortable taps near enemy models
            float nearestDist = 120f;
            string nearestId = null;
            foreach (var fighter in livingOpponents)
            {
                if (_fighterViews.TryGetValue(fighter.Id, out var view) && view != null && view.activeInHierarchy)
                {
                    var screenPos = mainCam.WorldToScreenPoint(view.transform.position + new Vector3(0f, 1f, 0f));
                    if (screenPos.z > 0f)
                    {
                        var dist = Vector2.Distance(new Vector2(pointerPos.x, pointerPos.y), new Vector2(screenPos.x, screenPos.y));
                        if (dist < nearestDist)
                        {
                            nearestDist = dist;
                            nearestId = fighter.Id;
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(nearestId))
            {
                SelectTarget(nearestId);
            }
        }

        private void UpdateTargetVisual()
        {
            if (_targetReticle == null) return;

            if (!CanPlan)
            {
                _targetReticle.SetVisible(false);
                return;
            }

            var livingOpponents = _snapshot.Opponent.LivingActive().ToList();
            if (livingOpponents.Count == 0)
            {
                _targetReticle.SetVisible(false);
                return;
            }

            var targetFighter = livingOpponents.FirstOrDefault(f => f.Id == _preferredTargetId) ?? livingOpponents[0];
            _preferredTargetId = targetFighter.Id;

            var activeTaunter = CardTargetingSystem.GetActiveTaunter(_snapshot.Opponent);

            if (_fighterViews.TryGetValue(_preferredTargetId, out var targetView) && targetView != null && targetView.activeInHierarchy)
            {
                // Keep the chosen fallback visible unless the red taunt circle marks the same fighter.
                if (activeTaunter?.Id == _preferredTargetId)
                    _targetReticle.SetVisible(false);
                else
                    _targetReticle.AttachTo(targetView.transform);
            }
            else
            {
                _targetReticle.SetVisible(false);
            }
        }

        private IEnumerator CommitFilledActionField()
        {
            SetControls(false);
            yield return new WaitForSecondsRealtime(0.15f);
            CommitDraft();
        }

        private void ResetDraft()
        {
            if (!CanPlan) return;
            DismissAllyTargetPicker();
            _draft?.Reset();
            _draftCards.Clear();
            _stage?.ResetDraftStances(TeamSide.Player);
            _passiveActivationActionsPresented.Clear();
            _tooltipCardId = null;
            Debug.Log("Action field reset.", this);
            RefreshView();
            UpdateTargetVisual();
        }

        private void ApplyPlayerDraftStance(string fighterId, bool flashModel)
        {
            if (_stage == null || string.IsNullOrEmpty(fighterId)) return;
            var stance = ResolveDraftStance(fighterId, _draftCards);
            _stage.SetDraftStance(fighterId, stance, flashModel);
        }

        private static ActorDraftStance ResolveDraftStance(string fighterId, IEnumerable<CardState> queuedCards)
        {
            if (string.IsNullOrEmpty(fighterId) || queuedCards == null) return ActorDraftStance.Idle;
            var hasSkill = false;
            foreach (var card in queuedCards)
            {
                if (card == null || card.OwnerFighterId != fighterId) continue;
                if (card.Kind == CardKind.Ultimate) return ActorDraftStance.UltimateReady;
                hasSkill = true;
            }
            return hasSkill ? ActorDraftStance.SkillReady : ActorDraftStance.Idle;
        }

        private void CommitDraft()
        {
            if (_session == null || _isPlayingEvents) return;
            if (_onlineMode)
            {
                CommitOnlineDraft();
                return;
            }
            var previousEventId = _snapshot.Events.Count == 0 ? 0 : _snapshot.Events[_snapshot.Events.Count - 1].Id;
            var actions = _draft == null ? 0 : _draft.Actions.Count;
            var plan = _draft == null
                ? new TurnPlan { RequestId = _snapshot.MatchId + ":request:" + (++_requestSequence), ExpectedRevision = _snapshot.Revision }
                : _draft.BuildPlan(_snapshot.MatchId + ":request:" + (++_requestSequence));
            if (!_session.Submit(plan, out var error))
            {
                Debug.LogWarning(error, this);
                _commitPending = false;
                RefreshView();
                return;
            }

            var events = _session.GetEventsAfter(previousEventId);
            _suppressDraftCardPlayback = _draft != null && _draftCards.Count > 0;
            _displayState = _suppressDraftCardPlayback ? _draft.GetPreviewSnapshot() : _snapshot.Clone();
            _draft = null;
            _draftCards.Clear();
            _tooltipCardId = null;
            Debug.Log("Turn committed with " + actions + " action(s).", this);
            if (actions == 0 && events.Count == 0) RefreshView();
            else StartCoroutine(PlayEvents(events));
        }

        private IEnumerator PlayEvents(IReadOnlyList<BattleEvent> events)
        {
            DismissAllyTargetPicker();
            _isPlayingEvents = true;
            _beforeActionWindow = false;
            SetControls(false);
            _passiveActivationActionsPresented.Clear();
            UpdateTargetVisual();
            UpdateTauntVisuals();
            _executionIndex = -1;
            _koSequenceActive = false;
            _koSequenceCompleted = false;
            var defeatImpacts = ImpactPresentationRules.FindDefeatImpacts(events);
            var koImpact = FindKoImpact(events, defeatImpacts);
            for (var index = 0; index < events.Count; index++)
            {
                var item = events[index];
                if (item.ResolvedInDraft && (_suppressDraftCardPlayback || _presentedEnemyDraft))
                {
                    RecordLabPresented(item);
                    continue;
                }
                if (item.Kind == BattleEventKind.ActionTiming)
                {
                    _beforeActionWindow = item.Timing == CardEffectTiming.BeforeAction;
                    if (_beforeActionWindow)
                    {
                        _hitWindow = false;
                        RecordLabPresented(item);
                        continue;
                    }
                }
                if (item.Kind == BattleEventKind.CardPlayed || item.Kind == BattleEventKind.CounterStarted)
                {
                    _actionFramingReaction = SnapshotActionReaction(events, index);
                    _actionFeedbackTargets = SnapshotActionFeedbackTargets(events, index);
                }
                _hasQueuedCardExecution = HasQueuedExecution(events, index);
                if (IsExecutionEvent(item) && _executionIndex < 0) PrepareExecution(events, index);

                if (item.Kind == BattleEventKind.CardRankChanged)
                {
                    var changes = CollectRankChanges(events, ref index);
                    PresentRankChanges(changes);
                    foreach (var change in changes) RecordLabPresented(change);
                    continue;
                }

                if (ImpactPresentationRules.IsImpactMember(item))
                {
                    var batch = new List<BattleEvent> { item };
                    while (index + 1 < events.Count && ImpactPresentationRules.IsImpactMember(events[index + 1]) &&
                        ImpactPresentationRules.SharesImpactBatch(item, events[index + 1]))
                        batch.Add(events[++index]);
                    HashSet<string> lethalTargetIds = null;
                    foreach (var hit in batch)
                    {
                        if (!defeatImpacts.Contains(hit)) continue;
                        lethalTargetIds ??= new HashSet<string>();
                        lethalTargetIds.Add(hit.TargetId);
                    }
                    if (koImpact != null && batch.Contains(koImpact))
                        yield return PlayKoSequence(batch, lethalTargetIds, koImpact, ShouldZoomForKo(events, koImpact));
                    else if (_beforeActionWindow) PresentBeforeActionFeedback(batch);
                    else yield return PresentFeedbackBatch(batch, lethalTargetIds,
                        restoreUltimateHud: _ultimateHudHidden && IsFinalDamageBatch(events, index, batch));
                    foreach (var presented in batch) RecordLabPresented(presented);
                    continue;
                }

                if (item.Kind == BattleEventKind.FieldCreated || item.Kind == BattleEventKind.FieldRemoved)
                    _stage.PresentField(item);
                else if (_beforeActionWindow) PresentBeforeActionEvent(item);
                else yield return PresentEvent(item);
                RecordLabPresented(item);
            }
            _beforeActionWindow = false;
            // Let Card Execution and Camera finish their sequence completely before entering the next FSM stage.
            yield return FinishActionVisual();
            yield return _stage.Turn(TeamSide.Player);
            _openingSequenceComplete = true;
            _isPlayingEvents = false;
            _commitPending = false;
            _suppressDraftCardPlayback = false;
            _executionIndex = -1;
            _snapshot = _session.GetSnapshot();
            if (_onlineMode && TryDrainOnlineUpdates()) yield break;
            if (_snapshot.Phase == BattlePhase.Complete)
            {
                _displayState = _snapshot.Clone();
                ShowBattleResult();
            }
            else
            {
                SetPhase(_onlineMode && _snapshot.ActingSide != TeamSide.Player
                    ? BattlePresentationPhase.EnemyPlanning
                    : BattlePresentationPhase.Planning);
                RefreshView();
                UpdateTargetVisual();
            }
        }

        private void FinishBattle()
        {
            if (_onlineMode) { FinishOnlineBattle(); return; }
            if (_battleLab) { BattleLabContext.Exit(); return; }
            if (_trainingMode) { ExitTraining(); return; }
            if (ExitPreview()) return;
            if (_battleRunResultApplied) LocalEncounterContext.Clear();
            else LocalEncounterContext.StoreResult(_session.GetSnapshot());
            FightingAllstar.Presentation.ScreenMotion.LoadScene(returnScene);
        }

        private void SurrenderRun()
        {
            if (_onlineMode) { SurrenderOnlineBattle(); return; }
            if (_battleLab) { BattleLabContext.Exit(); return; }
            if (_trainingMode) { ExitTraining(); return; }
            if (ExitPreview()) return;
            var store = new LocalRunStateStore();
            store.Clear();
            LocalEncounterContext.Clear();
            DungeonFlowContext.Clear();
            FightingAllstar.Presentation.ScreenMotion.LoadScene(returnScene);
        }

        private bool ExitPreview()
        {
            if (!LocalEncounterContext.IsPreview) return false;
            LocalEncounterContext.Clear();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            FightingAllstar.Presentation.ScreenMotion.LoadScene(returnScene);
#endif
            return true;
        }

        private void RefreshWorldViews()
        {
            var display = _displayState ?? _snapshot;
            foreach (var fighter in display.Player.Fighters.Concat(display.Opponent.Fighters))
            {
                if (!_fighterViews.TryGetValue(fighter.Id, out var view) || view == null) continue;
                var visible = fighter.IsAlive && !fighter.IsReserve;
                view.SetActive(visible);
                _stage.SyncActorVisualEffects(fighter);
                if (visible) PositionView(fighter, view);
                if (_fighterBillboards.TryGetValue(fighter.Id, out var billboard) && billboard != null)
                {
                    billboard.gameObject.SetActive(visible && _hudRevealed);
                    billboard.SetCoreHealth(fighter.Health, StatusSystem.GetEffectiveStats(fighter).MaxHealth);
                    billboard.SetPowerGaugeVisible(!fighter.PowerGaugeDisabled);
                    billboard.SetShield(BattleCharacterInspector.EffectiveShield(fighter), StatusSystem.GetEffectiveStats(fighter).MaxHealth);
                    ShowPowerGauge(billboard, fighter);
                    billboard.SetStatuses(CoreFighterHud.DisplayStatuses(fighter));
                    billboard.SetElementStatuses(fighter.ElementStatuses.Instances, fighter.ElementStatuses.ReactionStatuses);
                    billboard.SetPassiveIndicators(fighter);
                }
            }
            _stage?.Entities?.Sync(display);
            // Mid-playback reserve changes refresh the views with a pre-action field snapshot.
            if (!_isPlayingEvents) _stage?.SyncFields(display);
        }

        private void PositionView(FighterState fighter, GameObject view)
        {
            var prefix = fighter.Side == TeamSide.Player ? "CharHeroPosition" : "EnemyHeroPosition";
            var anchor = GameObject.Find(prefix + (Mathf.Clamp(fighter.FormationSlot, 0, 2) + 1));
            if (anchor == null) return;
            _fighterGroundOffsets.TryGetValue(fighter.Id, out var groundOffset);
            view.transform.SetPositionAndRotation(anchor.transform.position + Vector3.up * groundOffset,
                BattleFighterView.FormationRotation(fighter.Side));
        }

        private void BindBattleHud()
        {
            _cardArt = Resources.Load<CharacterKitArtSO>("UI/CharacterKitArt");
            if (battleDocument == null) battleDocument = GetComponent<UIDocument>();
            if (battleDocument == null)
            {
                Debug.LogError("Battle card HUD needs a scene UIDocument with BattleCardHud.uxml assigned.", this);
                return;
            }

            var root = battleDocument.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            BindPresentationHud(root);
            BindEnemyHand(root);
            _handRow = root.Q<VisualElement>("deck-row");
            if (_handRow != null)
            {
                _handRow.style.position = Position.Relative;
                _handRow.RegisterCallback<GeometryChangedEvent>(_ => LayoutHandCards());
            }
            _actionRow = root.Q<VisualElement>("action-row");
            _tooltipContainer = root.Q<VisualElement>("card-tooltip-container");
            _tooltipCharacterIcon = root.Q<Image>("tooltip-character-icon");
            _tooltipTypeIcon = root.Q<Image>("tooltip-type-icon");
            _tooltipCardTitle = root.Q<Label>("tooltip-card-title");
            _tooltipStatusGrid = root.Q<VisualElement>("tooltip-status-grid");
            _tooltipCardDesc = root.Q<Label>("tooltip-card-desc");
            _tooltipKeywordsDesc = root.Q<Label>("tooltip-keywords-desc");
            _tooltipText = root.Q<Label>("card-tooltip");
            if (_tooltipContainer != null) _tooltipContainer.style.display = DisplayStyle.None;
            if (_tooltipText != null) _tooltipText.style.display = DisplayStyle.None;
            _resetButton = root.Q<Button>("reset-button");
            _actionSlots.Clear();
            _actionContents.Clear();
            _actionMarkers.Clear();
            for (var index = 0; index < 3; index++)
            {
                var slot = root.Q<VisualElement>("action-slot-" + index);
                if (slot != null) _actionSlots.Add(slot);
                var contents = root.Q<VisualElement>("action-content-" + index);
                if (contents != null) _actionContents.Add(contents);
                var marker = root.Q<Label>("action-marker-" + index);
                if (marker != null) _actionMarkers.Add(marker);
            }

            if (_resetButton != null) _resetButton.clicked += ResetDraft;
            var surrenderButton = root.Q<Button>("surrender-button");
            if (surrenderButton != null) surrenderButton.clicked += SurrenderRun;
            if (_tooltipText != null) _tooltipText.style.display = DisplayStyle.None;
            if (cardTemplate == null)
                Debug.LogError("Battle card HUD needs the BattleCard.uxml template assigned.", this);
        }

        private VisualElement AddCardButton(VisualElement parent, CardState card, FighterState owner,
            System.Action onTap, System.Action onHoldStarted, System.Action onHoldEnded,
            System.Action<int> onDrop = null, bool disableBypassed = false)
        {
            if (cardTemplate == null || parent == null) return null;
            var cardTree = cardTemplate.CloneTree();
            cardTree.name = "Card " + card.Id;
            var isHandCard = parent == _handRow;
            cardTree.AddToClassList(isHandCard ? "hand-card" : "action-slot-card");
            if (isHandCard)
            {
                cardTree.style.position = Position.Absolute;
                cardTree.style.width = CardWidth;
                cardTree.style.height = CardHeight;
                cardTree.style.top = 0;
                cardTree.style.opacity = 0f;
                cardTree.schedule.Execute(() =>
                {
                    if (cardTree.panel != null) cardTree.style.opacity = 1f;
                }).StartingIn(20);
            }
            else
            {
                cardTree.style.width = CardWidth;
                cardTree.style.height = CardHeight;
            }
            var button = cardTree.Q<Button>("card-button");
            var artwork = cardTree.Q<Image>("artwork");
            var rankFrame = cardTree.Q<Image>("card-rank-frame");
            var skillSlotLabel = cardTree.Q<Label>("card-skill-slot");
            if (button == null || artwork == null || rankFrame == null || skillSlotLabel == null) return null;

            var energy = new CardEnergyElement();
            button.Insert(0, energy);
            button.Add(new CardEnergyElement { name = "card-disable-bypass" });
            if (isHandCard)
            {
                button.Add(new CardEnergyElement { name = "card-merge-hint", Foreground = true });
            }
            UpdateCardButton(cardTree, card, owner, disableBypassed);
            button.SetEnabled(onTap != null);
            if (onTap != null)
            {
                // Card gestures own capture; Button's Clickable must not compete with the first hold.
                button.clickable = null;
                button.RegisterCallback<NavigationSubmitEvent>(evt => { if (CanPlan) onTap(); evt.StopPropagation(); });
                var holding = false;
                var dragging = false;
                var pointerStart = Vector3.zero;
                var pointerCurrent = Vector3.zero;
                var pointerId = -1;
                var originalLogicalIndex = -1;
                IVisualElementScheduledItem holdJob = null;
                button.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (!CanPlan || pointerId >= 0 || evt.button != 0) return;
                    if (isHandCard)
                    {
                        originalLogicalIndex = (_draft?.Preview ?? _snapshot.Player).Hand.FindIndex(item => item.Id == card.Id);
                        cardTree.BringToFront();
                        cardTree.style.scale = new Scale(Vector3.one * 1.18f);
                        cardTree.style.translate = new Translate(0, -20);
                    }
                    holding = false;
                    dragging = false;
                    pointerStart = evt.position;
                    pointerCurrent = evt.position;
                    pointerId = evt.pointerId;
                    button.CapturePointer(pointerId);
                    holdJob?.Pause();
                    holdJob = button.schedule.Execute(() =>
                    {
                        if (pointerId < 0 || !CanPlan || !button.HasPointerCapture(pointerId)) return;
                        holding = true;
                        onHoldStarted?.Invoke();
                        if (isHandCard) UpdateHandDrag(card.Id, new Vector2(pointerCurrent.x, pointerCurrent.y), new Vector2(pointerCurrent.x - pointerStart.x, pointerCurrent.y - pointerStart.y));
                    }).StartingIn(250);
                    evt.StopImmediatePropagation();
                }, TrickleDown.TrickleDown);
                button.RegisterCallback<PointerUpEvent>(evt =>
                {
                    if (pointerId != evt.pointerId) return;
                    holdJob?.Pause();
                    var releasedPointer = pointerId;
                    pointerId = -1;
                    if (releasedPointer >= 0 && button.HasPointerCapture(releasedPointer)) button.ReleasePointer(releasedPointer);
                    var wasDragging = dragging;
                    var wasHolding = holding;
                    var destination = -1;
                    if (dragging && isHandCard)
                    {
                        UpdateHandDrag(card.Id, new Vector2(evt.position.x, evt.position.y),
                            new Vector2(evt.position.x - pointerStart.x, evt.position.y - pointerStart.y));
                        destination = _dragDestination;
                    }
                    holding = false;
                    dragging = false;
                    var changedSlot = wasDragging && destination >= 0 && destination != originalLogicalIndex && CanPlan;
                    ClearHandDrag(changedSlot);
                    if (!changedSlot) cardTree.style.translate = new Translate(0, 0);
                    evt.StopImmediatePropagation();

                    // Dismiss tooltip upon release if it was opened
                    if (wasHolding)
                    {
                        onHoldEnded?.Invoke();
                    }

                    if (!CanPlan) return;

                    if (wasDragging && destination >= 0 && destination != originalLogicalIndex)
                    {
                        onDrop?.Invoke(destination);
                    }
                    else if (!wasDragging && !wasHolding)
                    {
                        if (isHandCard) RenderHand();
                        onTap();
                    }
                    else if (isHandCard)
                    {
                        RenderHand();
                    }
                }, TrickleDown.TrickleDown);
                button.RegisterCallback<PointerMoveEvent>(evt =>
                {
                    if (pointerId != evt.pointerId || !CanPlan) return;
                    pointerCurrent = evt.position;
                    var delta = evt.position - pointerStart;
                    if (dragging || delta.sqrMagnitude > 36f)
                    {
                        dragging = true;
                        holdJob?.Pause();
                        if (!holding) { holding = true; onHoldStarted?.Invoke(); }
                        if (isHandCard) UpdateHandDrag(card.Id, new Vector2(evt.position.x, evt.position.y), new Vector2(delta.x, delta.y));
                    }
                    evt.StopImmediatePropagation();
                }, TrickleDown.TrickleDown);
                button.RegisterCallback<PointerCancelEvent>(evt =>
                {
                    holdJob?.Pause();
                    var cancelledPointer = pointerId;
                    pointerId = -1;
                    if (cancelledPointer >= 0 && button.HasPointerCapture(cancelledPointer)) button.ReleasePointer(cancelledPointer);
                    ClearHandDrag();
                    var wasHolding = holding;
                    holding = dragging = false;
                    cardTree.style.translate = new Translate(0, 0);
                    if (wasHolding) onHoldEnded?.Invoke();
                    if (isHandCard) RenderHand();
                });
                button.RegisterCallback<PointerCaptureOutEvent>(evt =>
                {
                    if (pointerId < 0) return;
                    pointerId = -1;
                    holdJob?.Pause();
                    if (holding) onHoldEnded?.Invoke();
                    holding = dragging = false;
                    ClearHandDrag();
                    if (isHandCard) RenderHand();
                });
            }

            parent.Add(cardTree);
            return cardTree;
        }

        private void UpdateCardButton(VisualElement cardTree, CardState card, FighterState owner, bool disableBypassed = false)
        {
            var button = cardTree.Q<Button>("card-button");
            var artwork = cardTree.Q<Image>("artwork");
            var rankFrame = cardTree.Q<Image>("card-rank-frame");
            var skillSlotLabel = cardTree.Q<Label>("card-skill-slot");
            if (button == null || artwork == null || rankFrame == null || skillSlotLabel == null) return;
            var isHandCard = cardTree.ClassListContains("hand-card");
            var isActionSlotCard = cardTree.ClassListContains("action-slot-card");
            if (isHandCard)
                cardTree.EnableInClassList("card-unavailable", IsHandCardUnavailable(card, owner));
            if (isHandCard || isActionSlotCard)
                ApplyCardDisableState(cardTree, card, owner, disableBypassed);
            var icon = GetCardIcon(card, owner);
            artwork.sprite = icon;
            button.style.backgroundColor = icon == null ? SlotColor(owner) : new Color(0.09f, 0.10f, 0.12f, 1f);
            artwork.tintColor = Color.white;
            artwork.scaleMode = ScaleMode.ScaleAndCrop;

            var skillTypeImage = cardTree.Q<Image>("card-skill-type");
            var holoGlow = cardTree.Q<VisualElement>("card-holo-glow");
            var energy = cardTree.Q<CardEnergyElement>("card-energy");
            if (energy != null) { energy.Ultimate = card.Kind == CardKind.Ultimate; energy.MarkDirtyRepaint(); }

            rankFrame.image = card.Kind == CardKind.Ultimate ? rankThreeFrameTexture : RankFrameTexture(card.Rank);
            rankFrame.scaleMode = ScaleMode.StretchToFill;
            rankFrame.style.display = rankFrame.image == null ? DisplayStyle.None : DisplayStyle.Flex;

            if (card.Kind == CardKind.Ultimate)
            {
                cardTree.AddToClassList("ultimate-card");
                skillSlotLabel.text = "ULT";
                if (holoGlow != null) holoGlow.style.display = DisplayStyle.Flex;
                if (skillTypeImage != null)
                {
                    skillTypeImage.sprite = LoadSkillTypeSprite(SkillType.Ultimate);
                    skillTypeImage.style.display = skillTypeImage.sprite != null ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }
            else
            {
                cardTree.RemoveFromClassList("ultimate-card");
                if (holoGlow != null) holoGlow.style.display = DisplayStyle.None;
                var skill = owner?.Definition?.Skills?.Find(item => item != null && item.Id == card.SkillId);
                skillSlotLabel.text = skill != null && skill.Slot == 2 ? "2" : "1";
                var type = GetCardSkillType(card, owner);
                var typeSprite = LoadSkillTypeSprite(type);
                if (skillTypeImage != null)
                {
                    skillTypeImage.sprite = typeSprite;
                    skillTypeImage.style.display = typeSprite != null ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }
        }

        private static void ApplyCardDisableState(VisualElement cardTree, CardState card, FighterState owner, bool disableBypassed)
        {
            var disabledByStatus = IsCardDisabledByStatus(card, owner);
            var bypassed = disabledByStatus && disableBypassed;
            cardTree.EnableInClassList("card-disabled-by-status", disabledByStatus);
            cardTree.EnableInClassList("card-disable-bypassed", bypassed);
            var bypassOverlay = cardTree.Q<CardEnergyElement>("card-disable-bypass");
            if (bypassOverlay != null)
            {
                bypassOverlay.DisableBypass = bypassed;
                bypassOverlay.MarkDirtyRepaint();
            }
        }

        private HashSet<string> ComputeCleansedFightersForPlayerHand(BattleTeamState team)
        {
            var cleansed = new HashSet<string>(StringComparer.Ordinal);
            if (team == null) return cleansed;
            if (!_isPlayingEvents)
            {
                if (_draft == null || _snapshot == null) return cleansed;
                var actions = _draft.Actions;
                for (var i = 0; i < actions.Count; i++)
                {
                    if (actions[i].IsMove) continue;
                    var card = i < _draftCards.Count ? _draftCards[i] :
                        _snapshot.Player.Hand.Find(item => item.Id == actions[i].CardId);
                    StatusSystem.AccumulateCleansedFighters(_snapshot.Player, card, actions[i].TargetFighterId, cleansed);
                }
                return cleansed;
            }
            if (_displayState?.ActingSide == TeamSide.Player && _executionIndex >= 0)
            {
                var queuedStates = _displayState.Execution?.Actions;
                for (var i = 0; i < _executionEvents.Count; i++)
                {
                    if (!IsExecutionActionStillActive(i, queuedStates)) continue;
                    var queued = _executionEvents[i];
                    if (queued.Kind != BattleEventKind.CardPlayed || queued.Card == null) continue;
                    StatusSystem.AccumulateCleansedFighters(team, queued.Card, queued.TargetId, cleansed);
                }
            }
            return cleansed;
        }

        private bool IsExecutionActionStillActive(int actionIndex, List<QueuedBattleAction> queuedStates)
        {
            if (queuedStates != null && actionIndex >= 0 && actionIndex < queuedStates.Count)
            {
                var state = queuedStates[actionIndex].State;
                return state == PlannedActionState.Pending || state == PlannedActionState.Executing;
            }
            return actionIndex >= Math.Max(0, _executionIndex);
        }

        private void RefreshPlayerActionSlotAvailability()
        {
            if (_actionSlotCardEntries.Count == 0) return;
            var team = _isPlayingEvents ? _displayState?.Player : _snapshot?.Player;
            if (team == null) return;
            var queuedStates = _isPlayingEvents ? _displayState?.Execution?.Actions : null;
            var ordered = _actionSlotCardEntries.OrderBy(entry => entry.ActionIndex).ToList();
            var cleansedSoFar = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in ordered)
            {
                if (entry?.View == null || entry.Card == null) continue;
                if (_isPlayingEvents && !IsExecutionActionStillActive(entry.ActionIndex, queuedStates)) continue;
                var owner = team.FindFighter(entry.Card.OwnerFighterId);
                var bypassed = StatusSystem.WillCleanseUnlockCard(entry.Card, owner, cleansedSoFar);
                ApplyCardDisableState(entry.View, entry.Card, owner, bypassed);
                StatusSystem.AccumulateCleansedFighters(team, entry.Card, entry.TargetId, cleansedSoFar);
            }
        }

        private bool IsHandCardUnavailable(CardState card, FighterState owner)
        {
            if (IsCardUnavailableByRules(card, owner)) return true;
            if (_draft != null ? _draft.RemainingActions <= 0 : _snapshot == null || _snapshot.ActionBudget <= 0) return true;
            return false;
        }

        private bool IsCardUnavailableByRules(CardState card, FighterState owner)
        {
            if (card == null || owner == null || !owner.IsAlive || owner.IsReserve) return true;
            EffectDefinition effect;
            var hasEffect = card.Kind == CardKind.Skill
                ? CardRules.TryGetSkill(owner.Definition, card.SkillId, card.Rank, out effect)
                : CardRules.TryGetUltimate(owner.Definition, card.UltimateTier, out effect);
            var disabled = hasEffect && StatusSystem.IsCardUseBlocked(owner, CardRules.GetEffectCategory(card), card.Rank,
                card.Kind == CardKind.Ultimate, effect.Sequence != null && effect.Sequence.Count > 0);
            return card.Kind == CardKind.Ultimate && owner.PowerGauge < PowerGaugeRules.GetUltimateCost(owner) && !disabled &&
                !(_trainingMode && owner.Side == TeamSide.Player);
        }

        private static CharacterKitArtSO _cardArt;
        private static CharacterKitArtSO CardArt => _cardArt != null ? _cardArt : _cardArt = Resources.Load<CharacterKitArtSO>("UI/CharacterKitArt");

        private static SkillType GetCardSkillType(CardState card, FighterState owner)
        {
            if (card == null || owner == null) return SkillType.Attack;
            if (card.Kind == CardKind.Ultimate) return SkillType.Ultimate;
            return CardRules.GetEffectCategory(card) switch
            {
                CardCategory.Buff => SkillType.Buff,
                CardCategory.Debuff => SkillType.Debuff,
                CardCategory.AttackDebuff => SkillType.DebuffAtk,
                CardCategory.Recovery => SkillType.Heal,
                CardCategory.Stance => SkillType.Stance,
                _ => SkillType.Attack
            };
        }

        private static Sprite LoadSkillTypeSprite(SkillType type)
        {
            return CardArt?.Type(type);
        }

        private Texture2D RankFrameTexture(int rank) => Mathf.Clamp(rank, 1, 3) switch
        {
            1 => rankOneFrameTexture,
            2 => rankTwoFrameTexture,
            _ => rankThreeFrameTexture
        };

        private void QueueMoveTo(string cardId, int destination)
        {
            if (!CanPlan) return;
            if (_draft == null) _draft = new PlanDraft(_snapshot);
            if (!_draft.QueueMove(cardId, destination, out var error))
            {
                Debug.LogWarning(error, this);
                return;
            }
            _tooltipCardId = null;
            _draftCards.Add(null);
            StartCoroutine(AnimateDraft(_draft.LastEvents.Select(e => e.Clone()).ToList()));
        }

        private static Sprite GetCardIcon(CardState card, FighterState owner)
        {
            if (card == null || owner == null) return null;
            var lookup = ResolveCardLookup(card, owner, LoadCharacter(owner.Definition?.Id));
            var character = lookup.Character;
            if (character == null) return null;
            if (card.Kind == CardKind.Ultimate)
                return lookup.UltimateAsset != null && lookup.UltimateAsset.icon != null ? lookup.UltimateAsset.icon : character.FighterIcon;
            return lookup.SkillAsset != null && lookup.SkillAsset.cardIcon != null ? lookup.SkillAsset.cardIcon : character.FighterIcon;
        }

        private static string GetTooltip(CardState card, FighterState owner)
        {
            if (card == null || owner == null) return string.Empty;
            var lookup = ResolveCardLookup(card, owner, LoadCharacter(owner.Definition?.Id));
            var title = GetCardTitle(card, owner, lookup.Character);
            return string.IsNullOrEmpty(lookup.Description) ? title : title + "  窶｢  " + lookup.Description;
        }

        public struct StatusBadgeData
        {
            public string Name;
            public Sprite Icon;
            public bool IsBuff;
        }

        public sealed class InspectorCardTooltipData
        {
            public string Title;
            public string Description;
            public string Keywords;
            public Sprite CharacterIcon;
            public Sprite CardTypeIcon;
            public List<StatusBadgeData> Statuses;
        }

        public static InspectorCardTooltipData BuildInspectorCardTooltip(FighterState owner, int slot, int rank)
        {
            if (owner?.Definition == null) return null;
            var card = new CardState
            {
                OwnerFighterId = owner.Id,
                Kind = slot == 0 ? CardKind.Ultimate : CardKind.Skill,
                Rank = rank,
                UltimateTier = rank,
                SkillId = slot == 0 ? null : owner.Definition.Skills?.FirstOrDefault(skill => skill?.Slot == slot)?.Id
            };
            var character = LoadCharacter(owner.Definition.Id);
            var lookup = ResolveCardLookup(card, owner, character);
            var (description, keywords, statuses) = ExtractCardDetails(card, owner, character);
            return new InspectorCardTooltipData
            {
                Title = GetCardTitle(card, owner, character),
                Description = description,
                Keywords = keywords,
                Statuses = statuses,
                CharacterIcon = ResolveCharacterIcon(owner, character),
                CardTypeIcon = CardArt?.SkillIcon(card, owner)
            };
        }

        private struct CardLookup
        {
            public CharacterObject Character;
            public SkillCardSO SkillAsset;
            public UltimateCardSO UltimateAsset;
            public CardRankData AssetRank;
            public UltimateLevelData AssetTier;
            public SkillDefinition Skill;
            public SkillRankDefinition SkillRank;
            public UltimateTierDefinition UltimateTier;
            public EffectDefinition Effect;
            public string Description;
        }

        private static CardLookup ResolveCardLookup(CardState card, FighterState owner, CharacterObject character)
        {
            var result = new CardLookup { Character = character };
            if (card == null || owner?.Definition == null) return result;

            if (card.Kind == CardKind.Ultimate)
            {
                result.UltimateAsset = character?.Ultimate;
                result.AssetTier = result.UltimateAsset?.levels?.Find(item => item != null && item.level == card.UltimateTier);
                result.UltimateTier = owner.Definition.UltimateTiers?.Find(item => item != null && item.Tier == card.UltimateTier);
                result.Effect = result.UltimateTier?.Effect ?? result.AssetTier?.runtimeEffect;
                result.Description = result.UltimateTier?.Description;
                if (string.IsNullOrEmpty(result.Description))
                    result.Description = result.AssetTier?.description;
                return result;
            }

            result.Skill = owner.Definition.Skills?.Find(item => item != null && item.Id == card.SkillId);
            if (result.Skill != null)
                result.SkillAsset = result.Skill.Slot == 2 ? character?.Skill2 : character?.Skill1;
            result.AssetRank = result.SkillAsset?.GetRankData(card.Rank);
            result.SkillRank = result.Skill?.Ranks?.Find(item => item != null && item.Rank == card.Rank);
            result.Effect = result.SkillRank?.Effect ?? result.AssetRank?.runtimeEffect;
            result.Description = result.SkillRank?.Description;
            if (string.IsNullOrEmpty(result.Description))
                result.Description = result.AssetRank?.description;
            return result;
        }

        private static readonly Dictionary<string, Sprite> _characterIconCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, CharacterObject> _characterObjectByDefinitionId;
        private static readonly Dictionary<string, Sprite> _statusSpriteCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        private void PopulateTooltipView(CardState card, FighterState owner)
        {
            if (card == null || owner == null) return;
            var character = LoadCharacter(owner.Definition?.Id);
            var charIcon = ResolveCharacterIcon(owner, character);
            if (_tooltipCharacterIcon != null)
            {
                _tooltipCharacterIcon.sprite = charIcon;
                _tooltipCharacterIcon.scaleMode = ScaleMode.ScaleAndCrop;
            }

            if (_tooltipTypeIcon != null)
            {
                _tooltipTypeIcon.sprite = CardArt?.SkillIcon(card, owner);
                _tooltipTypeIcon.scaleMode = ScaleMode.ScaleToFit;
                _tooltipTypeIcon.style.display = _tooltipTypeIcon.sprite != null ? DisplayStyle.Flex : DisplayStyle.None;
            }

            var title = GetCardTitle(card, owner, character);
            if (_tooltipCardTitle != null) _tooltipCardTitle.text = title;

            var (desc, keywords, statuses) = ExtractCardDetails(card, owner, character);
            if (_tooltipCardDesc != null) _tooltipCardDesc.text = desc;
            if (_tooltipKeywordsDesc != null)
            {
                _tooltipKeywordsDesc.text = keywords;
                _tooltipKeywordsDesc.style.display = string.IsNullOrEmpty(keywords) ? DisplayStyle.None : DisplayStyle.Flex;
            }

            if (_tooltipStatusGrid != null)
            {
                _tooltipStatusGrid.Clear();
                foreach (var status in statuses)
                {
                    var badge = CreateStatusBadge(status);
                    _tooltipStatusGrid.Add(badge);
                }
            }
        }

        private static VisualElement CreateStatusBadge(StatusBadgeData status)
        {
            var badge = new VisualElement();
            badge.AddToClassList("tooltip-status-badge");
            badge.AddToClassList(status.IsBuff ? "buff" : "debuff");
            badge.pickingMode = PickingMode.Ignore;

            if (status.Icon != null)
            {
                var icon = new Image();
                icon.sprite = status.Icon;
                icon.AddToClassList("tooltip-status-icon");
                icon.scaleMode = ScaleMode.ScaleToFit;
                icon.pickingMode = PickingMode.Ignore;
                badge.Add(icon);
            }
            else if (!string.IsNullOrEmpty(status.Name))
            {
                var label = new Label(status.Name);
                label.AddToClassList("tooltip-status-label");
                label.pickingMode = PickingMode.Ignore;
                badge.Add(label);
            }

            return badge;
        }

        private static string GetCardTitle(CardState card, FighterState owner, CharacterObject character)
        {
            if (card == null || owner == null) return "\"Skill\"";
            var lookup = ResolveCardLookup(card, owner, character);

            if (card.Kind == CardKind.Ultimate)
            {
                var ultName = lookup.UltimateAsset?.ultimateName ?? lookup.UltimateTier?.SourceLabel;
                if (string.IsNullOrWhiteSpace(ultName))
                    ultName = (owner.Definition?.DisplayName ?? character?.FighterName ?? "Fighter") + " Ultimate";
                return $"\"{ultName}\"";
            }

            var sName = lookup.SkillAsset?.cardName;
            if (string.IsNullOrWhiteSpace(sName))
            {
                sName = $"{owner.Definition?.DisplayName ?? character?.FighterName ?? "Fighter"} Skill {(lookup.Skill?.Slot == 2 ? 2 : 1)}";
            }
            return $"\"{sName}\"";
        }

        private static (string desc, string keywords, List<StatusBadgeData> statuses) ExtractCardDetails(CardState card, FighterState owner, CharacterObject character)
        {
            var result = CombatDetailFormatter.ExtractCardDetails(card, owner, character, ResolveStatusSprite);
            var statuses = new List<StatusBadgeData>();
            foreach (var s in result.statuses)
            {
                statuses.Add(new StatusBadgeData { Name = s.Name, Icon = s.Icon, IsBuff = s.IsBuff });
            }
            return (result.desc, result.keywords, statuses);
        }

        private static Sprite ResolveCharacterIcon(FighterState owner, CharacterObject character)
        {
            if (character != null)
            {
                if (character.FighterIcon != null) return character.FighterIcon;
                if (character.FighterPic != null) return character.FighterPic;
            }

            if (owner?.Definition == null) return null;
            var defId = owner.Definition.Id ?? "";
            if (_characterIconCache.TryGetValue(defId, out var cached) && cached != null)
                return cached;

            var iconName = defId.ToLowerInvariant() switch
            {
                "fighter.kyo94" => "Icon_1_Kyo94",
                "fighter.benimaru94" => "Icon_2_Benimaru94",
                "fighter.goro94" => "Icon_3_Goro94",
                "fighter.shingo97" => "Icon_4_Shingo97",
                "fighter.mai94" => "Icon_17_Mai94",
                "fighter.mai95" => "Icon_5_Mai95",
                "fighter.king94" => "Icon_18_King94",
                "fighter.athena94" => "Icon_16_Athena94",
                "fighter.joe94" => "Icon_9_Joe94",
                "fighter.terry96" => "Icon_11_Terry96",
                "fighter.ryo94" => "Icon_12_Ryo94",
                "fighter.yuri94" => "Icon_13_Yuri94",
                "fighter.robert94" => "Icon_14_Robert94",
                "fighter.chang94" => "Icon_19_Chang94",
                "fighter.choi94" => "Icon_19_Choi94",
                "fighter.brian94" => "Icon_20_Brian94",
                "fighter.lucky94" => "Icon_21_Lucky94",
                "fighter.heavyd94" => "Icon_22_HeavyD!94",
                "fighter.ralf94" => "Icon_23_Ralf94",
                "fighter.clark94" => "Icon_24_Clark94",
                "fighter.leona96" => "Icon_25_Leona96",
                "fighter.iori95" => "Icon_26_Iori95",
                "fighter.chin94" => "Icon_Chin94",
                _ => null
            };

            Sprite sprite = null;
            if (iconName != null)
            {
                sprite = LoadSpriteByName(iconName, "Character/Icon");
            }

            if (sprite == null)
            {
                sprite = Resources.Load<Sprite>("UI/CharPic_Default") ?? LoadSpriteByName("CharPic_Default");
            }

            if (sprite != null)
            {
                _characterIconCache[defId] = sprite;
            }
            return sprite;
        }

        private static Sprite ResolveStatusSprite(string recipeOrStatusId, StatusPolarity polarity)
        {
            if (string.IsNullOrEmpty(recipeOrStatusId))
                return StatusVisualData.GetSprite(null, polarity);

            var cacheKey = polarity + "|" + recipeOrStatusId;
            var authoredSprite = StatusVisualData.GetSprite(recipeOrStatusId, polarity);
            if (authoredSprite != null)
            {
                _statusSpriteCache[cacheKey] = authoredSprite;
                return authoredSprite;
            }
            if (_statusSpriteCache.TryGetValue(cacheKey, out var cached) && cached != null)
                return cached;

            var sprite = authoredSprite;
            if (sprite == null)
            {
                var isElemental = recipeOrStatusId.StartsWith("status.element.", StringComparison.OrdinalIgnoreCase);
                if (isElemental)
                {
                    sprite = StatusVisualData.GetSprite("stat_down", StatusPolarity.Debuff);
                    if (sprite == null) sprite = LoadSpriteByName("icon_buff_eternal_all_stat_dec_per");
                }
                if (sprite == null)
                {
                    var fallbackKey = StatusLibrary.GetIconKey(recipeOrStatusId, isElemental ? StatusPolarity.Debuff : polarity);
                    sprite = LoadSpriteByName(fallbackKey);
                }
            }

            if (sprite != null)
                _statusSpriteCache[cacheKey] = sprite;

            return sprite;
        }

        private static Sprite LoadSpriteByName(string fileName, string subfolder = "UI")
        {
            if (string.IsNullOrEmpty(fileName)) return null;

            string[] subfolders = subfolder == "UI"
                ? new[] { "UI/Stats_Icon", "UI/StatusIcon", "UI/Card_Icon", "UI" }
                : new[] { subfolder, "UI/Stats_Icon", "UI/StatusIcon", "UI/Card_Icon", "UI" };

#if UNITY_EDITOR
            foreach (var sub in subfolders)
            {
                var edPath = "Assets/Project/Art/" + sub + "/" + fileName + ".png";
                var edSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(edPath);
                if (edSprite != null) return edSprite;
            }
#endif
            foreach (var sub in subfolders)
            {
                var res = Resources.Load<Sprite>(sub + "/" + fileName);
                if (res != null) return res;
            }

            foreach (var sub in subfolders)
            {
                var pathParts = ("Project/Art/" + sub + "/" + fileName + ".png").Split('/');
                var filePath = System.IO.Path.Combine(Application.dataPath, System.IO.Path.Combine(pathParts));
                if (System.IO.File.Exists(filePath))
                {
                    try
                    {
                        var bytes = System.IO.File.ReadAllBytes(filePath);
                        var tex = new Texture2D(128, 128, TextureFormat.RGBA32, false);
                        if (tex.LoadImage(bytes))
                        {
                            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                        }
                    }
                    catch { }
                }
            }
            return null;
        }

        private static Color SlotColor(FighterState owner)
        {
            if (owner == null) return new Color(0.25f, 0.25f, 0.28f, 1f);
            switch (Mathf.Clamp(owner.FormationSlot, 0, 2))
            {
                case 0: return new Color(0.18f, 0.48f, 0.84f, 1f);
                case 1: return new Color(0.78f, 0.34f, 0.18f, 1f);
                default: return new Color(0.24f, 0.64f, 0.30f, 1f);
            }
        }

        private static CharacterObject LoadCharacter(string definitionId)
        {
            if (string.IsNullOrWhiteSpace(definitionId)) return null;
            if (_characterObjectByDefinitionId == null)
            {
                _characterObjectByDefinitionId = new Dictionary<string, CharacterObject>(StringComparer.Ordinal);
                foreach (var character in CharacterObjectRegistrySO.LoadAll())
                {
                    if (character == null || string.IsNullOrWhiteSpace(character.DefinitionId)) continue;
                    if (!_characterObjectByDefinitionId.ContainsKey(character.DefinitionId))
                        _characterObjectByDefinitionId.Add(character.DefinitionId, character);
                }
            }

            return _characterObjectByDefinitionId.TryGetValue(definitionId, out var result) ? result : null;
        }

        private static string ShortId(string id) => (id ?? string.Empty).Replace("fighter.", string.Empty);

        private void SetControls(bool enabled)
        {
            if (_resetButton != null)
            {
                _resetButton.style.display = enabled ? DisplayStyle.Flex : DisplayStyle.None;
                _resetButton.SetEnabled(enabled && _draft != null && _draft.Actions.Count > 0);
            }
            if (_handRow != null)
            {
                _handRow.SetEnabled(enabled);
                _handRow.EnableInClassList("input-disabled", !enabled);
            }
            if (_commitButton != null) _commitButton.SetEnabled(enabled);
        }
    }
}
