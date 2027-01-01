using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Шейдер враховує висоту та ухил сітки навіть після утворення воронок.
/// Запечений малюнок узбіч залишається в базовій текстурі карти.
/// </summary>
public static class TerrainPainterEditor
{
    [MenuItem("Tools/PaintMilitaryTerrain")]
    public static void PaintActiveScene()
    {
        if(AntiTilingTerrainSetup.Apply(SceneManager.GetActiveScene())==0)return;
        AssetDatabase.SaveAssets();
        Debug.Log("[Terrain] Painted burnt grass, wet lowlands, loam and rock above 30 degrees; shader evaluates live slope.");
    }
}
