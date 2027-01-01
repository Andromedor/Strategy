using UnityEngine;
using Strategy.Presentation;

using Strategy.Core;
using Strategy.Buildings;
using Strategy.Data;
using Strategy.Units;
using Strategy.UI;
namespace Strategy.Units
{
    /// <summary>
    /// Відстежує, чи обраний зараз цей юніт гравцем, та відповідно перемикає
    /// візуальний індикатор вибору (наприклад, кругову деталь). Підписується на події вибору EventManager.
    /// </summary>
    public class UnitSelectionState: MonoBehaviour
    {
        [Header("Selection Visual")]
        [SerializeField] private GameObject _selectionVisual;
        private TerrainSelectionRing _selectionRing;

        public bool IsSelected { get; private set; }

        private void OnEnable()
        {
            EventManager.OnUnitSelected += Select;
            EventManager.OnUnitDeselected += Deselect;
        }

        private void OnDisable()
        {
            EventManager.OnUnitSelected -= Select;
            EventManager.OnUnitDeselected -= Deselect;
            IsSelected = false;
            HideSelection();
        }

        /// <summary>
        /// Позначає цей юніт як обраний та активує візуальний індикатор вибору, коли подія стосується цього GameObject.
        /// </summary>
        private void Select(GameObject unit)
        {
            if (unit != gameObject && SquadController.Root(gameObject) != unit)
                return;

            JoinSelection();
        }

        internal void JoinSelection()
        {
            IsSelected = true;
            ShowSelection();
        }

        /// <summary>
        /// Позначає цей юніт як скасовано вибраний та приховує візуальний індикатор вибору, коли подія стосується цього GameObject.
        /// </summary>
        private void Deselect(GameObject unit)
        {
            if (unit != gameObject && SquadController.Root(gameObject) != unit)
                return;

            IsSelected = false;
            HideSelection();
        }

        /// <summary>
        /// Активує GameObject візуального індикатора вибору, якщо він призначений.
        /// </summary>
        private void ShowSelection()
        {
            if (!_selectionRing) _selectionRing = TerrainSelectionRing.Create(transform);
            if (_selectionRing)
            {
                if (_selectionVisual) _selectionVisual.SetActive(false);
                _selectionRing.gameObject.SetActive(true);
            }
            else if (_selectionVisual) _selectionVisual.SetActive(true);
        }

        /// <summary>
        /// Деактивує GameObject візуального індикатора вибору, якщо він призначений.
        /// </summary>
        private void HideSelection()
        {
            if (_selectionRing) _selectionRing.gameObject.SetActive(false);
            if (_selectionVisual) _selectionVisual.SetActive(false);
        }
    }
}
