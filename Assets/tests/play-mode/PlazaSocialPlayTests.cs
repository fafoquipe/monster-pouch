#if UNITY_EDITOR && !ERONYA_BOT_BETA
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class PlazaSocialPlayTests
{
    const string LanguageKey="monster-pouch.language";
    readonly string hash=new string('a',64);
    const string Id="g_11111111111111111111111111111111";
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    LocalGameUI ui;
    Binding binding;
    string savedLanguage;
    bool hadLanguage,wasSpanish;

    sealed class Binding : ICanonicalLobbyProfileBinding,IPlazaBinding,IGlobalStandingsBinding,IPlayerNameBinding,IPlazaWatchBinding
    {
        public string UserId=>"ugs:PlazaFixture";
        public bool IsCurrent { get; private set; }=true;
        public event Action Revoked;
        public void Revoke(){IsCurrent=false;Revoked?.Invoke();}
        public void Dispose(){IsCurrent=false;}
        readonly string hash;
        public Binding(string hash){this.hash=hash;}
        public long Balance=10,Revision=12;
        public int Reads,Charges,Attempts,Sends,Flag,SendAttempts;
        public bool Accepted,LostReply=true;
        public string Request,Problem,Title="",Code="",Access="",Description="",SendId;
        public bool DropSendResponses;
        public string External;
        public bool Pending;
        public string ZephRank="member"; public long Minimum,Policy=1;
        public TaskCompletionSource<PlazaSnapshot> Deferred;
        public CancellationToken InFlight;
        readonly List<PlazaMessage> messages=new List<PlazaMessage>();
        public Task<OnlineCanonicalProfile> ReadAsync(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            return Task.FromResult((OnlineCanonicalProfile)Activator.CreateInstance(typeof(OnlineCanonicalProfile),BindingFlags.Instance|BindingFlags.NonPublic,null,
                new object[]{new object(),"fixture-profile:"+Revision,UserId,hash,Revision,65L,350L,75L,25L,Balance,
                    new[]{"cael"},Array.Empty<OnlineCanonicalAbilityAccess>(),3,19,Array.Empty<string>(),Array.Empty<string>(),
                    null,new string('b',64),null},null));
        }
        public string Cursor;
        public TaskCompletionSource<bool> PendingWatch;
        public CancellationToken Listening;
        public Task<bool> WatchPlazaAsync(string room,string cursor,CancellationToken cancel)
        {
            if(room!=Code||!Accepted)Problem="listener outside chat";
            Cursor=cursor;Listening=cancel;
            var pending=PendingWatch=new TaskCompletionSource<bool>();
            cancel.Register(()=>pending.TrySetCanceled());
            return pending.Task;
        }
        public void Incoming(string id,string text)
        {
            messages.Add(new PlazaMessage(id,"p_sera",text,1798045095100+messages.Count));
            PendingWatch.SetResult(true);
        }
        public int NameChanges;
        public string ChosenName="Player One";
        public bool LoseRenameReply;
        public Task<PlayerNameState> NameViewAsync(string hint,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            return Task.FromResult(new PlayerNameState("p_self",ChosenName,NameChanges>0,NameChanges<2,Balance,Revision));
        }
        public Task<PlayerNameState> RenameAsync(PlayerNameState quote,string name,bool confirmed,CancellationToken cancel)
        {
            if(quote.Revision!=Revision||NameChanges>=2!=confirmed||name==ChosenName||confirmed&&Balance<100)
            {Problem="bad rename";throw new InvalidOperationException();}
            NameChanges++;ChosenName=name;Revision++;if(confirmed)Balance-=100;
            if(LoseRenameReply)return Task.FromException<PlayerNameState>(new TimeoutException());
            return NameViewAsync("",cancel);
        }
        public int GlobalReads;
        public Task<GlobalStandings> ReadGlobalStandingsAsync(string name,string avatar,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();GlobalReads++;
            return Task.FromResult(new GlobalStandings("p_self",State().World));
        }
        public PlazaSnapshot State()
        {
            var group=Code==""?Array.Empty<PlazaMember>():new[]{
                new PlazaMember("p_zeph","Brisa","zephalontropo",1890,false,false,role:ZephRank),
                new PlazaMember("p_sera","Sol","serya",1890,false,false),
                new PlazaMember("p_self","Fafo","miko",65,true,false)};
            var league=new[]{new PlazaMember("p_sera","Sol","serya",1890,false,false),
                new PlazaMember("p_zeph","Brisa","zephalontropo",1890,false,false),new PlazaMember("p_cael","Norte","cael",1500,false,false)};
            var listings=External==null||Code!=""?null:new[]{new PlazaListing(Id,"El Faro",6,External,3780,Pending,new[]{
                new PlazaMember("p_zeph","Brisa","zephalontropo",1890,true,false),
                new PlazaMember("p_sera","Sol","serya",1890,false,false)},"Nos reunimos al caer el sol.",Pending?77:0)};
            return new PlazaSnapshot("p_self",Balance,Revision,Code,Title,Flag,Accepted,group,messages.ToArray(),league,Access,listings,null,Description,minimum:Minimum,policyRevision:Code==""?0:Policy,
                events:Accepted?new[]{
                    new PlazaEvent("e_00000000000000000000000000000001","join","Brisa","",0,1798045070897),
                    new PlazaEvent("e_00000000000000000000000000000002","below","Norte","",1500,1798045081897),
                    new PlazaEvent("e_00000000000000000000000000000003","leave","Norte","",0,1798045082897),
                    new PlazaEvent("e_00000000000000000000000000000004","kick","Alba","Fafo",0,1798045091897)}:null);
        }
        public Task<PlazaSnapshot> RequestPlazaAsync(string action,string id,string room,string name,string avatar,string text,string target,int flag,long revision,CancellationToken cancel,string description="")
        {
            cancel.ThrowIfCancellationRequested();
            if(action=="view"){Reads++;if(room!="")Problem="view must resolve the current room";}
            else if(action=="create")
            {
                Attempts++;
                if(Deferred!=null){InFlight=cancel;return Deferred.Task;}
                if(Request==null)
                {
                    if(revision!=Revision||Balance<5||room!="")Problem="wrong revision";
                    Request=id;Balance-=5;Charges++;Revision++;
                    Code="CDEF234567";Title=text;Flag=flag;Description=description;Access=target;
                    messages.Add(new PlazaMessage("m_1","p_zeph","La Plaza está lista. ¿Quién juega?",1798045080897));
                    messages.Add(new PlazaMessage("m_2","p_sera","Voy con Serya.",1798045090897));
                    if(LostReply)return Task.FromException<PlazaSnapshot>(new OperationCanceledException("response timed out after commit"));
                }
                else if(id!=Request||text!=Title||revision+1!=Revision||flag!=Flag||room!=""||description!=Description||target!=Access)Problem="retry did not replay original intent";
            }
            else if(action=="join"){Title="La Arboleda";Code=room;Flag=2;Access="code";}
            else if((action=="apply"||action=="withdraw")&&room==""&&target==Id&&External=="request")
            {if(revision!=(action=="withdraw"?77:0))Problem="wrong ticket";Pending=action=="apply";}
            else if(action=="enter"&&room==""&&target==Id&&External=="open"){Title="El Faro";Code="CDEF234567";Flag=6;Access="open";}
            else if(room!=Code||Code=="")Problem="wrong group";
            else if(action=="describe")Description=text;
            else if(action=="retitle"&&revision==Policy&&target==""&&flag==0){Title=text;Policy++;}
            else if((action=="veteran"||action=="deputy"||action=="member")&&target=="p_zeph"&&revision==Policy){ZephRank=action;Policy++;}
            else if(action=="minimum"&&revision==Policy){Minimum=long.Parse(text);Policy++;}
            else if(action=="access"&&revision==Policy){Access=target;Policy++;}
            else if(action=="rules"&&text=="plaza-rules-1")Accepted=true;
            else if(action=="send"&&Accepted)
            {
                SendAttempts++;
                if(id!=SendId){SendId=id;Sends++;messages.Add(new PlazaMessage("m_sent","p_self",text,1798045094999));}
                if(DropSendResponses&&SendAttempts<=2)return Task.FromException<PlazaSnapshot>(new TimeoutException());
            }
            else Problem="unexpected "+action;
            return Task.FromResult(State());
        }
    }

    [UnitySetUp] public IEnumerator Load()
    {
        wasSpanish=GameText.Spanish;hadLanguage=PlayerPrefs.HasKey(LanguageKey);savedLanguage=PlayerPrefs.GetString(LanguageKey);
        account=new EronyaMapTestAccount(0);
        view=new InteractionCaptureGameView();yield return view.Open(393,852);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        float until=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        GameText.SetLanguage(true);ui.CloseModal();ui.OpenHome();yield return null;
        binding=new Binding(hash);
        ui.ConfigureCanonicalLobbyProjection(hash,_=>Task.FromResult<ICanonicalLobbyProfileBinding>(binding));
        yield return new WaitForSecondsRealtime(.55f);
        Assert.AreEqual(2,ui.MenuTab);Assert.AreEqual(10,ui.CanonicalLobbyProjection.Profile.EarnedSaturnkens);
    }
    [UnityTearDown] public IEnumerator Restore()
    {
        if(ui!=null)ui.CloseModal();
        account?.Dispose();
        GameText.SetLanguage(wasSpanish);
        if(hadLanguage)PlayerPrefs.SetString(LanguageKey,savedLanguage);else PlayerPrefs.DeleteKey(LanguageKey);
        PlayerPrefs.Save();view?.RestoreSelection();yield return null;
        if(view!=null)yield return view.WaitForRestoration();
    }
    Transform Item(string name)=>ui.CanvasRoot.GetComponentsInChildren<Transform>().SingleOrDefault(t=>t.name==name);
    T Control<T>(string name) where T:Component
    {
        var slot=Item(name);Assert.NotNull(slot,"Missing "+name+" on "+ui.MenuPage);
        var c=slot.GetComponent<T>();Assert.NotNull(c,name);return c;
    }
    void Click(string name){var b=Control<Button>(name);Assert.IsTrue(b.IsInteractable(),name);b.onClick.Invoke();}
    IEnumerator Capture(string name)
    {
        string dir=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(string.IsNullOrEmpty(dir))yield break;
        Directory.CreateDirectory(dir);yield return new WaitForEndOfFrame();
        var pic=ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(dir,"plaza-"+name+".png"),pic.EncodeToPNG());Object.Destroy(pic);
    }
    IEnumerator Open()
    {
        Click("nav-PLAZA");yield return new WaitForSecondsRealtime(.75f);
        Assert.AreEqual("plaza",ui.MenuPage);Assert.Greater(binding.Reads,0);
        Assert.IsNull(Item("Standings title"));
    }
    [UnityTest] public IEnumerator LiveChatRendersPeerMessagesOnceWithoutLosingDraftAndStopsOutside()
    {
        binding.Code="ABCDEFGH23";binding.Title="La Arboleda";binding.Access="request";binding.Accepted=true;
        yield return Open();
        Assert.NotNull(binding.PendingWatch);Assert.AreEqual("",binding.Cursor);
        var input=Control<InputField>("Plaza message input");
        input.text="Aún estoy escribiendo";
        Assert.IsNull(Item("Plaza refresh"));
        foreach(var id in new[]{"m_first","m_second"})
        {
            string message="Nuevo "+id;
            binding.Incoming(id,message);
            for(int i=0;i<60&&binding.Cursor!=id;i++)yield return null;
            Assert.AreEqual(id,binding.Cursor);
            Assert.AreSame(input,Control<InputField>("Plaza message input"));
            Assert.AreEqual("Aún estoy escribiendo",input.text);
            Assert.AreEqual(1,ui.CanvasRoot.GetComponentsInChildren<Text>().Count(t=>t.text==message));
        }
        var listening=binding.Listening;
        ui.NavigateMenu(2);yield return new WaitForSecondsRealtime(.72f);
        Assert.IsTrue(listening.IsCancellationRequested);Assert.Zero(binding.Sends);Assert.IsNull(binding.Problem);
    }
    [UnityTest] public IEnumerator PlayerNameFirstChangeFreeThenExplicitPriceAndNoDoubleSpend()
    {
        binding.Balance=105;binding.Revision++;
        yield return ui.RefreshCanonicalLobbyProfileAsync();
        Click("Lobby settings");yield return null;Click("Open settings");yield return null;
        Click("Settings rename");yield return null;
        Assert.False(Control<Button>("Save player name").interactable);
        Control<InputField>("Player name").text="Cael";Click("Save player name");yield return null;
        Assert.AreEqual(1,binding.NameChanges);Assert.AreEqual(105,binding.Balance);
        Click("Settings rename");yield return null;
        Control<InputField>("Player name").text=" Cael ";Assert.False(Control<Button>("Save player name").interactable);
        Control<InputField>("Player name").text="Arce";yield return Capture("nombre-gratis");Click("Save player name");yield return null;
        Assert.AreEqual(2,binding.NameChanges);Assert.AreEqual(105,binding.Balance);
        Click("Settings rename");yield return null;
        Control<InputField>("Player name").text="Luna";Click("Save player name");yield return null;
        yield return Capture("nombre-precio");
        Assert.AreEqual("Arce",binding.ChosenName);Click("Cancel player name");yield return null;
        Assert.AreEqual(2,binding.NameChanges);Assert.AreEqual(105,binding.Balance);
        Assert.AreEqual("Luna",Control<InputField>("Player name").text);
        Click("Save player name");yield return null;
        binding.LoseRenameReply=true;
        var confirm=Control<Button>("Confirm player name");confirm.onClick.Invoke();confirm.onClick.Invoke();yield return null;
        Assert.AreEqual("Luna",binding.ChosenName);Assert.AreEqual(3,binding.NameChanges);Assert.AreEqual(5,binding.Balance);
        Assert.AreEqual(5,ui.CanonicalLobbyProjection.Profile.EarnedSaturnkens);
        Click("Settings rename");yield return null;
        Control<InputField>("Player name").text="Faro";Assert.False(Control<Button>("Save player name").interactable);
        yield return Capture("nombre-saldo");
        binding.Revoke();yield return null;
        Assert.IsNull(Item("Player name"));Assert.IsNull(binding.Problem);
    }
    [UnityTest] public IEnumerator OwnerCanRenamePlazaWithoutSpendingPlayerChanges()
    {
        binding.Code="ABCDEFGH23";binding.Title="La Arboleda";binding.Access="request";binding.Accepted=true;
        yield return Open();
        Click("Plaza members");yield return null;Click("Plaza edit title");yield return null;
        var field=Control<InputField>("Plaza edit title input");
        Assert.AreEqual("La Arboleda",field.text);
        field.text="Las Hojas";yield return Capture("titulo");Click("Plaza save title");yield return null;yield return null;
        Assert.AreEqual("Las Hojas",binding.Title);Assert.AreEqual(2,binding.Policy);
        Assert.Zero(binding.NameChanges);Assert.Zero(binding.Charges);Assert.AreEqual(10,binding.Balance);
        Assert.IsNull(binding.Problem);
    }
    [UnityTest] public IEnumerator CreateOnceAfterTimeoutChatAndStandingsAboveRoyalCourt()
    {
        Assert.IsTrue(ui.BeginMenuSwipe(new Vector2(-Screen.width*.2f,0)));
        yield return new WaitForSecondsRealtime(.45f);Assert.Zero(binding.Reads);
        ui.CancelMenuSwipe();yield return new WaitForSecondsRealtime(.5f);
        Assert.AreEqual(2,ui.MenuTab);Assert.Zero(binding.Reads);
        yield return Open();
        Control<InputField>("Plaza name input").text="La Arboleda";
        Control<InputField>("Plaza description input").text="Un refugio para los viajeros de Naturalis.";
        Click("Plaza create mode request");yield return null;
        Control<ScrollRect>("Plaza entry scroll").verticalNormalizedPosition=0;yield return null;
        yield return Capture("crear");Click("Plaza creation flag");yield return null;
        Assert.AreEqual(9,ui.CanvasRoot.GetComponentsInChildren<Button>().Count(b=>b.name.StartsWith("Plaza flag ",StringComparison.Ordinal)&&char.IsDigit(b.name[b.name.Length-1])));
        yield return Capture("banderas");Click("Plaza flag 4");yield return null;
        Click("Plaza create");yield return null;
        Assert.Zero(binding.Attempts);Assert.AreEqual(10,binding.Balance);
        yield return Capture("confirmar");Click("Plaza confirm cost");yield return null;yield return null;
        Assert.IsNull(binding.Problem);Assert.AreEqual(2,binding.Attempts);Assert.AreEqual(1,binding.Charges);
        Assert.AreEqual("request",binding.Access);Assert.AreEqual("Un refugio para los viajeros de Naturalis.",binding.Description);
        Assert.AreEqual(4,binding.Flag);Assert.AreEqual(5,ui.CanonicalLobbyProjection.Profile.EarnedSaturnkens);
        Assert.IsNull(Item("Plaza send"));yield return Capture("normas");
        Click("Plaza accept rules");yield return null;
        binding.DropSendResponses=true;
        var input=Control<InputField>("Plaza message input");input.text="¡Vamos!";Click("Plaza send");yield return null;
        Assert.AreEqual(2,binding.SendAttempts);Assert.AreEqual("¡Vamos!",input.text);
        Click("Plaza send");yield return null;Assert.AreEqual(3,binding.SendAttempts);
        Assert.IsNull(binding.Problem);Assert.AreEqual(1,binding.Sends);
        Assert.NotNull(Item("Plaza message m_sent"));Assert.NotNull(Item("Plaza message m_1"));
        Assert.IsNull(Item("Standings title"));
        var notices=ui.CanvasRoot.GetComponentsInChildren<Text>().Where(t=>t.name=="Plaza event caption").Select(t=>t.text).ToArray();
        CollectionAssert.AreEqual(new[]{"Brisa se ha unido a la Plaza.","Norte bajó de las 1.500 copas.","Norte ha abandonado la Plaza.","Alba fue expulsado por Fafo."},notices);
        yield return Capture("chat");
        Click("Plaza members");yield return null;
        Assert.IsNull(Item("Plaza copy code"));Assert.IsNull(Item("Plaza requests heading"));
        yield return Capture("miembros");
        Click("Plaza member p_zeph");yield return null;
        Assert.False(Control<Button>("Plaza rank member").interactable);
        Click("Plaza rank veteran");yield return null;Click("Plaza rank confirm");yield return null;yield return null;
        Assert.AreEqual("veteran",binding.ZephRank);
        Click("Plaza members");yield return null;
        Click("Plaza member p_zeph");yield return null;yield return Capture("rangos");
        Click("Plaza rank deputy");yield return null;Click("Plaza rank confirm");yield return null;yield return null;
        Assert.AreEqual("deputy",binding.ZephRank);Assert.AreEqual(1,binding.Charges);
        Click("Plaza members");yield return null;yield return Capture("subjefe");
        Click("Plaza edit description");yield return null;
        Control<InputField>("Plaza edit description input").text="Bienvenidos a La Arboleda";
        Click("Plaza save description");yield return null;
        Assert.AreEqual("Bienvenidos a La Arboleda",binding.Description);Assert.AreEqual(1,binding.Charges);
        CloseSheet();yield return null;Click("Plaza members");yield return null;Click("Plaza edit access");yield return null;
        Click("Plaza more trophies");yield return null;yield return Capture("requisito");
        Click("Plaza save minimum");yield return null;yield return null;
        Assert.AreEqual(50,binding.Minimum);Assert.AreEqual(1,binding.Charges);
        Click("Plaza members");yield return null;Click("Plaza edit access");yield return null;
        Click("Plaza access mode open");yield return null;Assert.AreEqual("open",binding.Access);Assert.AreEqual(1,binding.Charges);
        CloseSheet();
        yield return null;ui.NavigateMenu(2);yield return new WaitForSecondsRealtime(.6f);
        Assert.AreEqual(2,ui.MenuTab);int reads=binding.Reads;
        yield return new WaitForSecondsRealtime(3);Assert.AreEqual(reads,binding.Reads,"background polling");
        ui.OpenProgressionRoad();yield return null;yield return null;
        var road=Object.FindFirstObjectByType<ProgressionRoadScreen>();Assert.NotNull(road);
        var scroll=road.RoadScroll;
        var jump=road.GetComponentsInChildren<Button>().Single(b=>b.name=="Go to global standings");
        Assert.AreEqual(0,binding.GlobalReads);
        Assert.IsTrue(jump.GetComponentsInChildren<Image>().Any(i=>i.sprite!=null&&i.sprite.name=="global-top"));
        jump.onClick.Invoke();Assert.AreEqual(1f,scroll.verticalNormalizedPosition,.001f);
        yield return new WaitForSecondsRealtime(.5f);
        Assert.AreEqual(reads,binding.Reads,"Road must not fetch social data");Assert.Greater(binding.GlobalReads,0);Assert.AreEqual(1,binding.Charges);
        var ranks=road.GetComponentsInChildren<Text>().Where(t=>t.name=="Rank").Select(t=>t.text).ToArray();
        CollectionAssert.AreEqual(new[]{"1","1","3"},ranks);
        Assert.False(road.GetComponentsInChildren<Button>().Any(b=>b.name=="My Plaza"||b.name=="World"));
        CollectionAssert.Contains(road.GetComponentsInChildren<Text>().Select(t=>t.text).ToArray(),"TOP GLOBAL");
        Assert.False(road.GetComponentsInChildren<Text>().Any(t=>t.text.ToUpperInvariant().Contains("PLAZA")));
        var world=road.GetComponentsInChildren<Text>().Where(t=>t.name=="Member").Select(t=>t.text).ToArray();
        CollectionAssert.Contains(world,"Norte");CollectionAssert.DoesNotContain(world,"Fafo");
        yield return Capture("mundial");Assert.IsNull(binding.Problem);
        var logo=road.GetComponentsInChildren<Image>().Single(i=>i.name=="Global ranking emblem");
        Assert.IsTrue(logo.preserveAspect);Assert.AreEqual("global-top",logo.sprite.name);
        road.Close();yield return null;GameText.SetLanguage(false);
        ui.OpenProgressionRoad();yield return null;yield return null;
        road=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        road.GetComponentsInChildren<Button>().Single(b=>b.name=="Go to global standings").onClick.Invoke();
        yield return null;yield return null;
        Assert.AreEqual("GLOBAL TOP",road.GetComponentsInChildren<Text>().Single(t=>t.name=="Standings title").text);
        Assert.AreEqual(reads,binding.Reads);
        yield return Capture("global-en");
    }
    void CloseSheet()=>typeof(LocalGameUI).GetMethod("ClosePlazaSheet",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(ui,null);
    [UnityTest] public IEnumerator OutsidePlayersCanInspectRosterAndRequestOrWithdrawWithoutReadingChat()
    {
        binding.External="request";yield return Open();
        var row=Control<Button>("Plaza listing "+Id);
        Assert.IsTrue(row.GetComponentsInChildren<Text>().Any(t=>new string(t.text.Where(char.IsDigit).ToArray()).StartsWith("3780")));
        Assert.AreEqual(2,row.GetComponentsInChildren<PlayerAvatarGraphic>().Length);
        Assert.IsTrue(row.GetComponentsInChildren<PlayerAvatarGraphic>().All(a=>a.CharacterId!=LobbyAvatarSelection.DefaultId));
        yield return Capture("directorio");
        Click(row.name);yield return null;
        var captions=ui.CanvasRoot.GetComponentsInChildren<Text>().Select(t=>t.text).ToArray();
        CollectionAssert.Contains(captions,"Nos reunimos al caer el sol.");
        CollectionAssert.Contains(captions,"Brisa");CollectionAssert.Contains(captions,"Sol");
        yield return Capture("ficha");
        Click("Plaza listing action");yield return null;Assert.True(binding.Pending);
        Assert.IsNull(Item("Plaza message input"));Assert.IsNull(Item("Plaza chat scroll"));
        if(Item("Plaza listing action")==null){Click(row.name);yield return null;}
        Click("Plaza listing action");yield return null;
        Assert.False(binding.Pending);Assert.IsEmpty(binding.Code);Assert.Zero(binding.Charges);Assert.IsNull(binding.Problem);
    }
    [UnityTest] public IEnumerator OpenAdmissionIsFreeAndRequiresChatRules()
    {
        binding.External="open";yield return Open();
        Click("Plaza listing "+Id);yield return null;
        Click("Plaza listing action");yield return null;
        Assert.AreEqual("open",binding.Access);Assert.NotNull(Item("Plaza accept rules"));
        Assert.IsNull(Item("Plaza message input"));Assert.IsFalse(binding.Accepted);Assert.Zero(binding.Charges);Assert.IsNull(binding.Problem);
    }
    [UnityTest] public IEnumerator JoinIsFreeEvenWhenCreateIsUnaffordable()
    {
        binding.Balance=0;binding.Revision++;
        yield return Open();
        Control<InputField>("Plaza name input").text="La Arboleda";
        Assert.IsFalse(Control<Button>("Plaza create").IsInteractable());
        Control<InputField>("Plaza code input").text="CDEF234567";Click("Plaza join");
        yield return null;Assert.NotNull(Item("Plaza accept rules"));Assert.AreEqual("CDEF234567",binding.Code);
        Assert.Zero(binding.Attempts);Assert.Zero(binding.Charges);Assert.Zero(binding.Balance);Assert.IsNull(binding.Problem);
    }
    [UnityTest] public IEnumerator RevocationCancelsPendingPurchaseWithoutRetryOrLeak()
    {
        yield return Open();
        binding.Deferred=new TaskCompletionSource<PlazaSnapshot>();
        Control<InputField>("Plaza name input").text="Prueba";Click("Plaza create");yield return null;
        Click("Plaza confirm cost");yield return null;Assert.AreEqual(1,binding.Attempts);
        binding.Revoke();yield return null;Assert.True(binding.InFlight.IsCancellationRequested);
        binding.Deferred.SetException(new OperationCanceledException());yield return null;yield return null;
        Assert.AreEqual(1,binding.Attempts);Assert.IsNull(Item("Plaza message input"));
        Assert.IsNull(ui.CanonicalLobbyProjection.Profile);
    }
}
#endif
