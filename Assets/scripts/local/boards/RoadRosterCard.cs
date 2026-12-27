using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local.Boards
{
    public static class RoadRosterCard
    {
        public static RectTransform Draw(Transform root,RoadCharacter character,Rect bounds)
        {
            var tile=RosterCharacterCard.Box(root,"Road character "+character.Id,bounds,Color.clear);
            var card=RosterCharacterCard.Box(tile,"Roster card",new Rect(0,0,RosterCharacterCard.Width,RosterCharacterCard.Height),Color.clear);
            card.localScale=new Vector3(bounds.width/RosterCharacterCard.Width,bounds.height/RosterCharacterCard.Height,1);
            var figure=RosterCharacterCard.Draw(card,character.Id,character.Name,character.IsHero,owned:character.Owned,
                anonymous:character.HideLockedArtwork,facing:UnitFacing.SouthEast).rectTransform;
            // uGUI fits a preserved-aspect sprite around the pivot. Center the turned pose
            // between the inner edge of the contour (y=3) and the name band (y=113).
            figure.pivot=new Vector2(.5f,.5f);
            figure.anchoredPosition=new Vector2(RosterCharacterCard.Width*.5f,-58);
            if(!character.Owned)
            {
                var padlock=RosterCharacterCard.Box(card,"Road character lock",new Rect(85,84,22,26),Color.clear);
                var ink=new Color32(30,43,49,255);var paper=new Color32(243,240,218,255);
                RosterCharacterCard.Box(padlock,"Shackle border",new Rect(3,0,16,16),ink);
                RosterCharacterCard.Box(padlock,"Closed shackle",new Rect(5,2,12,12),paper);
                RosterCharacterCard.Box(padlock,"Shackle opening",new Rect(8,5,6,9),ink);
                RosterCharacterCard.Box(padlock,"Lock body",new Rect(0,11,22,15),ink);
                RosterCharacterCard.Box(padlock,"Lock face",new Rect(2,13,18,11),paper);
                RosterCharacterCard.Box(padlock,"Keyhole",new Rect(9,16,4,5),ink);
            }
            foreach(var graphic in tile.GetComponentsInChildren<Graphic>())graphic.raycastTarget=false;
            return tile;
        }
    }
}
