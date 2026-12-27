#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using FightingAllstar.Core.Content;
using UnityEditor;
using UnityEngine;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    /// <summary>Rebuilds the Official Middle–End icon cutouts from assigned character icons.</summary>
    public static class OfficialIconMeshBuilder
    {
        public const string CharacterRoot = "Assets/Project/Data/Character/Official_Phase";
        public const string MeshRoot = "Assets/Project/Art/Character/3D-Mesh/Official-Icons";
        public const string MaterialRoot = "Assets/Project/Art/Character/3D-Material/Official-Icons";

        [MenuItem("Fighting Allstar/Art/Build Official Middle-End Icon Meshes")]
        public static void BuildAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Return to Edit Mode before building icon meshes.");
            var characters = AssetDatabase.FindAssets("t:CharacterObject", new[] { CharacterRoot })
                .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<CharacterObject>)
                .Where(c => c != null && c.MainPhase == CharacterMainPhase.OfficialRelease &&
                    (c.SubPhase == CharacterSubPhase.Middle || c.SubPhase == CharacterSubPhase.Late || c.SubPhase == CharacterSubPhase.META))
                .OrderBy(AssetDatabase.GetAssetPath, StringComparer.OrdinalIgnoreCase).ToArray();
            int built = 0;
            foreach (var character in characters)
            {
                try { if (Build(character)) built++; }
                catch (Exception e) { Debug.LogError(character.name + ": " + e.Message, character); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Built " + built + " of " + characters.Length + " Official Middle-End icon meshes. Characters without an icon are skipped.");
        }

        public static bool Build(CharacterObject character)
        {
            if (character == null || character.FighterIcon == null) return false;
            if (AssetDatabase.GetAssetPath(character.Fighter3DPrefab) != PreReleaseIconMeshBuilder.PrefabPath)
                throw new InvalidOperationException("The character does not use the shared icon prefab.");
            EnsureFolder(MeshRoot); EnsureFolder(MaterialRoot);
            string name = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(character));
            string meshPath = MeshRoot + "/" + name + ".asset";
            string materialPath = MaterialRoot + "/" + name + ".mat";
            if (character.Fighter3DMesh != null && AssetDatabase.GetAssetPath(character.Fighter3DMesh) != meshPath)
                throw new InvalidOperationException("The character has a different authored mesh.");
            string iconPath = AssetDatabase.GetAssetPath(character.FighterIcon);
            var importer = AssetImporter.GetAtPath(iconPath) as TextureImporter;
            if (importer == null || importer.textureType != TextureImporterType.Sprite)
                throw new InvalidOperationException("The icon must be imported as a Sprite.");
            bool readable = importer.isReadable;
            var compression = importer.textureCompression;
            Mesh generated;
            try
            {
                importer.isReadable = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
                if (sprite == null) throw new InvalidOperationException("The icon sprite could not be loaded.");
                generated = IconCutoutMeshGenerator.CreateMesh(sprite.texture, name + " Icon Cutout");
            }
            finally
            {
                importer = (TextureImporter)AssetImporter.GetAtPath(iconPath);
                importer.isReadable = readable; importer.textureCompression = compression;
                importer.SaveAndReimport();
            }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null) { AssetDatabase.CreateAsset(generated, meshPath); mesh = generated; }
            else { EditorUtility.CopySerialized(generated, mesh); UnityEngine.Object.DestroyImmediate(generated); EditorUtility.SetDirty(mesh); }
            var icon = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
            var generatedMaterial = IconCutoutMeshGenerator.CreateMaterial(icon.texture, name + " Icon Cutout");
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null) { AssetDatabase.CreateAsset(generatedMaterial, materialPath); material = generatedMaterial; }
            else { EditorUtility.CopySerialized(generatedMaterial, material); UnityEngine.Object.DestroyImmediate(generatedMaterial); EditorUtility.SetDirty(material); }
            var serialized = new SerializedObject(character);
            serialized.FindProperty("fighter3DMesh").objectReferenceValue = mesh;
            serialized.FindProperty("fighter3DMaterial").objectReferenceValue = material;
            serialized.FindProperty("fighterModelYawOffset").floatValue = 0;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(character);
            return true;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent)) throw new InvalidOperationException("Invalid folder " + path);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
#endif
