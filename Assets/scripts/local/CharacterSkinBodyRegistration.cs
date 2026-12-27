using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
namespace MonsterPouch.Local
{
    // Authored anatomical landmarks. Costumes never use hats, wings, tree crowns or
    // particle padding as a proxy for their owner's body size. Base art stays untouched.
    public static class CharacterSkinBodyRegistration
    {
        [Serializable] sealed class Table {public Row[] Rows;}
        [Serializable] sealed class Row
        {
            public string CharacterId,SkinId,BaseCombatSprite,BaseCombatTexture,Landmark;
            public float[] MenuBaseBody,MenuSkinBody,BaseCombatRect,BaseCombatBody;
            public float MenuSkinFeetX;
        }
        static Dictionary<string,Row> rows;
        static Row Find(string id)
        {
            if(rows==null)
            {
                rows=new Dictionary<string,Row>(StringComparer.Ordinal);
                var json=Resources.Load<TextAsset>("MonsterPouch/CharacterSkins/body-registration");
                var table=json==null?null:JsonUtility.FromJson<Table>(json.text);
                if(table?.Rows!=null)foreach(var row in table.Rows)if(row?.CharacterId!=null)rows[row.CharacterId]=row;
            }
            return id!=null&&rows.TryGetValue(id,out var found)?found:null;
        }
        static bool Fields(float[] a)=>a!=null&&a.Length==4&&a[2]>0&&a[3]>0;
        static Bounds BoundsOf(Sprite sprite,float[] a)
        {
            var r=sprite.rect;var p=sprite.pivot;float units=Mathf.Max(.001f,sprite.pixelsPerUnit);
            Vector3 min=new Vector3((a[0]*r.width-p.x)/units,(a[1]*r.height-p.y)/units,0);
            Vector3 size=new Vector3(a[2]*r.width/units,a[3]*r.height/units,0);return new Bounds(min+size*.5f,size);
        }
        public static bool TryCombatBaseBounds(UnitArt source,out Bounds body)
        {
            body=default;var row=Find(source?.Id);var sprite=source?.Idle(UnitFacing.South);
            if(row==null||sprite==null||!Fields(row.BaseCombatBody)||!Fields(row.BaseCombatRect)||
                sprite.name!=row.BaseCombatSprite||sprite.texture?.name!=row.BaseCombatTexture)return false;
            var r=sprite.rect;float w=sprite.texture.width,h=sprite.texture.height;
            if(Mathf.Abs(row.BaseCombatRect[0]-r.x/w)>.002f||Mathf.Abs(row.BaseCombatRect[1]-r.y/h)>.002f||
                Mathf.Abs(row.BaseCombatRect[2]-r.width/w)>.002f||Mathf.Abs(row.BaseCombatRect[3]-r.height/h)>.002f)return false;
            body=BoundsOf(sprite,row.BaseCombatBody);return true;
        }
        public static bool TryMenu(CharacterSkin skin,out Sprite canonical,out Bounds canonicalBody,out Bounds costumeBody,out Vector2 costumeFeet)
        {
            canonical=null;canonicalBody=costumeBody=default;costumeFeet=default;
            var row=Find(skin?.CharacterId);var costume=CharacterSkinArtwork.Preview(skin);
            canonical=skin==null?null:PlayableMenuIdle.Illustration(skin.CharacterId);
            if(row?.SkinId!=skin?.Id||canonical==null||costume==null||!Fields(row.MenuBaseBody)||!Fields(row.MenuSkinBody))return false;
            canonicalBody=BoundsOf(canonical,row.MenuBaseBody);costumeBody=BoundsOf(costume,row.MenuSkinBody);
            float ratio=costumeBody.size.y/Mathf.Max(.001f,canonicalBody.size.y);
            costumeFeet=new Vector2(Mathf.Lerp(costume.bounds.min.x,costume.bounds.max.x,row.MenuSkinFeetX),
                costumeBody.min.y-(canonicalBody.min.y-canonical.bounds.min.y)*ratio);
            return true;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]public static void Clear()=>rows=null;
    }
}
