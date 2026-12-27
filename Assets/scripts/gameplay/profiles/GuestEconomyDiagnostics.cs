using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace MonsterPouch.Gameplay.Profiles
{
    // Explicit, local QA diagnostic. No network analytics, device/account ID,
    // purchase token or raw receipt is sent or printed. Release calls are removed.
    public static class GuestEconomyDiagnostics
    {
        [Serializable] public sealed class Record {
            public int Version=1;
            public string Event,EventId,Source,ProductType,FactionId,CharacterId,Method;
            public long Earth,Sun,Saturn;
            public bool Guaranteed;
        }
        public static bool Enabled {get;set;}
        static readonly HashSet<string> Emitted=new HashSet<string>(StringComparer.Ordinal);
        public static void ResetSession(){Enabled=false;Emitted.Clear();}
        static string Key(string kind,string receipt) {
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(kind+":"+receipt))).Replace("-","").ToLowerInvariant();
        }
        static Record Make(string kind,string receipt,string source) => new Record {Event=kind,EventId=Key(kind,receipt),Source=source};
        static void Amounts(Record r,IEnumerable<MonsterPouch.Gameplay.Machines.PlayerMachineAmount> amounts) {
            foreach(var amount in amounts??Enumerable.Empty<MonsterPouch.Gameplay.Machines.PlayerMachineAmount>()) {
                if(amount.Currency==PermanentCurrency.Earthcoins)r.Earth=checked(r.Earth+amount.Amount);
                else if(amount.Currency==PermanentCurrency.Suncoins)r.Sun=checked(r.Sun+amount.Amount);
                else r.Saturn=checked(r.Saturn+amount.Amount);
            }
        }
        public static Record[] Snapshot(LocalGuestProfile p) {
            if(p==null)throw new ArgumentNullException(nameof(p));var rows=new List<Record>();
            foreach(var wallet in p.WalletEvents) {
                var r=Make(wallet.Amounts.Any(a=>a.Amount<0)?"economy_spend":"economy_reward_granted",wallet.Id,wallet.Kind.ToString());Amounts(r,wallet.Amounts);rows.Add(r);
                if(wallet.ShopReceipt!=null) {
                    var shop=wallet.ShopReceipt;r.ProductType=shop.Offer.Kind.ToString();r.FactionId=shop.Offer.WorldId;r.Method=shop.Request.Payment.ToString();
                    if(shop.Offer.Kind==GuestShopOfferKind.FactionMachine) {
                        var spin=Make("machine_spin",wallet.Id,"earned-local");spin.FactionId=shop.Offer.WorldId;spin.Guaranteed=shop.GuaranteedCharacter;spin.Method=r.Method;rows.Add(spin);
                    }
                }
            }
            foreach(var reward in p.EconomyRewardReceipts) {
                var r=Make("offer_claim",reward.SourceId,"earned-local");Amounts(r,reward.Amounts);rows.Add(r);
            }
            foreach(var pouch in p.EconomyPouches) {
                var r=Make("pouch_earned",pouch.Instance.Id,"earned-local");r.ProductType=pouch.Table.Id;r.FactionId=pouch.Instance.WorldId;rows.Add(r);
            }
            foreach(var pouch in p.Pouches) {
                var r=Make("pouch_earned",pouch.Id,"battle");r.ProductType=pouch.Kind.ToString();r.FactionId=pouch.WorldId;rows.Add(r);
            }
            foreach(var opening in p.PouchOpenings.Concat(p.EconomyOpenings)) {
                var r=Make("pouch_opened",opening.PouchId,"earned-local");r.CharacterId=opening.CharacterId;Amounts(r,opening.Amounts);rows.Add(r);
            }
            foreach(var unlock in p.CharacterUnlocks) {
                var r=Make("character_unlocked",unlock.ReceiptId,"earned-local");r.CharacterId=unlock.CharacterId;r.FactionId=EconomyCharacterCatalog.FactionOf(unlock.CharacterId);rows.Add(r);
            }
            foreach(var gift in p.DailyGiftReceipts)rows.Add(Make("daily_gift_claim","daily-"+gift.Ordinal,"recurring"));
            foreach(var gift in p.WalletEvents.Where(w=>w.Kind==GuestWalletEventKind.FirstWeek))rows.Add(Make("daily_gift_claim",gift.Id,"welcome"));
            foreach(var road in p.ProgressionClaims)rows.Add(Make("road_claim",road.MilestoneId,"road"));
            foreach(var cycle in p.Challenges)foreach(var attempt in cycle.Progress.Attempts)foreach(var match in attempt.Matches) {
                var r=Make("challenge_result",match.Id,"challenge");r.Method=match.Won?"win":"loss";rows.Add(r);
            }
            foreach(var reset in p.PouchRoomResets)rows.Add(Make("ad_reward","pouch-"+reset.RequestId,"pouch-reset"));
            foreach(var cycle in p.Challenges)foreach(var admission in cycle.Admissions.Where(a=>a.Kind==GuestChallengeAdmissionKind.Ad))rows.Add(Make("ad_reward","challenge-"+admission.EntryId,"challenge-reset"));
            var balance=Make("economy_balance","revision-"+p.Revision,"earned-local");balance.Earth=p.FreeBalance(PermanentCurrency.Earthcoins);balance.Sun=p.FreeBalance(PermanentCurrency.Suncoins);balance.Saturn=p.FreeBalance(PermanentCurrency.Saturncoins);rows.Add(balance);
            // Scope opaque IDs across accounts without exposing the identity in output.
            foreach(var row in rows)row.EventId=Key(row.Event,p.ProfileId+":"+row.EventId);
            return rows.ToArray();
        }
        [System.Diagnostics.Conditional("UNITY_EDITOR"),System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void Committed(LocalGuestProfile profile) {
            if(!Enabled)return;
            try {
                foreach(var row in Snapshot(profile))if(Emitted.Add(row.EventId))Debug.Log("[MoE economy] "+JsonUtility.ToJson(row));
            } catch(Exception) {
                // Diagnostics may never turn a successful durable commit into a failed purchase.
                Debug.LogWarning("[MoE economy] Diagnostic snapshot unavailable.");
            }
        }
    }
}
