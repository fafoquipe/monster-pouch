using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class AttackRangePreviewPlayTests
{
    LocalGameUI ui;
    EronyaMapTestAccount account;
    InteractionCaptureGameView captureView;
    RectTransform ActiveModal => (RectTransform)typeof(LocalGameUI)
        .GetField("activeModal", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ui);
    AttackRangeGraphic Preview => ui.CanvasRoot.GetComponentInChildren<AttackRangeGraphic>(true);

    [UnitySetUp] public IEnumerator Setup()
    {
        // StartMatch is called directly. Give it the same unobstructed lobby as a player
        // who can already use the Battle button, without opening a local user's profile.
        account = new EronyaMapTestAccount(0);
        captureView=new InteractionCaptureGameView();yield return captureView.Open();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>();
        Assert.IsNotNull(ui);
        float deadline = Time.realtimeSinceStartup + 30f;
        while ((ui.CanvasRoot == null || LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive)
               && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsNotNull(ui.CanvasRoot);
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        Assert.IsFalse(ui.MapTransitionActive);
        var lobbyModal = ActiveModal;
        Assert.IsTrue(lobbyModal == null, $"Fixture's lobby is covered by '{lobbyModal?.name}'.");
        ui.Match.enabled = false;
        Assert.IsTrue(ui.Match.StartMatch("popow",new[] { "rosie" },721));
        ui.Match.Ready();
        typeof(MatchController).GetProperty("Phase").SetValue(ui.Match,MatchPhase.RoundResult);
        ui.Match.enabled = true; // The real transition callback requires its active owner.
        ui.Match.NextRound();
        yield return null; yield return null;
        yield return BoardSettled();
        Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
        Assert.AreEqual(2,ui.Match.Round);
        ui.Match.enabled = false;
    }

    IEnumerator BoardSettled()
    {
        float deadline=Time.realtimeSinceStartup+30;int clear=0;
        while(clear<3&&Time.realtimeSinceStartup<deadline)
        {clear=ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking||ui.AreRoundArrivalsInProgress||ui.Match.RoundTransitionPending||ui.Match.RoundIntroductionPending?0:clear+1;yield return null;}
        Assert.AreEqual(3,clear,"Wait for the map transition before range input.");
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        try { if (ui != null && ui.Match != null) { ui.CloseModal(); ui.Match.Menu(); } }
        finally { account?.Dispose(); account = null; ui = null; captureView?.RestoreSelection(); }
        if(captureView!=null)yield return captureView.WaitForRestoration();
        yield return null;
    }

    [UnityTest] public IEnumerator SelectionShowsClippedRangeAndTargetWithoutChangingTheBoard()
    {
        var match = ui.Match;
        var owned = match.Player.Monster;
        Assert.IsTrue(match.Place(owned.Definition.Id,match.Board.GetCell(0,8)));
        var actors = match.Actors.Values.ToArray();
        var positions = actors.Select(a=>a.CurrentCell).ToArray();
        ui.Select(owned);
        yield return null; yield return null;
        Assert.IsTrue(Preview.gameObject.activeSelf);
        Assert.IsFalse(Preview.raycastTarget);
        Assert.AreEqual(owned.Deployment,Preview.SourceCell);
        Assert.AreEqual(ExpectedVisibleBotTarget(),Preview.TargetCell);
        AssertTargetCenteredInCell();
        int range = UnitStats.FromDefinition(owned,match.Round).AttackRange;
        AssertBounds(new Vector2Int(0,8),range);
        Assert.Less(Preview.PathProgress,1,"The path should begin drawing at the selected character.");
        Canvas.ForceUpdateCanvases();
        int initialVertices = VertexCount();
        yield return new WaitForSecondsRealtime(.24f);
        Assert.That(Preview.PathProgress,Is.InRange(.05f,.95f));
        Canvas.ForceUpdateCanvases();
        Assert.Greater(VertexCount(),initialVertices,"Dashes appear progressively along the fixed path.");
        var drawing = Preview.canvasRenderer.GetMesh();
        try
        {
            Assert.IsTrue(drawing.colors.Any(c=>c.a>0 && c.a<.5f),
                "New dashes fade in at the advancing end instead of appearing abruptly.");
        }
        finally { Object.Destroy(drawing); }
        yield return Capture("range-path-drawing");
        yield return new WaitForSecondsRealtime(.75f);
        Assert.AreEqual(1,Preview.PathProgress);
        Canvas.ForceUpdateCanvases();
        var mesh = Preview.canvasRenderer.GetMesh();
        try
        {
            Assert.Greater(mesh.vertexCount,100,"The boundary and path must be dashed, with a visible star.");
            Assert.IsTrue(mesh.colors.Any(c=>c.r>.9f && c.g>.7f && c.b<.6f),"The endpoint star is gold.");
            Assert.IsTrue(mesh.colors.Where(c=>c.r>.9f && c.g>.7f).All(c=>Mathf.Abs(c.a-.5f)<.01f),
                "The star's colored bands stay half transparent over the character.");
        }
        finally { Object.Destroy(mesh); }
        CollectionAssert.AreEqual(actors,match.Actors.Values);
        CollectionAssert.AreEqual(positions,actors.Select(a=>a.CurrentCell));
        Assert.IsTrue(actors.All(a=>ReferenceEquals(a.CurrentCell.OccupiedBy,a)));
        yield return new WaitForSecondsRealtime(.3f);
        yield return Capture("selected-range-cell-center",true);
    }

    [UnityTest] public IEnumerator OfferAndFieldDragFollowTheHoveredCellAndHideOutsideTheField()
    {
        var match = ui.Match;
        var offer = match.Player.Offers.First(o=>o!=null && o.UnitId=="rosie");
        int slot = Enumerable.Range(0,match.Player.Offers.Count).First(i=>match.Player.Offers[i]==offer);
        yield return new WaitForSecondsRealtime(.6f);
        var first = match.Board.GetCell(0,9);
        ui.PreviewOffer(slot,offer.Token,ScreenPoint(first));
        yield return null;
        Assert.IsTrue(Preview.gameObject.activeSelf);
        Assert.AreEqual(first.Coordinates,Preview.SourceCell);
        AssertBounds(first.Coordinates,match.Config.Get("rosie").AttackRange);
        Assert.IsFalse(match.Player.Owned.ContainsKey("rosie"),"A preview must not buy the offer.");
        ui.DropOffer(slot,offer.Token,ScreenPoint(first));
        yield return null; yield return null;
        var owned = match.Player.Owned["rosie"];
        Assert.AreEqual(first.Coordinates,owned.Deployment);
        var next = match.Board.GetCell(5,6);
        ui.DragPreview(owned,ScreenPoint(next));
        yield return null;
        Assert.AreEqual(next.Coordinates,Preview.SourceCell);
        Assert.AreEqual(first.Coordinates,owned.Deployment,"Hovering must not move the actor.");
        yield return Capture("dragged-range");
        ui.DragPreview(owned,new Vector2(-100,-100));
        yield return null;yield return null;
        Assert.IsFalse(Preview.gameObject.activeSelf);
        ui.EndDragPreview();
        yield return null;
        Assert.AreEqual(first.Coordinates,Preview.SourceCell);
        ui.Drop(owned,ScreenPoint(next));
        yield return null; yield return null;
        Assert.AreEqual(next.Coordinates,owned.Deployment);
        Assert.AreEqual(next.Coordinates,Preview.SourceCell);
    }

    [UnityTest] public IEnumerator BotHistoricalFormationDrivesPreviewWithoutRevealingNewMoves()
    {
        var match = ui.Match;
        // An asymmetric legal source makes this fixture independent of tie-breaking.
        Assert.IsTrue(match.Place(match.Player.Monster.Definition.Id,match.Board.GetCell(0,8)));
        ui.Select(match.Player.Monster);
        yield return null; yield return null;
        var revealed = match.Bot.Monster.Deployment;
        var hidden = match.Config.FormationCells(match.Bot.Monster.Definition,match.RivalSide)
            .First(p=>p!=revealed && !match.Bot.Owned.Values.Any(u=>u.Location==UnitLocation.Field && u.Deployment==p));
        typeof(OwnedUnit).GetProperty("UpgradePurchasedRound").SetValue(match.Bot.Monster,match.Round);
        Assert.IsTrue(match.Bot.TrySetLocation(match.Bot.Monster.Definition.Id,UnitLocation.Field,hidden,out _));
        ui.RenderPage();
        yield return null;
        Assert.AreEqual(ExpectedVisibleBotTarget(),Preview.TargetCell,"Prediction uses only the previously revealed formation.");
        var current=new System.Collections.Generic.List<PreparationShadowPosition>();
        match.CollectPreparationShadows(match.RivalSide,current);
        CollectionAssert.AreEquivalent(match.PreviousOpponent.Select(e=>e.Position),current.Select(p=>p.Cell),"Bot moves cannot replace the previous deployment.");
        match.Ready();
        yield return null; yield return null;
        Assert.IsFalse(Preview.gameObject.activeSelf);
    }

    [UnityTest] public IEnumerator BurrowingClearsTheRangeAndBlocksCombatTapsUntilEmergence()
    {
        var match = ui.Match;
        match.Ready();
        yield return null; yield return null;
        Assert.AreEqual(MatchPhase.Combat, match.Phase);
        // The scene loads its artwork and may run the map iris on real time while the match clock is frozen.
        float deadline = Time.realtimeSinceStartup + 30f;
        int uncoveredFrames = 0;
        while (uncoveredFrames < 3 && Time.realtimeSinceStartup < deadline)
        {
            uncoveredFrames = LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive ? 0 : uncoveredFrames + 1;
            yield return null;
        }
        Assert.AreEqual(3, uncoveredFrames, "The board must be uncovered before testing combat input.");
        Assert.IsFalse(match.Paused);
        var owned = match.Player.Monster;
        var actor = match.Actors[owned];
        Vector2 Press()
        {
            Vector2 point = ui.GameCamera.WorldToScreenPoint(actor.transform.position + Vector3.up * .45f);
            Assert.IsTrue(ui.GameCamera.pixelRect.Contains(point), $"Actor at {point} lies outside {ui.GameCamera.pixelRect}.");
            if (!ui.BeginBoardPointer(point))
            {
                var gestureActive = typeof(LocalGameUI).GetProperty("BoardPointerActive",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ui);
                Assert.Fail($"Combat press at {point} rejected. UI enabled={ui.isActiveAndEnabled}, " +
                    $"phase={match.Phase}, paused={match.Paused}, iris={ui.MapTransitionActive}, " +
                    $"loading={LoadingArtworkScreen.IsBlocking}, modal={ActiveModal?.name ?? "(none)"}, prior gesture={gestureActive}.");
            }
            return point;
        }
        void Tap()
        {
            ui.EndBoardPointer(Press());
            if(!actor.IsUnderground){Assert.IsNotNull(ActiveModal);ui.CloseModal();}
        }
        var underground = typeof(BattleUnit).GetProperty(nameof(BattleUnit.IsUnderground));
        Tap(); yield return null;
        Assert.IsTrue(Preview.gameObject.activeSelf);
        Vector2 heldPoint = Press();
        underground.SetValue(actor, true);
        ui.EndBoardPointer(heldPoint);
        yield return null;
        Assert.IsFalse(Preview.gameObject.activeSelf);
        Tap(); ui.Select(owned); yield return null;
        Assert.IsFalse(Preview.gameObject.activeSelf);
        underground.SetValue(actor, false);
        yield return null;
        Assert.IsFalse(Preview.gameObject.activeSelf);
        Tap(); yield return null;
        Assert.IsTrue(Preview.gameObject.activeSelf);
        Assert.AreEqual(actor.CurrentCell.Coordinates, Preview.SourceCell);
    }

    [UnityTest] public IEnumerator CombatTapInspectsAndClosingPreservesLiveRangeAndActualTargetForEitherSide()
    {
        var match=ui.Match;
        match.Ready();yield return null;yield return null;
        yield return BoardSettled();
        Assert.AreEqual(MatchPhase.Combat,match.Phase);
        match.Simulation.Step(2f);
        var actor=match.Actors[match.Player.Monster];
        var target=match.Simulation.CurrentTarget(actor);
        Assert.IsNotNull(target);
        // The current seeded rival may be mid-jump. Test movement only after its
        // real simulation releases protection; never disable the gameplay guard.
        for(int step=0;step<500&&(actor.IsProtectedDuringJump||target.IsProtectedDuringJump);step++)
        {
            match.Simulation.Step(.01f);
            target=match.Simulation.CurrentTarget(actor);
            Assert.IsNotNull(target);
        }
        Assert.IsFalse(actor.IsProtectedDuringJump);Assert.IsFalse(target.IsProtectedDuringJump);
        void Tap(BattleUnit unit)
        {
            Vector2 point=ui.GameCamera.WorldToScreenPoint(unit.transform.position+Vector3.up*.45f);
            Assert.IsTrue(ui.BeginBoardPointer(point));ui.EndBoardPointer(point);
            Assert.IsNotNull(ActiveModal,"A combat tap opens character information.");ui.CloseModal();
        }
        Tap(actor);yield return null;yield return null;
        Assert.IsTrue(Preview.gameObject.activeSelf);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Inspection shade"));
        Assert.AreEqual(actor.CurrentCell.Coordinates,Preview.SourceCell);
        Assert.AreEqual(target.CurrentCell.Coordinates,Preview.TargetCell);
        Assert.AreEqual(1,Preview.PathProgress,"The current target is immediately visible during combat.");
        AssertBounds(actor.CurrentCell.Coordinates,actor.BaseStats.AttackRange);
        var free=match.Board.GetAllCells().First(c=>!c.IsBlocked&&c.OccupiedBy==null&&c.ReservedBy==null);
        Assert.IsTrue(match.Board.TryRepositionUnit(target,free));
        target.transform.position=match.Mapper.GetWorldPosition(free);
        yield return null;
        Assert.AreEqual(free.Coordinates,Preview.TargetCell);
        Assert.Less(Vector2.Distance(ui.ToCanvas(ui.GameCamera.WorldToScreenPoint(target.transform.position)),Preview.Target.Value),.1f);
        Tap(target);yield return null;yield return null;
        Assert.AreEqual(target.CurrentCell.Coordinates,Preview.SourceCell);
        Assert.AreEqual(match.Simulation.CurrentTarget(target)?.CurrentCell?.Coordinates,Preview.TargetCell);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Inspection shade"));
        Tap(actor);yield return null;
        target.ApplyDamage(int.MaxValue);yield return null;
        Assert.IsNull(Preview.TargetCell,"A defeated enemy must not retain a target marker.");
        actor.ApplyDamage(int.MaxValue);yield return null;
        Assert.IsFalse(Preview.gameObject.activeSelf);
    }

    [UnityTest] public IEnumerator FlippedOnlineBoardKeepsRangeAndTargetAligned()
    {
        var match = ui.Match;
        match.Menu();
        Assert.IsTrue(match.StartOnlineMatch(BoardSide.Red,"popow",new[] { "rosie" },"bugaloo",new[] { "flo" },921,
            CardTableTheme.MapId(CardTableTheme.Current),CardTableTheme.MapId(CardTableTheme.Current)));
        yield return BoardSettled();
        ui.Select(match.Player.Monster);
        yield return null; yield return null;
        Assert.IsTrue(match.Mapper.Flipped);
        AssertBounds(match.Player.Monster.Deployment,UnitStats.FromDefinition(match.Player.Monster,match.Round).AttackRange);
        Assert.AreEqual(match.InitialOpponent.Position,Preview.TargetCell,"First online preparation exposes only the hero default.");
        AssertTargetCenteredInCell();
    }

    Vector2Int ExpectedVisibleBotTarget()
    {
        Assert.IsFalse(ui.Match.IsOnline);
        var cells=new System.Collections.Generic.List<PreparationShadowPosition>();
        ui.Match.CollectPreparationShadows(ui.Match.RivalSide,cells);
        Assert.IsNotEmpty(cells);
        var source=Preview.SourceCell;
        int Distance(PreparationShadowPosition p)=>(p.X-source.x)*(p.X-source.x)+(p.Y-source.y)*(p.Y-source.y);
        var ranked=cells.OrderBy(Distance).ToArray();
        // This seeded open board must have a unique nearest reachable target.
        // Do not copy the predictor or introduce a different tie-break.
        if(ranked.Length>1)Assert.Less(Distance(ranked[0]),Distance(ranked[1]),"Fixture requires a unique nearest target.");
        return ranked[0].Cell;
    }

    void AssertTargetCenteredInCell()
    {
        var cell = Preview.TargetCell.Value;
        Vector2 center = ui.ToCanvas(ScreenPoint(ui.Match.Board.GetCell(cell.x,cell.y)));
        Assert.Less(Vector2.Distance(center,Preview.Target.Value),.5f,
            "The endpoint star stays in the center of the target's occupied tile.");
    }

    Vector2 ScreenPoint(BoardCell cell) => ui.GameCamera.WorldToScreenPoint(ui.Match.Mapper.GetWorldPosition(cell));
    int VertexCount()
    {
        var mesh = Preview.canvasRenderer.GetMesh();
        try { return mesh.vertexCount; }
        finally { Object.Destroy(mesh); }
    }
    void AssertBounds(Vector2Int cell, int range)
    {
        var match = ui.Match;
        var min = match.Mapper.GetWorldPosition(match.Board.GetCell(Mathf.Max(0,cell.x-range),Mathf.Max(0,cell.y-range)));
        var max = match.Mapper.GetWorldPosition(match.Board.GetCell(Mathf.Min(5,cell.x+range),Mathf.Min(9,cell.y+range)));
        var half = new Vector3(Mathf.Abs(match.Mapper.CellSize.x),Mathf.Abs(match.Mapper.CellSize.y))*.5f;
        Vector3 low=Vector3.Min(min,max)-half,high=Vector3.Max(min,max)+half;
        // A perspective trapezoid can reach x extrema at either top or bottom.
        // Keep half-pixel precision and project all four actual tile corners.
        var corners=new[]{new Vector3(low.x,low.y),new Vector3(low.x,high.y),
            new Vector3(high.x,low.y),new Vector3(high.x,high.y)}
            .Select(world=>ui.ToCanvas(ui.GameCamera.WorldToScreenPoint(world))).ToArray();
        Assert.That(Preview.RangeBounds.xMin,Is.EqualTo(corners.Min(p=>p.x)).Within(.5f));
        Assert.That(Preview.RangeBounds.yMin,Is.EqualTo(corners.Min(p=>p.y)).Within(.5f));
        Assert.That(Preview.RangeBounds.xMax,Is.EqualTo(corners.Max(p=>p.x)).Within(.5f));
        Assert.That(Preview.RangeBounds.yMax,Is.EqualTo(corners.Max(p=>p.y)).Within(.5f));
    }

    IEnumerator Capture(string name, bool verifyVisibleStar = false)
    {
        // Capture the real overlay and all cameras. A camera-only render with the
        // board's custom projection does not reproduce ScreenSpaceOverlay UI.
        Texture2D image=null,without=null;
        try
        {
            Canvas.ForceUpdateCanvases();
            yield return new WaitForEndOfFrame();
            image=ScreenCapture.CaptureScreenshotAsTexture();
            string folder = Path.Combine(Application.dataPath,"../Logs/local-validation/attack-range-preview");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder,name+".png"),image.EncodeToPNG());
            if (verifyVisibleStar)
            {
                var cell = Preview.TargetCell.Value;
                Vector2 screen = ScreenPoint(ui.Match.Board.GetCell(cell.x,cell.y));
                var area = new RectInt(Mathf.RoundToInt(screen.x)-16,Mathf.RoundToInt(screen.y)-16,32,32);
                var withMarker = image.GetPixels(area.x,area.y,area.width,area.height);
                Preview.enabled = false;
                Canvas.ForceUpdateCanvases();
                yield return new WaitForEndOfFrame();
                without=ScreenCapture.CaptureScreenshotAsTexture();
                var withoutMarker = without.GetPixels(area.x,area.y,area.width,area.height);
                int changed = Enumerable.Range(0,withMarker.Length).Count(i=>
                    Mathf.Abs(withMarker[i].r-withoutMarker[i].r)+
                    Mathf.Abs(withMarker[i].g-withoutMarker[i].g)+
                    Mathf.Abs(withMarker[i].b-withoutMarker[i].b)>.2f);
                Assert.Greater(changed,75,"The rendered star must be visible at the target's tile center.");
            }
        }
        finally
        {
            if (Preview != null) Preview.enabled = true;
            if(image!=null)Object.Destroy(image);if(without!=null)Object.Destroy(without);
        }
    }
}
