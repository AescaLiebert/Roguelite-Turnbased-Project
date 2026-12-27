using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation.Content;
using FightingAllstar.Services.Multiplayer;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>
    /// Friendly Match room lobby and live squad editor.
    /// </summary>
    public static class OnlineFriendlyRoomView
    {
        private const string OverlayName = "online-friendly-overlay";
        private static readonly string[] TimerLabels = { "Unlimited", "60 Seconds", "30 Seconds" };
        private static readonly int[] TimerValues = { MultiplayerConstants.TurnTimerUnlimited, 60, 30 };

        public static bool IsOpen(VisualElement root) => root?.Q(OverlayName) != null;

        public static void Show(VisualElement root, Action onBack = null, string reconnectRoomCode = null)
        {
            if (root == null) return;
            var existing = root.Q(OverlayName);
            if (existing != null)
            {
                existing.BringToFront();
                return;
            }

            var overlay = new VisualElement { name = OverlayName };
            overlay.AddToClassList("friendly-overlay");

            var style = Resources.Load<StyleSheet>("UI/FriendlyMatchStyles");
            if (style != null && !overlay.styleSheets.Contains(style)) overlay.styleSheets.Add(style);
            ArtifactItemView.AttachStyle(overlay);

            root.Add(overlay);
            overlay.userData = new Binding(overlay, onBack, reconnectRoomCode);
            ScreenMotion.Enter(overlay);
        }

        public static void Close(VisualElement root)
        {
            var overlay = root?.Q(OverlayName);
            if (overlay?.userData is Binding binding) binding.Close();
        }

        private sealed class SandboxSlot
        {
            public CharacterObject Character;
            public bool Occupied => Character != null;
            public int Level = 50;
            public int ConstellationTier;
            public List<ArtifactInstance> Artifacts = new List<ArtifactInstance>();

            public void Clear()
            {
                Character = null;
                Level = 50;
                ConstellationTier = 0;
                Artifacts.Clear();
            }
        }

        private sealed class Binding
        {
            private readonly VisualElement _overlay;
            private readonly Action _onBack;
            private readonly List<CharacterObject> _roster;
            private readonly Dictionary<string, CharacterObject> _rosterById;
            private readonly SandboxSlot[] _mySlots = new SandboxSlot[FriendlyMatchSetup.TeamSize];

            private readonly VisualElement _contentRoot;
            private FriendlyMatchDeck _deck;
            private readonly Label _statusLabel;

            // Live room structural containers (updated in place so opponent pushes never reset inspector inputs)
            private bool _liveRoomMounted;
            private Label _roomCodeLabel;
            private VisualElement _matchSettingsHost;
            private VisualElement _mySquadHost;
            private VisualElement _oppSquadHost;
            private Button _syncBtn;
            private Button _readyBtn;
            private VisualElement _inspector;

            private FriendlyRoomView _room;
            private IDisposable _roomListener;
            private int _selectedSlot;
            private bool _artifactTab;
            private bool _pickingFighter;
            private int _rosterPhase;
            private int _rosterSubPhase;
            private int _rosterSort;
            private ArtifactSlot? _selectedArtifactSlot;
            private ArtifactSet _artifactSet = ArtifactSet.Striker;
            private ArtifactRarity _artifactRarity = ArtifactRarity.SSR;
            private StatId _artifactMainStat = StatId.MaxHealth;
            private int _artifactLevel = ArtifactRules.MaxLevel;
            private int _createStageIndex;
            private int _createTimerIndex = 1; // Default: 60 Seconds
            private bool _busy;
            private bool _pendingTeamSync;
            private bool _launching;
            private bool _closed;

            public Binding(VisualElement overlay, Action onBack, string reconnectRoomCode)
            {
                _overlay = overlay;
                _onBack = onBack;
                _roster = CharacterObjectRegistrySO.LoadAll()
                    .Where(c => c != null && c.RuntimeReady)
                    .OrderBy(c => c.FighterName, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                _rosterById = _roster.GroupBy(c => c.DefinitionId, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

                for (var i = 0; i < _mySlots.Length; i++) _mySlots[i] = new SandboxSlot();
                SeedFromOfflineFriendlySetup();

                var screen = new VisualElement();
                screen.AddToClassList("friendly-screen");
                screen.AddToClassList("friendly-online");
                FriendlyMatchDeck.StyleScreen(screen);
                overlay.Add(screen);

                var header = new VisualElement();
                header.AddToClassList("friendly-header");
                screen.Add(header);

                var backBtn = new Button(Close) { text = "‹  Game Modes", name = "online-friendly-back" };
                backBtn.AddToClassList("friendly-back");
                header.Add(backBtn);

                var copy = new VisualElement();
                copy.AddToClassList("friendly-header-copy");
                var titleRow = new VisualElement();
                titleRow.AddToClassList("friendly-title-row");
                var title = new Label("Friendly Match");
                title.AddToClassList("friendly-title");
                var tag = new Label("Online Live Room");
                tag.AddToClassList("friendly-lab-tag");
                titleRow.Add(title);
                titleRow.Add(tag);
                copy.Add(titleRow);
                var accent = new VisualElement();
                accent.AddToClassList("friendly-title-accent");
                copy.Add(accent);
                header.Add(copy);

                var accountBtn = new Button(() => FirebaseAccountSignInView.Show(_overlay.parent))
                {
                    text = "Account & Resources",
                    name = "online-friendly-account-btn"
                };
                accountBtn.AddToClassList("friendly-secondary");
                header.Add(accountBtn);

                _contentRoot = new VisualElement();
                _contentRoot.style.flexGrow = 1;
                _contentRoot.style.minHeight = 0;
                screen.Add(_contentRoot);

                _statusLabel = new Label();
                _statusLabel.AddToClassList("friendly-status");
                _statusLabel.style.paddingLeft = 24;
                _statusLabel.style.paddingRight = 24;
                _statusLabel.style.paddingBottom = 10;
                screen.Add(_statusLabel);

                overlay.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode != KeyCode.Escape) return;
                    if (_pickingFighter)
                    {
                        _pickingFighter = false;
                        RefreshInspector();
                        evt.StopPropagation();
                        return;
                    }
                    Close();
                    evt.StopPropagation();
                });

                if (!string.IsNullOrWhiteSpace(reconnectRoomCode))
                    _ = ReconnectRoomAsync(reconnectRoomCode);
                else
                    RebuildView();

                backBtn.Focus();
            }

            public void Close()
            {
                if (_closed) return;
                _closed = true;
                if (_room != null && _room.Status == MultiplayerConstants.RoomStatusOpen)
                    _ = MultiplayerClientHub.Api.LeaveFriendlyRoomAsync(_room.RoomCode);
                StopRoomListener();
                ScreenMotion.Remove(_overlay, () => _onBack?.Invoke());
            }

            private void SeedFromOfflineFriendlySetup()
            {
                var offline = FriendlyMatchSetup.Current;
                offline.EnsureInitialized(_roster);
                for (var i = 0; i < _mySlots.Length && i < offline.Allies.Count; i++)
                {
                    var src = offline.Allies[i];
                    _mySlots[i].Character = src.Character;
                    _mySlots[i].Level = Mathf.Clamp(src.Level, 1, CharacterProgression.MaxLevel);
                    _mySlots[i].ConstellationTier = Mathf.Clamp(src.Tier, 0, CharacterProgression.MaxConstellationTier);
                    _mySlots[i].Artifacts = src.Artifacts.Select(a => a.Clone()).ToList();
                }
                if (_mySlots.All(s => s.Character == null) && _roster.Count > 0)
                    _mySlots[0].Character = _roster[0];
            }

            private async Task ReconnectRoomAsync(string roomCode)
            {
                _statusLabel.text = "Reconnecting to room " + roomCode + "...";
                var result = await MultiplayerClientHub.Api.GetFriendlyRoomAsync(roomCode);
                if (_closed) return;
                if (result != null && result.Succeeded && result.Room != null &&
                    result.Room.Status != MultiplayerConstants.RoomStatusClosed)
                {
                    EnterLiveRoom(result.Room);
                }
                else
                {
                    _statusLabel.text = result?.Error?.Message ?? "Previous room closed. Create or join a new room.";
                    RebuildView();
                }
            }

            private void RebuildView()
            {
                _contentRoot.Clear();
                _liveRoomMounted = false;
                _roomCodeLabel = null;
                _matchSettingsHost = null;
                _mySquadHost = null;
                _oppSquadHost = null;
                _syncBtn = null;
                _readyBtn = null;
                _inspector = null;
                _deck = null;

                if (_room == null) BuildEntryLobby();
                else MountLiveRoomUi();
            }

            private void BuildEntryLobby()
            {
                var scroll = new ScrollView(ScrollViewMode.Vertical);
                scroll.AddToClassList("friendly-scroll");
                scroll.AddToClassList("friendly-entry");
                scroll.contentContainer.AddToClassList("friendly-entry-cards");
                scroll.style.paddingLeft = 24;
                scroll.style.paddingRight = 24;
                scroll.style.paddingTop = 20;
                _contentRoot.Add(scroll);

                // Create Room Card
                var createCard = new VisualElement();
                createCard.AddToClassList("friendly-team-card");
                var createTitle = new Label("Create a Friendly Room");
                createTitle.AddToClassList("friendly-team-title");
                createCard.Add(createTitle);

                var stageDropdown = new DropdownField("Arena Stage", FriendlyMatchSetup.StageLabels.ToList(), _createStageIndex);
                stageDropdown.RegisterValueChangedCallback(_ => _createStageIndex = Mathf.Max(0, stageDropdown.index));
                createCard.Add(stageDropdown);

                var timerLabel = new Label("Match Timer");
                timerLabel.AddToClassList("friendly-section-label");
                createCard.Add(timerLabel);

                var timerChipsRow = new VisualElement();
                timerChipsRow.AddToClassList("friendly-chip-row");
                var createTimerButtons = new List<Button>();
                for (var i = 0; i < TimerLabels.Length; i++)
                {
                    var idx = i;
                    var chip = new Button(() =>
                    {
                        _createTimerIndex = idx;
                        for (var j = 0; j < createTimerButtons.Count; j++)
                            createTimerButtons[j].EnableInClassList("friendly-selected", j == _createTimerIndex);
                    }) { text = TimerLabels[i], name = "friendly-create-timer-" + TimerValues[i] };
                    chip.AddToClassList("friendly-chip");
                    chip.EnableInClassList("friendly-selected", idx == _createTimerIndex);
                    createTimerButtons.Add(chip);
                    timerChipsRow.Add(chip);
                }
                createCard.Add(timerChipsRow);

                var createBtn = new Button(() => _ = CreateRoomAsync()) { text = "Create Live Room  ›", name = "friendly-create-room" };
                createBtn.AddToClassList("friendly-launch");
                createBtn.SetEnabled(!_busy);
                createCard.Add(createBtn);
                scroll.Add(createCard);

                // Join Room Card
                var joinCard = new VisualElement();
                joinCard.AddToClassList("friendly-team-card");
                var joinTitle = new Label("Join by Room Code");
                joinTitle.AddToClassList("friendly-team-title");
                joinCard.Add(joinTitle);

                var codeField = new TextField("6-Character Room Code") { maxLength = MultiplayerConstants.RoomCodeLength };
                joinCard.Add(codeField);

                var joinBtn = new Button(() => _ = JoinRoomAsync(codeField.value)) { text = "Join Live Room  ›", name = "friendly-join-room" };
                joinBtn.AddToClassList("friendly-action-btn");
                joinBtn.AddToClassList("friendly-primary");
                joinBtn.SetEnabled(!_busy);
                joinCard.Add(joinBtn);
                scroll.Add(joinCard);

                if (!MultiplayerClientHub.Auth.IsFirebaseSdkEnabled)
                    BuildLocalDevPanel(scroll);
            }

            private void MountLiveRoomUi()
            {
                _liveRoomMounted = true;
                // Room Code & Stage Bar
                var roomBar = new VisualElement();
                roomBar.AddToClassList("friendly-team-card");
                roomBar.AddToClassList("friendly-room-bar");
                roomBar.style.marginLeft = 24;
                roomBar.style.marginRight = 24;
                roomBar.style.marginTop = 12;
                roomBar.style.marginBottom = 0;
                roomBar.style.flexDirection = FlexDirection.Row;
                roomBar.style.alignItems = Align.Center;
                roomBar.style.justifyContent = Justify.SpaceBetween;
                roomBar.style.flexWrap = Wrap.Wrap;
                _contentRoot.Add(roomBar);

                _roomCodeLabel = new Label();
                _roomCodeLabel.AddToClassList("friendly-team-cc");
                roomBar.Add(_roomCodeLabel);

                var roomActions = new VisualElement();
                roomActions.style.flexDirection = FlexDirection.Row;
                roomActions.style.alignItems = Align.Center;
                roomBar.Add(roomActions);

                var copyBtn = new Button(() =>
                {
                    GUIUtility.systemCopyBuffer = _room.RoomCode;
                    _statusLabel.text = "Copied room code " + _room.RoomCode + " to clipboard.";
                }) { text = "Copy Code" };
                copyBtn.AddToClassList("friendly-action-btn");
                roomActions.Add(copyBtn);

                var leaveBtn = new Button(() => _ = LeaveRoomToLobbyAsync()) { text = "Leave Room" };
                leaveBtn.AddToClassList("friendly-action-btn");
                leaveBtn.AddToClassList("friendly-danger");
                roomActions.Add(leaveBtn);

                // Share the two cassette trays, inspector and bottom deck with offline matches.
                var template = Resources.Load<VisualTreeAsset>("UI/FriendlyMatch").CloneTree();
                var body = template.Q(className: "friendly-body");
                var launchBar = template.Q(className: "friendly-launch-bar");
                _contentRoot.Add(body);
                _contentRoot.Add(launchBar);
                _mySquadHost = body.Q("friendly-allies");
                _oppSquadHost = body.Q("friendly-enemies");
                _matchSettingsHost = launchBar.Q("friendly-rules-row");
                _inspector = body.Q("friendly-slot-inspector");
                launchBar.Q("friendly-launch").RemoveFromHierarchy();
                launchBar.Q("friendly-status").RemoveFromHierarchy();
                var actionRow = launchBar.Q("friendly-arena-host");
                _deck = new FriendlyMatchDeck(_contentRoot);

                _syncBtn = new Button(() => _ = PushTeamAsync(ready: false)) { text = "Sync Team Live", name = "online-friendly-sync" };
                _syncBtn.AddToClassList("friendly-action-btn");
                actionRow.Add(_syncBtn);

                _readyBtn = new Button(() =>
                {
                    var currentMember = GetMyMember();
                    var currentlyReady = currentMember != null && currentMember.IsReady;
                    _ = PushTeamAsync(ready: !currentlyReady);
                })
                {
                    name = "friendly-ready-toggle"
                };
                _readyBtn.AddToClassList("friendly-launch");
                launchBar.Add(_readyBtn);

                RefreshLiveRoomChrome();
                RefreshInspector();
            }

            private FriendlyRoomMemberView GetMyMember()
            {
                if (_room == null) return null;
                var myUid = MultiplayerClientHub.Auth.SubjectId;
                return string.Equals(_room.HostSubjectId, myUid, StringComparison.Ordinal) ? _room.Host : _room.Guest;
            }

            private FriendlyRoomMemberView GetOpponentMember()
            {
                if (_room == null) return null;
                var myUid = MultiplayerClientHub.Auth.SubjectId;
                return string.Equals(_room.HostSubjectId, myUid, StringComparison.Ordinal) ? _room.Guest : _room.Host;
            }

            private void RefreshLiveRoomChrome()
            {
                if (!_liveRoomMounted || _room == null) return;

                var myMember = GetMyMember();
                var oppMember = GetOpponentMember();
                var stageLabel = StageLabelForScene(_room.StageScene);
                var timerLabel = TimerLabelForSeconds(_room.TurnDurationSeconds);

                if (_roomCodeLabel != null)
                    _roomCodeLabel.text = $"ROOM CODE: {_room.RoomCode}  ·  {stageLabel}  ·  Timer: {timerLabel}";

                // A room notification can arrive while the pointer is captured.
                if (_mySquadHost.Q(className: "friendly-pressed") == null)
                    DrawMySquad(myMember);
                DrawOpponentSquad(oppMember);

                if (_matchSettingsHost != null)
                {
                    _matchSettingsHost.Clear();
                    _matchSettingsHost.Add(BuildMatchSettingsCard());
                }

                var isOpen = _room.Status == MultiplayerConstants.RoomStatusOpen;
                var hasActiveFighter = _mySlots.Take(FriendlyMatchSetup.ReservePosition).Any(s => s.Occupied);

                if (_syncBtn != null)
                    _syncBtn.SetEnabled(!_busy && isOpen && hasActiveFighter);

                if (_readyBtn != null)
                {
                    var isReady = myMember != null && myMember.IsReady;
                    _readyBtn.text = isReady ? "Cancel Ready" : "Lock In & Ready  ›";
                    _readyBtn.SetEnabled(!_busy && isOpen && hasActiveFighter);
                }
            }

            private VisualElement BuildMatchSettingsCard()
            {
                var card = new VisualElement { name = "online-friendly-match-settings" };
                card.AddToClassList("friendly-online-rule-fields");

                var myUid = MultiplayerClientHub.Auth.SubjectId;
                var isHost = string.Equals(_room.HostSubjectId, myUid, StringComparison.Ordinal);
                var canEdit = isHost && !_busy && _room.Status == MultiplayerConstants.RoomStatusOpen;

                var stageDropdown = new DropdownField("Arena Stage", FriendlyMatchSetup.StageLabels.ToList(), StageIndexForScene(_room.StageScene))
                {
                    name = "online-friendly-stage",
                    tooltip = isHost ? "Arena" : "The host controls the arena."
                };
                stageDropdown.SetEnabled(canEdit);
                stageDropdown.RegisterValueChangedCallback(evt =>
                {
                    if (!canEdit) return;
                    var idx = Mathf.Clamp(stageDropdown.index, 0, FriendlyMatchSetup.StageScenes.Length - 1);
                    var scene = FriendlyMatchSetup.StageScenes[idx];
                    if (_room != null && !string.Equals(_room.StageScene, scene, StringComparison.Ordinal))
                        _ = UpdateRoomSettingsAsync(scene, _room.TurnDurationSeconds);
                });
                card.Add(stageDropdown);

                var timerDropdown = new DropdownField("Match Timer", TimerLabels.ToList(),
                    TimerIndexForSeconds(_room.TurnDurationSeconds))
                {
                    name = "online-friendly-timer",
                    tooltip = isHost ? "Match Timer" : "The host controls the match timer."
                };
                timerDropdown.SetEnabled(canEdit);
                timerDropdown.RegisterValueChangedCallback(evt =>
                {
                    if (!canEdit || _room == null || timerDropdown.index < 0) return;
                    var seconds = TimerValues[timerDropdown.index];
                    if (_room.TurnDurationSeconds != seconds)
                        _ = UpdateRoomSettingsAsync(_room.StageScene, seconds);
                });
                card.Add(timerDropdown);

                return card;
            }

            private void DrawMySquad(FriendlyRoomMemberView member)
            {
                var cc = ComputeLocalTeamCombatClass();
                var row = FriendlyMatchDeck.Formation(_mySquadHost, true,
                    member?.IsReady == true ? "Your Squad · Ready" : "Your Squad", $"CC {cc:N0}");
                for (var i = 0; i < _mySlots.Length; i++)
                {
                    var index = i;
                    var slot = _mySlots[index];
                    var tile = new Button(() => SelectSlot(index))
                    {
                        name = "online-friendly-slot-" + index,
                        userData = (true, index)
                    };
                    FriendlyMatchDeck.AddSlot(row, tile, index, slot.Character, slot.Level, slot.ConstellationTier,
                        _selectedSlot == index);
                    if (!slot.Occupied) continue;
                    FriendlyMatchDeck.BindDrag(tile, () => SelectSlot(index),
                        (own, target) => own && CanMove(index, target),
                        (own, target) =>
                        {
                            if (!own || !CanMove(index, target)) return;
                            (_mySlots[index], _mySlots[target]) = (_mySlots[target], _mySlots[index]);
                            SelectSlot(target);
                            QueueTeamLiveSync();
                        });
                }
            }

            private bool CanMove(int source, int target)
            {
                if (_closed || _launching || _room?.Status != MultiplayerConstants.RoomStatusOpen) return false;
                // The server requires at least one active fighter to sync the team.
                return target != FriendlyMatchSetup.ReservePosition || _mySlots[target].Occupied ||
                    _mySlots.Take(FriendlyMatchSetup.ReservePosition).Where((_, i) => i != source).Any(s => s.Occupied);
            }

            private void DrawOpponentSquad(FriendlyRoomMemberView opponent)
            {
                var title = opponent == null ? "Opponent · Waiting" :
                    opponent.DisplayName + (opponent.IsReady ? " · Ready" : " · Editing");
                var row = FriendlyMatchDeck.Formation(_oppSquadHost, false, title,
                    opponent == null ? "—" : $"CC {opponent.TeamCombatClass:N0}");
                for (var i = 0; i < FriendlyMatchSetup.TeamSize; i++)
                {
                    var dto = opponent?.Team?.Fighters?.FirstOrDefault(f => f != null && f.Position == i);
                    CharacterObject character = null;
                    if (!string.IsNullOrEmpty(dto?.DefinitionId))
                        _rosterById.TryGetValue(dto.DefinitionId, out character);
                    var tile = new VisualElement();
                    FriendlyMatchDeck.AddSlot(row, tile, i, character, dto?.Level ?? 0, dto?.ConstellationTier ?? 0, false);
                    if (character != null) tile.tooltip += $" · {dto.Artifacts?.Count ?? 0}/5 artifacts";
                }
            }

            private void SelectSlot(int index)
            {
                _selectedSlot = Mathf.Clamp(index, 0, _mySlots.Length - 1);
                var slot = _mySlots[_selectedSlot];
                _pickingFighter = !slot.Occupied;
                if (!slot.Occupied) _artifactTab = false;
                if (_artifactTab) SelectArtifactSlot(slot, _selectedArtifactSlot ?? ArtifactSlot.Flower, refresh: false);
                RefreshLiveRoomChrome();
                RefreshInspector();
                _deck.Reveal();
                if (_pickingFighter) _inspector.Q<TextField>("online-friendly-fighter-search")?.Focus();
            }

            private void RefreshInspector()
            {
                if (_inspector == null || !_liveRoomMounted) return;
                _inspector.Clear();

                var index = _selectedSlot;
                var slot = _mySlots[index];
                var occupied = slot.Occupied;

                _deck.Show(slot.Character, _pickingFighter, _artifactTab);

                var tabs = new VisualElement();
                tabs.AddToClassList("friendly-tabs");
                _inspector.Add(tabs);

                var fighterTab = new Button(() =>
                {
                    _artifactTab = false;
                    RefreshInspector();
                }) { text = "Fighter", name = "online-friendly-tab-fighter" };
                fighterTab.AddToClassList("friendly-tab");
                fighterTab.EnableInClassList("friendly-active", !_artifactTab);
                tabs.Add(fighterTab);

                var artifactTab = new Button(() =>
                {
                    _artifactTab = true;
                    _pickingFighter = false;
                    SelectArtifactSlot(slot, _selectedArtifactSlot ?? ArtifactSlot.Flower, refresh: false);
                    RefreshInspector();
                }) { text = "Artifacts", tooltip = $"{slot.Artifacts.Count}/5 equipped", name = "online-friendly-tab-artifacts" };
                artifactTab.AddToClassList("friendly-tab");
                artifactTab.AddToClassList("friendly-tab-last");
                artifactTab.EnableInClassList("friendly-active", _artifactTab);
                artifactTab.SetEnabled(occupied);
                tabs.Add(artifactTab);
                FriendlyMatchDeck.AddName(_inspector, slot.Character);

                if (_artifactTab && occupied)
                {
                    DrawArtifactsTab(slot);
                    return;
                }

                if (occupied && !_pickingFighter)
                {
                    void Changed()
                    {
                        RefreshLiveRoomChrome();
                        RefreshInspector();
                        QueueTeamLiveSync();
                    }
                    FriendlyMatchDeck.AddSettings(_inspector, "online-friendly", slot.Level, slot.ConstellationTier,
                        ResolveSlotStats(slot, index),
                        value => { slot.Level = value; Changed(); },
                        value => { slot.ConstellationTier = value; Changed(); });
                }

                var pickerRow = new VisualElement();
                pickerRow.AddToClassList("friendly-fighter-actions");
                pickerRow.AddToClassList("friendly-row");
                _inspector.Add(pickerRow);

                var chooseBtn = ActionButton(pickerRow, _pickingFighter ? "Close Roster" : occupied ? "Change Fighter" : "Choose Fighter", () =>
                {
                    _pickingFighter = !_pickingFighter;
                    RefreshInspector();
                    if (_pickingFighter) _inspector.Q<TextField>("online-friendly-fighter-search")?.Focus();
                }, name: "online-friendly-choose-fighter");
                chooseBtn.AddToClassList("friendly-primary");

                if (occupied)
                {
                    var removeBtn = ActionButton(pickerRow, "Remove", () =>
                    {
                        slot.Clear();
                        SelectSlot(index);
                        QueueTeamLiveSync();
                    }, name: "online-friendly-remove-fighter");
                    removeBtn.AddToClassList("friendly-danger");
                }

                if (_pickingFighter) DrawFighterPicker(index);
            }

            private void DrawFighterPicker(int index)
            {
                var box = new VisualElement();
                box.AddToClassList("friendly-picker-box");
                _inspector.Add(box);

                var search = new TextField("Search") { name = "online-friendly-fighter-search" };
                box.Add(search);

                var phases = Enum.GetValues(typeof(CharacterMainPhase)).Cast<CharacterMainPhase>().ToList();
                var subPhases = Enum.GetValues(typeof(CharacterSubPhase)).Cast<CharacterSubPhase>().ToList();

                var filters = new VisualElement();
                filters.AddToClassList("friendly-roster-filters");
                box.Add(filters);

                var phase = new DropdownField("Phase", phases.Select(CharacterPhaseRules.MainPhaseLabel).Prepend("All phases").ToList(), _rosterPhase)
                { name = "online-friendly-fighter-phase" };
                var subPhase = new DropdownField("Sub-phase", subPhases.Select(CharacterPhaseRules.SubPhaseLabel).Prepend("All sub-phases").ToList(), _rosterSubPhase)
                { name = "online-friendly-fighter-sub-phase" };
                var sort = new DropdownField("Sort", new List<string> { "Name", "Phase (earliest first)", "Phase (latest first)" }, _rosterSort)
                { name = "online-friendly-fighter-sort" };
                filters.Add(phase);
                filters.Add(subPhase);
                filters.Add(sort);

                var grid = new VisualElement();
                grid.AddToClassList("friendly-roster");
                box.Add(grid);

                var used = _mySlots
                    .Select((s, i) => i == index ? null : s.Character?.DefinitionId)
                    .Where(id => !string.IsNullOrEmpty(id))
                    .ToHashSet(StringComparer.Ordinal);

                var available = _roster
                    .Where(c => c != null && c.RuntimeReady && !used.Contains(c.DefinitionId))
                    .ToList();

                void RefreshGrid()
                {
                    var query = search.value?.Trim() ?? string.Empty;
                    var visible = available.Where(c =>
                        (phase.index == 0 || c.MainPhase == phases[phase.index - 1]) &&
                        (subPhase.index == 0 || c.SubPhase == subPhases[subPhase.index - 1]) &&
                        (query.Length == 0 ||
                         (c.FighterName ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                         (c.DefinitionId ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));

                    var direction = sort.index == 2 ? -1 : 1;
                    var ordered = sort.index == 0
                        ? visible.OrderBy(c => c.FighterName, StringComparer.OrdinalIgnoreCase)
                        : visible
                            .OrderBy(c => c.MainPhase == CharacterMainPhase.Unassigned ? int.MaxValue : direction * (int)c.MainPhase)
                            .ThenBy(c => c.SubPhase == CharacterSubPhase.Unassigned ? int.MaxValue : direction * (int)c.SubPhase)
                            .ThenBy(c => c.FighterName, StringComparer.OrdinalIgnoreCase);

                    CharacterGridView.Populate(grid, ordered, c =>
                    {
                        _mySlots[index].Character = c;
                        SelectSlot(index);
                        QueueTeamLiveSync();
                    }, emptyMessage: available.Count == 0 ? "No fighters available." : "No fighters match these filters.",
                        iconSize: 60, showNames: false);
                    FriendlyMatchDeck.FitRoster(grid);
                }

                search.RegisterValueChangedCallback(_ => RefreshGrid());
                phase.RegisterValueChangedCallback(_ => { _rosterPhase = phase.index; RefreshGrid(); });
                subPhase.RegisterValueChangedCallback(_ => { _rosterSubPhase = subPhase.index; RefreshGrid(); });
                sort.RegisterValueChangedCallback(_ => { _rosterSort = sort.index; RefreshGrid(); });
                RefreshGrid();
            }

            private void SelectArtifactSlot(SandboxSlot fighter, ArtifactSlot slot, bool refresh = true)
            {
                var artifact = fighter.Artifacts.FirstOrDefault(a => a.Slot == slot);
                _selectedArtifactSlot = slot;
                _artifactSet = artifact?.Set ?? ArtifactSet.Striker;
                _artifactRarity = artifact?.Rarity ?? ArtifactRarity.SSR;
                _artifactMainStat = artifact?.MainStat?.Stat ?? StatId.MaxHealth;
                _artifactLevel = artifact?.Level ?? 0;
                if (refresh) RefreshInspector();
            }

            private void DrawArtifactsTab(SandboxSlot fighter)
            {
                if (!_selectedArtifactSlot.HasValue)
                    SelectArtifactSlot(fighter, ArtifactSlot.Flower, refresh: false);

                var selectedSlot = _selectedArtifactSlot.Value;
                FriendlyMatchDeck.AddArtifactTray(_inspector, "online-friendly", fighter.Artifacts, selectedSlot,
                    slot => SelectArtifactSlot(fighter, slot));
                var equipped = fighter.Artifacts.FirstOrDefault(a => a.Slot == selectedSlot);

                var catalogLabel = new Label(ArtifactRules.SlotName(selectedSlot) + " Set Catalog");
                catalogLabel.AddToClassList("friendly-section-label");
                _inspector.Add(catalogLabel);

                var catalog = new VisualElement();
                catalog.AddToClassList("friendly-catalog-row");
                _inspector.Add(catalog);

                foreach (var item in ItemCatalog.Artifacts())
                {
                    if (!ArtifactRules.TryIdentity(item.Id, out var set, out var slot) || slot != selectedSlot) continue;
                    var chosenSet = set;
                    var preview = new ArtifactInstance { Set = chosenSet, Slot = slot, Rarity = _artifactRarity };
                    var btn = new Button(() => { _artifactSet = chosenSet; RefreshInspector(); })
                    {
                        name = "online-friendly-artifact-set-" + chosenSet,
                        tooltip = item.Name
                    };
                    btn.AddToClassList("friendly-catalog-tile");
                    btn.EnableInClassList("friendly-selected", chosenSet == _artifactSet);
                    btn.Add(ArtifactItemView.CreateFrame(preview, showOwner: false, iconSize: 44));
                    catalog.Add(btn);
                }

                var meta = new Label($"{ArtifactRules.SetName(_artifactSet)} · {_artifactRarity}");
                meta.AddToClassList("friendly-subtle");
                _inspector.Add(meta);

                var rarities = new VisualElement();
                rarities.AddToClassList("friendly-chip-row");
                _inspector.Add(rarities);

                foreach (ArtifactRarity rarity in Enum.GetValues(typeof(ArtifactRarity)))
                {
                    var chosenRarity = rarity;
                    var text = chosenRarity == ArtifactRarity.Common ? "C"
                        : chosenRarity == ArtifactRarity.Uncommon ? "UC" : chosenRarity.ToString();
                    var btn = new Button(() => { _artifactRarity = chosenRarity; RefreshInspector(); })
                    {
                        text = text,
                        name = "online-friendly-artifact-rarity-" + chosenRarity,
                        tooltip = chosenRarity.ToString()
                    };
                    btn.AddToClassList("friendly-chip");
                    btn.EnableInClassList("friendly-selected", chosenRarity == _artifactRarity);
                    rarities.Add(btn);
                }

                var mainStats = Enum.GetValues(typeof(StatId)).Cast<StatId>()
                    .Where(s => ArtifactRules.TryMainStatRange(selectedSlot, s, out _, out _))
                    .ToList();
                if (!mainStats.Contains(_artifactMainStat)) _artifactMainStat = mainStats[0];

                List<string> BuildMainLabels() => mainStats.Select(stat =>
                {
                    var line = new ArtifactStatLine { Stat = stat, Percent = true };
                    line.Value = ArtifactRules.MainValue(new ArtifactInstance { Slot = selectedSlot, Level = _artifactLevel, MainStat = line });
                    return ArtifactItemView.StatText(line);
                }).ToList();

                var mainDropdown = new DropdownField("Main Stat", BuildMainLabels(), mainStats.IndexOf(_artifactMainStat))
                { name = "online-friendly-artifact-main" };
                _inspector.Add(mainDropdown);

                var actions = new VisualElement();
                actions.AddToClassList("friendly-row");
                _inspector.Add(actions);

                bool SamePiece() => equipped != null && equipped.Set == _artifactSet && equipped.Rarity == _artifactRarity &&
                                    equipped.MainStat?.Stat == _artifactMainStat;

                var createBtn = ActionButton(actions, "", () =>
                {
                    EquipOrUpdateArtifact(fighter, selectedSlot, _artifactSet, _artifactRarity, _artifactMainStat, _artifactLevel);
                    RefreshLiveRoomChrome();
                    RefreshInspector();
                    QueueTeamLiveSync();
                }, name: "online-friendly-artifact-equip");
                createBtn.AddToClassList("friendly-primary");

                void UpdateCreateAction()
                {
                    var samePiece = SamePiece();
                    createBtn.text = equipped == null ? "Create & Equip" : samePiece ? "Apply Level" : "Replace";
                    createBtn.SetEnabled(!samePiece || equipped.Level != _artifactLevel);
                }

                void ApplyArtifactLevel(int newLevel)
                {
                    _artifactLevel = Mathf.Clamp(newLevel, 0, ArtifactRules.MaxLevel);
                    var selectedIdx = mainStats.IndexOf(_artifactMainStat);
                    mainDropdown.choices = BuildMainLabels();
                    mainDropdown.SetValueWithoutNotify(mainDropdown.choices[Math.Max(0, selectedIdx)]);
                    UpdateCreateAction();
                }

                _inspector.Insert(_inspector.IndexOf(mainDropdown),
                    FriendlyMatchDeck.CreateArtifactLevelPresets("online-friendly", _artifactLevel, ApplyArtifactLevel));
                UpdateCreateAction();

                mainDropdown.RegisterValueChangedCallback(_ =>
                {
                    if (mainDropdown.index >= 0 && mainDropdown.index < mainStats.Count)
                        _artifactMainStat = mainStats[mainDropdown.index];
                    UpdateCreateAction();
                });

                if (equipped != null)
                {
                    var removeBtn = ActionButton(actions, "Remove Piece", () =>
                    {
                        fighter.Artifacts.Remove(equipped);
                        RefreshLiveRoomChrome();
                        RefreshInspector();
                        QueueTeamLiveSync();
                    }, name: "online-friendly-artifact-remove");
                    removeBtn.AddToClassList("friendly-danger");
                }

                if (fighter.Artifacts.Count > 0)
                {
                    ActionButton(actions, "Clear All", () =>
                    {
                        fighter.Artifacts.Clear();
                        RefreshLiveRoomChrome();
                        RefreshInspector();
                        QueueTeamLiveSync();
                    }, name: "online-friendly-artifact-clear");
                }

                if (equipped != null)
                {
                    var detailsCard = new VisualElement();
                    detailsCard.AddToClassList("friendly-artifact-card");
                    _inspector.Add(detailsCard);
                    var details = new VisualElement();
                    detailsCard.Add(details);
                    ArtifactItemView.FillDetails(details, equipped, showSetBonuses: false, showMetadata: false, showOwner: false);
                }

                var setCard = new VisualElement();
                setCard.AddToClassList("friendly-artifact-card");
                _inspector.Add(setCard);
                var setDetails = new VisualElement();
                setCard.Add(setDetails);
                ArtifactItemView.FillSetDetails(setDetails, _artifactSet, ArtifactRules.SetCount(fighter.Artifacts, _artifactSet));
            }

            private static ArtifactInstance EquipOrUpdateArtifact(SandboxSlot slot, ArtifactSlot artifactSlot, ArtifactSet set,
                ArtifactRarity rarity, StatId mainStat, int level)
            {
                if (!ArtifactRules.TryMainStatRange(artifactSlot, mainStat, out _, out _))
                {
                    mainStat = Enum.GetValues(typeof(StatId)).Cast<StatId>()
                        .First(s => ArtifactRules.TryMainStatRange(artifactSlot, s, out _, out _));
                }
                var clampedLevel = Math.Max(0, Math.Min(ArtifactRules.MaxLevel, level));
                var equipped = slot.Artifacts.FirstOrDefault(a => a.Slot == artifactSlot);
                var samePiece = equipped != null && equipped.Set == set && equipped.Rarity == rarity &&
                                equipped.MainStat?.Stat == mainStat;

                var artifact = samePiece
                    ? equipped.Clone()
                    : new ArtifactInstance
                    {
                        InstanceId = Guid.NewGuid().ToString("N"),
                        ItemId = ArtifactRules.ItemId(set, artifactSlot),
                        Rarity = rarity,
                        Seed = unchecked((int)BattleEntropy.CreateSeed()),
                        MainStat = new ArtifactStatLine { Stat = mainStat, Percent = true },
                        SchemaVersion = ArtifactRules.CurrentSchema
                    };

                artifact.Level = clampedLevel;
                artifact.Experience = 0;
                artifact.Substats.Clear();
                ArtifactRules.Normalize(artifact);
                slot.Artifacts.RemoveAll(a => a.Slot == artifactSlot);
                slot.Artifacts.Add(artifact);
                return artifact;
            }

            private static StatBlock ResolveSlotStats(SandboxSlot slot, int position)
            {
                if (slot?.Character == null || !slot.Character.RuntimeReady) return null;
                try
                {
                    var definition = CharacterObjectCatalogBuilder.CreateDefinition(slot.Character);
                    if (definition == null) return null;
                    definition.ArtifactLoadout = slot.Artifacts.Select(a => a.Clone()).ToList();
                    var fighter = new BattleLabFighter
                    {
                        Definition = definition,
                        Position = position,
                        Level = Math.Max(1, Math.Min(CharacterProgression.MaxLevel, slot.Level)),
                        Tier = Math.Max(0, Math.Min(CharacterProgression.MaxConstellationTier, slot.ConstellationTier))
                    };
                    return BattleLabSimulation.ResolveStats(fighter);
                }
                catch
                {
                    return null;
                }
            }

            private long ComputeLocalTeamCombatClass()
            {
                long total = 0;
                for (var i = 0; i < _mySlots.Length; i++)
                {
                    if (!_mySlots[i].Occupied) continue;
                    var stats = ResolveSlotStats(_mySlots[i], i);
                    if (stats != null) total += Math.Max(0, stats.CombatClass);
                }
                return total;
            }

            private static int StageIndexForScene(string stageScene)
            {
                for (var i = 0; i < FriendlyMatchSetup.StageScenes.Length; i++)
                    if (string.Equals(FriendlyMatchSetup.StageScenes[i], stageScene, StringComparison.Ordinal))
                        return i;
                return 0;
            }

            private static string StageLabelForScene(string stageScene)
            {
                var idx = StageIndexForScene(stageScene);
                return FriendlyMatchSetup.StageLabels[Mathf.Clamp(idx, 0, FriendlyMatchSetup.StageLabels.Length - 1)];
            }

            private static int TimerIndexForSeconds(int turnDurationSeconds)
            {
                for (var i = 0; i < TimerValues.Length; i++)
                    if (TimerValues[i] == turnDurationSeconds)
                        return i;
                return 1; // Default to 60 Seconds
            }

            private static string TimerLabelForSeconds(int turnDurationSeconds)
            {
                if (turnDurationSeconds == MultiplayerConstants.TurnTimerUnlimited) return "Unlimited";
                return turnDurationSeconds + " Seconds";
            }

            private FriendlyTeamConfigDto BuildTeamDto()
            {
                var dto = new FriendlyTeamConfigDto();
                for (var i = 0; i < _mySlots.Length; i++)
                {
                    var s = _mySlots[i];
                    if (s.Character == null || !s.Character.RuntimeReady) continue;
                    dto.Fighters.Add(new FriendlyFighterSlotDto
                    {
                        Position = i,
                        DefinitionId = s.Character.DefinitionId,
                        Level = Mathf.Clamp(s.Level, 1, CharacterProgression.MaxLevel),
                        ConstellationTier = Mathf.Clamp(s.ConstellationTier, 0, CharacterProgression.MaxConstellationTier),
                        Artifacts = s.Artifacts.Select(ToArtifactDto).ToList()
                    });
                }
                return dto;
            }

            private static FriendlyArtifactDto ToArtifactDto(ArtifactInstance a)
            {
                ArtifactRules.Normalize(a);
                return new FriendlyArtifactDto
                {
                    Set = a.Set.ToString(),
                    Slot = a.Slot.ToString(),
                    Rarity = (int)a.Rarity,
                    Level = a.Level,
                    MainStat = new FriendlyArtifactStatLineDto
                    {
                        Stat = a.MainStat.Stat.ToString(),
                        Percent = a.MainStat.Percent,
                        Value = a.MainStat.Value
                    },
                    Substats = (a.Substats ?? new List<ArtifactStatLine>())
                        .Select(line => new FriendlyArtifactStatLineDto
                        {
                            Stat = line.Stat.ToString(),
                            Percent = line.Percent,
                            Value = line.Value
                        }).ToList()
                };
            }

            private void QueueTeamLiveSync()
            {
                if (_room == null || _launching || _closed) return;
                if (!_mySlots.Take(FriendlyMatchSetup.ReservePosition).Any(s => s.Occupied)) return;
                if (_busy)
                {
                    _pendingTeamSync = true;
                    return;
                }
                _ = PushTeamAsync(ready: false);
            }

            private async Task CreateRoomAsync()
            {
                _busy = true;
                _statusLabel.text = "Creating Friendly Match room...";
                try
                {
                    var stage = FriendlyMatchSetup.StageScenes[Mathf.Clamp(_createStageIndex, 0, FriendlyMatchSetup.StageScenes.Length - 1)];
                    var timerSeconds = TimerValues[Mathf.Clamp(_createTimerIndex, 0, TimerValues.Length - 1)];
                    var result = await MultiplayerClientHub.Api.CreateFriendlyRoomAsync(new CreateFriendlyRoomRequest
                    {
                        DisplayName = MultiplayerClientHub.Auth.DisplayName,
                        StageScene = stage,
                        TurnDurationSeconds = timerSeconds,
                        InitialTeam = BuildTeamDto()
                    });
                    if (_closed) return;
                    if (result == null || !result.Succeeded || result.Room == null)
                    {
                        _statusLabel.text = result?.Error?.Message ?? "Failed to create room.";
                        return;
                    }
                    EnterLiveRoom(result.Room);
                }
                finally
                {
                    _busy = false;
                }
            }

            private async Task JoinRoomAsync(string rawCode)
            {
                var code = MultiplayerConstants.NormalizeRoomCode(rawCode);
                if (!MultiplayerConstants.IsValidRoomCode(code))
                {
                    _statusLabel.text = "Enter a valid 6-character room code.";
                    return;
                }

                _busy = true;
                _statusLabel.text = "Joining room " + code + "...";
                try
                {
                    var result = await MultiplayerClientHub.Api.JoinFriendlyRoomAsync(code, new JoinFriendlyRoomRequest
                    {
                        DisplayName = MultiplayerClientHub.Auth.DisplayName,
                        InitialTeam = BuildTeamDto()
                    });
                    if (_closed) return;
                    if (result == null || !result.Succeeded || result.Room == null)
                    {
                        _statusLabel.text = result?.Error?.Message ?? "Could not join room.";
                        return;
                    }
                    EnterLiveRoom(result.Room);
                }
                finally
                {
                    _busy = false;
                }
            }

            private async Task PushTeamAsync(bool ready)
            {
                if (_room == null || _launching) return;
                if (_busy)
                {
                    if (!ready) _pendingTeamSync = true;
                    return;
                }

                _busy = true;
                RefreshLiveRoomChrome();
                try
                {
                    var result = await MultiplayerClientHub.Api.UpdateFriendlyTeamAsync(_room.RoomCode, new UpdateFriendlyTeamRequest
                    {
                        Team = BuildTeamDto(),
                        Ready = ready
                    });
                    if (_closed) return;
                    if (result == null || !result.Succeeded)
                    {
                        _statusLabel.text = result?.Error?.Message ?? "Team update failed.";
                        return;
                    }
                    _statusLabel.text = ready ? "Locked in Ready — waiting for opponent..." : "Squad synced live.";
                    HandleRoomUpdate(result.Room, result.InitialBattleView);
                }
                finally
                {
                    _busy = false;
                    if (!_closed && !_launching)
                    {
                        RefreshLiveRoomChrome();
                        if (_pendingTeamSync)
                        {
                            _pendingTeamSync = false;
                            _ = PushTeamAsync(ready: false);
                        }
                    }
                }
            }

            private async Task UpdateRoomSettingsAsync(string stageScene, int turnDurationSeconds)
            {
                if (_room == null || _busy) return;
                _busy = true;
                RefreshLiveRoomChrome();
                try
                {
                    var result = await MultiplayerClientHub.Api.UpdateFriendlySettingsAsync(_room.RoomCode,
                        new UpdateFriendlyRoomSettingsRequest
                        {
                            StageScene = stageScene,
                            TurnDurationSeconds = turnDurationSeconds
                        });
                    if (_closed) return;
                    if (result == null || !result.Succeeded)
                        _statusLabel.text = result?.Error?.Message ?? "Could not update room settings.";
                    else
                    {
                        _statusLabel.text = $"Room updated: {StageLabelForScene(stageScene)} · Timer: {TimerLabelForSeconds(turnDurationSeconds)}.";
                        HandleRoomUpdate(result.Room, null);
                    }
                }
                finally
                {
                    _busy = false;
                    if (!_closed && !_launching) RefreshLiveRoomChrome();
                }
            }

            private async Task LeaveRoomToLobbyAsync()
            {
                if (_room == null) return;
                var code = _room.RoomCode;
                StopRoomListener();
                _room = null;
                await MultiplayerClientHub.Api.LeaveFriendlyRoomAsync(code);
                if (_closed) return;
                _statusLabel.text = "Left room " + code + ".";
                RebuildView();
            }

            private void EnterLiveRoom(FriendlyRoomView room)
            {
                _room = room;
                _statusLabel.text = "Connected to Live Room " + room.RoomCode + ". Share this code with your friend.";
                StopRoomListener();
                _roomListener = MultiplayerClientHub.Listener.ListenFriendlyRoom(room.RoomCode,
                    updated => HandleRoomUpdate(updated, null),
                    err => { if (!_closed) _statusLabel.text = "Room sync warning: " + err; });
                RebuildView();
            }

            private void HandleRoomUpdate(FriendlyRoomView updated, BattleView initialBattleView)
            {
                if (_closed || _launching || updated == null) return;
                _room = updated;

                if (updated.Status == MultiplayerConstants.RoomStatusClosed)
                {
                    StopRoomListener();
                    _room = null;
                    _statusLabel.text = "The host closed the Friendly Match room.";
                    RebuildView();
                    return;
                }

                if (updated.Status == MultiplayerConstants.RoomStatusInBattle && !string.IsNullOrEmpty(updated.ActiveMatchId))
                {
                    LaunchFriendlyBattle(updated, initialBattleView);
                    return;
                }

                if (_liveRoomMounted) RefreshLiveRoomChrome();
                else RebuildView();
            }

            private void LaunchFriendlyBattle(FriendlyRoomView room, BattleView initialBattleView)
            {
                if (_launching) return;
                _launching = true;
                StopRoomListener();
                _statusLabel.text = "Both players Ready! Entering Friendly Match...";

                var stage = MultiplayerConstants.NormalizeStageScene(room.StageScene) ?? MultiplayerConstants.DefaultStageScene;
                var code = room.RoomCode;
                OnlineMatchContext.Prepare(
                    room.ActiveMatchId,
                    MultiplayerConstants.MatchModeFriendly,
                    stage,
                    initialBattleView,
                    friendlyRoomCode: code,
                    onExit: () => FrontEndController.ReturnToOnlineFriendlyRoom(code));
                ScreenMotion.LoadScene(stage);
            }

            private void StopRoomListener()
            {
                _roomListener?.Dispose();
                _roomListener = null;
            }

            private void BuildLocalDevPanel(VisualElement parent)
            {
                var foldout = new Foldout { text = "Local Dev Account, Server & Resources (Diamonds / Coins)", value = false };
                var urlField = new TextField("Server URL") { value = MultiplayerClientHub.Config.ResolvedApiBaseUrl };
                var uidField = new TextField("Dev UID") { value = MultiplayerClientHub.Auth.SubjectId };
                var nameField = new TextField("Display Name") { value = MultiplayerClientHub.Auth.DisplayName };
                var applyBtn = new Button(() =>
                {
                    MultiplayerEndpointConfig.SetRuntimeApiBaseUrlOverride(urlField.value);
                    _ = MultiplayerClientHub.Auth.SignInDevAsync(uidField.value, nameField.value);
                    _statusLabel.text = "Updated local dev server/account settings.";
                }) { text = "Apply Dev Settings" };
                applyBtn.AddToClassList("friendly-action-btn");
                foldout.Add(urlField);
                foldout.Add(uidField);
                foldout.Add(nameField);
                foldout.Add(applyBtn);
                FirebaseAccountSignInView.AppendLocalResourceControls(foldout, msg => { if (!_closed) _statusLabel.text = msg; });
                parent.Add(foldout);
            }

            private static Button ActionButton(VisualElement parent, string text, Action onClick, string name = null)
            {
                var btn = new Button(onClick) { text = text, name = name };
                btn.AddToClassList("friendly-action-btn");
                parent.Add(btn);
                return btn;
            }
        }
    }
}
