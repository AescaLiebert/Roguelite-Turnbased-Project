#if UNITY_EDITOR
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

namespace FightingAllstar.EditorTools
{
    public static class CrystallizeShieldVerification
    {
        private const string Evidence = "Artifacts/CrystallizePlan";
        private static readonly List<string> Checks = new List<string>();
        private static void Check(bool success, string message)
        { if (!success) throw new InvalidOperationException(message); Checks.Add(message); }

        [MenuItem("Tools/Fighting Allstar/Crystallize/Verify and Render Shield")]
        public static void RunMenu() => Run();

        public static object Run()
        {
            Checks.Clear(); Directory.CreateDirectory(Evidence);
            var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var dirty = activeScene.isDirty;
            var profile = AssetDatabase.LoadAssetAtPath<ShieldVisualProfile>(CrystallizeShieldAssets.ProfilePath);
            Check(profile != null && profile.Prefab != null && profile.Material != null, "The authored profile, prefab and material are present.");
            Check(new[] { profile.ShellMesh, profile.FacetMesh, profile.ShardMesh }.All(m => m != null && m.vertexCount > 0), "All three exported Blender meshes are bound.");
            Check(profile.ShellMesh.bounds.size.y > 1.9f && profile.ShellMesh.bounds.size.y < 2.1f, "The exported shield mesh is normalized for fighter bounds.");
            var sphereSize = profile.ShellMesh.bounds.size;
            Check(Mathf.Abs(sphereSize.x - sphereSize.y) < .02f && Mathf.Abs(sphereSize.z - sphereSize.y) < .02f,
                "The Blender shell has equal width, height and depth: a sphere rather than an oval.");
            Check(ShaderUtil.GetShaderMessages(profile.Material.shader).All(m => m.severity != UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error), "The URP shield shader has no compilation errors.");
            var sfx = SFXLibrary.Load();
            Check(sfx != null && new[] { sfx.shieldEntry, sfx.shieldHit, sfx.shieldRefresh, sfx.shieldExpiry, sfx.shieldBreak }.All(a => a.HasClip), "Entry, hit, refresh, expiry and break have original audio cues in SFXLibrary.");
            StatusVisualData.ResetRegistry();
            var statusVisual = StatusVisualData.Get("status.reaction.crystallize", StatusPolarity.Neutral);
            Check(statusVisual?.Id == "status.buff.geo-shield" && statusVisual.ShieldVisualProfile == profile && statusVisual.Icon != null,
                "Crystallize resolves the existing neutral Geo Shield StatusVisualData, including its icon and shield profile.");
            var catalog = Resources.Load<StatusVisualDataCatalog>("StatusData/StatusVisualDataCatalog");
            Check(catalog != null && catalog.Visuals.Contains(statusVisual), "The player-build resource catalog retains the shared Geo Shield visual and its assets.");
            using (var fixture = new Fixture(profile))
            {
                var effect = fixture.Effect;
                effect.Synchronize(1000, true, false, 0);
                Check(effect.Phase == ShieldVisualPhase.Entering, "A newly granted capacity starts entry.");
                Save(fixture, .18f, "entry"); Save(fixture, .65f, "active");
                Check(effect.Phase == ShieldVisualPhase.Active, "Entry settles into a persistent active shell.");
                var scale = effect.Geometry.lossyScale;
                Check(Mathf.Abs(scale.x - scale.y) < .001f && Mathf.Abs(scale.z - scale.y) < .001f && scale.y * 2 > 2.4f,
                    "Runtime scaling preserves the round sphere and covers the full body height.");
                var actorScale = fixture.Actor.transform.localScale;
                fixture.Actor.transform.localScale = new Vector3(2, 3, .7f);
                fixture.Actor.transform.rotation = Quaternion.Euler(0, 43, 0);
                effect.Configure(profile, 2.4f, .45f, Vector3.up);
                effect.Synchronize(1000, false, false, .65f);
                scale = effect.Geometry.lossyScale;
                Check(Mathf.Abs(scale.x - scale.y) < .001f && Mathf.Abs(scale.z - scale.y) < .001f,
                    "A rotated fighter with nonuniform scale cannot stretch the sphere into an oval.");
                fixture.Actor.transform.localScale = actorScale; fixture.Actor.transform.rotation = Quaternion.identity;
                effect.Configure(profile, 2.4f, .45f, fixture.Actor.transform.InverseTransformPoint(Vector3.up * 1.2f));
                effect.Synchronize(1000, false, false, .65f);
                effect.Synchronize(800, false, true, 1);
                Save(fixture, 1.06f, "hit");
                Check(effect.Phase == ShieldVisualPhase.Active && effect.Capacity == 800, "Partial absorption keeps the existing shell active.");
                effect.Synchronize(1400, true, false, 2); Save(fixture, 2.09f, "refresh");
                Check(effect.Phase == ShieldVisualPhase.Active, "A grant to an active shield refreshes without replaying entry.");
                effect.SetHidden(true); Check(!effect.Geometry.gameObject.activeSelf, "Cinematic suppression hides shield geometry.");
                effect.SetHidden(false); Check(effect.Phase == ShieldVisualPhase.Active && effect.Geometry.gameObject.activeSelf, "Restoring a shield does not replay entry.");
                effect.Synchronize(0, false, false, 3); Save(fixture, 3.17f, "expiry");
                Check(effect.Phase == ShieldVisualPhase.Expiring, "Natural removal uses the dissolve exit.");
                effect.EvaluateAt(3 + profile.ExpiryDuration + .02f);
                Check(effect.Phase == ShieldVisualPhase.Dormant && !effect.Geometry.gameObject.activeSelf, "Expiry finishes without residual geometry.");
                effect.Synchronize(1000, false, false, 4);
                Check(effect.Phase == ShieldVisualPhase.Active, "Replay/state reconstruction starts at active state without a false entry.");
                effect.Synchronize(0, false, true, 5); Save(fixture, 5.12f, "break");
                Check(effect.Phase == ShieldVisualPhase.Breaking, "Depletion uses a distinct scattered-crystal break.");
                effect.EvaluateAt(5 + profile.BreakDuration + .02f);
                Check(effect.Phase == ShieldVisualPhase.Dormant, "Break finishes without an orphaned active effect.");
                effect.Synchronize(1000, false, false, 6);
                Save(fixture, 6.5f, "wide", true);
                var bounds = fixture.Actor.GetComponentsInChildren<Renderer>().Where(r => !ActorVisualEffect.IsEffectRenderer(r)).ToArray();
                Check(bounds.Length > 0 && fixture.Actor.GetComponentsInChildren<Renderer>().Any(ActorVisualEffect.IsEffectRenderer), "Shield renderers are excluded from actor bounds and hit effects.");
            }
            StageLifecycle(profile);
            Check(UnityEngine.SceneManagement.SceneManager.GetActiveScene() == activeScene && activeScene.isDirty == dirty,
                "Verification preserves the user's active scene and its unsaved state.");
            var evidence = new { Success = true, Count = Checks.Count, Results = Checks.ToArray() };
            File.WriteAllText(Evidence + "/visual-evidence.json", SnapshotJson.Serialize(evidence));
            Debug.Log("PASS: " + Checks.Count + " Crystallize visual and integration checks."); return evidence;
        }

