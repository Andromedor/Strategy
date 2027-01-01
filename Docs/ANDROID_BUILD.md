# Android prototype

Unity 6000.7.1f1 with Android Build Support, SDK, NDK and OpenJDK.
Build via **Strategy > Build > Android APK** or Unity batch mode:

```powershell
Unity.exe -batchmode -nographics -quit -projectPath C:\ProjectUnity\Strategy -buildTarget Android -executeMethod Strategy.Editor.AndroidBuild.Build -logFile C:\ProjectUnity\Strategy\Logs\AndroidBuild.log
```

APK: Logs/Android/Strategy_0.1.3.apk (versioned output). ARM64, Android 8.0+ (API 26), landscape, debug signing for direct local installation. Uses the existing Mobile URP quality profile and 30 FPS target; the actual frame rate and battery runtime depend on the device.

## Touch controls

- Tap a friendly unit or building to select it. With units selected, tap ground to move, a visible enemy to attack, a neutral building to garrison infantry, or an available outpost to capture it. Orders keep the selection. Hold and release still issues an explicit order.
- Drag one finger to pan. Pinch to zoom around the midpoint of the fingers. A gesture crossing the HUD is cancelled to avoid accidental orders.
- Tap **Box select** to switch from panning to rectangle selection. Tap it again to return to panning.
- Tap or drag the minimap to move the camera while keeping its zoom.
- Select a building from the normal HUD, position the preview and release a short tap to place. Rotate/Cancel appear during placement.
- **Deselect** clears the selection. **Menu** opens the pause menu.

The touch toolbar is authored in `Assets/Prefabs/UI/Resources/MobileBattleControls.prefab`. Recreate it with **Strategy > Setup > Mobile Battle Controls** (`Strategy.Editor.MobileBattleControlsSetup.Build`).

Offline skirmish does not require a connection; online lobbies still use Unity Relay. Physical Android device testing is required for UI layout, performance and touch usability. Existing desktop input is unchanged by the platform-specific gesture path.
