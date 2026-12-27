using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Native UI acceptance tests. No real account, purchase service or scene save.
public sealed class QuickShopPouchPlayTests
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly PropertyInfo[] Overrides = new[] { "GuestProfileDirectoryOverride", "ProgressionDirectoryOverride", "DeckDirectoryOverride" }
        .Select(n => typeof(LocalGameUI).GetProperty(n, BindingFlags.Static | BindingFlags.NonPublic)).ToArray();
    readonly string[] keys = { "monster-pouch.language", "monster-pouch.player-name", CardTableTheme.PreferenceKey,
        CardTableTheme.LobbyPreferenceKey, "monster-pouch.progress.v1", "monster-pouch.decks.v1", "monster-pouch.monster", "monster-pouch.whelps" };
    string root, identity; string[] previous, saved; bool[] existed;
    bool preferencesCaptured, overridesCaptured, spanish;
    bool hadEffects, hadMusic; float effects, music;
    MatchConfig catalogue; LocalGameUI ui; InteractionCaptureGameView view;
    string Guest => Path.Combine(root, "Guest");
    string Primary => Path.Combine(Guest, "guest-profile.json");
    LocalGuestProfileStore Store => new LocalGuestProfileStore(Guest);

    [SetUp] public void Setup()
    {
        root = Path.Combine(Path.GetTempPath(), "MonsterPouchQuickShopQA", Guid.NewGuid().ToString("N"));
        Assert.IsTrue(Overrides.All(p => p != null), "Account isolation hooks must exist before loading the scene.");
        previous = Overrides.Select(p => (string)p.GetValue(null)).ToArray(); overridesCaptured = true;
        Overrides[0].SetValue(null, Guest); Overrides[1].SetValue(null, Path.Combine(root, "Progress"));
        Overrides[2].SetValue(null, Path.Combine(root, "Decks"));
        saved = keys.Select(PlayerPrefs.GetString).ToArray(); existed = keys.Select(PlayerPrefs.HasKey).ToArray();
        spanish = GameText.Spanish;
        hadEffects = PlayerPrefs.HasKey("monster-pouch.volume"); effects = PlayerPrefs.GetFloat("monster-pouch.volume");
        hadMusic = PlayerPrefs.HasKey("monster-pouch.music-volume"); music = PlayerPrefs.GetFloat("monster-pouch.music-volume");
        preferencesCaptured = true;
        foreach (string key in keys) PlayerPrefs.DeleteKey(key);
        GameText.SetLanguage(true);
        catalogue = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        var profile = Store.OpenOrCreate(false); identity = profile.ProfileId;
        Assert.IsEmpty(profile.GetOwnedCharacterIds());
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected, Store.ChooseStarter(catalogue, "cael"));
        profile = Store.Reload();
        CollectionAssert.AreEquivalent(new[] { "cael", "arboreo", "guarda-veterano" }, profile.GetOwnedCharacterIds(), "Cael + Brol + Veldor use their stable catalogue IDs.");
        foreach (string id in profile.GetOwnedCharacterIds()) AssertThreeTricks(profile, id);
        // A valid persisted tutorial permutation, chosen to exercise the Monster
        // branch deterministically rather than intermittently missing extra text.
        profile.QuickTutorialRewardOrder = new List<string> { "anuik", "antidota", "flo", "rosie", "kayon" };
        typeof(LocalGuestProfileStore).GetMethod("Save", PrivateInstance).Invoke(Store, new object[] { profile });
        foreach (string module in new[] { GuestTutorialModules.FirstContact, GuestTutorialModules.SimpleCombat })
            Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed, Store.CompleteTutorialModule(module, catalogue));
        Assert.AreEqual(GuestTutorialModules.ProgressionCollection, Store.Reload().NextTutorialModuleId);
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        // Restore isolation synchronously in finally even if a UI callback fails.
        try
        {
            if (ui != null) { ui.gameObject.SetActive(false); Object.Destroy(ui.gameObject); ui = null; }
            yield return null; // Finish OnDestroy while temporary directory overrides still apply.
        }
        finally
        {
            view?.RestoreSelection();
            if (overridesCaptured) for (int i = 0; i < Overrides.Length; i++) Overrides[i].SetValue(null, previous[i]);
            if (preferencesCaptured)
            {
                if (identity != null)
                {
                    PlayerPrefs.DeleteKey(LobbyAvatarSelection.PreferenceKey(identity));
                    PlayerPrefs.DeleteKey("monster-pouch.lobby.mode." + identity);
                }
                GameText.SetLanguage(spanish);
                for (int i = 0; i < keys.Length; i++)
                    if (existed[i]) PlayerPrefs.SetString(keys[i], saved[i]); else PlayerPrefs.DeleteKey(keys[i]);
                if (hadEffects) PlayerPrefs.SetFloat("monster-pouch.volume", effects); else PlayerPrefs.DeleteKey("monster-pouch.volume");
                if (hadMusic) PlayerPrefs.SetFloat("monster-pouch.music-volume", music); else PlayerPrefs.DeleteKey("monster-pouch.music-volume");
                PlayerPrefs.Save();
            }
            if (catalogue != null) Object.Destroy(catalogue);
        }
        yield return null;
        // OnDestroy has finished before deleting the temporary account.
        string prefix = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MonsterPouchQuickShopQA")) + Path.DirectorySeparatorChar;
        string target = Path.GetFullPath(root);
        Assert.IsTrue(target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (Directory.Exists(target)) Directory.Delete(target, true);
        if (view != null) yield return view.WaitForRestoration();
    }

    IEnumerator Load(int width, int height)
    {
        view = new InteractionCaptureGameView(); yield return view.Open(width, height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity"); yield return null; yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>(); Assert.IsNotNull(ui); ui.Match.enabled = false;
        float deadline = Time.realtimeSinceStartup + 15;
        while (LoadingArtworkScreen.IsBlocking && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        ui.Match.Menu(); ui.CloseModal(); Call("UpdateLayout"); ui.RenderPage(); yield return null;
        var config = (GuestPouchRoomConfiguration)Call("PouchRoomConfiguration");
        Assert.AreEqual(4, config.Version); Assert.AreEqual(200, config.BasicCharacterChanceBasisPoints);
    }
    object Call(string method, params object[] args)
    {
        var info = typeof(LocalGameUI).GetMethod(method, PrivateInstance);
        Assert.IsNotNull(info, method); return info.Invoke(ui, args);
    }
    Button FindButton(string name) => ui.CanvasRoot.GetComponentsInChildren<Button>().Last(b => b.name == name && b.gameObject.activeInHierarchy);
    RectTransform FindRect(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Last(r => r.name == name && r.gameObject.activeInHierarchy);
    Text[] Texts(Transform parent) => parent.GetComponentsInChildren<Text>().Where(t => t.gameObject.activeInHierarchy).ToArray();
    void AssertIconCurrencyOnly(Transform parent)
    {
        foreach(var label in Texts(parent))
            foreach(string word in new[]{"earthkens","sunkens","saturnkens"})
                Assert.IsFalse(label.text.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0,
                    "Currency names must be rendered as icons, not text: "+label.text);
    }
    void AssertCurrencyIcon(Transform parent,string icon)
    {
        var expected=Resources.Load<Sprite>("MonsterPouch/UI/Lobby/Header/"+icon);Assert.IsNotNull(expected);
        Assert.IsTrue(parent.GetComponentsInChildren<Image>().Any(i=>i.gameObject.activeInHierarchy&&i.sprite==expected),
            "Missing actual currency icon "+icon+" in "+parent.name);
    }
    void AssertResourceCentered(Transform parent,string icon,string amountName)
    {
        Canvas.ForceUpdateCanvases();
        var sprite=Resources.Load<Sprite>("MonsterPouch/UI/Lobby/Header/"+icon);
        var image=parent.GetComponentsInChildren<Image>().Single(i=>i.sprite==sprite);
        var point=RectTransformUtility.WorldToScreenPoint(null,image.rectTransform.TransformPoint(image.rectTransform.rect.center));
        Assert.That(point.x,Is.EqualTo(Screen.width*.5f).Within(4),"Resource must be horizontally centered.");
        Assert.That(point.y,Is.EqualTo(Screen.height*.5f).Within(4),"Resource must be vertically centered.");
        var iconCorners=new Vector3[4];image.rectTransform.GetWorldCorners(iconCorners);
        var quantity=Texts(parent).Single(t=>t.name==amountName);var quantityCorners=new Vector3[4];quantity.rectTransform.GetWorldCorners(quantityCorners);
        Assert.Less(RectTransformUtility.WorldToScreenPoint(null,quantityCorners[2]).y,RectTransformUtility.WorldToScreenPoint(null,iconCorners[0]).y,"Quantity belongs below the resource.");
        Assert.IsNotNull(parent.GetComponentInChildren<CaseCelebrationGraphic>(),"Preserve the pouch reward glow.");
    }
    void AssertThreeTricks(LocalGuestProfile profile, string id)
    {
        Assert.AreEqual(3, catalogue.Get(id).Tricks.Length, id);
        CollectionAssert.AreEquivalent(catalogue.Get(id).Tricks.Select(t => t.Id), profile.GetOwnedAbilityIds(id));
    }
    void AssertInvisibleControls(RectTransform modal)
    {
        Canvas.ForceUpdateCanvases();
        foreach(var graphic in modal.GetComponentsInChildren<MaskableGraphic>())
            Assert.IsNotNull(graphic.GetComponent<CanvasRenderer>(),graphic.name+" needs a native renderer.");
        var pouch=modal.GetComponentInChildren<CasePouchGraphic>();Assert.IsNotNull(pouch);Assert.IsNotNull(pouch.Artwork);
        var mesh=pouch.canvasRenderer.GetMesh();Assert.IsNotNull(mesh);
        Assert.IsTrue(pouch.HasAuthoredPoses&&pouch.HasContinuousMaterial,"Use the authored atlas and morph shader.");
        Assert.AreEqual(CasePouchMorphGuides.Columns*CasePouchMorphGuides.Rows,mesh.vertexCount);
        Assert.AreEqual((CasePouchMorphGuides.Columns-1)*(CasePouchMorphGuides.Rows-1)*6,mesh.triangles.Length);
        Assert.IsEmpty(Texts(modal), "The opening surface has no text, labels, counters or visible button captions.");
        var buttons = modal.GetComponentsInChildren<Button>(); Assert.AreEqual(1, buttons.Length);
        var image = buttons[0].targetGraphic as Image; Assert.IsNotNull(image);
        Assert.AreEqual(0, image.color.a, "The full-screen touch target must be invisible.");
    }
    IEnumerator Tap(string buttonName, Vector2 screenFraction)
    {
        Canvas.ForceUpdateCanvases();
        var button = FindButton(buttonName);
        var data = new PointerEventData(EventSystem.current) { pointerId = 91,
            position = new Vector2(Screen.width * screenFraction.x, Screen.height * screenFraction.y), button = PointerEventData.InputButton.Left };
        var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(data, hits);
        Assert.IsNotEmpty(hits, "A real screen raycast must reach the modal at " + screenFraction);
        if(!button.interactable)
        {
            Assert.IsTrue(hits[0].gameObject.transform.IsChildOf(button.transform.parent),"Early taps must stay inside the reward modal: "+hits[0].gameObject.name);
            ExecuteEvents.Execute(hits[0].gameObject,data,ExecuteEvents.pointerClickHandler);yield return null;yield break;
        }
        Assert.AreSame(button, hits[0].gameObject.GetComponentInParent<Button>(), "Another UI element must not intercept the full-screen touch: "+hits[0].gameObject.name);
        ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerDownHandler); yield return null;
        ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerClickHandler); yield return null;
    }
    IEnumerator WaitForReward(string modalName)
    {
        float deadline = Time.realtimeSinceStartup + 5;
        while (ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>() != null && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsNull(ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>());
        Assert.IsNotNull(FindRect(modalName));
    }
    IEnumerator CheckRewardGate(string modalName, string continueName)
    {
        yield return null; // The new modal must complete its first native layout before a screen tap.
        var next = FindButton(continueName); Assert.IsFalse(next.interactable);
        Assert.IsEmpty(next.GetComponentsInChildren<Text>(), "Continue is a transparent touch surface, without a button caption.");
        // A real early touch cannot dismiss the reward.
        yield return Tap(continueName, new Vector2(.94f, .94f));
        yield return new WaitForSecondsRealtime(.55f); Assert.IsFalse(next.interactable);
        Assert.IsNotNull(FindRect(modalName));
        yield return new WaitForSecondsRealtime(.5f);
        float readyDeadline=Time.realtimeSinceStartup+5;
        while(!next.interactable&&Time.realtimeSinceStartup<readyDeadline)yield return null;
        Assert.IsTrue(next.interactable,"Arrival must enable the full-screen continue target after its animation.");
    }
    [UnityTest] public IEnumerator TutorialOneTouch540x960() { yield return Tutorial(540, 960); }
    [UnityTest] public IEnumerator TutorialOneTouch1080x2400() { yield return Tutorial(1080, 2400); }
    IEnumerator Tutorial(int width, int height)
    {
        yield return Load(width, height);
        Assert.IsTrue(ui.StartNextTutorial()); yield return null;
        yield return CaseRoomTestGuest.Tap(FindButton("Tutorial blue pouch"));
        var flow = ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>(); Assert.IsNotNull(flow);
        var pouch = Store.Reload().TutorialPouches.Single();
        string claimed = File.ReadAllText(Primary);
        AssertInvisibleControls(FindRect("Case opening"));
        yield return new WaitForSecondsRealtime(1);
        Assert.AreEqual(0, flow.TapCount); Assert.AreEqual(0, flow.OpenAmount); Assert.IsFalse(flow.Committed);
        Assert.AreEqual(claimed, File.ReadAllText(Primary));
        yield return Capture("tutorial-closed");
        yield return Tap("Tap selected case", new Vector2(.02f, .98f));
        Assert.AreEqual(1, flow.TapCount); Assert.IsTrue(flow.Committed);
        yield return WaitForReward("Tutorial pouch reward");
        var profile = Store.Reload(); Assert.AreEqual("anuik", profile.TutorialPouches.Single().CharacterId);
        Assert.IsFalse(string.IsNullOrEmpty(profile.TutorialPouches.Single().OpenedUtc));
        Assert.AreEqual(1, profile.WalletEvents.Count(e => e.Id == pouch.Id));
        Assert.AreEqual(1, profile.CharacterUnlocks.Count(e => e.CharacterId == "anuik")); AssertThreeTricks(profile, "anuik");
        string committed = File.ReadAllText(Primary);
        yield return CheckRewardGate("Tutorial pouch reward", "Continue tutorial reward");
        yield return Capture("tutorial-character");
        var labels = Texts(FindRect("Tutorial pouch reward"));
        Assert.AreEqual(2, labels.Length, "A character reveal shows only its title and catalogue name, including the Monster branch.");
        Assert.IsTrue(labels.Any(t => t.text == catalogue.Get("anuik").DisplayName));
        yield return Tap("Continue tutorial reward", new Vector2(.02f, .02f));
        yield return null;
        Assert.IsNotNull(FindRect("Pouch room reward amount")); // Extra resources are a separate page.
        yield return CheckRewardGate("Tutorial pouch reward", "Continue tutorial reward");
        AssertIconCurrencyOnly(FindRect("Tutorial pouch reward"));
        var granted=profile.WalletEvents.Single(e=>e.Id==pouch.Id).Amounts;Assert.IsNotEmpty(granted);
        foreach(var amount in granted)
        {
            string icon=amount.Currency==PermanentCurrency.Earthcoins?"earthken":amount.Currency==PermanentCurrency.Suncoins?"sunken":"saturnken";
            AssertCurrencyIcon(FindRect("Tutorial pouch reward"),icon);
            AssertResourceCentered(FindRect("Tutorial pouch reward"),icon,"Pouch room reward amount");
            Assert.IsTrue(Texts(FindRect("Tutorial pouch reward")).Any(t=>t.text=="+"+amount.Amount));
        }
        yield return Capture("tutorial-resources");
        Assert.AreEqual(committed, File.ReadAllText(Primary));
        yield return Tap("Continue tutorial reward", new Vector2(.98f, .02f));
        yield return null; Call("ShowTutorialPouch"); yield return null;
        Assert.IsNull(ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>(), "A consumed tutorial case stays closed.");
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Tutorial pouch reward"),"The historical prize cannot be replayed.");
        Assert.AreEqual(committed, File.ReadAllText(Primary));
    }

    [UnityTest] public IEnumerator ShopThreeTouches540x960() { yield return Shop(540, 960); }
    [UnityTest] public IEnumerator ShopThreeTouches1080x2400() { yield return Shop(1080, 2400); }
    [UnityTest] public IEnumerator MachineThreeTouches540x960() => Shop(540,960,true);
    [UnityTest] public IEnumerator MachineThreeTouches1080x2400() => Shop(1080,2400,true);

    static string Percent(decimal value)=>value.ToString("0.####",System.Globalization.CultureInfo.InvariantCulture)+"%";
    void AssertShopOdds(RectTransform panel,GuestShopQuote quote)
    {
        var expected=new List<string>();
        void Pair(Func<GuestShopOddsRow,bool> match)
        {
            decimal Sum(GuestShopOddsRow[] rows)=>rows.Where(match).Sum(r=>r.Percentage);
            expected.Add(Percent(Sum(quote.NominalOdds))+" / "+Percent(Sum(quote.Odds)));
        }
        foreach(EconomyCharacterCategory category in Enum.GetValues(typeof(EconomyCharacterCategory)))
            Pair(r=>!string.IsNullOrEmpty(r.CharacterId)&&EconomyCharacterCatalog.CategoryOf(catalogue.Get(r.CharacterId))==category);
        var labels=Texts(panel);
        for(int i=0;i<3;i++)
        {
            var currency=(PermanentCurrency)i;
            var table=quote.Offer.EconomyTable;
            if(table.Weights[4+i]==0)continue;
            var amounts=(i==2?table.SaturnAmounts:table.SoftAmounts).Distinct().ToArray();
            CollectionAssert.AreEquivalent(amounts.Select(n=>n.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                labels.Where(t=>t.name=="Shop price "+currency).Select(t=>t.text),currency.ToString());
            foreach(var amount in amounts)
                Pair(r=>string.IsNullOrEmpty(r.CharacterId)&&r.Currency==currency&&r.Amount==amount);
        }
        CollectionAssert.AreEquivalent(expected,labels.Where(t=>t.text.Contains("% / ")&&t.text.EndsWith("%",StringComparison.Ordinal)).Select(t=>t.text));
        Assert.That(quote.Odds.Sum(r=>r.Percentage),Is.EqualTo(100m).Within(.00001m));
        Assert.That(quote.NominalOdds.Sum(r=>r.Percentage),Is.EqualTo(100m).Within(.00001m));
    }
    IEnumerator WaitForPose(CaseOpeningController flow,int step)
    {
        float deadline=Time.realtimeSinceStartup+5;
        while(flow.OpenAmount<step/3f&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.That(flow.OpenAmount,Is.EqualTo(step/3f).Within(.0001f));
        Assert.AreEqual(step,flow.TapCount);Assert.IsFalse(flow.Committed);
    }
    IEnumerator Shop(int width, int height,bool machine=false)
    {
        CaseRoomTestGuest.FinishTutorial(Store,catalogue);
        Assert.AreEqual(GuestVendingStatus.Committed, Store.CreditFreeCurrency("qa-earth", "ui-fixture", PermanentCurrency.Earthcoins, 10000).Status);
        Assert.AreEqual(GuestVendingStatus.Committed, Store.CreditFreeCurrency("qa-sun", "ui-fixture", PermanentCurrency.Suncoins, 10000).Status);
        yield return Load(width, height); ui.NavigateMenu(0); yield return new WaitForSecondsRealtime(.7f);
        Assert.AreEqual(0,ui.MenuTab);
        var shop=(GuestShopCatalogue)Call("LoadShopCatalogue");
        var offer=shop.Offers.Single(o=>o.Id==(machine?"faction-naturalis":"case-naturalis"));
        Assert.AreEqual(machine?GuestShopOfferKind.FactionMachine:GuestShopOfferKind.FactionCase,offer.Kind);
        Assert.AreEqual(machine?8000:750,offer.EarthCost);Assert.AreEqual(machine?8000:750,offer.SunCost);
        Assert.AreEqual(machine?80:5,offer.SaturnCost);Assert.AreEqual(machine?6000:400,offer.CharacterChanceBasisPoints);
        string before=File.ReadAllText(Primary);
#if !ERONYA_BOT_BETA
        yield return CaseRoomTestGuest.Tap(FindButton("Shop tab 2"));
        yield return null;
        var products=FindRect("Shop Saturn real money").GetComponentsInChildren<Button>()
            .Where(b=>b.name.StartsWith("Buy ",StringComparison.Ordinal)).ToArray();
        Assert.AreEqual(4,products.Length);
        Assert.IsTrue(products.All(b=>!b.interactable),"No purchase is possible without connected Play billing.");
        Assert.IsNotNull(FindButton("Refresh Google Play purchases"));
#else
        yield return CaseRoomTestGuest.Tap(FindButton("Shop tab 2"));
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name.StartsWith("Buy ",StringComparison.Ordinal)));
#endif
        yield return CaseRoomTestGuest.Tap(FindButton(machine?"Shop tab 0":"Shop tab 1"));
        var card=FindRect("Shop offer "+offer.Id);
        Assert.IsFalse(Texts(card).Any(t=>t.text.Contains("%")));
        var sprite=Resources.Load<Sprite>(machine?"MonsterPouch/Vending/Factions/naturalis":"MonsterPouch/Cases/Artwork/naturalis");
        Assert.IsNotNull(sprite);Assert.IsTrue(card.GetComponentsInChildren<Image>().Any(i=>i.sprite==sprite));
        AssertIconCurrencyOnly(FindRect("Shop content"));
        yield return Capture("shop");
        yield return CaseRoomTestGuest.Tap(FindButton("Shop inspect "+offer.Id));
        var quote = Store.PreviewShop(catalogue,shop,offer.Id,(GuestPouchRoomConfiguration)Call("PouchRoomConfiguration"));Assert.AreEqual(GuestShopStatus.Ready,quote.Status); var confirmation = FindRect("Shop confirmation " + offer.Id);
        AssertIconCurrencyOnly(confirmation);
        Assert.IsFalse(Texts(confirmation).Any(t=>t.text.Contains("%")),"The purchase view must not contain the odds table.");
        string payment=machine?"Shop buy EarthAndSun":"Shop buy Earth";
        var soft=FindButton(payment);var premium=FindButton("Shop buy Saturn");
        AssertCurrencyIcon(soft.transform,"earthken");
        Assert.IsTrue(soft.interactable);Assert.IsFalse(premium.interactable);
        if(machine)
        {
            AssertCurrencyIcon(soft.transform,"sunken");
            Assert.AreEqual(2,Texts(soft.transform).Count(t=>t.text=="8000"));
        }
        else
        {
            var sunButton=FindButton("Shop buy Sun");Assert.IsTrue(sunButton.interactable);
            AssertCurrencyIcon(sunButton.transform,"sunken");
            Assert.IsTrue(Texts(soft.transform).Any(t=>t.text=="750"));
            Assert.IsTrue(Texts(sunButton.transform).Any(t=>t.text=="750"));
        }
        AssertCurrencyIcon(premium.transform,"saturnken");Assert.IsTrue(Texts(premium.transform).Any(t=>t.text==(machine?"80":"5")));
        Assert.AreEqual(before, File.ReadAllText(Primary)); yield return Capture("shop-confirmation");
        yield return CaseRoomTestGuest.Tap(FindButton("Shop odds info"));
        var oddsPanel=FindRect("Shop odds "+offer.Id);AssertIconCurrencyOnly(oddsPanel);
        AssertShopOdds(oddsPanel,quote);
        if(machine)AssertCurrencyIcon(oddsPanel,"saturnken");
        AssertCurrencyIcon(oddsPanel,"earthken");AssertCurrencyIcon(oddsPanel,"sunken");
        foreach(var character in catalogue.Units.Where(d=>d.IsMonster&&!Store.Reload().OwnsCharacter(d.Id)))
            Assert.IsFalse(Texts(oddsPanel).Any(t=>t.text.Contains(character.DisplayName)),"A machine cannot disclose a secret Monster.");
        Assert.AreEqual(before,File.ReadAllText(Primary),"Viewing chances cannot spend or grant anything.");
        yield return Capture("shop-odds");
        yield return CaseRoomTestGuest.Tap(FindButton("Shop odds back"));
        Assert.IsNotNull(FindRect("Shop confirmation "+offer.Id));
        Assert.AreEqual(before,File.ReadAllText(Primary),"Returning from info must not commit a purchase.");
        long earth = Store.Reload().FreeBalance(PermanentCurrency.Earthcoins), sun = Store.Reload().FreeBalance(PermanentCurrency.Suncoins);
        long saturn = Store.Reload().FreeBalance(PermanentCurrency.Saturncoins);
        yield return CaseRoomTestGuest.Tap(FindButton(payment));
        var profile = Store.Reload(); var receipt = profile.WalletEvents.Single(e => e.Kind == GuestWalletEventKind.ShopPurchase);
        Assert.AreEqual(offer.Id,receipt.ShopReceipt.Offer.Id);
        Assert.AreEqual(machine?GuestShopPayment.EarthAndSun:GuestShopPayment.Earth,receipt.ShopReceipt.Request.Payment);
        Assert.AreEqual(earth - offer.EarthCost + receipt.ShopReceipt.RewardAmounts.Where(a => a.Currency == PermanentCurrency.Earthcoins).Sum(a => a.Amount), profile.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(sun - (machine?offer.SunCost:0) + receipt.ShopReceipt.RewardAmounts.Where(a => a.Currency == PermanentCurrency.Suncoins).Sum(a => a.Amount), profile.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(saturn + receipt.ShopReceipt.RewardAmounts.Where(a=>a.Currency==PermanentCurrency.Saturncoins).Sum(a=>a.Amount), profile.FreeBalance(PermanentCurrency.Saturncoins));
        if (!string.IsNullOrEmpty(receipt.ShopReceipt.CharacterId)) AssertThreeTricks(profile, receipt.ShopReceipt.CharacterId);
        string committed = File.ReadAllText(Primary);
        AssertInvisibleControls(FindRect("Purchased case opening"));
        var flow = ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>();
        yield return new WaitForSecondsRealtime(1); Assert.AreEqual(0, flow.TapCount); Assert.AreEqual(0, flow.OpenAmount);
        yield return Capture("shop-case-closed");
        yield return Tap("Tap purchased case", new Vector2(.98f, .98f)); Assert.AreEqual(1, flow.TapCount); Assert.IsFalse(flow.Committed);
        yield return WaitForPose(flow,1);
        yield return Capture("shop-case-first-touch");
        yield return Tap("Tap purchased case", new Vector2(.02f, .02f)); Assert.AreEqual(2, flow.TapCount); Assert.IsFalse(flow.Committed);
        yield return WaitForPose(flow,2);
        yield return Capture("shop-case-second-touch");
        Assert.AreEqual(committed, File.ReadAllText(Primary));
        yield return Tap("Tap purchased case", new Vector2(.5f, .5f)); Assert.AreEqual(3, flow.TapCount); Assert.IsTrue(flow.Committed);
        yield return WaitForReward("Shop committed reward");
        yield return CheckRewardGate("Shop committed reward", "Continue after shop reward");
        AssertIconCurrencyOnly(FindRect("Shop committed reward"));
        yield return Capture("shop-reward"); Assert.AreEqual(committed, File.ReadAllText(Primary));
        yield return Tap("Continue after shop reward",new Vector2(.02f,.02f));
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Shop committed reward"||r.name=="Purchased case opening"));
        // Re-submit the durable request to the store. Rebuilding the shop must
        // not present an old reward or charge either currency a second time.
        var duplicate=Store.PurchaseShop(catalogue,shop,receipt.ShopReceipt.Request,(GuestPouchRoomConfiguration)Call("PouchRoomConfiguration"));
        Assert.AreEqual(GuestShopStatus.AlreadyApplied,duplicate.Status);
        Assert.AreEqual(receipt.Id,duplicate.Receipt.Id);
        ui.RenderPage();yield return null;
        Assert.IsNull(ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>());
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Shop committed reward"));
        Assert.AreEqual(committed, File.ReadAllText(Primary));
        Assert.AreEqual(1, Store.Reload().WalletEvents.Count(e => e.Kind == GuestWalletEventKind.ShopPurchase));
    }
    [UnityTest] public IEnumerator UndiscoveredMonstersStaySecretAcrossCatalogueEntrypoints()
    {
        yield return Load(540,960);var profile=Store.Reload();
        var hidden=catalogue.Units.Where(d=>d.IsMonster&&!CollectionCharacterPresentation.IsEronyOrLeader(d)&&!profile.OwnsCharacter(d.Id)).ToArray();Assert.IsNotEmpty(hidden);
        var layout=FactionCollectionLayout.Build(catalogue.Units,null,"all",CollectionOrder.Faction,d=>profile.OwnsCharacter(d.Id));
        CollectionAssert.AreEquivalent(catalogue.Units.Select(d=>d.Id),layout.Units.Select(d=>d.Id),"Collection now includes locked Monsters as silhouettes; other discovery surfaces stay private.");
        var legacy=FactionCollectionLayout.Build(catalogue.Units,null,"all");Assert.IsTrue(legacy.Units.Any(d=>d.Id=="anuik"));
        ui.ShowProfileAvatars();yield return null;
        foreach(var character in hidden)Assert.IsFalse(Texts(FindRect("Profile icons")).Any(t=>t.text==character.DisplayName));
        var config=(GuestPouchRoomConfiguration)Call("PouchRoomConfiguration");
        var road=(ProgressionRoadState)Call("RoadPresentation",Store.ReadProgression(catalogue,config,DateTime.UtcNow).Snapshot);
        Assert.IsFalse(road.Worlds.SelectMany(w=>w.Characters).Any(c=>hidden.Any(d=>d.Id==c.Id)));
        Assert.IsFalse(road.Rewards.Any(r=>new[]{"earthkens","sunkens","saturnkens"}.Any(n=>r.Title.IndexOf(n,StringComparison.OrdinalIgnoreCase)>=0)));
        ui.CloseModal();ui.OpenLobbyCharacterDetails("anuik");yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Lobby character sheet"));
        var claimed=Store.ClaimTutorialPouch(catalogue,config);Call("ShowCaseOdds",claimed.TutorialPouches.Single().Id,(Action)null);yield return null;
        foreach(var character in hidden)Assert.IsFalse(Texts(FindRect("Selected case probabilities")).Any(t=>t.text.Contains(character.DisplayName)));
        AssertIconCurrencyOnly(FindRect("Selected case probabilities"));
        Assert.IsTrue(Texts(FindRect("Selected case probabilities")).Any(t=>t.text.Contains("100%")));
        Assert.IsTrue(Texts(FindRect("Selected case probabilities")).Any(t=>t.text.IndexOf("PERSONAJE NUEVO",StringComparison.OrdinalIgnoreCase)>=0));
        Assert.AreEqual(LocalGuestProfileStore.UnlockResult.Unlocked,Store.UnlockCharacter(catalogue,"qa-reveal-monster","anuik",GuestUnlockSource.Tutorial));
        Call("ReloadGuestAvailability");ui.CloseModal();ui.OpenLobbyCharacterDetails("anuik");yield return null;
        Assert.IsNotNull(FindRect("Lobby character sheet"));
    }
    [UnityTest] public IEnumerator ResourcePacksAndDailyRewardsUseOnlyIconsAndAmounts()
    {
        CaseRoomTestGuest.FinishTutorial(Store,catalogue);
        yield return Load(540,960);string before=File.ReadAllText(Primary);
        foreach(var item in new[]{new[]{"resources-earthkens","earthken"},new[]{"resources-sunkens","sunken"}})
        {
            Call("ShowShopOffer",item[0]);yield return null;
            var modal=FindRect("Shop confirmation "+item[0]);AssertIconCurrencyOnly(modal);
            Assert.IsFalse(Texts(modal).Any(t=>t.text.Contains("%")));
            AssertCurrencyIcon(modal,item[1]);Assert.IsTrue(Texts(modal).Any(t=>t.text=="1000"));
            var purchase=FindButton("Shop buy Saturn");AssertCurrencyIcon(purchase.transform,"saturnken");
            Assert.IsTrue(Texts(purchase.transform).Any(t=>t.text=="15"));Assert.IsFalse(purchase.interactable);
            yield return Capture(item[0]);
            Assert.AreEqual(before,File.ReadAllText(Primary));ui.CloseModal();yield return null;
        }
        foreach(var currency in new[]{DailyGiftCurrency.Earthkens,DailyGiftCurrency.Sunkens,DailyGiftCurrency.Saturnkens})
        {
            Call("ShowLobbyDailyGiftReward",new DailyGiftReceipt{Currency=currency,Amount=77});yield return null;
            yield return CheckRewardGate("Daily gift reward","Close daily gift reward");
            var reward=FindRect("Daily gift reward");AssertIconCurrencyOnly(reward);
            AssertResourceCentered(reward,currency.ToString().ToLowerInvariant().TrimEnd('s'),"Daily gift reward amount");
            AssertCurrencyIcon(reward,currency.ToString().ToLowerInvariant().TrimEnd('s'));
            Assert.IsTrue(Texts(reward).Any(t=>t.text=="+77"));
            Assert.AreEqual(before,File.ReadAllText(Primary),"Replaying reward presentation cannot award currency.");
            yield return Capture("daily-reward-"+currency);ui.CloseModal();yield return null;
        }
    }
    IEnumerator Capture(string name)
    {
        string folder = Environment.GetEnvironmentVariable("MONSTER_POUCH_QUICK_SHOP_CAPTURES");
        if (string.IsNullOrEmpty(folder)) folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs", "local-validation", "quick-shop-pouch");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name + "-" + Screen.width + "x" + Screen.height + "-" + Path.GetFileName(root) + ".png");
        // Capture the settled panel, not a random frame of its entrance fade.
        yield return new WaitForSecondsRealtime(.4f);
        Canvas.ForceUpdateCanvases(); yield return null; yield return null;
        int width = Screen.width, height = Screen.height; ScreenCapture.CaptureScreenshot(path);
        for (int f = 0; f < 180; f++) { yield return null; if (f > 1 && File.Exists(path) && new FileInfo(path).Length > 24) break; }
        Assert.IsTrue(File.Exists(path), "A native screenshot must be written."); byte[] bytes = File.ReadAllBytes(path); Assert.Greater(bytes.Length, 24);
        Assert.AreEqual(width, (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19]);
        Assert.AreEqual(height, (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23]);
    }
}
