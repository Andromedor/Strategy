using System.Collections.Generic;
using Strategy.Core;
using Strategy.Buildings;
using TMPro;
using Strategy.Units;
using UnityEngine;
using UnityEngine.UI;

using Strategy.Data;
using Strategy.UI;
namespace Strategy.UI
{
    /// <summary>
    /// Нижня HUD-панель, що показує контекстну інформацію про поточний вибір.
    /// Обробляє вибір одного/кількох юнітів, заводів, будівельних центрів та аванпостів,
    /// опитуючи живі дані з частотою ~4 Гц для підтримки актуальності здоров'я та прогресу захоплення.
    /// </summary>
    public class SelectionInfoPanelUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _subtitleText;
        [SerializeField] private TMP_Text _statsText;
        [SerializeField] private Button _repairButton;
        [SerializeField] private TMP_Text _repairLabel;
        private readonly List<GameObject> _repairSelection = new();
        private Vector2 _statsOriginalOffset;
        private bool _repairVisible;
        [SerializeField] private Transform _compactListRoot;
        [SerializeField] private TMP_Text _compactListTextPrefab;
        [SerializeField] private Transform _unitCardRoot;
        [SerializeField] private SelectionUnitCardUI _unitCardPrefab;
        [SerializeField, Min(1)] private int _maxVisibleUnitCards = 8;

        private readonly List<GameObject> _selectedUnits = new();
        private readonly List<TMP_Text> _compactRows = new();
        private readonly List<SelectionUnitCardUI> _unitCards = new();
        private readonly List<SelectionUnitGroup> _unitGroups = new();
        private readonly List<SelectionUnitCardViewModel> _visibleCardModels = new();
        private Object _selectedObject;
        private float _nextRefreshTime;
        private bool _unitsChanged;

        private SquadPanelUI _orders;

        private void Awake()
        {
            if (_statsText) _statsOriginalOffset = _statsText.rectTransform.offsetMax;
            var canvas = GetComponentInParent<Canvas>();
            var registry = Resources.Load<GameAssetRegistry>("GameAssetRegistry");
            if (canvas && registry && registry.SquadPanel)
                _orders = Instantiate(registry.SquadPanel, canvas.rootCanvas.transform, false);
        }

        private void OnDestroy()
        {
            if (_orders) Destroy(_orders.gameObject);
        }

        private void OnEnable()
        {
            EventManager.OnSelectionChanged += OnSupportSelected;
            if (_repairButton) _repairButton.onClick.AddListener(ToggleRepair);
            EventManager.OnUnitSelected += OnUnitSelected;
            EventManager.OnUnitDeselected += OnUnitDeselected;
            EventManager.OnFactorySelected += OnFactorySelected;
            EventManager.OnConstructionCenterSelected += OnConstructionCenterSelected;
            EventManager.OnOutpostSelected += OnOutpostSelected;
            EventManager.OnConstructionClosed += OnConstructionClosed;
            EventManager.OnBuildingDestroyed += OnBuildingDestroyed;
            ShowIdle();
        }

        private void OnDisable()
        {
            EventManager.OnSelectionChanged -= OnSupportSelected;
            if (_repairButton) _repairButton.onClick.RemoveListener(ToggleRepair);
            _repairSelection.Clear();
            SetRepairVisible(false);
            EventManager.OnUnitSelected -= OnUnitSelected;
            EventManager.OnUnitDeselected -= OnUnitDeselected;
            EventManager.OnFactorySelected -= OnFactorySelected;
            EventManager.OnConstructionCenterSelected -= OnConstructionCenterSelected;
            EventManager.OnOutpostSelected -= OnOutpostSelected;
            EventManager.OnConstructionClosed -= OnConstructionClosed;
            EventManager.OnBuildingDestroyed -= OnBuildingDestroyed;
        }

        private void LateUpdate()
        {
            // Під час виділення рамкою надходить подія для кожного юніта. Картки будуємо один раз за кадр.
            if (!_unitsChanged && Time.unscaledTime < _nextRefreshTime)
                return;

            _nextRefreshTime = Time.unscaledTime + 0.25f;
            RefreshRepair();

            if (_unitsChanged || _selectedUnits.Count > 0)
            {
                int previousCount = _selectedUnits.Count;
                RemoveDeadUnits();
                if (_unitsChanged || _selectedUnits.Count != previousCount || _selectedUnits.Count == 1)
                    RefreshUnits();
            }
            else if (_selectedObject != null)
                RefreshObject();
        }

