using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public sealed class VerifiedOnlineCharacterSkinTests
{
    static JObject Boot()=>JObject.Parse(@"{""schema"":1,""matchId"":""24ee763ed1bb4b74b5d888e7988af99e"",""epoch"":""24ee763e-d1bb-4b74-b5d8-88e7988af99e"",""reservation"":{""matchId"":""24ee763ed1bb4b74b5d888e7988af99e"",""epoch"":""24ee763e-d1bb-4b74-b5d8-88e7988af99e"",""users"":[""ugs:Owner1"",""ugs:Owner2""],""protocol"":""mp-2026-12-02-v24-covered-rounds"",""content"":""bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399"",""rules"":""ranked-v5"",""seed"":-977520844},""preparation"":{""schema"":1,""loadouts"":[{""userId"":""ugs:Owner1"",""monsterId"":""popow"",""whelpIds"":[""arboreo"",""kayon"",""flo"",""aky"",""alboguera"",""antidota"",""atong""],""abilityAccess"":{""unrestricted"":false,""entries"":[]}},{""userId"":""ugs:Owner2"",""monsterId"":""popow"",""whelpIds"":[""arboreo"",""kayon"",""flo"",""aky"",""alboguera"",""antidota"",""atong""],""abilityAccess"":{""unrestricted"":false,""entries"":[]}}],""mechanicsVersion"":""eronya-20261203-shared-combat-math-1.17"",""catalogueSha256"":""bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399"",""abilitySignature"":""8c061edd151d440722eedd2da32c4ca0d77a1af7093eae108a58774ff38bf941"",""clockPolicy"":""bo5-clock-10ms-v1""},""cosmetics"":{""schema"":1,""seats"":[{""skins"":[{""characterId"":""arboreo"",""skinId"":""brol-decorated""},{""characterId"":""popow"",""skinId"":""pombu-dragon""}]},{""skins"":[{""characterId"":""flo"",""skinId"":""floru-christmas-tree""},{""characterId"":""kayon"",""skinId"":""wudo-nutcracker""}]}]}}");
    static JObject Profile()=>JObject.Parse(@"{""schema"":1,""userId"":""ugs:Owner1"",""catalogueSha256"":""bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399"",""revision"":13,""trophies"":300,""highestTrophies"":1800,""earthkens"":79,""sunkens"":91,""earnedSaturnkens"":300,""inventory"":{""characterIds"":[""aky"",""alboguera"",""alveyr"",""antidota"",""anuik"",""arboreo"",""atong"",""atori"",""blotan"",""bugaloo"",""bugui"",""cael"",""canonero-del-orvek"",""dagata"",""drayven"",""flo"",""gochan"",""golem-tectonico"",""guarda-veterano"",""hymay"",""jabalinero"",""jazar"",""kayon"",""kazuru"",""korran"",""la-minera"",""legionario"",""maestro-de-las-mareas"",""martio"",""palista"",""pokrak"",""popow"",""protectora-del-mausoleo"",""rosie"",""sepora"",""serya"",""stein"",""suki"",""tauris"",""titanica"",""tokoro"",""trimol"",""tsu"",""zephalontropo""],""abilityAccess"":{""unrestricted"":false,""entries"":[]}},""progress"":{""level"":1,""experience"":0,""unlocks"":[],""completedMatches"":[]},""selectedLoadout"":{""sourceRevision"":12,""selection"":{""monsterId"":""popow"",""whelpIds"":[""arboreo"",""kayon"",""flo"",""aky"",""alboguera"",""antidota"",""atong""],""catalogueSha256"":""bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399"",""skins"":[{""characterId"":""arboreo"",""skinId"":""brol-decorated""},{""characterId"":""popow"",""skinId"":""pombu-dragon""}]}},""migration"":{""source"":""owner-approved-legacy"",""proposalSha256"":""24c6eb4461a2d153b3693ae03da8f03133197df858ba1ce502116a4ab0492462""},""receipt"":null}");
    static string Json(JToken value)=>value.ToString(Formatting.None);
    static OnlineCanonicalCatalogue Catalogue()
    {
        var c=JObject.Parse(@"{""schema"":1,""catalogueSha256"":""bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399"",""mechanicsVersion"":""eronya-20261203-shared-combat-math-1.17"",""abilitySignature"":""8c061edd151d440722eedd2da32c4ca0d77a1af7093eae108a58774ff38bf941"",""selectionLimit"":7,""units"":[{""id"":""aky"",""isMonster"":false,""abilityIds"":[""aky-drain-heal"",""aky-opening-flight"",""aky-sweep""]},{""id"":""alboguera"",""isMonster"":false,""abilityIds"":[""alboguera-armonia-protectora"",""alboguera-final-sostenido"",""alboguera-tempo-vivo""]},{""id"":""alveyr"",""isMonster"":true,""abilityIds"":[""alveyr-circulo-de-calma"",""alveyr-paso-de-nube"",""alveyr-viento-disciplinado""]},{""id"":""antidota"",""isMonster"":false,""abilityIds"":[""antidota-ciclo-fertil"",""antidota-floracion"",""antidota-raiz-nutritiva""]},{""id"":""anuik"",""isMonster"":true,""abilityIds"":[""anuik-bounce"",""anuik-revive-impact"",""anuik-second-revive""]},{""id"":""arboreo"",""isMonster"":false,""abilityIds"":[""arboreo-bosque-cerrado"",""arboreo-corazon-ancestral"",""arboreo-corteza-renovada""]},{""id"":""atong"",""isMonster"":false,""abilityIds"":[""atong-always-critical"",""atong-control-immunity"",""atong-critical-damage""]},{""id"":""atori"",""isMonster"":false,""abilityIds"":[""atori-hard-head"",""atori-hunt-speed"",""atori-kill-heal""]},{""id"":""blotan"",""isMonster"":false,""abilityIds"":[""blotan-fast-income"",""blotan-health"",""blotan-steal""]},{""id"":""bugaloo"",""isMonster"":true,""abilityIds"":[""bugaloo-healing"",""bugaloo-protection"",""bugaloo-revenge""]},{""id"":""bugui"",""isMonster"":false,""abilityIds"":[""bugui-kill-power"",""bugui-unlimited-range"",""bugui-unlimited-stacks""]},{""id"":""cael"",""isMonster"":true,""abilityIds"":[""cael-hojas-tenaces"",""cael-mandato-de-raiz-madre"",""cael-savia-dorada""]},{""id"":""canonero-del-orvek"",""isMonster"":false,""abilityIds"":[""canonero-del-orvek-ascuas-persistentes"",""canonero-del-orvek-carga-fundida"",""canonero-del-orvek-horno-abierto""]},{""id"":""dagata"",""isMonster"":false,""abilityIds"":[""dagata-caza-de-brasas"",""dagata-hoja-oculta"",""dagata-humo-protector""]},{""id"":""drayven"",""isMonster"":true,""abilityIds"":[""drayven-escarcha-del-puerto"",""drayven-juramento-de-skeldris"",""drayven-mar-obediente""]},{""id"":""flo"",""isMonster"":false,""abilityIds"":[""flo-flower-heal"",""flo-flower-invulnerability"",""flo-full-energy""]},{""id"":""gochan"",""isMonster"":false,""abilityIds"":[""gochan-anti-heal"",""gochan-burn"",""gochan-expanded-seal""]},{""id"":""golem-tectonico"",""isMonster"":false,""abilityIds"":[""golem-tectonico-amparo"",""golem-tectonico-escudo-reforzado"",""golem-tectonico-relevo-de-guardia""]},{""id"":""guarda-veterano"",""isMonster"":false,""abilityIds"":[""guarda-veterano-corteza-compartida"",""guarda-veterano-vinculo-profundo"",""guarda-veterano-zarza-despierta""]},{""id"":""hymay"",""isMonster"":false,""abilityIds"":[""hymay-backstep"",""hymay-focus"",""hymay-weakness""]},{""id"":""jabalinero"",""isMonster"":false,""abilityIds"":[""jabalinero-cienaga-cerrada"",""jabalinero-red-lastrada"",""jabalinero-veneno-maduro""]},{""id"":""jazar"",""isMonster"":false,""abilityIds"":[""jazar-cross"",""jazar-front-row"",""jazar-intense-radiation""]},{""id"":""kayon"",""isMonster"":false,""abilityIds"":[""kayon-double-summon"",""kayon-dummy-health"",""kayon-dummy-legacy""]},{""id"":""kazuru"",""isMonster"":true,""abilityIds"":[""kazuru-last-halo"",""kazuru-renewal"",""kazuru-ring-throw""]},{""id"":""korran"",""isMonster"":true,""abilityIds"":[""korran-el-hogar-resiste"",""korran-mandato-firme"",""korran-raiz-de-piedra""]},{""id"":""la-minera"",""isMonster"":false,""abilityIds"":[""la-minera-derrumbe"",""la-minera-recuperacion-de-veta"",""la-minera-veta-expuesta""]},{""id"":""legionario"",""isMonster"":false,""abilityIds"":[""legionario-acero-vivo"",""legionario-fuego-interior"",""legionario-segunda-marcha""]},{""id"":""maestro-de-las-mareas"",""isMonster"":false,""abilityIds"":[""maestro-de-las-mareas-luz-sobre-el-agua"",""maestro-de-las-mareas-manto-lunar"",""maestro-de-las-mareas-marea-compartida""]},{""id"":""martio"",""isMonster"":false,""abilityIds"":[""martio-explosion"",""martio-moons"",""martio-piercing""]},{""id"":""palista"",""isMonster"":false,""abilityIds"":[""palista-aire-cortante"",""palista-palma-firme"",""palista-paso-ligero""]},{""id"":""pokrak"",""isMonster"":false,""abilityIds"":[""pokrak-long-bubbles"",""pokrak-strong-bubbles"",""pokrak-wide-bubbles""]},{""id"":""popow"",""isMonster"":true,""abilityIds"":[""popow-dash-charge"",""popow-dash-stun"",""popow-sweep""]},{""id"":""protectora-del-mausoleo"",""isMonster"":false,""abilityIds"":[""protectora-del-mausoleo-memoria-compartida"",""protectora-del-mausoleo-nombre-protegido"",""protectora-del-mausoleo-ultima-inscripcion""]},{""id"":""rosie"",""isMonster"":false,""abilityIds"":[""rosie-control-immunity"",""rosie-haste"",""rosie-shield""]},{""id"":""sepora"",""isMonster"":true,""abilityIds"":[""sepora-kill-power"",""sepora-multishot"",""sepora-stealth""]},{""id"":""serya"",""isMonster"":true,""abilityIds"":[""serya-combustion"",""serya-conquista"",""serya-frente-abrasador""]},{""id"":""stein"",""isMonster"":false,""abilityIds"":[""stein-energy-gift"",""stein-long-stun"",""stein-triple""]},{""id"":""suki"",""isMonster"":false,""abilityIds"":[""suki-extra-shield"",""suki-opening-shield"",""suki-shield-energy""]},{""id"":""tauris"",""isMonster"":true,""abilityIds"":[""tauris-hunger"",""tauris-mark"",""tauris-sweep""]},{""id"":""titanica"",""isMonster"":false,""abilityIds"":[""titanica-ancla-profunda"",""titanica-frente-helado"",""titanica-hielo-grueso""]},{""id"":""tokoro"",""isMonster"":false,""abilityIds"":[""tokoro-ice-cream"",""tokoro-sleep"",""tokoro-stun-heal""]},{""id"":""trimol"",""isMonster"":false,""abilityIds"":[""trimol-brutal-boulder"",""trimol-infinite-boulder"",""trimol-opening-boulder""]},{""id"":""tsu"",""isMonster"":false,""abilityIds"":[""tsu-chocolate"",""tsu-colored-gum"",""tsu-death-trap""]},{""id"":""zephalontropo"",""isMonster"":false,""abilityIds"":[""zephalontropo-camara-de-precision"",""zephalontropo-carga-expandida"",""zephalontropo-onda-de-choque""]}]}");
        return new OnlineCanonicalCatalogue((string)c["catalogueSha256"],c["units"].Select(u=>new OnlineCanonicalUnit((string)u["id"],(bool)u["isMonster"],u["abilityIds"].Select(x=>(string)x))));
    }
    static OnlineMatchReservation Reservation(JObject boot=null)
    {
        var r=(boot??Boot())["reservation"];
        return new OnlineMatchReservation{Endpoint="https://fixture.invalid",MatchId=(string)r["matchId"],Epoch=(string)r["epoch"],Protocol=(string)r["protocol"],Content=(string)r["content"],Rules=(string)r["rules"]};
    }
    static OnlineAuthorityBootstrap Parse(JObject boot)=>OnlineAuthorityProtocol.Bootstrap(OnlineAuthorityJson.Parse(Json(boot),98304),Reservation(boot),"ugs:Owner1");
    static string[] Whelps()=>Boot()["preparation"]["loadouts"][0]["whelpIds"].Select(x=>(string)x).ToArray();
    static OnlineCharacterSkinChoice Pombu()=>new OnlineCharacterSkinChoice("popow","pombu-dragon");
    static int OwnerSeat(JObject boot,string user="ugs:Owner1")=>boot["reservation"]["users"].Select(x=>(string)x).ToList().IndexOf(user);
    [TearDown] public void Clear()=>CharacterSkinRuntime.Clear();

    [Test] public void ServerGeneratedSnapshotResolvesSameCharacterByOwnerSeatAndExistingSummonerCharacter()
    {
        var boot=Boot();var snapshot=Parse(boot).CharacterSkins;int owner=OwnerSeat(boot),other=1-owner;
        Assert.AreEqual("pombu-dragon",snapshot.ForSide(owner,"popow")?.Id);Assert.IsNull(snapshot.ForSide(other,"popow"));
        Assert.AreEqual("brol-decorated",snapshot.ForSide(owner,"arboreo")?.Id);Assert.IsNull(snapshot.ForSide(other,"arboreo"));
        Assert.AreEqual("wudo-nutcracker",snapshot.ForSide(other,"kayon")?.Id);Assert.IsNull(snapshot.ForSide(owner,"kayon"));
        Assert.AreEqual("floru-christmas-tree",snapshot.ForSide(other,"flo")?.Id);Assert.IsNull(snapshot.ForSide(owner,"flo"));
        Assert.IsNull(snapshot.ForSide(-1,"popow"));Assert.IsNull(snapshot.ForSide(2,"popow"));
    }
    [Test] public void SnapshotIsImmutableAndLateLocalPreferenceOrRevocationCannotChangeIt()
    {
        var source=Boot();int owner=OwnerSeat(source),other=1-owner;var snapshot=Parse(source).CharacterSkins;source["cosmetics"]["seats"][owner]["skins"]=new JArray();
        Bind("ugs:Owner1");CharacterSkinRuntime.Select("popow","pombu-dragon");CharacterSkinRuntime.Select("popow","");CharacterSkinRuntime.Clear();
        Assert.AreEqual("pombu-dragon",snapshot.ForSide(owner,"popow")?.Id);Assert.IsNull(snapshot.ForSide(other,"popow"));
        Assert.IsEmpty(typeof(OnlineVerifiedCharacterSkins).GetProperties().Where(p=>p.GetSetMethod()!=null));
    }
    [Test] public void ActorBoardSideMapsExplicitlyBecauseEnumOrderDiffersFromWireSeatOrder()
    {
        var snapshot=Parse(Boot()).CharacterSkins;
        Assert.AreEqual(snapshot.ForSide(0,"popow"),snapshot.ForBoardSide(MonsterPouch.Gameplay.Board.BoardSide.Blue,"popow"));
        Assert.AreEqual(snapshot.ForSide(1,"popow"),snapshot.ForBoardSide(MonsterPouch.Gameplay.Board.BoardSide.Red,"popow"));
        Assert.IsNull(snapshot.ForBoardSide((MonsterPouch.Gameplay.Board.BoardSide)77,"popow"));
    }
    [Test] public void OldReservationWithoutCosmeticsIsBaseOnBothSidesEvenWithLocalPaidSelection()
    {
        Bind("ugs:Owner1");CharacterSkinRuntime.Select("popow","pombu-dragon");var boot=Boot();boot.Remove("cosmetics");var snapshot=Parse(boot).CharacterSkins;
        foreach(var c in CharacterSkinCatalog.All){Assert.IsNull(snapshot.ForSide(0,c.CharacterId));Assert.IsNull(snapshot.ForSide(1,c.CharacterId));}
    }
    [TestCase("extra")][TestCase("null")][TestCase("schema")][TestCase("seats")][TestCase("wrong-character")][TestCase("unknown")][TestCase("duplicate")][TestCase("metadata")][TestCase("oversized")][TestCase("wrong-team")]
    public void MalformedSnapshotFailsClosed(string change)
    {
        var boot=Boot();var value=(JObject)boot["cosmetics"];var seat=(JObject)value["seats"][0];var choices=(JArray)seat["skins"];
        switch(change){
            case "extra":value["balance"]=50;break;case "null":boot["cosmetics"]=JValue.CreateNull();break;case "schema":value["schema"]=2;break;
            case "seats":value["seats"]=new JArray(seat);break;case "wrong-character":choices[0]["characterId"]="popow";break;
            case "unknown":choices[0]["skinId"]="unknown";break;case "duplicate":choices.Add(choices[0].DeepClone());break;
            case "metadata":seat["inventory"]=new JArray("popow");break;case "oversized":for(int i=0;i<5;i++)choices.Add(choices[0].DeepClone());break;
            case "wrong-team":seat["skins"]=new JArray(new JObject{["characterId"]="bugaloo",["skinId"]="bugrum-santa-claus"});break;
        }
        Assert.Catch(()=>Parse(boot));
    }
    [Test] public void DuplicateKeysOrLargeBootstrapAreRejectedByBoundedWireReader()
    {
        var text=Json(Boot());Assert.Catch(()=>OnlineAuthorityJson.Parse(text.Replace("\"cosmetics\":","\"cosmetics\":null,\"cosmetics\":"),98304));
        Assert.Catch(()=>OnlineAuthorityJson.Parse(text+new string(' ',98304),98304));
    }
    [Test] public void ProfileRoundTripsOwnedSelectionAsReadOnlyAndLegacySelectionDefaultsToBase()
    {
        var p=Profile();var parsed=OnlineCanonicalProfileWire.Profile(OnlineAuthorityJson.Parse(Json(p),98304),Catalogue(),"ugs:Owner1",new object(),null,null);
        Assert.AreEqual("pombu-dragon",parsed.SelectedLoadout.Skins.Single(s=>s.CharacterId=="popow").SkinId);
        Assert.Throws<NotSupportedException>(()=>((IList<OnlineCharacterSkinChoice>)parsed.SelectedLoadout.Skins).Clear());
        ((JObject)p["selectedLoadout"]["selection"]).Remove("skins");
        Assert.IsEmpty(OnlineCanonicalProfileWire.Profile(OnlineAuthorityJson.Parse(Json(p),98304),Catalogue(),"ugs:Owner1",new object(),null,null).SelectedLoadout.Skins);
    }
    [Test] public void ChoiceRequiresKnownCharacterMappingAndSortedUniqueTeamMembers()
    {
        Assert.Throws<ArgumentException>(()=>new OnlineCharacterSkinChoice("kayon","pombu-dragon"));
        Assert.Throws<ArgumentException>(()=>OnlineCharacterSkinChoices.Freeze(new[]{Pombu(),Pombu()},new[]{"popow"}));
        Assert.Throws<ArgumentException>(()=>OnlineCharacterSkinChoices.Freeze(new[]{Pombu()},new[]{"kayon"}));
    }
    [Test] public async Task ClientSendsFrozenChoiceOnExistingLoadoutRouteAndVerifiesExactEcho()
    {
        var server=new Server();var identity=new Identity();using(var client=new OnlineCanonicalProfileClient("https://fixture.invalid",identity,Catalogue(),server)){
            var baseline=await client.ReadProgressAsync();var choices=new[]{Pombu()};server.GateSelection=new TaskCompletionSource<bool>();
            var selecting=client.SelectLoadoutAsync(baseline,"popow",Whelps(),choices);choices[0]=new OnlineCharacterSkinChoice("kayon","wudo-nutcracker");
            server.GateSelection.SetResult(true);var result=await selecting;
            Assert.AreEqual("pombu-dragon",result.SelectedLoadout.Skins.Single().SkinId);Assert.AreEqual("loadout",server.Calls.Last());
            var sent=JObject.Parse(server.SelectionBodies.Single());Assert.AreEqual("pombu-dragon",(string)sent["skins"][0]["skinId"]);
            Assert.AreEqual(new[]{"revision","catalogueSha256","monsterId","whelpIds","skins"},sent.Properties().Select(p=>p.Name));
        }
    }
    [Test] public async Task ClientRejectsMismatchedSkinEchoOrAccountChangedDuringAwait()
    {
        var server=new Server{DropEcho=true};var identity=new Identity();using(var client=new OnlineCanonicalProfileClient("https://fixture.invalid",identity,Catalogue(),server)){
            var baseline=await client.ReadProgressAsync();Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await client.SelectLoadoutAsync(baseline,"popow",Whelps(),new[]{Pombu()}));}
        server=new Server();identity=new Identity();using(var client=new OnlineCanonicalProfileClient("https://fixture.invalid",identity,Catalogue(),server)){
            var baseline=await client.ReadProgressAsync();server.GateSelection=new TaskCompletionSource<bool>();var pending=client.SelectLoadoutAsync(baseline,"popow",Whelps(),new[]{Pombu()});
            identity.PlayerId="Other";server.GateSelection.SetResult(true);Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await pending);Assert.AreSame(baseline,client.Last);}
    }
    [Test] public async Task SameTeamDifferentCosmeticsSelectsOnceWithoutAnyNewCriticalHttpRoute()
    {
        Bind("ugs:Owner1");CharacterSkinRuntime.Select("popow","pombu-dragon");var server=new Server();server.SetSelection(Array.Empty<OnlineCharacterSkinChoice>());
        using(var session=Session(server)){await session.BeginOrRecoverAsync("popow",Whelps());Assert.AreEqual(1,server.SelectionBodies.Count);
            Assert.IsFalse(server.Calls.Any(c=>c=="inventory"||c=="purchase"));Assert.AreEqual("pombu-dragon",(string)JObject.Parse(server.SelectionBodies.Single())["skins"][0]["skinId"]);}
    }
    [Test] public async Task SameTeamAndSkinsKeepsFastEntryWithoutSelectionAndEmptyPreferenceUnequips()
    {
        Bind("ugs:Owner1");CharacterSkinRuntime.Select("popow","pombu-dragon");var server=new Server();server.SetSelection(new[]{Pombu()});
        using(var session=Session(server)){await session.BeginOrRecoverAsync("popow",Whelps());Assert.IsEmpty(server.SelectionBodies);}
        CharacterSkinRuntime.Select("popow","");server=new Server();server.SetSelection(new[]{Pombu()});
        using(var session=Session(server)){await session.BeginOrRecoverAsync("popow",Whelps());Assert.IsEmpty(JObject.Parse(server.SelectionBodies.Single())["skins"]);}
    }
    [Test] public async Task SessionFreezesPreferenceBeforeRecoveryAwaitAndRetainsItAcrossAmbiguousSelectionRetry()
    {
        Bind("ugs:Owner1");CharacterSkinRuntime.Select("popow","pombu-dragon");var server=new Server{GateRecovery=new TaskCompletionSource<bool>(),LoseSelection=true};
        using(var session=Session(server)){
            var pending=session.BeginOrRecoverAsync("popow",Whelps());CharacterSkinRuntime.Select("popow","");server.GateRecovery.SetResult(true);
            Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await pending);
            await session.BeginOrRecoverAsync("popow",Whelps());Assert.AreEqual(2,server.SelectionBodies.Count);Assert.AreEqual(server.SelectionBodies[0],server.SelectionBodies[1]);
            Assert.AreEqual("pombu-dragon",(string)JObject.Parse(server.SelectionBodies[0])["skins"][0]["skinId"]);}
    }
    [Test] public async Task WrongBoundLocalAccountProposesBaseAndRecoveredReservationNeverReselects()
    {
        Bind("ugs:Other");CharacterSkinRuntime.Select("popow","pombu-dragon");var server=new Server();
        using(var session=Session(server)){await session.BeginOrRecoverAsync("popow",Whelps());Assert.IsEmpty(JObject.Parse(server.SelectionBodies.Single())["skins"]);}
        Bind("ugs:Owner1");CharacterSkinRuntime.Select("popow","pombu-dragon");server=new Server{State="reserved"};
        using(var session=Session(server)){await session.BeginOrRecoverAsync("popow",Whelps());Assert.IsEmpty(server.SelectionBodies);Assert.IsFalse(server.Calls.Contains("progress"));}
    }
    static OnlineCanonicalDuelSession Session(Server server)=>new OnlineCanonicalDuelSession("https://fixture.invalid",new Identity(),Catalogue(),Reservation().Protocol,Reservation().Rules,server,server);
    sealed class Identity:IOnlineMatchResolverIdentity
    {public string PlayerId{get;set;}="Owner1";public Task<string> AccessTokenAsync(CancellationToken cancel){cancel.ThrowIfCancellationRequested();return Task.FromResult("fixture-token");}}
    sealed class Owner:ICharacterSkinOwnership
    {public string ProfileId{get;set;} public bool OwnsCharacter(string id)=>true;public bool OwnsEntitlement(string id)=>true;}
    sealed class Preferences:ICharacterSkinPreferences
    {readonly Dictionary<string,string> values=new Dictionary<string,string>();public string Read(string key)=>values.TryGetValue(key,out var value)?value:"";public void Write(string key,string value)=>values[key]=value;}
    static void Bind(string user)=>CharacterSkinRuntime.Bind(new Owner{ProfileId=user},new Preferences());
    sealed class Server:IOnlineAuthorityTransport,IOnlineLatencyTransport
    {
        readonly JObject profile=Profile();public readonly List<string> Calls=new List<string>(),SelectionBodies=new List<string>();
        public TaskCompletionSource<bool> GateSelection,GateRecovery;public bool DropEcho,LoseSelection;public string State="absent";
        readonly Dictionary<string,string> selections=new Dictionary<string,string>();
        public Server(){profile["revision"]=10;profile["selectedLoadout"]=JValue.CreateNull();}
        public void SetSelection(IEnumerable<OnlineCharacterSkinChoice> skins){profile["revision"]=11;profile["selectedLoadout"]=new JObject{["sourceRevision"]=10,["selection"]=new JObject{["monsterId"]="popow",["whelpIds"]=new JArray(Whelps()),["catalogueSha256"]=Catalogue().Sha256,["skins"]=JArray.Parse(OnlineCharacterSkinChoices.Json(skins))}};}
        string Reserved()=>Json(new JObject{["state"]="reserved",["matchId"]=Reservation().MatchId,["epoch"]=Reservation().Epoch});
        string View()=>State=="reserved"?Reserved():Json(new JObject{["activationId"]="fixture-activation",["nextSequence"]=1,["state"]=State,["ticketId"]=JValue.CreateNull(),["expires"]=9999999999999L,["room"]=JValue.CreateNull()});
        public async Task<OnlineAuthorityResponse> PostAsync(string url,string token,string body,int max,CancellationToken cancel)
        {
            var action=url.Substring(url.LastIndexOf('/')+1);Calls.Add(action);string result;
            switch(action){
                case "challenge":if(GateRecovery!=null)await GateRecovery.Task;result=State=="reserved"?Reserved():"{\"contract\":\"rooms-retention-2\",\"nonce\":\"fixture-nonce\",\"expiresAt\":9999999999999}";break;
                case "progress":result=Json(profile);break;
                case "loadout":SelectionBodies.Add(body);if(!selections.TryGetValue(body,out result)){
                    var s=JObject.Parse(body);var revision=(long)profile["revision"];Assert.AreEqual(revision,(long)s["revision"]);
                    var selected=new JObject{["monsterId"]=s["monsterId"],["whelpIds"]=s["whelpIds"],["catalogueSha256"]=s["catalogueSha256"]};
                    if(s["skins"]!=null&&!DropEcho)selected["skins"]=s["skins"];profile["revision"]=revision+1;profile["selectedLoadout"]=new JObject{["sourceRevision"]=revision,["selection"]=selected};
                    result=Json(profile);selections.Add(body,result);}
                    if(GateSelection!=null)await GateSelection.Task;if(LoseSelection){LoseSelection=false;throw new InvalidOperationException("fixture response lost");}break;
                case "activate":State="idle";result=View();break;case "queue":State="reserved";result=Reserved();break;
                case "status":result=View();break;case "leave":State="absent";result="{\"state\":\"left\"}";break;
                default:throw new AssertionException(action);
            }
            return new OnlineAuthorityResponse{Status=200,ContentType="application/json",Body=result};
        }
        public Task<OnlineLatencySample> MeasureAsync(string url,CancellationToken cancel)
        {var r=Reservation();return Task.FromResult(new OnlineLatencySample(200,"application/json",Json(new JObject{["schema"]=1,["region"]="beta-fixed",["protocol"]=r.Protocol,["content"]=r.Content,["rules"]=r.Rules}),20));}
        public Task<IOnlineAuthoritySocket> ConnectAsync(string url,string token,CancellationToken cancel)=>throw new AssertionException("No additional socket in entry");
    }
}
