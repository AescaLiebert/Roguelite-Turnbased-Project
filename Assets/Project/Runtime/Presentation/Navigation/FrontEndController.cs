using System.Linq;
using System.Collections;
using System.Collections.Generic;
using FightingAllstar.Core.Run;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using FightingAllstar.Presentation;

namespace FightingAllstar.Presentation.Navigation
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class FrontEndController : MonoBehaviour
    {
        [SerializeField] private SummonBannerConfigurationSO bannerConfiguration;
        [SerializeField, Tooltip("Banners offered by this screen, in display order. The default banner is included once.")]
        private List<SummonBannerConfigurationSO> availableBanners = new List<SummonBannerConfigurationSO>();
        private VisualElement _root, _banner;
        private Label _wallet, _notice;
        private bool _busy;
        private bool _uiInitialized;
        private int _summonPresentationVersion;
        private Button _summonOpener;
        private SummonSequenceView _summonSequence;
        private static bool _returnToPlay;
        private static bool _returnToFriendlyMatch;
        private static bool _returnToPvp;
        private static string _returnToOnlineFriendlyRoomCode;

        public static void ReturnToPlay()
        {
            _returnToPlay = true;
            ScreenMotion.LoadScene("MainMenu");
        }

        public static void ReturnToFriendlyMatch()
        {
            _returnToFriendlyMatch = true;
            ScreenMotion.LoadScene("MainMenu");
        }

        public static void ReturnToPvp()
        {
            _returnToPvp = true;
            ScreenMotion.LoadScene("MainMenu");
        }

        public static void ReturnToOnlineFriendlyRoom(string roomCode)
        {
            _returnToOnlineFriendlyRoomCode = string.IsNullOrWhiteSpace(roomCode) ? string.Empty : roomCode.Trim().ToUpperInvariant();
            ScreenMotion.LoadScene("MainMenu");
        }
        private void OnEnable()
        {
            _root = GetComponent<UIDocument>().rootVisualElement;
            if (_root == null)
            {
                Debug.LogError("Summon UI has no root visual element.", this);
                return;
            }
            _uiInitialized = false;
            PlayerInventoryService.InventoryChanged -= InventoryChanged;
            PlayerInventoryService.InventoryChanged += InventoryChanged;
            _root.schedule.Execute(InitializeUI).ExecuteLater(1);
        }
        private void OnDisable()
        {
            PlayerInventoryService.InventoryChanged -= InventoryChanged;
            _uiInitialized = false;
            _summonPresentationVersion++;
            _summonSequence?.Dispose();
            _summonSequence = null;
            _busy = false;
            _root?.Q("gacha-stage")?.SetEnabled(true);
            if (_banner != null) _banner.style.display = DisplayStyle.Flex;
        }
        private void InventoryChanged() { if (_uiInitialized) Refresh(); }

        private void InitializeUI()
        {
            if (!isActiveAndEnabled || _root == null || _uiInitialized) return;
            _uiInitialized = true;
            Debug.Log("Summon UI initialized; binding visible controls.", this);
            _wallet = QueryLabel("wallet", "economy-wallet");
            _notice = QueryLabel("notice", "economy-notice");

            _banner = _root.Q("banner-screen");
            var play = _root.Q("play-screen");
            if (play != null)
            {
                BindIfPresent("battle", () => ShowPlay(true));
                BindIfPresent("play-back", () => ShowPlay(false));
                BindIfPresent("play-dungeon", () => Navigate("Combat"));
                BindIfPresent("play-pvp", ShowPvpMatchmaking);
                BindIfPresent("play-friendly", ShowFriendlyMatch);
                BindIfPresent("play-friendly-online", () => ShowOnlineFriendlyRoom(null));
                play.RegisterCallback<GeometryChangedEvent>(evt =>
                {
                    play.EnableInClassList("play-compact", evt.newRect.height <= 780);
                    play.EnableInClassList("play-stacked", evt.newRect.width < 960);
                });
                play.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode != KeyCode.Escape || _busy ||
                        FriendlyMatchView.IsOpen(_root) ||
                        PvpMatchmakingView.IsOpen(_root) ||
                        OnlineFriendlyRoomView.IsOpen(_root) ||
                        FirebaseAccountSignInView.IsOpen(_root)) return;
                    ShowPlay(false);
                    evt.StopPropagation();
                });
                if (_returnToOnlineFriendlyRoomCode != null)
                {
                    var code = _returnToOnlineFriendlyRoomCode;
                    _returnToOnlineFriendlyRoomCode = null;
                    ShowOnlineFriendlyRoom(string.IsNullOrEmpty(code) ? null : code);
                }
                else if (_returnToPvp)
                {
                    _returnToPvp = false;
                    ShowPvpMatchmaking();
                }
                else if (_returnToFriendlyMatch)
                {
                    _returnToFriendlyMatch = false;
                    ShowFriendlyMatch();
                }
                else if (_returnToPlay)
                {
                    _returnToPlay = false;
                    ShowPlay(true);
                }
            }
            BindIfPresent("codex", () => CharacterCodexView.Show(_root));
            BindIfPresent("summon", () => Navigate("Scene-Gacha"));
            BindIfPresent("back", () => Navigate("MainMenu"));
            BindFirst(new[] { "summon-one", "summon-single" }, () => Summon(1));
            BindIfPresent("summon-ten", () => Summon(10));
            BindIfPresent("details", ShowDetails);

            var banners = new[] { bannerConfiguration }.Concat(availableBanners ?? new List<SummonBannerConfigurationSO>())
                .Where(b => b != null).Distinct().ToList();
            if (bannerConfiguration == null) bannerConfiguration = banners.FirstOrDefault();
            if (_notice != null)
            {
                if (bannerConfiguration == null) _notice.text = "Assign a summon banner configuration in the Inspector.";
                else if (!bannerConfiguration.Validate(out var bannerError)) _notice.text = bannerError;
            }
            MainMenuView.Initialize(_root);
            CharacterInventoryView.Initialize(_root);
            GachaBannerView.Initialize(_root, OnMilestone);
            GachaBannerView.PopulateBanners(_root, banners, bannerConfiguration, SelectBanner);
            var hasDedicatedBack = _root.Q<Button>("back") != null;
            AccountHeaderView.Bind(_root, _root.Q("gacha-stage") == null || hasDedicatedBack ? (System.Action)null : () => Navigate("MainMenu"));
            Refresh();
            var menuStage = _root.Q("menu-stage");
            if (menuStage != null && menuStage.style.display != DisplayStyle.None)
                GetComponent<MainMenuTimelineDriver>()?.PlayEnter(_root);
        }
        private void ShowPlay(bool open, string focusName = null)
        {
            if (_busy) return;
            var play = _root.Q("play-screen");
            var menu = _root.Q("menu-stage");
            if (play == null || menu == null) return;
            menu.style.display = open ? DisplayStyle.None : DisplayStyle.Flex;
            play.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            _root.Q<Button>(focusName ?? (open ? "play-dungeon" : "battle"))?.Focus();
        }
        private void ShowFriendlyMatch()
        {
            if (_busy) return;
            var play = _root.Q("play-screen");
            var menu = _root.Q("menu-stage");
            if (menu != null) menu.style.display = DisplayStyle.None;
            if (play != null) play.style.display = DisplayStyle.None;
            FriendlyMatchView.Show(_root, () => ShowPlay(true, "play-friendly"));
        }

        private void ShowPvpMatchmaking()
        {
            if (_busy) return;
            var play = _root.Q("play-screen");
            var menu = _root.Q("menu-stage");
            if (menu != null) menu.style.display = DisplayStyle.None;
            if (play != null) play.style.display = DisplayStyle.None;
            PvpMatchmakingView.Show(_root,
                onBack: () => ShowPlay(true, "play-pvp"),
                onOpenCharacters: OpenCharactersFromPvp);
        }

        private void OpenCharactersFromPvp()
        {
            if (_busy) return;
            var play = _root.Q("play-screen");
            var menu = _root.Q("menu-stage");
            if (play != null) play.style.display = DisplayStyle.None;
            if (menu != null) menu.style.display = DisplayStyle.Flex;
            CharacterInventoryView.Show(_root);
        }

        private void ShowOnlineFriendlyRoom(string reconnectRoomCode)
        {
            if (_busy) return;
            var play = _root.Q("play-screen");
            var menu = _root.Q("menu-stage");
            if (menu != null) menu.style.display = DisplayStyle.None;
            if (play != null) play.style.display = DisplayStyle.None;
            OnlineFriendlyRoomView.Show(_root, () => ShowPlay(true, "play-friendly-online"), reconnectRoomCode);
        }
        private void SelectBanner(SummonBannerConfigurationSO banner)
        {
            if (_busy || banner == null) return;
            bannerConfiguration = banner;
            SetNotice(banner.Validate(out var error) ? null : error);
            Refresh();
        }
        private Label QueryLabel(params string[] names)
        {
            foreach (var name in names)
            {
                var label = _root.Q<Label>(name);
                if (label != null) return label;
            }
            return null;
        }

        private void BindIfPresent(string name, System.Action action)
        {
            var button = _root.Q<Button>(name);
            if (button == null) return;
            button.clicked -= action;
            button.clicked += action;
        }

        private void BindFirst(string[] names, System.Action action)
        {
            foreach (var name in names)
            {
                var button = _root.Q<Button>(name);
                if (button == null) continue;
                button.clicked -= action;
                button.clicked += action;
                return;
            }
            if (_root.Q("banner-screen") != null || _root.Q("banner-actions") != null)
                Debug.LogError("No single-summon button found. Expected one of: " + string.Join(", ", names), this);
        }
        private void Navigate(string scene)
        {
            if (_busy) return;
            _busy = true;
            _root.SetEnabled(false);
            StartCoroutine(Transition(scene));
        }
        private IEnumerator Transition(string scene)
        {
            var loading = new Label("Opening " + (scene == "Combat" ? "Dungeon" : scene == "Scene-Gacha" ? "Summon" : "Home") + "…");
            loading.AddToClassList("loading-message"); _root.Add(loading);
            var operation = SceneManager.LoadSceneAsync(scene);
            operation.allowSceneActivation = false;
            while (operation.progress < .9f) yield return null;
            ScreenMotion.FadeSceneToBlack(() => operation.allowSceneActivation = true);
            while (!operation.isDone) yield return null;
        }
        private void Refresh()
        {
            AccountHeaderView.Refresh(_root);
            var inventory = PlayerInventoryService.Instance;
            if (_wallet != null)
            {
                var isArtworkMenu = _root.Q("menu-stage") != null || _root.Q("gacha-stage") != null;
                _wallet.text = inventory == null ? "—" : inventory.Diamonds.ToString("N0") + (isArtworkMenu ? "" : "  DIAMONDS");
                if (isArtworkMenu)
                {
                    _wallet.tooltip = inventory == null ? "Inventory unavailable" : inventory.Diamonds.ToString("N0") + " Diamonds";
                    _wallet.style.fontSize = _wallet.text.Length > 10 ? 17 : 23;
                }
            }

            GachaBannerView.Refresh(_root, bannerConfiguration);
        }
        private void Summon(int count)
        {
            if (_busy) return;
            Debug.Log("Summon button clicked: " + count, this);
            _busy = true;
            var keepBusy = false;
            List<SummonDrawPresentation> committedDraws = null;
            List<FighterGrant> committedGrants = null;
            try
            {
                var inventory = PlayerInventoryService.Instance;
                if (inventory == null)
                {
                    SetNotice("Inventory is unavailable.");
                    Debug.LogError("Inventory is unavailable.", this);
                    return;
                }
                if (!inventory.TrySummon(count, bannerConfiguration, out var draws, out var grants, out var error))
                {
                    SetNotice(error);
                    Debug.LogWarning("Summon failed: " + error, this);
                    return;
                }
                // The purchase and rewards are already saved. Everything below only presents this receipt.
                committedGrants = grants;
                committedDraws = grants.Select(SummonDrawPresentation.FromGrant).ToList();
                SetNotice(null);
                Debug.Log("Summon completed successfully: " + draws.Count + " fighter(s).", this);
                Refresh();
                keepBusy = true;
                _summonOpener = _root.Q<Button>(count == 10 ? "summon-ten" : "summon-one") ?? _root.Q<Button>("summon-single");
                _root.Q("gacha-stage")?.SetEnabled(false);
                var version = ++_summonPresentationVersion;
                if (_summonSequence == null) _summonSequence = new SummonSequenceView(_root);
                _summonSequence.Play(committedDraws, () =>
                {
                    if (!isActiveAndEnabled || version != _summonPresentationVersion) return;
                    _summonPresentationVersion++;
                    CompleteSummonPresentation();
                });
            }
            catch (System.Exception ex)
            {
                Debug.LogException(ex, this);
                _summonPresentationVersion++;
                _summonSequence?.Dispose();
                _summonSequence = null;
                if (committedGrants != null && isActiveAndEnabled)
                {
                    // A presentation failure must still expose the committed rewards without another purchase.
                    if (committedDraws == null)
                        committedDraws = committedGrants.Select(SummonDrawPresentation.FromGrant).ToList();
                    try
                    {
                        var version = ++_summonPresentationVersion;
                        _root.Q("gacha-stage")?.SetEnabled(false);
                        _summonSequence = new SummonSequenceView(_root);
                        _summonSequence.Play(committedDraws, () =>
                        {
                            if (isActiveAndEnabled && version == _summonPresentationVersion) CompleteSummonPresentation();
                        });
                        _summonSequence.Skip();
                        keepBusy = true;
                    }
                    catch (System.Exception presentationError)
                    {
                        Debug.LogException(presentationError, this);
                        _summonSequence?.Dispose(); _summonSequence = null;
                        ShowSummonReceipt(committedDraws);
                        keepBusy = false;
                    }
                }
                else SetNotice("Summon could not be displayed. Please reopen this screen.");
            }
            finally { if (!keepBusy) ReleaseSummonInput(); }
        }

        private void ShowSummonReceipt(IReadOnlyList<SummonDrawPresentation> draws)
        {
            var text = "Summoned: " + string.Join(", ", draws.Where(draw => draw?.Character != null).Select(SummonReceiptText));
            var receipt = _root?.Q<Label>("summon-results");
            if (receipt != null) receipt.text = text;
            else SetNotice(text);
        }

        private static string SummonReceiptText(SummonDrawPresentation draw)
        {
            var reward = draw.IsNew ? "NEW" : draw.Coins > 0 ? draw.Coins.ToString("N0") + " COINS" :
                draw.EarnedCrest ? "CREST ×1" : draw.FragmentCount > 0 ? "MEMORY ×" + draw.FragmentCount :
                draw.ConstellationTier >= 0 ? "MEMORY · C" + draw.ConstellationTier : "MEMORY";
            return draw.Character.FighterRarity + " " + draw.Character.FighterName + " · " + reward;
        }

        private void CompleteSummonPresentation()
        {
            _summonPresentationVersion++;
            ReleaseSummonInput();
            Refresh();
            if (_summonOpener != null && _summonOpener.enabledInHierarchy) _summonOpener.Focus();
            else
            {
                var target = new[] { "summon-one", "summon-single", "summon-ten", "account-back", "details", "back" }
                    .Select(name => _root?.Q<Button>(name)).FirstOrDefault(button => button != null && button.enabledInHierarchy);
                target?.Focus();
            }
        }

        private void ReleaseSummonInput()
        {
            _busy = false;
            _root?.Q("gacha-stage")?.SetEnabled(true);
            if (_banner != null) _banner.style.display = DisplayStyle.Flex;
        }
        private void ShowDetails()
        {
            if (_busy) return;
            var panel = _root.Q("details-panel");
            if (panel == null) return;
            panel.style.display = DisplayStyle.Flex;
            if (_root.Q("gacha-stage") != null) GachaBannerView.OpenDetails(_root, "RATES & DETAILS", "details");
            panel.Clear();
            if (bannerConfiguration == null || !bannerConfiguration.Validate(out _)) return;
            panel.Add(new Label("SSR " + FormatRate(bannerConfiguration.GetRarityRateBasisPoints(FighterRarity.SSR)) +
                " · SR " + FormatRate(bannerConfiguration.GetRarityRateBasisPoints(FighterRarity.SR)) +
                " · R " + FormatRate(bannerConfiguration.GetRarityRateBasisPoints(FighterRarity.R)) +
                ". Each draw is independent. Pity rewards repeat every 300 pulls on this banner.\nExtra copies beyond the crest cap give Coins (R 500 / SR 1,500 / SSR 15,000)."));
            foreach (var pool in bannerConfiguration.RarityPools)
            {
                panel.Add(new Label(pool.Rarity + " · " + FormatRate(bannerConfiguration.GetRarityRateBasisPoints(pool.Rarity))));
                var grid = new VisualElement(); panel.Add(grid);
                CharacterGridView.Populate(grid, pool.Characters, c => CharacterLookup.Show(_root, c), badge: c => c.RuntimeReady ? null : "DRAFT");
            }
        }
        private void OnMilestone(int threshold)
        {
            if (_busy) return;
            if (threshold == BannerPity.Cycle) ShowSelectors();
            else ClaimMilestone(threshold, null);
        }

        private void ShowSelectors()
        {
            var inventory = PlayerInventoryService.Instance;
            var panel = _root.Q<ScrollView>("details-panel");
            if (panel == null || inventory == null || bannerConfiguration == null || !bannerConfiguration.Validate(out _)) return;
            panel.Clear();
            panel.scrollOffset = Vector2.zero;
            panel.style.display = DisplayStyle.Flex;
            GachaBannerView.OpenDetails(_root, "PITY SSR", "selector");
            var ready = inventory.GetPity(bannerConfiguration)?.Ready(BannerPity.Cycle) ?? 0;
            panel.Add(new Label(ready > 0 ? "Choose one SSR from this banner." : "Choose one SSR at 300 pulls on this banner."));
            var fighters = bannerConfiguration.RarityPools.Where(p => p.Rarity == FighterRarity.SSR)
                .SelectMany(p => p.Characters).ToList();
            var grid = new VisualElement();
            panel.Add(grid);
            System.Action<CharacterObject> choose = ready > 0 ? ClaimSelector : (System.Action<CharacterObject>)null;
            CharacterGridView.Populate(grid, fighters, c => CharacterLookup.Show(_root, c,
                confirm: choose == null ? null : () => choose(c), confirmText: "CLAIM THIS FIGHTER"));
            for (int i = 0; i < fighters.Count; i++)
            {
                var card = grid[i];
                bool owned = inventory.Snapshot.FindDefinition(fighters[i].DefinitionId) != null;
                if (!owned)
                {
                    var shade = new VisualElement { pickingMode = PickingMode.Ignore };
                    shade.AddToClassList("pity-unowned");
                    card.Q("character-icon").Add(shade);
                }
            }
        }

        private void ClaimSelector(CharacterObject selected) => ClaimMilestone(BannerPity.Cycle, selected);

        private void ClaimMilestone(int threshold, CharacterObject selected)
        {
            if (_busy) return;
            var inventory = PlayerInventoryService.Instance;
            if (inventory == null) { SetNotice("Inventory is unavailable."); return; }
            _busy = true;
            List<SummonDrawPresentation> committed = null;
            DungeonRewardReceipt items = null;
            try
            {
                if (!inventory.TryClaimPity(bannerConfiguration, threshold, selected, out var grant, out items, out var error))
                {
                    if (selected != null) GachaBannerView.CloseDetails(_root);
                    SetNotice(error);
                    ReleaseSummonInput();
                    return;
                }
                if (grant != null) committed = new List<SummonDrawPresentation> { SummonDrawPresentation.FromGrant(grant) };
                SetNotice(null);
                Refresh();
                if (selected != null) GachaBannerView.CloseDetails(_root);
                _summonOpener = _root.Q<Button>(GachaBannerView.TileName(threshold));
                _root.Q("gacha-stage")?.SetEnabled(false);
                var version = ++_summonPresentationVersion;
                if (_summonSequence == null) _summonSequence = new SummonSequenceView(_root);
                void Completed()
                {
                    if (isActiveAndEnabled && version == _summonPresentationVersion) CompleteSummonPresentation();
                }
                if (items != null) _summonSequence.PlayItems(items, Completed);
                else _summonSequence.Play(committed, Completed);
            }
            catch (System.Exception error)
            {
                Debug.LogException(error, this);
                _summonPresentationVersion++;
                _summonSequence?.Dispose(); _summonSequence = null;
                if (committed != null) ShowSummonReceipt(committed);
                else SetNotice(items != null ? "Pity materials added to your inventory." : "Check your collection before retrying.");
                ReleaseSummonInput();
            }
        }

        private void SetNotice(string message)
        {
            if (_notice != null)
            {
                _notice.text = message;
                if (_root.Q("gacha-stage") != null) _notice.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        private static string FormatRate(int basisPoints) => (basisPoints / 100f).ToString("0.##") + "%";
    }
}
