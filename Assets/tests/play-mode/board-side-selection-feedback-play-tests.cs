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
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class BoardSideSelectionFeedbackPlayTests
{
    static readonly PropertyInfo[] Overrides = new[] { "GuestProfileDirectoryOverride", "ProgressionDirectoryOverride", "DeckDirectoryOverride" }
        .Select(name => typeof(LocalGameUI).GetProperty(name, BindingFlags.Static | BindingFlags.NonPublic)).ToArray();
    LocalGameUI ui;
    InteractionCaptureGameView captureView;
    string directory, previousLobbyStyle;
    string[] previousDirectories;
    Dictionary<string, string> savedFiles;
    bool hadLobbyStyle, savedPreferences;
    int previousSleep;
    MatchController Match => ui.Match;
    SpriteRenderer RivalSurface => ui.GetComponentsInChildren<SpriteRenderer>(true).SingleOrDefault(r => r.name == "Rival placement surface");
    LineRenderer[] Lines => ui.GetComponentsInChildren<LineRenderer>().Where(r => r.name == "Legal cell" && r.enabled).ToArray();

    [UnitySetUp] public IEnumerator Setup()
    {
        yield return FeedbackTestSession.RetireReaders();
        previousSleep = Screen.sleepTimeout;
        hadLobbyStyle = PlayerPrefs.HasKey(CardTableTheme.LobbyPreferenceKey);
        previousLobbyStyle = PlayerPrefs.GetString(CardTableTheme.LobbyPreferenceKey);
        savedPreferences = true;
        directory = Path.Combine(Path.GetTempPath(), "MonsterPouchBoardSideFeedbackTests", Guid.NewGuid().ToString("N"));
        previousDirectories = Overrides.Select(p => (string)p.GetValue(null)).ToArray();
        for (int i = 0; i < Overrides.Length; i++) Overrides[i].SetValue(null, Path.Combine(directory, "store-" + i));
        new LocalGuestProfileStore(Path.Combine(directory, "store-0")).OpenOrCreate(true);
        captureView = new InteractionCaptureGameView();
        yield return captureView.Open();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null; yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>(); Assert.IsNotNull(ui);
        Match.enabled = false;
        float deadline = Time.unscaledTime + 8;
        while (LoadingArtworkScreen.IsBlocking && Time.unscaledTime < deadline) yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        ui.CloseModal();
        yield return null; yield return null;
        Assert.AreEqual(MatchPhase.Menu, Match.Phase);
        savedFiles = Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories).ToDictionary(p => p, File.ReadAllText);
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        try
        {
            if (ui != null) { ui.CloseModal(); Match.Menu(); }
            yield return FeedbackTestSession.RetireReaders();
            AssertSavedFiles();
        }
        finally
        {
            try
            {
                if (previousDirectories != null)
                    for (int i = 0; i < Overrides.Length; i++) Overrides[i].SetValue(null, previousDirectories[i]);
                if (savedPreferences)
                {
                    if (hadLobbyStyle) PlayerPrefs.SetString(CardTableTheme.LobbyPreferenceKey, previousLobbyStyle);
                    else PlayerPrefs.DeleteKey(CardTableTheme.LobbyPreferenceKey);
                    PlayerPrefs.Save();
                }
                Screen.sleepTimeout = previousSleep;
                if (directory != null)
                {
                    string prefix = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MonsterPouchBoardSideFeedbackTests")) + Path.DirectorySeparatorChar;
                    string target = Path.GetFullPath(directory);
                    Assert.IsTrue(target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
                    if (Directory.Exists(target)) Directory.Delete(target, true);
                }
            }
            finally { captureView?.RestoreSelection(); }
        }
        if (captureView != null) yield return captureView.WaitForRestoration();
    }

    [UnityTest] public IEnumerator ReceiptDuringOfferAndBoardDragKeepsPointerAndCommitsExactlyOnce()
    {
        yield return StartLocal();
        var gesture=ui.CanvasRoot.GetComponentsInChildren<BriefOfferGesture>().First(g=>g.UnitId=="rosie");
        var pointer=Pointer(Center((RectTransform)gesture.transform),91);
        var cell=Match.Board.GetCell(1,7);
        gesture.OnPointerDown(pointer);
        ui.RenderPage();yield return null;
        Assert.IsTrue(gesture.gameObject.activeInHierarchy);
        pointer.position=ScreenPoint(cell);gesture.OnDrag(pointer);
        var ghost=Find("Dragged Whelp");Assert.IsNotNull(ghost);
        var initial=Economy();
        for(int i=0;i<8;i++)
        {
            ui.RenderPage();yield return null;
            Assert.AreSame(ghost,Find("Dragged Whelp"));
            Assert.IsTrue(gesture.gameObject.activeInHierarchy);
            Assert.AreEqual(initial,Economy());
            pointer.position=ScreenPoint(Match.Board.GetCell(1+i%4,7));gesture.OnDrag(pointer);
        }
        pointer.position=ScreenPoint(cell);
        gesture.OnPointerUp(pointer);gesture.OnEndDrag(pointer);gesture.OnPointerUp(pointer);
        yield return null;yield return null;
        Assert.IsNull(Find("Dragged Whelp"));
        var unit=Match.Player.Owned["rosie"];
        Assert.AreEqual(cell.Coordinates,unit.Deployment);
        var board=ui.CanvasRoot.GetComponentInChildren<BoardPointerGesture>();
        var target=Match.Board.GetCell(4,8);
        pointer=Pointer(ScreenPoint(cell),92);board.OnPointerDown(pointer);
        pointer.position=ScreenPoint(target);board.OnDrag(pointer);
        ghost=Find("Dragged Whelp");Assert.IsNotNull(ghost);
        ui.RenderPage();yield return null;yield return null;
        Assert.AreSame(ghost,Find("Dragged Whelp"));
        Assert.AreEqual(cell.Coordinates,unit.Deployment);
        int coins=Match.Player.Coins;
        board.OnPointerUp(pointer);board.OnEndDrag(pointer);board.OnPointerUp(pointer);
        yield return null;yield return null;
        Assert.AreEqual(target.Coordinates,unit.Deployment);
        Assert.AreEqual(coins,Match.Player.Coins);
        Assert.IsNull(Find("Dragged Whelp"));AssertHidden();
    }

    [UnityTest] public IEnumerator OfferDragUsesOneRivalFilterAndReleaseOrCancelLeavesNoMiniGrid()
    {
        yield return StartLocal();
        AssertHidden();
        var gesture = ui.CanvasRoot.GetComponentsInChildren<BriefOfferGesture>().First(g => g.UnitId == "rosie");
        var pointer = Pointer(Center((RectTransform)gesture.transform), 81);
        string economy = Economy();
        gesture.OnPointerDown(pointer);
        pointer.position = ScreenPoint(Match.Board.GetCell(1, 7)); gesture.OnDrag(pointer);
        AssertFeedback(); Assert.IsNotNull(Find("Dragged Whelp"));
        int rendererId = RivalSurface.GetInstanceID();
        foreach (var coordinate in new[] { new Vector2Int(2, 7), new Vector2Int(3, 8), new Vector2Int(4, 6) })
        {
            pointer.position = ScreenPoint(Match.Board.GetCell(coordinate.x, coordinate.y)); gesture.OnDrag(pointer);
            yield return null;
            AssertFeedback(); Assert.AreEqual(rendererId, RivalSurface.GetInstanceID());
            Assert.AreEqual(economy, Economy());
        }
        yield return Capture("offer-drag-red-filter-no-mini-grid");
        gesture.OnEndDrag(pointer); gesture.OnPointerUp(pointer);
        AssertHidden(); Assert.IsNull(Find("Dragged Whelp"));
        yield return null; yield return null;
        AssertHidden(); Assert.AreEqual(economy, Economy());
        Assert.IsFalse(Match.Player.Owned.ContainsKey("rosie"));
    }

    [UnityTest] public IEnumerator FieldSelectionDoesNotShowFilterAndCancellationClearsAnActiveGrab()
    {
        yield return StartLocal();
        var unit = Match.Player.Monster;
        var actor = Match.Actors[unit]; var origin = actor.CurrentCell;
        ui.Select(unit); yield return null; yield return null;
        AssertHidden();
        string economy = Economy();
        var board = ui.CanvasRoot.GetComponentInChildren<BoardPointerGesture>();
        var pointer = Pointer(ScreenPoint(origin), 82);
        board.OnPointerDown(pointer);
        pointer.position = ScreenPoint(Match.Board.GetCell(0, 8)); board.OnDrag(pointer);
        AssertFeedback();
        board.OnEndDrag(pointer); board.OnPointerUp(pointer);
        AssertHidden(); Assert.IsNull(Find("Dragged Whelp"));
        yield return null; yield return null;
        AssertHidden(); Assert.AreEqual(unit.Definition.Id, ui.SelectedId);
        Assert.AreSame(origin, actor.CurrentCell); Assert.AreEqual(origin.Coordinates, unit.Deployment);
        Assert.AreEqual(economy, Economy());
    }

    [UnityTest] public IEnumerator CompletedFieldDragClearsFilterDespitePersistingSelection()
    {
        yield return StartLocal();
        var unit = Match.Player.Monster;
        var destination = Match.Board.GetAllCells().First(c => c.OccupiedBy == null &&
            Match.Config.IsDeploymentLegal(Match.LocalSide, c.Coordinates));
        var board = ui.CanvasRoot.GetComponentInChildren<BoardPointerGesture>();
        var pointer = Pointer(ScreenPoint(Match.Actors[unit].CurrentCell), 83);
        board.OnPointerDown(pointer); pointer.position = ScreenPoint(destination); board.OnDrag(pointer);
        AssertFeedback();
        board.OnPointerUp(pointer); board.OnEndDrag(pointer); board.OnPointerUp(pointer);
        Assert.AreEqual(destination.Coordinates, unit.Deployment);
        AssertHidden(); Assert.IsNull(Find("Inspection shade"));
        yield return null; yield return null;
        AssertHidden(); Assert.AreEqual(unit.Definition.Id, ui.SelectedId);
    }

    [UnityTest] public IEnumerator StoredUnitCrossesSeveralRowsAndDropsOnceThroughTrayRefresh()
    {
        yield return StartLocal();
        var offer=Match.Player.Offers.First(o=>o!=null&&o.UnitId=="rosie");
        ui.DropOffer(Match.Player.Offers.ToList().IndexOf(offer),offer.Token,Center(Find("Bench drop")));
        yield return null;yield return null;
        var stored=Match.Player.Owned["rosie"];
        ui.ToggleBankContents();yield return null;
        var gesture=Find("bank-unit-rosie").GetComponent<UnitCardGesture>();
        var pointer=Pointer(Center((RectTransform)gesture.transform),93);
        gesture.OnPointerDown(pointer);
        int coins=Match.Player.Coins;
        int cost=Match.Player.GetDeploymentCost(stored);
        Assert.Greater(cost,0,"A reservation is paid on deployment.");
        for(int y=8;y>=6;--y)
        {
            pointer.position=ScreenPoint(Match.Board.GetCell(1,y));gesture.OnDrag(pointer);
            ui.RenderPage();yield return null;
            Assert.IsNotNull(Find("Dragged Whelp"));
            Assert.AreEqual(UnitLocation.Bench,stored.Location);
        }
        gesture.OnPointerUp(pointer);gesture.OnEndDrag(pointer);gesture.OnPointerUp(pointer);
        yield return null;yield return null;
        Assert.AreSame(stored,Match.Player.Owned["rosie"]);
        Assert.AreEqual(UnitLocation.Field,stored.Location);
        Assert.AreEqual(new Vector2Int(1,6),stored.Deployment);
        Assert.AreEqual(coins-cost,Match.Player.Coins,"Exactly one redeployment charge.");
        AssertHidden();Assert.IsNull(Find("Dragged Whelp"));
    }

    [UnityTest] public IEnumerator BankDragSharesFilterAndCancellationPreservesItsUnitAndEconomy()
    {
        yield return StartLocal();
        var offer = Match.Player.Offers.First(o => o != null && o.UnitId == "rosie");
        int slot = Match.Player.Offers.ToList().IndexOf(offer);
        ui.DropOffer(slot, offer.Token, Center(Find("Bench drop")));
        yield return null; yield return null;
        var stored = Match.Player.Owned["rosie"];
        ui.ToggleBankContents(); yield return null;
        var gesture = Find("bank-unit-rosie").GetComponent<UnitCardGesture>();
        var pointer = Pointer(Center((RectTransform)gesture.transform), 84);
        string economy = Economy();
        gesture.OnPointerDown(pointer); pointer.position = ScreenPoint(Match.Board.GetCell(1, 7)); gesture.OnDrag(pointer);
        AssertFeedback(); Assert.IsNotNull(Find("Dragged Whelp"));
        gesture.OnEndDrag(pointer); gesture.OnPointerUp(pointer);
        yield return null; yield return null;
        AssertHidden(); Assert.AreEqual(economy, Economy());
        Assert.AreSame(stored, Match.Player.Owned["rosie"]); Assert.AreEqual(UnitLocation.Bench, stored.Location);
        Assert.IsFalse(Match.Actors.ContainsKey(stored));
    }

    [UnityTest] public IEnumerator EveryMapAndBothLocalSidesCoverOnlyRivalCellsWhileGrabbing()
    {
        foreach (BoardSide side in new[] { BoardSide.Blue, BoardSide.Red })
        foreach (TableStyle style in Enum.GetValues(typeof(TableStyle)))
        {
            string map = CardTableTheme.MapId(style);
            Assert.IsTrue(Match.StartOnlineMatch(side, "popow", new[] { "rosie" }, "bugaloo", new[] { "atori" }, 921, map, map), map);
            yield return WaitForPreparation();
            Assert.AreEqual(map, ui.GameCamera.GetComponent<BoardVisualProjection>().MapId);
            var unit = Match.Player.Monster;
            ui.Select(unit); yield return null; AssertHidden();
            ui.DragPreview(unit, ScreenPoint(Match.Actors[unit].CurrentCell));
            AssertFeedback();
            if (style == TableStyle.Naturalis || style == TableStyle.Volkanar)
                yield return Capture(map + "-" + side + "-rival-red-filter");
            ui.EndDragPreview(); AssertHidden();
            yield return null; AssertHidden();
            AssertSavedFiles(); Match.Menu(); yield return null; yield return null;
        }
    }

    [UnityTest] public IEnumerator ModalReadyLockPhaseAndDisableClearAnActiveFilterWithoutRevivingIt()
    {
        yield return StartLocal();
        var unit = Match.Player.Monster;
        void Grab() { ui.DragPreview(unit, ScreenPoint(Match.Actors[unit].CurrentCell)); AssertFeedback(); }
        Grab(); ui.ShowInspection(unit, false); AssertHidden(); ui.CloseModal();
        yield return null; AssertHidden();
        Grab(); Match.LockPreparation(true); yield return null; yield return null; AssertHidden();
        Match.LockPreparation(false); yield return null; AssertHidden();
        Grab(); Assert.IsTrue(Match.SetReady(true)); yield return null; yield return null; AssertHidden();
        Assert.IsTrue(Match.SetReady(false)); yield return null; AssertHidden();
        Grab(); ui.enabled = false; yield return null; AssertHidden();
        ui.enabled = true; yield return null; AssertHidden();
        Grab(); Match.Ready(); yield return null; yield return null; AssertHidden();
        AssertSavedFiles(); savedFiles = null; Match.Menu(); yield return null; AssertHidden();
    }

    void AssertSavedFiles()
    {
        if (savedFiles != null)
            foreach (var file in savedFiles)
                Assert.AreEqual(file.Value, File.ReadAllText(file.Key), "Selection feedback must not change saved identity, decks or progression.");
    }

    IEnumerator StartLocal()
    {
        Assert.IsTrue(Match.StartMatch("bugaloo", new[] { "rosie" }, 712));
        yield return WaitForPreparation();
    }
    IEnumerator WaitForPreparation()
    {
        yield return null; yield return null;
        float deadline = Time.unscaledTime + 30;
        while ((!ui.BriefReady || ui.MapTransitionActive) && Time.unscaledTime < deadline) yield return null;
        Assert.IsTrue(ui.BriefReady); Assert.IsFalse(ui.MapTransitionActive);
        yield return null; yield return null;
    }
    void AssertFeedback()
    {
        Assert.IsFalse(ui.GetComponentsInChildren<SpriteRenderer>(true).Any(r => r.name == "Own placement surface"),
            "The local half has no selection surface or mini grid.");
        var surface = RivalSurface;
        Assert.IsNotNull(surface); Assert.IsTrue(surface.gameObject.activeInHierarchy); Assert.IsTrue(surface.enabled);
        Assert.IsNotNull(surface.sprite); Assert.IsNotNull(surface.sharedMaterial);
        Assert.That(surface.color.r, Is.GreaterThan(surface.color.g).And.GreaterThan(surface.color.b));
        Assert.That(surface.color.a, Is.GreaterThan(0).And.LessThan(1));
        Assert.IsNull(surface.GetComponent<Collider>()); Assert.IsNull(surface.GetComponent<Collider2D>());
        Assert.IsNull(surface.GetComponent<Graphic>(), "The board filter must not intercept UI gestures.");
        var rival = Match.Board.GetAllCells().Where(c => c.Side == Match.RivalSide).Select(c => Match.Mapper.GetWorldPosition(c)).ToArray();
        Vector2 half = new Vector2(Mathf.Abs(Match.Mapper.CellSize.x), Mathf.Abs(Match.Mapper.CellSize.y)) * .5f;
        Assert.That(surface.bounds.min.x, Is.EqualTo(rival.Min(p => p.x) - half.x).Within(.001f));
        Assert.That(surface.bounds.max.x, Is.EqualTo(rival.Max(p => p.x) + half.x).Within(.001f));
        Assert.That(surface.bounds.min.y, Is.EqualTo(rival.Min(p => p.y) - half.y).Within(.001f));
        Assert.That(surface.bounds.max.y, Is.EqualTo(rival.Max(p => p.y) + half.y).Within(.001f));
        foreach (var cell in Match.Board.GetAllCells())
        {
            Vector3 point = Match.Mapper.GetWorldPosition(cell);
            bool covered = point.x > surface.bounds.min.x && point.x < surface.bounds.max.x &&
                point.y > surface.bounds.min.y && point.y < surface.bounds.max.y;
            Assert.AreEqual(cell.Side == Match.RivalSide, covered, "Only the rival's cells receive the red filter: " + cell.Coordinates);
        }
        Assert.IsEmpty(Lines, "The drag must not create the retired own-cell mini grid.");
        Assert.That(surface.color.a, Is.InRange(.59f, .65f), "The same readable red filter is used on every map.");
        Assert.AreEqual(29, surface.sortingOrder);
    }
    void AssertHidden()
    {
        Assert.IsTrue(RivalSurface == null || !RivalSurface.gameObject.activeInHierarchy);
        Assert.IsEmpty(Lines);
        Assert.IsFalse(ui.GetComponentsInChildren<SpriteRenderer>(true).Any(r => r.name == "Own placement surface"));
    }
    string Economy()
    {
        var p = Match.Player;
        return p.Coins + "/" + p.OfferVersion + "/" + p.PoolCount + "/" + p.Rerolls + ":" +
            string.Join(";", p.Offers.Select(o => o == null ? "empty" : o.UnitId + "/" + o.Token)) + ":" +
            string.Join(";", p.Owned.OrderBy(pair => pair.Key).Select(pair => pair.Key + "/" + pair.Value.Copies + "/" +
                pair.Value.Paid + "/" + pair.Value.Location + "/" + pair.Value.Deployment + "/" + pair.Value.BriefSlot + "/" +
                pair.Value.NextTrick + "/" + string.Join(",", pair.Value.Tricks)));
    }
    static IEnumerator Capture(string name)
    {
        string folder = Path.GetFullPath(Path.Combine("Logs", "roadmap-v1.2", "board-side-feedback-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ")));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name + ".png");
        ScreenCapture.CaptureScreenshot(path);
        float deadline = Time.unscaledTime + 15;
        while ((!File.Exists(path) || new FileInfo(path).Length <= 24) && Time.unscaledTime < deadline) yield return null;
        Assert.IsTrue(File.Exists(path), "Native screenshot missing: " + path);
        byte[] bytes = File.ReadAllBytes(path); Assert.Greater(bytes.Length, 24);
        Assert.AreEqual(137, bytes[0]); Assert.AreEqual(80, bytes[1]); Assert.AreEqual(78, bytes[2]); Assert.AreEqual(71, bytes[3]);
        Assert.AreEqual(540, (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19]);
        Assert.AreEqual(960, (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23]);
        TestContext.WriteLine("Native board-side feedback capture: " + path);
    }
    Vector2 ScreenPoint(BoardCell cell) => ui.GameCamera.WorldToScreenPoint(Match.Mapper.GetWorldPosition(cell));
    RectTransform Find(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == name);
    static PointerEventData Pointer(Vector2 point, int id) => new PointerEventData(EventSystem.current)
        { position = point, pointerId = id, button = PointerEventData.InputButton.Left };
    static Vector2 Center(RectTransform rect)
    { Assert.IsNotNull(rect); Canvas.ForceUpdateCanvases(); return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)); }
}
