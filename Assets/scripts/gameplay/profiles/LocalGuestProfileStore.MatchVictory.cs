using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfileStore
    {
        [Serializable] sealed class MatchVictoryInbox
        {
            public int Version=1;
            public List<GuestMatchVictoryRequest> Requests=new List<GuestMatchVictoryRequest>();
        }
        string MatchVictoryInboxPath=>Path.Combine(directory,"match-victory-pending.json");

#if ERONYA_BOT_BETA
        /// <summary>Journal only newly completed offline matches, never restored match history.</summary>
#else
        /// <summary>Journal ONLY a newly observed, full offline victory. Never call from match history.</summary>
#endif
        public GuestVendingResult QueueMatchVictory(GuestMatchVictoryRequest request)
        {
#if ERONYA_BOT_BETA
            if(!GuestMatchVictoryReward.EligibleForJournal(request))return VendingResult(GuestVendingStatus.InvalidRequest);
#else
            if(!GuestMatchVictoryReward.Eligible(request))return VendingResult(GuestVendingStatus.InvalidRequest);
#endif
            using(Lock())
            {
                var profile=LoadExisting();
                if(NeedsRecovery)return VendingResult(GuestVendingStatus.RecoveryRequired);
                if(profile==null)return VendingResult(GuestVendingStatus.MissingProfile);
                if(profile.ProfileId!=request.ProfileId)return VendingResult(GuestVendingStatus.Conflict);
                string id=GuestMatchVictoryReward.ReceiptId(request.MatchId);
                var prior=profile.WalletEvents.FirstOrDefault(e=>e.Id==id);
#if ERONYA_BOT_BETA
                var status=BetaResultStatus(profile,request,prior);
                if(status!=GuestVendingStatus.Ready)return VendingResult(status,profile,prior);
#else
                if(prior!=null)return VendingResult(prior.SourceId==GuestMatchVictoryReward.ApprovalId?
                    GuestVendingStatus.AlreadyApplied:GuestVendingStatus.Conflict,profile,prior);
#endif
                var inbox=ReadMatchVictoryInbox();
                if(inbox.Requests.Any(r=>r.ProfileId!=profile.ProfileId))return VendingResult(GuestVendingStatus.Conflict);
                var old=inbox.Requests.FirstOrDefault(r=>string.Equals(r.MatchId,request.MatchId,StringComparison.OrdinalIgnoreCase));
                if(old!=null)return VendingResult(old.SourceModeId==request.SourceModeId&&old.TrophyPolicyId==request.TrophyPolicyId&&old.PlayerWins==request.PlayerWins&&old.OpponentWins==request.OpponentWins?
                    GuestVendingStatus.Ready:GuestVendingStatus.Conflict,profile);
                inbox.Requests.Add(new GuestMatchVictoryRequest{ProfileId=request.ProfileId,MatchId=request.MatchId,
#if ERONYA_BOT_BETA
                    CompletedUtcTicks=request.CompletedUtcTicks==0?DateTime.UtcNow.Ticks:request.CompletedUtcTicks,
#endif
                    SourceModeId=request.SourceModeId,TrophyPolicyId=request.TrophyPolicyId,PlayerWins=request.PlayerWins,OpponentWins=request.OpponentWins});
                SaveMatchVictoryInbox(inbox);
                return VendingResult(GuestVendingStatus.Ready,profile);
            }
        }

#if ERONYA_BOT_BETA
        /// <summary>The completed match, currencies and case outcome share a single profile save.</summary>
        public GuestVendingResult RetryMatchVictoryRewards(string expectedProfileId,MatchConfig catalogue=null)
#else
        /// <summary>Victory receipt, both currencies and eligible bot trophies commit in one profile save.</summary>
        public GuestVendingResult RetryMatchVictoryRewards(string expectedProfileId,MatchConfig catalogue=null)
#endif
        {
            if(!Guid.TryParseExact(expectedProfileId,"N",out _))return VendingResult(GuestVendingStatus.InvalidRequest);
            using(Lock())
            {
                var profile=LoadExisting();
                if(NeedsRecovery)return VendingResult(GuestVendingStatus.RecoveryRequired);
                if(profile==null)return VendingResult(GuestVendingStatus.MissingProfile);
                if(profile.ProfileId!=expectedProfileId)return VendingResult(GuestVendingStatus.Conflict);
                var inbox=ReadMatchVictoryInbox();
                if(inbox.Requests.Any(r=>r.ProfileId!=profile.ProfileId))return VendingResult(GuestVendingStatus.Conflict);
                bool applied=false;
                while(inbox.Requests.Count>0)
                {
                    var request=inbox.Requests[0];string id=GuestMatchVictoryReward.ReceiptId(request.MatchId);
                    var prior=profile.WalletEvents.FirstOrDefault(e=>e.Id==id);
#if ERONYA_BOT_BETA
                    var status=BetaResultStatus(profile,request,prior);
                    if(status==GuestVendingStatus.Conflict)return VendingResult(status,profile);
                    if(status==GuestVendingStatus.Ready)
#else
                    if(prior!=null&&prior.SourceId!=GuestMatchVictoryReward.ApprovalId)return VendingResult(GuestVendingStatus.Conflict,profile);
                    if(prior==null)
#endif
                    {
                        var next=CloneVending(profile);
#if ERONYA_BOT_BETA
                        ApplyBetaBotResult(next,request);
                        if(GuestMatchVictoryReward.Eligible(request))
                        {
#endif
                        next.WalletEvents.Add(new GuestWalletEvent{Id=id,SourceId=GuestMatchVictoryReward.ApprovalId,
                            TimestampUtc=DateTime.UtcNow.ToString("O"),Kind=GuestWalletEventKind.FreeCredit,Amounts=GuestMatchVictoryReward.Amounts()});
#if ERONYA_BOT_BETA
                            if(request.SourceModeId==GuestTrophyRules.BotMode)
                            {
                                var pouch=RecordPouchVictoryCore(catalogue,GuestEconomyConfig.LoadDefault().CreatePouchConfiguration("general"),
                                    new GuestPouchVictoryRequest{
                                        MatchId=Guid.ParseExact(request.MatchId,"N").ToString("N"),SourceModeId=GuestTrophyRules.BotMode,
                                        Completed=true,Won=true,CompletedUtc=new DateTime(request.CompletedUtcTicks,DateTimeKind.Utc)},
                                    DateTime.UtcNow,PouchRoll,next);
                                // Granted, expired and quota/capacity outcomes all carry a final receipt.
                                // A transient clock or storage failure leaves the entire match pending.
                                if(pouch.VictoryReceipt==null)
                                    return VendingResult(GuestVendingStatus.NeedsConfiguration,profile,reason:pouch.Status.ToString());
                            }
                        }
#else
                        ApplyNewBotVictoryTrophies(next,request);
                        AwardMikoForBotWin(next,catalogue,request);
#endif
                        next.Revision=checked(next.Revision+1);Save(next);profile=next;applied=true;
                    }
#if ERONYA_BOT_BETA
                    // Replay sees the match receipt, even for a defeat without a wallet entry.
#else
                    // Crash after Save but before journal removal is harmless: retry sees the wallet receipt.
#endif
                    inbox.Requests.RemoveAt(0);SaveMatchVictoryInbox(inbox);
                }
                return VendingResult(applied?GuestVendingStatus.Committed:GuestVendingStatus.AlreadyApplied,profile);
            }
        }
        MatchVictoryInbox ReadMatchVictoryInbox()
        {
            if(!File.Exists(MatchVictoryInboxPath))return new MatchVictoryInbox();
            var envelope=JsonUtility.FromJson<Envelope>(File.ReadAllText(MatchVictoryInboxPath,Encoding.UTF8));
            if(envelope==null||envelope.Version!=1||string.IsNullOrEmpty(envelope.Payload)||Hash(envelope.Payload)!=envelope.Sha256)
                throw new InvalidDataException("Invalid pending match-victory journal. Existing data was preserved.");
            JObject root;
            try{root=JObject.Parse(envelope.Payload);}
            catch(Newtonsoft.Json.JsonException error){throw new InvalidDataException("Invalid pending match-victory JSON.",error);}
            RequireArray(root,"Requests");
            var inbox=JsonUtility.FromJson<MatchVictoryInbox>(envelope.Payload);
#if ERONYA_BOT_BETA
            if(inbox==null||inbox.Version!=1||inbox.Requests==null||inbox.Requests.Any(r=>
                !GuestMatchVictoryReward.EligibleForJournal(r)||r.CompletedUtcTicks==0)||
#else
            if(inbox==null||inbox.Version!=1||inbox.Requests==null||inbox.Requests.Any(r=>!GuestMatchVictoryReward.Eligible(r))||
#endif
                inbox.Requests.Select(r=>r.MatchId).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=inbox.Requests.Count)
                throw new InvalidDataException("Invalid pending match-victory records.");
            return inbox;
        }
        void SaveMatchVictoryInbox(MatchVictoryInbox inbox)
        {
            string payload=JsonUtility.ToJson(inbox);
            string encoded=JsonUtility.ToJson(new Envelope{Version=1,Payload=payload,Sha256=Hash(payload)});
            string temporary=Path.Combine(directory,"match-victory."+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {byte[] bytes=Encoding.UTF8.GetBytes(encoded);stream.Write(bytes,0,bytes.Length);stream.Flush(true);}
                if(File.Exists(MatchVictoryInboxPath))File.Replace(temporary,MatchVictoryInboxPath,null);
                else File.Move(temporary,MatchVictoryInboxPath);
            }
            finally{if(File.Exists(temporary))File.Delete(temporary);}
        }
    }
}
