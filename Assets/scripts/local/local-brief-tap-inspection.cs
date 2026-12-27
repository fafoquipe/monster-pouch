using System.Collections;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // Wait only for the double-tap window. Opening the modal on the first
        // release would intercept the second press before it reaches the offer.
        const float BriefDoubleTapSeconds = .28f;
        Coroutine briefTapInspection;
        PouchState tappedBriefOwner;
        int tappedBriefRound, tappedBriefSlot = -1;
        long tappedBriefToken;
        float tappedBriefAt;
        TutorialInputStamp? tappedTutorialContext;

        bool SamePendingBriefTap(int slot, long token) => tappedBriefOwner == Match.Player &&
            tappedBriefRound == Match.Round && tappedBriefSlot == slot && tappedBriefToken == token;

        public void BeginBriefOfferPress(int slot, long token)
        {
            if (!SamePendingBriefTap(slot, token) || Time.unscaledTime - tappedBriefAt > BriefDoubleTapSeconds)
            { CancelPendingBriefTap(); return; }
            // A second press owns the gesture now. Its drag/hold/release decides
            // the result; the first tap must not open a sheet under that finger.
            if (briefTapInspection != null) StopCoroutine(briefTapInspection);
            briefTapInspection = null;
        }

        public void CancelPendingBriefTap()
        {
            if (briefTapInspection != null) StopCoroutine(briefTapInspection);
            briefTapInspection = null;
            tappedBriefOwner = null;
            tappedBriefSlot = -1;
        }

        public void TapBriefOffer(int slot, long token)
        {
            if (!UnitHoldAllowed || !BriefReady || Match.PreparationLocked || !CurrentOffer(slot, token, out var offer))
            { CancelPendingBriefTap(); return; }
            if(TutorialRestricted&&!TutorialAllowsOffer(slot,token,TutorialAction.InspectOffer)&&!TutorialAllowsOffer(slot,token,TutorialAction.Upgrade))return;
            bool twice = TutorialContextValid(tappedTutorialContext) && SamePendingBriefTap(slot, token) && Time.unscaledTime - tappedBriefAt <= BriefDoubleTapSeconds;
            CancelPendingBriefTap();
            if (twice)
            {
                // Only an existing unit can receive a copy upgrade. An unowned
                // offer still opens its information; deployment remains a drag.
                if (Match.Player.Owned.ContainsKey(offer.UnitId)) SelectOffer(slot, token);
                else InspectOffer(slot, token);
                return;
            }
            tappedBriefOwner = Match.Player;
            tappedBriefRound = Match.Round;
            tappedBriefSlot = slot;
            tappedBriefToken = token;
            tappedBriefAt = Time.unscaledTime;
            tappedTutorialContext=TutorialInputContext;
            PlaySound("UI_mini_seleccionar");
            briefTapInspection = StartCoroutine(InspectAfterBriefTap(slot, token));
        }

        IEnumerator InspectAfterBriefTap(int slot, long token)
        {
            while (Time.unscaledTime - tappedBriefAt < BriefDoubleTapSeconds)
            {
                if (!TutorialContextValid(tappedTutorialContext)||!SamePendingBriefTap(slot, token) || !UnitHoldAllowed || !BriefReady || Match.PreparationLocked ||
                    !CurrentOffer(slot, token, out _) || dragGhost != null || boardGesture.Active)
                {
                    briefTapInspection = null;
                    CancelPendingBriefTap();
                    yield break;
                }
                yield return null;
            }
            bool valid = TutorialContextValid(tappedTutorialContext)&&SamePendingBriefTap(slot, token) && UnitHoldAllowed && BriefReady &&
                !Match.PreparationLocked && CurrentOffer(slot, token, out _);
            briefTapInspection = null;
            CancelPendingBriefTap();
            if (valid) InspectOffer(slot, token);
        }

        public void TapUnitCard(OwnedUnit unit, bool enemy)
        {
            if(!TutorialAllowsUnit(unit,enemy,false))return;
            CancelPendingBriefTap();
            if (!UnitHoldAllowed || unit == null) return;
            if (!enemy && (unit.Location == UnitLocation.Brief || unit.Location == UnitLocation.Bench)) ShowInspection(unit, false);
            else Select(unit, enemy);
        }
    }
}
