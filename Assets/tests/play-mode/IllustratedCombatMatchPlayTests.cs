using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class LegacyUnitPoseVisibilityPlayTests
{
    [Test]
    public void ActiveInterpolationRestoresNativeVisibilityOnHideDisableAndExternalForceOff()
    {
        // Synthetic poses exercise the retained interpolation metadata without packaging a retired atlas.
        var texture=new Texture2D(2,2){name="dagata-eight-directions"};
        var frames=new[]{"dagata-n-idle","dagata-n-breath"}.Select(name=>
        {var sprite=Sprite.Create(texture,new Rect(0,0,2,2),new Vector2(.5f,0));sprite.name=name;return sprite;}).ToArray();
        var art = new UnitArt { Id = "dagata", PreferDirectionalClips = true,
            IdlePauseMin = 0, IdlePauseMax = 0, IdleGestureDuration = 1, IdleVariation = 0 };
        foreach (var sprite in frames)
            Assert.True(UnitPoseInterpolation.TryCoordinates(art.Id, sprite, out _), sprite.name);
        for (int i = 0; i < art.DirectionalAnimations.Length; i++)
        {
            art.IdleDirections[i] = frames[0];
            art.DirectionalAnimations[i] = new UnitDirectionalAnimation { Idle = frames };
        }

        var actor = new GameObject("Legacy renderer visibility");
        try
        {
            var view = actor.AddComponent<UnitPresentation>();
            view.Configure(null, null, art);
            view.AdvancePreview(.2f);
            Assert.True(view.IsInterpolatingPose, "Initial blended pose");
            Assert.True(view.Renderer.forceRenderingOff);
            view.SetFullyHidden(true);
            Assert.False(view.IsInterpolatingPose, "Hidden mesh");
            Assert.True(view.Renderer.forceRenderingOff);
            view.SetFullyHidden(false);
            view.AdvancePreview(.05f);
            Assert.True(view.IsInterpolatingPose, "Visible again");
            actor.SetActive(false);
            Assert.False(view.IsInterpolatingPose, "OnDisable must release the mesh");
            Assert.False(view.Renderer.forceRenderingOff, "OnDisable must return native visibility");
            view.Renderer.forceRenderingOff = true;
            actor.SetActive(true);
            view.AdvancePreview(.05f);
            Assert.False(view.IsInterpolatingPose, "External hide must take priority");
            Assert.True(view.Renderer.forceRenderingOff);
        }
        finally { Object.Destroy(actor);foreach(var sprite in frames)Object.Destroy(sprite);Object.Destroy(texture); }
    }
}

public sealed class IllustratedCombatMatchPlayTests
{
    [Serializable]
    sealed class RosterSample
    {
        public string id, name, ability;
        public bool hasSuper, energySupplied;
        public int attacks, casts, movingAttackFrames, draws, basicPictures, superPictures;
        public float minOffset=float.MaxValue, maxOffset=float.MinValue;
        public List<string> basicDrawings=new List<string>(), specialDrawings=new List<string>(), events=new List<string>();
        public bool BasicObserved=>attacks>0 && basicDrawings.Count>=3 && basicDrawings.Contains("05") &&
            maxOffset-minOffset>.018f && movingAttackFrames==0;
        public bool Complete=>BasicObserved && (!hasSuper||casts>0);
    }
    [Serializable] sealed class RosterReview { public int fps=30;public List<RosterSample> characters=new List<RosterSample>(); }

    sealed class ObservedActor
    {
        public BattleUnit actor;
        public UnitPresentation view;
        public RosterSample sample;
        public float captureBasicUntil=-1, captureSuperUntil=-1, chargeAfter=-1, lastCastAt=-1;
        public bool chargedThisFight;
    }

