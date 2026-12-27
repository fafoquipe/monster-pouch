using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;
namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        OnlineRoom online;
#if !ERONYA_BOT_BETA
        System.Threading.Tasks.Task duelResumeTask;
        void PrepareExistingDuelLobby()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // Only after the age, update and service gates, on this account's Duel page.
            // No queue tickets, team edits, account creation or periodic polling.
            if(online==null || online.Busy || online.Active || online.DuelPending ||
                applicationPaused || !isActiveAndEnabled || !ServiceEntryGuard.StillPermitted ||
                !Updates.ContentUpdateClient.OnlineAvailable ||
                Application.internetReachability==NetworkReachability.NotReachable)return;
            online.PrimeDuelLatency();
            if(duelResumeTask==null)duelResumeTask=ResumeDuelLobbyOnce();
#endif
        }
        async System.Threading.Tasks.Task ResumeDuelLobbyOnce()
        {
            try
            {
                // The SDK alone resumes its cached subject with CreateAccount=false.
                // Do not retain the identity. The tap always validates it again.
                await Accounts.EronyaOnlineUgsSession.ResumeExistingAsync(destroyCancellationToken);
            }
            catch(Exception) { /* Foreground admission handles a missing or expired session. */ }
        }

#endif
        Text onlineStatus,onlineCode;
        string OnlineStatusText=>online.StatusIsError?string.Empty:GameText.Resolve(online.Status);
        InputField onlineInput;
        Button onlineHost,onlineJoin,onlineStart;
        RectTransform joinPanel;
        string roomView;
        float keyboardShift;
        const float FriendlyRoomTop=296,FriendlyRoomHeight=368;
        bool friendlyRoomAttempt;
        string friendlyRoomError;
        string FriendlyRoomStatusText=>!string.IsNullOrEmpty(friendlyRoomError)?friendlyRoomError:
            friendlyRoomAttempt&&online.Busy?GameText.Resolve(online.Status):string.Empty;
        bool displayedOpponent;
#if !ERONYA_BOT_BETA && ((UNITY_ANDROID && DEVELOPMENT_BUILD) || UNITY_EDITOR)
        // One explicit, file-triggered run in the isolated QA package after the age gate.
        // No arbitrary endpoints, ID export, profile writes, enrollment or queue operations.
        async void CheckExistingPlayerAccessForQa()
        {
            if (!Debug.isDebugBuild || Application.platform!=RuntimePlatform.Android ||
                Application.identifier!="monsters_of_eronya.moe.devbuild" || Application.version!="0.1.3-visual-qa.6") return;
            string marker=System.IO.Path.Combine(Application.persistentDataPath,"player-access-06.request");
            string result=System.IO.Path.Combine(Application.persistentDataPath,"player-access-06.txt");
            try
            {
                if (!System.IO.File.Exists(marker) || System.IO.File.Exists(result) || new System.IO.FileInfo(marker).Length!=0) return;
                System.IO.File.Move(marker,marker+".started");
                var report=new System.Text.StringBuilder();
                try
                {
                    const string project="c600bc6a-62a6-4cf3-8dc2-9657e7c301a4";
                    if (Application.cloudProjectId!=project) {report.AppendLine("project-mismatch");return;}
                    using(var timeout=System.Threading.CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken))
                    {
                        timeout.CancelAfter(TimeSpan.FromSeconds(90));
                        var cancel=timeout.Token;
                        var catalogue=OnlineAuthorityRelease.CreateCatalogue(Match.Config);
                        using(var latency=new OnlineCanonicalLatencyProbe(OnlineAuthorityRelease.Endpoint,OnlineAuthorityRelease.Protocol,catalogue.Sha256,OnlineAuthorityRelease.Rules))
                            report.AppendLine("pingMs="+Math.Round(await latency.MeasureAsync(cancel)));
                        var player=await Accounts.EronyaOnlineUgsSession.ResumeExistingAsync(cancel);
                        if(player==null){report.AppendLine("existing-session-unavailable");return;}
                        report.AppendLine("existing-session");
                        var api=new OnlineAuthorityTransport(15);
                        foreach(string name in new[]{"Runtime","VerifyJob","CanonicalGeneralShopQuote","CanonicalGeneralShopEvaluate"})
                        {
                            try
                            {
                                var parameters=name=="Runtime"?"{}":name=="VerifyJob"?
                                    "{\"jobId\":\""+new string('0',32)+"\",\"nonce\":\""+new string('0',64)+"\",\"participantId\":\""+player.PlayerId+"\"}":
                                    "{\"inputJson\":\"{}\"}";
                                var response=await api.PostAsync("https://cloud-code.services.api.unity.com/v1/projects/"+project+
                                    "/modules/EronyaAuthority/"+name,await player.AccessTokenAsync(cancel),
                                    "{\"params\":"+parameters+"}",16384,cancel);
                                var denied=response.Status==403 && OnlineAuthorityJson.Parse(response.Body,16384).Get("code").Integer()==56;
                                report.AppendLine(name+"="+response.Status+(denied?" denied-56":" unexpected"));
                            }
                            catch(Exception){report.AppendLine(name+"=inconclusive");}
                        }
                        using(var profiles=new OnlineCanonicalProfileClient(OnlineAuthorityRelease.Endpoint,player,catalogue,api))
                        {
                            try {await profiles.ReadProgressAsync(cancel);report.AppendLine("profile=200 verified");}
                            catch(OnlineCanonicalProfileFault e)
                            {
                                report.AppendLine("profile="+e.Status+(e.Code=="canonical_profile_migration_required"?" migration-required":" unverified"));
                            }
                        }
                    }
                }
                catch(Exception){report.AppendLine("inconclusive");}
                finally{System.IO.File.WriteAllText(result,report.ToString());}
            }
            catch(Exception){ /* Diagnostics must not disturb the player or log account data. */ }
        }
