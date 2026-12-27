using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Data;
using Strategy.Maps;
using Strategy.Menu;
using Strategy.Units;
using TMPro;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class BattlefieldMapsBuilder
{
    private const string Template = "Assets/Scenes/mainScene.unity";
    private const string Menu = "Assets/Scenes/MainMenu.unity";
    private const string MapDir = "Assets/ScriptableObjects/Maps/";
    private const string Kit = "Assets/Prefabs/Battlefield/";
    private const string Art = "Assets/Art/Battlefield/";
    private static readonly TeamType[] Teams = { TeamType.Player, TeamType.Enemy, TeamType.Team3, TeamType.Team4,
        TeamType.Team5, TeamType.Team6, TeamType.Team7, TeamType.Team8 };
    private sealed class Spec
    {
        public readonly string Id, Title, Scene;
        public readonly int Players, Resources;
        public readonly float Width, Depth;
        public readonly Color Ground;
        public readonly bool Test;
        public Spec(string id,string title,string scene,int players,float width,float depth,Color ground,int resources,bool test=false)
        { Id=id;Title=title;Scene=scene;Players=players;Width=width;Depth=depth;Ground=ground;Resources=resources;Test=test; }
        public string Path => "Assets/Scenes/" + Scene + ".unity";
        public SkirmishTeamMode Mode => (SkirmishTeamMode)Players;
    }
    private static readonly Spec[] Specs =
    {
        new("frontier_junction", "2v2 | Frontier Junction", "Battlefield_FrontierJunction", 4, 180, 132, new(.33f,.38f,.31f), 500),
        new("iron_basin", "3v3 | Iron Basin", "Battlefield_IronBasin", 6, 240, 180, new(.43f,.38f,.30f), 500),
        new("meridian_expanse", "4v4 | Meridian Expanse", "Battlefield_MeridianExpanse", 8, 300, 228, new(.29f,.35f,.36f), 500),
        new("mechanics_range", "Test | Mechanics Range", "Battlefield_MechanicsRange", 2, 180, 132, new(.34f,.40f,.34f), 5000, true)
    };

    internal static IEnumerable<MapDefinition> ExistingMaps() => Specs.Select(s => AssetDatabase.LoadAssetAtPath<MapDefinition>(MapDir+s.Scene+".asset")).Where(x=>x != null);
    internal static IEnumerable<string> ExistingScenePaths() => Specs.Select(s=>s.Path).Where(File.Exists);

    [MenuItem("Strategy/Battlefield/Build team maps")]
    public static void BuildAll()
    {
        BattlefieldDecorKitBuilder.BuildAll();
        EnsureFolder("Assets/Art/Battlefield/MapPreviews");
        foreach (var spec in Specs)
        {
            BuildScene(spec, out var starts, out var captures, out var decor);
            RegisterMap(spec, CreatePreview(spec, starts, captures, decor));
            AssetDatabase.SaveAssets();
        }
        RegisterExistingMaps();
        Debug.Log("Battlefield maps: four scenes, map assets, previews and menu configured.");
    }

    public static void RegisterExistingMaps()
    {
        var definitions = ExistingMaps().ToList();
        if (definitions.Count != Specs.Length) throw new InvalidOperationException("Missing map definitions.");
        foreach (string path in new[]{"Assets/Resources/MapCatalog.asset",MapDir+"MapCatalog.asset"})
            AppendCatalog(Require<MapCatalog>(path), definitions);
        foreach (string path in new[]{"Assets/Resources/GameAssetRegistry.asset","Assets/ScriptableObjects/Registries/GameAssetRegistry.asset"})
            AppendRegistry(Require<GameAssetRegistry>(path), definitions);
        var scenes = EditorBuildSettings.scenes.ToList();
        foreach(var spec in Specs)
            if(!scenes.Any(s=>s.path==spec.Path)) scenes.Add(new EditorBuildSettingsScene(spec.Path,true));
        EditorBuildSettings.scenes = scenes.ToArray();
        AssetDatabase.SaveAssets();
        ExtendMenu();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void BuildScene(Spec s, out List<Vector3> starts, out List<Vector3> captures, out List<Vector3> decor)
    {
        if (!File.Exists(s.Path) && !AssetDatabase.CopyAsset(Template,s.Path))
            throw new InvalidOperationException("Could not copy gameplay template: "+s.Path);
        Scene scene=EditorSceneManager.OpenScene(s.Path,OpenSceneMode.Single);
        GameMenuSetupBuilder.CleanupPrototypeScene();
        var old=GameObject.Find("BattlefieldGenerated");
        if(old) Object.DestroyImmediate(old);
        foreach(var point in Object.FindObjectsByType<PlayerStartPoint>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(point) Object.DestroyImmediate(point.gameObject);
        foreach(var outpost in Object.FindObjectsByType<Outpost>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(outpost) Object.DestroyImmediate(outpost.gameObject);

        GameObject root=new("BattlefieldGenerated");
        var plane=GameObject.Find("Plane") ?? throw new InvalidOperationException("Gameplay plane missing.");
        plane.transform.position=Vector3.zero;
        plane.transform.localScale=new Vector3(s.Width/10f,1f,s.Depth/10f);
        var ground=plane.GetComponent<Renderer>();
        string groundPath=Art+s.Scene+"_Ground.mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(groundPath);
        if(!material){ material=new Material(ground.sharedMaterial);AssetDatabase.CreateAsset(material,groundPath); }
        if(material.HasProperty("_BaseColor")) material.SetColor("_BaseColor",s.Ground);
        else if(material.HasProperty("_Color")) material.color=s.Ground;
        ground.sharedMaterial=material;

        starts=new();captures=new();decor=new();
        var pointObjects=new List<PlayerStartPoint>();
        var pointPrefab=Require<GameObject>("Assets/Prefabs/PlayerStartPoint.prefab");
        var capturePrefab=Require<GameObject>("Assets/Prefabs/Outpost.prefab");
        int lanes=s.Players/2;
        float laneSpacing=s.Depth*.73f/Mathf.Max(1,lanes-1);
        for(int lane=0;lane<lanes;lane++)
        {
            float z=lanes==1?0:(lane-(lanes-1)*.5f)*laneSpacing;
            z=Mathf.Round(z/12f)*12f;
            for(int side=0;side<2;side++)
            {
                int i=lane*2+side;
                Vector3 position=new((side==0?-1:1)*(s.Width*.5f-18),.05f,z);
                GameObject go=(GameObject)PrefabUtility.InstantiatePrefab(pointPrefab,root.transform);
                go.name="PlayerStart_"+(i+1);
                go.transform.SetPositionAndRotation(position,Quaternion.LookRotation(new Vector3(side==0?1:-1,0,0)));
                var point=go.GetComponent<PlayerStartPoint>();
                var so=new SerializedObject(point);
                so.FindProperty("_slotIndex").intValue=i;
                so.FindProperty("_editorPreviewTeam").intValue=(int)Teams[i];
                var counts=so.FindProperty("_enabledForPlayerCounts");counts.arraySize=1;counts.GetArrayElementAtIndex(0).intValue=s.Players;
                so.ApplyModifiedPropertiesWithoutUndo();
                starts.Add(position);pointObjects.Add(point);
                if(!s.Test) AddCapture(new Vector3((side==0?-1:1)*s.Width*.25f,.05f,z),root.transform,capturePrefab,captures);
            }
            AddCapture(new Vector3(0,.05f,z),root.transform,capturePrefab,captures);
            // Вільні під'їзди між стартовими зонами; деталі розміщені окремо від доріг.
            for(float x=-Mathf.Floor(s.Width*.5f/12f)*12f+12f;x<=s.Width*.5f-12;x+=12f)
                Place(x==0?"RoadCrossing":"RoadStraight",new Vector3(x,.015f,z),Quaternion.Euler(0,90,0),root.transform,null);
            if(!s.Test)
            {
                float dz=(lane<lanes-1?1:-1)*Mathf.Min(18,laneSpacing*.27f);
                foreach(int side in new[]{-1,1})
                {
                    Place(s.Players==6?"Warehouse":"RuinHouse",new Vector3(side*s.Width*.13f,0,z+dz),Quaternion.Euler(0,side==1?180:0,0),root.transform,decor);
                    Place(s.Players==8?"Warehouse":"CoverBarrier",new Vector3(side*s.Width*.30f,0,z-dz),Quaternion.identity,root.transform,decor);
                    Place(lane%2==0?"RockCluster":"TreeCluster",new Vector3(side*s.Width*.21f,0,z-dz*.8f),Quaternion.identity,root.transform,decor);
                    Place("CrateStack",new Vector3(side*s.Width*.10f,0,z-dz*.55f),Quaternion.identity,root.transform,decor);
                }
            }
        }

        for(float z=-Mathf.Floor(s.Depth*.5f/12f)*12f+12f;z<=s.Depth*.5f-12;z+=12f)
            if(!captures.Any(p=>Mathf.Abs(p.z-z)<1f && Mathf.Abs(p.x)<1f))
                Place("RoadStraight",new Vector3(0,.015f,z),Quaternion.identity,root.transform,null);

        if(s.Test)
        {
            AddCapture(new Vector3(0,.05f,36),root.transform,capturePrefab,captures);
            AddCapture(new Vector3(0,.05f,-36),root.transform,capturePrefab,captures);
            Place("RuinHouse",new Vector3(0,0,19),Quaternion.identity,root.transform,decor);
            Place("Warehouse",new Vector3(0,0,-19),Quaternion.identity,root.transform,decor);
            Place("CoverBarrier",new Vector3(18,0,22),Quaternion.identity,root.transform,decor);
            Place("RockCluster",new Vector3(22,0,-25),Quaternion.identity,root.transform,decor);
            Place("WatchTower",new Vector3(24,0,40),Quaternion.identity,root.transform,decor);
        }
        else if(lanes%2==0)
            AddCapture(new Vector3(0,.05f,0),root.transform,capturePrefab,captures);

        var spawner=Object.FindAnyObjectByType<MatchStartSpawner>() ?? throw new InvalidOperationException("Missing spawn system.");
        var sp=new SerializedObject(spawner);
        SetObjects(sp.FindProperty("_startPoints"),pointObjects.Cast<Object>().ToArray());
        sp.FindProperty("_spawnOnStart").boolValue=true;
        sp.ApplyModifiedPropertiesWithoutUndo();
        ConfigureDefaultTeams(s);
        if(s.Test) ConfigureRange(spawner.gameObject);
        GameplayPresentationSetupBuilder.RefreshOpenSceneMapView();
        BakeNavMesh(s);
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Save failed: "+s.Path);
        Debug.Log($"{s.Title}: {starts.Count} spawns, {captures.Count} capture points, {decor.Count} obstacle groups.");
    }

    private static void ConfigureDefaultTeams(Spec s)
    {
        var settings=Object.FindAnyObjectByType<MatchTeamSettings>();
        var so=new SerializedObject(settings);
        var slots=so.FindProperty("_teams");slots.arraySize=s.Players;
        for(int i=0;i<s.Players;i++)
        {
            var slot=slots.GetArrayElementAtIndex(i);
            slot.FindPropertyRelative("_team").intValue=(int)Teams[i];
            slot.FindPropertyRelative("_allianceId").intValue=i%2+1;
            slot.FindPropertyRelative("_controller").intValue=(int)(i==0?TeamControllerKind.LocalHuman:TeamControllerKind.AI);
            slot.FindPropertyRelative("_playerId").intValue=i;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureRange(GameObject root)
    {
        var range=root.GetComponent<BattlefieldTestRange>()??root.AddComponent<BattlefieldTestRange>();
        var so=new SerializedObject(range);
        so.FindProperty("_grid").objectReferenceValue=Require<BuildingPlacementGridConfig>("Assets/Balance/BuildingPlacementGridConfig.asset");
        SetObjects(so.FindProperty("_facilities"),new[]{"Barracks","HeavyFactory","ResearchCenter","MedicalCenter"}.Select(n=>(Object)Require<BuildingData>("Assets/Balance/"+n+".asset")).ToArray());
        SetObjects(so.FindProperty("_squads"),new[]{"Assault","AntiTank","Generalist","Sharpshooters"}.Select(n=>(Object)Require<SquadData>("Assets/Balance/"+n+".asset")).ToArray());
        SetObjects(so.FindProperty("_vehicles"),new[]{"LightTank","MeadleTank","SelfPropelledArtillery"}.Select(n=>(Object)Require<UnitData>("Assets/Balance/"+n+".asset")).ToArray());
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void AddCapture(Vector3 at,Transform root,GameObject prefab,List<Vector3> list)
    {
        if(list.Any(p=>(p-at).sqrMagnitude<25)) return;
        var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,root);
        go.name="Relay_"+(list.Count+1);go.transform.position=at;list.Add(at);
    }

    private static void Place(string name,Vector3 at,Quaternion rotation,Transform root,List<Vector3> decor)
    {
        var go=(GameObject)PrefabUtility.InstantiatePrefab(Require<GameObject>(Kit+name+".prefab"),root);
        go.name=name+"_"+root.childCount;
        go.transform.SetPositionAndRotation(at,rotation);
        if(decor==null)return;
        decor.Add(at);
        ConfigureCover(go,name);
        // Карвінг відтворює стіни й дає змогу відкрити прохід після руйнування.
        foreach(var box in go.GetComponentsInChildren<BoxCollider>(false))
        {
            if(box.isTrigger)continue;
            var carve=new GameObject("NavCarve");carve.transform.SetParent(box.transform,false);
            var obstacle=carve.AddComponent<NavMeshObstacle>();
            obstacle.shape=NavMeshObstacleShape.Box;obstacle.center=box.center;obstacle.size=box.size;
            obstacle.carving=true;obstacle.carveOnlyStationary=true;
        }
        var slots=go.transform.Find("InteriorSlots");
        if(slots==null || slots.childCount==0)return;
        var building=go.AddComponent<BattlefieldInterior>();
        float width=name=="Warehouse"?10.2f:7.35f,depth=name=="Warehouse"?7.6f:6.1f;
        var so=new SerializedObject(building);
        so.FindProperty("_roof").objectReferenceValue=go.transform.Find("Roof");
        so.FindProperty("_slots").objectReferenceValue=slots;
        so.FindProperty("_destroyedVisual").objectReferenceValue=go.transform.Find("DestroyedVisual")?.gameObject;
        so.FindProperty("_volumeCenter").vector3Value=new Vector3(0,1.5f,0);
        so.FindProperty("_volumeSize").vector3Value=new Vector3(width,3f,depth);
        so.FindProperty("_maxHealth").floatValue=name=="Warehouse"?550f:350f;
        so.ApplyModifiedPropertiesWithoutUndo();
        var selector=new GameObject("InteriorSelection"){layer=LayerMask.NameToLayer("Building")};
        selector.transform.SetParent(go.transform,false);
        var trigger=selector.AddComponent<BoxCollider>();trigger.isTrigger=true;
        trigger.center=new Vector3(0,1.5f,0);trigger.size=new Vector3(width,3f,depth);
    }

    private static void ConfigureCover(GameObject go,string kind)
    {
        CoverGrade grade = kind is "CoverBarrier" or "RockCluster" or "Warehouse" or "RuinHouse" ? CoverGrade.Heavy : CoverGrade.Light;
        var cover = go.GetComponent<BattlefieldCover>() ?? go.AddComponent<BattlefieldCover>();
        var so=new SerializedObject(cover);so.FindProperty("_grade").intValue=(int)grade;so.ApplyModifiedPropertiesWithoutUndo();
    }

    public static void ApplyCoverToExistingMaps()
    {
        BattlefieldDecorKitBuilder.RebuildWindowBuildings();
        AssetDatabase.SaveAssets();
        foreach (var spec in Specs)
        {
            if (!File.Exists(spec.Path)) continue;
            Scene scene=EditorSceneManager.OpenScene(spec.Path,OpenSceneMode.Single);
            var root=GameObject.Find("BattlefieldGenerated");
            if(!root)continue;
            foreach (Transform child in root.transform)
            {
                string kind=child.name.Split('_')[0];
                if(kind is not ("RuinHouse" or "Warehouse" or "WatchTower" or "CoverBarrier" or "CrateStack" or "RockCluster" or "TreeCluster"))continue;
                ConfigureCover(child.gameObject,kind);
                if(child.GetComponent<BattlefieldInterior>() is { } interior)
                {
                    var so=new SerializedObject(interior);
                    so.FindProperty("_roof").objectReferenceValue=child.Find("Roof");
                    so.FindProperty("_slots").objectReferenceValue=child.Find("InteriorSlots");
                    so.FindProperty("_destroyedVisual").objectReferenceValue=child.Find("DestroyedVisual")?.gameObject;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                foreach(var box in child.GetComponentsInChildren<BoxCollider>(false))
                {
                    if(box.isTrigger)continue;
                    var existing=box.transform.Find("NavCarve");
                    if(existing!=null)continue;
                    var carve=new GameObject("NavCarve");carve.transform.SetParent(box.transform,false);
                    var obstacle=carve.AddComponent<NavMeshObstacle>();
                    obstacle.shape=NavMeshObstacleShape.Box;obstacle.center=box.center;obstacle.size=box.size;
                    obstacle.carving=true;obstacle.carveOnlyStationary=true;
                }
            }
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        }
        AssetDatabase.SaveAssets();Debug.Log("Cover and window positions applied to all four maps.");
    }

    private static void BakeNavMesh(Spec s)
    {
        var surfaces=Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        if(surfaces.Length==0)throw new InvalidOperationException("Missing NavMesh surface.");
        for(int i=0;i<surfaces.Length;i++)
        {
            var surface=surfaces[i];
            surface.layerMask=LayerMask.GetMask("Ground");
            surface.useGeometry=NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();
            var data=surface.navMeshData;
            if(!data)throw new InvalidOperationException("NavMesh generation failed.");
            string path="Assets/Scenes/"+s.Scene+"_NavMesh"+i+".asset";
            var existing=AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
            if(existing!=null){EditorUtility.CopySerialized(data,existing);surface.navMeshData=existing;EditorUtility.SetDirty(existing);}
            else AssetDatabase.CreateAsset(data,path);
            EditorUtility.SetDirty(surface);
        }
    }

    private static MapDefinition RegisterMap(Spec s,Sprite preview)
    {
        string path=MapDir+s.Scene+".asset";
        var map=AssetDatabase.LoadAssetAtPath<MapDefinition>(path);
        if(!map){map=ScriptableObject.CreateInstance<MapDefinition>();AssetDatabase.CreateAsset(map,path);}
        var so=new SerializedObject(map);
        so.FindProperty("_mapId").stringValue=s.Id;so.FindProperty("_displayName").stringValue=s.Title;
        so.FindProperty("_scenePath").stringValue=s.Path;so.FindProperty("_preview").objectReferenceValue=preview;
        so.FindProperty("_maxPlayers").intValue=s.Players;so.FindProperty("_defaultStartingResources").intValue=s.Resources;
        var modes=so.FindProperty("_supportedModes");modes.arraySize=1;modes.GetArrayElementAtIndex(0).intValue=(int)s.Mode;
        so.ApplyModifiedPropertiesWithoutUndo();return map;
    }

    private static Sprite CreatePreview(Spec s,List<Vector3> starts,List<Vector3> captures,List<Vector3> decor)
    {
        const int size=256;
        var tex=new Texture2D(size,size,TextureFormat.RGBA32,false);
        var pixels=Enumerable.Repeat((Color32)s.Ground,size*size).ToArray();tex.SetPixels32(pixels);
        void Square(Vector3 p,int radius,Color color)
        {
            int x=Mathf.RoundToInt((p.x/s.Width+.5f)*(size-1)),y=Mathf.RoundToInt((p.z/s.Depth+.5f)*(size-1));
            for(int j=-radius;j<=radius;j++)for(int i=-radius;i<=radius;i++)
                if(x+i>=0&&x+i<size&&y+j>=0&&y+j<size)tex.SetPixel(x+i,y+j,color);
        }
        Color road=new(.18f,.21f,.23f);
        for(float z=-s.Depth*.5f;z<s.Depth*.5f;z+=s.Depth/28f)Square(new Vector3(0,0,z),4,road);
        for(int i=0;i<starts.Count;i+=2)for(float x=-s.Width*.5f;x<s.Width*.5f;x+=s.Width/48f)
            Square(new Vector3(x,0,starts[i].z),3,road);
        foreach(var p in decor)Square(p,5,new Color(.46f,.48f,.47f));
        foreach(var p in captures)Square(p,4,new Color(1,.78f,.3f));
        for(int i=0;i<starts.Count;i++)Square(starts[i],6,i%2==0?Color.cyan:new Color(1,.34f,.26f));
        tex.Apply();
        string path=Art+"MapPreviews/"+s.Id+".png";File.WriteAllBytes(path,tex.EncodeToPNG());Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.textureType=TextureImporterType.Sprite;
        importer.spriteImportMode=SpriteImportMode.Single;importer.mipmapEnabled=false;importer.SaveAndReimport();
        return Require<Sprite>(path);
    }

    private static void AppendCatalog(MapCatalog catalog,List<MapDefinition> maps)
    {
        var all = catalog.Maps.Concat(maps).Where(m=>m!=null).GroupBy(m=>m.MapId).Select(g=>g.First()).ToArray();
        var so=new SerializedObject(catalog);
        SetObjects(so.FindProperty("_maps"),all.Cast<Object>().ToArray());
        so.ApplyModifiedPropertiesWithoutUndo();EditorUtility.SetDirty(catalog);
    }

    private static void AppendRegistry(GameAssetRegistry registry,List<MapDefinition> maps)
    {
        var so=new SerializedObject(registry);var items=so.FindProperty("_maps");
        var all = new Dictionary<string,MapDefinition>();
        for(int i=0;i<items.arraySize;i++)
        {
            var entry=items.GetArrayElementAtIndex(i);
            var map=entry.FindPropertyRelative("_asset").objectReferenceValue as MapDefinition;
            if(map!=null) all[entry.FindPropertyRelative("_id").stringValue]=map;
        }
        foreach(var map in maps) all[map.MapId]=map;
        items.arraySize=all.Count;int index=0;
        foreach(var entry in all)
        {
            var item=items.GetArrayElementAtIndex(index++);item.FindPropertyRelative("_id").stringValue=entry.Key;
            item.FindPropertyRelative("_asset").objectReferenceValue=entry.Value;
        }
        so.ApplyModifiedPropertiesWithoutUndo();EditorUtility.SetDirty(registry);
    }

    private static void ExtendMenu()
    {
        Scene scene=EditorSceneManager.OpenScene(Menu,OpenSceneMode.Single);
        var menu=Object.FindAnyObjectByType<GameMenuController>(FindObjectsInactive.Include);
        var so=new SerializedObject(menu);
        var labels=so.FindProperty("_slotSpawnLabels");var controllers=so.FindProperty("_slotControllerDropdowns");
        var teams=so.FindProperty("_slotTeamDropdowns");var difficulty=so.FindProperty("_slotDifficultyDropdowns");
        var template=((TMP_Text)labels.GetArrayElementAtIndex(0).objectReferenceValue).transform.parent.gameObject;
        int old=labels.arraySize;
        labels.arraySize=controllers.arraySize=teams.arraySize=difficulty.arraySize=8;
        for(int i=old;i<8;i++)
        {
            var row=Object.Instantiate(template,template.transform.parent);row.name="SlotRow_"+(i+1);
            var spawn=row.transform.Find("Spawn 1").GetComponent<TMP_Text>();
            spawn.name="Spawn "+(i+1);spawn.text=spawn.name;
            var dropdowns=row.GetComponentsInChildren<TMP_Dropdown>(true);
            labels.GetArrayElementAtIndex(i).objectReferenceValue=spawn;
            controllers.GetArrayElementAtIndex(i).objectReferenceValue=dropdowns[0];
            teams.GetArrayElementAtIndex(i).objectReferenceValue=dropdowns[1];
            difficulty.GetArrayElementAtIndex(i).objectReferenceValue=dropdowns[2];
            dropdowns[0].name="SlotController_"+(i+1);dropdowns[1].name="SlotTeam_"+(i+1);dropdowns[2].name="SlotDifficulty_"+(i+1);
        }
        for(int i=0;i<8;i++) PositionRow((RectTransform)((TMP_Text)labels.GetArrayElementAtIndex(i).objectReferenceValue).transform.parent,i,8);

        var buttons=so.FindProperty("_mapButtons");var mapLabels=so.FindProperty("_mapButtonLabels");
        var buttonTemplate=(Button)buttons.GetArrayElementAtIndex(0).objectReferenceValue;old=buttons.arraySize;
        buttons.arraySize=mapLabels.arraySize=8;
        for(int i=old;i<8;i++)
        {
            var button=Object.Instantiate(buttonTemplate,buttonTemplate.transform.parent);button.name="MapButton_"+(i+1);
            buttons.GetArrayElementAtIndex(i).objectReferenceValue=button;
            mapLabels.GetArrayElementAtIndex(i).objectReferenceValue=button.transform.Find("Label").GetComponent<TMP_Text>();
        }
        for(int i=0;i<8;i++) PositionMapButton((RectTransform)((Button)buttons.GetArrayElementAtIndex(i).objectReferenceValue).transform,i);
        var brief=GameObject.Find("CurrentContent")?.GetComponent<TMP_Text>();
        if(brief)brief.text="Карти: 1v1, 2v2, 3v3, 4v4 та полігон\nAI: Easy / Medium / Hard";
        so.ApplyModifiedPropertiesWithoutUndo();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
    }

    internal static void PositionRow(RectTransform rect,int i,int count)
    {
        float top=.72f-i*(count>4?.085f:.14f),height=count>4?.073f:.105f;
        rect.anchorMin=new Vector2(.035f,top-height);rect.anchorMax=new Vector2(.965f,top);rect.offsetMin=rect.offsetMax=Vector2.zero;
    }
    internal static void PositionMapButton(RectTransform rect,int i)
    {
        float top=.62f-(i%4)*.13f,left=.035f+(i/4)*.475f;
        rect.anchorMin=new Vector2(left,top-.105f);rect.anchorMax=new Vector2(left+.455f,top);rect.offsetMin=rect.offsetMax=Vector2.zero;
    }

    private static void SetObjects(SerializedProperty list,Object[] values)
    {list.arraySize=values.Length;for(int i=0;i<values.Length;i++)list.GetArrayElementAtIndex(i).objectReferenceValue=values[i];}
    private static T Require<T>(string path) where T:Object => AssetDatabase.LoadAssetAtPath<T>(path)??throw new InvalidOperationException("Missing asset: "+path);
    private static void EnsureFolder(string path)
    {
        string[] parts=path.Split('/');string parent=parts[0];
        for(int i=1;i<parts.Length;i++){string full=parent+"/"+parts[i];if(!AssetDatabase.IsValidFolder(full))AssetDatabase.CreateFolder(parent,parts[i]);parent=full;}
    }
}
