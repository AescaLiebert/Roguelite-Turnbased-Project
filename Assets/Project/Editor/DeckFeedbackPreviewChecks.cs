using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using TMPro;

namespace FightingAllstar.EditorTools
{
    /// <summary>Disposable live HUD fixture. Uses a separate local session and never writes a run save.</summary>
    [InitializeOnLoad]
    public static class DeckFeedbackPreviewChecks
    {
        private const string Running = "DeckFeedbackChecks.Running";
        private const string DetailScope = "DeckFeedbackChecks.DetailScope";
        private const string EnemyRealignScope = "DeckFeedbackChecks.EnemyRealignScope";
        private static bool DetailsOnly => SessionState.GetBool(DetailScope, false);
        private static bool EnemyRealignOnly => SessionState.GetBool(EnemyRealignScope, false);
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int _step;
        private static double _at;
        private static double _deadline;
        private static Button _held;
        private static Vector2 _destination;
        private static Vector2 _heldOrigin;
        private static BattleCharacterInspector _inspector;
        private static int _pointer;
        private static float _initialSpacing;
        private static int _drawSamples;
        private static bool _bothRushed;
        private static bool _mergeFlashed;
        private static string _impactSamples;
        private static BattleState _fixture;
        private static BattleEvent _draw;
        private static List<BattleEvent> _enemyEvents;
        private static bool _enemyActionFinished;
        private static bool _enemyMergeStaged;
        private static bool _enemyRankTwoCollision;
        private static bool _enemyRankThreeCollision;
        private static bool _background;
        private static bool _backgroundCaptured;
        private static int _assertions;

        static DeckFeedbackPreviewChecks() { EditorApplication.update += Tick; }

        [MenuItem("Fighting Allstar/Validation/Deck Feedback")]
        public static void Run()
        {
            SessionState.SetBool(DetailScope, false);
            SessionState.SetBool(EnemyRealignScope, false);
            Begin();
        }

        [MenuItem("Fighting Allstar/Validation/Skill Details and First Hold")]
        public static void RunDetails()
        {
            SessionState.SetBool(DetailScope, true);
            SessionState.SetBool(EnemyRealignScope, false);
            Begin();
        }

        [MenuItem("Fighting Allstar/Validation/Enemy Deck Realign")]
        public static void RunEnemyRealign()
        {
            SessionState.SetBool(DetailScope, false);
            SessionState.SetBool(EnemyRealignScope, true);
            Begin();
        }

        private static void Begin()
        {
            SessionState.SetBool(Running, true);
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            _step = 0; _assertions = 0; _backgroundCaptured = false; _deadline = EditorApplication.timeSinceStartup + 90;
        }

        private static object Get(CoreBattleSceneController c, string name) => c.GetType().GetField(name, Private).GetValue(c);
        private static void Set(CoreBattleSceneController c, string name, object value) => c.GetType().GetField(name, Private).SetValue(c, value);
        private static object Call(CoreBattleSceneController c, string name, params object[] args) => c.GetType().GetMethod(name, Private).Invoke(c, args);
        private static void Check(bool passed, string message) { _assertions++; if (!passed) throw new InvalidOperationException(message); }
        private static void Next(int step, double delay = .15) { _step = step; _at = EditorApplication.timeSinceStartup + delay; }
        private static CardState Card(string id, FighterState owner, int slot) => new CardState { Id = id,
            OwnerFighterId = owner.Id, SkillId = owner.Definition.Skills[slot - 1].Id, Rank = 1, Kind = CardKind.Skill,
            Category = CardCategory.Attack, EffectCategory = CardCategory.Attack };

        private static void Capture(string name)
        {
            var folder = Path.GetFullPath(DetailsOnly ? "Logs/SkillDetailsEvidence" : "Logs/DeckFeedbackEvidence");
            Directory.CreateDirectory(folder);
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
        }

