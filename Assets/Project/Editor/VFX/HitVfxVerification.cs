using System;
using System.IO;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using FightingAllstar.Presentation.VFX;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace FightingAllstar.EditorTools.VFX
{
    public static class HitVfxVerification
    {
        [MenuItem("Fighting Allstar/Validation/Hit VFX Catalog")]
        public static void Validate()
        {
            ValidateAudio();
            ValidateVisuals();
        }

        [MenuItem("Fighting Allstar/Validation/Hit VFX Visuals Only")]
        public static void ValidateVisuals()
        {
            var catalog = Resources.Load<HitVfxCatalog>("HitVfxCatalog");
            Require(catalog != null && catalog.prefab != null && catalog.presets.Length == 6, "Catalog incomplete");
            var graph = catalog.prefab.optics.Effect;
            Require(graph.HasFloat(AnimeVfxIds.Scale) && graph.HasVector4(AnimeVfxIds.CoreColor) &&
                graph.HasVector4(AnimeVfxIds.MidColor), "Missing VFX Graph controls");
            Require(!ShaderUtil.ShaderHasError(catalog.prefab.drawing.GetComponent<Renderer>().sharedMaterial.shader), "Invalid mesh shader");
            Require(catalog.prefab.refraction != null && !ShaderUtil.ShaderHasError(catalog.prefab.refraction.sharedMaterial.shader), "Missing air shader");
            Check("series.kof", HitShape.GoldBurst, HitShape.CrossFlare);
            Check("series.tekken7", HitShape.Electric, HitShape.Launcher);
            Check("series.scii", HitShape.Sword, HitShape.Sword);
            Check("series.soulcalibur", HitShape.Sword, HitShape.Sword);
            Check("series.other", HitShape.GoldBurst, HitShape.CrossFlare);
            void Check(string series, HitShape normal, HitShape strong)
            {
                var style = HitVfxCatalog.StyleOf(new CharacterDefinition { SeriesId = series });
                var hit = new BattleEvent { HitCount = 3, HitIndex = 1 };
                Require(catalog.Resolve(style,hit).shape == normal, series + " normal");
                hit.HitIndex = 3;
                Require(catalog.Resolve(style,hit).shape == strong, series + " final");
                hit.HitIndex = 1;
                hit.WasCritical = true;
                Require(catalog.Resolve(style,hit).shape == strong, series + " critical");
                hit.WasBlocked = true;
                Require(catalog.Resolve(style,hit).shape == HitShape.Guard, series + " block priority");
            }
            Require(Application.isPlaying, "Run the capture in Play Mode for GPU simulation.");
            Capture(catalog);
        }

        private static void ValidateAudio()
        {
            var sfx = SFXLibrary.Load();
            Require(sfx != null, "Missing SFXLibrary");
            foreach (HitStyle style in Enum.GetValues(typeof(HitStyle)))
            {
                Require(sfx.GetHitSfx(style, HitReaction.Hit, false, false).HasClip, "Missing normal hit SFX for " + style);
                Require(sfx.GetHitSfx(style, HitReaction.KnockUp, false, false).HasClip, "Missing KnockUp SFX for " + style);
                Require(sfx.GetHitSfx(style, HitReaction.Hit, false, true).HasClip, "Missing blocked SFX for " + style);
            }
            Require(sfx.criticalHit.HasClip, "Missing criticalHit SFX");
            Require(sfx.dotDamage.HasClip, "Missing dotDamage system SFX");
            Require(sfx.systemPunishmentDamage.HasClip, "Missing systemPunishmentDamage system SFX");
            foreach (ElementalReactionId reaction in Enum.GetValues(typeof(ElementalReactionId)))
                Require(sfx.GetReactionSfx(reaction).HasClip, "Missing reaction SFX for " + reaction);
            foreach (SfxCue cue in Enum.GetValues(typeof(SfxCue)))
                Require(sfx.GetCue(cue).HasClip, "Missing cue SFX for " + cue);
        }

        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        // One column per preset. Step the GPU and CPU paths separately, with no scene or save mutations.
        private static void Capture(HitVfxCatalog catalog)
        {
            const int width = 2880, height = 460;
            const string folder = "Logs/HitVfx";
            Directory.CreateDirectory(folder);
            var samples = new[] { 1, 3, 5, 8, 12, 17, 23 };
            var root = new GameObject("Hit catalog capture") { hideFlags = HideFlags.HideAndDontSave };
            root.transform.position = new Vector3(1300,1200,500);
            var cam = root.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = 1.55f;
            cam.farClipPlane = 30;
            cam.clearFlags = CameraClearFlags.SolidColor;
            var target = new RenderTexture(width,height,24);
            cam.targetTexture = target;
            var data = cam.GetUniversalAdditionalCameraData();
            data.requiresColorOption = CameraOverrideOption.Off;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
            wall.transform.SetParent(root.transform,false);
            wall.transform.localPosition = Vector3.forward*12;
            wall.transform.localScale = new Vector3(20,3.5f,1);
            var grid = new Texture2D(128,128,TextureFormat.RGB24,true);
            for (int y=0; y<128; y++)
                for (int x=0; x<128; x++)
                {
                    float k = (x<3 || y<3) ? .68f : (x%32==0 || y%32==0) ? .92f : 1;
                    grid.SetPixel(x,y,new Color(.54f*k,.63f*k,.72f*k));
                }
            grid.Apply();
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.mainTexture=grid;
            mat.mainTextureScale=new Vector2(40,7);
            wall.GetComponent<Renderer>().sharedMaterial=mat;
            var effects = new HitVfxBurst[6];
            var sheet = new Texture2D(width,height*samples.Length*2,TextureFormat.RGB24,false);
            var tile = new Texture2D(width,height,TextureFormat.RGB24,false);
            var phase = 0;
            var warmed = false;
            var frame = 0;
            var last = -1;
            var stats = "";
            try
            {
                for (var i=0; i<effects.Length; i++)
                {
                    var e = effects[i] = Object.Instantiate(catalog.prefab, root.transform);
                    e.enabled = false;
                    var point = root.transform.position + new Vector3((i-2.5f)*3.235f,0,8);
                    e.Play(catalog.presets[i],point,Quaternion.identity,1,87,false);
                    Require(!e.optics.gameObject.activeSelf && e.drawing.sharedMesh.vertexCount > 0, "Fallback failed");
                    e.StopBurst();
                    e.Play(catalog.presets[i],point,Quaternion.identity,1,87,camera:cam);
                    e.optics.Effect.pause = true;
                    e.chips.Pause();
                }
                EditorApplication.update += Tick;
            }
            catch { Cleanup(); throw; }

            void Tick()
            {
                if (!Application.isPlaying) { Cleanup(); return; }
                if (last == Time.frameCount) return;
                last = Time.frameCount;
                var old = RenderTexture.active;
                try
                {
                    if (!warmed)
                    {
                        cam.Render();
                        warmed = !ShaderUtil.anythingCompiling;
                        return;
                    }
                    if (phase == 0)
                    {
                        frame++;
                        foreach (var e in effects)
                        {
                            if (!e.gameObject.activeSelf) continue;
                            e.optics.Effect.Simulate(1/60f,1);
                            e.chips.Simulate(1/60f,true,false,false);
                            e.Sample(frame/60f);
                        }
                    }
                    wall.SetActive(false);
                    cam.backgroundColor = new Color(.045f,.06f,.105f);
                    cam.Render();
                    if (++phase < 4) return;
                    phase = 0;
                    var row = Array.IndexOf(samples,frame);
                    for (var side = 0; side < 2; side++)
                    {
                        if (side == 1)
                        {
                            wall.SetActive(true);
                            cam.backgroundColor = new Color(.71f,.82f,.87f);
                            cam.Render();
                        }
                        RenderTexture.active = target;
                        tile.ReadPixels(new Rect(0,0,width,height),0,0);
                        tile.Apply();
                        var label = side == 1 ? "light" : "dark";
                        File.WriteAllBytes($"{folder}/{label}{frame}.png",tile.EncodeToPNG());
                        if (row >= 0)
                            sheet.SetPixels(0,height*((samples.Length-1-row)*2+side),width,height,tile.GetPixels());
                    }
                    if (frame==5 && !Application.isMobilePlatform)
                    {
                        Require(data.requiresColorTexture, "Opaque scene copy missing");
                        var before=tile.GetPixels32();
                        foreach (var e in effects) e.refraction.enabled=false;
                        cam.Render();
                        RenderTexture.active=target;
                        tile.ReadPixels(new Rect(0,0,width,height),0,0);
                        tile.Apply();
                        var after=tile.GetPixels32();
                        foreach (var e in effects) e.refraction.enabled=true;
                        int moved=0;
                        for (int i=0;i<after.Length;i++) if (Mathf.Abs(after[i].g-before[i].g)>4) moved++;
                        stats += $"Refraction changed {moved} grid pixels\n";
                        Require(moved>500, "No measurable scene refraction");
                    }
                    var info = VFXManager.GetBatchedEffectInfo(effects[0].optics.Effect.visualEffectAsset);
                    stats += $"frame {frame}, active {info.activeInstanceCount}, unbatched {info.unbatchedInstanceCount}, GPU {effects[0].optics.Effect.aliveParticleCount}, chips {effects[0].chips.particleCount}\n";
                    if (frame == 3)
                    {
                        Require(info.unbatchedInstanceCount == 0, "Unexpected unbatched graph");
                        foreach (var e in effects)
                            Require(e.optics.Effect.aliveParticleCount > 0 && e.chips.particleCount > 0, "Particle layer missing");
                    }
                    if (frame < samples[samples.Length-1]) return;
                    foreach (var e in effects)
                        Require(!e.gameObject.activeSelf && e.chips.particleCount == 0, "Burst did not clear");
                    Require(data.requiresColorOption == CameraOverrideOption.Off, "Camera option leaked");
                    sheet.Apply();
                    File.WriteAllBytes(folder+"/hits.png",sheet.EncodeToPNG());
                    File.WriteAllText(folder+"/checks.txt",stats);
                    var gallery = new Texture2D(width,2*height,TextureFormat.RGB24,false);
                    gallery.SetPixels(sheet.GetPixels(0,height*(samples.Length*2-4),width,height*2));
                    gallery.Apply();
                    Directory.CreateDirectory("Artifacts/CombatPresentation");
                    File.WriteAllBytes("Artifacts/CombatPresentation/HitCatalog.png",gallery.EncodeToPNG());
                    Object.DestroyImmediate(gallery);
                    Cleanup();
                }
                catch (Exception ex)
                {
                    File.WriteAllText(folder+"/checks.txt",stats + ex);
                    Cleanup();
                    Debug.LogException(ex);
                }
                finally { RenderTexture.active = old; }
            }
            void Cleanup()
            {
                EditorApplication.update -= Tick;
                cam.targetTexture = null;
                if (RenderTexture.active == target) RenderTexture.active = null;
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(tile);
                Object.DestroyImmediate(sheet);
                Object.DestroyImmediate(mat);
                Object.DestroyImmediate(grid);
                Object.DestroyImmediate(root);
            }
        }
    }
}
