using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Machines;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        DailyGiftAccount dailyGiftAccount;
        LocalDailyGiftStore dailyGiftStore;
        string firstWeekProfileId;
        int firstWeekDisplayedDay;
        bool firstWeekBusy;
        string dailyGiftError;
        [Tooltip("Legacy Inspector field retained for serialization; first-week rewards use the current Cases artwork.")]
        public Sprite DailyGiftPouchArtwork;

        void ShowLobbyQuickMenu()
        {
            CloseModal();
            modal=Panel(CanvasRoot,"Lobby quick menu",new Rect(0,0,540,960),new Color(0,0,0,.28f));
            modal.gameObject.AddComponent<Button>().onClick.AddListener(()=>ClickWithSound(CloseModal,"UI_panel_cerrar"));
            var menu=Panel(modal,"Quick menu panel",new Rect(252,LobbyTop+96,276,192),Color.clear,false);
            menu.gameObject.AddComponent<LobbyControlFace>();
            DismissOnOutside(menu,CloseModal);
            LobbyMenuRow(menu,"Daily gift",GameText.Spanish?"REGALOS DIARIOS":"DAILY GIFTS",8,ShowLobbyDailyGift);
            LobbyMenuRow(menu,"Open settings",GameText.Settings,98,ShowSettings);
        }
        void LobbyMenuRow(Transform parent,string name,string caption,float top,Action action)
        {
            var row=LobbyButton(parent,name,new Rect(8,top,260,82),action,soundId:"UI_panel_abrir");
            var text=Label(row,caption,new Rect(12,8,236,66),24,LobbyPaper,FontStyle.Bold);
            text.resizeTextForBestFit=true;text.resizeTextMinSize=17;text.resizeTextMaxSize=24;
        }
        void ShowLobbySettings()
        {
            float settingsTop=94,settingsHeight=772,bodyHeight=666;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(DevelopmentAccountActive){settingsTop=66;settingsHeight=828;bodyHeight=722;}
#endif
            var box=LobbyModal("Settings",GameText.Settings,settingsTop,settingsHeight,CloseModal);
#if ERONYA_BOT_BETA
            var body=CreateBetaSettingsBody(box,bodyHeight);
#else
            var body=HudPlate(box,"Settings paper",new Rect(16,86,460,bodyHeight),new Color32(248,241,221,255),16);
#endif
            ShowVolumeSliders(body);
            LobbyNumber(body,GameText.Spanish?"IDIOMA":"LANGUAGE",new Rect(18,237,138,56),20,LobbyInk,TextAnchor.MiddleLeft);
            var language=LobbyButton(body,"Settings language",new Rect(164,229,278,72),()=>{GameText.SetLanguage(!GameText.Spanish);RenderPage();ShowSettings();},soundId:"UI_tap_alterno");
            Label(language,GameText.Spanish?"ESPAÑOL":"ENGLISH",new Rect(8,8,262,56),24,LobbyPaper,FontStyle.Bold);
            SettingsAction(body,"Settings help",GameText.Spanish?"AYUDA Y ASISTENCIA":"HELP AND SUPPORT",new Rect(18,330,208,98),ShowHelp);
            SettingsAction(body,"Settings rename",GameText.Spanish?"CAMBIAR NOMBRE":"CHANGE NAME",new Rect(234,330,208,98),ShowLobbyRename);
            SettingsAction(body,"Settings practice",GameText.Spanish?"TUTORIAL Y PRÁCTICA":"TUTORIAL AND PRACTICE",new Rect(18,444,424,98),ShowLobbyMissions);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DevelopmentAccountActive)
            {
                SettingsAction(body,"Development start fresh",GameText.Spanish?"COMENZAR DESDE CERO":"START FROM ZERO",new Rect(18,554,208,78),()=>ShowDevelopmentAccountConfirmation(true));
                SettingsAction(body,"Development unlock all",GameText.Spanish?"DESBLOQUEAR TODO":"UNLOCK ALL",new Rect(234,554,208,78),()=>ShowDevelopmentAccountConfirmation(false));
                SettingsAction(body,"Development add resources",GameText.Spanish?"AÑADIR RECURSOS":"ADD RESOURCES",new Rect(18,640,424,48),()=>ShowDevelopmentResources());

                LobbyNumber(body,AndroidDeveloperContent.IsUnlocked(guestProfile)?
                    (GameText.Spanish?"DESARROLLO · TODO DESBLOQUEADO":"DEVELOPMENT · ALL UNLOCKED"):
                    (GameText.Spanish?"DESARROLLO · CUENTA NUEVA":"DEVELOPMENT · FRESH ACCOUNT"),new Rect(18,694,424,22),12,LobbyInk);
            }
            else
