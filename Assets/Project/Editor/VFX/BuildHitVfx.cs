using System;
using System.IO;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.VFX;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;

namespace FightingAllstar.EditorTools.VFX
{
    public static class BuildHitVfx
    {
        private const string Art = "Assets/Project/Art/VFX/Hits/";
        private const string Prefabs = "Assets/Project/Prefabs/VFX/Hits/";
        private const string Catalog = "Assets/Project/Resources/HitVfxCatalog.asset";
        private const string Sound = "Assets/Project/Resources/Audio/Battle/";

        [MenuItem("Tools/Fighting Allstar/VFX/Build Hit VFX Catalog")]
        public static void Build()
        {
            Directory.CreateDirectory(Art);
            Directory.CreateDirectory(Prefabs);
            AssetDatabase.Refresh();
            var graph = BuildHeadStatusVfx.BuildBurstGraph(Art + "VFX_HitBurst.vfx", ConfigureGraph);
            var catalog = AssetDatabase.LoadAssetAtPath<HitVfxCatalog>(Catalog);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<HitVfxCatalog>();
                AssetDatabase.CreateAsset(catalog, Catalog);
            }
            catalog.presets = new[] {
                Preset(HitShape.GoldBurst, "FFB329", "FF6414", "491422", .85f, 14),
                Preset(HitShape.CrossFlare, "FF7E19", "ED3216", "3B0B1C", 1.12f, 22),
                Preset(HitShape.Electric, "C374FF", "FF376E", "210B41", 1.05f, 15),
                Preset(HitShape.Launcher, "FF4228", "FFB320", "350B21", 1.22f, 24),
                Preset(HitShape.Sword, "7AEFFF", "DBBB63", "121638", 1.12f, 16),
                Preset(HitShape.Guard, "38BFFF", "1370EE", "0A2245", .55f, 6)
            };
            SaveBurst(catalog,graph);
            var library = Resources.Load<SFXLibrary>(SFXLibrary.ResourcesPath);
            if (library != null)
            {
                void Ensure(ref SfxEntry entry, string cue, float volume)
                {
                    if (!entry.HasClip) entry = new SfxEntry(LoadSound(cue), volume, entry.ResolvedPitch, entry.pitchVariance);
                }
                Ensure(ref library.hit, "Smack", .55f);
                Ensure(ref library.hitGuard, "Guard", .55f);
                void EnsureSeries(HitStyle style, string normalCue, string heavyCue)
                {
                    var idx = library.seriesHits.FindIndex(s => s.style == style);
                    var set = idx >= 0 ? library.seriesHits[idx] : new SeriesHitSfx { style = style };
                    Ensure(ref set.normalHit, normalCue, .55f);
                    Ensure(ref set.knockUp, heavyCue, .55f);
                    Ensure(ref set.knockBack, heavyCue, .55f);
                    Ensure(ref set.knockDown, heavyCue, .55f);
                    Ensure(ref set.blocked, "Guard", .55f);
                    if (idx >= 0) library.seriesHits[idx] = set; else library.seriesHits.Add(set);
                }
                EnsureSeries(HitStyle.General, "Smack", "Breaker");
                EnsureSeries(HitStyle.Tekken, "Arc", "Drive");
                EnsureSeries(HitStyle.SoulCalibur, "Steel", "Steel");
                EnsureSeries(HitStyle.GenshinImpact, "Smack", "Breaker");
                EditorUtility.SetDirty(library);
                AssetDatabase.SaveAssetIfDirty(library);
                SFXLibrary.ClearCache();
            }
        }

