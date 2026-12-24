using Strategy.Units;
using UnityEngine;

namespace Strategy.Presentation
{
    [CreateAssetMenu(menuName="Strategy/Faction palette")]
    public sealed class FactionPalette : ScriptableObject
    {
        [SerializeField] private string _factionName;
        [SerializeField] private Color[] _colors;
        public string FactionName => _factionName;

        public Color For(TeamType team)
        {
            int index = (int)team;
            return _colors != null && index >= 0 && index < _colors.Length ? _colors[index] : Color.gray;
        }
    }
}
