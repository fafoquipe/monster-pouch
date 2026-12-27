using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        RectTransform battleTrayRoot;
        const float BriefCaseWidth=516,BattleBankWidth=324,TrayHeaderHeight=64,TrayFooterHeight=80,BoardTrayFooterReserve=96;
        const float BriefOfferCostSize=54;
        const float CombatMoonkenDiameter=60;
        // The playable rail ends 26 units above the tray. The lid starts at 68
        // and the tallest open portraits reach 70. Fit both pulses between them.
        Rect PreparationCounterRect(bool reroll)
        {
            float diameter=Mathf.Min(72,90/Mathf.Max(1,currencyPunchScale));
            float slot=(BriefCaseWidth-BattleBankWidth)*.5f;
            float center=BriefCaseWidth-slot*.5f-(reroll?0:slot-3);
            return new Rect(center-diameter*.5f,21-diameter*.5f,diameter,diameter);
        }
        // Centers of the three velvet wells in the approved toy-case artwork.
        float BattleBriefSlotCenter(int slot)=>BriefCaseWidth*(.19f+.31f*slot);
        float trayBankHeight=46,trayLidHeight=76,trayOfferHeight=92,trayPortraitHeight=124,trayHeight=294;
        float TrayCaseTop=>TrayHeaderHeight+4+Mathf.Max(0,trayPortraitHeight-124);
        float TrayBriefBodyTop=>TrayCaseTop+trayLidHeight;
        float TrayCaseBottom=>TrayBriefBodyTop+trayOfferHeight;
        float TrayBankTop=>8;
        float TrayFooterTop=>TrayCaseBottom;
        float WantedBattleTrayHeight=>TrayCaseTop+BriefCaseWidth*(BattleBriefLidAspect+BattleBriefBodyAspect)+TrayFooterHeight;
        internal float BattlePreparationBoardBottom
        {
            get
            {
                if(page==null)return 712;
                Rect safe=BattleSafePageRect();
                float portraitHeight=124+Mathf.Clamp((safe.height-960)*.5f,0,52)*.8f;
                // Keep the board framing fixed while the visual tray sits slightly lower.
                float height=TrayHeaderHeight+4+Mathf.Max(0,portraitHeight-124)+BriefCaseWidth*(BattleBriefLidAspect+BattleBriefBodyAspect)+BoardTrayFooterReserve;
                return safe.yMax-8-height-4;
            }
        }

        Rect BattleSafePageRect()
        {
            Rect safe=Screen.safeArea;
            if(safe.width<=0||safe.height<=0)safe=new Rect(0,0,Screen.width,Screen.height);
            // High-order blue side margins cover everything outside this aperture.
            // Keep physical safe-area top/bottom, constrain only the usable width.
            if(sceneryCamera!=null&&sceneryCamera.enabled&&sceneryCamera.pixelRect.width>0)
            {
                Rect visible=sceneryCamera.pixelRect;
                float left=Mathf.Max(safe.xMin,visible.xMin),right=Mathf.Min(safe.xMax,visible.xMax);
                if(right>left){safe.xMin=left;safe.xMax=right;}
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(page,new Vector2(safe.xMin,safe.yMax),null,out var tl);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(page,new Vector2(safe.xMax,safe.yMin),null,out var br);
            return new Rect(tl.x-page.rect.xMin,page.rect.yMax-tl.y,br.x-tl.x,tl.y-br.y);
        }
        void MeasureBattleTray(Rect safe)
        {
            float extra=Mathf.Clamp((safe.height-960)*.5f,0,52);
            trayBankHeight=BattleBankSprite==null?46:BattleBankWidth*BattleBankSprite.rect.height/BattleBankSprite.rect.width;
            trayLidHeight=BriefCaseWidth*BattleBriefLidAspect;
            trayOfferHeight=BriefCaseWidth*BattleBriefBodyAspect;
            // The portrait envelope is independent of the authored case proportions.
            trayPortraitHeight=124+extra*.8f;
            trayHeight=WantedBattleTrayHeight;
        }
        Rect BattleTrayRect(Rect safe)
        {
            return new Rect(safe.center.x-BriefCaseWidth*.5f,safe.yMax-2-trayHeight,BriefCaseWidth,trayHeight);
        }
        void LayoutBattleTray(Rect safe)
        {
            if(battleTrayRoot==null)return;
            float portraitHeight=124+Mathf.Clamp((safe.height-960)*.5f,0,52)*.8f;
            float wanted=TrayHeaderHeight+4+Mathf.Max(0,portraitHeight-124)+BriefCaseWidth*(BattleBriefLidAspect+BattleBriefBodyAspect)+TrayFooterHeight;
            // A changed orientation changes allocations, not the board or the camera.
            if(Mathf.Abs(wanted-trayHeight)>.5f)rebuild=true;
            SetRect(battleTrayRoot,BattleTrayRect(safe));
            if(Match.Phase!=MonsterPouch.Gameplay.Match.MatchPhase.Preparation && currencyCounter!=null)
            {
                SetRect(currencyCounter,new Rect(safe.xMax-20-CombatMoonkenDiameter,safe.yMax-12-CombatMoonkenDiameter,
                    CombatMoonkenDiameter,CombatMoonkenDiameter));
            }
        }
        void ApplySharedBriefLayout(RectTransform tray,Rect safe)
        {
            var group=Panel(tray,"Shared brief",new Rect(0,0,BriefCaseWidth,TrayCaseBottom),Color.clear,false);
            foreach(string name in new[]{"Brief body","Brief lid","Brief drop","Brief contents","Brief closed"})
            {
                var child=tray.Find(name);
                if(child!=null)child.SetParent(group,false);
            }
            group.SetAsFirstSibling();
            BindBriefPhaseVisibility(tray,group,safe);
            LayoutBattleTray(safe);
        }
    }
}