        // Update only presentation layers. Preserve all authored presets, audio and graph overrides.
        [MenuItem("Tools/Fighting Allstar/VFX/Rebuild Hit Burst Prefab")]
        public static void RebuildLayers()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<HitVfxCatalog>(Catalog);
            SaveBurst(catalog, catalog.prefab.optics.Effect.visualEffectAsset);
        }

        private static void SaveBurst(HitVfxCatalog catalog, VisualEffectAsset graph)
        {
            var go = new GameObject("Hit Burst");
            try
            {
                go.SetActive(false);
                var burst = go.AddComponent<HitVfxBurst>();
                var optics = Child("Optics");
                var effect = optics.AddComponent<VisualEffect>();
                effect.visualEffectAsset = graph;
                burst.optics = optics.AddComponent<AnimeVfxController>();
                burst.optics.tier = AnimeVfxTier.BasicAttack;
                burst.optics.autoApplyElementOnEnable = false;
                burst.optics.visualEffect = effect;
                var material = InkMaterial();
                var drawing = Child("Pressure wave, shafts and hot fragments");
                burst.drawing = drawing.AddComponent<MeshFilter>();
                var renderer = drawing.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                var lens = Child("Air displacement");
                lens.transform.localRotation = Quaternion.Euler(-90,0,0);
                lens.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(BuildStandardAnimeVfxToolset.MeshHalfDomePath);
                burst.refraction = lens.AddComponent<MeshRenderer>();
                burst.refraction.sharedMaterial = AirMaterial();
                burst.refraction.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                burst.refraction.receiveShadows = false;
                var sparks = Child("Ballistic spray");
                var ps = sparks.AddComponent<ParticleSystem>();
                burst.chips = ps;
                var main = ps.main;
                main.loop = false;
                main.playOnAwake = false;
                main.useUnscaledTime = true;
                main.duration = .34f;
                main.maxParticles = 48;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.12f,.32f);
                main.startSize = new ParticleSystem.MinMaxCurve(.018f,.051f);
                main.gravityModifier = .95f;
                var emission = ps.emission;
                emission.enabled = false;
                var shape = ps.shape;
                shape.enabled = false;
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0,1,1,0));
                var sr = sparks.GetComponent<ParticleSystemRenderer>();
                sr.sharedMaterial = InkMaterial(true);
                sr.renderMode = ParticleSystemRenderMode.Stretch;
                sr.velocityScale = .017f;
                sr.lengthScale = 2.15f;
                var prefab = PrefabUtility.SaveAsPrefabAsset(go, Prefabs+"HitBurst.prefab");
                catalog.prefab = prefab.GetComponent<HitVfxBurst>();
                GameObject Child(string name)
                {
                    var child = new GameObject(name);
                    child.transform.SetParent(go.transform, false);
                    return child;
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }

        private static Material AirMaterial()
        {
            var path = Art+"M_HitAir.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("FightingAllstar/VFX/AnimeDistortion"));
                AssetDatabase.CreateAsset(mat,path);
            }
            mat.SetTexture("_NoisePack",AssetDatabase.LoadAssetAtPath<Texture2D>(BuildStandardAnimeVfxToolset.NoisePackPath));
            mat.SetFloat("_FresnelPower",.78f);
            mat.SetFloat("_DistortStrength",.013f);
            mat.renderQueue=2980;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
            return mat;
        }

        private static HitVfxPreset Preset(HitShape shape, string mid, string rim, string ink, float radius, int count)
        {
            Color Parse(string hex) { ColorUtility.TryParseHtmlString("#"+hex, out var c); return c; }
            return new HitVfxPreset { shape = shape, mid = Parse(mid), rim = Parse(rim), ink = Parse(ink),
                radius = radius, sparks = count };
        }

        private static AudioClip LoadSound(string cue)
        {
            var sound = AssetDatabase.LoadAssetAtPath<AudioClip>(Sound+cue+".wav");
            if (!sound) throw new InvalidOperationException("Missing impact sound " + cue);
            return sound;
        }

        private static Material InkMaterial(bool particle = false)
        {
            var path = Art+(particle ? "M_HitSpray.mat" : "M_HitInk.mat");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("FightingAllstar/VFX/AnimeUber"));
                AssetDatabase.CreateAsset(mat,path);
            }
            mat.SetVector("_MaskChannel", particle ? new Vector4(0,0,0,1) : Vector4.zero);
            if (particle)
            {
                mat.SetTexture("_ShapeMask",AssetDatabase.LoadAssetAtPath<Texture2D>(BuildHeadStatusVfx.TexGlowOrbPath));
                mat.SetFloat("_ErosionSoftness",.65f);
                mat.SetFloat("_DistortStrength",0);
                mat.SetFloat("_InkWeight",0);
                mat.SetColor("_RimColor",Color.white);
            }
            mat.SetColor("_CoreColor", Color.white * (particle ? 2.3f : 1.55f));
            mat.SetColor("_MidColor", Color.white);
            mat.SetFloat("_CoreAdditiveFactor", particle ? .36f : .29f);
            mat.SetFloat("_SoftParticleDist", 0);
            mat.SetFloat("_OpticalGlow", 0);
            mat.renderQueue = 3001;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
            return mat;
        }

        private static void ConfigureGraph(BuildHeadStatusVfx.VfxBuilderHelper g)
        {
            var play = g.AddEvent("OnPlay", 0, -240);
            var core = g.AddParam("CoreColor", typeof(Color), new Color(2.4f,2.2f,1.6f),-420,0);
            var mid = g.AddParam("MidColor", typeof(Color), new Color(1,.48f,.08f),-420,100);
            var scale = g.AddParam("Scale",typeof(float),1f,-420,200);
            Texture2D Tex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            void Layer(int i, string path, object color, float life, float width, float strength, int order, bool ring=false)
            {
                var size = ring ? new AnimationCurve(new Keyframe(0,.24f,0,3), new Keyframe(.45f,.85f),new Keyframe(1,1.1f))
                    : new AnimationCurve(new Keyframe(0,.65f),new Keyframe(.16f,1),new Keyframe(.4f,1),new Keyframe(1,.05f));
                var alpha = new AnimationCurve(new Keyframe(0,strength),new Keyframe(.32f,strength),new Keyframe(1,0));
                g.AddBurstBillboardSystem(play,i,2,1,0,life,Tex(path),null,"Additive",order,color,null,
                    scale,width,size,alpha,null,null,null,0,null);
            }
            Layer(0,BuildHeadStatusVfx.TexRingSwirlPath,mid,.25f,1.74f,.58f,10,true);
            Layer(1,BuildHeadStatusVfx.TexGlowOrbPath,mid,.17f,1.32f,.82f,20);
            Layer(2,BuildHeadStatusVfx.TexAnamorphicPath,core,.11f,2.2f,.9f,25);
            Layer(3,BuildHeadStatusVfx.TexRayFlarePath,core,.14f,1.68f,.85f,28);
            g.AddRadialSparksSystem(play,4,16,13,0,.19f,Tex(BuildHeadStatusVfx.TexSlashGlintPath),mid,scale,30);
        }
    }
}