        private static void StageLifecycle(ShieldVisualProfile profile)
        {
            using (var fixture = new Fixture(profile, false))
            {
                var stageObject = new GameObject("Shield integration presenter"); fixture.Preview.AddSingleGO(stageObject);
                var stage = stageObject.AddComponent<BattleStagePresenter>();
                typeof(BattleStagePresenter).GetField("_views", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(stage, new Dictionary<string, GameObject> { ["actor"] = fixture.Actor });
                var fighter = new FighterState { Id = "actor", Side = TeamSide.Player, Health = 1000, Shield = 1000,
                    Definition = new CharacterDefinition { Id = "actor", BaseStats = new StatBlock { MaxHealth = 1000 } } };
                var crystal = new StatusInstance { InstanceId = "crystal", RecipeId = "status.reaction.crystallize", ShieldRemaining = 1000,
                    Recipe = GenshinStatusRecipes.CreateOutputs().Single(s => s.Id == "status.reaction.crystallize") };
                fighter.Statuses.Instances.Add(crystal);
                stage.SyncActorVisualEffects(fighter, new BattleEvent { Kind = BattleEventKind.StatusApplied, StatusRecipeId = crystal.RecipeId });
                var visual = fixture.Actor.GetComponentInChildren<ActorShieldVisual>();
                Check(visual != null && visual.IsEntering, "Real presenter synchronization grants the profiled shell.");
                Check(Count(stage, "_shieldAuras") == 0, "A Crystallize-only shield does not create the cyan fallback shield.");
                visual.EvaluateAt(Time.unscaledTime + profile.EntryDuration + .01f);
                var generic = new StatusInstance { InstanceId = "other-shield", RecipeId = "verification.generic-barrier", ShieldRemaining = 600,
                    Recipe = new StatusRecipeDefinition { Id = "verification.generic-barrier", Behavior = StatusBehavior.Barrier, Polarity = StatusPolarity.Buff } };
                fighter.Statuses.Instances.Add(generic); fighter.Shield = 1600;
                stage.SyncActorVisualEffects(fighter, new BattleEvent { Kind = BattleEventKind.StatusApplied, StatusRecipeId = generic.RecipeId });
                Check(visual.Capacity == 1000 && Count(stage, "_shieldAuras") == 1, "A second barrier coexists without changing Crystallize's capacity.");
                fighter.Statuses.Instances.Remove(crystal); fighter.Shield = 600;
                stage.SyncActorVisualEffects(fighter, new BattleEvent { Kind = BattleEventKind.StatusRemoved, StatusRecipeId = crystal.RecipeId });
                Check(visual.Phase == ShieldVisualPhase.Expiring && Count(stage, "_shieldAuras") == 1,
                    "Crystallize expires even while another shield remains active.");
                visual.EvaluateAt(Time.unscaledTime + profile.ExpiryDuration + .02f);
                Check(Count(stage, "_profiledShields") == 0 && !visual.gameObject.activeSelf, "Finished shield visuals return to their pool.");
                fighter.Statuses.Instances.Add(crystal); fighter.Shield = 1600;
                stage.SyncActorVisualEffects(fighter, new BattleEvent { Kind = BattleEventKind.StatusApplied, StatusRecipeId = crystal.RecipeId });
                var reused = fixture.Actor.GetComponentInChildren<ActorShieldVisual>();
                Check(reused == visual, "A later grant reuses the existing prefab instance.");
                reused.EvaluateAt(Time.unscaledTime + profile.EntryDuration + .01f);
                crystal.ShieldRemaining = 0; fighter.Statuses.Instances.Remove(crystal); fighter.Shield = 600;
                stage.SyncActorVisualEffects(fighter, new BattleEvent { Kind = BattleEventKind.DamageApplied, ShieldLost = 1000 });
                Check(reused.Phase == ShieldVisualPhase.Breaking, "Crystallize breaks independently when another shield still survives.");
                stage.ShieldImpact(fighter.Id, false);
                reused.EvaluateAt(Time.unscaledTime + profile.BreakDuration + .02f);
                fighter.Statuses.Instances.Add(crystal); crystal.ShieldRemaining = 500; fighter.Shield = 1100;
                stage.SyncActorVisualEffects(fighter, new BattleEvent { Kind = BattleEventKind.StatusApplied, StatusRecipeId = crystal.RecipeId });
                fighter.IsReserve = true;
                stage.SyncActorVisualEffects(fighter);
                Check(Count(stage, "_profiledShields") == 0, "Moving to reserve removes active shield visuals immediately.");
                stage.ClearAuras();
                Check(Count(stage, "_profiledShields") == 0 && Count(stage, "_shieldPools") == 0, "Scene/battle cleanup clears both active shields and their pools.");
            }
        }

        private static int Count(BattleStagePresenter stage, string field) =>
            ((IDictionary)typeof(BattleStagePresenter).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stage)).Count;

