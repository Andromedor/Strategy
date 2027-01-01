using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Data;
using Strategy.Units;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Strategy.UI
{
    public sealed class SquadPanelUI : MonoBehaviour
    {
        public GameObject Panel;
        public TMP_Text Title, Status, Detail, ResearchHint;
        public Button[] Actions;
        public TMP_Text[] Labels;
        private readonly List<GameObject> _targets = new();
        private SquadController _squad;
        private SupportCenter _center;
        private int _member, _weapon;
        private int _hoveredResearch = -1;
        private float _refresh, _errorUntil;
        private string _error;
        private TeamType Team => LocalPlayerContext.LocalTeam;
        private TeamResearchState Research => ResourceManager.Instance.Research(Team);

        private void Awake()
        {
            for (int i = 0; i < Actions.Length; i++)
            {
                int index = i;
                Actions[i].onClick.AddListener(() => Click(index));
                if (i <= (int)Technology.CrossTraining) BindResearchHover(Actions[i], index);
            }
            Panel.SetActive(false);
        }

        private void OnEnable() => EventManager.OnSelectionChanged += Bind;
        private void OnDisable() => EventManager.OnSelectionChanged -= Bind;

        private void Bind(IReadOnlyList<GameObject> selection)
        {
            _targets.Clear();
            _squad = null;
            _center = null;
            _member = _weapon = 0;
            _hoveredResearch = -1;
            _errorUntil = 0;
            foreach (var obj in selection)
            {
                if (!obj) continue;
                if (obj.TryGetComponent(out UnitCombat combat) && combat.Squad != null && combat.Team == Team)
                {
                    _squad ??= combat.Squad;
                    _targets.Add(obj);
                }
                else if (selection.Count == 1 && obj.TryGetComponent(out SupportCenter center) && center.Ready(Team))
                {
                    _center = center;
                    _targets.Add(obj);
                }
            }
            Refresh();
        }

        private void Update()
        {
            if (Panel.activeSelf && Time.unscaledTime >= _refresh) Refresh();
        }

        private void Refresh()
        {
            _refresh = Time.unscaledTime + .3f;
            bool show = ResourceManager.Instance && ((_center && _center.Ready(Team)) || _squad?.Leader);
            Panel.SetActive(show);
            if (!show) { _hoveredResearch = -1; return; }
            if (ResearchHint) ResearchHint.gameObject.SetActive(_center && !_center.Medical);
            if (_center) ShowFacility();
            else ShowOrders();
            if (_errorUntil > Time.unscaledTime) Status.text = _error;
        }

        private void Action(int index, string text, bool active = true)
        {
            var button = Actions[index];
            button.gameObject.SetActive(text != null);
            if (text == null) return;
            Labels[index].text = text;
            button.interactable = active;
        }

        private void ShowFacility()
        {
            var health = _center.GetComponent<BuildingHealth>();
            Title.text = _center.Medical ? "Медичний центр" : "Дослідний центр";
            Status.text = $"HP {health.CurrentHealth:0}/{health.MaxHealth:0}";
            Detail.text = _center.Medical ? $"Лікування на базі   +{_center.Rules.HealingPerSecond:0.#} HP/с" :
                Research.Pending < 0 ? "Наведіть на покращення" : $"Залишилось {Research.Remaining:0.0} с";
            for (int i = 0; i < Actions.Length; i++)
            {
                if (_center.Medical || i > (int)Technology.CrossTraining) { Action(i, null); continue; }
                var tech = (Technology)i;
                var project = _center.Rules.Project(tech);
                string state = Research.Has(tech) ? "Готово" : Research.Pending == i ? "У роботі" :
                    $"{project.Cost}   /   {project.Seconds:0} с";
                Action(i, project.Title + "\n" + state, Research.Available(i) && ResourceManager.Instance.Resource >= project.Cost);
            }
            if (!_center.Medical) RefreshResearchHint();
        }

        private void BindResearchHover(Button button, int index)
        {
            var trigger = button.GetComponent<EventTrigger>();
            if (!trigger) trigger = button.gameObject.AddComponent<EventTrigger>();
            void Add(EventTriggerType type, bool enter)
            {
                var entry = new EventTrigger.Entry { eventID = type };
                entry.callback.AddListener(_ =>
                {
                    if (enter && _center && !_center.Medical) _hoveredResearch = index;
                    else if (!enter && _hoveredResearch == index) _hoveredResearch = -1;
                    if (_center && !_center.Medical && ResourceManager.Instance) RefreshResearchHint();
                });
                trigger.triggers.Add(entry);
            }
            Add(EventTriggerType.PointerEnter, true);
            Add(EventTriggerType.PointerExit, false);
            Add(EventTriggerType.Select, true);
            Add(EventTriggerType.Deselect, false);
        }

        private void RefreshResearchHint()
        {
            if (!ResearchHint || !_center || _center.Medical) return;
            if (_hoveredResearch < 0)
            {
                ResearchHint.text = "Підказка: наведіть курсор на дослідження.";
                return;
            }

            var tech = (Technology)_hoveredResearch;
            var project = _center.Rules.Project(tech);
            string percent = ((project.Multiplier - 1f) * 100f).ToString("0.#") + "%";
            string description = tech switch
            {
                Technology.OrganizationI => "Ліміт загону: 5 → 7. Нові місця заповнюються в медцентрі на базі.",
                Technology.OrganizationII => "Ліміт загону: 7 → 10. Нові місця заповнюються в медцентрі на базі.",
                Technology.Infantry => $"Ігрова шкода стрілецької зброї: +{percent}.",
                Technology.Heavy => $"Ігрова шкода гранатометів: +{percent}.",
                Technology.Melee => $"Ігрова шкода в ближньому бою: +{percent}.",
                Technology.CrossTraining => $"Дозволяє видавати додаткову зброю бійцям на базі. Ціна: {_center.Rules.RearmCost}.",
                _ => string.Empty
            };
            string reason = Research.Has(tech) ? "Вже досліджено" :
                Research.Pending == _hoveredResearch ? $"Готово через {Research.Remaining:0} с" :
                tech == Technology.OrganizationII && !Research.Has(Technology.OrganizationI) ? "Потрібно: Загін до 7" :
                Research.Pending >= 0 ? "Триває інше дослідження" :
                ResourceManager.Instance.Resource < project.Cost ? "Недостатньо ресурсів" :
                $"{project.Cost} ресурсів · {project.Seconds:0} с";
            ResearchHint.text = description + "\n" + reason;
        }

        private void ShowOrders()
        {
            var s = _squad;
            var rules = s.Data.Rules;
            bool single = _targets.Count == 1;
            bool home = SupportCenter.Home(s);
            bool medical = SupportCenter.Find(Team, true);
            bool hasBase = ConstructionCenter.All.Exists(c => SupportCenter.IsBase(c, Team));
            int slot = s.Recovery.Vacancy;
            int cost = s.Recovery.CostForSlot(slot);
            Title.text = single ? $"{s.Data.Title}  {s.Count}/{s.Capacity}  |  Укр. {s.CoveredCount}/{s.Count}  Прид. {s.SuppressedCount}" : $"Загони   {_targets.Count}";
            string reason = !hasBase ? "Немає власної бази" : !medical ? "Потрібен готовий медцентр" :
                !home ? "Поза базою" : "На базі";
            string order = s.Order switch
            {
                SquadOrder.Move => "Рух", SquadOrder.Attack => "Атака", SquadOrder.AttackMove => "Рух з атакою",
                SquadOrder.Capture => "Захоплення", SquadOrder.Retreat => "Відступ", SquadOrder.Hold => "Утримання",
                SquadOrder.Reinforce => "Поповнення", _ => "Очікування"
            };
            string stance = s.Stance switch
            {
                SquadStance.HoldFire => "Не стріляти", SquadStance.HoldPosition => "Тримати позицію",
                _ => "Агресивна"
            };
            Status.text = $"{reason}   •   {order}   •   {stance}";
            Detail.text = $"Ліміт {s.Capacity}   Стр.{Bonus(Technology.Infantry)}  Важ.{Bonus(Technology.Heavy)}  Ближ.{Bonus(Technology.Melee)}   Спец. {s.Equipment.Used}/{s.Data.SpecialSlots}";
            if (s.Recovery.Pending > 0) Detail.text += $"   +{s.Recovery.Pending}  {s.Recovery.Remaining:0.0} с";
            Action(0, "Відступ", hasBase && (!single || !home && !s.Locked));
            Action(1, "Утримувати   H");
            Action(2, "Агресивна");
            Action(3, "Тримати позицію");
            Action(4, "Не стріляти");
            Action(5, !single ? "Поповнити" : slot < 0 ? "Укомплектовано" : $"Поповнити   {cost}",
                medical && (!single || home && slot >= 0 && ResourceManager.Instance.Resource >= cost && !s.Locked));
            bool trained = Research.Has(Technology.CrossTraining) && single && rules && rules.Arsenal.Length > 0;
            if (!trained)
            {
                Action(6, "Ctrl + ПКМ\nРух з атакою", false);
                Action(7, "ПКМ на точці\nЗахоплення", false);
                Action(8, single ? "Потрібна\nпідготовка" : "Виберіть\nодин загін", false);
                return;
            }
            if (!s.Members[_member]) NextMember();
            var unit = s.Members[_member];
            var profile = rules.Arsenal[_weapon];
            Action(6, $"{_member+1}  {unit.UnitData.SelectionFallbackText}  >\n{(unit.WeaponData ? unit.WeaponData.WeaponName : "Без зброї")}");
            Action(7, $"{profile.WeaponName}  >\n{unit.Role.Skill(profile.Weapon):0%}");
            Action(8, $"{(unit.Loadout.Secondary == null ? "Додати" : "Замінити")}   {rules.RearmCost}", home && !s.Locked && !unit.Loadout.ContainsArm(profile.Weapon) &&
                s.Equipment.Compatible(unit, profile) && ResourceManager.Instance.Resource >= rules.RearmCost);
        }

        private string Bonus(Technology tech) => Research.Has(tech) ? "+" : "–";

        private void NextMember()
        {
            do _member = (_member + 1) % _squad.Members.Length;
            while (!_squad.Members[_member] && _squad.Count > 0);
        }

        private void Click(int i)
        {
            if (_center) Submit(PlayerCommandType.Research, i);
            else if (_squad?.Leader)
            {
                switch (i)
                {
                    case 0: Submit(PlayerCommandType.Retreat); break;
                    case 1: Submit(PlayerCommandType.Hold); break;
                    case 2: case 3: case 4: Submit(PlayerCommandType.Stance, i - 2); break;
                    case 5: Submit(PlayerCommandType.Reinforce); break;
                    case 6: NextMember(); break;
                    case 7: _weapon = (_weapon + 1) % _squad.Data.Rules.Arsenal.Length; break;
                    case 8: Submit(PlayerCommandType.Rearm, _member * _squad.Data.Rules.Arsenal.Length + _weapon); break;
                }
            }
            Refresh();
        }

        private void Submit(PlayerCommandType type, int option = 0)
        {
            var command = PlayerCommand.Order(type, Team, LocalPlayerContext.LocalPlayerId, _targets.ToArray(), option: option);
            if (CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute)) return;
            _error = type == PlayerCommandType.Retreat ? "Немає доступного шляху до бази" : "Наказ зараз недоступний";
            _errorUntil = Time.unscaledTime + 2;
        }
    }
}
