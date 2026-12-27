using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    // Clone presentation data while retaining the assembly-internal authored size reference.
    public static class CharacterSkinArtCopy
    {
        public static UnitArt Copy(UnitArt source)
        {
            if(source==null)return null;
            var copy=JsonUtility.FromJson<UnitArt>(JsonUtility.ToJson(source));
            copy.SizeDefinition=source.SizeDefinition;
            copy.RosterBaseHealth=source.RosterBaseHealth;
            return copy;
        }
    }
}
