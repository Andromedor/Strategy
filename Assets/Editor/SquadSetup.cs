using System;
using System.Collections.Generic;
using Strategy.Data;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class SquadSetup
{
    private const string Balance = "Assets/Balance/";
    private const string Registry = "Assets/ScriptableObjects/Registries/GameAssetRegistry.asset";

    private static T Asset<T>(string name) where T : ScriptableObject
    {
        string path = Balance + name + ".asset";
        var data = AssetDatabase.LoadAssetAtPath<T>(path);
        if (data) return data;
        data = ScriptableObject.CreateInstance<T>();
        AssetDatabase.CreateAsset(data, path);
        return data;
    }

    private static void Register(string field, string id, Object data)
    {
        RegisterAt(Registry, field, id, data);
        RegisterAt("Assets/Resources/GameAssetRegistry.asset", field, id, data);
    }

    private static void RegisterAt(string path, string field, string id, Object data)
    {
        var registry = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameAssetRegistry>(path));
        var entries = registry.FindProperty(field);
        for (int i = 0; i < entries.arraySize; i++)
            if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("_id").stringValue == id) return;
        int next = entries.arraySize++;
        var entry = entries.GetArrayElementAtIndex(next);
        entry.FindPropertyRelative("_id").stringValue = id;
        entry.FindPropertyRelative("_asset").objectReferenceValue = data;
        registry.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssetIfDirty(registry.targetObject);
    }

    public static void Flag()
    {
        foreach (string id in new[] { "Assault", "AntiTank", "Generalist", "Sharpshooters" })
            Register("_productionItems", id, Asset<ProductionItemData>(id + "Production"));
        const string path = "Assets/Prefabs/Outpost.prefab";
        using var scope = new PrefabUtility.EditPrefabContentsScope(path);
        var root = scope.prefabContentsRoot;
        if (root.transform.Find("Flagpole")) return;
        var mast = Part(root.transform, "Flagpole", PrimitiveType.Cylinder, new(6, 2.7f, -12), new(.12f, 2.7f, .12f));
        var flag = Part(root.transform, "Banner", PrimitiveType.Cube, new(7, 1.4f, -12), new(2, 1.05f, .08f));
        var surface = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        AssetDatabase.CreateAsset(surface, Balance + "Banner.mat");
        mast.sharedMaterial = flag.sharedMaterial = surface;
        var visuals = new SerializedObject(root.GetComponent<Strategy.Buildings.OutpostCaptureVisuals>());
        visuals.FindProperty("_flag").objectReferenceValue = flag;
        visuals.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Renderer Part(Transform parent, string name, PrimitiveType type, Vector3 center, Vector3 size)
    {
        var part = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(part.GetComponent<Collider>());
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = center;
        part.transform.localScale = size;
        return part.GetComponent<Renderer>();
    }

    public static void Squads()
    {
        var config = new SerializedObject(Asset<ProductionConfig>("Barracks Production Config"));
        var items = config.FindProperty("_items");
        items.ClearArray();
        var roles = new Dictionary<char, InfantryRole>();
        void Role(char code, string name, int row, float infantry, float armour,
            float rifle, float sniper, float launcher, float melee)
        {
            var role = Asset<InfantryRole>(name + "Role");
            role.Recruit = Asset<ProductionItemData>(name + "Production");
            role.Row = row;
            role.InfantryPriority = infantry;
            role.ArmourPriority = armour;
            role.Rifle = rifle;
            role.Marksman = sniper;
            role.Launcher = launcher;
            role.Melee = melee;
            roles[code] = role;
            EditorUtility.SetDirty(role);
            AssetDatabase.SaveAssetIfDirty(role);
        }
        Role('I', "Iris", 0, 1.6f, .6f, 1, .78f, .6f, .65f);
        Role('O', "Orion", 0, 1.25f, .8f, 1, .7f, .75f, .8f);
        Role('V', "Vega", 1, 2, .45f, .78f, .55f, .52f, 1);
        Role('A', "Atlas", 1, 1.5f, .65f, .7f, .5f, .82f, 1);
        Role('L', "Lyra", -1, 2, .4f, .86f, 1, .5f, .5f);
        Role('B', "Bastion", -1, .4f, 3, .76f, .5f, 1, .68f);

        void Add(string id, string title, string slots, int cost, int time, float infantry, float armour)
        {
            var data = Asset<SquadData>(id);
            data.Title = title;
            data.Id = id;
            data.Slots = Array.ConvertAll(slots.ToCharArray(), c => roles[c]);
            data.AgainstInfantry = infantry;
            data.AgainstArmour = armour;
            if (!data.Valid || slots.Length != 10) throw new InvalidOperationException(id);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);
            var item = Asset<ProductionItemData>(id + "Production");
            item.Configure(title, null, cost, time, data.Slots[0].Model.SelectionIcon);
            var so = new SerializedObject(item);
            so.FindProperty("_squad").objectReferenceValue = data;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(item);
            AssetDatabase.SaveAssetIfDirty(item);
            int i = items.arraySize++;
            items.GetArrayElementAtIndex(i).objectReferenceValue = item;
            Register("_productionItems", id, item);
        }
        Add("Assault", "Протипіхотний", "IIOVAIVIOA", 145, 12, 1.12f, .36f);
        Add("AntiTank", "Протитанковий", "BBOOIBOBOI", 175, 15, .82f, 1.18f);
        Add("Generalist", "Універсальний", "OOIVBIAOIL", 150, 13, 1, .8f);
        Add("Sharpshooters", "Снайперський", "LLIIOIOLIO", 160, 14, 1, .48f);
        config.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssetIfDirty(config.targetObject);
    }
}
