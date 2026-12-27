using System.Collections;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        int menuTab=2;
        RectTransform menuNavigation,outgoingMenu,menuSwipeSurface;
        Coroutine menuSlide;
        bool navigatingMenu,renderingMenuPreview;
        RectTransform menuPreview;
        RectTransform menuTransitionViewport,menuTransitionContent,menuTransitionBackground;
        int menuSwipeOrigin,menuPreviewTab=-1;
        float menuSwipeWidth,menuSwipeOffset,menuSwipeScale;
        bool menuDragging,menuSwipeSettling,menuSwipeCommit,menuSwipeHeld;
        public int MenuTab=>menuTab;
        public bool CanSwipeMenu=>PlazaAllowsSwipe&&!TutorialRestricted&&Match.Phase==MatchPhase.Menu&&ModernMenu&&!MapTransitionActive&&
            (modal==null||modal.name=="Help"||modal.name=="Audio"||modal.name=="Map gallery"||modal.name=="Effect collection"||modal.name=="Character skins"||modal.name=="Character details"||
             (modal.name=="Character selection"&&collectionPickerSlot==-2));

        string MenuPageForTab(int index)=>index==0?"shop":index==1?"decks":index==3&&PlazaTabAvailable?"plaza":index==4?"challenges":"home";
        // The safe portrait is fitted entirely inside the display's safe area. Its
        // rendered width, rather than the physical display (including margins),
        // is the visible page width on phones, tablets and landscape screens.
        float MenuSlideWidth=>Mathf.Max(1,CanvasRoot.rect.width);

        public bool BeginMenuSwipe(Vector2 delta)
        {
            if(!CanSwipeMenu||menuSwipeHeld||!MenuSwipeGesture.IsHorizontalDrag(delta))return false;
            // Settle the previously chosen page before accepting the next gesture.
            // A transition must never consume a fresh drag or require another press.
            StopMenuSlide();
            menuSwipeOrigin=menuTab;menuSwipeWidth=MenuSlideWidth;menuSwipeOffset=0;
            menuSwipeScale=Mathf.Max(.01f,canvasScaler.scaleFactor);
            menuDragging=true;menuSwipeHeld=true;menuSwipeCommit=false;
            SetMenuInput(false);
            PrepareMenuTransition();
            UpdateMenuSwipe(delta);
            return true;
        }
        public void UpdateMenuSwipe(Vector2 delta)
        {
            if(!menuDragging)return;
            float offset=delta.x/menuSwipeScale;
            int step=offset<0?1:-1;
            int target=menuSwipeOrigin+step;
            if(target==3&&!PlazaTabAvailable)target+=step;
            if(target>=0&&target<=4)
            {
                if(menuPreviewTab!=target)BuildMenuPreview(target);
                offset=Mathf.Clamp(offset,-menuSwipeWidth,menuSwipeWidth);
            }
            else
            {
                DiscardMenuPreview();
                // A little resistance at either end, without wrapping the tabs.
                offset=Mathf.Clamp(offset*.18f,-menuSwipeWidth*.12f,menuSwipeWidth*.12f);
            }
            PositionMenuSwipe(offset);
        }
        public void EndMenuSwipe(Vector2 delta)
        {
            if(!menuSwipeHeld)return;
            UpdateMenuSwipe(delta);menuSwipeHeld=false;
            // Only release chooses a destination. Keep following the pointer
            // beyond the threshold and allow reversal throughout the drag.
            float distance=Mathf.Abs(menuSwipeOffset),threshold=menuSwipeWidth/3f;
            menuSwipeCommit=menuPreview!=null&&(distance>=threshold||Mathf.Approximately(distance,threshold));
            if(menuSwipeCommit)PlaySound("UI_roce_papel");
            menuDragging=false;menuSwipeSettling=true;
            menuSlide=StartCoroutine(SettleMenuSwipe());
        }
        public void CancelMenuSwipe()
        {
            if(!menuSwipeHeld)return;
            menuSwipeHeld=false;menuSwipeCommit=false;
            menuDragging=false;FinishMenuSwipe();
        }
        public void SwipeMenu(Vector2 delta)
        {
            if(BeginMenuSwipe(delta))EndMenuSwipe(delta);
        }
        void BuildMenuPreview(int index)
        {
            DiscardMenuPreview();
            menuPreview=Panel(CanvasRoot,"Menu swipe preview",new Rect(0,0,540,960),Color.clear,false);
            SetMenuRootInput(menuPreview,false);
            var currentPage=page;var currentModal=modal;string currentMenuPage=menuPage;
            var currentBackdrop=screenBackdrop.sprite;var currentColor=screenBackdrop.color;
            var currentModalBackdrop=modalScreenBackdrop;var currentModalShield=modalScreenShield;
            bool previousPreview=renderingMenuPreview;renderingMenuPreview=true;
            try
            {
                // Render alongside the current page so cancelling preserves its controls and scroll position.
                page=menuPreview;modal=null;menuPage=MenuPageForTab(index);
                if(menuPage=="plaza"&&PlazaTabAvailable)RenderPlazaTab();
                else if(menuPage=="decks")RenderDeckRoom();
                else if(menuPage=="shop"||menuPage=="challenges")RenderComingSoon();
                else RenderHomeRoom();
                menuPreviewTab=index;
            }
            finally
            {
                page=currentPage;modal=currentModal;menuPage=currentMenuPage;
                screenBackdrop.sprite=currentBackdrop;screenBackdrop.color=currentColor;
                modalScreenBackdrop=currentModalBackdrop;modalScreenShield=currentModalShield;
                renderingMenuPreview=previousPreview;
            }
            RaiseMenuNavigation();
            PrepareMenuTransition();
        }
        // Artwork stays stationary, and controls still move by one portrait width.
        // The mask reaches the physical top/bottom without exposing adjacent pages
        // in landscape margins. Its inner root keeps the original portrait origin.
        void PrepareMenuTransition()
        {
            if(menuTransitionViewport==null)
            {
                Rect clip=MenuTransitionClipBounds;
                menuTransitionViewport=Panel(CanvasRoot,"Menu transition viewport",clip,Color.white,false);
                menuTransitionViewport.gameObject.AddComponent<Mask>().showMaskGraphic=false;
                menuTransitionViewport.gameObject.AddComponent<RectMask2D>();
                menuTransitionViewport.SetSiblingIndex(page.GetSiblingIndex());
                menuTransitionContent=Panel(menuTransitionViewport,"Menu transition content",new Rect(0,-clip.y,540,960),Color.clear,false);
                var backdrop=page.Find("Menu background");
                if(backdrop!=null)
                {
                    menuTransitionBackground=Instantiate(backdrop.gameObject,CanvasRoot,false).GetComponent<RectTransform>();
                    menuTransitionBackground.name="Menu transition background";
                    menuTransitionBackground.SetSiblingIndex(menuTransitionViewport.GetSiblingIndex());
                }
            }
            PrepareMenuTransitionRoot(page);PrepareMenuTransitionRoot(outgoingMenu);PrepareMenuTransitionRoot(menuPreview);
            if(modal!=null&&modal.parent!=menuTransitionContent)modal.SetParent(menuTransitionContent,false);
            RaiseMenuNavigation();
        }
        void PrepareMenuTransitionRoot(RectTransform root)
        {
            if(root==null||root.parent==menuTransitionContent)return;
            root.SetParent(menuTransitionContent,false);
            var backdrop=root.Find("Menu background");if(backdrop!=null)backdrop.gameObject.SetActive(false);
        }
        void FinishMenuTransition()
        {
            if(menuTransitionViewport==null)return;
            page.SetParent(CanvasRoot,false);
            page.SetSiblingIndex(menuTransitionViewport.GetSiblingIndex());
            if(modal!=null)modal.SetParent(CanvasRoot,false);
            var backdrop=page.Find("Menu background");if(backdrop!=null)backdrop.gameObject.SetActive(true);
            menuTransitionViewport.gameObject.SetActive(false);Destroy(menuTransitionViewport.gameObject);menuTransitionViewport=null;menuTransitionContent=null;
            if(menuTransitionBackground!=null){menuTransitionBackground.gameObject.SetActive(false);Destroy(menuTransitionBackground.gameObject);}menuTransitionBackground=null;
            RaiseMenuNavigation();
        }
        void PositionMenuSwipe(float offset)
        {
            menuSwipeOffset=offset;page.anchoredPosition=new Vector2(offset,0);
            if(modal!=null)modal.anchoredPosition=page.anchoredPosition;
            if(menuPreview!=null)
                menuPreview.anchoredPosition=new Vector2(offset+(menuPreviewTab>menuSwipeOrigin?menuSwipeWidth:-menuSwipeWidth),0);
        }
        IEnumerator SettleMenuSwipe()
        {
            float start=menuSwipeOffset;
            float end=menuSwipeCommit?(menuPreviewTab>menuSwipeOrigin?-menuSwipeWidth:menuSwipeWidth):0;
            float duration=Mathf.Lerp(.26f,.36f,Mathf.Abs(end-start)/menuSwipeWidth);
            float started=Time.unscaledTime;
            while(Time.unscaledTime-started<duration&&Match.Phase==MatchPhase.Menu)
            {
                float progress=(Time.unscaledTime-started)/duration;
                PositionMenuSwipe(Mathf.Lerp(start,end,Mathf.SmoothStep(0,1,progress)));
                yield return null;
            }
            FinishMenuSwipe();menuSlide=null;
        }
        void FinishMenuSwipe()
        {
            menuDragging=false;menuSwipeSettling=false;
            if(menuSwipeCommit&&menuPreview!=null)
            {
                // Remove the old page roots immediately so Find cannot reactivate
                // an outgoing backdrop queued for end-of-frame destruction.
                while(page.childCount>0)
                {
                    var child=page.GetChild(page.childCount-1);child.gameObject.SetActive(false);
                    child.SetParent(menuTransitionViewport,false);Destroy(child.gameObject);
                }
                if(menuTab==3)LeavePlazaView();
                menuTab=menuPreviewTab;menuPage=MenuPageForTab(menuTab);
                CloseModal();
                screenBackdrop.sprite=null;
                screenBackdrop.color=LobbyArtworkForMenuAvailable?Color.black:PixelScenery.MarginColor;
                while(menuPreview.childCount>0)menuPreview.GetChild(0).SetParent(page,false);
                if(menuNavigation!=null){menuNavigation.gameObject.SetActive(false);Destroy(menuNavigation.gameObject);}
                menuNavigation=null;RenderNavigation();
            }
            menuSwipeCommit=false;DiscardMenuPreview();
            menuSwipeOffset=0;page.anchoredPosition=Vector2.zero;
            if(modal!=null)modal.anchoredPosition=Vector2.zero;
            FinishMenuTransition();
            SetMenuInput(true);RaiseMenuNavigation();
        }
        void DiscardMenuPreview()
        {
            if(menuPreviewTab==3&&menuTab!=3)LeavePlazaView();
            if(menuPreview!=null){menuPreview.gameObject.SetActive(false);Destroy(menuPreview.gameObject);}
            menuPreview=null;menuPreviewTab=-1;
        }
        static void SetMenuRootInput(RectTransform root,bool enabled)
        {
            if(root==null)return;
            var group=root.GetComponent<CanvasGroup>();if(group==null)group=root.gameObject.AddComponent<CanvasGroup>();
            // A disabled CanvasGroup tints every nested Selectable. Only suspend
            // hit testing during the slide, retaining each button's own state.
            group.blocksRaycasts=enabled;
            if(enabled)return;
            var events=EventSystem.current;
            if(events!=null && !events.alreadySelecting && events.currentSelectedGameObject!=null &&
                events.currentSelectedGameObject.transform.IsChildOf(root))
                events.SetSelectedGameObject(null);
        }
        void SetMenuInput(bool enabled)
        {
            SetMenuRootInput(page,enabled);SetMenuRootInput(modal,enabled);SetMenuRootInput(menuNavigation,enabled);
        }
        public void NavigateMenu(int index)
        {
            if(Match.Phase!=MatchPhase.Menu||MapTransitionActive||index<0||index>4||(index==3&&!PlazaTabAvailable))return;
            StopMenuSlide();
            int previous=menuTab;
            if(previous==3)
            {
                if(index==3 || PlazaModalOpen || plazaMutation!=null)return;
                LeavePlazaView(true);
            }
            if(previous!=index)
            {
                outgoingMenu=Panel(CanvasRoot,"Outgoing menu",new Rect(0,0,540,960),Color.clear,false);
                while(page.childCount>0)page.GetChild(0).SetParent(outgoingMenu,false);
                if(modal!=null){modal.SetParent(outgoingMenu,false);modal=null;}
                SetMenuRootInput(outgoingMenu,false);
            }
            menuTab=index;menuPage=MenuPageForTab(index);
            navigatingMenu=true;CloseModal();RenderPage();
            navigatingMenu=false;
            RaiseMenuNavigation();
            if(previous!=index){PrepareMenuTransition();menuSlide=StartCoroutine(SlideMenu(index>previous?1:-1));}
        }
        IEnumerator SlideMenu(int direction)
        {
            var incomingModal=modal;
            float width=MenuSlideWidth;
            var pageGroup=page.GetComponent<CanvasGroup>();if(pageGroup==null)pageGroup=page.gameObject.AddComponent<CanvasGroup>();
            pageGroup.alpha=1;pageGroup.blocksRaycasts=false;
            CanvasGroup modalGroup=null;
            if(incomingModal!=null){modalGroup=incomingModal.GetComponent<CanvasGroup>();if(modalGroup==null)modalGroup=incomingModal.gameObject.AddComponent<CanvasGroup>();modalGroup.blocksRaycasts=false;}
            float age=0;
            while(age<.24f&&Match.Phase==MatchPhase.Menu)
            {
                float t=Mathf.Clamp01(age/.24f),ease=1-Mathf.Pow(1-t,3);
                page.anchoredPosition=new Vector2(direction*width*(1-ease),0);
                if(incomingModal!=null)incomingModal.anchoredPosition=page.anchoredPosition;
                if(outgoingMenu!=null)outgoingMenu.anchoredPosition=new Vector2(-direction*width*ease,0);
                age+=Time.unscaledDeltaTime;yield return null;
            }
            page.anchoredPosition=Vector2.zero;pageGroup.blocksRaycasts=true;
            if(incomingModal!=null)incomingModal.anchoredPosition=Vector2.zero;
            if(modalGroup!=null)modalGroup.blocksRaycasts=true;
            if(outgoingMenu!=null){outgoingMenu.gameObject.SetActive(false);Destroy(outgoingMenu.gameObject);}outgoingMenu=null;
            FinishMenuTransition();menuSlide=null;
        }
        void StopMenuSlide()
        {
            menuSwipeHeld=false;
            if(menuSlide!=null)StopCoroutine(menuSlide);menuSlide=null;
            if(menuDragging||menuSwipeSettling)FinishMenuSwipe();
            if(page!=null){page.anchoredPosition=Vector2.zero;var group=page.GetComponent<CanvasGroup>();if(group!=null){group.alpha=1;group.blocksRaycasts=true;}}
            if(modal!=null){modal.anchoredPosition=Vector2.zero;var group=modal.GetComponent<CanvasGroup>();if(group!=null)group.blocksRaycasts=true;}
            if(outgoingMenu!=null){outgoingMenu.gameObject.SetActive(false);Destroy(outgoingMenu.gameObject);}outgoingMenu=null;
            FinishMenuTransition();
        }
        void ClearMenuNavigation()
        {
            if(!navigatingMenu)StopMenuSlide();
            if(menuNavigation!=null){menuNavigation.gameObject.SetActive(false);Destroy(menuNavigation.gameObject);}menuNavigation=null;
        }
        void RaiseMenuNavigation()
        {
            if(menuNavigation!=null&&CanSwipeMenu)menuNavigation.SetAsLastSibling();
        }
    }

    // An Android touch can vanish without EndDrag (for example on a device
    // reset). The pager must never retain its raycast lock after that contact.
    // Check only the owning finger after the UI module has processed releases.
    struct MenuTouchLifetime
    {
        UnityEngine.InputSystem.Touchscreen screen;
        int id;
        public void Capture(PointerEventData data)
        {
            var pointer=data as UnityEngine.InputSystem.UI.ExtendedPointerEventData;
            id=pointer?.touchId??0;
            screen=id!=0?pointer.device as UnityEngine.InputSystem.Touchscreen:null;
        }
        public bool Lost
        {
            get
            {
                if(screen==null)return false;
                if(!screen.added||!screen.enabled)return true;
                var touches=screen.touches;
                for(int i=0;i<touches.Count;i++)
                    if(touches[i].touchId.ReadValue()==id&&touches[i].press.isPressed)return false;
                return true;
            }
        }
    }

    // Buttons inherit this drag handler. Unity cancels their click when a swipe starts.
    public sealed class MenuSwipeGesture:MonoBehaviour,IBeginDragHandler,IDragHandler,IEndDragHandler
    {
        LocalGameUI ui;bool dragging,accepted;int pointerId;
        MenuTouchLifetime contact;
        public void Configure(LocalGameUI owner){ui=owner;}
        void LateUpdate(){if(dragging&&contact.Lost)Cancel();}
        // Direction is measured in screen coordinates, so the decision is the
        // same at every canvas scale. A diagonal tie belongs to vertical scroll.
        public static bool IsHorizontalDrag(Vector2 delta)=>Mathf.Abs(delta.x)>Mathf.Abs(delta.y);
        public static bool WasCancelled(PointerEventData data)
        {
            // InputSystemUIInputModule also emits EndDrag for a cancelled touch.
            // Treat Android/system cancellation as rollback, never as release.
            var pointer=data as UnityEngine.InputSystem.UI.ExtendedPointerEventData;
            if(pointer==null||pointer.touchId==0||!(pointer.device is UnityEngine.InputSystem.Touchscreen screen))return false;
            foreach(var touch in screen.touches)
                if(touch.touchId.ReadValue()==pointer.touchId)
                    return touch.phase.ReadValue()==UnityEngine.InputSystem.TouchPhase.Canceled;
            return false;
        }
        public void OnBeginDrag(PointerEventData data)
        {
            if(dragging||data.button!=PointerEventData.InputButton.Left)return;
            dragging=true;pointerId=data.pointerId;contact.Capture(data);data.eligibleForClick=false;
            accepted=ui!=null&&ui.BeginMenuSwipe(data.position-data.pressPosition);
        }
        public void OnDrag(PointerEventData data)
        {
            if(!dragging||data.pointerId!=pointerId)return;
            data.eligibleForClick=false;
            if(!accepted)return;
            if(ui==null||!ui.CanSwipeMenu){Cancel();return;}
            ui.UpdateMenuSwipe(data.position-data.pressPosition);
        }
        public void OnEndDrag(PointerEventData data)
        {
            if(!dragging||data.pointerId!=pointerId)return;
            dragging=false;data.eligibleForClick=false;
            bool finish=accepted;accepted=false;
            if(!finish||ui==null)return;
            if(ui.CanSwipeMenu&&!WasCancelled(data))ui.EndMenuSwipe(data.position-data.pressPosition);else ui.CancelMenuSwipe();
        }
        void Cancel(){bool cancel=accepted;dragging=accepted=false;if(cancel&&ui!=null)ui.CancelMenuSwipe();}
        void OnDisable(){Cancel();}
        void OnApplicationFocus(bool focused){if(!focused)Cancel();}
        void OnApplicationPause(bool paused){if(paused)Cancel();}
    }

    // Shared by every lobby list, including shop and challenge rewards. Keep the
    // ScrollRect as the native drag target for cards/buttons; only horizontal
    // gestures go to the pager. Lock both the axis and pointer until release.
    public sealed class MenuCollectionScroll:ScrollRect
    {
        public LocalGameUI Owner;
        bool dragging,swipingHorizontally;int pointerId;
        PointerEventData dragData;
        MenuTouchLifetime contact;
        protected override void LateUpdate()
        {
            if(dragging&&contact.Lost)CancelDrag();
            base.LateUpdate();
        }
        float lastStepOffset,nextStepTime;
        public override void OnInitializePotentialDrag(PointerEventData data)
        {
            if(!dragging||data.pointerId==pointerId)base.OnInitializePotentialDrag(data);
        }
        public override void OnBeginDrag(PointerEventData data)
        {
            if(dragging||data.button!=PointerEventData.InputButton.Left)return;
            dragging=true;pointerId=data.pointerId;contact.Capture(data);dragData=data;data.eligibleForClick=false;
            swipingHorizontally=Owner!=null&&Owner.BeginMenuSwipe(data.position-data.pressPosition);
            if(swipingHorizontally)StopMovement();
            else {base.OnBeginDrag(data);lastStepOffset=content!=null?content.anchoredPosition.y:0;nextStepTime=0;}
        }
        public override void OnDrag(PointerEventData data)
        {
            if(!dragging||data.pointerId!=pointerId)return;
            data.eligibleForClick=false;
            if(swipingHorizontally)
            {
                if(Owner==null||!Owner.CanSwipeMenu){CancelDrag();return;}
                Owner.UpdateMenuSwipe(data.position-data.pressPosition);
            }
            else
            {
                base.OnDrag(data);
                if(Owner==null||content==null)return;
                float offset=content.anchoredPosition.y;
                if(Mathf.Abs(offset-lastStepOffset)<100f||Time.unscaledTime<nextStepTime)return;
                lastStepOffset=offset;nextStepTime=Time.unscaledTime+.12f;
                Owner.PlayListStep();
            }
        }
        public override void OnEndDrag(PointerEventData data)
        {
            if(!dragging||data.pointerId!=pointerId)return;
            bool finishSwipe=swipingHorizontally;
            dragging=swipingHorizontally=false;dragData=null;data.eligibleForClick=false;
            if(!finishSwipe){base.OnEndDrag(data);return;}
            if(Owner==null)return;
            if(Owner.CanSwipeMenu&&!MenuSwipeGesture.WasCancelled(data))Owner.EndMenuSwipe(data.position-data.pressPosition);else Owner.CancelMenuSwipe();
        }
        void CancelDrag()
        {
            bool cancelSwipe=swipingHorizontally;
            var data=dragData;dragging=swipingHorizontally=false;dragData=null;
            if(data!=null){data.eligibleForClick=false;base.OnEndDrag(data);}
            StopMovement();
            if(cancelSwipe&&Owner!=null)Owner.CancelMenuSwipe();
        }
        protected override void OnDisable(){CancelDrag();base.OnDisable();}
        void OnApplicationFocus(bool focused){if(!focused)CancelDrag();}
        void OnApplicationPause(bool paused){if(paused)CancelDrag();}
    }
}
