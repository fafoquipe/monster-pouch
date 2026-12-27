using System;
using System.Linq;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local.Boards;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        ProgressionRoadScreen progressionRoad;
        // Use the same chapter and step artwork for both profiles. Only the
        // owning service may certify a claim. The local ledger is never consulted
        // when displaying another identity's progress.
        ProgressionRoadState CanonicalRoadPresentation(long current,long highest,
            System.Collections.Generic.IReadOnlyList<string> characterIds)
        {
            var owned=new System.Collections.Generic.HashSet<string>(characterIds,StringComparer.Ordinal);
            var catalogue=new GuestProgressionSnapshot {
                CurrentTrophies=current,HighestTrophies=highest,
                Worlds=GuestProgressionCatalogue.RoadWorlds.Select(w=>new GuestProgressionWorldSnapshot {
                    Id=w.Id,BoardId=w.BoardId,StartTrophies=w.StartTrophies,EndTrophies=w.EndTrophies,
                    Characters=w.CharacterIds.Select(id=>new GuestProgressionCharacterSnapshot{Id=id,Owned=owned.Contains(id)}).ToArray()
                }).ToArray(),
                Milestones=GuestProgressionCatalogue.Milestones.Select(m=>new GuestProgressionMilestoneSnapshot {
                    Id=m.Id,WorldId=m.WorldId,RequiredTrophies=m.RequiredTrophies,Reward=m.Reward,State=GuestMilestoneState.Locked
                }).ToArray()
            };
            return RoadPresentation(catalogue,true);
        }
        ICanonicalRoadBinding rememberedRoadBinding;
        bool roadClaimsUnavailable;
        readonly System.Collections.Generic.HashSet<string> rememberedRoadClaims =
            new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        void ClearRoadPresentationCache()
        {
            rememberedRoadBinding=null;rememberedRoadClaims.Clear();roadClaimsUnavailable=false;
        }
        void OpenCanonicalRoad()
        {
            var lobby=canonicalLobby;
            var profile=CurrentCanonicalLobbyProfile;
            if(profile==null)return;
            var binding=lobby.RoadBinding;
            if(!ReferenceEquals(binding,rememberedRoadBinding))
            {
                ClearRoadPresentationCache();rememberedRoadBinding=binding;
            }
            canonicalBoardUser=profile.UserId;
            ProgressionRoadScreen screen=null;
            bool submitting=false;
            bool SameOwner()=>this!=null && isActiveAndEnabled && ReferenceEquals(lobby,canonicalLobby) &&
                ReferenceEquals(binding,lobby.RoadBinding) && CurrentCanonicalLobbyProfile?.UserId==profile.UserId;
            bool SameScreen()=>SameOwner() && screen!=null && screen.isActiveAndEnabled &&
                ReferenceEquals(screen,progressionRoad) && canonicalBoardUser==profile.UserId;
            ProgressionRoadState Snapshot()
            {
                var value=CurrentCanonicalLobbyProfile;
                var result=CanonicalRoadPresentation(value.Trophies,value.HighestTrophies,value.CharacterIds);
                foreach(var item in result.Rewards)
                {
                    if(rememberedRoadClaims.Contains(item.Id))item.Status=RoadRewardStatus.Claimed;
                    else if(binding!=null && !roadClaimsUnavailable && item.Trophies<=value.Trophies)item.Status=RoadRewardStatus.Claimable;
                }
                return result;
            }
            void ProviderClosed()
            {
                if(!SameOwner())return;
                roadClaimsUnavailable=true;
                if(SameScreen())screen.Present(Snapshot());
            }
            // The first tap remains valid during the initial read. The service
            // checks ownership again inside the same transaction as the grant.
            async System.Threading.Tasks.Task Read()
            {
                try
                {
                    var state=await binding.ReadRoadAsync(destroyCancellationToken);
                    if(!SameOwner() || state==null || state.UserId!=profile.UserId)return;
                    // If an acknowledgement went missing, the claim can arrive
                    // before its inventory. Keep retry available until both agree.
                    if(state.Revision>CurrentCanonicalLobbyProfile.Revision)
                    {
                        await lobby.RefreshAsync();
                        if(!SameOwner() || state.Revision>CurrentCanonicalLobbyProfile.Revision)return;
                    }
                    // Claims are monotone. An older response must not undo a
                    // confirmed claim made while the road was still loading.
                    int before=rememberedRoadClaims.Count;
                    bool reopened=roadClaimsUnavailable;roadClaimsUnavailable=false;
                    rememberedRoadClaims.UnionWith(state.Collected);
                    if(!submitting && SameScreen() && (reopened || rememberedRoadClaims.Count!=before ||
                        CurrentCanonicalLobbyProfile.Revision!=profile.Revision))screen.Present(Snapshot());
                }
                catch(System.OperationCanceledException){}
                catch(OnlineCanonicalProfileFault e) when(e.Code=="canonical_trophy_road_provider_required"){ProviderClosed();}
                catch(Exception){/* A tap still requests the exact server receipt. */}
            }
            async System.Threading.Tasks.Task Collect(string id)
            {
                if(submitting || !SameScreen() || binding==null || roadClaimsUnavailable || rememberedRoadClaims.Contains(id) ||
                    !screen.State.Rewards.Any(r=>r.Id==id && r.Status==RoadRewardStatus.Claimable))return;
                if(CurrentCanonicalLobbyProfile.Trophies<GuestProgressionCatalogue.Milestone(id).RequiredTrophies)
                {
                    screen.Present(Snapshot());
                    return;
                }
                submitting=true;screen.SetClaimPending(true);
                try
                {
                    var receipt=await binding.ClaimRoadAsync(id,destroyCancellationToken);
                    if(!SameOwner())return;
                    if(receipt?.Profile==null || receipt.MilestoneId!=id || receipt.Profile.UserId!=profile.UserId ||
                        receipt.Profile.CatalogueSha256!=profile.CatalogueSha256)throw new InvalidOperationException();
                    if(!lobby.ObserveProfile(receipt.Profile) && CurrentCanonicalLobbyProfile?.Revision<=receipt.Profile.Revision)
                        throw new InvalidOperationException();
                    if(!SameOwner())return;
                    rememberedRoadClaims.Add(id);
                    if(!SameScreen())
                    {
                        if(progressionRoad!=null && progressionRoad.isActiveAndEnabled && canonicalBoardUser==profile.UserId)
                            progressionRoad.Present(Snapshot());
                        return;
                    }
                    screen.Present(Snapshot());
                    if(receipt.Committed)
                    {
                        var currency=receipt.Currency=="earthkens"?PermanentCurrency.Earthcoins:
                            receipt.Currency=="sunkens"?PermanentCurrency.Suncoins:PermanentCurrency.Saturncoins;
                        RoadAward(screen,id,receipt.CharacterId,currency,receipt.Amount);
                    }
                }
                catch(OnlineCanonicalProfileFault e) when(e.Code=="canonical_trophy_road_provider_required"){ProviderClosed();}
                catch(Exception error)
                {
                    // A concurrent match may have changed the balance since opening.
                    if(error is OnlineCanonicalProfileFault fault && fault.Status==409 && SameScreen())
                        await lobby.RefreshAsync();
                    if(SameScreen())
                    {
                        var state=Snapshot();
                        if(state.Rewards.Any(r=>r.Id==id && r.Status==RoadRewardStatus.Claimable))state.Error=RoadRetryText;
                        screen.Present(state);
                    }
                }
                finally
                {
                    submitting=false;
                    if(SameScreen())screen.SetClaimPending(false);
                }
            }
            Action<string> onClaim=null;
            if(binding!=null&&!EconomyTutorialActive)onClaim=id=>{_ = Collect(id);};
            screen=ProgressionRoadScreen.Open(Snapshot(),onClaim,()=>
            {
                if(!SameOwner() || !ReferenceEquals(progressionRoad,screen))return;
                ShowMapSkins();
            },onTutorialReturn:EconomyTutorialActive?(Action)ShowEconomyTutorial:null,
                rankings:PlazaEnabled && !EconomyTutorialActive && canonicalLobby?.GlobalBinding!=null
                    ?(Func<System.Threading.CancellationToken,System.Threading.Tasks.Task<GlobalStandings>>)ReadGlobalStandings:null);
            progressionRoad=screen;
            if(EconomyTutorialActive&&economyTutorialModule==GuestTutorialModules.FirstMachine)
                guestProfile=guestProfileStore.RecordTutorialProgressionVisit();
            screen.PlayUiSound=PlaySound;screen.transform.SetParent(transform,false);
            if(binding!=null)_=Read();
        }
        // Both stores already opened the case and committed its contents.
        // Opening poses and counters are presentation only, never another roll.
