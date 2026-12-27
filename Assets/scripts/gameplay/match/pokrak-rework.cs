using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        sealed class PokrakPulse
        {
            public ActorClock Source;
            public int Version,Until,Next,Interval,Damage;
            public BoardCell[] Cells;
        }
        readonly List<PokrakPulse> pokrakPulses=new List<PokrakPulse>();
        readonly Dictionary<ActorClock,float> pokrakRefund=new Dictionary<ActorClock,float>();
        void ClearPokrakBubbles(){pokrakBubbles.Clear();pokrakPulses.Clear();pokrakRefund.Clear();}
        void RefundPokrakEnergy(ActorClock actor)
        {if(pokrakRefund.TryGetValue(actor,out var energy)){pokrakRefund.Remove(actor);actor.Unit.AddEnergy(energy);}}
        BoardCell[] PokrakSquare(ActorClock caster,string effect,BoardCell center,int width)
        {
            var cells=PokrakBubbleCells(center.Coordinates,width).Select(p=>board.GetCell(p.x,p.y)).Where(c=>c!=null).ToArray();
            return ResolveAbilityArea(caster,effect,center,cells);
        }
        void CastPokrakBubbles(ActorClock caster)
        {
            var source=caster.Unit;var center=source.CurrentCell;
            if(!source.IsAlive||center==null)return;
            int duration=EffectDurationTicks(V(caster,"pokrak-bubbles","duration",3));
            bool expanded=Has(caster,"pokrak-expanded-bubbles");
            string effect=expanded?"pokrak-expanded-bubbles":"pokrak-bubbles";
            var cells=expanded?ResolveAbilityArea(caster,effect,center,board.GetAllCells().Where(c=>
                Math.Abs(c.X-center.X)+Math.Abs(c.Y-center.Y)<=Math.Max(0,Mathf.RoundToInt(V(caster,effect,"radius",2)))).ToArray()):
                PokrakSquare(caster,effect,center,Mathf.RoundToInt(V(caster,effect,"width",3)));
            float reduction=Mathf.Clamp01((Has(caster,"pokrak-reinforced-bubbles")?
                V(caster,"pokrak-reinforced-bubbles","reduction",30):V(caster,"pokrak-bubbles","reduction",25))/100f);
            int recipients=0;
            if(duration>0&&reduction>0)foreach(var actor in actors)
            {
                var recipient=actor.Unit;
                if(recipient==null||!recipient.IsAlive||!recipient.isActiveAndEnabled||recipient.IsReviving||recipient.IsProtectedDuringJump||
                    recipient.Side!=source.Side||!cells.Contains(recipient.CurrentCell))continue;
                if(!ApplyReduction(actor,reduction,tick+duration,"pokrak-guard"))continue;
                pokrakBubbles.Add(new PokrakBubble{Source=source,Recipient=recipient,SourceVersion=source.CombatResetVersion,
                    RecipientVersion=recipient.CombatResetVersion,Until=actor.DamageReductionUntil,Reduction=actor.DamageReduction,VisualCells=cells});
                recipients++;
            }
            pokrakRefund[caster]=recipients*Math.Max(0,V(caster,"pokrak-bubbles","energyPerAlly",2));
            if(Has(caster,"pokrak-pulse-bubbles")&&duration>0)
            {
                const string pulse="pokrak-pulse-bubbles";
                int interval=Math.Max(1,AbilityTiming.Ticks(V(caster,pulse,"interval",.5f)));
                int damage=Math.Max(0,Mathf.RoundToInt(V(caster,pulse,"damage",1)));
                if(damage>0)pokrakPulses.Add(new PokrakPulse{Source=caster,Version=source.CombatResetVersion,Until=tick+duration,
                    Next=tick+interval,Interval=interval,Damage=damage,Cells=PokrakSquare(caster,pulse,center,Mathf.RoundToInt(V(caster,pulse,"width",3)))});
            }
            if(!HasEditedArea(caster,effect))AreaEffect?.Invoke(source,"pokrak-bubbles",cells);
            lastChangeTick=tick;
        }
        void TickPokrakPulses()
        {
            foreach(var pulse in pokrakPulses.ToArray())
            {
                // Released ground pulses survive the caster's defeat, never its reset or combat end.
                if(pulse.Source.Unit==null||pulse.Source.Unit.CombatResetVersion!=pulse.Version||tick>pulse.Until)
                {pokrakPulses.Remove(pulse);continue;}
                if(tick<pulse.Next)continue;
                pulse.Next+=pulse.Interval;
                foreach(var enemy in actors.ToArray())
                    if(enemy.Unit!=null&&enemy.Unit.IsAlive&&enemy.Unit.Side!=pulse.Source.Unit.Side&&pulse.Cells.Contains(enemy.Unit.CurrentCell))
                        DirectDamage(pulse.Source,enemy,pulse.Damage);
                AreaEffect?.Invoke(pulse.Source.Unit,"pokrak-pulse-bubbles",pulse.Cells);
            }
        }
    }
}
