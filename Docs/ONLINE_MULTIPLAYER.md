# Онлайн-мультиплеєр v1

## Як зіграти
1. Обидва гравці запускають однакову Windows-збірку з доступом до інтернету.
2. У головному меню: «Схватка» → Online → створити лобі. Обрати карту 2v2, 3v3 або 4v4, двох людей у різних альянсах, решту місць — ботів або відкриті слоти.
3. Хост натискає «СТВОРИТИ LOBBY» та передає скопійований приватний код другому гравцю. Другий гравець вводить код у меню Online.
4. Після підтвердження підключення хост натискає «ЗАПУСТИТИ МАТЧ».

## Архітектура
- Приватне лобі Unity MPS/Relay з анонімною авторизацією. Два гравці, опційні боти. Хост керує симуляцією; клієнт передає накази, не симулює економіку, бойові рішення та AI.
- NGO синхронізує сцену, команди та стан із стабільними ID. Хост перевіряє власність, видимість, параметри й доступність наказів.
- Стан передається приблизно 6,7 Гц, стиснутий GZip; на клієнті інтерполяція. Лише один кадр очікує ACK (20 с таймаут). Є фільтрація ворогів за fog of war та окремий стан союзників.
- Онлайн-збереження, FFA, більше двох людей, перепідключення, міграція хоста та пошук випадкових суперників поки не реалізовані.
- Візуальну точність бою (projectile FX, анімації, звук), баланс/продуктивність великих матчів, відмовостійкість та мережу між різними фізичними комп’ютерами ще треба перевірити. Це функціональний v1, не релізний multiplayer.

## Підтверджені перевірки 31.12.2026
- Unity 6000.7.1f1, цільовий EditMode тест `Strategy.Tests.OnlineProtocolTests` — 1/1.
- Windows Development Build: два окремі процеси, Frontier Junction 2v2 (дві людини та два боти).
- Прямий локальний транспорт: успішна синхронізація старту, будівництва казарми, виробництва загону та руху загону клієнта.
- Справжня приватна Relay-сесія: код видано, другий профіль підключився, той самий цикл будівництво–виробництво–рух пройдено. Клієнт залишив сесію; хост закриває лобі. Після тесту враховано штатний SessionNotFound, коли лобі вже видалено.
- UI запуску та ручний бій двох віддалених ПК не тестувалися; smoke запускає ті самі мережеві сервіси програмно.

## Відтворення smoke
З командного рядка Unity редактора викликати `-batchmode -nographics -quit -executeMethod Strategy.Editor.OnlineSmokeBuild.Build`.
Збірка буде в `Logs/OnlineSmoke/Strategy.exe` (папка Logs ігнорується Git).
```powershell
Start-Process .\Strategy.exe -ArgumentList '-strategyOnlineHost -batchmode -nographics -logFile host-online.log' -WindowStyle Hidden
Start-Sleep -Seconds 8
Start-Process .\Strategy.exe -ArgumentList '-strategyOnlineClient -batchmode -nographics -logFile client-online.log' -WindowStyle Hidden
```
Очікувано клієнт пише `[OnlineProbe] Client construction replicated`, `Client production replicated`, `Client move replicated`. Хост отримує накази BuildStructure, ProduceUnit і MoveUnits.
Для справжнього Relay додати хосту `-strategyOnlineRelay -strategyOnlineProfile online_smoke_host`, клієнту `-strategyOnlineRelay <код з журналу хоста> -strategyOnlineProfile online_smoke_client`. Тільки development build, різні anonymous auth-профілі. Не публікувати код або журнали з кодом. Для Relay потрібен налаштований UGS-проєкт з доступною службою Multiplayer.
