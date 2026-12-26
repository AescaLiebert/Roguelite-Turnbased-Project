#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FightingAllstar.EditorTools
{
    public static class BuildPyronadoAssets
    {
        public const string Root = "Assets/Project/Art/Summons/Pyronado";
        public const string ProfilePath = Root + "/PyronadoPresentation.asset";
        public const string PrefabPath = Root + "/Prefabs/Pyronado.prefab";
        public const string ShaderPath = Root + "/Shaders/PyronadoVFX.shader";

        [MenuItem("Tools/Fighting Allstar/VFX/Build Pyronado Assets")]
        public static void Build()
        {
            EnsureFolder(Root + "/Textures");
            EnsureFolder(Root + "/Meshes");
            EnsureFolder(Root + "/Materials");
            EnsureFolder(Root + "/Animation");
            EnsureFolder(Root + "/Audio");
            EnsureFolder(Root + "/Prefabs");

            var flameMask = ImportMaskTexture(Root + "/Textures/Pyronado_FlameMask.png", TextureWrapMode.Repeat);
            var glowRamp = ImportMaskTexture(Root + "/Textures/Pyronado_GlowRamp.png", TextureWrapMode.Clamp);

            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("Pyronado URP shader missing or unsupported: " + ShaderPath);

            // 1. Authored mesh assets
            var vortexMesh = SaveMesh(CreateVortexDiscMesh(0.20f, 0.72f, 0.16f, 48, 7), Root + "/Meshes/Pyronado_VortexDisc.asset");
            var whipMesh = SaveMesh(CreateOuterWhipRingMesh(0.42f, 0.80f, 0.12f, 48, 4), Root + "/Meshes/Pyronado_OuterWhipRing.asset");
            var slashMesh = SaveMesh(CreateSlashCrescentMesh(0.42f, 1.05f, 235f, 36, 4), Root + "/Meshes/Pyronado_SlashCrescent.asset");
            var wakeMesh = SaveMesh(CreateTrailArcMesh(0.84f, 1.16f, 88f, 24), Root + "/Meshes/Pyronado_TrailArc.asset");
            var poolMesh = SaveMesh(CreateDiscMesh(1.0f, 28), Root + "/Meshes/Pyronado_GroundPool.asset");
            var gustMesh = SaveMesh(CreateGustRibbonMesh(1.0f, 0.42f, 165f, 24), Root + "/Meshes/Pyronado_GustRibbon.asset");
            var quadMesh = SaveMesh(CreateQuadMesh(), Root + "/Meshes/Pyronado_Quad.asset");

            // 2. Authored URP Materials (bloom-independent 3-tier optical glow)
            var vortexMat = SaveMaterial(Root + "/Materials/Pyronado_VortexDisc.mat", shader, flameMask, glowRamp,
                mode: 0f, subMode: 0f, spin: 2.6f, twist: 1.75f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3005);
            var whipMat = SaveMaterial(Root + "/Materials/Pyronado_OuterWhip.mat", shader, flameMask, glowRamp,
                mode: 0f, subMode: 1f, spin: 3.4f, twist: 2.25f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3006);
            var slashMat = SaveMaterial(Root + "/Materials/Pyronado_SlashArc.mat", shader, flameMask, glowRamp,
                mode: 1f, subMode: 0f, spin: 3.6f, twist: 1.4f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3008);
            var puffMat = SaveMaterial(Root + "/Materials/Pyronado_CelPuff.mat", shader, flameMask, glowRamp,
                mode: 2f, subMode: 0f, spin: 1.2f, twist: 1.0f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3007);
            var poolMat = SaveMaterial(Root + "/Materials/Pyronado_GroundPool.mat", shader, flameMask, glowRamp,
                mode: 3f, subMode: 0f, spin: 0.8f, twist: 1.0f, BlendMode.One, BlendMode.One, 2995);
            var gustMat = SaveMaterial(Root + "/Materials/Pyronado_EnterGust.mat", shader, flameMask, glowRamp,
                mode: 4f, subMode: 0f, spin: 1.8f, twist: 1.0f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3004);
            var wakeMat = SaveMaterial(Root + "/Materials/Pyronado_TrailWake.mat", shader, flameMask, glowRamp,
                mode: 4f, subMode: 1f, spin: 2.8f, twist: 1.0f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3003);
            var emberMat = SaveMaterial(Root + "/Materials/Pyronado_Ember.mat", shader, flameMask, glowRamp,
                mode: 4f, subMode: 2f, spin: 1.0f, twist: 1.0f, BlendMode.One, BlendMode.One, 3009);

            // 3. Authored AnimationClip timing envelopes for BattleEntityPresenter clocks
            var spawnClip = SaveDurationClip(Root + "/Animation/Pyronado_Spawn.anim", 0.85f, false);
            var idleClip = SaveDurationClip(Root + "/Animation/Pyronado_Idle.anim", 1.50f, true);
            var attackClip = SaveDurationClip(Root + "/Animation/Pyronado_Attack.anim", 1.05f, false);
            var despawnClip = SaveDurationClip(Root + "/Animation/Pyronado_Despawn.anim", 0.55f, false);

            // 4. Synthesized Pyro audio cues
            var spawnSfx = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/Pyronado_spawn.wav");
            var attackSfx = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/Pyronado_attack.wav");
            var despawnSfx = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/Pyronado_despawn.wav");

            // 5. Build Prefab in isolated preview scene
            var scratch = EditorSceneManager.NewPreviewScene();
            GameObject savedPrefab;
            try
            {
                var root = new GameObject("Pyronado");
                SceneManager.MoveGameObjectToScene(root, scratch);
                var timeline = root.AddComponent<PyronadoVisualTimeline>();

                var emit = new GameObject("Emit").transform;
                emit.SetParent(root.transform, false);
                emit.localPosition = new Vector3(0f, 0.72f, 1.25f);

                // Wheel assembly
                var wheelPivot = new GameObject("WheelPivot").transform;
                wheelPivot.SetParent(root.transform, false);
                timeline.wheelPivot = wheelPivot;

                var (discGo, discRend) = MakeMeshChild("VortexDisc", wheelPivot, vortexMesh, vortexMat);
                timeline.vortexDisc = discGo.transform;
                timeline.vortexDiscRenderer = discRend;

                var (whipGo, whipRend) = MakeMeshChild("OuterWhipRing", wheelPivot, whipMesh, whipMat);
                whipGo.transform.localPosition = Vector3.up * 0.06f;
                timeline.outerWhipRing = whipGo.transform;
                timeline.outerWhipRingRenderer = whipRend;

                // Orbital wake & ground pool
                var (wakeGo, wakeRend) = MakeMeshChild("TrailWake", root.transform, wakeMesh, wakeMat);
                timeline.trailWake = wakeGo.transform;
                timeline.trailWakeRenderer = wakeRend;

                var (poolGo, poolRend) = MakeMeshChild("GroundPool", root.transform, poolMesh, poolMat);
                timeline.groundPool = poolGo.transform;
                timeline.groundPoolRenderer = poolRend;

                // Enter wind gusts (x3)
                var gustsRoot = new GameObject("EnterGusts").transform;
                gustsRoot.SetParent(root.transform, false);
                timeline.enterGusts = new Transform[3];
                timeline.enterGustRenderers = new Renderer[3];
                for (var i = 0; i < 3; i++)
                {
                    var (g, r) = MakeMeshChild("Gust_" + i, gustsRoot, gustMesh, gustMat);
                    timeline.enterGusts[i] = g.transform;
                    timeline.enterGustRenderers[i] = r;
                }

                // Enter cross-slashes (x3)
                var enterSlashRoot = new GameObject("EnterSlashes").transform;
                enterSlashRoot.SetParent(root.transform, false);
                timeline.enterSlashes = new Transform[3];
                timeline.enterSlashRenderers = new Renderer[3];
                for (var i = 0; i < 3; i++)
                {
                    var (g, r) = MakeMeshChild("EnterSlash_" + i, enterSlashRoot, slashMesh, slashMat);
                    timeline.enterSlashes[i] = g.transform;
                    timeline.enterSlashRenderers[i] = r;
                }

                // Acting wider forward slashes (x2 stacked crescents)
                var slashRoot = new GameObject("ActingSlashRoot").transform;
                slashRoot.SetParent(root.transform, false);
                timeline.slashRoot = slashRoot;
                timeline.actingSlashes = new Transform[2];
                timeline.actingSlashRenderers = new Renderer[2];
                for (var i = 0; i < 2; i++)
                {
                    var (g, r) = MakeMeshChild("ActingForwardSlash_" + i, slashRoot, slashMesh, slashMat);
                    timeline.actingSlashes[i] = g.transform;
                    timeline.actingSlashRenderers[i] = r;
                }

                // Cel-eroding fireball puffs (x5)
                var puffsRoot = new GameObject("CelFireballPuffs").transform;
                puffsRoot.SetParent(root.transform, false);
                timeline.celPuffs = new Transform[5];
                timeline.celPuffRenderers = new Renderer[5];
                for (var i = 0; i < 5; i++)
                {
                    var (g, r) = MakeMeshChild("CelPuff_" + i, puffsRoot, quadMesh, puffMat);
                    timeline.celPuffs[i] = g.transform;
                    timeline.celPuffRenderers[i] = r;
                }

                // Rising glowing embers (x16)
                var embersRoot = new GameObject("Embers").transform;
                embersRoot.SetParent(root.transform, false);
                timeline.embers = new Transform[16];
                timeline.emberRenderers = new Renderer[16];
                for (var i = 0; i < 16; i++)
                {
                    var (g, r) = MakeMeshChild("Ember_" + i, embersRoot, quadMesh, emberMat);
                    timeline.embers[i] = g.transform;
                    timeline.emberRenderers[i] = r;
                }

                savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scratch);
            }

            // 6. Wire PyronadoPresentation.asset & BattleEntityPresentationCatalog.asset
            var profile = AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<BattleEntityPresentationProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            profile.definitionId = "summon.pyronado";
            profile.prefab = savedPrefab;
            profile.teamFront = false;
            profile.followFormation = false;
            profile.groundToFormation = true;
            profile.placement = BattleEntityPlacement.OwnerRelativeFixed;
            profile.placementOffset = Vector3.zero;
            profile.modelScale = 2.5f;
            profile.modelYaw = 0f;
            profile.presentationBounds = new Bounds(new Vector3(0f, 0.85f, 0f), new Vector3(3.2f, 1.7f, 3.2f));
            profile.spawn = spawnClip;
            profile.idle = idleClip;
            profile.attack = attackClip;
            profile.despawn = despawnClip;
            profile.revealTime = 0.30f;
            profile.emitTime = 0.48f;
            profile.effectColor = new Color(1f, 0.36f, 0.05f, 1f);
            var sfx = SFXLibrary.Load();
            if (sfx != null)
            {
                var idx = sfx.entities.FindIndex(e => e.definitionId == profile.definitionId);
                var set = idx >= 0 ? sfx.entities[idx] : new EntitySfxSet { definitionId = profile.definitionId };
                if (!set.spawn.HasClip) set.spawn = new SfxEntry(spawnSfx, 1f, 1f);
                if (!set.attack.HasClip) set.attack = new SfxEntry(attackSfx, 1f, 1f);
                if (!set.despawn.HasClip) set.despawn = new SfxEntry(despawnSfx, 1f, 1f);
                if (idx >= 0) sfx.entities[idx] = set; else sfx.entities.Add(set);
                EditorUtility.SetDirty(sfx);
                SFXLibrary.ClearCache();
            }
            EditorUtility.SetDirty(profile);

            const string catalogPath = "Assets/Project/Resources/BattleEntityPresentationCatalog.asset";
            var catalog = AssetDatabase.LoadAssetAtPath<BattleEntityPresentationCatalog>(catalogPath);
            if (catalog != null && !catalog.profiles.Contains(profile))
            {
                catalog.profiles.RemoveAll(p => p == null || p.definitionId == profile.definitionId);
                catalog.profiles.Add(profile);
                EditorUtility.SetDirty(catalog);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("Pyronado authored VFX assets built: textures, meshes, URP shader/materials, clips, prefab, and presentation profile.");
        }

        private static (GameObject, MeshRenderer) MakeMeshChild(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var rend = go.AddComponent<MeshRenderer>();
            rend.sharedMaterial = mat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            rend.lightProbeUsage = LightProbeUsage.Off;
            rend.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return (go, rend);
        }

        private static Texture2D ImportMaskTexture(string path, TextureWrapMode wrap)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                ti.sRGBTexture = false;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.wrapMode = wrap;
                ti.mipmapEnabled = true;
                ti.filterMode = FilterMode.Bilinear;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null) throw new FileNotFoundException("Missing Pyronado texture: " + path);
            return tex;
        }

        private static Material SaveMaterial(string path, Shader shader, Texture2D flameMask, Texture2D glowRamp,
            float mode, float subMode, float spin, float twist, BlendMode src, BlendMode dst, int queue)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            mat.enableInstancing = false;
            mat.SetTexture("_FlameMask", flameMask);
            mat.SetTexture("_GlowRamp", glowRamp);
            mat.SetColor("_CoreColor", new Color(2.15f, 1.85f, 0.78f, 1f));
            mat.SetColor("_MidColor", new Color(1.38f, 0.50f, 0.05f, 1f));
            mat.SetColor("_RimColor", new Color(0.88f, 0.085f, 0.018f, 1f));
            mat.SetColor("_ContrastColor", new Color(0.06f, 0.01f, 0.008f, 1f));
            mat.SetFloat("_Mode", mode);
            mat.SetFloat("_SubMode", subMode);
            mat.SetFloat("_SpinSpeed", spin);
            mat.SetFloat("_SpiralTwist", twist);
            mat.SetFloat("_SrcBlend", (float)src);
            mat.SetFloat("_DstBlend", (float)dst);
            mat.renderQueue = queue;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static AnimationClip SaveDurationClip(string path, float duration, bool loop)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
            clip.ClearCurves();
            // Anchor curve so Unity honors exact clip.length without disturbing timeline transforms
            clip.SetCurve("WheelPivot", typeof(Transform), "m_LocalPosition.x", new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(duration, 0f)));
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static Mesh SaveMesh(Mesh mesh, string path)
        {
            mesh.name = Path.GetFileNameWithoutExtension(path);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            existing.Clear();
            existing.name = mesh.name;
            existing.vertices = mesh.vertices;
            existing.normals = mesh.normals;
            existing.uv = mesh.uv;
            existing.colors = mesh.colors;
            existing.triangles = mesh.triangles;
            existing.RecalculateBounds();
            existing.UploadMeshData(false);
            UnityEngine.Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static Mesh CreateVortexDiscMesh(float innerR, float outerR, float domeHeight, int segs, int rings)
        {
            var verts = new Vector3[(segs + 1) * (rings + 1)];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[segs * rings * 6];
            var ti = 0;
            for (var r = 0; r <= rings; r++)
            {
                var v = r / (float)rings;
                var rad = Mathf.Lerp(innerR, outerR, v);
                var y = Mathf.Sin(v * Mathf.PI) * domeHeight;
                for (var s = 0; s <= segs; s++)
                {
                    var u = s / (float)segs;
                    var ang = u * Mathf.PI * 2f;
                    var idx = r * (segs + 1) + s;
                    verts[idx] = new Vector3(Mathf.Sin(ang) * rad, y, Mathf.Cos(ang) * rad);
                    uvs[idx] = new Vector2(u, v);
                    cols[idx] = Color.white;
                    if (r < rings && s < segs)
                    {
                        var a = idx; var b = idx + 1; var c = idx + segs + 1; var d = c + 1;
                        tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                        tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                    }
                }
            }
            var m = new Mesh { name = "Pyronado_VortexDisc", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        private static Mesh CreateOuterWhipRingMesh(float innerR, float outerR, float waveHeight, int segs, int rings)
        {
            var verts = new Vector3[(segs + 1) * (rings + 1)];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[segs * rings * 6];
            var ti = 0;
            for (var r = 0; r <= rings; r++)
            {
                var v = r / (float)rings;
                var rad = Mathf.Lerp(innerR, outerR, v);
                for (var s = 0; s <= segs; s++)
                {
                    var u = s / (float)segs;
                    var ang = u * Mathf.PI * 2f;
                    var y = (v * 0.55f + 0.45f * Mathf.Sin(ang * 3f)) * waveHeight * v;
                    var idx = r * (segs + 1) + s;
                    verts[idx] = new Vector3(Mathf.Sin(ang) * rad, y, Mathf.Cos(ang) * rad);
                    uvs[idx] = new Vector2(u, v);
                    cols[idx] = Color.white;
                    if (r < rings && s < segs)
                    {
                        var a = idx; var b = idx + 1; var c = idx + segs + 1; var d = c + 1;
                        tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                        tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                    }
                }
            }
            var m = new Mesh { name = "Pyronado_OuterWhipRing", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        private static Mesh CreateSlashCrescentMesh(float innerR, float outerR, float arcDeg, int segs, int rings)
        {
            var verts = new Vector3[(segs + 1) * (rings + 1)];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[segs * rings * 6];
            var ti = 0;
            var arcRad = arcDeg * Mathf.Deg2Rad;
            for (var r = 0; r <= rings; r++)
            {
                var v = r / (float)rings;
                for (var s = 0; s <= segs; s++)
                {
                    var u = s / (float)segs;
                    var ang = (u - 0.5f) * arcRad;
                    // Crescent thickness peaks near leading-mid section and tapers smoothly at tips
                    var widthFactor = Mathf.Max(0f, Mathf.Sin(u * Mathf.PI));
                    var rIn = Mathf.Lerp(outerR * 0.88f, innerR, Mathf.Pow(widthFactor, 0.72f));
                    var rOut = Mathf.Lerp(outerR * 0.94f, outerR, Mathf.Pow(widthFactor, 0.5f));
                    var rad = Mathf.Lerp(rIn, rOut, v);
                    var y = Mathf.Sin(v * Mathf.PI) * 0.06f * widthFactor;
                    var idx = r * (segs + 1) + s;
                    verts[idx] = new Vector3(Mathf.Sin(ang) * rad, y, Mathf.Cos(ang) * rad);
                    uvs[idx] = new Vector2(u, v);
                    cols[idx] = Color.white;
                    if (r < rings && s < segs)
                    {
                        var a = idx; var b = idx + 1; var c = idx + segs + 1; var d = c + 1;
                        tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                        tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                    }
                }
            }
            var m = new Mesh { name = "Pyronado_SlashCrescent", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        private static Mesh CreateTrailArcMesh(float innerR, float outerR, float arcDeg, int segs)
        {
            var verts = new Vector3[(segs + 1) * 2];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[segs * 6];
            var arcRad = arcDeg * Mathf.Deg2Rad;
            for (var s = 0; s <= segs; s++)
            {
                var u = s / (float)segs; // 0 = tail behind wheel, 1 = wheel head
                var ang = -(1f - u) * arcRad;
                var taper = Mathf.Lerp(0.25f, 1.0f, u);
                var mid = (innerR + outerR) * 0.5f;
                var halfW = (outerR - innerR) * 0.5f * taper;
                var r0 = mid - halfW;
                var r1 = mid + halfW;
                verts[s * 2] = new Vector3(Mathf.Sin(ang) * r0, 0f, Mathf.Cos(ang) * r0);
                verts[s * 2 + 1] = new Vector3(Mathf.Sin(ang) * r1, 0.04f * u, Mathf.Cos(ang) * r1);
                uvs[s * 2] = new Vector2(u, 0f);
                uvs[s * 2 + 1] = new Vector2(u, 1f);
                cols[s * 2] = cols[s * 2 + 1] = Color.white;
                if (s < segs)
                {
                    var a = s * 2; var b = a + 1; var c = a + 2; var d = a + 3;
                    tris[s * 6] = a; tris[s * 6 + 1] = c; tris[s * 6 + 2] = b;
                    tris[s * 6 + 3] = b; tris[s * 6 + 4] = c; tris[s * 6 + 5] = d;
                }
            }
            var m = new Mesh { name = "Pyronado_TrailArc", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        private static Mesh CreateGustRibbonMesh(float radius, float height, float arcDeg, int segs)
        {
            var verts = new Vector3[(segs + 1) * 2];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[segs * 6];
            var arcRad = arcDeg * Mathf.Deg2Rad;
            for (var s = 0; s <= segs; s++)
            {
                var u = s / (float)segs;
                var ang = (u - 0.5f) * arcRad;
                var r = radius * (1f + 0.14f * (1f - u));
                var h = height * Mathf.Max(0f, Mathf.Sin(u * Mathf.PI));
                verts[s * 2] = new Vector3(Mathf.Sin(ang) * r, -h * 0.5f, Mathf.Cos(ang) * r);
                verts[s * 2 + 1] = new Vector3(Mathf.Sin(ang) * (r * 0.94f), h * 0.5f, Mathf.Cos(ang) * (r * 0.94f));
                uvs[s * 2] = new Vector2(u, 0f);
                uvs[s * 2 + 1] = new Vector2(u, 1f);
                cols[s * 2] = cols[s * 2 + 1] = Color.white;
                if (s < segs)
                {
                    var a = s * 2; var b = a + 1; var c = a + 2; var d = a + 3;
                    tris[s * 6] = a; tris[s * 6 + 1] = b; tris[s * 6 + 2] = c;
                    tris[s * 6 + 3] = b; tris[s * 6 + 4] = d; tris[s * 6 + 5] = c;
                }
            }
            var m = new Mesh { name = "Pyronado_GustRibbon", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        private static Mesh CreateDiscMesh(float radius, int segs)
        {
            var verts = new Vector3[segs + 1];
            var uvs = new Vector2[segs + 1];
            var cols = new Color[segs + 1];
            var tris = new int[segs * 3];
            verts[0] = Vector3.zero; uvs[0] = new Vector2(0.5f, 0.5f); cols[0] = Color.white;
            for (var i = 0; i < segs; i++)
            {
                var a = i * Mathf.PI * 2f / segs;
                verts[i + 1] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                uvs[i + 1] = new Vector2(Mathf.Cos(a) * 0.5f + 0.5f, Mathf.Sin(a) * 0.5f + 0.5f);
                cols[i + 1] = Color.white;
                tris[i * 3] = 0; tris[i * 3 + 1] = (i + 1) % segs + 1; tris[i * 3 + 2] = i + 1;
            }
            var m = new Mesh { name = "Pyronado_GroundPool", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        private static Mesh CreateQuadMesh()
        {
            var m = new Mesh
            {
                name = "Pyronado_Quad",
                vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) },
                uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) },
                colors = new[] { Color.white, Color.white, Color.white, Color.white },
                triangles = new[] { 0, 2, 1, 1, 2, 3 }
            };
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
#endif
