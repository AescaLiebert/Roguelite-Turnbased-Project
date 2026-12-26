#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FightingAllstar.EditorTools
{
    public static class CrystallizeShieldAssets
    {
        public const string Root = "Assets/Project/Art/VFX/Crystallize";
        public const string ProfilePath = Root + "/CrystallizeShieldVisual.asset";
        public const string StatusPath = "Assets/Project/Data/StatusData/ElementalStatusData/em-GeoShield.asset";

        [MenuItem("Tools/Fighting Allstar/Crystallize/Build Shield Assets")]
        public static void Build()
        {
            Folder(Root + "/Materials"); Folder(Root + "/Meshes"); Folder(Root + "/Prefabs");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Meshes/CrystallizeShield.fbx");
            if (model == null) throw new InvalidOperationException("Export Blender meshes with Tools/Crystallize/BuildMeshes.py first.");
            var profile = LoadOrCreate<ShieldVisualProfile>(ProfilePath);
            profile.ShellMesh = Bake(model, "CrystallizeShell");
            profile.FacetMesh = Bake(model, "CrystallizeFacet");
            profile.ShardMesh = Bake(model, "CrystallizeShard");
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Project/Shaders/CrystallizeShield.shader");
            if (shader == null || !shader.isSupported) throw new InvalidOperationException("Crystallize URP shader is unavailable or unsupported.");
            var materialPath = Root + "/Materials/CrystallizeGold.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, materialPath); }
            material.shader = shader; material.enableInstancing = true;
            material.SetColor("_Tint", profile.Tint); material.SetColor("_EdgeTint", profile.EdgeTint);
            material.SetFloat("_FaceOpacity", profile.SurfaceOpacity); material.SetFloat("_EdgeOpacity", profile.EdgeOpacity);
            profile.Material = material;
            var sfx = SFXLibrary.Load();
            if (sfx != null)
            {
                if (!sfx.shieldEntry.HasClip) sfx.shieldEntry = new SfxEntry(Audio("CrystalEntry"), .2f, 1f);
                if (!sfx.shieldHit.HasClip) sfx.shieldHit = new SfxEntry(Audio("CrystalHit"), .2f, 1f);
                if (!sfx.shieldRefresh.HasClip) sfx.shieldRefresh = new SfxEntry(Audio("CrystalRefresh"), .2f, 1f);
                if (!sfx.shieldExpiry.HasClip) sfx.shieldExpiry = new SfxEntry(Audio("CrystalExpiry"), .2f, 1f);
                if (!sfx.shieldBreak.HasClip) sfx.shieldBreak = new SfxEntry(Audio("CrystalBreak"), .2f, 1f);
                EditorUtility.SetDirty(sfx);
                SFXLibrary.ClearCache();
            }
            var scratch = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject("Crystallize Shield"); SceneManager.MoveGameObjectToScene(root, scratch);
                var visual = root.AddComponent<ActorShieldVisual>(); visual.BuildForProfile(profile);
                var saved = PrefabUtility.SaveAsPrefabAsset(root, Root + "/Prefabs/CrystallizeShield.prefab");
                profile.Prefab = saved.GetComponent<ActorShieldVisual>();
            }
            finally { EditorSceneManager.ClosePreviewScene(scratch); }
            var status = LoadOrCreate<StatusVisualData>(StatusPath);
            var fields = new SerializedObject(status);
            fields.FindProperty("id").stringValue = "status.buff.geo-shield";
            fields.FindProperty("displayName").stringValue = "Geo Shield";
            fields.FindProperty("polarity").enumValueIndex = (int)StatusPolarity.Neutral;
            fields.FindProperty("actorVisualEffect").enumValueIndex = (int)ActorVisualEffectKind.Automatic;
            fields.FindProperty("shieldVisualProfile").objectReferenceValue = profile;
            var keywords = fields.FindProperty("keywords");
            keywords.arraySize = 4;
            keywords.GetArrayElementAtIndex(0).stringValue = "Geo Shield";
            keywords.GetArrayElementAtIndex(1).stringValue = "status.buff.geo-shield";
            keywords.GetArrayElementAtIndex(2).stringValue = "status.reaction.crystallize";
            keywords.GetArrayElementAtIndex(3).stringValue = "Crystallize";
            fields.FindProperty("description").stringValue = "Absorbs incoming damage until depleted or until the start of the holder's second turn.";
            fields.ApplyModifiedPropertiesWithoutUndo();
            var catalog = AssetDatabase.LoadAssetAtPath<StatusVisualDataCatalog>("Assets/Resources/StatusData/StatusVisualDataCatalog.asset");
            if (catalog == null) throw new InvalidOperationException("The player-build status visual catalog is missing.");
            if (!catalog.Visuals.Contains(status))
            {
                var serialized = new SerializedObject(catalog); var list = serialized.FindProperty("visuals");
                list.InsertArrayElementAtIndex(list.arraySize); list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = status;
                serialized.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(catalog);
            }
            EditorUtility.SetDirty(profile); EditorUtility.SetDirty(material); EditorUtility.SetDirty(status);
            AssetDatabase.SaveAssets(); StatusVisualData.ResetRegistry();
            Debug.Log("Crystallize shield assets built: Blender geometry, URP material, prefab, visual profile, audio and player catalog.");
        }

        private static AudioClip Audio(string name)
        {
            var path = Root + "/Audio/" + name + ".wav";
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer != null)
            {
                var settings = importer.defaultSampleSettings; settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.PCM; importer.defaultSampleSettings = settings;
                importer.forceToMono = true; importer.SaveAndReimport();
            }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) throw new InvalidOperationException("Restore the authored shield recording at " + path);
            return clip;
        }

        private static Mesh Bake(GameObject model, string name)
        {
            var source = model.GetComponentsInChildren<MeshFilter>(true).Single(f => f.sharedMesh != null && (f.name == name || f.sharedMesh.name == name));
            var vertices = source.sharedMesh.vertices;
            var matrix = source.transform.localToWorldMatrix;
            var bounds = new Bounds(matrix.MultiplyPoint3x4(vertices[0]), Vector3.zero);
            for (var i = 0; i < vertices.Length; i++) { vertices[i] = matrix.MultiplyPoint3x4(vertices[i]); bounds.Encapsulate(vertices[i]); }
            var scale = 2 / Mathf.Max(.001f, bounds.size.y);
            for (var i = 0; i < vertices.Length; i++) vertices[i] = (vertices[i] - bounds.center) * scale;
            var mesh = new Mesh { name = name, vertices = vertices, triangles = source.sharedMesh.triangles, uv = source.sharedMesh.uv };
            var normals = source.sharedMesh.normals;
            for (var i = 0; i < normals.Length; i++) normals[i] = matrix.MultiplyVector(normals[i]).normalized;
            mesh.normals = normals; mesh.RecalculateBounds();
            var path = Root + "/Meshes/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); EditorUtility.SetDirty(existing); return existing;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            Folder(Path.GetDirectoryName(path).Replace('\\', '/'));
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>(); AssetDatabase.CreateAsset(asset, path); return asset;
        }
        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/'); Folder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
#endif