#endif

        void SetupOnline()
        {
#if ERONYA_BOT_BETA
            // Notices and the shared menu expect a room object even for local matches.
            online=gameObject.AddComponent<OnlineRoom>();online.Configure(Match);
#else
#if (UNITY_ANDROID && DEVELOPMENT_BUILD) || UNITY_EDITOR
            CheckExistingPlayerAccessForQa();
#endif
            online=gameObject.AddComponent<OnlineRoom>();online.Configure(Match);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            online.CanonicalEntryMarked+=mark=>UnityEngine.Debug.Log($"[EronyaDuel] {mark.Stage} {mark.Kind} {mark.ElapsedMilliseconds:F0}ms");
#endif
            online.ProfileAvatarProvider=()=>SelectedProfileAvatar;
#if !ERONYA_BOT_BETA
            online.ProfileNameProvider=()=>PlayerDisplayName("Jugador");
#endif
            online.AuthorityCatalogueHashProvider=OnlineAuthorityRelease.VerifyCatalogue;
            online.CanonicalProgressRefresher=online.RefreshCanonicalResult;
            online.CanonicalSessionFactory=async cancel=>
            {
                var catalogue=OnlineAuthorityRelease.CreateCatalogue(Match.Config);
                online.PrimeDuelLatency(refreshForTap:true);
                if(duelResumeTask!=null)await duelResumeTask;
                cancel.ThrowIfCancellationRequested();
                var identity=await Accounts.EronyaOnlineUgsSession.ResumeExistingAsync(cancel);
                if(identity==null)throw new Accounts.EronyaAccountException("online-authentication-required");
                cancel.ThrowIfCancellationRequested();
                var session=new OnlineCanonicalDuelSession(OnlineAuthorityRelease.Endpoint,identity,catalogue,OnlineAuthorityRelease.Protocol,OnlineAuthorityRelease.Rules)
                    {CombinedAdmission=true,NewAdmissionGuard=async()=>Updates.ContentUpdateClient.OnlineAvailable&&await ServiceEntryGuard.VerifyAsync()};
                session.AdoptReleaseProbe(online.TakeDuelLatency());
                return session;
            };
            online.LocalTeamValidator=IsLocalRoomTeamAvailable;
            online.LocalAbilitySnapshotProvider=ReadLocalRoomAbilityAccess;
            online.LocalMapSelector=id=>CardTableTheme.KnownMap(id)&&CanSelectTrophyBoard(CardTableTheme.FromMapId(id))?id:CardTableTheme.MapId(CurrentTrophyStageStyle);
            online.LocalTrophyProvider=ReadAutomaticDuelTrophies;
            online.MatchCompletedVerified+=RecordVerifiedTrophyMatch;online.ServerResultReceived+=ShowAuthoritativeMatchResult;
            online.Changed+=RefreshOnlineRoom;online.Failed+=HandleOnlineFailure;
#endif
        }
        RectTransform RoomModal(string name,string title,float y,float height,Action close)
        {
            CloseModal();joinPanel=null;keyboardShift=0;
            // The shared modal shield expands this image over the whole display.
            modal=Panel(CanvasRoot,name,new Rect(0,0,540,960),new Color(.015f,.025f,.055f,.8f));
            if (Match != null && Match.Phase == MatchPhase.Menu) LobbyModalFrost.Attach(modal);
            var box=BluePanel(modal,"Room panel",new Rect(24,y,492,height),new Color(.035f,.075f,.12f));
            DismissOnOutside(box,close);
            Label(box,title,new Rect(20,16,392,48),26,Color.white,FontStyle.Bold);
            GameButton(box,"×",new Rect(430,16,46,46),close,false,28,"UI_panel_cerrar");
            return box;
        }
        Button ModeCard(RectTransform parent,string name,string caption,string hero,Rect rect,Action action,bool primary)
        {
            var card=GameButton(parent,"",rect,action,primary);
            Portrait(card,hero,new Rect(18,14,104,104));
            Label(card,name,new Rect(144,27,rect.width-158,40),27,primary?ink:Color.white,FontStyle.Bold,TextAnchor.MiddleLeft);
            Label(card,caption,new Rect(144,72,rect.width-158,38),16,primary?ink:cyan,FontStyle.Normal,TextAnchor.MiddleLeft);
            return card.GetComponent<Button>();
        }
        public void ShowBattleModes()=>ShowLobbyBattleModes();
        void RenderComingSoon()
        {
            if(menuPage=="shop"){if(UsesCanonicalLobbyProfile)RenderCanonicalLobbyWallet();else RenderShopRoom();return;}
            RenderChallengeRoom();
        }
        public void OpenOnline()
        {
#if !ERONYA_BOT_BETA
            if(online.DuelPending){ShowAutomaticDuelSearch();return;}
            if(Match.IsOnline)return;
            if(online.Active){ShowWaitingRoom();return;}
            // Friend selection and Battle share one screen. Opening it never connects.
            friendlySubmitting=false;friendlyRoomAttempt=false;friendlyRoomError=null;
            if(errorNotice!=null)errorNotice.gameObject.SetActive(false);
            // Retiring another modal must not run its Duel cancellation callback.
            roomView=null;
            joinPanel=RoomModal("Online room","SALA DE AMIGOS",FriendlyRoomTop,FriendlyRoomHeight,CloseFriendlyEntry);
            roomView="join";
            var field=BluePanel(joinPanel,"Room code input",new Rect(20,88,452,66),paper);
            onlineInput=field.gameObject.AddComponent<InputField>();
            var text=Label(field,"",new Rect(16,4,420,58),32,ink,FontStyle.Bold);text.supportRichText=false;
            onlineInput.textComponent=text;onlineInput.placeholder=Label(field,"INTRODUCE EL CÓDIGO",new Rect(16,4,420,58),20,blueFrame);
            onlineInput.targetGraphic=field.GetComponent<Image>();onlineInput.characterLimit=6;
            onlineInput.contentType=InputField.ContentType.Custom;onlineInput.lineType=InputField.LineType.SingleLine;
            onlineInput.keyboardType=TouchScreenKeyboardType.ASCIICapable;onlineInput.shouldHideMobileInput=false;
            onlineInput.onValidateInput+=(value,index,c)=>{c=char.ToUpperInvariant(c);return c>='A'&&c<='Z'||c>='0'&&c<='9'?c:'\0';};
            onlineInput.onValueChanged.AddListener(value=>
            {string normalized=NormalizeRoomCode(value);if(value!=normalized)onlineInput.SetTextWithoutNotify(normalized);if(!online.Busy)friendlyRoomError=null;RefreshOnlineRoom();});
            GameButton(joinPanel,"PEGAR",new Rect(20,162,216,42),()=>{onlineInput.text=NormalizeRoomCode(GUIUtility.systemCopyBuffer);},false,18);
            GameButton(joinPanel,"COPIAR",new Rect(256,162,216,42),()=>GUIUtility.systemCopyBuffer=onlineInput.text,false,18);
            onlineJoin=GameButton(joinPanel,"UNIRSE",new Rect(20,220,216,64),()=>StartFriendlyEntry(false),true,23).GetComponent<Button>();
            onlineHost=GameButton(joinPanel,"CREAR SALA",new Rect(256,220,216,64),()=>StartFriendlyEntry(true),false,22).GetComponent<Button>();
            onlineStatus=Label(joinPanel,FriendlyRoomStatusText,new Rect(20,300,452,46),16,cyan);
            RefreshOnlineRoom();
#endif
        }
        public static string NormalizeRoomCode(string value)=>new string((value??"").ToUpperInvariant().Where(c=>c>='A'&&c<='Z'||c>='0'&&c<='9').Take(6).ToArray());
        public void ShowJoinRoom()=>OpenOnline();
        bool friendlySubmitting;
