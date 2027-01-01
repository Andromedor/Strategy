using System.Collections.Generic;
using Strategy.Data;
using Strategy.Core;
using Strategy.Buildings;
using TMPro;
using Strategy.Units;
using UnityEngine;
using UnityEngine.UI;

using Strategy.UI;
namespace Strategy.UI
{
    public enum ProductionCategory { All, Infantry, Vehicles }

    /// <summary>Показує каталог підрозділів і черги доступних виробників команди.</summary>
    public class ProductionPanelUI : MonoBehaviour
    {
        [Header("UI")]
        [SerializeField] private Transform _contentRoot;
        [SerializeField] private ProductionButtonUI _buttonPrefab;
        [SerializeField] private TMP_Text _emptyText;
        [SerializeField] private TeamType _team = TeamType.Player;
        [SerializeField] private TMP_FontAsset _fontAsset;
        [SerializeField] private Sprite _buttonSprite;
        [SerializeField, Min(0.03f)] private float _productionStateRefreshInterval = 0.1f;

        private readonly List<ProductionButtonUI> _buttons = new();
        private readonly Stack<ProductionButtonUI> _spareButtons = new();
        private readonly List<BuildingProduction> _selectedFactories = new();
        private readonly List<ProductionItemData> _displayItems = new();
        private readonly List<GameObject> _factoryCommandTargets = new();
        private BuildingProduction _currentFactory;
        private ProductionCategory _category;
        private GameAssetRegistry _registry;
        private readonly List<BuildingProduction> _eligibleFactories = new();

        public void SetCategory(ProductionCategory category)
        {
            _category = category;
            if (isActiveAndEnabled) RebuildForCurrentSelection();
        }

        private static ProductionCategory CategoryOf(ProductionItemData item) =>
            item.Squad || (item.UnitData && item.UnitData.IsInfantry)
                ? ProductionCategory.Infantry : ProductionCategory.Vehicles;

        private bool MatchesCategory(ProductionItemData item) =>
            IsValidProductionItem(item) && (_category == ProductionCategory.All || _category == CategoryOf(item));

        private void Awake() => _registry = Resources.Load<GameAssetRegistry>("GameAssetRegistry");
        private float _nextProductionStateRefreshTime;

        private void OnEnable()
        {
            EventManager.OnFactorySelected += OpenFactory;
            EventManager.OnSelectionChanged += OnSelectionChanged;
            ResourceManager.OnTeamResourceChanged += OnTeamResourceChanged;
            BuildingProduction.FactoriesChanged += RefreshCurrentFactory;
            ApplyLayout();
            // Вкладка визначає категорію; вибрана споруда лише визначає виробника.
            PruneSelectedFactories();
            _currentFactory = GetInitialFactory();
            var selected = SelectionManager.SelectedFactory;
            if (!selected || _selectedFactories.Count == 0 || _selectedFactories[0] != selected)
            {
                _selectedFactories.Clear();
                if (selected && BelongsToTeam(selected)) _selectedFactories.Add(selected);
            }
            RebuildForCurrentSelection();
        }

        private void OnDisable()
        {
            EventManager.OnFactorySelected -= OpenFactory;
            EventManager.OnSelectionChanged -= OnSelectionChanged;
            ResourceManager.OnTeamResourceChanged -= OnTeamResourceChanged;
            BuildingProduction.FactoriesChanged -= RefreshCurrentFactory;
        }

        private void Update()
        {
            if (_buttons.Count == 0 || Time.unscaledTime < _nextProductionStateRefreshTime)
                return;

            _nextProductionStateRefreshTime = Time.unscaledTime + _productionStateRefreshInterval;
            RefreshProductionStates();
        }

        /// <summary>
        /// Повторно визначає, який завод відображати, після додавання або видалення заводу зі сцени.
        /// Повертається до <see cref="GetInitialFactory"/>, якщо поточний завод стає недійсним.
        /// </summary>
        private void RefreshCurrentFactory()
        {
            PruneSelectedFactories();

            if (_selectedFactories.Count > 0)
            {
                RebuildForCurrentSelection();
                return;
            }

            _currentFactory = GetInitialFactory();
            RebuildForCurrentSelection();
        }

        private void OpenFactory(BuildingProduction factory)
        {
            if (factory != null && !BelongsToTeam(factory))
                factory = null;

            _currentFactory = factory;

            _selectedFactories.Clear();
            if (factory) _selectedFactories.Add(factory);
            SelectFactoryCategory(factory);
            RebuildForCurrentSelection();
        }

        private void SelectFactoryCategory(BuildingProduction factory)
        {
            if (_category == ProductionCategory.All || !factory) return;
            foreach (var item in factory.Items)
            {
                if (!IsValidProductionItem(item)) continue;
                _category = CategoryOf(item);
                break;
            }
        }

