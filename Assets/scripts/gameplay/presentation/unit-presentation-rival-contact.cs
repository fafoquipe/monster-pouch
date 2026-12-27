using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        enum BoardContact { Neutral, Ally, Rival }
        static readonly Color AllyShadowTint = new Color32(18, 57, 120, 255);
        static readonly Color RivalShadowTint = new Color32(115, 18, 72, 255);
        BoardContact boardContact;
        public string FigureId => art?.Id;
        public SpriteRenderer ContactShadowRenderer => shadow;
        // Read the same contact classification as the shadow. No actor-side/ID inference.
        public static Color NeutralContactTint => new Color32(68, 79, 96, 255);
        public Color ContactShadowTint => boardContact == BoardContact.Ally ? AllyShadowTint :
            boardContact == BoardContact.Rival ? RivalShadowTint : NeutralContactTint;
        public bool IsFullyHidden => explicitlyHidden;
        public void ConfigurePreparationFigure(MonsterPouch.Gameplay.Board.BoardWorldMapper world,UnitArt template)
        {
            // The dummy summon has distinct artwork even before its BattleUnit is available.
            Configure(null,world,template?.Id=="dummy"?WoodenDummyArt.Create(template):template);
        }
        public void SetRivalContact(bool visible)
        {
            SetBoardContact(visible ? BoardContact.Rival : BoardContact.Neutral);
        }
        public void SetAlliedContact() => SetBoardContact(BoardContact.Ally);
        void SetBoardContact(BoardContact next)
        {
            if(boardContact == next) return;
            boardContact = next;
            if(shadow == null) return;
            if(next == BoardContact.Neutral)
                shadow.transform.localScale = ContactShadowScale(art, mapper != null ? mapper.CellSize.x : ReferenceTileWidth);
            shadow.color = new Color(.015f,.025f,.035f,ShadowOpacity);
            ApplyBoardContact();
        }
        void ApplyBoardContact()
        {
            if(boardContact == BoardContact.Neutral || shadow == null || unit != null && unit.IsInvisible) return;
            // Keep the projected ground footprint independent of the body, parent and animation.
            var cell=mapper!=null?mapper.CellSize:Vector2.one*ReferenceTileWidth;
            var parentScale=shadow.transform.parent.lossyScale;
            var spriteSize=shadow.sprite.bounds.size;
            shadow.transform.localScale=new Vector3(
                .9f*Mathf.Abs(cell.x)/Mathf.Max(.0001f,Mathf.Abs(parentScale.x)*spriteSize.x),
                .56f*Mathf.Abs(cell.y)/Mathf.Max(.0001f,Mathf.Abs(parentScale.y)*spriteSize.y),1);
            var tint = ContactShadowTint;
            tint.a = .92f * Mathf.Clamp01(shadow.color.a / ShadowOpacity);
            shadow.color = tint;
        }
    }
}