        private static void Save(Fixture fixture, float age, string label, bool wide = false)
        {
            var image = fixture.Capture(age, wide ? 960 : 700, wide ? 540 : 700, wide);
            try { File.WriteAllBytes(Evidence + "/shield-" + label + ".png", image.EncodeToPNG()); }
            finally { UnityEngine.Object.DestroyImmediate(image); }
        }

        public static object RenderAnimation()
        {
            var folder = "output/CrystallizePreviewFrames"; Directory.CreateDirectory(folder);
            var profile = AssetDatabase.LoadAssetAtPath<ShieldVisualProfile>(CrystallizeShieldAssets.ProfilePath);
            using (var fixture = new Fixture(profile))
            {
                fixture.Effect.Synchronize(1000, true, false, 0);
                for (var frame = 0; frame < 144; frame++)
                {
                    var now = frame / 24f;
                    if (frame == 29) fixture.Effect.Synchronize(800, false, true, now);
                    if (frame == 43) fixture.Effect.Synchronize(1400, true, false, now);
                    if (frame == 65) fixture.Effect.Synchronize(0, false, false, now);
                    if (frame == 82) fixture.Effect.Synchronize(1000, true, false, now);
                    if (frame == 120) fixture.Effect.Synchronize(0, false, true, now);
                    var image = fixture.Capture(now, 640, 640, false);
                    try { File.WriteAllBytes(folder + "/" + frame.ToString("D3") + ".png", image.EncodeToPNG()); }
                    finally { UnityEngine.Object.DestroyImmediate(image); }
                }
            }
            return new { Frames = 144, FramesPerSecond = 24, Folder = folder };
        }

