using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Contracts.Projections;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Content;
using FightingAllstar.Services.Multiplayer;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>
    /// Online PvP Arena matchmaking screen using the player's server-verified real inventory.
    /// Listens to matchmaking_tickets/{uid} via Firestore (or HTTP fallback) for instant MatchFound transition.
    /// </summary>
    public static class PvpMatchmakingView
    {
        private const string OverlayName = "pvp-matchmaking-overlay";

        public static bool IsOpen(VisualElement root) => root?.Q(OverlayName) != null;

        public static void Show(VisualElement root, Action onBack = null, Action onOpenCharacters = null)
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

            root.Add(overlay);
            overlay.userData = new Binding(overlay, onBack, onOpenCharacters);
            ScreenMotion.Enter(overlay);
        }

        public static void Close(VisualElement root)
        {
            var overlay = root?.Q(OverlayName);
            if (overlay?.userData is Binding binding) binding.Close();
        }

        private sealed class Binding
        {
            private readonly VisualElement _overlay;
            private readonly Action _onBack;
            private readonly Action _onOpenCharacters;
            private readonly VisualElement _squadRow;
            private readonly VisualElement _squadPickerHost;
            private readonly Button _authButton;
            private readonly Label _rankTierLabel;
            private readonly Label _rankRecordLabel;
            private readonly Label _statusLabel;
            private readonly Label _timerLabel;
            private readonly Button _actionButton;
            private readonly DropdownField _stageDropdown;

            private IDisposable _ticketListener;
            private IVisualElementScheduledItem _timerSchedule;
            private IVisualElementScheduledItem _heartbeatSchedule;
            private int _editingSlotIndex = -1;
            private bool _searching;
            private bool _busy;
            private bool _launching;
            private bool _closed;
            private float _searchStartedAt;
            private int _stageIndex;

            public Binding(VisualElement overlay, Action onBack, Action onOpenCharacters)
            {
                _overlay = overlay;
                _onBack = onBack;
                _onOpenCharacters = onOpenCharacters;

                var screen = new VisualElement();
                screen.AddToClassList("friendly-screen");
                overlay.Add(screen);

                // Header
                var header = new VisualElement();
                header.AddToClassList("friendly-header");
                screen.Add(header);

                var backBtn = new Button(Close) { text = "‹  Game Modes", name = "pvp-back" };
                backBtn.AddToClassList("friendly-back");
                header.Add(backBtn);

                var copy = new VisualElement();
                copy.AddToClassList("friendly-header-copy");
                var title = new Label("PvP Arena");
                title.AddToClassList("friendly-title");
                var subtitle = new Label("Real Inventory · Server-Authoritative · Auto Matchmaking");
                subtitle.AddToClassList("friendly-subtitle");
                copy.Add(title);
                copy.Add(subtitle);
                header.Add(copy);

                _authButton = new Button(() => FirebaseAccountSignInView.Show(_overlay.parent)) { name = "pvp-account-btn" };
                _authButton.AddToClassList("friendly-secondary");
                header.Add(_authButton);

                // Body
                var body = new ScrollView(ScrollViewMode.Vertical);
                body.AddToClassList("friendly-scroll");
                body.style.paddingLeft = 24;
                body.style.paddingRight = 24;
                body.style.paddingTop = 18;
                body.style.paddingBottom = 18;
                screen.Add(body);

                // PvP Elo Rank & Record Card
                var rankCard = new VisualElement();
                rankCard.AddToClassList("friendly-team-card");
                var rankHeader = new VisualElement();
                rankHeader.AddToClassList("friendly-team-header");
                _rankTierLabel = new Label("PvP Rank: Syncing...");
                _rankTierLabel.AddToClassList("friendly-team-cc");
                _rankRecordLabel = new Label("Loading server profile...");
                _rankRecordLabel.AddToClassList("friendly-subtitle");
                rankHeader.Add(_rankTierLabel);
                rankHeader.Add(_rankRecordLabel);
                rankCard.Add(rankHeader);
                body.Add(rankCard);

                // Owned Squad Preview Card
                var teamCard = new VisualElement();
                teamCard.AddToClassList("friendly-team-card");
                body.Add(teamCard);

                var teamHeader = new VisualElement();
                teamHeader.AddToClassList("friendly-team-header");
                var teamTitle = new Label("Your PvP Squad (Tap a slot to swap · Real Inventory)");
                teamTitle.AddToClassList("friendly-team-title");
                var editSquadBtn = new Button(OpenCharactersUi) { text = "Characters & Gear  ›", name = "pvp-open-characters" };
                editSquadBtn.AddToClassList("friendly-secondary");
                teamHeader.Add(teamTitle);
                teamHeader.Add(editSquadBtn);
                teamCard.Add(teamHeader);

                _squadRow = new VisualElement();
                _squadRow.AddToClassList("friendly-formation");
                teamCard.Add(_squadRow);

                _squadPickerHost = new VisualElement();
                teamCard.Add(_squadPickerHost);

                // Stage + Matchmaking Control Card
                var matchCard = new VisualElement();
                matchCard.AddToClassList("friendly-rules-card");
                body.Add(matchCard);

                var rulesLabel = new Label("Matchmaking");
                rulesLabel.AddToClassList("friendly-section-label");
                matchCard.Add(rulesLabel);

                _stageDropdown = new DropdownField("Preferred Stage",
                    FriendlyMatchSetup.StageLabels.ToList(), _stageIndex);
                _stageDropdown.RegisterValueChangedCallback(_ => _stageIndex = Mathf.Max(0, _stageDropdown.index));
                matchCard.Add(_stageDropdown);

                _timerLabel = new Label("Ready to enter PvP matchmaking.");
                _timerLabel.style.fontSize = 18;
                _timerLabel.style.color = new Color(0.86f, 0.92f, 0.98f, 1f);
                _timerLabel.style.marginTop = 8;
                _timerLabel.style.marginBottom = 8;
                matchCard.Add(_timerLabel);

                _statusLabel = new Label();
                _statusLabel.AddToClassList("friendly-status");
                matchCard.Add(_statusLabel);

                _actionButton = new Button(OnActionClicked) { text = "Find PvP Match  ›", name = "pvp-find-match" };
                _actionButton.AddToClassList("friendly-launch");
                matchCard.Add(_actionButton);

                if (!MultiplayerClientHub.Auth.IsFirebaseSdkEnabled)
                    BuildLocalDevPanel(body);

                overlay.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode != KeyCode.Escape) return;
                    Close();
                    evt.StopPropagation();
                });

                MultiplayerClientHub.Auth.AuthStateChanged += OnIdentityOrProfileChanged;
                MultiplayerClientHub.Profile.ProfileUpdated += OnProfileChanged;

                RefreshAuthLabel();
                RefreshRankCard();
                RenderOwnedSquad();
                _ = BootstrapProfileOnOpenAsync();
                backBtn.Focus();
            }

            public void Close() => CloseWithCallback(_onBack);

            private void OpenCharactersUi()
            {
                if (_busy || _launching) return;
                var hostRoot = _overlay.parent;
                CloseWithCallback(() =>
                {
                    if (_onOpenCharacters != null)
                    {
                        _onOpenCharacters();
                        return;
                    }
                    if (hostRoot == null) return;
                    var play = hostRoot.Q("play-screen");
                    var menu = hostRoot.Q("menu-stage");
                    if (play != null) play.style.display = DisplayStyle.None;
                    if (menu != null) menu.style.display = DisplayStyle.Flex;
                    CharacterInventoryView.Show(hostRoot);
                });
            }

            private void CloseWithCallback(Action afterRemoved)
            {
                if (_closed) return;
                _closed = true;
                MultiplayerClientHub.Auth.AuthStateChanged -= OnIdentityOrProfileChanged;
                MultiplayerClientHub.Profile.ProfileUpdated -= OnProfileChanged;
                if (_searching) _ = MultiplayerClientHub.Api.LeavePvpQueueAsync();
                StopQueueWatchers();
                ScreenMotion.Remove(_overlay, () => afterRemoved?.Invoke());
            }

            private void OnIdentityOrProfileChanged()
            {
                if (_closed) return;
                RefreshAuthLabel();
                RefreshRankCard();
                RenderOwnedSquad();
                _ = BootstrapProfileOnOpenAsync();
            }

            private void OnProfileChanged(PlayerProfileView _)
            {
                if (_closed) return;
                RefreshAuthLabel();
                RefreshRankCard();
                RenderOwnedSquad();
            }

            private async Task BootstrapProfileOnOpenAsync()
            {
                var result = await MultiplayerClientHub.Profile.BootstrapAsync(forceRefresh: true);
                if (_closed) return;
                RefreshRankCard();
                RenderOwnedSquad();
                if (result != null && !result.Succeeded && !_searching)
                    _statusLabel.text = "Server profile sync: " + (result.Error?.Message ?? "Offline");
            }

            private void RefreshAuthLabel()
            {
                var auth = MultiplayerClientHub.Auth;
                var listenerMode = MultiplayerClientHub.Listener.IsNativeFirestoreEnabled ? "Firestore Push" : "HTTP Poll";
                _authButton.text = $"{auth.DisplayName} · {auth.ProviderLabel} ({listenerMode})";
            }

            private void RefreshRankCard()
            {
                var stats = MultiplayerClientHub.Profile.CurrentProfile?.PvpStats;
                if (stats == null)
                {
                    _rankTierLabel.text = "Unranked · 1,000 Elo";
                    _rankRecordLabel.text = "Tap your Account button to sign in or sync cloud profile.";
                    return;
                }
                var tier = MultiplayerProfileClientService.GetRankTierName(stats.Rating);
                _rankTierLabel.text = $"{tier} · {stats.Rating:N0} Elo (Peak {stats.PeakRating:N0})";
                _rankRecordLabel.text = $"{stats.Wins}W - {stats.Losses}L - {stats.Draws}D · Win Streak: {stats.CurrentWinStreak}";
            }

            private void RenderOwnedSquad()
            {
                _squadRow.Clear();
                _squadPickerHost.Clear();
                var snap = PlayerInventoryService.Instance?.Snapshot;
                var registry = CharacterObjectRegistrySO.LoadAll()
                    .Where(c => c != null)
                    .GroupBy(c => c.DefinitionId, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

                var serverProfile = MultiplayerClientHub.Profile.CurrentProfile;
                var useServerSquad = serverProfile != null && serverProfile.OwnedFighters != null && serverProfile.OwnedFighters.Count > 0;
                var formation = useServerSquad
                    ? (serverProfile.SavedPvpFormation ?? new List<string>())
                    : (snap?.formation ?? new List<string>());
                for (var i = 0; i < FriendlyMatchSetup.TeamSize; i++)
                {
                    var slotIndex = i;
                    var cell = new VisualElement();
                    cell.AddToClassList("friendly-cell");
                    if (i == FriendlyMatchSetup.TeamSize - 1) cell.AddToClassList("friendly-cell-last");
                    if (i == FriendlyMatchSetup.ReservePosition) cell.AddToClassList("friendly-reserve");

                    var pos = new Label(FriendlyMatchSetup.PositionLabels[i]);
                    pos.AddToClassList("friendly-pos-label");
                    cell.Add(pos);

                    var tile = new Button(() =>
                    {
                        if (_searching || _busy) return;
                        _editingSlotIndex = _editingSlotIndex == slotIndex ? -1 : slotIndex;
                        RenderOwnedSquad();
                    }) { name = "pvp-squad-slot-" + i };
                    tile.AddToClassList("friendly-slot");
                    tile.EnableInClassList("friendly-selected", _editingSlotIndex == slotIndex);
                    var instId = i < formation.Count ? formation[i] : null;
                    string defId = null;
                    var lv = 1;
                    var tier = 0;
                    if (useServerSquad && !string.IsNullOrEmpty(instId))
                    {
                        var serverOwned = serverProfile.OwnedFighters.Find(x => x != null && x.InstanceId == instId);
                        if (serverOwned != null) { defId = serverOwned.DefinitionId; lv = serverOwned.Level; tier = serverOwned.ConstellationTier; }
                    }
                    else if (!string.IsNullOrEmpty(instId))
                    {
                        var localOwned = snap?.FindOwned(instId);
                        if (localOwned != null) { defId = localOwned.definitionId; lv = localOwned.level; tier = localOwned.constellationTier; }
                    }

                    if (!string.IsNullOrEmpty(defId) && registry.TryGetValue(defId, out var ch))
                    {
                        var icon = CharacterIconView.Create(ch, 86f, $"Lv {lv}\nC{tier}");
                        icon.AddToClassList("friendly-character-icon");
                        tile.Add(icon);
                    }
                    else
                    {
                        tile.text = "+";
                    }

                    cell.Add(tile);
                    var nameLabel = new Label(!string.IsNullOrEmpty(defId) && registry.TryGetValue(defId, out var chName)
                        ? chName.FighterName
                        : "Empty");
                    nameLabel.AddToClassList("friendly-slot-name");
                    cell.Add(nameLabel);
                    _squadRow.Add(cell);
                }

                if (_editingSlotIndex >= 0 && _editingSlotIndex < FriendlyMatchSetup.TeamSize && !_searching)
                    RenderPvpSlotPicker(_editingSlotIndex, useServerSquad, serverProfile, snap, formation, registry);
            }

            private void RenderPvpSlotPicker(int slotIndex, bool useServerSquad, PlayerProfileView serverProfile,
                PlayerInventorySnapshot snap, List<string> currentFormation, Dictionary<string, CharacterObject> registry)
            {
                var box = new VisualElement();
                box.AddToClassList("friendly-picker-box");
                _squadPickerHost.Add(box);

                var headerRow = new VisualElement();
                headerRow.AddToClassList("friendly-row");
                var title = new Label($"Assign {FriendlyMatchSetup.PositionLabels[slotIndex]}");
                title.AddToClassList("friendly-section-label");
                headerRow.Add(title);

                var clearBtn = new Button(() => _ = AssignPvpSlotAsync(slotIndex, string.Empty)) { text = "Clear Slot" };
                clearBtn.AddToClassList("friendly-action-btn");
                clearBtn.AddToClassList("friendly-danger");
                headerRow.Add(clearBtn);

                var doneBtn = new Button(() => { _editingSlotIndex = -1; RenderOwnedSquad(); }) { text = "Close" };
                doneBtn.AddToClassList("friendly-action-btn");
                headerRow.Add(doneBtn);
                box.Add(headerRow);

                var grid = new VisualElement();
                grid.AddToClassList("friendly-roster");
                box.Add(grid);

                var entries = new List<(string InstanceId, CharacterObject Character, int Level, int Tier)>();
                if (useServerSquad && serverProfile?.OwnedFighters != null)
                {
                    foreach (var f in serverProfile.OwnedFighters)
                    {
                        if (f == null || string.IsNullOrEmpty(f.InstanceId) || string.IsNullOrEmpty(f.DefinitionId)) continue;
                        if (registry.TryGetValue(f.DefinitionId, out var ch))
                            entries.Add((f.InstanceId, ch, f.Level, f.ConstellationTier));
                    }
                }
                else if (snap?.characters != null)
                {
                    foreach (var f in snap.characters)
                    {
                        if (f == null || string.IsNullOrEmpty(f.instanceId) || string.IsNullOrEmpty(f.definitionId)) continue;
                        if (registry.TryGetValue(f.definitionId, out var ch))
                            entries.Add((f.instanceId, ch, f.level, f.constellationTier));
                    }
                }

                if (entries.Count == 0)
                {
                    var empty = new Label("No owned fighters available.");
                    empty.AddToClassList("friendly-subtle");
                    grid.Add(empty);
                    return;
                }

                var currentId = slotIndex < currentFormation.Count ? currentFormation[slotIndex] : string.Empty;
                foreach (var item in entries.OrderByDescending(e => e.Level).ThenBy(e => e.Character.FighterName, StringComparer.OrdinalIgnoreCase))
                {
                    var captured = item;
                    var btn = new Button(() => _ = AssignPvpSlotAsync(slotIndex, captured.InstanceId))
                    {
                        tooltip = $"{captured.Character.FighterName} · Lv {captured.Level} · C{captured.Tier}"
                    };
                    btn.AddToClassList("friendly-catalog-tile");
                    btn.EnableInClassList("friendly-selected", string.Equals(currentId, captured.InstanceId, StringComparison.Ordinal));
                    btn.Add(CharacterIconView.Create(captured.Character, 60f, $"Lv {captured.Level}\nC{captured.Tier}"));
                    grid.Add(btn);
                }
            }

            private async Task AssignPvpSlotAsync(int slotIndex, string instanceId)
            {
                if (_busy || _searching || _closed) return;
                var serverProfile = MultiplayerClientHub.Profile.CurrentProfile;
                var useServerSquad = serverProfile != null && serverProfile.OwnedFighters != null && serverProfile.OwnedFighters.Count > 0;
                var baseFormation = useServerSquad
                    ? (serverProfile.SavedPvpFormation ?? new List<string>())
                    : (PlayerInventoryService.Instance?.Snapshot?.formation ?? new List<string>());

                var next = new List<string>(FriendlyMatchSetup.TeamSize);
                for (var i = 0; i < FriendlyMatchSetup.TeamSize; i++)
                    next.Add(i < baseFormation.Count ? (baseFormation[i] ?? string.Empty) : string.Empty);

                if (!string.IsNullOrEmpty(instanceId))
                {
                    var existingIdx = next.FindIndex(id => string.Equals(id, instanceId, StringComparison.Ordinal));
                    if (existingIdx >= 0 && existingIdx != slotIndex)
                        next[existingIdx] = next[slotIndex];
                }
                next[slotIndex] = instanceId ?? string.Empty;

                if (!next.Take(FriendlyMatchSetup.ReservePosition).Any(id => !string.IsNullOrEmpty(id)))
                {
                    _statusLabel.text = "Keep at least 1 active fighter in POS 1–3 for PvP.";
                    return;
                }

                _editingSlotIndex = -1;
                if (!useServerSquad)
                {
                    var inv = PlayerInventoryService.Instance;
                    if (inv != null)
                    {
                        inv.Snapshot.formation = next;
                        inv.SaveCurrent();
                    }
                    RenderOwnedSquad();
                    _statusLabel.text = "Updated local PvP squad.";
                    return;
                }

                _busy = true;
                _statusLabel.text = "Saving PvP squad...";
                try
                {
                    var result = await MultiplayerClientHub.Profile.SavePvpFormationAsync(next, MultiplayerClientHub.Auth.DisplayName);
                    if (_closed) return;
                    _statusLabel.text = result != null && result.Succeeded
                        ? "PvP squad saved."
                        : result?.Error?.Message ?? "Failed to save PvP squad.";
                }
                finally
                {
                    _busy = false;
                    if (!_closed) RenderOwnedSquad();
                }
            }

            private void OnActionClicked()
            {
                if (_busy || _launching) return;
                if (_searching) _ = CancelSearchAsync();
                else _ = StartSearchAsync();
            }

            private async Task StartSearchAsync()
            {
                _busy = true;
                _actionButton.SetEnabled(false);
                _stageDropdown.SetEnabled(false);
                _statusLabel.text = "Joining PvP matchmaking queue...";

                try
                {
                    var serverProfile = MultiplayerClientHub.Profile.CurrentProfile;
                    if (serverProfile == null)
                    {
                        var boot = await MultiplayerClientHub.Profile.BootstrapAsync(forceRefresh: true);
                        serverProfile = boot?.Profile;
                    }
                    var formation = serverProfile?.SavedPvpFormation != null && serverProfile.SavedPvpFormation.Count > 0
                        ? new List<string>(serverProfile.SavedPvpFormation)
                        : new List<string>();
                    var request = new JoinPvpQueueRequest
                    {
                        FormationInstanceIds = formation,
                        DisplayName = MultiplayerClientHub.Auth.DisplayName,
                        StagePreference = FriendlyMatchSetup.StageScenes[Mathf.Clamp(_stageIndex, 0, FriendlyMatchSetup.StageScenes.Length - 1)]
                    };

                    var result = await MultiplayerClientHub.Api.JoinPvpQueueAsync(request);
                    if (_closed) return;

                    if (result == null || !result.Succeeded)
                    {
                        _statusLabel.text = result?.Error?.Message ?? "Failed to enter PvP queue.";
                        _stageDropdown.SetEnabled(true);
                        return;
                    }

                    if (result.Ticket?.Status == MultiplayerConstants.TicketStatusMatched && !string.IsNullOrEmpty(result.Ticket.MatchId))
                    {
                        LaunchMatchedBattle(result.Ticket, result.InitialBattleView);
                        return;
                    }

                    _searching = true;
                    _searchStartedAt = Time.realtimeSinceStartup;
                    _actionButton.text = "Cancel Search";
                    _statusLabel.text = "Searching for an opponent with similar Combat Class...";
                    BeginQueueWatchers();
                }
                finally
                {
                    _busy = false;
                    if (!_closed && !_launching) _actionButton.SetEnabled(true);
                }
            }

            private async Task CancelSearchAsync()
            {
                _busy = true;
                _actionButton.SetEnabled(false);
                StopQueueWatchers();
                try
                {
                    await MultiplayerClientHub.Api.LeavePvpQueueAsync();
                    if (_closed) return;
                    _searching = false;
                    _actionButton.text = "Find PvP Match  ›";
                    _timerLabel.text = "Search cancelled.";
                    _statusLabel.text = string.Empty;
                    _stageDropdown.SetEnabled(true);
                }
                finally
                {
                    _busy = false;
                    if (!_closed) _actionButton.SetEnabled(true);
                }
            }

            private void BeginQueueWatchers()
            {
                StopQueueWatchers();
                var uid = MultiplayerClientHub.Auth.SubjectId;
                _ticketListener = MultiplayerClientHub.Listener.ListenMatchmakingTicket(uid, OnTicketUpdate, err =>
                {
                    if (!_closed && _searching) _statusLabel.text = "Sync warning: " + err;
                });

                _timerSchedule = _overlay.schedule.Execute(() =>
                {
                    if (!_searching || _closed) return;
                    var elapsed = Mathf.FloorToInt(Time.realtimeSinceStartup - _searchStartedAt);
                    _timerLabel.text = $"Searching for opponent... {elapsed / 60:00}:{elapsed % 60:00}";
                }).Every(500);

                var hbMs = (long)(Mathf.Max(5f, MultiplayerClientHub.Config.queueHeartbeatIntervalSeconds) * 1000f);
                _heartbeatSchedule = _overlay.schedule.Execute(() =>
                {
                    if (_searching && !_closed && !_launching)
                        _ = MultiplayerClientHub.Api.HeartbeatPvpQueueAsync();
                }).Every(hbMs);
            }

            private void OnTicketUpdate(MatchmakingTicketView ticket)
            {
                if (_closed || _launching || ticket == null) return;
                if (ticket.Status == MultiplayerConstants.TicketStatusMatched && !string.IsNullOrEmpty(ticket.MatchId))
                {
                    LaunchMatchedBattle(ticket, null);
                }
                else if (ticket.Status == MultiplayerConstants.TicketStatusExpired ||
                         ticket.Status == MultiplayerConstants.TicketStatusCancelled)
                {
                    StopQueueWatchers();
                    _searching = false;
                    _actionButton.text = "Find PvP Match  ›";
                    _stageDropdown.SetEnabled(true);
                    _statusLabel.text = ticket.Status == MultiplayerConstants.TicketStatusExpired
                        ? "Queue ticket expired. Tap Find PvP Match to retry."
                        : "Search cancelled.";
                }
            }

            private void LaunchMatchedBattle(MatchmakingTicketView ticket, BattleView initialView)
            {
                if (_launching) return;
                _launching = true;
                _searching = false;
                StopQueueWatchers();
                _actionButton.SetEnabled(false);
                _statusLabel.text = "Match found vs " + (string.IsNullOrWhiteSpace(ticket.OpponentDisplayName) ? "Opponent" : ticket.OpponentDisplayName) + "! Loading arena...";

                var stage = MultiplayerConstants.NormalizeStageScene(ticket.StageScene) ?? MultiplayerConstants.DefaultStageScene;
                OnlineMatchContext.Prepare(
                    ticket.MatchId,
                    MultiplayerConstants.MatchModePvp,
                    stage,
                    initialView,
                    friendlyRoomCode: null,
                    onExit: FrontEndController.ReturnToPvp);
                ScreenMotion.LoadScene(stage);
            }

            private void StopQueueWatchers()
            {
                _ticketListener?.Dispose();
                _ticketListener = null;
                _timerSchedule?.Pause();
                _timerSchedule = null;
                _heartbeatSchedule?.Pause();
                _heartbeatSchedule = null;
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
                    RefreshAuthLabel();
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
        }
    }
}
