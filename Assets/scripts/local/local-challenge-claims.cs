using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        void ClaimLocalChallengeMilestone(int milestone)
        {
            if(challengeRestartBusy||!ReloadLocalChallengeState())return;
            var state=localChallengeState;
            if(state.Progress==null||state.Progress.BestWins<milestone||state.Progress.ClaimedWins.Contains(milestone))return;
            string profile=guestProfile.ProfileId,cycle=state.Window.Id;
            var store=guestProfileStore;
            if(!CommitLocalChallenge(()=>store.ClaimChallenge(Match.Config,profile,cycle,milestone,DateTime.UtcNow),out var committed))
            {RenderPage();return;}
            PlaySound("UI_recompensa_reclamar");RenderPage();
            if(!string.IsNullOrEmpty(committed.EconomyRewardId))ShowEconomyBundle(committed.EconomyRewardId,()=>{CloseModal();RenderPage();});
            else
            {
                var receipt=guestProfile.WalletEvents.Find(e=>e.Id==GuestChallengePolicy.ClaimReceiptId(cycle,milestone));
                if(receipt!=null)ShowCaseRewardPresentation(Array.Empty<string>(),receipt.Amounts,()=>{CloseModal();RenderPage();},
                    GameText.Spanish?"PREMIOS OBTENIDOS":"REWARDS RECEIVED",false,"Challenge rewards received","Close challenge rewards");
            }

        }
    }
}
