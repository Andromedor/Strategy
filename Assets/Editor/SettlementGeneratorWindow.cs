using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Strategy.Editor
{
    public sealed class SettlementGeneratorWindow : EditorWindow
    {
        [SerializeField] private SettlementPreset _preset=SettlementPreset.City;
        [SerializeField] private Vector3 _center;
        [SerializeField] private float _radius=42;
        [SerializeField] private int _seed=127;
        [SerializeField] private bool _clutter=true;
        private bool _picking;

        [MenuItem("Tools/RTS Settlement Generator")]
        private static void ShowWindow() => GetWindow<SettlementGeneratorWindow>("RTS Settlements");

        private void OnEnable() => SceneView.duringSceneGui += SceneGUI;
        private void OnDisable()
        {
            SceneView.duringSceneGui -= SceneGUI;
            _picking=false;
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Генератор поселень RTS",EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("City: сітка 90°, широкі вулиці. Village: будинки вздовж дороги (±15°). Industrial: великі ангари й укріплення. Розміщення не змінює рельєф чи готові дороги.", MessageType.Info);
            EditorGUI.BeginChangeCheck();
            _preset=(SettlementPreset)EditorGUILayout.EnumPopup("Preset",_preset);
            _center=EditorGUILayout.Vector3Field("Center",_center);
            _radius=EditorGUILayout.Slider("Radius",_radius,18,110);
            _seed=EditorGUILayout.IntField("Seed",_seed);
            _clutter=EditorGUILayout.Toggle("Clutter / Укриття",_clutter);
            if(EditorGUI.EndChangeCheck())SceneView.RepaintAll();
            if(GUILayout.Button(_picking?"Cancel Scene Pick":"Pick Center in Scene"))
            {
                _picking=!_picking; SceneView.RepaintAll();
                if(_picking)SceneView.lastActiveSceneView?.Focus();
            }
            using(new EditorGUI.DisabledScope(Application.isPlaying))
            {
                if(GUILayout.Button("Generate Test Prefabs")) BattlefieldSettlements.GenerateTestPrefabs();
                if(GUILayout.Button("Generate Settlement"))
                    BattlefieldSettlements.Generate(_preset,_center,_radius,_seed,_clutter);
                var selected=Selection.activeGameObject;
                using(new EditorGUI.DisabledScope(!selected||!selected.name.StartsWith("Settlement_Zone_",System.StringComparison.Ordinal)||selected.transform.parent))
                    if(GUILayout.Button("Remove Selected Settlement (Undo)"))
                    {
                        var scene=selected.scene;
                        Undo.DestroyObjectImmediate(selected);
                        EditorSceneManager.MarkSceneDirty(scene);
                    }
            }
            EditorGUILayout.HelpBox("Генерація використовує встановлені префаби, Ground raycasts, обмеження ігрової карти і колізій. Стіни та паркани вирізають NavMesh лише локально. Ctrl+Z скасовує групу. Збережіть сцену після перевірки.",MessageType.None);
        }

        private void SceneGUI(SceneView view)
        {
            Handles.color=new Color(1,.76f,.24f,.9f);
            Handles.DrawWireDisc(_center,Vector3.up,_radius,2);
            Handles.Label(_center+Vector3.up,$"{_preset} · {_radius:F0} m");
            if(!_picking)return;
            var evt=Event.current;
            if(evt.type==EventType.Layout)HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            if(evt.type==EventType.KeyDown&&evt.keyCode==KeyCode.Escape){_picking=false;evt.Use();Repaint();return;}
            if(evt.type!=EventType.MouseDown||evt.button!=0||evt.alt)return;
            if(BattlefieldSettlements.TryGround(HandleUtility.GUIPointToWorldRay(evt.mousePosition),1000,out var hit))
            {
                _center=hit.point;_picking=false;
                evt.Use();Repaint();view.Repaint();
            }
        }
    }
}
