using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    [CreateAssetMenu(menuName = "Fighting Allstar/Actor Visual Effect Settings")]
    public sealed class ActorVisualEffectSettings : ScriptableObject
    {
        [Header("Starting values — validate at the planning camera and during area grants")]
        [Range(.4f, 1.5f)] public float GrantDuration = 0.65f;
        [Range(.3f, .8f)] public float StunFlinchDuration = .45f;
        [Range(.4f, 1.8f)] public float IconSize = 1.05f;
        public Color AttackUp = new Color(1f, .42f, .08f);
        public Color DefenseUp = new Color(1f, .82f, .15f);
        public Color HealthUp = new Color(.36f, .92f, .24f);
        public Color BasicStatUp = new Color(.14f, .64f, 1f);
        public Color DamageModUp = new Color(.52f, .24f, .86f);
        public Color StatDown = new Color(.8f, .35f, .92f);
        public Color Stun = new Color(1f, .85f, .18f);

        [Header("Artifact activation — alpha controls intensity")]
        public Color Striker = new Color(1f, .13f, .23f, .9f);
        public Color Bulwark = new Color(1f, .69f, .13f, .9f);
        public Color Lifebloom = new Color(.25f, 1f, .56f, .9f);

        [Header("Persistent debuffs — starting values; test simultaneous status readability")]
        [Range(.3f, 1f)] public float DebuffEnterDuration = .7f;
        [Range(.25f, 1.5f)] public float DebuffParticleDensity = 1f;
        public Color Paralyze = new Color(1f, .8f, .12f);
        public Color Bleed = new Color(1f, .12f, .25f);
        public Color Poison = new Color(.4f, 1f, .2f);
        public Color Shock = new Color(.25f, .8f, 1f);
        public Color Ignite = new Color(1f, .37f, .06f);
        public Color EvilFlame = new Color(.68f, .18f, 1f);

        [Header("Special statuses — starting values; test aura direction and stacked effects")]
        [Range(.4f, 1.2f)] public float ExplosionDuration = .8f;
        public Color CardDisable = new Color(.82f, .5f, 1f);
        public Color ExtortBuff = new Color(.23f, 1f, .92f);
        public Color ExtortDebuff = new Color(.73f, .28f, .92f);
        public Color Explosion = new Color(1f, .62f, .1f);
        public Color Rejuvenation = new Color(.38f, 1f, .68f);

        [Header("Cryo — starting values; validate shell coverage, orbit clearance and exit readability")]
        [Range(.2f, 1f)] public float CryoEnterDuration = .5f;
        [Range(.2f, 1f)] public float CryoExitDuration = .6f;
        [Range(60f, 300f)] public float GlacialOrbitDegreesPerSecond = 155f;
        public Color Freeze = new Color(.24f, .72f, 1f, .65f);
        public Color FrostBite = new Color(.6f, .87f, 1f, .6f);
        public Color GlacialWaltz = new Color(.48f, .88f, 1f, .95f);
    }
}
