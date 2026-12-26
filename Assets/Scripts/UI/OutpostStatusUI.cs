using Strategy.Buildings;
using Strategy.Core;
using Strategy.Units;
using TMPro;
using UnityEngine;

namespace Strategy.UI
{
    /// <summary>
    /// Оновлює лише числові значення верхньої панелі ресурсів.
    /// Статичні підписи та сама структура HUD мають бути створені в Unity UI до запуску гри.
    /// </summary>
    public class OutpostStatusUI : MonoBehaviour
    {
        [Header("Value Text References")]
        [SerializeField] private TMP_Text _zonesValueText;
        [SerializeField] private TMP_Text _moneyValueText;
        [SerializeField] private TMP_Text _incomeValueText;

        private void OnEnable()
        {
            ResourceManager.OnResourceChanged += OnResourceChanged;
            Outpost.OnStatsChanged += Refresh;
            EventManager.OnConstructionCentersChanged += Refresh;
            EventManager.OnBuildingDestroyed += OnBuildingDestroyed;
            Refresh();
        }

        private void OnDisable()
        {
            ResourceManager.OnResourceChanged -= OnResourceChanged;
            Outpost.OnStatsChanged -= Refresh;
            EventManager.OnConstructionCentersChanged -= Refresh;
            EventManager.OnBuildingDestroyed -= OnBuildingDestroyed;
        }

        private void Start()
        {
            Refresh();
        }

        private void OnResourceChanged(int resource)
        {
            Refresh();
        }

        private void OnBuildingDestroyed(GameObject _) => Refresh();

        private void Refresh()
        {
            int playerResource = ResourceManager.Instance != null ? ResourceManager.Instance.Resource : 0;
            TeamType localTeam = LocalPlayerContext.LocalTeam;
            int capturedOutposts = Outpost.GetOwnedCount(localTeam);
            float baseIncome = ResourceManager.Instance != null ? ResourceManager.Instance.BaseIncomePerMinute(localTeam) : 0f;
            int resourcePerMinute = Mathf.RoundToInt(Outpost.GetResourcePerMinute(localTeam) + baseIncome);

            SetText(_zonesValueText, capturedOutposts.ToString());
            SetText(_moneyValueText, playerResource.ToString());
            SetText(_incomeValueText, "+" + resourcePerMinute);
        }

        private static void SetText(TMP_Text text, string value)
        {
            if (text != null)
                text.text = value;
        }
    }
}
