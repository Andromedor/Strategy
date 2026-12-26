# Загони піхоти — інтеграція та перевірка

Правила гри, склад і ціни наведені в [документації Strategy](PROJECT_DOCUMENTATION.md#загони-фракції-андроїди-людства). Ціни підібрано з урахуванням вартості окремих ролей і стартового бюджету. Наприклад, базовий універсальний склад коштує 150, а сумарна вартість його бійців — 150. Базова ціна середнього танка — 120. Баланс потребує серії контрольних матчів.

## Що редагувати в Unity

| Файли | Призначення |
|---|---|
| `Assets/Balance/Barracks Production Config.asset`, `Assault`, `AntiTank`, `Generalist`, `Sharpshooters` та їхні `*Production.asset` | Чотири заявки, ціна, тривалість, впорядковані слоти, чисельність, дистанції, модифікатори шкоди. Поле Id відповідає ID заявки в обох реєстрах |
| `Assets/Balance/{Iris,Orion,Lyra,Bastion,Vega,Atlas}Role.asset` | Профіль найму, ряд, пріоритети й навички зброї. Нульова навичка забороняє відповідну заміну |
| `Assets/Balance/InfantryResearch.asset` | Шість гілок, множники шкоди, арсенал, ціна переозброєння, швидкість лікування |
| `Assets/Balance/{ResearchCenter,MedicalCenter}.asset`, однойменні префаби в `Assets/Prefabs` та іконки в `Assets/Picture` | Ціна, тривалість, HP, footprint, візуали та тип центру. У разі зміни HP синхронізуйте `BuildingHealth` префаба |
| `Assets/Prefabs/Outpost.prefab`, `Assets/Balance/{Banner,FacilityCeramic,FacilityGraphite,LabBlue,FieldGreen}.mat` | Положення прапороносця, радіус оборони, щогла й матеріали |
| `Assets/Prefabs/UI/SquadOrders.prefab` | Позиція панелі, підписи та дев'ять повторно використовуваних кнопок |
| `Assets/Resources/GameAssetRegistry.asset`, `Assets/ScriptableObjects/Registries/GameAssetRegistry.asset` | ID заявок та будівель, посилання на HUD |

Вміст уже збережений у проєкті. Для перевірки без перезапису префабів доступна команда `-executeMethod SquadSetup.Validate` у batchmode. Методи `Squads`, `Flag`, `Research`, `Medicine`, `Hud` призначені для початкового створення ресурсів і можуть замінити ручний баланс або вигляд.

## Карта змін у коді

У таблиці назви файлів C# подано без розширення. Шляхи в перших дев'яти рядках відносні до `Assets/Scripts`.

| Папка | Файли |
|---|---|
| Data | SquadData, InfantryRole, ResearchData, ProductionItemData, GameAssetRegistry |
| UnitController | SquadController, SquadFormation, SquadEquipment, ReinforcementService, UnitCombat, InfantryLoadout, UnitPathQuery, UnitTrafficCoordinator, UnitCommandController, UnitControlGroupController, UnitSelectionState |
| Core | TeamResearchState, PlayerCommand, PlayerCommandExecutor, CommandDispatcher |
| Корінь Scripts | ResourceManager |
| Buildings | BuildingProduction, SupportCenter, OutpostCaptureZone, OutpostCaptureVisuals, Outpost |
| Presentation | RifleGait |
| UI | SquadPanelUI, SelectionInfoPanelUI, ProductionItemViewModel, ProductionPanelUI, ConstructionPanelUI |
| AI | AiController |
| Save | SaveGameManager, SaveGameManager.Squads, SaveGameSnapshot |
| Assets/Editor | SquadSetup, SquadFacilities, SquadHudSetup |
| Assets/Tests/PlayMode | InfantrySquadTests, SquadBenchmark, AiAndMatchPlayModeTests, AndroidPresentationTests, MainMenuPlayModeSmokeTests |

## Як відтворити перевірки

У Unity 6000.7.1f1 запустіть `Strategy.EditModeTests` і повний Play Mode. Для окремого графічного тесту використовуйте `-batchmode -projectPath C:/ProjectUnity/Strategy -runTests -testPlatform PlayMode -testFilter <повна_назва> -testResults <xml> -logFile <log>` з графікою. Не додавайте `-quit` до запуску Test Runner.

- `Strategy.Tests.InfantrySquadTests` перевіряє склади, списання, командування, смерть, захоплення, медцентр, дослідження, збереження й HUD.
- `Strategy.Tests.MainMenuPlayModeSmokeTests.BotProducesInfantryAndTakesTerritory` запускає через меню матч на основній карті з прискоренням часу ×5. Перший зафіксований загін мав 5 бійців, контроль точки зафіксовано на 60-й секунді симуляції. Тест завершується після першого захоплення.
- `Strategy.Tests.InfantrySquadTests.FacilityPreview` рендерить обидва центри й панель вибору в ізольованій сцені. Результати — `Logs/SquadLab.png` та `Logs/SquadOrders.png`.
- `Strategy.Tests.SquadBenchmark.Infantry` вимірює рух і бій на плоскій NavMesh, 1920×1080, нерухома ортографічна камера, дві сторони, фіксований крок 1/60 с, 45 кадрів прогріву й 180 кадрів вимірювання. HP підвищено лише в тестових копіях, щоб кількість бійців не змінювалася. Сценарій навантажує пошук цілей, рух, стрільбу й відображення. Економічний AI у ньому не запускається.

## Результати перевірок

| Перевірка | Результат | Локальний звіт у Logs |
|---|---|---|
| Edit Mode | 2 із 2 пройшли | SquadEdit.xml |
| Загальний Play Mode | 137 пройшли, 4 позначені Explicit | SquadFinalPlay.xml |
| Панель і моделі центрів | 1 із 1 пройшов | SquadVisual.xml |
| Матч із меню до першого захоплення точки ботом | 1 із 1 пройшов | SquadFinalSkirmish.xml |
| Змішаний бій із технікою та піхотний сценарій | 2 із 2 пройшли | SquadFinalProfile.xml |

Загалом у Play Mode успішно виконано 141 тест, включно з чотирма тестами Explicit. Перевірено підключення HUD, будівництва, AI, симуляції, точок і збережень на основній карті та трьох прототипах. Права команд і взаємодію союзників перевірено локально через команди гри. Окремий Player, матч між двома мережевими клієнтами та тривалу серію матчів для оцінки балансу не перевіряли.

## Профілювання

Unity Editor, Windows, NVIDIA GeForce RTX 5070 Ti. Кожне значення в таблиці є середнім за кадр. Початковий прогін виконано до зміни бойового коду з окремими агентами. У другому ті самі моделі отримують наказ п'ятірками. Через різні траєкторії, дистанції та кількість пострілів ці заміри не ізолюють вплив окремої оптимізації.

| Бійці | Варіант | CPU, мс | GC Alloc, Б | Пам'ять, МіБ | Physics Queries | Draw calls | Агенти pathPending |
|---:|---|---:|---:|---:|---:|---:|---:|
| 100 | Окремі | 8,23 | 8 966 | 1 176,1 | 26,2 | 160,5 | 0,02 |
| 100 | Загони | 6,12 | 7 484 | 1 191,4 | 36,5 | 154,9 | 0,00 |
| 250 | Окремі | 16,96 | 8 220 | 1 214,0 | 67,2 | 183,2 | 0,12 |
| 250 | Загони | 12,01 | 2 148 | 1 229,1 | 91,9 | 188,7 | 0,00 |
| 500 | Окремі | 42,84 | 21 871 | 1 261,8 | 148,7 | 207,7 | 0,32 |
| 500 | Загони | 22,14 | 2 419 | 1 274,1 | 184,7 | 220,6 | 0,00 |

Для 100 / 250 / 500 бійців під час видачі наказів зафіксовано 120 / 300 / 600 викликів `CalculatePath` і стільки ж проб NavMesh через `UnitPathQuery`. За наступні 225 кадрів додаткових викликів через цей клас не було. Це не враховує внутрішні асинхронні обчислення Unity. Запитів вибору цілі `UnitCombat` за ці ж 225 кадрів було 1 500 / 3 835 / 7 500, включно з повторами при заповненні буфера.

`FrameTimingManager` повертав 0 для GPU в обох серіях. Час GPU невідомий. Потрібен окремий замір у Development Player із GPU Profiler. Витрати пам'яті включають Editor. Локальні журнали вимірювань — `Logs/SquadBaseline.log` і `Logs/SquadProfile.log`.

Повторний запуск на фінальній версії після `CombatFxBenchmark.MixedFirefight` у тому самому процесі Editor дав такі результати. Локальний журнал — `Logs/SquadFinalProfile.log`. Процес уже завантажив ресурси змішаного бою, тому значення пам'яті й GC варто порівнювати в окремих запусках.

| Бійці | CPU, мс | GC Alloc, Б | Пам'ять, МіБ | Physics Queries | Draw calls | Агенти pathPending |
|---:|---:|---:|---:|---:|---:|---:|
| 100 | 6,26 | 1 564 | 1 275,5 | 37,3 | 155,9 | 0,00 |
| 250 | 12,01 | 2 141 | 1 293,1 | 92,7 | 188,9 | 0,00 |
| 500 | 22,37 | 2 417 | 1 322,8 | 184,7 | 219,4 | 0,00 |

В обох серіях із загонами кількість фізичних запитів за кадр вища за початкову на всіх трьох масштабах. Наступна перевірка має розділити витрати пошуку цілей, перевірок видимості та пострілів за однакової інтенсивності вогню. У змішаному бою з увімкненими ефектами для 100 / 250 / 500 одиниць середній час CPU склав 7,67 / 15,48 / 30,71 мс. Це інший склад військ і окремий сценарій.
