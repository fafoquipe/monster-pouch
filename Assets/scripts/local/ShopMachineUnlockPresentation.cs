using System;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // No gameplay callbacks. Destruction, suspension and explicit skip all settle the art.
    public sealed class ShopMachineUnlockPresentation : MonoBehaviour
    {
        [Min(0)] public float AnticipationSeconds=.18f;
        [Min(.01f)] public float BreakSeconds=.24f;
        [Min(.01f)] public float FallSeconds=.48f;
        [Min(.01f)] public float LightSeconds=.62f;
        Image cabinet;
        ShopMachineChainGraphic chains;
        Mask silhouette;
        Func<bool> profileIsCurrent;
        Func<bool> consume;
        RectTransform viewport;
        readonly Vector3[] corners=new Vector3[4];
        float elapsed;
        bool playing,waiting;
        public bool IsPlaying=>playing;
        public float Duration=>AnticipationSeconds+BreakSeconds+Mathf.Max(FallSeconds,LightSeconds);
        public void Play(Image image,ShopMachineChainGraphic graphic,Func<bool> currentProfile)
        {
            cabinet=image;chains=graphic;profileIsCurrent=currentProfile;
            silhouette=image.GetComponent<Mask>();elapsed=0;waiting=false;consume=null;playing=true;
            Apply(0);
        }
        public void WaitUntilVisible(Image image,ShopMachineChainGraphic graphic,Func<bool> currentProfile,Func<bool> consumeReceipt,RectTransform view)
        {
            cabinet=image;chains=graphic;profileIsCurrent=currentProfile;consume=consumeReceipt;viewport=view;
            silhouette=image.GetComponent<Mask>();elapsed=0;waiting=true;playing=false;Apply(0);
        }
        bool Visible()
        {
            if(viewport==null)return true;
            cabinet.rectTransform.GetWorldCorners(corners);
            Vector3 min=viewport.InverseTransformPoint(corners[0]),max=min;
            for(int i=1;i<4;i++)
            {
                var point=viewport.InverseTransformPoint(corners[i]);
                min=Vector3.Min(min,point);max=Vector3.Max(max,point);
            }
            Rect r=viewport.rect;
            float area=Mathf.Max(.001f,(max.x-min.x)*(max.y-min.y));
            float width=Mathf.Max(0,Mathf.Min(max.x,r.xMax)-Mathf.Max(min.x,r.xMin));
            float height=Mathf.Max(0,Mathf.Min(max.y,r.yMax)-Mathf.Max(min.y,r.yMin));
            return width*height/area>=.6f;
        }
        void Update()
        {
            if(waiting)
            {
                if(cabinet==null||(profileIsCurrent!=null&&!profileIsCurrent())){Skip();return;}
                if(!Visible())return;
                waiting=false;
                if(consume==null||!consume()){Skip();return;}
                consume=null;playing=true;
                Apply(0);return;
            }
            if(!playing)return;
            if(profileIsCurrent!=null&&!profileIsCurrent()){Skip();return;}
            elapsed+=Time.unscaledDeltaTime;
            Apply(elapsed);
            if(elapsed>=Duration)Skip();
        }
        void Apply(float seconds)
        {
            float broken=Mathf.Clamp01((seconds-AnticipationSeconds)/Mathf.Max(.01f,BreakSeconds));
            float fall=Mathf.Clamp01((seconds-AnticipationSeconds-BreakSeconds)/Mathf.Max(.01f,FallSeconds));
            float light=Mathf.SmoothStep(0,1,Mathf.Clamp01((seconds-AnticipationSeconds-BreakSeconds)/Mathf.Max(.01f,LightSeconds)));
            if(chains!=null)chains.SetUnlockProgress(broken,fall);
            if(cabinet!=null)cabinet.color=Color.Lerp(new Color32(99,108,120,255),Color.white,light);
            // Free the detached links from the machine silhouette only after the lock opens.
            // The artwork viewport still clips them to this product card.
            if(silhouette!=null)silhouette.enabled=fall<=0;
        }
        public void Skip()
        {
            playing=waiting=false;
            if(cabinet!=null)cabinet.color=Color.white;
            if(chains!=null)chains.gameObject.SetActive(false);
            if(silhouette!=null)silhouette.enabled=false;
            profileIsCurrent=null;consume=null;
        }
        void OnDisable(){if(playing||waiting)Skip();}
        void OnApplicationPause(bool paused){if(paused&&(playing||waiting))Skip();}
    }

    public sealed partial class LocalGameUI
    {
        ShopMachineUnlockState ReadShopMachineUnlocks(string profileId)
        {
            string json=PlayerPrefs.GetString(ShopMachineUnlockState.PreferenceKey(profileId),"");
            if(string.IsNullOrEmpty(json))return new ShopMachineUnlockState();
            try{return JsonUtility.FromJson<ShopMachineUnlockState>(json)??new ShopMachineUnlockState();}
            catch(ArgumentException){return new ShopMachineUnlockState();}
        }
        static void SaveShopMachineUnlocks(string profileId,ShopMachineUnlockState state)
        {
            PlayerPrefs.SetString(ShopMachineUnlockState.PreferenceKey(profileId),JsonUtility.ToJson(state));
            PlayerPrefs.Save();
        }
        // Called on lobby wallet refresh, before the player needs to have visited the shop.
        // This optional presentation feature must never fail a wallet read or purchase.
        void ObserveShopMachineUnlocks()
        {
            if(guestProfile==null||guestProfileStore==null||guestProfileStore.NeedsRecovery)return;
            try
            {
                var state=ReadShopMachineUnlocks(guestProfile.ProfileId);
                var entries=LoadShopCatalogue().Offers.Where(o=>o.Kind==GuestShopOfferKind.FactionMachine)
                    .Select(o=>new ShopMachineUnlockEntry{Id=o.Id,Unlocked=guestProfile.HighestTrophies>=o.RequiredTrophies});
                if(state.Observe(entries))SaveShopMachineUnlocks(guestProfile.ProfileId,state);
            }
            catch(Exception error) when(VendingStorageError(error)||error is PlayerPrefsException)
            { Debug.LogWarning("Shop unlock presentation could not save its observation ("+error.GetType().Name+")."); }
        }
        bool ConsumeShopMachineUnlock(GuestShopOffer offer)
        {
            if(guestProfile==null||guestProfileStore==null||guestProfileStore.NeedsRecovery||guestProfile.HighestTrophies<offer.RequiredTrophies)return false;
            try
            {
                var state=ReadShopMachineUnlocks(guestProfile.ProfileId);
                if(!state.TryConsume(offer.Id))return false;
                // At-most-once presentation: flush before the first visible animated frame.
                SaveShopMachineUnlocks(guestProfile.ProfileId,state);
                return true;
            }
            catch(Exception error) when(VendingStorageError(error)||error is PlayerPrefsException)
            { Debug.LogWarning("Shop unlock presentation could not save its receipt ("+error.GetType().Name+").");return false; }
        }
        void PlayShopMachineUnlock(RectTransform cabinet,GuestShopOffer offer)
        {
            var root=Panel(cabinet,"Machine unlocking "+offer.WorldId,new Rect(0,0,cabinet.sizeDelta.x,cabinet.sizeDelta.y),Color.clear,false);
            var graphic=root.gameObject.AddComponent<ShopMachineChainGraphic>();graphic.Configure(offer.WorldId,1);
            string profileId=guestProfile.ProfileId;
            var scroll=cabinet.GetComponentInParent<ScrollRect>();
            cabinet.gameObject.AddComponent<ShopMachineUnlockPresentation>().WaitUntilVisible(cabinet.GetComponent<Image>(),graphic,
                ()=>guestProfile!=null&&guestProfile.ProfileId==profileId,()=>ConsumeShopMachineUnlock(offer),scroll==null?null:scroll.viewport);
        }
    }
}