#if ERONYA_BOT_BETA
        void RoadAward(ProgressionRoadScreen screen,string id,string character,PermanentCurrency currency,long amount)
#else
        void RoadAward(ProgressionRoadScreen screen,string id,string character,PermanentCurrency currency,long amount,bool fresh=true)
#endif
        {
            if(screen==null || screen.RoadScroll==null || string.IsNullOrEmpty(character)&&amount<=0)return;
            var milestone=GuestProgressionCatalogue.Milestone(id);
            var layer=screen.BeginReceipt(id,out var origin);
            float w=layer.rect.width,h=layer.rect.height;
            bool unit=!string.IsNullOrEmpty(character);
            long balance=0;
            if(!unit)
            {
                var profile=CurrentCanonicalLobbyProfile;
                balance=profile==null?guestProfile.FreeBalance(currency):
                    currency==PermanentCurrency.Earthcoins?profile.Earthkens:
                    currency==PermanentCurrency.Suncoins?profile.Sunkens:profile.EarnedSaturnkens;
                RefreshCanonicalLobbyLabels();
            }
            if(milestone.Reward.Kind==GuestRoadRewardKind.Currency)
            {
                PlaySound("UI_monedas_recibir");
                screen.StartCoroutine(RoadBalanceAnimation(layer,origin,currency,amount,balance,false));
                return;
            }

            CaseBackdrop(layer);
            float size=Mathf.Min(w*.82f,h*.5f);
            var glow=CaseGlow(layer,new Rect((w-size)*.5f,(h-size)*.5f,size,size));
            var art=Panel(layer,"Road case artwork",new Rect((w-size)*.5f,(h-size)*.5f,size,size),Color.clear,false);
            var picture=art.gameObject.AddComponent<CasePouchGraphic>();
            picture.Configure(CaseArtwork(milestone.Reward.Kind==GuestRoadRewardKind.BasicPouch?
                GuestPouchKind.Blue:GuestPouchKind.Faction,milestone.WorldId,null));
            var hit=HitArea(layer,"Continue road reward",new Rect(0,0,w,h));
            hit.gameObject.AddComponent<CaseScreenSurface>();
            var next=hit.gameObject.AddComponent<Button>();next.targetGraphic=hit.GetComponent<Image>();
            next.interactable=false;
            next.onClick.AddListener(()=>{
                if(!next.interactable)return;
                next.interactable=false;PlaySound("UI_cofre_cerrar");Destroy(layer.gameObject);
            });
            void Reveal()
            {
                if(layer==null || !layer.gameObject.activeInHierarchy)return;
                art.gameObject.SetActive(false);
#if ERONYA_BOT_BETA
                PlaySound(unit?"UI_desbloquear":"UI_monedas_recibir");
#else
                if(!unit||!fresh||!CharacterUnlockFlourish.Supports(Match.Config.Get(character)))
                    PlaySound(unit?"UI_desbloquear":"UI_monedas_recibir");
#endif
                var items=Panel(layer,"Road case result",new Rect(0,h*.5f-104,w,208),Color.clear,false);
                if(unit)Figure(items,character,new Rect((w-184)*.5f,-22,184,184),false);
                else HeaderImage(items,VendingCurrencyIcon(currency),new Rect((w-126)*.5f,12,126,126));
                string prize=unit?Match.Config.Get(character)?.DisplayName??character:"+"+amount.ToString("N0")+" "+RoadCurrencyName(currency);
                var title=Label(items,prize,new Rect(8,160,w-16,46),26,LobbyPaper,FontStyle.Bold);
                title.name="Road case prize";FitLobbyAmount(title,26,14);
                items.gameObject.AddComponent<CaseRewardArrival>().Configure(items,0,glow,next);
#if !ERONYA_BOT_BETA
                if(unit&&fresh)
                {
                    var heading=LobbyNumber(items,CharacterUnlockFlourish.Heading(Match.Config.Get(character),GameText.Spanish),
                        new Rect(10,-90,w-20,50),26,LobbyPaper);
                    heading.name="Character reward title";FitLobbyAmount(heading,26,14);
                    CelebrateNewCharacter(character,items);
                }
#endif
                if(!unit)screen.StartCoroutine(RoadBalanceAnimation(layer,new Vector2(w*.5f,-h*.5f+29),currency,amount,balance,true));
                hit.SetAsLastSibling();
            }
            var flow=art.gameObject.AddComponent<CaseOpeningController>();
            flow.Configure(picture,null,null,()=>true,Reveal,PlaySound,1,glow);
            flow.Tap();
        }
        System.Collections.IEnumerator RoadBalanceAnimation(RectTransform layer,Vector2 origin,PermanentCurrency currency,long amount,long balance,bool fromCase)
        {
            float width=Mathf.Min(layer.rect.width-20,290);
            var row=Panel(layer,"Road wallet",new Rect((layer.rect.width-width)*.5f,fromCase?36:98,width,54),new Color32(18,41,49,250),false);
            var group=row.gameObject.AddComponent<CanvasGroup>();group.blocksRaycasts=false;
            var icon=VendingCurrencyIcon(currency);
            HeaderImage(row,icon,new Rect(7,7,40,40));
            var total=Label(row,"",new Rect(48,5,width-137,44),23,LobbyPaper,FontStyle.Bold);
            total.name="Road wallet "+RoadCurrencyName(currency);FitLobbyAmount(total,23,12);
            Label(row,"+"+amount.ToString("N0"),new Rect(width-87,6,80,42),20,new Color32(255,219,115,255),FontStyle.Bold);
            var coin=Panel(layer,"Road currency flight",new Rect(0,0,36,36),Color.clear,false);
            HeaderImage(coin,icon,new Rect(0,0,36,36));
            coin.pivot=new Vector2(.5f,.5f);
            var end=row.anchoredPosition+new Vector2(27,-27);
            float delay=fromCase?.25f:0;
            for(float age=0;layer!=null && layer.gameObject.activeInHierarchy;age+=Time.unscaledDeltaTime)
            {
                float flight=Mathf.SmoothStep(0,1,Mathf.Clamp01((age-delay)/.36f));
                float progress=Mathf.SmoothStep(0,1,Mathf.Clamp01((age-delay-.24f)/.33f));
                coin.anchoredPosition=Vector2.Lerp(origin,end,flight)+Vector2.up*(16*Mathf.Sin(flight*Mathf.PI));
                coin.localScale=Vector3.one*(age<delay?0:1-flight*.38f);
                coin.gameObject.SetActive(flight<1);
                // Interpolate the displayed difference only, ending on the exact long.
                total.text=LobbyAccountSummary.Number(balance-(long)Math.Round(Math.Min(amount,balance)*(1-progress)));
                group.alpha=Mathf.Clamp01(age/.14f)*(fromCase?1:Mathf.Clamp01((1.65f-age)/.24f));
                if(fromCase && progress>=1){Destroy(coin.gameObject);yield break;}
                if(age>=1.65f){Destroy(layer.gameObject);yield break;}
                yield return null;
            }
        }
        public void OpenProgressionRoad()
        {
            CloseModal();
            if(trophyBoardScreen!=null)trophyBoardScreen.Close();
            if(progressionRoad!=null)progressionRoad.Close();
            if(UsesCanonicalLobbyProfile){OpenCanonicalRoad();return;}
            canonicalBoardUser=null;
            if(!ReloadGuestAvailability()||!TrophyProfileReady){ShowProgressionUnavailable();return;}
            if(TrophySavePending)
            {
                var box=LobbyModal("Road result pending",GameText.Spanish?"COPAS":"TROPHIES",280,340,CloseModal);
                LobbyNumber(box,GameText.Spanish?"El resultado sigue pendiente de guardar.":"The result is still waiting to be saved.",new Rect(24,92,444,90),21,LobbyPaper);
                GameButton(box,GameText.Spanish?"REINTENTAR":"RETRY",new Rect(75,214,342,72),()=>{RetryTrophyResults();OpenProgressionRoad();},true,23);return;
            }
            try
            {
                var result=guestProfileStore.ReadProgression(Match.Config,PouchRoomConfiguration(),DateTime.UtcNow);
                if(result.Profile!=null)guestProfile=result.Profile;
                bool claimsAvailable = result.Status == GuestProgressionStatus.Ready;
                if ((!claimsAvailable && result.Status != GuestProgressionStatus.LegacyUnavailable) || result.Snapshot == null)
                {
                    ShowProgressionUnavailable();
                    return;
                }
                var owner=guestProfileStore;
                string ownerId=guestProfile.ProfileId;
                ProgressionRoadScreen screen=null;
                bool Current()=>GuestRoadCurrent(screen,owner,ownerId);
                void Claim(string milestone)
                {
                    if(!EconomyTutorialActive && Current() && screen.isActiveAndEnabled)ClaimRoadMilestone(milestone);
                }
                screen=ProgressionRoadScreen.Open(RoadPresentation(result.Snapshot),claimsAvailable&&!EconomyTutorialActive?(Action<string>)Claim:null,()=>
                {
                    if(!Current()||EconomyTutorialActive)return;
                    ShowMapSkins();
                },()=>{if(Current()&&!EconomyTutorialActive)ShowPouchRoom();},EconomyTutorialActive?(Action)ShowEconomyTutorial:null);
                progressionRoad=screen;
                progressionRoad.PlayUiSound=PlaySound;
                progressionRoad.transform.SetParent(transform,false);
                // Mark only a successfully displayed road; the tutorial owner completes its module.
                if(EconomyTutorialActive&&economyTutorialModule==GuestTutorialModules.FirstMachine)
                    guestProfile=guestProfileStore.RecordTutorialProgressionVisit();
            }
            catch(Exception error) when(VendingStorageError(error)){ShowProgressionUnavailable();}
        }
        bool GuestRoadCurrent(ProgressionRoadScreen screen,LocalGuestProfileStore owner,string ownerId)
            => !UsesCanonicalLobbyProfile && canonicalBoardUser==null && screen!=null &&
               ReferenceEquals(screen,progressionRoad) && ReferenceEquals(owner,guestProfileStore) &&
               !string.IsNullOrEmpty(ownerId) && string.Equals(guestProfile?.ProfileId,ownerId,StringComparison.Ordinal);

        void ClaimRoadMilestone(string id)
        {
            if(UsesCanonicalLobbyProfile || canonicalBoardUser!=null || progressionRoad==null || !progressionRoad.isActiveAndEnabled)return;
            try
            {
                var result=guestProfileStore.ClaimProgressionMilestone(Match.Config,PouchRoomConfiguration(),id,DateTime.UtcNow);
                if(result.Profile!=null)guestProfile=result.Profile;

                bool success=result.Status==GuestProgressionStatus.Claimed||result.Status==GuestProgressionStatus.AlreadyApplied;
                if(result.Snapshot!=null&&progressionRoad!=null)
                {
                    var snapshot=RoadPresentation(result.Snapshot);
                    if(!success)snapshot.Error=RoadRetryText;
                    progressionRoad.Present(snapshot);
                    if(success)
                    {
                        if(result.Status==GuestProgressionStatus.Claimed && result.ClaimReceipt!=null)
                        {
                            var receipt=result.ClaimReceipt;
                            if(!string.IsNullOrEmpty(receipt.PouchId) && !string.IsNullOrEmpty(receipt.EconomyRewardId))
                            {
                                // A committed local case is also in the inventory if the app
                                // closes between these two atomic store operations.
                                var opened=guestProfileStore.OpenEconomyPouch(Match.Config,receipt.PouchId,Guid.NewGuid().ToString("N"),DateTime.UtcNow);
                                if(opened.Profile!=null)guestProfile=opened.Profile;
                                if(opened.OpenReceipt!=null)
                                {
                                    var money=opened.OpenReceipt.Amounts?.FirstOrDefault();
                                    var current=guestProfileStore.ReadProgression(Match.Config,PouchRoomConfiguration(),DateTime.UtcNow);
                                    if(current.Snapshot!=null)progressionRoad.Present(RoadPresentation(current.Snapshot));
#if ERONYA_BOT_BETA
                                    RoadAward(progressionRoad,id,opened.OpenReceipt.CharacterId,money?.Currency??PermanentCurrency.Earthcoins,money?.Amount??0);
#else
                                    RoadAward(progressionRoad,id,opened.OpenReceipt.CharacterId,money?.Currency??PermanentCurrency.Earthcoins,
                                        money?.Amount??0,opened.Status==GuestPouchRoomStatus.Opened);
#endif
                                }
                                else
                                {
                                    progressionRoad.Close();
                                    ShowEconomyBundle(receipt.EconomyRewardId,()=>{CloseModal();OpenProgressionRoad();});
                                }
                            }
                            else if(receipt.RewardAmounts?.FirstOrDefault() is PlayerMachineAmount reward)
                                RoadAward(progressionRoad,id,null,reward.Currency,reward.Amount);
                        }
                        ReadLobbyDailyGifts();RefreshDeckAvailability();
                    }
                }
                else ShowProgressionUnavailable();
            }
            catch(Exception error) when(VendingStorageError(error))
            {
                // Keep the same milestone ID for retry; the store resolves any committed receipt.
                if(progressionRoad!=null){var snapshot=progressionRoad.State;snapshot.Error=RoadRetryText;progressionRoad.Present(snapshot);}
                else ShowProgressionUnavailable();
            }
        }
        string RoadRetryText=>GameText.Spanish?"No se pudo confirmar. Toca el premio para reintentar.":"Could not confirm. Tap the reward to retry.";
        void ShowProgressionUnavailable()
        {
            if(progressionRoad!=null)progressionRoad.Close();
            ShowLobbyNotice(GameText.Spanish?"CAMINO DE ERONYA":"ERONYA ROAD",GameText.Spanish?
                "No se pudo cargar el progreso. Vuelve a intentarlo.":"Could not load progression. Please try again.");
        }
        ProgressionRoadState RoadPresentation(GuestProgressionSnapshot snapshot,bool canonical=false)=>new ProgressionRoadState{
            Spanish=GameText.Spanish,Trophies=snapshot.CurrentTrophies,HighestTrophies=snapshot.HighestTrophies,
            Worlds=snapshot.Worlds.Select(world=>new RoadWorld{
                BoardId=world.BoardId,Name=RoadWorldName(world.BoardId),StartsAt=world.StartTrophies,
                Characters=world.BoardId=="royal"?Array.Empty<RoadCharacter>():world.Characters
#if !ERONYA_BOT_BETA
                    .Concat(!canonical&&world.BoardId=="naturalis"&&Match.Config.Get("miko")!=null&&!world.Characters.Any(c=>c.Id=="miko")
                        ?new[]{new GuestProgressionCharacterSnapshot{Id="miko",Owned=guestProfile?.CanPlayMiko()==true}}
                        :Array.Empty<GuestProgressionCharacterSnapshot>())
#endif
                    .OrderByDescending(c=>GuestProgressionCatalogue.IsEronya(c.Id)).Select(c=>new RoadCharacter{
                    Id=c.Id,Name=Match.Config.Get(c.Id)?.DisplayName??c.Id,IsHero=Match.Config.Get(c.Id)?.IsMonster==true,Owned=c.Owned,HideLockedArtwork=!GuestProgressionCatalogue.IsEronya(c.Id)
                }).ToArray()
            }).ToArray(),
            Rewards=snapshot.Milestones.Select(m=>new RoadReward{
                Id=m.Id,Trophies=m.RequiredTrophies,Title=canonical?RoadRewardTitle(m):RoadClaimTitle(m),IconResource=RoadRewardIcon(m),
                Royal=m.Reward.Kind==GuestRoadRewardKind.RoyalPouch,Details=canonical?
                    (m.Reward.Kind==GuestRoadRewardKind.Currency?m.Reward.Amount+" "+RoadCurrencyName(m.Reward.Currency):RoadRewardTitle(m)):
                    RoadRewardDetails(m),
                Status=m.State==GuestMilestoneState.Claimed?RoadRewardStatus.Claimed:m.State==GuestMilestoneState.Claimable?RoadRewardStatus.Claimable:RoadRewardStatus.Locked
            }).ToArray()
        };
        static string RoadWorldName(string id)=>id=="royal"?(GameText.Spanish?"Campo Real":"Royal Court"):id=="naturalis"?"Naturalis":id=="aquarion"?"Aquarion":id=="geothar"?"Geothar":id=="volkanar"?"Volkanar":"Aireola";
        static string RoadCurrencyIcon(PermanentCurrency currency)=>currency==PermanentCurrency.Earthcoins?"earthken":currency==PermanentCurrency.Suncoins?"sunken":"saturnken";
        static string RoadCurrencyName(PermanentCurrency currency)=>currency==PermanentCurrency.Earthcoins?"Earthkens":currency==PermanentCurrency.Suncoins?"Sunkens":"Saturnkens";
        static string RoadRewardTitle(GuestProgressionMilestoneSnapshot milestone)=>milestone.Reward.Kind==GuestRoadRewardKind.RoyalPouch?(GameText.Spanish?"CASE REAL":"ROYAL CASE"):milestone.Reward.Kind==GuestRoadRewardKind.Currency?
            milestone.Reward.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture):milestone.Reward.Kind==GuestRoadRewardKind.FactionPouch?"CASE "+RoadWorldName(milestone.WorldId):"CASE";
        static string RoadRewardIcon(GuestProgressionMilestoneSnapshot milestone)=>milestone.Reward.Kind==GuestRoadRewardKind.Currency?
            "MonsterPouch/UI/Lobby/Header/"+RoadCurrencyIcon(milestone.Reward.Currency):milestone.Reward.Kind==GuestRoadRewardKind.RoyalPouch?
            "MonsterPouch/Cases/Artwork/royal":milestone.Reward.Kind==GuestRoadRewardKind.FactionPouch?
            "MonsterPouch/Cases/Artwork/"+milestone.WorldId:"MonsterPouch/Cases/Artwork/blue";
    }
}
