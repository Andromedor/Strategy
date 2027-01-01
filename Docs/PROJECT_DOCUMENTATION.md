# Strategy Project Documentation

## 1. Огляд проєкту

`Strategy` - Unity RTS, натхненна Supreme Commander 2 та Company of Heroes 2. Основна ідея архітектури: gameplay-логіка має бути data-driven, UI лише відображає стан, а майбутні AI/online-команди мають проходити через спільний command pipeline.

Головні правила розробки:

- існуючі механіки не видаляються без прямого прохання;
- `Outpost` лишається точкою захоплення, не звичайною будівлею;
- конфіги юнітів, будівель, AI, карт і production живуть у ScriptableObject;
- візуали UI/барів/панелей мають редагуватися у сцені або prefab, скрипти лише оновлюють runtime-дані;
- gameplay не має напряму залежати від UI.

## 2. Сцени

- `Assets/Scenes/MainMenu.unity` - головне меню, схватка, завантаження, налаштування, online entry.
- `Assets/Scenes/Battlefield_FrontierJunction.unity` — 2v2, вибрана за замовчуванням.
- `Assets/Scenes/Battlefield_IronBasin.unity` — 3v3.
- `Assets/Scenes/Battlefield_MeridianExpanse.unity` — 4v4.
- `Assets/Scenes/Battlefield_MechanicsRange.unity` — полігон 1v1.
- `Assets/Scenes/mainScene.unity` — технічний шаблон генератора за межами Build Settings. Збереження вилучених карт залишаються на диску, меню повідомляє про недоступну карту.

Перелік карт задає `BattlefieldMapsBuilder.Specs`. Генератор синхронізує `MapDefinition` з обома каталогами, реєстрами, меню та Build Settings. Перед запуском команд збережіть відкриту сцену. Команда `Strategy/Battlefield/Refresh landscapes` замінює згенерований декор, оновлює NavMesh та прев’ю і створює `Logs/BattlefieldGallery.png`. Для окремої перевірки перетинів і маршрутів використовуйте `Strategy/Battlefield/Validate landscapes`.

`Strategy/Battlefield/Upgrade field graphics` оновлює рельєф, дороги, освітлення й матеріали на наявних картах без зміни місць старту, будівель і прапорів. Команда перезапікає NavMesh, поверхню туману війни та прев’ю. Перевірка карт охоплює сполучення дорожніх плиток і контакт із землею. Перед запуском збережіть відкриті сцени.

`Rain` керує переходами освітлення й туману. `FieldEffects` на основній камері отримує видимі події руху й влучань, оновлює до шести локальних джерел та передає початкові параметри частинок у буфер GPU. Шейдер `Aerosol` обчислює траєкторії з часу появи. `LightShaft` інтегрує розсіювання в конусі світла до глибини сцени. Профіль `Assets/Art/Battlefield/Atmosphere.asset` містить параметри постобробки. На пристроях без підтримки структурованого буфера GPU додаткові ефекти вимикаються.

## 3. Дані та конфіги

Основні ScriptableObject:

- `UnitData` - prefab, HP, швидкість, атака, turret/idle параметри.
- `BuildingData` - prefab, ціна, build time, max HP, placement box, grid footprint, UI panel type.
- `ProductionItemData` — заявка на техніку або загін, ціна й час виробництва.
- `SquadData`, `InfantryRole`, `ResearchData` — склад, спеціалізація, спорядження та дослідження піхоти. Чисельність і навички редагуються в Inspector.
- `ProductionConfig` - список доступних production items.
- `BuildingPlacementGridConfig` - розмір клітинки, origin, marker prefab, кольори valid/invalid/build area.
- `AiDifficultyProfile` - частота рішень, бажані outpost/factory, розміри груп атаки, агресія.
- `MapDefinition` - id, назва, scene path, max players, режими, preview, стартові ресурси.
- `GameAssetRegistry` - stable IDs для save/load.

Runtime fallback assets дублюються у `Assets/Resources/GameAssetRegistry.asset` та `Assets/Resources/MapCatalog.asset`, щоб save/load працював навіть якщо сценовий reference не підключили вручну.

## 4. Команди, команди гравців і майбутній multiplayer

Command pipeline:

- `PlayerCommand` описує рух, атаку, будівництво, виробництво та покращення. Через `PlayerCommand.Order` також передаються AttackMove, Hold, Stance, Capture, Research, Rearm, Reinforce і Retreat. Нові значення додано в кінець переліку.
- `CommandDispatcher` приймає команди від локального гравця, AI або майбутнього network bridge.
- `PlayerCommandExecutor` виконує команди після validation.
- `NetworkCommandBridge` виконує віддалені накази на авторитетному хості.

