using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Scope requests to the same existing, revocable identity that owns the lobby wallet.
    public interface IPlazaBinding
    {
        Task<PlazaSnapshot> RequestPlazaAsync(string action,string requestId,string room,string name,
            string avatar,string text,string target,int flag,long revision,CancellationToken cancel,string description="");
    }

    public sealed partial class ExistingCanonicalLobbyProfileBinding:IPlazaBinding
    {
        Task<PlazaSnapshot> IPlazaBinding.RequestPlazaAsync(string action,string requestId,string room,string name,
            string avatar,string text,string target,int flag,long revision,CancellationToken cancel,string description)
        {
            if(!IsCurrent)throw new OperationCanceledException();
            return reader.PlazaV2Async(action,requestId,room,name,avatar,text,target,flag,revision,cancel,description);
        }
    }

    public sealed partial class LocalGameUI
    {
        // The public bot demo and retail builds stay independent of the private social service.
        // Navigation can offer sign-in. No chat read, watch or mutation is allowed
        // without a current profile in the Play build.
        bool PlazaTabAvailable
        {
            get
            {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !ERONYA_BOT_BETA
                return true;
#elif ERONYA_INTERNAL_PLAY && UNITY_ANDROID && !ERONYA_BOT_BETA
                return Application.identifier=="monsters_of_eronya.moe";
#else
                return false;
#endif
            }
        }
#if UNITY_EDITOR
        bool plazaSimulatePlayEntry;
        bool PlazaRequiresBinding => plazaSimulatePlayEntry;
#elif ERONYA_INTERNAL_PLAY && UNITY_ANDROID && !ERONYA_BOT_BETA && !DEVELOPMENT_BUILD
        bool PlazaRequiresBinding => true;
#else
        bool PlazaRequiresBinding => false;
#endif
        bool PlazaEnabled => PlazaTabAvailable && (!PlazaRequiresBinding || canonicalLobby?.PlazaBinding!=null);
        RectTransform plazaAccountCard;
        enum PlazaEntry { Loading, Link, Retry, Migration }
        PlazaEntry plazaEntryDrawn;
        PlazaEntry PlazaEntryState
        {
            get
            {
                if (googleAccountBusy || canonicalLobby?.Busy==true) return PlazaEntry.Loading;
                switch(canonicalLobby?.State)
                {
                    case CanonicalLobbyProfileState.SignInRequired:
                    case CanonicalLobbyProfileState.Local: return PlazaEntry.Link;
                    case CanonicalLobbyProfileState.MigrationRequired: return PlazaEntry.Migration;
                    default: return PlazaEntry.Retry;
                }
            }
        }
        void RenderPlazaAccount()
        {
            plazaEntryDrawn=PlazaEntryState;
            float y=LobbyTop+Mathf.Max(16,(LobbyFooterTop-LobbyTop-390)*.5f);
            var card=ResultPlate(page,"Plaza account",new Rect(24,y,492,390),
                new Color32(31,62,84,255),LobbyInk,new Color32(74,119,142,255));
            plazaAccountCard=card.rectTransform;
            Image(card.transform,Resources.Load<Sprite>("MonsterPouch/UI/Lobby/plaza-social"),new Rect(176,16,140,116));
            Label(card.transform,"PLAZA",new Rect(16,132,460,48),36,LobbyGold,FontStyle.Bold);
            bool link=plazaEntryDrawn==PlazaEntry.Link, loading=plazaEntryDrawn==PlazaEntry.Loading;
            string text=loading?PlazaText("Conectando…","Connecting…"):
                link?PlazaText("Vincula Play Juegos. Tu progreso de invitado queda aparte.","Link Play Games to join. Guest progress stays separate."):
                plazaEntryDrawn==PlazaEntry.Migration?PlazaText("Completa la recuperación de tu perfil para entrar.","Finish recovering your profile to join."):
                PlazaText("No se pudo cargar tu perfil. Comprueba la conexión.","Your profile could not load. Check your connection.");
            LobbyNumber(card.transform,text,new Rect(24,184,444,94),22,LobbyPaper);
            if(loading)return;
            if(link)PlayGamesAction(card.transform,"Plaza link",PlazaText("VINCULAR Y ENTRAR","LINK AND ENTER"),
                new Rect(32,282,428,78),EnterPlazaAccount,true);
            else SettingsAction(card.transform,"Plaza retry",plazaEntryDrawn==PlazaEntry.Migration?
                PlazaText("VER CUENTA","VIEW ACCOUNT"):PlazaText("REINTENTAR","RETRY"),
                new Rect(32,282,428,78),EnterPlazaAccount);
        }
        void EnterPlazaAccount()
        {
            if(!PlazaTabAvailable || menuTab!=3 || menuPage!="plaza" || renderingMenuPreview ||
                menuDragging || menuSwipeSettling || menuSlide!=null || modal!=null ||
                applicationPaused || googleAccountBusy || !contentViewReady || PlayUpdateBlocksActions)return;
            if(PlazaEnabled || plazaEntryDrawn!=PlazaEntryState){rebuild=true;return;}
            if(plazaEntryDrawn==PlazaEntry.Loading)return;
            if(plazaEntryDrawn==PlazaEntry.Retry){_=RefreshCanonicalLobbyProfileAsync();return;}
            if(plazaEntryDrawn==PlazaEntry.Migration || !GoogleAccountSafeMenu ||
                !new Accounts.EronyaGooglePlayGames(googlePlayConfigured).Available)
            {ShowGoogleAccountMenu();return;}
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(DevelopmentAccountActive){ShowGoogleAccountMenu();return;}
#endif
            GoogleOperation(async () =>
            {
                await GoogleAccounts.LinkGuestAsync();
                await RefreshCanonicalLobbyAfterGoogleLinkAsync();
                // Identity changes already rebuild the active page. Never navigate
                // back to Plaza or open a duel after the user leaves.
                if(this!=null && isActiveAndEnabled && menuTab==3 && menuPage=="plaza")rebuild=true;
            });
        }
        PlazaSnapshot plazaSnapshot;
        sealed class PendingPlazaMessage
        {
            public string Id,Room,Text,Name,Avatar;
            public string[] Before;
            public bool Observed(PlazaSnapshot next)=>Room!=next.Room || next.Messages.Any(m=>
                m.Author==next.Self && m.Text==Text && !Before.Contains(m.Id));
        }
        PendingPlazaMessage plazaUnconfirmed;
        bool plazaBusy,plazaEntered,plazaRepaint;
        string plazaNotice,plazaOwner,plazaDisplayName,plazaAvatar;
        Text plazaBalance;
        int plazaErrors;
        float plazaNextRead,plazaLastChange;
        CancellationTokenSource plazaRead,plazaMutation;
        bool OnPlazaPage=>PlazaEnabled && Match!=null && Match.Phase==MatchPhase.Menu && menuTab==3 &&
            menuPage=="plaza" && contentViewReady && !applicationPaused && !PlayUpdateBlocksActions;
        bool PlazaAllowsSwipe
        {
            get
            {
                if(menuTab!=3)return true;
                if(PlazaModalOpen)return false;
                var focus=EventSystem.current?.currentSelectedGameObject;
                return focus==null || focus.GetComponent<InputField>()?.isFocused!=true;
            }
        }
        string PlazaPublicName()=>OnlineRoom.DisplayName(PlayerDisplayName("Player One"),"Player One");

        void RenderPlazaTab()
        {
            if(!RenderPaintedLobby())Backdrop(homeBackground);
            if(!PlazaEnabled){RenderPlazaAccount();return;}
            plazaAccountCard=null;
            var top=LobbyTop+8;
            var title=ResultPlate(page,"Plaza navigation title",new Rect(12,top,335,54),new Color32(42,73,90,255),LobbyInk,new Color32(118,172,177,255));
            Image(title.transform,Resources.Load<Sprite>("MonsterPouch/UI/Lobby/plaza-social"),new Rect(9,2,58,48));
            Label(title.transform,"PLAZA",new Rect(75,1,242,48),29,LobbyPaper,FontStyle.Bold,TextAnchor.MiddleLeft);
            var wallet=ResultPlate(page,"Plaza wallet",new Rect(355,top,173,54),new Color32(42,73,90,255),LobbyInk,new Color32(118,172,177,255));
            HeaderImage(wallet.rectTransform,"saturnken",new Rect(8,6,39,39));
            plazaBalance=LobbyNumber(wallet.transform,"",new Rect(50,1,112,48),23,LobbyPaper);
            FitLobbyAmount(plazaBalance,23,12);
            UpdatePlazaBalance();
            RenderPlaza();
            // A preview is only a drawing. Its first read occurs after the user commits the swipe.
        }
        void UpdatePlazaBalance()
        {
            if(plazaBalance==null)return;
            var profile=CurrentCanonicalLobbyProfile;
            long? amount=profile?.EarnedSaturnkens;
            if(profile!=null && plazaOwner==profile.UserId && plazaSnapshot!=null && plazaSnapshot.Revision>=profile.Revision)
                amount=plazaSnapshot.Balance;
            plazaBalance.text=amount.HasValue?LobbyAccountSummary.Number(amount):"—";
        }
        void PaintPlaza()
        {
            if(!OnPlazaPage || renderingMenuPreview || menuDragging || menuSwipeSettling){plazaRepaint=true;return;}
            plazaRepaint=false;
            UpdatePlazaBalance();RefreshPlaza();
        }
        void LeavePlazaView(bool outgoing=false)
        {
            plazaAccountCard=null;
            if(plazaBalance==null&&!plazaEntered)return;
            plazaEntered=false;plazaRepaint=false;plazaBalance=null;
            CancelPlazaRead();
            if(outgoing)ReleaseOutgoingPlaza();else ClearPlazaView();
            // An explicit mutation owns its reply even if the player changes tabs.
        }
        void CancelPlazaRead()
        {
            StopPlazaListener();
            var read=plazaRead;plazaRead=null;read?.Cancel();
            if(plazaMutation==null)plazaBusy=false;
        }
        void ForgetPlazaIdentity()
        {
            StopPlazaListener();
            plazaUnconfirmed=null;
            plazaSnapshot=null;plazaNotice=null;plazaOwner=null;plazaDisplayName=null;plazaAvatar=null;
            plazaBusy=false;plazaErrors=0;plazaNextRead=0;plazaEntered=false;
            var read=plazaRead;plazaRead=null;read?.Cancel();
            var write=plazaMutation;plazaMutation=null;write?.Cancel();
            if((menuTab==3||menuPreviewTab==3) && this!=null && isActiveAndEnabled)
            {
                ClearPlazaView();rebuild=true;
            }
        }
        void UpdatePlazaSession()
        {
            if(plazaAccountCard!=null && menuTab==3 && menuPage=="plaza")
            {
                if(!applicationPaused && !renderingMenuPreview && !menuDragging && !menuSwipeSettling &&
                    menuSlide==null && modal==null && (PlazaEnabled || plazaEntryDrawn!=PlazaEntryState))rebuild=true;
                return;
            }
            if(!PlazaEnabled)return;
            if(!OnPlazaPage)
            {
                if(plazaEntered)
                {
                    plazaEntered=false;
                    CancelPlazaRead();
                }
                return;
            }
            if(renderingMenuPreview || menuSwipeSettling || menuDragging || menuSlide!=null || modal!=null)return;
            if(!plazaEntered)
            {
                plazaEntered=true;plazaNextRead=0;plazaLastChange=Time.unscaledTime;plazaErrors=0;
                plazaDisplayName=PlazaPublicName();plazaAvatar=SelectedProfileAvatar;
            }
            if(plazaRepaint)PaintPlaza();
            if(plazaMutation!=null||plazaRead!=null)return;
            if(!plazaWakePending && Time.unscaledTime<plazaNextRead)
            {
                ListenOnPlazaPage();
                return;
            }
            if(canonicalLobby?.Busy==true){plazaNextRead=Time.unscaledTime+.4f;return;}
            if(canonicalLobby?.PlazaBinding==null)
            {
                if(plazaNotice==null){plazaNotice=PlazaError("unavailable");PaintPlaza();}
                plazaNextRead=Time.unscaledTime+3;return;
            }
            plazaWakePending=false;
            _=RequestPlaza("view","","",0,true);
        }
        void PlazaAct(string action,string text="",string target="",int flag=0,string description="")
        {
            if(!OnPlazaPage||plazaBusy||plazaMutation!=null||renderingMenuPreview||menuDragging||menuSwipeSettling)return;
            if(action=="view" && canonicalLobby?.PlazaBinding==null)
            {
                plazaNextRead=0;
                _=RefreshCanonicalLobbyProfileAsync();
                return;
            }
            if(action!="view"&&plazaSnapshot==null)return;
            if(action=="create"&&plazaSnapshot.Balance<OnlineCanonicalProfileClient.PlazaCreationCost)
            {plazaNotice=PlazaError("plaza_insufficient");PaintPlaza();return;}
            var pending=plazaRead;plazaRead=null;pending?.Cancel();
            _=RequestPlaza(action,text??"",target??"",flag,false,description??"");
        }

        static bool SamePlazaPresentation(PlazaSnapshot a,PlazaSnapshot b)
        {
            if(a==null || b==null || a.Self!=b.Self || a.Balance!=b.Balance || a.Title!=b.Title || a.Flag!=b.Flag ||
                a.Room!=b.Room || a.Accepted!=b.Accepted || a.Access!=b.Access || a.Description!=b.Description ||
                a.Minimum!=b.Minimum || a.PolicyRevision!=b.PolicyRevision)return false;
            if(!SamePlazaPeople(a.Requests,b.Requests))return false;
            var oldGroups=a.Directory;var groups=b.Directory;
            if(oldGroups.Length!=groups.Length)return false;
            for(int i=0;i<groups.Length;i++)
            {
                var x=oldGroups[i];var y=groups[i];
                if(x.Id!=y.Id||x.Title!=y.Title||x.Flag!=y.Flag||x.Access!=y.Access||x.Description!=y.Description||
                    x.Pending!=y.Pending||x.Ticket!=y.Ticket||x.Minimum!=y.Minimum||x.Total!=y.Total||!SamePlazaPeople(x.Members,y.Members))return false;
            }
            var left=a.Members;var right=b.Members;
            var before=a.Messages;var after=b.Messages;
            if(!SamePlazaPeople(left,right)||before.Length!=after.Length)return false;
            for(int i=0;i<before.Length;i++)if(before[i].Id!=after[i].Id)return false;
            var oldEvents=a.Events;var events=b.Events;
            if(oldEvents.Length!=events.Length)return false;
            for(int i=0;i<events.Length;i++)
            {
                var x=oldEvents[i];var y=events[i];
                if(x.Id!=y.Id||x.Kind!=y.Kind||x.Name!=y.Name||x.By!=y.By||x.Minimum!=y.Minimum||x.Time!=y.Time)return false;
            }
            return true;
        }
        static bool SamePlazaPeople(PlazaMember[] left,PlazaMember[] right)
        {
            if(left.Length!=right.Length)return false;
            for(int i=0;i<left.Length;i++)
            {
                var x=left[i];var y=right[i];
                if(x.Id!=y.Id||x.Ticket!=y.Ticket||x.Name!=y.Name||x.Avatar!=y.Avatar||x.Blocked!=y.Blocked||x.Owner!=y.Owner||x.Role!=y.Role||x.Trophies!=y.Trophies)return false;
            }
            return true;
        }
        // Capture the revision shown at click time. The service still authorizes every action.
        static string PreparePlazaAction(PlazaSnapshot snapshot,string action,string target,out long revision)
        {
            revision=0;
            if(action=="view")return null;
            if(snapshot==null)return "plaza_stale";
            if(action=="create"){revision=snapshot.Revision;return null;}
            bool decision=action=="approve"||action=="reject";
            // Includes retitle: only the owner may rename, using the policy revision shown now.
            bool policy=PlazaWire.PolicyAction(action);
            if(decision||policy||action=="describe"||action=="flag"||action=="kick"||action=="remove")
            {
                string role=snapshot.Members.FirstOrDefault(m=>m.Id==snapshot.Self)?.Role;
                bool manage=action=="access"||action=="minimum";
                if(role!="owner"&&!(role=="deputy"&&(manage||decision))&&!(role=="veteran"&&decision))
                    return "plaza_forbidden";
            }
            if(policy)revision=snapshot.PolicyRevision;
            else if(PlazaWire.TicketAction(action))
            {
                // Withdrawal must remain possible after a trophy loss or a higher minimum.
                revision=action=="withdraw"?
                    snapshot.Directory.FirstOrDefault(g=>g.Id==target && g.Pending)?.Ticket??0:
                    snapshot.Requests.FirstOrDefault(m=>m.Id==target)?.Ticket??0;
            }
            else return null;
            return revision>0?null:"plaza_stale";
        }
        async Task RequestPlaza(string action,string text,string target,int flag,bool background,string description="")
        {
            var source=canonicalLobby?.PlazaBinding;
            var owner=CurrentCanonicalLobbyProfile?.UserId;
            if(source==null||owner==null){plazaNotice=PlazaError("unavailable");PaintPlaza();return;}
            bool view=action=="view";
            string problem=PreparePlazaAction(plazaSnapshot,action,target,out long revision);
            if(problem!=null){plazaNotice=PlazaError(problem);plazaNextRead=0;PaintPlaza();return;}
            string request=Guid.NewGuid().ToString("N");
            string room=view||action=="create"?"":action=="join"?text.Trim().ToUpperInvariant():plazaSnapshot.Room;
            if(action=="join")text="";
            var stop=new CancellationTokenSource();
            if(view)plazaRead=stop;else plazaMutation=stop;
            bool current()=>this!=null&&!stop.IsCancellationRequested&&
                ReferenceEquals(stop,view?plazaRead:plazaMutation)&&ReferenceEquals(canonicalLobby?.PlazaBinding,source)&&
                CurrentCanonicalLobbyProfile?.UserId==owner;
            bool draw=!background;
            if(!background){plazaBusy=true;plazaNotice=null;PaintPlaza();}
            try
            {
                var name=plazaDisplayName??PlazaPublicName();var avatar=plazaAvatar??SelectedProfileAvatar;
                if(action=="send")
                {
                    // Even a manual retry after *two* lost responses must reuse the committed message.
                    var prior=plazaUnconfirmed;
                    if(prior!=null && prior.Room==room && prior.Text==text)
                    {request=prior.Id;name=prior.Name;avatar=prior.Avatar;}
                    else plazaUnconfirmed=new PendingPlazaMessage{Id=request,Room=room,Text=text,Name=name,Avatar=avatar,
                        Before=plazaSnapshot.Messages.Select(m=>m.Id).ToArray()};
                }
                PlazaSnapshot snapshot;
                long started=DateTime.UtcNow.Ticks;
                try
                {
                    snapshot=await source.RequestPlazaAsync(action,request,room,name,avatar,text,target,flag,revision,stop.Token,description);
                }
                catch(Exception retry) when(!view && current() && OnlineCanonicalProfileClient.PlazaIntentCurrent(started,DateTime.UtcNow.Ticks) &&
                    (retry is OperationCanceledException || retry is TimeoutException ||
                     (retry is OnlineCanonicalProfileFault fault && (fault.Code=="canonical-transport-unavailable" || fault.Status>=500))))
                {
                    // Lost reply: preserve the ID, room, revision or ticket, and payload.
                    snapshot=await source.RequestPlazaAsync(action,request,room,name,avatar,text,target,flag,revision,stop.Token,description);
                }
                if(!current())return;
                if(action=="send" || plazaUnconfirmed?.Observed(snapshot)==true)plazaUnconfirmed=null;
                bool changed=!SamePlazaPresentation(plazaSnapshot,snapshot);
                if(changed||!view)plazaLastChange=Time.unscaledTime;
                draw|=changed||plazaErrors>0||plazaSnapshot==null;
                bool clear=plazaSnapshot==null||plazaSnapshot.Room!=snapshot.Room||plazaErrors>0||!background;
                plazaOwner=owner;plazaSnapshot=snapshot;
                TrackPlazaCursor(snapshot);
                if(clear)plazaNotice=null;
                plazaErrors=0;
                float idle=Time.unscaledTime-plazaLastChange;
                bool waiting=snapshot.Room.Length==0 && snapshot.Directory.Any(x=>x.Pending);
                bool live=snapshot.Accepted&&source is IPlazaWatchBinding&&plazaListenFailures==0;
                float interval=live?(idle>45?12f:6f):(snapshot.Room.Length==0&&!waiting?15f:idle>120?12f:idle>45?5f:2.5f);
                plazaNextRead=Time.unscaledTime+interval;
                if(snapshot.Revision>CurrentCanonicalLobbyProfile.Revision || action=="create")
                    _=RefreshCanonicalLobbyProfileAsync();
            }
            catch(Exception e)
            {
                if(!current())return;
                string code=(e as OnlineCanonicalProfileFault)?.Code;
                if(action=="send" && e is OnlineCanonicalProfileFault rejected && rejected.Status>=400 && rejected.Status<500)
                    plazaUnconfirmed=null;
                if(!background&&code=="plaza_trophies")
                {
                    // An admission denial is not a connection failure. Refresh the roster without
                    // clearing the reason until another explicit action or a change of Plaza.
                    plazaErrors=0;plazaNotice=PlazaError(code);plazaNextRead=0;draw=true;return;
                }
                plazaErrors=Math.Min(plazaErrors+1,5);
                if(!background||plazaSnapshot==null||plazaErrors>=3){plazaNotice=PlazaError(code);draw=true;}
                plazaNextRead=Time.unscaledTime+(background?Mathf.Min(45,2<<plazaErrors):2);
            }
            finally
            {
                if(ReferenceEquals(stop,view?plazaRead:plazaMutation))
                {
                    if(view)plazaRead=null;else plazaMutation=null;
                    if(!background)plazaBusy=false;
                    if(this!=null && draw && OnPlazaPage)PaintPlaza();
                }
                stop.Dispose();
            }
        }
        static string PlazaError(string code)
        {
            bool es=GameText.Spanish;
            switch(code)
            {
                case "plaza_insufficient":return es?"Necesitas 5 Saturnkens para crear una Plaza.":"You need 5 Saturnkens to create a Plaza.";
                case "plaza_stale":return es?"Los datos cambiaron. Actualizando…":"Something changed. Refreshing…";
                case "plaza_missing":return es?"Comprueba el código de la Plaza.":"Check your Plaza code.";
                case "plaza_already_member":return es?"Ya perteneces a una Plaza.":"You already belong to a Plaza.";
                case "plaza_full":return es?"La Plaza está llena.":"This Plaza is full.";
                case "plaza_trophies":return es?"Faltan copas para entrar en esta Plaza.":"More trophies are required to join this Plaza.";
                case "plaza_rules":return es?"Acepta las normas para escribir.":"Accept the rules to chat.";
                case "plaza_restricted":case "plaza_invalid":return es?"Revisa el texto y vuelve a intentarlo.":"Check the text and try again.";
                case "plaza_rate":return es?"Espera un momento antes de continuar.":"Give it a moment and try again.";
                case "plaza_forbidden":return es?"No puedes realizar esa acción.":"You can’t do that here.";
                default:return es?"No se pudo conectar con la Plaza.":"Couldn’t connect to the Plaza.";
            }
        }
    }
}
