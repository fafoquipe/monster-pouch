using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // One reusable effect vocabulary for the entire roster. Combat owns every trigger.
    public sealed partial class CombatStatusEffects : MonoBehaviour
    {
        sealed class Effect
        {
            public RectTransform Root; public Image Dome; public Image[] Sparks; public Text Caption;
            public SpriteRenderer Floor, Body; public Sprite GuardDecoration; public BattleUnit Actor; public Vector3 Anchor;
            public SpriteRenderer WorldBack, WorldFront;
            public float AppliedAt;
            public string Kind; public float Age, Duration, Size, ShieldHitTime; public int LastShield; public bool Persistent, Follow;
            public ContactVisual Contact;
            public TotemRevivalGraphic TotemBurst;
            public BattleAccentGraphic Guard;
            public int LastFishPoints;
            public float FishStartedAt,FishImpactAt;
            public int ResetVersion;
        }
        MatchController match; Camera cameraView; RectTransform layer; Font font;
        CombatSimulation simulation; ObjectPool<Effect> pool; Material glowMaterial;
        readonly List<Effect> active=new List<Effect>(64);
        readonly Dictionary<string,Sprite> sprites=new Dictionary<string,Sprite>();
        const int Limit=64;
        public int ActiveEffectCount=>active.Count;
        public int CreatedEffectCount=>pool?.CountAll??0;

        public void Configure(MatchController owner,RectTransform canvas,Camera camera)
        {
            Unsubscribe();Clear();match=owner;cameraView=camera;
            if(layer==null)
            {
                layer=new GameObject("Combat status effects",typeof(RectTransform)).GetComponent<RectTransform>();
                layer.SetParent(canvas,false);layer.anchorMin=Vector2.zero;layer.anchorMax=Vector2.one;layer.offsetMin=layer.offsetMax=Vector2.zero;
            }
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if(glowMaterial==null)glowMaterial=new Material(Resources.Load<Material>("MonsterPouch/GroundGlowMaterial"));
            var a=match.Mapper.GetWorldPosition(match.Board.GetCell(0,0));
            var b=match.Mapper.GetWorldPosition(match.Board.GetCell(BoardManager.Width-1,BoardManager.Height-1));
            Vector2 half=new Vector2(Mathf.Abs(match.Mapper.CellSize.x),Mathf.Abs(match.Mapper.CellSize.y))*.5f;
            glowMaterial.SetVector("_BoardRect",new Vector4(Mathf.Min(a.x,b.x)-half.x,Mathf.Min(a.y,b.y)-half.y,Mathf.Max(a.x,b.x)+half.x,Mathf.Max(a.y,b.y)+half.y));
            pool??=new ObjectPool<Effect>(CreateEffect,null,null,DestroyEffect,false,16,Limit);
            match.Healed+=Healed;match.CriticalImpacted+=Critical;match.AttackReset+=ResetAttack;match.HealingArea+=HealArea;
            match.Reviving+=Reviving;match.LethalImpacted+=SharedLethal;match.AbilityUsed+=SharedAbilityUsed;match.Revived+=SharedRevived;match.Teleported+=SharedTeleported;simulation=match.Simulation;if(simulation!=null)simulation.VisualEffectResolved+=SharedNotification;
            var numbers=GetComponent<CombatDamageNumbers>();
            if(numbers==null)numbers=gameObject.AddComponent<CombatDamageNumbers>();
            numbers.Configure(owner,canvas,camera);
        }
        Effect CreateEffect()
        {
            var fx=new Effect();
            fx.Root=new GameObject("pooled-effect",typeof(RectTransform)).GetComponent<RectTransform>();fx.Root.SetParent(layer,false);
            fx.Root.anchorMin=fx.Root.anchorMax=fx.Root.pivot=Vector2.one*.5f;fx.Root.sizeDelta=Vector2.zero;
            var domeGo=new GameObject("torso-dome",typeof(RectTransform),typeof(Image));domeGo.transform.SetParent(fx.Root,false);
            fx.Dome=domeGo.GetComponent<Image>();fx.Dome.raycastTarget=false;
            fx.Sparks=new Image[6];
            for(int i=0;i<fx.Sparks.Length;i++)
            {
                var go=new GameObject("effect-particle",typeof(RectTransform),typeof(Image));go.transform.SetParent(fx.Root,false);
                var image=go.GetComponent<Image>();image.raycastTarget=false;fx.Sparks[i]=image;
            }
            var textGo=new GameObject("effect-caption",typeof(RectTransform),typeof(Text));textGo.transform.SetParent(fx.Root,false);
            fx.Caption=textGo.GetComponent<Text>();fx.Caption.font=font;fx.Caption.fontSize=14;fx.Caption.alignment=TextAnchor.MiddleCenter;
            fx.Caption.raycastTarget=false;fx.Caption.rectTransform.sizeDelta=new Vector2(110,26);
            fx.Floor=new GameObject("floor-light").AddComponent<SpriteRenderer>();fx.Floor.transform.SetParent(transform,false);
            fx.Floor.sharedMaterial=glowMaterial;fx.Floor.sortingOrder=21;
            return fx;
        }
        void DestroyEffect(Effect fx){if(fx.Root!=null)Destroy(fx.Root.gameObject);if(fx.Floor!=null)Destroy(fx.Floor.gameObject);}
        static Vector3 PersonalEffectAnchor(BattleUnit actor)
        {
            var view=actor!=null?actor.GetComponent<UnitPresentation>():null;
            return view!=null&&view.TryGetPresentationAnchors(out var anchors)
                ? anchors.FootPivotWorldPosition : actor!=null?actor.transform.position:Vector3.zero;
        }

        Effect Spawn(string kind,BattleUnit actor,Vector3 position,float duration,float size=1,bool persistent=false)
        {
            if(!isActiveAndEnabled||match==null||match.Phase!=MatchPhase.Combat||pool==null)return null;
            EnsureSimulation();
            foreach(var existing in active)
                if(existing.Actor==actor&&actor!=null&&existing.Kind==kind)
                {
                    // Hearts and escalation must finish their visible ascent during rapid grants.
                    bool coalesce=kind=="heal"||kind=="notice:heal"||kind=="shared-maxhp"||kind=="shared-scale"||kind=="shared-triumph"||kind=="notice:spread";
                    if(!coalesce)existing.Age=0;existing.Duration=Mathf.Max(existing.Duration,duration);return existing;
                }
            if(active.Count>=Limit&&!persistent)return null;
            var fx=pool.Get();fx.Contact=null;fx.Kind=kind;fx.Actor=actor;
            fx.GuardDecoration=IsLunarShieldStatus(fx)?CharacterSkinEffects.ReflectionGuard(actor.GetComponent<CharacterSkinBinding>()?.Skin):null;
            fx.Anchor=position;fx.Age=0;fx.Duration=duration;fx.Size=size;fx.Persistent=persistent;
            fx.LastFishPoints=-1;
            fx.LastShield=actor!=null?actor.Shield:0;fx.ShieldHitTime=-10;
            fx.ResetVersion=actor!=null?actor.CombatResetVersion:0;
            fx.AppliedAt=simulation!=null?simulation.PresentationElapsed:0;
            fx.Body=actor!=null?actor.GetComponent<UnitPresentation>()?.Renderer:null;
            if(fx.TotemBurst!=null)fx.TotemBurst.gameObject.SetActive(false);
            if(fx.Guard!=null)fx.Guard.enabled=false;
            fx.Dome.preserveAspect=false;fx.Dome.rectTransform.anchoredPosition=Vector2.zero;
            fx.Dome.rectTransform.localRotation=Quaternion.identity;
            fx.Dome.enabled=kind=="reflect"||kind=="protection"||kind=="pokrak-guard"||kind=="mausoleum-shield";
            fx.Dome.sprite=fx.Dome.enabled?SpriteFor(kind=="mausoleum-shield"?"stone-dome":kind=="pokrak-guard"?"bubble":kind=="reflect"?"sphere":"dome"):null;
            fx.Follow=persistent||kind=="notice:spread"||kind=="heal"||kind=="notice:heal"||kind=="notice:regen"||kind=="notice:antiheal"||kind=="shared-maxhp"||kind=="shared-scale"||kind=="revive"||kind=="totem-arrival";
            if(actor!=null && (fx.Follow || kind=="critical" || kind=="reset"))fx.Anchor=PersonalEffectAnchor(actor);
            fx.Root.name="fx-"+kind;fx.Root.gameObject.SetActive(true);fx.Floor.name="floor-"+kind;fx.Floor.gameObject.SetActive(true);
            fx.Caption.text=kind=="sleep"?"ZZZ":"";
            fx.Floor.sprite=SpriteFor(kind=="heal"||kind=="heal-area"?"glow":"ring");
            foreach(var spark in fx.Sparks){spark.rectTransform.pivot=Vector2.one*.5f;spark.preserveAspect=false;spark.rectTransform.sizeDelta=Vector2.zero;spark.rectTransform.localScale=Vector3.one;spark.rectTransform.localRotation=Quaternion.identity;spark.sprite=SpriteFor(kind=="critical"?"star":kind=="toxic"?"toxic":kind=="slow"?"chevron":"spark");spark.enabled=true;}
            if(kind=="protection")fx.Sparks[0].sprite=SpriteFor("shield");
            active.Add(fx);Draw(fx);
            if(kind=="moonken-flash")match.PresentCombatSound(actor,"moonkenFlash");
            else if(persistent&&actor!=null&&kind!="fire-imbue")
            {
                string status=kind;
                switch(kind)
                {
                    case "toxic":status="slow";break;
                    case "shared-stun":status="stun";break;
                    case "shared-shell":status="shield";break;
                    case "mausoleum-shield":status=CanonicalVisualIsCurrent(actor,"damage-reduction")?"damage-reduction":"shield";break;
                    case "pokrak-guard":case "protection":case "reflect":status="damage-reduction";break;
                    case "outgoing-weakness":status="weakness";break;
                }
                bool canonical=false;
                if(simulation!=null)foreach(var receipt in simulation.CaptureStatusFrame(actor).Statuses)
                    if(receipt.Id==status){canonical=true;break;}
                if(!canonical)match.PresentCombatStatusSound(actor,status);
            }
            else if(!persistent&&kind!="notice:regen"&&kind!="notice:dot")
            {
                string status=kind.StartsWith("notice:",System.StringComparison.Ordinal)?kind.Substring(7):
                    kind=="shared-triumph"?"triumph":kind=="shared-scale"?"escalation":
                    kind=="shared-maxhp"?"maxhp":kind=="shared-execute"?"execute":
                    kind=="teleport-arrival"?"teleport":kind=="totem-arrival"?"totem":
                    kind=="critical"?"critical":kind=="heal"?"heal":null;
                if(status!=null)match.PresentCombatStatusSound(actor,status=="antiheal"?"anti-heal":status);
            }
            return fx;
        }
        void Healed(BattleUnit actor,int amount){if(actor!=null&&amount>0&&!(match.Simulation?.HasSettledHealingVisual(actor)??false))Spawn(match.Simulation?.CurrentHealingIsRegeneration==true?"notice:regen":"heal",actor,actor.transform.position,match.Simulation?.CurrentHealingIsRegeneration==true?.42f:.80f,1.25f);}
        void Critical(BattleUnit source,BattleUnit target){if(target!=null)Spawn("critical",target,target.transform.position,.32f);}
        void ResetAttack(BattleUnit actor){if(actor!=null&&actor.IsAlive)Spawn("reset",actor,actor.transform.position,.35f);}
        void HealArea(BoardCell cell){if(cell!=null)Spawn("heal-area",null,match.Mapper.GetWorldPosition(cell),1.2f,3);}
        void Reviving(BattleUnit actor,float duration){if(actor!=null)Spawn("revive",actor,actor.transform.position,duration,1.2f);}
        bool HasStatus(BattleUnit actor,string kind)
        {
            if(actor==null||!actor.IsAlive||actor.IsReviving)return false;
            switch(kind)
            {
                case "haste":case "move-haste":return HasSharedState(actor,kind);
                case "disarm":case "attack-up":case "invulnerable":case "weakness":return HasSharedState(actor,kind)||CanonicalVisualIsCurrent(actor,kind);
                case "damage-reduction":return CanonicalVisualIsCurrent(actor,kind)&&!HasSpecificGuardVisual(actor);
                case "toxic":return actor.IsSlowed&&actor.SlowEffectId=="jazar-radiation";
                case "slow":return actor.IsSlowed&&actor.SlowEffectId!="jazar-radiation";
                case "root":return actor.IsRooted&&!HasAuthoredRootOwner(actor,actor.CombatResetVersion);
                case "sleep":return actor.IsSleeping;
                case "shield":return actor.Shield>0&&!CanonicalVisualIsCurrent(actor,"shield");
                case "mausoleum-shield":
                    if(!canonicalVisualFrames.TryGetValue(actor,out var frame))return false;
                    foreach(var status in frame.Statuses)
                        if((status.Id=="shield"||status.Id=="damage-reduction")&&status.EffectId=="protectora-del-mausoleo-sello-ancestral")return true;
                    return false;
                case "pokrak-guard":return simulation!=null&&simulation.PokrakBubbleReduction(actor)>0;
                case "stealth":return actor.IsInvisible;
                case "reflect":return actor.IsReflecting;
                // Bugaloo's protection shares the lunar shield trio with reflection.
                case "protection":return actor.IsProtected&&!CanonicalVisualIsCurrent(actor,"damage-reduction")&&!(actor.BaseStats.DefinitionId=="bugaloo"&&actor.IsReflecting);
                default:return HasSharedState(actor,kind)||(IsCanonicalVisual(kind)&&CanonicalVisualIsCurrent(actor,kind));
            }
        }
        void EnsureStatus(BattleUnit actor,string kind)
        {
            if(kind==null||!HasStatus(actor,kind))return;
            foreach(var fx in active)if(fx.Persistent&&fx.Actor==actor&&fx.Kind==kind)return;
            Spawn(kind,actor,actor.transform.position,1,1,true);
        }
        void EnsureSimulation(){if(simulation==match.Simulation)return;if(simulation!=null)simulation.VisualEffectResolved-=SharedNotification;Clear();simulation=match.Simulation;if(simulation!=null)simulation.VisualEffectResolved+=SharedNotification;}
        void LateUpdate()
        {
            if(match==null||pool==null)return;EnsureSimulation();
            if(match.Phase!=MatchPhase.Combat){Clear();return;}
            ReconcileAuthoredRootOwners();
            ReconcileRootVines();
            ReconcileCanonicalVisuals();
            ReconcileSupportAreas();
            UpdateMoonkenFlashes();
            RetireInvalidPropagationHands();
            RetireInvalidTotemArrivals();
            if(match.Paused)return;
            UpdateContactFlights();
            for(int i=active.Count-1;i>=0;i--)
            {
                var fx=active[i];
                if(fx.Actor!=null&&(fx.Actor.CombatResetVersion!=fx.ResetVersion||fx.Follow&&!fx.Actor.IsAlive)){Release(i);continue;}
                if(fx.Persistent)continue; // Reconciled and drawn from the core clock above, even during pause.
                fx.Age+=Time.deltaTime;
                if(fx.Age>=fx.Duration){Release(i);continue;}
                if(fx.Follow&&fx.Actor!=null)fx.Anchor=PersonalEffectAnchor(fx.Actor);
                Draw(fx);
            }
        }
        void Draw(Effect fx)
        {
            bool show=fx.Actor==null || !fx.Actor.IsUnderground;
            if(fx.Root.gameObject.activeSelf!=show)fx.Root.gameObject.SetActive(show);
            if(fx.Floor.gameObject.activeSelf!=show)fx.Floor.gameObject.SetActive(show);
            if(!show){HideWorldStatus(fx);return;}
            if(fx.Contact!=null){DrawContact(fx);return;}
            if(fx.Persistent && DrawPersonalGuard(fx))return;
            if(DrawSharedSequence(fx))return;
            if(IsLunarShieldStatus(fx)){DrawLunarShields(fx);return;}
            if(fx.Persistent&&!fx.Dome.enabled){DrawBodyStatus(fx);return;}
            float t=fx.Persistent?Mathf.Repeat(fx.Age,1.2f)/1.2f:Mathf.Clamp01(fx.Age/Mathf.Max(.01f,fx.Duration));
            bool heal=fx.Kind=="heal"||fx.Kind=="heal-area",critical=fx.Kind=="critical",reset=fx.Kind=="reset";
            Color color=heal?new Color(.22f,1,.3f):critical?new Color(1,.75f,.12f):
                fx.Kind=="pokrak-guard"?new Color(.81f,.73f,.57f):fx.Kind=="mausoleum-shield"?new Color(.62f,.53f,.42f):fx.Kind=="reflect"?new Color(1,.16f,.48f):fx.Kind=="protection"?new Color(.2f,.94f,1):
                fx.Kind=="root"?new Color(1,.36f,.74f):fx.Kind=="stealth"||fx.Kind=="revive"?new Color(.75f,.38f,1):new Color(.3f,.82f,1);
            float fade=fx.Persistent?.85f:Mathf.Min(1,(1-t)*3),pulse=.85f+.15f*Mathf.Sin(fx.Age*8);
            fx.Floor.enabled=!fx.Persistent&&!critical&&!reset;
            fx.Floor.color=new Color(color.r,color.g,color.b,fade*(heal?.52f:.22f)*pulse);
            fx.Floor.transform.position=fx.Anchor;
            fx.Floor.transform.localScale=new Vector3(Mathf.Abs(match.Mapper.CellSize.x)*fx.Size*(.85f+t*.15f),Mathf.Abs(match.Mapper.CellSize.y)*fx.Size*.78f,1);
            if(fx.Dome.enabled){DrawDome(fx,color,pulse);return;}
            Vector3 position=fx.Anchor+(heal?Vector3.zero:Vector3.up);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer,cameraView.WorldToScreenPoint(position),null,out var point);
            fx.Root.anchoredPosition=new Vector2(Mathf.Round(point.x),Mathf.Round(point.y));
            for(int i=0;i<fx.Sparks.Length;i++)
            {
                var image=fx.Sparks[i];float angle=i*Mathf.PI/3+fx.Age;
                Vector2 p;
                if(heal)p=new Vector2((i-2.5f)*8,Mathf.Repeat(t*42+i*9,48));
                else if(fx.Kind=="slow")p=new Vector2((i%3-1)*15,12-Mathf.Repeat(fx.Age*18+(i/3)*14,28));
                else p=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle)*(fx.Persistent?.4f:1))*(fx.Persistent?22:8+t*(critical?35:22));
                image.rectTransform.anchoredPosition=new Vector2(Mathf.Round(p.x),Mathf.Round(p.y));
                float size=heal?4:critical?10*(1-t)+3:reset?5:8;
                image.rectTransform.sizeDelta=Vector2.one*Mathf.Round(size);image.color=new Color(color.r,color.g,color.b,fade);
                image.rectTransform.localRotation=Quaternion.Euler(0,0,critical?i*60+t*90:reset?45:0);
            }
            fx.Caption.color=new Color(color.r,color.g,color.b,fade);fx.Caption.rectTransform.anchoredPosition=new Vector2(0,30+t*15);
            fx.Caption.transform.localScale=Vector3.one*(critical?1+.15f*Mathf.Sin(t*Mathf.PI):1);
        }
        void DrawDome(Effect fx,Color color,float pulse)
        {
            // Project an enclosing sphere around the body, including the upper arc.
            // This canvas layer stays visible over the torso, unlike a floor-only ring.
            Bounds bounds=fx.Body!=null?fx.Body.bounds:new Bounds(fx.Anchor+Vector3.up*.65f,new Vector3(1.1f,1.3f,.1f));
            if(fx.Kind=="pokrak-guard"&&fx.Body!=null)bounds=BubbleBodyBounds(fx.Body);
            float outer=fx.Kind=="protection"?1.24f:1.08f;
            float width=Mathf.Max(.9f,bounds.size.x)*outer;
            float height=Mathf.Max(1.1f,bounds.size.y)*outer;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer,cameraView.WorldToScreenPoint(bounds.center),null,out var center);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer,cameraView.WorldToScreenPoint(bounds.center+new Vector3(width*.5f,height*.5f,0)),null,out var corner);
            Vector2 size=new Vector2(Mathf.Max(36,Mathf.Abs(corner.x-center.x)*2),Mathf.Max(44,Mathf.Abs(corner.y-center.y)*2));
            bool bubble=fx.Kind=="pokrak-guard";
            if(bubble)size=Vector2.one*Mathf.Ceil(Mathf.Max(size.x,size.y)/2)*2;
            fx.Root.anchoredPosition=new Vector2(Mathf.Round(center.x),Mathf.Round(center.y));
            fx.Dome.rectTransform.sizeDelta=size;
            if(fx.Kind=="mausoleum-shield"&&fx.Actor!=null)
            {
                if(fx.Actor.Shield<fx.LastShield)fx.ShieldHitTime=fx.Age;
                fx.LastShield=fx.Actor.Shield;
                float impact=1-Mathf.Clamp01((fx.Age-fx.ShieldHitTime)/.2f);
                color=Color.Lerp(color,new Color(.95f,.82f,.61f),impact);
            }
            fx.Dome.color=new Color(color.r,color.g,color.b,fx.Kind=="mausoleum-shield"?.35f:bubble?.64f+.08f*pulse:.7f+.18f*pulse);
            for(int i=0;i<fx.Sparks.Length;i++)
            {
                bool emblem=fx.Kind=="protection"&&i==0;
                float angle=i*Mathf.PI/3+fx.Age*(fx.Kind=="reflect"?1.1f:-.5f);
                var spark=fx.Sparks[i];
                spark.enabled=!bubble||i<2;
                spark.rectTransform.anchoredPosition=emblem?new Vector2(size.x*.34f,-size.y*.24f):new Vector2(Mathf.Cos(angle)*size.x*.46f,Mathf.Sin(angle)*size.y*.46f);
                spark.rectTransform.sizeDelta=Vector2.one*(emblem?19:4);
                spark.rectTransform.localRotation=Quaternion.identity;
                spark.color=new Color(color.r,color.g,color.b,emblem?1:.55f+.35f*pulse);
            }
        }
        Sprite SpriteFor(string kind)
        {
            if(sprites.TryGetValue(kind,out var sprite))return sprite;
            int size=kind=="sphere"||kind=="dome"||kind=="stone-dome"?64:32;var data=new Color32[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                float half=(size-1)*.5f,dx=(x-half)/half,dy=(y-half)/half,r=Mathf.Sqrt(dx*dx+dy*dy);float alpha=0;
                if(kind=="stone-dome")
                {
                    float angle=Mathf.Atan2(dy,dx);
                    float edge=.91f+.035f*Mathf.Sin(angle*7)+.025f*Mathf.Sin(angle*13);
                    bool rim=r>.70f&&r<edge&&dy>-.78f;
                    bool crack=((x/3+y/5)%11==0||(x/7-y/4+32)%13==0)&&r>.74f;
                    byte shade=(byte)(crack?125:(x/6+y/7)%3==0?185:225);
                    data[y*size+x]=rim?new Color32(shade,shade,shade,220):new Color32(0,0,0,0);
                    continue;
                }
                if(kind=="glow")alpha=r<1?Mathf.Ceil((1-r)*5)/5:0;
                else if(kind=="ring")alpha=r>.72f&&r<.94f?1:0;
                else if(kind=="star")alpha=Mathf.Abs(dx)*Mathf.Abs(dy)<.1f&&Mathf.Abs(dx)+Mathf.Abs(dy)<1?1:0;
                else if(kind=="chevron")alpha=Mathf.Abs(dy-(Mathf.Abs(dx)-.4f))<.17f&&Mathf.Abs(dx)<.85f?1:0;
                else if(kind=="toxic"||kind=="radiation-bubble"||kind=="radiation-pop")
                {
                    float angle=Mathf.Atan2(dy,dx);
                    if(kind=="radiation-pop")
                    {
                        bool ray=r>.56f&&r<.92f&&Mathf.Abs(Mathf.Sin(angle*5))<.18f;
                        data[y*size+x]=new Color(.32f,1,.13f,ray?.86f:0);
                    }
                    else
                    {
                        bool rim=r>.79f&&r<.94f;
                        bool glint=dx<-.13f&&dy>.25f&&r>.58f&&r<.74f;
                        bool dot=dx>.38f&&dy<-.24f&&r>.65f&&r<.77f;
                        float sector=Mathf.Repeat(angle+Mathf.PI*.5f,Mathf.PI*2/3);
                        bool symbol=r<.09f||(r>.18f&&r<.36f&&sector<Mathf.PI/3);
                        Color tint=glint||dot?Color.white:new Color(.20f,1,.075f);
                        tint.a=r>=.94f?0:glint?.96f:dot?.58f:rim?.84f:symbol?.38f:.085f;
                        data[y*size+x]=tint;
                    }
                    continue;
                }
                else if(kind=="plus")alpha=(Mathf.Abs(dx)<.16f&&Mathf.Abs(dy)<.78f)||(Mathf.Abs(dy)<.16f&&Mathf.Abs(dx)<.78f)?1:0;
                else if(kind=="drop")
                {
                    float width=dy>0?.48f*(1-dy):.48f*Mathf.Sqrt(Mathf.Max(0,1-dy*dy*1.4f));
                    alpha=dy>-.82f&&dy<.92f&&Mathf.Abs(dx)<width?1:0;
                }
                else if(kind=="flame"||kind=="wisp")
                {
                    float width=(1-dy)*.38f;
                    float spine=.14f*Mathf.Sin(dy*4);
                    alpha=dy>-.82f&&dy<.96f&&Mathf.Abs(dx-spine)<width?Mathf.Clamp01((1-r)*2):0;
                }
                else if(kind=="lightning")
                {
                    float spine=dy>0?dy*.38f-.13f:dy*.38f+.13f;
                    alpha=Mathf.Abs(dx-spine)<.16f&&Mathf.Abs(dy)<.9f?1:0;
                }
                else if(kind=="anger")
                {
                    float ax=Mathf.Abs(dx),ay=Mathf.Abs(dy);
                    alpha=(ax>.12f&&ax<.32f&&ay>.12f&&ay<.8f || ay>.12f&&ay<.32f&&ax>.12f&&ax<.8f)?1:0;
                }
                else if(kind=="bubble")
                {
                    // A quiet, stepped pixel circle with a transparent interior and two glints.
                    if(r<.95f)
                    {
                        alpha=r>.84f?.86f:.025f;
                        if(dx<-.15f&&dy>.3f&&r>.68f&&r<.80f)alpha=.7f;
                        if(dx>.35f&&dy<-.3f&&r>.72f&&r<.81f)alpha=.3f;
                    }
                }
                else if(kind=="sphere"||kind=="dome")
                {
                    if(r<.95f)
                    {
                        alpha=kind=="sphere"?.065f:.025f;
                        if(r>.88f)alpha=1;
                        float equator=Mathf.Sqrt(dx*dx+dy*dy*12);
                        if(kind=="sphere"&&equator>.88f&&equator<.95f)alpha=Mathf.Max(alpha,.38f);
                        // A bright inner highlight makes the upper hemisphere readable.
                        if(dy>.28f&&r>.78f&&r<.81f)alpha=.65f;
                    }
                }
                else if(kind=="shield")
                {
                    float edge=dy>0?.72f:.72f*(1+dy);
                    if(dy<.7f&&dy>-.95f&&Mathf.Abs(dx)<edge)
                        alpha=Mathf.Abs(dx)>edge-.13f||dy>.53f||Mathf.Abs(dx)<.11f||Mathf.Abs(dy)<.1f?1:.16f;
                }
                else alpha=Mathf.Abs(dx)<.6f&&Mathf.Abs(dy)<.6f?1:0;
                data[y*size+x]=new Color(1,1,1,alpha);
            }
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,false){name="status-"+kind,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            texture.SetPixels32(data);texture.Apply(false,true);
            sprite=Sprite.Create(texture,new Rect(0,0,size,size),Vector2.one*.5f,size);sprite.name="status-"+kind;sprites.Add(kind,sprite);return sprite;
        }
        void Release(int index)
        {
            var fx=active[index];active.RemoveAt(index);
            fx.Root.gameObject.SetActive(false);fx.Floor.gameObject.SetActive(false);
            ParkWorldSprite(fx.WorldBack,fx.Floor.transform);ParkWorldSprite(fx.WorldFront,fx.Floor.transform);
            if(fx.Actor!=null)
            {
                var view=fx.Actor.GetComponent<UnitPresentation>();
                if(fx.Kind=="enrage"||fx.Kind=="move-haste")view?.SetSharedEnrage(false);
                if(fx.Kind=="immovable")view?.SetSharedImmovable(false);
                if(fx.Kind=="mirror")view?.SetSharedMirror(false);
                if(fx.Kind=="shared-scale")view?.SetSharedEscalation(0);
            }
            fx.Actor=null;fx.Body=null;foreach(var spark in fx.Sparks)spark.sprite=null;fx.Dome.sprite=null;pool.Release(fx);
        }
        void Clear(){ClearSupportAreas();sharedObservations.Clear();moonkenFlashes.Clear();sharedStates.Clear();ClearContactFlights();ClearCanonicalVisuals();ClearRootVines();ClearAuthoredRootClaims();for(int i=active.Count-1;i>=0;i--)Release(i);SharedCombatSequence.ReleaseCache();}
        void Unsubscribe()
        {
            if(simulation!=null)simulation.VisualEffectResolved-=SharedNotification;
            if(match==null)return;match.Healed-=Healed;match.CriticalImpacted-=Critical;match.AttackReset-=ResetAttack;match.HealingArea-=HealArea;match.Reviving-=Reviving;match.LethalImpacted-=SharedLethal;match.AbilityUsed-=SharedAbilityUsed;match.Revived-=SharedRevived;match.Teleported-=SharedTeleported;
        }
        void OnDisable(){Clear();}
        void OnDestroy()
        {
            Unsubscribe();Clear();if(rootWorldLayer!=null)Destroy(rootWorldLayer.gameObject);pool?.Dispose();if(layer!=null)Destroy(layer.gameObject);if(glowMaterial!=null)Destroy(glowMaterial);
            foreach(var sprite in sprites.Values){Destroy(sprite.texture);Destroy(sprite);}
        }
    }
}
