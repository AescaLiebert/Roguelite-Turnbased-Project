using System.Collections.Generic;
using FightingAllstar.Presentation.VFX;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>One pooled contact. Graph flash, pressure front, rays, fragments and refraction have independent lifetimes.</summary>
    [DisallowMultipleComponent]
    public sealed class HitVfxBurst : MonoBehaviour
    {
        public AnimeVfxController optics;
        public ParticleSystem chips;
        public MeshFilter drawing;
        public MeshRenderer refraction;
        public const float Duration = .36f;
        private const float Tau = Mathf.PI * 2;
        private readonly List<Vector3> _points = new List<Vector3>(2100);
        private readonly List<Color32> _colors = new List<Color32>(2100);
        private readonly List<int> _indices = new List<int>(9400);
        private readonly float[] _noise = new float[256];
        private Mesh _mesh;
        private HitVfxPreset _preset;
        private float _start, _radius, _angle;
        private bool _gpu;
        private Color _hot, _edge;
        private bool Guard => _preset.shape == HitShape.Guard;
        private bool Sword => _preset.shape == HitShape.Sword;
        private bool Launch => _preset.shape == HitShape.Launcher;
        private bool Cross => _preset.shape == HitShape.CrossFlare;

        public void Play(HitVfxPreset preset, Vector3 contact, Quaternion facing, float scale, uint seed,
            bool allowGpu = true, Camera camera = null)
        {
            ReleaseColor();
            _preset = preset;
            _radius = preset.radius * scale;
            _start = Time.unscaledTime;
            transform.SetPositionAndRotation(contact, facing);
            // Reuse a deterministic set across all samples. Gameplay RNG and other bursts stay independent.
            uint state = seed + 1u;
            for (int i=0; i<_noise.Length; i++)
            {
                state = unchecked(state * 1664525u + 1013904223u);
                _noise[i] = (state >> 8) / 16777216f;
            }
            _angle = (Sword ? -.51f : Launch ? 1.13f : Cross ? .73f : .39f) + (N(11)-.5f)*.58f;
            _edge = Color.Lerp(preset.rim, preset.ink, .24f).linear;
            _hot = Color.Lerp(preset.mid, Color.white, .75f).linear;
            var graph = optics.Effect;
            _gpu = allowGpu && SystemInfo.supportsComputeShaders && graph != null && graph.visualEffectAsset != null;
            optics.gameObject.SetActive(_gpu);
            gameObject.SetActive(true);
            if (_mesh == null)
            {
                _mesh = new Mesh { name = "Impact wave and streaks", hideFlags = HideFlags.DontSave };
                _mesh.MarkDynamic();
                drawing.sharedMesh = _mesh;
            }
            drawing.transform.localScale = Vector3.one * _radius;
            if (_gpu)
            {
                optics.ApplySeed(seed, true);
                graph.SetFloat(AnimeVfxIds.Scale, _radius * (Guard ? .32f : Sword ? .40f : .49f));
                graph.SetVector4(AnimeVfxIds.MidColor, preset.mid.linear * .78f);
                graph.SetVector4(AnimeVfxIds.CoreColor, _hot * .84f);
                graph.pause = !Application.isPlaying;
                graph.Reinit();
            }
            Spray(seed);
            if (refraction != null)
            {
                refraction.enabled = allowGpu && AcquireColor(camera);
                if (refraction.enabled && _properties == null) _properties = new MaterialPropertyBlock();
            }
            Sample(0);
        }

        private void Spray(uint seed)
        {
            chips.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            chips.randomSeed = seed | 1u;
            chips.Play();
            int count = Mathf.Min(48, _preset.sparks + (Guard ? 3 : 10));
            for (int i=0; i<count; i++)
            {
                float speed = 1.7f + 5.4f*N(i+64);
                float angle = _angle + (Launch && i%3 != 0 ? N(i)*1.65f-.825f : N(i)*Tau);
                var direction = Dir(angle, N(i+128)*1.35f-.8f).normalized;
                chips.Emit(new ParticleSystem.EmitParams {
                    applyShapeToPosition = false,
                    position = direction * (.04f * _radius),
                    velocity = direction * (speed * _radius),
                    startSize = (.024f + .048f*N(192+i))*_radius,
                    startColor = Color.Lerp(_preset.mid, Color.white, N(i+19)*.86f),
                    startLifetime = Mathf.Min(.345f, .126f + .245f*N(i+39) - .008f*speed)
                }, 1);
            }
        }

        private void LateUpdate() => Sample(Time.unscaledTime - _start);
        private void OnDisable() => ReleaseColor();
        private void OnDestroy() => ActorVisualEffectGeometry.Release(_mesh);

        public void StopBurst()
        {
            if (_gpu) optics.Effect.Stop();
            chips.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            gameObject.SetActive(false);
        }

        public void Sample(float seconds)
        {
            if (seconds >= Duration) { StopBurst(); return; }
            _points.Clear(); _colors.Clear(); _indices.Clear();
            float front = Ease(seconds / .226f);
            Refract(front, seconds);
            if (seconds < .24f) Wave(front, seconds);
            if (seconds < .146f) Beams(seconds);
            if (seconds < .124f) Flash(seconds);
            if (seconds < .185f) Shards(seconds);
            if (seconds < .20f) Signature(seconds);
            _mesh.Clear();
            _mesh.SetVertices(_points);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_indices,0);
        }

        // Each cross-section sweeps five rails from transparent edge through the luminous ridge.
        // Depth, angular speed and taper vary around the circumference, including the back of the ring.
        private void Wave(float front, float t)
        {
            float r = (.105f + 1.04f*front) * (Guard ? .80f : 1);
            float light = Fade(t,.026f,.157f);
            float amp = Fade(t,.058f,.24f);
            Color mid = _preset.mid.linear;
            for (int j=0; j<=64; j++)
            {
                float a = j * (Tau/64);
                Vector3 d = Dir(a);
                float z = .19f * Mathf.Cos(a + _angle);
                if (light > 0)
                {
                    float size = .06f + .69f * Ease(t/.148f);
                    Vector3 p = d*size;
                    p.z = z*size;
                    float w = size * (.48f - .22f*front);
                    Strip(j,p-d*w*1.75f,p-d*w*.57f,p,p+d*w*.18f,p+d*w*.7f,
                        Color.Lerp(mid,_edge,.4f),mid,.42f*light,.27f,.56f);
                }
            }
            for (int j=0; j<=80; j++)
            {
                float a = j * (Tau/80);
                float phase = a + _angle + front*1.8f;
                float swell = Mathf.Sin(phase*3f) + .46f*Mathf.Sin(phase*7f + front*3f);
                float emphasis = Mathf.Clamp01(.46f + .53f*Mathf.Sin(phase*2) + .18f*swell);
                float width = (.005f + .024f*emphasis) * (.46f + .54f*amp);
                Vector3 d = Dir(a);
                Vector3 p = d*(r*(1 + .035f*swell));
                p.y *= .86f + .07f*Mathf.Cos(phase);
                p.z = r * (.29f*Mathf.Cos(a-_angle) + .09f*swell);
                Strip(j,p-d*width*5,p-d*width,p,p+d*width*.49f,p+d*width*3,
                    mid,_hot,amp*emphasis,.45f,.65f);
            }
        }

        private void Flash(float t)
        {
            float radius = (.34f+.56f*Ease(t/.092f)) * (Guard ? .75f : 1);
            float light = Fade(t,.012f,.124f);
            for (int i=0; i<=40; i++)
            {
                var p=Dir(i*Tau/40)*radius;
                int start=_points.Count;
                _points.Add(Vector3.zero); _points.Add(p*.12f); _points.Add(p*.32f); _points.Add(p*.62f); _points.Add(p);
                Color c=Color.white; c.a=light; _colors.Add(c);
                c=_hot; c.a=.83f*light; _colors.Add(c);
                c=_preset.mid.linear; c.a=.48f*light; _colors.Add(c);
                c=_preset.rim.linear; c.a=.14f*light; _colors.Add(c);
                c.a=0; _colors.Add(c);
                Join(i,start);
            }
        }

        private void Beams(float t)
        {
            int count = Guard ? 4 : Cross ? 9 : 7;
            float open = Ease(t/.058f);
            float close = Mathf.SmoothStep(0,1,Mathf.Clamp01((t-.032f)/.114f));
            for (int i=0; i<count; i++)
            {
                float a = _angle + i*Tau/count + (N(130+i)-.5f)*.56f;
                if (Cross && i<4) a = _angle + i*Tau/4;
                if (Launch && i<4) a = _angle + (N(i+71)-.5f)*1.15f;
                var d = Dir(a, N(i+160)-.6f);
                var side = Perp(d);
                float length = (.35f + .65f*open)*(.70f + .63f*N(8+i));
                if (Guard) length *= .64f;
                float intensity = (.31f + .41f*N(i+46))*(1-close);
                for (int j=0; j<5; j++)
                {
                    float u = j*.25f;
                    float w = (.012f + u*(.05f+.084f*N(i+82)))*(1-.84f*close);
                    var p = d*(length*Mathf.Lerp(.04f+.53f*close,1,u));
                    Section(j,p,side,w,_preset.mid.linear,Color.Lerp(_hot,_preset.mid.linear,u),
                        intensity*(1-u*u),.55f);
                }
            }
        }

        private void Shards(float t)
        {
            int count = Guard ? 10 : Sword ? 17 : Cross ? 35 : 28;
            for (int i=0; i<count; i++)
            {
                float age = Mathf.Clamp01((t-.019f*N(i+87))/(.078f+.107f*N(i+112)));
                if ((age <= 0 && t > 0) || age >= 1) continue;
                float a = _angle + N(i+10)*Tau;
                if (i%3 != 0)
                {
                    float spread = Launch ? 1.14f : Sword ? .58f : 1.57f;
                    float fork = Launch || i%2 == 0 ? 0 : Cross ? Mathf.PI*.5f : Mathf.PI;
                    a = _angle + fork + (N(i+145)-.5f)*spread;
                }
                float size = N(i+176);
                var d = Dir(a, N(i+209)-.65f);
                float reach = (.29f+.84f*size*size)*(Guard ? .61f : 1);
                float head = reach*(.24f+.85f*Ease(age*1.45f));
                float tail = head*Mathf.SmoothStep(0,1,age);
                float w = (.010f+.041f*N(i+36))*(1-age*age);
                float intensity = Fade(age,.36f,1);
                var side = Perp(d);
                Vector3 p = d*tail;
                Section(0,p,side,w*.16f,_edge,_hot,0,.4f);
                Section(1,Vector3.Lerp(p,d*head,.28f),side,w*1.7f,_preset.mid.linear,_hot,intensity,.29f);
                Section(2,Vector3.Lerp(p,d*head,.75f),side,w*.56f,_edge,_hot,.94f*intensity,.32f);
                Section(3,d*head,side,.0001f,_edge,_preset.mid.linear,0,.2f);
            }
        }

        private void Signature(float t)
        {
            float strength = Fade(t,.048f,.20f);
            float r = .26f+.66f*Ease(t/.156f);
            if (Guard)
            {
                for (int i=0; i<=6; i++)
                {
                    var d = Dir(i*Tau/6);
                    Section(i,d*(r*.91f),d,.074f*strength,_preset.rim.linear,_hot,strength,.28f);
                }
            }
            else if (Sword)
            {
                Vector3 axis = Dir(_angle,.27f);
                for (int i=0; i<=46; i++)
                {
                    float u=i/46f;
                    float a = (u-.5f)*3.64f;
                    var p = (axis*Mathf.Sin(a)*1.48f + Perp(axis)*(.10f-.74f*Mathf.Cos(a)))*r;
                    var side = axis*Mathf.Sin(a)*.5f - Perp(axis)*Mathf.Cos(a);
                    float w = Mathf.Sin(Mathf.PI*u)*strength;
                    Section(i,p,side,.17f*w,_preset.mid.linear,Color.white,w,.44f);
                }
            }
            else if (_preset.shape == HitShape.Electric)
            {
                for (int i=0; i<3; i++)
                {
                    var d = Dir(_angle + i*2.17f, N(i+77)-.5f);
                    for (int j=0; j<=12; j++)
                    {
                        float u = j/12f;
                        float bend = (N(i*17+j+(int)(t*32)*27)-.5f)*.27f;
                        var p = d*(r*1.37f*u) + Perp(d)*bend;
                        Section(j,p,Perp(d),.053f*strength*(1-.7f*u),_preset.mid.linear,_hot,strength,.20f);
                    }
                }
            }
        }

        private float N(int i) => _noise[i & 255];
        private static float Ease(float x) { x=1-Mathf.Clamp01(x); return 1-x*x*x; }
        private static float Fade(float t,float start,float end) => 1-Mathf.SmoothStep(0,1,(t-start)/(end-start));
        private static Vector3 Dir(float a, float z=0) => new Vector3(Mathf.Cos(a),Mathf.Sin(a),z);
        private static Vector3 Perp(Vector3 d) => new Vector3(-d.y,d.x,0);

        private void Section(int j,Vector3 p,Vector3 n,float w,Color edge,Color core,float power,float shoulder)
        {
            Vector3 v=n*w;
            Strip(j,p-v,p-v*shoulder,p,p+v*shoulder,p+v,edge,core,power,.52f,.52f);
        }

        private void Strip(int j,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 e,
            Color edge,Color core,float power,float left,float right)
        {
            int k=_points.Count;
            _points.Add(a); _points.Add(b); _points.Add(c); _points.Add(d); _points.Add(e);
            edge.a=0; _colors.Add(edge);
            edge.a=power*left; _colors.Add(edge);
            core.a=power; _colors.Add(core);
            edge.a=power*right; _colors.Add(edge);
            edge.a=0; _colors.Add(edge);
            Join(j,k);
        }

        private void Join(int j,int k)
        {
            if (j==0) return;
            for (int m=k; m<k+4; m++)
            {
                _indices.Add(m-5); _indices.Add(m); _indices.Add(m-4);
                _indices.Add(m-4); _indices.Add(m); _indices.Add(m+1);
            }
        }

        private static readonly int Visibility = Shader.PropertyToID("_Visibility");
        private MaterialPropertyBlock _properties;
        private UniversalAdditionalCameraData _cameraData;

        private struct ColorRequest
        {
            public CameraOverrideOption previous;
            public int users;
        }

        // Overlapping contacts share one opaque copy. Leave mobile camera budgets alone.
        private static readonly Dictionary<UniversalAdditionalCameraData,ColorRequest> Requests =
            new Dictionary<UniversalAdditionalCameraData,ColorRequest>();

        private bool AcquireColor(Camera camera)
        {
            if (camera == null) return false;
            var data = camera.GetUniversalAdditionalCameraData();
            if (data.renderType != CameraRenderType.Base || (Application.isMobilePlatform && !data.requiresColorTexture))
                return false;
            if (!Requests.TryGetValue(data,out var request))
            {
                request.previous=data.requiresColorOption;
                data.requiresColorOption=CameraOverrideOption.On;
            }
            request.users++;
            Requests[data]=request;
            _cameraData=data;
            return true;
        }

        private void ReleaseColor()
        {
            var data=_cameraData;
            _cameraData=null;
            if (ReferenceEquals(data,null) || !Requests.TryGetValue(data,out var request)) return;
            if (--request.users>0) { Requests[data]=request; return; }
            Requests.Remove(data);
            if (data != null && data.requiresColorOption == CameraOverrideOption.On)
                data.requiresColorOption=request.previous;
        }

        private void Refract(float front,float t)
        {
            if (refraction == null || !refraction.enabled) return;
            if (t >= .19f)
            {
                refraction.enabled=false;
                ReleaseColor();
                return;
            }
            float r = _radius*(.23f+1.06f*front);
            refraction.transform.localScale = Vector3.one*r;
            _properties.SetFloat(Visibility, Fade(t,.055f,.19f)*(Guard ? .68f : 1));
            refraction.SetPropertyBlock(_properties);
        }
    }
}