        /// <summary>Додає юніт до списку вибору та оновлює відображення.</summary>
        private void OnUnitSelected(GameObject unit)
        {
            if (unit == null || _selectedUnits.Contains(unit))
                return;

            _selectedObject = null;
            _selectedUnits.Add(unit);
            _unitsChanged = true;
        }

        /// <summary>Видаляє юніт із вибору та або оновлює решту списку, або показує стан бездіяльності.</summary>
        private void OnUnitDeselected(GameObject unit)
        {
            if (_selectedUnits.Remove(unit))
                _unitsChanged = true;
        }

        /// <summary>Перемикає відображення на інформацію про завод, очищуючи будь-який вибір юнітів.</summary>
        private void OnSupportSelected(IReadOnlyList<GameObject> selection)
        {
            _repairSelection.Clear();
            if (selection.Count == 1 && selection[0]) _repairSelection.Add(selection[0]);
            RefreshRepair();
            if (selection.Count != 1 || !selection[0]) return;
            if (selection[0].TryGetComponent(out SupportCenter center))
            {
                ClearUnits();
                _selectedObject = center;
                RefreshObject();
            }
            else if(selection[0].TryGetComponent(out BuildingHealth health) &&
                (health.GetComponent<DefenseEmplacement>() || health.GetComponent<BattlefieldInterior>()))
            {
                ClearUnits();
                _selectedObject=health;
                RefreshObject();
            }
        }

        private void SetRepairVisible(bool visible)
        {
            if (!_repairButton) return;
            _repairButton.gameObject.SetActive(visible);
            if (_repairVisible == visible) return;
            _repairVisible = visible;
            if (_statsText)
                _statsText.rectTransform.offsetMax = _statsOriginalOffset - new Vector2(visible ? 132f : 0f, 0);
        }

        private void RefreshRepair()
        {
            if (!_repairButton || !_repairLabel) return;
            var team = LocalPlayerContext.LocalTeam;
            int cost = 0;
            bool hasActive = false, canStart = false, anyDamaged = false;
            foreach (var actor in _repairSelection)
            {
                if (!PaidRepair.TryQuote(actor, team, out int remaining, out bool atBase)) continue;
                anyDamaged = true;
                if (PaidRepair.IsRepairingActor(actor)) hasActive = true;
                if (atBase)
                {
                    cost += remaining;
                    canStart = true;
                }
            }
            SetRepairVisible(anyDamaged);
            if (!anyDamaged) return;
            bool affordable = ResourceManager.Instance && ResourceManager.Instance.GetResource(team) > 0;
            _repairButton.interactable = hasActive || (canStart && affordable);
            _repairLabel.text = hasActive ? "Зупинити ремонт" : !canStart ? "Ремонт на базі" :
                !affordable ? "Бракує ресурсів" : $"Ремонт ≈ {cost}";
        }

