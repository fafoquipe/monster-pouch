#if UNITY_INCLUDE_TESTS && !ERONYA_BOT_BETA
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed class MikoNativePlayTests
{
    GameObject root;
    BoardManager board;
    BoardWorldMapper mapper;
    CombatSimulation sim;
    MatchConfig config;
    UnitPresentation view;
    BattleUnit monkey, first, second;
    readonly Dictionary<BattleUnit,OwnedUnit> teams=new Dictionary<BattleUnit,OwnedUnit>();
    readonly List<string> cues=new List<string>();
    static readonly MethodInfo advance=typeof(UnitPresentation).GetMethod("AdvancePresentation",BindingFlags.Instance|BindingFlags.NonPublic);
    [SetUp] public void Setup()
    {
        root=new GameObject("Miko real assets probe");
        board=root.AddComponent<BoardManager>();board.BuildBoard();
        mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);
        config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        teams.Clear();cues.Clear();
    }
    [TearDown] public void TearDown()
    {
        sim?.Stop();Object.DestroyImmediate(root);Object.DestroyImmediate(config);
    }
    BattleUnit Spawn(string key,int x,int y,bool ally,int hp,int stars)
    {
        var def=ally?config.Get("miko"):new UnitDefinition{Id=key,MaxHealth=hp,Damage=1,AttackInterval=1,AttackWindup=.2f,MoveInterval=.65f,AttackRange=1,UsesDocumentedRules=true};
        var own=new OwnedUnit(def);
        for(int i=0;i<3;i++)own.Tricks[i]=(stars&(1<<i))!=0;
        var go=new GameObject(key);go.transform.SetParent(root.transform,false);
        var actor=go.AddComponent<WhelpUnit>();
        actor.Initialize(key,ally?BoardSide.Blue:BoardSide.Red,UnitStats.FromDefinition(def,own));
        typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor,!ally);
        Assert.True(board.TryOccupyCell(actor,x,y));teams.Add(actor,own);
        Assert.True(mapper.TryGetWorldPosition(actor.CurrentCell,out var pos));
        actor.transform.position=pos;
        return actor;
    }
    [TestCase(0,false)] [TestCase(0,true)] [TestCase(2,false)]
    [TestCase(3,true)] [TestCase(5,false)] [TestCase(5,true)]
    public void OccupiedBoardKeepsTheLargerBodyAndHud(int x,bool flip)
    {
        var tile=new Vector2(UnitPresentation.ReferenceTileWidth,-1.1745076f);
        mapper.Configure(board,root.transform,tile,Vector2.zero);mapper.Flipped=flip;
        monkey=Spawn("miko",x,5,true,30,0);
        var pos=monkey.transform.position;
        var art=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/miko/Character");
        view=monkey.gameObject.AddComponent<UnitPresentation>();
        view.Configure(monkey,mapper,art.Visuals,art.Animations);view.SnapToCell();
        for(int i=0;i<16;i++)
        {
            if(i==14)view.SetFrozen(true);
            if(i==15)view.SetFrozen(false);
            advance.Invoke(view,new object[]{.07f});
            Assert.True(view.TryVisibleWorldBounds(out var bounds));
            Assert.That(bounds.size.y/-tile.y,Is.InRange(1.32f,1.44f),"Occupied board height");
            Assert.That(monkey.transform.position,Is.EqualTo(pos),"Occupancy must not move");
            Assert.Greater(view.VitalsHeadWorldPosition.y,pos.y+tile.x*.90f);
            if(x==0||x==5)
            {
                if((x==0)!=flip)Assert.GreaterOrEqual(bounds.min.x,pos.x-.501f*tile.x);
                else Assert.LessOrEqual(bounds.max.x,pos.x+.501f*tile.x);
            }
        }
    }
    [TestCase(false)] [TestCase(true)]
    public void MikoChoosesLowerActualHpOnTheGroundAndDuringRelays(bool reverse)
    {
        monkey=Spawn("miko",2,5,true,30,0);
        BattleUnit tank=null,fragile=null,previous=null,closer=null;
        for(int n=0;n<2;n++)
        {
            if((n==0)==reverse)
            {
                tank=Spawn("tank",2,4,false,100,0);
                closer=Spawn("closer",3,3,false,200,0);
            }
            else
            {
                previous=Spawn("start",3,4,false,10,0);
                fragile=Spawn("fragile",4,3,false,12,0);
            }
        }
        var outOfRange=Spawn("distant",5,1,false,1,0);
        StartActors();
        tank.ApplyDamage(80);closer.ApplyDamage(185);
        // 10/10 diagonal wins over 20/100 directly in front. The 1 HP
        // enemy is beyond reach, and neither percentages nor order win.
        Step(25);
        Assert.AreSame(previous,monkey.MikoHost);
        Assert.AreEqual(7,previous.CurrentHealth);
        // 12/12 diagonal beats the closer 15/200 and the 20/100.
        Step(25);
        Assert.AreSame(fragile,monkey.MikoHost);
        Assert.AreEqual(9,fragile.CurrentHealth);
        // Even the previous host is preferred if it has fewer HP.
        Step(25);
        Assert.AreSame(previous,monkey.MikoHost);
        Assert.AreEqual(4,previous.CurrentHealth);
        Assert.AreEqual(1,outOfRange.CurrentHealth);
        Assert.AreEqual(15,closer.CurrentHealth);
        Assert.AreEqual(20,tank.CurrentHealth);
    }
    void StartDuel(int gap,int stars,int health=100,bool lateral=false)
    {
        monkey=Spawn("miko",2,5,true,30,stars);
        first=Spawn("first",2,4,false,health,0);
        second=gap>0?Spawn("second",lateral?2+gap:2,lateral?4:4-gap,false,100,0):null;
        StartActors();
    }
    void StartActors()
    {
        var art=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/miko/Character");
        view=monkey.gameObject.AddComponent<UnitPresentation>();
        view.Configure(monkey,mapper,art.Visuals,art.Animations);view.SnapToCell();
        sim=new CombatSimulation(board,17);
        sim.CombatSound+=(a,b)=>{if(a==monkey)cues.Add(b);};
        sim.ConfigureRuleEffects(config);
        sim.Begin(teams.Keys.ToArray(),teams);
    }
    readonly HashSet<Sprite> drawings=new HashSet<Sprite>();
    void Step(int ticks)
    {
        for(int i=0;i<ticks;i++)
        {
            sim.Step(.02f);
            advance.Invoke(view,new object[]{.02f});
            Assert.True(view.Renderer.enabled);
            Assert.NotNull(view.Renderer.sprite);
            drawings.Add(view.Renderer.sprite);
            Assert.Greater(view.VisualRoot.localScale.sqrMagnitude,.001f,"Mounted body collapsed");
            if(monkey.MikoHost!=null)
            {
                Assert.AreSame(monkey.CurrentCell,monkey.MikoHost.CurrentCell);
                Assert.AreSame(monkey.MikoHost,monkey.CurrentCell.OccupiedBy);
                Assert.False(monkey.IsProtectedDuringJump);
            }
        }
    }
    [TestCase(0,0,2)] [TestCase(1,0,4)] [TestCase(2,0,2)] [TestCase(2,1,4)]
    public void RealSpriteStaysVisibleAndHitsOnlyOncePerLanding(int gap,int stars,int hits)
    {
        drawings.Clear();StartDuel(gap,stars);Step(25);
        Assert.AreSame(first,monkey.MikoHost);Assert.AreEqual(97,first.CurrentHealth);
        var p=monkey.transform.position-first.transform.position;
        Assert.That(p.x,Is.EqualTo(0).Within(.001f),"Never sit to one side");Assert.That(p.y,Is.InRange(.1f,.9f));
        Step(80); // 2.10s. Launch and impact are distinct cues of the same strike.
        Assert.AreEqual(94,first.CurrentHealth);
        if(second!=null)Assert.AreEqual(hits==4?94:100,second.CurrentHealth);
        Assert.AreEqual(hits,cues.Count(s=>s=="basicLaunch"));
        Assert.AreEqual(hits,cues.Count(s=>s=="basicImpact"));
        Assert.GreaterOrEqual(drawings.Count,4);
    }
    UnitPresentation HostView(BattleUnit actor, string id)
    {
        var def=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");
        var other=actor.gameObject.AddComponent<UnitPresentation>();
        other.Configure(actor,mapper,def.Visuals,def.Animations);
        other.SnapToCell();other.Face(-1,1);
        return other;
    }

    [Test] public void SideBySideHostsKeepTheRiderVisibleThroughKnockoutAndRemount()
    {
        mapper.Configure(board,root.transform,new Vector2(UnitPresentation.ReferenceTileWidth,-1.1745076f),Vector2.zero);
        StartDuel(1,6,8,true);
        var left=HostView(first,"bugui");
        var right=HostView(second,"rosie");
        var path=System.Environment.GetEnvironmentVariable("ERONYA_MIKO_TAKE");
        Camera camera=null;
        RenderTexture buffer=null;
        Texture2D pixels=null;
        var previous=RenderTexture.active;
        Sprite tile=null;
        bool fallen=false,remounted=false;
        try
        {
            if(!string.IsNullOrEmpty(path))
            {
                System.IO.Directory.CreateDirectory(path);
                var obj=new GameObject("Miko jump review");
                obj.transform.SetParent(root.transform,false);
                camera=obj.AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;
                camera.cullingMask=1<<29;
                camera.orthographicSize=3.10f;
                camera.transform.position=(first.transform.position+second.transform.position)*.5f+new Vector3(0,.54f,-10);
                camera.backgroundColor=new Color32(36,60,71,255);camera.clearFlags=CameraClearFlags.SolidColor;
                camera.targetTexture=buffer=new RenderTexture(640,560,24);
                pixels=new Texture2D(640,560,TextureFormat.RGB24,false);
                var white=Texture2D.whiteTexture;
                tile=Sprite.Create(white,new Rect(0,0,white.width,white.height),new Vector2(.5f,.5f),white.width);
                for(int x=0;x<BoardManager.Width;x++)
                for(int y=0;y<BoardManager.Height;y++)
                {
                    var floor=new GameObject("Test cell");
                    floor.transform.SetParent(root.transform,false);
                    floor.transform.position=mapper.GetWorldPosition(board.GetCell(x,y));
                    floor.transform.localScale=new Vector3(mapper.CellSize.x*.994f,-mapper.CellSize.y*.994f,1);
                    var cell=floor.AddComponent<SpriteRenderer>();
                    cell.sortingOrder=-100;cell.sprite=tile;
                    cell.color=(x+y)%2==0?new Color32(175,201,182,255):new Color32(152,185,168,255);
                }
            }
            if(camera!=null)
                foreach(var child in root.GetComponentsInChildren<Transform>(true))child.gameObject.layer=29;
            for(int i=0;i<165;i++)
            {
                if(i>0)Step(1);
                if(!first.IsAlive&&!fallen){left.Die();fallen=true;}
                advance.Invoke(left,new object[]{.02f});
                advance.Invoke(right,new object[]{.02f});
                if(fallen&&monkey.MikoHost==second)remounted=true;
                if(monkey.MikoHost!=null)
                {
                    var host=monkey.MikoHost==first?left:right;
                    Assert.AreSame(monkey,monkey.MikoHost.MikoRider);
                    if(i==25||i==50)
                    {
                        float seat=monkey.transform.position.y-monkey.MikoHost.transform.position.y;
                        Assert.That(monkey.transform.position.x,Is.EqualTo(monkey.MikoHost.transform.position.x).Within(.001f));
                        Assert.That(view.VisualRoot.position.x,Is.EqualTo(monkey.MikoHost.transform.position.x).Within(.001f));
                        Assert.That(seat/host.Renderer.bounds.size.y,Is.InRange(.58f,.88f),"Perch above the face");
                    }
                    Assert.Greater(view.Renderer.sortingOrder,host.Renderer.sortingOrder,"Rider behind host at tick "+i);
                }
                if(camera!=null)
                {
                    var trail=monkey.transform.Find("Miko fern trail");
                    if(trail!=null)trail.gameObject.layer=29;
                    camera.Render();
                    RenderTexture.active=buffer;
                    pixels.ReadPixels(new Rect(0,0,640,560),0,0,false);
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(path,i.ToString("D3")+".png"),pixels.EncodeToPNG());
                }
            }
            Assert.True(fallen);
            Assert.True(remounted);
            Assert.AreEqual(20,monkey.FishShield);
            Assert.Less(second.CurrentHealth,96);
        }
        finally
        {
            if(camera!=null)camera.targetTexture=null;
            RenderTexture.active=previous;
            if(buffer!=null){buffer.Release();Object.DestroyImmediate(buffer);}
            if(pixels!=null)Object.DestroyImmediate(pixels);
            if(tile!=null)Object.DestroyImmediate(tile);
        }
    }

    void Swing(BattleUnit attacker,int delay=1,bool headbutt=false)
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var clock=typeof(CombatSimulation).GetMethod("Clock",flags).Invoke(sim,new object[]{attacker});
        typeof(CombatSimulation).GetMethod("QueueImpact",flags).Invoke(sim,new object[]{
            clock,monkey,1,headbutt?"atori-super":null,headbutt,delay,false,false});
    }

    [Test] public void MikoMeleeRequiresActualLandingAtEveryContact()
    {
        StartDuel(2,1);
        int initial=monkey.CurrentHealth;
        Step(15);
        Assert.AreSame(first,monkey.MikoHost);
        Swing(first);Step(5);
        Assert.AreEqual(initial,monkey.CurrentHealth,"The initial reservation is not an impact");
        Step(5);
        Swing(first);Step(5);
        Assert.Less(monkey.CurrentHealth,initial,"Host can attack after landing");
        int after=monkey.CurrentHealth;
        // A melee windup that was legal on the first host must not follow the jump.
        Swing(first,4);
        Step(10);
        Assert.AreSame(second,monkey.MikoHost);
        Swing(second);Step(5);
        Assert.AreEqual(after,monkey.CurrentHealth,"The next host must wait for arrival");
        Step(5);
        Assert.AreEqual(after,monkey.CurrentHealth,"Old host is two cells away");
        Swing(second);Step(5);
        Assert.Less(monkey.CurrentHealth,after,"The new host can defend itself");
    }
    [Test] public void MikoMeleeHeadbuttCannotHitTheReservedTileInFlight()
    {
        StartDuel(0,0);
        Step(15);
        int hp=monkey.CurrentHealth;
        Swing(first,1,true);Step(5);
        Assert.AreEqual(hp,monkey.CurrentHealth);
        Assert.False(monkey.IsStunned);
    }

    [Test] public void MikoBananaIsOnlyForHisOwnWinningShieldLayer()
    {
        StartDuel(1,6,8);
        Step(75);
        Assert.True(monkey.HasMikoBananaShield);
        var refresh=typeof(BattleUnit).GetMethod("RefreshFishShield",BindingFlags.Instance|BindingFlags.NonPublic);
        var caster=root.AddComponent<WhelpUnit>();
        caster.Initialize("suka",BoardSide.Blue,UnitStats.FromDefinition(config.Get("suki")));
        refresh.Invoke(monkey,new object[]{8,caster,999});
        Assert.True(monkey.HasMikoBananaShield,"A weaker cast cannot change the effect");
        refresh.Invoke(monkey,new object[]{26,caster,999});
        Assert.False(monkey.HasMikoBananaShield,"The real Suka layer should retain the fish ribs");
        Assert.AreEqual(26,monkey.FishShield);
    }

    [Test] public void MikoFirstJumpHasGroundAnticipationArcAndOneLanding()
    {
        StartDuel(0,0);
        var cell=monkey.CurrentCell;
        var pos=monkey.transform.position;
        float idle=view.VisualRoot.localScale.y;
        Step(10);
        Assert.AreSame(cell,monkey.CurrentCell);
        Assert.AreSame(monkey,cell.OccupiedBy);
        Assert.IsNull(monkey.MikoHost);
        Assert.AreEqual(pos,monkey.transform.position);
        float compressed=view.VisualRoot.localScale.y;
        Step(4);
        Assert.Less(compressed,view.VisualRoot.localScale.y);
        Assert.Greater(idle,0);
        float highest=pos.y;
        var prior=pos;
        for(int i=0;i<10;i++)
        {
            Step(1);
            Assert.AreSame(first,monkey.MikoHost);
            var now=monkey.transform.position;
            Assert.Less(Vector3.Distance(prior,now),.85f,"No single-frame warp at takeoff");
            highest=Mathf.Max(now.y,highest);prior=now;
            Assert.AreEqual(100,first.CurrentHealth);
        }
        Step(1);
        Assert.Greater(highest,monkey.transform.position.y+.32f);
        Assert.AreEqual(97,first.CurrentHealth);
        Assert.AreEqual(1,cues.Count(k=>k=="basicImpact"));
    }
    [Test] public void TrailFollowsVisibilityAndStopsOnFreeze()
    {
        StartDuel(0,0);
        Step(15);
        var trail=monkey.GetComponentsInChildren<SpriteRenderer>(true).Single(r=>r.name=="Miko fern trail");
        Assert.True(trail.enabled);
        view.SetFullyHidden(true);
        Assert.True(trail.forceRenderingOff);
        view.SetFullyHidden(false);
        Assert.False(trail.forceRenderingOff);
        view.SetFrozen(true);
        Assert.False(trail.enabled);
        view.SetFrozen(false);
        Step(10);
        Assert.AreEqual(97,first.CurrentHealth);
        Assert.False(trail.enabled);
    }
    [Test] public void ChainedDamageResetsWhenNeighbourDiesAndShieldBelongsToKiller()
    {
        StartDuel(1,6,8);
        Step(25);Assert.AreEqual(5,first.CurrentHealth);
        Step(25);Assert.AreEqual(96,second.CurrentHealth);
        Step(25);Assert.False(first.IsAlive);Assert.False(monkey.IsMikoAttached);
        Assert.AreSame(monkey,monkey.CurrentCell.OccupiedBy);
        Assert.AreEqual(20,monkey.FishShield);Assert.AreEqual(20,monkey.FishShieldCapacity);
        Step(55);Assert.That(second.CurrentHealth,Is.LessThan(96));
        Assert.That((96-second.CurrentHealth)%3,Is.EqualTo(0));
        Step(105);Assert.AreEqual(0,monkey.FishShield);Assert.False(monkey.HasMikoBananaShield);
    }
}
#endif
