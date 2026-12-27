using System.Threading.Tasks;
using System;
using UnityEngine;

namespace MonsterPouch.Local
{
    public static class ServiceEntryGuard
    {
        public static ServiceStatusGate Current { get; internal set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset(){Current=null;}
#if ERONYA_BOT_BETA
        public static Task<bool> VerifyAsync()=>Task.FromResult(BetaInternetGate.VerifyEntry());
        public static bool StillPermitted=>BetaInternetGate.VerifyEntry();
#else
        static bool Bypass
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return !PlayUpdateGateModel.Applies(true,Application.identifier);
#else
                return true;
#endif
            }
        }
        public static Task<bool> VerifyAsync()=>Current!=null?Current.VerifyEntryAsync():Task.FromResult(Bypass);
        public static bool StillPermitted=>Current!=null?Current.EntryStillPermitted:Bypass;
#endif
        // Preserve synchronous bool tutorial APIs in Editor/dev. Production defers
        // the untouched start body until its fresh availability/Play check succeeds.
        public static bool RunWhenVerified(Func<bool> start)
        {
            var check=VerifyAsync();
            if(check.IsCompletedSuccessfully)return check.Result && StillPermitted && start();
            _=FinishVerified(check,start);return false;
        }
        static async Task FinishVerified(Task<bool> check,Func<bool> start)
        {
            try{if(await check && StillPermitted)start();}
            catch(Exception error){Debug.LogWarning("Training entry unavailable: "+error.GetType().Name);}
        }
    }
}
