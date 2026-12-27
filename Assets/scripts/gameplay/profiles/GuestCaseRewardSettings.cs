using System;
using UnityEngine;

namespace MonsterPouch.Gameplay.Profiles
{
    [CreateAssetMenu(menuName="Monster Pouch/Case reward weights")]
    public sealed class GuestCaseRewardSettings:ScriptableObject
    {
        [Min(0)] public int PouchRoomResetsPerUtcDay=10;
        [Tooltip("Temporary direct reset without an ad. Disable when rewarded ads are enabled.")]
        public bool PouchRoomProvisionalResetWithoutAd=false;
        [Min(1)] public int EronyaCharacterWeight=3;
        [Min(1)] public int LegacyCharacterWeight=1;
        public void Apply()
        {
            if(PouchRoomResetsPerUtcDay<0)throw new ArgumentException("The daily pouch-room reset limit cannot be negative.");
            if(EronyaCharacterWeight<=0||LegacyCharacterWeight<=0||(long)EronyaCharacterWeight+LegacyCharacterWeight>int.MaxValue)
                throw new ArgumentException("Case character group weights must be positive and fit Int32.");
            GuestPouchRoomPolicy.ResetsPerUtcDay=PouchRoomResetsPerUtcDay;
            GuestPouchRoomPolicy.ProvisionalResetWithoutAd=PouchRoomProvisionalResetWithoutAd;
            GuestProgressionCatalogue.NewCharacterGroupWeight=EronyaCharacterWeight;
            GuestProgressionCatalogue.LegacyCharacterGroupWeight=LegacyCharacterWeight;
        }
    }
}
