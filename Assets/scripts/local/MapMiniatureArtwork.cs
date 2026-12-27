using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;

namespace MonsterPouch.Local
{
    // A map's diorama has one identity across the road, collection, gallery and transition.
    // Reuse Nations' existing references; do not load a board panorama as a thumbnail.
    public static class MapMiniatureArtwork
    {
        public static IReadOnlyList<string> MapIds {get;}=Array.AsReadOnly(new[]{
            "classic","lounge","royal","naturalis","aquarion","geothar","volkanar","casino-night","aireola"});
        public static Sprite Get(string mapId)
        {
            if(!CardTableTheme.KnownMap(mapId))return null;
            // The signed update pilot's fixed address is eronya/pilot/naturalis.
            // Keep its valid update contract, confined to this one map identity.
            if(mapId=="naturalis"&&Updates.ContentUpdateClient.Naturalis!=null)return Updates.ContentUpdateClient.Naturalis;
            var art=Resources.Load<NationBoardArtwork>("MonsterPouch/Styles/Nations/"+mapId);
            if(art!=null&&art.NationId==mapId&&art.Miniature!=null)return art.Miniature;
            return Resources.Load<Sprite>("MonsterPouch/UI/MiniWorlds/"+mapId);
        }
    }
}