#if !ERONYA_BOT_BETA
        async void StartFriendlyEntry(bool host)
        {
            if(roomView!="join"||joinPanel==null||onlineInput==null||friendlySubmitting||
                online.DuelPending||online.Busy||online.Active)return;
            string code=NormalizeRoomCode(onlineInput.text);
            if(!host&&!OnlineRoom.ValidCode(code))return;
            onlineInput.DeactivateInputField();
            if(!PrepareCurrentDeckForMatch()){CloseModal();RenderPage();return;}
            var owner=joinPanel;
            // The app status check is asynchronous and runs before Relay becomes busy.
            friendlySubmitting=true;friendlyRoomAttempt=true;friendlyRoomError=null;RefreshOnlineRoom();
            try
            {
                if(host)await online.Host(chosen,chosenWhelps.ToArray());
                else await online.Join(code,chosen,chosenWhelps.ToArray());
            }
            finally
            {
                if(this!=null&&owner!=null&&ReferenceEquals(owner,joinPanel)&&roomView=="join")
                {friendlySubmitting=false;RefreshOnlineRoom();}
            }
        }
        void CloseFriendlyEntry()
        {
            bool abort=friendlySubmitting&&!online.DuelPending;
            roomView=null;friendlySubmitting=false;friendlyRoomAttempt=false;joinPanel=null;
            CloseModal();
            if(abort)online.Leave();
        }
