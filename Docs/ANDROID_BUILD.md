# Android prototype

Unity 6000.7.1f1 with Android Build Support, SDK, NDK and OpenJDK.
Build via **Strategy > Build > Android APK** or Unity batch mode:

```powershell
Unity.exe -batchmode -nographics -quit -projectPath C:\ProjectUnity\Strategy -buildTarget Android -executeMethod Strategy.Editor.AndroidBuild.Build -logFile C:\ProjectUnity\Strategy\Logs\AndroidBuild.log
```

APK: Logs/Android/Strategy_0.1.1.apk (versioned output). ARM64, Android 8.0+ (API 26), landscape, debug signing for direct local installation. Uses the existing Mobile URP quality profile and 30 FPS target; the actual frame rate and battery runtime depend on the device.

## Touch controls

- Tap a friendly unit/building to select it.
- Press and hold for at least 0.45 seconds on a target or point, then release to issue a contextual order (movement, capture or attack).
- Drag one finger to select units within a rectangle.
- Move two fingers together to pan; pinch to zoom. A gesture crossing the HUD is cancelled to avoid accidental orders.
- Tap or drag the minimap to move the camera while keeping its zoom.
- Select a building from the normal HUD, position the preview and release a short tap to place. Rotate/Cancel appear during placement.
- Clear resets the unit selection; Menu opens the existing pause menu.

Offline skirmish does not require a connection; online lobbies still use Unity Relay. Physical Android device testing is required for UI layout, performance and touch usability. Existing desktop input is unchanged by the platform-specific gesture path.