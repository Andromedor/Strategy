# Strategy audio

26 CC0 sound effects and ambience clips from Freesound, individual source/license/download links in AUDIO_SOURCES.json. Assets are resampled 32 kHz PCM; loop endpoints are crossfaded, one-shots are trimmed and faded. No licensed music is included. Raw downloads remain in the ignored Logs/AudioSources directory.

- BattleAudio owns a capped 16/24-voice spatial combat pool (mobile/desktop) and separate UI and weather sources.
- Rifle, machine gun, launcher, cannon, artillery, impact, explosion, ricochet, melee, reload, infantry death and footsteps have distinct cue groups; building selection, construction start and completion have separate mechanical cues.
- The nearest 3/5 vehicles get smoothly mixed idle/moving engine layers. Engine and infantry movement audio is sampled at 4 Hz, including interpolated client replicas.
- Weather follows Rain.Strength; wind and birds fade with weather and combat; low, randomized distant combat ambience is decorative and reveals no enemy positions. Combat events follow actual shot/impact/death and construction events. Fog-of-war gates local playback and host-to-guest audio. Guests receive bounded, unreliable, server-only audio packets (visual/sound delivery is independent of gameplay commands).
- Main-menu Settings and the pause window show Master, Combat, Vehicles, Atmosphere and Interface sliders. Settings persist via PlayerPrefs. No desktop-only inputs are required.
- Re-import/reserialize the audio UI prefab using Strategy > Audio > Setup. The prefab is in Assets/Resources/Audio.

Runtime validation: BattlefieldAudioBankPlaybackAndVolumeControls passed 1/1 with D3D11 (Logs/BattleAudioTestGraphics.xml). The headless -nographics run crashed in Unity rendering before producing results. The focused Play Mode test covers cue bank, spatial playback, rate limit, engine and rain sources, pause/resume, volume sliders and layout. Physical Android playback and real two-peer online audio still require device verification.
Audio reference: Relic's Company of Heroes 3 developer audio philosophy prioritizes player awareness and foreground action: https://help.relic.com/hc/en-us/articles/39307744455571-Company-of-Heroes-3-Patch-Notes-Archive . Distant background uses CC0 clips and is reduced during nearby combat, never tied to hidden gameplay positions.

1 January: the expanded BattlefieldAudioBankPlaybackAndVolumeControls test passed in the combined 4/4 Play Mode run (Logs/ExpandedBattlefieldTests.xml), including construction, selection, nature and distant clip wiring. Runtime test checks signals and layout; listening on physical Android and two-PC audio remain unverified.
