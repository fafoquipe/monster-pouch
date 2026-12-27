using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Two-player casual sessions: canonical simulation on both peers, validated
    // private preparation journals, host round barriers and round-end checksums.
    // This is not a trusted dedicated server or a ranked anti-cheat service.
    public sealed partial class OnlineRoom : MonoBehaviour
    {
        const string Channel="monster-pouch.room.v1", Protocol=OnlineAuthorityRelease.Protocol;
        const int MaxBytes=60000;
        [Serializable] sealed class Packet
        {
            public string kind, protocol, balance, monster, digest, map, matchId, musicSeat, preparationProtocol, nonce;
            public string[] whelps;
            public AbilityAccessData abilityAccess;
            public int skinSchema;
            public FriendlyCharacterSkinChoice[] characterSkins;
            public int seed, round, revision, peerRevision, lockId;
            public bool ready;
            public string playerName,profileAvatar;
            public PreparationCommand[] commands;
            public PreparationShadowPosition[] positions;
        }
        // Runtime timing/occupancy rules are not part of MatchConfig: peers
        // must agree on the protocol as well as the catalogue balance.
        internal static bool AcceptsConnectionVersion(byte[] payload,string expectedBalance)=>
            payload!=null&&Encoding.UTF8.GetString(payload)==Protocol+":"+expectedBalance;
        internal static bool AcceptsPreparationProtocol(string value)=>value==OnlinePreparationCommit.Version;
        internal static bool StaleRoundEnvelope(string kind,string currentMatch,int currentRound,string messageMatch,int messageRound)
        {
            switch(kind){case "ready":case "lock":case "unlock":case "locked":case "commit":case "reveal":case "start":case "result":case "next":
                return currentMatch!=messageMatch||currentRound!=messageRound;default:return false;}
        }
        public string Code { get; private set; }="";
        public string Status { get; private set; }="Crea una sala o escribe el código de tu amigo.";
        public bool Busy { get; private set; }
        public int LastVerifiedRound { get; private set; }
        public string LastVerifiedDigest { get; private set; }
        public bool Active => authority!=null||manager!=null;
        public bool IsHost=>authority?.Last!=null?authority.Last.LocalSeat==0:manager!=null&&manager.IsHost;
        public bool HasOpponent=>authorityReplay!=null||opponent!=null;
        public string OpponentMonster=>authorityReplay!=null?(admitted.LocalSeat==0?authorityReplay.Red.Monster:authorityReplay.Blue.Monster):opponent?.monster;
        public string OpponentName=>DisplayName(authorityReservation!=null?authorityReservation.RivalName:opponent?.playerName,"");
        internal Func<string> ProfileAvatarProvider;
        string friendlyProfileAvatar;
        internal string OpponentProfileAvatar=>LobbyAvatarSelection.PublicIcon(
            authorityReservation!=null?authorityReservation.RivalProfileAvatar:opponent?.profileAvatar);
        public static string DisplayName(string value,string fallback="Jugador")
        {
            if(string.IsNullOrWhiteSpace(value))return fallback;
            var clean=new StringBuilder(40);
            foreach(char c in value.Trim())if(!char.IsControl(c))clean.Append(c);
            string text=clean.ToString();
            if(text.Length==0)return fallback;
            // Respect complete Unicode text elements, including combining marks and emoji.
            int[] elements=System.Globalization.StringInfo.ParseCombiningCharacters(text);
            return elements.Length>20?text.Substring(0,elements[20]):text;
        }
        internal Func<string> ProfileNameProvider;
        string LocalName=>DisplayName(ProfileNameProvider?.Invoke()??PlayerPrefs.GetString("monster-pouch.player-name","Jugador"));
        Packet opponent;
        OnlinePeerBudget peerBudget=new OnlinePeerBudget();
        bool lockPending, localCommitSent;
        OnlinePreparationCommit preparationCommit;
        int readyRevision,peerReadyRevision,lockId;
        public event Action Changed, Failed;
        public event Action<VerifiedOnlineMatchResult> MatchCompletedVerified;
        public event Action<string,bool> ErrorReported;
        public bool StatusIsError { get; private set; }
        // Device-local entry validation only; remote ownership is not trusted or
        // inferred by this casual room. The UI supplies the guest inventory rule.
        public Func<string,IEnumerable<string>,bool> LocalTeamValidator { get; set; }
        public Func<AbilityAccessSnapshot> LocalAbilitySnapshotProvider { get; set; }
        public Func<string,string> LocalMapSelector { get; set; }
        AbilityAccessSnapshot localAbilityAccess = AbilityAccessSnapshot.Unrestricted;
        MatchController match;
        NetworkManager manager;
        GameObject networkObject;
        string monster, balance, peerDigest, localDigest, selectedMap;
        string sharedMatchId, publishedMatchId;
        string[] whelps;
        ulong peer;
        int generation;
        bool closing, peerConnected, revealSent, peerRevealed, startSent, oldBackground;
        float deadline, heartbeatAt;

        public void Configure(MatchController owner)
        {
            match=owner;match.OnlineReadyRequested+=Ready;match.OnlineRoundFinished+=RoundFinished;match.OnlineExited+=Leave;match.AuthorityCommandProposed+=ProposeAuthorityCommand;
        }
        public Task Host(string selectedMonster,string[] selectedWhelps)=>ConnectManual(true,"",selectedMonster,selectedWhelps);
        public Task Join(string code,string selectedMonster,string[] selectedWhelps)=>ConnectManual(false,code,selectedMonster,selectedWhelps);
        Task ConnectManual(bool host,string code,string selectedMonster,string[] selectedWhelps)
        {
            if(DuelPending)return Task.CompletedTask;
            Mode=OnlineRoomMode.CasualBeta;
            AutomaticDuel=false;DuelState=AutomaticDuelState.Idle;
            return Connect(host,code,selectedMonster,selectedWhelps);
        }
        public static bool ValidCode(string code)
        {
            if(string.IsNullOrWhiteSpace(code)||code.Trim().Length!=6)return false;
            foreach(char c in code.Trim().ToUpperInvariant())if(c<'A'||c>'Z')if(c<'0'||c>'9')return false;
            return true;
        }
        async Task Connect(bool host,string code,string selectedMonster,string[] selectedWhelps,string duelTicket=null)
        {
            if(Busy||Active)return;
            int serviceGeneration=generation;
            if(!await ServiceEntryGuard.VerifyAsync())return;
            if(destroyed||serviceGeneration!=generation||Busy||Active||match==null||match.Phase!=MatchPhase.Menu||duelTicket==null&&DuelPending)return;
            if(!Updates.ContentUpdateClient.OnlineAvailable)
            {Updates.ContentUpdateOverlay.Show();SetErrorStatus(Updates.ContentUpdateClient.Message,false);return;}
            if(LocalTeamValidator!=null&&!LocalTeamValidator(selectedMonster,selectedWhelps))
            {SetErrorStatus("Actualiza el Brief con tus Whelps disponibles antes de entrar.",false);return;}
            try
            {
                localAbilityAccess = ValidatedOnlineAbilityAccess();
            }
            catch (Exception error)
            {
                Debug.LogWarning("Online ability access unavailable: " + error.GetType().Name);
                SetErrorStatus("No se pudo leer tu colección. Inténtalo de nuevo.",false); return;
            }
            if(!host&&!ValidCode(code)){SetErrorStatus("El código debe tener 6 letras o números.",false);return;}
            if(string.IsNullOrWhiteSpace(Application.cloudProjectId))
            {SetErrorStatus("Las salas todavía no están habilitadas en esta versión.",false);return;}
            int attempt=++generation;LastVerifiedRound=0;LastVerifiedDigest=null;sharedMatchId=publishedMatchId=null;Busy=true;SetStatus("Conectando…");
            monster=selectedMonster;whelps=(string[])selectedWhelps.Clone();selectedMap=CardTableTheme.MapId(CardTableTheme.Current);
            if(LocalMapSelector!=null)selectedMap=LocalMapSelector(selectedMap);
            if(!MatchController.ValidOnlineMap(selectedMap)){Busy=false;SetErrorStatus("No se pudo seleccionar tu tablero.",false);return;}
            balance=ConnectionBalance();
            string connectionPhase="services.initialize";
            try
            {
                friendlyProfileAvatar=LobbyAvatarSelection.PublicIcon(ProfileAvatarProvider?.Invoke());
                CaptureFriendlySkins();
                await UnityServices.InitializeAsync();if(attempt!=generation)return;
                connectionPhase="authentication.sign-in";
                if (Accounts.EronyaGoogleSelection.AccountDirectory != null)
                    await Accounts.EronyaGoogleUgsIdentity.EnsureRecoveredIdentityAsync(new Accounts.EronyaGooglePlayGames(true),
                        Accounts.EronyaGoogleSelection.ExpectedUgsPlayerId, Accounts.EronyaGoogleSelection.AuthenticationProfile);
                if(attempt!=generation)return;
                if(!AuthenticationService.Instance.IsSignedIn)await AuthenticationService.Instance.SignInAnonymouslyAsync();
                if(attempt!=generation)return;
                networkObject=new GameObject("Monster Pouch online connection");
                var transport=networkObject.AddComponent<UnityTransport>();transport.MaxPayloadSize=MaxBytes+1024;
                manager=networkObject.AddComponent<NetworkManager>();
                manager.NetworkConfig=new NetworkConfig{NetworkTransport=transport,EnableSceneManagement=false,ConnectionApproval=true};
                string connectionVersion=Protocol+":"+balance+(duelTicket==null?"":":"+duelTicket);
                manager.NetworkConfig.ConnectionData=Encoding.UTF8.GetBytes(connectionVersion);
                manager.ConnectionApprovalCallback=(request,response)=>
                {
                    bool valid=request.ClientNetworkId==NetworkManager.ServerClientId||
                        !peerConnected&&request.Payload!=null&&Encoding.UTF8.GetString(request.Payload)==connectionVersion;
                    response.Approved=valid;response.CreatePlayerObject=false;response.Pending=false;
                    if(!valid)response.Reason="La sala está llena o las versiones y el balance no coinciden.";
                };
                manager.OnClientConnectedCallback+=Connected;
                manager.OnClientDisconnectCallback+=Disconnected;
                manager.OnTransportFailure+=TransportFailed;
                oldBackground=Application.runInBackground;Application.runInBackground=true;
                if(host)
                {
                    connectionPhase="relay.allocate";
                    var allocation=await RelayService.Instance.CreateAllocationAsync(1);
                    if(attempt!=generation)return;
                    transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation,"dtls"));
                    connectionPhase="relay.join-code";
                    string roomCode=await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                    if(attempt!=generation)return;
                    connectionPhase="transport.start-host";
                    if(!manager.StartHost())throw new InvalidOperationException("No se pudo crear la sala.");
                    Code=roomCode;Register();deadline=0;SetStatus("Sala creada. Comparte el código con tu amigo.");
                }
                else
                {
                    connectionPhase="relay.join";
                    var allocation=await RelayService.Instance.JoinAllocationAsync(code.Trim().ToUpperInvariant());
                    if(attempt!=generation)return;
                    transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation,"dtls"));
                    connectionPhase="transport.start-client";
                    if(!manager.StartClient())throw new InvalidOperationException("No se pudo conectar.");
                    Code=code.Trim().ToUpperInvariant();Register();deadline=Time.realtimeSinceStartup+30;
                    SetStatus("Entrando a la sala…");
                }
            }
            catch(Exception error)
            {
                if(attempt==generation)
                {
                    if(duelTicket!=null){error.Data["duel.phase"]=connectionPhase;duelConnectionError=error;Debug.LogWarning("[Duel] connection-failed "+SafeDuelFailure(error,DuelPhase));}
                    else Debug.LogWarning("Online room connection: "+error.GetType().Name);
                    if(duelTicket==null&&connectionPhase=="relay.join"&&error is RelayServiceException relay&&
                        (relay.Reason==RelayExceptionReason.JoinCodeNotFound||relay.Reason==RelayExceptionReason.AllocationNotFound||
                         relay.Reason==RelayExceptionReason.Gone))
                        Fail(OnlineMatchAdmission.Text("Ese código no existe o ha caducado.","That code is invalid or has expired."));
                    else if(duelTicket==null&&host)
                        Fail(OnlineMatchAdmission.Text("No se pudo crear la sala. Revisa tu conexión.","Could not create the room. Check your connection."));
                    else Fail(OnlineMatchAdmission.Text("No se pudo entrar. Revisa el código y tu conexión.","Could not join. Check your code and connection."));
                }
            }
            finally{if(attempt==generation){Busy=false;Changed?.Invoke();}}
        }
        void Register()=>manager.CustomMessagingManager.RegisterNamedMessageHandler(Channel,Receive);
        void Connected(ulong id)
        {
            if(manager.IsHost)
            {
                if(id==NetworkManager.ServerClientId)return;
                if(peerConnected){manager.DisconnectClient(id);return;}
                peer=id;peerConnected=true;deadline=Time.realtimeSinceStartup+30;
            }
            else
            {
                peer=NetworkManager.ServerClientId;peerConnected=true;
                Send(new Packet{kind="hello",protocol=Protocol,preparationProtocol=OnlinePreparationCommit.Version,balance=balance,monster=monster,whelps=whelps,map=selectedMap,playerName=LocalName,profileAvatar=friendlyProfileAvatar,abilityAccess=localAbilityAccess.ToData(),skinSchema=FriendlySkinSchema,characterSkins=FriendlySkinWire()});
            }
            peerBudget=new OnlinePeerBudget();
            ResetShadowTransport();
        }
        void Send(Packet packet)
        {
            if(manager==null||!peerConnected)return;
            byte[] bytes=Encoding.UTF8.GetBytes(JsonUtility.ToJson(packet));
            if(bytes.Length>MaxBytes)throw new InvalidOperationException("Mensaje demasiado grande.");
            using(var writer=new FastBufferWriter(bytes.Length+4,Allocator.Temp))
            {
                writer.WriteValueSafe(bytes.Length);writer.WriteBytesSafe(bytes);
                manager.CustomMessagingManager.SendNamedMessage(Channel,peer,writer,NetworkDelivery.ReliableFragmentedSequenced);
            }
        }
        void Receive(ulong sender,FastBufferReader reader)
        {
            if(closing||manager==null||sender!=peer||!peerConnected)return;
            try
            {
                if(reader.Length<4||reader.Length>MaxBytes+4)throw new InvalidOperationException();
                if(!peerBudget.TryConsume(reader.Length,Time.realtimeSinceStartup))throw new InvalidOperationException("peer_receive_budget_exceeded");
                reader.ReadValueSafe(out int count);
                if(count<=0||count>MaxBytes||reader.Length-reader.Position!=count)throw new InvalidOperationException();
                var bytes=new byte[count];reader.ReadBytesSafe(ref bytes,count);
                var p=JsonUtility.FromJson<Packet>(new UTF8Encoding(false,true).GetString(bytes));
                if(p==null)throw new InvalidOperationException();
                if(p.kind=="ping")return;
                if(TryQueueCasualPacket(p,count)||TryQueueAdmissionPacket(p,count))return;
                if(TryQueueRoundTransitionPacket(p,count))return;
                FlushRoundTransitionPackets();
                ProcessPacket(p);
            }
            catch(Exception error)
            {
                Debug.LogWarning("Online protocol rejected: "+error.GetType().Name);
                Fail("La partida no se pudo sincronizar. Vuelve a crear la sala.");
            }
        }
        void ProcessPacket(Packet p)
        {
                if(authority!=null)return; // Peer gameplay never controls authoritative play.
                if(ProcessCasualPacket(p))return;
                // Retired round/room packets are inert; they cannot close a later duel.
                if(match.IsOnline&&StaleRoundEnvelope(p.kind,sharedMatchId,match.Round,p.matchId,p.round))return;
                if((p.kind=="commit"||p.kind=="reveal"||p.kind=="start"||p.kind=="unlock"||p.kind=="locked")&&p.lockId<lockId)return;
                if(p.kind=="lock"&&p.lockId<=lockId||p.kind=="locked"&&!lockPending)return;
                if(p.kind=="ready"&&p.revision<=peerReadyRevision)return;
                if(p.kind=="reveal"&&peerRevealed||p.kind=="start"&&startSent)return;
                if(p.kind=="commit"&&match.Phase!=MatchPhase.Preparation)return;
                if(p.kind=="result"&&peerDigest!=null&&p.digest==peerDigest)return;
                switch(p.kind)
                {
                    case "hello":
                        Require(manager.IsHost&&!match.IsOnline&&p.protocol==Protocol&&p.balance==balance&&AcceptsPreparationProtocol(p.preparationProtocol));
                        Require(opponent==null);ValidateTeam(p);AcceptFriendlySkins(p);opponent=p;deadline=0;
                        Send(new Packet{kind="lobby",protocol=Protocol,preparationProtocol=OnlinePreparationCommit.Version,balance=balance,monster=monster,whelps=whelps,map=selectedMap,playerName=LocalName,profileAvatar=friendlyProfileAvatar,abilityAccess=localAbilityAccess.ToData(),skinSchema=FriendlySkinSchema,characterSkins=FriendlySkinWire()});
                        SetStatus("Tu rival está aquí. Pulsa Iniciar cuando estén preparados.");break;
                    case "lobby":
                        Require(!manager.IsHost&&!match.IsOnline&&opponent==null&&p.protocol==Protocol&&p.balance==balance&&AcceptsPreparationProtocol(p.preparationProtocol));
                        ValidateTeam(p);AcceptFriendlySkins(p);opponent=p;deadline=0;SetStatus("Esperando a que el anfitrión inicie la partida.");break;
                    case "admission":
                        Require(Mode==OnlineRoomMode.Authoritative&&!manager.IsHost&&!match.IsOnline&&p.protocol==Protocol&&p.balance==balance&&AcceptsPreparationProtocol(p.preparationProtocol));
                        _=BeginMatchAdmission(false);break;
                    case "welcome":
                        ReceiveAdmissionWelcome(p);break;
                    case "preparation-shadows":
                        // Ignore legacy live-placement packets. Only the already revealed
                        // previous formation may be presented during preparation.
                        break;
                    case "ready":
                        Require(match.IsOnline&&p.matchId==sharedMatchId&&p.round==match.Round&&match.Phase==MatchPhase.Preparation&&p.revision>peerReadyRevision&&!revealSent);
                        peerReadyRevision=p.revision;match.SetOpponentReady(p.ready);
                        if(manager.IsHost&&lockPending)
                        {
                            lockPending=false;deadline=0;ClearPreparationCommit();match.LockPreparation(false);
                            Send(new Packet{kind="unlock",matchId=sharedMatchId,round=match.Round,lockId=lockId});
                        }
                        TryReveal();break;
                    case "lock":
                        Require(!manager.IsHost&&match.IsOnline&&p.matchId==sharedMatchId&&p.round==match.Round&&match.Phase==MatchPhase.Preparation&&!revealSent);
                        if(p.lockId<=lockId)break; // A delayed lock cannot replace the current barrier.
                        Require(preparationCommit==null);
                        lockId=p.lockId;
                        bool accept=match.OnlineReady&&match.OpponentReady&&p.peerRevision==readyRevision&&p.revision==peerReadyRevision;
                        if(accept)
                        {
                            match.LockPreparation(true);BeginPreparationCommit();deadline=Time.realtimeSinceStartup+20;
                        }
                        Send(new Packet{kind="locked",matchId=sharedMatchId,round=match.Round,ready=accept,lockId=lockId,revision=readyRevision,peerRevision=peerReadyRevision});
                        if(accept)SendPreparationCommit();
                        break;
                    case "unlock":
                        Require(!manager.IsHost&&match.IsOnline&&p.matchId==sharedMatchId&&p.round==match.Round&&!revealSent);
                        if(p.lockId!=lockId)break;
                        ClearPreparationCommit();deadline=0;match.LockPreparation(false);break;
                    case "locked":
                        Require(manager.IsHost&&match.IsOnline&&p.matchId==sharedMatchId&&p.round==match.Round&&!revealSent);
                        if(!lockPending||p.lockId!=lockId)break;
                        lockPending=false;
                        if(!p.ready||p.revision!=peerReadyRevision||p.peerRevision!=readyRevision)
                        {
                            ClearPreparationCommit();match.LockPreparation(false);
                            Send(new Packet{kind="unlock",matchId=sharedMatchId,round=match.Round,lockId=lockId});deadline=0;break;
                        }
                        Require(preparationCommit!=null&&match.PreparationLocked);
                        SendPreparationCommit();break;
                    case "commit":
                        RequirePreparationEnvelope(p);
                        Require(preparationCommit!=null&&localCommitSent&&match.PreparationLocked);
                        preparationCommit.AcceptCommit(p.digest,Time.realtimeSinceStartup);
                        TryCommittedReveal();break;
                    case "reveal":
                        RequirePreparationEnvelope(p);
                        Require(preparationCommit!=null&&revealSent&&!peerRevealed&&match.PreparationLocked);
                        preparationCommit.VerifyPeer(p.nonce,p.commands,Time.realtimeSinceStartup);
                        Require(match.RevealOpponent(p.commands,p.round));peerRevealed=true;
                        if(manager.IsHost)
                        {
                            Require(preparationCommit.CanStart);
                            Send(new Packet{kind="start",matchId=sharedMatchId,round=match.Round,lockId=lockId,revision=readyRevision,peerRevision=peerReadyRevision});startSent=true;
                            Require(match.StartOnlineCombat(match.Round));deadline=0;
                        }
                        break;
                    case "start":
                        RequirePreparationEnvelope(p);
                        Require(!manager.IsHost&&!startSent&&peerRevealed&&revealSent&&preparationCommit!=null&&preparationCommit.CanStart);
                        preparationCommit.CheckTime(Time.realtimeSinceStartup);startSent=true;
                        Require(match.StartOnlineCombat(p.round));deadline=0;break;
                    case "result":
                        Require(match.IsOnline&&p.matchId==sharedMatchId&&p.round==match.Round&&peerDigest==null&&ValidResultDigest(p.digest));
                        peerDigest=p.digest;CompareResults();break;
                    case "next":
                        Require(!manager.IsHost&&localDigest!=null&&peerDigest==localDigest&&p.round==match.Round);
                        Require(p.matchId==sharedMatchId && match.NextOnlineRound(p.round,p.musicSeat));ResetRound();break;
                    default:throw new InvalidOperationException("Mensaje desconocido.");
                }
        }
        internal static bool AcceptsOnlineAbilityAccess(MatchConfig config,AbilityAccessData data)
        {
            try{return !AbilityAccessSnapshot.FromData(config,data).IsUnrestricted;}
            catch(ArgumentException){return false;}
        }
        AbilityAccessSnapshot ValidatedOnlineAbilityAccess()
        {
            var access=LocalAbilitySnapshotProvider?.Invoke();
            if(access==null||!AcceptsOnlineAbilityAccess(match.Config,access.ToData()))throw new InvalidOperationException("restricted_casual_access_required");
            return access;
        }
        void ValidateTeam(Packet p)
        {
            Require(MatchController.ValidOnlineMap(p.map));
            Require(AcceptsOnlineAbilityAccess(match.Config,p.abilityAccess));
            Require(p.playerName==null||PlazaWire.Plain(p.playerName,1,20));
            Require(p.monster!=null&&p.monster.Length<=64&&p.whelps!=null&&p.whelps.Length<=MatchConfig.MaxWhelpTypes);
            Require(match.Config.Get(p.monster)?.IsMonster==true&&match.Config.TryResolveWhelpSelection(p.whelps,out _,out _));
            ValidateFriendlySkins(p);
        }
        static bool SameTeam(Packet first,Packet second)
        {
            if(first.monster!=second.monster||first.map!=second.map||first.whelps.Length!=second.whelps.Length||
                JsonUtility.ToJson(first.abilityAccess)!=JsonUtility.ToJson(second.abilityAccess))return false;
            for(int i=0;i<first.whelps.Length;i++)if(first.whelps[i]!=second.whelps[i])return false;
            return true;
        }
        static void Require(bool condition){if(!condition)throw new InvalidOperationException("Estado o decisión no válidos.");}
        void Started(){Busy=false;deadline=0;lockId=0;ResetRound();SetStatus("Conectado. Prepara tu equipo.");if(AutomaticDuel)Debug.Log("[Duel] matched match="+sharedMatchId+" seed="+SharedMatchSeed+" side="+match.LocalSide);}
        void ResetRound(){ResetShadowTransport();ClearPreparationCommit();peerDigest=localDigest=null;peerRevealed=revealSent=startSent=lockPending=false;readyRevision=peerReadyRevision=0;deadline=0;}
        void Ready()
        {
            if(authority!=null)
            {
                authoritySealRequested=match.OnlineReady;authorityWithdrawRequested=!match.OnlineReady;
                // Keep preparation and Ready blocked until the exact server reply.
                match.SetAuthorityCommandPending(true);WakeCommandLoop();return;
            }
            try {Send(new Packet{kind="ready",matchId=sharedMatchId,round=match.Round,ready=match.OnlineReady,revision=++readyRevision});TryReveal();}
            catch(Exception){Fail("No se pudo confirmar la preparación. Vuelve a crear la sala.");}
        }
        void ClearPreparationCommit(){preparationCommit=null;localCommitSent=false;}
        void BeginPreparationCommit()
        {
            Require(preparationCommit==null);
            preparationCommit=new OnlinePreparationCommit(sharedMatchId,Protocol+":"+balance,SharedMatchSeed,match.Round,lockId,
                IsHost?readyRevision:peerReadyRevision,IsHost?peerReadyRevision:readyRevision,IsHost,match.PreparationCommands,Time.realtimeSinceStartup);
        }
        void SendPreparationCommit()
        {
            Require(preparationCommit!=null&&!localCommitSent);localCommitSent=true;
            Send(new Packet{kind="commit",matchId=sharedMatchId,round=match.Round,lockId=lockId,revision=readyRevision,peerRevision=peerReadyRevision,digest=preparationCommit.Digest});
            TryCommittedReveal();
        }
        void TryCommittedReveal()
        {
            if(preparationCommit==null||!localCommitSent||!preparationCommit.HasPeerCommit||revealSent)return;
            var commands=preparationCommit.Reveal(Time.realtimeSinceStartup,out string nonce);revealSent=true;
            Send(new Packet{kind="reveal",matchId=sharedMatchId,round=match.Round,lockId=lockId,revision=readyRevision,peerRevision=peerReadyRevision,commands=commands,nonce=nonce});
        }
        void RequirePreparationEnvelope(Packet p)
        {
            Require(match.IsOnline&&match.Phase==MatchPhase.Preparation&&p.matchId==sharedMatchId&&p.round==match.Round&&
                p.lockId==lockId&&p.revision==peerReadyRevision&&p.peerRevision==readyRevision&&preparationCommit!=null&&
                preparationCommit.AcceptsEnvelope(p.matchId,p.round,p.lockId,p.revision,p.peerRevision));
        }
        void TryReveal()
        {
            if(manager==null||!manager.IsHost||!match.OnlineReady||!match.OpponentReady||revealSent||lockPending||preparationCommit!=null)return;
            lockPending=true;match.LockPreparation(true);++lockId;BeginPreparationCommit();deadline=Time.realtimeSinceStartup+20;
            Send(new Packet{kind="lock",matchId=sharedMatchId,round=match.Round,lockId=lockId,revision=readyRevision,peerRevision=peerReadyRevision});
        }
        public async void StartRoom()=>await StartRoomAsync();
        async Task StartRoomAsync(CancellationToken cancel=default)
        {
            cancel.ThrowIfCancellationRequested();
            if(Mode==OnlineRoomMode.CasualBeta)
            {
                int serviceGeneration=generation;
                bool permitted=await ServiceEntryGuard.VerifyAsync();
                cancel.ThrowIfCancellationRequested();
                if(!permitted||destroyed||serviceGeneration!=generation)return;
                BeginCasualRoom();
            }
            else await BeginMatchAdmission(true,cancel);
        }
        void StartAdmittedRoom() { /* Canonical view commits after authority WSS ACK. */ }
        void RoundFinished()
        {
            if(authority!=null){authorityNextRefresh=0;return;}
            localDigest=match.OnlineDigest();Send(new Packet{kind="result",matchId=sharedMatchId,round=match.Round,digest=localDigest});
            deadline=Time.realtimeSinceStartup+60;CompareResults();
        }
        static bool ValidResultDigest(string value)
        {
            if(value==null||value.Length!=64)return false;
            foreach(char c in value)if(!(c>='0'&&c<='9'||c>='A'&&c<='F'||c>='a'&&c<='f'))return false;
            return true;
        }
        void CompareResults()
        {
            if(Mode!=OnlineRoomMode.CasualBeta)return;
            if(localDigest==null||peerDigest==null||!ValidResultDigest(localDigest)||!ValidResultDigest(peerDigest))return;
            if(localDigest!=peerDigest){Fail("Los resultados no coinciden. La partida se ha detenido.");return;}
            LastVerifiedRound=match.Round;LastVerifiedDigest=localDigest;deadline=0;
            // Both peers agree on the final BO5. This confirms local simulation,
            // not server authority; no partial rounds or disconnects are scored.
            bool finalScore=match.PlayerWins==3&&match.BotWins>=0&&match.BotWins<3||
                match.BotWins==3&&match.PlayerWins>=0&&match.PlayerWins<3;
            if(!match.IsOnline||match.IsTraining||match.Phase!=MatchPhase.MatchResult||match.WinsToWin!=3||
                !finalScore||!Guid.TryParseExact(sharedMatchId,"N",out _)||string.IsNullOrWhiteSpace(match.SessionId)||
                localDigest.Length!=64||publishedMatchId==sharedMatchId)return;
            publishedMatchId=sharedMatchId;
            if(Mode==OnlineRoomMode.CasualBeta)return; // Peer agreement never authorizes progression.
            MatchCompletedVerified?.Invoke(new VerifiedOnlineMatchResult{
                MatchId=sharedMatchId,LocalSessionId=match.SessionId,
                OpponentId="online-peer:"+sharedMatchId+":"+(match.LocalSide==BoardSide.Blue?"red":"blue"),
                PlayerWins=match.PlayerWins,OpponentWins=match.BotWins,Digest=localDigest});
        }
        NetworkReachability canonicalEntryNetwork;
        void Update()
        {
            var network=Application.internetReachability;
            if(network!=canonicalEntryNetwork){canonicalEntryNetwork=network;InvalidateCanonicalEntryPreparation();}
            if(authority!=null){if(!AwaitingResultDismissal)TickAuthorityView();return;}
            if(manager==null||closing)return;
            if(!TickRoundTransition())return;
            TickPreparationShadows();
            if(deadline>0&&Time.realtimeSinceStartup>deadline){Fail("El rival no respondió. Intenta entrar otra vez.");return;}
            if(peerConnected&&Time.realtimeSinceStartup>heartbeatAt){heartbeatAt=Time.realtimeSinceStartup+3;Send(new Packet{kind="ping"});}
            TryAdvanceCompletedRound(manager.IsHost);
        }
        bool TryAdvanceCompletedRound(bool isHost)
        {
            if(!isHost||!match.IsOnline||match.RoundTransitionPending||localDigest==null||localDigest!=peerDigest||
               match.Phase!=MatchPhase.RoundResult||match.RoundResultElapsed<match.RoundTransitionDuration)return false;
            int round=match.Round;
            string musicSeat=match.NextMusicSeat;
            Send(new Packet{kind="next",matchId=sharedMatchId,round=round,musicSeat=musicSeat});
            if(!match.NextOnlineRound(round,musicSeat)){Fail("No se pudo iniciar la siguiente ronda.");return false;}
            ResetRound();return true;
        }
        void SetStatus(string text){StatusIsError=false;Status=text;if(!destroyed)Changed?.Invoke();}
        void SetErrorStatus(string text,bool connection){StatusIsError=true;Status=text;if(!destroyed){Changed?.Invoke();ErrorReported?.Invoke(text,connection);}}
        void Disconnected(ulong id){if(!closing&&peerConnected&&(id==peer||manager!=null&&!manager.IsHost))Fail("Se perdió la conexión con el rival.");}
        void TransportFailed(){if(closing)return;if(authority!=null){StopLocalAuthorityPresence();return;}Fail("Se perdió la conexión. Comprueba tu acceso a Internet.");}
        void Fail(string message)
        {
            if(AwaitServerAfterConnectionFailure())return;
            if(DuelPending&&!match.IsOnline){duelConnectionFailed=true;DisconnectRoom();return;}
            bool casual=Mode==OnlineRoomMode.CasualBeta&&match!=null&&match.IsOnline;
            Leave();SetErrorStatus(casual?OnlineMatchAdmission.Text("La partida beta se interrumpió. Sin cambios en copas ni premios.","The beta match was interrupted. No cups or rewards changed."):message,true);Failed?.Invoke();
        }
        public void Leave()
        {
            if(!destroyed&&CanonicalDuelSelected&&DuelState!=AutomaticDuelState.Matched&&(canonicalDuel!=null||CanonicalDuelPending))
            {CancelCanonicalDuel();return;}
            CancelAutomaticDuel();
            DisconnectRoom();
        }
        void DisconnectRoom()
        {
            if(closing)return;closing=true;ClearRoundTransitionPackets();CancelCasualRoom();CancelMatchAdmission();++generation;Busy=false;
            if(manager!=null)
            {
                manager.OnClientConnectedCallback-=Connected;manager.OnClientDisconnectCallback-=Disconnected;
                manager.OnTransportFailure-=TransportFailed;
                manager.Shutdown(true);
                // Transport must remain alive until Netcode finishes its shutdown tick.
                networkObject.AddComponent<OnlineConnectionCleanup>().Manager=manager;
                Application.runInBackground=oldBackground;
            }
            manager=null;networkObject=null;Code="";peerConnected=false;opponent=null;friendlyProfileAvatar=null;ClearFriendlySkins();ResetRound();
            if(match!=null&&match.IsOnline)match.Menu();
            closing=false;SetStatus("Crea una sala o escribe el código de tu amigo.");
        }
        void OnApplicationPause(bool paused)
        {
            applicationSuspended=paused;
            if(AwaitingResultDismissal)return;
            InvalidateCanonicalEntryPreparation();
            if(authority!=null){if(paused){awaitingAuthority=true;authority.Suspend();if(match.AuthorityControlled)match.SetAuthorityAvailability(true,false,match.OnlinePhaseTicks);}if(paused)MatchEntryLoadingScreen.Show(OnlineMatchAdmission.Text("Revalidando la conexión con el servidor…","Rechecking the connection to the server…"));return;}
            if(paused&&DuelPending){Leave();return;}
            if(paused&&(Active||Busy))Fail("Se cerró la sala al salir del juego. Puedes volver a crearla.");
        }
        void OnDestroy()
        {
            destroyed=true;
            DisposeCanonicalDuel();
            if(match!=null){match.OnlineReadyRequested-=Ready;match.OnlineRoundFinished-=RoundFinished;match.OnlineExited-=Leave;match.AuthorityCommandProposed-=ProposeAuthorityCommand;}
            Leave();
        }
    }

    sealed class OnlineConnectionCleanup : MonoBehaviour
    {
        public NetworkManager Manager;
        void LateUpdate()
        {
            if(Manager==null||!Manager.IsListening&&!Manager.ShutdownInProgress)Destroy(gameObject);
        }
    }
}
