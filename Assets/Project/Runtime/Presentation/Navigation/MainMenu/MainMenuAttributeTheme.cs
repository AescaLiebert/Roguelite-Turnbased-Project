using UnityEngine;

namespace FightingAllstar.Presentation.Navigation
{
    /// <summary>
    /// Maps each FighterAttribute to its Main Menu visual palette
    /// (character silhouette shadow + subtle ambient accent).
    /// Blue matches the Figma reference (#5078CF @ 50–55% alpha).
    /// </summary>
    public static class MainMenuAttributeTheme
    {
        public readonly struct Palette
        {
            public readonly Color ShadowColor;
            public readonly Color AccentColor;
            public readonly string Code;

            public Palette(Color shadowColor, Color accentColor, string code)
            {
                ShadowColor = shadowColor;
                AccentColor = accentColor;
                Code = code;
            }
        }

        public static Palette For(FighterAttribute attribute)
        {
            switch (attribute)
            {
                case FighterAttribute.Blue:
                    return new Palette(
                        new Color(0.314f, 0.471f, 0.812f, 0.54f), // #5078CF (Figma char_shadow)
                        new Color(0.369f, 0.620f, 1.000f, 0.72f),
                        "BLUE");
                case FighterAttribute.Red:
                    return new Palette(
                        new Color(0.878f, 0.243f, 0.220f, 0.54f),
                        new Color(1.000f, 0.345f, 0.298f, 0.72f),
                        "RED");
                case FighterAttribute.Green:
                    return new Palette(
                        new Color(0.180f, 0.769f, 0.443f, 0.54f),
                        new Color(0.243f, 0.902f, 0.525f, 0.72f),
                        "GREEN");
                case FighterAttribute.Yellow:
                    return new Palette(
                        new Color(0.929f, 0.710f, 0.145f, 0.54f),
                        new Color(1.000f, 0.808f, 0.235f, 0.72f),
                        "YELLOW");
                case FighterAttribute.Purple:
                    return new Palette(
                        new Color(0.612f, 0.329f, 0.894f, 0.56f),
                        new Color(0.745f, 0.447f, 1.000f, 0.72f),
                        "PURPLE");
                case FighterAttribute.Darkness:
                    return new Palette(
                        new Color(0.345f, 0.212f, 0.565f, 0.64f),
                        new Color(0.553f, 0.392f, 0.855f, 0.72f),
                        "DARKNESS");
                case FighterAttribute.Light:
                    return new Palette(
                        new Color(0.961f, 0.910f, 0.635f, 0.54f),
                        new Color(1.000f, 0.957f, 0.745f, 0.78f),
                        "LIGHT");
                case FighterAttribute.Infinity:
                    return new Palette(
                        new Color(0.204f, 0.859f, 0.831f, 0.54f),
                        new Color(0.314f, 0.961f, 0.933f, 0.76f),
                        "INFINITY");
                default:
                    return new Palette(
                        new Color(0.314f, 0.471f, 0.812f, 0.54f),
                        new Color(0.647f, 0.796f, 0.812f, 0.65f),
                        "NEUTRAL");
            }
        }
    }
}
