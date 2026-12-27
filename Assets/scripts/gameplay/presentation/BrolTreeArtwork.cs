using System.Linq;
using UnityEngine;
using MonsterPouch.Gameplay.Match;
namespace MonsterPouch.Gameplay.Presentation
{
    public static class BrolTreeArtwork
    {
        static UnitArt cached;
        public static UnitArt Art
        {
            get
            {
                if(cached!=null&&cached.Portrait!=null)return cached;
                var sprite = Resources.Load<Sprite>("MonsterPouch/Summons/brol-tree");
                if (sprite == null) return null;
                var directions = Enumerable.Repeat(sprite, 8).ToArray();
                cached = new UnitArt
                {
                    Id = BrolReworkDefinition.Tree,
                    Portrait = sprite,
                    WorldWidth = .65f,
                    IdleMotionAmount = 0,
                    ReferencePixelWidth = sprite.rect.width,
                    IdleDirections = directions,
                    AttackDirections = (Sprite[])directions.Clone()
                };
                return cached;
            }
        }
    }
}