        private static void Drag(VisualElement hand)
        {
            _held = hand.Q<VisualElement>("Card fixture-a").Q<Button>("card-button");
            var start = _held.worldBound.center;
            _destination = hand.Q<VisualElement>("Card fixture-b").Q<Button>("card-button").worldBound.center;
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = start, button = 0 }))
            { _pointer = down.pointerId; down.target = _held; _held.SendEvent(down); }
            using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, mousePosition = _destination, button = 0 }))
            { move.target = _held; _held.SendEvent(move); }
        }

        private static IEnumerator ObserveMerge(CoreBattleSceneController c)
        {
            _bothRushed = _mergeFlashed = false;
            _impactSamples = "";
            var views = (Dictionary<string, VisualElement>)Get(c, "_handCardViews");
            var root = ((UIDocument)Get(c, "battleDocument")).rootVisualElement;
            while ((bool)Get(c, "_isAnimatingCards"))
            {
                if (views.TryGetValue("fixture-a", out var a) && views.TryGetValue("fixture-b", out var b) &&
                    a.ClassListContains("merge-colliding") && b.ClassListContains("merge-colliding"))
                {
                    var ax = a.resolvedStyle.translate.x;
                    var bx = b.resolvedStyle.translate.x;
                    if (Mathf.Abs(ax) > 2 && Mathf.Abs(bx) > 2 && Mathf.Sign(ax) != Mathf.Sign(bx)) _bothRushed = true;
                }
                var impact = root.Q("merge-impact");
                if (impact != null) _impactSamples += impact.resolvedStyle.backgroundColor + "/" + impact.resolvedStyle.opacity + "; ";
                if (!_mergeFlashed && impact != null && impact.resolvedStyle.opacity > .5f &&
                    impact.resolvedStyle.backgroundColor.r > .99f && impact.resolvedStyle.backgroundColor.g > .99f &&
                    impact.resolvedStyle.backgroundColor.b > .99f)
                {
                    _mergeFlashed = true;
                    Capture("02-merge-white-impact");
                }
                yield return null;
            }
        }

        private static IEnumerator PlayFirstEnemyAction(CoreBattleSceneController c)
        {
            var views = (Dictionary<string, VisualElement>)Get(c, "_enemyHandCardViews");
            foreach (var item in _enemyEvents.Skip(1))
            {
                yield return (IEnumerator)Call(c, "PresentEvent", item);
                if (item.Kind == BattleEventKind.CardsMerged && item.HandRealignActionId == "enemy-spacer")
                {
                    var display = (BattleState)Get(c, "_displayState");
                    _enemyMergeStaged |= !display.Opponent.Hand.Any(card => card.Id == item.ConsumedCardId) &&
                        views.ContainsKey(item.ConsumedCardId);
                }
                if (item.Kind == BattleEventKind.ActionCompleted) break;
            }
            _enemyActionFinished = true;
        }

        private static void Tick()
        {
            if (!SessionState.GetBool(Running, false)) return;
            if (!EditorApplication.isPlaying)
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode) BattlePresentationPreview.PlayerFirst();
                return;
            }
            var c = UnityEngine.Object.FindFirstObjectByType<CoreBattleSceneController>();
            if (c == null) return;
            if (_deadline == 0) _deadline = EditorApplication.timeSinceStartup + 90;
            if (EditorApplication.timeSinceStartup < _at) return;
            try
            {
                if (EditorApplication.timeSinceStartup > _deadline) throw new TimeoutException("Deck feedback fixture timed out.");
                var root = ((UIDocument)Get(c, "battleDocument")).rootVisualElement;
                var hand = root.Q<VisualElement>("deck-row");
                var views = (Dictionary<string, VisualElement>)Get(c, "_handCardViews");
                switch (_step)
                {
                    case 0:
                        if (!_backgroundCaptured) { _background = Application.runInBackground; _backgroundCaptured = true; }
                        Application.runInBackground = true;
                        if (c.PresentationPhase != BattlePresentationPhase.Planning) return;
                        _fixture = ((IBattleSession)Get(c, "_session")).GetSnapshot();
                        if (EnemyRealignOnly) { Next(15); break; }
                        var owner = _fixture.Player.Fighters[0];
                        _fixture.Player.Hand = new List<CardState> { Card("fixture-a", owner, 1),
                            Card("fixture-spacer", owner, 2), Card("fixture-b", owner, 1) };
                        _fixture.Player.HandCapacity = 7; _fixture.ActionBudget = 3;
                        Set(c, "_session", new LocalBattleSession(_fixture));
                        Set(c, "_draft", null);
                        Call(c, "RefreshView");
                        var hud = ((Dictionary<string, CoreFighterHud>)Get(c, "_fighterBillboards")).Values.First();
                        var active = hud.gameObject.activeSelf;
                        var inactiveErrors = 0;
                        Application.LogCallback monitor = (message, trace, type) =>
                        { if (type == LogType.Error && message.Contains("Coroutine couldn't be started")) inactiveErrors++; };
                        Application.logMessageReceived += monitor;
                        try
                        {
                            hud.gameObject.SetActive(false);
                            hud.SetPowerGauge(5); hud.SetPowerGauge(0);
                        }
                        finally { Application.logMessageReceived -= monitor; hud.gameObject.SetActive(active); }
                        Check(inactiveErrors == 0, "Hidden fighter gauge tried to start an animation coroutine.");
                        Next(1); break;
                    case 1:
                        Check(views["fixture-a"].Q<CardEnergyElement>("card-merge-hint").Merge &&
                            views["fixture-b"].Q<CardEnergyElement>("card-merge-hint").Merge,
                            "Matching cards do not advertise merge availability before dragging.");
                        Check(!views["fixture-spacer"].Q<CardEnergyElement>("card-merge-hint").Merge,
                            "An unrelated skill advertised a false merge.");
                        var cappedHand = _fixture.Player.Clone();
                        cappedHand.Hand.Find(card => card.Id == "fixture-a").Rank = 3;
                        cappedHand.Hand.Find(card => card.Id == "fixture-b").Rank = 3;
                        Call(c, "RefreshMergeAvailability", cappedHand);
                        Check(views.Values.All(view => !view.Q<CardEnergyElement>("card-merge-hint").Merge),
                            "Rank-three cards advertised a false merge.");
                        foreach (var card in cappedHand.Hand) card.Kind = CardKind.Ultimate;
                        Call(c, "RefreshMergeAvailability", cappedHand);
                        Check(views.Values.All(view => !view.Q<CardEnergyElement>("card-merge-hint").Merge),
                            "Ultimate cards advertised a false merge.");
                        Call(c, "RefreshMergeAvailability", _fixture.Player);
                        Capture("00-merge-available");
                        Next(18); break;
                    case 18:
                        _held = views["fixture-a"].Q<Button>("card-button");
                        _heldOrigin = _held.worldBound.center;
                        using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = _heldOrigin, button = 0 }))
                        { _pointer = down.pointerId; down.target = _held; _held.SendEvent(down); }
                        Next(19, .65); break;
                    case 19:
                        Check(_held.HasPointerCapture(_pointer) && (string)Get(c, "_dragCardId") == "fixture-a" && (string)Get(c, "_tooltipCardId") == "fixture-a", "The first timed hold lost capture or failed to start its live preview.");
                        var kitArt = Resources.Load<FightingAllstar.Presentation.Navigation.CharacterKitArtSO>("UI/CharacterKitArt");
                        Check(root.Q<UnityEngine.UIElements.Image>("tooltip-type-icon").sprite == kitArt.SkillIcon(_fixture.Player.Hand.First(card => card.Id == "fixture-a"), _fixture.Player.Fighters[0]) &&
                            root.Q<UnityEngine.UIElements.Image>("tooltip-type-icon").sprite != kitArt.attack, "Held attack tooltip still uses the old card badge.");
                        Check(CoreBattleSceneController.BuildInspectorCardTooltip(_fixture.Player.Fighters[0], 0, 0).CardTypeIcon == kitArt.skillUltimate, "Ultimate details lack the new skill glyph.");
                        Check(root.Query<Label>().ToList().All(label => !label.text.Contains("MERGE")), "Merge text remains in the hand preview.");
                        _destination = _heldOrigin + Vector2.left * 24;
                        using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, mousePosition = _destination, button = 0 }))
                        { move.target = _held; _held.SendEvent(move); }
                        Next(20, .15); break;
                    case 20:
                        Check(views["fixture-a"].style.translate.value.x.value < -18 && _held.HasPointerCapture(_pointer), "The first timed hold froze: inline=" + views["fixture-a"].style.translate.value.x.value + ", resolved=" + views["fixture-a"].resolvedStyle.translate.x + ", capture=" + _held.HasPointerCapture(_pointer));
                        Capture("first-timed-hold"); Next(26, .2); break;
                    case 26:
                        using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, mousePosition = _heldOrigin, button = 0 }))
                        { move.target = _held; _held.SendEvent(move); }
                        Check(Mathf.Abs(views["fixture-a"].style.translate.value.x.value) < 1 && _held.HasPointerCapture(_pointer), "The first held card cannot follow a second pointer movement.");
                        using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = _heldOrigin, button = 0 }))
                        { up.target = _held; _held.SendEvent(up); }
                        Check(Get(c, "_draft") == null && Get(c, "_dragCardId") == null && Get(c, "_tooltipCardId") == null, "Releasing an inspection-only hold committed an action or retained its preview.");
                        var lookupMethod = typeof(CoreBattleSceneController).GetMethod("LoadCharacter", BindingFlags.Static | BindingFlags.NonPublic);
                        Func<string, CharacterObject> lookup = key => (CharacterObject)lookupMethod.Invoke(null, new object[] { key });
                        _inspector = new GameObject("Reference inspector fixture").AddComponent<BattleCharacterInspector>();
                        _inspector.Open(_fixture.Clone(), _fixture.Player.Fighters[0].Id, key => lookup(key)?.FighterIcon,
                            key => null, () => {}, (fighter, slot) => slot == 0 ? lookup(fighter.Definition.Id)?.Ultimate?.icon : slot == 1 ? lookup(fighter.Definition.Id)?.Skill1?.cardIcon : lookup(fighter.Definition.Id)?.Skill2?.cardIcon,
                            (fighter, slot) => slot == 0 ? lookup(fighter.Definition.Id)?.Ultimate?.ultimateName : slot == 1 ? lookup(fighter.Definition.Id)?.Skill1?.cardName : lookup(fighter.Definition.Id)?.Skill2?.cardName,
                            CoreBattleSceneController.BuildInspectorCardTooltip, lookup);
                        _inspector.GetType().GetMethod("ShowCard", Private).Invoke(_inspector, new object[] { 1, 1 });
                        Next(21, .25); break;
                    case 21:
                        Check(_inspector.GetComponentsInChildren<UnityEngine.UI.RawImage>().Count(image => image.name == "Rank frame") == 3, "Battle skill details omit the R1 to R3 artwork sequence.");
                        Capture("08-reference-skill-ranks");
                        Next(23, .2); break;
                    case 23:
                        _inspector.GetType().GetMethod("ShowCard", Private).Invoke(_inspector, new object[] { 0, 0 });
                        Next(22, .25); break;
                    case 22:
                        Check(_inspector.GetComponentsInChildren<UnityEngine.UI.Button>().Count(button => button.name.StartsWith("Level ")) == 6 &&
                            _inspector.GetComponentsInChildren<TextMeshProUGUI>().Any(text => text.text.Contains("CURRENT LEVEL")), "Battle ultimate details omit levels or current-level information.");
                        Capture("09-reference-ultimate-levels");
                        Next(24, .2); break;
                    case 24:
                        UnityEngine.Object.Destroy(_inspector.gameObject); _inspector = null;
                        if (DetailsOnly) { Drag(hand); _held.ReleasePointer(_pointer); Next(25, .2); }
                        else Next(17, .2);
                        break;
                    case 25:
                        Check(Get(c, "_draft") == null && Get(c, "_dragCardId") == null && Get(c, "_tooltipCardId") == null, "Capture loss committed an action or left the tooltip/drag active.");
                        Check(root.Q("drag-landing") == null && views.Values.All(view => view.resolvedStyle.scale == Vector3.one), "Capture loss left a landing marker or enlarged card.");
                        SessionState.SetBool(Running, false); Application.runInBackground = _background;
                        var evidence = Path.GetFullPath("Logs/SkillDetailsEvidence"); Directory.CreateDirectory(evidence);
                        File.WriteAllText(Path.Combine(evidence, "Verification.txt"), "PASS: " + _assertions + " assertions. First timed hold, two pointer moves, release, capture loss, correct skill/ultimate glyphs, no Merge text, and native battle rank/ultimate detail layouts.");
                        Debug.Log("SKILL DETAILS AND FIRST HOLD PASS: " + _assertions + " assertions; evidence in Logs/SkillDetailsEvidence.");
                        break;
                    case 17:
                        _initialSpacing = views["fixture-a"].resolvedStyle.left - views["fixture-spacer"].resolvedStyle.left;
                        Check(_initialSpacing <= views["fixture-a"].Q<Button>().resolvedStyle.width + .1f,
                            "Hand wrappers leave an empty gap between visible card faces.");
                        Drag(hand);
                        Check((int)Get(c, "_dragDestination") == 2, "Drag preview chose the wrong logical slot after BringToFront.");
                        Check(Get(c, "_draft") == null, "Drag preview spent an action before release.");
                        Check(views["fixture-a"].Q<CardEnergyElement>().Merge && views["fixture-b"].Q<CardEnergyElement>().Merge,
                            "Merge-compatible cards did not glow.");
                        Check(root.Q("drag-landing") != null, "Drag landing preview is missing.");
                        Next(2, .2); break;
                    case 2:
                        Check(views["fixture-b"].Q<CardEnergyElement>("card-merge-hint").MergeReady &&
                            views["fixture-b"].Q<Label>("card-merge-badge").text == "RANK II",
                            "Actual merge destination does not show the predicted upgraded rank.");
                        Check(views["fixture-a"].resolvedStyle.scale.value.x > 1.15f, "Held card did not enlarge.");
                        Check(Mathf.Abs(views["fixture-spacer"].resolvedStyle.translate.x) > 10, "Passed cards did not slide out of the landing slot.");
                        Capture("01-drag-merge-preview");
                        Next(3); break;
                    case 3:
                        using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = _destination, button = 0 }))
                        { up.target = _held; _held.SendEvent(up); }
                        var draft = (PlanDraft)Get(c, "_draft");
                        Check(draft != null && draft.Actions.Count == 1 && draft.Actions[0].DestinationIndex == 2,
                            "Drop did not commit exactly one move to the shown landing slot.");
                        Check(draft.Preview.Hand.Count == 2, "Shown merge prediction did not match the actual drop.");
                        c.StartCoroutine(ObserveMerge(c));
                        Next(4, 1); break;
                    case 4:
                        if (!(bool)c.GetType().GetProperty("CanPlan", Private).GetValue(c)) return;
                        Check(_bothRushed, "Merge did not move both cards toward their shared midpoint.");
                        Check(_mergeFlashed, "Merge collision did not create a bright white impact: " + _impactSamples);
                        Check(Mathf.Abs(Mathf.Abs(views["fixture-spacer"].resolvedStyle.left - views["fixture-b"].resolvedStyle.left) - _initialSpacing) < .1f,
                            "Hand spacing changed when the card count decreased.");
                        Capture("03-compact-hand-after-merge"); Next(14); break;
                    case 14:
                        Call(c, "ResetDraft"); Next(5); break;
                    case 5:
                        Drag(hand);
                        _held.ReleasePointer(_pointer);
                        Next(6, .2); break;
                    case 6:
                        Check(((PlanDraft)Get(c, "_draft")).Actions.Count == 0 && Get(c, "_dragCardId") == null,
                            "Capture loss committed a move or left a stale preview.");
                        Check(root.Q("drag-landing") == null, "Cancelled drag left its landing marker behind.");
                        Check(views.Values.All(view => !view.Q<CardEnergyElement>().Merge), "Cancelled drag left merge glow behind.");
                        Check(views.Values.All(view => !view.Q<CardEnergyElement>("card-merge-hint").MergeReady),
                            "Cancelled drag left a ready-to-merge cue behind.");
                        Check(views.Values.All(view => view.resolvedStyle.scale == Vector3.one), "Cancelled drag left an enlarged card.");
                        Set(c, "_displayState", _fixture.Clone()); Set(c, "_isAnimatingCards", true);
                        _draw = new BattleEvent { Kind = BattleEventKind.CardDrawn, SourceId = _fixture.Player.Fighters[0].Id,
                            CardId = "fixture-draw", Card = Card("fixture-draw", _fixture.Player.Fighters[0], 2) };
                        _drawSamples = 0;
                        c.StartCoroutine((IEnumerator)Call(c, "AnimateCardEvent", _draw, false));
                        Next(7, 0); break;
                    case 7:
                        if (views.TryGetValue(_draw.CardId, out var drawn))
                        {
                            Check(drawn.resolvedStyle.scale == Vector3.one, "Normal draw scaled the card.");
                            Check(Mathf.Abs(drawn.resolvedStyle.translate.y) < .1f && drawn.resolvedStyle.translate.x <= 0,
                                "Draw did not travel horizontally from the left.");
                            _drawSamples++;
                        }
                        if (_drawSamples < 4) return;
                        Next(8, .15); break;
                    case 8:
                        Check(views[_draw.CardId].resolvedStyle.translate.sqrMagnitude < .1f, "Normal draw did not settle in its slot.");
                        _draw = new BattleEvent { Kind = BattleEventKind.CardDrawn, SourceId = _fixture.Player.Fighters[0].Id,
                            CardId = "fixture-ultimate", Card = new CardState { Id = "fixture-ultimate", OwnerFighterId = _fixture.Player.Fighters[0].Id,
                                Kind = CardKind.Ultimate, Rank = 1, Category = CardCategory.Ultimate } };
                        c.StartCoroutine((IEnumerator)Call(c, "AnimateCardEvent", _draw, false));
                        Next(9, .05); break;
                    case 9:
                        Check(views[_draw.CardId].Q<CardEnergyElement>().Ultimate, "Ultimate energy background was not enabled.");
                        Check(views[_draw.CardId].resolvedStyle.scale == Vector3.one, "Ultimate draw changed card size.");
                        Check(Mathf.Abs(views[_draw.CardId].resolvedStyle.translate.y) < .1f, "Ultimate draw left the horizontal path.");
                        Capture("04-ultimate-left-draw"); Next(10, .2); break;
                    case 10:
                        Check(views[_draw.CardId].resolvedStyle.translate.sqrMagnitude < .1f, "Ultimate did not settle after its slide.");
                        Capture("05-ultimate-energy"); Next(15); break;
                    case 15:
                        Set(c, "_isAnimatingCards", false); Call(c, "RefreshView");
                        var enemy = _fixture.Clone(); enemy.ActingSide = TeamSide.Opponent;
                        enemy.ActionBudget = 3; enemy.Opponent.Hand.Clear();
                        var mergeOwner = enemy.Opponent.Fighters[0];
                        var spacerOwner = enemy.Opponent.Fighters[1];
                        var rankTwo = Card("enemy-rank-two", mergeOwner, 1);
                        rankTwo.Rank = 2;
                        enemy.Opponent.Hand.AddRange(new[] { rankTwo, Card("enemy-left", mergeOwner, 1),
                            Card("enemy-spacer", spacerOwner, 1), Card("enemy-right", mergeOwner, 1),
                            Card("enemy-tail", enemy.Opponent.Fighters[2], 1) });
                        var enemyDraft = new PlanDraft(enemy);
                        foreach (var cardId in new[] { "enemy-spacer", "enemy-rank-two", "enemy-tail" })
                            Check(enemyDraft.QueuePlay(cardId, enemy.Player.Fighters[0].Id, out var reason), reason);
                        Check(BattleEngine.TryResolvePlan(enemy, enemyDraft.BuildPlan("visual-enemy-plan"), out var resolved, out var error), error);
                        _enemyEvents = resolved.Events.Skip(enemy.Events.Count).ToList();
                        Set(c, "_session", new LocalBattleSession(resolved));
                        Set(c, "_snapshot", enemy); Set(c, "_displayState", enemy.Clone()); Set(c, "_isPlayingEvents", true);
                        Call(c, "RenderEnemyHand");
                        c.StartCoroutine((IEnumerator)Call(c, "PresentCommittedPlan", _enemyEvents[0]));
                        Next(11, 1.6); break;
                    case 11:
                        Check(c.PresentationPhase == BattlePresentationPhase.EnemyPlanning, "Enemy did not enter a draft presentation state.");
                        Check(root.Q("enemy-plan-row").childCount == 3, "Enemy draft did not display the full committed queue.");
                        Check(((BattleState)Get(c, "_displayState")).Opponent.Hand.Count == 5, "Draft visuals consumed live enemy cards early.");
                        var enemyViews = (Dictionary<string, VisualElement>)Get(c, "_enemyHandCardViews");
                        Check(root.Q("enemy-deck-field").worldBound.xMax < root.worldBound.width * .4f &&
                            root.Q("enemy-plan-field").worldBound.xMax < root.worldBound.width * .4f,
                            "Enemy hand and action queue did not move to the left side.");
                        Check(enemyViews["enemy-rank-two"].resolvedStyle.width <= 52.1f &&
                            enemyViews["enemy-rank-two"].resolvedStyle.height <= 80.1f,
                            "Enemy deck cards did not shrink.");
                        _initialSpacing = enemyViews["enemy-rank-two"].resolvedStyle.left - enemyViews["enemy-left"].resolvedStyle.left;
                        Check(_initialSpacing <= enemyViews["enemy-rank-two"].resolvedStyle.width + .1f, "Enemy cards leave empty gaps.");
                        Capture("06-enemy-plan-locked"); Next(16); break;
                    case 16:
                        _enemyActionFinished = _enemyMergeStaged = _enemyRankTwoCollision = _enemyRankThreeCollision = false;
                        c.StartCoroutine(PlayFirstEnemyAction(c));
                        Next(12, 0); break;
                    case 12:
                        var realignViews = (Dictionary<string, VisualElement>)Get(c, "_enemyHandCardViews");
                        if (c.PresentationPhase == BattlePresentationPhase.DeckRealign &&
                            realignViews.TryGetValue("enemy-left", out var left) && left.ClassListContains("merge-colliding"))
                        {
                            _enemyRankTwoCollision |= realignViews.TryGetValue("enemy-right", out var right) && right.ClassListContains("merge-colliding");
                            _enemyRankThreeCollision |= realignViews.TryGetValue("enemy-rank-two", out var original) && original.ClassListContains("merge-colliding");
                        }
                        if (!_enemyActionFinished) return;
                        Check(_enemyMergeStaged && _enemyRankTwoCollision && _enemyRankThreeCollision,
                            "Enemy deck did not stage and then visibly play both authoritative merges.");
                        Check(realignViews.Count == 2 && realignViews["enemy-rank-two"].ClassListContains("rank-three") &&
                            realignViews.ContainsKey("enemy-tail"), "The enemy row must settle with the stable R3 survivor and tail only.");
                        Check(Mathf.Abs(realignViews["enemy-rank-two"].resolvedStyle.left -
                            realignViews["enemy-tail"].resolvedStyle.left - _initialSpacing) < .2f,
                            "Enemy realignment changed card spacing.");
                        Capture("07-enemy-deck-realignment");
                        var skipped = new BattleEvent { Kind = BattleEventKind.ActionFizzled, CardId = "enemy-rank-two",
                            SourceId = _fixture.Opponent.Fighters[0].Id, Message = "Fixture interruption" };
                        Call(c, "AdvanceExecution", skipped);
                        Check(root.Q("enemy-plan-row")[1].ClassListContains("fizzled"), "Interrupted enemy action did not mark its queue slot as skipped.");
                        Capture("08-enemy-plan-skipped"); Next(13); break;
                    case 13:
                        var authority = SnapshotJson.Serialize(((IBattleSession)Get(c, "_session")).GetSnapshot());
                        Call(c, "SkipAnimations");
                        Check(authority == SnapshotJson.Serialize(((IBattleSession)Get(c, "_session")).GetSnapshot()), "Skip changed authority state.");
                        Check(authority == SnapshotJson.Serialize((BattleState)Get(c, "_displayState")), "Skip did not snap playback to the authority snapshot.");
                        Check(root.Q("enemy-plan-field").resolvedStyle.display == DisplayStyle.None, "Skip left the enemy queue visible.");
                        SessionState.SetBool(Running, false);
                        Application.runInBackground = _background;
                        Debug.Log("DECK FEEDBACK VISUAL PASS: " + _assertions + " assertions; evidence in Logs/DeckFeedbackEvidence.");
                        if (EnemyRealignOnly && Application.isBatchMode) EditorApplication.Exit(0);
                        break;
                }
            }
            catch (Exception error)
            {
                SessionState.SetBool(Running, false);
                Application.runInBackground = _background;
                Debug.LogError("DECK FEEDBACK VISUAL FAIL: step " + _step + " " + error);
                if (EnemyRealignOnly && Application.isBatchMode) EditorApplication.Exit(1);
            }
        }
    }
}
