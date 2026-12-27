using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MonsterPouch.Local.Boards
{
    /// <summary>Isolated presentation of explicit board data. No storage, grants or match hooks.</summary>
    public sealed class BoardProgressionScreen : MonoBehaviour
    {
        static readonly Color Ink=Hex(0x171e25), Panel=Hex(0x293844), Paper=Hex(0xf5ead0), Muted=Hex(0xcad4d8);
        static readonly Color Gold=Hex(0xc78f30), Shine=Hex(0xffdb6e), Yellow=Hex(0xffc20f), Header=Hex(0x222d37);
        BoardScreenState state;
        Action<string> select;
        Sprite trophy;
        Func<string,Sprite> trophyByBoard;
        readonly Dictionary<Image,string> trophySlots=new Dictionary<Image,string>();
        Font bodyFont, headingFont;
        RectTransform layout;
        ScrollRect scroll;
        GameObject ownedEvents;
        Vector2Int lastScreen;
        Rect lastSafe;
        string view="road", draft;
        float roadFocus;
        public string CurrentView => view;
        public Action RoadNavigation { private get; set; }

        public static BoardProgressionScreen Open(BoardScreenState state, Action<string> onSelect=null, Sprite trophyIcon=null, Func<string,Sprite> trophyByBoard=null)
        {
            var go=new GameObject("BoardProgressionScreen",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            var canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=32010;canvas.pixelPerfect=true;
            var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;scaler.scaleFactor=1;
            var screen=go.AddComponent<BoardProgressionScreen>();screen.select=onSelect;screen.trophy=trophyIcon;screen.trophyByBoard=trophyByBoard;
            screen.bodyFont=Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold");
            screen.headingFont=Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular");
            if(screen.bodyFont==null||screen.headingFont==null)
            { Destroy(go);throw new InvalidOperationException("The existing Lato and Lilita fonts are required."); }
            if(EventSystem.current==null)
                screen.ownedEvents=new GameObject("BoardScreen.EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            try { screen.Present(state); } catch { screen.Close();throw; }
            return screen;
        }

        public void Present(BoardScreenState input)
        {
            if(input==null||input.Trophies<0||input.StageMinimum<0||input.AdjacentStageMinimum<0||input.VictoryGain<0||input.DefeatLoss<0||
                !Known(input.CurrentBoardId)||!Known(input.AdjacentBoardId)||
                (input.NextStageAt.HasValue&&input.NextStageAt.Value<=input.StageMinimum))
                throw new ArgumentException("An explicit, valid board presentation is required.",nameof(input));
            var options=input.Options??Array.Empty<BoardSelectionOption>();
            if(options.Any(o=>o==null||!Known(o.BoardId)||!Enum.IsDefined(typeof(BoardOptionStatus),o.Status))||
                options.Select(o=>o.BoardId).Distinct(StringComparer.Ordinal).Count()!=options.Length)
                throw new ArgumentException("Board options must have unique existing identities and explicit statuses.",nameof(input));
            state=new BoardScreenState { Spanish=input.Spanish,Trophies=input.Trophies,HighestTrophies=input.HighestTrophies,CurrentBoardId=input.CurrentBoardId,
                StageMinimum=input.StageMinimum,NextStageAt=input.NextStageAt,AdjacentBoardId=input.AdjacentBoardId,AdjacentStageMinimum=input.AdjacentStageMinimum,
                AdjacentIsNext=input.AdjacentIsNext,VictoryGain=input.VictoryGain,DefeatLoss=input.DefeatLoss,
                SelectedBoardId=input.SelectedBoardId,SelectionDefined=input.SelectionDefined,
                Options=options.Select(o=>new BoardSelectionOption { BoardId=o.BoardId,CanSelect=o.CanSelect,Status=o.Status,UnlockAt=o.UnlockAt }).ToArray() };
            draft=state.SelectedBoardId;Build(false);
        }
        public void SetTrophyIcon(Sprite icon)
        {
            trophy=icon;
            foreach(var entry in trophySlots)
            {
                if(entry.Key==null)continue;
                var iconForBoard=ResolveTrophy(entry.Value);
                entry.Key.sprite=iconForBoard;entry.Key.color=iconForBoard!=null?Color.white:Color.clear;
            }
        }
        public void ShowRoad() { if(RoadNavigation!=null){var action=RoadNavigation;Close();action();return;}view="road";Build(true); }
        public void ShowBoards() { view="boards";draft=state.SelectedBoardId;Build(true); }
        public void Close() { gameObject.SetActive(false);Destroy(gameObject); }
        void OnDestroy() { if(ownedEvents!=null)Destroy(ownedEvents);select=null;trophyByBoard=null;RoadNavigation=null;trophySlots.Clear(); }
        void Update()
        {
            if(Keyboard.current!=null&&Keyboard.current.escapeKey.wasPressedThisFrame){Close();return;}
            if(state!=null&&(lastScreen.x!=Screen.width||lastScreen.y!=Screen.height||lastSafe!=Screen.safeArea))Build(false);
        }

        void Build(bool resetScroll)
        {
            if(state==null)return;
            bool focusRoad=scroll==null||resetScroll;
            float previous=scroll!=null?scroll.verticalNormalizedPosition:1;
            trophySlots.Clear();
            if(layout!=null){layout.gameObject.SetActive(false);layout.SetParent(null);Destroy(layout.gameObject);}
            lastScreen=new Vector2Int(Screen.width,Screen.height);lastSafe=Screen.safeArea;
            float screenWidth=Mathf.Max(1,Screen.width),screenHeight=Mathf.Max(1,Screen.height);
            float scale=CalculateCanvasScale(lastSafe,new Vector2(screenWidth,screenHeight));
            GetComponent<CanvasScaler>().scaleFactor=scale;
            // Apply before measuring/building: dynamic Text rasterizes at this
            // Canvas resolution, while every layout measurement stays logical.
            GetComponent<Canvas>().scaleFactor=scale;
            Rect portraitBounds=CalculatePortraitRect(lastSafe,new Vector2(screenWidth,screenHeight));
            float width=Mathf.Round(portraitBounds.width/scale),height=Mathf.Round(portraitBounds.height/scale);
            var backdropRect=new Rect(0,0,screenWidth/scale,screenHeight/scale);
            layout=Box(transform,"BoardScreen.Backdrop",backdropRect,Hex(0x151b22));
            Place(layout,backdropRect,false);
            var portraitRect=new Rect(portraitBounds.x/scale,(screenHeight-portraitBounds.yMax)/scale,width,height);
            var portrait=Box(layout,"BoardScreen.SafeArea",portraitRect,Ink);
            Place(portrait,portraitRect,false);
            float headerHeight=HeaderHeight(width);
            const float tabHeight=68,footerHeight=76;
            BuildHeader(portrait,width,headerHeight);
            var tabs=Box(portrait,"BoardScreen.Tabs",new Rect(0,headerHeight,width,tabHeight),Header);
            float tabWidth=Mathf.Floor((width-40)*.5f);
            ActionButton(tabs,"BoardScreen.RoadTab",new Rect(16,10,tabWidth,48),T("RECORRIDO","TROPHY ROAD"),view=="road",true,ShowRoad,17);
            ActionButton(tabs,"BoardScreen.MapTab",new Rect(24+tabWidth,10,tabWidth,48),T("MI TABLERO","MY BOARD"),view=="boards",true,ShowBoards,17);
            var scrollRoot=Box(portrait,"BoardScreen.Scroll",new Rect(0,headerHeight+tabHeight,width,Mathf.Max(1,height-headerHeight-tabHeight-footerHeight)),Color.clear);
            scroll=scrollRoot.gameObject.AddComponent<ScrollRect>();scroll.horizontal=false;scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=28;scroll.inertia=true;
            var viewport=Box(scrollRoot,"BoardScreen.Viewport",new Rect(0,0,width,scrollRoot.rect.height),Color.clear);
            viewport.gameObject.AddComponent<RectMask2D>();scroll.viewport=viewport;
            var content=Box(viewport,"BoardScreen.Content",new Rect(0,0,width,0),Color.clear);scroll.content=content;
            float contentHeight=view=="road"?BuildRoad(content,width,height):BuildBoards(content,width);
            content.sizeDelta=new Vector2(width,contentHeight);
            BuildFooter(portrait,width,height-footerHeight,footerHeight);
            Canvas.ForceUpdateCanvases();
            if(view=="road"&&focusRoad)scroll.content.anchoredPosition=new Vector2(0,ProgressionRoadLayout.FocusOffset(roadFocus,scroll.viewport.rect.height,scroll.content.rect.height));
            else scroll.verticalNormalizedPosition=resetScroll?1:Mathf.Clamp01(previous);
        }

        static Rect SafePixels(Rect safe,Vector2 screen)
        {
            float w=Mathf.Max(1,screen.x),h=Mathf.Max(1,screen.y);
            if(safe.width<=0||safe.height<=0)safe=new Rect(0,0,w,h);
            float left=Mathf.Ceil(Mathf.Clamp(safe.xMin,0,w)),bottom=Mathf.Ceil(Mathf.Clamp(safe.yMin,0,h));
            float right=Mathf.Floor(Mathf.Clamp(safe.xMax,left,w)),top=Mathf.Floor(Mathf.Clamp(safe.yMax,bottom,h));
            return Rect.MinMaxRect(left,bottom,right,top);
        }
        // The 360x640 reference is expressed in logical UI units, never a fixed
        // physical-pixel cap. A small window retains at least the existing size.
        internal static float CalculateCanvasScale(Rect safe,Vector2 screen)
        {
            Rect pixels=SafePixels(safe,screen);
            return Mathf.Max(1,Mathf.Min(pixels.width/360f,pixels.height/640f));
        }
        // Returns physical bounds. Whole logical dimensions prevent child rects
        // from rounding outside the safe area when scale is fractional.
        internal static Rect CalculatePortraitRect(Rect safe,Vector2 screen)
        {
            Rect pixels=SafePixels(safe,screen);
            float scale=CalculateCanvasScale(safe,screen);
            float logicalWidth=Mathf.Floor(Mathf.Min(pixels.width/scale,540,Mathf.Max(320,pixels.height/scale*9f/16f)));
            float logicalHeight=Mathf.Floor(pixels.height/scale);
            float width=logicalWidth*scale,height=logicalHeight*scale;
            return new Rect(pixels.xMin+Mathf.Floor((pixels.width-width)*.5f),pixels.yMax-height,width,height);
        }
        bool StackedScore(float width)
        {
            float scoreWidth=Mathf.Max(82,Measure(Number(state.Trophies),28,false)+24);
            return width-scoreWidth-42<Measure(T("TROFEOS","TROPHIES"),width<350?26:29,true)+2;
        }
        string ScoreLines(float width)
        {
            string value=Number(state.Trophies);
            if(Measure(value,28,false)<=width-56)return value;
            string separator=CultureInfo.GetCultureInfo(state.Spanish?"es-ES":"en-US").NumberFormat.NumberGroupSeparator;
            var groups=value.Split(new[]{separator},StringSplitOptions.None);
            string result="",line="";
            foreach(string group in groups)
            {
                string candidate=line.Length==0?group:line+separator+group;
                if(line.Length>0&&Measure(candidate,28,false)>width-56)
                {result+=line+"\n";line=group;}
                else line=candidate;
            }
            return result+line;
        }
        float HeaderHeight(float width)=>StackedScore(width)?94+36*ScoreLines(width).Split('\n').Length:86;
        void BuildHeader(RectTransform root,float width,float height)
        {
            var header=Box(root,"BoardScreen.Header",new Rect(0,0,width,height),Header);
            bool stacked=StackedScore(width);
            string score=stacked?ScoreLines(width):Number(state.Trophies);
            int lines=score.Split('\n').Length;
            float scoreWidth=stacked?width-32:Mathf.Max(82,Measure(score,28,false)+24);
            var badge=Frame(header,"BoardScreen.Score",new Rect(stacked?16:width-16-scoreWidth,stacked?64:12,scoreWidth,lines*36+20),Hex(0x1a232c),Gold,2);
            Label(badge,"BoardScreen.TrophyValue",score,new Rect(6,2,scoreWidth-12,lines*36),28,false,Paper,TextAnchor.MiddleCenter);
            Label(badge,"BoardScreen.ScoreLabel",T("COPAS","TROPHIES"),new Rect(6,lines*36+2,scoreWidth-12,16),12,false,Shine,TextAnchor.MiddleCenter);
            float titleWidth=stacked?width-36:width-scoreWidth-42;
            Label(header,"BoardScreen.Brand",SuppliedBranding.DisplayName,new Rect(18,12,titleWidth,16),12,false,Shine);
            int titleSize=width<350?26:29;
            Label(header,"BoardScreen.Title",T("TROFEOS","TROPHIES"),new Rect(18,30,titleWidth,34),titleSize,true,Paper);
        }

        float BuildRoad(RectTransform content,float width,float height)
        {
            float y=16,cardWidth=width-32;
            var summary=Frame(content,"BoardScreen.Current",new Rect(16,y,cardWidth,180),BoardColor(state.CurrentBoardId),Gold,2);
            Label(summary,"BoardScreen.CurrentLabel",T("TRAMO ACTUAL","CURRENT STAGE"),new Rect(12,8,cardWidth-24,18),12,false,Shine);
            TrophySlot(summary,"BoardScreen.CurrentFactionIcon",new Rect(12,34,36,36),state.CurrentBoardId);
            Label(summary,"BoardScreen.CurrentName",Name(state.CurrentBoardId),new Rect(58,31,cardWidth-70,32),25,true,Paper);
            string next=state.NextStageAt.HasValue?T("Faltan ","Need ")+Number(Math.Max(0,state.NextStageAt.Value-state.Trophies))+
                T(" copas para "," trophies for ")+Name(state.AdjacentBoardId):T("Todas las facciones alcanzadas","All factions reached");
            Label(summary,"BoardScreen.NextUnlock",next,new Rect(12,73,cardWidth-24,33),15,false,Shine);
            Rules(summary,new Rect(12,112,cardWidth-24,56));y+=196;
            var stages=state.Options.Where(o=>!Cosmetic(o)&&o.UnlockAt.HasValue).OrderByDescending(o=>o.UnlockAt.Value).ToArray();
            foreach(var stage in stages)
            {
                bool reached=Math.Max(state.Trophies,state.HighestTrophies)>=stage.UnlockAt.Value,current=stage.BoardId==state.CurrentBoardId;
                var section=Frame(content,"BoardScreen.Faction."+stage.BoardId,new Rect(16,y,cardWidth,184),BoardColor(stage.BoardId),current?Shine:Hex(0x526573),current?3:1);
                var backdrop=LobbyArtwork.Find(stage.BoardId);
                if(backdrop?.Background!=null)
                {
                    var image=Box(section,"Faction map backdrop",new Rect(3,3,cardWidth-6,178),new Color(1,1,1,.24f),false).GetComponent<Image>();
                    image.sprite=backdrop.ProgressionBackdrop!=null?backdrop.ProgressionBackdrop:backdrop.Background;image.preserveAspect=false;
                }
                Art(section,stage.BoardId,new Rect(8,10,126,100));
                TrophyPlatformArtwork.Draw(section,stage.BoardId,reached,new Rect(7,86,128,48));
                TrophySlot(section,"BoardScreen.FactionTrophy."+stage.BoardId,new Rect(144,12,26,28),stage.BoardId);
                Label(section,"BoardScreen.FactionState."+stage.BoardId,current?T("ESTÁS AQUÍ","YOU ARE HERE"):reached?T("ALCANZADA","REACHED"):T("POR ALCANZAR","AHEAD"),new Rect(178,12,cardWidth-190,28),11,false,current?Shine:Muted);
                Label(section,"BoardScreen.FactionName."+stage.BoardId,Name(stage.BoardId),new Rect(146,48,cardWidth-158,42),22,true,Paper);
                Label(section,"BoardScreen.FactionThreshold."+stage.BoardId,Number(stage.UnlockAt.Value)+T(" COPAS"," TROPHIES"),new Rect(146,93,cardWidth-158,26),15,false,Shine);
                string status=current?T("Tramo actual del recorrido","Current road stage"):reached?T("Ya has pasado por esta facción","You have reached this faction"):
                    T("Faltan ","Need ")+Number(Math.Max(0,stage.UnlockAt.Value-state.Trophies))+T(" copas"," trophies");
                Label(section,"BoardScreen.FactionProgress."+stage.BoardId,status,new Rect(12,143,cardWidth-24,28),14,false,Paper);
                if(current)roadFocus=y+92;
                var button=section.gameObject.AddComponent<Button>();button.targetGraphic=section.GetComponent<Image>();button.transition=Selectable.Transition.None;
                button.onClick.AddListener(()=>{draft=stage.BoardId;view="boards";Build(true);});
                y+=200;
            }
            return y+16;
        }

        void Rules(RectTransform parent,Rect rect)
        {
            Box(parent,"Rule divider",new Rect(rect.x,rect.y,rect.width,1),Hex(0x53616b),false);
            float half=Mathf.Floor(rect.width*.5f);
            Label(parent,"BoardScreen.WinValue","+"+Number(state.VictoryGain),new Rect(rect.x,rect.y+5,half,29),23,false,Hex(0xbfe9c0));
            Label(parent,"BoardScreen.LossValue","−"+Number(state.DefeatLoss),new Rect(rect.x+half,rect.y+5,rect.width-half,29),23,false,Hex(0xffc7bc));
            Label(parent,"BoardScreen.WinLabel",T("VICTORIA","VICTORY"),new Rect(rect.x,rect.y+35,half,18),12,false,Paper);
            Label(parent,"BoardScreen.LossLabel",T("DERROTA","DEFEAT"),new Rect(rect.x+half,rect.y+35,rect.width-half,18),12,false,Paper);
        }

        float BuildBoards(RectTransform content,float width)
        {
            float cardWidth=width-32,y=16;
            string selected=state.SelectionDefined?T("Tablero elegido: ","Selected board: ")+Name(state.SelectedBoardId):T("La selección está pendiente para este escenario.","Selection is pending for this scenario.");
            Label(content,"BoardScreen.SelectionSummary",selected,new Rect(16,y,cardWidth,40),14,false,state.SelectionDefined?Muted:Shine);y+=48;
            foreach(var option in state.Options.Where(o=>!Cosmetic(o))) { BuildMap(content,option,new Rect(16,y,cardWidth,144));y+=156; }
            var cosmetics=state.Options.Where(Cosmetic).ToArray();
            if(cosmetics.Length>0)
            {
                y+=8;Label(content,"BoardScreen.CosmeticLabel",T("TABLEROS COSMÉTICOS","COSMETIC BOARDS"),new Rect(16,y,cardWidth,20),12,false,Muted);y+=30;
                foreach(var cosmetic in cosmetics){BuildMap(content,cosmetic,new Rect(16,y,cardWidth,144));y+=154;}
                Label(content,"BoardScreen.CosmeticNote",T("Fuera del recorrido de copas.","Not part of the trophy road."),new Rect(16,y,cardWidth,28),14,false,Muted);y+=28;
            }
            return y+16;
        }

        static bool Cosmetic(BoardSelectionOption option)=>option.BoardId=="classic"||option.BoardId=="lounge"||option.BoardId=="casino-night";

        void BuildMap(RectTransform parent,BoardSelectionOption option,Rect rect)
        {
            bool enabled=state.SelectionDefined&&option.CanSelect;
            var card=Frame(parent,"BoardScreen.Map."+option.BoardId,rect,BoardColor(option.BoardId),draft==option.BoardId?Shine:Hex(0x697884),2);
            var button=card.gameObject.AddComponent<Button>();button.targetGraphic=card.GetComponent<Image>();button.interactable=enabled;button.transition=Selectable.Transition.None;
            button.onClick.AddListener(()=>{draft=option.BoardId;Build(false);});
            float artWidth=rect.width<300?96:108;
            Art(card,option.BoardId,new Rect(10,12,artWidth,118),Color.white);
            var miniature=card.Find("BoardScreen.Art."+option.BoardId).GetComponent<Image>();
            miniature.gameObject.AddComponent<AbilityAvailabilityVisual>().Configure(()=>enabled,artwork:new Graphic[]{miniature});
            float x=artWidth+22,w=rect.width-x-12;
            Label(card,"BoardScreen.MapName."+option.BoardId,Name(option.BoardId),new Rect(x,18,w,52),23,true,Paper);
            string status=OptionLabel(option);
            Label(card,"BoardScreen.MapStatus."+option.BoardId,status,new Rect(x,74,w,24),14,false,Paper);
            if(state.SelectionDefined&&option.Status==BoardOptionStatus.LockedByTrophies&&option.UnlockAt.HasValue)
                TrophySlot(card,"BoardScreen.MapThresholdIcon."+option.BoardId,new Rect(x+Measure(status,14,false)+5,76,20,20),option.BoardId);
            string action=state.SelectedBoardId==option.BoardId?T("EN USO","IN USE"):enabled?T("VER TABLERO","PREVIEW"):
                option.Status==BoardOptionStatus.LockedByTrophies?T("BLOQUEADO","LOCKED"):status;
            var tag=Frame(card,"BoardScreen.MapState."+option.BoardId,new Rect(x,106,w,25),state.SelectedBoardId==option.BoardId?Shine:Hex(0x1b242b),Hex(0x78838a),1);
            Label(tag,"Label",action,new Rect(4,2,w-8,21),12,false,state.SelectedBoardId==option.BoardId?Hex(0x302923):Paper,TextAnchor.MiddleCenter);
        }

        void BuildFooter(RectTransform parent,float width,float y,float height)
        {
            var footer=Box(parent,"BoardScreen.Footer",new Rect(0,y,width,height),Header);
            Box(footer,"Divider",new Rect(0,0,width,2),Hex(0x080e13),false);
            if(view=="road")
            {
                float backWidth=width<350?94:110;
                ActionButton(footer,"BoardScreen.Close",new Rect(16,14,backWidth,50),T("VOLVER","BACK"),false,true,Close,18);
                ActionButton(footer,"BoardScreen.OpenMaps",new Rect(26+backWidth,14,width-42-backWidth,50),T("ELEGIR TABLERO","CHOOSE BOARD"),true,true,ShowBoards,18);
            }
            else
            {
                float backWidth=width<350?94:110;
                ActionButton(footer,"BoardScreen.Back",new Rect(16,14,backWidth,50),T("VOLVER","BACK"),false,true,ShowRoad,18);
                bool can=state.SelectionDefined&&select!=null&&draft!=state.SelectedBoardId&&state.Options.Any(o=>o.BoardId==draft&&o.CanSelect);
                ActionButton(footer,"BoardScreen.Apply",new Rect(26+backWidth,14,width-42-backWidth,50),
                    !state.SelectionDefined?T("PENDIENTE","PENDING"):draft==state.SelectedBoardId?T("EN USO","IN USE"):T("USAR TABLERO","USE THIS BOARD"),true,can,
                    ()=>{if(state.SelectionDefined&&state.Options.Any(o=>o.BoardId==draft&&o.CanSelect))select?.Invoke(draft);},18);
            }
        }

        void Range(RectTransform parent,string name,long minimum,long? next,Rect rect,string boardId)
        {
            if(!next.HasValue)Threshold(parent,name,minimum,rect,boardId);
            else
            {
                string text=Number(minimum)+"–"+Number(Math.Max(0,next.Value-1));
                float numberWidth=Measure(text,14,false)+2;
                Label(parent,name,text,new Rect(rect.x,rect.y,numberWidth,rect.height),14,false,Muted);
                TrophySlot(parent,name+"Icon",new Rect(rect.x+numberWidth+5,rect.y,22,22),boardId);
            }
        }
        void Threshold(RectTransform parent,string name,long value,Rect rect,string boardId)
        {
            string text="+"+Number(value);float numberWidth=Measure(text,18,false)+2;
            Label(parent,name+"Value",text,new Rect(rect.x,rect.y,numberWidth,rect.height),18,false,Paper);
            TrophySlot(parent,name+"Icon",new Rect(rect.x+numberWidth+5,rect.y,22,22),boardId);
        }
        Sprite ResolveTrophy(string boardId)=>trophyByBoard!=null?trophyByBoard(boardId):trophy;
        void TrophySlot(Transform parent,string name,Rect rect,string boardId)
        {
            var slot=Box(parent,name,rect,Color.clear,false).GetComponent<Image>();
            var icon=ResolveTrophy(boardId);
            slot.sprite=icon;slot.preserveAspect=true;slot.color=icon!=null?Color.white:Color.clear;
            trophySlots.Add(slot,boardId);
        }
        string OptionLabel(BoardSelectionOption option)
        {
            if(!state.SelectionDefined)return T("Selección pendiente","Selection pending");
            if(option.BoardId=="lounge"||option.BoardId=="casino-night")
                return option.CanSelect?T("Disponible","Available"):T("EXCLUSIVO","EXCLUSIVE");
            switch(option.Status)
            {
                case BoardOptionStatus.Available:return T("Disponible","Available");
                case BoardOptionStatus.OwnedCosmetic:return T("En tu colección","Owned");
                case BoardOptionStatus.FirstWeekReward:return T("Primera semana · Día 7","First week · Day 7");
                case BoardOptionStatus.PaidCosmetic:return T("Cosmético de pago","Paid cosmetic");
                case BoardOptionStatus.LockedByTrophies:return option.UnlockAt.HasValue?"+"+Number(option.UnlockAt.Value):T("No disponible","Unavailable");
                default:return T("Selección pendiente","Selection pending");
            }
        }
        string T(string spanish,string english)=>state.Spanish?spanish:english;
        string Number(long value)=>value.ToString("N0",CultureInfo.GetCultureInfo(state.Spanish?"es-ES":"en-US"));
        string Name(string id)=>id=="classic"?T("Parque de Juegos","Playground"):id=="royal"?T("Campo Real","Royal Court"):id=="aireola"?"Aireola":id=="lounge"?"Casino":id=="casino-night"?T("Templo Infinito","Infinite Temple"):id=="naturalis"?"Naturalis":id=="aquarion"?"Aquarion":id=="geothar"?"Geothar":id=="volkanar"?"Volkanar":T("Sin selección","No selection");
        static bool Known(string id)=>CardTableTheme.KnownMap(id);
        static Color BoardColor(string id)=>id=="royal"?Hex(0x452e2b):id=="lounge"?Hex(0x243d3d):id=="casino-night"?Hex(0x192238):id=="aireola"?Hex(0x28465e):Panel;
        static Color Hex(int value)=>new Color(((value>>16)&255)/255f,((value>>8)&255)/255f,(value&255)/255f,1);

        static RectTransform Box(Transform parent,string name,Rect rect,Color color,bool raycast=true)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));go.transform.SetParent(parent,false);
            var rt=(RectTransform)go.transform;Place(rt,rect);
            var image=go.GetComponent<Image>();image.color=color;image.raycastTarget=raycast;image.canvasRenderer.cullTransparentMesh=false;
            return rt;
        }
        static void Place(RectTransform rect,Rect bounds,bool round=true)
        {
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
            rect.anchoredPosition=round?new Vector2(Mathf.Round(bounds.x),-Mathf.Round(bounds.y)):new Vector2(bounds.x,-bounds.y);
            rect.sizeDelta=round?new Vector2(Mathf.Round(bounds.width),Mathf.Round(bounds.height)):bounds.size;
        }
        static RectTransform Frame(Transform parent,string name,Rect rect,Color fill,Color border,int thickness)
        {
            var root=Box(parent,name,rect,fill);
            Box(root,"Top border",new Rect(0,0,rect.width,thickness),border,false);
            Box(root,"Bottom border",new Rect(0,rect.height-thickness,rect.width,thickness),border,false);
            Box(root,"Left border",new Rect(0,0,thickness,rect.height),border,false);
            Box(root,"Right border",new Rect(rect.width-thickness,0,thickness,rect.height),border,false);return root;
        }
        Text Label(Transform parent,string name,string text,Rect rect,int size,bool heading,Color color,TextAnchor anchor=TextAnchor.MiddleLeft)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));go.transform.SetParent(parent,false);Place((RectTransform)go.transform,rect);
            var label=go.GetComponent<Text>();label.font=heading?headingFont:bodyFont;label.fontSize=size;label.fontStyle=FontStyle.Normal;
            label.text=text;label.color=color;label.alignment=anchor;label.raycastTarget=false;label.alignByGeometry=false;
            label.horizontalOverflow=HorizontalWrapMode.Wrap;label.verticalOverflow=VerticalWrapMode.Truncate;label.lineSpacing=1;
            return label;
        }
        float Measure(string text,int size,bool heading)
        {
            Font font=heading?headingFont:bodyFont;
            // Match UGUI Text.pixelsPerUnit / preferredWidth: rasterize at the
            // current Canvas density, then convert the result to logical units.
            float pixelsPerUnit=font==null||font.dynamic?GetComponent<Canvas>().scaleFactor:
                size>0&&font.fontSize>0?font.fontSize/(float)size:1;
            var settings=new TextGenerationSettings { font=font,fontSize=size,fontStyle=FontStyle.Normal,
                color=Color.white,scaleFactor=pixelsPerUnit,lineSpacing=1,richText=false,horizontalOverflow=HorizontalWrapMode.Overflow,verticalOverflow=VerticalWrapMode.Overflow };
            return Mathf.Ceil(new TextGenerator().GetPreferredWidth(text,settings)/pixelsPerUnit);
        }
        void Art(Transform parent,string id,Rect rect,Color? color=null)
        {
            var image=Box(parent,"BoardScreen.Art."+id,rect,color??Color.white,false).GetComponent<Image>();
            image.sprite=CardTableTheme.MiniWorld(CardTableTheme.FromMapId(id));image.preserveAspect=true;
        }
        Button ActionButton(Transform parent,string name,Rect rect,string text,bool primary,bool enabled,Action action,int size)
        {
            var panel=Box(parent,name,rect,Color.clear);
            var button=panel.gameObject.AddComponent<Button>();button.targetGraphic=panel.GetComponent<Image>();button.interactable=enabled;
            RetroButtonMotion.Attach(panel,button,primary?Yellow:Panel,true);button.onClick.AddListener(()=>action());
            Label(panel,name+".Label",text,new Rect(6,4,rect.width-12,rect.height-8),size,true,enabled&&primary?Hex(0x302923):Paper,TextAnchor.MiddleCenter);
            return button;
        }
    }
}

