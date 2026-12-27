#if !ERONYA_BOT_BETA
using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        readonly HashSet<(string owner,string id)> celebratedMonsters=new HashSet<(string,string)>();

        // Only the first presentation of a newly granted character may
        // schedule a cinematic. Nothing here writes to a profile or a wallet.
        void CelebrateNewCharacter(string id,RectTransform roadCard=null)
        {
            if(string.IsNullOrEmpty(id))return;
            var definition=Match.Config.Get(id);
            if(definition==null)return;
            if(roadCard==null)
            {
                var heading=modal?.Find("Character reward title")?.GetComponent<Text>();
                if(heading!=null)heading.text=CharacterUnlockFlourish.Heading(definition,GameText.Spanish);
            }
            if(!CharacterUnlockFlourish.Supports(definition))return;
            var items=roadCard!=null?roadCard:modal?.Find("Pouch room reward artwork") as RectTransform;
            if(items==null||!items.gameObject.activeInHierarchy)return;
            var arrival=items.GetComponent<CaseRewardArrival>();
            if(arrival==null||!arrival.isActiveAndEnabled)return;
            var online=CurrentCanonicalLobbyProfile;
            string owner=online!=null?"online/"+online.UserId:"local/"+guestProfile?.ProfileId;
            if(!celebratedMonsters.Add((owner,id)))return;
            var container=RosterCharacterCard.Box(items.parent,"Monster discovery "+id,new Rect(0,0,540,960),Color.clear);
            container.gameObject.AddComponent<CaseScreenSurface>();
            var scene=container.gameObject.AddComponent<CharacterUnlockFlourish>();
            scene.Begin(id,audioSource,()=>PlaySound("UI_desbloquear"));
            arrival.BeforeReward(scene);
        }
    }

    // The reveal and the reward use one unscaled clock. The normal reward only
    // starts after the last hint, so its continue control never skips the reveal.
    public sealed class CharacterUnlockFlourish:MonoBehaviour
    {
        public string CharacterId {get;private set;}
        public float Length=>CharacterId=="kazuru"?2.44f:CharacterId=="anuik"?2.35f:2.12f;
        public const float Dissolve=.34f;
        public static string Heading(UnitDefinition unit,bool spanish)
        {
            bool citizen=EronyaRoster.IsId(unit.Id);
            if(unit.IsMonster)
                return citizen?(spanish?"LÍDER DESBLOQUEADO":"LEADER UNLOCKED"):
                    (spanish?"MONSTER DESBLOQUEADO":"MONSTER UNLOCKED");
            return citizen?(spanish?"ERONY DESBLOQUEADO":"ERONY UNLOCKED"):
                (spanish?"MASCOTA DESBLOQUEADA":"WHELP UNLOCKED");
        }
        public static bool Supports(UnitDefinition unit)
        {
            if(unit==null||!unit.IsMonster||EronyaRoster.IsId(unit.Id))return false;
            switch(unit.Id)
            {
                case "anuik":case "kazuru":case "popow":
                case "bugaloo":case "sepora":case "tauris":return true;
                default:return false;
            }
        }
        CanvasGroup opacity;
        Image silhouette;
        MonsterNightGraphic lights;
        AudioSource source;
        AudioClip signature;
        System.Action reveal;
        RectTransform area;
        float lastWidth,lastHeight,clock;
        bool sounded;

        internal void Begin(string id,AudioSource sound,System.Action onReveal)
        {
            CharacterId=id;source=sound;reveal=onReveal;
            if(source!=null&&source.volume>0)signature=Resources.Load<AudioClip>("MonsterPouch/Sfx/Combat/"+id+"_cast");
            area=(RectTransform)transform;
            opacity=gameObject.AddComponent<CanvasGroup>();
            opacity.blocksRaycasts=false;opacity.interactable=false;
            Layer("Moonlit clearing").gameObject.AddComponent<MonsterNightGraphic>().Setup(id,true);
            silhouette=Layer("Hidden monster").gameObject.AddComponent<Image>();
            silhouette.raycastTarget=false;silhouette.preserveAspect=true;
            silhouette.sprite=Resources.Load<Sprite>("MonsterPouch/UI/FrontIllustrations/"+id);
            silhouette.enabled=silhouette.sprite!=null;
            var rt=silhouette.rectTransform;
            rt.anchorMin=rt.anchorMax=rt.pivot=Vector2.one*.5f;
            lights=Layer("Monster signs").gameObject.AddComponent<MonsterNightGraphic>();
            lights.Setup(id,false);
            Sample(0);
        }
        RectTransform Layer(string label)
        {
            var r=RosterCharacterCard.Box(area,label,new Rect(),Color.clear);
            r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.pivot=Vector2.one*.5f;
            r.offsetMin=r.offsetMax=Vector2.zero;
            return r;
        }
        void LateUpdate()
        {
            if(area!=null&&(lastWidth!=area.rect.width||lastHeight!=area.rect.height))Pose();
        }
        void Pose()
        {
            lastWidth=area.rect.width;lastHeight=area.rect.height;
            float scale=MonsterNightGraphic.Scale(area.rect);
            MonsterNightGraphic.Position(CharacterId,clock,out var middle,out var size,out float density);
            silhouette.rectTransform.sizeDelta=Vector2.one*(size*scale);
            silhouette.rectTransform.anchoredPosition=middle*scale;
            silhouette.color=new Color(.011f,.017f,.070f,density);
        }
        internal void Sample(float seconds)
        {
            clock=seconds;float fade=Mathf.Clamp01((clock-Length)/Dissolve);
            opacity.alpha=1-Mathf.SmoothStep(0,1,fade);
            Pose();lights.Frame(clock);
            float cue=CharacterId=="kazuru"?.44f:CharacterId=="sepora"?.83f:CharacterId=="tauris"?1.41f:.72f;
            if(!sounded&&clock>=cue)
            {
                sounded=true;
                if(source!=null&&signature!=null&&source.isActiveAndEnabled)source.PlayOneShot(signature,.68f);
            }
            if(clock>=Length&&reveal!=null){var callback=reveal;reveal=null;callback();}
            if(fade>=1)gameObject.SetActive(false);
        }
        void OnDisable(){reveal=null;signature=null;source=null;}
    }
}
#endif
