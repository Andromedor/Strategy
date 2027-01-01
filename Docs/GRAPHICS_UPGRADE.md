# Графічний пакет RTS

Unity 6000.7.1f1 / Universal RP 17.7.0. Наявні карти використовують процедурний MeshFilter / MeshCollider, а не стандартний Terrain: нові матеріали не замінюють їхню геометрію або NavMesh. Реальні воронки, укриття та збереження залишаються авторитетною ігровою механікою; візуальні декалі є доповненням.

## Редакторські інструменти

- **Tools / RTS Apply Graphics Upgrade** — послідовно створює комплект поселень, матеріали декалей, застосовує графіку до існуючих карт, налаштовує руйнування, оптимізує профілі та виконує інтеграційні перевірки. Для розробки окремі інструменти можна виконувати самостійно. Batch: `Strategy.Editor.GraphicsUpgradeSetup.ApplyAll`.
- **Tools / SetupGraphics** — ACES, Bloom threshold 1.1 / intensity 0.3, помірна віньєтка, SSAO на ПК, тіні від рухомої хмарної cookie; тактичні позначки. Мобільний профіль зберігає спрощені тіні і не використовує SSAO.
- **Tools / ApplyAntiTilingTerrain**, **PaintMilitaryTerrain**, **ScatterMilitaryDetails**, **ApplyMilitaryTerrainToAllMaps** — stochastic sampling та macro variation по світових координатах, ґрунт/трава/кам'яні схили з урахуванням висоти, нерівностей і дороги. Наявну `_BaseMap` з динамічними відбитками воронок збережено. Дрібний декор не має ігрових колайдерів.
- **Tools / CreateMilitaryWater** — URP вода з глибинним поглинанням, береговою піною, двома рухомими нормалями та відблисками сонця. Використовує Depth Texture, залишає мости та заборонені ділянки NavMesh незмінними.
- **Tools / GenerateCraterDecal** — процедурні albedo/normal текстури та матеріали для воронок, гусениць і коліс; додає Decal Renderer Feature до PC/Mobile renderer. Пули обмежені, старі сліди згасають. Для мобільного GLES доступний спрощений шлях із приляганням меша до рельєфу. Реальні воронки не замінюються декалями.
- **Tools / OptimizeMaterialsForRTS** — сумісний GPU Instancing, SRP Batcher, різні бюджети тіней для ПК/Android, локальні ефекти до 50 частинок, перевірка залежностей Opaque/Depth Texture. Спільні бойові пули не обмежуються до 50 частинок. Спалахи від зброї й вибухів використовують спільний ліміт до 6 на ПК і до 4 на смартфоні.
- **Tools / RTS Settlement Art**, **RTS Settlement Generator**, **RTS Road Network Generator** — генерація префабів, поселень і нових зв'язків між поселеннями. Див. `Docs/SETTLEMENT_GENERATOR.md`. Редакторський генератор не перебудовує існуючі бойові карти без прямого виклику користувачем; перевірка виконується на тимчасовій сцені. Для нинішніх mesh-карт опціональне `TerrainData.SetAlphamaps` недоступне, дорожня стрічка є основним візуальним методом.

## Перевірка

Зберігати журнали в Logs (не комітити їх). `Strategy.Editor.BattlefieldSettlements.ValidateEditorGeneration` перевіряє всі 3 пресети та Undo. `Strategy.Editor.RoadNetworkGeneratorWindow.ValidateRoadNetwork` перевіряє граф, маршрут, перешкоди, геометрію/UV стрічки та реальний тимчасовий NavMesh. `Strategy.Editor.SettlementArtGallery.Render` і `BattlefieldMapsBuilder.LandscapeGallery` створюють PNG для візуальної перевірки.

Для порівняння FPS використовувати один matched сценарій: `STRATEGY_FX_BENCH_COUNTS=100`, Play Mode test `Strategy.Tests.CombatFxBenchmark.MixedFirefight`, той самий графічний пристрій, 1920x1080, профіль та навантаження. Це короткий синтетичний бій, не вимірювання FPS усієї карти або фізичного Android-пристрою. Звітувати FPS/frame time, p95, draw calls, кількість пострілів і обмеження. Не змінювати дизайн/ігрові дані для проходження benchmark.
## Balanced desktop shadow default

- Tools / OptimizeMaterialsForRTS applies 2048 main shadow resolution, 55 m distance, 4 cascades, and High soft shadows on PC.
- Tools / RTS Desktop Shadows / Ultra opts into 4096 / 75 m. The Balanced menu restores the default. Both are idempotent and leave mobile settings unchanged (1024 / 45 m / 1 cascade). Running the full optimizer resets PC shadows to Balanced.
- Desktop DBuffer decals request a DepthNormals prepass and intermediate rendering even when no projectors are visible. If profiling shows this is costly, compare Screen Space decals with the existing DBuffer profile: Screen Space reconstructs normals from depth and may not preserve the same crater-normal/lit blend. Keep the baseline DBuffer quality unless the measured tradeoff warrants switching.

### Результат контрольних вимірювань 1 січня

| Профіль, 100 юнітів, 1920×1080, RTX 5070 Ti / Ryzen 7 5800X3D | FX FPS | Frame time | p95 | Draw calls | Shots |
|---|---:|---:|---:|---:|---:|
| До графічних оновлень | 125.13 | 7.991 мс | 9.900 мс | 2990 | 892 |
| Новий Ultra, DBuffer, 4096/75 м | 80.62 | 12.403 мс | 14.959 мс | 2857 | 892 |
| Balanced, DBuffer, 2048/55 м | 75.57 | 13.233 мс | 15.641 мс | 2857 | 892 |
| Balanced, ScreenSpace, 2048/55 м | 61.70 | 16.208 мс | 19.712 мс | 2857 | 892 |

Ці окремі запуски показують зменшення draw calls, але **не** підтверджують приріст FPS. Результати варіюються; `FrameTimingManager` не повернув GPU frame time, тож точну причину падіння за цим тестом визначити неможливо. За замовчуванням залишені Balanced-тіні та DBuffer на ПК, ScreenSpace на Android. Меню `Tools/RTS Desktop Shadows` дозволяє окремо увімкнути 4096/75 м; меню `Tools/Strategy/Decals` — окремо перемкнути техніку PC decals. Зміна режиму тіней/декалей не змінює фізичних воронок і укриттів. Фінальний аудит QoS і профілювання потребують окремого підтвердження; фізичний Android-пристрій не перевірено.
### Final desktop validation (2027-01-01)

After the independent Codex Ultra audit and fixes, the final representative 100-unit 1920x1080 firefight passed (`Logs/GraphicsBenchmarkFinal.xml`, 1/1). This time the Editor was explicitly switched to **Win64** (`-buildTarget Win64 -force-d3d11`). FX on: **133.58 FPS**, mean 7.486 ms, p95 8.701 ms, 5385 draw calls, 892 shots and 942 hits. FX off: 127.30 FPS, 7.855 ms, p95 9.268 ms. GPU timing was unavailable; previous runs did not explicitly pin the build target and have different draw counts, so do not attribute the difference exclusively to optimization. The final desktop scenario exceeds the user's 60 FPS target without removing visual features. Actual large-map and device performance remains unverified. Balanced DBuffer and high-quality graphics are retained.

Editor settlement/road validation passed, all 7 final targeted Play Mode regressions passed (including two rechecked after fixing batchmode synthetic input routing). Android 0.1.3 (versionCode 4) built successfully, verified ARM64/debug APK signature v2 matching 0.1.2, with the same application ID. Tablet touch behavior still requires physical confirmation.
