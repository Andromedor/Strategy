using Strategy.Buildings;
using Strategy.Units;
using UnityEngine;

namespace Strategy.Presentation
{
    [DisallowMultipleComponent]
    public sealed class TeamLivery : MonoBehaviour
    {
        private static readonly int Livery = Shader.PropertyToID("_Livery");
        [SerializeField] private FactionPalette _palette;
        [SerializeField] private TeamComponent _team;
        [SerializeField] private Outpost _outpost;
        [SerializeField] private MeshRenderer[] _panels;
        private MaterialPropertyBlock _block;
        public string FactionName => _palette != null ? _palette.FactionName : string.Empty;

        private void OnEnable()
        {
            if (_team != null) _team.TeamChanged += Apply;
            if (_outpost != null) _outpost.OwnerChanged += Apply;
            Apply(_outpost != null ? _outpost.Owner ?? TeamType.Neutral : _team.Team);
        }

        private void OnDisable()
        {
            if (_team != null) _team.TeamChanged -= Apply;
            if (_outpost != null) _outpost.OwnerChanged -= Apply;
        }

        private void Apply(TeamType team)
        {
            Color color = _palette.For(team);
            _block ??= new MaterialPropertyBlock();
            foreach (MeshRenderer panel in _panels)
            {
                panel.GetPropertyBlock(_block);
                _block.SetColor(Livery, color);
                panel.SetPropertyBlock(_block);
            }
        }
    }
}