        /// <summary>
        /// Передає клік кнопки виробництва до черги заводу, потім оновлює доступність за ресурсами.
        /// </summary>
        private void OnItemClicked(ProductionItemData item)
        {
            if (item == null)
                return;

            _factoryCommandTargets.Clear();

            ResolveEligibleFactories(item);
            if (_eligibleFactories.Count == 0) return;
            for (int i = 0; i < _eligibleFactories.Count; i++)
                _factoryCommandTargets.Add(_eligibleFactories[i].gameObject);

            PlayerCommand command = PlayerCommand.ProduceUnit(
                ResolveTeam(),
                LocalPlayerContext.LocalPlayerId,
                _factoryCommandTargets,
                item);
            CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute);

            RefreshProductionStates();
        }

        private void OnTeamResourceChanged(TeamType team, int amount)
        {
            if (team == ResolveTeam()) RefreshProductionStates();
        }

        private void RefreshProductionStates()
        {
            int playerResource = ResourceManager.Instance != null ? ResourceManager.Instance.GetResource(ResolveTeam()) : 0;
            for (int i = 0; i < _buttons.Count; i++)
            {
                ProductionButtonUI button = _buttons[i];
                if (button == null)
                    continue;

                ResolveEligibleFactories(button.Item);
                // Заборонені накази не передаються до черги; авторитетний виконавець перевіряє повторно.
                string reason = _eligibleFactories.Count == 0
                    ? (CategoryOf(button.Item) == ProductionCategory.Infantry ? "Потрібна казарма" : "Потрібен завод")
                    : playerResource < button.Item.Cost ? "Бракує коштів" : string.Empty;
                button.SetAvailabilityReason(reason);
                button.SetProductionState(ProductionButtonStateAggregator.Build(_eligibleFactories, button.Item));
            }
        }

        private void ResolveEligibleFactories(ProductionItemData item)
        {
            _eligibleFactories.Clear();
            PruneSelectedFactories();
            foreach (var factory in _selectedFactories)
                if (factory.CanAcceptOrders && factory.TryResolveProductionItem(item, out _)) _eligibleFactories.Add(factory);
            if (_eligibleFactories.Count > 0) return;

            // Показуємо черги всіх придатних споруд. Виконавець команди вибере одну з них.
            foreach (var factory in BuildingProduction.All)
            {
                if (factory && factory.CanAcceptOrders && BelongsToTeam(factory) && factory.TryResolveProductionItem(item, out _))
                    _eligibleFactories.Add(factory);
            }
        }

        private void SyncButtons()
        {
            bool layoutChanged = _buttons.Count != _displayItems.Count;
            while (_buttons.Count > _displayItems.Count)
            {
                int last = _buttons.Count - 1;
                ProductionButtonUI button = _buttons[last];
                _buttons.RemoveAt(last);
                button.gameObject.SetActive(false);
                _spareButtons.Push(button);
            }

            for (int i = 0; i < _displayItems.Count; i++)
            {
                if (i == _buttons.Count)
                {
                    ProductionButtonUI button = _spareButtons.Count > 0
                        ? _spareButtons.Pop()
                        : Instantiate(_buttonPrefab, _contentRoot);
                    button.SetStyle(_fontAsset, _buttonSprite);
                    _buttons.Add(button);
                }

                ProductionButtonUI current = _buttons[i];
                if (current.Item != _displayItems[i])
                    current.Initialize(_displayItems[i], OnItemClicked);

                if (!current.gameObject.activeSelf)
                    current.gameObject.SetActive(true);
            }

            if (layoutChanged)
                RebuildLayout();
        }

        /// <summary>
        /// Налаштовує <see cref="GridLayoutGroup"/> та <see cref="ContentSizeFitter"/> на кореневому
        /// контейнері для фіксованого 3-колонкового макету з автоматичним підбором висоти.
        /// </summary>
        private void ApplyLayout()
        {
            RtsHudResponsiveLayout.ConfigureCommandGrid(_contentRoot);
        }

        /// <summary>Примусово виконує негайний перерахунок макету для RectTransform кореневого контейнера.</summary>
        private void OnRectTransformDimensionsChange()
        {
            if (isActiveAndEnabled)
                RtsHudResponsiveLayout.RefreshCommandGridColumns(_contentRoot);
        }

        private void RebuildLayout()
        {
            if (_contentRoot is RectTransform rect)
                LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
        }

        /// <summary>Показує або приховує мітку порожнього стану із заданим повідомленням.</summary>
        private void SetEmptyText(string message)
        {
            if (_emptyText == null)
                return;

            _emptyText.text = message;
            _emptyText.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }

