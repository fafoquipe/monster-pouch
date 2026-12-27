using System.Globalization;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public static class EronyaRoundPresentation
    {
        public static string HealthTotal(decimal health) =>
            decimal.Round(health,0,System.MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);

        public static float RelativeFill(EronyaRoundScore team,EronyaRoundScore opponent)
        {
            decimal fraction=team.InitialHealth>0 ? team.Health/team.InitialHealth : 0;
            decimal other=opponent.InitialHealth>0 ? opponent.Health/opponent.InitialHealth : 0;
            if(fraction<=0)return 0;
            return fraction>=other ? 1f : (float)(fraction/other);
        }

        public static float FillProgress(float age,float duration)
        {
            return RoundHealthOrbSchedule.FillProgress(age,duration);
        }

        public static string TokenLabel(BoardSide token,BoardSide local,bool spanish) =>
            spanish?(token==local?"Ficha: tú":"Ficha: rival"):(token==local?"Token: you":"Token: opponent");
    }

    public sealed partial class LocalGameUI
    {
        void UpdateEronyaRoundComparison(float progress)
        {
            var sim=Match.Simulation;
            PresentedBlueHealth=ShowTeamHealth(blueHealthBar,blueHealthTotal,sim.EronyaBlueScore,sim.EronyaRedScore,progress);
            PresentedRedHealth=ShowTeamHealth(redHealthBar,redHealthTotal,sim.EronyaRedScore,sim.EronyaBlueScore,progress);
        }
        static float ShowTeamHealth(RoundHealthBarArtwork bar,Text text,EronyaRoundScore score,EronyaRoundScore opponent,float progress)
        {
            decimal shown=score.Health*(decimal)progress;
            if(bar!=null&&text!=null)
            {
                bar.SetValue(EronyaRoundPresentation.RelativeFill(score,opponent)*progress,1);
                text.text=EronyaRoundPresentation.HealthTotal(shown);
            }
            return (float)shown;
        }
    }
}