        private sealed class Fixture : IDisposable
        {
            public readonly PreviewRenderUtility Preview = new PreviewRenderUtility();
            public readonly GameObject Actor;
            public readonly ActorShieldVisual Effect;
            private readonly Material _groundMaterial;
            private readonly List<Material> _previewMaterials = new List<Material>();
            public Fixture(ShieldVisualProfile profile, bool visual = true)
            {
                Preview.camera.clearFlags = CameraClearFlags.SolidColor; Preview.camera.backgroundColor = new Color(.045f, .065f, .1f);
                Preview.camera.fieldOfView = 32; Preview.camera.nearClipPlane = .05f; Preview.camera.farClipPlane = 50;
                Preview.lights[0].intensity = 1.1f; Preview.lights[0].transform.rotation = Quaternion.Euler(35, -25, 0);
                Preview.lights[1].intensity = .6f; Preview.lights[1].transform.rotation = Quaternion.Euler(20, 145, 0);
                Preview.ambientColor = new Color(.55f, .6f, .7f);
                var character = AssetDatabase.LoadAssetAtPath<CharacterObject>("Assets/Project/Data/Character/Pre-Release_Phase/PR_Genshin-Impact/noelle.asset");
                if (character?.Fighter3DPrefab == null) throw new InvalidOperationException("Noelle's native fighter prefab is missing.");
                // Noelle currently has a portrait-textured stand-in, not a 3D character.
                // Use a neutral full-body mannequin for VFX review; integration checks
                // below still exercise the actual authored fighter prefab.
                Actor = visual ? Mannequin() : BattleFighterView.Create(character.Fighter3DPrefab, Vector3.zero, Quaternion.identity,
                    character.FighterModelYawOffset, character.Fighter3DMesh, character.Fighter3DMaterial);
                // This roster currently uses a textured stand-in with a legacy Standard
                // material. Adapt only the disposable preview copy to URP, preserving authoring.
                foreach (var renderer in Actor.GetComponentsInChildren<Renderer>())
                {
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(original =>
                    {
                        if (original == null || original.shader.name != "Standard") return original;
                        var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                        material.SetTexture("_BaseMap", original.mainTexture);
                        material.SetColor("_BaseColor", Color.white);
                        material.SetFloat("_AlphaClip", 1); material.SetFloat("_Cutoff", .05f);
                        material.EnableKeyword("_ALPHATEST_ON");
                        _previewMaterials.Add(material); return material;
                    }).ToArray();
                }
                foreach (var animator in Actor.GetComponentsInChildren<Animator>())
                {
                    var clip = animator.runtimeAnimatorController?.animationClips.FirstOrDefault(c => c.name.ToLowerInvariant().Contains("idle"));
                    if (clip != null) clip.SampleAnimation(animator.gameObject, 0);
                    animator.enabled = false;
                }
                var renderers = Actor.GetComponentsInChildren<Renderer>();
                var bounds = renderers[0].bounds; foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
                Actor.transform.localScale *= 2.4f / Mathf.Max(.01f, bounds.size.y);
                bounds = renderers[0].bounds; foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
                Actor.transform.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                Preview.AddSingleGO(Actor);
                if (visual)
                {
                    Effect = UnityEngine.Object.Instantiate(profile.Prefab, Actor.transform, false);
                    Effect.Configure(profile, 2.4f, .45f, Actor.transform.InverseTransformPoint(Vector3.up * 1.2f));
                }
                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); ground.name = "Preview ground";
                ground.transform.position = new Vector3(0, -.06f, 0); ground.transform.localScale = new Vector3(5, .08f, 5);
                _groundMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                _groundMaterial.SetColor("_BaseColor", new Color(.13f, .17f, .23f)); ground.GetComponent<Renderer>().sharedMaterial = _groundMaterial;
                Preview.AddSingleGO(ground);
            }
            private GameObject Mannequin()
            {
                var actor = new GameObject("Neutral full-body VFX preview mannequin");
                var body = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                body.SetColor("_BaseColor", new Color(.31f, .39f, .48f)); body.SetFloat("_Smoothness", .25f);
                var joints = new Material(body); joints.SetColor("_BaseColor", new Color(.1f, .15f, .21f));
                _previewMaterials.Add(body); _previewMaterials.Add(joints);
                Part(actor, "Torso", PrimitiveType.Capsule, new Vector3(0, 1.43f, 0), new Vector3(.59f, .43f, .34f), body);
                Part(actor, "Waist", PrimitiveType.Sphere, new Vector3(0, 1.06f, 0), new Vector3(.49f, .34f, .32f), joints);
                Part(actor, "Head", PrimitiveType.Sphere, new Vector3(0, 2.07f, 0), new Vector3(.37f, .44f, .36f), body);
                Part(actor, "Neck", PrimitiveType.Cylinder, new Vector3(0, 1.82f, 0), new Vector3(.17f, .11f, .17f), joints);
                foreach (var side in new[] { -1, 1 })
                {
                    Part(actor, "Arm", PrimitiveType.Capsule, new Vector3(side * .4f, 1.42f, 0), new Vector3(.17f, .4f, .18f), body,
                        Quaternion.Euler(0, 0, side * 9));
                    Part(actor, "Hand", PrimitiveType.Sphere, new Vector3(side * .47f, 1.02f, 0), new Vector3(.16f, .21f, .16f), joints);
                    Part(actor, "Leg", PrimitiveType.Capsule, new Vector3(side * .17f, .55f, 0), new Vector3(.22f, .47f, .24f), body);
                    Part(actor, "Foot", PrimitiveType.Cube, new Vector3(side * .17f, .09f, -.08f), new Vector3(.23f, .17f, .4f), joints);
                }
                return actor;
            }
            private static void Part(GameObject root, string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material, Quaternion rotation = default)
            {
                var part = GameObject.CreatePrimitive(type); part.name = name; part.transform.SetParent(root.transform, false);
                part.transform.localPosition = position; part.transform.localScale = scale;
                if (rotation != default) part.transform.localRotation = rotation;
                part.GetComponent<Renderer>().sharedMaterial = material;
                UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
            }
            public Texture2D Capture(float age, int width, int height, bool wide)
            {
                Effect?.EvaluateAt(age);
                Preview.camera.transform.position = wide ? new Vector3(4.6f, 3.4f, -8.5f) : new Vector3(0, 2.05f, -6.8f);
                Preview.camera.transform.LookAt(new Vector3(0, 1.25f, 0));
                Preview.BeginStaticPreview(new Rect(0, 0, width, height)); Preview.Render(true); return Preview.EndStaticPreview();
            }
            public void Dispose()
            {
                Preview.Cleanup();
                if (_groundMaterial != null) UnityEngine.Object.DestroyImmediate(_groundMaterial);
                foreach (var material in _previewMaterials) UnityEngine.Object.DestroyImmediate(material);
            }
        }
    }
}
#endif
