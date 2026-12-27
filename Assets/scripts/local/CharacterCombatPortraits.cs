using System.Collections.Generic;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Shared face/chest crops from the authored front-facing combat idle (authored South pose), never Card/Icon art.
    // Consumers choose where to use these; this does not replace any character asset role.
    public static class CharacterCombatPortraits
    {
        static readonly Dictionary<string,Sprite> Cache=new Dictionary<string,Sprite>();
        public static Sprite Get(string id)
        {
            if(string.IsNullOrEmpty(id))return null;
            if(!Cache.TryGetValue(id,out var sprite))
            {
                sprite=Resources.Load<Sprite>("MonsterPouch/UI/CombatPortraits/"+id);
                Cache[id]=sprite;
            }
            return sprite;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache()=>Cache.Clear();
    }
}
