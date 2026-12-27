using System;
using System.Collections.Generic;
using System.Text;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Local
{
    public static class BasicEffectDescriptions
    {
        public static string Describe(IEnumerable<BasicEffectAssignment> assignments,bool es)
        {
            var actions=new StringBuilder();
            var details=new StringBuilder();
            Append(assignments,es,actions,details);
            return actions.Append(details).ToString();
        }
        public static void Append(IEnumerable<BasicEffectAssignment> assignments,bool es,StringBuilder actions,StringBuilder details)
        {
            foreach(var a in assignments??Array.Empty<BasicEffectAssignment>())
            {
                var p=a?.Payload;if(!RosterSheetText.Active(p))continue;
                bool friendly=BasicEffectAssignment.Friendly(p.Effect);
                string target=a.Destination==BasicEffectDestination.OneTarget?(es?(friendly?"a un aliado":"al enemigo alcanzado"):(friendly?"to an ally":"to the enemy hit")):
                    es?(friendly?"a los aliados en un área":"a los enemigos en un área"):(friendly?"to allies in an area":"to enemies in an area");
                string start=es?"Al impactar, el ataque ":"On impact, the attack ";
                if(a.Destination==BasicEffectDestination.Ground)
                    start=es?"El ataque deja una zona en el suelo que ":"The attack leaves a ground zone that ";
                var text=new StringBuilder(start+RosterSheetText.Action(p,es,target));
                if(a.Destination==BasicEffectDestination.Ground)
                    text.Append(a.Activation==BasicGroundActivation.OnEntry?(es?" al entrar.":" on entry."):
                        a.Activation==BasicGroundActivation.Pulses?(es?" mediante pulsos.":" through pulses."):(es?" al entrar y mediante pulsos.":" on entry and through pulses."));
                else text.Append('.');
                if(p.PersistBetweenRounds)text.Append(es?" Persiste entre rondas.":" Persists between rounds.");
                if(actions.Length>0)actions.Append('\n');
                actions.Append(text);
                text.Clear();
                RosterSheetText.PayloadFields(text,p,es,false);
                if(a.Destination==BasicEffectDestination.Ground)
                {
                    if(!RoundEffectDuration.IsRoundLong(a.GroundDuration))RosterSheetText.Field(text,es?"Duración del suelo":"Ground duration",a.GroundDuration," s",es);
                    if(a.Activation!=BasicGroundActivation.OnEntry)RosterSheetText.Field(text,es?"Intervalo del suelo":"Ground interval",a.GroundInterval," s",es);
                }
                if(text.Length>0)details.Append("\n\n").Append(RosterSheetText.EffectName(p.Effect,es)).Append(text);
            }
        }
    }
}
