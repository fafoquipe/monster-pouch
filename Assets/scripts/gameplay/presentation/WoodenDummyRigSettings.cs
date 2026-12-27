using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    [CreateAssetMenu(menuName = "Monster Pouch/Presentation/Wooden dummy rig")]
    public sealed class WoodenDummyRigSettings : ScriptableObject
    {
        [Header("Rigid wood: visual values only")]
        [Range(0, 4)] public float IdleArmDegrees = 2;
        [Range(0, 25)] public float HopArmDegrees = 11;
        [Range(0, .25f)] public float AttackReach = .09f;
        [Range(0, 20)] public float AttackLeanDegrees = 8;
        [Range(.1f, .9f)] public float ExtensionStarts = .48f;
        [Range(0, .6f)] public float ArrivalSeconds = .24f;
        [Range(0, .2f)] public float ArrivalLift = .08f;
        [Range(50, 90)] public float DefeatDegrees = 78;
        [Range(.25f, .85f)] public float DefeatFallEnd = .65f;
        [Range(.4f, .9f)] public float DefeatFadeStart = .68f;
    }
}
