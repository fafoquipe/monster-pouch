using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    // Kept outside MatchConfig: local bot preferences must not change the online balance fingerprint.
    [CreateAssetMenu(menuName="Monster Pouch/Local Bot Preparation",fileName="BotPreparation")]
    public sealed class BotPreparationConfig : ScriptableObject
    {
        public BotPreparationSettings Settings = new BotPreparationSettings();
    }
}