Перевага такого підходу: AI, local player і remote player можуть використовувати однакові правила. Це зменшує ризик, що online або AI будуть обходити economy/placement/team validation.

## 5. Команди, альянси і match setup

Команди описує `MatchTeamSettings` та `TeamSlot`.

Важливі класи:

- `TeamType` - конкретна сторона.
- `TeamRelations` - перевірка allied/hostile.
- `LocalPlayerContext` - яка команда є локальним гравцем.
- `MatchLaunchConfig` - runtime-конфіг матчу з меню або save/load.
- `MatchLaunchContext` - handoff між меню і gameplay scene.

Правило: не покладатися лише на layer або `Player/Enemy`. Для 3+ сторін і 2v2 потрібно перевіряти team relations.

## 6. Старт матчу і spawn points

`PlayerStartPoint` - сценовий marker старту. Він має:

- `SlotIndex`;
- список player counts, для яких активний;
- позицію/поворот;
- optional visual flag.

`MatchStartSpawner` читає `MatchTeamSettings` або `MatchLaunchConfig`, знаходить активні `PlayerStartPoint`, спавнить стартову `MilitaryBase` безкоштовно і створює стартові юніти.

Стартова база:

- використовує той самий `BuildingData`, що і майбутня будівля;
- резервує grid cells через `BuildingGridOccupancy`;
- не проходить звичайний construction timer, якщо це старт матчу.

## 7. Будівлі

Звичайні будівлі:

- `MilitaryBase_Prefeb` - головна будівля/ConstructionCenter, HP 5000.
- Heavy Factory - factory, HP 2000, production queue.
- Казарма має 1200 HP. Кожна казарма зберігає власну чергу загонів.
- `ResearchCenter` коштує 210, будується 13 с, має 1350 HP. `MedicalCenter` коштує 165, будується 10 с, має 1100 HP. Обидва займають 2×2 клітинки. Компонент `SupportCenter` перевіряє команду, активність, HP і завершення будівництва.

`Outpost` не є будівлею. Він має окрему capture/economy логіку і не бере участі у building HP/destruction/selection як звичайна будівля.

Компоненти будівель:

- `BuildingHealth` - HP, damage, death event, construction health cap.
- `BuildingSelectionState` - окремий selection visual для будівель.
- `BuildingHealthBarPresenter` - world-space HP bar, selection/damage/Alt visibility.
- `BuildingConstructionState` - build timer, блокує production/build area до завершення.
- `BuildingConstructionVisual` - поетапна збірка будівлі з плавною появою частин.
- `BuildingConstructionStatusPresenter` - UI/progress timer будівництва, якщо підключений у prefab.
- `BuildingGridOccupancy` - які grid cells зайняті.

## 8. Будівництво і grid placement

`BuildingPlacementManager` відповідає за інтерактивне розміщення:

- preview йде за мишею;
- snap до grid;
- натискання колеса миші повертає макет на 90°, Shift + натискання колеса — на −90°. Q/E повертають ліворуч і праворуч. Прокручування змінює масштаб камери;
- на Android кнопка Rotate повертає макет у вибраній клітинці, Cancel скасовує розміщення;
- validation footprint;
- перевірка friendly build radius;
- перевірка block mask;
- витрата ресурсів;
- запуск `BuildingConstructionState`.

`BuildingGridPlacementService` містить чисту логіку:

- `WorldToCell`;
- `CellToWorld`;
- `GetOccupiedCells`;
- `CanPlace/EvaluatePlacement`;
- `Reserve/Release`.

Розмір будівлі редагується в `BuildingData.GridFootprintCells`, а не у gameplay code.

## 9. Production

`BuildingProduction` тримає queue і runtime state. UI не володіє чергою.

Для multi-factory:

- `FactoryProductionDistributor` обирає сумісну factory з найменшим pending work;
- кліки по production button розподіляються як `1-0-0`, `1-1-0`, `1-1-1`, `2-1-1`;
- `ProductionButtonStateAggregator` сумує queue count для вибраних factory і бере progress із factory, яка найшвидше завершує цей item.

Візуали:

- кнопка production показує queue badge і progress strip;
- factory має world-space production bar, розміщений у prefab, не інстанситься gameplay-скриптом.

## 10. Юніти і combat