    static void PhotographActor(Camera camera,BattleUnit actor,string folder,int number)
    {
        const int size=140;
        Vector3 foot=camera.WorldToScreenPoint(actor.transform.position);
        int x=Mathf.Clamp(Mathf.RoundToInt(foot.x)-size/2,0,Screen.width-size);
        int y=Mathf.Clamp(Mathf.RoundToInt(foot.y)-size/2+20,0,Screen.height-size);
        var image=new Texture2D(size,size,TextureFormat.RGB24,false);
        try
        {
            image.ReadPixels(new Rect(x,y,size,size),0,0,false);
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder,number.ToString("D3")+".jpg"),image.EncodeToJPG(92));
        }
        finally { Object.Destroy(image); }
    }

    static int SeedOffering(MatchConfig config,string monster,string[] whelps,int seed,PouchState current)
    {
        for(int n=0;n<256;n++)
        {
            var pouch=new PouchState(config,seed+n,monster,BoardSide.Blue,whelps,current?.AbilityAccess);
            pouch.BeginPreparation(1);
            if(whelps.All(id=>pouch.Offers.Any(offer=>offer?.UnitId==id)))return seed+n;
        }
        throw new InvalidOperationException("No starting offer for "+string.Join(",",whelps));
    }

    IEnumerator ObserveFormation(string monster,string[] whelps,int seed,Dictionary<string,RosterSample> samples,string output,bool targeted=false)
    {
        var match=ui.Match;
        int chosen=SeedOffering(match.Config,monster,whelps,seed,null);
        Assert.True(match.StartMatch(monster,whelps,chosen,"classic","classic"),match.Notice);
        if(whelps.Any(id=>!match.Player.Offers.Any(offer=>offer?.UnitId==id)))
        {
            chosen=SeedOffering(match.Config,monster,whelps,seed,match.Player);
            Assert.True(match.StartMatch(monster,whelps,chosen,"classic","classic"),match.Notice);
        }
        yield return Settle();
        match.Player.AddCombatCoins(whelps.Sum(id=>match.Config.Get(id).BaseCost));
        foreach(string id in whelps)
        {
            var cell=match.Config.FormationCells(match.Config.Get(id),match.LocalSide)
                .Select(p=>match.Board.GetCell(p.x,p.y)).First(c=>!c.IsBlocked&&c.OccupiedBy==null&&c.ReservedBy==null);
            if(match.Player.Owned.ContainsKey(id))Assert.True(match.Place(id,cell),match.Notice);
            else
            {
                int slot=Enumerable.Range(0,match.Player.Offers.Count).First(i=>match.Player.Offers[i]?.UnitId==id);
                Assert.True(match.BuyAndPlace(slot,match.Player.Offers[slot].Token,cell),match.Notice);
            }
        }
        ui.EndDragPreview();ui.CloseModal();match.Ready();match.enabled=false;
        Assert.AreEqual(MatchPhase.Combat,match.Phase);
        var actors=new Dictionary<BattleUnit,ObservedActor>();
        foreach(var own in match.Player.Owned.Values)
        {
            if(!samples.TryGetValue(own.Definition.Id,out var sample)||sample.Complete)continue;
            var actor=match.Actors[own];
            actors[actor]=new ObservedActor{actor=actor,view=actor.GetComponent<UnitPresentation>(),sample=sample};
        }
        const float dt=1f/30;
        float time=0;
        if(targeted)
            foreach(var ally in match.Actors.Values.Where(a=>a.Side==match.LocalSide))
                ally.ApplyDamage(Math.Max(1,ally.CurrentHealth/4));
        void Attack(BattleUnit actor,BattleUnit target,bool projectile)
        {
            if(!actors.TryGetValue(actor,out var a))return;
            a.sample.attacks++;
            float cycle=CombatSimulation.GetAttackWindup(actor)+BasicAttackTiming.Tail(actor).x+BasicAttackTiming.Tail(actor).y;
            if(a.sample.basicPictures==0&&a.captureBasicUntil<0)
                a.captureBasicUntil=time+Mathf.Clamp(cycle+.10f,.45f,2.5f);
            if(a.chargeAfter<0)a.chargeAfter=time+cycle+.2f;
        }
        void Released(ObservedActor a)
        {
            if(!a.sample.hasSuper||a.lastCastAt==time)return;
            a.lastCastAt=time;
            a.sample.casts++;
            if(a.sample.casts==1)a.captureSuperUntil=time+Mathf.Max(.75f,a.view.AbilityAnimationDuration);
        }
        void ActionCue(BattleUnit actor,string cue)
        {
            if(cue=="superCast"&&actors.TryGetValue(actor,out var a))Released(a);
        }
        void Cast(BattleUnit actor,string effect)
        {
            if(!actors.TryGetValue(actor,out var a))return;
            if(!a.sample.events.Contains(effect))a.sample.events.Add(effect);
            if(!a.sample.hasSuper||(effect!=a.sample.ability && effect!=a.sample.id+"-super"))return;
            Released(a);
        }
        match.Attacked+=Attack;
        match.AbilityUsed+=Cast;
        match.Simulation.CombatSound+=ActionCue;
        var simulation=match.Simulation;
        try
        {
            for(int frame=0;frame<30*22&&match.Phase==MatchPhase.Combat;frame++)
            {
                time=frame*dt;
                foreach(var a in actors.Values)
                    if(a.actor.IsAlive&&a.sample.hasSuper&&a.sample.casts==0&&a.chargeAfter>=0&&time>=a.chargeAfter&&!a.chargedThisFight)
                    {
                        a.actor.AddEnergy(a.actor.BaseStats.EnergyMax);
                        a.chargedThisFight=true;
                        a.sample.energySupplied=true;
                    }
                match.Advance(dt);
                yield return null;
                yield return new WaitForEndOfFrame();
                foreach(var a in actors.Values)
                {
                    var body=a.view;
                    if(body==null||!a.actor.IsAlive||body.Renderer.sprite==null)continue;
                    string sprite=body.Renderer.sprite.name;
                    var s=a.sample;
                    if(s.hasSuper&&s.casts==0&&simulation.CaptureActionPreparation(a.actor).IsSuper)
                        a.captureSuperUntil=time+dt;
                    if(sprite.StartsWith(s.id+"-",StringComparison.Ordinal)&&sprite.Contains("-attack-")&&s.attacks>0)
                    {
                        s.draws++;
                        if(body.IsAttacking&&body.IsMoving&&!body.IsDashing&&!a.actor.IsFlying&&!a.actor.IsBeingPulled)s.movingAttackFrames++;
                        string index=sprite.Substring(sprite.Length-2);
                        if(!s.basicDrawings.Contains(index))s.basicDrawings.Add(index);
                        float angle=(int)body.Facing*Mathf.PI/4;
                        float offset=Vector3.Dot(body.VisualRoot.localPosition,new Vector3(Mathf.Sin(angle),Mathf.Cos(angle),0));
                        s.minOffset=Mathf.Min(s.minOffset,offset);s.maxOffset=Mathf.Max(s.maxOffset,offset);
                    }
                    if(sprite.StartsWith(s.id+"-",StringComparison.Ordinal)&&sprite.Contains("-special-"))
                    {
                        string index=sprite.Substring(sprite.Length-2);
                        if(!s.specialDrawings.Contains(index))s.specialDrawings.Add(index);
                    }
                    if(time<=a.captureBasicUntil)PhotographActor(ui.GameCamera,a.actor,Path.Combine(output,s.id,"basico"),s.basicPictures++);
                    if(time<=a.captureSuperUntil)PhotographActor(ui.GameCamera,a.actor,Path.Combine(output,s.id,"super"),s.superPictures++);
                }
                if(actors.Values.All(a=>a.sample.Complete&&time>a.captureBasicUntil&&time>a.captureSuperUntil))break;
            }
        }
        finally { match.Attacked-=Attack;match.AbilityUsed-=Cast;simulation.CombatSound-=ActionCue; }
        match.Menu();
        yield return Settle();
    }

    [UnityTest,Timeout(3600000)] public IEnumerator All45AttackOnThePlayableBoard()
    {
        var config=ui.Match.Config;
        var roster=config.Units.OrderBy(c=>c.Id,StringComparer.Ordinal).ToArray();
        Assert.AreEqual(45,roster.Length);
        var report=new RosterReview();
        foreach(var c in roster)report.characters.Add(new RosterSample{id=c.Id,name=c.DisplayName,
            hasSuper=NativeEightFrameAnimation.HasSuper(c.Id),ability=c.BaseAbility?.EffectId});
        var byId=report.characters.ToDictionary(s=>s.id);
        var bosses=roster.Where(c=>config.Get(c.Id).IsMonster).Select(c=>c.Id).ToArray();
        var whelps=roster.Where(c=>!config.Get(c.Id).IsMonster).Select(c=>c.Id).ToArray();
        string output=Path.GetFullPath(Path.Combine("Logs","local-validation","acentos-44",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")));
        Directory.CreateDirectory(output);
        void Save()=>File.WriteAllText(Path.Combine(output,"combate.json"),JsonUtility.ToJson(report,true));
        Save();
        Time.captureDeltaTime=1f/report.fps;
        for(int i=0;i<bosses.Length;i++)
        {
            yield return ObserveFormation(bosses[i],whelps.Skip(i*3).Take(3).ToArray(),171100+i*257,byId,output);
            Save();
        }
        foreach(var s in report.characters.Where(s=>!s.Complete).ToArray())
        {
            bool boss=config.Get(s.id).IsMonster;
            yield return ObserveFormation(boss?s.id:"drayven",new[]{boss?"antidota":s.id},178137+Array.IndexOf(roster,roster.First(c=>c.Id==s.id))*257,byId,output,true);
            Save();
        }
        var missing=report.characters.Where(s=>!s.Complete).Select(s=>s.id+" basics="+s.attacks+" draws="+s.basicDrawings.Count+" casts="+s.casts+" events="+string.Join(",",s.events));
        Assert.IsEmpty(missing.ToArray(),string.Join("\n",missing));
    }
    const int FrameRate=25;
    EronyaMapTestAccount account;
    InteractionCaptureGameView gameView;
    LocalGameUI ui;
    float savedCaptureDelta;

    [UnitySetUp] public IEnumerator Open()
    {
        savedCaptureDelta=Time.captureDeltaTime;
        account=new EronyaMapTestAccount(50);
        gameView=new InteractionCaptureGameView();
        yield return gameView.Open(540,960);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null; yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();
        Assert.IsNotNull(ui);
        ui.Match.enabled=false;
        yield return Settle();
    }

    IEnumerator Settle()
    {
        yield return null;yield return null;
        float deadline=Time.realtimeSinceStartup+35;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)
            yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        Assert.IsFalse(ui.MapTransitionActive);
    }

    [UnityTearDown] public IEnumerator Close()
    {
        Time.captureDeltaTime=savedCaptureDelta;
        try {if(ui!=null){ui.EndDragPreview();ui.CloseModal();ui.Match.Menu();} account?.Dispose();}
        finally {gameView?.RestoreSelection();}
        if(gameView!=null) yield return gameView.WaitForRestoration();
    }

    [UnityTest] public IEnumerator DagataAndDrayvenUseIllustratedTransitionsInThePlayableScene()
    {
        var match=ui.Match;
        Assert.IsTrue(match.StartMatch("drayven",new[]{"dagata"},961115,"royal","royal"));
        yield return Settle();
        var definition=match.Config.Get("dagata");
        var target=match.Config.FormationCells(definition,match.LocalSide)
            .Select(p=>match.Board.GetCell(p.x,p.y))
            .FirstOrDefault(c=>c!=null&&!c.IsBlocked&&c.ReservedBy==null&&c.OccupiedBy==null);
        Assert.NotNull(target,"Dagata needs an empty legal deployment cell.");
        if(match.Player.Owned.ContainsKey("dagata")) Assert.IsTrue(match.Place("dagata",target),match.Notice);
        else
        {
            match.Player.AddCombatCoins(Mathf.Max(0,match.Config.Get("dagata").BaseCost-match.Player.Coins));
            var slot=Enumerable.Range(0,match.Player.Offers.Count).First(i=>match.Player.Offers[i]?.UnitId=="dagata");
            var offer=match.Player.Offers[slot];
            Assert.IsTrue(match.BuyAndPlace(slot,offer.Token,target),match.Notice);
        }
        Assert.AreEqual(UnitLocation.Field,match.Player.Monster.Location,"Drayven starts in the game's chosen formation.");
        ui.EndDragPreview();ui.CloseModal();match.Ready();match.enabled=false;
        Assert.AreEqual(MatchPhase.Combat,match.Phase,match.Notice);
        var folder=Path.GetFullPath(Path.Combine("Logs","local-validation","combate-ilustrado-20261116"));
        bool record=Environment.GetEnvironmentVariable("ERONYA_CAPTURE_COMBAT")=="1" || File.Exists(Path.Combine(folder,"capturar.txt"));
        var metrics=new List<string>{"frame,combatTime,dagata,drayven"};
        var dagata=new HashSet<string>();
        var drayven=new HashSet<string>();
        var attackOffsets=new Dictionary<string,List<float>>();
        var smoothAttackers=new HashSet<string>();
        int captured=0;
        float dt=1f/FrameRate;
        Time.captureDeltaTime=dt;
        for(int frame=0;frame<200 && match.Phase==MatchPhase.Combat;frame++)
        {
            match.Advance(dt);
            yield return null;
            yield return new WaitForEndOfFrame();
            string d="",r="";
            foreach(var pair in match.Actors)
            {
                var body=pair.Value!=null?pair.Value.GetComponent<UnitPresentation>():null;
                if(body==null||body.Renderer==null||body.Renderer.sprite==null)continue;
                string id=pair.Key.Definition.Id, sprite=body.Renderer.sprite.name;
                if (id!="dagata" && id!="drayven") continue;
                if (!sprite.StartsWith(id+"-",StringComparison.Ordinal) ||
                    sprite.Length<3 || sprite[sprite.Length-3]!='-' ||
                    !int.TryParse(sprite.Substring(sprite.Length-2),out var frameIndex) ||
                    frameIndex<1 || frameIndex>8) continue;
                if(body.IsInterpolatingPose)
                {
                    Assert.That(sprite,Does.Contain("-attack-"),"Solo el básico usa las nuevas poses intermedias.");
                    smoothAttackers.Add(id);
                }
                if(sprite.Contains("-attack-"))
                {
                    Assert.IsFalse(body.IsMoving,id+" must finish ordinary travel before attacking.");
                    if(!attackOffsets.TryGetValue(id,out var offsets))
                        attackOffsets[id]=offsets=new List<float>();
                    float angle=(int)body.Facing*Mathf.PI/4;
                    offsets.Add(Vector3.Dot(body.VisualRoot.localPosition,new Vector3(Mathf.Sin(angle),Mathf.Cos(angle),0)));
                }
                if(id=="dagata"){d=sprite;dagata.Add(d);}
                else {r=sprite;drayven.Add(r);}
            }
            metrics.Add(FormattableString.Invariant($"{frame},{match.Simulation.Elapsed:F3},{d},{r}"));
            if (record) {
            var shot=ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(folder,$"campo-{frame:000}.jpg"),shot.EncodeToJPG(90)); }
            finally {Object.Destroy(shot);} }
            captured++;
        }
        if(record) File.WriteAllLines(Path.Combine(folder,"fotogramas.csv"),metrics);
        Assert.Greater(captured,25);
        CollectionAssert.AreEquivalent(new[]{"dagata","drayven"},smoothAttackers);
        Assert.GreaterOrEqual(dagata.Count,4,"Dagata debe recorrer varios dibujos distintos en la escena de combate.");
        Assert.GreaterOrEqual(drayven.Count,4,"Drayven debe recorrer varios dibujos distintos en la escena de combate.");
        foreach(var id in new[]{"dagata","drayven"})
        {
            Assert.IsTrue(attackOffsets.TryGetValue(id,out var offsets),id+" must attack in the recorded fight.");
            Assert.Greater(offsets.Max()-offsets.Min(),.04f,id+" must visibly shift weight during an attack.");
        }
    }
}
