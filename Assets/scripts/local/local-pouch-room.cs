using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        readonly List<GuestPouchVictoryRequest> pendingPouchVictories=new List<GuestPouchVictoryRequest>();
        readonly HashSet<string> observedPouchVictories=new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string,string> pendingPouchOpenRequests=new Dictionary<string,string>(StringComparer.Ordinal);
        bool pouchRoomBusy;
        const int PouchRoomPageSize=5;
        int pouchOtherRewardsPage;
        bool pouchResetInFlight;
        string pouchResetNotice;
        string pendingPouchDirectReset;
        GuestPouchResetAdResult pendingPouchResetReward;

        GuestPouchRoomConfiguration PouchRoomConfiguration()
        {
            return GuestEconomyConfig.LoadDefault().CreatePouchConfiguration("general");
        }

        // Called by the existing Match.Changed subscription. Only a live full-match
        // victory enters this queue; saved XP results are never replayed as rewards.
        void UpdatePouchRoomVictory(bool captureResult=true)
        {
#if ERONYA_BOT_BETA
            // The beta match journal owns the entire award, including the case receipt.
            captureResult=false;
#endif
            if(guestProfileStore==null||guestProfile==null||guestProfileError!=null)return;
            // Drop untrusted online receipts; preserve pending offline rewards.
            pendingPouchVictories.RemoveAll(receipt=>receipt.SourceModeId=="online");
            if(captureResult&&!ChallengePracticeBattleActive&&!Match.IsOnline&&!Match.IsTraining&&Match.Phase==MatchPhase.MatchResult&&Match.WinsToWin==3&&
                Match.PlayerWins==3&&Match.BotWins>=0&&Match.BotWins<3&&
                !string.IsNullOrWhiteSpace(Match.SessionId)&&observedPouchVictories.Add(Match.SessionId))
                pendingPouchVictories.Add(new GuestPouchVictoryRequest{
                    MatchId=Match.SessionId,SourceModeId="bot",
                    Completed=true,Won=true,CompletedUtc=DateTime.UtcNow});
            while(pendingPouchVictories.Count>0)
            {
                try
                {
                    var result=guestProfileStore.RecordPouchVictory(Match.Config,PouchRoomConfiguration(),pendingPouchVictories[0],DateTime.UtcNow);
                    if(result.Profile!=null)guestProfile=result.Profile;
                    if(result.Status==GuestPouchRoomStatus.RecoveryRequired||result.Status==GuestPouchRoomStatus.NeedsConfiguration||
                        result.Status==GuestPouchRoomStatus.MissingProfile||result.Status==GuestPouchRoomStatus.ClockRollback)return;
                    pendingPouchVictories.RemoveAt(0);
                }
                catch(Exception error) when(VendingStorageError(error)){return;}
            }
        }

        void ShowPouchRoom()
        {
            if(UseCanonicalCases){ShowCanonicalCases();return;}
            ShowGuestPouchRoom();
        }

        void ShowGuestPouchRoom()
        {
            UpdatePouchRoomVictory(false);
            bool separate=UseCanonicalCases;
            var box=LobbyModal("Pouch room panel",separate?(GameText.Spanish?"ESTUCHES LOCALES":"LOCAL CASES"):
                (GameText.Spanish?"ESTUCHES":"CASES"),58,844,separate?(Action)ShowPouchRoom:CloseModal);
            box.GetComponentInChildren<Button>().name="Close pouch room";
            GuestPouchRoomResult result;
            try
            {
                result=guestProfileStore?.ReadPouchRoom(Match.Config,PouchRoomConfiguration(),DateTime.UtcNow);
                if(result?.Profile!=null)guestProfile=result.Profile;
            }
            catch(Exception error) when(VendingStorageError(error)){result=null;}
            if(result?.Snapshot==null||result.Status!=GuestPouchRoomStatus.Ready)
            {
                string message=result?.Status==GuestPouchRoomStatus.LegacyUnavailable?
                    (GameText.Spanish?"Tu colección anterior se conserva.":"Your existing collection is preserved."):
                    (GameText.Spanish?"No se pudo cargar la sala. Inténtalo de nuevo.":"Couldn't load the room. Please try again.");
                LobbyNumber(box,message,new Rect(28,310,436,130),23,LobbyPaper);
                var retry=LobbyButton(box,"Retry pouch room",new Rect(90,500,312,84),ShowGuestPouchRoom);
                LobbyNumber(retry,GameText.Spanish?"REINTENTAR":"RETRY",new Rect(8,8,296,68),26,LobbyPaper);return;
            }
            var snapshot=result.Snapshot;
            int other=guestProfile.ProgressionPouches.Count(p=>!guestProfile.ProgressionOpenings.Any(o=>o.PouchId==p.Id))+
                guestProfile.EconomyPouches.Count(p=>!guestProfile.EconomyOpenings.Any(o=>o.PouchId==p.Instance.Id));
            var countdown=DrawCaseRoomHeader(box,snapshot.Slots.Count(s=>s.CanOpen));
            foreach(var state in snapshot.Slots.Take(PouchRoomPageSize))
                DrawPouchRoomSlot(box,state,CaseSlotBounds(state.Index));
            bool provisional=GuestPouchRoomPolicy.ProvisionalResetWithoutAd;
            bool recover=pendingPouchResetReward!=null||(provisional&&pendingPouchDirectReset!=null);
            bool available=PouchRewardedAdService.Provider.IsAvailable;
            bool es=GameText.Spanish;
            bool showReset=pouchResetInFlight||recover||provisional||available;
            if(available&&!recover&&!provisional&&!pouchResetInFlight)
            {
                var ad=DrawCaseVideoButton(box,other>0,BeginPouchRoomReset);
                ad.GetComponent<Button>().interactable=snapshot.CanReset;
                ad.Find("Pouch room reset quota").GetComponent<Text>().text=snapshot.ResetsRemaining+" / "+snapshot.ResetDailyLimit;
            }
            else if(showReset)
            {
                string label=pouchResetInFlight?"…":recover?(es?"RECUPERAR":"RECOVER"):
                    provisional?(es?"REINICIAR ESTUCHES":"RESET CASES"):
                    (es?"VER VÍDEO Y LIBERAR":"WATCH VIDEO TO CLEAR");
                bool enabled=!pouchResetInFlight&&(recover||snapshot.CanReset);
                float width=other>0?263:328;
                var reset=LobbyButton(box,"Pouch room rewarded reset",new Rect(other>0?24:82,713,width,86),BeginPouchRoomReset,enabled);
                reset.GetComponent<Button>().interactable=enabled;
                var caption=LobbyNumber(reset,label,new Rect(7,7,width-14,36),20,enabled?LobbyInk:LobbyPaper);
                FitLobbyAmount(caption,20,14);
                LobbyNumber(reset,snapshot.ResetsRemaining+" / "+snapshot.ResetDailyLimit,
                    new Rect(8,43,width-16,31),17,enabled?LobbyInk:LobbyGold).name="Pouch room reset quota";
            }
            if(other>0)
            {
                var extra=LobbyButton(box,"Pouch room other rewards",new Rect(showReset?298:161,713,170,86),ShowOtherPouchRewards);
                Image(extra,CaseArtwork(GuestPouchKind.Blue,null,null),new Rect(8,8,66,66));
                var amount=LobbyNumber(extra,"+"+other,new Rect(73,16,89,50),24,LobbyGold);
                FitLobbyAmount(amount,24,14);
                extra.GetComponent<Button>().interactable=!pouchResetInFlight;
            }
            FitCaseTray(box,other>0||showReset||!string.IsNullOrEmpty(pouchResetNotice));
            if(!string.IsNullOrEmpty(pouchResetNotice))
            {
                var status=LobbyNumber(box,pouchResetNotice,new Rect(24,667,444,44),16,LobbyPaper);
                status.name="Pouch reset error";FitLobbyAmount(status,16,12);
                pouchResetNotice=null;
            }
            StartCoroutine(RefreshPouchRoomAtMidnight(modal,snapshot.Day,countdown,available));
        }

        // A single tray for daily and stored cases. Keep the fifth pocket centred.
        static Rect CaseSlotBounds(int index) =>
            new Rect(index==4?138:24+(index%2)*228,148+(index/2)*176,216,164);

        static void FitCaseTray(RectTransform box,bool hasFooter)
        {
            float height=hasFooter?844f:708f;
            SetRect(box,new Rect(24,(960-height)*.5f,492,height));
            var frame=box.Find("Case tray lining") as RectTransform;
            if(frame!=null)SetRect(frame,new Rect(0,0,492,height));
        }

        Text DrawCaseRoomHeader(RectTransform box,int ready)
        {
            var frame=Panel(box,"Case tray lining",new Rect(0,0,492,844),Color.clear,false);
            frame.gameObject.AddComponent<CaseTrayGraphic>().raycastTarget=false;
            frame.SetAsFirstSibling();
            var close=box.GetComponentInChildren<Button>();
            if(close!=null)
            {
                // Keep the full touch area. Only the visible tab stops above the seam.
                var hit=(RectTransform)close.transform;
                SetRect(hit,new Rect(410,4,68,66));
                var face=hit.GetComponentInChildren<RetroButtonFace>();
                if(face!=null)
                {
                    face.rectTransform.offsetMin=new Vector2(0,7);
                    face.rectTransform.offsetMax=new Vector2(0,-5);
                    face.color=new Color32(172,52,65,255);
                }
                var stitches=Panel(hit,"Close patch thread",new Rect(0,5,68,54),Color.clear,false);
                stitches.gameObject.AddComponent<CaseCloseStitchGraphic>().raycastTarget=false;
                var cross=hit.GetComponentInChildren<Text>();
                if(cross!=null)
                {
                    SetRect(cross.rectTransform,new Rect(4,7,60,46));
                    cross.fontSize=35;
                }
                var heading=box.GetComponentsInChildren<Text>().FirstOrDefault(t=>t.transform.parent==box);
                if(heading!=null)SetRect(heading.rectTransform,new Rect(86,11,320,48));
            }
            var strip=HudPlate(box,"Case inventory",new Rect(24,88,444,48),new Color32(19,43,61,230),20);
            Image(strip,CaseArtwork(GuestPouchKind.Blue,null,null),new Rect(17,2,44,44));
            LobbyNumber(strip,ready+" / "+PouchRoomPageSize,new Rect(63,2,104,44),23,LobbyGold).name="Pouch room capacity";
            HudPlate(strip,"Divider",new Rect(189,10,2,28),new Color32(112,166,180,150),1);
            return EconomyCountdownLabel(strip,"Pouch room daily countdown",new Rect(198,4,236,40));
        }

        void DrawVacantCase(Transform parent,int index,Rect bounds,bool spent)
        {
            // No Button or listener on either state. A timer marks a spent space that
            // still counts against capacity until the authoritative list releases it.
            var slot=HudPlate(parent,"Pouch room slot "+index,bounds,new Color32(76,126,156,255),18);
            var well=HudPlate(slot,(spent?"Pouch room spent ":"Pouch room empty ")+index,
                new Rect(2,1,bounds.width-4,bounds.height-4),new Color32(15,35,61,255),17);
            float cx=(bounds.width-4)*.5f,cy=(bounds.height-4)*.5f;
            if(spent)
                LobbyIcon(well,LobbyGlyph.AttackSpeed,new Rect(cx-31,cy-31,62,62));
            else
                Image(well,CaseArtwork(GuestPouchKind.Blue,null,null),new Rect(cx-54,cy-54,108,108),
                    new Color(0.54f,0.82f,0.94f,.18f));
        }

        void DrawReadyCase(Transform parent,Rect bounds,string name,string artworkName,string infoName,
            Sprite sprite,Color tint,Action open,Action odds)
        {
            var owner=modal;
            bool submitted=false;
            void Choose(Action action)
            {
                if(submitted||pouchResetInFlight||pouchRoomBusy||!ViewingCases(owner))return;
                submitted=true;
                action();
            }
            var slot=LobbyButton(parent,name,bounds,()=>Choose(open));
            var face=slot.GetComponent<LobbyControlFace>();
            face.Fill=new Color32(34,142,188,255);
            face.Edge=new Color32(11,46,69,255);
            face.Shine=new Color32(193,255,250,255);
            float size=Mathf.Min(bounds.height-4,bounds.width-50);
            float left=(bounds.width-size)*.5f-10,top=(bounds.height-size)*.5f;
            var art=Panel(slot,artworkName,new Rect(left,top,size,size),Color.clear,false);
            HudPlate(art,"Case shadow",new Rect(size*.17f,size*.8f,size*.66f,size*.115f),new Color32(15,49,77,145),10);
            Image(art,sprite,new Rect(0,0,size,size),tint);
            var info=LobbyButton(slot,infoName,new Rect(bounds.width-54,5,48,48),()=>Choose(odds));
            var rim=info.GetComponent<LobbyControlFace>();
            rim.Fill=new Color32(21,62,86,255);rim.Shine=new Color32(94,190,211,255);
            HudPlate(info,"Dot",new Rect(20,8,8,8),LobbyPaper,4);
            HudPlate(info,"Stem",new Rect(20,19,8,17),LobbyPaper,4);
            slot.GetComponent<Button>().interactable=info.GetComponent<Button>().interactable=!pouchResetInFlight&&!pouchRoomBusy;
        }

        void DrawPouchRoomSlot(RectTransform box,GuestPouchSlotSnapshot state,Rect bounds)
        {
            int index=state.Index;string pouchId=state.PouchId;
            if(state.Opened||!state.CanOpen||state.Kind==GuestPouchKind.Empty)
            {
                DrawVacantCase(box,index,bounds,state.Opened);
                return;
            }
            var economy=guestProfile.EconomyPouches.SingleOrDefault(p=>p.Instance.Id==pouchId);
            if(economy!=null){DrawEconomyPouchSlot(box,economy,bounds);return;}
            Action back=guestProfile.ProgressionPouches.Any(p=>p.Id==pouchId)?(Action)ShowOtherPouchRewards:ShowGuestPouchRoom;
            DrawReadyCase(box,bounds,"Pouch room slot "+index,"Pouch room artwork "+index,"Case probabilities "+index,
                CaseArtwork(state.Kind,state.WorldId,state.CharacterId),Color.white,
                ()=>OpenPouchRoomSlot(pouchId),()=>ShowCaseOdds(pouchId,back));
        }

        void ShowOtherPouchRewards()
        {
            var box=LobbyModal("Other case rewards",GameText.Spanish?"OTROS PREMIOS":"OTHER REWARDS",58,844,ShowPouchRoom);
            var rewards=guestProfile.ProgressionPouches.Where(p=>!guestProfile.ProgressionOpenings.Any(o=>o.PouchId==p.Id))
                .Select(p=>new GuestPouchSlotSnapshot{PouchId=p.Id,WorldId=p.WorldId,
                    Kind=p.Kind==GuestRoadRewardKind.FactionPouch?GuestPouchKind.Faction:GuestPouchKind.Blue,CanOpen=true})
                .Concat(guestProfile.EconomyPouches.Where(p=>!guestProfile.EconomyOpenings.Any(o=>o.PouchId==p.Instance.Id))
                    .Select(p=>new GuestPouchSlotSnapshot{PouchId=p.Instance.Id,WorldId=p.Instance.WorldId,Kind=p.Instance.Kind,CanOpen=true})).ToArray();
            LobbyNumber(box,"×"+rewards.Length,new Rect(24,88,444,48),23,LobbyGold);
            int pages=Math.Max(1,(rewards.Length+4)/5);pouchOtherRewardsPage=Mathf.Clamp(pouchOtherRewardsPage,0,pages-1);
            foreach(var pair in rewards.Skip(pouchOtherRewardsPage*5).Take(5).Select((p,i)=>new{p,i}))
            {
                pair.p.Index=pair.i;
                DrawPouchRoomSlot(box,pair.p,CaseSlotBounds(pair.i));
            }
            if(rewards.Length==0)LobbyNumber(box,GameText.Spanish?"No hay premios pendientes":"No pending rewards",new Rect(24,300,444,80),24,LobbyPaper);
            var previous=LobbyButton(box,"Other rewards previous",new Rect(24,730,110,52),()=>{pouchOtherRewardsPage--;ShowOtherPouchRewards();});
            previous.GetComponent<Button>().interactable=pouchOtherRewardsPage>0;LobbyNumber(previous,"<",new Rect(0,0,110,52),24,LobbyPaper);
            LobbyNumber(box,(pouchOtherRewardsPage+1)+" / "+pages,new Rect(144,730,204,52),22,LobbyPaper);
            var next=LobbyButton(box,"Other rewards next",new Rect(358,730,110,52),()=>{pouchOtherRewardsPage++;ShowOtherPouchRewards();});
            next.GetComponent<Button>().interactable=pouchOtherRewardsPage+1<pages;LobbyNumber(next,">",new Rect(0,0,110,52),24,LobbyPaper);
        }

        RectTransform DrawCaseVideoButton(RectTransform box,bool alongside,Action tap)
        {
            float width=alongside?243:310;
            var rect=LobbyButton(box,"Pouch room rewarded reset",new Rect(alongside?24:91,713,width,86),tap,true);
            var icon=Panel(rect,"Rewarded video",new Rect(16,22,48,38),Color.clear,false);
            icon.gameObject.AddComponent<CaseVideoGraphic>().raycastTarget=false;
            var label=LobbyNumber(rect,GameText.Spanish?"REINICIAR":"RESET",new Rect(66,8,width-76,39),22,LobbyInk);
            label.name="Case video caption";
            LobbyNumber(rect,"…",new Rect(66,46,width-76,26),16,LobbyInk).name="Pouch room reset quota";
            return rect;
        }

        void BeginPouchRoomReset()
        {
            if(pouchResetInFlight||pouchRoomBusy)return;
            if(pendingPouchResetReward!=null){FinishPouchRoomReset(pendingPouchResetReward);return;}
            if(GuestPouchRoomPolicy.ProvisionalResetWithoutAd){ResetPouchRoomDirectly();return;}
            if(RequestAdAgeChoice(BeginPouchRoomReset))return;
            var provider=PouchRewardedAdService.Provider;
            if(!provider.IsAvailable){pouchResetNotice=GameText.Spanish?"Los vídeos todavía no están disponibles.":"Videos are not available yet.";ShowGuestPouchRoom();return;}
            string requestId=Guid.NewGuid().ToString("N");
            try
            {
                var prepared=guestProfileStore.PreparePouchRoomReset(Match.Config,PouchRoomConfiguration(),requestId,DateTime.UtcNow);
                if(prepared.Profile!=null)guestProfile=prepared.Profile;
                if(prepared.Status!=GuestPouchRoomStatus.ResetPrepared){pouchResetNotice=GameText.Spanish?"No hay un reinicio disponible.":"No reset is available.";ShowGuestPouchRoom();return;}
                pouchResetInFlight=true;pouchResetNotice=null;ShowGuestPouchRoom();
                var context=System.Threading.SynchronizationContext.Current;
                if(context==null)throw new InvalidOperationException("The rewarded-video callback needs Unity's main-thread context.");
                var storeAtStart=guestProfileStore;
                string profileAtStart=guestProfile.ProfileId;
                int completed=0;
                provider.Show(requestId,outcome=>{
                    if(System.Threading.Interlocked.Exchange(ref completed,1)!=0)return;
                    var captured=outcome==null?null:new GuestPouchResetAdResult{RequestId=outcome.RequestId,ProviderId=outcome.ProviderId,
                        RewardReceiptId=outcome.RewardReceiptId,Outcome=outcome.Outcome};
                    Action apply=()=>{
                        if(this==null)return;
                        pouchResetInFlight=false;
                        // A callback from an old account must never reset the newly selected account.
                        if(guestProfileStore!=storeAtStart||guestProfile?.ProfileId!=profileAtStart)return;
                        if(captured==null||captured.RequestId!=requestId){pouchResetNotice=GameText.Spanish?"No se pudo confirmar el vídeo.":"Couldn't confirm the video.";ShowGuestPouchRoom();return;}
                        FinishPouchRoomReset(captured);
                    };
                    context.Post(_=>apply(),null);
                });
            }
            catch(Exception)
            {pouchResetInFlight=false;pouchResetNotice=GameText.Spanish?"No se pudo iniciar el vídeo. Inténtalo de nuevo.":"Couldn't start the video. Please try again.";ShowGuestPouchRoom();}
        }

        void ResetPouchRoomDirectly()
        {
            pendingPouchDirectReset=pendingPouchDirectReset??Guid.NewGuid().ToString("N");
            pouchResetInFlight=true;
            try
            {
                var result=guestProfileStore.ResetPouchRoomWithoutAd(Match.Config,PouchRoomConfiguration(),pendingPouchDirectReset,DateTime.UtcNow);
                if(result.Profile!=null)guestProfile=result.Profile;
                bool success=result.Status==GuestPouchRoomStatus.ResetCompleted||result.Status==GuestPouchRoomStatus.AlreadyApplied;
                if(result.Status!=GuestPouchRoomStatus.PersistenceFailed)pendingPouchDirectReset=null;
                pouchResetNotice=success?null:
                    (GameText.Spanish?"No se ha usado ningún reinicio. Inténtalo de nuevo.":"No reset was used. Please try again.");
            }
            catch(Exception error) when(VendingStorageError(error))
            {pouchResetNotice=GameText.Spanish?"No se pudo guardar. Recupera el reinicio.":"Couldn't save. Recover your reset.";}
            finally {pouchResetInFlight=false;}
            ShowGuestPouchRoom();
        }

        void FinishPouchRoomReset(GuestPouchResetAdResult outcome)
        {
            if(outcome.Outcome==GuestPouchResetAdOutcome.RewardEarned)pendingPouchResetReward=outcome;
            try
            {
                var result=guestProfileStore.CompletePouchRoomReset(Match.Config,PouchRoomConfiguration(),outcome,DateTime.UtcNow);
                if(result.Profile!=null)guestProfile=result.Profile;
                bool success=result.Status==GuestPouchRoomStatus.ResetCompleted||result.Status==GuestPouchRoomStatus.AlreadyApplied;
                if(result.Status!=GuestPouchRoomStatus.PersistenceFailed)pendingPouchResetReward=null;
                pouchResetNotice=success?null:
                    pendingPouchResetReward!=null?(GameText.Spanish?"No se pudo guardar. Recupera el reinicio sin otro vídeo.":"Couldn't save. Recover your reset without another video."):
                    (GameText.Spanish?"No se ha usado ningún reinicio.":"No reset was used.");
            }
            catch(Exception error) when(VendingStorageError(error))
            {pouchResetNotice=GameText.Spanish?"No se pudo guardar el reinicio. Inténtalo de nuevo.":"Couldn't save the reset. Please try again.";}
            ShowGuestPouchRoom();
        }

        IEnumerator RefreshPouchRoomAtMidnight(RectTransform owner,string day,Text countdown,bool available)
        {
            DateTime boundary=DateTime.ParseExact(day,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal).AddDays(1);
            while(owner!=null&&modal==owner&&owner.gameObject.activeInHierarchy&&countdown!=null)
            {
                var now=DateTime.UtcNow;
                countdown.text=EconomyCountdownFormat.HoursMinutesSeconds(boundary-now);
                // Re-read availability only. No opening, ad or reset is granted by the timer.
                if(!pouchResetInFlight&&!pouchRoomBusy&&(now>=boundary||
                    (!GuestPouchRoomPolicy.ProvisionalResetWithoutAd&&available!=PouchRewardedAdService.Provider.IsAvailable))){ShowGuestPouchRoom();yield break;}
                yield return new WaitForSecondsRealtime(1);
            }
        }

        void OpenPouchRoomSlot(string pouchId)=>ShowCaseOpening(pouchId);

        static string FactionCaseName(string id) => id=="royal"?(GameText.Spanish?"CASE REAL":"ROYAL CASE"):"CASE "+id.ToUpperInvariant();
        void ShowCasePool(string worldId)
        {
            var world=GuestProgressionCatalogue.GetWorld(worldId);
            if(world==null)return;
            var visible=world.CharacterIds.Where(id=>CanRevealCollectionCharacter(Match.Config.Get(id))).ToArray();
            var box=LobbyModal("Case faction pool",FactionCaseName(worldId),70,820,ShowPouchRoom);
            LobbyNumber(box,GameText.Spanish?"COLECCIÓN DE LA FACCIÓN":"FACTION COLLECTION",new Rect(20,78,452,46),18,LobbyPaper);
            LobbyNumber(box,GameText.Spanish?"Las probabilidades se consultan en cada Case.":"View probabilities on the selected Case.",new Rect(20,124,452,42),15,LobbyPaper);
            var viewport=VendingScroll(box,"Case pool",new Rect(20,178,452,620),out var content,Mathf.CeilToInt(visible.Length/2f)*176);
            viewport.gameObject.AddComponent<CollectionGridWindow>().Configure(viewport.GetComponent<ScrollRect>(),visible,2,0,
                parent=>Panel(parent,"Case pool card",new Rect(0,0,226,176),Color.clear,false),
                (card,index)=> {
                    string id=visible[index];bool owned=guestProfile.OwnsCharacter(id);card.name="Case pool character "+id;
                    Figure(card,id,new Rect(53,0,120,120),false,color:owned?Color.white:Color.black);
                    string label=(Match.Config.Get(id)?.DisplayName??id);
                    LobbyNumber(card,label,new Rect(4,119,218,28),18,owned?LobbyGold:LobbyPaper);
                    LobbyNumber(card,owned?(GameText.Spanish?"OBTENIDO":"OWNED"):(GameText.Spanish?"BLOQUEADO":"LOCKED"),new Rect(4,145,218,25),14,LobbyPaper);
                },card=>{foreach(Transform child in card){child.gameObject.SetActive(false);Destroy(child.gameObject);}},null,
                columnStride:226,rowStride:176,cellWidth:226,cellHeight:176);
        }

        void ShowPouchRoomReward(GuestPouchOpenReceipt receipt)
        {
            bool character=receipt.RewardKind==GuestPouchRewardKind.Character;
            ShowCaseRewardPresentation(character?new[]{receipt.CharacterId}:Array.Empty<string>(),receipt.Amounts,ShowPouchRoom,
                character?(GameText.Spanish?"PERSONAJE DESBLOQUEADO":"CHARACTER UNLOCKED"):(GameText.Spanish?"RECOMPENSA":"REWARD"),upgraded:character);
        }
    }
}
