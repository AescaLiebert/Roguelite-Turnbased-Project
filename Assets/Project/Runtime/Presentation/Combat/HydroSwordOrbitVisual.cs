using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    /// <summary>
    /// Prefab-authored shared Hydro Sword orbital visual for Xingqiu's Guhua Sword (3 calmer
    /// protective swords) and Raincutter (4 radiant swords + lush water veil + coordinated
    /// Hydro sword volley). Owns Enter, Loop, seamless 3↔4 upgrade, Volley, and Exit clocks.
    /// </summary>
    public sealed class HydroSwordOrbitVisual : MonoBehaviour
    {
        public const float EnterDuration = 0.55f;
        public const float ExitDuration = 0.48f;
        public const float VolleyDuration = 0.48f;

        [Header("Authored Prefab References")]
        public Transform[] swordSlots;
        public Renderer[] swordBladeRenderers;
        public Renderer[] swordHaloRenderers;
        public Transform[] medallionFlares;
        public Renderer[] medallionFlareRenderers;
        public Transform[] wakeArcs;
        public Renderer[] wakeArcRenderers;
        public Transform waterVeilRing;
        public Renderer waterVeilRenderer;
        public Transform enterRippleRing;
        public Renderer enterRippleRenderer;
        public Transform[] volleyBolts;
        public Renderer[] volleyBoltRenderers;
        public Transform impactRipple;
        public Renderer impactRippleRenderer;
        public Transform[] loopDroplets;
        public Renderer[] loopDropletRenderers;
        public Transform[] burstDroplets;
        public Renderer[] burstDropletRenderers;

        public bool Active => _hasGuhua || _hasRaincutter;
        public bool HasGuhua => _hasGuhua;
        public bool HasRaincutter => _hasRaincutter;
        public bool Entering => _entering;
        public bool Exiting => _exiting;
        public bool VolleyActive => _volleyActive;
        public int ActiveSwordCount => _hasRaincutter ? 4 : (_hasGuhua ? 3 : 0);

        private MaterialPropertyBlock _mpb;
        private float _height = 2f;
        private float _radius = 0.5f;
        private bool _hasGuhua;
        private bool _hasRaincutter;
        private bool _entering;
        private bool _exiting;
        private bool _hidden;
        private float _started;
        private float _entered;
        private float _exited;
        private float _upgradeStarted = -100f;
        private int _exitSwordCount = 4;
        private float _exitStartOrbitDeg;
        private float _currentOrbitDeg;

        // Volley attack-trigger state
        private bool _volleyActive;
        private float _volleyStarted = -100f;
        private Vector3 _volleyTargetWorld;
        private Vector3[] _volleyOriginWorld;
        private bool _volleyIsConsume;

        private static readonly int PhaseId = Shader.PropertyToID("_Phase");
        private static readonly int RevealId = Shader.PropertyToID("_Reveal");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int FlashId = Shader.PropertyToID("_Flash");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int VisibilityId = Shader.PropertyToID("_Visibility");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");

        public void Configure(float height, float bodyRadius, float groundOffset)
        {
            _height = Mathf.Clamp(height, 1.4f, 4.0f);
            _radius = Mathf.Clamp(bodyRadius, 0.35f, 1.2f);
            transform.localPosition = Vector3.up * groundOffset;
            transform.localRotation = Quaternion.identity;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            if (_volleyOriginWorld == null) _volleyOriginWorld = new Vector3[3];
            SetImmediateInactive();
        }

        public void SetStates(bool guhua, bool raincutter, bool immediate = false)
        {
            var wasActive = Active;
            var wasRaincutter = _hasRaincutter;
            var prevCount = ActiveSwordCount;

            if (immediate && !guhua && !raincutter)
            {
                SetImmediateInactive();
                return;
            }

            _hasGuhua = guhua;
            _hasRaincutter = raincutter;
            var now = Time.unscaledTime;

            if (Active)
            {
                if (!wasActive)
                {
                    _started = now;
                    _exiting = false;
                    _entering = false;
                }
                else if (_exiting)
                {
                    _exiting = false;
                }
                if (raincutter && !wasRaincutter && wasActive)
                    _upgradeStarted = now;
                gameObject.SetActive(!_hidden);
            }
            else if (wasActive)
            {
                _exiting = true;
                _entering = false;
                _upgradeStarted = -100f;
                _exited = now;
                _exitSwordCount = Mathf.Max(3, prevCount);
                _exitStartOrbitDeg = _currentOrbitDeg;
                gameObject.SetActive(!_hidden);
            }
        }

        public void Enter(bool asRaincutter)
        {
            var now = Time.unscaledTime;
            var wasActive = Active;
            if (asRaincutter) _hasRaincutter = true;
            else _hasGuhua = true;
            _exiting = false;
            if (!wasActive)
            {
                _started = now;
                _entering = true;
                _entered = now;
            }
            else
            {
                // Upgrading or refreshing an active Hydro crown pulses the ring & new blade smoothly
                _entering = true;
                _entered = now;
                _upgradeStarted = now;
            }
            gameObject.SetActive(!_hidden);
        }

        public void ClearEnter() => _entering = false;

        public void TriggerVolley(Vector3 targetWorldPosition, bool isGuhuaConsume = false)
        {
            var now = Time.unscaledTime;
            _volleyActive = true;
            _volleyStarted = now;
            _volleyTargetWorld = targetWorldPosition;
            _volleyIsConsume = isGuhuaConsume;
            if (_volleyOriginWorld == null) _volleyOriginWorld = new Vector3[3];
            var baseCenter = transform.position + Vector3.up * (_height * 0.56f);
            for (var i = 0; i < 3; i++)
            {
                if (swordSlots != null && i < swordSlots.Length && swordSlots[i] != null && Active)
                    _volleyOriginWorld[i] = swordSlots[i].position;
                else
                {
                    var ang = (i * 120f + 35f) * Mathf.Deg2Rad;
                    _volleyOriginWorld[i] = baseCenter + new Vector3(Mathf.Sin(ang) * (_radius + 0.5f), 0.1f * (i - 1), Mathf.Cos(ang) * (_radius + 0.5f));
                }
            }
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        public void SetHidden(bool hidden)
        {
            if (_hidden == hidden) return;
            _hidden = hidden;
            if (hidden) _entering = false;
            gameObject.SetActive(((Active || _exiting) && !hidden) || _volleyActive);
        }

        public void SetImmediateInactive()
        {
            _hasGuhua = false;
            _hasRaincutter = false;
            _entering = false;
            _exiting = false;
            _volleyActive = false;
            _upgradeStarted = -100f;
            DisableAllRenderers();
            gameObject.SetActive(false);
        }

        public void Evaluate(float now, Camera camera)
        {
            if (!Active && !_exiting && !_volleyActive) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            // Keep orbital axis world-upright regardless of actor pitch/hit recoil
            transform.rotation = Quaternion.identity;

            var age = Mathf.Max(0f, now - _started);
            var enterT = _entering ? Mathf.Clamp01((now - _entered) / EnterDuration) : 1f;
            if (_entering && enterT >= 1f) _entering = false;

            var exitT = _exiting ? Mathf.Clamp01((now - _exited) / ExitDuration) : 0f;
            if (_exiting && exitT >= 1f)
            {
                _exiting = false;
                if (!Active && !_volleyActive) { SetImmediateInactive(); return; }
            }

            var volleyT = _volleyActive ? Mathf.Clamp01((now - _volleyStarted) / VolleyDuration) : 1f;
            if (_volleyActive && volleyT >= 1f)
            {
                _volleyActive = false;
                if (!Active && !_exiting) { SetImmediateInactive(); return; }
            }

            var isRaincutter = _hasRaincutter || (_exiting && _exitSwordCount >= 4);
            var swordCount = Active ? ActiveSwordCount : (_exiting ? _exitSwordCount : 0);
            var orbitSpeed = isRaincutter ? 108f : 82f;
            var baseRadius = _radius + _height * (isRaincutter ? 0.36f : 0.30f);
            var intensity = isRaincutter ? 1.18f : 0.80f;
            var swordLength = _height * (isRaincutter ? 0.66f : 0.56f);
            var swordWidth = swordLength * (isRaincutter ? 0.145f : 0.13f);

            var orbitDeg = _exiting
                ? _exitStartOrbitDeg + orbitSpeed * ExitDuration * (exitT - 0.35f * exitT * exitT)
                : age * orbitSpeed;
            if (_entering)
                orbitDeg -= (1f - EaseOutCubic(enterT)) * 55f;
            _currentOrbitDeg = orbitDeg;

            var upgradeFlash = Mathf.Exp(-Mathf.Pow((now - _upgradeStarted) / 0.18f, 2f)) * 0.9f;
            var enterRadiusScale = _entering ? Overshoot(enterT, 0.48f, 1.0f, 1.08f) : 1f;
            var exitRadiusAdd = _exiting ? Smooth(exitT) * 0.24f : 0f;
            var currentRadius = baseRadius * enterRadiusScale + exitRadiusAdd;
            var crownCenterY = _height * 0.50f;
            var camRot = camera != null ? camera.transform.rotation : Quaternion.identity;

            var crownVisible = (Active || _exiting) && !_hidden;

            // 1. Evaluate 3 (Guhua Sword) or 4 (Raincutter) vertical downward-pointing Jian Swords
            if (swordSlots != null)
            {
                for (var i = 0; i < swordSlots.Length; i++)
                {
                    var slot = swordSlots[i];
                    var bladeRend = swordBladeRenderers != null && i < swordBladeRenderers.Length ? swordBladeRenderers[i] : null;
                    var haloRend = swordHaloRenderers != null && i < swordHaloRenderers.Length ? swordHaloRenderers[i] : null;
                    var medTrans = medallionFlares != null && i < medallionFlares.Length ? medallionFlares[i] : null;
                    var medRend = medallionFlareRenderers != null && i < medallionFlareRenderers.Length ? medallionFlareRenderers[i] : null;
                    var wakeTrans = wakeArcs != null && i < wakeArcs.Length ? wakeArcs[i] : null;
                    var wakeRend = wakeArcRenderers != null && i < wakeArcRenderers.Length ? wakeArcRenderers[i] : null;

                    if (slot == null || i >= swordCount || !crownVisible)
                    {
                        SetRendererOff(bladeRend); SetRendererOff(haloRend); SetRendererOff(medRend); SetRendererOff(wakeRend);
                        continue;
                    }

                    // Staggered top-to-bottom liquid condensation reveal during Enter
                    var stagger = i * 0.07f;
                    var swordEnter = _entering ? Mathf.Clamp01((enterT - stagger) / Mathf.Max(0.20f, 0.72f - stagger)) : 1f;
                    var reveal = Smooth(swordEnter);
                    var dissolve = _exiting ? Smooth(Mathf.InverseLerp(0.06f, 0.96f, exitT)) : 0f;
                    var vis = _exiting ? (1f - Smooth(Mathf.InverseLerp(0.75f, 1.0f, exitT))) : Mathf.Clamp01(swordEnter * 4f);
                    var flash = upgradeFlash + (_entering ? Mathf.Exp(-Mathf.Pow((swordEnter - 0.52f) / 0.16f, 2f)) * 0.95f : 0f);

                    var angDeg = orbitDeg + i * (360f / swordCount);
                    var angRad = angDeg * Mathf.Deg2Rad;
                    var bob = Mathf.Sin(age * 2.8f + i * (Mathf.PI * 2f / swordCount)) * 0.075f;
                    var exitLift = _exiting ? Smooth(exitT) * 0.16f : 0f;

                    var localPos = new Vector3(Mathf.Sin(angRad) * currentRadius, crownCenterY + bob + exitLift, Mathf.Cos(angRad) * currentRadius);
                    var localRot = Quaternion.Euler(0f, angDeg, Mathf.Sin(age * 2.4f + i) * 3.5f);
                    var widthNarrow = _exiting ? Mathf.Lerp(1f, 0.18f, Smooth(exitT)) : 1f;
                    var scaleMul = 1f;

                    // Volley animation for launching swords (indices 0,1,2)
                    if (_volleyActive && i < 3)
                    {
                        if (volleyT < 0.28f)
                        {
                            // Beat 1 (0.00..0.13s): Aim nose-down toward target + recoil pullback + bright white-cyan flare
                            var aim = Smooth(Mathf.Clamp01(volleyT / 0.24f));
                            var toTarget = (_volleyTargetWorld - transform.TransformPoint(localPos));
                            var aimDir = toTarget.sqrMagnitude > 0.001f ? toTarget.normalized : transform.forward;
                            // Blade tip points along local -Y -> align -Y with aimDir!
                            var aimRot = Quaternion.FromToRotation(Vector3.down, aimDir);
                            localRot = Quaternion.Slerp(localRot, aimRot, aim);
                            localPos -= aimDir * (0.14f * aim);
                            flash = Mathf.Max(flash, aim * 1.35f);
                        }
                        else if (volleyT < 0.56f)
                        {
                            // Beat 2: Sword launched as fast VolleyBolt -> hide/dip orbital slot briefly
                            vis *= _volleyIsConsume ? 0f : 0.10f;
                        }
                        else if (!_volleyIsConsume && Active)
                        {
                            // Beat 3 (0.27..0.48s): Seamless liquid re-condensation in orbit!
                            var recond = Smooth(Mathf.InverseLerp(0.56f, 0.98f, volleyT));
                            reveal = recond;
                            scaleMul = Mathf.Lerp(0.65f, 1.0f, recond);
                            flash = Mathf.Max(flash, Mathf.Sin(recond * Mathf.PI) * 0.85f);
                        }
                    }

                    slot.localPosition = localPos;
                    slot.localRotation = localRot;
                    slot.localScale = new Vector3(swordWidth * widthNarrow * scaleMul, swordLength * scaleMul, swordWidth * widthNarrow * scaleMul);

                    if (medTrans != null) medTrans.rotation = camRot * Quaternion.Euler(0f, 0f, age * 28f + i * 45f);

                    var seed = (i + 1) * 0.237f;
                    ApplyProps(bladeRend, age, reveal, dissolve, flash, intensity, vis, seed);
                    ApplyProps(haloRend, age, reveal, dissolve, flash, intensity * (isRaincutter ? 1.05f : 0.72f), vis * 0.92f, seed);
                    ApplyProps(medRend, age, reveal, dissolve, flash, intensity * (isRaincutter ? 1.15f : 0.75f), vis, seed);

                    if (wakeTrans != null)
                    {
                        wakeTrans.localPosition = Vector3.up * (crownCenterY + bob * 0.5f + 0.08f);
                        wakeTrans.localRotation = Quaternion.Euler(0f, angDeg, 0f);
                        wakeTrans.localScale = new Vector3(currentRadius, isRaincutter ? 0.36f : 0.22f, currentRadius);
                    }
                    var wakeVis = vis * (_entering ? Smooth(Mathf.InverseLerp(0.45f, 0.95f, enterT)) : 1f) * (isRaincutter ? 0.85f : 0.45f) * (1f - dissolve);
                    ApplyProps(wakeRend, age, 1f, dissolve, flash * 0.5f, intensity, wakeVis, seed);
                }
            }

            // 2. Translucent Horizontal Connecting Water-Veil Ring (signature Raincutter chest/waist band!)
            if (waterVeilRing != null)
            {
                var veilEnter = _entering ? Smooth(Mathf.InverseLerp(0.32f, 0.95f, enterT)) : 1f;
                var veilExit = _exiting ? Smooth(Mathf.InverseLerp(0.0f, 0.42f, exitT)) : 0f;
                var veilRadius = currentRadius * 0.94f * (1f + veilExit * 0.26f);
                var veilHeight = _height * (isRaincutter ? 0.28f : 0.16f);
                waterVeilRing.localPosition = Vector3.up * (_height * 0.56f);
                waterVeilRing.localRotation = Quaternion.Euler(0f, orbitDeg * 0.45f, 0f);
                waterVeilRing.localScale = new Vector3(veilRadius, veilHeight, veilRadius);
                var veilVis = crownVisible ? veilEnter * (1f - veilExit) * (isRaincutter ? 0.95f : 0.42f) : 0f;
                ApplyProps(waterVeilRenderer, age, veilEnter, veilExit, upgradeFlash * 0.6f, intensity, veilVis, 0.11f);
            }

            // 3. Expanding Waist Hydro Ripple Ring (Enter & Raincutter Upgrade)
            if (enterRippleRing != null)
            {
                var ringT = _entering ? Mathf.Clamp01(enterT / 0.55f)
                    : (now - _upgradeStarted < 0.38f ? Mathf.Clamp01((now - _upgradeStarted) / 0.38f) : 1f);
                var ringVis = crownVisible && ringT < 0.99f ? Mathf.Sin(ringT * Mathf.PI) * (1f - ringT * 0.4f) : 0f;
                if (ringVis > 0.002f)
                {
                    var s = baseRadius * Mathf.Lerp(0.38f, 1.38f, EaseOutCubic(ringT));
                    enterRippleRing.localPosition = Vector3.up * (_height * 0.52f);
                    enterRippleRing.localRotation = Quaternion.Euler(0f, age * 40f, 0f);
                    enterRippleRing.localScale = new Vector3(s, 1f, s);
                }
                ApplyProps(enterRippleRenderer, age, 1f, 0f, 0.5f, intensity, ringVis, 0.29f);
            }

            // 4. Coordinated Follow-Up Volley Bolts & Target Impact Splash
            EvaluateVolley(age, volleyT, intensity, camRot);

            // 5. Ambient Loop Water Motes & Enter/Exit/Volley Droplet Burst
            EvaluateDroplets(age, enterT, exitT, volleyT, currentRadius, crownCenterY, intensity, isRaincutter, crownVisible, camRot);
        }

        private void EvaluateVolley(float age, float volleyT, float intensity, Quaternion camRot)
        {
            if (volleyBolts != null)
            {
                for (var i = 0; i < volleyBolts.Length; i++)
                {
                    var bolt = volleyBolts[i];
                    var rend = volleyBoltRenderers != null && i < volleyBoltRenderers.Length ? volleyBoltRenderers[i] : null;
                    if (bolt == null) continue;
                    if (!_volleyActive)
                    {
                        SetRendererOff(rend);
                        continue;
                    }
                    var start = 0.20f + i * 0.06f;
                    var end = 0.58f + i * 0.06f;
                    var u = Mathf.InverseLerp(start, end, volleyT);
                    if (u <= 0.001f || u >= 0.999f)
                    {
                        SetRendererOff(rend);
                        continue;
                    }
                    var origin = _volleyOriginWorld != null && i < _volleyOriginWorld.Length ? _volleyOriginWorld[i] : transform.position + Vector3.up;
                    var toTarget = _volleyTargetWorld - origin;
                    var right = Vector3.Cross(Vector3.up, toTarget.sqrMagnitude > 0.001f ? toTarget.normalized : Vector3.forward).normalized;
                    var sideArc = (i - 1) * 0.42f * Mathf.Sin(u * Mathf.PI);
                    var liftArc = (0.28f + (i == 1 ? 0.14f : 0f)) * Mathf.Sin(u * Mathf.PI);
                    var pos = Vector3.Lerp(origin, _volleyTargetWorld, EaseInOut(u)) + right * sideArc + Vector3.up * liftArc;
                    var nextU = Mathf.Min(1f, u + 0.04f);
                    var nextPos = Vector3.Lerp(origin, _volleyTargetWorld, EaseInOut(nextU))
                        + right * ((i - 1) * 0.42f * Mathf.Sin(nextU * Mathf.PI))
                        + Vector3.up * ((0.28f + (i == 1 ? 0.14f : 0f)) * Mathf.Sin(nextU * Mathf.PI));
                    var dir = (nextPos - pos).sqrMagnitude > 0.0001f ? (nextPos - pos).normalized : toTarget.normalized;

                    bolt.position = pos;
                    bolt.rotation = Quaternion.LookRotation(dir, Vector3.up);
                    bolt.localScale = new Vector3(0.28f, 0.28f, Mathf.Lerp(1.15f, 1.75f, Mathf.Sin(u * Mathf.PI)));
                    var vis = Mathf.Clamp01(u * 8f) * (1f - Smooth(Mathf.InverseLerp(0.84f, 1.0f, u)));
                    ApplyProps(rend, age, 1f, 0f, 1.15f, intensity * 1.25f, vis, 0.17f + i * 0.31f);
                }
            }

            if (impactRipple != null)
            {
                var hitT = _volleyActive ? Mathf.InverseLerp(0.48f, 0.95f, volleyT) : 1f;
                var hitVis = (_volleyActive && hitT > 0.001f && hitT < 0.999f) ? Mathf.Sin(hitT * Mathf.PI) : 0f;
                if (hitVis > 0.002f)
                {
                    impactRipple.position = _volleyTargetWorld;
                    impactRipple.rotation = camRot * Quaternion.Euler(90f, 0f, hitT * 45f);
                    var s = Mathf.Lerp(0.28f, 1.35f, EaseOutCubic(hitT));
                    impactRipple.localScale = new Vector3(s, 1f, s);
                }
                ApplyProps(impactRippleRenderer, age, 1f, 0f, 1.2f, intensity * 1.2f, hitVis, 0.77f);
            }
        }

        private void EvaluateDroplets(float age, float enterT, float exitT, float volleyT,
            float orbitRadius, float crownY, float intensity, bool isRaincutter, bool crownVisible, Quaternion camRot)
        {
            // Gentle ambient drifting droplets during Loop
            if (loopDroplets != null)
            {
                var loopStrength = crownVisible && Active ? (_entering ? Smooth(enterT) : 1f) * (isRaincutter ? 0.92f : 0.55f) : 0f;
                for (var i = 0; i < loopDroplets.Length; i++)
                {
                    var drop = loopDroplets[i];
                    var rend = loopDropletRenderers != null && i < loopDropletRenderers.Length ? loopDropletRenderers[i] : null;
                    if (drop == null) continue;
                    if (loopStrength <= 0.002f) { SetRendererOff(rend); continue; }
                    var seed = (i + 1) * 0.6180339f;
                    var cycle = Mathf.Repeat(age * (0.52f + (i % 3) * 0.16f) + seed, 1f);
                    var ang = (age * 0.95f) + i * 2.39996f;
                    var r = orbitRadius * (0.85f + 0.34f * Mathf.Sin(i * 1.9f + cycle * 2.5f));
                    var y = crownY - 0.25f + cycle * 0.62f + Mathf.Sin(cycle * 6.28f + i) * 0.06f;
                    drop.localPosition = new Vector3(Mathf.Sin(ang) * r, y, Mathf.Cos(ang) * r);
                    drop.rotation = camRot;
                    var s = (0.065f + (i % 3) * 0.024f) * Mathf.Sin(cycle * Mathf.PI);
                    drop.localScale = Vector3.one * s;
                    var vis = loopStrength * Mathf.Sin(cycle * Mathf.PI);
                    ApplyProps(rend, age, 1f, 0f, 0.35f, intensity, vis, seed);
                }
            }

            // Crisp gravity-arcing water splash burst for Exit, Enter pop, or Volley target impact!
            if (burstDroplets != null)
            {
                var mode = (_exiting && crownVisible) ? 2 : (_volleyActive && volleyT >= 0.46f ? 3 : (_entering && crownVisible ? 1 : 0));
                var burstT = mode == 2 ? exitT : (mode == 3 ? Mathf.InverseLerp(0.46f, 0.98f, volleyT) : (mode == 1 ? Mathf.Clamp01(enterT / 0.65f) : 1f));
                for (var i = 0; i < burstDroplets.Length; i++)
                {
                    var drop = burstDroplets[i];
                    var rend = burstDropletRenderers != null && i < burstDropletRenderers.Length ? burstDropletRenderers[i] : null;
                    if (drop == null) continue;
                    if (mode == 0 || burstT >= 0.99f) { SetRendererOff(rend); continue; }

                    var phi = i * 2.399963f;
                    var elev = ((i % 5) - 2) * 0.22f;
                    var dir = new Vector3(Mathf.Cos(phi), 0.45f + elev, Mathf.Sin(phi)).normalized;
                    if (mode == 3)
                    {
                        // Target splash droplets bursting around enemy torso
                        var speed = 1.4f + (i % 4) * 0.35f;
                        var pos = _volleyTargetWorld + dir * (speed * burstT) + Vector3.down * (1.35f * burstT * burstT);
                        drop.position = pos;
                    }
                    else if (mode == 2)
                    {
                        // Exit splash: droplets pop from the dissolving swords and fall gently with gravity
                        var swordAng = (_exitStartOrbitDeg + (i % Mathf.Max(1, _exitSwordCount)) * (360f / Mathf.Max(1, _exitSwordCount))) * Mathf.Deg2Rad;
                        var origin = new Vector3(Mathf.Sin(swordAng) * orbitRadius, crownY + ((i % 3) - 1) * 0.22f, Mathf.Cos(swordAng) * orbitRadius);
                        var speed = 0.65f + (i % 4) * 0.22f;
                        drop.localPosition = origin + dir * (speed * burstT) + Vector3.down * (1.15f * burstT * burstT);
                    }
                    else
                    {
                        // Enter condensation motes
                        var r = orbitRadius * Mathf.Lerp(0.55f, 1.25f, EaseOutCubic(burstT));
                        drop.localPosition = new Vector3(Mathf.Cos(phi) * r, crownY + elev * 0.6f + burstT * 0.28f, Mathf.Sin(phi) * r);
                    }

                    drop.rotation = camRot;
                    var size = (0.075f + (i % 3) * 0.025f) * (1f - burstT * 0.55f);
                    drop.localScale = Vector3.one * size;
                    var vis = Mathf.Clamp01(burstT * 8f) * (1f - Smooth(Mathf.InverseLerp(0.45f, 1.0f, burstT)));
                    ApplyProps(rend, age, 1f, 0f, 0.7f, intensity, vis, i * 0.17f);
                }
            }
        }

        private void ApplyProps(Renderer rend, float phase, float reveal, float dissolve, float flash, float intensity, float vis, float seed)
        {
            if (rend == null) return;
            var on = vis > 0.002f;
            if (rend.enabled != on) rend.enabled = on;
            if (!on) return;
            rend.GetPropertyBlock(_mpb);
            _mpb.SetFloat(PhaseId, phase);
            _mpb.SetFloat(RevealId, Mathf.Clamp01(reveal));
            _mpb.SetFloat(DissolveId, Mathf.Clamp01(dissolve));
            _mpb.SetFloat(FlashId, Mathf.Max(0f, flash));
            _mpb.SetFloat(IntensityId, intensity);
            _mpb.SetFloat(VisibilityId, Mathf.Clamp01(vis));
            _mpb.SetFloat(SeedId, seed);
            rend.SetPropertyBlock(_mpb);
        }

        private static void SetRendererOff(Renderer rend)
        {
            if (rend != null && rend.enabled) rend.enabled = false;
        }

        private void DisableAllRenderers()
        {
            DisableArray(swordBladeRenderers);
            DisableArray(swordHaloRenderers);
            DisableArray(medallionFlareRenderers);
            DisableArray(wakeArcRenderers);
            DisableArray(volleyBoltRenderers);
            DisableArray(loopDropletRenderers);
            DisableArray(burstDropletRenderers);
            SetRendererOff(waterVeilRenderer);
            SetRendererOff(enterRippleRenderer);
            SetRendererOff(impactRippleRenderer);
        }

        private static void DisableArray(Renderer[] arr)
        {
            if (arr == null) return;
            for (var i = 0; i < arr.Length; i++) SetRendererOff(arr[i]);
        }

        private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        private static float EaseOutCubic(float t) { t = Mathf.Clamp01(t); return 1f - Mathf.Pow(1f - t, 3f); }
        private static float EaseInOut(float t) { t = Mathf.Clamp01(t); return t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f; }
        private static float Overshoot(float t, float from, float to, float peak)
        {
            t = Mathf.Clamp01(t);
            if (t < 0.68f) return Mathf.Lerp(from, peak, EaseOutCubic(t / 0.68f));
            return Mathf.Lerp(peak, to, Smooth((t - 0.68f) / 0.32f));
        }
    }
}
