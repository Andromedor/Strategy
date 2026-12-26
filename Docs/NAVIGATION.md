# Навігація юнітів

Проєкт використовує Unity 6000.7.1f1 та AI Navigation 2.0.17. Відкрийте [mainScene](../Assets/Scenes/mainScene.unity) і виберіть об’єкт `NavMesh Surface`. Посилання на запечену поверхню зберігається в компоненті `NavMeshSurface`. [Дані поверхні](../Assets/Scenes/mainScene/NavMesh-NavMesh%20Surface.asset) належать цій карті.

## Шлях від наказу до руху

| Джерело | Як обирається точка |
|---|---|
| Права кнопка на землі | [UnitCommandController](../Assets/Scripts/UnitController/UnitCommandController.cs) передає наказ у `CommandDispatcher`. Після перевірки `ExecuteMoveCommand` розставляє формацію, перевіряє сусідні позиції, колайдери та бронювання. |
| Наказ руху від AI | [PlayerCommandExecutor](../Assets/Scripts/Core/PlayerCommandExecutor.cs) проєктує точку формації на NavMesh і викликає `SetDestination`. Цей шлях не перебирає кільця вільних місць, як обробник миші. |
| Виїзд із заводу | [UnitSpawnActivator](../Assets/Scripts/Buildings/UnitSpawnActivator.cs) веде юніта через ворота з вимкненим агентом. Біля виходу вмикає агент, виконує `Warp` і застосовує останній наказ гравця або заводську точку збору. |
| Зближення для атаки | [UnitCombat](../Assets/Scripts/UnitController/UnitCombat.cs) обирає позицію на дистанції зброї та перевіряє її досяжність. |
| Союзник на шляху | [UnitTrafficCoordinator](../Assets/Scripts/UnitController/UnitTrafficCoordinator.cs) шукає для вільного союзника бічну позицію з повним маршрутом. Поки той звільняє коридор, координатор може затримати рух у `LateUpdate`. |

[UnitPathQuery](../Assets/Scripts/UnitController/UnitPathQuery.cs) обмежує пошук найближчої точки типом агента й маскою дозволених зон. Проєкція на поверхню ще не гарантує досяжності. Коли перевірка шляху повертає `PathPartial`, для руху гравця, атаки й виїзду дозволено останній досяжний кут, якщо він далі за `max(0.25, stoppingDistance + 0.1)`. Для звільнення коридору потрібен `PathComplete`, інакше союзник може залишитися на дорозі. Один запит повторно використовує `NavMeshPath` для всіх кандидатів.

## Поворот і рух

`NavMeshAgent` змінює позицію. [NavMeshVehicleMotor](../Assets/Scripts/UnitController/NavMeshVehicleMotor.cs) керує обертанням корпусу при `updateRotation = false`. У русі він враховує [desiredVelocity](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/ai/navmeshagent/desiredvelocity) з локальним уникненням. При зупинці орієнтується на наступний кут `steeringTarget`. Поки обчислюється новий шлях, мотор зберігає паузу розвороту. [isStopped](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/ai/navmeshagent/isstopped) дає змогу продовжити рух тим самим маршрутом.

| Юніт | Радіус агента | Поворот, °/с | Зупинка від | Відновлення до |
|---|---:|---:|---:|---:|
| Розвідник | 1,18 | 150 | 72° | 26° |
| Танк | 2,66 | 112 | 90° | 45° |
| САУ | 2,35 | 82 | 90° | 42° |
| Піхота | 0,42 | 510 | 90° | 68° |

Пороги в таблиці враховують обмеження мотора у 90°. Різні пороги зупинки й відновлення запобігають чергуванню цих станів біля одного кута. Для розвідника `_reverseSpeedRatio = 0`, інакше наказ позаду автоматично вмикатиме реверс. Якщо змінюєте налаштування розвідника, синхронізуйте префаб і `ConfigureScoutMotor` у [генераторі](../Assets/Editor/Androids/AndroidAssembly.cs).

## Перевірка карти

1. Зіставте тип агента поверхні з типом на префабах. У [налаштуваннях](../ProjectSettings/NavMeshAreas.asset) зараз один тип `Humanoid` з радіусом запікання 0,5. Індивідуальний радіус агента впливає на локальне уникнення. Тому широкий танк варто окремо перевірити в проходах, які доступні піхоті.
2. Після зміни статичної геометрії перевірте шари, які збирає `NavMeshSurface`, і запечіть поверхню через **Bake**. Перегляньте розриви біля воріт і місць появи. Зміна швидкості чи анімації запікання не потребує.
3. Перевірте маршрут до точки за новою будівлею. У казарми ввімкнено `Carve`, у трьох перешкод блокпоста воно вимкнене. Оновлення вирізу стає видимим із затримкою. Докладніше в [описі перешкод Unity](https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual/AboutObstacles.html).
4. Дайте наказ на 10 одиниць позаду розвідника. Він має розвернутися, рушити передом і зупинитися поблизу цілі. Повторіть із новою ціллю посеред повороту, потім із групою біля заводу. Якщо юніт стоїть, перевірте `isOnNavMesh`, `pathPending`, `pathStatus`, `isStopped`, блокування трафіком і стан поранення.

## Автоматична перевірка

Із закритим редактором запустіть тести з кореня проєкту за допомогою Unity CLI.

```powershell
unity test . --mode PlayMode --filter "VehicleDrivingTests;FactoryRallyPlayModeTests;AndroidPresentationTests" --output Logs/Navigation.xml
```

[VehicleDrivingTests](../Assets/Tests/PlayMode/VehicleDrivingTests.cs) створює тестову поверхню в пам’яті. Окремі сценарії перевіряють розворот, зміну наказу, об’їзд та розрив маршруту. [AndroidPresentationTests](../Assets/Tests/PlayMode/AndroidPresentationTests.cs) перевіряє кроки в обидва боки, висоту підошов над землею, матеріали й повторне використання снаряда.

Документація пакета AI Navigation 2.0 доступна локально в `Library/PackageCache/com.unity.ai.navigation@…/Documentation~`. Для цієї роботи використано [NavInnerWorkings.md](https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual/NavInnerWorkings.html), [NavMeshSurface.md](https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual/NavMeshSurface.html), [NavMeshAgent.md](https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual/NavMeshAgent.html), [NavMeshObstacle.md](https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual/NavMeshObstacle.html), [MixingComponents.md](https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual/MixingComponents.html) та [CouplingAnimationAndNavigation.md](https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual/CouplingAnimationAndNavigation.html).
