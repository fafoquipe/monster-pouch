using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class BankReceptionBoundaryPlayTests
{
    static readonly PropertyInfo[] Overrides = new[] { "GuestProfileDirectoryOverride", "ProgressionDirectoryOverride", "DeckDirectoryOverride" }
        .Select(name => typeof(LocalGameUI).GetProperty(name, BindingFlags.Static | BindingFlags.NonPublic)).ToArray();
    static readonly FieldInfo PreviewCell = typeof(LocalGameUI).GetField("rangeDragCell", BindingFlags.Instance | BindingFlags.NonPublic);
    readonly List<Blocker> blockers = new List<Blocker>();
    LocalGameUI ui;
    InteractionCaptureGameView capture;
    string directory;
    string[] oldDirectories;
    int oldSleep;

    [UnitySetUp] public IEnumerator Setup()
    {
        oldSleep = Screen.sleepTimeout;
        directory = Path.Combine(Path.GetTempPath(), "MonsterPouchBankReceptionTests", Guid.NewGuid().ToString("N"));
        oldDirectories = Overrides.Select(p => (string)p.GetValue(null)).ToArray();
        for (int i = 0; i < Overrides.Length; i++) Overrides[i].SetValue(null, Path.Combine(directory, "store-" + i));
        new LocalGuestProfileStore(Path.Combine(directory, "store-0")).OpenOrCreate(true);
        capture = new InteractionCaptureGameView(); yield return capture.Open();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity"); yield return null; yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>(); Assert.IsNotNull(ui);
        ui.Match.enabled = false; ui.CloseModal();
        Assert.IsTrue(ui.Match.StartMatch("bugaloo", new[] { "rosie" }, 712));
        ui.Match.Player.AddCombatCoins(100);
        yield return Ready();
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        try
        {
            if (ui != null)
            {
                foreach (var blocker in blockers) ui.Match.Board.ReleaseUnit(blocker);
                ui.CloseModal(); ui.Match.Menu();
            }
            yield return null;
        }
        finally
        {
            // NUnit reuses this fixture. Released blockers belong to the previous board.
            blockers.Clear();
            for (int i = 0; i < Overrides.Length; i++) Overrides[i].SetValue(null, oldDirectories[i]);
            Screen.sleepTimeout = oldSleep;
            capture?.RestoreSelection();
            string prefix = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MonsterPouchBankReceptionTests")) + Path.DirectorySeparatorChar;
            string target = Path.GetFullPath(directory);
            Assert.IsTrue(target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            if (Directory.Exists(target)) Directory.Delete(target, true);
        }
        if (capture != null) yield return capture.WaitForRestoration();
    }

    // New reception contract: use live screen bounds after Canvas layout, never fixed Y pixels.
    [UnityTest] public IEnumerator BoundaryMatrixUsesLiveBankBoundsOnBothPortraitAspectsAndSides()
    {
        foreach (string size in new[] { "540x960", "1080x2400" })
        {
            yield return Resize(size);
            foreach (bool flipped in new[] { false, true })
            {
                yield return StartSide(flipped);
                Rect bank = Bounds(Named("Bench drop")), brief = Bounds(Named("Brief drop"));
                float half = (brief.yMax + bank.yMin) * .5f, epsilon = bank.height * .001f;
                Assert.Greater(bank.yMin, brief.yMax, "Fixture needs a positive brief/bank gap.");
                float x = bank.center.x;
                foreach (float y in new[] { half, half + epsilon, bank.yMin, bank.center.y, bank.yMax - epsilon, bank.yMax })
                {
                    var point = new Vector2(x,y);
                    Assert.IsTrue(Region("IsBankReceptionPoint", point), "Bank owns Y=" + y + " at " + size + " flipped=" + flipped);
                    var gesture = Offer(out _, out var pointer);
                    string before = State();
                    gesture.OnPointerDown(pointer); pointer.position=point; gesture.OnDrag(pointer);
                    Assert.IsNull(PreviewCell.GetValue(ui), "Bank band must never advertise a board cell.");
                    Assert.AreEqual(before,State(),"Preview is transaction-free.");
                    gesture.OnEndDrag(pointer); gesture.OnPointerUp(pointer);
                    Assert.AreEqual(before,State(),"Cancelled preview is transaction-free.");
                }
                Assert.IsFalse(Region("IsBankReceptionPoint",new Vector2(x,half-epsilon)));
                Assert.IsTrue(Region("IsBriefGapReturnPoint",new Vector2(x,half-epsilon)));
                Assert.IsFalse(Region("IsBankReceptionPoint",new Vector2(x,bank.yMax+epsilon)));
                var topGesture=Offer(out _,out var topPointer);
                topGesture.OnPointerDown(topPointer);topPointer.position=new Vector2(x,bank.yMax+epsilon);topGesture.OnDrag(topPointer);
                Assert.IsNotNull(PreviewCell.GetValue(ui),"Only crossing strictly above bank enables existing rear-row snap.");
                topGesture.OnEndDrag(topPointer);topGesture.OnPointerUp(topPointer);
            }
        }
    }

    [UnityTest] public IEnumerator UpperGapReleaseReservesOnceAndLowerGapReturnsWithoutCharge()
    {
        foreach(bool flipped in new[]{false,true})
        {
            yield return StartSide(flipped);
            var bank=Bounds(Named("Bench drop"));var brief=Bounds(Named("Brief drop"));
            float half=(brief.yMax+bank.yMin)*.5f,epsilon=bank.height*.001f;
            var gesture=Offer(out int slot,out var pointer);var token=ui.Match.Player.Offers[slot];
            string before=State();int coins=ui.Match.Player.Coins;
            gesture.OnPointerDown(pointer);pointer.position=new Vector2(bank.center.x,half-epsilon);gesture.OnDrag(pointer);gesture.OnPointerUp(pointer);
            Assert.AreEqual(before,State(),"Below midpoint returns to Brief without consuming offer.");
            gesture=Offer(out slot,out pointer);gesture.OnPointerDown(pointer);
            pointer.position=new Vector2(bank.center.x,half+epsilon);gesture.OnDrag(pointer);gesture.OnPointerUp(pointer);
            var unit=ui.Match.Player.BankedUnits.Single();
            Assert.AreEqual("rosie",unit.Definition.Id);Assert.AreEqual(UnitLocation.Bench,unit.Location);
            Assert.AreEqual(coins,ui.Match.Player.Coins,"Reservation never charges deployment cost.");
            Assert.IsFalse(ui.Match.Actors.ContainsKey(unit));
            string after=State();gesture.OnPointerUp(pointer);gesture.OnEndDrag(pointer);
            ui.DropOffer(slot,token.Token,pointer.position);
            Assert.AreEqual(after,State(),"Stale token and duplicate release cannot reserve or charge again.");
        }
    }

    [UnityTest] public IEnumerator FullBankKeepsUpperGapInvalidWithoutFallingThroughToBoard()
    {
        foreach(bool flipped in new[]{false,true})
        {
            yield return StartSide(flipped);
            // Deliberate fixture injection avoids shop/reroll dependence; no production save is touched.
            var owned=(Dictionary<string,OwnedUnit>)typeof(PouchState).GetField("owned",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui.Match.Player);
            foreach(string id in ui.Match.Config.Units.Where(d=>d!=null&&!d.IsMonster&&d.Id!="rosie").Select(d=>d.Id).Take(MatchConfig.MaxBenchUnits))
            {
                var definition=ui.Match.Config.Get(id);Assert.NotNull(definition,id);
                var unit=new OwnedUnit(definition);
                typeof(OwnedUnit).GetProperty("Location").SetValue(unit,UnitLocation.Bench);
                owned.Add(id,unit);
            }
            Assert.AreEqual(MatchConfig.MaxBenchUnits,ui.Match.Player.BankedUnits.Count());
            ui.RenderPage();yield return Ready();
            var bank=Bounds(Named("Bench drop"));var brief=Bounds(Named("Brief drop"));
            var gesture=Offer(out _,out var pointer);string before=State();
            gesture.OnPointerDown(pointer);pointer.position=new Vector2(bank.center.x,Mathf.Lerp(brief.yMax,bank.yMin,.75f));gesture.OnDrag(pointer);
            Assert.IsNull(PreviewCell.GetValue(ui));Assert.AreEqual(before,State());
            gesture.OnPointerUp(pointer);yield return null;
            Assert.AreEqual(before,State(),"A full bank rejects without buying, loss, or field deployment.");
            Assert.IsFalse(ui.Match.Player.AllOwned.Any(u=>u.Definition.Id=="rosie"));
            Assert.IsFalse(ui.IsPlacementExchanging);
        }
    }

    [UnityTest] public IEnumerator InterruptedOfferDragsDisarmBeforeLatePointerUp()
    {
        foreach(string interruption in new[]{"OnEndDrag","OnApplicationFocus","OnApplicationPause","OnDisable"})
        {
            yield return StartSide(false);
            var bank=Bounds(Named("Bench drop"));var gesture=Offer(out _,out var pointer);string before=State();
            gesture.OnPointerDown(pointer);pointer.position=bank.center;gesture.OnDrag(pointer);
            if(interruption=="OnEndDrag")gesture.OnEndDrag(pointer);
            else typeof(BriefOfferGesture).GetMethod(interruption,BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(gesture,interruption=="OnDisable"?null:new object[]{interruption=="OnApplicationPause"});
            gesture.OnPointerUp(pointer);gesture.OnEndDrag(pointer);yield return null;
            Assert.AreEqual(before,State(),interruption+" then late release must not transact.");
            Assert.IsNull(PreviewCell.GetValue(ui));
        }
    }

    [UnityTest] public IEnumerator StoredBankDragCancelPreservesIdentityAndExpandedSaleHeader()
    {
        Offer(out int slot,out _);var token=ui.Match.Player.Offers[slot];
        ui.DropOffer(slot,token.Token,Center(Named("Bench drop")));yield return Ready();
        var unit=ui.Match.Player.BankedUnits.Single();ui.ToggleBankContents();yield return new WaitForSecondsRealtime(.3f);
        var header=Center(Named("Bank return to Brief"));
        Assert.IsFalse(Region("IsBankReceptionPoint",header),"Expanded sale/return header retains its explicit behavior.");
        foreach(string interruption in new[]{"OnEndDrag","OnApplicationFocus","OnApplicationPause","OnDisable"})
        {
            var card=Named("bank-unit-"+unit.Definition.Id);var gesture=card.GetComponent<UnitCardGesture>();
            var pointer=Pointer(Center(card));string before=State();
            var cell=RearRow().First(c=>!c.IsOccupied&&!c.IsBlocked&&!c.IsReserved);
            gesture.OnPointerDown(pointer);pointer.position=CellPoint(cell);gesture.OnDrag(pointer);
            if(interruption=="OnEndDrag")gesture.OnEndDrag(pointer);
            else typeof(UnitCardGesture).GetMethod(interruption,BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(gesture,interruption=="OnDisable"?null:new object[]{interruption=="OnApplicationPause"});
            gesture.OnPointerUp(pointer);yield return null;
            Assert.AreEqual(before,State(),"Stored piece interruption "+interruption+" cannot sell, deploy, merge, or charge.");
            Assert.AreSame(unit,ui.Match.Player.BankedUnits.Single());Assert.IsFalse(ui.Match.Actors.ContainsKey(unit));
        }
    }
    IEnumerator StartSide(bool flipped)
    {
        ui.CloseModal();ui.Match.Menu();
        bool started=flipped?ui.Match.StartOnlineMatch(BoardSide.Red,"bugaloo",new[]{"rosie"},"popow",new[]{"atori"},712)
            :ui.Match.StartMatch("bugaloo",new[]{"rosie"},712);
        Assert.IsTrue(started);ui.Match.Player.AddCombatCoins(100);ui.RenderPage();yield return Ready();
        Assert.AreEqual(flipped,ui.Match.Mapper.Flipped);
    }
    IEnumerator Resize(string size)
    {
        var preview=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        preview.GetMethod("Resize").Invoke(null,new object[]{size});
        var parts=size.Split('x');int width=int.Parse(parts[0]),height=int.Parse(parts[1]);
        for(int f=0;f<120&&(Screen.width!=width||Screen.height!=height);f++)yield return null;
        Assert.AreEqual(new Vector2Int(width,height),new Vector2Int(Screen.width,Screen.height));yield return Ready();
    }
    bool Region(string name,Vector2 point)
    {
        var method=typeof(LocalGameUI).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);
        Assert.NotNull(method,"Integrate new bank contract before running this fixture: "+name);
        return (bool)method.Invoke(ui,new object[]{point});
    }
    static Rect Bounds(RectTransform rect)
    {
        Canvas.ForceUpdateCanvases();var corners=new Vector3[4];rect.GetWorldCorners(corners);
        var points=corners.Select(p=>RectTransformUtility.WorldToScreenPoint(null,p)).ToArray();
        return Rect.MinMaxRect(points.Min(p=>p.x),points.Min(p=>p.y),points.Max(p=>p.x),points.Max(p=>p.y));
    }
    IEnumerator Ready()
    {
        yield return null; yield return null;
        float deadline = Time.unscaledTime + 8;
        while ((!ui.BriefReady || ui.MapTransitionActive || LoadingArtworkScreen.IsBlocking) && Time.unscaledTime < deadline) yield return null;
        Assert.IsTrue(ui.BriefReady); Assert.IsFalse(ui.MapTransitionActive); Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        Canvas.ForceUpdateCanvases();
    }
    BriefOfferGesture Offer(out int slot, out PointerEventData pointer)
    {
        slot = ui.Match.Player.Offers.ToList().FindIndex(offer => offer != null && offer.UnitId == "rosie");
        Assert.GreaterOrEqual(slot, 0);
        var card = Named("offer-" + slot); pointer = Pointer(Center(card)); return card.GetComponent<BriefOfferGesture>();
    }
    BoardCell[] RearRow() => ui.Match.Board.GetAllCells().Where(cell => ui.Match.Config.IsDeploymentLegal(ui.Match.LocalSide, cell.Coordinates))
        .GroupBy(cell => cell.Y).OrderBy(row => row.Average(cell => CellPoint(cell).y)).First().ToArray();
    string State() => ui.Match.Player.Coins + ":" + ui.Match.Player.OfferVersion + ":" +
        string.Join(";", ui.Match.Player.Offers.Select(o => o == null ? "empty" : o.UnitId + "/" + o.Token)) + ":" +
        string.Join(";", ui.Match.Player.AllOwned.OrderBy(u=>u.Definition.Id).ThenBy(u=>u.Location).Select(u => u.Definition.Id + "/" + u.Copies + "/" + u.Paid + "/" + u.BankReservedCost + "/" + u.BankRefunded + "/" + u.Location + "/" + u.Deployment));
    Vector2 CellPoint(BoardCell cell) => ui.GameCamera.WorldToScreenPoint(ui.Match.Mapper.GetWorldPosition(cell));
    RectTransform Named(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(rect => rect.name == name);
    static Vector2 Center(RectTransform rect) => RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
    static PointerEventData Pointer(Vector2 point) => new PointerEventData(EventSystem.current)
        { pointerId = 91, button = PointerEventData.InputButton.Left, position = point, pressPosition = point };
    sealed class Blocker : IBoardUnit
    {
        public string UnitId => "brief-snap-test-blocker";
        public BoardSide Side { get; }
        public int IQSpeed => 0;
        public BoardCell CurrentCell { get; private set; }
        public BoardCell ReservedCell { get; private set; }
        public Blocker(BoardSide side) { Side = side; }
        public void SetCurrentCell(BoardCell cell) { CurrentCell = cell; }
        public void SetReservedCell(BoardCell cell) { ReservedCell = cell; }
        public void ClearReservedCell() { ReservedCell = null; }
        public void ClearBoardState() { CurrentCell = ReservedCell = null; }
    }
}
