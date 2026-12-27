using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        IPlayerNameBinding playerNameSource;
        PlayerNameState playerNameCached;
        int playerNameGeneration;
        bool savingPlayerName;
        string PlayerDisplayName(string fallback)
        {
            if(playerNameSource!=null)return playerNameCached?.Name??PlayerNameHint();
            return PlayerPrefs.GetString(AccountPlayerNamePreference,fallback);
        }
        string PlayerNameHint()
        {
            string hint=PlayerNameState.Clean(PlayerPrefs.GetString(AccountPlayerNamePreference,"Player One"));
            return hint.Length==0?"Player One":hint;
        }
        void AttachPlayerName()
        {
            var source=PlazaEnabled?canonicalLobby?.NameBinding:null;
            if(ReferenceEquals(playerNameSource,source))return;
            playerNameSource=source;playerNameCached=null;savingPlayerName=false;
            int ticket=++playerNameGeneration;
            if(modal!=null&&modal.name=="Player name dialog")CloseModal();
            UpdatePlayerNameHeader();
            if(source!=null)_=SyncPlayerName(source,ticket);
        }
        void UpdatePlayerNameHeader()
        {
            if(canonicalLobbyTrophy==null)return;
            var slot=canonicalLobbyTrophy.transform.parent.Find("Lobby player name");
            if(slot!=null)slot.GetComponent<Text>().text=PlayerDisplayName("Player One");
        }
        bool NameCurrent(IPlayerNameBinding source,int ticket)=>this!=null&&!canonicalLobbyDisposed&&
            ticket==playerNameGeneration&&ReferenceEquals(source,playerNameSource)&&ReferenceEquals(source,canonicalLobby?.NameBinding);
        void ApplyNameView(PlayerNameState state)
        {
            if(playerNameCached!=null&&state.Revision<playerNameCached.Revision)return;
            playerNameCached=state;plazaDisplayName=state.Name;UpdatePlayerNameHeader();
        }
        async Task SyncPlayerName(IPlayerNameBinding source,int ticket)
        {
            try {
                var state=await source.NameViewAsync(PlayerNameHint(),CancellationToken.None);
                if(NameCurrent(source,ticket))ApplyNameView(state);
            }
            catch(Exception){/* An explicit edit always obtains a fresh quote. */}
        }
        static string NameText(string es,string en)=>GameText.Spanish?es:en;
        RectTransform NamePanel(float height)=>LobbyModal("Player name dialog",NameText("CAMBIAR NOMBRE","CHANGE NAME"),(960-height)/2,height,ShowSettings);
        void NameStatus(string message,bool retry)
        {
            var box=NamePanel(retry?350:258);
            LobbyNumber(box,message,new Rect(24,92,444,114),23,LobbyPaper);
            if(retry)
            {
                var again=LobbyButton(box,"Retry player name",new Rect(90,224,312,82),ShowLobbyRename,true);
                Label(again,NameText("REVISAR","REVIEW"),new Rect(8,8,296,66),26,LobbyInk,FontStyle.Bold);
            }
        }
        string GuestNameKey=>AccountPlayerNamePreference+".changes."+(guestProfile?.ProfileId??"guest");
        PlayerNameState GuestName()
        {
            string hint=PlayerNameHint();
            int stage=PlayerPrefs.GetInt(GuestNameKey,hint=="Player One"||hint=="Jugador"?0:1);
            return new PlayerNameState(GuestNameKey,hint,stage>0,stage<2,0,stage);
        }
        async void ShowPricedPlayerName()
        {
            if(savingPlayerName){NameStatus(NameText("Guardando…","Saving…"),true);return;}
            var source=canonicalLobby?.NameBinding;
            if(source==null)
            {
                if(UsesCanonicalLobbyProfile||canonicalLobby?.Busy==true||
                    canonicalLobby?.State==CanonicalLobbyProfileState.Unavailable||canonicalLobby?.State==CanonicalLobbyProfileState.MigrationRequired)
                {NameStatus(NameText("Conecta tu perfil para cambiar el nombre.","Connect your profile to change your name."),true);return;}
                DrawNameEditor(null,GuestName(),playerNameGeneration);
                return;
            }
            var ticket=++playerNameGeneration;
            NameStatus(NameText("Consultando perfil…","Loading profile…"),false);
            var view=modal;
            try
            {
                var state=await source.NameViewAsync(PlayerNameHint(),CancellationToken.None);
                if(!NameCurrent(source,ticket))return;
                ApplyNameView(state);
                if(view!=null&&modal==view)DrawNameEditor(source,state,ticket);
            }
            catch(Exception)
            {
                if(NameCurrent(source,ticket)&&view!=null&&modal==view)
                    NameStatus(NameText("Vuelve a consultar tu perfil.","Check your profile again."),true);
            }
        }
        void DrawNameEditor(IPlayerNameBinding source,PlayerNameState state,int ticket,string draft=null,bool taken=false)
        {
            var box=NamePanel(456);
            var view=modal;
            var field=Panel(box,"Player name",new Rect(24,108,444,78),new Color32(250,246,229,255),true);
            var input=field.gameObject.AddComponent<InputField>();
            var text=LobbyNumber(field,"",new Rect(14,11,416,56),26,LobbyInk,TextAnchor.MiddleLeft);
            input.textComponent=text;input.characterLimit=20;input.lineType=InputField.LineType.SingleLine;
            input.text=draft??state.Name;
            bool enough=state.Free||source!=null&&state.Balance>=PlayerNameState.Cost;
            var info=!state.Chosen?NameText("Elige tu nombre gratis.\nDespués tendrás un cambio gratis.","Choose your name for free.\nYour first change is also free."):
                state.Free?NameText("1 cambio gratis\nDespués, 100 Saturnkens por cambio.","1 free change\nThen 100 Saturnkens per change."):
                source==null?NameText("Conecta tu perfil para cambiar de nombre\npor 100 Saturnkens.","Connect your profile to rename\nfor 100 Saturnkens."):
                NameText("Saldo: ","Balance: ")+LobbyAccountSummary.Number(state.Balance)+" Saturnkens"+
                (enough?"":"\n"+NameText("Te faltan ","You need ")+(PlayerNameState.Cost-state.Balance)+NameText(" Saturnkens."," more Saturnkens."));
            var caption=LobbyNumber(box,info,new Rect(14,200,464,88),21,LobbyPaper);
            var button=LobbyButton(box,"Save player name",new Rect(74,314,344,90),()=>
            {
                string name=PlayerNameState.Clean(input.text);
                if(view==null||modal!=view||taken&&name==draft||name==state.Name||name.Length==0||!enough||savingPlayerName||ticket!=playerNameGeneration)return;
                if(state.Free)CommitPlayerName(source,state,ticket,name,false);
                else ConfirmPlayerName(source,state,ticket,name);
            },true,"UI_confirmar");
            if(state.Free)Label(button,NameText("GUARDAR GRATIS","SAVE FOR FREE"),new Rect(8,8,328,74),26,LobbyInk,FontStyle.Bold);
            else NameCostButton(button,NameText("CAMBIAR","CHANGE"));
            void Refresh(string value)
            {
                string next=PlayerNameState.Clean(value);
                bool conflict=taken&&string.Equals(next,draft,StringComparison.OrdinalIgnoreCase);
                caption.text=conflict?NameText("Ese nombre ya está en uso.\nPrueba otro.","That name is taken.\nTry another one."):next.Length==0?NameText("Escribe un nombre válido.","Enter a valid name."):info;
                button.GetComponent<Button>().interactable=enough&&!conflict&&next.Length>0&&next!=state.Name;
            }
            input.onValueChanged.AddListener(Refresh);Refresh(input.text);
        }
        void NameCostButton(RectTransform button,string action)
        {
            Label(button,action,new Rect(10,8,186,74),25,LobbyInk,FontStyle.Bold);
            HeaderImage(button,"saturnken",new Rect(196,20,49,49));
            LobbyNumber(button,"100",new Rect(246,8,76,74),30,LobbyInk);
        }
        void ConfirmPlayerName(IPlayerNameBinding source,PlayerNameState state,int ticket,string next)
        {
            if(!NameCurrent(source,ticket))return;
            var box=NamePanel(508);
            var view=modal;
            LobbyNumber(box,NameText("Nuevo nombre","New name"),new Rect(18,98,456,44),20,LobbyPaper);
            var title=LobbyNumber(box,next,new Rect(20,142,452,62),33,LobbyGold);
            FitLobbyAmount(title,33,14);
            LobbyNumber(box,NameText("Se descontarán 100 Saturnkens.","This costs 100 Saturnkens."),new Rect(12,208,468,54),21,LobbyPaper);
            var button=LobbyButton(box,"Confirm player name",new Rect(74,280,344,90),()=>{
                if(view!=null&&modal==view)CommitPlayerName(source,state,ticket,next,true);
            },true,"UI_confirmar");
            NameCostButton(button,NameText("CONFIRMAR","CONFIRM"));
            var cancel=LobbyButton(box,"Cancel player name",new Rect(90,382,312,78),()=>{
                if(view!=null&&view==modal&&NameCurrent(source,ticket))DrawNameEditor(source,state,ticket,next);
            });
            Label(cancel,NameText("CANCELAR","CANCEL"),new Rect(8,8,296,62),25,LobbyPaper,FontStyle.Bold);
        }
        async void CommitPlayerName(IPlayerNameBinding source,PlayerNameState state,int ticket,string next,bool confirmed)
        {
            if(savingPlayerName||ticket!=playerNameGeneration||confirmed==state.Free||next==state.Name)return;
            if(source==null)
            {
                var guest=GuestName();
                if(confirmed||!guest.Free||guest.Self!=state.Self||guest.Revision!=state.Revision||guest.Name!=state.Name||
                    UsesCanonicalLobbyProfile||canonicalLobby?.Busy==true)return;
                PlayerPrefs.SetInt(GuestNameKey,state.Chosen?2:1);
                PlayerPrefs.SetString(AccountPlayerNamePreference,next);PlayerPrefs.Save();
                RenderPage();ShowSettings();return;
            }
            if(!NameCurrent(source,ticket))return;
            savingPlayerName=true;
            NameStatus(NameText("Guardando…","Saving…"),false);var view=modal;
            try
            {
                var stateAfter=await source.RenameAsync(state,next,confirmed,CancellationToken.None);
                if(!NameCurrent(source,ticket))return;
                ApplyNameView(stateAfter);plazaNextRead=0;
                _=RefreshCanonicalLobbyProfileAsync();
                if(view!=null&&modal==view)ShowSettings();
            }
            catch(Exception ex)
            {
                if(!NameCurrent(source,ticket))return;
                var code=(ex as OnlineCanonicalProfileFault)?.Code;
                if(code=="plaza_name_taken")
                {
                    if(view!=null&&modal==view)DrawNameEditor(source,state,ticket,next,true);
                    return;
                }
                if(code!="plaza_invalid") {
                    await SyncPlayerName(source,ticket);
                    if(!NameCurrent(source,ticket))return;
                    _=RefreshCanonicalLobbyProfileAsync();
                }
                if(view==null||modal!=view)return;
                if(playerNameCached!=null&&playerNameCached.Revision>state.Revision&&playerNameCached.Name==next)
                {ShowSettings();return;}
                NameStatus(code=="plaza_invalid"?NameText("Elige otro nombre.","Choose another name."):
                    code=="plaza_insufficient"?NameText("Saldo insuficiente.","Insufficient balance."):
                    NameText("Revisa tu nombre y el saldo antes de continuar.","Check your name and balance before continuing."),true);
            }
            finally{if(NameCurrent(source,ticket))savingPlayerName=false;}
        }
    }
}