Див. [навігацію юнітів](NAVIGATION.md) для налаштувань карти, об’їзду перешкод, розвороту техніки та перевірки маршрутів. [Рух і стрільба піхоти](Androids/README.md#моделі-та-рух) описують роботу ніг, хват зброї й матеріали пострілу.

Основні компоненти:

- `UnitCombat` - HP, target selection, damage, turret target intent.
- `UnitHealth` - runtime HP model.
- `UnitHealthBarPresenter` - HP bar над юнітом.
- `UnitSelectionState` - selection visual.
- `NavMeshVehicleMotor`, `TrackedVehicleMotor`, `WheeledVehicleAnimator` - рух і візуали техніки.
- `BulletPool`, `BulletController`, `TankCannonEffects`, `AutocannonVisualEffects` - projectile/weapon visuals.

HP bar юніта:

- з’являється після damage;
- зникає після затримки;
- через Alt показується/ховається для своїх і ворогів;
- повертається разом із юнітом, не billboard до камери.

### Ефекти пострілів і влучань

[Запис із Play Mode](Androids/CombatFX.mp4) показує карабін, танкову гармату та пряме влучання САУ в пошкоджений танк. Для демонстрації використано тестову сцену з примусовим прямим влучанням САУ. У бою місце вибуху визначає `ArtilleryWeapon` з урахуванням розсіювання.

У [профілі Combat](../Assets/Resources/WeaponFX/Combat.asset) в Inspector є окремі параметри гвинтівки, автогармати, гранатомета, танка й артилерії. `Muzzle Scale` задає масштаб дульного струменя, `Impact Scale` — розмір ефекту влучання. `Flames` і `Smoke` визначають кількість частинок, `Smoke Duration` — максимальний час диму в секундах. Радіус шкоди й точність зброї задаються окремо.

- [MuzzleJets](../Assets/Resources/WeaponFX/MuzzleJets.vfx) спрямовує гарячі частинки вздовж локальної осі Z ствола. [HotFragments](../Assets/Resources/WeaponFX/HotFragments.vfx) розкидає іскри від поверхні з урахуванням опору та гравітації. Графи редагуються у [Visual Effect Graph 17.7](https://docs.unity3d.com/Packages/com.unity.visualeffectgraph@17.7/manual/GettingStarted.html).
- `BulletController` запам’ятовує тип зброї під час пострілу. Влучання відображається після перевірок команди й цілі. `CupolaTracer` використовує подію танкового кулемета, а `ArtilleryProjectile` створює ефект у точці детонації навіть при промаху.
- `CombatFx` зберігає під `Runtime Objects/Combat FX` до 24 дульних струменів, 40 розльотів іскор і 6 джерел світла для вибухів. Коли пул графів зайнятий або немає підтримки compute shaders, іскри випускає звичайна система частинок. Дим, вогонь та уламки залишаються у світових координатах після повернення кулі в пул.
- Коли проєкція `Impact Scale` на головній камері менша за 10 пікселів, гвинтівки, кулемети й автогармати використовують спільні системи частинок без окремого світла на кожному стволі. Для зброї з `Impact Scale` від 0,7 зберігається повна деталізація. [Заміри для 100, 250 і 500 юнітів](COMBAT_FX_PERFORMANCE.md) описують умови та повторний запуск тесту.

### Загони фракції «Андроїди людства»

Одна заявка з [конфігурації казарми](../Assets/Balance/Barracks%20Production%20Config.asset) оплачується один раз. Після відкриття воріт виробництво перевіряє NavMesh біля виходу й створює весь початковий склад за одну операцію. Якщо місце ще не доступне, заявка залишається поточною. Для техніки зберігається звичайний виїзд.

| Профіль в Assets/Balance | Ціна | Час, с | Перші п'ять | Ще два | Ще три |
|---|---:|---:|---|---|---|
| Assault | 145 | 12 | Iris ×2, Orion, Vega, Atlas | Iris, Vega | Iris, Orion, Atlas |
| AntiTank | 175 | 15 | Bastion ×2, Orion ×2, Iris | Bastion, Orion | Bastion, Orion, Iris |
| Generalist | 150 | 13 | Orion ×2, Iris, Vega, Bastion | Iris, Atlas | Orion, Iris, Lyra |
| Sharpshooters | 160 | 14 | Lyra ×2, Iris ×2, Orion | Iris, Orion | Lyra, Iris, Orion |

`SquadController` зберігає спільний наказ і масив постійних слотів. Живий командир представляє загін у виділенні, групах 1–9 і для AI. Після його загибелі наступний боєць перебирає представництво. Остання втрата припиняє виконання наказів. HP, поранення, зброю, бойову поведінку й анімації кожного бійця обслуговують `UnitCombat`, `InfantryLoadout` і `RifleGait`.

`GameTickRunner` викликає логіку загону через командира. `SquadFormation` призначає досяжні місця через `UnitPathQuery` та перевіряє відрив від командира через 0,5 с або після зміни складу. Для ближнього бою передбачено передній ряд, для підтримки — задній. Загони використовують локальне уникнення NavMesh. Перевірка коридору руху техніки залишається для машин.

**Керування**

- ПКМ на місцевості дає наказ руху, на ворогові — атаки. При наведенні на доступного видимого ворога курсор показує приціл; ПКМ на будь-якому бійці ворожого загону виконує наказ атаки загону, підбираючи наступного видимого живого бійця після загибелі поточної цілі. Наказ не розкриває приховані позиції. Ctrl + ПКМ на місцевості задає рух з атакою. Клавіша A переміщує камеру ліворуч. H утримує поточні позиції. Стійки та відступ доступні на панелі загону.
- ПКМ у ворожій або нейтральній зоні викликає Capture. Один боєць іде до прапора, інші займають кільце оборони. Для просування потрібен активний живий піхотинець на позиції, без ворожих юнітів і будівель-блокерів. Заміна загиблого або оскарження зони ставить таймер на паузу. Відкликання останнього загону скидає спробу. Техніка може блокувати захоплення. Власник, дохід, покращення й колір залишаються в `Outpost`.
- Дослідний центр відкриває одну спільну активну операцію на команду. Оплата відбувається на старті. За відсутності робочого центру відлік зупиняється. `TeamResearchState` живе в економіці матчу. [InfantryResearch](../Assets/Balance/InfantryResearch.asset) задає шість проєктів, список зброї, ціну заміни й лікування за секунду.
- Організація I та II відкриває вакансії до 7 і 10. Нові загони завжди починають із п'яти. У межах однієї власної бази за наявності завершеного медцентру живі бійці лікуються поступово. Кожне натискання «Поповнити» оплачує одну вакансію. Ціна та час беруться з `Recruit` відповідної ролі. Черга працює послідовно, вихід із бази або втрата медцентру призупиняють її. Додаткові зони будівництва Outpost виключені.
- Після перехресної підготовки в нижньому ряду панелі вибираються боєць і зброя, далі «Замінити». Потрібна власна база. Нештатна зброя займає спеціальний слот, стандартний ліміт — два. Навички й пріоритети цілей задаються в `*Role.asset`. На полі бою можна наказати рух до предмета. Підбір переносить екземпляр з землі, а штатний тип доступний від початку.

## 11. Selection і control groups

Selection rules:

- left click: спочатку юніт, якщо немає - Factory/MilitaryBase;
- drag box: якщо у рамці є player units, будівлі ігноруються;
- drag box без юнітів може вибрати Factory/MilitaryBase;
- Ctrl + left click toggle-ить будівлі по одній;
- right click команди отримують тільки юніти.

Control groups 1-9 можуть містити:

- юніти;
- factory;
- MilitaryBase.

Знищені об’єкти мають прибиратись із selection/control group через events.

## 12. AI

AI побудовано модульно:

- `AiDirector` створює controller-и для AI команд;
- `AiController` працює через `GameTickRunner` зі зміщенням часу рішення для кожної команди. Панель налагодження показує останнє рішення бота;
- `AiTargetSelector` шукає hostile non-Outpost buildings;
- `AiDifficultyProfile` задає темп, пріоритети й частоту вибору другого за оцінкою замовлення для Easy/Medium/Hard. Стиль Balanced, Expansion або Mechanized задається у профілі без зміни меню.

AI цілі:

- спочатку побудувати казарму та надати пріоритет першому загону. Кількість цілей захоплення залежить від числа точок, учасників і профілю. Бот виключає точки з наказами союзників і після втрати загону надає перевагу іншій вільній точці;
- відводити пошкоджені загони на базу, оплачувати поповнення, будувати центри та запускати командні дослідження;
- перевіряти вихід казарми або заводу на NavMesh до оплати будівництва. Невдале розміщення відкладає повторну спробу й дозволяє виробництво;
- оцінювати замовлення за кількістю кожної моделі у війську і в чергах, ціною та часом. Бот може накопичувати кошти на споруду до 45 ігрових секунд або короткочасно відкласти дешеву покупку заради кращого варіанта. Резерв залежить від поточного доходу;
- атакувати групами, а не по одному;
- знищити всі hostile non-Outpost buildings.

Для перевірки повного матчу вручну виберіть Play Mode тест `MainMenuPlayModeSmokeTests.FrontierFullMatchMedium`. Він запускає Frontier Junction 2v2 з меню, передає локальне місце четвертому боту Medium лише на час тесту й чекає результату `MatchVictorySystem` до години ігрового часу. Записи `[Frontier]` у журналі показують стан сторін кожні 30 ігрових секунд. Коротка перевірка `FrontierBarracksReleaseEveryBotsFirstSquad` залишає стандартні три слоти ботів.

## 13. Victory/defeat

`MatchVictorySystem` перевіряє alive non-Outpost buildings.

Команда/альянс програє, якщо не має живих звичайних будівель. `MatchResultPanelUI` показує Victory/Defeat локальному гравцю і дає повернення в меню.

## 14. Main menu, lobby і online v1

`GameMenuController` керує:

- головним меню;
- `Схватка`;
- режимом з ботами;
- online entry;
- load menu;
- resolution settings;
- exit.

Offline match:

- вибір карти;
- player slots;
- bot/open/local player;
- team/alliance;
- AI difficulty тільки для ботів;
- starting resources.

Online v1:

- `NetworkSessionService` - приватне лобі Unity MPS/Relay з кодом запрошення;
- `NetworkCommandBridge` - запуск матчу, перевірка віддалених наказів та передача стану;
- `OnlineWorldReplication` - репліки зі стабільними ID та фільтрацією за видимістю; AI, економіка і симуляція працюють на хості.

Для Relay потрібен налаштований Unity Services Project ID. v1 підтримує двох людей у різних альянсах і додаткових ботів. Обмеження й перевірки: `Docs/ONLINE_MULTIPLAYER.md`.

## 15. Save/load

Файли збереження лежать у:

`Application.persistentDataPath/Saves/quick_save.json`

Snapshot містить:

- version;
- date/time;
- map id;
- match mode/team mode;
- local player/team;
- camera position/rotation/zoom;
- teams/alliances/controllers;
- resources;
- units: id, team, position, rotation, HP;
- buildings: id, team, position, rotation, HP, construction state, grid occupancy, factory queue;
- outposts: owner/capture/upgrade/resource timer.

Load flow:

1. UI читає список через `SaveGameFileIO.GetSaveFiles`.
2. В меню показується дружній формат `Сейв N • дата • карта`.
3. `MatchLaunchContext.SetPendingSaveLoad` передає save path і config у gameplay scene.
4. `SaveGameManager.RestorePendingSave` очищає runtime units/buildings, відновлює ресурси, будівлі, юніти, outposts і камеру.

Сумісність:

- Версія `3` додає `squads` і `research`. У записі юніта є ID загону і номер слота. Відсутні слоти залишаються вакансіями. Зберігаються командир, стійка, наказ, ціль, точка захоплення й прапороносець, оплачені слоти та залишки таймерів. Лікування безперервне і відновлюється за HP та доступністю бази. Після завантаження маршрут обчислюється заново.
- У v1/v2 кожен відомий піхотинець займає один сумісний слот окремого загону. Зберігаються модель, HP, зброя та позиція. Старі одиночні заявки не перетворюються на безкоштовну п'ятірку. Обидва реєстри зберігають старі ID.
- version `2` зберігає construction-state явно;
- старі сейви без construction-state вважаються legacy і для готових будівель не мають відновлювати випадковий construction cap як low HP.

## 16. HUD і gameplay UI

HUD системи:

- `ConstructionPanelUI` - build buttons, disabled стан при нестачі ресурсів;
- `ProductionPanelUI` - units production;
- `SelectionInfoPanelUI` - характеристики вибраного об’єкта;
- `SquadPanelUI` — дії загону й дослідження. [SquadOrders.prefab](../Assets/Prefabs/UI/SquadOrders.prefab) прив'язано через обидва `GameAssetRegistry`. Панель створюється один раз для HUD і повторно використовує кнопки при зміні вибору. Стандартна панель будівництва отримує доступні центри з реєстру.
- `ControlGroupBarUI` - групи 1-9;
- `OutpostPanelUI`/`OutpostStatusUI` - outpost capture/upgrade;
- `InGamePauseMenuUI` - ESC меню;
- `SaveGameToastUI` - коротке повідомлення після save/load;
- `MatchResultPanelUI` - victory/defeat.

UI має спостерігати за gameplay state, але не бути джерелом gameplay state.

## 17. Minimap і межі карти

`GameplayPresentationSetupBuilder` налаштовує:

- `MinimapCamera`;
- `MinimapView`;
- `MapBoundary`;
- червону лінію межі;
- чорні outside planes за картою;
- save toast CanvasGroup.

Це editor setup, не gameplay runtime побудова UI.

## 18. Editor setup builders

Editor tools:

- `GameMenuSetupBuilder` - rebuild main menu, map UI, debug panel, toast.
- `InGamePauseMenuSetupBuilder` - in-game ESC menu і save dependencies у gameplay scenes.
- `GameplayPresentationSetupBuilder` - minimap, map boundary, toast visual setup.
- validators у `Strategy/Validate/...` перевіряють, що сцени мають потрібні UI/service objects.

Після зміни сценових UI бажано проганяти відповідний setup/validate.

## 19. Як додати нову карту

1. Створити сцену.
2. Додати `PlayerStartPoint` для потрібної кількості гравців.
3. Перевірити [NavMesh і прохідність маршрутів](NAVIGATION.md#перевірка-карти).
4. Створити `MapDefinition`.
5. Виставити `MapId`, `DisplayName`, `ScenePath`, `MaxPlayers`, `SupportedModes`.
6. Додати asset у `MapCatalog`.
7. Додати сцену в Build Settings.
8. Запустити меню і перевірити, що карта є у списку.

## 20. Як додати нову будівлю

1. Створити prefab.
2. Додати/налаштувати `BuildingHealth`, selection visual, optional production/construction visuals.
3. Створити `BuildingData`.
4. Виставити price, build time, max HP, prefab, grid footprint, check box.
5. Додати stable id у `GameAssetRegistry`.
6. Додати building у build panel list.
7. Перевірити placement, construction, HP bar, save/load.

## 21. Як додати новий юніт

1. Створити prefab.
2. Додати movement/combat/health/selection компоненти.
3. Створити `UnitData`.
4. Створити `ProductionItemData`.
5. Додати stable IDs у `GameAssetRegistry`.
6. Додати production item у `ProductionConfig`.
7. Перевірити factory queue, spawn, HP bar, save/load.

## 22. Тестування

[Перевірка загонів і профілювання](INFANTRY_SQUADS.md) описує запуск Unity Test Runner, сценарії зі 100, 250 і 500 бійцями, розташування налаштувань і межі вимірювання.

Основні перевірки:

- `dotnet build Strategy.sln`
- `dotnet test Strategy.PlayModeTests.csproj --no-build`
- Unity batchmode validators:
  - `GameplayPresentationSetupBuilder.Validate`
  - smoke PlayMode tests

PlayMode coverage має закривати:

- selection priority;
- control groups;
- grid placement;
- construction timer/HP;
- production distribution;
- AI spawn/difficulty;
- save/load resources, buildings, camera;
- main menu smoke;
- minimap/boundary presence.

## 23. Відомі обмеження

- Online v1 перевірено у двох локальних Windows-процесах через Loopback і Unity Relay; великі матчі, reconnect та FFA ще не підтверджені.
- Save/load v3 не зберігає активні projectile-и та точні NavMesh paths.
- Старі legacy-сейви без construction-state не можуть точно відрізнити “пошкоджена будівля” від “construction HP cap”; нові сейви це вже зберігають явно.
- UI builder-и мають використовуватись обережно: якщо дизайнер вручну міняє scene hierarchy, builder може перебудувати частину ієрархії.

## 24. UI-пакет і баланс

- [Command Console UI Kit](COMMAND_CONSOLE_UI_KIT.md): спрайти, застосування теми, карта екранів, аудит обрізання TMP і UI-контролів.
- [Balance tuning](BALANCE_TUNING.md): погоджені параметри, дохід бази, ціна підкріплення, відповідні тести.

- Docs/BATTLEFIELD_MAPS.md — командні карти, полігон, інтер'єри й перевірка.

### Візуальна анімація піхоти

Усі шість моделей використовують спільний процедурний RifleGait без Animator і додаткових пакетів. Індивідуальні фази кроку й дихання, згладжені напрям і швидкість, виразність легких/важких моделей, перенос ваги, локальний контакт стоп та окремі жести перезарядки, підбору і зміни спорядження не змінюють ігровий корінь. Поранення, укриття й придушення накладають плавні візуальні пози. Час бойових подій не залежить від частоти деталізації; корпус, від якого залежить наявна точка пострілу, оновлюється на кожному кадрі. Animation LOD використовує розмір піхоти на головній камері: повна поза від 72 px, кінцівки та декор кожен другий кадр від 36 px, кожен третій нижче; додаткові локальні перевірки стоп лише зблизька. Це LOD анімації, не мешів; продуктивність великих матчів потребує профілювання.

### Деталізація персонажів та тканина

Меші піхоти оновлюються через Strategy.Art.Editor.InfantryArtUpgrade із збереженням існуючих GUID високої деталізації; префаби зберігають бойові налаштування та отримують спільні меші LOD1/LOD2. InfantryVisualLod перемикає тільки MeshFilter частин тіла, не зброї, колайдерів, складу загону чи симуляції. InfantryFabricMotion передає невелику інерцію руху та декоративні коливання в існуючий URP shader; UV4 задає ваги, точка кріплення нерухома, металеві пластини не деформуються. Тіні та глибина використовують ту саму деформацію. Продуктивність великого матчу потребує профілювання.

### Оборонні споруди (RTS)

DefenseInfantry: 110 ресурсів, 8 с, 160 HP; DefenseArmour: 175/12/220; DefenseArea: 300/16/190; InfantryShelter: 100/9/320. Турелі використовують віртуальні класи цілей і періоди атаки. Бліндаж має до 10 ігрових позицій для союзної піхоти, спільне здоров'я будівлі та наявний Interior cover. Будівництво через звичайні зони баз і аванпостів; UI та реєстри доступні на всіх картах. Оборона не працює до завершення будівництва; час відновлення турелі зберігається. Боти додають споруди лише після основних виробничих будівель із резервом ресурсів. Референси ігрових концепцій: https://news.blizzard.com/en-us/article/5740263/game-guide-terran-basics ; https://help.relic.com/hc/en-us/articles/39307744455571-Company-of-Heroes-3-Patch-Notes-Archive

## Туман війни та стабільність матчу

- FogOfWar створюється на ігровій карті за межами MapBoundary/RedBorder; окремі сітки видимості й відкритої території оновлюються 4 рази на секунду. Союзні команди діляться видимістю. Радіуси огляду стартового балансу: юніт 24, будівля 28, контрольна точка 17 ігрових одиниць.
- Основна камера і мінікарта використовують спільний шар туману. Видимість приховує візуальні компоненти ворожих юнітів, будівель і чужих точок, не вимикаючи їхню симуляцію. Гравець і ШІ не можуть напряму обрати прихований об'єкт; ШІ відкриває ще невідомі ділянки карти. Відкриті клітинки записуються в збереження v3; попередні сейви без них починають з поточної видимості.
- F5 — швидке збереження; кнопка збереження в паузі створює окремий слот. Автозбереження кожні три ігрові хвилини використовує три ротаційні слоти. Запис через тимчасовий файл, атомарна заміна і резервна копія; некоректний основний файл читається з резервного. Ігрова система перемоги після успішного завантаження приймає стан уже вибулих команд.

### Battlefield visual updates
- Iron Basin (3v3) now includes a river, three navigable bridges and non-walkable deep water. Road ends on all four maps use proper terminal pieces or extend to the map edge. Regenerate with Strategy/Battlefield/Refresh roads and river.
- Дощ змінює освітлення, видимість атмосфери та блиск поверхонь. Сліди снарядів на відкритому ґрунті зберігаються до кінця матчу.
- [BattlefieldTerrain](../Assets/Scripts/Maps/BattlefieldTerrain.cs) створює окрему копію сітки для матчу. Артилерія, танкові снаряди й пускові установки при влучанні в ґрунт утворюють западини. Координати й радіуси зберігаються у списку `craters` сейву v3. Старі сейви без нього починають з початкової поверхні. Зміни колайдера накопичуються до 0,45 с, асинхронне оновлення NavMesh запитується не частіше ніж раз за 2 с. [CraterSoil](../Assets/Scripts/Presentation/CraterSoil.cs) забарвлює поверхню за тими самими координатами.
- Центр воронки дає легке укриття з жовтим щитом окремим нерухомим бійцям. Під придушенням стрільці автоматично пригинаються, лягають, повзуть і стріляють лежачи. Ближники в наступі залишаються на ногах, зближуються з ворогом і зберігають 90–100% звичайної швидкості відносно стану здоров'я; поранення, оглушення й відкидання вибухом діють як раніше. Утримання позиції та відступ мають пріоритет над самостійним наступом. Вільні стрільці в агресивній стійці можуть зміститися до близького укриття, зберігаючи чинний наказ. Поза відновлюється зі стану придушення, руху й укриття.
- Зона навігації `InfantryInterior` доступна піхоті. Техніка оминає будинки, доки вони цілі. Після руйнування будівлі її зона прибирається під час оновлення NavMesh.
- Infantry cover indicators use one shared shield sprite per infantry prefab: yellow for light cover, green for heavy cover, cyan for interiors. The player sees allied cover status independently of health bar visibility; minimap excludes the icons. Regenerate prefab bindings with Strategy/Setup/Infantry Cover Indicators.
- Прапор захоплення: піднімається оригінальне полотно з емблемою та кольором команди; декоративний прапор на будівлі приховано. Курсор з бірюзовим прапором відображається лише для доступної команди захоплення в обраного піхотного загону, з урахуванням видимості, стану точки та пріоритету інших команд.
- Дощ тепер зміщується у світових координатах із вітром; поява і зникнення крапель та освітлення плавні (щонайменше 16 секунд переходу).


## 18. Оновлення карт, компактний HUD, звук і Android

- Ігрові карти: Frontier Junction 252×204, Iron Basin 336×252, Meridian Expanse 420×320; Mechanics Range 180×132 без змін. Мінімальна відстань між релями 63/84/36 м. Межі камери враховують проєкцію viewport, нахил і масштаб; ландшафт та навігація — [MAP_EXPANSION.md](MAP_EXPANSION.md).
- HUD: вкладки Будови, Оборона, Піхота, Техніка, Аванпост; компактніша інформація про вибране й широка сітка команд. Виробнича картка показує каталог і реальну доступність, замовлення виконує наявний командний pipeline; прогрес агрегується для відповідних виробників.
- Аудіо: 26 CC0 кліпів, обмежений просторовий пул, звуки споруд, двигуни, погода, тихий природний фон і далекі декоративні перестрілки. Роздільна гучність, туман війни й обмежений мережевий транспорт подій. [AUDIO.md](AUDIO.md), [AUDIO_SOURCES.json](AUDIO_SOURCES.json).
- Android: сенсорне керування, горизонтальний ARM64 APK та профіль 30 FPS; [ANDROID_BUILD.md](ANDROID_BUILD.md).
- Перевірка: аудит карт 1540/1540 маршрутів, на Meridian окремо 104/104 маршрути піхоти і 104/104 техніки. Чотири сфокусовані Play Mode тести пройшли (камера, HUD, аудіо, перенесення туману). Старі сейви можуть мати несумісні координати юнітів чи інтер'єрів; краще почати новий матч. Реальний Android та нові мережеві аудіоподії між двома ПК ще не тестувалися.

## Оновлення HUD, ремонту та візуальних ефектів (2027-01-02)

- FPS: лічильник у правому верхньому куті, перемикач у налаштуваннях; стару службову панель AI видалено зі сцен і генераторів (налаштування матчу й боти залишилися).
- Будівництво: перевіряється вся повернута площа споруди; річка, мости та власне дорожні коридори не дозволяють розміщення.
- Фари: парні джерела світла і світні лінзи, увімкнені лише вночі. Плавний 20-хвилинний візуальний цикл дня/ночі починається з дня; стан циклу не є частиною симуляції або збережень.
- Ремонт: виділи пошкоджену власну будівлю чи машину, натисни «Ремонт ≈ N»; тією ж кнопкою можна зупинити ремонт. Будівлі ремонтуються будь-де, техніка тільки у зоні завершеної своєї/союзної бази, не аванпосту; піхота як раніше через медцентр. Повна вартість приблизно 50% ціни заміни, кошти списуються за відновлені HP кроками 0,5 секунди; остання частка округлюється до одного ресурсу. Стан ремонту зберігається, мережева команда авторитетна на хості.
- Ремонтний дрон: під час ремонту будівлі підіймається над нею, рухається біля даху, зварює та приземляється після зупинки. Це лише візуальна модель без колайдера, зброї чи окремої симуляції; туман війни приховує її. Механіка оплати не залежить від дрона.
- Звуки: важчий артилерійський постріл; окремі механічні звуки початку, проміжних етапів та завершення будівництва.
