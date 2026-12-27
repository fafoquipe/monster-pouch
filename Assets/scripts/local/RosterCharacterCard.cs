using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // One authored card composition for the suitcase and the read-only road.
    public static class RosterCharacterCard
    {
        public const float Width=112,Height=152;
        public static Graphic Draw(RectTransform card,string id,string caption,bool hero,bool selected=false,bool owned=true,bool anonymous=false,UnitFacing facing=PlayableMenuIdle.Facing)
        {
            var accent=LobbyCharacterSheet.Accent(id);
            var face=card.GetComponent<Image>()??card.gameObject.AddComponent<Image>();
            face.color=Color.Lerp(new Color32(246,245,231,255),accent,.08f);
            string faction=BriefCollectionFilter.FactionOf(id);
            var emblem=LeaderBadgeArtwork.RosterEmblem(id,hero);
            DrawEmblem(card,"Faction watermark",emblem,new Rect(12,5,96,102),.16f);
            var picture=Box(card,"Illustrated roster figure",new Rect(5,4,102,110),Color.clear).gameObject.AddComponent<Image>();
            picture.sprite=PlayableMenuIdle.FigureSprite(id,CharacterUiArtwork.GetCharacter(id)?.Visuals,facing)??CharacterUiArtwork.Icon(id);
            picture.enabled=picture.sprite!=null;
            picture.preserveAspect=true;picture.raycastTarget=false;
            Graphic drawing=picture;
            if(facing==PlayableMenuIdle.Facing)
            {
                picture.enabled=false;
                var body=Box(picture.transform,"Original idle",new Rect(0,0,102,110),Color.clear).gameObject.AddComponent<LobbyFrameGraphic>();
                body.raycastTarget=false;
                if(body.Configure(id,false,LobbyArtworkContext.CharacterSelection,true))
                {
                    drawing=body;
                }
                else
                {
                    body.enabled=false;picture.enabled=true;
                    picture.sprite=CharacterUiArtwork.GetCharacter(id)?.Visuals?.Idle(UnitFacing.South);
                    drawing=picture;
                }
            }
            if(!owned&&anonymous){drawing.material=null;drawing.color=Color.black;}
            else if(!owned)drawing.gameObject.AddComponent<AbilityAvailabilityVisual>().Configure(()=>false,artwork:new[]{drawing});
            DrawEmblem(card,hero?"Hero roster emblem":"Faction roster emblem",emblem,new Rect(5,5,32,32),1);
            var colors=NameColors(faction);
            var band=Box(card,"Character name band",new Rect(0,113,112,39),colors.Background);
            var label=Box(band,"Roster character name",new Rect(5,2,102,34),Color.clear).gameObject.AddComponent<Text>();
            label.text=!owned&&anonymous?"???":caption;label.font=Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold")??Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize=18;label.fontStyle=FontStyle.Bold;label.color=colors.Text;label.alignment=TextAnchor.MiddleCenter;
            label.raycastTarget=false;label.supportRichText=false;label.resizeTextForBestFit=true;label.resizeTextMinSize=13;label.resizeTextMaxSize=18;
            FactionCardContour.Configure(card,Color.Lerp(accent,new Color(.06f,.13f,.16f),.25f),selected);
            return drawing;
        }
        static void DrawEmblem(RectTransform card,string name,Sprite sprite,Rect frame,float opacity)
        {
            if(sprite==null)return;
            var image=Box(card,name,frame,Color.clear).gameObject.AddComponent<Image>();
            image.sprite=sprite;
            image.preserveAspect=true;
            image.color=new Color(1,1,1,opacity);
            image.raycastTarget=false;
        }

        public static (Color32 Background,Color32 Text) NameColors(string faction)
        {
            switch(faction)
            {
                case "naturalis":return(new Color32(185,220,162,255),new Color32(48,79,56,255));
                case "aquarion":return(new Color32(164,221,232,255),new Color32(38,80,99,255));
                case "geothar":return(new Color32(231,203,168,255),new Color32(98,76,48,255));
                case "volkanar":return(new Color32(244,186,199,255),new Color32(116,63,53,255));
                case "aireola":return(new Color32(182,202,242,255),new Color32(48,66,106,255));
                default:return(new Color32(232,235,231,255),new Color32(55,69,68,255));
            }
        }
        public static RectTransform Box(Transform parent,string name,Rect bounds,Color color)
        {
            var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);
            var rect=(RectTransform)go.transform;rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
            rect.anchoredPosition=new Vector2(bounds.x,-bounds.y);rect.sizeDelta=bounds.size;
            if(color.a>0){var image=go.AddComponent<Image>();image.color=color;image.raycastTarget=false;}
            return rect;
        }
    }
}
