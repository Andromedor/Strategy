using Strategy.Core;
using Strategy.UI;
using Strategy.Units;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Strategy.Buildings
{
    /// <summary>
    /// Обробляє виділення будівель лівою кнопкою миші (заводи, центри будівництва, аванпости).
    /// Викидає відповідні події EventManager та відкриває відповідну панель HUD.
    /// </summary>
    public class SelectionManager : MonoBehaviour
    {
        [SerializeField] private UnityEngine.Camera _camera;
        [SerializeField] private LayerMask _buildingMask;
        private bool _pressedInWorld;

        public static BuildingProduction SelectedFactory { get; private set; }
        private static GameObject SelectedBuilding { get; set; }

        public static void SetSelectedFactory(BuildingProduction factory)
        {
            SelectedFactory = factory;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            SelectedFactory = null;
            SelectedBuilding = null;
        }

        private void Awake()
        {
            if (_camera == null)
                _camera = UnityEngine.Camera.main;
        }

        private void OnDisable() => _pressedInWorld = false;

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) _pressedInWorld = false;
        }

        // Спершу UnitCommandController обробляє юнітів, рамку і груповий вибір будівель.
        private void LateUpdate()
        {
            if (BattleTouchInput.Enabled)
            {
                BattleTouchInput.Poll();
                if (!BattleTouchInput.Tap) return;
            }
            else
            {
                var mouse = Mouse.current;
                if (mouse == null || InGamePauseMenuUI.IsOpen || BuildingPlacementManager.ConsumesWorldClick)
                {
                    _pressedInWorld = false;
                    return;
                }
                if (mouse.leftButton.wasPressedThisFrame) _pressedInWorld = true;
                if (!_pressedInWorld) return;
                if (BattleInputGuard.IsOverUi(mouse.position.ReadValue())) _pressedInWorld = false;
                if (!_pressedInWorld || !mouse.leftButton.wasReleasedThisFrame) return;
                _pressedInWorld = false;
            }

            if (BuildingPlacementManager.ConsumesWorldClick)
                return;

            if (UnitCommandController.IsSelectionDragActive ||
                UnitCommandController.DidHandleLeftReleaseThisFrame ||
                IsPlayerUnitUnderPointer())
            {
                return;
            }

            SelectBuilding();
        }

        /// <summary>Кидає промінь від курсора миші та направляє до відповідного обробника вибору залежно від знайденого компонента.</summary>
        private void SelectBuilding()
        {
            if (_camera == null)
                _camera = UnityEngine.Camera.main;

            if (_camera == null || (!BattleTouchInput.Enabled && Mouse.current == null))
                return;

            Ray ray = _camera.ScreenPointToRay((BattleTouchInput.Enabled ? BattleTouchInput.Position : Mouse.current.position.ReadValue()));
            if (!Physics.Raycast(ray, out RaycastHit hit, 1000f, _buildingMask))
            {
                ClearBuildingSelection();
                return;
            }

            ConstructionCenter constructionCenter = hit.collider.GetComponentInParent<ConstructionCenter>();
            if (constructionCenter != null)
            {
                if (BuildingConstructionState.IsConstructing(constructionCenter))
                {
                    ClearBuildingSelection();
                    return;
                }

                SelectConstructionCenter(constructionCenter);
                return;
            }

            Outpost outpost = hit.collider.GetComponentInParent<Outpost>();
            if (outpost != null)
            {
                SelectOutpost(outpost);
                return;
            }

            BuildingProduction production = hit.collider.GetComponentInParent<BuildingProduction>();
            if (production != null)
            {
                if (BuildingConstructionState.IsConstructing(production) ||
                    !BelongsToLocalPlayer(production.gameObject))
                {
                    ClearBuildingSelection();
                    return;
                }

                SelectedFactory = production;
                SetSelectedBuilding(production.gameObject);
                EventManager.RaiseOpenPanel(PanelType.Factory);
                EventManager.RaiseFactorySelected(production);
                return;
            }

            ClearBuildingSelection();
        }

        /// <summary>Відкриває панель будівництва для ConstructionCenter гравця; знімає виділення, якщо він належить ворогу.</summary>
        private static void SelectConstructionCenter(ConstructionCenter constructionCenter)
        {
            if (BuildingConstructionState.IsConstructing(constructionCenter))
            {
                ClearBuildingSelection();
                return;
            }

            if (!constructionCenter.BelongsToTeam(LocalPlayerContext.LocalTeam))
            {
                ClearBuildingSelection();
                return;
            }

            SelectedFactory = null;
            SetSelectedBuilding(constructionCenter.gameObject);
            EventManager.RaiseConstructionCenterSelected(constructionCenter);
            EventManager.RaiseOpenPanel(PanelType.Construction);
        }

        /// <summary>Відкриває панель аванпосту, якщо він належить гравцю; інакше знімає виділення.</summary>
        private static void SelectOutpost(Outpost outpost)
        {
            SelectedFactory = null;
            ClearSelectedBuildingVisual();

            if (outpost.Owner != LocalPlayerContext.LocalTeam)
            {
                ClearBuildingSelection();
                return;
            }

            EventManager.RaiseOpenPanel(PanelType.Outpost);
            EventManager.RaiseOutpostSelected(outpost);
        }

        /// <summary>Знімає виділення з активного заводу, викидає ConstructionClosed та повертає HUD до панелі головного меню.</summary>
        private static void ClearBuildingSelection()
        {
            SelectedFactory = null;
            ClearSelectedBuildingVisual();
            EventManager.RaiseConstructionClosed();
            EventManager.RaiseOpenPanel(PanelType.MainMenu);
        }

        private static void SetSelectedBuilding(GameObject building)
        {
            if (SelectedBuilding == building)
                return;

            ClearSelectedBuildingVisual();
            SelectedBuilding = building;

            if (SelectedBuilding != null)
                EventManager.RaiseBuildingSelected(SelectedBuilding);
        }

        private static void ClearSelectedBuildingVisual()
        {
            if (SelectedBuilding == null)
                return;

            EventManager.RaiseBuildingDeselected(SelectedBuilding);
            SelectedBuilding = null;
        }

        private bool IsPlayerUnitUnderPointer()
        {
            if (_camera == null)
                _camera = UnityEngine.Camera.main;

            if (_camera == null || (!BattleTouchInput.Enabled && Mouse.current == null))
                return false;

            int playerUnitMask = LayerMask.GetMask("PlayerUnit");
            if (playerUnitMask == 0)
                return false;

            Ray ray = _camera.ScreenPointToRay((BattleTouchInput.Enabled ? BattleTouchInput.Position : Mouse.current.position.ReadValue()));
            if (!Physics.Raycast(ray, out RaycastHit hit, 1000f, playerUnitMask))
                return false;

            GameObject hitObject = hit.collider != null ? hit.collider.gameObject : null;
            if (hitObject == null || hitObject.CompareTag("Enemy"))
                return false;

            ConstructionCenter constructionCenter = hitObject.GetComponentInParent<ConstructionCenter>();
            if (constructionCenter != null)
                return constructionCenter.BelongsToTeam(LocalPlayerContext.LocalTeam);

            TeamComponent team = hitObject.GetComponentInParent<TeamComponent>();
            return team == null || LocalPlayerContext.IsLocalTeam(team.Team);
        }

        private static bool BelongsToLocalPlayer(GameObject selection)
        {
            ConstructionCenter constructionCenter =
                selection != null ? selection.GetComponentInParent<ConstructionCenter>() : null;
            if (constructionCenter != null)
                return constructionCenter.BelongsToTeam(LocalPlayerContext.LocalTeam);

            TeamComponent team = selection != null ? selection.GetComponentInParent<TeamComponent>() : null;
            return team == null || LocalPlayerContext.IsLocalTeam(team.Team);
        }
    }
}
