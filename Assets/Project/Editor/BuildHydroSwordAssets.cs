#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FightingAllstar.EditorTools
{
    public static class BuildHydroSwordAssets
    {
        public const string Root = "Assets/Project/Art/VFX/HydroSwords";
        public const string PrefabPath = Root + "/Prefabs/HydroSwordOrbit.prefab";
        public const string ResourcesPrefabPath = "Assets/Project/Resources/HydroSwordOrbit.prefab";
        public const string ShaderPath = Root + "/Shaders/HydroSwordVFX.shader";
        public const string RaincutterStatusPath = "Assets/Project/Data/StatusData/ElementalStatusData/gi-xingqiu-rain-cutter.asset";
        public const string GuhuaSwordStatusPath = "Assets/Project/Data/StatusData/ElementalStatusData/gi-xingqiu-guhau-sword.asset";

        [MenuItem("Tools/Fighting Allstar/VFX/Build Hydro Sword Assets")]
        public static void Build()
        {
            EnsureFolder(Root + "/Textures");
            EnsureFolder(Root + "/Meshes");
            EnsureFolder(Root + "/Materials");
            EnsureFolder(Root + "/Prefabs");
            EnsureFolder("Assets/Project/Resources");

            var causticMask = ImportMaskTexture(Root + "/Textures/HydroSword_CausticMask.png", TextureWrapMode.Repeat);
            var flareMask = ImportMaskTexture(Root + "/Textures/HydroSword_FlareMask.png", TextureWrapMode.Clamp);

            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("HydroSword URP shader missing or unsupported: " + ShaderPath);

            // 1. Authored mesh assets
            var jianMesh = SaveMesh(CreateJianSwordMesh(), Root + "/Meshes/HydroSword_JianBlade.asset");
            var haloMesh = SaveMesh(CreateCrossedQuadMesh(2.25f, 1.18f), Root + "/Meshes/HydroSword_HaloSheath.asset");
            var flareMesh = SaveMesh(CreateQuadMesh(1.0f, 1.0f), Root + "/Meshes/HydroSword_MedallionFlare.asset");
            var veilMesh = SaveMesh(CreateWaterVeilRingMesh(1.0f, 1.0f, 36, 3), Root + "/Meshes/HydroSword_WaterVeilRing.asset");
            var wakeMesh = SaveMesh(CreateWakeArcMesh(1.0f, 0.92f, 40f, 16), Root + "/Meshes/HydroSword_WakeArc.asset");
            var rippleMesh = SaveMesh(CreateDiscMesh(1.0f, 28), Root + "/Meshes/HydroSword_RippleDisc.asset");
            var boltMesh = SaveMesh(CreateVolleyBoltMesh(), Root + "/Meshes/HydroSword_VolleyBolt.asset");
            var dropMesh = SaveMesh(CreateQuadMesh(1.0f, 1.0f), Root + "/Meshes/HydroSword_DropletQuad.asset");

            // 2. Authored URP Materials (bloom-independent sapphire contrast + electric cyan + white-cyan core)
            var bladeMat = SaveMaterial(Root + "/Materials/HydroSword_Blade.mat", shader, causticMask, flareMask,
                mode: 0f, subMode: 0f, flow: 1.25f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3010);
            var haloMat = SaveMaterial(Root + "/Materials/HydroSword_Halo.mat", shader, causticMask, flareMask,
                mode: 1f, subMode: 0f, flow: 0.95f, BlendMode.One, BlendMode.One, 3009);
            var medallionMat = SaveMaterial(Root + "/Materials/HydroSword_Medallion.mat", shader, causticMask, flareMask,
                mode: 2f, subMode: 0f, flow: 1.0f, BlendMode.One, BlendMode.One, 3012);
            var veilMat = SaveMaterial(Root + "/Materials/HydroSword_WaterVeil.mat", shader, causticMask, flareMask,
                mode: 3f, subMode: 0f, flow: 0.9f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3007);
            var wakeMat = SaveMaterial(Root + "/Materials/HydroSword_Wake.mat", shader, causticMask, flareMask,
                mode: 4f, subMode: 0f, flow: 1.4f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3008);
            var rippleMat = SaveMaterial(Root + "/Materials/HydroSword_Ripple.mat", shader, causticMask, flareMask,
                mode: 4f, subMode: 1f, flow: 1.0f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3011);
            var dropletMat = SaveMaterial(Root + "/Materials/HydroSword_Droplet.mat", shader, causticMask, flareMask,
                mode: 4f, subMode: 2f, flow: 1.0f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3011);
            var boltMat = SaveMaterial(Root + "/Materials/HydroSword_VolleyBolt.mat", shader, causticMask, flareMask,
                mode: 4f, subMode: 3f, flow: 3.2f, BlendMode.One, BlendMode.OneMinusSrcAlpha, 3013);

            // 3. Build shared HydroSwordOrbit prefab (both art path & Resources runtime path)
            var scratch = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject("HydroSwordOrbit");
                SceneManager.MoveGameObjectToScene(root, scratch);
                var visual = root.AddComponent<HydroSwordOrbitVisual>();

                const int maxSwords = 4;
                visual.swordSlots = new Transform[maxSwords];
                visual.swordBladeRenderers = new Renderer[maxSwords];
                visual.swordHaloRenderers = new Renderer[maxSwords];
                visual.medallionFlares = new Transform[maxSwords];
                visual.medallionFlareRenderers = new Renderer[maxSwords];
                visual.wakeArcs = new Transform[maxSwords];
                visual.wakeArcRenderers = new Renderer[maxSwords];

                var swordsRoot = new GameObject("Swords").transform;
                swordsRoot.SetParent(root.transform, false);
                var wakesRoot = new GameObject("WakeArcs").transform;
                wakesRoot.SetParent(root.transform, false);

                for (var i = 0; i < maxSwords; i++)
                {
                    var slot = new GameObject("HydroSword_" + i).transform;
                    slot.SetParent(swordsRoot, false);
                    visual.swordSlots[i] = slot;

                    var (_, bladeRend) = MakeMeshChild("Blade", slot, jianMesh, bladeMat);
                    visual.swordBladeRenderers[i] = bladeRend;

                    var (_, haloRend) = MakeMeshChild("HaloSheath", slot, haloMesh, haloMat);
                    visual.swordHaloRenderers[i] = haloRend;

                    // Ornate Guhua guard medallion flare pinned at y = +0.22 (v = 0.72)
                    var (flareGo, flareRend) = MakeMeshChild("MedallionFlare", slot, flareMesh, medallionMat);
                    flareGo.transform.localPosition = new Vector3(0f, 0.22f, 0f);
                    flareGo.transform.localScale = new Vector3(1.45f, 0.34f, 1.45f);
                    visual.medallionFlares[i] = flareGo.transform;
                    visual.medallionFlareRenderers[i] = flareRend;

                    var (wakeGo, wakeRend) = MakeMeshChild("Wake_" + i, wakesRoot, wakeMesh, wakeMat);
                    visual.wakeArcs[i] = wakeGo.transform;
                    visual.wakeArcRenderers[i] = wakeRend;
                }

                // Horizontal connecting Water-Veil ring
                var (veilGo, veilRend) = MakeMeshChild("WaterVeilRing", root.transform, veilMesh, veilMat);
                visual.waterVeilRing = veilGo.transform;
                visual.waterVeilRenderer = veilRend;

                // Enter / Upgrade waist ripple ring
                var (enterRipGo, enterRipRend) = MakeMeshChild("EnterRippleRing", root.transform, rippleMesh, rippleMat);
                visual.enterRippleRing = enterRipGo.transform;
                visual.enterRippleRenderer = enterRipRend;

                // Coordinated Follow-Up Volley sword-bolts (x3) + Target Impact Ripple
                var volleyRoot = new GameObject("VolleyBolts").transform;
                volleyRoot.SetParent(root.transform, false);
                visual.volleyBolts = new Transform[3];
                visual.volleyBoltRenderers = new Renderer[3];
                for (var i = 0; i < 3; i++)
                {
                    var (boltGo, boltRend) = MakeMeshChild("VolleyBolt_" + i, volleyRoot, boltMesh, boltMat);
                    visual.volleyBolts[i] = boltGo.transform;
                    visual.volleyBoltRenderers[i] = boltRend;
                }
                var (impGo, impRend) = MakeMeshChild("ImpactRipple", root.transform, rippleMesh, rippleMat);
                visual.impactRipple = impGo.transform;
                visual.impactRippleRenderer = impRend;

                // Loop ambient water motes (x12)
                var loopDropRoot = new GameObject("LoopDroplets").transform;
                loopDropRoot.SetParent(root.transform, false);
                visual.loopDroplets = new Transform[12];
                visual.loopDropletRenderers = new Renderer[12];
                for (var i = 0; i < 12; i++)
                {
                    var (dGo, dRend) = MakeMeshChild("LoopDrop_" + i, loopDropRoot, dropMesh, dropletMat);
                    visual.loopDroplets[i] = dGo.transform;
                    visual.loopDropletRenderers[i] = dRend;
                }

                // Burst droplets for Enter / Exit gravity splash / Volley impact (x24)
                var burstDropRoot = new GameObject("BurstDroplets").transform;
                burstDropRoot.SetParent(root.transform, false);
                visual.burstDroplets = new Transform[24];
                visual.burstDropletRenderers = new Renderer[24];
                for (var i = 0; i < 24; i++)
                {
                    var (dGo, dRend) = MakeMeshChild("BurstDrop_" + i, burstDropRoot, dropMesh, dropletMat);
                    visual.burstDroplets[i] = dGo.transform;
                    visual.burstDropletRenderers[i] = dRend;
                }

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                PrefabUtility.SaveAsPrefabAsset(root, ResourcesPrefabPath);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scratch);
            }

            // 4. Wire StatusVisualData assets & register in player-build StatusVisualDataCatalog
            WireStatusVisual(RaincutterStatusPath, ActorVisualEffectKind.Raincutter, new[]
            {
                "Rain Cutter", "Raincutter", "status.rain-cutter", "fighter.official.xingqiu.status.raincutter"
            });
            WireStatusVisual(GuhuaSwordStatusPath, ActorVisualEffectKind.GuhuaSword, new[]
            {
                "Guhua Sword", "status.guhua-sword", "status.xingqiu.guhua-sword", "fighter.official.xingqiu.status.guhua-sword"
            });

            AssetDatabase.SaveAssets();
            StatusVisualData.ResetRegistry();
            Debug.Log("Hydro Sword authored VFX assets built: textures, sculpted jian mesh, URP shader/materials, shared prefab, and Raincutter/Guhua status wiring.");
        }

        private static void WireStatusVisual(string path, ActorVisualEffectKind kind, string[] keywords)
        {
            var status = AssetDatabase.LoadAssetAtPath<StatusVisualData>(path);
            if (status == null) return;
            var so = new SerializedObject(status);
            so.FindProperty("actorVisualEffect").enumValueIndex = (int)kind;
            var kw = so.FindProperty("keywords");
            var existing = new List<string>();
            for (var i = 0; i < kw.arraySize; i++) existing.Add(kw.GetArrayElementAtIndex(i).stringValue);
            foreach (var k in keywords)
                if (!existing.Any(e => string.Equals(e, k, StringComparison.OrdinalIgnoreCase))) existing.Add(k);
            kw.arraySize = existing.Count;
            for (var i = 0; i < existing.Count; i++) kw.GetArrayElementAtIndex(i).stringValue = existing[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(status);

            var catalog = AssetDatabase.LoadAssetAtPath<StatusVisualDataCatalog>("Assets/Resources/StatusData/StatusVisualDataCatalog.asset");
            if (catalog != null && !catalog.Visuals.Contains(status))
            {
                var catSo = new SerializedObject(catalog);
                var list = catSo.FindProperty("visuals");
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = status;
                catSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(catalog);
            }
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
            if (tex == null) throw new FileNotFoundException("Missing Hydro Sword texture: " + path);
            return tex;
        }

        private static Material SaveMaterial(string path, Shader shader, Texture2D causticMask, Texture2D flareMask,
            float mode, float subMode, float flow, BlendMode src, BlendMode dst, int queue)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            mat.enableInstancing = false;
            mat.SetTexture("_CausticMask", causticMask);
            mat.SetTexture("_FlareMask", flareMask);
            mat.SetColor("_CoreColor", new Color(1.75f, 2.22f, 2.45f, 1f));
            mat.SetColor("_MidColor", new Color(0.14f, 0.92f, 1.48f, 1f));
            mat.SetColor("_RimColor", new Color(0.025f, 0.16f, 0.68f, 1f));
            mat.SetFloat("_Mode", mode);
            mat.SetFloat("_SubMode", subMode);
            mat.SetFloat("_FlowSpeed", flow);
            mat.SetFloat("_SrcBlend", (float)src);
            mat.SetFloat("_DstBlend", (float)dst);
            mat.renderQueue = queue;
            EditorUtility.SetDirty(mat);
            return mat;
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

        /// <summary>
        /// Sculpted downward-pointing Chinese jian straight sword matching Xingqiu's Rain Swords:
        /// y = -0.50 (needle blade tip) -> y = +0.22 (flared ornate Guhua guard & medallion hub) -> y = +0.50 (pommel finial spire).
        /// Diamond cross-section gives sharp Fresnel sapphire edges & glowing white-cyan center ridge.
        /// </summary>
        private static Mesh CreateJianSwordMesh()
        {
            // Profile stations: (y, halfWidthX, halfThickZ, v)
            var stations = new (float y, float wx, float tz, float v)[]
            {
                (-0.50f, 0.00f, 0.00f, 0.00f), // Needle tip
                (-0.36f, 0.19f, 0.07f, 0.14f), // Lower tapered blade
                (-0.14f, 0.25f, 0.09f, 0.36f), // Mid blade
                ( 0.12f, 0.29f, 0.10f, 0.62f), // Upper blade near fuller
                ( 0.18f, 0.19f, 0.10f, 0.68f), // Neck below guard
                ( 0.22f, 0.36f, 0.15f, 0.72f), // Sleek ornate Guhua guard & medallion hub
                ( 0.27f, 0.24f, 0.11f, 0.77f), // Upper guard collar
                ( 0.36f, 0.14f, 0.07f, 0.86f), // Hilt grip
                ( 0.50f, 0.00f, 0.00f, 1.00f), // Sharp top pommel finial spire
            };

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            // Build 4-sided faceted diamond shaft + subtle double crossguard wings
            var ringOffsets = new (float nx, float nz, float u)[]
            {
                ( 0f,  1f, 0.50f), // Front spine ridge
                ( 1f,  0f, 1.00f), // Right blade edge
                ( 0f, -1f, 0.50f), // Back spine ridge
                (-1f,  0f, 0.00f), // Left blade edge
            };

            for (var s = 0; s < stations.Length - 1; s++)
            {
                var a = stations[s];
                var b = stations[s + 1];
                for (var side = 0; side < 4; side++)
                {
                    var o0 = ringOffsets[side];
                    var o1 = ringOffsets[(side + 1) % 4];
                    var p00 = new Vector3(o0.nx * a.wx, a.y, o0.nz * a.tz);
                    var p01 = new Vector3(o1.nx * a.wx, a.y, o1.nz * a.tz);
                    var p10 = new Vector3(o0.nx * b.wx, b.y, o0.nz * b.tz);
                    var p11 = new Vector3(o1.nx * b.wx, b.y, o1.nz * b.tz);
                    var uv00 = new Vector2(o0.u, a.v);
                    var uv01 = new Vector2(o1.u, a.v);
                    var uv10 = new Vector2(o0.u, b.v);
                    var uv11 = new Vector2(o1.u, b.v);

                    if (a.wx <= 0.0001f)
                    {
                        AddTri(verts, uvs, tris, p00, p10, p11, uv00, uv10, uv11);
                    }
                    else if (b.wx <= 0.0001f)
                    {
                        AddTri(verts, uvs, tris, p00, p10, p01, uv00, uv10, uv01);
                    }
                    else
                    {
                        AddTri(verts, uvs, tris, p00, p10, p01, uv00, uv10, uv01);
                        AddTri(verts, uvs, tris, p01, p10, p11, uv01, uv10, uv11);
                    }
                }
            }

            // Sleek ornate guard side-accents flanking the medallion (subtle Chinese jian sweep)
            foreach (var sign in new[] { -1f, 1f })
            {
                var innerTop = new Vector3(sign * 0.24f, 0.26f, 0f);
                var innerBot = new Vector3(sign * 0.20f, 0.18f, 0f);
                var outerTip = new Vector3(sign * 0.46f, 0.20f, 0f);
                var frontMid = new Vector3(sign * 0.34f, 0.22f, 0.08f);
                var backMid = new Vector3(sign * 0.34f, 0.22f, -0.08f);
                var uvIn = new Vector2(0.5f, 0.72f);
                var uvOut = new Vector2(sign > 0 ? 1f : 0f, 0.66f);
                AddTri(verts, uvs, tris, innerTop, outerTip, frontMid, uvIn, uvOut, uvIn);
                AddTri(verts, uvs, tris, frontMid, outerTip, innerBot, uvIn, uvOut, uvIn);
                AddTri(verts, uvs, tris, innerTop, backMid, outerTip, uvIn, uvIn, uvOut);
                AddTri(verts, uvs, tris, backMid, innerBot, outerTip, uvIn, uvIn, uvOut);
            }

            var colors = new Color[verts.Count];
            for (var i = 0; i < colors.Length; i++) colors[i] = Color.white;
            var m = new Mesh { name = "HydroSword_JianBlade" };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.colors = colors;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static void AddTri(List<Vector3> verts, List<Vector2> uvs, List<int> tris,
            Vector3 a, Vector3 b, Vector3 c, Vector2 uva, Vector2 uvb, Vector2 uvc)
        {
            var idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            uvs.Add(uva); uvs.Add(uvb); uvs.Add(uvc);
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
        }

        private static Mesh CreateCrossedQuadMesh(float width, float height)
        {
            var hw = width * 0.5f;
            var hh = height * 0.5f;
            var verts = new[]
            {
                // Plane XY
                new Vector3(-hw, -hh, 0), new Vector3(hw, -hh, 0), new Vector3(-hw, hh, 0), new Vector3(hw, hh, 0),
                // Plane ZY
                new Vector3(0, -hh, -hw), new Vector3(0, -hh, hw), new Vector3(0, hh, -hw), new Vector3(0, hh, hw),
            };
            var uvs = new[]
            {
                new Vector2(0,0), new Vector2(1,0), new Vector2(0,1), new Vector2(1,1),
                new Vector2(0,0), new Vector2(1,0), new Vector2(0,1), new Vector2(1,1),
            };
            var cols = Enumerable.Repeat(Color.white, 8).ToArray();
            var tris = new[] { 0, 2, 1, 1, 2, 3, 4, 6, 5, 5, 6, 7 };
            var m = new Mesh { name = "HydroSword_HaloSheath", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        private static Mesh CreateWaterVeilRingMesh(float radius, float height, int segs, int rings)
        {
            var verts = new Vector3[(segs + 1) * (rings + 1)];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[segs * rings * 6];
            var ti = 0;
            for (var r = 0; r <= rings; r++)
            {
                var v = r / (float)rings;
                var y = (v - 0.5f) * height;
                // Subtle hourglass elegance curving gently around chest/waist
                var rad = radius * (1.0f + 0.08f * Mathf.Abs(v - 0.5f) * 2f);
                for (var s = 0; s <= segs; s++)
                {
                    var u = s / (float)segs;
                    var a = u * Mathf.PI * 2f;
                    var idx = r * (segs + 1) + s;
                    verts[idx] = new Vector3(Mathf.Sin(a) * rad, y, Mathf.Cos(a) * rad);
                    uvs[idx] = new Vector2(u, v);
                    cols[idx] = Color.white;
                    if (r < rings && s < segs)
                    {
                        var i0 = idx; var i1 = idx + 1; var i2 = idx + segs + 1; var i3 = i2 + 1;
                        tris[ti++] = i0; tris[ti++] = i2; tris[ti++] = i1;
                        tris[ti++] = i1; tris[ti++] = i2; tris[ti++] = i3;
                    }
                }
            }
            var m = new Mesh { name = "HydroSword_WaterVeilRing", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        private static Mesh CreateWakeArcMesh(float radius, float height, float arcDeg, int segs)
        {
            var verts = new Vector3[(segs + 1) * 2];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[segs * 6];
            var arcRad = arcDeg * Mathf.Deg2Rad;
            for (var s = 0; s <= segs; s++)
            {
                var u = s / (float)segs; // 0 = trailing tail, 1 = sword head
                var ang = -(1f - u) * arcRad;
                var h = height * Mathf.Lerp(0.18f, 1.0f, u);
                verts[s * 2] = new Vector3(Mathf.Sin(ang) * radius, -h * 0.5f, Mathf.Cos(ang) * radius);
                verts[s * 2 + 1] = new Vector3(Mathf.Sin(ang) * radius, h * 0.5f, Mathf.Cos(ang) * radius);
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
            var m = new Mesh { name = "HydroSword_WakeArc", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        /// <summary>Crossed needle-blade projectile oriented along +Z (tip at z=+0.5, tail at z=-0.5).</summary>
        private static Mesh CreateVolleyBoltMesh()
        {
            const float hw = 0.45f;
            var verts = new[]
            {
                // Horizontal blade plane
                new Vector3(-hw, 0f, -0.5f), new Vector3(-hw, 0f, 0.5f), new Vector3(hw, 0f, -0.5f), new Vector3(hw, 0f, 0.5f),
                // Vertical blade plane
                new Vector3(0f, -hw, -0.5f), new Vector3(0f, -hw, 0.5f), new Vector3(0f, hw, -0.5f), new Vector3(0f, hw, 0.5f),
            };
            var uvs = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f),
            };
            var cols = Enumerable.Repeat(Color.white, 8).ToArray();
            var tris = new[] { 0, 2, 1, 1, 2, 3, 4, 6, 5, 5, 6, 7 };
            var m = new Mesh { name = "HydroSword_VolleyBolt", vertices = verts, uv = uvs, colors = cols, triangles = tris };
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
            var m = new Mesh { name = "HydroSword_RippleDisc", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        private static Mesh CreateQuadMesh(float w, float h)
        {
            var hw = w * 0.5f; var hh = h * 0.5f;
            var m = new Mesh
            {
                name = "HydroSword_Quad",
                vertices = new[] { new Vector3(-hw, -hh, 0f), new Vector3(hw, -hh, 0f), new Vector3(-hw, hh, 0f), new Vector3(hw, hh, 0f) },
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
