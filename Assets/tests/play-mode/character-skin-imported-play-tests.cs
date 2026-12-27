using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

// Requires the accepted imported artwork. Uses actual UnitPresentation and root actor hooks,
// with explicit in-memory ownership. No account, wallet, save or network access.
public sealed class CharacterSkinImportedPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    readonly List<GameObject> objects=new List<GameObject>();
    static readonly MethodInfo Advance=typeof(UnitPresentation).GetMethod("AdvancePresentation",Hidden);
    sealed class Owner:ICharacterSkinOwnership
    {
        public string ProfileId=>"imported-skin-fixture";
        public bool OwnsCharacter(string id)=>CharacterSkinSelection.KnownCharacter(id);
        public bool OwnsEntitlement(string id)=>CharacterSkinCatalog.All.Any(s=>s.Entitlement==id);
    }
    sealed class Preferences:ICharacterSkinPreferences
    {
        readonly Dictionary<string,string> values=new Dictionary<string,string>();
        public string Read(string key)=>values.TryGetValue(key,out var value)?value:"";
        public void Write(string key,string value)=>values[key]=value;
    }
    GameObject Make(string name,bool active=true)
    {var go=new GameObject(name);go.SetActive(active);objects.Add(go);return go;}
    static CharacterDefinition Character(string id)
    {var c=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");Assert.NotNull(c,id);return c;}
    BattleUnit Actor(CharacterDefinition c,BoardSide side=BoardSide.Blue)
    {
        var definition=c.CreateRuntimeDefinition();var go=Make("imported-"+side+"-"+c.Id);
        BattleUnit actor=definition.IsMonster?(BattleUnit)go.AddComponent<MonsterUnit>():go.AddComponent<WhelpUnit>();
        actor.Initialize(go.name,side,UnitStats.FromDefinition(definition,new OwnedUnit(definition)));return actor;
    }
    static void Sample(UnitPresentation view,float delta)=>Advance.Invoke(view,new object[]{delta});
    [SetUp] public void Begin(){CharacterSkinArtwork.Clear();CharacterSkinRuntime.Bind(new Owner(),new Preferences());}
    [TearDown] public void Cleanup()
    {
        CharacterSkinRuntime.Clear();CharacterSkinArtwork.Clear();
        foreach(var go in objects)if(go!=null)Object.DestroyImmediate(go);objects.Clear();
    }
    [TestCase("pombu-dragon")][TestCase("bugrum-santa-claus")][TestCase("floru-christmas-tree")]
    [TestCase("brol-decorated")][TestCase("wudo-nutcracker")]
    public void ImportedHeroPosesRunInAllDirectionsWithoutChangingStatsOrSource(string id)
    {
        var skin=CharacterSkinCatalog.Find(id);Assert.IsTrue(CharacterSkinArtwork.Complete(skin),id);
        var c=Character(skin.CharacterId);var source=c.Visuals;string before=JsonUtility.ToJson(source);
        var art=CharacterSkinArtwork.Resolve(source,skin);Assert.AreNotSame(source,art);
        var actor=Actor(c);string stats=JsonUtility.ToJson(actor.BaseStats);
        var view=actor.gameObject.AddComponent<UnitPresentation>();view.enabled=false;
        var sprites=new HashSet<Sprite>(Resources.LoadAll<Sprite>(skin.ResourceRoot+"atlas"));Assert.AreEqual(64,sprites.Count);
        for(int d=0;d<8;d++)
        {
            view.Configure(actor,null,art,CharacterSkinArtwork.Animations(c.Animations,skin));
            float angle=d*Mathf.PI/4;int x=Mathf.RoundToInt(Mathf.Sin(angle)),y=-Mathf.RoundToInt(Mathf.Cos(angle));
            view.Face(x,y);Sample(view,0);
            Assert.IsTrue(sprites.Contains(view.Renderer.sprite),id+" idle "+d);
            var ground=actor.transform.position;
            view.Attack(ground+new Vector3(x,-y,0),false,.2f);
            Sample(view,.1f);Assert.IsTrue(sprites.Contains(view.Renderer.sprite),id+" attack "+d);
            Sample(view,5);Assert.IsFalse(view.IsAttacking,id);
            Assert.IsTrue(sprites.Contains(view.Renderer.sprite),id+" recovered "+d);
            Assert.AreEqual(ground,actor.transform.position,id+" simulation anchor");
            Assert.IsFalse(float.IsNaN(view.Renderer.bounds.size.x));Assert.Greater(view.Renderer.bounds.size.y,0);
            if(skin.CharacterId=="arboreo")continue;
            string kind=skin.CharacterId+"-super";float duration=view.GetAbilityDuration(kind);
            view.UseAbility(kind);Sample(view,duration*.5f);Assert.IsTrue(sprites.Contains(view.Renderer.sprite),id+" main "+d);
            Sample(view,duration*.5f+.0001f);Assert.IsFalse(view.IsUsingAbility,id+" main recovery "+d);
        }
        Assert.AreEqual(stats,JsonUtility.ToJson(actor.BaseStats));Assert.AreEqual(before,JsonUtility.ToJson(source));
    }
    [TestCase("pombu-dragon")][TestCase("bugrum-santa-claus")][TestCase("floru-christmas-tree")]
    [TestCase("brol-decorated")][TestCase("wudo-nutcracker")]
    public void ActorHookKeepsRivalBaseUnlessItsOwnVerifiedSelectionIsSupplied(string id)
    {
        var skin=CharacterSkinCatalog.Find(id);var c=Character(skin.CharacterId);var owned=new OwnedUnit(c.CreateRuntimeDefinition());
        Assert.IsTrue(CharacterSkinRuntime.Select(skin.CharacterId,id));
        var holder=Make("dormant skin hook fixture",false);var ui=holder.AddComponent<LocalGameUI>();
        var match=Make("dormant match",false).AddComponent<MatchController>();
        typeof(LocalGameUI).GetProperty("Match").SetValue(ui,match);
        var local=Actor(c,BoardSide.Blue);var rival=Actor(c,BoardSide.Red);
        Assert.AreNotSame(c.Visuals,ui.CharacterSkinArtForActor(local,owned,c.Visuals));
        Assert.AreSame(skin,local.GetComponent<CharacterSkinBinding>().Skin);
        Assert.AreSame(c.Visuals,ui.CharacterSkinArtForActor(rival,owned,c.Visuals));
        Assert.IsNull(rival.GetComponent<CharacterSkinBinding>());
        ui.VerifiedCharacterSkinForActor=(actor,character)=>actor==rival?skin:null;
        Assert.AreNotSame(c.Visuals,ui.CharacterSkinArtForActor(rival,owned,c.Visuals));
        Assert.AreSame(skin,rival.GetComponent<CharacterSkinBinding>().Skin);
        Assert.AreSame(c.Visuals,ui.CharacterSkinArtForActor(local,owned,c.Visuals));
        Assert.IsNull(local.GetComponent<CharacterSkinBinding>().Skin,"previous actor binding must be revoked");
        ui.VerifiedCharacterSkinForActor=(actor,character)=>CharacterSkinCatalog.All.First(s=>s.CharacterId!=character);
        Assert.AreSame(c.Visuals,ui.CharacterSkinArtForActor(rival,owned,c.Visuals));
        Assert.IsNull(rival.GetComponent<CharacterSkinBinding>().Skin,"cross-character loadout rejected");
    }
    [Test] public void PombuDashUsesDragonFramesAndKeepsTheExistingRouteAndEndTime()
    {
        var c=Character("popow");var skin=CharacterSkinCatalog.Find("pombu-dragon");
        var go=Make("dash board");var board=go.AddComponent<BoardManager>();board.BuildBoard();
        var mapper=go.AddComponent<BoardWorldMapper>();mapper.Configure(board,go.transform,Vector2.one,Vector2.zero);
        var original=Actor(c);var decorated=Actor(c);var baseline=original.gameObject.AddComponent<UnitPresentation>();
        var variant=decorated.gameObject.AddComponent<UnitPresentation>();baseline.enabled=variant.enabled=false;
        baseline.Configure(original,mapper,c.Visuals,c.Animations);
        variant.Configure(decorated,mapper,CharacterSkinArtwork.Resolve(c.Visuals,skin),CharacterSkinArtwork.Animations(c.Animations,skin));
        variant.BindCharacterSkinDash(CharacterSkinEffects.DragonDash);
        Vector3 from=new Vector3(1,6),through=new Vector3(1,5),to=new Vector3(2,4);
        baseline.Dash(from,through,to,.6f);variant.Dash(from,through,to,.6f);
        foreach(float delta in new[]{0f,.15f,.15f,.15f,.15f,.001f})
        {
            Sample(baseline,delta);Sample(variant,delta);
            Assert.AreEqual(baseline.IsDashing,variant.IsDashing);Assert.AreEqual(original.transform.position,decorated.transform.position);
            if(variant.IsDashing)Assert.IsTrue(variant.Renderer.sprite.name.Contains("-dash-"),variant.Renderer.sprite.name);
        }
        Assert.IsFalse(variant.IsDashing);Assert.AreEqual(to,decorated.transform.position);
        Assert.IsFalse(variant.Renderer.sprite.name.Contains("-dash-"),"Last dash frame must recover.");
    }
    [Test] public void WudoSummonKeepsNutcrackerPosesWhenConfiguredByNativePresentation()
    {
        var skin=CharacterSkinCatalog.Find("wudo-nutcracker");var source=Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt").Get("dummy");
        Assert.NotNull(source);var art=CharacterSkinArtwork.Summon(source,skin);Assert.AreNotSame(source,art);
        var actor=Make("nutcracker actual presentation").AddComponent<WhelpUnit>();
        var definition=new UnitDefinition{Id="dummy",MaxHealth=3,Damage=7,AttackInterval=1,MoveInterval=.8f};
        actor.Initialize("nutcracker",BoardSide.Blue,UnitStats.FromDefinition(definition,new OwnedUnit(definition)));
        var view=actor.gameObject.AddComponent<UnitPresentation>();view.enabled=false;view.Configure(actor,null,art);
        var sprites=new HashSet<Sprite>(Resources.LoadAll<Sprite>(skin.ResourceRoot+"summons"));Assert.AreEqual(32,sprites.Count);
        for(int d=0;d<8;d++)
        {
            float angle=d*Mathf.PI/4;view.Face(Mathf.RoundToInt(Mathf.Sin(angle)),-Mathf.RoundToInt(Mathf.Cos(angle)));
            Sample(view,.1f);Assert.IsTrue(sprites.Contains(view.Renderer.sprite),view.Renderer.sprite?.name);
            view.Attack(Vector3.right,false,.2f);Sample(view,.15f);Assert.IsTrue(sprites.Contains(view.Renderer.sprite));Sample(view,5);
            Assert.IsTrue(sprites.Contains(view.Renderer.sprite),"Base wooden rig must not replace authored skin.");
        }
    }
    [Test] public void BrolPreparationTreeUsesItsOwnersDecoratedArtAndKeepsFortyHealth()
    {
        var skin=CharacterSkinCatalog.Find("brol-decorated");var brol=Character("arboreo");
        var owner=new OwnedUnit(brol.CreateRuntimeDefinition());
        var definition=BrolReworkDefinition.TreeDefinition(40);var tree=new OwnedUnit(definition);
        var actor=Make("Blue-arboreo/brol-tree-decoy").AddComponent<WhelpUnit>();
        actor.Initialize(actor.name,BoardSide.Blue,UnitStats.FromDefinition(definition),true);
        var match=Make("dormant decoy match",false).AddComponent<MatchController>();
        var decoys=(Dictionary<OwnedUnit,OwnedUnit>)typeof(MatchController).GetField("brolPreparationDecoys",Hidden).GetValue(match);
        decoys.Add(owner,tree);
        var ui=Make("dormant decoy UI",false).AddComponent<LocalGameUI>();typeof(LocalGameUI).GetProperty("Match").SetValue(ui,match);
        Assert.IsTrue(CharacterSkinRuntime.Select("arboreo",skin.Id));
        var original=BrolTreeArtwork.Art;Assert.NotNull(original);string before=JsonUtility.ToJson(original);
        var decorated=ui.CharacterSkinArtForActor(actor,tree,original);Assert.AreNotSame(original,decorated);
        Assert.AreSame(skin,actor.GetComponent<CharacterSkinBinding>().Skin);
        var view=actor.gameObject.AddComponent<UnitPresentation>();view.enabled=false;view.Configure(actor,null,decorated);
        for(int direction=0;direction<8;direction++)
        {
            float angle=direction*Mathf.PI/4;view.Face(Mathf.RoundToInt(Mathf.Sin(angle)),-Mathf.RoundToInt(Mathf.Cos(angle)));
            Sample(view,.25f);Assert.IsTrue(new[]{CharacterSkinEffects.Prop(skin,0),CharacterSkinEffects.Prop(skin,1)}.Contains(view.Renderer.sprite));
        }
        Assert.AreEqual(40,actor.BaseStats.MaxHealth);Assert.AreEqual(before,JsonUtility.ToJson(original));
    }
    [Test] public void DecoratedAndBaseTreeEmergenceNeverInvalidateEachOthersSprites()
    {
        var method=typeof(UnitPresentation).GetMethod("BrolRevealSprite",BindingFlags.NonPublic|BindingFlags.Static);
        var original=BrolTreeArtwork.Art.Portrait;var decorated=CharacterSkinEffects.Prop(CharacterSkinCatalog.Find("brol-decorated"),0);
        var a=(Sprite)method.Invoke(null,new object[]{original,16});
        var b=(Sprite)method.Invoke(null,new object[]{decorated,16});
        var again=(Sprite)method.Invoke(null,new object[]{original,16});
        Assert.IsTrue(a!=null&&b!=null);Assert.AreSame(a,again,"Another owner's tree must not replace the live reveal sprite.");
        Assert.AreSame(original.texture,a.texture);Assert.AreSame(decorated.texture,b.texture);
        Assert.AreNotSame(a,b);
    }

    [TestCase(CharacterSkinKillKind.BlueSoul)]
    [TestCase(CharacterSkinKillKind.NutcrackerHats)]
    public void ImportedVictimAndKillPropsRenderThroughTheActualDeathClock(CharacterSkinKillKind kind)
    {
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        Assert.IsNotEmpty(folder);System.IO.Directory.CreateDirectory(folder);
        var c=Character("bugaloo");var actor=Actor(c);actor.transform.position=Vector3.zero;
        var view=actor.gameObject.AddComponent<UnitPresentation>();view.enabled=false;
        view.Configure(actor,null,c.Visuals,c.Animations);view.Face(0,-1);Sample(view,0);
        actor.transform.localScale*=.72f/Mathf.Max(.001f,view.Renderer.bounds.size.x);
        foreach(var part in actor.GetComponentsInChildren<Transform>(true))part.gameObject.layer=30;
        var initialMaterial=view.Renderer.sharedMaterial;
        var layer=Make("kill actual art layer");
        var camera=Make("kill actual art camera").AddComponent<Camera>();
        camera.orthographic=true;camera.orthographicSize=1.05f;camera.cullingMask=1<<30;
        camera.transform.position=new Vector3(0,.7f,-10);camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color32(28,33,46,255);camera.enabled=false;
        var texture=new RenderTexture(512,512,24,RenderTextureFormat.ARGB32);
        var pixels=new Texture2D(512,512,TextureFormat.RGB24,false);
        var previous=RenderTexture.active;camera.targetTexture=texture;
        try
        {
            actor.ApplyDamage(10000);view.Die();
            var effect=CharacterSkinKillPlayer.Play(layer.transform,kind,actor,view,1,()=>true);
            Assert.NotNull(effect);
            foreach(var part in effect.GetComponentsInChildren<Transform>(true))part.gameObject.layer=30;
            var prop=effect.GetComponentsInChildren<SpriteRenderer>(true).Single(r=>r.name=="victim-kill-prop");
            Assert.AreSame(Resources.Load<Material>("MonsterPouch/UnitSpriteMaterial"),prop.sharedMaterial);
            var sample=typeof(CharacterSkinKillPlayer).GetMethod("LateUpdate",Hidden);
            // Native fall lasts .62s. Cover its last fifth, the isolated prop, and separate expiration times for the flame and grounded hat.
            float[] steps={.2f,.36f,.07f,.14f,.24f,.17f};
            for(int i=0;i<steps.Length;i++)
            {
                Sample(view,steps[i]);sample.Invoke(effect,null);
                var renderers=effect.GetComponentsInChildren<SpriteRenderer>();
                Assert.IsTrue(renderers.Any(r=>r.name=="victim-kill-prop"&&r.sprite!=null&&r.sprite.texture.width>4));
                Assert.AreEqual(1,renderers.Length,"Only the effect is created, never a copy of the defeated character.");
                Assert.IsFalse(view.Renderer.forceRenderingOff);
                if(i==0){Assert.IsFalse(view.DeathFinished);Assert.IsFalse(prop.enabled);}
                else if(i==1)
                {
                    Assert.IsFalse(view.DeathFinished);Assert.IsTrue(view.Renderer.enabled);
                    Assert.IsTrue(prop.enabled);Assert.Greater(prop.color.a,0);
                    Assert.LessOrEqual(prop.color.a+view.Renderer.color.a,1.001f,"Crossfade cannot double the silhouette.");
                }
                else {Assert.IsTrue(view.DeathFinished);Assert.IsFalse(view.Renderer.enabled);Assert.IsTrue(prop.enabled);}
                camera.Render();RenderTexture.active=texture;pixels.ReadPixels(new Rect(0,0,512,512),0,0);pixels.Apply();
                string path=System.IO.Path.Combine(folder,"kill-"+kind+"-"+i+".png");
                System.IO.File.WriteAllBytes(path,pixels.EncodeToPNG());TestContext.WriteLine(path);
            }
            Sample(view,.03f);sample.Invoke(effect,null);
            if(kind==CharacterSkinKillKind.NutcrackerHats)
            {
                Assert.IsTrue(prop.enabled);
                var resting=prop.transform.position;
                Sample(view,.72f);sample.Invoke(effect,null);
                Assert.AreEqual(resting,prop.transform.position);Assert.AreEqual(1f,prop.color.a,.001f);
                Sample(view,.16f);sample.Invoke(effect,null);
                Assert.That(prop.color.a,Is.InRange(.48f,.58f));
                Sample(view,.17f);sample.Invoke(effect,null);
            }
            Assert.IsFalse(prop.enabled);
            Assert.IsFalse(view.Renderer.forceRenderingOff);Assert.AreSame(initialMaterial,view.Renderer.sharedMaterial);
        }
        finally
        {
            RenderTexture.active=previous;camera.targetTexture=null;
            Object.DestroyImmediate(pixels);Object.DestroyImmediate(texture);
        }
    }

}
