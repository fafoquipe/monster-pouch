using UnityEngine;

namespace MonsterPouch.Local
{
    // Frozen at actor creation. Rivals use their own verified cosmetic snapshot.
    public sealed class CharacterSkinBinding : MonoBehaviour
    {
        public CharacterSkin Skin { get; private set; }
        public void Bind(CharacterSkin skin){Skin=skin;}
    }
}
