using UnityEngine;
using UnityEngine.AI;

namespace Strategy.Units
{
    internal sealed class UnitPathQuery
    {
#if UNITY_EDITOR
        internal static long Paths, Samples;
#endif
        // Кожен власник запиту повторно використовує свій шлях для перевірки кандидатів.
        private readonly NavMeshPath _path = new();

        public static bool Sample(NavMeshAgent agent, Vector3 point, float radius, out NavMeshHit hit)
        {
#if UNITY_EDITOR
            Samples++;
#endif
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            return NavMesh.SamplePosition(point, out hit, radius, filter);
        }

        // Передаємо агенту вже перевірений маршрут. Для часткового шляху
        // ціллю залишається остання досяжна точка замість недоступного кінця.
        public bool TrySetPath(NavMeshAgent agent, Vector3 requested, out Vector3 destination, bool requireComplete = true)
        {
            if (!TryResolve(agent, requested, out destination, requireComplete))
                return false;

            return _path.status == NavMeshPathStatus.PathComplete
                ? agent.SetPath(_path)
                : agent.SetDestination(destination);
        }

        public bool TryResolve(NavMeshAgent agent, Vector3 requested, out Vector3 destination, bool requireComplete = false)
        {
#if UNITY_EDITOR
            Paths++;
#endif
            destination = requested;
            if (!agent.CalculatePath(requested, _path))
                return false;

            if (_path.status == NavMeshPathStatus.PathComplete)
                return true;
            if (requireComplete || _path.status != NavMeshPathStatus.PathPartial)
                return false;

            // Якщо маршрут обірвався, приймаємо лише кінцеву точку за межами зони зупинки.
            var corners = _path.corners;
            if (corners == null || corners.Length < 2)
                return false;

            Vector3 end = corners[^1];
            float minimum = Mathf.Max(.25f, agent.stoppingDistance + .1f);
            if ((end - agent.transform.position).sqrMagnitude <= minimum * minimum)
                return false;

            destination = end;
            return true;
        }
    }
}
