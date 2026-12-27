using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Frozen presentation of real equipped Tricks at lock-in. Never owns combat time or purchases.
    public sealed class RoundUpgradeReveal : MonoBehaviour
    {
        public const float IconSize=36,FrameSize=46,IconGap=4,HeadGap=40;
        public const float EnterSeconds=.12f,HoldSeconds=1.32f,ExitSeconds=.35f,UnitStagger=.4f,MaximumTeamStagger=.45f;
        sealed class Row { public BattleUnit Actor;public RectTransform Root;public CanvasGroup Group;public float Delay;public int Count; }
        sealed class IconReceipt { public int Index;public Sprite Sprite; }
        sealed class UnitReceipt { public string UnitId;public BoardSide Side;public readonly List<IconReceipt> Icons=new List<IconReceipt>(); }
        sealed class RevealReceipt
        {
            public readonly List<UnitReceipt> Units=new List<UnitReceipt>();
            public RoundUpgradeReveal Presenter;public float Age;public bool Finished,Started;
        }
        sealed class MatchReceipts
        {
            public string Session;public readonly Dictionary<int,RevealReceipt> Rounds=new Dictionary<int,RevealReceipt>();
            public PouchState UnidentifiedPlayer;
        }
        readonly List<Row> rows=new List<Row>();
        readonly HashSet<OwnedUnit> roster=new HashSet<OwnedUnit>();
        // A repaint, new canvas or reconnect may replace the view/pouch, but does not
        // create a new purchase. Keep the receipt with the live match, not the view.
        // Weak keys release this history when its match controller is collected.
        static readonly ConditionalWeakTable<MatchController,MatchReceipts> shownRounds=new ConditionalWeakTable<MatchController,MatchReceipts>();
        RevealReceipt receipt;
        MatchController match;RectTransform layer;Func<BattleUnit,Vector2> headPoint;
        Func<bool> arrivalsInProgress;
        string capturedSession;PouchState unidentifiedPlayer;int capturedRound=-1;float age;
        public int VisibleUnitCount=>rows.Count;
        public float PresentationAge=>age;
        public int CapturedRound=>capturedRound;

        public void Configure(LocalGameUI ui)=>Configure(ui.Match,ui.CanvasRoot,actor=>
        {
            var figure=actor.GetComponent<MonsterPouch.Gameplay.Presentation.UnitPresentation>();
            return ui.ToCanvas(ui.GameCamera.WorldToScreenPoint(figure!=null?figure.VitalsHeadWorldPosition:actor.transform.position));
        },()=>{ui.EnsureRoundArrivalsScheduled();return ui.AreRoundArrivalsInProgress;});
        public void Configure(MatchController owner,RectTransform canvas,Func<BattleUnit,Vector2> projectHead,Func<bool> waitForArrivals=null)
        {
            arrivalsInProgress=waitForArrivals;
            if(match==owner&&layer!=null)
            {
                headPoint=projectHead;layer.SetParent(canvas,false);return;
            }
            if(match!=null)match.Changed-=ObserveRound;
            Clear();if(layer!=null)Destroy(layer.gameObject);
            match=owner;headPoint=projectHead;capturedRound=-1;capturedSession=null;unidentifiedPlayer=null;
            layer=new GameObject("Round upgrade reveals",typeof(RectTransform),typeof(CanvasGroup)).GetComponent<RectTransform>();
            layer.SetParent(canvas,false);LocalGameUI.SetRect(layer,new Rect(0,0,540,960));
            var group=layer.GetComponent<CanvasGroup>();group.blocksRaycasts=false;group.interactable=false;
            if(match!=null)match.Changed+=ObserveRound;ObserveRound();
        }
        void ObserveRound()
        {
            if(match==null||layer==null||!isActiveAndEnabled)return;
            if(match.Phase!=MatchPhase.Combat){Clear();return;}
            if(capturedRound==match.Round&&capturedSession==match.SessionId&&
                (capturedSession!=null||ReferenceEquals(unidentifiedPlayer,match.Player)))return;
            capturedRound=match.Round;capturedSession=match.SessionId;unidentifiedPlayer=capturedSession==null?match.Player:null;Clear();age=0;
            // Both rosters are now locked and combat actors exist. Claim even an
            // empty round so a late refresh cannot invent a new lock-in reveal.
            var history=shownRounds.GetValue(match,_=>new MatchReceipts());
            // Training has no session id; retain its existing new-pouch boundary.
            if(history.Session!=capturedSession||!ReferenceEquals(history.UnidentifiedPlayer,unidentifiedPlayer))
            {history.Session=capturedSession;history.UnidentifiedPlayer=unidentifiedPlayer;history.Rounds.Clear();}
            if(history.Rounds.TryGetValue(capturedRound,out receipt))
            {
                if(receipt.Finished)return;
                // Transfer an unfinished animation, including one never painted,
                // to a replacement canvas without restarting or duplicating it.
                if(receipt.Presenter!=null&&receipt.Presenter!=this)receipt.Presenter.Clear();
                receipt.Presenter=this;age=receipt.Age;BuildRows();return;
            }
            receipt=new RevealReceipt{Presenter=this};history.Rounds.Add(capturedRound,receipt);
            if(match.Player!=null)foreach(var own in match.Player.Owned.Values)roster.Add(own);
            if(match.Bot!=null)foreach(var own in match.Bot.Owned.Values)roster.Add(own);
            foreach(var pair in match.Actors.OrderBy(p=>p.Value!=null?(int)p.Value.RoundSide:0)
                .ThenBy(p=>p.Value?.CurrentCell?.Y??0).ThenBy(p=>p.Value?.CurrentCell?.X??0))
            {
                var own=pair.Key;var actor=pair.Value;
                // Decoys/summons can inherit loadout bits without owning any purchases.
                if(own?.Definition==null||!roster.Contains(own)||own.Location!=UnitLocation.Field||actor==null||actor.RoundSide!=match.RivalSide||
                    actor.IsCombatSummon||actor.CurrentCell==null||!actor.IsAlive)continue;
                UnitReceipt unit=null;
                foreach(int index in own.Definition.TrickDisplayOrder())
                {
                    if(index<0||index>=own.Tricks.Length||!own.Tricks[index]||own.TrickPurchasedRound(index)!=match.Round)continue;
                    var trick=own.Definition.Tricks[index];
                    if(trick==null||AbilityBalance.IsRetiredArmorEffect(trick.EffectId??trick.Id))continue;
                    var sprite=AbilityArtwork.Get(trick.EffectId??trick.Id);if(sprite==null)continue;
                    if(unit==null){unit=new UnitReceipt{UnitId=actor.UnitId,Side=actor.RoundSide};receipt.Units.Add(unit);}
                    unit.Icons.Add(new IconReceipt{Index=index,Sprite=sprite});
                }
            }
            if(receipt.Units.Count==0)receipt.Finished=true;
            BuildRows();
        }
        void BuildRows()
        {
            foreach(var unit in receipt.Units)
            {
                var actor=match.Actors.Values.FirstOrDefault(a=>a!=null&&!a.IsCombatSummon&&a.UnitId==unit.UnitId&&a.RoundSide==unit.Side);
                if(actor==null)continue;
                var go=new GameObject("Round upgrades "+actor.GetInstanceID(),typeof(RectTransform),typeof(CanvasGroup));
                var row=new Row{Actor=actor,Root=go.GetComponent<RectTransform>(),Group=go.GetComponent<CanvasGroup>()};
                row.Root.SetParent(layer,false);row.Group.blocksRaycasts=false;row.Group.interactable=false;row.Group.alpha=0;rows.Add(row);
                foreach(var obtained in unit.Icons)
                {
                    // Reuse the skill-description frame; the original artwork keeps
                    // its aspect ratio and a uniform five-point inset on every side.
                    float left=row.Count*(FrameSize+IconGap),inset=(FrameSize-IconSize)*.5f;
                    var frame=new GameObject("Obtained trick frame "+obtained.Index,typeof(RectTransform),typeof(CanvasRenderer));
                    var frameRect=frame.GetComponent<RectTransform>();frameRect.SetParent(row.Root,false);
                    LocalGameUI.SetRect(frameRect,new Rect(left,0,FrameSize,FrameSize));
                    var plate=frame.AddComponent<LobbyCharacterSkillGraphic>();plate.raycastTarget=false;
                    var icon=new GameObject("Obtained trick "+obtained.Index,typeof(RectTransform),typeof(Image));
                    var rect=icon.GetComponent<RectTransform>();rect.SetParent(row.Root,false);
                    LocalGameUI.SetRect(rect,new Rect(left+inset,inset,IconSize,IconSize));
                    var image=icon.GetComponent<Image>();image.sprite=obtained.Sprite;image.color=Color.white;image.preserveAspect=true;image.raycastTarget=false;
                    var shadow=icon.AddComponent<Shadow>();shadow.effectColor=new Color(0,0,0,.20f);shadow.effectDistance=new Vector2(0,-.5f);
                    var outline=icon.AddComponent<Outline>();outline.effectColor=new Color(.025f,.035f,.05f,.20f);outline.effectDistance=Vector2.one*.4f;
                    row.Count++;
                }
            }
            foreach(var side in rows.GroupBy(r=>r.Actor.RoundSide))
            {
                int count=side.Count(),index=0;float span=Mathf.Min(MaximumTeamStagger,Mathf.Max(0,count-1)*UnitStagger);
                foreach(var row in side)row.Delay=count<=1?0:span*index++/(count-1);
            }
        }
        void LateUpdate()=>Refresh(Time.deltaTime);
        public void Refresh(float deltaTime)
        {
            ObserveRound();if(match==null||match.Phase!=MatchPhase.Combat||rows.Count==0)return;
            if(receipt==null||receipt.Presenter!=this)return;
            if(!receipt.Started)
            {
                if(arrivalsInProgress?.Invoke()==true)
                {foreach(var row in rows)row.Group.alpha=0;return;}
                receipt.Started=true;
            }
            if(!match.Paused)age+=Mathf.Max(0,deltaTime);
            receipt.Age=age;
            if(age>=MaximumTeamStagger+HoldSeconds+ExitSeconds){receipt.Finished=true;Clear();return;}
            foreach(var row in rows)
            {
                var actor=row.Actor;float localAge=age-row.Delay;
                bool visible=localAge>=0&&actor!=null&&actor.IsAlive&&!actor.IsUnderground&&!actor.IsReviving&&
                    (!actor.IsInvisible||actor.Side==match.LocalSide);
                row.Root.gameObject.SetActive(visible);if(!visible)continue;
                float enter=Mathf.SmoothStep(0,1,Mathf.Clamp01(localAge/EnterSeconds));
                float exit=1-Mathf.SmoothStep(0,1,Mathf.Clamp01((localAge-HoldSeconds)/ExitSeconds));
                var point=headPoint(actor);float width=row.Count*FrameSize+(row.Count-1)*IconGap;
                LocalGameUI.SetRect(row.Root,new Rect(point.x-width*.5f,point.y-HeadGap-FrameSize-6*(1-exit)+4*(1-enter),width,FrameSize));
                row.Root.pivot=new Vector2(.5f,.5f);row.Root.anchoredPosition+=new Vector2(width*.5f,-FrameSize*.5f);
                row.Root.localScale=Vector3.one*Mathf.Lerp(.92f,1,enter);
                row.Group.alpha=match.Paused?0:enter*exit;
            }
        }
        void Clear(){foreach(var row in rows)if(row.Root!=null){row.Root.gameObject.SetActive(false);Destroy(row.Root.gameObject);}rows.Clear();roster.Clear();}
        void OnDisable()=>Clear(); // Enabling again does not rearm the captured round.
        void OnDestroy(){if(match!=null)match.Changed-=ObserveRound;Clear();if(layer!=null)Destroy(layer.gameObject);}
    }
}
