using System;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class MatchController
    {
        string authorityCountdownSession;
        int authorityCountdownRound,authorityCountdownTicks;
        public float PreparationCountdownRemaining => AuthorityControlled&&Phase==MatchPhase.Preparation&&
            authorityCountdownSession==SessionId&&authorityCountdownRound==Round
            ?Math.Max(0,4000-authorityCountdownTicks)*Bo5MatchReplay.StepSeconds:Remaining;
        public void SetAuthorityPreparationCountdown(int ticks)
        {
            // A delayed status reply cannot make the public timer run backwards.
            if(authorityCountdownSession==SessionId && authorityCountdownRound==Round)
                ticks=Math.Max(ticks,authorityCountdownTicks);
            authorityCountdownSession=SessionId;authorityCountdownRound=Round;
            authorityCountdownTicks=Math.Max(0,Math.Min(4000,ticks));
        }
        public bool CanTogglePreparationReady => Phase==MatchPhase.Preparation&&!Paused&&!RoundIntroductionPending&&
            !OnlineAdmissionPrepared&&!IsTraining&&PreparationCountdownRemaining>0&&
            (AuthorityControlled?!AuthorityFrozen&&AuthorityPreparationOpen&&!authorityCommandPending:!PreparationLocked);
    }
}
