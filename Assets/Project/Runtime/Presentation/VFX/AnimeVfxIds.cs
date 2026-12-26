using UnityEngine;

namespace FightingAllstar.Presentation.VFX
{
    /// <summary>
    /// Cached Property and Event IDs enforcing the Fighting Allstar Standard VFX Graph Contract.
    /// Never pass raw string names to VisualEffect or MaterialPropertyBlock at runtime.
    /// </summary>
    public static class AnimeVfxIds
    {
        // Standard VFX Graph Events
        public static readonly int EventOnPlay = Shader.PropertyToID("OnPlay");
        public static readonly int EventOnEnter = Shader.PropertyToID("OnEnter");
        public static readonly int EventOnAct = Shader.PropertyToID("OnAct");
        public static readonly int EventOnImpact = Shader.PropertyToID("OnImpact");
        public static readonly int EventOnStop = Shader.PropertyToID("OnStop");
        public static readonly int EventOnExit = Shader.PropertyToID("OnExit");

        // Standard VFX Graph Blackboard Properties
        public static readonly int CoreColor = Shader.PropertyToID("CoreColor");
        public static readonly int MidColor = Shader.PropertyToID("MidColor");
        public static readonly int RimColor = Shader.PropertyToID("RimColor");
        public static readonly int InkColor = Shader.PropertyToID("InkColor");
        public static readonly int Scale = Shader.PropertyToID("Scale");
        public static readonly int Radius = Shader.PropertyToID("Radius");
        public static readonly int Intensity = Shader.PropertyToID("Intensity");
        public static readonly int TargetPosition = Shader.PropertyToID("TargetPosition");
        public static readonly int HitNormal = Shader.PropertyToID("HitNormal");
        public static readonly int Seed = Shader.PropertyToID("Seed");
        public static readonly int Visibility = Shader.PropertyToID("Visibility");

        // Standard Uber Shader MaterialPropertyBlock IDs (for Shuriken / MeshRenderer parity)
        public static readonly int ShaderCoreColor = Shader.PropertyToID("_CoreColor");
        public static readonly int ShaderMidColor = Shader.PropertyToID("_MidColor");
        public static readonly int ShaderRimColor = Shader.PropertyToID("_RimColor");
        public static readonly int ShaderInkColor = Shader.PropertyToID("_InkColor");
        public static readonly int ShaderErosion = Shader.PropertyToID("_Erosion");
        public static readonly int ShaderVisibility = Shader.PropertyToID("_Visibility");
        public static readonly int ShaderSeed = Shader.PropertyToID("_Seed");
        public static readonly int ShaderCustomTime = Shader.PropertyToID("_CustomTime");
    }
}
