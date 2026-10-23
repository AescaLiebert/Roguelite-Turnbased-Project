using FightingAllstar.Core.Content;
using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(SpreadDefinition))]
public sealed class SpreadDefinitionDrawer : PropertyDrawer
{
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
        (EditorGUIUtility.singleLineHeight + 2) * 4 + 38;

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);
        var row = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
        EditorGUI.LabelField(row, label, EditorStyles.boldLabel);
        row.y += row.height + 2;
        EditorGUI.PropertyField(row, property.FindPropertyRelative("Timing"));
        row.y += row.height + 2;
        var ratio = property.FindPropertyRelative("RatioBp");
        EditorGUI.BeginChangeCheck();
        var percent = EditorGUI.FloatField(row, "Damage (%)", ratio.intValue / 100f);
        if (EditorGUI.EndChangeCheck()) ratio.intValue = Mathf.Max(0, Mathf.RoundToInt(percent * 100));
        row.y += row.height + 2;
        using (new EditorGUI.DisabledScope(property.FindPropertyRelative("Timing").intValue == (int)SpreadTiming.Final))
            EditorGUI.PropertyField(row, property.FindPropertyRelative("IncludeAdditionalDamage"));
        row.y += row.height + 2; row.height = 36;
        EditorGUI.HelpBox(row, "0% disables Spread. Adjacent occupied slots; strongest overlap wins. Final always includes on-attack additional damage.", MessageType.Info);
        EditorGUI.EndProperty();
    }
}