        private void OnSelectionChanged(IReadOnlyList<GameObject> selection)
        {
            _selectedFactories.Clear();

            if (selection != null)
            {
                for (int i = 0; i < selection.Count; i++)
                {
                    GameObject selectedObject = selection[i];
                    if (selectedObject == null)
                        continue;

                    BuildingProduction factory = selectedObject.GetComponent<BuildingProduction>();
                    if (factory != null && factory.isActiveAndEnabled && BelongsToTeam(factory) &&
                        !_selectedFactories.Contains(factory))
                    {
                        _selectedFactories.Add(factory);
                    }
                }
            }

            _currentFactory = _selectedFactories.Count > 0 ? _selectedFactories[0] : GetInitialFactory();
            // Під час вибору рамкою панель відкривається між подіями вибору споруди та групи.
            if (_selectedFactories.Count > 0) SelectFactoryCategory(_currentFactory);
            RebuildForCurrentSelection();
        }

        private void RebuildForCurrentSelection()
        {
            BuildDisplayItems();
            SetEmptyText(_displayItems.Count == 0 ? "Немає доступних підрозділів" : string.Empty);
            SyncButtons();
            RefreshProductionStates();
        }

        private void PruneSelectedFactories()
        {
            for (int i = _selectedFactories.Count - 1; i >= 0; i--)
            {
                BuildingProduction factory = _selectedFactories[i];
                if (factory != null && factory.isActiveAndEnabled && BelongsToTeam(factory))
                    continue;

                _selectedFactories.RemoveAt(i);
            }
        }

        private void BuildDisplayItems()
        {
            _displayItems.Clear();
            PruneSelectedFactories();
            if (_category != ProductionCategory.All)
            {
                // Каталог береться з чинного ProductionConfig споруди.
                if (_registry == null) _registry = Resources.Load<GameAssetRegistry>("GameAssetRegistry");
                if (_registry)
                {
                    var building = _registry.GetBuilding(_category == ProductionCategory.Infantry ? "barracks" : "heavy_factory");
                    if (building && building.Prefab) AddFactoryItems(building.Prefab.GetComponent<BuildingProduction>());
                }
                foreach (var factory in BuildingProduction.All)
                    if (factory && BelongsToTeam(factory)) AddFactoryItems(factory);
                return;
            }
            if (_selectedFactories.Count > 0)
            {
                foreach (var factory in _selectedFactories) AddFactoryItems(factory);
                return;
            }
            AddFactoryItems(_currentFactory);
        }

        private void AddFactoryItems(BuildingProduction factory)
        {
            if (factory == null)
                return;

            foreach (ProductionItemData item in factory.Items)
            {
                if (MatchesCategory(item) && !ContainsEquivalentItem(_displayItems, item))
                    _displayItems.Add(item);
            }
        }

        private static bool ContainsEquivalentItem(
            IReadOnlyList<ProductionItemData> items,
            ProductionItemData candidate)
        {
            if (items == null || !IsValidProductionItem(candidate))
                return false;

            for (int i = 0; i < items.Count; i++)
            {
                ProductionItemData item = items[i];
                if (item == candidate || IsEquivalentProductionItem(item, candidate))
                    return true;
            }

            return false;
        }

        private static bool IsEquivalentProductionItem(
            ProductionItemData item,
            ProductionItemData candidate)
        {
            return BuildingProduction.AreEquivalentProductionItems(item, candidate);
        }

        private static bool IsValidProductionItem(ProductionItemData item)
        {
            return BuildingProduction.IsValidProductionItem(item);
        }

        /// <summary>
        /// Повертає найкращий завод для відображення: спочатку поточний вибраний,
        /// потім перший активний завод команди гравця з <see cref="BuildingProduction.All"/>.
        /// </summary>
        private BuildingProduction GetInitialFactory()
        {
            if (SelectionManager.SelectedFactory != null && BelongsToTeam(SelectionManager.SelectedFactory))
                return SelectionManager.SelectedFactory;

            foreach (BuildingProduction factory in BuildingProduction.All)
            {
                if (factory != null && factory.isActiveAndEnabled && BelongsToTeam(factory))
                    return factory;
            }

            return null;
        }

        /// <summary>Повертає true, якщо <paramref name="component"/> належить налаштованій команді панелі.</summary>
        private bool BelongsToTeam(Component component)
        {
            TeamComponent teamComponent = component.GetComponentInParent<TeamComponent>();
            return teamComponent != null ? teamComponent.Team == ResolveTeam() : _category == ProductionCategory.All;
        }

        private TeamType ResolveTeam()
        {
            return _team == TeamType.Player
                ? LocalPlayerContext.LocalTeam
                : _team;
        }
    }
}
