#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace FightingAllstar.EditorTools.Build
{
    /// <summary>
    /// Configures iOS/iPadOS Info.plist keys required for local LAN multiplayer testing
    /// and smoother TestFlight uploads.
    /// </summary>
    public static class IosLocalNetworkPostProcess
    {
        [PostProcessBuild(100)]
        public static void OnPostProcessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS) return;

            var plistPath = Path.Combine(pathToBuiltProject, "Info.plist");
            if (!File.Exists(plistPath)) return;

            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            var root = plist.root;

            // Required on iOS/iPadOS 14+ when connecting to a local LAN server (e.g. http://192.168.x.x:5000).
            if (!root.values.ContainsKey("NSLocalNetworkUsageDescription"))
            {
                root.SetString(
                    "NSLocalNetworkUsageDescription",
                    "Used to connect to a local multiplayer server on your Wi-Fi network for playtesting.");
            }

            // Avoids export-compliance prompts on every TestFlight build (standard HTTPS only).
            if (!root.values.ContainsKey("ITSAppUsesNonExemptEncryption"))
            {
                root.SetBoolean("ITSAppUsesNonExemptEncryption", false);
            }

            // In Development builds, explicitly permit plain HTTP to local LAN hosts under App Transport Security.
            if (EditorUserBuildSettings.development)
            {
                PlistElementDict ats;
                if (root.values.TryGetValue("NSAppTransportSecurity", out var existing) && existing is PlistElementDict dict)
                {
                    ats = dict;
                }
                else
                {
                    ats = root.CreateDict("NSAppTransportSecurity");
                }
                ats.SetBoolean("NSAllowsLocalNetworking", true);
            }

            plist.WriteToFile(plistPath);
        }
    }
}
#endif
