using System;
using System.Globalization;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Values are read fresh on every refresh, including same-tick changes and a
    // new actor/reset for the same OwnedUnit. No simulation steps or writes.
    public readonly struct MatchInspectionValues
    {
        public readonly string Health,Damage,AttackSpeed,Energy;
        public readonly string DamageBaseline,AttackSpeedBaseline;
        public readonly bool HasHealth,HasDamage,HasAttackSpeed,HasEnergy;
        static string N(decimal n)=>n.ToString("0.##",CultureInfo.InvariantCulture);
        static string Pair(decimal value,decimal baseline)=>N(value)+"/"+N(baseline);
        public MatchInspectionValues(decimal health,decimal baseHealth,decimal damage,decimal baseDamage,
            decimal attackSpeed,decimal baseAttackSpeed,decimal energy,decimal maxEnergy)
        {
            Health=Pair(health,baseHealth);Damage=N(damage);
            AttackSpeed=N(attackSpeed)+"/s";Energy=Pair(energy,maxEnergy);
            // Compare the displayed precision so float conversion noise never adds a duplicate base.
            DamageBaseline=N(damage)==N(baseDamage)?"":N(baseDamage);
            AttackSpeedBaseline=N(attackSpeed)==N(baseAttackSpeed)?"":N(baseAttackSpeed)+"/s";
            HasHealth=baseHealth>0||health>0;HasDamage=baseDamage>0||damage>0;
            HasAttackSpeed=baseAttackSpeed>0||attackSpeed>0;HasEnergy=maxEnergy>0;
        }
        public static MatchInspectionValues Read(MatchController match,OwnedUnit owned)
        {
            if(owned?.Definition==null)return default;
            if(match!=null&&match.Phase!=MatchPhase.Menu&&match.Phase!=MatchPhase.Preparation&&
                match.Actors.TryGetValue(owned,out var actor)&&actor!=null)
            {
                if(match.Simulation!=null)
                {
                    var s=match.Simulation.CaptureBattleStats(actor);
                    return new MatchInspectionValues(s.CurrentHealth,s.BaseHealth,s.CurrentDamage,s.BaseDamage,
                        s.CurrentAttacksPerSecond,(decimal)s.BaseAttacksPerSecond,(decimal)s.Energy,(decimal)s.EnergyMax);
                }
                var current=actor.BaseStats;
                return new MatchInspectionValues(actor.PreciseHealth,actor.RoundBaseHealth,current.Attack,actor.RoundBaseDamage,
                    (decimal)current.AttackSpeed,(decimal)actor.RoundBaseAttacksPerSecond,(decimal)actor.Energy,(decimal)current.EnergyMax);
            }
            var stats=UnitStats.FromDefinition(owned.Definition,owned,true);
            decimal rate=(decimal)stats.AttackSpeed;
            return new MatchInspectionValues(stats.MaxHealth,stats.MaxHealth,stats.Attack,stats.Attack,rate,rate,0,(decimal)stats.EnergyMax);
        }
    }
    public sealed class MatchInspectionStats : MonoBehaviour
    {
        Action refresh;
        public void Configure(Action update){refresh=update;Refresh();}
        public void Refresh()=>refresh?.Invoke();
        void LateUpdate()=>Refresh();
        void OnDestroy()=>refresh=null;
    }
    public sealed class MatchAbilityLock : MonoBehaviour
    {
        Func<bool> locked;GameObject icon;
        public void Configure(GameObject visual,Func<bool> condition){icon=visual;locked=condition;Refresh();}
        public void Refresh(){if(icon!=null&&locked!=null)icon.SetActive(locked());}
        void LateUpdate()=>Refresh();
        void OnDestroy(){icon=null;locked=null;}
    }
    public sealed partial class LocalGameUI
    {
        void MatchStatRows(RectTransform parent,OwnedUnit owned,float top)
        {
            var background=HudPlate(parent,"Match stats background",new Rect(12,top,484,184),new Color32(65,86,94,235),10);
            var rows=new RectTransform[4];var labels=new Text[4];var numbers=new Text[4];var comparisons=new Text[4];
            var glyphs=new[]{LobbyGlyph.Health,LobbyGlyph.Damage,LobbyGlyph.AttackSpeed};
            for(int i=0;i<4;i++)
            {
                rows[i]=Panel(parent,"Match stat "+(i<3?glyphs[i].ToString():"Energy"),
                    new Rect(12+(i%2)*248,top+(i/2)*96,236,88),Color.clear,false);
                if(i<3)LobbyIcon(rows[i],glyphs[i],new Rect(8,22,36,36));
                else Image(rows[i],RuleEffectHudIcons.Small(RuleEffectId.Recharge),new Rect(8,22,36,36));
                numbers[i]=Label(rows[i],"",new Rect(52,2,176,36),29,LobbyPaper,FontStyle.Bold,TextAnchor.MiddleLeft);
                numbers[i].name="Stat value";
                numbers[i].resizeTextForBestFit=true;numbers[i].resizeTextMinSize=22;numbers[i].resizeTextMaxSize=29;
                labels[i]=LobbyNumber(rows[i],"",new Rect(52,38,176,24),19,new Color32(204,225,226,255),TextAnchor.MiddleLeft);
                labels[i].name="Stat label";
                comparisons[i]=LobbyNumber(rows[i],"",new Rect(52,63,176,21),16,new Color32(204,225,226,255),TextAnchor.MiddleLeft);
                comparisons[i].name="Stat base comparison";
            }
            // During preparation values depend on the loadout. Combat keeps
            // sampling the live actor, including same-frame changes and resets.
            int lastMask=-1,lastCopies=-1,lastRound=-1;
            bool wasPreparing=false,lastSpanish=false;
            parent.gameObject.AddComponent<MatchInspectionStats>().Configure(()=>{
                var displayed=VisibleUpgrade(owned);
                bool es=GameText.Spanish;
                bool preparing=Match!=null && Match.Phase==MatchPhase.Preparation;
                if(preparing)
                {
                    int mask=EquippedTrickMask(displayed);
                    if(wasPreparing && lastMask==mask && lastCopies==displayed.Copies &&
                        lastRound==Match.Round && lastSpanish==es)return;
                    lastMask=mask;lastCopies=displayed.Copies;lastRound=Match.Round;lastSpanish=es;
                }
                wasPreparing=preparing;
                var value=MatchInspectionValues.Read(Match,displayed);
                var visible=new[]{value.HasHealth,value.HasDamage,value.HasAttackSpeed,value.HasEnergy};
                var values=new[]{value.Health,value.Damage,value.AttackSpeed,value.Energy};
                var names=es?new[]{"Vida","Daño","Vel. de ataque","Energía"}:new[]{"Health","Damage","Attack speed","Energy"};
                var bases=new[]{"",value.DamageBaseline,value.AttackSpeedBaseline,""};
                int slot=0;
                for(int i=0;i<4;i++)
                {
                    rows[i].gameObject.SetActive(visible[i]);
                    if(visible[i]){rows[i].anchoredPosition=new Vector2(12+(slot%2)*248,-top-(slot/2)*96);slot++;}
                    labels[i].text=names[i];numbers[i].text=values[i];
                    comparisons[i].text=string.IsNullOrEmpty(bases[i])?"":"Base: "+bases[i];
                }
                background.gameObject.SetActive(slot>0);
                background.sizeDelta=new Vector2(484,slot>0?((slot+1)/2)*96-8:0);
            });
        }
        void MatchLockIcon(RectTransform parent,Rect rect,Func<bool> locked)
        {
            var root=Panel(parent,"Match ability lock",rect,Color.clear,false);
            LobbyIcon(root,LobbyGlyph.Lock,new Rect(0,0,rect.width,rect.height));
            parent.gameObject.AddComponent<MatchAbilityLock>().Configure(root.gameObject,locked);
        }
    }
}
