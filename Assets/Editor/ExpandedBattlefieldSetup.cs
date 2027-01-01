using UnityEditor;
using UnityEngine;

namespace Strategy.Editor
{
    internal static class ExpandedBattlefieldSetup
    {
        [MenuItem("Strategy/Build/Apply expanded maps, HUD and audio")]
        public static void Build()
        {
            global::BattlefieldMapsBuilder.ExpandCombatMaps();
            ApplyHudAudio();
        }

        [MenuItem("Strategy/Build/Apply HUD and audio only")]
        public static void ApplyHudAudio()
        {
            global::RtsHudCategorySetup.ApplyProject();
            BattleAudioSetup.Build();
            AssetDatabase.SaveAssets();
            Debug.Log("STRATEGY_EXPANSION_SETUP_OK");
        }
    }
}
