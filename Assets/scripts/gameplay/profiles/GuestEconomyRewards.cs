using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using UnityEngine;

namespace MonsterPouch.Gameplay.Profiles
{
    [Serializable] public sealed class GuestEconomyPouchSpec
    {
        public string ProductId, WorldId;
        public int Count=1;
    }
    [Serializable] public sealed class GuestEconomyPouch
    {
        public string SourceId, AcquiredUtc;
        public GuestPouchInstance Instance;
        public GuestEconomyTable Table;
        public GuestEconomyCharacter[] Pool;
    }
    [Serializable] public sealed class GuestEconomyRewardReceipt
    {
        public string SourceId, Signature, TimestampUtc, ConfigSignature;
        public int ConfigVersion;
        public PlayerMachineAmount[] Amounts;
        public string[] PouchIds;
    }
    public sealed class GuestEconomyOdds
    {
        public GuestShopOddsRow[] Nominal, Effective;
        public decimal NominalCharacterPercentage=>Nominal.Where(r=>!string.IsNullOrEmpty(r.CharacterId)).Sum(r=>r.Percentage);
        public decimal EffectiveCharacterPercentage=>Effective.Where(r=>!string.IsNullOrEmpty(r.CharacterId)).Sum(r=>r.Percentage);
    }
    public static class GuestEconomyRewards
    {
        public const string Prefix="economy-v1:", OpenPrefix="economy-open:";
        [Serializable] sealed class RewardIntent { public PlayerMachineAmount[] Amounts;public GuestEconomyPouchSpec[] Pouches; }
        static string Intent(PlayerMachineAmount[] amounts,GuestEconomyPouchSpec[] pouches)=>
            GuestShopRules.Digest(JsonUtility.ToJson(new RewardIntent{Amounts=amounts,Pouches=pouches}));
        public static GuestEconomyRewardReceipt Apply(LocalGuestProfile profile,MatchConfig catalogue,GuestEconomyConfig input,
            string sourceId,PlayerMachineAmount[] amounts,GuestEconomyPouchSpec[] pouchSpecs,DateTime utc,Func<int,int> roll)
        {
            if(profile==null||!GuestPouchRules.Id(sourceId,80)||utc.Kind!=DateTimeKind.Utc||roll==null||amounts==null||pouchSpecs==null||
                amounts.Any(a=>a==null||a.Amount<=0||!Enum.IsDefined(typeof(PermanentCurrency),a.Currency))||
                amounts.Select(a=>a.Currency).Distinct().Count()!=amounts.Length||
                pouchSpecs.Any(p=>p==null||p.Count<1||p.Count>100)||amounts.Length==0&&pouchSpecs.Length==0)
                throw new ArgumentException("Invalid earned reward request.");
            string signature=Intent(amounts,pouchSpecs);
            var previous=profile.EconomyRewardReceipts.SingleOrDefault(r=>r.SourceId==sourceId);
            if(previous!=null){if(previous.Signature!=signature)throw new InvalidOperationException("Reward source reused for another intent.");return previous;}
            var config=input.Snapshot();EconomyCharacterCatalog.Validate(catalogue);
            if(profile.CollectionMode!=GuestCollectionMode.StarterInventory||profile.Starter==null||profile.HasLegacyAccess)
                throw new InvalidOperationException("Earned economy requires the local starter profile.");
            var created=new List<GuestEconomyPouch>();
            string timestamp=utc.ToString("O"),walletId=Prefix+sourceId;
            if(profile.WalletEvents.Any(w=>w.Id==walletId))throw new InvalidOperationException("Reward ledger conflict.");
            foreach(var spec in pouchSpecs)
            {
                var table=config.Table(spec.ProductId);
                if(table.Machine)throw new ArgumentException("Machine draws are purchases, not closed pouches.");
                var reached=GuestProgressionCatalogue.ReachedWorldIds(profile);
                var worlds=EconomyCharacterCatalog.Worlds.Where(w=>config.AllowDropsFromLockedFactions||reached.Contains(w.Id)).ToArray();
                if(spec.ProductId=="faction")
                {
                    worlds=worlds.Where(w=>w.Id==spec.WorldId).ToArray();
                    if(worlds.Length!=1)throw new ArgumentException("An earned faction case requires an accessible fixed faction.");
                }
                else if(!string.IsNullOrEmpty(spec.WorldId))throw new ArgumentException("General and Royal are not factions.");
                var pool=worlds.SelectMany(w=>w.CharacterIds).Select(id=>new GuestEconomyCharacter{Id=id,
                    Category=(int)EconomyCharacterCatalog.CategoryOf(catalogue.Get(id))}).OrderBy(p=>p.Id,StringComparer.Ordinal).ToArray();
                for(int n=0;n<spec.Count;n++)
                {
                    var order=pool.Select(p=>p.Id).ToArray();
                    for(int i=order.Length-1;i>0;i--){int j=Sample(roll,i+1);string old=order[i];order[i]=order[j];order[j]=old;}
                    string id="ep-"+GuestShopRules.Digest(sourceId+":"+created.Count).Substring(0,40);
                    created.Add(new GuestEconomyPouch{SourceId=sourceId,AcquiredUtc=timestamp,Table=table.Snapshot(),Pool=pool,
                        Instance=new GuestPouchInstance{Id=id,MatchId=walletId,Day=GuestPouchRules.Day(utc),SlotIndex=-1,
                            Kind=spec.ProductId=="faction"?GuestPouchKind.Faction:spec.ProductId=="royal"?GuestPouchKind.Royal:GuestPouchKind.Blue,
                            WorldId=spec.WorldId,BasicWorldIds=worlds.Select(w=>w.Id).ToArray(),CharacterOrder=order,
                            CharacterRoll=Sample(roll,10000),GroupRoll=Sample(roll,10000),ResourceRoll=Sample(roll,10000)}});
                }
            }
            // No mutation occurs until every component, sample and checked wallet sum is valid.
            foreach(var a in amounts)checked{long balance=profile.FreeBalance(a.Currency)+a.Amount;}
            var receipt=new GuestEconomyRewardReceipt{SourceId=sourceId,Signature=signature,TimestampUtc=timestamp,
                ConfigVersion=config.Version,ConfigSignature=config.Signature(),Amounts=amounts.Select(a=>new PlayerMachineAmount{Currency=a.Currency,Amount=a.Amount}).ToArray(),
                PouchIds=created.Select(p=>p.Instance.Id).ToArray()};
            if(amounts.Length>0)profile.WalletEvents.Add(new GuestWalletEvent{Id=walletId,SourceId=config.Id,TimestampUtc=timestamp,
                Kind=GuestWalletEventKind.FreeCredit,Amounts=receipt.Amounts});
            profile.EconomyPouches.AddRange(created);profile.EconomyRewardReceipts.Add(receipt);return receipt;
        }
        public static GuestEconomyPrize Resolve(GuestEconomyPouch pouch,string[] eligible)=>GuestEconomyResolver.Resolve(pouch.Table,
            pouch.Pool,eligible,pouch.Instance.CharacterRoll,pouch.Instance.ResourceRoll,pouch.Instance.GroupRoll,0);
        public static GuestEconomyOdds Odds(LocalGuestProfile profile,GuestEconomyPouch pouch)
        {
            string[] eligible=pouch.Instance.CharacterOrder.Where(id=>!profile.OwnsCharacter(id)).ToArray();
            return new GuestEconomyOdds{Nominal=GuestEconomyResolver.Odds(pouch.Table,pouch.Pool,eligible,false,true),
                Effective=GuestEconomyResolver.Odds(pouch.Table,pouch.Pool,eligible)};
        }
        internal static int Sample(Func<int,int> roll,int bound)
        {int result=roll(bound);if(result<0||result>=bound)throw new ArgumentException("Random provider returned an invalid sample.");return result;}
    }
    public sealed partial class LocalGuestProfile
    {
        public int EconomyConfigVersion=1;
        public List<GuestEconomyPouch> EconomyPouches=new List<GuestEconomyPouch>();
        public List<GuestPouchOpenReceipt> EconomyOpenings=new List<GuestPouchOpenReceipt>();
        public List<GuestEconomyRewardReceipt> EconomyRewardReceipts=new List<GuestEconomyRewardReceipt>();
        void UpgradeEconomySchema(int originalVersion)
        {
            if(originalVersion<16)
            {
                if(EconomyPouches!=null&&EconomyPouches.Count>0||EconomyOpenings!=null&&EconomyOpenings.Count>0||
                    EconomyRewardReceipts!=null&&EconomyRewardReceipts.Count>0)throw new InvalidDataException("Older schema cannot contain economy inventory.");
                EconomyPouches=new List<GuestEconomyPouch>();EconomyOpenings=new List<GuestPouchOpenReceipt>();
                EconomyRewardReceipts=new List<GuestEconomyRewardReceipt>();EconomyConfigVersion=1;
            }
        }
        void ValidateEconomyInventory()
        {
            if(EconomyConfigVersion!=1||EconomyPouches==null||EconomyOpenings==null||EconomyRewardReceipts==null)
                throw new InvalidDataException("Missing economy inventory.");
            var grants=new HashSet<string>(StringComparer.Ordinal);var acquired=new HashSet<string>(StringComparer.Ordinal);
            foreach(var receipt in EconomyRewardReceipts)
            {
                if(receipt==null||!GuestPouchRules.Id(receipt.SourceId,80)||!grants.Add(receipt.SourceId)||receipt.ConfigVersion!=1||
                    receipt.Signature==null||receipt.Signature.Length!=64||receipt.ConfigSignature==null||receipt.ConfigSignature.Length!=64||
                    !GuestPouchRules.Timestamp(receipt.TimestampUtc,out _)||receipt.Amounts==null||receipt.Amounts.Any(a=>a==null||a.Amount<=0)||
                    receipt.PouchIds==null||receipt.PouchIds.Distinct().Count()!=receipt.PouchIds.Length||
                    receipt.Amounts.Length==0&&receipt.PouchIds.Length==0)
                    throw new InvalidDataException("Invalid economy reward binding.");
                var wallet=WalletEvents.SingleOrDefault(w=>w.Id==GuestEconomyRewards.Prefix+receipt.SourceId);
                if(receipt.Amounts.Length>0?(wallet==null||wallet.Kind!=GuestWalletEventKind.FreeCredit||wallet.TimestampUtc!=receipt.TimestampUtc||!SameAmounts(wallet.Amounts,receipt.Amounts)):wallet!=null)
                    throw new InvalidDataException("Reward components must commit together.");
                foreach(string id in receipt.PouchIds)
                {
                    var pouch=EconomyPouches.SingleOrDefault(p=>p?.Instance?.Id==id);
                    if(!acquired.Add(id)||pouch==null||pouch.SourceId!=receipt.SourceId||pouch.AcquiredUtc!=receipt.TimestampUtc)
                        throw new InvalidDataException("Reward is missing a closed pouch.");
                }
            }
            foreach(var pouch in EconomyPouches)
            {
                var p=pouch?.Instance;
                if(p==null||!acquired.Contains(p.Id)||pouch.Table==null||pouch.Table.Machine||pouch.Pool==null||pouch.Pool.Length==0||
                    pouch.Pool.Any(c=>c==null||c.Category<0||c.Category>3||EconomyCharacterCatalog.FactionOf(c.Id)==null)||
                    pouch.Pool.Select(c=>c.Id).Distinct().Count()!=pouch.Pool.Length||p.CharacterOrder==null||
                    !p.CharacterOrder.OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(pouch.Pool.Select(c=>c.Id).OrderBy(x=>x,StringComparer.Ordinal))||
                    p.CharacterRoll<0||p.CharacterRoll>=10000||p.ResourceRoll<0||p.ResourceRoll>=10000||p.GroupRoll<0||p.GroupRoll>=10000||
                    p.Kind!=(pouch.Table.Id=="faction"?GuestPouchKind.Faction:pouch.Table.Id=="royal"?GuestPouchKind.Royal:GuestPouchKind.Blue)||
                    pouch.Table.Id=="faction"&&pouch.Pool.Any(c=>EconomyCharacterCatalog.FactionOf(c.Id)!=p.WorldId))
                    throw new InvalidDataException("Invalid closed economy pouch.");
                try{pouch.Table.Validate();}catch(ArgumentException error){throw new InvalidDataException("Invalid acquired economy table.",error);}
            }
            var opened=new HashSet<string>(StringComparer.Ordinal);var requests=new HashSet<string>(StringComparer.Ordinal);
            foreach(var opening in EconomyOpenings)
            {
                var pouch=EconomyPouches.SingleOrDefault(p=>p.Instance.Id==opening?.PouchId);
                if(opening==null||pouch==null||!opened.Add(opening.PouchId)||!GuestPouchRules.Id(opening.RequestId,80)||!requests.Add(opening.RequestId)||
                    opening.RewardRulesVersion!=4||opening.CharacterOwnedBefore||opening.EligibleCharacterIds==null||
                    !pouch.Instance.CharacterOrder.Where(opening.EligibleCharacterIds.Contains).SequenceEqual(opening.EligibleCharacterIds)||
                    pouch.Instance.CharacterOrder.Except(opening.EligibleCharacterIds).Any(id=>!OwnsCharacter(id))||
                    !GuestPouchRules.Timestamp(opening.TimestampUtc,out var utc)||utc<DateTime.Parse(pouch.AcquiredUtc,null,System.Globalization.DateTimeStyles.RoundtripKind))
                    throw new InvalidDataException("Invalid economy opening.");
                var prize=GuestEconomyRewards.Resolve(pouch,opening.EligibleCharacterIds);string id=GuestEconomyRewards.OpenPrefix+opening.RequestId;
                if((prize.CharacterId??string.Empty)!=(opening.CharacterId??string.Empty)||!SameAmounts(prize.Amounts,opening.Amounts)||
                    (prize.CharacterId!=null)!=(opening.RewardKind==GuestPouchRewardKind.Character))throw new InvalidDataException("Opening differs from acquired rolls.");
                var wallet=WalletEvents.SingleOrDefault(w=>w.Id==id);var unlock=CharacterUnlocks.SingleOrDefault(c=>c.ReceiptId==id);
                if(prize.CharacterId!=null?(unlock==null||unlock.CharacterId!=prize.CharacterId||unlock.Source!=GuestUnlockSource.NormalPouch||unlock.TimestampUtc!=opening.TimestampUtc||wallet!=null):
                    (wallet==null||wallet.Kind!=GuestWalletEventKind.FreeCredit||!SameAmounts(wallet.Amounts,prize.Amounts)||wallet.TimestampUtc!=opening.TimestampUtc||unlock!=null))
                    throw new InvalidDataException("Opening and reward did not commit together.");
            }
            if(WalletEvents.Any(w=>w.Id.StartsWith(GuestEconomyRewards.Prefix,StringComparison.Ordinal)&&!grants.Contains(w.Id.Substring(GuestEconomyRewards.Prefix.Length))||
                w.Id.StartsWith(GuestEconomyRewards.OpenPrefix,StringComparison.Ordinal)&&!requests.Contains(w.Id.Substring(GuestEconomyRewards.OpenPrefix.Length)))||
                CharacterUnlocks.Any(c=>c.ReceiptId.StartsWith(GuestEconomyRewards.OpenPrefix,StringComparison.Ordinal)&&!requests.Contains(c.ReceiptId.Substring(GuestEconomyRewards.OpenPrefix.Length))))
                throw new InvalidDataException("Orphan economy receipt.");
        }
    }
    public sealed partial class LocalGuestProfileStore
    {
        public GuestPouchRoomResult GrantEconomyReward(MatchConfig catalogue,GuestEconomyConfig config,string sourceId,
            PlayerMachineAmount[] amounts,GuestEconomyPouchSpec[] pouches,DateTime utc)
        {
            using(Lock())
            {
                var profile=LoadExisting();if(NeedsRecovery)return PouchResult(GuestPouchRoomStatus.RecoveryRequired);
                if(profile==null)return PouchResult(GuestPouchRoomStatus.MissingProfile);
                var next=CloneVending(profile);bool retry=next.EconomyRewardReceipts.Any(r=>r.SourceId==sourceId);
                try{GuestEconomyRewards.Apply(next,catalogue,config,sourceId,amounts,pouches,utc,ShopRandom);}
                catch(ArgumentException error){return PouchResult(GuestPouchRoomStatus.InvalidRequest,profile,reason:error.Message);}
                catch(InvalidOperationException error){return PouchResult(GuestPouchRoomStatus.Conflict,profile,reason:error.Message);}
                if(!retry){next.Revision=checked(next.Revision+1);Save(next);}
                return PouchResult(retry?GuestPouchRoomStatus.AlreadyApplied:GuestPouchRoomStatus.Granted,retry?profile:next);
            }
        }
        public GuestPouchRoomResult OpenEconomyPouch(MatchConfig catalogue,string pouchId,string operationId,DateTime utc)
        {
            if(!GuestPouchRules.Id(operationId,80)||utc.Kind!=DateTimeKind.Utc)return PouchResult(GuestPouchRoomStatus.InvalidRequest);
            using(Lock())
            {
                var profile=LoadExisting();if(NeedsRecovery)return PouchResult(GuestPouchRoomStatus.RecoveryRequired);
                if(profile==null)return PouchResult(GuestPouchRoomStatus.MissingProfile);
                var priorRequest=profile.EconomyOpenings.SingleOrDefault(o=>o.RequestId==operationId);
                if(priorRequest!=null&&priorRequest.PouchId!=pouchId)return PouchResult(GuestPouchRoomStatus.Conflict,profile);
                var prior=profile.EconomyOpenings.SingleOrDefault(o=>o.PouchId==pouchId);
                if(prior!=null)return PouchResult(GuestPouchRoomStatus.AlreadyApplied,profile,opening:prior);
                var pouch=profile.EconomyPouches.SingleOrDefault(p=>p.Instance.Id==pouchId);
                if(pouch==null)return PouchResult(GuestPouchRoomStatus.InvalidRequest,profile);
                if(utc<DateTime.Parse(pouch.AcquiredUtc,null,System.Globalization.DateTimeStyles.RoundtripKind))return PouchResult(GuestPouchRoomStatus.ClockRollback,profile);
                if(catalogue==null||pouch.Pool.Any(p=>catalogue.Get(p.Id)==null))return PouchResult(GuestPouchRoomStatus.NeedsConfiguration,profile);
                var next=CloneVending(profile);var eligible=pouch.Instance.CharacterOrder.Where(id=>!profile.OwnsCharacter(id)).ToArray();
                var prize=GuestEconomyRewards.Resolve(pouch,eligible);string id=GuestEconomyRewards.OpenPrefix+operationId,timestamp=utc.ToString("O");
                if(next.WalletEvents.Any(w=>w.Id==id)||next.CharacterUnlocks.Any(c=>c.ReceiptId==id)||next.AbilityUnlocks.Any(c=>c.ReceiptId==id))
                    return PouchResult(GuestPouchRoomStatus.Conflict,profile);
                var receipt=new GuestPouchOpenReceipt{RequestId=operationId,PouchId=pouchId,TimestampUtc=timestamp,RewardRulesVersion=4,
                    EligibleCharacterIds=eligible,CharacterId=prize.CharacterId,Amounts=prize.Amounts,
                    RewardKind=prize.CharacterId!=null?GuestPouchRewardKind.Character:GuestPouchRewardKind.Resources};
                if(prize.CharacterId!=null){next.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt{ReceiptId=id,CharacterId=prize.CharacterId,
                    Source=GuestUnlockSource.NormalPouch,TimestampUtc=timestamp});EnsureCharacterTricks(next,catalogue,prize.CharacterId,GuestUnlockSource.NormalPouch,timestamp);}
                else next.WalletEvents.Add(new GuestWalletEvent{Id=id,SourceId="economy-pouch:"+pouch.Table.Id,TimestampUtc=timestamp,Kind=GuestWalletEventKind.FreeCredit,Amounts=prize.Amounts});
                next.EconomyOpenings.Add(receipt);next.Revision=checked(next.Revision+1);Save(next);
                return PouchResult(GuestPouchRoomStatus.Opened,next,opening:receipt);
            }
        }
    }
}
