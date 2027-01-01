using System;
using System.Collections;
using System.Reflection;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Strategy.Tests
{
    public sealed class MainMenuPlayModeSmokeTests
    {
        private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
        private const string MainScenePath = "Assets/Scenes/Battlefield_FrontierJunction.unity";
        private const string MainSceneName = "Battlefield_FrontierJunction";
        private const string GameMenuControllerTypeName = "Strategy.Menu.GameMenuController, Assembly-CSharp";
        private const string MatchLaunchContextTypeName = "Strategy.Core.MatchLaunchContext, Assembly-CSharp";
        private const string BuildingHealthTypeName = "Strategy.Buildings.BuildingHealth, Assembly-CSharp";
        private const string AiControllerTypeName = "Strategy.AI.AiController, Assembly-CSharp";
        private const string InputSystemModuleTypeName = "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem";

        [UnityTest]
        public IEnumerator BattlefieldAudioBankPlaybackAndVolumeControls()
        {
            Type audioType = RequireType("Strategy.Presentation.BattleAudio, Assembly-CSharp");
            Type channelType = RequireType("Strategy.Presentation.AudioChannel, Assembly-CSharp");
            Type volumesType = RequireType("Strategy.Presentation.AudioVolumes, Assembly-CSharp");
            Type cueType = RequireType("Strategy.Presentation.AudioCue, Assembly-CSharp");
            Type panelType = RequireType("Strategy.UI.AudioVolumePanel, Assembly-CSharp");
            var get = volumesType.GetMethod("Get");
            var set = volumesType.GetMethod("Set");
            float[] old = new float[5];
            for (int i = 0; i < old.Length; i++)
                old[i] = (float)get.Invoke(null, new[] { Enum.ToObject(channelType, i) });
            float oldTime = Time.timeScale;
            try
            {
                for (int i = 0; i < old.Length; i++)
                    set.Invoke(null, new[] { Enum.ToObject(channelType, i), (object).8f });
                yield return LaunchWithOccupiedSlots("frontier_junction", new[] { 0, 1, 2, 3 });
                var audio = (Component)UnityEngine.Object.FindAnyObjectByType(audioType);
                Assert.NotNull(audio);
                Assert.AreEqual(1, CountActiveComponents(audioType.AssemblyQualifiedName));
                const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
                Assert.AreEqual(17, audioType.GetProperty("AvailableCueCount", instance).GetValue(audio));
                Assert.That((int)audioType.GetProperty("VoiceCapacity", instance).GetValue(audio), Is.InRange(16, 24));
                var play = audioType.GetMethod("Play", instance);
                Assert.NotNull(Camera.main);
                var point = Camera.main.transform.position + Camera.main.transform.forward * 12f;
                Assert.IsTrue((bool)play.Invoke(audio, new[] { Enum.Parse(cueType, "Cannon"), (object)point }));
                AudioSource cannon = null;
                foreach (var source in audio.GetComponentsInChildren<AudioSource>())
                    if (source.clip && source.clip.name == "cannon") { cannon = source; break; }
                Assert.NotNull(cannon);
                Assert.AreEqual(1f, cannon.spatialBlend);
                Assert.AreEqual(point, cannon.transform.position);
                int rifleVoices = 0;
                for (int i = 0; i < 20; i++)
                    if ((bool)play.Invoke(audio, new[] { Enum.Parse(cueType, "Rifle"), (object)point })) rifleVoices++;
                Assert.That(rifleVoices, Is.InRange(1, 4));

                var fogType = RequireType("Strategy.Maps.FogOfWar, Assembly-CSharp");
                var fog = fogType.GetProperty("Active").GetValue(null);
                Assert.NotNull(fog);
                fogType.GetMethod("Refresh").Invoke(fog, null);
                var team = RequireType("Strategy.Core.LocalPlayerContext, Assembly-CSharp").GetProperty("LocalTeam").GetValue(null);
                var hidden = Array.Find(new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right },
                    direction => !(bool)fogType.GetMethod("CanSee").Invoke(null,
                        new[] { team, (object)(Camera.main.transform.position + direction * 60f) }));
                Assert.AreNotEqual(Vector3.zero, hidden);
                var hiddenPoint = Camera.main.transform.position + hidden * 60f;
                audioType.GetMethod("Receive", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new[] { Enum.Parse(cueType, "ConstructionStart"), (object)hiddenPoint });
                Assert.IsFalse(Array.Exists(audio.GetComponentsInChildren<AudioSource>(), source =>
                    source.clip && source.clip.name == "construction_start" && source.transform.position == hiddenPoint));

                // Підтверджуємо події реального циклу будівництва, а не звук кнопки.
                var constructionType = RequireType("Strategy.Buildings.BuildingConstructionState, Assembly-CSharp");
                var spawnerType = RequireType("Strategy.Core.MatchStartSpawner, Assembly-CSharp");
                var spawner = GameObject.Find("Match Systems").GetComponent(spawnerType);
                var bases = (IList)spawnerType.GetProperty("SpawnedBases").GetValue(spawner);
                var localBase = (GameObject)bases[0];
                var constructionObject = new GameObject("Audio construction test");
                constructionObject.transform.position = localBase.transform.position;
                var construction = constructionObject.AddComponent(constructionType);
                constructionType.GetField("_fallbackBuildTime", instance).SetValue(construction, .12f);
                constructionType.GetMethod("Begin").Invoke(construction, new object[] { null });
                Assert.IsTrue(Array.Exists(audio.GetComponentsInChildren<AudioSource>(), source =>
                    source.clip && source.clip.name == "construction_start"));
                yield return new WaitForSecondsRealtime(.4f);
                Assert.IsTrue(Array.Exists(audio.GetComponentsInChildren<AudioSource>(), source =>
                    source.clip && source.clip.name == "construction_complete"));
                UnityEngine.Object.Destroy(constructionObject);
                RequireType("Strategy.Core.EventManager, Assembly-CSharp").GetMethod("RaiseBuildingSelected")
                    .Invoke(null, new object[] { localBase });
                var uiSource = audio.transform.Find("Interface").GetComponent<AudioSource>();
                Assert.AreEqual("building_select", uiSource.clip.name);
                var nature = audio.transform.Find("Nature ambience").GetComponent<AudioSource>();
                Assert.NotNull(nature.clip);
                Assert.IsTrue(nature.loop);
                Assert.Greater(nature.volume, .001f);
                Assert.NotNull(Resources.Load<AudioClip>("Audio/Battlefield/distant_battle_1"));
                Assert.NotNull(Resources.Load<AudioClip>("Audio/Battlefield/distant_battle_2"));


                var rainType = RequireType("Strategy.Weather.Rain, Assembly-CSharp");
                var rain = UnityEngine.Object.FindAnyObjectByType(rainType);
                Assert.NotNull(rain);
                rainType.GetMethod("Apply").Invoke(rain, new object[] { 1f });
                yield return new WaitForSecondsRealtime(.4f);
                var rainSource = audio.transform.Find("Rain ambience").GetComponent<AudioSource>();
                Assert.IsTrue(rainSource.loop);
                Assert.NotNull(rainSource.clip);
                Assert.Greater(rainSource.volume, .01f);
                rainType.GetMethod("Apply").Invoke(rain, new object[] { 0f });
                yield return new WaitForSecondsRealtime(.7f);
                Assert.LessOrEqual(rainSource.volume, .01f);
                var engine = audio.transform.Find("Engine idle 0").GetComponent<AudioSource>();
                Assert.IsTrue(engine.loop);
                Assert.NotNull(engine.clip);
                var pauseType = RequireType("Strategy.UI.InGamePauseMenuUI, Assembly-CSharp");
                var pause = (Component)UnityEngine.Object.FindAnyObjectByType(pauseType);
                Assert.NotNull(pause.GetComponentInChildren(panelType, true));
                pauseType.GetMethod("Open").Invoke(pause, null);
                yield return null;
                yield return null;
                Assert.IsTrue(AudioListener.pause);
                Assert.IsFalse((bool)play.Invoke(audio, new[] { Enum.Parse(cueType, "Cannon"), (object)point }));
                pauseType.GetMethod("Close").Invoke(pause, null);
                yield return null;
                yield return null;
                Assert.IsFalse(AudioListener.pause);

                yield return LoadMainMenu();
                Assert.AreEqual(1, CountActiveComponents(audioType.AssemblyQualifiedName));
                Assert.IsFalse(AudioListener.pause);
                var menu = FindMenuController();
                Click(GetButton(menu, "_settingsButton"));
                yield return null;
                Canvas.ForceUpdateCanvases();
                var panel = (Component)UnityEngine.Object.FindAnyObjectByType(panelType);
                Assert.NotNull(panel);
                var sliders = panel.GetComponentsInChildren<Slider>();
                Assert.AreEqual(5, sliders.Length);
                sliders[1].value = .31f;
                Assert.That((float)get.Invoke(null, new[] { Enum.ToObject(channelType, 1) }), Is.EqualTo(.31f).Within(.001f));
                var corners = new Vector3[4];
                ((RectTransform)panel.transform).GetWorldCorners(corners);
                foreach (var corner in corners)
                {
                    var screen = RectTransformUtility.WorldToScreenPoint(null, corner);
                    Assert.That(screen.x, Is.InRange(-1f, Screen.width + 1f), "Audio panel horizontal overflow");
                    Assert.That(screen.y, Is.InRange(-1f, Screen.height + 1f), "Audio panel vertical overflow");
                }
            }
            finally
            {
                Time.timeScale = oldTime;
                AudioListener.pause = false;
                for (int i = 0; i < old.Length; i++) set.Invoke(null, new[] { Enum.ToObject(channelType, i), (object)old[i] });
                volumesType.GetMethod("Save").Invoke(null, null);
            }
        }


        [UnityTest]
        public IEnumerator MainMenuSceneStartsWithEditableExpectedState()
        {
            yield return LoadMainMenu();

            Component controller = FindMenuController();
            Assert.NotNull(controller);
            Assert.NotNull(GameObject.Find("MainMenuCamera"), "Main menu scene should have a camera even before Play Mode layout code runs.");

            EventSystem eventSystem = UnityEngine.Object.FindAnyObjectByType<EventSystem>();
            Assert.NotNull(eventSystem);
            Type inputSystemModuleType = RequireType(InputSystemModuleTypeName);
            Assert.NotNull(eventSystem.GetComponent(inputSystemModuleType), "Main menu must use InputSystemUIInputModule.");
            Assert.IsNull(eventSystem.GetComponent<StandaloneInputModule>(), "StandaloneInputModule uses the old Input Manager and breaks this project.");

            AssertPanel(controller, "_mainPanel", true);
            AssertPanel(controller, "_skirmishModePanel", false);
            AssertPanel(controller, "_skirmishPanel", false);
            AssertPanel(controller, "_onlinePanel", false);
            AssertPanel(controller, "_loadPanel", false);
            AssertPanel(controller, "_settingsPanel", false);
            Canvas.ForceUpdateCanvases();
            Type textType = RequireType("TMPro.TextMeshProUGUI, Unity.TextMeshPro");
            foreach (string label in new[] { "BriefingText", "CurrentContent" })
            {
                GameObject textObject = GameObject.Find(label);
                Assert.NotNull(textObject, label);
                Component text = textObject.GetComponent(textType);
                Assert.IsFalse((bool)textType.GetProperty("isTextTruncated").GetValue(text), label);
                Material font = (Material)textType.GetProperty("fontSharedMaterial").GetValue(text);
                Assert.AreEqual(Color.white, font.GetColor("_FaceColor"), label);
            }
        }

        [UnityTest]
        public IEnumerator FpsDisplayTogglePersistsAndDisplaysMeasuredFrames()
        {
            const string key = "Settings.ShowFPS";
            bool existed = PlayerPrefs.HasKey(key);
            bool previous = PlayerPrefs.GetInt(key, 1) != 0;
            var displayType = Type.GetType("Strategy.UI.FpsDisplay, Assembly-CSharp", true);
            var setVisible = displayType.GetMethod("SetVisible");
            try
            {
                setVisible.Invoke(null, new object[]{ true });
                yield return LoadMainMenu();
                var controller = FindMenuController();
                Click(GetButton(controller, "_settingsButton"));
                yield return null;
                var toggle = GameObject.Find("FPSDisplayButton").GetComponent<Button>();
                Assert.NotNull(toggle);
                Click(toggle);
                yield return null;
                Assert.AreEqual(0, PlayerPrefs.GetInt(key));
                Assert.IsNull(GameObject.Find("FPSDisplay"));
                Click(toggle);
                yield return new WaitForSecondsRealtime(.7f);
                Assert.AreEqual(1, PlayerPrefs.GetInt(key));
                var counter = GameObject.Find("FPSDisplay");
                Assert.NotNull(counter);
                Assert.IsNull(counter.GetComponent<GraphicRaycaster>());
                var textType = Type.GetType("TMPro.TMP_Text, Unity.TextMeshPro", true);
                var label = counter.GetComponentInChildren(textType);
                string text = (string)textType.GetProperty("text").GetValue(label);
                Assert.That(text, Does.StartWith("FPS "));
                Assert.IsTrue(int.TryParse(text.Substring(4), out int fps) && fps > 0, text);
            }
            finally
            {
                setVisible.Invoke(null, new object[]{ previous });
                if (!existed) PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator MainMenuLocalButtonsNavigateWithoutErrors()
        {
            yield return LoadMainMenu();

            Component controller = FindMenuController();

            Click(GetButton(controller, "_settingsButton"));
            yield return null;
            AssertPanel(controller, "_settingsPanel", true);
            var graphicsObject = GameObject.Find("GraphicsQualityDropdown");
            Assert.NotNull(graphicsObject, "Graphics preset row must be authored and visible on PC.");
            var dropdownType = Type.GetType("TMPro.TMP_Dropdown, Unity.TextMeshPro", true);
            var options = (IList)dropdownType.GetProperty("options").GetValue(graphicsObject.GetComponent(dropdownType));
            Assert.AreEqual(4, options.Count);
            Click(GetButton(controller, "_applyResolutionButton"));
            yield return null;
            Assert.That(GetTextValue(controller, "_statusText"), Does.Contain("Resolution"));
            Click(GetButton(controller, "_backFromSettingsButton"));
            yield return null;
            AssertPanel(controller, "_mainPanel", true);

            Click(GetButton(controller, "_loadButton"));
            yield return null;
            AssertPanel(controller, "_loadPanel", true);
            Button loadSave = GetButton(controller, "_loadSaveButton");
            IList saves = GetField<IList>(controller, "_saveFiles");
            Assert.AreEqual(saves.Count > 0, loadSave.interactable);
            // Симулюємо порожній список у пам'яті, щоб тест не завантажував збереження гравця.
            saves.Clear();
            Click(loadSave);
            yield return null;
            Assert.That(GetTextValue(controller, "_statusText"), Does.Contain("No save"));
            Click(GetButton(controller, "_backFromLoadButton"));
            yield return null;
            AssertPanel(controller, "_mainPanel", true);

            Click(GetButton(controller, "_skirmishButton"));
            yield return null;
            AssertPanel(controller, "_skirmishModePanel", true);
            Click(GetButton(controller, "_backFromModeButton"));
            yield return null;
            AssertPanel(controller, "_mainPanel", true);

            Click(GetButton(controller, "_skirmishButton"));
            yield return null;
            Click(GetButton(controller, "_offlineBotsButton"));
            yield return null;
            AssertPanel(controller, "_skirmishPanel", true);
            Assert.IsTrue(GetButton(controller, "_startOfflineButton").gameObject.activeSelf);
            Assert.IsFalse(GetButton(controller, "_hostOnlineButton").gameObject.activeSelf);
            Click(GetButton(controller, "_backFromSkirmishButton"));
            yield return null;
            AssertPanel(controller, "_skirmishModePanel", true);

            Click(GetButton(controller, "_onlineButton"));
            yield return null;
            AssertPanel(controller, "_onlinePanel", true);
            Click(GetButton(controller, "_joinOnlineButton"));
            yield return null;
            Assert.That(GetTextValue(controller, "_statusText"), Does.Contain("Enter join code"));
            Click(GetButton(controller, "_openOnlineHostSetupButton"));
            yield return null;
            AssertPanel(controller, "_skirmishPanel", true);
            Assert.IsFalse(GetButton(controller, "_startOfflineButton").gameObject.activeSelf);
            Assert.IsTrue(GetButton(controller, "_hostOnlineButton").gameObject.activeSelf);
            Click(GetButton(controller, "_backFromSkirmishButton"));
            yield return null;
            AssertPanel(controller, "_skirmishModePanel", true);
        }

        [UnityTest]
        public IEnumerator CustomStartingResourcesAreVisibleOnlyWhenSelected()
        {
            yield return LoadMainMenu();
            Component controller = FindMenuController();
            Click(GetButton(controller, "_skirmishButton"));
            Click(GetButton(controller, "_offlineBotsButton"));
            yield return null;

            Component dropdown = GetField<Component>(controller, "_resourcesDropdown");
            Component input = GetField<Component>(controller, "_customResourcesInput");
            Assert.NotNull(dropdown);
            Assert.NotNull(input);
            Transform label = input.transform.parent.Find("CustomResourcesInputLabel");
            Assert.NotNull(label);
            IList presets = GetField<IList>(controller, "_startingResourcePresets");
            PropertyInfo value = dropdown.GetType().GetProperty("value");
            PropertyInfo text = input.GetType().GetProperty("text");
            PropertyInfo selected = controller.GetType().GetProperty("SelectedResources", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsFalse(input.gameObject.activeInHierarchy);
            Assert.IsFalse(label.gameObject.activeInHierarchy);
            Assert.AreEqual(presets[0], selected.GetValue(controller));

            value.SetValue(dropdown, presets.Count);
            yield return null;
            Assert.IsTrue(input.gameObject.activeInHierarchy);
            Assert.IsTrue(label.gameObject.activeInHierarchy);
            text.SetValue(input, "1750");
            Assert.AreEqual(1750, selected.GetValue(controller));

            value.SetValue(dropdown, 1);
            yield return null;
            Assert.IsFalse(input.gameObject.activeInHierarchy);
            Assert.IsFalse(label.gameObject.activeInHierarchy);
            Assert.AreEqual(presets[1], selected.GetValue(controller));
            value.SetValue(dropdown, presets.Count);
            Assert.AreEqual(1750, selected.GetValue(controller));
        }

        [UnityTest]
        public IEnumerator MapStartMarkerChangesActualLocalSpawnWithoutDuplicateSlots()
        {
            yield return LoadMainMenu();
            Component controller = FindMenuController();
            Click(GetButton(controller, "_skirmishButton"));
            Click(GetButton(controller, "_offlineBotsButton"));
            yield return null;

            Image preview = GetField<Image>(controller, "_mapPreviewImage");
            Button fourth = preview.transform.Find("StartPosition_4").GetComponent<Button>();
            Canvas.ForceUpdateCanvases();
            RectTransform markerRect = (RectTransform)fourth.transform;
            Assert.Greater(markerRect.rect.width, 0f);
            Assert.Greater(markerRect.rect.height, 0f);
            var canvas = preview.canvas;
            Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
                markerRect.TransformPoint(markerRect.rect.center));
            var pointer = new PointerEventData(EventSystem.current) { position = screenPoint, button = PointerEventData.InputButton.Left };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsTrue(hits.Count > 0 && hits[0].gameObject == fourth.gameObject, "The start marker must be clickable through the real UI.");
            ExecuteEvents.Execute(fourth.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            yield return null;
            MethodInfo build = controller.GetType().GetMethod("BuildConfig", BindingFlags.Instance | BindingFlags.NonPublic);
            object mode = Enum.Parse(build.GetParameters()[0].ParameterType, "OfflineBots");
            object config = build.Invoke(controller, new[] { mode });
            IList slots = (IList)config.GetType().GetProperty("Teams").GetValue(config);
            Assert.AreEqual(4, slots.Count);
            var spawns = new System.Collections.Generic.HashSet<int>();
            foreach (object slot in slots)
                Assert.IsTrue(spawns.Add((int)slot.GetType().GetProperty("SpawnSlotIndex").GetValue(slot)));
            Assert.AreEqual(3, slots[0].GetType().GetProperty("SpawnSlotIndex").GetValue(slots[0]));
            Assert.AreEqual(0, slots[3].GetType().GetProperty("SpawnSlotIndex").GetValue(slots[3]));

            // Вільний слот теж можна вибрати: він не створює зайвого бота.
            IList rows = GetField<IList>(controller, "_slotControllerDropdowns");
            var dropdownValue = rows[3].GetType().GetProperty("value");
            dropdownValue.SetValue(rows[3], 2);
            config = build.Invoke(controller, new[] { mode });
            slots = (IList)config.GetType().GetProperty("Teams").GetValue(config);
            Assert.AreEqual(3, slots.Count);
            Assert.AreEqual(3, slots[0].GetType().GetProperty("SpawnSlotIndex").GetValue(slots[0]));
            dropdownValue.SetValue(rows[3], 1);

            Click(GetButton(controller, "_startOfflineButton"));
            float deadline = Time.realtimeSinceStartup + 25f;
            while (SceneManager.GetActiveScene().name != MainSceneName && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(MainSceneName, SceneManager.GetActiveScene().name);
            for (int i = 0; i < 10; i++) yield return null;

            Type spawnerType = RequireType("Strategy.Core.MatchStartSpawner, Assembly-CSharp");
            Component spawner = GameObject.Find("Match Systems").GetComponent(spawnerType);
            IList bases = (IList)spawnerType.GetProperty("SpawnedBases").GetValue(spawner);
            Assert.AreEqual(4, bases.Count);
            Type pointType = RequireType("Strategy.Core.PlayerStartPoint, Assembly-CSharp");
            IList points = (IList)pointType.GetField("All").GetValue(null);
            foreach (Behaviour point in points)
            {
                if ((int)pointType.GetProperty("SlotIndex").GetValue(point) != 3) continue;
                Assert.Less(Vector3.Distance(((GameObject)bases[0]).transform.position, point.transform.position), 8f);
                yield break;
            }
            Assert.Fail("Selected start point was not found.");
        }

        [UnityTest]
        public IEnumerator ConfiguredMatchesUseChosenSlotsWithOpenSeats()
        {
            yield return LaunchWithOccupiedSlots("frontier_junction", new[] { 0, 2, 3 });
            yield return LaunchWithOccupiedSlots("frontier_junction", new[] { 0, 2 });
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator FrontierBarracksReleaseEveryBotsFirstSquad()
        {
            yield return LaunchWithOccupiedSlots("frontier_junction", new[] { 0, 1, 2, 3 });
            float speed = Time.timeScale, step = Time.maximumDeltaTime;
            try
            {
                Time.maximumDeltaTime = .1f;
                Time.timeScale = 8;
                yield return new WaitForSeconds(40);
                var production = RequireType("Strategy.Buildings.BuildingProduction, Assembly-CSharp");
                var combat = RequireType("Strategy.Units.UnitCombat, Assembly-CSharp");
                var team = RequireType("Strategy.Units.TeamComponent, Assembly-CSharp");
                var ready = new System.Collections.Generic.HashSet<object>();
                foreach (Component unit in (IList)combat.GetField("All").GetValue(null))
                    if (combat.GetProperty("Squad").GetValue(unit) != null)
                        ready.Add(combat.GetProperty("Team").GetValue(unit));
                foreach (Component factory in (IList)production.GetField("All").GetValue(null))
                {
                    var exit = GetField<Transform>(factory, "_unitExitPoint");
                    var side = team.GetProperty("Team").GetValue(factory.GetComponentInParent(team));
                    Assert.IsTrue(NavMesh.SamplePosition(exit.position, out _, 1.5f, NavMesh.AllAreas),
                        $"Вихід {side} поза NavMesh у точці {exit.position}");
                    Assert.IsTrue(ready.Contains(side), $"З казарми {side} не вийшов загін.");
                }
                Assert.AreEqual(3, ready.Count);

                var spawnerType = RequireType("Strategy.Core.MatchStartSpawner, Assembly-CSharp");
                var spawner = UnityEngine.Object.FindAnyObjectByType(spawnerType);
                var bases = (IList)spawnerType.GetProperty("SpawnedBases").GetValue(spawner);
                var home = ((GameObject)bases[0]).transform.position;
                // Пряма лінія перетинає штаб, повний маршрут має обійти його.
                Assert.IsTrue(NavMesh.SamplePosition(home - Vector3.right * 10, out var from, 3, NavMesh.AllAreas));
                Assert.IsTrue(NavMesh.SamplePosition(home + Vector3.right * 10, out var to, 3, NavMesh.AllAreas));
                Assert.IsTrue(NavMesh.Raycast(from.position, to.position, out _, NavMesh.AllAreas));
                var path = new NavMeshPath();
                Assert.IsTrue(NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path));
                Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status);
            }
            finally
            {
                Time.timeScale = speed;
                Time.maximumDeltaTime = step;
            }
            yield return LoadMainMenu();
        }

        [UnityTest, Timeout(900000), Explicit("Повний автономний матч чотирьох ботів через меню")]
        public IEnumerator FrontierFullMatchMedium()
        {
            yield return LaunchWithOccupiedSlots("frontier_junction", new[] { 0, 1, 2, 3 });
            Type Script(string name) => RequireType("Strategy." + name + ", Assembly-CSharp");
            object Read(object obj, string key) => obj.GetType().GetProperty(key).GetValue(obj);
            var director = UnityEngine.Object.FindAnyObjectByType(Script("AI.AiDirector"));
            var settings = Script("Core.MatchTeamSettings").GetProperty("Active").GetValue(null);
            var slots = (IList)Read(settings, "Teams");
            // Передаємо локальне місце боту лише в цій сцені, зберігаємо альянс та ідентифікатор.
            var slot = slots[0];
            slots[0] = Activator.CreateInstance(slot.GetType(), Read(slot, "Team"), Read(slot, "AllianceId"),
                Enum.Parse(Script("Core.TeamControllerKind"), "AI"), Read(slot, "PlayerId"));
            director.GetType().GetMethod("SpawnControllersForMatch").Invoke(director, null);
            var bots = (IList)Read(director, "Controllers");
            Assert.AreEqual(4, bots.Count);
            foreach (var bot in bots) Assert.AreEqual("Medium", Read(Read(bot, "Profile"), "Difficulty").ToString());

            var economy = Script("Core.ResourceManager").GetProperty("Instance").GetValue(null);
            var points = (IList)Script("Buildings.Outpost").GetProperty("All").GetValue(null);
            var units = (IList)Script("Units.UnitCombat").GetField("All").GetValue(null);
            var buildings = (IList)Script("Buildings.BuildingHealth").GetField("All").GetValue(null);
            var teamType = Script("Units.TeamComponent");
            var victory = UnityEngine.Object.FindAnyObjectByType(Script("Core.MatchVictorySystem"));
            var ended = victory.GetType().GetField("_isEnded", BindingFlags.NonPublic | BindingFlags.Instance);
            var start = Time.timeSinceLevelLoad;
            float scale = Time.timeScale, step = Time.maximumDeltaTime;
            float elapsed = 0, next = 0;
            try
            {
                Time.maximumDeltaTime = .1f;
                Time.timeScale = 8;
                while (elapsed < 3600)
                {
                    bool done = (bool)ended.GetValue(victory);
                    if (elapsed >= next || done)
                    {
                        next += 30;
                        foreach (var bot in bots)
                        {
                            var side = Read(bot, "Team");
                            var funds = economy.GetType().GetMethod("GetResource", new[] { side.GetType() }).Invoke(economy, new[] { side });
                            int held = 0, soldiers = 0, vehicles = 0;
                            string structures = "", orders = "";
                            foreach (var p in points) if (Equals(Read(p, "Owner"), side)) held++;
                            foreach (Component b in buildings)
                            {
                                var owner = b.GetComponentInParent(teamType);
                                if (owner && Equals(Read(owner, "Team"), side) && !(bool)Read(b, "IsDead"))
                                    structures += $" {b.name.Replace("(Clone)", "")}:{(float)Read(b, "CurrentHealth"):0}";
                            }
                            foreach (Component u in units)
                            {
                                if (!Equals(Read(u, "Team"), side) || (bool)Read(u, "IsDead")) continue;
                                var squad = Read(u, "Squad");
                                if (squad == null) vehicles++;
                                else
                                {
                                    soldiers++;
                                    if (!Equals(Read(squad, "Leader"), u)) continue;
                                }
                                if (orders.Length > 450) continue;
                                var pos = u.transform.position;
                                var nav = u.GetComponent<NavMeshAgent>();
                                var model = ((UnityEngine.Object)Read(u, "UnitData")).name;
                                orders += $" {(squad == null ? model : Read(squad, "Order"))}@{pos.x:0},{pos.z:0}";
                                if (nav && nav.isOnNavMesh && nav.hasPath) orders += $">{nav.destination.x:0},{nav.destination.z:0}";
                            }
                            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}",
                                $"[Frontier] {elapsed:0} {side} funds={funds} posts={held}/{points.Count} infantry={soldiers} vehicles={vehicles} {Read(bot, "LastDecision")} |{structures} |{orders}");
                        }
                    }
                    if (done) break;
                    yield return null;
                    elapsed = Time.timeSinceLevelLoad - start;
                }
                Assert.IsTrue((bool)ended.GetValue(victory), "Матч не завершився за годину ігрового часу.");
                var panel = UnityEngine.Object.FindAnyObjectByType(Script("UI.MatchResultPanelUI"));
                if (panel && GetField<Component>(panel, "_titleText") is { } title)
                    Debug.Log($"[FrontierResult] {elapsed:0} {Read(title, "text")}");
            }
            finally
            {
                Time.timeScale = scale;
                Time.maximumDeltaTime = step;
            }
            yield return LoadMainMenu();
        }

        [UnityTest]
        public IEnumerator FrontierMediumAlliesChooseDifferentFreePoints()
        {
            yield return LaunchWithOccupiedSlots("frontier_junction", new[] { 0, 1, 2, 3 });
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (var child in root.GetComponentsInChildren<Transform>(true))
                    Assert.AreNotEqual("AiDebugPanel", child.name, "Battle HUD must not contain the obsolete debug panel.");
            yield return new WaitForSeconds(2f);
            var ai = RequireType(AiControllerTypeName);
            var bots = (IList)RequireType("Strategy.AI.AiDirector, Assembly-CSharp").GetProperty("Controllers")
                .GetValue(UnityEngine.Object.FindAnyObjectByType(RequireType("Strategy.AI.AiDirector, Assembly-CSharp")));
            Assert.AreEqual(3, bots.Count);
            object Read(object obj, string property) => obj.GetType().GetProperty(property).GetValue(obj);
            object first = null, second = null;
            foreach (var bot in bots)
            {
                Assert.AreEqual("Medium", Read(Read(bot, "Profile"), "Difficulty").ToString());
                Assert.IsNotNull(Read(bot, "LastDecision"), Read(bot, "Team").ToString());
                if (Read(bot, "Team").ToString() == "Enemy") first = bot;
                if (Read(bot, "Team").ToString() == "Team4") second = bot;
            }
            Assert.NotNull(first);
            Assert.NotNull(second);
            // Обом союзникам даємо однакову початкову відстань до нейтрального прапора.
            var points = (IList)RequireType("Strategy.Buildings.Outpost, Assembly-CSharp").GetProperty("All").GetValue(null);
            var position = ((Component)points[0]).transform.position;
            Assert.IsTrue(NavMesh.SamplePosition(position, out var start, 15f, NavMesh.AllAreas));
            var combat = RequireType("Strategy.Units.UnitCombat, Assembly-CSharp");
            var team = RequireType("Strategy.Units.TeamComponent, Assembly-CSharp");
            var squad = RequireType("Strategy.Units.SquadController, Assembly-CSharp");
            UnityEngine.Object Data(string name) => UnityEditor.AssetDatabase.LoadMainAssetAtPath($"Assets/Balance/{name}.asset");
            object SpawnSquad(object bot)
            {
                string[] names = { "Orion", "Orion", "Iris", "Vega", "Bastion" };
                var roster = Array.CreateInstance(combat, names.Length);
                for (int i = 0; i < names.Length; i++)
                {
                    var prefab = (GameObject)Read(Data(names[i]), "Prefab");
                    var actor = UnityEngine.Object.Instantiate(prefab, start.position, Quaternion.identity);
                    team.GetMethod("SetTeam").Invoke(actor.GetComponent(team), new[] { Read(bot, "Team") });
                    roster.SetValue(actor.GetComponent(combat), i);
                }
                return squad.GetMethod("Form").Invoke(null, new object[] { Data("Generalist"), roster });
            }
            var left = SpawnSquad(first);
            var right = SpawnSquad(second);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            // This fixture tests allied capture reservations, not exploration. Reveal the
            // neutral points after spawning squads so AI issues actual capture orders.
            var fog = RequireType("Strategy.Maps.FogOfWar, Assembly-CSharp");
            var fogInstance = fog.GetProperty("Active").GetValue(null);
            Assert.IsNotNull(fogInstance);
            fog.GetMethod("Refresh").Invoke(fogInstance, null);
            var reveal = fog.GetMethod("Reveal", flags);
            foreach (Component point in points)
            {
                reveal.Invoke(fogInstance, new object[] { Read(first, "Team"), point.transform.position, 5f });
                reveal.Invoke(fogInstance, new object[] { Read(second, "Team"), point.transform.position, 5f });
            }
            var refresh = ai.GetMethod("RefreshWorldState", flags);
            var capture = ai.GetMethod("TryCaptureOutpost", flags);
            refresh.Invoke(first, null);
            refresh.Invoke(second, null);
            Assert.AreSame(GetField<Component>(first, "_captureTarget"), GetField<Component>(second, "_captureTarget"));
            Assert.IsTrue((bool)capture.Invoke(first, new object[] { 3f }));
            refresh.Invoke(second, null);
            Assert.IsTrue((bool)capture.Invoke(second, new object[] { 3f }));
            Assert.AreNotSame(Read(left, "Zone"), Read(right, "Zone"));
            Assert.AreEqual("Capture", Read(left, "Order").ToString());
            Assert.AreEqual("Capture", Read(right, "Order").ToString());
            var abandoned = GetField<Component>(first, "_captureTarget");
            Assert.IsTrue((bool)squad.GetMethod("Hold").Invoke(left, null));
            refresh.Invoke(first, null);
            var replacement = GetField<Component>(first, "_captureTarget");
            Assert.IsNotNull(replacement);
            Assert.AreNotSame(abandoned, replacement);
            Assert.AreNotSame(GetField<Component>(second, "_captureTarget"), replacement);
            yield return LoadMainMenu();
        }
#endif

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator FrontierVehiclesBypassNarrowPassageWhileInfantryCanCrawlThrough()
        {
            yield return LaunchWithOccupiedSlots("frontier_junction", new[]{0,1,2,3});
            NavMeshAgent Place(string id, Vector3 position)
            {
                var data = UnityEditor.AssetDatabase.LoadMainAssetAtPath($"Assets/Balance/{id}.asset");
                var prefab = (GameObject)data.GetType().GetProperty("Prefab").GetValue(data);
                Assert.IsTrue(NavMesh.SamplePosition(position, out var hit, 2f, NavMesh.AllAreas));
                var unit = UnityEngine.Object.Instantiate(prefab, hit.position, Quaternion.identity);
                return unit.GetComponent<NavMeshAgent>();
            }

            // Між вежею та залом є прохід завширшки 3,2 м. У матчі два танки
            // тут понад пів хвилини намагалися обійти один одного.
            var throat = new Vector3(64.5f,0,-20.6f);
            var first = Place("MeadleTank",new Vector3(60,0,-16));
            var second = Place("MeadleTank",new Vector3(67,0,-10));
            var foot = Place("Iris",new Vector3(64.5f,0,-18));
            Assert.IsFalse(NavMesh.SamplePosition(throat,out _,.25f,first.areaMask));
            Assert.IsTrue(NavMesh.SamplePosition(throat,out var through,.25f,foot.areaMask));
            var gear = foot.GetComponent(RequireType("Strategy.Units.InfantryLoadout, Assembly-CSharp"));
            gear.GetType().GetMethod("RestorePressure",BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(gear,new object[]{1f,1.5f});
            // Наказ має дійти до UnitCombat, щоб автоматична атака не скасувала рух.
            var command = RequireType("Strategy.Core.PlayerCommand, Assembly-CSharp").GetMethod("MoveUnits");
            var execute = RequireType("Strategy.Core.PlayerCommandExecutor, Assembly-CSharp").GetMethod("Execute");
            var local = RequireType("Strategy.Core.LocalPlayerContext, Assembly-CSharp").GetProperty("LocalTeam").GetValue(null);
            void Move(NavMeshAgent agent, Vector3 destination)
            {
                var move = command.Invoke(null,new object[]{local,0,new[]{agent.gameObject},destination});
                Assert.IsTrue((bool)execute.Invoke(null,new[]{move}));
            }
            Move(foot,through.position);
            var goal = new Vector3(62.48f,0,-25.63f);
            var otherGoal = new Vector3(68.8f,0,-26.1f);
            Move(first,goal);
            Move(second,otherGoal);
            float start = Time.time, scale = Time.timeScale;
            bool crawling = false, crossed = false;
            try
            {
                Time.timeScale = 3;
                float arrival = -1f, otherArrival = -1f;
                var posture = gear.GetType().GetProperty("Posture");
                while (Time.time-start < 20f)
                {
                    yield return null;
                    crawling |= posture.GetValue(gear).ToString()=="Crawling";
                    crossed |= Vector3.Distance(foot.transform.position,through.position)<.65f;
                    // Після прибуття перша машина може звільнити дорогу другій.
                    // Обидві мають самостійно дістатись цілі за відведений час.
                    if (arrival < 0 && Vector3.Distance(first.transform.position,goal) < 2.4f)
                        arrival = Time.time-start;
                    if (otherArrival < 0 && Vector3.Distance(second.transform.position,otherGoal) < 2.4f)
                        otherArrival = Time.time-start;
                    if (crossed && arrival >= 0 && otherArrival >= 0) break;
                }
                Assert.IsTrue(crawling && crossed, $"Crawling={crawling} crossed={crossed}");
                Assert.GreaterOrEqual(arrival,0f,$"First tank stopped at {first.transform.position}");
                Assert.GreaterOrEqual(otherArrival,0f,$"Second tank stopped at {second.transform.position}");
                Debug.Log($"[Passage] Arrival times {arrival:F1}s and {otherArrival:F1}s. Infantry crawled through.");
            }
            finally { Time.timeScale = scale; }
            yield return LoadMainMenu();
        }
#endif

        [UnityTest]
        public IEnumerator FieldRainStaysInWorldSpaceWhenCameraMoves()
        {
            yield return LaunchWithOccupiedSlots("mechanics_range",new[]{0,1});
            if(!SystemInfo.supportsComputeShaders)Assert.Ignore("GPU effect requires a graphics device.");
            var camera=UnityEngine.Camera.main;
            Assert.NotNull(camera);
            Type fieldType=RequireType("Strategy.Presentation.FieldEffects, Assembly-CSharp");
            var field=camera.GetComponent(fieldType);
            Assert.NotNull(field);
            Type rainType=RequireType("Strategy.Weather.Rain, Assembly-CSharp");
            var rain=(Component)UnityEngine.Object.FindAnyObjectByType(rainType);
            Assert.NotNull(rain);
            var renderer=(MeshRenderer)fieldType.GetField("_worldRain",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(field);
            Assert.NotNull(renderer);
            Assert.IsNull(renderer.transform.parent,"Rain must not be attached to the camera.");
            Assert.IsFalse(renderer.enabled,"Rain draw call should be disabled while dry.");

            var controller=camera.GetComponent(RequireType("Strategy.Camera.CameraController, Assembly-CSharp")) as Behaviour;
            bool wasEnabled=controller && controller.enabled;
            if(controller)controller.enabled=false;
            var previous=camera.transform.position;
            var rotation=camera.transform.rotation;
            float fov=camera.fieldOfView;
            var apply=rainType.GetMethod("Apply");
            var block=new MaterialPropertyBlock();
            try
            {
                apply.Invoke(rain,new object[]{1f});
                yield return null;
                yield return null;
                Assert.IsTrue(renderer.enabled);
                var worldBounds=renderer.bounds;
                var rainPosition=renderer.transform.position;
                var rainRotation=renderer.transform.rotation;
                var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                Assert.NotNull(mesh);
                Assert.LessOrEqual(mesh.vertexCount,8192*8);
                Assert.Greater(mesh.vertexCount,0);
                renderer.GetPropertyBlock(block);
                var grid=block.GetVector("_RainGrid");
                var layer=block.GetVector("_RainLayer");
                Assert.Greater(grid.z,0f);
                Assert.Greater(layer.y,0f);
                Assert.AreEqual(1f,block.GetFloat("_Rain"),.001f);
                camera.transform.SetPositionAndRotation(previous+new Vector3(32,7,-24),Quaternion.Euler(51,90,0));
                camera.fieldOfView=35f;
                yield return null;
                yield return null;
                renderer.GetPropertyBlock(block);
                Assert.AreEqual(rainPosition,renderer.transform.position);
                Assert.AreEqual(rainRotation,renderer.transform.rotation);
                Assert.AreEqual(worldBounds,renderer.bounds);
                Assert.AreSame(mesh,renderer.GetComponent<MeshFilter>().sharedMesh);
                Assert.AreEqual(grid,block.GetVector("_RainGrid"));
                Assert.AreEqual(layer,block.GetVector("_RainLayer"));
                apply.Invoke(rain,new object[]{.25f});
                yield return null;
                yield return null;
                renderer.GetPropertyBlock(block);
                Assert.AreEqual(.25f,block.GetFloat("_Rain"),.001f);
                apply.Invoke(rain,new object[]{0f});
                yield return null;
                yield return null;
                Assert.IsFalse(renderer.enabled);
            }
            finally
            {
                camera.transform.SetPositionAndRotation(previous,rotation);
                camera.fieldOfView=fov;
                if(controller)controller.enabled=wasEnabled;
                apply.Invoke(rain,new object[]{0f});
            }
        }

        [UnityTest]
        public IEnumerator FieldRainAndCraterRemainReadable()
        {
            yield return LaunchWithOccupiedSlots("mechanics_range", new[]{0,1});
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("GPU effect requires a graphics device.");
            var camera=UnityEngine.Camera.main;
            Assert.NotNull(camera);
            Type fieldType=RequireType("Strategy.Presentation.FieldEffects, Assembly-CSharp");
            Component field=camera.GetComponent(fieldType);
            Assert.NotNull(field);
            Type rainType=RequireType("Strategy.Weather.Rain, Assembly-CSharp");
            Component rain=(Component)UnityEngine.Object.FindAnyObjectByType(rainType);
            Assert.NotNull(rain);
            Type units=RequireType("Strategy.Units.UnitCombat, Assembly-CSharp");
            Component infantry=null;
            foreach(Component unit in (IList)units.GetField("All").GetValue(null))
            {
                if(unit && units.GetProperty("Team").GetValue(unit).ToString()=="Player") { infantry=unit; break; }
            }
            Assert.NotNull(infantry);
            Vector3 center=infantry.transform.position;
            Assert.IsTrue(Physics.Raycast(center+Vector3.up*6+Vector3.right*2,Vector3.down,out var hit,12,LayerMask.GetMask("Ground")));
            var controller=camera.GetComponent(RequireType("Strategy.Camera.CameraController, Assembly-CSharp")) as Behaviour;
            bool wasEnabled=controller && controller.enabled;
            if(controller)controller.enabled=false;
            var previous=camera.transform.position;
            var rotation=camera.transform.rotation;
            try
            {
                camera.transform.rotation=Quaternion.Euler(48,0,0);
                camera.transform.position=hit.point-camera.transform.forward*16;
                rainType.GetMethod("Apply").Invoke(rain,new object[]{1f});
                Assert.LessOrEqual(RenderSettings.fogDensity,.007f);
                Type fogType=RequireType("Strategy.Maps.FogOfWar, Assembly-CSharp");
                Component fog=(Component)fogType.GetProperty("Active").GetValue(null);
                Assert.NotNull(fog);
                fogType.GetMethod("Refresh").Invoke(fog,null);
                object local=RequireType("Strategy.Core.LocalPlayerContext, Assembly-CSharp").GetProperty("LocalTeam").GetValue(null);
                Assert.IsTrue((bool)fogType.GetMethod("CanSee").Invoke(null,new[]{local,(object)hit.point}),"The test's impact point must be in local vision.");
                Assert.NotNull(fieldType.GetField("_buffer",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(field),"GPU effects are initialized.");
                var terrainType=RequireType("Strategy.Maps.BattlefieldTerrain, Assembly-CSharp");
                var terrain=(Component)terrainType.GetProperty("Active").GetValue(null);
                Assert.NotNull(terrain);
                var strike=terrainType.GetMethod("CanStrike");
                bool made=false;
                Vector3 site=default;
                for (int radius=3; radius<=17 && !made; radius+=2)
                for (int angle=0; angle<360 && !made; angle+=30)
                {
                    Vector3 candidate=center+Quaternion.Euler(0,angle,0)*Vector3.right*radius;
                    if(!Physics.Raycast(candidate+Vector3.up*6,Vector3.down,out var soil,12,LayerMask.GetMask("Ground")) ||
                        soil.collider.gameObject!=terrain.gameObject) continue;
                    site=soil.point;
                    made=(bool)strike.Invoke(terrain,new object[]{site,true});
                }
                Assert.IsTrue(made,"No deformable soil near the squad");
                camera.transform.position=site-camera.transform.forward*13;
                var projectile=RequireType("Strategy.Units.ArtilleryProjectile, Assembly-CSharp");
                var origin=site+Vector3.up*4;
                var shell=projectile.GetMethod("Create").Invoke(null,new object[]{origin});
                projectile.GetMethod("Initialize").Invoke(shell,new object[]{
                    origin,site,1f,.12f,null,null,null,false,0f,.25f,1f,1f,1f,1f});
                yield return new WaitForSeconds(.65f);
                var ground=terrain.GetComponent<MeshCollider>();
                Assert.IsTrue(ground.Raycast(new Ray(site+Vector3.up*3,Vector3.down),out var bowl,6));
                Assert.Less(bowl.point.y,site.y-.29f);
                Assert.AreSame(ground.sharedMesh,terrain.GetComponent<MeshFilter>().sharedMesh);
                var sites=new System.Collections.Generic.List<Vector4>();
                terrainType.GetMethod("Capture").Invoke(terrain,new object[]{sites});
                Assert.IsNotEmpty(sites);
                terrainType.GetMethod("Restore").Invoke(terrain,new object[]{null});
                terrainType.GetMethod("Restore").Invoke(terrain,new object[]{sites});
                yield return new WaitForSeconds(1.5f);
                Assert.IsTrue(ground.Raycast(new Ray(site+Vector3.up*3,Vector3.down),out var restored,6));
                Assert.AreEqual(bowl.point.y,restored.point.y,.02f);
                Assert.IsTrue(NavMesh.SamplePosition(restored.point,out var nav,.4f,NavMesh.AllAreas));
                var cover=RequireType("Strategy.Buildings.BattlefieldCover, Assembly-CSharp");
                Assert.AreEqual("Light",cover.GetMethod("At",BindingFlags.Static|BindingFlags.NonPublic)
                    .Invoke(null,new object[]{restored.point,null}).ToString());
                var directory=Path.Combine(Application.dataPath,"..","Logs");
                var originalTarget=camera.targetTexture;
                var originalActive=RenderTexture.active;
                var frame=RenderTexture.GetTemporary(1280,720,24,RenderTextureFormat.ARGB32);
                var picture=new Texture2D(1280,720,TextureFormat.RGB24,false);
                try
                {
                    camera.targetTexture=frame;
                    camera.Render();
                    RenderTexture.active=frame;
                    picture.ReadPixels(new Rect(0,0,1280,720),0,0);
                    picture.Apply();
                    File.WriteAllBytes(Path.Combine(directory,"WeatherAndCrater.png"),picture.EncodeToPNG());
                }
                finally
                {
                    camera.targetTexture=originalTarget;
                    RenderTexture.active=originalActive;
                    RenderTexture.ReleaseTemporary(frame);
                    UnityEngine.Object.Destroy(picture);
                }
                yield return null;
                yield return null;
            }
            finally
            {
                camera.transform.SetPositionAndRotation(previous,rotation);
                if(controller)controller.enabled=wasEnabled;
                rainType.GetMethod("Apply").Invoke(rain,new object[]{0f});
            }
        }

        [UnityTest]
        public IEnumerator TeamMapsAndMechanicsRangeLaunch()
        {
            yield return LaunchWithOccupiedSlots("frontier_junction", new[]{0,1,2,3});
            yield return LaunchWithOccupiedSlots("iron_basin", new[]{0,1,2,3,4,5});
            yield return LaunchWithOccupiedSlots("meridian_expanse", new[]{0,1,2,3,4,5,6,7});
            yield return LaunchWithOccupiedSlots("mechanics_range", new[]{0,1});
            Assert.GreaterOrEqual(CountStaticList("Strategy.Units.UnitCombat, Assembly-CSharp", "All"), 23);
            Assert.GreaterOrEqual(CountStaticList(BuildingHealthTypeName, "All"), 6);
            Type type=RequireType("Strategy.Buildings.BattlefieldInterior, Assembly-CSharp");
            IList interiors=(IList)type.GetField("All").GetValue(null);
            Assert.GreaterOrEqual(interiors.Count,2);
            var building=(Component)interiors[0];
            Assert.GreaterOrEqual((int)type.GetProperty("Capacity").GetValue(building),5);
            Vector3 inside=(Vector3)type.GetMethod("Slot").Invoke(building,new object[]{0});
            Vector3 outside=(Vector3)type.GetMethod("Exterior").Invoke(building,new object[]{0});
            yield return new WaitForSeconds(.65f);
            Assert.IsTrue(NavMesh.SamplePosition(inside,out var inner,2f,NavMesh.AllAreas));
            Assert.IsTrue(NavMesh.SamplePosition(outside,out var outer,2f,NavMesh.AllAreas));
            var path=new NavMeshPath();
            Assert.IsTrue(NavMesh.CalculatePath(outer.position,inner.position,NavMesh.AllAreas,path));
            Assert.AreEqual(NavMeshPathStatus.PathComplete,path.status);
            int area = NavMesh.GetAreaFromName("InfantryInterior");
            Assert.Greater(area, 0);
            int vehicles = NavMesh.AllAreas & ~(1 << area);
            Assert.IsFalse(NavMesh.SamplePosition(inner.position,out _,.15f,vehicles));
            type.GetMethod("TakeDamage").Invoke(building,new object[]{1000f});
            Assert.IsTrue((bool)type.GetProperty("IsDestroyed").GetValue(building));
            Assert.IsTrue(building.transform.Find("DestroyedVisual").gameObject.activeSelf);
            yield return new WaitForSeconds(2.5f);
            Assert.IsTrue(NavMesh.SamplePosition(inner.position,out _,.35f,vehicles));
        }

        [UnityTest]
        public IEnumerator DefenseShelterBuildsThroughRealMatchAndHasReachableSlots()
        {
            yield return LaunchWithOccupiedSlots("mechanics_range",new[]{0,1});
            var registry=Resources.Load("GameAssetRegistry");
            Assert.NotNull(registry);
            var buildingData=registry.GetType().GetMethod("GetBuilding").Invoke(registry,new object[]{"InfantryShelter"});
            Assert.NotNull(buildingData);
            Type teamType=RequireType("Strategy.Units.TeamType, Assembly-CSharp");
            object player=Enum.Parse(teamType,"Player");
            Type centersType=RequireType("Strategy.Buildings.ConstructionCenter, Assembly-CSharp");
            var centers=(IList)centersType.GetField("All").GetValue(null);
            Component center=null;
            foreach(Component c in centers)
                if(c && (bool)centersType.GetMethod("BelongsToTeam").Invoke(c,new[]{player})){center=c;break;}
            Assert.NotNull(center);
            Type occupancyType=RequireType("Strategy.Buildings.BuildingGridOccupancy, Assembly-CSharp");
            var occupancy=center.GetComponentInParent(occupancyType);
            Assert.NotNull(occupancy);
            object grid=occupancyType.GetProperty("GridConfig").GetValue(occupancy);
            Assert.NotNull(grid);
            Type commandType=RequireType("Strategy.Core.PlayerCommand, Assembly-CSharp");
            var command=commandType.GetMethod("BuildStructure").Invoke(null,new object[]{player,0,buildingData,center.transform.position+Vector3.right*13f});
            Type executor=RequireType("Strategy.Buildings.BuildingCommandExecutor, Assembly-CSharp");
            LayerMask mask=LayerMask.GetMask("Building","Obstacle","PlayerUnit","EnemyUnit");
            object[] args={command,grid,mask,8,null};
            Assert.IsTrue((bool)executor.GetMethod("TryExecuteBuildStructure").Invoke(null,args),"Registered shelter can be built in the real match.");
            var shelter=(GameObject)args[4];
            Assert.NotNull(shelter);
            Type stateType=RequireType("Strategy.Buildings.BuildingConstructionState, Assembly-CSharp");
            var state=shelter.GetComponent(stateType);
            Assert.IsTrue((bool)stateType.GetProperty("IsUnderConstruction").GetValue(state));
            stateType.GetMethod("CompleteImmediately").Invoke(state,null);
            yield return new WaitForSeconds(.6f);
            Type interiorType=RequireType("Strategy.Buildings.BattlefieldInterior, Assembly-CSharp");
            var interior=shelter.GetComponent(interiorType);
            var exterior=(Vector3)interiorType.GetMethod("Exterior").Invoke(interior,new object[]{0});
            Assert.IsTrue(NavMesh.SamplePosition(exterior,out var outsideHit,2f,NavMesh.AllAreas));
            var path=new NavMeshPath();
            for(int i=0;i<10;i++)
            {
                Vector3 slot=(Vector3)interiorType.GetMethod("Slot").Invoke(interior,new object[]{i});
                Assert.IsTrue(NavMesh.SamplePosition(slot,out var hit,.8f,NavMesh.AllAreas),"Slot "+i);
                Assert.IsTrue(NavMesh.CalculatePath(outsideHit.position,hit.position,NavMesh.AllAreas,path));
                Assert.AreEqual(NavMeshPathStatus.PathComplete,path.status,"Reachable slot "+i);
            }
        }

        [UnityTest]
        public IEnumerator MechanicsRangeSupportsWindowCoverAndInteriorOrders()
        {
            yield return LaunchWithOccupiedSlots("mechanics_range",new[]{0,1});
            Type interiorType=RequireType("Strategy.Buildings.BattlefieldInterior, Assembly-CSharp");
            IList interiors=(IList)interiorType.GetField("All").GetValue(null);
            Assert.GreaterOrEqual(interiors.Count,2);
            var building=(Component)interiors[0];
            Vector3 slot=(Vector3)interiorType.GetMethod("Slot").Invoke(building,new object[]{0});
            Vector3 local=building.transform.InverseTransformPoint(slot);
            Vector3 outward=building.transform.right*Mathf.Sign(local.x);
            Vector3 from=slot+Vector3.up*1.25f;
            Physics.SyncTransforms();
            Assert.IsFalse(Physics.Linecast(from,from+outward*5f,LayerMask.GetMask("Obstacle"),QueryTriggerInteraction.Ignore),"Window firing space is open.");
            Type coverType=RequireType("Strategy.Buildings.BattlefieldCover, Assembly-CSharp");
            Assert.Greater(CountActiveComponents(coverType.AssemblyQualifiedName),0);
            Type unitType=RequireType("Strategy.Units.UnitCombat, Assembly-CSharp");
            IList units=(IList)unitType.GetField("All").GetValue(null);
            object squad=null;
            foreach(Component unit in units)
            {
                var candidate=unitType.GetProperty("Squad").GetValue(unit);
                if(candidate!=null && unitType.GetProperty("Team").GetValue(unit).ToString()=="Player") { squad=candidate; break; }
            }
            Assert.NotNull(squad);
            object center=interiorType.GetProperty("Center").GetValue(building);
            Assert.IsTrue((bool)squad.GetType().GetMethod("Move").Invoke(squad,new[] { center,(object)true }));
            Array members=(Array)squad.GetType().GetProperty("Members").GetValue(squad);
            bool assigned=false;
            foreach(Component member in members)
            {
                if(member==null)continue;
                var position=unitType.GetProperty("SlotDestination",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(member);
                if((bool)interiorType.GetMethod("Contains").Invoke(building,new[]{position})) assigned=true;
            }
            Assert.IsTrue(assigned,"At least one member has an interior slot destination.");

            // Перевіряємо не лише відкритий проріз, а й реальне ігрове влучання назовні.
            var registry=Resources.Load("GameAssetRegistry");
            Assert.NotNull(registry);
            var profile=registry.GetType().GetMethod("GetUnit").Invoke(registry,new object[]{"rifle_iris"});
            var prefab=(GameObject)profile.GetType().GetProperty("Prefab").GetValue(profile);
            Assert.IsTrue(NavMesh.SamplePosition(slot,out var insideHit,1.5f,NavMesh.AllAreas));
            Assert.IsTrue(NavMesh.SamplePosition(slot+outward*5f,out var outsideHit,2f,NavMesh.AllAreas));
            GameObject shooter=UnityEngine.Object.Instantiate(prefab,insideHit.position,Quaternion.LookRotation(outward));
            GameObject target=UnityEngine.Object.Instantiate(prefab,outsideHit.position,Quaternion.LookRotation(-outward));
            try
            {
                Type teamType=RequireType("Strategy.Units.TeamComponent, Assembly-CSharp");
                Component team=target.GetComponent(teamType);
                var enumType=teamType.GetProperty("Team").PropertyType;
                teamType.GetMethod("SetTeam").Invoke(team,new[]{Enum.Parse(enumType,"Enemy")});
                Component attacker=shooter.GetComponent(unitType), victim=target.GetComponent(unitType);
                float initial=(float)unitType.GetProperty("CurrentHealth").GetValue(victim);
                unitType.GetMethod("SetManualAttackTarget").Invoke(attacker,new object[]{target.transform});
                float deadline=Time.time+4f;
                while (victim!=null && (float)unitType.GetProperty("CurrentHealth").GetValue(victim)>=initial && Time.time<deadline)
                    yield return null;
                Assert.Less((float)unitType.GetProperty("CurrentHealth").GetValue(victim),initial,"A game shot from the window hits the outside target.");
            }
            finally
            {
                if(shooter!=null)UnityEngine.Object.Destroy(shooter);
                if(target!=null)UnityEngine.Object.Destroy(target);
            }
        }

        private static IEnumerator LaunchWithOccupiedSlots(string mapId, int[] occupied)
        {
            yield return LoadMainMenu();
            Component controller = FindMenuController();
            Click(GetButton(controller, "_skirmishButton"));
            Click(GetButton(controller, "_offlineBotsButton"));
            yield return null;

            IList maps = GetField<IList>(controller, "_visibleMaps");
            int index = -1;
            for (int i = 0; i < maps.Count; i++)
                if ((string)maps[i].GetType().GetProperty("MapId").GetValue(maps[i]) == mapId)
                    index = i;
            Assert.GreaterOrEqual(index, 0, mapId);
            var map = maps[index];
            string scenePath = (string)map.GetType().GetProperty("ScenePath").GetValue(map);
            int maxPlayers = (int)map.GetType().GetProperty("MaxPlayers").GetValue(map);
            Click((Button)GetField<IList>(controller, "_mapButtons")[index]);
            IList rows = GetField<IList>(controller, "_slotControllerDropdowns");
            for (int i = 1; i < maxPlayers; i++)
            {
                var value=rows[i].GetType().GetProperty("value");
                if(occupied.Length==maxPlayers && (mapId=="iron_basin" || mapId=="meridian_expanse" || mapId=="frontier_junction"))
                    Assert.AreEqual(1,value.GetValue(rows[i]),"Default bot slot "+i);
                value.SetValue(rows[i], Array.IndexOf(occupied, i) >= 0 ? 1 : 2);
            }
            yield return null;
            Click(GetButton(controller, "_startOfflineButton"));

            float deadline = Time.realtimeSinceStartup + 25f;
            while (SceneManager.GetActiveScene().path != scenePath && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(scenePath, SceneManager.GetActiveScene().path);
            for (int i = 0; i < 10; i++) yield return null;

            Type spawnerType = RequireType("Strategy.Core.MatchStartSpawner, Assembly-CSharp");
            Component spawner = GameObject.Find("Match Systems").GetComponent(spawnerType);
            Assert.NotNull(spawner);
            IList bases = (IList)spawnerType.GetProperty("SpawnedBases").GetValue(spawner);
            Assert.AreEqual(occupied.Length, bases.Count);
            Type startType = RequireType("Strategy.Core.PlayerStartPoint, Assembly-CSharp");
            IList points = (IList)startType.GetField("All").GetValue(null);
            int[] actual = new int[bases.Count];
            for (int i = 0; i < bases.Count; i++)
            {
                float best = float.PositiveInfinity;
                foreach (Behaviour point in points)
                {
                    if (point == null || !point.isActiveAndEnabled) continue;
                    float distance = (((GameObject)bases[i]).transform.position - point.transform.position).sqrMagnitude;
                    if (distance >= best) continue;
                    best = distance;
                    actual[i] = (int)startType.GetProperty("SlotIndex").GetValue(point);
                }
                Assert.Less(best, 300f);
            }
            CollectionAssert.AreEquivalent(occupied, actual);
            object config = RequireType(MatchLaunchContextTypeName).GetProperty("CurrentConfig").GetValue(null);
            string expected=occupied.Length switch { 8=>"FourVsFour",6=>"ThreeVsThree",4=>"TwoVsTwo",3=>"ThreePlayer",_=>"OneVsOne" };
            Assert.AreEqual(expected,config.GetType().GetProperty("TeamMode").GetValue(config).ToString());
            if(occupied.Length>=4)
            {
                IList teams=(IList)config.GetType().GetProperty("Teams").GetValue(config);
                for(int i=0;i<teams.Count;i++) Assert.AreEqual(i%2+1,teams[i].GetType().GetProperty("AllianceId").GetValue(teams[i]));
            }
        }


        [UnityTest]
        public IEnumerator FrontierFogBootsAndUsesSharedVisionOnMinimap()
        {
            yield return LaunchWithOccupiedSlots("frontier_junction", new[] { 0, 1, 2, 3 });
            var type = RequireType("Strategy.Maps.FogOfWar, Assembly-CSharp");
            var fog = (Component)type.GetProperty("Active").GetValue(null);
            Assert.NotNull(fog);
            type.GetMethod("Refresh").Invoke(fog, null);
            var overlay = fog.GetComponent<MeshRenderer>();
            Assert.NotNull(overlay);
            Assert.IsTrue(overlay.sharedMaterial.shader.isSupported);
            Assert.NotNull(overlay.sharedMaterial.mainTexture);
            var mapCamera = GameObject.Find("MinimapCamera").GetComponent<Camera>();
            Assert.IsTrue((mapCamera.cullingMask & (1 << fog.gameObject.layer)) != 0);
            var teamType = RequireType("Strategy.Units.TeamComponent, Assembly-CSharp");
            var local = RequireType("Strategy.Core.LocalPlayerContext, Assembly-CSharp").GetProperty("LocalTeam").GetValue(null);
            var relations = RequireType("Strategy.Core.TeamRelations, Assembly-CSharp");
            var all = (IList)RequireType(BuildingHealthTypeName).GetField("All").GetValue(null);
            int visibleAllies = 0, hiddenEnemies = 0;
            foreach (Component building in all)
            {
                var team = building.GetComponentInParent(teamType);
                if (!team) continue;
                var side = teamType.GetProperty("Team").GetValue(team);
                bool allied = (bool)relations.GetMethod("AreAllied").Invoke(null, new[] { local, side });
                bool visible = (bool)type.GetMethod("CanSee").Invoke(null, new[] { local, (object)building.transform.position });
                if (allied && visible) visibleAllies++;
                if (!allied && !visible)
                {
                    var renderers = building.GetComponentsInChildren<Renderer>(true);
                    foreach (var renderer in renderers) Assert.IsTrue(renderer.forceRenderingOff);
                    hiddenEnemies++;
                }
            }
            Assert.GreaterOrEqual(visibleAllies, 2);
            Assert.GreaterOrEqual(hiddenEnemies, 1);
        }

        [UnityTest]
        public IEnumerator OfflineBotSkirmishLaunchesFromMenuAndSpawnsMatch()
        {
            yield return LoadMainMenu();

            Component controller = FindMenuController();
            Click(GetButton(controller, "_skirmishButton"));
            yield return null;
            Click(GetButton(controller, "_offlineBotsButton"));
            yield return null;
            Click(GetButton(controller, "_startOfflineButton"));

            float deadline = Time.realtimeSinceStartup + 25f;
            while (SceneManager.GetActiveScene().name != MainSceneName && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.AreEqual(MainSceneName, SceneManager.GetActiveScene().name);

            for (int i = 0; i < 30; i++)
                yield return null;

            Assert.GreaterOrEqual(CountStaticList(BuildingHealthTypeName, "All"), 2, "A 2v2 bot match should spawn at least two starting bases.");
            Assert.GreaterOrEqual(CountActiveComponents(AiControllerTypeName), 1, "A bot match should create at least one AI controller.");
        }

        [UnityTest, Explicit("Тривалий сценарій з реальним плануванням AI і навігацією до прапора")]
        public IEnumerator BotProducesInfantryAndTakesTerritory()
        {
            yield return OfflineBotSkirmishLaunchesFromMenuAndSpawnsMatch();
            float speed = Time.timeScale;
            try
            {
                Time.timeScale = 5;
                var combat = RequireType("Strategy.Units.UnitCombat, Assembly-CSharp");
                var points = RequireType("Strategy.Buildings.Outpost, Assembly-CSharp");
                var all = (IList)combat.GetField("All").GetValue(null);
                var posts = (IList)points.GetProperty("All").GetValue(null);
                Assert.AreEqual(1, CountActiveComponents("Strategy.UI.SquadPanelUI, Assembly-CSharp"));
                int peak = 0;
                bool captured = false;
                for (int i = 0; i < 32; i++)
                {
                    yield return new WaitForSeconds(5f);
                    int squads = 0;
                    string orders = "";
                    foreach (Component unit in all)
                    {
                        var squad = combat.GetProperty("Squad").GetValue(unit);
                        if (squad == null || !Equals(squad.GetType().GetProperty("Leader").GetValue(squad), unit)) continue;
                        squads++;
                        orders += $" {squad.GetType().GetProperty("Order").GetValue(squad)} {unit.transform.position}";
                    }
                    peak = Mathf.Max(squads,peak);
                    float progress = 0;
                    foreach (var point in posts)
                    {
                        progress = Mathf.Max(progress, (float)points.GetProperty("CaptureProgress").GetValue(point));
                        if (points.GetProperty("Owner").GetValue(point) != null) captured = true;
                    }
                    Debug.Log($"SKIRMISH t={(i+1)*5} units={all.Count} squads={squads} buildings={CountStaticList(BuildingHealthTypeName,"All")} progress={progress:F2} captured={captured}{orders}");
                    if (captured) break;
                }
                Assert.Positive(peak);
                Assert.IsTrue(captured);
            }
            finally { Time.timeScale = speed; }
        }

        [UnityTest]
        public IEnumerator GameplaySceneHasPauseToastMinimapAndBoundary()
        {
            ClearLaunchContext();
            AsyncOperation operation = SceneManager.LoadSceneAsync(MainScenePath, LoadSceneMode.Single);
            Assert.NotNull(operation, "Battlefield_FrontierJunction is not available in Build Settings.");
            while (!operation.isDone)
                yield return null;

            yield return null;

            GameObject pauseMenu = GameObject.Find("InGamePauseMenu");
            Assert.NotNull(pauseMenu);
            CanvasGroup pauseGroup = pauseMenu.GetComponent<CanvasGroup>();
            Assert.NotNull(pauseGroup);
            Assert.AreEqual(0f, pauseGroup.alpha, 0.01f);
            Assert.IsFalse(pauseGroup.blocksRaycasts);

            GameObject toast = GameObject.Find("SaveGameToast");
            Assert.NotNull(toast);
            CanvasGroup toastGroup = toast.GetComponent<CanvasGroup>();
            Assert.NotNull(toastGroup);
            Assert.AreEqual(0f, toastGroup.alpha, 0.01f);
            Assert.IsFalse(toastGroup.blocksRaycasts);

            GameObject minimapView = GameObject.Find("MinimapView");
            Assert.NotNull(minimapView);
            RawImage rawImage = minimapView.GetComponent<RawImage>();
            Assert.NotNull(rawImage);
            Assert.NotNull(rawImage.texture);

            GameObject minimapCameraObject = GameObject.Find("MinimapCamera");
            Assert.NotNull(minimapCameraObject);
            Camera minimapCamera = minimapCameraObject.GetComponent<Camera>();
            Assert.NotNull(minimapCamera);
            Assert.IsTrue(minimapCamera.orthographic);
            Assert.AreEqual(rawImage.texture, minimapCamera.targetTexture);

            GameObject boundary = GameObject.Find("MapBoundary");
            Assert.NotNull(boundary);
            Assert.NotNull(GameObject.Find("RedBorder")?.GetComponent<LineRenderer>());
            Assert.NotNull(GameObject.Find("OutsideNorth"));
            Assert.NotNull(GameObject.Find("OutsideSouth"));
            Assert.NotNull(GameObject.Find("OutsideEast"));
            Assert.NotNull(GameObject.Find("OutsideWest"));
        }

        [UnityTest]
        public IEnumerator BattleCommandCardsStayBelowTabsAndScrollWhenNarrow()
        {
            yield return OfflineBotSkirmishLaunchesFromMenuAndSpawnsMatch();
            RectTransform deck = GameObject.Find("CommandDeck").GetComponent<RectTransform>();
            RectTransform tabs = deck.Find("CommandTabs").GetComponent<RectTransform>();
            Assert.AreEqual(5, tabs.childCount);
            string[] names = { "BuildTab", "DefenseTab", "InfantryTab", "UnitsTab", "OutpostTab" };
            for (int i = 0; i < names.Length; i++)
                Assert.AreEqual(names[i], tabs.GetChild(i).name);

            Click(tabs.Find("BuildTab").GetComponent<Button>());
            yield return null;
            Canvas.ForceUpdateCanvases();
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(Application.dataPath, "..", "Logs", "ExpandedBattlefieldHud.png"));
                yield return null;
                yield return null;
            }
            deck.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 520f);
            deck.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 218f);
            Canvas.ForceUpdateCanvases();
            foreach (var entry in new[] {
                ("BuildTab", "ConstructionPanel", "ConstructionScrollContent", 4),
                ("DefenseTab", "ConstructionPanel", "ConstructionScrollContent", 4),
                ("InfantryTab", "FactoryPanel", "ProductionScrollContent", 4),
                ("UnitsTab", "FactoryPanel", "ProductionScrollContent", 3)
            })
            {
                Click(tabs.Find(entry.Item1).GetComponent<Button>());
                yield return null;
                Canvas.ForceUpdateCanvases();
                RectTransform viewport = deck.Find("CommandContent/" + entry.Item2).GetComponent<RectTransform>();
                RectTransform content = viewport.Find(entry.Item3).GetComponent<RectTransform>();
                GridLayoutGroup grid = content.GetComponent<GridLayoutGroup>();
                Assert.NotNull(viewport.GetComponent<RectMask2D>());
                Assert.NotNull(viewport.GetComponent<ScrollRect>());
                Assert.AreEqual(4, grid.constraintCount);
                Assert.LessOrEqual(BoundsIn(deck, viewport).max.y, BoundsIn(deck, tabs).min.y + 1f);
                int active = 0;
                foreach (Transform card in content)
                {
                    if (!card.gameObject.activeSelf) continue;
                    active++;
                    AssertInside(viewport, (RectTransform)card);
                    Assert.NotNull(card.Find("Icon")?.GetComponent<Image>()?.sprite, card.name);
                    if (entry.Item2 != "FactoryPanel") continue;
                    var component = card.GetComponent(RequireType("Strategy.UI.ProductionButtonUI, Assembly-CSharp"));
                    var item = component.GetType().GetProperty("Item").GetValue(component);
                    var squad = item.GetType().GetProperty("Squad").GetValue(item) as UnityEngine.Object;
                    Assert.AreEqual(entry.Item1 == "InfantryTab", squad != null);
                    Assert.IsFalse(card.GetComponent<Button>().interactable, "A factory or barracks is required in a new match.");
                }
                Assert.AreEqual(entry.Item4, active, entry.Item1);
            }

            Click(tabs.Find("DefenseTab").GetComponent<Button>());
            yield return null;
            var narrowViewport = deck.Find("CommandContent/ConstructionPanel").GetComponent<RectTransform>();
            var narrowContent = narrowViewport.Find("ConstructionScrollContent").GetComponent<RectTransform>();
            deck.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 270f);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.AreEqual(2, narrowContent.GetComponent<GridLayoutGroup>().constraintCount);
            Assert.Greater(narrowContent.rect.height, narrowViewport.rect.height);
            narrowViewport.GetComponent<ScrollRect>().verticalNormalizedPosition = 0f;
            yield return null;
            Canvas.ForceUpdateCanvases();
            RectTransform last = null;
            foreach (Transform card in narrowContent)
                if (card.gameObject.activeSelf) last = (RectTransform)card;
            Assert.NotNull(last);
            AssertInside(narrowViewport, last);
            Assert.LessOrEqual(BoundsIn(deck, narrowViewport).max.y, BoundsIn(deck, tabs).min.y + 1f);
            AssertBarracksOrders(deck, tabs);
        }

        private static void AssertBarracksOrders(RectTransform deck, RectTransform tabs)
        {
            var registry = Resources.Load("GameAssetRegistry");
            var data = registry.GetType().GetMethod("GetBuilding").Invoke(registry, new object[] { "barracks" });
            var prefab = (GameObject)data.GetType().GetProperty("Prefab").GetValue(data);
            var team = RequireType("Strategy.Core.LocalPlayerContext, Assembly-CSharp").GetProperty("LocalTeam").GetValue(null);
            var teamType = RequireType("Strategy.Units.TeamComponent, Assembly-CSharp");
            var production = RequireType("Strategy.Buildings.BuildingProduction, Assembly-CSharp");
            var inputType = RequireType("Strategy.Units.UnitCommandController, Assembly-CSharp");
            var input = UnityEngine.Object.FindAnyObjectByType(inputType);
            var resources = RequireType("Strategy.Core.ResourceManager, Assembly-CSharp").GetProperty("Instance").GetValue(null);
            var setResource = resources.GetType().GetMethod("SetResource");
            var oldAmount = resources.GetType().GetMethod("GetResource").Invoke(resources, new[] { team });
            var facilities = new GameObject[2];
            try
            {
                for (int i = 0; i < facilities.Length; i++)
                {
                    facilities[i] = UnityEngine.Object.Instantiate(prefab, Vector3.right * (10 * i), Quaternion.identity);
                    teamType.GetMethod("SetTeam").Invoke(facilities[i].GetComponent(teamType), new[] { team });
                }
                inputType.GetMethod("SelectObjects").Invoke(input, new object[] { facilities });
                var panel = deck.Find("CommandContent/FactoryPanel");
                var card = panel.Find("ProductionScrollContent").GetChild(0);
                var button = card.GetComponent<Button>();
                var component = card.GetComponent(RequireType("Strategy.UI.ProductionButtonUI, Assembly-CSharp"));
                var item = component.GetType().GetProperty("Item").GetValue(component);
                Assert.NotNull(item.GetType().GetProperty("Squad").GetValue(item));
                Click(tabs.Find("BuildTab").GetComponent<Button>());
                Click(tabs.Find("InfantryTab").GetComponent<Button>());
                var panelUI = panel.GetComponent(RequireType("Strategy.UI.ProductionPanelUI, Assembly-CSharp"));
                Assert.AreEqual(2, GetField<IList>(panelUI, "_selectedFactories").Count);

                inputType.GetMethod("ClearSelection").Invoke(input, null);
                Click(tabs.Find("InfantryTab").GetComponent<Button>());
                setResource.Invoke(resources, new[] { team, (object)0 });
                Assert.IsFalse(button.interactable);
                setResource.Invoke(resources, new[] { team, (object)1000 });
                Assert.IsTrue(button.interactable);
                Click(button);
                int Pending(GameObject obj) => (int)production.GetProperty("PendingWorkCount").GetValue(obj.GetComponent(production));
                Assert.AreEqual(1, Pending(facilities[0]) + Pending(facilities[1]));
                Assert.IsTrue(GetField<GameObject>(component, "_queueBadgeRoot").activeSelf);
            }
            finally
            {
                inputType.GetMethod("ClearSelection").Invoke(input, null);
                foreach (var building in facilities) if (building) UnityEngine.Object.Destroy(building);
                setResource.Invoke(resources, new[] { team, oldAmount });
            }
        }

        private static Bounds BoundsIn(RectTransform space, RectTransform rect)
        {
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Bounds bounds = new Bounds(space.InverseTransformPoint(corners[0]), Vector3.zero);
            for (int i = 1; i < corners.Length; i++)
                bounds.Encapsulate(space.InverseTransformPoint(corners[i]));
            return bounds;
        }

        private static void AssertInside(RectTransform viewport, RectTransform card)
        {
            Bounds bounds = BoundsIn(viewport, card);
            Rect rect = viewport.rect;
            Assert.GreaterOrEqual(bounds.min.x, rect.xMin - 1f, card.name);
            Assert.LessOrEqual(bounds.max.x, rect.xMax + 1f, card.name);
            Assert.GreaterOrEqual(bounds.min.y, rect.yMin - 1f, card.name);
            Assert.LessOrEqual(bounds.max.y, rect.yMax + 1f, card.name);
        }

        [UnityTest]
        public IEnumerator CommandConsoleRepresentativeUiAudit()
        {
            MethodInfo audit = RequireType("RtsUiOverflowAudit, Assembly-CSharp-Editor").GetMethod("Audit", BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(audit);
            yield return LoadMainMenu();
            Component controller = FindMenuController();
            yield return InspectUi(audit, "01-main-menu", true);
            Click(GetButton(controller, "_settingsButton"));
            yield return InspectUi(audit, "02-settings", false);
            Click(GetButton(controller, "_backFromSettingsButton"));
            Click(GetButton(controller, "_skirmishButton"));
            Click(GetButton(controller, "_offlineBotsButton"));
            yield return InspectUi(audit, "03-skirmish", true);
            Click(GetButton(controller, "_startOfflineButton"));
            float deadline = Time.realtimeSinceStartup + 25f;
            while (SceneManager.GetActiveScene().name != MainSceneName && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(MainSceneName, SceneManager.GetActiveScene().name);
            for (int i = 0; i < 30; i++)
                yield return null;
            yield return InspectUi(audit, "04-hud", true);

            var buildings = (IList)RequireType(BuildingHealthTypeName).GetField("All").GetValue(null);
            Assert.GreaterOrEqual(buildings.Count, 2);
            var firstBase = (Component)buildings[0];
            Type events = RequireType("Strategy.Core.EventManager, Assembly-CSharp");
            events.GetMethod("RaiseBuildingSelected").Invoke(null, new object[] { firstBase.gameObject });
            events.GetMethod("RaiseSelectionChanged").Invoke(null, new object[] { new[] { firstBase.gameObject } });
            yield return InspectUi(audit, "05-selected-base", false);
            GameObject pause = GameObject.Find("InGamePauseMenu");
            Assert.NotNull(pause);
            Component panel = pause.GetComponent(RequireType("Strategy.UI.InGamePauseMenuUI, Assembly-CSharp"));
            Assert.NotNull(panel);
            panel.GetType().GetMethod("Open").Invoke(panel, null);
            try { yield return InspectUi(audit, "06-pause", false); }
            finally { panel.GetType().GetMethod("Close").Invoke(panel, null); }
        }

        private static IEnumerator InspectUi(MethodInfo audit, string state, bool screenshot)
        {
            yield return null;
            Canvas.ForceUpdateCanvases();
            Debug.Log($"UI audit state: {state}, screen {Screen.width}x{Screen.height}");
            audit.Invoke(null, null);
            if (screenshot && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                string directory = Path.Combine(Application.dataPath, "..", "Logs", "UiAudit");
                Directory.CreateDirectory(directory);
                ScreenCapture.CaptureScreenshot(Path.Combine(directory, state + ".png"));
                yield return null;
                yield return null;
            }
        }

        private static IEnumerator LoadMainMenu()
        {
            ClearLaunchContext();
            AsyncOperation operation = SceneManager.LoadSceneAsync(MainMenuScenePath, LoadSceneMode.Single);
            Assert.NotNull(operation, "MainMenu scene is not available in Build Settings.");
            while (!operation.isDone)
                yield return null;

            yield return null;
        }

        private static Component FindMenuController()
        {
            Type type = RequireType(GameMenuControllerTypeName);
            GameObject root = GameObject.Find("Root");
            Assert.NotNull(root, "MainMenu Root object is missing.");
            Component controller = root.GetComponent(type);
            Assert.NotNull(controller, "GameMenuController is missing on Root.");
            return controller;
        }

        private static void ClearLaunchContext()
        {
            Type type = Type.GetType(MatchLaunchContextTypeName);
            type?.GetMethod("Clear", BindingFlags.Static | BindingFlags.Public)?.Invoke(null, null);
        }

        private static void AssertPanel(Component controller, string fieldName, bool active)
        {
            GameObject panel = GetField<GameObject>(controller, fieldName);
            Assert.NotNull(panel, fieldName);
            Assert.AreEqual(active, panel.activeSelf, fieldName);
        }

        private static Button GetButton(Component controller, string fieldName)
        {
            Button button = GetField<Button>(controller, fieldName);
            Assert.NotNull(button, fieldName);
            return button;
        }

        private static string GetTextValue(Component controller, string fieldName)
        {
            object text = GetField<UnityEngine.Object>(controller, fieldName);
            Assert.NotNull(text, fieldName);
            PropertyInfo property = text.GetType().GetProperty("text", BindingFlags.Instance | BindingFlags.Public);
            Assert.NotNull(property, fieldName + ".text");
            return property.GetValue(text) as string;
        }

        private static T GetField<T>(object target, string fieldName) where T : class
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field, fieldName);
            return field.GetValue(target) as T;
        }

        private static void Click(Button button)
        {
            Assert.NotNull(button);
            Assert.IsTrue(button.gameObject.activeInHierarchy, button.name);
            button.onClick.Invoke();
        }

        private static int CountStaticList(string typeName, string propertyOrFieldName)
        {
            Type type = RequireType(typeName);
            object value = type.GetField(propertyOrFieldName, BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
            if (value == null)
                value = type.GetProperty(propertyOrFieldName, BindingFlags.Static | BindingFlags.Public)?.GetValue(null);

            Assert.NotNull(value, propertyOrFieldName);
            int count = 0;
            foreach (object item in (IEnumerable)value)
            {
                if (item != null)
                    count++;
            }

            return count;
        }

        private static int CountActiveComponents(string typeName)
        {
            Type type = RequireType(typeName);
            int count = 0;
            foreach (UnityEngine.Object item in Resources.FindObjectsOfTypeAll(type))
            {
                if (item is Component component && component.gameObject.scene.IsValid() && component.gameObject.activeInHierarchy)
                    count++;
            }

            return count;
        }

        private static Type RequireType(string typeName)
        {
            Type type = Type.GetType(typeName);
            Assert.NotNull(type, "Missing type " + typeName);
            return type;
        }
    }
}
