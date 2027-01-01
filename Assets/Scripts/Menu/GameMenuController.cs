using Strategy.UI;
using Strategy.Presentation;
using System.Collections.Generic;
using Strategy.AI;
using Strategy.Core;
using Strategy.Maps;
using Strategy.Networking;
using Strategy.Save;
using Strategy.Units;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Strategy.Menu
{
    public sealed class GameMenuController : MonoBehaviour
    {
        [Header("Data")]
        [SerializeField] private MapCatalog _mapCatalog;

        [Header("Panels")]
        [SerializeField] private GameObject _mainPanel;
        [SerializeField] private GameObject _skirmishModePanel;
        [SerializeField] private GameObject _skirmishPanel;
        [SerializeField] private GameObject _onlinePanel;
        [SerializeField] private GameObject _loadPanel;
        [SerializeField] private GameObject _settingsPanel;

        [Header("Main Buttons")]
        [SerializeField] private Button _skirmishButton;
        [SerializeField] private Button _loadButton;
        [SerializeField] private Button _settingsButton;
        [SerializeField] private Button _exitButton;

        [Header("Mode Buttons")]
        [SerializeField] private Button _offlineBotsButton;
        [SerializeField] private Button _onlineButton;
        [SerializeField] private Button _openOnlineHostSetupButton;
        [SerializeField] private Button _backFromModeButton;

        [Header("Match Setup")]
        [SerializeField] private TMP_Dropdown _mapDropdown;
        [SerializeField] private TMP_Dropdown _teamModeDropdown;
        [SerializeField] private TMP_Dropdown _difficultyDropdown;
        [SerializeField] private TMP_Dropdown _resourcesDropdown;
        [SerializeField] private TMP_InputField _customResourcesInput;
        [SerializeField] private TMP_Dropdown _localSpawnDropdown;
        [SerializeField] private TMP_Text _slotSummaryText;
        [SerializeField] private Button _startOfflineButton;
        [SerializeField] private Button _hostOnlineButton;
        [SerializeField] private Button _backFromSkirmishButton;

        [Header("Editable Slot Rows")]
        [SerializeField] private List<Button> _mapButtons = new();
        [SerializeField] private List<TMP_Text> _mapButtonLabels = new();
        [SerializeField] private List<TMP_Text> _slotSpawnLabels = new();
        [SerializeField] private List<TMP_Dropdown> _slotControllerDropdowns = new();
        [SerializeField] private List<TMP_Dropdown> _slotTeamDropdowns = new();
        [SerializeField] private List<TMP_Dropdown> _slotDifficultyDropdowns = new();

        [Header("Map Preview")]
        [SerializeField] private Image _mapPreviewImage;
        [SerializeField] private Sprite _fallbackMapPreview;
        [SerializeField] private TMP_Text _mapPreviewTitleText;
        [SerializeField] private TMP_Text _mapPreviewDetailsText;

        [Header("Online Join")]
        [SerializeField] private TMP_InputField _joinCodeInput;
        [SerializeField] private Button _joinOnlineButton;
        [SerializeField] private Button _backFromOnlineButton;

        [Header("Load")]
        [SerializeField] private TMP_Dropdown _saveDropdown;
        [SerializeField] private Button _loadSaveButton;
        [SerializeField] private Button _backFromLoadButton;

        [Header("Settings")]
        [SerializeField] private TMP_Dropdown _resolutionDropdown;
        [SerializeField] private Button _applyResolutionButton;
        [SerializeField] private Button _backFromSettingsButton;

        [Header("Status")]
        [SerializeField] private TMP_Text _statusText;

        [Header("Editable Match Options")]
        [SerializeField] private List<SkirmishTeamMode> _availableTeamModes = new()
        {
            SkirmishTeamMode.OneVsOne,
            SkirmishTeamMode.ThreePlayer,
            SkirmishTeamMode.TwoVsTwo
        };
        [SerializeField] private List<AiDifficultyLevel> _availableDifficulties = new()
        {
            AiDifficultyLevel.Easy,
            AiDifficultyLevel.Medium,
            AiDifficultyLevel.Hard
        };
        [SerializeField] private int _defaultDifficultyIndex = 1;
        [SerializeField] private List<int> _startingResourcePresets = new()
        {
            500,
            1000,
            2000,
            5000
        };
        [SerializeField] private bool _allowCustomStartingResources = true;

        private readonly List<MapDefinition> _visibleMaps = new();
        private readonly List<string> _saveFiles = new();
        private readonly List<Resolution> _resolutions = new();
        private System.Action _detachGraphicsSelector;
        private System.Action _detachFpsSelector;
        private MatchLaunchMode _activeSetupMode = MatchLaunchMode.OfflineBots;
        private int _selectedMapIndex;
        private int _localSpawnIndex;
        private readonly List<Button> _spawnMarkerButtons = new();
        private string _selectedMapId;
        private bool _hasManualMapSelection;
        private MatchLaunchConfig _pendingOnlineHostConfig;
        private string _createdLobbyCode;
        private GameObject _customResourcesLabel;

        private void Awake()
        {
            EnsureEditableOptions();
            if (_customResourcesInput != null)
                _customResourcesLabel = _customResourcesInput.transform.parent?.Find("CustomResourcesInputLabel")?.gameObject;
            BindButtons();
            NetworkSessionService.StatusChanged += SetStatus;
            PopulateModeOptions();
            PopulateDifficultyOptions();
            PopulateResourceOptions();
            OnResourcePresetChanged(_resourcesDropdown != null ? _resourcesDropdown.value : -1);
            PopulateSlotOptions();
            PopulateResolutions();
            _detachGraphicsSelector = GraphicsQuality.AttachSelector(_settingsPanel, _resolutionDropdown);
            _detachFpsSelector = FpsDisplay.BindSettings(_settingsPanel);
            if (_settingsPanel) AudioVolumePanel.Attach(_settingsPanel.transform);
            ShowPanel(_mainPanel);
            RefreshMaps();
            RefreshSaves();
        }

        private void OnValidate()
        {
            EnsureEditableOptions();
            _defaultDifficultyIndex = Mathf.Clamp(_defaultDifficultyIndex, 0, Mathf.Max(0, _availableDifficulties.Count - 1));

            for (int i = 0; i < _startingResourcePresets.Count; i++)
                _startingResourcePresets[i] = Mathf.Max(0, _startingResourcePresets[i]);
        }

        private void OnDestroy()
        {
            _detachGraphicsSelector?.Invoke();
            _detachFpsSelector?.Invoke();
            NetworkSessionService.StatusChanged -= SetStatus;
            UnbindButtons();
        }

        private void BindButtons()
        {
            Add(_skirmishButton, () => ShowPanel(_skirmishModePanel));
            Add(_loadButton, OpenLoadPanel);
            Add(_settingsButton, () => ShowPanel(_settingsPanel));
            Add(_exitButton, ExitGame);
            Add(_offlineBotsButton, OpenOfflineSetup);
            Add(_onlineButton, () => ShowPanel(_onlinePanel));
            Add(_openOnlineHostSetupButton, OpenOnlineHostSetup);
            Add(_backFromModeButton, () => ShowPanel(_mainPanel));
            Add(_startOfflineButton, StartOfflineMatch);
            Add(_hostOnlineButton, HostOnlineMatch);
            Add(_joinOnlineButton, JoinOnlineMatch);
            Add(_backFromSkirmishButton, () => ShowPanel(_skirmishModePanel));
            Add(_backFromOnlineButton, () => ShowPanel(_skirmishModePanel));
            Add(_loadSaveButton, LoadSelectedSave);
            Add(_backFromLoadButton, () => ShowPanel(_mainPanel));
            Add(_applyResolutionButton, ApplySelectedResolution);
            Add(_backFromSettingsButton, () => ShowPanel(_mainPanel));

            if (_teamModeDropdown != null)
                _teamModeDropdown.onValueChanged.AddListener(_ =>
                {
                    ResetSlotTeamsForMode();
                    RefreshMaps();
                });
            if (_mapDropdown != null)
                _mapDropdown.onValueChanged.AddListener(SelectMap);
            if (_localSpawnDropdown != null)
                _localSpawnDropdown.onValueChanged.AddListener(SelectLocalSpawn);
            if (_difficultyDropdown != null)
                _difficultyDropdown.onValueChanged.AddListener(_ => RefreshSlotRows());
            if (_resourcesDropdown != null)
                _resourcesDropdown.onValueChanged.AddListener(OnResourcePresetChanged);

            for (int i = 0; i < _mapButtons.Count; i++)
            {
                int mapIndex = i;
                Add(_mapButtons[i], () => SelectMap(mapIndex));
            }

            for (int i = 0; i < _slotControllerDropdowns.Count; i++)
                AddDropdownListener(_slotControllerDropdowns[i], RefreshSlotRows);

            for (int i = 0; i < _slotTeamDropdowns.Count; i++)
                AddDropdownListener(_slotTeamDropdowns[i], RefreshSlotSummary);

            for (int i = 0; i < _slotDifficultyDropdowns.Count; i++)
                AddDropdownListener(_slotDifficultyDropdowns[i], RefreshSlotSummary);
        }

        private void UnbindButtons()
        {
            Remove(_skirmishButton);
            Remove(_loadButton);
            Remove(_settingsButton);
            Remove(_exitButton);
            Remove(_offlineBotsButton);
            Remove(_onlineButton);
            Remove(_openOnlineHostSetupButton);
            Remove(_backFromModeButton);
            Remove(_startOfflineButton);
            Remove(_hostOnlineButton);
            Remove(_joinOnlineButton);
            Remove(_backFromSkirmishButton);
            Remove(_backFromOnlineButton);
            Remove(_loadSaveButton);
            Remove(_backFromLoadButton);
            Remove(_applyResolutionButton);
            Remove(_backFromSettingsButton);
            if (_resourcesDropdown != null)
                _resourcesDropdown.onValueChanged.RemoveListener(OnResourcePresetChanged);

            for (int i = 0; i < _mapButtons.Count; i++)
                Remove(_mapButtons[i]);
        }

        private void OpenOfflineSetup()
        {
            _activeSetupMode = MatchLaunchMode.OfflineBots;
            ShowPanel(_skirmishPanel);
            RefreshMaps();
        }

        private async void OpenOnlineHostSetup()
        {
            if (NetworkSessionService.IsOnline) await NetworkSessionService.LeaveAsync();
            _activeSetupMode = MatchLaunchMode.OnlineHost;
            ClearPendingOnlineLobby();
            ShowPanel(_skirmishPanel);
            RefreshMaps();
            if (_slotControllerDropdowns.Count > 1)
                _slotControllerDropdowns[1]?.SetValueWithoutNotify(0);
            RefreshSlotRows();
        }

        private void OpenLoadPanel()
        {
            RefreshSaves();
            ShowPanel(_loadPanel);
        }

        private void PopulateModeOptions()
        {
            if (_teamModeDropdown == null)
                return;

            EnsureEditableOptions();
            _teamModeDropdown.ClearOptions();
            List<string> options = new();
            for (int i = 0; i < _availableTeamModes.Count; i++)
                options.Add(FormatMode(_availableTeamModes[i]));
            _teamModeDropdown.AddOptions(options);
            _teamModeDropdown.value = 0;
        }

        private void PopulateDifficultyOptions()
        {
            if (_difficultyDropdown == null)
                return;

            EnsureEditableOptions();
            _difficultyDropdown.ClearOptions();
            List<string> options = new();
            for (int i = 0; i < _availableDifficulties.Count; i++)
                options.Add(_availableDifficulties[i].ToString());
            _difficultyDropdown.AddOptions(options);
            _difficultyDropdown.value = Mathf.Clamp(_defaultDifficultyIndex, 0, Mathf.Max(0, options.Count - 1));
        }

        private void PopulateResourceOptions()
        {
            if (_resourcesDropdown == null)
                return;

            EnsureEditableOptions();
            _resourcesDropdown.ClearOptions();
            List<string> options = new();
            for (int i = 0; i < _startingResourcePresets.Count; i++)
                options.Add(Mathf.Max(0, _startingResourcePresets[i]).ToString());
            if (_allowCustomStartingResources)
                options.Add("Власна сума");
            _resourcesDropdown.AddOptions(options);
        }

        private bool IsCustomResourceOption(int index) =>
            _allowCustomStartingResources && index == _startingResourcePresets.Count;

        private void OnResourcePresetChanged(int index)
        {
            bool showCustom = IsCustomResourceOption(index);
            SetActive(_customResourcesLabel, showCustom);
            SetActive(_customResourcesInput != null ? _customResourcesInput.gameObject : null, showCustom);
        }

        private void PopulateSlotOptions()
        {
            List<string> controllerOptions = new() { "Гравець", "Бот", "Відкрито" };
            List<string> teamOptions = new() { "Команда 1", "Команда 2", "Команда 3", "Команда 4" };
            List<string> difficultyOptions = new();

            EnsureEditableOptions();
            for (int i = 0; i < _availableDifficulties.Count; i++)
                difficultyOptions.Add(_availableDifficulties[i].ToString());

            for (int i = 0; i < _slotControllerDropdowns.Count; i++)
                SetDropdownOptions(_slotControllerDropdowns[i], controllerOptions, ResolveDefaultControllerIndex(i));

            for (int i = 0; i < _slotTeamDropdowns.Count; i++)
                SetDropdownOptions(_slotTeamDropdowns[i], teamOptions, ResolveDefaultAllianceIndex(i, SelectedTeamMode));

            for (int i = 0; i < _slotDifficultyDropdowns.Count; i++)
                SetDropdownOptions(_slotDifficultyDropdowns[i], difficultyOptions, _defaultDifficultyIndex);
        }

        private void RefreshMaps()
        {
            string previousMap = _selectedMapId;
            _visibleMaps.Clear();
            if (_mapCatalog != null && UsesMapDrivenMode)
                AddAllMaps(_visibleMaps);
            else if (_mapCatalog != null)
                _mapCatalog.GetMapsForMode(SelectedTeamMode, _visibleMaps);

            if (_hasManualMapSelection && !string.IsNullOrWhiteSpace(_selectedMapId))
            {
                int rememberedIndex = FindMapIndexById(_selectedMapId);
                _selectedMapIndex = rememberedIndex >= 0
                    ? rememberedIndex
                    : Mathf.Clamp(_selectedMapIndex, 0, Mathf.Max(0, _visibleMaps.Count - 1));
            }
            else
            {
                _selectedMapIndex = FindPreferredDefaultMapIndex();
                _selectedMapId = SelectedMap != null ? SelectedMap.MapId : null;
            }

            if (_mapDropdown != null)
            {
                _mapDropdown.ClearOptions();
                List<string> options = new();
                for (int i = 0; i < _visibleMaps.Count; i++)
                    options.Add(_visibleMaps[i].DisplayName);
                _mapDropdown.AddOptions(options);
                _mapDropdown.interactable = options.Count > 0;
                _mapDropdown.SetValueWithoutNotify(_selectedMapIndex);
            }

            if (SelectedMap != null && previousMap != SelectedMap.MapId)
                ResetSlotsForSelectedMap();
            RefreshMapButtons();
            RefreshSpawnOptions();
        }

        private void SelectMap(int index)
        {
            if (_visibleMaps.Count == 0)
            {
                _selectedMapIndex = 0;
                RefreshSpawnOptions();
                return;
            }

            string previousMap = _selectedMapId;
            _selectedMapIndex = Mathf.Clamp(index, 0, _visibleMaps.Count - 1);
            _selectedMapId = SelectedMap != null ? SelectedMap.MapId : null;
            _hasManualMapSelection = true;

            if (_mapDropdown != null)
                _mapDropdown.SetValueWithoutNotify(_selectedMapIndex);

            if (previousMap != _selectedMapId) ResetSlotsForSelectedMap();
            RefreshMapButtons();
            RefreshSpawnOptions();
        }

        private void ResetSlotsForSelectedMap()
        {
            _localSpawnIndex = 0;
            int active = ResolveActiveSlotCount(SelectedMap, SelectedTeamMode);
            for (int i = 0; i < _slotControllerDropdowns.Count; i++)
                _slotControllerDropdowns[i]?.SetValueWithoutNotify(i == 0 || (i == 1 && _activeSetupMode == MatchLaunchMode.OnlineHost) ? 0 : i < active ? 1 : 2);
            ResetSlotTeamsForMode();
            if (SelectedMap != null && _resourcesDropdown != null)
            {
                int preset = _startingResourcePresets.IndexOf(SelectedMap.DefaultStartingResources);
                if (preset >= 0) _resourcesDropdown.value = preset;
            }
        }

        private int FindPreferredDefaultMapIndex()
        {
            for (int i = 0; i < _visibleMaps.Count; i++)
            {
                if (_visibleMaps[i] != null && _visibleMaps[i].MapId == "frontier_junction")
                    return i;
            }

            return 0;
        }

        private int FindMapIndexById(string mapId)
        {
            if (string.IsNullOrWhiteSpace(mapId))
                return -1;

            for (int i = 0; i < _visibleMaps.Count; i++)
            {
                if (_visibleMaps[i] != null && _visibleMaps[i].MapId == mapId)
                    return i;
            }

            return -1;
        }

        private void RefreshMapButtons()
        {
            int count = Mathf.Max(_mapButtons.Count, _mapButtonLabels.Count);
            for (int i = 0; i < count; i++)
            {
                Button button = i < _mapButtons.Count ? _mapButtons[i] : null;
                TMP_Text label = i < _mapButtonLabels.Count ? _mapButtonLabels[i] : null;
                bool visible = i < _visibleMaps.Count;

                if (button != null)
                {
                    button.gameObject.SetActive(visible);
                    Image image = button.GetComponent<Image>();
                    if (image != null)
                    {
                        image.color = i == _selectedMapIndex
                            ? new Color(0.12f, 0.48f, 0.90f, 0.94f)
                            : new Color(0.06f, 0.18f, 0.31f, 0.86f);
                    }
                }

                if (label != null)
                {
                    label.gameObject.SetActive(visible);
                    if (visible)
                    {
                        MapDefinition map = _visibleMaps[i];
                        string marker = i == _selectedMapIndex ? "> " : string.Empty;
                        label.text = $"{marker}{map.DisplayName} - {FormatPlayerCount(map.MaxPlayers)}";
                    }
                }
            }
        }

        private void RefreshSpawnOptions()
        {
            MapDefinition map = SelectedMap;
            if (_localSpawnDropdown != null)
            {
                _localSpawnDropdown.ClearOptions();
                List<string> options = new();
                int count = map != null ? map.MaxPlayers : 0;
                for (int i = 0; i < count; i++)
                    options.Add("Spawn " + (i + 1));
                _localSpawnDropdown.AddOptions(options);
                _localSpawnDropdown.interactable = options.Count > 0;
                _localSpawnDropdown.SetValueWithoutNotify(_localSpawnIndex);
            }

            RefreshMapPreview();
            RefreshSlotRows();
        }

        private void RefreshMapPreview()
        {
            MapDefinition map = SelectedMap;
            if (_mapPreviewTitleText != null)
                _mapPreviewTitleText.text = map != null ? map.DisplayName : "Карта не вибрана";

            if (_mapPreviewDetailsText != null)
            {
                _mapPreviewDetailsText.text = map != null
                    ? $"Гравців: {map.MaxPlayers}\nРежими: {FormatSupportedModes(map)}"
                    : "Додай MapDefinition у MapCatalog.";
            }

            if (_mapPreviewImage != null)
            {
                Sprite preview = map != null && map.Preview != null ? map.Preview : _fallbackMapPreview;
                _mapPreviewImage.sprite = preview;
                _mapPreviewImage.enabled = preview != null;
            }
        }

        private void SelectLocalSpawn(int index)
        {
            if (SelectedMap == null || index < 0 || index >= ResolveVisibleSlotCount(SelectedMap))
                return;

            _localSpawnIndex = index;
            _localSpawnDropdown?.SetValueWithoutNotify(index);
            RefreshSlotRows();
        }

        // Гравець залишається у першому рядку; при виборі іншої точки
        // міняються лише фізичні стартові позиції, а не налаштування сторін.
        private int ResolveSpawnIndex(int rowIndex)
        {
            if (rowIndex == 0) return _localSpawnIndex;
            return rowIndex == _localSpawnIndex ? 0 : rowIndex;
        }

        private void RefreshSpawnMarkers()
        {
            MapDefinition map = SelectedMap;
            if (_mapPreviewImage == null) return;
            int count = map != null && map.Preview != null && map.PreviewStartPositions?.Count == map.MaxPlayers
                ? Mathf.Min(map.MaxPlayers, 8) : 0;

            for (int i = 0; i < count; i++)
            {
                int slot = i;
                if (i >= _spawnMarkerButtons.Count)
                {
                    // Динамічні мітки даних: повторно використовуються при зміні карти.
                    GameObject marker = new($"StartPosition_{i + 1}", typeof(RectTransform), typeof(Image), typeof(Button));
                    marker.transform.SetParent(_mapPreviewImage.transform, false);
                    Button button = marker.GetComponent<Button>();
                    button.targetGraphic = marker.GetComponent<Image>();
                    button.onClick.AddListener(() => SelectLocalSpawn(slot));
                    _spawnMarkerButtons.Add(button);

                    if (_mapPreviewTitleText != null)
                    {
                        GameObject labelObject = new("Number", typeof(RectTransform), typeof(TextMeshProUGUI));
                        labelObject.transform.SetParent(marker.transform, false);
                        var label = labelObject.GetComponent<TextMeshProUGUI>();
                        label.font = _mapPreviewTitleText.font;
                        label.fontStyle = FontStyles.Bold;
                        label.alignment = TextAlignmentOptions.Center;
                        label.enableAutoSizing = true;
                        label.fontSizeMin = 6f;
                        label.fontSizeMax = 12f;
                        label.raycastTarget = false;
                        label.text = (i + 1).ToString();
                        label.rectTransform.anchorMin = Vector2.zero;
                        label.rectTransform.anchorMax = Vector2.one;
                        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
                    }
                }

                Button markerButton = _spawnMarkerButtons[i];
                RectTransform rt = (RectTransform)markerButton.transform;
                Vector2 position = map.PreviewStartPositions[i];
                Vector2 extent = new(.034f, .115f);
                rt.anchorMin = position - extent;
                rt.anchorMax = position + extent;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                markerButton.gameObject.SetActive(true);

                int row = ResolveSpawnIndex(i); // перестановка між 0 та вибраною точкою є симетричною
                Color markerColor = row == 0 ? new Color(.12f, .8f, .98f) :
                    IsSlotOpen(row) ? new Color(.35f, .40f, .44f) :
                    ResolveAllianceId(row, SelectedTeamMode) == ResolveAllianceId(0, SelectedTeamMode)
                        ? new Color(.22f, .55f, .38f) : new Color(.68f, .24f, .19f);
                markerButton.targetGraphic.color = markerColor;
                TMP_Text number = markerButton.GetComponentInChildren<TMP_Text>(true);
                if (number != null) number.color = row == 0 ? new Color(.035f, .09f, .12f) : Color.white;
            }

            for (int i = count; i < _spawnMarkerButtons.Count; i++)
                _spawnMarkerButtons[i].gameObject.SetActive(false);

            if (_mapPreviewDetailsText != null && count > 0)
                _mapPreviewDetailsText.text = $"Твій старт: №{_localSpawnIndex + 1} · натисни точку\nГравців: {map.MaxPlayers} · {FormatSupportedModes(map)}";
        }

        private void RefreshSlotRows()
        {
            MapDefinition map = SelectedMap;
            int visibleSlots = Mathf.Clamp(ResolveVisibleSlotCount(map), 0, MaxSlotRowCount);

            for (int i = 0; i < MaxSlotRowCount; i++)
            {
                bool visible = i < visibleSlots;

                SetSlotRowActive(i, visible, visibleSlots);
                SetActive(i < _slotSpawnLabels.Count ? _slotSpawnLabels[i]?.gameObject : null, visible);
                SetActive(i < _slotControllerDropdowns.Count ? _slotControllerDropdowns[i]?.gameObject : null, visible);

                if (i < _slotSpawnLabels.Count && _slotSpawnLabels[i] != null)
                    _slotSpawnLabels[i].text = "Точка " + (ResolveSpawnIndex(i) + 1);

                TMP_Dropdown controller = i < _slotControllerDropdowns.Count ? _slotControllerDropdowns[i] : null;
                TMP_Dropdown team = i < _slotTeamDropdowns.Count ? _slotTeamDropdowns[i] : null;
                TMP_Dropdown difficulty = i < _slotDifficultyDropdowns.Count ? _slotDifficultyDropdowns[i] : null;

                if (controller != null)
                {
                    int defaultController = visible ? ResolveDefaultControllerIndex(i) : 2;
                    if (!visible)
                        controller.SetValueWithoutNotify(defaultController);
                    controller.interactable = visible && i != 0;
                }

                bool isOpen = visible && IsSlotOpen(i);
                bool isAi = visible && !isOpen && ResolveControllerKind(i, _activeSetupMode) == TeamControllerKind.AI;
                bool isPlayableSlot = visible && !isOpen;

                SetActive(team != null ? team.gameObject : null, isPlayableSlot);
                SetActive(difficulty != null ? difficulty.gameObject : null, isAi);

                if (team != null)
                {
                    if (team.options.Count > 0 && team.value < 0)
                        team.SetValueWithoutNotify(ResolveDefaultAllianceIndex(i, SelectedTeamMode));
                    team.interactable = isPlayableSlot;
                }

                if (difficulty != null)
                    difficulty.interactable = isAi;
            }

            RefreshSlotSummary();
        }

        private void RefreshSlotSummary()
        {
            RefreshSpawnMarkers();
            if (_slotSummaryText == null)
                return;

            MatchLaunchConfig config = BuildConfig(_activeSetupMode);
            if (config == null)
            {
                _slotSummaryText.text = "No valid map selected.";
                return;
            }

            List<string> lines = new();
            for (int i = 0; i < config.Teams.Count; i++)
            {
                TeamLaunchSlot slot = config.Teams[i];
                string controller = slot.Controller == TeamControllerKind.AI
                    ? "Bot " + slot.AiDifficulty
                    : slot.Controller == TeamControllerKind.RemoteHuman ? "Remote Player" : "Player";
                lines.Add($"Spawn {slot.SpawnSlotIndex + 1}: {slot.PlayerName} ({controller})");
            }

            _slotSummaryText.text = string.Join("\n", lines);
        }

        private void StartOfflineMatch()
        {
            MatchLaunchConfig config = BuildConfig(MatchLaunchMode.OfflineBots);
            if (!ValidateConfig(config))
                return;

            MatchLaunchContext.SetConfig(config);
            LoadMap(config.Map);
        }

        private async void HostOnlineMatch()
        {
            if (_pendingOnlineHostConfig != null && NetworkSessionService.IsOnline)
            {
                if (!SameOnlineConfig(BuildConfig(MatchLaunchMode.OnlineHost), _pendingOnlineHostConfig))
                {
                    await NetworkSessionService.LeaveAsync();
                    ClearPendingOnlineLobby();
                    SetStatus("Налаштування змінено. Створіть нове lobby.");
                    return;
                }
                NetworkSessionService.TryStartMatch(out string message);
                SetStatus(message);
                return;
            }
            ClearPendingOnlineLobby();

            MatchLaunchConfig config = BuildConfig(MatchLaunchMode.OnlineHost);
            if (!ValidateConfig(config))
                return;

            SetStatus("Creating online lobby...");
            NetworkSessionResult result = await NetworkSessionService.HostLobbyAsync(config);
            if (!result.Success)
            {
                SetStatus(result.Message);
                return;
            }

            _pendingOnlineHostConfig = config;
            _createdLobbyCode = result.JoinCode;
            GUIUtility.systemCopyBuffer = result.JoinCode;
            SetStatus("Код lobby: " + result.JoinCode + " (скопійовано). Натисни запуск, коли другий гравець підключиться.");
            SetButtonLabel(_hostOnlineButton, "ЗАПУСТИТИ МАТЧ");
        }

        private static bool SameOnlineConfig(MatchLaunchConfig current, MatchLaunchConfig original)
        {
            if (current == null || original == null || current.MapId != original.MapId || current.TeamMode != original.TeamMode ||
                current.Teams.Count != original.Teams.Count) return false;
            for (int i = 0; i < current.Teams.Count; i++)
            {
                var a = current.Teams[i]; var b = original.Teams[i];
                if (a.Team != b.Team || a.AllianceId != b.AllianceId || a.Controller != b.Controller ||
                    a.SpawnSlotIndex != b.SpawnSlotIndex || a.StartingResources != b.StartingResources || a.AiDifficulty != b.AiDifficulty)
                    return false;
            }
            return true;
        }

        private async void JoinOnlineMatch()
        {
            string joinCode = _joinCodeInput != null ? _joinCodeInput.text.Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(joinCode))
            {
                SetStatus("Enter join code.");
                return;
            }

            SetStatus("Joining lobby...");
            NetworkSessionResult result = await NetworkSessionService.JoinLobbyAsync(joinCode);
            SetStatus(result.Success ? "Connected. Waiting for host..." : result.Message);
        }

        private void LoadSelectedSave()
        {
            if (_saveDropdown == null || _saveDropdown.value < 0 || _saveDropdown.value >= _saveFiles.Count)
            {
                SetStatus("No save selected.");
                return;
            }

            string path = _saveFiles[_saveDropdown.value];
            if (!SaveGameFileIO.TryRead(path, out SaveGameSnapshot snapshot))
            {
                SetStatus("Failed to read save.");
                return;
            }

            MapDefinition map = _mapCatalog != null ? _mapCatalog.FindById(snapshot.mapId) : null;
            if (map == null)
            {
                SetStatus("Карта цього збереження більше недоступна.");
                return;
            }

            MatchLaunchContext.SetPendingSaveLoad(path, snapshot.ToLaunchConfig(map));
            LoadMap(map);
        }

        private void RefreshSaves()
        {
            SaveGameFileIO.GetSaveFiles(_saveFiles);

            if (_saveDropdown == null)
                return;

            _saveDropdown.ClearOptions();
            List<string> options = new();
            for (int i = 0; i < _saveFiles.Count; i++)
                options.Add(SaveGameFileIO.GetDisplayName(_saveFiles[i], _mapCatalog, i));

            if (options.Count == 0)
                options.Add("Немає збережень");

            _saveDropdown.AddOptions(options);
            _saveDropdown.interactable = _saveFiles.Count > 0;

            if (_loadSaveButton != null)
                _loadSaveButton.interactable = _saveFiles.Count > 0;
        }

        private void PopulateResolutions()
        {
            if (_resolutionDropdown == null)
                return;

            _resolutions.Clear();
            _resolutions.AddRange(Screen.resolutions);
            _resolutionDropdown.ClearOptions();

            List<string> options = new();
            int selectedIndex = 0;
            int savedWidth = PlayerPrefs.GetInt("Settings.ResolutionWidth", Screen.width);
            int savedHeight = PlayerPrefs.GetInt("Settings.ResolutionHeight", Screen.height);

            for (int i = 0; i < _resolutions.Count; i++)
            {
                Resolution resolution = _resolutions[i];
                options.Add($"{resolution.width} x {resolution.height}");
                if (resolution.width == savedWidth && resolution.height == savedHeight)
                    selectedIndex = i;
            }

            if (options.Count == 0)
            {
                _resolutions.Add(new Resolution { width = Screen.width, height = Screen.height });
                options.Add($"{Screen.width} x {Screen.height}");
            }

            _resolutionDropdown.AddOptions(options);
            _resolutionDropdown.value = selectedIndex;
        }

        private void ApplySelectedResolution()
        {
            if (_resolutionDropdown == null || _resolutionDropdown.value < 0 || _resolutionDropdown.value >= _resolutions.Count)
                return;

            Resolution resolution = _resolutions[_resolutionDropdown.value];
            if (!Application.isMobilePlatform)
                Screen.SetResolution(resolution.width, resolution.height, Screen.fullScreenMode);
            PlayerPrefs.SetInt("Settings.ResolutionWidth", resolution.width);
            PlayerPrefs.SetInt("Settings.ResolutionHeight", resolution.height);
            PlayerPrefs.Save();
            SetStatus("Resolution applied.");
        }

        private MatchLaunchConfig BuildConfig(MatchLaunchMode mode)
        {
            MapDefinition map = SelectedMap;
            if (map == null)
                return null;

            int resources = SelectedResources;
            int slotCount = ResolveVisibleSlotCount(map);
            List<TeamLaunchSlot> teams = new();
            int botNumber = 1;

            for (int i = 0; i < slotCount; i++)
            {
                if (i != 0 && IsSlotOpen(i))
                    continue;

                TeamControllerKind controller = i == 0 ? TeamControllerKind.LocalHuman : ResolveControllerKind(i, mode);
                AiDifficultyLevel difficulty = ResolveSlotDifficulty(i);
                string playerName = controller == TeamControllerKind.AI
                    ? "Bot " + botNumber++
                    : i == 0 ? "Player" : "Player " + (i + 1);

                teams.Add(new TeamLaunchSlot(
                    ResolveTeamType(i),
                    ResolveAllianceId(i, SelectedTeamMode),
                    controller,
                    i,
                    ResolveSpawnIndex(i),
                    playerName,
                    difficulty,
                    resources));
            }

            SkirmishTeamMode teamMode = ResolveTeamModeForConfig(teams.Count);
            return new MatchLaunchConfig(mode, teamMode, map, TeamType.Player, 0, teams);
        }

        private bool ValidateConfig(MatchLaunchConfig config)
        {
            if (config == null || config.Map == null)
            {
                SetStatus("Select a valid map.");
                return false;
            }

            if (string.IsNullOrWhiteSpace(config.Map.ScenePath))
            {
                SetStatus("Selected map has no scene path.");
                return false;
            }

            if (config.Teams.Count < 2)
            {
                SetStatus("Додай хоча б одного бота або гравця.");
                return false;
            }

            return true;
        }

        private void LoadMap(MapDefinition map)
        {
            SetStatus("Loading " + map.DisplayName + "...");
            SceneManager.LoadSceneAsync(map.ScenePath, LoadSceneMode.Single);
        }

        private MapDefinition SelectedMap =>
            _selectedMapIndex >= 0 && _selectedMapIndex < _visibleMaps.Count
                ? _visibleMaps[_selectedMapIndex]
                : _visibleMaps.Count > 0 ? _visibleMaps[0] : null;

        private SkirmishTeamMode SelectedTeamMode =>
            UsesMapDrivenMode
                ? ResolveModeForSelectedMap()
                : _availableTeamModes.Count > 0
                    ? _availableTeamModes[Mathf.Clamp(_teamModeDropdown != null ? _teamModeDropdown.value : 0, 0, _availableTeamModes.Count - 1)]
                    : SkirmishTeamMode.OneVsOne;

        private bool UsesMapDrivenMode => _teamModeDropdown == null || !_teamModeDropdown.gameObject.activeInHierarchy;

        private void AddAllMaps(List<MapDefinition> results)
        {
            results.Clear();

            if (_mapCatalog?.Maps == null)
                return;

            for (int i = 0; i < _mapCatalog.Maps.Count; i++)
            {
                MapDefinition map = _mapCatalog.Maps[i];
                if (map != null)
                    results.Add(map);
            }

            results.Sort((first, second) =>
            {
                int playerCompare = first.MaxPlayers.CompareTo(second.MaxPlayers);
                return playerCompare != 0
                    ? playerCompare
                    : string.Compare(first.DisplayName, second.DisplayName, System.StringComparison.Ordinal);
            });
        }

        private SkirmishTeamMode ResolveModeForSelectedMap()
        {
            MapDefinition map = SelectedMap;

            if (map?.SupportedModes == null || map.SupportedModes.Count == 0)
                return SkirmishTeamMode.OneVsOne;

            if (map.SupportsMode(SkirmishTeamMode.OneVsOne))
                return SkirmishTeamMode.OneVsOne;

            return map.SupportedModes[0];
        }

        private AiDifficultyLevel SelectedDifficulty =>
            _availableDifficulties.Count > 0
                ? _availableDifficulties[Mathf.Clamp(_difficultyDropdown != null ? _difficultyDropdown.value : _defaultDifficultyIndex, 0, _availableDifficulties.Count - 1)]
                : AiDifficultyLevel.Medium;

        private int SelectedResources
        {
            get
            {
                if (_resourcesDropdown == null)
                    return SelectedMap != null ? SelectedMap.DefaultStartingResources : 500;

                int index = _resourcesDropdown.value;
                if (_startingResourcePresets != null && index >= 0 && index < _startingResourcePresets.Count)
                    return Mathf.Max(0, _startingResourcePresets[index]);

                if (IsCustomResourceOption(index))
                {
                    return _customResourcesInput != null && int.TryParse(_customResourcesInput.text, out int custom)
                        ? Mathf.Max(0, custom)
                        : 500;
                }

                return SelectedMap != null ? SelectedMap.DefaultStartingResources : 500;
            }
        }

        private void EnsureEditableOptions()
        {
            if (_availableTeamModes == null)
                _availableTeamModes = new List<SkirmishTeamMode>();
            if (_availableTeamModes.Count == 0)
                _availableTeamModes.Add(SkirmishTeamMode.OneVsOne);
            if (!_availableTeamModes.Contains(SkirmishTeamMode.ThreeVsThree)) _availableTeamModes.Add(SkirmishTeamMode.ThreeVsThree);
            if (!_availableTeamModes.Contains(SkirmishTeamMode.FourVsFour)) _availableTeamModes.Add(SkirmishTeamMode.FourVsFour);

            if (_availableDifficulties == null)
                _availableDifficulties = new List<AiDifficultyLevel>();
            if (_availableDifficulties.Count == 0)
                _availableDifficulties.Add(AiDifficultyLevel.Medium);

            if (_startingResourcePresets == null)
                _startingResourcePresets = new List<int>();
            if (_startingResourcePresets.Count == 0)
                _startingResourcePresets.Add(500);
        }

        private static string FormatMode(SkirmishTeamMode mode)
        {
            return mode switch
            {
                SkirmishTeamMode.TwoVsTwo => "2 vs 2",
                SkirmishTeamMode.ThreeVsThree => "3 vs 3",
                SkirmishTeamMode.FourVsFour => "4 vs 4",
                SkirmishTeamMode.ThreePlayer => "3 гравці",
                _ => "1 vs 1"
            };
        }

        private static string FormatSupportedModes(MapDefinition map)
        {
            if (map == null || map.SupportedModes == null || map.SupportedModes.Count == 0)
                return "немає";

            List<string> modes = new();
            for (int i = 0; i < map.SupportedModes.Count; i++)
                modes.Add(FormatMode(map.SupportedModes[i]));
            return string.Join(", ", modes);
        }

        private static string FormatPlayerCount(int count)
        {
            return count == 1 ? "1 гравець" : count + " гравці";
        }

        private int MaxSlotRowCount => Mathf.Max(
            _slotSpawnLabels?.Count ?? 0,
            _slotControllerDropdowns?.Count ?? 0,
            _slotTeamDropdowns?.Count ?? 0,
            _slotDifficultyDropdowns?.Count ?? 0,
            4);

        private static int ResolveActiveSlotCount(MapDefinition map, SkirmishTeamMode mode)
        {
            int requested = Mathf.Max(2, (int)mode);
            return map != null ? Mathf.Clamp(requested, 2, map.MaxPlayers) : requested;
        }

        private static int ResolveVisibleSlotCount(MapDefinition map)
        {
            return map != null ? Mathf.Clamp(map.MaxPlayers, 2, 8) : 2;
        }

        private static TeamType ResolveTeamType(int slotIndex)
        {
            return slotIndex switch
            {
                0 => TeamType.Player,
                1 => TeamType.Enemy,
                2 => TeamType.Team3,
                3 => TeamType.Team4,
                4 => TeamType.Team5,
                5 => TeamType.Team6,
                6 => TeamType.Team7,
                _ => TeamType.Team8
            };
        }

        private int ResolveAllianceId(int slotIndex, SkirmishTeamMode mode)
        {
            TMP_Dropdown dropdown = slotIndex >= 0 && slotIndex < _slotTeamDropdowns.Count
                ? _slotTeamDropdowns[slotIndex]
                : null;

            return dropdown != null && dropdown.options.Count > 0
                ? Mathf.Clamp(dropdown.value + 1, 1, dropdown.options.Count)
                : ResolveDefaultAllianceIndex(slotIndex, mode) + 1;
        }

        private TeamControllerKind ResolveControllerKind(int slotIndex, MatchLaunchMode mode)
        {
            if (slotIndex == 0)
                return TeamControllerKind.LocalHuman;

            TMP_Dropdown dropdown = slotIndex >= 0 && slotIndex < _slotControllerDropdowns.Count
                ? _slotControllerDropdowns[slotIndex]
                : null;

            if (dropdown != null && dropdown.value == 0)
                return mode == MatchLaunchMode.OnlineHost ? TeamControllerKind.RemoteHuman : TeamControllerKind.LocalHuman;

            return TeamControllerKind.AI;
        }

        private AiDifficultyLevel ResolveSlotDifficulty(int slotIndex)
        {
            TMP_Dropdown dropdown = slotIndex >= 0 && slotIndex < _slotDifficultyDropdowns.Count
                ? _slotDifficultyDropdowns[slotIndex]
                : null;

            int index = dropdown != null ? dropdown.value : _defaultDifficultyIndex;
            return _availableDifficulties.Count > 0
                ? _availableDifficulties[Mathf.Clamp(index, 0, _availableDifficulties.Count - 1)]
                : AiDifficultyLevel.Medium;
        }

        private static int ResolveDefaultAllianceIndex(int slotIndex, SkirmishTeamMode mode)
        {
            if ((int)mode >= 4)
                return slotIndex % 2;

            return Mathf.Clamp(slotIndex, 0, 3);
        }

        private static int ResolveDefaultControllerIndex(int slotIndex)
        {
            if (slotIndex == 0)
                return 0;

            return slotIndex == 1 ? 1 : 2;
        }

        private bool IsSlotOpen(int slotIndex)
        {
            if (slotIndex <= 0)
                return false;

            TMP_Dropdown dropdown = slotIndex >= 0 && slotIndex < _slotControllerDropdowns.Count
                ? _slotControllerDropdowns[slotIndex]
                : null;

            return dropdown != null && dropdown.value == 2;
        }

        private void SetSlotRowActive(int slotIndex, bool active, int visibleCount)
        {
            Transform row = null;
            if (slotIndex >= 0 && slotIndex < _slotSpawnLabels.Count && _slotSpawnLabels[slotIndex] != null)
                row = _slotSpawnLabels[slotIndex].transform.parent;
            else if (slotIndex >= 0 && slotIndex < _slotControllerDropdowns.Count && _slotControllerDropdowns[slotIndex] != null)
                row = _slotControllerDropdowns[slotIndex].transform.parent;

            if (row is RectTransform rect && row.parent != null && row.parent.name == "PlayersSection")
            {
                float top = .72f - slotIndex * (visibleCount > 4 ? .085f : .14f);
                float height = visibleCount > 4 ? .073f : .105f;
                rect.anchorMin = new Vector2(.035f, top-height);
                rect.anchorMax = new Vector2(.965f, top);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
            if (row != null && row.gameObject.activeSelf != active)
                row.gameObject.SetActive(active);
        }

        private static SkirmishTeamMode ResolveTeamModeForConfig(int activeTeamCount)
        {
            if (activeTeamCount >= 7) return SkirmishTeamMode.FourVsFour;
            if (activeTeamCount >= 5) return SkirmishTeamMode.ThreeVsThree;
            if (activeTeamCount >= 4)
                return SkirmishTeamMode.TwoVsTwo;

            if (activeTeamCount >= 3)
                return SkirmishTeamMode.ThreePlayer;

            return SkirmishTeamMode.OneVsOne;
        }

        private void ResetSlotTeamsForMode()
        {
            for (int i = 0; i < _slotTeamDropdowns.Count; i++)
            {
                TMP_Dropdown dropdown = _slotTeamDropdowns[i];
                if (dropdown != null && dropdown.options.Count > 0)
                    dropdown.SetValueWithoutNotify(ResolveDefaultAllianceIndex(i, SelectedTeamMode));
            }
        }

        private static void SetDropdownOptions(TMP_Dropdown dropdown, List<string> options, int value)
        {
            if (dropdown == null)
                return;

            dropdown.ClearOptions();
            dropdown.AddOptions(options);
            dropdown.SetValueWithoutNotify(Mathf.Clamp(value, 0, Mathf.Max(0, options.Count - 1)));
        }

        private void ShowPanel(GameObject panel)
        {
            if (panel != _skirmishPanel || _activeSetupMode != MatchLaunchMode.OnlineHost)
                ClearPendingOnlineLobby();
            if (NetworkSessionService.IsOnline && panel != _onlinePanel &&
                (panel != _skirmishPanel || _activeSetupMode != MatchLaunchMode.OnlineHost))
                _ = NetworkSessionService.LeaveAsync();

            SetActive(_mainPanel, panel == _mainPanel);
            SetActive(_skirmishModePanel, panel == _skirmishModePanel);
            SetActive(_skirmishPanel, panel == _skirmishPanel);
            SetActive(_onlinePanel, panel == _onlinePanel);
            SetActive(_loadPanel, panel == _loadPanel);
            SetActive(_settingsPanel, panel == _settingsPanel);
            SetActive(_startOfflineButton != null ? _startOfflineButton.gameObject : null,
                panel == _skirmishPanel && _activeSetupMode == MatchLaunchMode.OfflineBots);
            SetActive(_hostOnlineButton != null ? _hostOnlineButton.gameObject : null,
                panel == _skirmishPanel && _activeSetupMode == MatchLaunchMode.OnlineHost);
            SetStatus(string.Empty);
        }

        private void ClearPendingOnlineLobby()
        {
            _pendingOnlineHostConfig = null;
            _createdLobbyCode = string.Empty;
            SetButtonLabel(_hostOnlineButton, "СТВОРИТИ LOBBY");
        }

        private void SetStatus(string message)
        {
            if (_statusText != null)
                _statusText.text = message;
        }

        private static void SetButtonLabel(Button button, string label)
        {
            if (button == null)
                return;

            TMP_Text text = button.GetComponentInChildren<TMP_Text>(true);
            if (text != null)
                text.text = label;
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null)
                target.SetActive(active);
        }

        private static void Add(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button != null)
                button.onClick.AddListener(action);
        }

        private static void Remove(Button button)
        {
            if (button != null)
                button.onClick.RemoveAllListeners();
        }

        private static void AddDropdownListener(TMP_Dropdown dropdown, UnityEngine.Events.UnityAction action)
        {
            if (dropdown != null)
                dropdown.onValueChanged.AddListener(_ => action());
        }

        private static void ExitGame()
        {
#if UNITY_EDITOR
            EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