        private void ToggleRepair()
        {
            var team = LocalPlayerContext.LocalTeam;
            bool stop = false;
            foreach (var actor in _repairSelection)
                if (PaidRepair.IsRepairingActor(actor)) { stop = true; break; }
            var targets = new List<GameObject>();
            foreach (var actor in _repairSelection)
                if (actor && (stop ? PaidRepair.IsRepairingActor(actor) :
                    PaidRepair.TryQuote(actor, team, out _, out bool atBase) && atBase)) targets.Add(actor);
            if (targets.Count == 0) return;
            var command = PlayerCommand.Order(PlayerCommandType.Repair, team, LocalPlayerContext.LocalPlayerId,
                targets, option: stop ? 0 : 1);
            CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute);
            RefreshRepair();
        }

        private void OnFactorySelected(BuildingProduction factory)
        {
            ClearUnits();
            _selectedObject = factory;
            RefreshObject();
        }

        /// <summary>Перемикає відображення на інформацію про будівельний центр, очищуючи будь-який вибір юнітів.</summary>
        private void OnConstructionCenterSelected(ConstructionCenter center)
        {
            ClearUnits();
            _selectedObject = center;
            RefreshObject();
        }

        /// <summary>Перемикає відображення на інформацію про аванпост, очищуючи будь-який вибір юнітів.</summary>
        private void OnOutpostSelected(Outpost outpost)
        {
            ClearUnits();
            _selectedObject = outpost;
            RefreshObject();
        }

        /// <summary>
        /// Закриття будівельної панелі не повинно скидати відображення юнітів:
        /// SelectionManager будівель також отримує mouse release після drag-select юнітів.
        /// </summary>
        private void OnConstructionClosed()
        {
            _selectedObject = null;

            if (_selectedUnits.Count == 0)
                ShowIdle();
        }

        private void OnBuildingDestroyed(GameObject building)
        {
            if (building == null)
                return;

            if (_selectedObject is Component component && component.gameObject == building)
                ShowIdle();
        }

        /// <summary>Скидає панель до стандартного тексту-заповнювача "немає вибору".</summary>
        private void ShowIdle()
        {
            ClearUnits();
            _selectedObject = null;
            SetInfoTextVisible(true);
            SetText("Не вибрано", "Виберіть загін або споруду", "");
        }

        private void RefreshUnits()
        {
            _unitsChanged = false;

            if (_selectedUnits.Count == 0)
            {
                ShowIdle();
                return;
            }

            if (_selectedUnits.Count == 1)
            {
                RefreshSingleUnit(_selectedUnits[0]);
                return;
            }

            SetInfoTextVisible(false);
            SetText(string.Empty, string.Empty, string.Empty);
            SetCompactRows(null);
            SetUnitCards(BuildUnitCardModels());
        }

        private void RefreshSingleUnit(GameObject unit)
        {
            if (unit == null)
            {
                ShowIdle();
                return;
            }

            UnitCombat combat = unit.GetComponent<UnitCombat>();
            UnitData data = combat != null ? combat.UnitData : null;
            TeamComponent team = unit.GetComponent<TeamComponent>();

            SetInfoTextVisible(true);
            if (combat && combat.Squad != null)
            {
                var squad = combat.Squad;
                float health = 0, max = 0;
                var arms = new int[5];
                foreach (var m in squad.Members)
                {
                    if (!m) continue;
                    health += m.CurrentHealth;
                    max += m.MaxHealth;
                    if (m.WeaponData) arms[(int)m.WeaponData.Weapon]++;
                }
                SetText(squad.Data.Title, $"{squad.Count}/{squad.Capacity}   HP {health:0}/{max:0}",
                    $"Вакансії {squad.Capacity - squad.Count}    Карабіни {arms[0]}    Снайперські {arms[1]}\nПТ {arms[2]}    Ближній бій {arms[3]+arms[4]}    Без зброї {squad.Count-arms[0]-arms[1]-arms[2]-arms[3]-arms[4]}");
                SetCompactRows(null);
                SetUnitCards(null);
                return;
            }
            SetText(
                ResolveUnitDisplayName(data, unit),
                FormatOwner(team, "unit"),
                FormatUnitStats(combat, data));
            SetCompactRows(null);
            SetUnitCards(null);
        }

        private static string FormatOwner(TeamComponent team, string role)
        {
            string owner = team != null ? team.Team.ToString() : "Player";
            return team != null && team.TryGetComponent(out Strategy.Presentation.TeamLivery livery)
                ? $"{owner} · {livery.FactionName}" : $"{owner} {role}";
        }

        /// <summary>
        /// Відображає інформаційний текст для поточного вибраного не-юніт об'єкта (завод, будівельний центр
        /// або аванпост), зіставляючи шаблон за типом виконання <see cref="_selectedObject"/>.
        /// </summary>
        private void RefreshObject()
        {
            if (_selectedObject is SupportCenter support && support)
            {
                SetInfoTextVisible(true);
                string description = support.Medical ? "Лікує живих бійців на базі. Поповнення замовляйте в загоні." :
                    "Дослідження діють на всі загони команди.";
                SetText(support.GetComponent<BuildingGridOccupancy>().BuildingData.BuildingName,
                    FormatOwner(support.GetComponent<TeamComponent>(), "центр"),
                    $"{FormatHealth(support.GetComponent<BuildingHealth>())}\n{description}");
                SetCompactRows(null);
                SetUnitCards(null);
                return;
            }
            if (_selectedObject is BuildingHealth defensive)
            {
                SetInfoTextVisible(true);
                var team=defensive.GetComponent<TeamComponent>();
                var occupancy=defensive.GetComponent<BuildingGridOccupancy>();
                var tower=defensive.GetComponent<DefenseEmplacement>();
                var shelter=defensive.GetComponent<BattlefieldInterior>();
                string detail = "";
                if (tower && tower.Profile)
                {
                    bool isManual = tower.HasManualTarget || tower.HasManualPoint;
                    string mode = isManual ? "Ручна ціль" : "Автооборона";
                    string instruction = BattleTouchInput.Enabled ? "Тап: ціль | повторний тап: авто" :
                        "ПКМ: ціль | H: авто";
                    if (tower.Profile.Role == DefenseRole.Area) instruction += " | ґрунт: обстріл";
                    detail = $"{mode} | дальність {tower.Profile.Range:0} | {tower.Profile.Interval:0.#} с\n{instruction}";
                }
                else if (shelter) detail = $"Піхотне укриття | місць: {shelter.Capacity}";
                SetText(occupancy && occupancy.BuildingData?occupancy.BuildingData.BuildingName:GetDisplayName(defensive.name),
                    FormatOwner(team,"оборона"),FormatHealth(defensive)+"\n"+detail);
                SetCompactRows(null);
                SetUnitCards(null);
                return;
            }

            if (_selectedObject is BuildingProduction factory)
            {
                SetInfoTextVisible(true);
                TeamComponent team = factory.GetComponent<TeamComponent>();
                BuildingHealth health = factory.GetComponent<BuildingHealth>();
                int itemCount = factory.Items.Count;
                SetText(
                    factory.TryGetComponent(out BuildingGridOccupancy grid) && grid.BuildingData != null &&
                    !string.IsNullOrWhiteSpace(grid.BuildingData.BuildingName) ? grid.BuildingData.BuildingName : GetDisplayName(factory.name),
                    FormatOwner(team, "production"),
                    $"{FormatHealth(health)}\nВиробництво: {itemCount} типів\nЧерга: {factory.PendingWorkCount}");
                SetCompactRows(null);
                SetUnitCards(null);
                return;
            }

            if (_selectedObject is ConstructionCenter center)
            {
                SetInfoTextVisible(true);
                TeamComponent team = center.GetComponent<TeamComponent>();
                BuildingHealth health = center.GetComponent<BuildingHealth>();
                SetText(
                    GetDisplayName(center.name),
                    FormatOwner(team, "construction center"),
                    $"{FormatHealth(health)}\nРадіус будівництва: {FormatNumber(center.BuildRadius)}");
                SetCompactRows(null);
                SetUnitCards(null);
                return;
            }

            if (_selectedObject is Outpost outpost)
            {
                SetInfoTextVisible(true);
                string owner = outpost.Owner.HasValue ? outpost.Owner.Value.ToString() : "Neutral";
                string state = outpost.IsUpgraded ? "Upgraded" : "Standard";
                SetText(
                    GetDisplayName(outpost.name),
                    owner + " capture point",
                    $"{state}\nIncome {FormatNumber(outpost.CurrentResourcePerMinute)}/min\n" +
                    $"Capture {FormatNumber(outpost.CaptureProgress * 100f)}%");
                SetCompactRows(null);
                SetUnitCards(null);
                return;
            }

            ShowIdle();
        }

        /// <summary>Очищає список вибраних юнітів та видаляє рядки компактного списку.</summary>
        private void ClearUnits()
        {
            _unitsChanged = false;
            _selectedUnits.Clear();
            _unitGroups.Clear();
            _visibleCardModels.Clear();
            SetCompactRows(null);
            SetUnitCards(null);
        }

        /// <summary>Видаляє нульові (знищені) записи зі списку вибраних юнітів.</summary>
        private void RemoveDeadUnits()
        {
            for (int i = _selectedUnits.Count - 1; i >= 0; i--)
            {
                if (_selectedUnits[i] == null)
                    _selectedUnits.RemoveAt(i);
            }
        }

        /// <summary>Призначає текст полям заголовка, підзаголовка та характеристик.</summary>
        private void SetText(string title, string subtitle, string stats)
        {
            if (_titleText != null)
                _titleText.text = title;

            if (_subtitleText != null)
                _subtitleText.text = subtitle;

            if (_statsText != null)
                _statsText.text = stats;
        }

        private void SetInfoTextVisible(bool visible)
        {
            if (_titleText != null)
                _titleText.gameObject.SetActive(visible);

            if (_subtitleText != null)
                _subtitleText.gameObject.SetActive(visible);

            if (_statsText != null)
                _statsText.gameObject.SetActive(visible);
        }

        /// <summary>
        /// Знищує старі мітки компактних рядків та створює новий набір з <paramref name="rows"/>.
        /// Передача null очищає список без створення нових записів.
        /// </summary>
        private void SetCompactRows(List<string> rows)
        {
            if (_compactListRoot == null || _compactListTextPrefab == null)
                return;

            for (int i = 0; i < _compactRows.Count; i++)
            {
                if (_compactRows[i] != null)
                    Destroy(_compactRows[i].gameObject);
            }

            _compactRows.Clear();

            if (rows == null)
                return;

            for (int i = 0; i < rows.Count; i++)
            {
                TMP_Text row = Instantiate(_compactListTextPrefab, _compactListRoot);
                row.text = rows[i];
                row.gameObject.SetActive(true);
                _compactRows.Add(row);
            }
        }

        private List<SelectionUnitCardViewModel> BuildUnitCardModels()
        {
            _unitGroups.Clear();

            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                GameObject unit = _selectedUnits[i];

                if (unit == null)
                    continue;

                UnitCombat combat = unit.GetComponent<UnitCombat>();
                UnitData data = combat != null ? combat.UnitData : null;
                string fallbackName = data == null ? GetDisplayName(unit.name) : null;
                var icon = data ? data.SelectionIcon : null;
                if (combat && combat.Squad != null)
                {
                    fallbackName = combat.Squad.Data.Title;
                    data = null;
                }
                int groupIndex = FindGroupIndex(data, fallbackName);

                if (groupIndex >= 0)
                {
                    _unitGroups[groupIndex].Count++;
                    continue;
                }

                string displayName = fallbackName ?? ResolveUnitDisplayName(data, unit);
                _unitGroups.Add(new SelectionUnitGroup(
                    data,
                    displayName,
                    icon,
                    ResolveFallbackText(data, displayName),
                    1));
            }

            _visibleCardModels.Clear();
            int maxCards = Mathf.Max(1, _maxVisibleUnitCards);
            int regularCards = _unitGroups.Count <= maxCards ? _unitGroups.Count : maxCards - 1;

            for (int i = 0; i < regularCards; i++)
            {
                SelectionUnitGroup group = _unitGroups[i];
                _visibleCardModels.Add(new SelectionUnitCardViewModel(
                    group.DisplayName,
                    group.Icon,
                    group.FallbackText,
                    group.Count));
            }

            if (_unitGroups.Count > maxCards)
            {
                int hiddenCount = 0;

                for (int i = regularCards; i < _unitGroups.Count; i++)
                    hiddenCount += _unitGroups[i].Count;

                _visibleCardModels.Add(new SelectionUnitCardViewModel("More", null, "+", hiddenCount));
            }

            return _visibleCardModels;
        }

        private int FindGroupIndex(UnitData data, string fallbackName)
        {
            for (int i = 0; i < _unitGroups.Count; i++)
            {
                SelectionUnitGroup group = _unitGroups[i];
                if (group.Data == data && (data != null || group.DisplayName == fallbackName))
                    return i;
            }

            return -1;
        }

        private void SetUnitCards(List<SelectionUnitCardViewModel> models)
        {
            if (_unitCardRoot == null || _unitCardPrefab == null)
                return;

            int desiredCount = models != null ? models.Count : 0;
            _unitCardRoot.gameObject.SetActive(desiredCount > 0);

            while (_unitCards.Count < desiredCount)
            {
                SelectionUnitCardUI card = Instantiate(_unitCardPrefab, _unitCardRoot);
                _unitCards.Add(card);
            }

            for (int i = 0; i < _unitCards.Count; i++)
            {
                SelectionUnitCardUI card = _unitCards[i];

                if (card == null)
                    continue;

                bool active = i < desiredCount;
                card.gameObject.SetActive(active);

                if (active)
                    card.SetData(models[i]);
            }
        }

        private static string ResolveUnitDisplayName(UnitData data, GameObject unit)
        {
            if (data != null)
            {
                if (!string.IsNullOrWhiteSpace(data.DisplayName))
                    return data.DisplayName;

                if (!string.IsNullOrWhiteSpace(data.name))
                    return GetDisplayName(data.name);
            }

            return unit != null ? GetDisplayName(unit.name) : "Unknown";
        }

        private static string ResolveFallbackText(UnitData data, string displayName)
        {
            if (data != null && !string.IsNullOrWhiteSpace(data.SelectionFallbackText))
                return data.SelectionFallbackText;

            return BuildInitials(displayName);
        }

        private static string BuildInitials(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
                return "UNIT";

            string[] words = displayName.Split(' ');
            string result = string.Empty;

            for (int i = 0; i < words.Length && result.Length < 3; i++)
            {
                if (!string.IsNullOrWhiteSpace(words[i]))
                    result += char.ToUpperInvariant(words[i][0]);
            }

            if (!string.IsNullOrWhiteSpace(result))
                return result;

            return displayName.Length <= 3
                ? displayName.ToUpperInvariant()
                : displayName.Substring(0, 3).ToUpperInvariant();
        }

        /// <summary>Видаляє суфікси Unity та внутрішні угоди про іменування з назви GameObject для відображення.</summary>
        private static string GetDisplayName(string objectName)
        {
            if (string.IsNullOrWhiteSpace(objectName))
                return "Unknown";

            return objectName
                .Replace("(Clone)", string.Empty)
                .Replace("_yup", string.Empty)
                .Replace("unit_", string.Empty)
                .Replace("struct_", string.Empty)
                .Replace("_", " ")
                .Trim();
        }

        /// <summary>Форматує число з плаваючою точкою як ціле, якщо воно ціле, інакше до двох знаків після коми.</summary>
        private static string FormatNumber(float value)
        {
            return Mathf.Approximately(value, Mathf.Round(value))
                ? Mathf.RoundToInt(value).ToString()
                : value.ToString("0.##");
        }

        private static string FormatHealth(BuildingHealth health)
        {
            if (health == null)
                return "HP: n/a";

            return $"HP: {FormatNumber(health.CurrentHealth)} / {FormatNumber(health.MaxHealth)}";
        }

        private static string FormatUnitStats(UnitCombat combat, UnitData data)
        {
            if (combat == null || data == null)
                return "HP: n/a\nDamage: n/a";

            string hp = $"HP: {FormatNumber(combat.CurrentHealth)} / {FormatNumber(combat.MaxHealth)}";
            if (data.IsInfantry)
            {
                if (combat.TryGetComponent(out InfantryLoadout gear) && gear.Wounded) hp += " · Поранення";
                data = combat.WeaponData;
                if (data == null) return hp + "\nБез зброї\nПКМ біля зброї, щоб підібрати";
                string bonus = data.ArmourMultiplier > 1 ? $" ×{FormatNumber(data.ArmourMultiplier)} проти техніки" : "";
                return $"{hp}\n{data.WeaponName}\nШкода {FormatNumber(data.Damage)}{bonus}\nДальність {FormatNumber(data.AttackRange)}";
            }
            return
                hp + "\n" +
                $"Damage: {FormatNumber(data.Damage)}\n" +
                $"Range: {FormatNumber(data.AttackRange)}\n" +
                $"Attack delay: {FormatNumber(data.AttackDelay)}s\n" +
                $"Speed: {FormatNumber(data.Speed)}";
        }

        private sealed class SelectionUnitGroup
        {
            public SelectionUnitGroup(UnitData data, string displayName, Sprite icon, string fallbackText, int count)
            {
                Data = data;
                DisplayName = displayName;
                Icon = icon;
                FallbackText = fallbackText;
                Count = count;
            }

            public UnitData Data { get; }
            public string DisplayName { get; }
            public Sprite Icon { get; }
            public string FallbackText { get; }
            public int Count { get; set; }
        }
    }
}
