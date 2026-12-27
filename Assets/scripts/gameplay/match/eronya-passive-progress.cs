using System;
using System.Collections.Generic;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        private void EronyaCollectPassiveProgress(ActorClock actor,List<PassiveProgress> output)
        {
            if(!EronyaValidActor(actor))return;
            int Every(string effect,string key,int fallback)=>Math.Max(1,(int)Math.Round(V(actor,effect,key,fallback),MidpointRounding.AwayFromZero));
            string id=Id(actor);
            if(CurrentAlvora(actor)){int attacks=alvoraClocks.TryGetValue(actor,out var notes)&&notes.Version==actor.Unit.CombatResetVersion?notes.Basics:0;output.Add(new PassiveProgress(AlvoraMain,attacks,Every(AlvoraMain,"every",3)));return;}
            if(id=="antidota"&&!CurrentNidra(actor))
            {
                string effect=id=="cael"?"cael-voluntad-del-guardian":"antidota-savia-compartida";
                output.Add(new PassiveProgress(effect,EronyaNaturalisPassiveProgress(actor),Every(effect,"everyAttacks",3),EronyaNaturalisPassiveActivations(actor)));
            }
            if(!EronyaAquarionStates.TryGetValue(actor,out var state)||state.ResetVersion!=actor.Unit.CombatResetVersion)return;
            if(id=="drayven")
            {
                string effect=id=="drayven"?"drayven-dominio-de-las-mareas":"jabalinero-punta-toxica";
                output.Add(new PassiveProgress(effect,state.Basics,Every(effect,"everyHits",3)));
            }
            else if(id=="titanica"&&!CurrentTina(actor))
            {
                output.Add(new PassiveProgress("titanica-hielo-firme",state.FirmIceAttacks,Every("titanica-hielo-firme","magicEvery",4)));
                if(EronyaHasTrick(actor,1))output.Add(new PassiveProgress("titanica-ancla-profunda",state.DeepAnchorAttacks,Every("titanica-ancla-profunda","physicalEvery",5)));
            }
        }
    }
}
