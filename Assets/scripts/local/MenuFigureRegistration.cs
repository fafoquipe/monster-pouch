using System.Collections.Generic;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Front-illustration registration only. Values locate the midpoint of the two
    // supporting feet, ignoring staffs, weapons, hair and carried props.
    public static class MenuFigureRegistration
    {
        static readonly Dictionary<string,float> Feet = new Dictionary<string,float> {
            {"aky",.504f},{"alboguera",.499f},{"alveyr",.501f},{"antidota",.429f},
            {"anuik",.499f},{"arboreo",.489f},{"atong",.497f},{"atori",.488f},
            {"blotan",.462f},{"bugaloo",.495f},{"bugui",.496f},{"cael",.509f},
            {"canonero-del-orvek",.485f},{"dagata",.503f},{"drayven",.567f},{"flo",.482f},
            {"gochan",.500f},{"golem-tectonico",.492f},{"guarda-veterano",.438f},{"hymay",.497f},
            {"jabalinero",.519f},{"jazar",.500f},{"kayon",.500f},{"kazuru",.496f},
            {"korran",.605f},{"la-minera",.451f},{"legionario",.497f},{"maestro-de-las-mareas",.557f},
            {"martio",.482f},{"miko",.478f},{"palista",.506f},{"pokrak",.499f},{"popow",.500f},
            {"protectora-del-mausoleo",.594f},{"rosie",.499f},{"sepora",.497f},{"serya",.582f},
            {"stein",.499f},{"suki",.525f},{"tauris",.500f},{"titanica",.482f},
            {"tokoro",.497f},{"trimol",.499f},{"tsu",.496f},{"zephalontropo",.528f}
        };
        public static bool IsRegistered(string id)=>id!=null&&Feet.ContainsKey(id);
        public static Vector2 SourceFeet(string id,Bounds bounds)=>new Vector2(
            Mathf.Lerp(bounds.min.x,bounds.max.x,id!=null&&Feet.TryGetValue(id,out var x)?x:.5f),bounds.min.y+(id=="miko"?bounds.size.y*.03f:0));

        // UI proportions use base health, never temporary combat buffs or weapon width.
        // Existing independent designer percentages are applied by the caller once.
        public static float Size(string id)
        {
            var character=CharacterUiArtwork.GetCharacter(id);
            if(character==null)return 1;
            var stats=character.CreateRuntimeDefinition();
            float size=Mathf.Lerp(.83f,1.08f,Mathf.InverseLerp(35,115,stats.MaxHealth));
            return stats.AttackRange>1?Mathf.Min(.94f,size):size;
        }
    }
}
