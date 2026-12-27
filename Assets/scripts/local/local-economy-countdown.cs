using System;
using System.Collections;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Presentation only. Domain policies remain the authority for availability.
    public static class EconomyCountdownFormat
    {
        static long Seconds(TimeSpan remaining) => (long)Math.Ceiling(Math.Max(0,remaining.TotalSeconds));
        public static string HoursMinutesSeconds(TimeSpan remaining)
        {
            long seconds=Seconds(remaining);
            return (seconds/3600).ToString("00",CultureInfo.InvariantCulture)+"h "+
                (seconds/60%60).ToString("00",CultureInfo.InvariantCulture)+"m "+
                (seconds%60).ToString("00",CultureInfo.InvariantCulture)+"s";
        }
        public static string DaysHours(TimeSpan remaining)
        {
            long seconds=Seconds(remaining);
            return (seconds/86400).ToString(CultureInfo.InvariantCulture)+"d "+
                (seconds/3600%24).ToString("00",CultureInfo.InvariantCulture)+"h "+
                (seconds/60%60).ToString("00",CultureInfo.InvariantCulture)+"m "+
                (seconds%60).ToString("00",CultureInfo.InvariantCulture)+"s";
        }
    }

    public sealed partial class LocalGameUI
    {
        Text EconomyCountdownLabel(Transform parent,string name,Rect bounds)
        {
            var root=Panel(parent,name,bounds,Color.clear,false);
            const float gap=3;
            float size=Mathf.Min(21,bounds.height),inset=size+gap;
            // Reserve the icon once so the whole run stays centred, even with best fit.
            var label=LobbyNumber(root,"",new Rect(inset,0,bounds.width-inset,bounds.height),17,LobbyPaper);
            label.name="Time remaining";label.raycastTarget=false;
            label.resizeTextForBestFit=true;label.resizeTextMinSize=13;label.resizeTextMaxSize=17;
            AttachCountdownClock(label,size,gap,afterText:false);
            return label;
        }

        void BindDailyGiftCountdown(RectTransform box,bool canClaim)
        {
            if(dailyGiftError!=null||guestProfile==null)return;
            var label=EconomyCountdownLabel(box,"Daily gift countdown",new Rect(20,670,452,24));
            StartCoroutine(UpdateDailyGiftCountdown(modal,label,DateTime.UtcNow.Date.AddDays(1),canClaim));
        }

        IEnumerator UpdateDailyGiftCountdown(RectTransform owner,Text label,DateTime boundary,bool canClaim)
        {
            var refresh=new WaitForSecondsRealtime(1);
            while(owner!=null&&modal==owner&&owner.gameObject.activeInHierarchy&&label!=null)
            {
                var now=DateTime.UtcNow;
                label.text=(canClaim?(GameText.Spanish?"Reinicio diario en ":"Daily reset in "):
                    (GameText.Spanish?"Siguiente regalo en ":"Next gift in "))+EconomyCountdownFormat.HoursMinutesSeconds(boundary-now);
                // Never claim on a timer. Reopening reads persisted state and rebuilds buttons.
                if(now>=boundary&&!firstWeekBusy){ShowLobbyDailyGift();yield break;}
                yield return refresh;
            }
        }
    }
}
