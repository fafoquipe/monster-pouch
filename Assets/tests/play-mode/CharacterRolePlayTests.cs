#if !ERONYA_BOT_BETA
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public sealed class CharacterRolePlayTests
{
    [Test] public void RolesStayInTheRosterAndHeroesShowTheirCombatUpgradeInTheReusedGauge()
    {
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        EconomyCharacterCatalog.Validate(config);
        var go=new GameObject("Pooled HUD",typeof(RectTransform));
        var actor=new GameObject("Actor").AddComponent<WhelpUnit>();
        var counts=new int[4];
        try
        {
            var hud=go.AddComponent<UnitVitalsUI>();
            Image reusedBadge=null;
            foreach(var def in config.Units)
            {
                var category=EconomyCharacterCatalog.CategoryOf(def);
                counts[(int)category]++;
                Assert.AreEqual(new[]{"ERONY DESBLOQUEADO","LÍDER DESBLOQUEADO","MASCOTA DESBLOQUEADA","MONSTER DESBLOQUEADO"}[(int)category],
                    CharacterUnlockFlourish.Heading(def,true),def.Id);
                Assert.AreEqual(new[]{"ERONY UNLOCKED","LEADER UNLOCKED","WHELP UNLOCKED","MONSTER UNLOCKED"}[(int)category],
                    CharacterUnlockFlourish.Heading(def,false),def.Id);
                bool wild=category==EconomyCharacterCategory.Whelp||category==EconomyCharacterCategory.Monster;
                bool hero=category==EconomyCharacterCategory.Leader||category==EconomyCharacterCategory.Monster;
                string source=wild?"anuik":FactionCollectionLayout.Leader(EconomyCharacterCatalog.FactionOf(def.Id));
                Assert.AreEqual(wild?"monsters":EconomyCharacterCatalog.FactionOf(def.Id),LeaderBadgeArtwork.FactionFor(def.Id),def.Id);
                var expected=LeaderBadgeArtwork.Get(source,hero);
                Assert.NotNull(expected,def.Id);
                Assert.AreNotSame(LeaderBadgeArtwork.Get(source,!hero),expected,def.Id);
                Assert.AreSame(expected,LeaderBadgeArtwork.RosterEmblem(def.Id,def.IsMonster),def.Id);
                Assert.AreEqual(category==EconomyCharacterCategory.Monster,CharacterUnlockFlourish.Supports(def),def.Id);
                var owned=new OwnedUnit(def);
                actor.Initialize(def.Id,BoardSide.Blue,UnitStats.FromDefinition(def,owned));
                hud.Refresh(actor,owned,0,BoardSide.Blue);
                var badge=go.transform.Find("Faction leader emblem")?.GetComponent<Image>();
                if(def.IsMonster)
                {
                    Assert.NotNull(badge,def.Id);Assert.IsTrue(badge.enabled,def.Id);
                    Assert.AreSame(LeaderBadgeArtwork.Get(def.Id,false),badge.sprite,def.Id);
                    Assert.IsFalse(badge.GetComponent<Outline>().enabled,def.Id);
                    Assert.IsFalse(badge.raycastTarget,def.Id);
                    if(reusedBadge!=null)Assert.AreSame(reusedBadge,badge,"Reuse the same Image across factions: "+def.Id);
                    reusedBadge=badge;
                }
                else Assert.IsTrue(badge==null||!badge.enabled,"No idol on an Erony or Whelp: "+def.Id);
                owned.Tricks[0]=true;
                typeof(OwnedUnit).GetProperty("UpgradePurchasedRound").SetValue(owned,1);
                actor.Initialize(def.Id,BoardSide.Red,UnitStats.FromDefinition(def,owned));
                hud.Refresh(actor,owned,0,BoardSide.Blue);
                if(def.IsMonster)
                {
                    Assert.AreSame(badge,go.transform.Find("Faction leader emblem").GetComponent<Image>(),def.Id);
                    Assert.IsTrue(badge.enabled,def.Id);
                    Assert.AreSame(LeaderBadgeArtwork.Get(def.Id,true),badge.sprite,def.Id);
                    Assert.IsTrue(badge.GetComponent<Outline>().enabled,def.Id);
                    Assert.AreEqual(-1,hud.BottomEdge,def.Id);
                    // Reusing an upgraded hero for a base hero must also remove the upgrade outline.
                    owned.Tricks[0]=false;
                    typeof(OwnedUnit).GetProperty("UpgradePurchasedRound").SetValue(owned,0);
                    hud.Refresh(actor,owned,0,BoardSide.Blue);
                    Assert.AreSame(LeaderBadgeArtwork.Get(def.Id,false),badge.sprite,def.Id);
                    Assert.IsFalse(badge.GetComponent<Outline>().enabled,def.Id);
                }
                else Assert.IsTrue(badge==null||!badge.enabled,"A Whelp upgrade only adds its existing stars: "+def.Id);
            }
            CollectionAssert.AreEqual(new[]{15,5,19,6},counts);
            Assert.IsNull(LeaderBadgeArtwork.RosterEmblem("missing",false));
            Assert.IsFalse(CharacterUnlockFlourish.Supports(null));
        }
        finally{Object.DestroyImmediate(actor.gameObject);Object.DestroyImmediate(go);}
    }
}
#endif
