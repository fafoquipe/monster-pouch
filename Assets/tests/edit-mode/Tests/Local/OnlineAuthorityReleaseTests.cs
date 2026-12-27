using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
namespace MonsterPouch.Tests {
public sealed class OnlineAuthorityReleaseTests {
 [Test]public void RealBuildProducesTheFrozenCanonicalCatalogue(){var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();try{var catalogue=OnlineAuthorityRelease.CreateCatalogue(config);Assert.AreEqual(45,catalogue.Units.Count);Assert.AreEqual(OnlineAuthorityRelease.CatalogueSha256,catalogue.Sha256);}finally{Object.DestroyImmediate(config);}}
#if !ERONYA_BOT_BETA
 [Test]public void Qa47TrainingCopyPreservesThePublishedRosterAndIndependentBalance()
 {
     var source=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
     MatchConfig opponent=null;
     try
     {
         Assert.AreEqual(OnlineAuthorityRelease.CatalogueSha256,OnlineAuthorityRelease.VerifyCatalogue(source));
         opponent=source.CreateRuntimeConfig();
         Assert.AreEqual(OnlineAuthorityRelease.CatalogueSha256,OnlineAuthorityRelease.VerifyCatalogue(source));
         Assert.AreNotSame(source.Units,opponent.Units);
         Assert.AreNotSame(source.Get("cael"),opponent.Get("cael"));
         Assert.AreEqual(source.Get("cael").Damage,opponent.Get("cael").Damage);
         opponent.Get("cael").Damage++;
         Assert.AreEqual(OnlineAuthorityRelease.CatalogueSha256,OnlineAuthorityRelease.VerifyCatalogue(source));
         source.OpeningAbilityWindowSeconds=0.75f;
         source.TeamWhelpLimit=4;source.ReturnSoldCopies=false;
         Object.DestroyImmediate(opponent);
         opponent=source.CreateRuntimeConfig();
         Assert.AreEqual(0.75f,opponent.OpeningAbilityWindowSeconds);
         Assert.AreEqual(4,opponent.TeamWhelpLimit);
         Assert.IsFalse(opponent.ReturnSoldCopies);
     }
     finally{if(opponent!=null)Object.DestroyImmediate(opponent);Object.DestroyImmediate(source);}
 }
#endif
 [Test]public void ModifiedConfigCannotBeAdmittedWithAConstantHash(){var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();try{config.Units[0].Damage++;Assert.Throws<System.InvalidOperationException>(()=>OnlineAuthorityRelease.VerifyCatalogue(config));}finally{Object.DestroyImmediate(config);}}
}}
