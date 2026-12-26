using System;
using Strategy.Art.Editor;
using Strategy.Buildings;
using Strategy.Data;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class SquadSetup
{
    public static void Research()
    {
        var rules = Asset<ResearchData>("InfantryResearch");
        rules.Arsenal = Array.ConvertAll(new[] { "Iris", "Lyra", "Bastion", "Vega", "Atlas" }, Asset<UnitData>);
        EditorUtility.SetDirty(rules);
        AssetDatabase.SaveAssetIfDirty(rules);
        foreach (string id in new[] { "Assault", "AntiTank", "Generalist", "Sharpshooters" })
        {
            var squad = Asset<SquadData>(id);
            squad.Rules = rules;
            EditorUtility.SetDirty(squad);
            AssetDatabase.SaveAssetIfDirty(squad);
        }
        Facility(false, rules);
    }

    public static void Medicine() => Facility(true, Asset<ResearchData>("InfantryResearch"));

    private static void Facility(bool medical, ResearchData rules)
    {
        string id = medical ? "MedicalCenter" : "ResearchCenter";
        string path = "Assets/Prefabs/" + id + ".prefab";
        var data = Asset<BuildingData>(id);
        var so = new SerializedObject(data);
        so.FindProperty("_buildingName").stringValue = medical ? "Медцентр" : "Дослідний центр";
        so.FindProperty("_icon").objectReferenceValue = AndroidAssembly.Load<Sprite>("Assets/Picture/" + id + ".png");
        so.FindProperty("_economyCost").intValue = medical ? 165 : 210;
        so.FindProperty("_maxHealth").floatValue = medical ? 1100 : 1350;
        so.FindProperty("_buildTime").floatValue = medical ? 10 : 13;
        so.FindProperty("_gridFootprintCells").vector2IntValue = new(2, 2);
        so.FindProperty("_checkBoxSize").vector3Value = new(10, 6, 10);
        so.FindProperty("_checkBoxOffset").vector3Value = new(0, 3, 0);
        so.ApplyModifiedPropertiesWithoutUndo();
        // Зберігаємо авторські компоненти будівництва, сітки, доставки й індикатор HP.
        var root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Barracks.prefab");
        try
        {
            root.name = id;
            Object.DestroyImmediate(root.GetComponent<FactoryProductionStatusPresenter>());
            Object.DestroyImmediate(root.GetComponent<BuildingProduction>());
            foreach (var child in new[] { "FactoryProductionStatusBar", "SpawnPoint", "UnitExitPoint" })
                Object.DestroyImmediate(root.transform.Find(child).gameObject);
            var center = root.AddComponent<SupportCenter>();
            center.Medical = medical;
            center.Rules = rules;
            var hp = new SerializedObject(root.GetComponent<BuildingHealth>());
            hp.FindProperty("_maxHealth").floatValue = data.MaxHealth;
            hp.ApplyModifiedPropertiesWithoutUndo();
            Reference(root.GetComponent<BuildingGridOccupancy>(), "_buildingData", data);
            SupportFacilities.FitModel(root, id, medical);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        Reference(data, "_prefab", AssetDatabase.LoadAssetAtPath<GameObject>(path));
        AssetDatabase.SaveAssetIfDirty(data);
        Register("_buildings", id, data);
    }

    private static void Reference(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
