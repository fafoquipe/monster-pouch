using UnityEngine;

namespace MonsterPouch.Local
{
    // Visual ratios for the rising blue soul and the initial landing of a prop.
    [CreateAssetMenu(menuName="Monster Pouch/Character skin kill effects")]
    public sealed class CharacterSkinKillSettings : ScriptableObject
    {
        [Range(.2f,1.2f)] public float HatsWidthTiles=.70f;
        [Range(0,1)] public float HatsLiftTiles=.34f;
        [Range(.15f,1)] public float SoulWidthTiles=.48f;
        [Range(.1f,1.5f)] public float SoulRiseTiles=.68f;
        [HideInInspector] public float DissolveStart=.08f; // Retained serialized legacy field; no victim copy.
        [HideInInspector] public float DissolveEnd=.86f; // Retained serialized legacy field; no victim copy.
        [Range(.4f,.95f)] public float FadeStart=.66f;
    }
}