#endif
        bool ShowFriendlyRoomError(string message)
        {
            if(!friendlyRoomAttempt||roomView!="join"||joinPanel==null||modal==null||modal.name!="Online room"||
                Match.IsOnline||online==null||!online.StatusIsError||message!=online.Status)return false;
            friendlyRoomError=GameText.Resolve(message);
            if(onlineInput!=null)onlineInput.DeactivateInputField();
            if(onlineStatus!=null){onlineStatus.text=friendlyRoomError;onlineStatus.color=gold;}
            return true;
        }
        void ShowWaitingRoom()
        {
            roomView="waiting";displayedOpponent=online.HasOpponent;
            var box=RoomModal("Online room","SALA DE AMIGOS",68,774,LeaveRoom);
            Label(box,"CÓDIGO DE LA SALA",new Rect(30,76,432,34),21,cyan,FontStyle.Bold);
            onlineCode=Label(box,online.Code,new Rect(50,118,274,58),43,Color.white,FontStyle.Bold);
            GameButton(box,"COPIAR",new Rect(334,123,128,48),()=>{GUIUtility.systemCopyBuffer=online.Code;},false,17);
            var left=BluePanel(box,"Local player",new Rect(30,234,168,192));RoomPlayerFigure(left,chosen,new Rect(14,8,140,146),true);
            var localName=Label(left,"",new Rect(8,152,152,32),19,Color.white,FontStyle.Bold);
            localName.text=LocalDisplayName;localName.supportRichText=false;
            Label(box,"VS",new Rect(198,278,96,64),42,gold,FontStyle.Bold);
            var right=BluePanel(box,"Other player",new Rect(294,234,168,192));
            if(online.HasOpponent)RoomPlayerFigure(right,online.OpponentMonster,new Rect(14,8,140,146),false);
            else Label(right,"?",new Rect(14,10,140,138),76,cyan,FontStyle.Bold);
            var rivalName=Label(right,online.HasOpponent?online.OpponentName:"ESPERANDO",new Rect(8,152,152,32),18,Color.white,FontStyle.Bold);rivalName.text=online.HasOpponent?online.OpponentName:GameText.Resolve("ESPERANDO");rivalName.supportRichText=false;rivalName.resizeTextForBestFit=true;rivalName.resizeTextMinSize=12;rivalName.resizeTextMaxSize=18;
            onlineStatus=Label(box,OnlineStatusText,new Rect(30,452,432,66),20,cyan);
            var team=chosenWhelps.ToArray();float step=432f/Mathf.Max(1,team.Length);
            for(int i=0;i<team.Length;i++)RoomPlayerFigure(box,team[i],new Rect(30+i*step,554,step,68),true);
            GameButton(box,"ABANDONAR",new Rect(20,676,216,64),LeaveRoom,false,21,"UI_cancelar");
            onlineStart=GameButton(box,online.IsHost?"INICIAR":"ESPERANDO",new Rect(256,676,216,64),online.StartRoom,true,23,"UI_confirmar").GetComponent<Button>();
            onlineStart.interactable=online.IsHost&&online.HasOpponent&&!online.Busy;
        }
        void LeaveRoom(){roomView=null;online.Leave();CloseModal();}
        void RefreshOnlineRoom()
        {
            ObserveDuelSounds();
            if(RefreshAutomaticDuel())return;
            if(Match.IsOnline){if(modal!=null&&(modal.name=="Online room"||modal.name=="Join room"))CloseModal();return;}
            if(modal==null||(modal.name!="Online room"&&modal.name!="Join room"))return;
            if(online.Active&&!online.Busy&&(roomView!="waiting"||displayedOpponent!=online.HasOpponent)){ShowWaitingRoom();return;}
            if(onlineStatus!=null)
            {
                onlineStatus.text=roomView=="join"?FriendlyRoomStatusText:OnlineStatusText;
                onlineStatus.color=roomView=="join"&&!string.IsNullOrEmpty(friendlyRoomError)?gold:cyan;
            }
            if(onlineCode!=null)onlineCode.text=online.Code;
            if(onlineStart!=null)onlineStart.interactable=online.IsHost&&online.HasOpponent&&!online.Busy;
            bool available=!friendlySubmitting&&!online.Busy&&!online.Active;
            if(onlineHost!=null)onlineHost.interactable=available;
            if(onlineJoin!=null)onlineJoin.interactable=available&&(roomView!="join"||onlineInput!=null&&OnlineRoom.ValidCode(onlineInput.text));
            if(onlineInput!=null)onlineInput.interactable=available;
        }
        void UpdateOnlineKeyboard()
        {
            if(joinPanel==null||onlineInput==null||roomView!="join")return;
            float covered=AndroidGameWindow.KeyboardPixels(Screen.height);
#if UNITY_ANDROID && !UNITY_EDITOR
            // Some keyboards supply only the navigation-bar inset during the first
            // frames of editing. Reserve the typing area until native geometry arrives.
            if(onlineInput.isFocused&&covered<Screen.height*.20f)covered=Screen.height*.48f;
#endif
            PositionFriendlyRoom(covered,Time.unscaledDeltaTime);
        }

        void PositionFriendlyRoom(float covered,float delta)
        {
            if(covered<=0&&keyboardShift==0)return;
            float desired=0;
            if(covered>0)
            {
                var parent=(RectTransform)joinPanel.parent;
                var safe=Screen.safeArea;
                var imeEdge=new Vector2(0,Mathf.Clamp(covered,0,Screen.height));
                RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,imeEdge,null,out var bottom);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,new Vector2(0,safe.yMax),null,out var top);
                float y=parent.rect.yMax-FriendlyRoomTop;
                float clearance=bottom.y-(y-FriendlyRoomHeight)+16;
                desired=Mathf.Clamp(clearance,0,Mathf.Max(0,top.y-y-12));
            }
            keyboardShift=Mathf.MoveTowards(keyboardShift,desired,delta*2000);
            joinPanel.anchoredPosition=new Vector2(24,keyboardShift-FriendlyRoomTop);
        }
    }
}
