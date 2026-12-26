using System;
using System.IO;
using System.Linq;
using System.Text;
using FightingAllstar.Presentation.Content;
using FightingAllstar.Services.Multiplayer;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace FightingAllstar.EditorTools.Multiplayer
{
    /// <summary>
    /// Unity Editor utilities for configuring MultiplayerEndpointConfig and auditing iOS/Android
    /// mobile multiplayer build readiness (IL2CPP link.xml, Firebase SDK defines, Google/Apple configs, server catalog).
    /// </summary>
    public static class MultiplayerBuildSetupTool
    {
        private const string ConfigAssetPath = "Assets/Project/Resources/MultiplayerEndpointConfig.asset";
        private const string LinkXmlAssetPath = "Assets/Project/link.xml";

        [MenuItem("Tools/Fighting Allstar/Multiplayer/Create or Select Endpoint Config Asset")]
        public static void CreateOrSelectEndpointConfig()
        {
            var existing = AssetDatabase.LoadAssetAtPath<MultiplayerEndpointConfig>(ConfigAssetPath);
            if (existing == null)
            {
                var dir = Path.GetDirectoryName(ConfigAssetPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                existing = ScriptableObject.CreateInstance<MultiplayerEndpointConfig>();
                AssetDatabase.CreateAsset(existing, ConfigAssetPath);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("Created MultiplayerEndpointConfig at " + ConfigAssetPath + ". Set apiBaseUrl to your Cloud Run HTTPS URL.");
            }

            Selection.activeObject = existing;
            EditorGUIUtility.PingObject(existing);
        }

        [MenuItem("Tools/Fighting Allstar/Multiplayer/Run Mobile Production Readiness Check")]
        public static void RunMobileProductionReadinessCheck()
        {
            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var report = new StringBuilder();
            report.AppendLine("=== Fighting Allstar Mobile Multiplayer Readiness Report (iOS & Android) ===");
            var warnings = 0;

            void Check(bool ok, string label, string detail)
            {
                report.AppendLine((ok ? "[OK]   " : "[WARN] ") + label + " — " + detail);
                if (!ok) warnings++;
            }

            // 1. IL2CPP link.xml
            var hasLinkXml = File.Exists(Path.Combine(projectRoot, LinkXmlAssetPath));
            Check(hasLinkXml, "IL2CPP link.xml", hasLinkXml
                ? "Present at " + LinkXmlAssetPath + " (preserves Contracts, Core, Newtonsoft.Json)"
                : "Missing Assets/Project/link.xml; IL2CPP builds may strip JSON DTO constructors.");

            // 2. MultiplayerEndpointConfig asset
            var config = AssetDatabase.LoadAssetAtPath<MultiplayerEndpointConfig>(ConfigAssetPath);
            var hasHttpsProdUrl = config != null &&
                !string.IsNullOrWhiteSpace(config.apiBaseUrl) &&
                config.apiBaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            Check(config != null, "MultiplayerEndpointConfig.asset", config != null
                ? "Present (apiBaseUrl = " + config.apiBaseUrl + ")"
                : "Not created yet; run Tools -> Fighting Allstar -> Multiplayer -> Create or Select Endpoint Config Asset.");
            Check(hasHttpsProdUrl, "Production HTTPS API URL", hasHttpsProdUrl
                ? config.apiBaseUrl
                : "Currently pointing to local/non-HTTPS URL (" + (config?.apiBaseUrl ?? "default http://127.0.0.1:5000") + "); update to Cloud Run HTTPS URL before shipping.");

            // 3. Exported server content catalog
            var catalogPath = Path.Combine(projectRoot, "Server", "FightingAllstar.Server.Api", "content-catalog.json");
            var readyCharacters = CharacterObjectRegistrySO.LoadAll().Count(c => c != null && c.RuntimeReady);
            var hasCatalog = File.Exists(catalogPath);
            Check(hasCatalog, "Server content-catalog.json", hasCatalog
                ? "Found at Server/FightingAllstar.Server.Api/content-catalog.json (Unity runtime-ready fighters: " + readyCharacters + ")"
                : "Not exported yet; run Tools -> Fighting Allstar -> Export Server Content Catalog (JSON) (" + readyCharacters + " runtime-ready fighters found).");

            // 4. Mobile Firebase config files
            var hasAndroidGoogleServices = File.Exists(Path.Combine(Application.dataPath, "google-services.json")) ||
                File.Exists(Path.Combine(Application.streamingAssetsPath, "google-services.json"));
            var hasIosGooglePlist = File.Exists(Path.Combine(Application.dataPath, "GoogleService-Info.plist")) ||
                File.Exists(Path.Combine(Application.streamingAssetsPath, "GoogleService-Info.plist"));
            Check(hasAndroidGoogleServices, "Android google-services.json", hasAndroidGoogleServices
                ? "Found"
                : "Not found under Assets/ or Assets/StreamingAssets/ (required for Android Firebase Auth & Firestore).");
            Check(hasIosGooglePlist, "iOS GoogleService-Info.plist", hasIosGooglePlist
                ? "Found"
                : "Not found under Assets/ or Assets/StreamingAssets/ (required for iOS Firebase Auth & Firestore).");

            // 5. Scripting Define Symbols for Android & iOS
            CheckDefines(NamedBuildTarget.Android, "Android", Check);
            CheckDefines(NamedBuildTarget.iOS, "iOS", Check);

            // 6. .firebaserc check
            var firebaseRcPath = Path.Combine(projectRoot, ".firebaserc");
            var firebaseRcText = File.Exists(firebaseRcPath) ? File.ReadAllText(firebaseRcPath) : string.Empty;
            var rcLooksValid = !string.IsNullOrWhiteSpace(firebaseRcText) && !firebaseRcText.Contains("\"kof-grand-cross\"");
            Check(rcLooksValid, ".firebaserc project ID", rcLooksValid
                ? "Configured"
                : "Currently references legacy project 'kof-grand-cross'; pass --project <your-active-firebase-project-id> (e.g. kof-grand-cross-83da0) or update .firebaserc.");

            report.AppendLine(warnings == 0
                ? "ALL MOBILE PRODUCTION CHECKS PASSED."
                : $"Completed with {warnings} item(s) to finish before App Store / Play Store release.");

            if (warnings == 0) Debug.Log(report.ToString());
            else Debug.LogWarning(report.ToString());
        }

        private static void CheckDefines(NamedBuildTarget target, string label, Action<bool, string, string> check)
        {
            var raw = PlayerSettings.GetScriptingDefineSymbols(target) ?? string.Empty;
            var symbols = raw.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var hasAuth = symbols.Contains("FIREBASE_AUTH_SDK", StringComparer.Ordinal);
            var hasFirestore = symbols.Contains("FIREBASE_FIRESTORE_SDK", StringComparer.Ordinal);
            check(hasAuth && hasFirestore, label + " Firebase SDK Defines",
                hasAuth && hasFirestore
                    ? "FIREBASE_AUTH_SDK + FIREBASE_FIRESTORE_SDK enabled"
                    : "Missing " + (!hasAuth ? "FIREBASE_AUTH_SDK " : "") + (!hasFirestore ? "FIREBASE_FIRESTORE_SDK" : "") +
                      "(add after importing FirebaseAuth.unitypackage & FirebaseFirestore.unitypackage).");
        }
    }
}
