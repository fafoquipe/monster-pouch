using MonsterPouch.Local;
using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Status;
using MonsterPouch.ServerParity;
using NUnit.Framework;
using UnityEngine;
namespace MonsterPouch.Tests {
public sealed class AuthorityCatalogueFingerprintTests {
 MatchConfig config;
 [SetUp]public void Setup(){config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();}
 [TearDown]public void Cleanup(){UnityEngine.Object.DestroyImmediate(config);}
 [Test]public void LiveCatalogueMatchesIndependentNativeAndDeployedHashes(){
  Assert.AreEqual(CanonicalGraph.Digest(ConfigData.Export(config)),EronyaCatalogueFingerprint.Config(config));
  Assert.AreEqual("6c890f0b87e42eba94192fd4bf9b70b94570a793d9331c520825f67914def8de",OnlineAuthorityRelease.VerifyCatalogue(config));
  var statuses=Resources.LoadAll<StatusEffectDefinition>("MonsterPouch/StatusEffects").OrderBy(s=>s.Id,StringComparer.Ordinal).ToArray();
  Assert.AreEqual(CanonicalGraph.Digest(statuses.Select(StatusData.Export).ToArray()),EronyaCatalogueFingerprint.Statuses(statuses));
  Assert.AreEqual("54f8c98bfdb0e2fd1750acd349b69bbb3dcfed29e33319f5a9fb926f455ec4dd",EronyaCatalogueFingerprint.Statuses(statuses));
 }
 [Test] public void MikoIsAuthenticatedAndUnknownOrDuplicateUnitsFailClosed(){
  var full=config.Units;
  var remote=OnlineAuthorityRelease.CreateCatalogue(config);
  Assert.AreEqual(45,full.Length);
  Assert.That(full.Single(x=>x.Id=="miko").IsMonster,Is.False);
  var entry=remote.Units.Single(x=>x.Id=="miko");
  Assert.False(entry.IsMonster);Assert.AreEqual(45,remote.Units.Count);
  CollectionAssert.AreEqual(new[]{"miko-branch-rhythm","miko-long-vines","miko-victory-shell"},entry.AbilityIds);
  Assert.AreSame(full,config.Units);Assert.AreEqual(remote.Sha256,EronyaCatalogueFingerprint.Config(config));
  var miko=full.Single(x=>x.Id=="miko");
  miko.Id="unknown";Assert.Throws<InvalidOperationException>(()=>OnlineAuthorityRelease.VerifyCatalogue(config));
  miko.Id="miko";config.Units=full.Concat(new[]{miko}).ToArray();
  Assert.Throws<InvalidOperationException>(()=>OnlineAuthorityRelease.VerifyCatalogue(config));
  config.Units=full;config.Get("bugui").Damage++;
  Assert.Throws<InvalidOperationException>(()=>OnlineAuthorityRelease.VerifyCatalogue(config));
 }
 [TestCase("damage")][TestCase("interval")][TestCase("income")][TestCase("presentation")][TestCase("ability")]
 public void ModifiedGameplayCannotReuseTheFrozenCatalogueFingerprint(string field){
  string before=EronyaCatalogueFingerprint.Config(config);
  switch(field){case "damage":config.Units[0].Damage++;break;case "interval":config.Units[0].AttackInterval+=.01f;break;case "income":config.RoundIncome[0]++;break;case "presentation":config.RoundUI.nextRoundStartDelay+=.01f;break;case "ability":config.Units[0].BaseAbility.Name+="changed";break;}
  string after=EronyaCatalogueFingerprint.Config(config);Assert.AreNotEqual(before,after);Assert.AreEqual(CanonicalGraph.Digest(ConfigData.Export(config)),after);
 }
 [Test]public void PreservesExistingGraphReferenceIdentity(){config.Units[1]=config.Units[0];Assert.AreEqual(CanonicalGraph.Digest(ConfigData.Export(config)),EronyaCatalogueFingerprint.Config(config));}
}}
