using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MonsterPouch.Local.Boards
{
    public sealed partial class ProgressionRoadScreen : MonoBehaviour
    {
        static readonly Color Ink=new Color32(21,29,38,255),Paper=new Color32(255,241,212,255),Gold=new Color32(255,211,105,255);
        ProgressionRoadState state;
        Action<string> claim;
        Action boards,cases,tutorialReturn;
        public Action<string> PlayUiSound { private get; set; }
        RectTransform layout,content,receipt;
        readonly Dictionary<string,RectTransform> rewardIcons=new Dictionary<string,RectTransform>();
        ScrollRect scroll;
        Font font,heading;
        GameObject ownedEvents;
        Rect lastSafe;
        Vector2Int lastSize;
        readonly Dictionary<long,float> stepCenters=new Dictionary<long,float>();
        readonly Dictionary<long,float> factionCenters=new Dictionary<long,float>();
        readonly List<Button> claimButtons=new List<Button>();
        readonly List<(RectTransform Layer,float Top,float Travel,float Span)> terrains=new List<(RectTransform,float,float,float)>();
        static readonly Color Stone=new Color32(174,202,232,255),ClaimedInk=new Color32(97,103,112,255);
        Material royalStone;
        bool submitting,claimPending;
        public void SetClaimPending(bool pending)
        {
            claimPending=pending;RefreshClaimButtons();
        }
        void RefreshClaimButtons()
        {
            foreach(var button in claimButtons)if(button!=null)button.interactable=!submitting&&!claimPending;
        }
        // A ledger refresh can rebuild the road while a case is still opening.
        // Keep its presentation above the layout, scoped to this screen.
        internal RectTransform BeginReceipt(string id,out Vector2 origin)
        {
            CloseRewardInfo();
            if(receipt!=null){receipt.gameObject.SetActive(false);Destroy(receipt.gameObject);}
            var safe=(RectTransform)scroll.transform.parent;
            receipt=Empty(transform,"Road reward receipt",new Rect(Vector2.zero,safe.rect.size));
            PositionReceipt(safe);
            origin=receipt.rect.center;
            if(rewardIcons.TryGetValue(id,out var icon))
            {
                var local=(Vector2)receipt.InverseTransformPoint(icon.TransformPoint(icon.rect.center));
                if(local.y< -94 && local.y>50-safe.rect.height)origin=local;
            }
            return receipt;
        }
        void PositionReceipt(RectTransform safe)
        {
            if(receipt==null)return;
            var size=receipt.rect.size;
            float scale=Mathf.Min(safe.rect.width/size.x,safe.rect.height/size.y);
            receipt.anchoredPosition=safe.anchoredPosition+Vector2.Scale(safe.rect.size-size*scale,new Vector2(.5f,-.5f));
            receipt.localScale=Vector3.one*scale;
            receipt.SetAsLastSibling();
        }
        void PositionTerrain()
        {
            // Follow ScrollRect's final position, including its inertial step. Spread
            // the available parallax over the whole chapter so it never snaps ahead.
            float y=content.anchoredPosition.y;
            foreach(var terrain in terrains)
            {
                float progress=Mathf.Clamp01((y-terrain.Top)/terrain.Span);
                terrain.Layer.anchoredPosition=new Vector2(0,-progress*terrain.Travel);
            }
        }
        public ScrollRect RoadScroll=>scroll;
        public ProgressionRoadState State=>state;

        public static ProgressionRoadScreen Open(ProgressionRoadState snapshot,Action<string> onClaim,Action onBoards,Action onCases=null,Action onTutorialReturn=null,
            Func<System.Threading.CancellationToken,System.Threading.Tasks.Task<GlobalStandings>> rankings=null)
        {
            var go=new GameObject("Progression road",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            var canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=32020;canvas.pixelPerfect=true;
            go.GetComponent<CanvasScaler>().uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;
            var screen=go.AddComponent<ProgressionRoadScreen>();screen.claim=onClaim;screen.boards=onBoards;screen.cases=onCases;screen.tutorialReturn=onTutorialReturn;screen.readStandings=rankings;
            screen.font=Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold");screen.heading=Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular");
            if(EventSystem.current==null)screen.ownedEvents=new GameObject("Road.EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            try{screen.Present(snapshot,true);}catch{screen.Close();throw;}return screen;
        }
        public void Present(ProgressionRoadState snapshot,bool focus=false)
        {
            if(snapshot==null||snapshot.Trophies<0||snapshot.Worlds.Length!=6||snapshot.Rewards.Length!=snapshot.Worlds.Length*6||
                snapshot.Worlds.Select(w=>w.BoardId).Distinct().Count()!=snapshot.Worlds.Length||
                snapshot.Rewards.Select(r=>r.Id).Distinct().Count()!=snapshot.Rewards.Length||
                snapshot.Rewards.Any(r=>string.IsNullOrEmpty(r.Id)||!Enum.IsDefined(typeof(RoadRewardStatus),r.Status)))
                throw new ArgumentException("The road needs the store's six chapters with six rewards each.",nameof(snapshot));
            for(int i=0;i<snapshot.Worlds.Length;i++)if(snapshot.Worlds[i].StartsAt!=i*300)throw new ArgumentException("Invalid world thresholds.");
            for(int i=0;i<snapshot.Rewards.Length;i++)if(snapshot.Rewards[i].Trophies!=(i+1)*50)throw new ArgumentException("Invalid milestone thresholds.");
            state=snapshot;submitting=false;claimPending=false;Build(focus);
        }
        void LeaveRoad(){var resume=tutorialReturn;tutorialReturn=null;Close();resume?.Invoke();}
        public void Close(){gameObject.SetActive(false);Destroy(gameObject);}
        void OnDestroy(){CancelStandings();if(ownedEvents!=null)Destroy(ownedEvents);if(royalStone!=null)Destroy(royalStone);claim=null;boards=null;cases=null;}
        void Update()
        {
            if(Keyboard.current!=null&&Keyboard.current.escapeKey.wasPressedThisFrame){PlayUiSound?.Invoke(rewardInfo!=null?"UI_panel_cerrar":"UI_volver");if(rewardInfo!=null)CloseRewardInfo();else LeaveRoad();return;}
            PollSummit();
            if(state!=null&&(lastSize.x!=Screen.width||lastSize.y!=Screen.height||lastSafe!=Screen.safeArea))Build(false);
        }
        void Build(bool focus)
        {
            float previous=scroll!=null?scroll.content.anchoredPosition.y:0;
            CloseRewardInfo();
            if(layout!=null)
            {
                foreach(var button in layout.GetComponentsInChildren<Button>(true)){button.interactable=false;button.onClick.RemoveAllListeners();}
                layout.gameObject.SetActive(false);Destroy(layout.gameObject);
            }
            terrains.Clear();claimButtons.Clear();stepCenters.Clear();factionCenters.Clear();rewardIcons.Clear();
            lastSize=new Vector2Int(Screen.width,Screen.height);lastSafe=Screen.safeArea;
            var size=new Vector2(Screen.width,Screen.height);
            float scale=BoardProgressionScreen.CalculateCanvasScale(lastSafe,size);
            GetComponent<CanvasScaler>().scaleFactor=scale;GetComponent<Canvas>().scaleFactor=scale;
            var pixels=BoardProgressionScreen.CalculatePortraitRect(lastSafe,size);
            float width=pixels.width/scale,height=pixels.height/scale;
            layout=Box(transform,"Road backdrop",new Rect(0,0,size.x/scale,size.y/scale),Ink,true);
            var safe=Box(layout,"Road safe area",new Rect(pixels.x/scale,(size.y-pixels.yMax)/scale,width,height),Ink,true);
            PositionReceipt(safe);
            const float headerHeight=94,footerHeight=50;
            var header=Box(safe,"Road header",new Rect(0,0,width,headerHeight),Ink,true);
            Label(header,"Title",T("CAMINO DE ERONYA","ERONYA ROAD"),new Rect(12,3,width-120,23),19,true);
            Label(header,"Trophies",state.Trophies.ToString("N0")+T(" COPAS"," TROPHIES"),new Rect(width-152,4,107,22),15,true,Gold,true);
            Button(header,"Close road",new Rect(width-36,3,32,32),"×",LeaveRoad,"UI_volver");
            BuildFactionProgress(header,width);
            SummitShortcut(header,width);
            var sr=Box(safe,"Road scroll",new Rect(0,headerHeight,width,Mathf.Max(1,height-headerHeight-footerHeight)),Color.clear,true);
            scroll=sr.gameObject.AddComponent<ScrollRect>();scroll.horizontal=false;scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped;scroll.inertia=true;scroll.scrollSensitivity=38;
            var viewport=Box(sr,"Road viewport",new Rect(0,0,width,sr.rect.height),Color.clear,true);
            viewport.gameObject.AddComponent<RectMask2D>();scroll.viewport=viewport;
            content=Box(viewport,"Road content",new Rect(0,0,width,1),Color.clear,false);scroll.content=content;
            // Scenery and clouds are behind every title, card and reward. Neither
            // layer contributes any height or introduces its own scroll surface.
            var scenery=Empty(content,"Road scenery",new Rect(0,0,width,1));
            var clouds=Empty(content,"Road clouds",new Rect(0,0,width,1));
            float y=BuildSummit(width);
            for(int world=state.Worlds.Length-1;world>=0;world--)
            {
                if(world<state.Worlds.Length-1)
                {
                    var band=Empty(clouds,"Faction clouds "+state.Worlds[world].BoardId,new Rect(0,y-32,width,64));
                    var bank=band.gameObject.AddComponent<RoadCloudBank>();
                    bank.raycastTarget=false;bank.Variant=world;
                }
                y=BuildWorld(scenery,state.Worlds[world],width,y,world);
            }
            content.sizeDelta=scenery.sizeDelta=clouds.sizeDelta=new Vector2(width,y);
            var footer=Box(safe,"Road footer",new Rect(0,height-footerHeight,width,footerHeight),Ink,true);
            if(tutorialReturn!=null)
                Button(footer,"Resume tutorial",new Rect(12,6,width-24,38),T("VOLVER AL TUTORIAL","BACK TO TUTORIAL"),LeaveRoad,"UI_volver");
            else
            {
                float buttonWidth=cases==null?(width-32)/2:(width-40)/3;
                Button(footer,"Focus current step",new Rect(12,6,buttonWidth,38),T("MI PASO","MY STEP"),FocusCurrent,"UI_seleccionar");
                if(cases!=null)Button(footer,"Open cases",new Rect(20+buttonWidth,6,buttonWidth,38),"CASES",()=>{var action=cases;Close();action?.Invoke();},"UI_panel_abrir");
                Button(footer,"Choose board",new Rect(width-12-buttonWidth,6,buttonWidth,38),T("TABLEROS","BOARDS"),()=>{var action=boards;Close();action?.Invoke();},"UI_panel_abrir");
            }
            if(!string.IsNullOrEmpty(state.Error))Label(safe,"Claim error",state.Error,new Rect(12,150,width-24,56),15,false,Paper,true);
            RefreshClaimButtons();
            Canvas.ForceUpdateCanvases();
            scroll.onValueChanged.AddListener(_=>PositionTerrain());
            if(focus)FocusCurrent();
            else
            {
                content.anchoredPosition=new Vector2(0,Mathf.Clamp(previous,0,Mathf.Max(0,content.rect.height-scroll.viewport.rect.height)));
                PositionTerrain();
            }
        }
        float BuildWorld(Transform scenery,RoadWorld world,float width,float y,int index)
        {
            float stepHeight=ProgressionRoadLayout.StepHeight(width);
            const float headingHeight=74;
            float rosterTop=headingHeight+6*stepHeight;
            float rosterHeight=ProgressionRoadLayout.WorldHeight(width,world.Characters.Length);
            float total=rosterTop+rosterHeight;
            var bounds=new Rect(0,y,width,total);
            var backdrop=Box(scenery,"Terrain "+world.BoardId,bounds,WorldColor(world.BoardId),false);
            var section=Empty(content,"Biome "+world.BoardId,bounds);
            section.gameObject.AddComponent<RectMask2D>();
            var ground=Resources.Load<Sprite>("MonsterPouch/UI/TrophyPlatforms/"+world.BoardId+"-terrain");
            if(ground!=null)
            {
                float h=Mathf.Min(total,Mathf.Max(scroll.viewport.rect.height,width*ground.rect.height/ground.rect.width));
                var layer=Art(backdrop,ground,new Rect(0,0,width,h),"Faction terrain");
                layer.preserveAspect=false;
                terrains.Add((layer.rectTransform,-backdrop.anchoredPosition.y,total-h,Mathf.Max(1,total-scroll.viewport.rect.height)));
            }
            Outline(Label(section,"Faction title",world.Name.ToUpperInvariant(),new Rect(8,5,width-16,39),34,true,Paper,true));
            Outline(Label(section,"Faction range",world.BoardId=="royal"?world.StartsAt+" – "+T("MÁXIMO","MAXIMUM"):world.StartsAt+" – "+(world.StartsAt+300),new Rect(12,42,width-24,25),20,true,Gold,true));
            float shrineWidth=width*.39f;
            Art(section,CardTableTheme.MiniWorld(CardTableTheme.FromMapId(world.BoardId)),new Rect(width*.045f,headingHeight+8,shrineWidth,stepHeight-10),"Faction landmark");
            for(int step=6;step>=1;step--)
            {
                var reward=state.Rewards[index*6+step-1];float top=headingHeight+(6-step)*stepHeight;
                BuildStep(section,reward,width,top,step,world.BoardId);
                stepCenters[reward.Trophies]=y+top+stepHeight*.54f;
            }
            BuildArena(section,world,new Rect(0,rosterTop,width,rosterHeight));
            factionCenters[world.StartsAt]=y+rosterTop+ProgressionRoadLayout.ArenaHeaderHeight(width)*.5f;
            if(index==0)stepCenters[0]=factionCenters[0];
            return y+total;
        }
        void BuildArena(Transform parent,RoadWorld world,Rect bounds)
        {
            var root=Empty(parent,"Arena "+world.BoardId,bounds);
            float width=bounds.width;
            float miniature=ProgressionRoadLayout.ArenaMiniatureSize(width),headingHeight=ProgressionRoadLayout.ArenaHeaderHeight(width);
            Art(root,MapMiniatureArtwork.Get(world.BoardId),new Rect(12,8,miniature,miniature),"Arena map miniature");
            float right=miniature+26,rightWidth=width-right-12;
            float gateWidth=Mathf.Min(94,rightWidth),gateHeight=gateWidth*261/415,gateLeft=right+(rightWidth-gateWidth)*.5f;
            var gate=DrawPlatform(root,world.BoardId,state.Trophies>=world.StartsAt,new Rect(gateLeft,90,gateWidth,gateHeight));
            gate.name="Faction entrance platform";
            Label(root,"Entrance trophies",world.StartsAt.ToString(),new Rect(gateLeft+gateWidth*.347f,90+gateHeight*.656f,gateWidth*.41f,gateHeight*.225f),12,true,Paper,true);
            var title=Label(root,"Arena title",world.Name.ToUpperInvariant(),new Rect(right,8,rightWidth,52),23,true,Paper,true);
            Outline(title);
            Outline(Label(root,"Arena threshold",world.StartsAt+T(" COPAS"," TROPHIES"),new Rect(right,64,rightWidth,20),15,true,Gold,true));
            if(ProgressionRoadLayout.CurrentStep(state.Trophies)==world.StartsAt)
                Marker(root,new Rect(gateLeft+gateWidth*.36f,88,25,20));
            const int columns=ProgressionRoadLayout.CardColumns;
            const float gap=ProgressionRoadLayout.CardGap;
            float cardWidth=ProgressionRoadLayout.CardWidth(width),cardHeight=ProgressionRoadLayout.CardHeight(width);
            for(int i=0;i<world.Characters.Length;i++)
            {
                int row=i/columns,col=i%columns;
                int count=Math.Min(columns,world.Characters.Length-row*columns);
                float left=(width-count*cardWidth-(count-1)*gap)*.5f;
                RoadRosterCard.Draw(root,world.Characters[i],new Rect(left+col*(cardWidth+gap),headingHeight+12+row*(cardHeight+gap),cardWidth,cardHeight));
            }
        }
        void BuildStep(Transform parent,RoadReward reward,float width,float top,int step,string boardId)
        {
            float w=ProgressionRoadLayout.PlatformWidth(width),h=w*261/415,plateTop=52;
            float center=ProgressionRoadLayout.StepCenter(width,step);
            bool current=(reward.Trophies%300!=0 || reward.Trophies==MonsterPouch.Gameplay.Profiles.GuestProgressionCatalogue.FinalTrophies) && ProgressionRoadLayout.CurrentStep(state.Trophies)==reward.Trophies;
            bool available=claim!=null&&reward.Status==RoadRewardStatus.Claimable&&reward.Trophies<=state.Trophies;
            var root=Empty(parent,"Milestone "+reward.Trophies,new Rect(center-w*.5f,top,w,plateTop+h));
            var plate=DrawPlatform(root,boardId,reward.Trophies<=state.Trophies,new Rect(0,plateTop,w,h));
            plate.name="Step platform";
            var sprite=Resources.Load<Sprite>(reward.IconResource??"");
            if(sprite==null && reward.IconResource!=null && reward.IconResource.StartsWith("MonsterPouch/Cases/Artwork/",StringComparison.Ordinal))
                sprite=Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/blue");
            float iconSize=w*.59f;
            var iconRect=new Rect((w-iconSize)*.5f,plateTop+h*.31f-iconSize*.82f,iconSize,iconSize);
            bool claimed=reward.Status==RoadRewardStatus.Claimed;
            if(sprite!=null)
            {
                var art=Art(root,sprite,iconRect,"Centered reward");
                rewardIcons.Add(reward.Id,art.rectTransform);
                art.color=claimed?ClaimedInk:reward.Royal?new Color32(192,130,238,255):Color.white;
            }
            if(reward.Royal)Outline(Label(root,"Royal reward label",T("REAL","ROYAL"),new Rect(0,0,w,24),15,true,Gold,true));
            else if(sprite==null)Outline(Label(root,"Reward fallback","◆",iconRect,22,true,claimed?ClaimedInk:Gold,true));
            // The inscription belongs inside the plaque painted on the vertical front face.
            Label(root,"Step trophies",reward.Trophies.ToString(),new Rect(w*.347f,plateTop+h*.656f,w*.41f,h*.225f),Mathf.RoundToInt(w*.124f),true,Paper,true);
            if(tutorialReturn==null&&available)
            {
                var button=RewardButton(root,"Claim "+reward.Id,new Rect(0,0,w,plateTop+h),()=>Submit(reward.Id));
                button.targetGraphic.color=Color.clear;claimButtons.Add(button);
            }
            else if(tutorialReturn==null)
            {
                var info=RewardButton(root,"Inspect "+reward.Id,new Rect(0,0,w,plateTop+h),()=>ShowRewardInfo(reward),"UI_seleccionar");
                info.targetGraphic.color=Color.clear;
            }
            if(claimed)
            {
                // On the rightmost lane a narrow phone can have less than 46 units
                // left. Fit the check into the remaining space without shifting the prize.
                float left=Mathf.Ceil(Mathf.Round(iconRect.x)+iconSize);
                float room=width-root.anchoredPosition.x-left;
                float size=Mathf.Min(Mathf.Clamp(width*.135f,46,50),room);
                left+=Mathf.Min(3,Mathf.Floor(room-size));
                Art(root,Resources.Load<Sprite>("MonsterPouch/UI/Lobby/road-claimed"),new Rect(left,iconRect.center.y-size*.5f,size,size),"Claimed");
            }
            if(current)Marker(root,new Rect(w*.13f,plateTop+3,24,21));
        }
        Image DrawPlatform(Transform parent,string boardId,bool reached,Rect bounds)
        {
            var platform=TrophyPlatformArtwork.Draw(parent,boardId,reached,bounds);
            if(reached)return platform;
            // Keep each faction's authored stone, seams and relief. Future royal artwork
            // has a gold crown of its own, so remove that metallic colour as well.
            platform.color=Stone;
            if(boardId=="royal")
            {
                if(royalStone==null)
                {
                    var shader=Resources.Load<Shader>("MonsterPouch/UI/AbilityGrayscale");
                    if(shader==null)throw new InvalidOperationException("The existing UI grayscale shader is missing.");
                    royalStone=new Material(shader){name="Road unreached royal stone",hideFlags=HideFlags.HideAndDontSave};
                }
                platform.material=royalStone;
            }
            return platform;
        }
        Button RewardButton(Transform parent,string name,Rect bounds,Action action,string soundId=null)
        {
            var hit=Box(parent,name,bounds,Color.clear,true);var button=hit.gameObject.AddComponent<RoadRewardButton>();
            button.RoadScroll=scroll;button.targetGraphic=hit.GetComponent<Image>();button.transition=Selectable.Transition.None;
            button.onClick.AddListener(()=>{PlayUiSound?.Invoke(soundId);action?.Invoke();});return button;
        }
        RectTransform rewardInfo;
        void CloseRewardInfo()
        {
            if(rewardInfo==null)return;
            rewardInfo.gameObject.SetActive(false);Destroy(rewardInfo.gameObject);rewardInfo=null;
        }
        System.Collections.IEnumerator DismissNotice(RectTransform notice)
        {
            yield return new WaitForSecondsRealtime(2.2f);
            if(notice!=null && notice==rewardInfo)CloseRewardInfo();
        }
        void ShowRewardInfo(RoadReward reward)
        {
            CloseRewardInfo();
            // The guest catalogue can supply a full odds table. A status or a
            // repeated case title only needs a short notice over the road.
            bool paid=reward.Status==RoadRewardStatus.Claimed;
            if(paid || string.IsNullOrEmpty(reward.Details) || !reward.Details.Contains("\n"))
            {
                var safe=(RectTransform)scroll.transform.parent;
                float width=Mathf.Min(300,safe.rect.width-20);
                rewardInfo=Box(safe,"Road status notice",new Rect((safe.rect.width-width)*.5f,98,width,60),Ink,false);
                var icon=Resources.Load<Sprite>(paid?"MonsterPouch/UI/Lobby/road-claimed":reward.IconResource??"");
                Art(rewardInfo,icon,new Rect(8,7,46,46),"Selected reward icon");
                long remaining=Math.Max(0,reward.Trophies-state.Trophies);
                string status=paid?T("RECLAMADO","CLAIMED"):remaining>0?T("BLOQUEADO","LOCKED"):T("ALCANZADO","REACHED");
                string details=remaining>0&&!paid?T("Faltan ","Need ")+remaining+T(" copas"," trophies"):
                    reward.Trophies+T(" COPAS"," TROPHIES");
                Label(rewardInfo,"Selected reward status",status,new Rect(60,4,width-68,26),18,true,Gold,true);
                Label(rewardInfo,"Selected reward threshold",details,new Rect(60,29,width-68,24),15,false,Paper,true);
                StartCoroutine(DismissNotice(rewardInfo));
                return;
            }
            var bounds=layout.rect;
            rewardInfo=Box(layout,"Reward information",new Rect(0,0,bounds.width,bounds.height),new Color(0,0,0,.45f),true);
            var backdrop=rewardInfo.gameObject.AddComponent<Button>();backdrop.onClick.AddListener(()=>{PlayUiSound?.Invoke("UI_panel_cerrar");CloseRewardInfo();});
            float w=Mathf.Min(bounds.width-32,360),h=480;
            var box=Box(rewardInfo,"Reward detail",new Rect((bounds.width-w)/2,(bounds.height-h)/2,w,h),Ink,true);
            box.gameObject.AddComponent<Button>().transition=Selectable.Transition.None;
            Label(box,"Selected reward name",reward.Title,new Rect(12,7,w-24,46),25,true,Paper,true);
            Label(box,"Selected reward threshold",reward.Trophies+T(" COPAS"," TROPHIES"),new Rect(12,53,w-24,34),17,true,Gold,true);
            Label(box,"Selected reward status",reward.Status==RoadRewardStatus.Claimed?T("RECLAMADO","CLAIMED"):reward.Status==RoadRewardStatus.Claimable?T("DISPONIBLE","AVAILABLE"):claim==null&&reward.Trophies<=state.Trophies?T("ALCANZADO","REACHED"):T("BLOQUEADO","LOCKED"),new Rect(12,91,w-24,32),18,true,Gold,true);
            Label(box,"Selected reward probabilities",reward.Details??"",new Rect(12,130,w-24,330),16,false,Paper,true);
        }
        void Marker(Transform parent,Rect bounds)
        {
            var marker=Art(parent,Resources.Load<Sprite>("MonsterPouch/UI/TrophyPlatforms/current-marker"),bounds,"Current step marker");
            if(marker!=null)marker.raycastTarget=false;
        }
        static void Outline(Text label)
        {
            var outline=label.gameObject.AddComponent<Outline>();outline.effectColor=new Color32(25,28,39,245);
            outline.effectDistance=new Vector2(1.4f,-1.4f);
        }
        void Submit(string id)
        {
            if(claim==null||submitting||claimPending||state.Rewards.All(r=>r.Id!=id||r.Status!=RoadRewardStatus.Claimable||r.Trophies>state.Trophies))return;
            submitting=true;RefreshClaimButtons();
            try{claim?.Invoke(id);}finally{if(this!=null){submitting=false;RefreshClaimButtons();}}
        }
        public void FocusCurrent()
        {
            if(scroll==null)return;long step=ProgressionRoadLayout.CurrentStep(state.Trophies);
            if(!factionCenters.TryGetValue(step,out var center)&&!stepCenters.TryGetValue(step,out center))return;
            scroll.StopMovement();content.anchoredPosition=new Vector2(0,ProgressionRoadLayout.FocusOffset(center,scroll.viewport.rect.height,content.rect.height));
            PositionTerrain();
        }
        void BuildFactionProgress(Transform parent,float width)
        {
            var progress=FactionTrophyProgress.For(state.Trophies);
            var icon=TrophyPlatformArtwork.Trophy(progress.Current);
            Art(parent,icon,new Rect(13,28,25,25));
            Label(parent,"Current faction",FactionName(progress.Current),new Rect(45,26,width-(HasSummit?152:84),29),19,true,Gold);
            string next=progress.Complete?T("MÁXIMO","MAXIMUM"):
                T("Faltan ","Need ")+progress.Remaining.ToString("N0")+T(" copas para "," trophies for ")+FactionName(progress.Next);
            Label(parent,"Next faction unlock",next,new Rect(13,54,width-(HasSummit?119:26),24),14,false,Paper);
            Box(parent,"Faction progress track",new Rect(13,82,width-26,5),new Color32(52,67,78,255),false);
            Box(parent,"Faction progress fill",new Rect(13,82,(width-26)*progress.Fraction,5),Gold,false);
        }
        string FactionName(string id)=>id=="royal"?T("Campo Real","Royal Court"):state.Worlds.FirstOrDefault(w=>w.BoardId==id)?.Name??id;
        static Color WorldColor(string id)=>id=="volkanar"?new Color32(102,48,45,255):id=="geothar"?new Color32(111,84,54,255):
            id=="aquarion"?new Color32(29,85,115,255):id=="naturalis"?new Color32(48,93,62,255):new Color32(60,87,126,255);
        string T(string es,string en)=>state.Spanish?es:en;
        static RectTransform Box(Transform parent,string name,Rect bounds,Color color,bool raycast)
        {
            var rect=Empty(parent,name,bounds);var image=rect.gameObject.AddComponent<Image>();image.color=color;image.raycastTarget=raycast;return rect;
        }
        static RectTransform Empty(Transform parent,string name,Rect bounds)
        {
            var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);
            var rect=(RectTransform)go.transform;rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
            rect.anchoredPosition=new Vector2(Mathf.Round(bounds.x),-Mathf.Round(bounds.y));rect.sizeDelta=bounds.size;
            return rect;
        }
        static Image Art(Transform parent,Sprite sprite,Rect rect,string name="Authored artwork")
        {
            if(sprite==null)return null;var image=Box(parent,name,rect,Color.white,false).GetComponent<Image>();image.sprite=sprite;image.preserveAspect=true;return image;
        }
        Text Label(Transform parent,string name,string value,Rect bounds,int size,bool title,Color? color=null,bool centered=false)
        {
            var box=Empty(parent,name,bounds);
            var text=box.gameObject.AddComponent<Text>();text.text=value;text.font=title?heading:font;text.fontSize=size;text.color=color??Paper;
            text.alignment=centered?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;text.raycastTarget=false;text.supportRichText=false;
            text.horizontalOverflow=HorizontalWrapMode.Wrap;text.verticalOverflow=VerticalWrapMode.Truncate;
            text.resizeTextForBestFit=true;text.resizeTextMinSize=Math.Max(10,size-3);text.resizeTextMaxSize=size;return text;
        }
        Button Button(Transform parent,string name,Rect bounds,string caption,Action action,string soundId=null)
        {
            var box=Box(parent,name,bounds,new Color32(55,70,82,255),true);var button=box.gameObject.AddComponent<Button>();button.targetGraphic=box.GetComponent<Image>();
            button.onClick.AddListener(()=>{PlayUiSound?.Invoke(soundId);action?.Invoke();});
            if(!string.IsNullOrEmpty(caption))RetroButtonMotion.Attach(box,button,new Color32(55,70,82,255),true);
            if(!string.IsNullOrEmpty(caption))Label(box,name+" label",caption,new Rect(4,4,bounds.width-8,bounds.height-8),17,true,Paper,true);return button;
        }
    }

    // The reward surface owns the gesture and forwards scroll events without turning
    // the release of a drag into either a claim or an inspection.
    sealed class RoadRewardButton : Button,IInitializePotentialDragHandler,IBeginDragHandler,IDragHandler,IEndDragHandler
    {
        public ScrollRect RoadScroll;
        bool dragged;
        public override void OnPointerDown(PointerEventData eventData)
        {
            if(eventData.button==PointerEventData.InputButton.Left)dragged=false;
            base.OnPointerDown(eventData);
        }
        public override void OnPointerClick(PointerEventData eventData)
        {
            if(dragged||eventData.dragging)return;
            base.OnPointerClick(eventData);
        }
        public void OnInitializePotentialDrag(PointerEventData eventData){if(RoadScroll!=null)RoadScroll.OnInitializePotentialDrag(eventData);}
        public void OnBeginDrag(PointerEventData eventData){dragged=true;eventData.eligibleForClick=false;if(RoadScroll!=null)RoadScroll.OnBeginDrag(eventData);}
        public void OnDrag(PointerEventData eventData){if(RoadScroll!=null)RoadScroll.OnDrag(eventData);}
        public void OnEndDrag(PointerEventData eventData){if(RoadScroll!=null)RoadScroll.OnEndDrag(eventData);}
    }

    // One static UI mesh per border. The pearl highlights and cool undersides
    // follow the clouds painted in Aireola's terrain.
    [RequireComponent(typeof(CanvasRenderer))]
    sealed class RoadCloudBank : MaskableGraphic
    {
        public int Variant;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect=rectTransform.rect;
            // A feathered base covers the join even between lobes or when the
            // two biome rectangles round to different physical pixels.
            void Mist(float y,Color32 tint)
            {
                int i=mesh.currentVertCount;
                mesh.AddVert(new Vector2(rect.xMin,rect.center.y+y),tint,Vector2.zero);
                mesh.AddVert(new Vector2(rect.xMax,rect.center.y+y),tint,Vector2.zero);
                if(i==0)return;
                mesh.AddTriangle(i-2,i-1,i);mesh.AddTriangle(i,i-1,i+1);
            }
            Mist(21,new Color32(255,241,230,0));
            Mist(4,new Color32(255,243,235,255));
            Mist(-4,new Color32(217,223,248,255));
            Mist(-18,new Color32(164,189,231,0));

            // Vary the silhouette at each crossing. Deeper banks at the edges
            // keep the valley behind the centred faction heading shallow.
            void Puff(float x,float y,float rx,float ry)
            {
                if((Variant&1)!=0)x=1-x;
                float drift=Mathf.Sin(x*13+Variant*1.7f);
                var center=new Vector2(rect.xMin+rect.width*(x+drift*.013f),rect.center.y+y+drift*2);
                Lobe(mesh,center,new Vector2(rx*rect.width,ry));
            }
            Puff(.01f,4,.14f,25);Puff(.14f,5,.106f,17);Puff(.26f,3,.10f,12);
            Puff(.44f,3,.15f,11);Puff(.62f,5,.10f,13);Puff(.77f,4,.13f,16);
            Puff(.91f,6,.097f,22);Puff(1,3,.092f,16);
            Puff(.04f,-5,.127f,17);Puff(.18f,-2,.093f,10);Puff(.33f,0,.112f,9);
            Puff(.54f,-1,.137f,8);Puff(.72f,-2,.098f,10);Puff(.85f,-3,.082f,14);
            Puff(.98f,-6,.112f,19);
        }
        static void Lobe(VertexHelper mesh,Vector2 center,Vector2 radius)
        {
            const int segments=20;
            int hub=mesh.currentVertCount;
            mesh.AddVert(center,new Color32(251,239,240,248),Vector2.zero);
            for(int s=0;s<segments;s++)
            {
                float angle=s*(2*Mathf.PI/segments);
                var dir=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                var edge=Vector2.Scale(radius,dir);
                float light=Mathf.Clamp01(.58f+.57f*dir.y-.23f*dir.x);
                var tint=Color32.Lerp(new Color32(178,193,233,218),new Color32(255,251,241,249),light);
                mesh.AddVert(center+edge*.73f,tint,Vector2.zero);
                mesh.AddVert(center+edge*.91f,new Color32(tint.r,tint.g,tint.b,153),Vector2.zero);
                mesh.AddVert(center+edge,new Color32(tint.r,tint.g,tint.b,0),Vector2.zero);
            }
            for(int s=0;s<segments;s++)
            {
                int a=hub+1+3*s,b=hub+1+3*((s+1)%segments);
                mesh.AddTriangle(hub,b,a);
                mesh.AddTriangle(a,b,a+1);mesh.AddTriangle(a+1,b,b+1);
                mesh.AddTriangle(a+1,b+1,a+2);mesh.AddTriangle(a+2,b+1,b+2);
            }
        }
    }
}
