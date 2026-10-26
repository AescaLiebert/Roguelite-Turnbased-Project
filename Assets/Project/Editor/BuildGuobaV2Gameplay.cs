using System;
using System.Linq;
using FightingAllstar.Presentation.Combat;
using UnityEditor;
using UnityEngine;

/// <summary>Connects the reviewed art delivery to the existing Guoba combat profile.</summary>
public static class BuildGuobaV2Gameplay
{
    private const string Root = "Assets/Project/Art/Summons/GuobaV2/";
    private const string ProfilePath = "Assets/Project/Art/Summons/Guoba/Animation/GuobaPresentation.asset";

    [MenuItem("Tools/Fighting Allstar/Summons/Connect Guoba V2 to Gameplay")]
    public static void Connect() => Debug.Log(Build());

    public static string Build()
    {
        var source = Required<GameObject>(Root + "Prefabs/GuobaV2.prefab");
        var profile = Required<BattleEntityPresentationProfile>(ProfilePath);
        var spawn = Clip("Summon");
        var idle = Clip("Idle");
        var attack = Clip("Attack");
        var despawn = Clip("Despawn");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(source);
        try
        {
            model.name = "GuobaV2_Combat";
            var preview = model.GetComponentsInChildren<Transform>(true).Single(t => t.name == "FirePreview");
            preview.gameObject.SetActive(false);
            var emit = new GameObject("Emit").transform;
            emit.SetParent(preview.parent, false);
            emit.localPosition = preview.localPosition;
            emit.localRotation = preview.localRotation;
            // The preview is hidden by scale curves; the combat emitter needs unit scale.
            emit.localScale = Vector3.one;
            var bounds = new Bounds();
            var hasPoint = false;
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.name.EndsWith("_LOD0", StringComparison.Ordinal)))
            {
                var mesh = new Mesh();
                try
                {
                    renderer.BakeMesh(mesh);
                    foreach (var vertex in mesh.vertices)
                    {
                        var local = model.transform.InverseTransformPoint(renderer.transform.TransformPoint(vertex));
                        if (!hasPoint) { bounds = new Bounds(local, Vector3.zero); hasPoint = true; }
                        else bounds.Encapsulate(local);
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(mesh); }
            }
            if (!hasPoint) throw new InvalidOperationException("Guoba V2 has no LOD0 skin geometry.");
            profile.prefab = PrefabUtility.SaveAsPrefabAsset(model, Root + "Prefabs/GuobaV2_Combat.prefab");
            profile.spawn = spawn;
            profile.idle = idle;
            profile.attack = attack;
            profile.despawn = despawn;
            profile.presentationBounds = bounds;
            profile.modelYaw = 180;
            profile.groundToFormation = true;
            profile.emitTime = .48f;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
            return "Guoba V2 connected: seated model, four clips, head-mounted combat emitter, preview flame disabled. Placement, scale, audio and combat rules retained.";
        }
        finally { UnityEngine.Object.DestroyImmediate(model); }
    }

    private static AnimationClip Clip(string role) => Required<AnimationClip>(Root + "Animations/Guoba_" + role + ".anim");
    private static T Required<T>(string path) where T : UnityEngine.Object =>
        AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing Guoba delivery asset: " + path);
}
