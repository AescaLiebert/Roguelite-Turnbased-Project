using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Studio;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class CoreBattleSceneController
    {
        private bool _battleLab;
        private BattlePlaybackDriver _profilePlayback;
        public bool LabProfilePlaybackActive => _profilePlayback?.LiveActive == true;
        public int LabProfileEffectCount => _profilePlayback?.EffectCount ?? 0;
        public float LabProfileTime => _profilePlayback?.CurrentTime ?? 0;
        public int LabProfileAudioCues => _profilePlayback?.AudioCuesPlayed ?? 0;
        private void InitializeProfilePlayback()
        {
            if (!_battleLab) return;
            var profiles = _fighterViews.Keys.ToDictionary(id=>id,id=>BattleLabContext.VisualFor(id)?.Profile);
            if (!profiles.Values.Any(p=>p!=null)) return;
            var sound=gameObject.AddComponent<AudioSource>(); sound.playOnAwake=false; sound.spatialBlend=0;
            var effects=new GameObject("Lab profile effects"); effects.transform.SetParent(transform,false);
            _profilePlayback=new BattlePlaybackDriver(_fighterViews,profiles,Camera.main,sound,effects.transform,false);
            _stage.ProfilePlayback=_profilePlayback;
        }
        private void LateUpdate() { _profilePlayback?.TickLive(); }
        private bool _labPreviousBackground, _labBackgroundModified;
        private void EnableLabBackgroundSimulation()
        { _labPreviousBackground = Application.runInBackground; _labBackgroundModified = true; Application.runInBackground = true; }
        private void RestoreLabBackgroundSimulation()
        { if (_labBackgroundModified) { Application.runInBackground = _labPreviousBackground; _labBackgroundModified = false; } }
        private readonly List<BattleEvent> _labPresented = new List<BattleEvent>();
        public bool IsBattleLab => _battleLab;
        public BattleState LabSnapshot => _battleLab ? _session?.GetSnapshot() : null;
        public BattleState LabDisplaySnapshot => _battleLab ? _displayState?.Clone() : null;
        public bool LabCanAct => _battleLab && CanPlan;
        public IReadOnlyList<BattleEvent> LabPresentedFacts => _labPresented.Select(e => e.Clone()).ToList();
        public int LabFighterViewCount => _battleLab ? _fighterViews.Count : 0;
        public int LabActiveFloatingText => _battleLab ? _fctPool.ActiveCount : 0;
        public bool LabInspectorOpen => _battleLab && _inspector != null;
        public bool LabPlayCard(string cardId, string targetId, out string error)
        {
            error = null;
            if (!LabCanAct) { error = "Wait for planning, or close the character inspector."; return false; }
            if (_draft?.Actions.Count > 0) { error = "Commit or reset the existing Game View plan first."; return false; }
            var draft = new PlanDraft(_snapshot);
            if (!draft.QueuePlay(cardId, targetId, out error)) return false;
            _draft = draft; _commitPending = true; CommitDraft(); return true;
        }
        public bool LabPassTurn(out string error)
        {
            error = null;
            if (!LabCanAct || _draft?.Actions.Count > 0) { error = "Wait for planning and commit/reset any queued cards first."; return false; }
            _draft = new PlanDraft(_snapshot); _commitPending = true; CommitDraft(); return true;
        }
        public bool LabInspect(string fighterId)
        {
            if (!LabCanAct || (_snapshot.Player.FindFighter(fighterId) ?? _snapshot.Opponent.FindFighter(fighterId)) == null) return false;
            OpenFighterInspector(fighterId); return true;
        }
        private void RecordLabPresented(BattleEvent item)
        {
            if (!_battleLab) return;
            _labPresented.Add(item.Clone());
            if (_labPresented.Count > 512) _labPresented.RemoveAt(0);
            _labStatisticsDirty |= _labStatistics.Record(item) || item.Kind == BattleEventKind.FighterDefeated || item.Kind == BattleEventKind.ReserveEntered || item.Kind == BattleEventKind.FighterRevived;
        }

        private readonly BattleLabStatistics _labStatistics = new BattleLabStatistics();
        private static readonly string[] LabMetricLabels = { "Damage Dealt", "Recovery", "Damage Received", "Shield Absorbed" };
        private BattleLabMetric _labMetric;
        private VisualElement _labStatisticsOverlay, _labStatisticsTeams;
        private Button _labStatisticsLive, _labStatisticsResult, _labStatisticsClose;
        private Button[] _labMetricButtons;
        private bool _labStatisticsDirty;
        private bool LabStatisticsOpen => _labStatisticsOverlay?.style.display.value == DisplayStyle.Flex;

        private void BindLabControls()
        {
            var root = battleDocument?.rootVisualElement;
            if (root == null) return;
            var friendlyMatch = BattleLabContext.IsFriendlyMatch;
            var exit = root.Q<Button>("surrender-button"); if (exit != null) exit.text = friendlyMatch ? "Exit Match" : "Exit lab";
            var result = root.Q<Button>("result-continue"); if (result != null) result.text = friendlyMatch ? "Back to Setup" : "Exit lab";
            _labStatisticsLive = new Button(ToggleLabStatistics) { text = "Statistics", name = "battle-lab-controls" };
            _labStatisticsLive.AddToClassList("abandon-run-button");
            _topRightControls?.Insert(exit == null ? 0 : _topRightControls.IndexOf(exit), _labStatisticsLive);
            _labStatisticsResult = new Button(ToggleLabStatistics) { text = "Statistics", name = "result-statistics" };
            _labStatisticsResult.AddToClassList("result-continue");
            _resultPanel?.Insert(result == null ? _resultPanel.childCount : _resultPanel.IndexOf(result), _labStatisticsResult);
            if (friendlyMatch && _resultPanel != null)
            {
                var rematch = new Button(BattleLabContext.Restart) { text = "Rematch", name = "result-rematch" };
                rematch.AddToClassList("result-continue");
                _resultPanel.Insert(result == null ? _resultPanel.childCount : _resultPanel.IndexOf(result), rematch);
            }

            _labStatisticsOverlay = new VisualElement { name = "battle-lab-statistics" };
            _labStatisticsOverlay.AddToClassList("lab-statistics-overlay");
            _labStatisticsOverlay.style.display = DisplayStyle.None;
            (root.Q("battle-card-root") ?? root).Add(_labStatisticsOverlay);
            var panel = new VisualElement(); panel.AddToClassList("lab-statistics-panel"); _labStatisticsOverlay.Add(panel);
            var header = new VisualElement(); header.AddToClassList("lab-statistics-header"); panel.Add(header);
            header.Add(new Label("Team contribution"));
            _labStatisticsClose = new Button(ToggleLabStatistics) { text = "Close" };
            header.Add(_labStatisticsClose);
            var metrics = new VisualElement(); metrics.AddToClassList("lab-statistics-metrics"); panel.Add(metrics);
            _labMetricButtons = new Button[LabMetricLabels.Length];
            for (var i = 0; i < LabMetricLabels.Length; i++)
            {
                var metric = (BattleLabMetric)i;
                var button = new Button(() => { _labMetric = metric; RefreshLabStatistics(); }) { text = LabMetricLabels[i], name = "lab-statistics-" + metric };
                _labMetricButtons[i] = button;
                metrics.Add(button);
            }
            var scroll = new ScrollView(); scroll.AddToClassList("lab-statistics-scroll"); panel.Add(scroll);
            _labStatisticsTeams = new VisualElement(); _labStatisticsTeams.AddToClassList("lab-statistics-teams"); scroll.Add(_labStatisticsTeams);
            _labStatisticsOverlay.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Escape) return;
                ToggleLabStatistics(); e.StopPropagation();
            });
            _labStatisticsOverlay.schedule.Execute(() =>
            {
                if (LabStatisticsOpen && _labStatisticsDirty) RefreshLabStatistics();
            }).Every(150);
        }

        private void ToggleLabStatistics()
        {
            if (_snapshot == null || _inspector != null) return;
            if (LabStatisticsOpen)
            {
                _labStatisticsOverlay.style.display = DisplayStyle.None;
                (PresentationPhase == BattlePresentationPhase.Complete ? _labStatisticsResult : _labStatisticsLive)?.Focus();
            }
            else
            {
                RefreshLabStatistics();
                _labStatisticsOverlay.style.display = DisplayStyle.Flex;
                _labStatisticsOverlay.BringToFront();
                _labStatisticsClose.Focus();
            }
            SetControls(CanPlan);
            UpdateTargetVisual();
        }

        private void CompleteLabStatistics()
        {
            if (!_battleLab || _session == null) return;
            foreach (var fact in _session.GetEventsAfter(_labStatistics.LastEventId)) _labStatistics.Record(fact);
            _labStatisticsDirty = true;
            if (LabStatisticsOpen)
            {
                _labStatisticsOverlay.BringToFront();
                RefreshLabStatistics();
            }
        }

        private void RefreshLabStatistics()
        {
            var state = PresentationPhase == BattlePresentationPhase.Complete ? _snapshot : _displayState ?? _snapshot;
            if (state == null) return;
            _labStatisticsDirty = false;
            for (var i = 0; i < _labMetricButtons.Length; i++)
                _labMetricButtons[i].EnableInClassList("lab-statistics-selected", i == (int)_labMetric);
            _labStatisticsTeams.Clear();
            DrawLabStatisticsTeam(state.Player, "Allies");
            DrawLabStatisticsTeam(state.Opponent, "Enemies");
        }

        private void DrawLabStatisticsTeam(BattleTeamState team, string label)
        {
            var column = new VisualElement(); column.AddToClassList("lab-statistics-team"); _labStatisticsTeams.Add(column);
            column.EnableInClassList("lab-statistics-enemies", team.Side == TeamSide.Opponent);
            var rows = team.Fighters.Select(fighter => (fighter, value: _labStatistics.Get(fighter.Id, _labMetric)))
                .OrderByDescending(row => row.value).ThenBy(row => row.fighter.TeamIndex).ToList();
            var total = rows.Sum(row => row.value);
            var title = new Label($"{label} · {total:N0}"); title.AddToClassList("lab-statistics-team-title"); column.Add(title);
            foreach (var (fighter, value) in rows)
            {
                var share = total == 0 ? 0 : (float)(100d * value / total);
                var row = new VisualElement(); row.AddToClassList("lab-statistics-row"); column.Add(row);
                row.name = "lab-statistics-fighter-" + fighter.Id;
                var character = CharacterIconView.FindCharacter(fighter.Definition.Id);
                row.tooltip = character?.FighterName ?? fighter.Definition.DisplayName;
                var icon = CharacterIconView.Create(character, 50); row.Add(icon);
                if (!fighter.IsAlive) icon.AddToClassList("lab-statistics-defeated");
                var values = new VisualElement(); values.AddToClassList("lab-statistics-values"); row.Add(values);
                var line = new VisualElement(); line.AddToClassList("lab-statistics-line"); values.Add(line);
                line.Add(new Label(value.ToString("N0")) { name = "amount" });
                line.Add(new Label(share.ToString("0.0") + "%") { name = "share" });
                var track = new VisualElement(); track.AddToClassList("lab-statistics-track"); values.Add(track);
                var bar = new VisualElement(); bar.AddToClassList("lab-statistics-bar"); track.Add(bar);
                bar.style.width = Length.Percent(share);
            }
        }
    }
}

