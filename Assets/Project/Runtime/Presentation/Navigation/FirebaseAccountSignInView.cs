using System;
using System.Threading.Tasks;
using FightingAllstar.Contracts.Multiplayer;
using FightingAllstar.Services.Multiplayer;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>
    /// Mobile-first Firebase 3rd-party authentication and server profile modal (iOS & Android).
    /// Supports Google Sign-In, Sign in with Apple (iOS App Store requirement), Guest/Anonymous sign-in,
    /// Guest -> provider account linking, server profile sync, and PvP Elo rating overview.
    /// </summary>
    public static class FirebaseAccountSignInView
    {
        private const string OverlayName = "firebase-account-overlay";

        public static bool IsOpen(VisualElement root) => root?.Q(OverlayName) != null;

        public static void Show(VisualElement root, Action onClosed = null)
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
            overlay.userData = new Binding(overlay, onClosed);
            ScreenMotion.Enter(overlay);
        }

        public static void Close(VisualElement root)
        {
            var overlay = root?.Q(OverlayName);
            if (overlay?.userData is Binding binding) binding.Close();
        }

        /// <summary>
        /// Appends reusable Local Account Diamonds & Coins adjustment controls (used in Account modal,
        /// PvP Local Dev foldout, and Online Friendly Match Local Dev foldout).
        /// </summary>
        public static VisualElement AppendLocalResourceControls(VisualElement parent, Action<string> onStatus = null)
        {
            var container = new VisualElement();
            container.AddToClassList("friendly-rules-card");

            var heading = new Label("Local Account Resources (Diamonds & Coins)");
            heading.AddToClassList("friendly-section-label");
            container.Add(heading);

            var inv = PlayerInventoryService.Instance;
            var diamondsField = new IntegerField("Diamonds")
            {
                name = "local-dev-diamonds",
                value = inv != null ? inv.Diamonds : 0
            };
            container.Add(diamondsField);

            var coinsField = new LongField("Coins")
            {
                name = "local-dev-coins",
                value = inv != null ? inv.Coins : 0L
            };

            void SyncFields()
            {
                var current = PlayerInventoryService.Instance;
                if (current == null) return;
                diamondsField.SetValueWithoutNotify(current.Diamonds);
                coinsField.SetValueWithoutNotify(current.Coins);
            }

            void SetResources(int diamonds, long coins)
            {
                var current = PlayerInventoryService.Instance;
                if (current == null)
                {
                    onStatus?.Invoke("Local inventory service is unavailable.");
                    return;
                }
                current.SetLocalResources(diamonds, coins);
                SyncFields();
                onStatus?.Invoke($"Updated local resources: {current.Diamonds:N0} Diamonds · {current.Coins:N0} Coins.");
            }

            void AddResources(int deltaDiamonds, long deltaCoins)
            {
                var current = PlayerInventoryService.Instance;
                if (current == null)
                {
                    onStatus?.Invoke("Local inventory service is unavailable.");
                    return;
                }
                current.AddLocalResources(deltaDiamonds, deltaCoins);
                SyncFields();
                onStatus?.Invoke($"Updated local resources: {current.Diamonds:N0} Diamonds · {current.Coins:N0} Coins.");
            }

            var diamondChips = new VisualElement();
            diamondChips.AddToClassList("friendly-chip-row");
            AddDevChip(diamondChips, "+1,600", () => AddResources(1600, 0));
            AddDevChip(diamondChips, "+16,000", () => AddResources(16000, 0));
            AddDevChip(diamondChips, "+100,000", () => AddResources(100000, 0));
            AddDevChip(diamondChips, "Reset (1,600)", () => SetResources(1600, PlayerInventoryService.Instance?.Coins ?? 0L));
            container.Add(diamondChips);

            container.Add(coinsField);

            var coinChips = new VisualElement();
            coinChips.AddToClassList("friendly-chip-row");
            AddDevChip(coinChips, "+50,000", () => AddResources(0, 50000));
            AddDevChip(coinChips, "+500,000", () => AddResources(0, 500000));
            AddDevChip(coinChips, "+5,000,000", () => AddResources(0, 5000000));
            AddDevChip(coinChips, "Reset (0)", () => SetResources(PlayerInventoryService.Instance?.Diamonds ?? 0, 0L));
            container.Add(coinChips);

            var applyBtn = new Button(() =>
            {
                SetResources(Mathf.Max(0, diamondsField.value), Math.Max(0L, coinsField.value));
            }) { text = "Apply Local Resources", name = "local-dev-apply-resources" };
            applyBtn.AddToClassList("friendly-action-btn");
            applyBtn.AddToClassList("friendly-primary");
            container.Add(applyBtn);

            Action onInvChanged = SyncFields;
            container.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                PlayerInventoryService.InventoryChanged += onInvChanged;
                SyncFields();
            });
            container.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                PlayerInventoryService.InventoryChanged -= onInvChanged;
            });

            parent.Add(container);
            return container;
        }

        private static void AddDevChip(VisualElement parent, string label, Action onClick)
        {
            var chip = new Button(onClick) { text = label };
            chip.AddToClassList("friendly-chip");
            parent.Add(chip);
        }

        private sealed class Binding
        {
            private readonly VisualElement _overlay;
            private readonly Action _onClosed;
            private readonly Label _identityTitle;
            private readonly Label _identityMeta;
            private readonly Label _pvpRatingLabel;
            private readonly Label _pvpRecordLabel;
            private readonly Label _statusLabel;
            private readonly Button _googleBtn;
            private readonly Button _appleBtn;
            private readonly Button _guestBtn;
            private readonly Button _syncBtn;
            private readonly Button _signOutBtn;

            private bool _busy;
            private bool _closed;

            public Binding(VisualElement overlay, Action onClosed)
            {
                _overlay = overlay;
                _onClosed = onClosed;

                var screen = new VisualElement();
                screen.AddToClassList("friendly-screen");
                overlay.Add(screen);

                var header = new VisualElement();
                header.AddToClassList("friendly-header");
                screen.Add(header);

                var closeBtn = new Button(Close) { text = "‹  Close", name = "account-modal-close" };
                closeBtn.AddToClassList("friendly-back");
                header.Add(closeBtn);

                var copy = new VisualElement();
                copy.AddToClassList("friendly-header-copy");
                var title = new Label("Account & Firebase Sign-In");
                title.AddToClassList("friendly-title");
                var sub = new Label("Cross-platform mobile account (iOS & Android) · Authoritative Firestore Profile");
                sub.AddToClassList("friendly-subtitle");
                copy.Add(title);
                copy.Add(sub);
                header.Add(copy);

                var scroll = new ScrollView(ScrollViewMode.Vertical);
                scroll.AddToClassList("friendly-scroll");
                scroll.style.paddingLeft = 24;
                scroll.style.paddingRight = 24;
                scroll.style.paddingTop = 18;
                scroll.style.paddingBottom = 18;
                screen.Add(scroll);

                // Identity & PvP Rank Card
                var profileCard = new VisualElement();
                profileCard.AddToClassList("friendly-team-card");
                scroll.Add(profileCard);

                _identityTitle = new Label();
                _identityTitle.AddToClassList("friendly-team-title");
                profileCard.Add(_identityTitle);

                _identityMeta = new Label();
                _identityMeta.AddToClassList("friendly-subtitle");
                _identityMeta.style.marginBottom = 10;
                profileCard.Add(_identityMeta);

                var ratingRow = new VisualElement();
                ratingRow.AddToClassList("friendly-team-header");
                _pvpRatingLabel = new Label("PvP Rank: Syncing...");
                _pvpRatingLabel.AddToClassList("friendly-team-cc");
                _pvpRecordLabel = new Label();
                _pvpRecordLabel.AddToClassList("friendly-subtitle");
                ratingRow.Add(_pvpRatingLabel);
                ratingRow.Add(_pvpRecordLabel);
                profileCard.Add(ratingRow);

                _syncBtn = new Button(() => _ = SyncProfileAsync(force: true))
                { text = "Sync Cloud Profile & PvP Rating", name = "account-sync-profile" };
                _syncBtn.AddToClassList("friendly-action-btn");
                _syncBtn.AddToClassList("friendly-primary");
                profileCard.Add(_syncBtn);

                _statusLabel = new Label();
                _statusLabel.AddToClassList("friendly-status");
                scroll.Add(_statusLabel);

                // Show Local Account Resources & Dev Settings prominently near the top when running local/dev auth.
                if (!MultiplayerClientHub.Auth.IsFirebaseSdkEnabled)
                {
                    AppendLocalResourceControls(scroll, msg => { if (!_closed) _statusLabel.text = msg; });
                    BuildLocalDevPanel(scroll);
                }

                // Mobile Third-Party Sign-In Card
                var authCard = new VisualElement();
                authCard.AddToClassList("friendly-rules-card");
                scroll.Add(authCard);

                var authHeading = new Label("Firebase Third-Party Sign-In (iOS & Android)");
                authHeading.AddToClassList("friendly-section-label");
                authCard.Add(authHeading);

                var authRow = new VisualElement();
                authRow.AddToClassList("friendly-row");
                authCard.Add(authRow);

                _googleBtn = new Button(() => _ = SignInWithGoogleClickedAsync())
                { text = "Sign in with Google", name = "account-signin-google" };
                _googleBtn.AddToClassList("friendly-action-btn");
                _googleBtn.AddToClassList("friendly-primary");
                authRow.Add(_googleBtn);

                _appleBtn = new Button(() => _ = SignInWithAppleClickedAsync())
                { text = "Sign in with Apple", name = "account-signin-apple" };
                _appleBtn.AddToClassList("friendly-action-btn");
                // Show Sign in with Apple prominently on iOS and in Editor preview for App Store Guideline 4.8 compliance.
                var showApple = Application.platform == RuntimePlatform.IPhonePlayer || Application.isEditor;
                _appleBtn.style.display = showApple ? DisplayStyle.Flex : DisplayStyle.None;
                authRow.Add(_appleBtn);

                _guestBtn = new Button(() => _ = SignInGuestClickedAsync())
                { text = "Continue as Guest", name = "account-signin-guest" };
                _guestBtn.AddToClassList("friendly-action-btn");
                authRow.Add(_guestBtn);

                _signOutBtn = new Button(SignOutClicked)
                { text = "Sign Out", name = "account-signout" };
                _signOutBtn.AddToClassList("friendly-action-btn");
                _signOutBtn.AddToClassList("friendly-danger");
                authRow.Add(_signOutBtn);

                if (!MultiplayerClientHub.Auth.IsFirebaseSdkEnabled)
                {
                    var sdkNote = new Label(
                        "Firebase Unity SDK is not yet enabled in this build. Import FirebaseAuth + FirebaseFirestore packages " +
                        "and define FIREBASE_AUTH_SDK;FIREBASE_FIRESTORE_SDK for production mobile sign-in.");
                    sdkNote.AddToClassList("friendly-subtitle");
                    sdkNote.style.marginTop = 6;
                    authCard.Add(sdkNote);
                }

                overlay.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode != KeyCode.Escape) return;
                    Close();
                    evt.StopPropagation();
                });

                MultiplayerClientHub.Auth.AuthStateChanged += RefreshUi;
                MultiplayerClientHub.Profile.ProfileUpdated += OnProfileUpdated;

                RefreshUi();
                if (MultiplayerClientHub.Auth.IsSignedIn)
                    _ = SyncProfileAsync(force: false);

                closeBtn.Focus();
            }

            public void Close()
            {
                if (_closed) return;
                _closed = true;
                MultiplayerClientHub.Auth.AuthStateChanged -= RefreshUi;
                MultiplayerClientHub.Profile.ProfileUpdated -= OnProfileUpdated;
                ScreenMotion.Remove(_overlay, () => _onClosed?.Invoke());
            }

            private void OnProfileUpdated(PlayerProfileView _) => RefreshUi();

            private void RefreshUi()
            {
                if (_closed) return;
                var auth = MultiplayerClientHub.Auth;
                var profile = MultiplayerClientHub.Profile.CurrentProfile;

                _identityTitle.text = auth.IsSignedIn
                    ? (profile?.DisplayName ?? auth.DisplayName)
                    : "Not Signed In";
                _identityMeta.text = auth.IsSignedIn
                    ? $"Provider: {auth.ProviderLabel}  ·  UID: {auth.SubjectId}"
                    : "Sign in with Google, Apple, or Guest to play ranked PvP and save your rating.";

                if (profile?.PvpStats != null)
                {
                    var s = profile.PvpStats;
                    var tier = MultiplayerProfileClientService.GetRankTierName(s.Rating);
                    _pvpRatingLabel.text = $"{tier} · {s.Rating:N0} Elo (Peak {s.PeakRating:N0})";
                    _pvpRecordLabel.text = $"{s.Wins}W - {s.Losses}L - {s.Draws}D · Streak {s.CurrentWinStreak}";
                }
                else
                {
                    _pvpRatingLabel.text = "PvP Rank: Tap Sync Cloud Profile";
                    _pvpRecordLabel.text = string.Empty;
                }

                var linkLabel = auth.IsSignedIn && auth.IsGuest ? "Link " : "Sign in with ";
                _googleBtn.text = linkLabel + "Google";
                _appleBtn.text = linkLabel + "Apple";
                _signOutBtn.SetEnabled(!_busy && auth.IsSignedIn);
                _syncBtn.SetEnabled(!_busy && auth.IsSignedIn);
                _googleBtn.SetEnabled(!_busy);
                _appleBtn.SetEnabled(!_busy);
                _guestBtn.SetEnabled(!_busy);
            }

            private async Task SyncProfileAsync(bool force)
            {
                if (_busy || _closed) return;
                _busy = true;
                RefreshUi();
                _statusLabel.text = "Syncing profile from Cloud Run / Firestore...";
                try
                {
                    var result = await MultiplayerClientHub.Profile.BootstrapAsync(forceRefresh: force);
                    if (_closed) return;
                    _statusLabel.text = result != null && result.Succeeded
                        ? "Cloud profile synced (" + result.Profile.OwnedFighters.Count + " server fighter(s))."
                        : result?.Error?.Message ?? "Could not reach server.";
                }
                finally
                {
                    _busy = false;
                    RefreshUi();
                }
            }

            private async Task SignInWithGoogleClickedAsync()
            {
                if (_busy || _closed) return;
                var auth = MultiplayerClientHub.Auth;
                if (!auth.IsFirebaseSdkEnabled)
                {
                    _statusLabel.text = "Import FirebaseAuth.unitypackage and add FIREBASE_AUTH_SDK to enable Google Sign-In.";
                    return;
                }
                if (auth.GoogleNativeSignInHandler == null)
                {
                    _statusLabel.text = "Attach your native Google Sign-In plugin callback to MultiplayerClientHub.Auth.GoogleNativeSignInHandler.";
                    return;
                }

                _busy = true;
                RefreshUi();
                _statusLabel.text = "Opening Google Sign-In...";
                try
                {
                    var cred = await auth.GoogleNativeSignInHandler();
                    if (_closed) return;
                    if (cred == null || !cred.Succeeded)
                    {
                        _statusLabel.text = cred?.ErrorMessage ?? "Google Sign-In was cancelled.";
                        return;
                    }

                    var res = await auth.SignInWithGoogleAsync(cred.IdToken, cred.AccessTokenOrNonce, linkCurrentGuest: auth.IsGuest);
                    if (_closed) return;
                    _statusLabel.text = res.Succeeded ? "Signed in with Google." : res.ErrorMessage;
                    if (res.Succeeded) await MultiplayerClientHub.Profile.BootstrapAsync(forceRefresh: true);
                }
                finally
                {
                    _busy = false;
                    RefreshUi();
                }
            }

            private async Task SignInWithAppleClickedAsync()
            {
                if (_busy || _closed) return;
                var auth = MultiplayerClientHub.Auth;
                if (!auth.IsFirebaseSdkEnabled)
                {
                    _statusLabel.text = "Import FirebaseAuth.unitypackage and add FIREBASE_AUTH_SDK to enable Sign in with Apple.";
                    return;
                }
                if (auth.AppleNativeSignInHandler == null)
                {
                    _statusLabel.text = "Attach your native iOS Apple Auth callback to MultiplayerClientHub.Auth.AppleNativeSignInHandler.";
                    return;
                }

                _busy = true;
                RefreshUi();
                _statusLabel.text = "Opening Sign in with Apple...";
                try
                {
                    var cred = await auth.AppleNativeSignInHandler();
                    if (_closed) return;
                    if (cred == null || !cred.Succeeded)
                    {
                        _statusLabel.text = cred?.ErrorMessage ?? "Sign in with Apple was cancelled.";
                        return;
                    }

                    var res = await auth.SignInWithAppleAsync(cred.IdToken, cred.AccessTokenOrNonce, linkCurrentGuest: auth.IsGuest);
                    if (_closed) return;
                    _statusLabel.text = res.Succeeded ? "Signed in with Apple." : res.ErrorMessage;
                    if (res.Succeeded) await MultiplayerClientHub.Profile.BootstrapAsync(forceRefresh: true);
                }
                finally
                {
                    _busy = false;
                    RefreshUi();
                }
            }

            private async Task SignInGuestClickedAsync()
            {
                if (_busy || _closed) return;
                _busy = true;
                RefreshUi();
                _statusLabel.text = "Signing in as Guest...";
                try
                {
                    var res = await MultiplayerClientHub.Auth.SignInAnonymouslyAsync();
                    if (_closed) return;
                    _statusLabel.text = res.Succeeded ? "Signed in as Guest." : res.ErrorMessage;
                    if (res.Succeeded) await MultiplayerClientHub.Profile.BootstrapAsync(forceRefresh: true);
                }
                finally
                {
                    _busy = false;
                    RefreshUi();
                }
            }

            private void SignOutClicked()
            {
                if (_busy || _closed) return;
                MultiplayerClientHub.Auth.SignOut();
                _statusLabel.text = "Signed out.";
                RefreshUi();
            }

            private void BuildLocalDevPanel(VisualElement parent)
            {
                var card = new VisualElement();
                card.AddToClassList("friendly-rules-card");
                var heading = new Label("Local Development Account & Server URL");
                heading.AddToClassList("friendly-section-label");
                card.Add(heading);

                var urlField = new TextField("API Server URL") { value = MultiplayerClientHub.Config.ResolvedApiBaseUrl };
                var uidField = new TextField("Dev Account UID") { value = MultiplayerClientHub.Auth.SubjectId };
                var nameField = new TextField("Display Name") { value = MultiplayerClientHub.Auth.DisplayName };
                var applyBtn = new Button(() =>
                {
                    MultiplayerEndpointConfig.SetRuntimeApiBaseUrlOverride(urlField.value);
                    _ = ApplyDevAndBootstrapAsync(uidField.value, nameField.value);
                }) { text = "Switch Dev Account & Bootstrap Profile" };
                applyBtn.AddToClassList("friendly-action-btn");
                applyBtn.AddToClassList("friendly-primary");

                card.Add(urlField);
                card.Add(uidField);
                card.Add(nameField);
                card.Add(applyBtn);
                parent.Add(card);
            }

            private async Task ApplyDevAndBootstrapAsync(string uid, string displayName)
            {
                await MultiplayerClientHub.Auth.SignInDevAsync(uid, displayName);
                await SyncProfileAsync(force: true);
            }
        }
    }
}
