using System;
using System.Linq;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // Presentation for an already committed purchase. Taps never mutate the wallet.
        void ShowPurchasedFactionCase(string worldId,Action reveal)
        {
            CloseModal();modal=Panel(CanvasRoot,"Purchased case opening",new Rect(0,0,540,960),new Color32(13,29,39,255));CaseBackdrop(modal);
            var glow=CaseGlow(modal,new Rect(10,220,520,520));
            var surface=HitArea(modal,"Tap purchased case",new Rect(0,0,540,960));
            var button=surface.gameObject.AddComponent<Button>();button.targetGraphic=surface.GetComponent<Image>();
            surface.gameObject.AddComponent<CaseScreenSurface>();
            var picture=Panel(modal,"Purchased case artwork",new Rect(60,255,420,450),Color.clear,false).gameObject.AddComponent<CasePouchGraphic>();
            picture.Configure(CaseArtwork(GuestPouchKind.Faction,worldId,null));
            surface.SetAsLastSibling();
            surface.gameObject.AddComponent<CaseOpeningController>().Configure(picture,null,button,()=>true,reveal,PlaySound,3,glow);
        }
        // The claim is already durable. The original tap starts the opening.
        // This layer owns visuals only and cannot submit another request.
        void ShowClaimedCaseOpening(Sprite artwork,Action reveal)
        {
            CloseModal();
            modal=Panel(CanvasRoot,"Claimed case opening",new Rect(0,0,540,960),new Color32(13,29,39,255));
            CaseBackdrop(modal);
            var glow=CaseGlow(modal,new Rect(10,220,520,520));
            var picture=Panel(modal,"Claimed case artwork",new Rect(60,255,420,450),Color.clear,false)
                .gameObject.AddComponent<CasePouchGraphic>();
            picture.Configure(artwork??Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/blue"));
            var surface=HitArea(modal,"Claimed case surface",new Rect(0,0,540,960));
            surface.gameObject.AddComponent<CaseScreenSurface>();
            var owner=modal;
            var flow=surface.gameObject.AddComponent<CaseOpeningController>();
            flow.Configure(picture,null,null,()=>true,()=>{if(modal==owner)reveal?.Invoke();},PlaySound,1,glow);
            flow.Tap();
        }
        void CaseBackdrop(RectTransform parent)
        {
            var back=Panel(parent,"Case soft backdrop",new Rect(0,0,540,960),Color.clear,false);
            back.gameObject.AddComponent<CaseScreenSurface>();
            back.gameObject.AddComponent<CaseRewardBackdrop>().raycastTarget=false;
        }
        CaseCelebrationGraphic CaseGlow(Transform parent,Rect bounds)
        {
            var area=Panel(parent,"Case reward light",bounds,Color.clear,false);
            var glow=area.gameObject.AddComponent<CaseCelebrationGraphic>();glow.raycastTarget=false;return glow;
        }
        void ShowCaseRewardPresentation(string[] characterIds,PlayerMachineAmount[] amounts,Action after,string title,
            bool upgraded=false,string modalName="Pouch room reward",string continueName="Continue after pouch reward")
        {
            characterIds=characterIds??Array.Empty<string>();amounts=amounts??Array.Empty<PlayerMachineAmount>();
            if(characterIds.Length>3)
            {
                var remaining=characterIds.Skip(3).ToArray();var rewards=amounts;
                ShowCaseRewardPresentation(characterIds.Take(3).ToArray(),Array.Empty<PlayerMachineAmount>(),
                    ()=>ShowCaseRewardPresentation(remaining,rewards,after,title,upgraded,modalName,continueName),title,upgraded,modalName,continueName);
                return;
            }
            if(characterIds.Length>0&&amounts.Length>0)
            {
                var resources=amounts;var next=after;
                after=()=>ShowCaseRewardPresentation(Array.Empty<string>(),resources,next,
                    GameText.Spanish?"RECURSOS OBTENIDOS":"RESOURCES RECEIVED",false,modalName,continueName);
                amounts=Array.Empty<PlayerMachineAmount>();
            }
            CloseModal();modal=Panel(CanvasRoot,modalName,new Rect(0,0,540,960),new Color32(13,29,39,255));CaseBackdrop(modal);
#if !ERONYA_BOT_BETA
            if(characterIds.Length==1)
            {
                // Receipts start neutral. Only a confirmed new character receives the unlock heading.
                var heading=LobbyNumber(modal,GameText.Spanish?"RECOMPENSA":"REWARD",new Rect(28,98,484,60),31,LobbyPaper);
                heading.name="Character reward title";FitLobbyAmount(heading,31,19);
            }
            else
#endif
            if(!string.IsNullOrEmpty(title))LobbyNumber(modal,title,new Rect(30,98,480,60),31,LobbyPaper);
            var glow=CaseGlow(modal,new Rect(10,170,520,520));
            var items=Panel(modal,"Pouch room reward artwork",new Rect(18,240,504,350),Color.clear,false);
            if(characterIds.Length>0)
            {
                int count=Math.Min(characterIds.Length,3);float width=504f/count;
                for(int i=0;i<count;i++)
                {
                    string id=characterIds[i];float height=count==1?306:234;
                    var card=Panel(items,"Case character "+id,new Rect(i*width,0,width,350),Color.clear,false);
                    Figure(card,id,new Rect(5,count==1?0:54,width-10,height),false);
                    LobbyNumber(card,Match.Config.Get(id)?.DisplayName??id,new Rect(0,304,width,38),count==1?30:23,LobbyPaper).name=count==1?"Pouch room reward character":"Case character name "+id;
                }
            }
            else if(amounts.Length>0)
            {
                int count=Math.Min(amounts.Length,3);float width=504f/count;
                // Keep the approved glow and arrival, centered in the physical screen.
                var centre=Panel(modal,"Case resource centre",new Rect(0,0,540,960),Color.clear,false);
                centre.gameObject.AddComponent<CaseScreenSurface>();
                var light=(RectTransform)glow.transform;light.SetParent(centre,false);
                light.anchorMin=light.anchorMax=light.pivot=new Vector2(.5f,.5f);light.anchoredPosition=Vector2.zero;
                items.SetParent(centre,false);items.anchorMin=items.anchorMax=new Vector2(.5f,.5f);
                items.pivot=new Vector2(.5f,1);items.anchoredPosition=new Vector2(0,count==1?110:120);
                if(amounts.Length>3)
                {
                    var remaining=amounts.Skip(3).ToArray();var next=after;
                    after=()=>ShowCaseRewardPresentation(Array.Empty<string>(),remaining,next,title,false,modalName,continueName);
                }
                for(int i=0;i<count;i++)
                {
                    var amount=amounts[i];float size=count==1?192:112;
                    var card=Panel(items,"Case currency "+i,new Rect(i*width,0,width,350),Color.clear,false);
                    HeaderImage(card,VendingCurrencyIcon(amount.Currency),new Rect((width-size)/2,count==1?14:64,size,size));
                    LobbyNumber(card,"+"+amount.Amount,new Rect(0,234,width,70),count==1?52:32,LobbyPaper).name="Pouch room reward amount";
                }
            }
            var surface=HitArea(modal,continueName,new Rect(0,0,540,960));
            surface.gameObject.AddComponent<CaseScreenSurface>();
            var button=surface.gameObject.AddComponent<Button>();button.targetGraphic=surface.GetComponent<Image>();
            button.onClick.AddListener(()=>{if(!button.interactable)return;button.interactable=false;PlaySound("UI_cofre_cerrar");after?.Invoke();});
            items.gameObject.AddComponent<CaseRewardArrival>().Configure(items,0,glow,button);
        }
    }

    // Keep taps and the soft backdrop edge to edge while artwork retains its
    // centered portrait coordinates. This also follows safe-area/layout changes.
    sealed class CaseScreenSurface : MonoBehaviour
    {
        void OnEnable()=>LateUpdate();
        void LateUpdate()
        {
            var rect=(RectTransform)transform;
            var parent=rect.parent as RectTransform;
            if(parent==null)return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,Vector2.zero,null,out var bottom);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,new Vector2(Screen.width,Screen.height),null,out var top);
            rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.zero;
            rect.anchoredPosition=bottom-parent.rect.min;
            rect.sizeDelta=top-bottom;
        }
    }

}
