using System;
using System.Collections.Generic;

namespace MonsterPouch.Local
{
    [Serializable]
    public sealed class ShopMachineUnlockEntry
    {
        public string Id;
        public bool Unlocked;
    }

    // Presentation receipts only. Eligibility always comes from the current progress API.
    [Serializable]
    public sealed class ShopMachineUnlockState
    {
        public const string PreferencePrefix="monster-pouch.shop-machine-unlock.v1.";
        public static string PreferenceKey(string profileId) { return PreferencePrefix+profileId; }
        public bool Initialized;
        public List<string> Known=new List<string>();
        public List<string> Pending=new List<string>();
        public List<string> Presented=new List<string>();

        public bool Observe(IEnumerable<ShopMachineUnlockEntry> entries)
        {
            bool changed=!Initialized;
            if(Known==null)Known=new List<string>();
            if(Pending==null)Pending=new List<string>();
            if(Presented==null)Presented=new List<string>();
            foreach(var entry in entries)
            {
                if(entry==null||string.IsNullOrEmpty(entry.Id))continue;
                bool known=Known.Contains(entry.Id);
                if(!known){Known.Add(entry.Id);changed=true;}
                if(!entry.Unlocked||Presented.Contains(entry.Id)||Pending.Contains(entry.Id))continue;
                // On installation/migration, suppress already unlocked cabinets. The same
                // rule applies to newly added catalogue entries on an established account.
                if(!Initialized||!known)Presented.Add(entry.Id);
                else Pending.Add(entry.Id);
                changed=true;
            }
            Initialized=true;
            return changed;
        }

        public bool TryConsume(string machineId)
        {
            if(string.IsNullOrEmpty(machineId)||Pending==null||!Pending.Contains(machineId))return false;
            Pending.RemoveAll(id=>id==machineId);
            if(Presented==null)Presented=new List<string>();
            if(!Presented.Contains(machineId))Presented.Add(machineId);
            return true;
        }
    }
}
