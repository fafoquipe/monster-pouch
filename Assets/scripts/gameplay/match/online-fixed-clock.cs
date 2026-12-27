using System;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class MatchController
    {
        // Rendering may batch time; gameplay delivery ordering may not.
        // Retain catch-up debt within a phase and bound CPU work per rendered frame.
        const int MaximumOnlineStepsPerAdvance=100;
        double onlineClockDebt;
        MatchPhase onlineClockPhase;
        public int OnlinePhaseTicks {get;private set;}
        void ResetOnlineClock(){onlineClockDebt=0;OnlinePhaseTicks=0;onlineClockPhase=Phase;}
        void AdvanceOnlineClock(float elapsed)
        {
            if(onlineClockPhase!=Phase)ResetOnlineClock();
            if(AuthorityControlled&&Phase==MatchPhase.Preparation)
            {
                // Preparation follows the server clock and never consumes network wait.
                // Confirmed commands reproject at their receipt ticks before this advances.
                for(int i=0;i<MaximumOnlineStepsPerAdvance&&OnlinePhaseTicks<AuthorityPreparationTargetTicks;i++)
                {AdvanceMoonkenDeliveries(Bo5MatchReplay.StepSeconds);OnlinePhaseTicks++;}
                Remaining=Math.Max(0,4000-OnlinePhaseTicks)*Bo5MatchReplay.StepSeconds;
                if(OnlinePhaseTicks>=4000&&!OnlineReady&&!authorityCommandPending)Ready();
                return;
            }
            onlineClockDebt+=elapsed;
            double step=Bo5MatchReplay.StepSeconds;
            for(int i=0;i<MaximumOnlineStepsPerAdvance&&onlineClockDebt>=step;i++)
            {
                bool presentation=Phase==MatchPhase.RoundResult||Phase==MatchPhase.MatchResult;
                // Network waiting is not extra economy time between rounds.
                if(presentation&&OnlinePhaseTicks>=Bo5MatchReplay.TransitionTicks(RoundTransitionDuration))
                {onlineClockDebt=0;return;}
                var phase=Phase;onlineClockDebt-=step;AdvanceCore(Bo5MatchReplay.StepSeconds);OnlinePhaseTicks++;
                // The exact combat-end snapshot must be visible before presentation
                // starts. Residual render time does not cross a phase barrier.
                if(Phase!=phase){ResetOnlineClock();return;}
                if(presentation)RoundResultElapsed=OnlinePhaseTicks>=Bo5MatchReplay.TransitionTicks(RoundTransitionDuration)
                    ?RoundTransitionDuration:OnlinePhaseTicks*Bo5MatchReplay.StepSeconds;
                if(Phase==MatchPhase.Preparation)
                {
                    // Auto-ready is exactly tick4000; repeated float subtraction
                    // must not grant an extra command after the server deadline.
                    Remaining=Math.Max(0,4000-OnlinePhaseTicks)*Bo5MatchReplay.StepSeconds;
                    if(OnlinePhaseTicks>=4000&&!OnlineReady)Ready();
                }
            }
        }
    }
}
