using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Progression;
using MonsterPouch.Local.Accounts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
namespace MonsterPouch.Local.Tests
{
 public sealed class EronyaLegacyProposalBuilderTests
 {
  string root; MatchConfig config; OnlineCanonicalCatalogue canonical; LocalGuestProfile profile; byte[] archive;
  const string Ugs="FictionalLegacyUser", Pgs="fictional-pgs-123";
  const string CatalogueJson = @"{""schema"":1,""catalogueSha256"":""bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399"",""mechanicsVersion"":""eronya-20261203-shared-combat-math-1.17"",""abilitySignature"":""8c061edd151d440722eedd2da32c4ca0d77a1af7093eae108a58774ff38bf941"",""selectionLimit"":7,""units"":[{""id"":""aky"",""isMonster"":false,""abilityIds"":[""aky-drain-heal"",""aky-opening-flight"",""aky-sweep""]},{""id"":""alboguera"",""isMonster"":false,""abilityIds"":[""alboguera-armonia-protectora"",""alboguera-final-sostenido"",""alboguera-tempo-vivo""]},{""id"":""alveyr"",""isMonster"":true,""abilityIds"":[""alveyr-circulo-de-calma"",""alveyr-paso-de-nube"",""alveyr-viento-disciplinado""]},{""id"":""antidota"",""isMonster"":false,""abilityIds"":[""antidota-ciclo-fertil"",""antidota-floracion"",""antidota-raiz-nutritiva""]},{""id"":""anuik"",""isMonster"":true,""abilityIds"":[""anuik-bounce"",""anuik-revive-impact"",""anuik-second-revive""]},{""id"":""arboreo"",""isMonster"":false,""abilityIds"":[""arboreo-bosque-cerrado"",""arboreo-corazon-ancestral"",""arboreo-corteza-renovada""]},{""id"":""atong"",""isMonster"":false,""abilityIds"":[""atong-always-critical"",""atong-control-immunity"",""atong-critical-damage""]},{""id"":""atori"",""isMonster"":false,""abilityIds"":[""atori-hard-head"",""atori-hunt-speed"",""atori-kill-heal""]},{""id"":""blotan"",""isMonster"":false,""abilityIds"":[""blotan-fast-income"",""blotan-health"",""blotan-steal""]},{""id"":""bugaloo"",""isMonster"":true,""abilityIds"":[""bugaloo-healing"",""bugaloo-protection"",""bugaloo-revenge""]},{""id"":""bugui"",""isMonster"":false,""abilityIds"":[""bugui-kill-power"",""bugui-unlimited-range"",""bugui-unlimited-stacks""]},{""id"":""cael"",""isMonster"":true,""abilityIds"":[""cael-hojas-tenaces"",""cael-mandato-de-raiz-madre"",""cael-savia-dorada""]},{""id"":""canonero-del-orvek"",""isMonster"":false,""abilityIds"":[""canonero-del-orvek-ascuas-persistentes"",""canonero-del-orvek-carga-fundida"",""canonero-del-orvek-horno-abierto""]},{""id"":""dagata"",""isMonster"":false,""abilityIds"":[""dagata-caza-de-brasas"",""dagata-hoja-oculta"",""dagata-humo-protector""]},{""id"":""drayven"",""isMonster"":true,""abilityIds"":[""drayven-escarcha-del-puerto"",""drayven-juramento-de-skeldris"",""drayven-mar-obediente""]},{""id"":""flo"",""isMonster"":false,""abilityIds"":[""flo-flower-heal"",""flo-flower-invulnerability"",""flo-full-energy""]},{""id"":""gochan"",""isMonster"":false,""abilityIds"":[""gochan-anti-heal"",""gochan-burn"",""gochan-expanded-seal""]},{""id"":""golem-tectonico"",""isMonster"":false,""abilityIds"":[""golem-tectonico-amparo"",""golem-tectonico-escudo-reforzado"",""golem-tectonico-relevo-de-guardia""]},{""id"":""guarda-veterano"",""isMonster"":false,""abilityIds"":[""guarda-veterano-corteza-compartida"",""guarda-veterano-vinculo-profundo"",""guarda-veterano-zarza-despierta""]},{""id"":""hymay"",""isMonster"":false,""abilityIds"":[""hymay-backstep"",""hymay-focus"",""hymay-weakness""]},{""id"":""jabalinero"",""isMonster"":false,""abilityIds"":[""jabalinero-cienaga-cerrada"",""jabalinero-red-lastrada"",""jabalinero-veneno-maduro""]},{""id"":""jazar"",""isMonster"":false,""abilityIds"":[""jazar-cross"",""jazar-front-row"",""jazar-intense-radiation""]},{""id"":""kayon"",""isMonster"":false,""abilityIds"":[""kayon-double-summon"",""kayon-dummy-health"",""kayon-dummy-legacy""]},{""id"":""kazuru"",""isMonster"":true,""abilityIds"":[""kazuru-last-halo"",""kazuru-renewal"",""kazuru-ring-throw""]},{""id"":""korran"",""isMonster"":true,""abilityIds"":[""korran-el-hogar-resiste"",""korran-mandato-firme"",""korran-raiz-de-piedra""]},{""id"":""la-minera"",""isMonster"":false,""abilityIds"":[""la-minera-derrumbe"",""la-minera-recuperacion-de-veta"",""la-minera-veta-expuesta""]},{""id"":""legionario"",""isMonster"":false,""abilityIds"":[""legionario-acero-vivo"",""legionario-fuego-interior"",""legionario-segunda-marcha""]},{""id"":""maestro-de-las-mareas"",""isMonster"":false,""abilityIds"":[""maestro-de-las-mareas-luz-sobre-el-agua"",""maestro-de-las-mareas-manto-lunar"",""maestro-de-las-mareas-marea-compartida""]},{""id"":""martio"",""isMonster"":false,""abilityIds"":[""martio-explosion"",""martio-moons"",""martio-piercing""]},{""id"":""palista"",""isMonster"":false,""abilityIds"":[""palista-aire-cortante"",""palista-palma-firme"",""palista-paso-ligero""]},{""id"":""pokrak"",""isMonster"":false,""abilityIds"":[""pokrak-long-bubbles"",""pokrak-strong-bubbles"",""pokrak-wide-bubbles""]},{""id"":""popow"",""isMonster"":true,""abilityIds"":[""popow-dash-charge"",""popow-dash-stun"",""popow-sweep""]},{""id"":""protectora-del-mausoleo"",""isMonster"":false,""abilityIds"":[""protectora-del-mausoleo-memoria-compartida"",""protectora-del-mausoleo-nombre-protegido"",""protectora-del-mausoleo-ultima-inscripcion""]},{""id"":""rosie"",""isMonster"":false,""abilityIds"":[""rosie-control-immunity"",""rosie-haste"",""rosie-shield""]},{""id"":""sepora"",""isMonster"":true,""abilityIds"":[""sepora-kill-power"",""sepora-multishot"",""sepora-stealth""]},{""id"":""serya"",""isMonster"":true,""abilityIds"":[""serya-combustion"",""serya-conquista"",""serya-frente-abrasador""]},{""id"":""stein"",""isMonster"":false,""abilityIds"":[""stein-energy-gift"",""stein-long-stun"",""stein-triple""]},{""id"":""suki"",""isMonster"":false,""abilityIds"":[""suki-extra-shield"",""suki-opening-shield"",""suki-shield-energy""]},{""id"":""tauris"",""isMonster"":true,""abilityIds"":[""tauris-hunger"",""tauris-mark"",""tauris-sweep""]},{""id"":""titanica"",""isMonster"":false,""abilityIds"":[""titanica-ancla-profunda"",""titanica-frente-helado"",""titanica-hielo-grueso""]},{""id"":""tokoro"",""isMonster"":false,""abilityIds"":[""tokoro-ice-cream"",""tokoro-sleep"",""tokoro-stun-heal""]},{""id"":""trimol"",""isMonster"":false,""abilityIds"":[""trimol-brutal-boulder"",""trimol-infinite-boulder"",""trimol-opening-boulder""]},{""id"":""tsu"",""isMonster"":false,""abilityIds"":[""tsu-chocolate"",""tsu-colored-gum"",""tsu-death-trap""]},{""id"":""zephalontropo"",""isMonster"":false,""abilityIds"":[""zephalontropo-camara-de-precision"",""zephalontropo-carga-expandida"",""zephalontropo-onda-de-choque""]}]}";
  [SetUp] public void SetUp()
  {
   root=Path.Combine(Path.GetTempPath(),"eronya-legacy-test-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
   var c=JObject.Parse(CatalogueJson); var units=((JArray)c["units"]).Cast<JObject>().ToArray();
   canonical=new OnlineCanonicalCatalogue((string)c["catalogueSha256"],units.Select(u=>new OnlineCanonicalUnit((string)u["id"],(bool)u["isMonster"],((JArray)u["abilityIds"]).Values<string>())));
   config=ScriptableObject.CreateInstance<MatchConfig>();
   config.Units=units.Select(u=>new UnitDefinition {Id=(string)u["id"],IsMonster=(bool)u["isMonster"],Tricks=((JArray)u["abilityIds"]).Values<string>().Select(id=>new TrickDefinition{Id=id}).ToArray()}).ToArray();
   var store=new LocalGuestProfileStore(Path.Combine(root,"GuestProfile")); profile=store.OpenOrCreate(false);
   Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(config,"cael"));
   Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("fixture-earned-earth","fixture-recognition-review",PermanentCurrency.Earthcoins,123).Status);
   Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("fixture-earned-sun","fixture-recognition-review",PermanentCurrency.Suncoins,87).Status);
   profile=store.Reload();
   var request=new GuestMatchVictoryRequest{ProfileId=profile.ProfileId,MatchId="a123456789012345678901234567890a",SourceModeId="bot",TrophyPolicyId=GuestTrophyLadder.BotPolicyId,PlayerWins=3,OpponentWins=1};
   Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(request).Status);
   Assert.AreEqual(GuestVendingStatus.Committed,store.RetryMatchVictoryRewards(profile.ProfileId).Status); profile=store.Reload();
   var progress=new PlayerProgress{Level=12,Experience=99};progress.Unlocks.AddRange(new[]{"road:old-unlock","map.fixture"});progress.CompletedMatches.AddRange(new[]{"match:old-2","match:old-1"});
   new LocalProgressStore(Path.Combine(root,"PlayerProgress")).LoadOrImport(progress.Serialize());
   var decks=new LocalDeckStore(Path.Combine(root,"PlayerDecks"));decks.LoadOrImport(null,config,"cael",StarterRoster.QuickWhelps);
   Assert.AreEqual(LocalDeckStore.StarterApplyResult.Applied,decks.ApplyStarterSelection(profile.ProfileId,profile.Starter,0,config));
   var library=decks.LoadOrImport(null,config,null,Array.Empty<string>());Array.Reverse(library.Decks[0].Whelps,0,2);
   Assert.AreEqual(LocalDeckStore.SaveResult.Saved,decks.Save(library,decks.Revision,config,profile.GetAvailableWhelpIds(config),profile.ProfileId,profile.GetOwnedCharacterIds().Where(id=>config.Get(id).IsMonster)));
   archive=EronyaGoogleLocalSaves.Capture(root,Ugs,Pgs,config,key=>key=="monster-pouch.player-name"?"Fictional player":null).Encode();
  }
  [TearDown] public void TearDown(){if(root!=null&&Directory.Exists(root))Directory.Delete(root,true);if(config!=null)UnityEngine.Object.DestroyImmediate(config);}
  EronyaLegacyProposal Build(byte[] bytes=null,string ugs=Ugs,string pgs=Pgs)=>EronyaLegacyProposalBuilder.Build(bytes??archive,ugs,pgs,config,canonical);
  EronyaGoogleBackup Backup()=>EronyaGoogleBackup.Decode(archive,Ugs,Pgs);
  byte[] Edit(string path,Action<JObject> edit)
  {var b=Backup();var f=b.Files.Single(x=>x.Path==path);var e=JObject.Parse(f.Text);var payload=JObject.Parse((string)e["Payload"]);edit(payload);e["Payload"]=payload.ToString(Formatting.None);e["Sha256"]=EronyaGoogleBackup.Hash((string)e["Payload"]);f.Text=e.ToString(Formatting.None);f.Sha256=EronyaGoogleBackup.Hash(f.Text);return b.Encode();}
  [Test] public void ExactPrivateProposalPreservesArchiveBalancesInventoryAndHistory()
  {
   var original=(byte[])archive.Clone();var files=Directory.GetFiles(root,"*",SearchOption.AllDirectories).ToDictionary(x=>x,File.ReadAllBytes);
   var built=Build();var p=JObject.Parse(built.ProposalJson);var b=(JObject)p["baseline"];
   CollectionAssert.AreEquivalent(new[]{"schema","source","userId","profileId","sourceRevision","archiveSha256","archiveBytes","catalogueSha256","baseline"},p.Properties().Select(x=>x.Name));
   Assert.AreEqual("ugs:"+Ugs,(string)p["userId"]);Assert.AreEqual(profile.ProfileId,(string)p["profileId"]);Assert.AreEqual(profile.Revision,(long)p["sourceRevision"]);
   Assert.AreEqual(5,(long)b["trophies"]);Assert.AreEqual(5,(long)b["highestTrophies"]);
   Assert.AreEqual(profile.FreeBalance(PermanentCurrency.Earthcoins),(long)b["earthkens"]);Assert.AreEqual(profile.FreeBalance(PermanentCurrency.Suncoins),(long)b["sunkens"]);Assert.AreEqual(profile.FreeBalance(PermanentCurrency.Saturncoins),(long)b["earnedSaturnkens"]);
   Assert.AreEqual(12,(int)b["progress"]["level"]);Assert.AreEqual(99,(int)b["progress"]["experience"]);
   CollectionAssert.AreEqual(new[]{"match:old-2","match:old-1"},((JArray)b["progress"]["completedMatches"]).Values<string>());
   CollectionAssert.AreEqual(new[]{"road:old-unlock","map.fixture"},((JArray)b["progress"]["unlocks"]).Values<string>());
   CollectionAssert.AreEqual(new[]{"arboreo","cael","guarda-veterano"},((JArray)b["inventory"]["characterIds"]).Values<string>());Assert.IsFalse((bool)b["inventory"]["abilityAccess"]["unrestricted"]);
   Assert.AreEqual(3,((JArray)b["inventory"]["abilityAccess"]["entries"]).Count);Assert.AreEqual(9,((JArray)b["inventory"]["abilityAccess"]["entries"]).Sum(x=>((JArray)x["abilityIds"]).Count));
   CollectionAssert.AreEqual(original,built.CopyOriginalArchive());CollectionAssert.AreEqual(original,archive);
   var copy=built.CopyOriginalArchive();copy[0]^=1;CollectionAssert.AreEqual(original,built.CopyOriginalArchive());
   foreach(var f in files)CollectionAssert.AreEqual(f.Value,File.ReadAllBytes(f.Key));
   var review=JObject.Parse(built.ReviewJson);Assert.AreEqual(2,(long)review["sourceDeckRevision"]);
   CollectionAssert.AreEqual(new[]{"guarda-veterano","arboreo"},((JArray)review["originalDecks"]["Decks"][0]["Whelps"]).Values<string>().Take(2));
   Assert.AreEqual(Backup().Files.Single(x=>x.Path=="GuestProfile/guest-profile.json").Text,(string)review["originalBackup"]["Files"][0]["Text"]);
   var second=Build();Assert.AreEqual(built.ProposalJson,second.ProposalJson);Assert.AreEqual(built.ProposalSha256,second.ProposalSha256);
   string output=Environment.GetEnvironmentVariable("ERONYA_LEGACY_FIXTURE_OUTPUT");if(!string.IsNullOrEmpty(output)){Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"proposal.json"),built.ProposalJson);File.WriteAllText(Path.Combine(output,"review.json"),built.ReviewJson);File.WriteAllText(Path.Combine(output,"proposal.sha256"),built.ProposalSha256);File.WriteAllBytes(Path.Combine(output,"fictional-original-backup.json"),built.CopyOriginalArchive());}
  }
  [Test] public void V2PreservesCompleteRecordsSelectionsAndOriginalWithoutChangingV1()
  {
   var built=EronyaLegacyProposalBuilder.BuildV2(archive,Ugs,Pgs,config,canonical);var p=JObject.Parse(built.ProposalJson);var state=p["legacyState"];
   Assert.AreEqual(2,(int)p["schema"]);Assert.AreEqual(1,(int)JObject.Parse(Build().ProposalJson)["schema"]);
   CollectionAssert.AreEquivalent(new[]{"schema","guest","dailyGifts","progressRecord","deckRecord","preferences"},((JObject)state).Properties().Select(x=>x.Name));
   var backup=Backup();JObject Record(string path)=>JObject.Parse((string)JObject.Parse(backup.Files.Single(x=>x.Path==path).Text)["Payload"]);
   Assert.IsTrue(JToken.DeepEquals(Record("PlayerDecks/decks.json"),state["deckRecord"]));
   Assert.IsTrue(JToken.DeepEquals(Record("PlayerProgress/progress.json"),state["progressRecord"]));
   Assert.AreEqual(profile.WalletEvents.Count,((JArray)state["guest"]["WalletEvents"]).Count);
   Assert.AreEqual(backup.Preferences[0].Value,(string)state["preferences"][0]["Value"]);CollectionAssert.AreEqual(archive,built.CopyOriginalArchive());
   var second=EronyaLegacyProposalBuilder.BuildV2(archive,Ugs,Pgs,config,canonical);Assert.AreEqual(built.ProposalSha256,second.ProposalSha256);
   string output=Environment.GetEnvironmentVariable("ERONYA_LEGACY_FIXTURE_OUTPUT");
   if(!string.IsNullOrEmpty(output)){Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"proposal-v2.json"),built.ProposalJson);File.WriteAllText(Path.Combine(output,"proposal-v2.sha256"),built.ProposalSha256);File.WriteAllBytes(Path.Combine(output,"fictional-v2-original-backup.json"),built.CopyOriginalArchive());}
  }
  [Test] public void V2PreservesAllSixTickFieldsFromARealChallengeWithoutFloatingPointRounding()
  {
   var store=new LocalGuestProfileStore(Path.Combine(root,"GuestProfile"));
   var now=BoliviaCalendar.MidnightUtc(ScheduledChallenge.FirstDay).AddHours(1).AddTicks(123);
   string cycle=ScheduledChallenge.At(now).Id,entry="legacy-precision-entry";
   Assert.AreEqual(GuestChallengeStatus.Applied,store.EnsureInitialChallengeEntry(profile.ProfileId,cycle,entry,now).Status);
   for(int i=0;i<3;i++)
   {
    now=now.AddSeconds(3);
    Assert.AreEqual(GuestChallengeStatus.Applied,store.RecordLocalChallengeResult(profile.ProfileId,cycle,entry,"legacy-loss-"+i,now.AddSeconds(-2),now.AddSeconds(-1),false,now).Status);
   }
   Assert.AreEqual(GuestChallengeStatus.AdPrepared,store.PrepareChallengeRestartAd(profile.ProfileId,cycle,entry,"legacy-prepared-ad",now).Status);
   var complete=EronyaGoogleLocalSaves.Capture(root,Ugs,Pgs,config,key=>null).Encode();
   var before=EronyaGoogleBackup.Decode(complete,Ugs,Pgs);
   var original=JObject.Parse((string)JObject.Parse(before.Files.Single(f=>f.Path=="GuestProfile/guest-profile.json").Text)["Payload"]);
   var built=EronyaLegacyProposalBuilder.BuildV2(complete,Ugs,Pgs,config,canonical);
   var proposal=JObject.Parse(built.ProposalJson);var guest=proposal["legacyState"]["guest"];
   var fields=new[]{"StartsUtcTicks","LastMutationUtcTicks","EnteredUtcTicks","StartedUtcTicks","CompletedUtcTicks","PreparedUtcTicks"};
   var ticks=original.Descendants().OfType<JProperty>().Where(p=>fields.Contains(p.Name)).ToArray();
   CollectionAssert.AreEquivalent(fields,ticks.Select(p=>p.Name).Distinct());
   Assert.IsTrue(ticks.Any(p=>(long)p.Value>9007199254740991L));
   foreach(var tick in ticks)
   {
    var copied=guest.SelectToken(tick.Path);Assert.AreEqual(JTokenType.String,copied.Type,tick.Path);
    Assert.AreEqual(((long)tick.Value).ToString(System.Globalization.CultureInfo.InvariantCulture),(string)copied,tick.Path);
   }
   Assert.AreEqual(3,((JArray)guest["Challenges"][0]["Progress"]["Attempts"][0]["Matches"]).Count);
   CollectionAssert.AreEqual(complete,built.CopyOriginalArchive());
   string output=Environment.GetEnvironmentVariable("ERONYA_LEGACY_FIXTURE_OUTPUT");
   if(!string.IsNullOrEmpty(output)){Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"proposal-v2-precision.json"),built.ProposalJson);File.WriteAllBytes(Path.Combine(output,"fictional-v2-precision-original-backup.json"),built.CopyOriginalArchive());}
  }
  [Test] public void V2CanonicalBytesMatchSharedVectorsAndExportForNode()
  {
   var jsons=new[]{"null","true","false","0","0.0","-0.0","1","1.0","0.1","1e-7","1e-300","\"Aé😀\\ud800X\\udc00\"","[1,\"1\",true,null]","{\"z\":true,\"a\":null}","{\"a\":null,\"z\":true}","{\"2\":false,\"10\":true}","{\"\":null,\"😀\":true}"};
   var bodies=new[]{"6e","74","66","640000000000000000","640000000000000000","640000000000000000","643ff0000000000000","643ff0000000000000","643fb999999999999a","643e7ad7f29abcaf48","6401a56e1fc2f8f359","7300000007004100e9d83dde00d8000058dc00","6100000004643ff000000000000073000000010031746e","6f00000002730000000100616e7300000001007a74","6f00000002730000000100616e7300000001007a74","6f00000002730000000200310030747300000001003266","6f000000027300000002d83dde00747300000001e0006e"};
   var labels=new[]{"null","true","false","zero-int","zero-double","negative-zero","one-int","one-double","fraction","small-exponent","tiny-exponent","unicode-units","ordered-array","keys-first","keys-permuted","numeric-keys","utf16-keys"};
   var exported=new JArray();string prefix=BitConverter.ToString(Encoding.ASCII.GetBytes("eronya-legacy-proposal-v2\n")).Replace("-","").ToLowerInvariant();
   for(int i=0;i<jsons.Length;i++)
   {
    JToken token=labels[i]=="unicode-units"?new JValue("A\u00e9\ud83d\ude00\ud800X\udc00"):JToken.Parse(jsons[i]);
    var bytes=EronyaLegacyProposalCanonicalV2.Encode(token);string hex=BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
    Assert.AreEqual(prefix+bodies[i],hex,labels[i]);
    exported.Add(new JObject{["label"]=labels[i],["json"]=jsons[i],["canonicalHex"]=hex,["sha256"]=EronyaLegacyProposalCanonicalV2.Hash(token)});
   }
   foreach(JToken invalid in new JToken[]{new JValue(double.NaN),new JValue(double.PositiveInfinity),new JValue(double.NegativeInfinity),new JValue(9007199254740992L),new JValue(-9007199254740992L),new JValue(9007199254740992d),new JValue(DateTime.UtcNow),new JRaw("0")})
    Assert.Throws<InvalidDataException>(()=>EronyaLegacyProposalCanonicalV2.Encode(invalid));
   Assert.AreNotEqual(EronyaLegacyProposalCanonicalV2.Hash(new JValue("\ud800")),EronyaLegacyProposalCanonicalV2.Hash(new JValue("\ufffd")));
   Assert.AreNotEqual(EronyaLegacyProposalCanonicalV2.Hash(new JValue("\udc00")),EronyaLegacyProposalCanonicalV2.Hash(new JValue("\ufffd")));
   string output=Environment.GetEnvironmentVariable("ERONYA_LEGACY_FIXTURE_OUTPUT");
   if(!string.IsNullOrEmpty(output)){Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"canonical-v2-vectors.json"),JsonConvert.SerializeObject(exported,Formatting.Indented,new JsonSerializerSettings{StringEscapeHandling=StringEscapeHandling.EscapeNonAscii}));}
  }
  [Test] public void V2RealHistoricalMachineFromNativePolicyReplaysInStoreAndExportsIntegralDoubles()
  {
   var rewards=new[]{new MachineReward{RewardId="character",Kind=MachineRewardKind.Character,AbilityId=""}}
    .Concat(config.Get("flo").Tricks.Select((t,i)=>new MachineReward{RewardId="ability-"+i,Kind=MachineRewardKind.Ability,AbilityId=t.Id}))
    .Concat(Enumerable.Range(0,10).Select(i=>new MachineReward{RewardId="resource-"+i,Kind=MachineRewardKind.Resource,AbilityId=""})).ToArray();
   // Existing native machine policy/engine contracts, with an entirely synthetic binding.
   // No resource loader is needed by the root's native harness or by the Unity test.
   var machine=new PlayerMachineConfiguration{ApprovalId="historical-tests-only",EnabledForLocalPlay=true,
    Cost=new PlayerMachineAmount{Currency=PermanentCurrency.Earthcoins,Amount=1},
    Definition=new MachineDefinition{MachineId="fictional-native-machine",CharacterId="flo",CatalogVersion=1,Rewards=rewards},
    Policy=new MachinePolicy{PolicyId="fictional-native-policy",Version=1,CharacterChanceByDraw=new[]{.01,.01,.01,.01,.01,.02,.04,.08,.20,1d},
     RewardWeights=rewards.Where(r=>r.Kind!=MachineRewardKind.Character).Select(r=>new MachineWeight{RewardId=r.RewardId,Weight=1d}).ToArray()},
    Packages=Enumerable.Range(0,10).Select(i=>new PlayerMachinePackage{RewardId="resource-"+i,Amounts=new[]{new PlayerMachineAmount{Currency=PermanentCurrency.Earthcoins,Amount=i+1}}}).ToArray()};
   machine.Validate(config);
   Assert.IsTrue(machine.Policy.RewardWeights.All(w=>w.Weight==1d));Assert.AreEqual(1d,machine.Policy.CharacterChanceByDraw.Last());
   var engine=MachineDrawEngine.Prepare(machine.Definition,machine.Policy);
   var request=new MachineDrawRequest{RequestId="fixture-historical-machine-draw",MachineId=machine.Definition.MachineId,CatalogVersion=1,ExpectedRevision=0};
   var ownership=new MachineOwnership{CharacterOwned=false};var draw=engine.TryDraw(engine.CreateState(),ownership,request,0);
   Assert.AreEqual(MachineStatus.Drawn,draw.Status);
   var store=new LocalGuestProfileStore(Path.Combine(root,"GuestProfile"));var historical=store.Reload();
   string stamp=DateTime.UtcNow.ToString("O");
   // Current machines are retired. Seed only a synthetic historical save through the
   // same private Save seam used by existing migration tests, then replay the public API.
   historical.VendingMachines.Add(new GuestVendingMachine{Configuration=machine,State=draw.State});
   historical.WalletEvents.Add(new GuestWalletEvent{Id=request.RequestId,SourceId=machine.ApprovalId,TimestampUtc=stamp,Kind=GuestWalletEventKind.MachineDraw,
    MachineId=request.MachineId,Draw=draw.Receipt,OwnershipBefore=ownership,Amounts=LocalGuestProfile.VendingAmounts(machine,machine.Definition.Rewards.Single(r=>r.Kind==MachineRewardKind.Character))});
   historical.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt{ReceiptId=LocalGuestProfile.VendingUnlockId(request.RequestId),CharacterId="flo",TimestampUtc=stamp,Source=GuestUnlockSource.Machine});
   historical.Revision++;historical.Validate();
   typeof(LocalGuestProfileStore).GetMethod("Save",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(store,new object[]{historical});
   var files=Directory.GetFiles(root,"*",SearchOption.AllDirectories).ToDictionary(x=>x,File.ReadAllBytes);
   var replay=store.DrawMachine(config,machine,request);Assert.AreEqual(GuestVendingStatus.AlreadyApplied,replay.Status);
   Assert.AreEqual(JsonUtility.ToJson(draw.Receipt),JsonUtility.ToJson(replay.Receipt.Draw));
   var complete=EronyaGoogleLocalSaves.Capture(root,Ugs,Pgs,config,key=>null).Encode();
   var built=EronyaLegacyProposalBuilder.BuildV2(complete,Ugs,Pgs,config,canonical);
   JObject p;using(var reader=new JsonTextReader(new StringReader(built.ProposalJson)){DateParseHandling=DateParseHandling.None})p=JObject.Load(reader);
   Assert.IsFalse(p.Descendants().Any(v=>v.Type==JTokenType.Date),"JSON timestamps remain exact strings");
   Assert.AreEqual(stamp,(string)p["legacyState"]["guest"]["WalletEvents"].Last["TimestampUtc"]);
   var policy=p["legacyState"]["guest"]["VendingMachines"][0]["Configuration"]["Policy"];
   Assert.IsTrue(((JArray)policy["RewardWeights"]).All(w=>w["Weight"].Type==JTokenType.Float&&(double)w["Weight"]==1d));
   Assert.AreEqual(JTokenType.Float,policy["CharacterChanceByDraw"].Last.Type);Assert.AreEqual(1d,(double)policy["CharacterChanceByDraw"].Last);
   Assert.AreEqual(EronyaLegacyProposalCanonicalV2.Hash(p),built.ProposalSha256);CollectionAssert.AreEqual(complete,built.CopyOriginalArchive());
   foreach(var file in files)CollectionAssert.AreEqual(file.Value,File.ReadAllBytes(file.Key));
   string output=Environment.GetEnvironmentVariable("ERONYA_LEGACY_FIXTURE_OUTPUT");
   if(!string.IsNullOrEmpty(output))
   {
    Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"proposal-v2-machine.json"),built.ProposalJson);
    File.WriteAllText(Path.Combine(output,"proposal-v2-machine.sha256"),built.ProposalSha256);
    File.WriteAllBytes(Path.Combine(output,"proposal-v2-machine.canonical.bin"),EronyaLegacyProposalCanonicalV2.Encode(p));
    File.WriteAllBytes(Path.Combine(output,"fictional-v2-machine-original-backup.json"),built.CopyOriginalArchive());
   }
  }
  [TestCase("boolean")][TestCase("object")][TestCase("whelp-long")][TestCase("monster-long")]
  [TestCase("whelp-control")][TestCase("monster-control")][TestCase("array-2001")]
  public void V2RejectsUnreadableOriginalDeckMetadataWithoutTruncationOrRewriting(string fault)
  {
   var changed=Edit("PlayerDecks/decks.json",p=>{
    switch(fault){case "boolean":p["OriginalLegacyWhelps"]=new JArray(true);break;case "object":p["OriginalLegacyWhelps"]=new JArray(new JObject());break;
     case "whelp-long":p["OriginalLegacyWhelps"]=new JArray(new string('x',4097));break;case "monster-long":p["OriginalLegacyMonster"]=new string('x',4097);break;
     case "whelp-control":p["OriginalLegacyWhelps"]=new JArray("keep\u007fsource");break;case "monster-control":p["OriginalLegacyMonster"]="keep\u0001source";break;
     case "array-2001":p["OriginalLegacyWhelps"]=new JArray(Enumerable.Repeat("retained",2001));break;}
   });
   var original=(byte[])changed.Clone();var files=Directory.GetFiles(root,"*",SearchOption.AllDirectories).ToDictionary(x=>x,File.ReadAllBytes);
   var failure=Assert.Throws<InvalidDataException>(()=>EronyaLegacyProposalBuilder.BuildV2(changed,Ugs,Pgs,config,canonical));
   StringAssert.Contains("invalid-legacy-original-deck-metadata",failure.Message);
   var retained=EronyaLegacyExportStore.PrepareV2(Path.Combine(root,"RejectedExports"),changed,Ugs,Pgs,config,canonical);
   Assert.IsFalse(retained.ProposalReady);CollectionAssert.AreEqual(original,File.ReadAllBytes(Path.Combine(retained.Directory,"original-backup.json")));
   Assert.IsFalse(File.Exists(Path.Combine(retained.Directory,"proposal-v2.json")));CollectionAssert.AreEqual(original,changed);
   foreach(var file in files)CollectionAssert.AreEqual(file.Value,File.ReadAllBytes(file.Key));
  }
  [TestCase(false)][TestCase(true)] public void V2OriginalDeckMetadataAllowsNativeNullsAndExactBounds(bool nullList)
  {
   var changed=Edit("PlayerDecks/decks.json",p=>{p["OriginalLegacyMonster"]=new string('m',4096);
    p["OriginalLegacyWhelps"]=nullList?JValue.CreateNull():(JToken)new JArray(new[]{JValue.CreateNull(),new JValue(new string('w',4096)),new JValue("\u0085")}.Concat(Enumerable.Range(0,1997).Select(_=>new JValue(""))));});
   var built=EronyaLegacyProposalBuilder.BuildV2(changed,Ugs,Pgs,config,canonical);CollectionAssert.AreEqual(changed,built.CopyOriginalArchive());
  }
  [TestCase("authoritative-catalogue-mismatch")][TestCase("authoritative-status-catalogue-mismatch")]
  public async Task OptionalCatalogueFailureStillSendsExactCapturedBackupToGoogle(string reason)
  {
   var files=Directory.GetFiles(root,"*",SearchOption.AllDirectories).ToDictionary(x=>x,File.ReadAllBytes);
   var games=new BackupGames();var accounts=new EronyaGoogleAccounts(games,new BackupIdentity(),new EronyaGoogleRecoveryStore(root),()=>true);
   int factoryCalls=0,failedCalls=0;bool preferenceRead=false;EronyaGoogleBackup captured=null;var expectedError=new InvalidOperationException(reason);
   string slot=await accounts.BackupAsync((ugs,pgs)=>captured=EronyaLegacyBackupPreparation.CaptureWithCatalogueFactory(root,Path.Combine(root,"OptionalExports"),ugs,pgs,config,
    ()=>{factoryCalls++;Assert.IsTrue(preferenceRead);throw expectedError;},key=>{preferenceRead=true;return key=="monster-pouch.player-name"?"Fictional player":null;},
    error=>{failedCalls++;Assert.AreSame(expectedError,error);}));
   Assert.AreEqual("fictional-new-slot",slot);Assert.AreEqual(1,factoryCalls);Assert.AreEqual(1,failedCalls);Assert.AreEqual(1,games.WriteCalls);
   CollectionAssert.AreEqual(captured.Encode(),games.Saved);var restored=EronyaGoogleBackup.Decode(games.Saved,Ugs,Pgs);
   Assert.AreEqual(profile.ProfileId,restored.LocalProfileId);Assert.AreEqual(3,restored.Files.Count);Assert.AreEqual("Fictional player",restored.Preferences.Single().Value);
   foreach(var file in restored.Files)Assert.AreEqual(File.ReadAllText(Path.Combine(root,file.Path)),file.Text);
   foreach(var file in files)CollectionAssert.AreEqual(file.Value,File.ReadAllBytes(file.Key));
  }
  [Test] public async Task OptionalCatalogueFactoryRunsOnceOnSuccessfulExport()
  {
   int calls=0,failures=0;var games=new BackupGames();var accounts=new EronyaGoogleAccounts(games,new BackupIdentity(),new EronyaGoogleRecoveryStore(root),()=>true);
   await accounts.BackupAsync((ugs,pgs)=>EronyaLegacyBackupPreparation.CaptureWithCatalogueFactory(root,Path.Combine(root,"FactoryExports"),ugs,pgs,config,()=>{calls++;return canonical;},key=>null,e=>failures++));
   Assert.AreEqual(1,calls);Assert.AreEqual(0,failures);Assert.AreEqual(1,games.WriteCalls);Assert.AreEqual(1,Directory.GetFiles(root,"proposal-v2.json",SearchOption.AllDirectories).Length);
  }
  [Test] public void InvalidLocalCaptureNeverEvaluatesOptionalCatalogueOrWritesGoogle()
  {
   File.WriteAllText(Path.Combine(root,"PlayerProgress","progress.json"),"invalid");int calls=0,failures=0;
   var games=new BackupGames();var accounts=new EronyaGoogleAccounts(games,new BackupIdentity(),new EronyaGoogleRecoveryStore(root),()=>true);
   Assert.CatchAsync(async()=>await accounts.BackupAsync((ugs,pgs)=>EronyaLegacyBackupPreparation.CaptureWithCatalogueFactory(root,Path.Combine(root,"InvalidExports"),ugs,pgs,config,
    ()=>{calls++;return canonical;},key=>null,e=>failures++)));
   Assert.AreEqual(0,calls);Assert.AreEqual(0,failures);Assert.AreEqual(0,games.WriteCalls);
  }
  static JObject UnicodeJson(string json)
  {using(var r=new JsonTextReader(new StringReader(json)){DateParseHandling=DateParseHandling.None})return JObject.Load(r);}
  // Escape every non-ASCII unit while writing the synthetic input. Never send an
  // isolated unit through Encoding.UTF8, and never reparse it with JsonTextReader.
  static string UnicodeText(JToken token)
  {using(var s=new StringWriter(System.Globalization.CultureInfo.InvariantCulture)){using(var w=new JsonTextWriter(s){StringEscapeHandling=StringEscapeHandling.EscapeNonAscii})token.WriteTo(w);return s.ToString();}}
  byte[] UnicodeArchive(string layer,string value)
  {
   var outer=UnicodeJson(Encoding.UTF8.GetString(archive));var backup=UnicodeJson((string)outer["Payload"]);
   void FileEdit(string path,Action<JObject> recordEdit,Action<JObject> envelopeEdit=null,Action<JObject> fileEdit=null)
   {
    var file=(JObject)backup["Files"].Single(f=>(string)f["Path"]==path);var envelope=UnicodeJson((string)file["Text"]);var record=UnicodeJson((string)envelope["Payload"]);
    recordEdit(record);envelope["Payload"]=UnicodeText(record);envelope["Sha256"]=EronyaGoogleBackup.Hash((string)envelope["Payload"]);envelopeEdit?.Invoke(envelope);
    file["Text"]=UnicodeText(envelope);file["Sha256"]=EronyaGoogleBackup.Hash((string)file["Text"]);fileEdit?.Invoke(file);
   }
   switch(layer)
   {
    case "outer-key":outer[value]=true;break;
    case "outer-value":outer["UnicodeProbe"]=value;break;
    case "backup-key":backup[value]=true;break;
    case "backup-value":backup["UnicodeProbe"]=value;break;
    case "preference":backup["Preferences"][0]["Value"]=value;break;
    case "preference-key":backup["Preferences"][0]["Key"]=value;break;
    case "file-key":FileEdit("PlayerDecks/decks.json",p=>{},null,p=>p[value]=true);break;
    case "envelope-key":FileEdit("PlayerDecks/decks.json",p=>{},p=>p[value]=true);break;
    case "guest":FileEdit("GuestProfile/guest-profile.json",p=>p["PouchRoomDay"]=value);break;
    case "guest-key":FileEdit("GuestProfile/guest-profile.json",p=>p[value]=true);break;
    case "deck":FileEdit("PlayerDecks/decks.json",p=>p["OriginalLegacyMonster"]=value);break;
    case "whelps":FileEdit("PlayerDecks/decks.json",p=>p["OriginalLegacyWhelps"]=new JArray(value));break;
    case "progress-record":FileEdit("PlayerProgress/progress.json",p=>p["OriginalLegacyJson"]=value);break;
    case "progress-json":case "progress-key":FileEdit("PlayerProgress/progress.json",p=>{var json=UnicodeJson((string)p["ProgressJson"]);json[layer=="progress-key"?value:"UnicodeProbe"]=layer=="progress-key"?(JToken)true:new JValue(value);p["ProgressJson"]=UnicodeText(json);});break;
    case "decks-json":case "decks-key":FileEdit("PlayerDecks/decks.json",p=>{var json=UnicodeJson((string)p["DecksJson"]);json[layer=="decks-key"?value:"UnicodeProbe"]=layer=="decks-key"?(JToken)true:new JValue(value);p["DecksJson"]=UnicodeText(json);});break;
    case "gift":case "gift-key":
     var gift=new JObject{{"Version",1},{"Kind","local-player-daily-gifts"},{"ProfileId",profile.ProfileId},{"Receipts",new JArray()}};
     gift[layer=="gift-key"?value:"UnicodeProbe"]=layer=="gift-key"?(JToken)true:new JValue(value);
     string payload=UnicodeText(gift),text=UnicodeText(new JObject{{"Version",1},{"Payload",payload},{"Sha256",EronyaGoogleBackup.Hash(payload)}});
     ((JArray)backup["Files"]).Add(new JObject{{"Path",EronyaGoogleBackup.GiftPath(profile.ProfileId)},{"Text",text},{"Sha256",EronyaGoogleBackup.Hash(text)}});break;
    case "valid":
     FileEdit("PlayerDecks/decks.json",p=>{p["OriginalLegacyMonster"]=value;p["OriginalLegacyWhelps"]=new JArray(JValue.CreateNull(),new JValue(value));});
     backup["Preferences"][0]["Value"]=value;break;
    default:throw new AssertionException(layer);
   }
   outer["Payload"]=UnicodeText(backup);outer["Sha256"]=EronyaGoogleBackup.Hash((string)outer["Payload"]);
   return Encoding.UTF8.GetBytes(UnicodeText(outer));
  }
  static void UnicodeChecksums(byte[] bytes)
  {
   var outer=OnlineAuthorityJson.Parse(new UTF8Encoding(false,true).GetString(bytes),EronyaGoogleBackup.MaxBytes,100000,64);
   Assert.AreEqual(EronyaGoogleBackup.Hash(outer.Get("Payload").String()),outer.Get("Sha256").String());
   var backup=OnlineAuthorityJson.Parse(outer.Get("Payload").String(),EronyaGoogleBackup.MaxBytes,100000,64);
   foreach(var file in backup.Get("Files").Array())
   {
    Assert.AreEqual(EronyaGoogleBackup.Hash(file.Get("Text").String()),file.Get("Sha256").String());
    var envelope=OnlineAuthorityJson.Parse(file.Get("Text").String(),EronyaGoogleBackup.MaxBytes,100000,64);
    Assert.AreEqual(EronyaGoogleBackup.Hash(envelope.Get("Payload").String()),envelope.Get("Sha256").String());
   }
  }
  [Test,Combinatorial]
  public void V2RejectsIsolatedUnicodeBeforeReplayAndPrepareRetainsOnlyExactOriginal(
   [Values("outer-key","outer-value","backup-key","backup-value","preference","file-key","envelope-key","guest","guest-key","deck","whelps","progress-record","progress-json","progress-key","decks-json","decks-key","gift","gift-key")]string layer,
   [Values("high","low","split")]string kind)
  {
   string value=kind=="high"?"\ud800":kind=="low"?"\udc00":"\ud800X\udc00";
   var changed=UnicodeArchive(layer,value);var original=(byte[])changed.Clone();UnicodeChecksums(changed);
   var files=Directory.GetFiles(root,"*",SearchOption.AllDirectories).ToDictionary(x=>x,File.ReadAllBytes);
   var failure=Assert.Throws<InvalidDataException>(()=>EronyaLegacyProposalBuilder.BuildV2(changed,Ugs,Pgs,config,canonical));
   Assert.AreEqual("invalid-legacy-unicode",failure.Message);
   var retained=EronyaLegacyExportStore.PrepareV2(Path.Combine(root,"UnicodeRejected"),changed,Ugs,Pgs,config,canonical);
   Assert.IsFalse(retained.ProposalReady);CollectionAssert.AreEqual(original,File.ReadAllBytes(Path.Combine(retained.Directory,"original-backup.json")));
   CollectionAssert.AreEquivalent(new[]{"original-backup.json","archive-sha256.txt"},Directory.GetFiles(retained.Directory).Select(Path.GetFileName));
   var again=EronyaLegacyExportStore.PrepareV2(Path.Combine(root,"UnicodeRejected"),changed,Ugs,Pgs,config,canonical);Assert.IsFalse(again.ProposalReady);
   CollectionAssert.AreEqual(original,changed);foreach(var file in files)CollectionAssert.AreEqual(file.Value,File.ReadAllBytes(file.Key));
  }
  [TestCase("high")][TestCase("low")][TestCase("split")]
  public void InvalidPreferenceNamesFailFormatInspectionWithoutCreatingArtifacts(string kind)
  {
   // Keys are a fixed ASCII allowlist. These archives violate the backup format
   // before the proposal-only Unicode gate, so inspection must not retain them.
   string value=kind=="high"?"\ud800":kind=="low"?"\udc00":"\ud800X\udc00";
   var changed=UnicodeArchive("preference-key",value);var original=(byte[])changed.Clone();UnicodeChecksums(changed);
   var files=Directory.GetFiles(root,"*",SearchOption.AllDirectories).ToDictionary(x=>x,File.ReadAllBytes);
   var buildFailure=Assert.Throws<InvalidDataException>(()=>EronyaLegacyProposalBuilder.BuildV2(changed,Ugs,Pgs,config,canonical));
   Assert.AreEqual("invalid-legacy-unicode",buildFailure.Message);
   string exports=Path.Combine(root,"InvalidPreferenceName");
   var inspectionFailure=Assert.Throws<InvalidDataException>(()=>EronyaLegacyExportStore.PrepareV2(exports,changed,Ugs,Pgs,config,canonical));
   Assert.AreEqual("Invalid backup preferences.",inspectionFailure.Message);
   Assert.IsFalse(Directory.Exists(exports));CollectionAssert.AreEqual(original,changed);
   foreach(var file in files)CollectionAssert.AreEqual(file.Value,File.ReadAllBytes(file.Key));
  }
  [TestCase("emoji")][TestCase("replacement")][TestCase("literal-backslash")][TestCase("accents")]
  public void V2ValidUnicodeRoundTripsThroughBuildPrepareAndUtf8WithoutReplacement(string kind)
  {
   string value=kind=="emoji"?"before \ud83d\ude00 after":kind=="replacement"?"literal \ufffd":kind=="literal-backslash"?"literal \\uD800 and \\uDC00":"Eroñya e\u0301";
   var changed=UnicodeArchive("valid",value);UnicodeChecksums(changed);var original=(byte[])changed.Clone();
   var built=EronyaLegacyProposalBuilder.BuildV2(changed,Ugs,Pgs,config,canonical);
   var parsed=UnicodeJson(new UTF8Encoding(false,true).GetString(Encoding.UTF8.GetBytes(built.ProposalJson)));
   Assert.AreEqual(value,(string)parsed["legacyState"]["deckRecord"]["OriginalLegacyMonster"]);
   Assert.AreEqual(value,(string)parsed["legacyState"]["deckRecord"]["OriginalLegacyWhelps"][1]);Assert.IsNull((string)parsed["legacyState"]["deckRecord"]["OriginalLegacyWhelps"][0]);
   Assert.AreEqual(value,(string)parsed["legacyState"]["preferences"][0]["Value"]);
   Assert.AreEqual(built.ProposalSha256,EronyaLegacyProposalCanonicalV2.Hash(parsed));CollectionAssert.AreEqual(original,built.CopyOriginalArchive());
   var retained=EronyaLegacyExportStore.PrepareV2(Path.Combine(root,"UnicodeValid"),changed,Ugs,Pgs,config,canonical);Assert.IsTrue(retained.ProposalReady);
   Assert.AreEqual(built.ProposalJson,File.ReadAllText(Path.Combine(retained.Directory,"proposal-v2.json")));CollectionAssert.AreEqual(original,File.ReadAllBytes(Path.Combine(retained.Directory,"original-backup.json")));
   CollectionAssert.AreEqual(original,changed);
   string output=Environment.GetEnvironmentVariable("ERONYA_LEGACY_FIXTURE_OUTPUT");
   if(!string.IsNullOrEmpty(output)){Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"proposal-v2-unicode-"+kind+".json"),built.ProposalJson);File.WriteAllText(Path.Combine(output,"proposal-v2-unicode-"+kind+".sha256"),built.ProposalSha256);File.WriteAllBytes(Path.Combine(output,"fictional-v2-unicode-"+kind+"-original-backup.json"),original);}
  }
  [Test] public async Task OptionalUnicodeProposalRejectionStillSendsTheExactCapturedBackup()
  {
   // Native72 proves JsonUtility drops a lone low unit; Capture can read this
   // history, while BuildV2 must still reject it and preserve the escaped source.
   var changed=UnicodeArchive("deck","\udc00");UnicodeChecksums(changed);
   var outer=OnlineAuthorityJson.Parse(Encoding.UTF8.GetString(changed),EronyaGoogleBackup.MaxBytes,100000,64);
   var input=OnlineAuthorityJson.Parse(outer.Get("Payload").String(),EronyaGoogleBackup.MaxBytes,100000,64);
   foreach(var file in input.Get("Files").Array())
    File.WriteAllText(Path.Combine(root,file.Get("Path").String()),file.Get("Text").String(),new UTF8Encoding(false,true));
   var files=Directory.GetFiles(root,"*",SearchOption.AllDirectories).ToDictionary(x=>x,File.ReadAllBytes);
   int failures=0;EronyaGoogleBackup captured=null;var games=new BackupGames();
   var accounts=new EronyaGoogleAccounts(games,new BackupIdentity(),new EronyaGoogleRecoveryStore(root),()=>true);
   string exports=Path.Combine(root,"UnicodeOptionalBackup");
   await accounts.BackupAsync((ugs,pgs)=>captured=EronyaLegacyBackupPreparation.CaptureWithCatalogueFactory(root,exports,ugs,pgs,config,()=>canonical,key=>null,e=>failures++));
   Assert.IsNotNull(captured);Assert.AreEqual(1,games.WriteCalls);Assert.AreEqual(0,failures);CollectionAssert.AreEqual(captured.Encode(),games.Saved);
   foreach(var file in input.Get("Files").Array())Assert.AreEqual(file.Get("Text").String(),captured.Files.Single(f=>f.Path==file.Get("Path").String()).Text);
   Assert.AreEqual(0,Directory.GetFiles(exports,"proposal-v2.json",SearchOption.AllDirectories).Length);
   CollectionAssert.AreEqual(captured.Encode(),File.ReadAllBytes(Directory.GetFiles(exports,"original-backup.json",SearchOption.AllDirectories).Single()));
   foreach(var file in files)CollectionAssert.AreEqual(file.Value,File.ReadAllBytes(file.Key));
  }
  [Serializable] public sealed class UnicodeProbe { public string value; }
  [Test] public void JsonUtilityUnicodeProbeIsSyntheticAndValidTextRemainsExact()
  {
   // Diagnostic only for invalid units: the proposal guard must run first regardless
   // of which behavior this pinned Unity version exhibits. No real source is opened.
   foreach(string spelling in new[]{"\\ud800","\\udc00","\\ud800X\\udc00","\\ud83d\\ude00","\\ufffd","\\\\uD800"})
   {
    try {var parsed=JsonUtility.FromJson<UnicodeProbe>("{\"value\":\""+spelling+"\"}");TestContext.WriteLine("JsonUtility "+spelling+" => "+string.Join(" ",(parsed?.value??"").Select(c=>((int)c).ToString("x4"))));}
    catch(Exception e){TestContext.WriteLine("JsonUtility "+spelling+" rejects: "+e.GetType().Name);}
   }
   foreach(string value in new[]{"\ud83d\ude00","\ufffd","Eroñya","\\uD800"})
    Assert.AreEqual(value,JsonUtility.FromJson<UnicodeProbe>(UnicodeText(new JObject{{"value",value}})).value);
  }

  sealed class BackupGames:IEronyaPlayGames
  {
   public bool Available=>true;public string PlayerId=>Pgs;public int WriteCalls;public byte[] Saved;
   public Task AuthenticateAsync(bool interactive)=>Task.CompletedTask;public Task<string> GetServerAuthCodeAsync()=>Task.FromResult("fictional-code");
   public Task<string[]> ListBackupsAsync()=>Task.FromResult(Array.Empty<string>());public Task<byte[]> ReadBackupAsync(string name)=>Task.FromResult(Array.Empty<byte>());
   public Task<string> SaveNewBackupAsync(byte[] bytes){WriteCalls++;Saved=(byte[])bytes.Clone();return Task.FromResult("fictional-new-slot");}
  }
  sealed class BackupIdentity:IEronyaGoogleIdentity
  {
   public string PlayerId=>Ugs;public string RecoveryProfile=>"fictional-recovery";public Task EnsureGuestAsync()=>Task.CompletedTask;
   public Task LinkAsync(string code,string expectedPlayGamesId){Assert.AreEqual(Pgs,expectedPlayGamesId);return Task.CompletedTask;}
   public Task RecoverAsync(string code)=>Task.CompletedTask;public Task RollBackRecoveryAsync()=>Task.CompletedTask;
  }
  [Test] public void ManualBackupUpgradesVersion16OnlyAfterKeepingOriginalFilesAndAllProgress()
  {
   var old=Edit("GuestProfile/guest-profile.json",p=>p["Version"]=16);
   var source=EronyaGoogleBackup.Decode(old,Ugs,Pgs);string primary=Path.Combine(root,"GuestProfile","guest-profile.json");
   File.WriteAllText(primary,source.Files.Single(f=>f.Path=="GuestProfile/guest-profile.json").Text);
   byte[] raw=File.ReadAllBytes(primary),previous=File.ReadAllBytes(Path.Combine(root,"GuestProfile","guest-profile.backup.json"));
   string exports=Path.Combine(root,"ManualExports");Exception failure=null;
   var upgraded=EronyaLegacyBackupPreparation.Capture(root,exports,Ugs,Pgs,config,canonical,key=>null,e=>failure=e);
   Assert.IsNull(failure);var record=JObject.Parse((string)JObject.Parse(upgraded.Files.Single(f=>f.Path=="GuestProfile/guest-profile.json").Text)["Payload"]);
   Assert.AreEqual(17,(int)record["Version"]);Assert.AreEqual(profile.Revision,(long)record["Revision"]);
   var store=new LocalGuestProfileStore(Path.Combine(root,"GuestProfile"));var restored=store.Reload();
   Assert.AreEqual(profile.ProfileId,restored.ProfileId);Assert.AreEqual(profile.FreeBalance(PermanentCurrency.Earthcoins),restored.FreeBalance(PermanentCurrency.Earthcoins));
   CollectionAssert.AreEquivalent(profile.GetOwnedCharacterIds(),restored.GetOwnedCharacterIds());
   var retained=Directory.GetFiles(Path.Combine(root,"GuestProfile"),"*.pre-schema-v17-*.bak").Select(File.ReadAllBytes).ToArray();
   Assert.IsTrue(retained.Any(b=>b.SequenceEqual(raw)));Assert.IsTrue(retained.Any(b=>b.SequenceEqual(previous)));
   Assert.AreEqual(2,Directory.GetDirectories(exports).Length);
   Assert.AreEqual(1,Directory.GetFiles(exports,"proposal-v2.json",SearchOption.AllDirectories).Length);
   Assert.AreEqual(2,Directory.GetFiles(exports,"original-backup.json",SearchOption.AllDirectories).Length);
   var stamp=File.GetLastWriteTimeUtc(primary);Assert.IsFalse(store.PersistVersion17ForBackup(restored.ProfileId,restored.Revision));Assert.AreEqual(stamp,File.GetLastWriteTimeUtc(primary));
  }
  [Test] public void BackupCopyFailureAndUnknownVersion16FieldsDoNotRewriteTheSave()
  {
   var old=Edit("GuestProfile/guest-profile.json",p=>p["Version"]=16);var backup=EronyaGoogleBackup.Decode(old,Ugs,Pgs);
   string primary=Path.Combine(root,"GuestProfile","guest-profile.json");File.WriteAllText(primary,backup.Files.Single(f=>f.Path=="GuestProfile/guest-profile.json").Text);
   var before=File.ReadAllBytes(primary);string blocked=Path.Combine(root,"ExportIsAFile");File.WriteAllText(blocked,"retained");Exception failure=null;
   var captured=EronyaLegacyBackupPreparation.Capture(root,blocked,Ugs,Pgs,config,canonical,key=>null,e=>failure=e);
   Assert.IsNotNull(failure);Assert.IsNotNull(captured);CollectionAssert.AreEqual(before,File.ReadAllBytes(primary));
   old=Edit("GuestProfile/guest-profile.json",p=>{p["Version"]=16;p["FutureCopies"]=new JArray("preserve-me");});backup=EronyaGoogleBackup.Decode(old,Ugs,Pgs);
   File.WriteAllText(primary,backup.Files.Single(f=>f.Path=="GuestProfile/guest-profile.json").Text);before=File.ReadAllBytes(primary);
   var store=new LocalGuestProfileStore(Path.Combine(root,"GuestProfile"));var current=store.Reload();
   Assert.Throws<InvalidDataException>(()=>store.PersistVersion17ForBackup(current.ProfileId,current.Revision));CollectionAssert.AreEqual(before,File.ReadAllBytes(primary));
  }
  [Test] public void V2RequiresActualNativeVersion17WithoutRelabelingOldArchives()
  {
   var old=Edit("GuestProfile/guest-profile.json",p=>p["Version"]=16);var original=(byte[])old.Clone();
   var failure=Assert.Throws<InvalidDataException>(()=>EronyaLegacyProposalBuilder.BuildV2(old,Ugs,Pgs,config,canonical));
   StringAssert.Contains("legacy-v2-native-upgrade-required",failure.Message);CollectionAssert.AreEqual(original,old);
  }
  [Test] public void PrivatePreservedVersion16CopyRewritesWithoutProgressChangesWhenRequested()
  {
   string source=Environment.GetEnvironmentVariable("ERONYA_PRIVATE_PROFILE_REPLAY_DIR");
   if(string.IsNullOrEmpty(source))Assert.Ignore("Private backup replay was not requested; synthetic coverage runs separately.");
   string directory=Path.Combine(root,"PrivateReplay","GuestProfile");Directory.CreateDirectory(directory);
   var originals=new System.Collections.Generic.Dictionary<string,byte[]>();
   foreach(string name in new[]{"guest-profile.json","guest-profile.backup.json"})
   {
    string input=Path.Combine(source,"GuestProfile",name);if(!File.Exists(input))continue;
    var bytes=File.ReadAllBytes(input);originals.Add(input,bytes);File.WriteAllBytes(Path.Combine(directory,name),bytes);
   }
   Assert.IsTrue(File.Exists(Path.Combine(directory,"guest-profile.json")));
   var store=new LocalGuestProfileStore(directory);var before=store.Reload();Assert.IsFalse(store.NeedsRecovery);
   string expected=JsonUtility.ToJson(before);
   Assert.Throws<InvalidDataException>(()=>store.PersistVersion17ForBackup(before.ProfileId,before.Revision+1));
   Assert.IsTrue(store.PersistVersion17ForBackup(before.ProfileId,before.Revision));
   Assert.AreEqual(expected,JsonUtility.ToJson(store.Reload()));
   Assert.IsFalse(store.PersistVersion17ForBackup(before.ProfileId,before.Revision));
   foreach(var original in originals)CollectionAssert.AreEqual(original.Value,File.ReadAllBytes(original.Key));
  }
  [Test] public void V2ExportCoexistsWithThePreviousProposalAndNeverRewritesOriginal()
  {
   var output=Path.Combine(root,"VersionedExports");var old=EronyaLegacyExportStore.Prepare(output,archive,Ugs,Pgs,config,canonical);
   var oldProposal=File.ReadAllBytes(Path.Combine(old.Directory,"proposal.json"));var originalStamp=File.GetLastWriteTimeUtc(Path.Combine(old.Directory,"original-backup.json"));
   var current=EronyaLegacyExportStore.PrepareV2(output,archive,Ugs,Pgs,config,canonical);Assert.IsTrue(current.ProposalReady);Assert.AreEqual(old.Directory,current.Directory);
   CollectionAssert.AreEqual(oldProposal,File.ReadAllBytes(Path.Combine(current.Directory,"proposal.json")));Assert.AreEqual(originalStamp,File.GetLastWriteTimeUtc(Path.Combine(current.Directory,"original-backup.json")));
   string proposal=Path.Combine(current.Directory,"proposal-v2.json");Assert.AreEqual(2,(int)JObject.Parse(File.ReadAllText(proposal))["schema"]);
   var stamp=File.GetLastWriteTimeUtc(proposal);Assert.IsTrue(EronyaLegacyExportStore.PrepareV2(output,archive,Ugs,Pgs,config,canonical).ProposalReady);Assert.AreEqual(stamp,File.GetLastWriteTimeUtc(proposal));
  }
  [Test] public void MaximumTrophiesAndFullHistorySurviveAfterARealEngineLoss()
  {
   var state=profile.TrophyLadder;var engine=GuestTrophyLadder.CreateEngine();
   for(int i=0;i<11;i++){
    string match=Guid.NewGuid().ToString("N");bool won=i<10;
    var receipt=new TrophyMatchReceipt{PlayerId=profile.ProfileId,OpponentPlayerId="12345678901234567890123456789012",MatchId=match,
     SourceModeId="online",EligibilityEvidenceId="local-online:"+match+(won?":3:1:":":1:3:")+new string('A',64),
     PlayerTrophiesBefore=state.CurrentTrophies,OpponentTrophiesBefore=0,Outcome=won?TrophyMatchOutcome.Victory:TrophyMatchOutcome.Defeat,Eligibility=TrophyMatchEligibility.ApprovedCompetitive};
    var result=engine.Record(state,receipt,state.Revision);Assert.AreEqual(TrophyLadderStatus.Applied,result.Status);state=result.State;
   }
   Assert.Less(state.CurrentTrophies,state.HighestTrophies);
   var changed=Edit("GuestProfile/guest-profile.json",p=>p["TrophyLadder"]=JObject.Parse(JsonUtility.ToJson(state)));
   var resultProposal=Build(changed);var baseline=JObject.Parse(resultProposal.ProposalJson)["baseline"];
   Assert.AreEqual(state.CurrentTrophies,(long)baseline["trophies"]);Assert.AreEqual(state.HighestTrophies,(long)baseline["highestTrophies"]);
   var review=JObject.Parse(resultProposal.ReviewJson);var original=review["originalBackup"]["Files"].Single(f=>(string)f["Path"]=="GuestProfile/guest-profile.json");
   var preserved=JObject.Parse((string)JObject.Parse((string)original["Text"])["Payload"]);
   Assert.AreEqual(12,((JArray)preserved["TrophyLadder"]["Matches"]).Count);
  }
  [Test] public void MissingBackupMetadataAndOverCapacityHistoryReject()
  {
   var envelope=JObject.Parse(Encoding.UTF8.GetString(archive));var payload=JObject.Parse((string)envelope["Payload"]);payload.Remove("Version");envelope["Payload"]=payload.ToString(Formatting.None);envelope["Sha256"]=EronyaGoogleBackup.Hash((string)envelope["Payload"]);
   Assert.Throws<InvalidDataException>(()=>Build(Encoding.UTF8.GetBytes(envelope.ToString(Formatting.None))));
   var changed=Edit("PlayerProgress/progress.json",p=>{var progress=JObject.Parse((string)p["ProgressJson"]);progress["CompletedMatches"]=new JArray(Enumerable.Range(0,2001).Select(i=>"historical-match:"+i));p["ProgressJson"]=progress.ToString(Formatting.None);});
   Assert.Throws<InvalidDataException>(()=>Build(changed));
  }
  static int DevelopmentSource()
  {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
   return (int)GuestUnlockSource.DeveloperBuild;
#else
   // Source 4 is the persisted DeveloperBuild value in the current product file;
   // release builds intentionally exclude it from GuestUnlockSource.
   Assert.IsFalse(Enum.IsDefined(typeof(GuestUnlockSource),4));return 4;
#endif
  }
  [Test] public void PendingLegacyDailyGiftsRequireExplicitSyncAndSyncedGiftNeverDoubleCounts()
  {
   var gifts=new LocalDailyGiftStore(Path.Combine(root,"PlayerDailyGifts"));
   var table=new DailyGiftTable{Id="fixture-legacy-daily",Rewards=new[]{new DailyGiftReward{Currency=DailyGiftCurrency.Earthkens,Amount=5,Chances=10000}}};
   Assert.AreEqual(LocalDailyGiftStore.ClaimResult.Claimed,gifts.Claim(profile.ProfileId,new DateTime(2026,12,1,0,0,0,DateTimeKind.Utc),table,out _));
   var pending=EronyaGoogleLocalSaves.Capture(root,Ugs,Pgs,config,key=>null).Encode();
   var failure=Assert.Throws<InvalidDataException>(()=>Build(pending));StringAssert.Contains("legacy-gifts-pending-wallet-sync-review-required",failure.Message);
   var store=new LocalGuestProfileStore(Path.Combine(root,"GuestProfile"));
   Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("daily-gift:2026-12-01","daily-gift:fixture-legacy-daily",PermanentCurrency.Earthcoins,5).Status);
   var synced=EronyaGoogleLocalSaves.Capture(root,Ugs,Pgs,config,key=>null).Encode();var built=Build(synced);
   Assert.AreEqual(profile.FreeBalance(PermanentCurrency.Earthcoins)+5,(long)JObject.Parse(built.ProposalJson)["baseline"]["earthkens"]);
   CollectionAssert.AreEqual(synced,built.CopyOriginalArchive());
   Assert.AreEqual(4,((JArray)JObject.Parse(built.ReviewJson)["originalBackup"]["Files"]).Count);
  }
  [Test] public void PurchasedLocalSkinCannotBeSilentlyLostInCanonicalBaseline()
  {
   var store=new LocalGuestProfileStore(Path.Combine(root,"GuestProfile"));
   Assert.IsTrue(store.Reload().OwnsCharacter("arboreo"));
   // Historical fixture only: production correctly refuses arbitrary new Saturnkens credits.
   var historical=store.Reload();historical.WalletEvents.Add(new GuestWalletEvent {
    Id="skin-archive-fixture",SourceId="historical-test-only",Kind=GuestWalletEventKind.FreeCredit,TimestampUtc=DateTime.UtcNow.ToString("O"),
    Amounts=new[]{new MonsterPouch.Gameplay.Machines.PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=40}} });
   historical.Revision++;historical.Validate();
   typeof(LocalGuestProfileStore).GetMethod("Save",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(store,new object[]{historical});
   Assert.AreEqual(GuestCharacterSkinPurchaseStatus.Purchased,store.PurchaseCharacterSkin(profile.ProfileId,"skin_archive_test_001","skin:brol-decorated",PermanentCurrency.Saturncoins).Status);
   var saved=File.ReadAllBytes(Path.Combine(root,"GuestProfile","guest-profile.json"));
   var complete=EronyaGoogleLocalSaves.Capture(root,Ugs,Pgs,config,key=>null).Encode();var unchanged=(byte[])complete.Clone();
   var failure=Assert.Throws<InvalidDataException>(()=>Build(complete));
   StringAssert.Contains("legacy-skin-entitlements-preservation-required",failure.Message);
   CollectionAssert.AreEqual(unchanged,complete);CollectionAssert.AreEqual(saved,File.ReadAllBytes(Path.Combine(root,"GuestProfile","guest-profile.json")));
   Assert.IsTrue(store.Reload().OwnsCharacterSkin("skin:brol-decorated"));
   var full=EronyaLegacyProposalBuilder.BuildV2(complete,Ugs,Pgs,config,canonical);var p=JObject.Parse(full.ProposalJson);
   Assert.AreEqual(2,(int)p["schema"]);Assert.AreEqual(store.Reload().WalletEvents.Count,((JArray)p["legacyState"]["guest"]["WalletEvents"]).Count);
   CollectionAssert.AreEqual(complete,full.CopyOriginalArchive());
  }
  [Test] public void LocalExportPreservesExactOriginalAndProposalAndRetriesWithoutRewrite()
  {
   var original=(byte[])archive.Clone();var output=Path.Combine(root,"Exports");
   var first=EronyaLegacyExportStore.Prepare(output,archive,Ugs,Pgs,config,canonical);
   Assert.IsTrue(first.ProposalReady);var path=Path.Combine(first.Directory,"original-backup.json");
   CollectionAssert.AreEqual(original,File.ReadAllBytes(path));CollectionAssert.AreEqual(original,archive);
   var stamp=File.GetLastWriteTimeUtc(path);var again=EronyaLegacyExportStore.Prepare(output,archive,Ugs,Pgs,config,canonical);
   Assert.AreEqual(first.Directory,again.Directory);Assert.AreEqual(stamp,File.GetLastWriteTimeUtc(path));
   Assert.AreEqual(Build().ProposalJson,File.ReadAllText(Path.Combine(first.Directory,"proposal.json")));
   Assert.AreEqual(Build().ProposalSha256,File.ReadAllText(Path.Combine(first.Directory,"proposal-sha256.txt")).Trim());
  }
  [Test] public void LocalExportRetainsUnrepresentableProgressWithoutMakingAProposal()
  {
   var changed=Edit("PlayerProgress/progress.json",p=>{var value=JObject.Parse((string)p["ProgressJson"]);value.Remove("Experience");p["ProgressJson"]=value.ToString(Formatting.None);});
   var result=EronyaLegacyExportStore.Prepare(Path.Combine(root,"Exports"),changed,Ugs,Pgs,config,canonical);
   Assert.IsFalse(result.ProposalReady);CollectionAssert.AreEqual(changed,File.ReadAllBytes(Path.Combine(result.Directory,"original-backup.json")));
   Assert.IsFalse(File.Exists(Path.Combine(result.Directory,"proposal.json")));
  }
  [Test] public void LocalExportRejectsForeignIdentityBeforeWritingAndNeverOverwritesAConflict()
  {
   var output=Path.Combine(root,"Exports");
   Assert.Throws<InvalidDataException>(()=>EronyaLegacyExportStore.Prepare(output,archive,"Foreign",Pgs,config,canonical));
   Assert.IsFalse(Directory.Exists(output));
   var first=EronyaLegacyExportStore.Prepare(output,archive,Ugs,Pgs,config,canonical);
   var path=Path.Combine(first.Directory,"original-backup.json");File.WriteAllText(path,"existing-conflict");
   Assert.Throws<IOException>(()=>EronyaLegacyExportStore.Prepare(output,archive,Ugs,Pgs,config,canonical));
   Assert.AreEqual("existing-conflict",File.ReadAllText(path));
  }
  [Test] public void LocalExportCapacityPreservesEveryExistingCopy()
  {
   var output=Path.Combine(root,"Exports");
   for(int i=0;i<32;i++){var directory=Path.Combine(output,"existing-"+i);Directory.CreateDirectory(directory);File.WriteAllText(Path.Combine(directory,"keep.txt"),"preserved");}
   Assert.Throws<IOException>(()=>EronyaLegacyExportStore.Prepare(output,archive,Ugs,Pgs,config,canonical));
   Assert.AreEqual(32,Directory.GetDirectories(output).Length);
   foreach(var file in Directory.GetFiles(output,"keep.txt",SearchOption.AllDirectories))Assert.AreEqual("preserved",File.ReadAllText(file));
  }
  [Test] public void ForeignIdentityCannotCreateProposal(){Assert.Throws<InvalidDataException>(()=>Build(ugs:"OtherUser"));Assert.Throws<InvalidDataException>(()=>Build(pgs:"OtherPgs"));}
  [Test] public void CorruptIncompleteAndDuplicateFilesReject(){var bad=(byte[])archive.Clone();bad[bad.Length/2]^=1;Assert.Throws<InvalidDataException>(()=>Build(bad));var b=Backup();b.Files.RemoveAt(1);Assert.Throws<InvalidDataException>(()=>b.Encode());b=Backup();b.Files.Add(b.Files[0]);Assert.Throws<InvalidDataException>(()=>b.Encode());}
  [Test] public void MissingProgressFieldNeverFallsBackToZero(){var a=Edit("PlayerProgress/progress.json",p=>{var data=JObject.Parse((string)p["ProgressJson"]);data.Remove("Experience");p["ProgressJson"]=data.ToString(Formatting.None);});Assert.Throws<InvalidDataException>(()=>Build(a));}
  [Test] public void UnsafeInt64RevisionRejectsBeforeNarrowing(){var a=Edit("GuestProfile/guest-profile.json",p=>p["Revision"]=9007199254740992L);Assert.Throws<InvalidDataException>(()=>Build(a));a=Edit("GuestProfile/guest-profile.json",p=>p["WalletEvents"][1]["Amounts"][0]["Amount"]=9007199254740991L);Assert.Throws<InvalidDataException>(()=>Build(a));}
  [Test] public void UnrestrictedLegacyNeverMeansAllOwned(){var a=Edit("GuestProfile/guest-profile.json",p=>{p["CollectionMode"]=0;p["HasLegacyAccess"]=true;});Assert.Throws<InvalidDataException>(()=>Build(a));}
  [Test] public void DevelopmentAndQaGuestReject(){var a=Edit("GuestProfile/guest-profile.json",p=>p["DevelopmentMode"]=1);Assert.Throws<InvalidDataException>(()=>Build(a));a=Edit("GuestProfile/guest-profile.json",p=>p["ProfileKind"]="local-qa");Assert.Throws<InvalidDataException>(()=>Build(a));a=Edit("GuestProfile/guest-profile.json",p=>p["AbilityUnlocks"][0]["Source"]=DevelopmentSource());Assert.Throws<InvalidDataException>(()=>Build(a));}
  [Test] public void DuplicateAbilityGrantAndMissingHistoryReject(){var a=Edit("GuestProfile/guest-profile.json",p=>((JArray)p["AbilityUnlocks"]).Add(p["AbilityUnlocks"][0].DeepClone()));Assert.Throws<InvalidDataException>(()=>Build(a));a=Edit("GuestProfile/guest-profile.json",p=>p.Remove("TrophyLadder"));Assert.Throws<InvalidDataException>(()=>Build(a));}
  [Test] public void UnconfirmedDeckIdentityRejects(){var a=Edit("PlayerDecks/decks.json",p=>p["InventoryProfileId"]=Guid.NewGuid().ToString("N"));Assert.Throws<InvalidDataException>(()=>Build(a));}
  [Test] public void DuplicateJsonKeysRejectEvenWithRecomputedChecksum(){var b=Backup();var f=b.Files[1];var e=JObject.Parse(f.Text);var data=(string)e["Payload"];e["Payload"]="{\"Revision\":0,"+data.Substring(1);e["Sha256"]=EronyaGoogleBackup.Hash((string)e["Payload"]);f.Text=e.ToString(Formatting.None);f.Sha256=EronyaGoogleBackup.Hash(f.Text);Assert.Throws<InvalidDataException>(()=>Build(b.Encode()));}
  [Test] public void PaidWalletIsNotAnAllowedBackupSource(){var b=Backup();b.Files.Add(new EronyaBackupFile{Path="Commerce/paid-wallet.json",Text="{}",Sha256=EronyaGoogleBackup.Hash("{}")});Assert.Throws<InvalidDataException>(()=>b.Encode());}
 }
}
