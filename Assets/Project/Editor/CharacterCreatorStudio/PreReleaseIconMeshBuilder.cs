#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    /// <summary>Builds the pre-release icon stand-ins used by the shared in-game character prefab.</summary>
    public static class PreReleaseIconMeshBuilder
    {
        public const string PrefabPath = "Assets/Project/Prefabs/In-Game-CharacterPrefab.prefab";
        public const string CharacterRoot = "Assets/Project/Data/Character/Pre-Release_Phase";
        public const string MaterialRoot = "Assets/Project/Art/Character/3D-Material/PR-Mesh";
        private const string WipMaterialTemplatePath = "Assets/Project/Art/Character/3D-Material/andy94.mat";

        public static bool IsExcludedCharacter(CharacterObject character) =>
            character != null && IsSoulCalibur(AssetDatabase.GetAssetPath(character));

        [MenuItem("Fighting Allstar/Art/Build Pre-Release Icon Materials")]
        private static void BuildAllFromMenu()
        {
            Debug.Log(BuildAll());
        }

        public static string BuildAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return "Return to Edit Mode before building character art assets.";

            EnsureFolder(MaterialRoot);

            var characters = AssetDatabase.FindAssets("t:CharacterObject", new[] { CharacterRoot })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => !IsSoulCalibur(path))
                .Select(path => AssetDatabase.LoadAssetAtPath<CharacterObject>(path))
                .Where(character => character != null)
                .OrderBy(character => AssetDatabase.GetAssetPath(character), StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
                return "The shared prefab could not be loaded: " + PrefabPath;

            var built = 0;
            var failures = new List<string>();
            foreach (var character in characters)
            {
                if (TryBuild(character, prefab, out var error)) built++;
                else failures.Add(character.name + ": " + error);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var result = "Built icon material assets for " + built + " of " + characters.Length +
                         " non-Soul Calibur pre-release characters. Shared prefab: " + PrefabPath + ".";
            if (failures.Count > 0) result += "\n\nSkipped:\n" + string.Join("\n", failures);
            return result;
        }

        public static bool TryBuild(CharacterObject character, GameObject prefab, out string error)
        {
            error = null;
            if (character == null) { error = "No character is selected."; return false; }
            if (character.FighterIcon == null) { error = "Character Icon Sprite is not assigned."; return false; }
            if (prefab == null) { error = "The shared in-game character prefab is missing."; return false; }

            var template = AssetDatabase.LoadAssetAtPath<Material>(WipMaterialTemplatePath);
            var shader = template != null ? template.shader : Shader.Find("Standard");
            if (shader == null) { error = "Could not find the Standard shader used by WIP character materials."; return false; }

            try
            {
                EnsureFolder(MaterialRoot);
                var fileName = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(character));
                var material = CreateOrUpdateMaterial(character.FighterIcon, template, shader, fileName + " Icon Material",
                    MaterialRoot + "/" + fileName + ".mat");

                var serialized = new SerializedObject(character);
                serialized.Update();
                SetReference(serialized, "fighter3DPrefab", prefab);
                SetReference(serialized, "fighter3DMesh", null);
                SetReference(serialized, "fighter3DMaterial", material);
                var yaw = serialized.FindProperty("fighterModelYawOffset");
                if (yaw == null) throw new InvalidOperationException("Missing fighterModelYawOffset field.");
                yaw.floatValue = 0f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(character);
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(character);
                AssetDatabase.SaveAssetIfDirty(material);
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        private static Material CreateOrUpdateMaterial(Sprite sprite, Material template, Shader shader, string assetName, string path)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = template != null ? new Material(template) : new Material(shader);
                material.name = assetName;
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
                if (template != null) material.CopyPropertiesFromMaterial(template);
                material.name = assetName;
            }

            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", sprite.texture);
            if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
            return material;
        }

        private static void SetReference(SerializedObject serialized, string propertyName, UnityEngine.Object value)
        {
            var property = serialized.FindProperty(propertyName);
            if (property == null) throw new InvalidOperationException("Missing " + propertyName + " field.");
            property.objectReferenceValue = value;
        }

        private static bool IsSoulCalibur(string assetPath) =>
            assetPath.IndexOf("/PR_Soul-Calibur/", StringComparison.OrdinalIgnoreCase) >= 0;

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            var leaf = Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf))
                throw new InvalidOperationException("Invalid asset folder path: " + path);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
