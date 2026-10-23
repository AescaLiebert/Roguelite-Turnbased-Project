using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Content;
using NUnit.Framework;
using UnityEditor;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public sealed class StudioUltimateCardSettingsTests
    {
        private const string Kensou98Path = "Assets/Project/Data/Character/Pre-Release_Phase/PR_KOF/kensou98.asset";

        [Test]
        public void EmptySharedUltimateAnimationSurvivesNativeRoundtrip()
        {
            var source = AssetDatabase.LoadAssetAtPath<CharacterObject>(Kensou98Path);
            Assert.IsNotNull(source, "Kensou98 is the source asset for this native-roundtrip regression.");

            var definition = CharacterObjectCatalogBuilder.CreateDefinition(source);
            definition.HasUltimateCardSettings = true;
            definition.UltimateDamageAnimation = null;

            StudioProductionBridge.ValidateNativeRoundtrip(source, definition, "regression-test");
        }

        [Test]
        public void ExplicitDefaultUltimateAnimationSurvivesNativeRoundtrip()
        {
            var source = AssetDatabase.LoadAssetAtPath<CharacterObject>(Kensou98Path);
            Assert.IsNotNull(source, "Kensou98 is the source asset for this native-roundtrip regression.");

            var definition = CharacterObjectCatalogBuilder.CreateDefinition(source);
            definition.HasUltimateCardSettings = true;
            definition.UltimateDamageAnimation = new DamageAttackDefinition();

            StudioProductionBridge.ValidateNativeRoundtrip(source, definition, "regression-test");
        }
    }
}
