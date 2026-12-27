using System;
using System.IO;
using System.Linq;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfile
    {
        public static string QuickTutorialReceipt(string module)=>"quick-tutorial:v1:"+module;
        public bool QuickTutorialPoolComplete=>QuickOnboarding&&QuickTutorialRewardOrder.All(OwnsCharacter);
        void ValidateQuickTutorialRewards()
        {
            if(QuickTutorialRewardOrder==null)throw new InvalidDataException("Missing tutorial reward pool.");
            if(!QuickOnboarding)
            {
                if(QuickTutorialRewardOrder.Count!=0)throw new InvalidDataException("Historical accounts cannot contain new tutorial reward pools.");
                return;
            }
            var pieces=new[]{"antidota","flo","rosie","kayon"};
            var monsters=new[]{"anuik","bugaloo","tauris","kazuru"};
            if(QuickTutorialRewardOrder.Count!=5||QuickTutorialRewardOrder.Distinct(StringComparer.Ordinal).Count()!=5||
                pieces.Any(id=>!QuickTutorialRewardOrder.Contains(id))||QuickTutorialRewardOrder.Count(monsters.Contains)!=1)
                throw new InvalidDataException("Invalid Naturalis tutorial reward pool.");
            foreach(var receipt in CharacterUnlocks.Where(r=>r.ReceiptId.StartsWith("quick-tutorial:v1:",StringComparison.Ordinal)))
            {
                string module=receipt.ReceiptId.Substring("quick-tutorial:v1:".Length);
                if(!QuickTutorialRewardOrder.Contains(receipt.CharacterId)||receipt.Source!=GuestUnlockSource.Tutorial||
                    (module==GuestTutorialModules.ProgressionCollection?
                        !TutorialPouches.Any(p=>p.CharacterId==receipt.CharacterId&&!string.IsNullOrEmpty(p.OpenedUtc)):
                        !GuestTutorialModules.CharacterMiniIds.Contains(module)||!CompletedMiniTutorialModules.Contains(module)))
                    throw new InvalidDataException("Uncommitted mini tutorial character reward.");
            }
        }
    }
}