#endif
                {
#if ERONYA_BOT_BETA
                var local=LobbyNumber(body,GameText.Spanish?
                    "BETA   •   El progreso solo se guarda en este dispositivo y no se transfiere al lanzamiento.":
                    "BETA   •   Progress stays on this device and won’t carry over to launch.",
                    new Rect(18,552,424,72),18,LobbyInk);
                local.resizeTextForBestFit=true;local.resizeTextMinSize=14;local.resizeTextMaxSize=18;
#else
                PlayGamesAction(body,"Google account",GameText.Spanish?"CUENTA Y RESPALDOS":"ACCOUNT AND BACKUPS",new Rect(18,554,424,66),ShowGoogleAccountMenu,true);
#endif
#if !ERONYA_BOT_BETA
                SettingsAction(body,"Ads privacy",GameText.Spanish?"PRIVACIDAD DE ANUNCIOS":"ADS PRIVACY",new Rect(18,628,424,32),ShowAdPrivacyOptions);
#endif
            }
#if ERONYA_BOT_BETA
            ShowBetaSettingsPrivacyActions(body);
#endif
        }
        void SettingsAction(Transform parent,string name,string caption,Rect rect,Action action)
        {
            var button=LobbyButton(parent,name,rect,action,soundId:"UI_panel_abrir");
            var face=button.GetComponent<LobbyControlFace>();face.Fill=new Color32(56,111,137,255);face.Shine=new Color32(111,166,181,255);
            Label(button,caption,new Rect(10,10,rect.width-20,rect.height-20),22,LobbyPaper,FontStyle.Bold);
        }
        void ShowVolumeSliders(RectTransform body)
        {
            SettingsSlider(body,"Music",GameText.Spanish?"MÚSICA":"MUSIC",12,musicPlayer.MusicVolume,musicPlayer.SetMusicVolume);
            SettingsSlider(body,"Effects",GameText.Spanish?"EFECTOS":"EFFECTS",83,audioSource.volume,SetVolume);
            SettingsSlider(body,"Ambience",GameText.Spanish?"AMBIENTE":"AMBIENCE",154,musicPlayer.AmbienceVolume,musicPlayer.SetAmbienceVolume);
        }
        void SettingsSlider(Transform parent,string name,string caption,float top,float value,Action<float> update)
        {
            LobbyNumber(parent,caption,new Rect(18,top,138,58),20,LobbyInk,TextAnchor.MiddleLeft);
            var root=HitArea(parent,"Settings "+name+" slider",new Rect(164,top-6,278,76));
            var background=Panel(root,"Slider track",new Rect(10,30,258,16),new Color32(161,169,161,255),false);
            var fillArea=Panel(root,"Fill area",new Rect(10,30,258,16),Color.clear,false);
            var fill=Panel(fillArea,"Fill",new Rect(0,0,258,16),new Color32(65,134,169,255),false);
            fill.anchorMin=Vector2.zero;fill.anchorMax=Vector2.one;fill.offsetMin=Vector2.zero;fill.offsetMax=Vector2.zero;
            var handleArea=Panel(root,"Handle area",new Rect(20,15,238,46),Color.clear,false);
            var handle=Panel(handleArea,"Handle",new Rect(0,0,40,0),Color.clear,false);
            handle.pivot=new Vector2(.5f,.5f);handle.anchorMin=handle.anchorMax=new Vector2(0,.5f);handle.anchoredPosition=Vector2.zero;
            var handleGraphic=handle.gameObject.AddComponent<LobbyControlFace>();handleGraphic.Fill=LobbyInk;
            var slider=root.gameObject.AddComponent<Slider>();slider.fillRect=fill;slider.handleRect=handle;slider.targetGraphic=handleGraphic;
            slider.minValue=0;slider.maxValue=1;slider.wholeNumbers=false;slider.SetValueWithoutNotify(Mathf.Clamp01(value));
            int lastStep=Mathf.RoundToInt(value*10);
            float nextTick=0;
            slider.onValueChanged.AddListener(v=>{
                update(v);
                int step=Mathf.RoundToInt(v*10);
                if(step!=lastStep && Time.unscaledTime>=nextTick)
                {
                    PlaySound(step>lastStep?"UI_ajustar_mas":"UI_ajustar_menos");
                    nextTick=Time.unscaledTime+.10f;
                }
                lastStep=step;
            });
        }
        void ShowLobbyRename()
        {
#if !ERONYA_BOT_BETA
            ShowPricedPlayerName();
#else
            var box=LobbyModal("Player name dialog",GameText.Spanish?"CAMBIAR NOMBRE":"CHANGE NAME",270,398,ShowSettings);
            var field=Panel(box,"Player name",new Rect(24,100,444,84),new Color32(240,239,225,255),true);
            var input=field.gameObject.AddComponent<InputField>();
            var text=LobbyNumber(field,"",new Rect(14,14,416,56),26,LobbyInk,TextAnchor.MiddleLeft);
            input.textComponent=text;input.characterLimit=20;input.lineType=InputField.LineType.SingleLine;input.text=PlayerPrefs.GetString(AccountPlayerNamePreference,"Player One");
            var save=LobbyButton(box,"Save player name",new Rect(90,244,312,88),()=>
            {
                string name=input.text.Trim();if(string.IsNullOrEmpty(name))name="Player One";
                PlayerPrefs.SetString(AccountPlayerNamePreference,name);PlayerPrefs.Save();RenderPage();ShowSettings();
            },true,"UI_confirmar");
            Label(save,GameText.Spanish?"GUARDAR":"SAVE",new Rect(8,8,296,72),30,LobbyInk,FontStyle.Bold);
#endif
        }
        void ReadLobbyDailyGifts()
        {
            dailyGiftAccount=null;dailyGiftError=null;
            if(guestProfile==null||guestProfileError!=null){dailyGiftError="profile";return;}
            try
            {
                string directory=AccountDailyGiftDirectory;
                dailyGiftStore=new LocalDailyGiftStore(directory);dailyGiftAccount=dailyGiftStore.Read(guestProfile.ProfileId);
                if(dailyGiftStore.NeedsRecovery)dailyGiftError="recovery";
                if(dailyGiftError==null&&!SyncLobbyEarnedWallet())dailyGiftError="wallet";
            }
            catch(Exception e) when(e is IOException||e is InvalidDataException||e is ArgumentException||e is NotSupportedException||e is UnauthorizedAccessException)
            {dailyGiftError="read";dailyGiftAccount=null;}
        }
        void ClaimLobbyDailyGift()
        {
            if(firstWeekBusy||dailyGiftError!=null||guestProfileStore==null||firstWeekProfileId==null)return;
            firstWeekBusy=true;string id=firstWeekProfileId;int day=firstWeekDisplayedDay;
            try {
                if(day>7){ClaimContinuingDailyGift(id,dailyGiftDisplayedOrdinal);return;}
                if(day==3){ShowFirstWeekResourceCase(id,day);return;}
                var receipt=CommitFirstWeek(id,day);
                if(receipt!=null)ShowFirstWeekReward(receipt);else ShowLobbyDailyGift();
            }
            catch(Exception error) when(VendingStorageError(error)) {ShowFirstWeekSaveError();}
            finally{firstWeekBusy=false;}
        }
        GuestWalletEvent CommitFirstWeek(string id,int day)
        {
            var result=guestProfileStore.ClaimFirstWeek(id,day,DateTime.UtcNow);
            if(result.Profile!=null)guestProfile=result.Profile;
            if(result.Status!=GuestFirstWeekStatus.Claimed&&result.Status!=GuestFirstWeekStatus.AlreadyApplied)return null;
            PlaySound("UI_recompensa_reclamar");return result.Receipt;
        }
        void ShowFirstWeekResourceCase(string id,int day)
        {
            CloseModal();modal=Panel(CanvasRoot,"First week resource case",new Rect(0,0,540,960),new Color32(13,29,39,255));CaseBackdrop(modal);
            var glow=CaseGlow(modal,new Rect(10,220,520,520));
            var hit=HitArea(modal,"Tap first week case",new Rect(0,0,540,960));
            var tap=hit.gameObject.AddComponent<Button>();tap.targetGraphic=hit.GetComponent<Image>();
            hit.gameObject.AddComponent<CaseScreenSurface>();
            var picture=Panel(modal,"First week articulated case",new Rect(60,255,420,450),Color.clear,false).gameObject.AddComponent<CasePouchGraphic>();
            picture.Configure(Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/blue"));hit.SetAsLastSibling();
            GuestWalletEvent receipt=null;
            hit.gameObject.AddComponent<CaseOpeningController>().Configure(picture,null,tap,()=>{
                try{receipt=CommitFirstWeek(id,day);return receipt!=null;}
                catch(Exception error) when(VendingStorageError(error)){ShowFirstWeekSaveError();return false;}
            },()=>ShowFirstWeekReward(receipt),PlaySound,requiredTaps:1,glow:glow);
        }
        void ShowFirstWeekSaveError()=>ShowLobbyNotice(GameText.Spanish?"REGALOS DIARIOS":"DAILY GIFTS",GameText.Spanish?"No se pudo confirmar el regalo. Reabre para reintentar.":"Couldn't confirm the reward. Reopen to retry.");
        void ShowFirstWeekReward(GuestWalletEvent receipt)
        {
            RenderPage();
            if(receipt.MapId=="classic") {
                var box=LobbyModal("First week Playground unlocked",GameText.Spanish?"MAPA DESBLOQUEADO":"MAP UNLOCKED",190,580,CloseModal);
                FactionImage(box,CardTableTheme.MiniWorld(CardTableTheme.FromMapId("classic")),new Rect(136,105,220,220),"Unlocked Playground");
                LobbyNumber(box,GameText.Spanish?"Parque de Juegos":"Playground",new Rect(24,345,444,50),28,LobbyPaper);
                GameButton(box,GameText.Spanish?"VER MAPAS":"VIEW MAPS",new Rect(72,435,348,76),ShowMapSkins,true,24);return;
            }
            ShowCaseRewardPresentation(Array.Empty<string>(),receipt.Amounts,ShowLobbyDailyGift,
                GameText.Spanish?"RECURSOS OBTENIDOS":"RESOURCES RECEIVED",false,"Daily gift reward","Close daily gift reward");
        }
        void DrawLobbyGift(Transform parent,Rect bounds,bool canOpen)
        {
            var root=HitArea(parent,"Gift artwork",bounds);
            var picture=Panel(root,"Gift pouch picture",new Rect(0,0,bounds.width,bounds.height),Color.clear,false);
            var graphic=picture.gameObject.AddComponent<CasePouchGraphic>();graphic.Configure(Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/blue"));graphic.raycastTarget=false;
            root.GetComponent<Image>().raycastTarget=canOpen;
            if(canOpen){var open=root.gameObject.AddComponent<Button>();open.onClick.AddListener(ClaimLobbyDailyGift);}
        }
    }
}
