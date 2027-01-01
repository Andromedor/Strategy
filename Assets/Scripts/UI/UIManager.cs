using System;
using System.Collections.Generic;
using Strategy.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace Strategy.UI
{
    /// <summary>
    /// Центральний менеджер HUD-панелей. Веде реєстр ігрових об'єктів панелей з ключем
    /// <see cref="PanelType"/> та гарантує, що лише одна панель є видимою одночасно.
    /// Реагує на <see cref="EventManager.OnOpenPanel"/> для перемикання панелей з будь-якого місця коду.
    /// </summary>
    public class UIManager : MonoBehaviour
    {
        [Serializable]
        private class Panel
        {
            [SerializeField, FormerlySerializedAs("type")] private PanelType _type;
            [SerializeField, FormerlySerializedAs("panelObject")] private GameObject _panelObject;

            public PanelType Type => _type;
            public GameObject PanelObject => _panelObject;
        }

        [SerializeField] private List<Panel> _panels;

        private readonly Dictionary<PanelType, GameObject> _panelDictionary = new();

        private void Awake()
        {
            // Будуємо словник type→GameObject зі серіалізованого списку панелей.
            _panelDictionary.Clear();

            if (_panels == null)
                return;

            foreach (Panel panel in _panels)
            {
                if (panel == null || panel.PanelObject == null)
                    continue;

                _panelDictionary[panel.Type] = panel.PanelObject;
            }
        }

        private void OnEnable()
        {
            EventManager.OnOpenPanel += OpenPanel;
        }

        private void OnDisable()
        {
            EventManager.OnOpenPanel -= OpenPanel;
        }

        private void Start()
        {
            OpenPanel(PanelType.MainMenu);
        }

        /// <summary>
        /// Зберігає активну панель при повторному виборі, щоб не перезапускати її підписки.
        /// Викликається напряму або через <see cref="EventManager.OnOpenPanel"/>.
        /// </summary>
        public void OpenPanel(PanelType type)
        {
            _panelDictionary.TryGetValue(type, out GameObject panelObject);
            // Категорії використовують спільний, вже налаштований контейнер.
            if (type == PanelType.Barracks || type == PanelType.Factory)
            {
                if (panelObject == null) _panelDictionary.TryGetValue(PanelType.Factory, out panelObject);
                if (panelObject != null && panelObject.TryGetComponent(out ProductionPanelUI production))
                    production.SetCategory(type == PanelType.Barracks ? ProductionCategory.Infantry : ProductionCategory.Vehicles);
            }
            if (type == PanelType.Defense || type == PanelType.Construction)
            {
                if (panelObject == null) _panelDictionary.TryGetValue(PanelType.Construction, out panelObject);
                if (panelObject != null && panelObject.TryGetComponent(out ConstructionPanelUI construction))
                    construction.SetDefenseCategory(type == PanelType.Defense);
            }
            foreach (GameObject panel in _panelDictionary.Values)
            {
                if (panel != null && panel != panelObject && panel.activeSelf)
                    panel.SetActive(false);
            }

            if (panelObject != null && !panelObject.activeSelf)
                panelObject.SetActive(true);
        }
    }

    /// <summary>Ідентифікує кожну окрему HUD-панель, яку може відображати <see cref="UIManager"/>.</summary>
    public enum PanelType
    {
        MainMenu,
        Factory,
        Barracks,
        Construction,
        Outpost,
        Defense
    }
}
