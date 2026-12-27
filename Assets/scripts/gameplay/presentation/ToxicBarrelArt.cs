using System.Linq;
using UnityEngine;
namespace MonsterPouch.Gameplay.Presentation
{
    public static class ToxicBarrelArt
    {
        public const string Resource="MonsterPouch/Summons/jazzy-toxic-barrel";
        public static Sprite Sprite=>Resources.Load<Sprite>(Resource)??Resources.Load<Sprite>("MonsterPouch/UI/SkillIcons/jazar/main");
        public static UnitArt Create()
        {
            var sprite=Sprite;if(sprite==null)return null;
            return new UnitArt{Id="toxic-barrel",Portrait=sprite,ReferencePixelWidth=sprite.rect.width,FootPivot=new Vector2(.5f,0),WorldWidth=.45f,InGameSizePercent=36,
                IdleDirections=Enumerable.Repeat(sprite,8).ToArray(),AttackDirections=Enumerable.Repeat(sprite,8).ToArray(),
                SourceNotes="Jazzy's illustrated toxic barrel; prefers its dedicated summon sprite, with the authored ability drawing as fallback."};
        }
    }
}
