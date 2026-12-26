#ifndef FIGHTING_ALLSTAR_ANIME_VFX_BLOCKS_INCLUDED
#define FIGHTING_ALLSTAR_ANIME_VFX_BLOCKS_INCLUDED

// ============================================================================
// Fighting Allstar — Unity 6.7+ VFX Graph 17.7 Custom HLSL Blocks
// Usage: In a VFX Graph Initialize/Update Context, add HLSL > Custom HLSL Block
// and #include "Assets/Project/Art/VFX/Standard/Shaders/AnimeVFX_Blocks.hlsl"
// ============================================================================

// 1. Log-Spiral Vortex / Tornado Kinematics (Archetype 1 & 3)
#if defined(VFX_USE_POSITION_CURRENT) && defined(VFX_USE_VELOCITY_CURRENT) && defined(VFX_USE_AGE_CURRENT) && defined(VFX_USE_LIFETIME_CURRENT)
void SakugaVortexPull(
    inout VFXAttributes attributes,
    in float swirlSpeed,
    in float upwardSpeed,
    in float radialExpand,
    in float dt)
{
    float3 p = attributes.position;
    float2 xz = p.xz;
    float r = max(0.05, length(xz));
    float2 tangent = float2(-xz.y, xz.x) / r;
    float2 outward = xz / r;

    float lifeT = saturate(attributes.age / max(0.0001, attributes.lifetime));
    float flare = 1.0 + lifeT * radialExpand;

    attributes.velocity.xz = tangent * (swirlSpeed * flare) + outward * (radialExpand * 0.65);
    attributes.velocity.y = upwardSpeed * (0.75 + 0.55 * lifeT);
    attributes.position += attributes.velocity * dt;
}
#endif

// 2. Asymmetric Hitstop Starburst Spike Initializer (Archetype 6A)
#if defined(VFX_USE_VELOCITY_CURRENT) && defined(VFX_USE_SCALEX_CURRENT) && defined(VFX_USE_SCALEY_CURRENT) && defined(VFX_USE_SEED_CURRENT)
void SakugaHitsparkInitialize(
    inout VFXAttributes attributes,
    in float baseSpeed,
    in float heroChance,
    in float heroLengthMult)
{
    float r0 = VFXRAND;
    float r1 = VFXRAND;
    float r2 = VFXRAND;

    // Asymmetric 3D burst direction biased slightly toward camera plane
    float phi = r0 * 6.28318530718;
    float cosTheta = lerp(-0.65, 0.65, r1);
    float sinTheta = sqrt(max(0.0, 1.0 - cosTheta * cosTheta));
    float3 dir = float3(cos(phi) * sinTheta, sin(phi) * sinTheta, cosTheta * 0.35);
    dir = normalize(dir);

    bool isHeroSpike = (r2 < saturate(heroChance));
    float lenMult = isHeroSpike ? heroLengthMult : lerp(0.55, 1.15, r2);
    float widthMult = isHeroSpike ? lerp(1.15, 1.65, r1) : lerp(0.35, 0.75, r0);

    attributes.velocity = dir * (baseSpeed * lenMult);
    attributes.scaleX *= widthMult;
    attributes.scaleY *= lenMult;
}
#endif

// 3. Sakuga Snap-Pop & Pinch-Out Scale Curve (Update Block)
#if defined(VFX_USE_AGE_CURRENT) && defined(VFX_USE_LIFETIME_CURRENT) && defined(VFX_USE_SCALEX_CURRENT) && defined(VFX_USE_SCALEY_CURRENT)
void SakugaSnapAndPinchScale(
    inout VFXAttributes attributes,
    in float peakHoldFraction,
    in float stretchFactor)
{
    float t = saturate(attributes.age / max(0.0001, attributes.lifetime));
    float pop = smoothstep(0.0, 0.10, t);
    float pinch = 1.0 - smoothstep(saturate(peakHoldFraction), 1.0, t);

    // Width pinches razor-thin while length keeps stretching outward
    attributes.scaleX = max(0.001, attributes.scaleX * pop * pinch);
    attributes.scaleY = max(0.001, attributes.scaleY * (0.65 + stretchFactor * (1.0 - pow(1.0 - t, 3.0))));
}
#endif

#endif
