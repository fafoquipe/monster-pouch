using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    [Serializable] public sealed class PlayerAvatarEntry { public string id,resource; public float[] face; }
    [Serializable] public sealed class PlayerAvatarManifest { public PlayerAvatarEntry[] entries; }

    // Static profile artwork, also used in the player identity HUD.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PlayerAvatarGraphic : MaskableGraphic
    {
        static Dictionary<string,PlayerAvatarEntry> entries;
        Texture2D texture;
        Rect uv=new Rect(0,0,1,1);
        public string CharacterId { get; private set; }
        public string AppearanceSkinId { get; private set; }
        public override Texture mainTexture=>texture!=null?texture:Texture2D.whiteTexture;
        public bool Configure(string id)
        {
            raycastTarget=false;CharacterId=id;AppearanceSkinId=null;texture=null;uv=new Rect(0,0,1,1);
            SetAllDirty();
            if(id==LobbyAvatarSelection.DefaultId)return true;
            // Personality portraits are exclusive to profile customization.
            var profile=string.IsNullOrEmpty(id)?null:Resources.Load<Texture2D>("MonsterPouch/UI/ProfilePersonalityIcons/"+id);
            if(profile!=null)
            {
                texture=profile;
                return true;
            }
            var authored=CharacterUiArtwork.Icon(id);
            if(authored!=null)
            {
                texture=authored.texture;
                var bounds=UnityEngine.Sprites.DataUtility.GetOuterUV(authored);
                uv=new Rect(bounds.x,bounds.y,bounds.z-bounds.x,bounds.w-bounds.y);
                return true;
            }
            if(entries==null)
            {
                entries=new Dictionary<string,PlayerAvatarEntry>(StringComparer.Ordinal);
                var source=Resources.Load<TextAsset>("MonsterPouch/UI/PlayerAvatars");
                var data=source!=null?JsonUtility.FromJson<PlayerAvatarManifest>(source.text):null;
                if(data?.entries!=null)foreach(var item in data.entries)if(item!=null&&!string.IsNullOrEmpty(item.id))entries[item.id]=item;
            }
            if(string.IsNullOrEmpty(id)||!entries.TryGetValue(id,out var entry)||entry.face==null||entry.face.Length!=4)return false;
            texture=Resources.Load<Texture2D>(entry.resource);
            uv=new Rect(entry.face[0],1-entry.face[1]-entry.face[3],entry.face[2],entry.face[3]);
            SetAllDirty();return texture!=null;
        }
        // Explicit battle-only appearance. Profile galleries still use Configure(id).
        // No local preference or entitlement lookup belongs in this shared graphic.
        public bool ConfigureCharacterAppearance(string id, CharacterSkin skin)
        {
            var sprite=skin?.CharacterId==id?CharacterSkinArtwork.Icon(skin):null;
            if(sprite==null)return Configure(id);
            raycastTarget=false;CharacterId=id;AppearanceSkinId=skin.Id;texture=sprite.texture;
            var bounds=UnityEngine.Sprites.DataUtility.GetOuterUV(sprite);
            uv=new Rect(bounds.x,bounds.y,bounds.z-bounds.x,bounds.w-bounds.y);
            SetAllDirty();return true;
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();var r=rectTransform.rect;
            if(CharacterId==LobbyAvatarSelection.DefaultId)
            {
                float side=Mathf.Min(r.width,r.height);var center=r.center;
                var tint=new Color32(238,245,230,255);
                LobbyControlFace.Round(vh,new Rect(center.x-side*.18f,center.y,side*.36f,side*.36f),side*.18f,tint*color,tint*color);
                LobbyControlFace.Round(vh,new Rect(center.x-side*.32f,center.y-side*.34f,side*.64f,side*.27f),side*.12f,tint*color,tint*color);
                return;
            }
            if(texture==null)return;
            // Contain the source window; rectangular UI bounds must not stretch a face.
            float aspect=texture.width*uv.width/(texture.height*uv.height);
            if(r.width/r.height>aspect){float width=r.height*aspect;r.x+=(r.width-width)*.5f;r.width=width;}
            else{float height=r.width/aspect;r.y+=(r.height-height)*.5f;r.height=height;}
            vh.AddVert(new Vector2(r.xMin,r.yMin),color,new Vector2(uv.xMin,uv.yMin));
            vh.AddVert(new Vector2(r.xMin,r.yMax),color,new Vector2(uv.xMin,uv.yMax));
            vh.AddVert(new Vector2(r.xMax,r.yMax),color,new Vector2(uv.xMax,uv.yMax));
            vh.AddVert(new Vector2(r.xMax,r.yMin),color,new Vector2(uv.xMax,uv.yMin));
            vh.AddTriangle(0,1,2);vh.AddTriangle(0,2,3);
        }
    }
}
