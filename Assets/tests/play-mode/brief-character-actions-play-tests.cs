using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class BriefCharacterActionsPlayTests
{
    LocalGameUI ui;EronyaMapTestAccount account;
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    RectTransform Part(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name==name);
    RectTransform Actions=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().SingleOrDefault(r=>r.name=="Character actions");
    DeckLibrary Decks=>(DeckLibrary)typeof(LocalGameUI).GetField("decks",Private).GetValue(ui);
    ScrollRect Scroll=>Part("Collection viewport").GetComponent<ScrollRect>();
    static Vector2 Center(RectTransform rect)=>RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
    RaycastResult Raycast(Vector2 point)
    {
        var results=new List<RaycastResult>();EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=point},results);
        Assert.IsNotEmpty(results);return results[0];
    }
    void Tap(Vector2 point,GameObject expectedClickHandler)
    {
        var hit=Raycast(point);
        Assert.AreSame(expectedClickHandler,ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.gameObject),"A single native tap must reach its actual target, not the outside-dismiss shield.");
        var pointer=new PointerEventData(EventSystem.current){position=point,pressPosition=point,button=PointerEventData.InputButton.Left,pointerPressRaycast=hit,eligibleForClick=true};
        var down=ExecuteEvents.ExecuteHierarchy(hit.gameObject,pointer,ExecuteEvents.pointerDownHandler);
        if(down!=null)ExecuteEvents.Execute(down,pointer,ExecuteEvents.pointerUpHandler);
        ExecuteEvents.ExecuteHierarchy(hit.gameObject,pointer,ExecuteEvents.pointerClickHandler);
    }
    void Tap(RectTransform rect)=>Tap(Center(rect),rect.gameObject);
    RectTransform[] FirstRowCards()
    {
        var cards=Scroll.content.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("loadout-")).Select(b=>(RectTransform)b.transform).ToArray();
        float top=cards.Max(c=>c.anchoredPosition.y);
        var row=cards.Where(c=>Mathf.Abs(c.anchoredPosition.y-top)<1).OrderBy(c=>c.anchoredPosition.x).ToArray();
        Assert.GreaterOrEqual(row.Length,2);return row;
    }
    [UnitySetUp]public IEnumerator OpenNativeBrief()
    {
        account=new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        ui.OpenDecks();yield return new WaitForSecondsRealtime(.4f);
        ui.OpenCharacterPicker(0);yield return new WaitForSecondsRealtime(.45f);Canvas.ForceUpdateCanvases();
        Assert.IsNotNull(Part("Brief cabinet"));Assert.IsNotNull(Part("Collection viewport"));
    }
    [UnityTearDown]public IEnumerator Restore()
    {if(ui!=null){ui.CloseModal();ui.Match.Menu();}account?.Dispose();yield return null;}

    [UnityTest]public IEnumerator OneTapSwitchesBetweenCardsAndViewportGapsOrHeadersDismissOnlyTheMiniPanel()
    {
        string saved=Decks.Serialize();var viewport=Part("Collection viewport");var scroll=Scroll;var grid=scroll.content;
        var row=FirstRowCards();var first=row[0];var second=row[1];
        Tap(first);yield return null;Canvas.ForceUpdateCanvases();
        Assert.IsNotNull(Actions);Assert.AreEqual(first.anchoredPosition.x,Actions.anchoredPosition.x,.001f);
        float offset=grid.anchoredPosition.y;var original=Actions;
        Tap(second);
        Assert.IsNotNull(Actions);Assert.AreNotSame(original,Actions);
        Assert.AreEqual(second.anchoredPosition.x,Actions.anchoredPosition.x,.001f);
        Assert.AreEqual(offset,grid.anchoredPosition.y,.001f,"Switching within the visible row keeps the scroll offset.");
        Assert.AreSame(viewport,Part("Collection viewport"));Assert.AreSame(scroll,Scroll);Assert.AreEqual(saved,Decks.Serialize());
        // The narrow gap between two real cards belongs to the viewport, even
        // though it is outside the mini panel and within the global shade.
        Vector2 gapLocal=new Vector2(first.anchoredPosition.x+first.rect.width+6,first.anchoredPosition.y-first.rect.height*.5f);
        Tap(RectTransformUtility.WorldToScreenPoint(null,grid.TransformPoint(gapLocal)),viewport.gameObject);
        Assert.IsNull(Actions);Assert.IsNotNull(Part("Character selection"));Assert.AreEqual(offset,grid.anchoredPosition.y,.001f);
        Tap(first);Assert.IsNotNull(Actions);
        scroll.verticalNormalizedPosition=1;scroll.StopMovement();yield return null;Canvas.ForceUpdateCanvases();
        var heading=grid.GetComponentsInChildren<RectTransform>().First(r=>r.name.StartsWith("Faction heading "));
        Tap(Center(heading),viewport.gameObject);
        Assert.IsNull(Actions);Assert.IsNotNull(Part("Character selection"));Assert.AreEqual(saved,Decks.Serialize());
    }
    [UnityTest]public IEnumerator AVerticalDragOnAnotherCardKeepsNativeScrollAndNeverChoosesTheCard()
    {
        var row=FirstRowCards();Tap(row[0]);yield return null;Canvas.ForceUpdateCanvases();
        var actions=Actions;var scroll=Scroll;float before=scroll.content.anchoredPosition.y;string deck=Decks.Serialize();
        Vector2 start=Center(row[1]);var hit=Raycast(start);
        Assert.AreSame(row[1].gameObject,ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.gameObject));
        var drag=ExecuteEvents.GetEventHandler<IDragHandler>(hit.gameObject);
        Assert.AreSame(scroll.gameObject,drag,"The native ScrollRect must retain ownership of vertical movement.");
        var pointer=new PointerEventData(EventSystem.current){position=start,pressPosition=start,button=PointerEventData.InputButton.Left,pointerPressRaycast=hit,eligibleForClick=false,dragging=true};
        ExecuteEvents.Execute(drag,pointer,ExecuteEvents.initializePotentialDrag);
        ExecuteEvents.Execute(drag,pointer,ExecuteEvents.beginDragHandler);
        pointer.position=start+Vector2.up*48;
        ExecuteEvents.Execute(drag,pointer,ExecuteEvents.dragHandler);
        ExecuteEvents.Execute(drag,pointer,ExecuteEvents.endDragHandler);
        yield return null;
        Assert.Greater(scroll.content.anchoredPosition.y,before+10);
        Assert.AreSame(actions,Actions,"Dragging must not select a card or consume the first drag as dismissal.");
        Assert.AreEqual(deck,Decks.Serialize());
    }
    [UnityTest]public IEnumerator DetailsAndUseStillReceiveRealRaycastClicksAfterSwitchingCards()
    {
        var row=FirstRowCards();Tap(row[0]);yield return null;Canvas.ForceUpdateCanvases();
        Tap(row[1]);yield return null;Canvas.ForceUpdateCanvases();
        string id=row[1].name.Substring("loadout-".Length);
        Tap(Part("character-preview-details"));yield return new WaitForSecondsRealtime(.35f);
        Assert.IsNotNull(Part("Character details"));
        Tap(Part("character-details-back"));yield return new WaitForSecondsRealtime(.45f);Canvas.ForceUpdateCanvases();
        Assert.IsNotNull(Actions);Tap(Part("character-preview-use"));yield return null;yield return null;
        Assert.AreEqual(id,Decks.Current.Whelps[0]);Assert.IsNotNull(Part("Character selection"));
    }
}
