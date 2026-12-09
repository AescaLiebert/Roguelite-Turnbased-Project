using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Meta;
using FightingAllstar.Core.Meta;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation.Route;
using FightingAllstar.Services.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Loadout
{
    /// <summary>
    /// Flex-positioned right slide-in Team META Tierlist & live Character Team Suggestion drawer.
    /// Automatically syncs to the 4 formation slots and filters the isolated (Series/Phase/Sub-Phase) dataset.
    /// </summary>
    public sealed class TeamMetaDrawerView : IDisposable
    {
        private const int SlideDurationMs = 220;
        private const float DefaultDrawerWidth = 440f;
        private const float CompactDrawerWidth = 390f;

        private readonly VisualElement _root;
        private readonly VisualElement _drawer;
        private readonly Button _toggleButton;
        private readonly Label _contextLabel;
        private readonly Label _provenanceLabel;
        private readonly VisualElement _filterChips;
        private readonly Button _modeMatchButton;
        private readonly Button _modeAllButton;
        private readonly Button _ownedOnlyButton;
        private readonly VisualElement _loadingState;
        private readonly VisualElement _emptyState;
        private readonly Label _emptyCopy;
        private readonly Button _showAllButton;
        private readonly ScrollView _listScroll;
        private readonly VisualElement _listContainer;
        private readonly Action<IReadOnlyList<string>> _applyTeamCallback;

        private DungeonProfile _profile;
        private string _loadedBucketKey;
        private TeamMetaSnapshot _snapshot;
        private CharacterObject[] _currentSlots = new CharacterObject[4];
        private TeamSuggestionFilterMode _filterMode = TeamSuggestionFilterMode.MatchFormation;
        private bool _ownedOnly;
        private bool _isLoading;
        private bool _disposed;
        private CancellationTokenSource _fetchCts;
        private IVisualElementScheduledItem _slideAnim;
        private Dictionary<string, CharacterObject> _catalogById;

        public bool IsOpen { get; private set; }

        public TeamMetaDrawerView(VisualElement root, Action<IReadOnlyList<string>> applyTeamCallback)
        {
            _root = root;
            _applyTeamCallback = applyTeamCallback;
            _drawer = root?.Q("meta-suggestion-drawer");
            _toggleButton = root?.Q<Button>("toggle-team-suggestions");
            _contextLabel = root?.Q<Label>("meta-drawer-context");
            _provenanceLabel = root?.Q<Label>("meta-drawer-provenance");
            _filterChips = root?.Q("meta-filter-chips");
            _modeMatchButton = root?.Q<Button>("meta-mode-match");
            _modeAllButton = root?.Q<Button>("meta-mode-all");
            _ownedOnlyButton = root?.Q<Button>("meta-owned-only");
            _loadingState = root?.Q("meta-loading-state");
            _emptyState = root?.Q("meta-empty-state");
            _emptyCopy = root?.Q<Label>("meta-empty-copy");
            _showAllButton = root?.Q<Button>("meta-show-all-button");
            _listScroll = root?.Q<ScrollView>("meta-list-scroll");
            _listContainer = root?.Q("meta-list-container");

            if (_toggleButton != null) _toggleButton.clicked += Toggle;
            var closeButton = root?.Q<Button>("meta-drawer-close");
            if (closeButton != null) closeButton.clicked += Close;
            if (_modeMatchButton != null) _modeMatchButton.clicked += () => SetFilterMode(TeamSuggestionFilterMode.MatchFormation);
            if (_modeAllButton != null) _modeAllButton.clicked += () => SetFilterMode(TeamSuggestionFilterMode.AllMeta);
            if (_ownedOnlyButton != null) _ownedOnlyButton.clicked += ToggleOwnedOnly;
            if (_showAllButton != null) _showAllButton.clicked += () => SetFilterMode(TeamSuggestionFilterMode.AllMeta);

            if (_drawer != null) _drawer.style.display = DisplayStyle.None;
            UpdateControlVisuals();
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (_disposed || _drawer == null || IsOpen) return;
            IsOpen = true;
            _toggleButton?.EnableInClassList("drawer-open", true);
            AnimateDrawer(open: true);
            EnsureSnapshotLoaded();
            Render();
        }

        public void Close()
        {
            if (_disposed || _drawer == null || !IsOpen) return;
            IsOpen = false;
            _toggleButton?.EnableInClassList("drawer-open", false);
            AnimateDrawer(open: false);
        }

        public void UpdateFromFormation(DungeonProfile profile, IReadOnlyList<CharacterObject> slots)
        {
            if (_disposed) return;
            _profile = profile;
            for (var i = 0; i < 4; i++)
                _currentSlots[i] = slots != null && i < slots.Count ? slots[i] : null;

            UpdateContextHeader();

            var nextBucketKey = ResolveBucketKey();
            if (!string.Equals(_loadedBucketKey, nextBucketKey, StringComparison.Ordinal))
            {
                _snapshot = null;
                if (IsOpen) EnsureSnapshotLoaded();
            }

            if (IsOpen) Render();
        }

        public void Dispose()
        {
            _disposed = true;
            _slideAnim?.Pause();
            _slideAnim = null;
            CancelFetch();
        }

        private void SetFilterMode(TeamSuggestionFilterMode mode)
        {
            _filterMode = mode;
            UpdateControlVisuals();
            if (IsOpen) Render();
        }

        private void ToggleOwnedOnly()
        {
            _ownedOnly = !_ownedOnly;
            UpdateControlVisuals();
            if (IsOpen) Render();
        }

        private void UpdateControlVisuals()
        {
            _modeMatchButton?.EnableInClassList("active", _filterMode == TeamSuggestionFilterMode.MatchFormation);
            _modeAllButton?.EnableInClassList("active", _filterMode == TeamSuggestionFilterMode.AllMeta);
            _ownedOnlyButton?.EnableInClassList("active", _ownedOnly);
        }

        private string ResolveBucketKey()
        {
            var version = string.IsNullOrWhiteSpace(DungeonFlowContext.ContentVersion)
                ? TeamMetaKeyRules.DefaultContentVersion
                : DungeonFlowContext.ContentVersion;
            return TeamMetaKeyRules.BuildBucketKey(_profile, version);
        }

        private void UpdateContextHeader()
        {
            if (_contextLabel == null) return;
            if (_profile == null)
            {
                _contextLabel.text = "OPEN CIRCUIT · UNFILTERED";
                return;
            }

            var series = DungeonProfile.SeriesDisplayName(_profile.SeriesId);
            if (_profile.Phase >= 1 && _profile.Phase <= DungeonProfile.PhaseNames.Length &&
                _profile.SubPhase >= 0 && _profile.SubPhase < DungeonProfile.SubPhaseNames.Length)
            {
                var modeSuffix = _profile.Mode == DungeonMode.SeriesChallengeBoss ? " · BOSS" : string.Empty;
                _contextLabel.text = series + " · " + DungeonProfile.PhaseNames[_profile.Phase - 1] + " / " +
                    DungeonProfile.SubPhaseNames[_profile.SubPhase] + modeSuffix;
            }
            else
            {
                _contextLabel.text = _profile.DisplayName;
            }
        }

        private void EnsureSnapshotLoaded()
        {
            var bucketKey = ResolveBucketKey();
            if (string.Equals(_loadedBucketKey, bucketKey, StringComparison.Ordinal) && (_snapshot != null || _isLoading))
                return;

            CancelFetch();
            _loadedBucketKey = bucketKey;
            _snapshot = null;
            _isLoading = true;
            _fetchCts = new CancellationTokenSource();
            var ct = _fetchCts.Token;
            _ = LoadBucketAsync(bucketKey, ct);
        }

        private async Task LoadBucketAsync(string bucketKey, CancellationToken ct)
        {
            try
            {
                var loaded = await TeamMetaService.Instance.GetByBucketKeyAsync(bucketKey, ct);
                if (_disposed || ct.IsCancellationRequested || !string.Equals(_loadedBucketKey, bucketKey, StringComparison.Ordinal))
                    return;
                _snapshot = loaded;
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                    Debug.LogWarning("[TeamMeta] Error loading tierlist " + bucketKey + ": " + ex.Message);
                _snapshot = new TeamMetaSnapshot { BucketKey = bucketKey, Status = MetaBucketStatus.NotEnoughData };
            }
            finally
            {
                if (!_disposed && string.Equals(_loadedBucketKey, bucketKey, StringComparison.Ordinal))
                {
                    _isLoading = false;
                    if (IsOpen) Render();
                }
            }
        }

        private void CancelFetch()
        {
            if (_fetchCts == null) return;
            try { _fetchCts.Cancel(); } catch { }
            _fetchCts.Dispose();
            _fetchCts = null;
        }

        private void AnimateDrawer(bool open)
        {
            if (_drawer == null) return;
            _slideAnim?.Pause();
            _slideAnim = null;

            var isNarrow = _root != null && _root.ClassListContains("narrow-layout");
            if (isNarrow)
            {
                _drawer.style.width = StyleKeyword.Null;
                _drawer.style.opacity = 1f;
                _drawer.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                return;
            }

            var targetWidth = _root != null && _root.ClassListContains("compact-layout")
                ? CompactDrawerWidth
                : DefaultDrawerWidth;

            if (open)
            {
                _drawer.style.display = DisplayStyle.Flex;
                var startWidth = float.IsNaN(_drawer.resolvedStyle.width) ? 0f : Mathf.Clamp(_drawer.resolvedStyle.width, 0f, targetWidth);
                _drawer.style.width = startWidth;
                _drawer.style.opacity = 0f;
                _slideAnim = ScreenMotion.Animate(_drawer, SlideDurationMs, progress =>
                {
                    var eased = ScreenMotion.EaseOut(progress);
                    _drawer.style.width = Mathf.Lerp(startWidth, targetWidth, eased);
                    _drawer.style.opacity = eased;
                }, () =>
                {
                    _drawer.style.width = StyleKeyword.Null;
                    _drawer.style.opacity = 1f;
                    _slideAnim = null;
                });
            }
            else
            {
                var startWidth = float.IsNaN(_drawer.resolvedStyle.width) || _drawer.resolvedStyle.width <= 0f
                    ? targetWidth
                    : _drawer.resolvedStyle.width;
                _slideAnim = ScreenMotion.Animate(_drawer, SlideDurationMs - 40, progress =>
                {
                    var eased = ScreenMotion.EaseOut(progress);
                    _drawer.style.width = Mathf.Lerp(startWidth, 0f, eased);
                    _drawer.style.opacity = 1f - eased;
                }, () =>
                {
                    _drawer.style.display = DisplayStyle.None;
                    _drawer.style.width = StyleKeyword.Null;
                    _drawer.style.opacity = 1f;
                    _slideAnim = null;
                });
            }
        }

        private void Render()
        {
            if (_disposed || _drawer == null) return;

            UpdateContextHeader();
            RenderFilterChips();

            if (_isLoading)
            {
                SetVisible(_loadingState, true);
                SetVisible(_emptyState, false);
                SetVisible(_listScroll, false);
                return;
            }

            SetVisible(_loadingState, false);

            var ownedIds = BuildOwnedSet();
            var defeatedIds = BuildDefeatedSet();
            var eligibleIds = BuildEligibleSet();
            var slottedIds = new string[4];
            var slottedSet = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < 4; i++)
            {
                var id = _currentSlots[i]?.DefinitionId;
                slottedIds[i] = id;
                if (!string.IsNullOrEmpty(id)) slottedSet.Add(id);
            }

            var result = TeamSuggestionFilter.Filter(_snapshot, new TeamSuggestionQuery
            {
                SlottedFighterIds = slottedIds,
                Mode = _filterMode,
                RoleMatch = TeamSuggestionRoleMatch.FlexibleSetMatch,
                OwnedOnly = _ownedOnly,
                DeduplicateSameFourRoster = true,
                MaxVariantsPerActiveCore = 1,
                MaxTeamsPerCharacter = 10,
                MaxFilteredResults = 10,
                MaxAllMetaResults = 30,
                OwnedFighterIds = ownedIds,
                DefeatedFighterIds = defeatedIds,
                EligibleFighterIds = eligibleIds
            });

            if (_provenanceLabel != null)
            {
                _provenanceLabel.text = result.BucketStatus == MetaBucketStatus.AiSeededOnly
                    ? "AI Benchmarked · Player usage collecting · Phase isolated"
                    : "Data sourced from active players & AI evaluation · Phase isolated";
            }

            if (!result.HasEnoughData)
            {
                SetVisible(_listScroll, false);
                SetVisible(_emptyState, true);

                if (result.IsBucketEmpty)
                {
                    if (_emptyCopy != null)
                        _emptyCopy.text = "This Phase/Sub-Phase tierlist is collecting player usage and AI evaluations. Previous phase data is not carried over.";
                    SetVisible(_showAllButton, false);
                }
                else
                {
                    if (_emptyCopy != null)
                        _emptyCopy.text = _ownedOnly
                            ? "No recorded META teams match your current formation and owned-only filter."
                            : "No recorded META teams match all slotted fighters in this phase yet.";
                    SetVisible(_showAllButton, _filterMode == TeamSuggestionFilterMode.MatchFormation && !_ownedOnly);
                }
                return;
            }

            SetVisible(_emptyState, false);
            SetVisible(_listScroll, true);

            _listContainer.Clear();
            foreach (var match in result.Matches)
                _listContainer.Add(CreateTeamCard(match, slottedSet, ownedIds, defeatedIds, result.BucketStatus));
        }

        private void RenderFilterChips()
        {
            if (_filterChips == null) return;
            _filterChips.Clear();

            var slotted = _currentSlots.Where(c => c != null).ToList();
            if (_filterMode == TeamSuggestionFilterMode.AllMeta || slotted.Count == 0)
            {
                var chip = new VisualElement();
                chip.AddToClassList("meta-filter-chip");
                chip.AddToClassList("unfiltered");
                chip.Add(new Label(slotted.Count == 0
                    ? "All META Teams (Unfiltered Tierlist)"
                    : "Viewing Unfiltered Phase Tierlist"));
                _filterChips.Add(chip);
                return;
            }

            foreach (var fighter in slotted)
            {
                var chip = new VisualElement();
                chip.AddToClassList("meta-filter-chip");
                chip.Add(new Label(fighter.FighterName));
                _filterChips.Add(chip);
            }
        }

        private VisualElement CreateTeamCard(
            TeamSuggestionMatch match,
            HashSet<string> slottedSet,
            HashSet<string> ownedIds,
            HashSet<string> defeatedIds,
            MetaBucketStatus bucketStatus)
        {
            var entry = match.Entry;
            var card = new VisualElement();
            card.AddToClassList("meta-team-card");

            // Top row: Rank, Tier pill, Archetype, Genshin-style semantic badge
            var top = new VisualElement();
            top.AddToClassList("meta-card-top");

            var rank = new Label("#" + entry.Rank);
            rank.AddToClassList("meta-rank-label");
            rank.AddToClassList("heavy");
            top.Add(rank);

            var trend = CreateTrendBadge(entry);
            if (trend != null) top.Add(trend);

            var tier = new Label(FormatTier(entry.Tier));
            tier.AddToClassList("meta-tier-pill");
            tier.AddToClassList(TierClass(entry.Tier));
            tier.AddToClassList("heavy");
            top.Add(tier);

            var archetype = new Label(string.IsNullOrWhiteSpace(entry.DisplayArchetype)
                ? "META Formation"
                : entry.DisplayArchetype);
            archetype.AddToClassList("meta-archetype-label");
            top.Add(archetype);

            if (entry.Badges != null && entry.Badges.Contains(MetaBadgeIds.HighUsage))
            {
                var pill = new Label("High Usage Rate");
                pill.AddToClassList("meta-semantic-pill");
                pill.AddToClassList("pill-usage");
                top.Add(pill);
            }
            else if (entry.Badges != null && entry.Badges.Contains(MetaBadgeIds.TopWinRate))
            {
                var pill = new Label("Top Win Rate");
                pill.AddToClassList("meta-semantic-pill");
                pill.AddToClassList("pill-winrate");
                top.Add(pill);
            }

            card.Add(top);

            // Middle row: 3 Active portraits + hairline divider + 1 Reserve (SUB) portrait
            var portraits = new VisualElement();
            portraits.AddToClassList("meta-portraits-row");
            for (var i = 0; i < 4; i++)
            {
                if (i == 3)
                {
                    var divider = new VisualElement();
                    divider.AddToClassList("meta-portrait-divider");
                    portraits.Add(divider);
                }

                var defId = entry.RecommendedSlots[i];
                var character = FindCharacter(defId);
                var isMatched = slottedSet.Contains(defId);
                var isOwned = ownedIds == null || ownedIds.Contains(defId);
                var isDefeated = defeatedIds != null && defeatedIds.Contains(defId);

                var slotBox = new VisualElement();
                slotBox.AddToClassList("meta-portrait-slot");
                if (i == 3) slotBox.AddToClassList("reserve-slot");
                if (isMatched) slotBox.AddToClassList("matched");
                if (!isOwned) slotBox.AddToClassList("unowned");
                if (isDefeated) slotBox.AddToClassList("defeated");

                if (character != null)
                {
                    slotBox.Add(CharacterIconView.CreateFilling(character, i == 3 ? "SUB" : null));
                    var statusSuffix = isDefeated ? " (Defeated)" : !isOwned ? " (Not Owned)" : isMatched ? " (In Formation)" : string.Empty;
                    slotBox.tooltip = character.FighterName + (i == 3 ? " · Reserve" : " · Active " + (i + 1)) + statusSuffix;
                }
                else
                {
                    var fallback = new VisualElement();
                    fallback.AddToClassList("meta-portrait-fallback");
                    fallback.Add(new Label(ShortId(defId)));
                    slotBox.Add(fallback);
                    slotBox.tooltip = defId;
                }

                if (!isOwned)
                {
                    var lockTag = new Label("LOCK");
                    lockTag.AddToClassList("meta-portrait-tag");
                    slotBox.Add(lockTag);
                }

                portraits.Add(slotBox);
            }
            card.Add(portraits);

            // Footer: Use Rate, AI Win Rate, Composite Score, and Apply action
            var footer = new VisualElement();
            footer.AddToClassList("meta-card-footer");

            var metrics = new VisualElement();
            metrics.AddToClassList("meta-metrics-row");
            metrics.Add(CreateMetric("USE RATE", bucketStatus == MetaBucketStatus.AiSeededOnly ? "—" : FormatBpPercent(entry.UseRateBp), "userate"));
            metrics.Add(CreateMetric("AI WIN RATE", FormatBpPercent(entry.AiWinRateBp), "winrate"));
            metrics.Add(CreateMetric("SCORE", (entry.CompositeScoreBp / 100.0).ToString("F1"), null));
            footer.Add(metrics);

            var applyBtn = new Button(() => _applyTeamCallback?.Invoke(entry.RecommendedSlots));
            applyBtn.AddToClassList("meta-apply-button");
            if (match.CanQuickApply)
            {
                applyBtn.text = "APPLY  ›";
                applyBtn.tooltip = "Assign all 4 fighters in recommended positions.";
            }
            else if (match.OwnedMemberCount > 0 && match.OwnedMemberCount - match.DefeatedMemberCount > 0)
            {
                applyBtn.text = "FILL " + Math.Max(0, match.OwnedMemberCount - match.DefeatedMemberCount) + "/4";
                applyBtn.AddToClassList("partial");
                applyBtn.tooltip = "Assigns available owned fighters from this META team. Missing or defeated slots remain unchanged.";
            }
            else
            {
                applyBtn.text = "UNAVAILABLE";
                applyBtn.AddToClassList("partial");
                applyBtn.SetEnabled(false);
                applyBtn.tooltip = "None of these fighters are currently owned and alive for this run.";
            }

            footer.Add(applyBtn);
            card.Add(footer);
            return card;
        }

        private static VisualElement CreateTrendBadge(TeamMetaEntry entry)
        {
            if (entry == null) return null;
            if (entry.IsNewInPhase)
            {
                var label = new Label("NEW");
                label.AddToClassList("meta-trend-badge");
                label.AddToClassList("trend-new");
                label.tooltip = "New team entering this Phase/Sub-Phase tierlist.";
                return label;
            }
            if (entry.PreviousRank <= 0) return null;

            var delta = entry.PreviousRank - entry.Rank;
            var badge = new Label(delta > 0 ? "▲" + delta : delta < 0 ? "▼" + Math.Abs(delta) : "—");
            badge.AddToClassList("meta-trend-badge");
            badge.AddToClassList(delta > 0 ? "trend-up" : delta < 0 ? "trend-down" : "trend-steady");
            badge.tooltip = delta > 0
                ? "Rose " + delta + " rank(s) from #" + entry.PreviousRank + " in the previous sub-phase."
                : delta < 0
                    ? "Dropped " + Math.Abs(delta) + " rank(s) from #" + entry.PreviousRank + " in the previous sub-phase."
                    : "Holding rank #" + entry.Rank + " from the previous sub-phase.";
            return badge;
        }

        private static VisualElement CreateMetric(string label, string value, string valueClass)
        {
            var block = new VisualElement();
            block.AddToClassList("meta-metric-block");
            var l = new Label(label);
            l.AddToClassList("meta-metric-label");
            var v = new Label(value);
            v.AddToClassList("meta-metric-value");
            if (!string.IsNullOrEmpty(valueClass)) v.AddToClassList(valueClass);
            block.Add(l);
            block.Add(v);
            return block;
        }

        private CharacterObject FindCharacter(string definitionId)
        {
            if (string.IsNullOrEmpty(definitionId)) return null;
            if (_catalogById == null)
            {
                _catalogById = new Dictionary<string, CharacterObject>(StringComparer.Ordinal);
                var all = PlayerInventoryService.Instance?.GetCatalog() ?? CharacterObjectRegistrySO.LoadAll();
                if (all != null)
                {
                    foreach (var c in all)
                        if (c != null && !string.IsNullOrEmpty(c.DefinitionId) && !_catalogById.ContainsKey(c.DefinitionId))
                            _catalogById.Add(c.DefinitionId, c);
                }
            }
            return _catalogById.TryGetValue(definitionId, out var found) ? found : null;
        }

        private static HashSet<string> BuildOwnedSet()
        {
            var owned = PlayerInventoryService.Instance?.GetOwnedDefinitions();
            if (owned == null) return null;
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var c in owned)
                if (c != null && c.RuntimeReady && !string.IsNullOrEmpty(c.DefinitionId))
                    set.Add(c.DefinitionId);
            return set;
        }

        private static HashSet<string> BuildDefeatedSet()
        {
            var roster = DungeonFlowContext.ActiveRun?.Roster;
            if (roster == null || roster.Count == 0) return null;
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in roster)
                if (f != null && (f.IsDefeated || f.CurrentHealth <= 0) && !string.IsNullOrEmpty(f.DefinitionId))
                    set.Add(f.DefinitionId);
            return set;
        }

        private HashSet<string> BuildEligibleSet()
        {
            if (_profile == null) return null;
            var catalog = PlayerInventoryService.Instance?.GetCatalog() ?? CharacterObjectRegistrySO.LoadAll();
            if (catalog == null) return null;
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var c in catalog)
                if (c != null && c.RuntimeReady && DungeonFlowContext.IsCharacterEligible(_profile, c))
                    set.Add(c.DefinitionId);
            return set;
        }

        private static void SetVisible(VisualElement element, bool visible)
        {
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static string FormatBpPercent(int bp) => (bp / 100.0).ToString("F1") + "%";

        private static string FormatTier(MetaTier tier) => tier switch
        {
            MetaTier.SPlus => "S+",
            MetaTier.S => "S",
            MetaTier.A => "A",
            MetaTier.B => "B",
            MetaTier.C => "C",
            _ => "—"
        };

        private static string TierClass(MetaTier tier) => tier switch
        {
            MetaTier.SPlus => "tier-splus",
            MetaTier.S => "tier-s",
            MetaTier.A => "tier-a",
            MetaTier.B => "tier-b",
            _ => "tier-c"
        };

        private static string ShortId(string defId)
        {
            if (string.IsNullOrEmpty(defId)) return "?";
            var dot = defId.LastIndexOf('.');
            return dot >= 0 && dot + 1 < defId.Length ? defId.Substring(dot + 1) : defId;
        }
    }
}
