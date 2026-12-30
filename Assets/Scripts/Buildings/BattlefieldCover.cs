using Strategy.Units;
using UnityEngine;

namespace Strategy.Buildings
{
    public enum CoverGrade { None, Light, Heavy, Interior }

    public readonly struct CoverStats
    {
        public readonly float DamageScale, MissChance;
        public CoverStats(float scale,float miss){DamageScale=scale;MissChance=miss;}
    }

    [DisallowMultipleComponent]
    public sealed class BattlefieldCover : MonoBehaviour
    {
        private static readonly Collider[] Nearby=new Collider[32];
        private static int _active;
        [SerializeField] private CoverGrade _grade=CoverGrade.Light;
        public CoverGrade Grade=>_grade;
        internal static bool HasCover => Maps.BattlefieldTerrain.Active || _active > 0 || BattlefieldInterior.All.Count > 0;
        private void OnEnable()=>_active++;
        private void OnDisable()=>_active=Mathf.Max(0,_active-1);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()=>_active=0;

        public static CoverStats Stats(CoverGrade grade)=>grade switch
        {
            CoverGrade.Light=>new(.80f,.12f),
            CoverGrade.Heavy=>new(.55f,.25f),
            CoverGrade.Interior=>new(.42f,.32f),
            _=>new(1f,0f)
        };

        public static float ResolveShot(float damage,CoverGrade grade,float roll,out bool missed)
        {
            CoverStats stats=Stats(grade);
            missed=roll<stats.MissChance;
            return missed?0f:damage*stats.DamageScale;
        }

        public static float BlastScale(CoverGrade grade)=>Mathf.Lerp(1f,Stats(grade).DamageScale,.35f);

        // Лише ігрова близькість до декорації; жодної окремої перевірки на кожен кадр.
        internal static CoverGrade At(Vector3 point, TeamType? team=null)
        {
            if((team.HasValue?BattlefieldInterior.FindForTeam(point,team.Value):BattlefieldInterior.FindAt(point))!=null)return CoverGrade.Interior;
            var terrain = Maps.BattlefieldTerrain.Active;
            var best = terrain && terrain.ProvidesCover(point) ? CoverGrade.Light : CoverGrade.None;
            if(_active<=0)return best;
            int count=Physics.OverlapSphereNonAlloc(point+Vector3.up*.75f,1.8f,Nearby,
                LayerMask.GetMask("Obstacle"),QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var hit=Nearby[i];Nearby[i]=null;
                if(!hit)continue;
                var cover=hit.GetComponentInParent<BattlefieldCover>();
                if(cover==null||!cover.isActiveAndEnabled)continue;
                if(cover.GetComponent<BattlefieldInterior>() is { } interior&&interior.IsDestroyed)continue;
                if((int)cover.Grade>(int)best)best=cover.Grade;
            }
            return best;
        }
    }
}
