using System;
using System.Collections;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        object challengeLivesAttempt;
        int challengeLivesShown;
        readonly float[] challengeLifeStarted={-1,-1,-1};
        readonly ChallengeWoodenDeath[] challengeLifeVariants=new ChallengeWoodenDeath[3];
        readonly ChallengeWoodenDeath[] challengeDeathBag=(ChallengeWoodenDeath[])Enum.GetValues(typeof(ChallengeWoodenDeath));
        readonly System.Random challengeDeathRandom=new System.Random(Guid.NewGuid().GetHashCode());
        int challengeDeathBagIndex=10;

        void RenderChallengeLives(RectTransform summary,object attempt,int losses)
        {
            losses=Mathf.Clamp(losses,0,3);
            if(!Equals(challengeLivesAttempt,attempt))
            {
                challengeLivesAttempt=attempt;challengeLivesShown=losses;
                for(int i=0;i<3;i++)challengeLifeStarted[i]=-1;
            }
            if(losses<challengeLivesShown)challengeLivesShown=losses;
            for(int i=losses;i<3;i++)challengeLifeStarted[i]=-1;
            var lives=new ChallengeWoodenLife[3];
            for(int i=0;i<3;i++)
            {
                var slot=Panel(summary,"Challenge life "+(i+1),new Rect(286+i*66,11,62,72),Color.clear,false);
                lives[i]=slot.gameObject.AddComponent<ChallengeWoodenLife>();
                bool knownLoss=i<losses&&i<challengeLivesShown;
                bool hasStart=knownLoss&&challengeLifeStarted[i]>=0;
                lives[i].Configure(font,knownLoss,hasStart,challengeLifeVariants[i],hasStart?Mathf.Max(0,Time.unscaledTime-challengeLifeStarted[i]):0);
            }
            if(losses>challengeLivesShown)StartCoroutine(RevealChallengeLosses(page,attempt,losses,lives));
        }
        IEnumerator RevealChallengeLosses(RectTransform owner,object attempt,int losses,ChallengeWoodenLife[] lives)
        {
            // Swipe previews may render this room offscreen. Consume a new defeat only
            // after the real page is visible, and retain its clock across UI rebuilds.
            while(owner!=null&&(owner!=page||menuPage!="challenges"||navigatingMenu||menuDragging||menuSwipeSettling||
                MapTransitionActive||LoadingArtworkScreen.IsBlocking||MatchEntryLoadingScreen.IsBlocking))yield return null;
            if(owner==null||Match==null||Match.Phase!=MatchPhase.Menu||!Equals(challengeLivesAttempt,attempt))yield break;
            int first=challengeLivesShown;
            challengeLivesShown=Mathf.Max(challengeLivesShown,losses);
            for(int i=first;i<losses;i++)
            {
                challengeLifeStarted[i]=Time.unscaledTime;
                challengeLifeVariants[i]=NextChallengeWoodenDeath();
                if(lives[i]!=null)lives[i].Configure(font,true,true,challengeLifeVariants[i]);
            }
        }
        ChallengeWoodenDeath NextChallengeWoodenDeath()
        {
            if(challengeDeathBagIndex>=challengeDeathBag.Length)
            {
                for(int i=challengeDeathBag.Length-1;i>0;i--)
                {
                    int other=challengeDeathRandom.Next(i+1);
                    var swap=challengeDeathBag[i];challengeDeathBag[i]=challengeDeathBag[other];challengeDeathBag[other]=swap;
                }
                challengeDeathBagIndex=0;
            }
            return challengeDeathBag[challengeDeathBagIndex++];
        }
    }
}
