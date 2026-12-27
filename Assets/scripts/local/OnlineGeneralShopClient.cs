using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Transport + wire validation only. No pricing, draw, pity, local wallet or local profile writes.
    public sealed class OnlineGeneralShopClient : IDisposable
    {
        public const int MaxResponseBytes=786432, RequestTimeoutMilliseconds=20000;
        readonly IOnlineMatchResolverIdentity identity;
        readonly IOnlineAuthorityTransport transport;
        readonly OnlineCanonicalCatalogue catalogue;
        readonly string player;
        readonly object binding=new object();
        readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        bool disposed;
        public string Origin { get; }
        public string UserId { get; }
        public OnlineGeneralShopClient(string endpoint,IOnlineMatchResolverIdentity identity,OnlineCanonicalCatalogue catalogue,IOnlineAuthorityTransport transport=null)
        {
            Origin=ValidateOrigin(endpoint);this.identity=identity??throw new ArgumentNullException(nameof(identity));
            this.catalogue=catalogue??throw new ArgumentNullException(nameof(catalogue));player=identity.PlayerId;
            if(!OnlineCanonicalProfileWire.Player(player))throw new ArgumentException("frozen-ugs-identity-required");
            UserId="ugs:"+player;this.transport=transport??new OnlineAuthorityTransport(timeoutSeconds:20);
        }
        internal static string ValidateOrigin(string endpoint)
        {
            if(endpoint==null||endpoint.Any(c=>c<=32||c>=127)||!Uri.TryCreate(endpoint,UriKind.Absolute,out var uri)||
                uri.Scheme!=Uri.UriSchemeHttps||string.IsNullOrEmpty(uri.Host)||!string.IsNullOrEmpty(uri.UserInfo)||
                !string.IsNullOrEmpty(uri.Query)||!string.IsNullOrEmpty(uri.Fragment)||uri.AbsolutePath!="/")
                throw new ArgumentException("secure-general-shop-origin-required");
            return uri.GetLeftPart(UriPartial.Authority);
        }
        internal async Task<OnlineGeneralShopQuote> QuoteAsync(string offer,object quoteBinding,CancellationToken cancel)
        {
            if(!OnlineGeneralShopWire.Id(offer))throw new ArgumentException("general-shop-offer-required");
            var root=await SendAsync("quote","{\"offerId\":"+OnlineAuthorityJson.Quote(offer)+"}",cancel);
            try
            {
                root.Keys("schema,authority,status,enginePin,profileRevision,quote");Header(root);
                string pin=OnlineGeneralShopWire.Pin(root.Get("enginePin"),catalogue.Sha256);long revision=root.Get("profileRevision").Integer();
                var q=root.Get("quote");OnlineGeneralShopWire.Native(q,typeof(GuestShopQuote),true);OnlineGeneralShopWire.Require(q.Kind!='n');
                var snapshot=JsonConvert.DeserializeObject<GuestShopQuote>(q.Raw);
                OnlineGeneralShopWire.Require(snapshot!=null&&Enum.IsDefined(typeof(GuestShopStatus),snapshot.Status)&&root.Get("status").String()==snapshot.Status.ToString());
                // Refusals can omit the native offer/profile, so they cannot become a purchase capability.
                if(snapshot.Status==GuestShopStatus.Ready)
                {
                    var p=root.Get("enginePin");
                    OnlineGeneralShopWire.Require(snapshot.Offer!=null&&snapshot.Offer.Id==offer&&snapshot.Revision==revision&&
                        OnlineGeneralShopWire.NativeProfileId(snapshot.ProfileId)&&snapshot.CatalogueVersion==p.Get("catalogueVersion").Integer()&&
                        snapshot.CatalogueSignature==p.Get("catalogueSignature").String()&&snapshot.EligibleCharacterIds!=null&&
                        snapshot.EligibleCharacterIds.Length<=44&&snapshot.EligibleCharacterIds.Distinct(StringComparer.Ordinal).Count()==snapshot.EligibleCharacterIds.Length&&
                        snapshot.EligibleCharacterIds.All(id=>catalogue.Find(id)!=null&&snapshot.Offer.CharacterIds.Contains(id))&&
                        (string.IsNullOrEmpty(snapshot.CaseRewardSignature)||OnlineGeneralShopWire.Hex(snapshot.CaseRewardSignature,64,true)));
                    ValidateOffer(snapshot.Offer);
                }
                Guard();return new OnlineGeneralShopQuote(UserId,offer,revision,pin,q.Raw,quoteBinding);
            }
            catch(OnlineGeneralShopFault){throw;}
            catch(Exception){throw new OnlineGeneralShopFault("invalid-general-shop-response");}
        }
        internal async Task<OnlineGeneralShopPurchase> PurchaseAsync(OnlineGeneralShopIntent intent,CancellationToken cancel)
        {
            OnlineGeneralShopWire.Intent(intent);
            OnlineGeneralShopWire.Require(intent.UserId==UserId&&intent.Origin==Origin);
            var root=await SendAsync("purchase",intent.Body,cancel);
            try
            {
                root.Keys("schema,status,authority,receipt,profile");Header(root);string status=root.Get("status").String();
                OnlineGeneralShopWire.Require(status=="COMMITTED"||status=="ALREADY_APPLIED");
                var r=root.Get("receipt");r.Keys("schema,userId,request,enginePin,profileRevision,createdAt,walletReceipt,characterUnlocks,abilityUnlocks");
                long revision=r.Get("profileRevision").Integer();r.Get("createdAt").Integer();
                var request=r.Get("request");request.Keys("requestId,expectedRevision,offerId,payment,catalogueVersion,catalogueSignature,caseRewardSignature");
                var historicalPin=OnlineAuthorityJson.Parse(intent.Pin,2048);
                OnlineGeneralShopWire.Require(r.Get("schema").Integer()==1&&r.Get("userId").String()==UserId&&
                    OnlineGeneralShopWire.Stable(request)==OnlineGeneralShopWire.Stable(OnlineAuthorityJson.Parse(intent.Body,4096))&&
                    OnlineGeneralShopWire.Pin(r.Get("enginePin"),historicalPin.Get("characterCatalogueSha256").String())==intent.Pin&&revision==intent.ExpectedRevision+1);
                var profileNode=root.Get("profile");
                if(profileNode.Get("schema").Integer()==2)OnlineLegacyUnicode.Validate(profileNode);
                var profile=OnlineCanonicalProfileWire.Profile(profileNode,catalogue,UserId,binding,null,null);
                OnlineGeneralShopWire.Require(profile.Revision>=revision);
                var w=r.Get("walletReceipt");OnlineGeneralShopWire.Native(w,typeof(GuestWalletEvent));OnlineGeneralShopWire.Require(w.Kind!='n');
                var wallet=JsonUtility.FromJson<GuestWalletEvent>(w.Raw);var shop=wallet.ShopReceipt;var q=shop?.Request;
                OnlineGeneralShopWire.Require(wallet.Kind==GuestWalletEventKind.ShopPurchase&&wallet.Id==GuestShopRules.Prefix+intent.RequestId&&
                    wallet.SourceId==intent.CatalogueSignature&&OnlineGeneralShopWire.Timestamp(wallet.TimestampUtc)&&wallet.PermanentPolicyVersion==0&&
                    q!=null&&q.RequestId==intent.RequestId&&q.ProfileId==intent.ProfileId&&q.OfferId==intent.OfferId&&q.ExpectedRevision==intent.ExpectedRevision&&
                    q.Payment==intent.Payment&&q.CatalogueVersion==intent.CatalogueVersion&&q.CatalogueSignature==intent.CatalogueSignature&&
                    (string.IsNullOrEmpty(q.CaseRewardSignature)?null:q.CaseRewardSignature)==intent.CaseRewardSignature&&shop.Offer!=null&&
                    shop.Offer.Id==intent.OfferId&&shop.OfferSignature==intent.OfferSignature&&OnlineGeneralShopWire.OfferSignature(shop.Offer)==intent.OfferSignature);
                foreach(string key in new[]{"MachineId","MapId","SkinId","SkinProfileId","CharacterId","AbilityId","OwnershipBefore","Draw"})
                    OnlineGeneralShopWire.Require(OnlineGeneralShopWire.Neutral(w.Get(key)));
                OnlineGeneralShopWire.Amounts(w.Get("Amounts"),true);OnlineGeneralShopWire.Require(w.Get("Amounts").Array().Count>0);
                OnlineGeneralShopWire.Amounts(w.Get("ShopReceipt").Get("RewardAmounts"),false);ValidateOffer(shop.Offer);
                OnlineGeneralShopWire.Require(shop.RulesVersion>=0&&shop.RulesVersion<=2&&shop.CharacterRoll>=0&&shop.CharacterRoll<10000&&
                    shop.SelectionIndex>=0&&shop.SelectionIndex<10000&&shop.EconomyTypeRoll>=0&&shop.EconomyTypeRoll<10000&&
                    shop.MachineAttemptInCycle>=0&&shop.MachineAttemptInCycle<=4&&shop.EligibleCharacterIds!=null&&
                    shop.EligibleCharacterIds.Length<=shop.Offer.MaximumCharacterPool&&shop.EligibleCharacterIds.Distinct(StringComparer.Ordinal).Count()==shop.EligibleCharacterIds.Length&&
                    shop.EligibleCharacterIds.All(id=>shop.Offer.CharacterIds.Contains(id)));
                bool economy=shop.Offer.EconomyTable!=null&&!string.IsNullOrEmpty(shop.Offer.EconomyTable.Id);
                OnlineGeneralShopWire.Require((shop.RulesVersion==2)==economy&&(economy||shop.EconomyTypeRoll==0)&&
                    (shop.Offer.Kind==GuestShopOfferKind.FactionMachine&&shop.RulesVersion!=0||shop.MachineAttemptInCycle==0&&!shop.GuaranteedCharacter)&&
                    (string.IsNullOrEmpty(shop.CharacterId)?shop.RewardAmounts.Length>0:shop.EligibleCharacterIds.Contains(shop.CharacterId)&&shop.RewardAmounts.Length==0));
                if(intent.CaseRewardSignature!=null)
                {
                    OnlineGeneralShopWire.Require(shop.Case!=null&&shop.Case.Configuration!=null&&shop.CaseOpening!=null&&
                        shop.Offer.Kind==GuestShopOfferKind.FactionCase&&!economy&&shop.RulesVersion==1&&
                        shop.Case.Id=="shop-case-"+intent.RequestId&&shop.Case.MatchId==wallet.Id&&shop.CaseOpening.RequestId==intent.RequestId&&
                        shop.CaseOpening.PouchId==shop.Case.Id&&shop.CaseOpening.TimestampUtc==wallet.TimestampUtc&&
                        shop.Case.Day==wallet.TimestampUtc.Substring(0,10)&&shop.Case.SlotIndex==-1&&(int)shop.Case.Kind==3&&
                        shop.Case.WorldId==shop.Offer.WorldId&&shop.CaseOpening.RewardRulesVersion==2&&!shop.CaseOpening.CharacterOwnedBefore&&
                        (shop.CaseOpening.CharacterId??"")== (shop.CharacterId??"")&&
                        shop.CaseOpening.EligibleCharacterIds!=null&&shop.CaseOpening.EligibleCharacterIds.SequenceEqual(shop.EligibleCharacterIds)&&
                        OnlineGeneralShopWire.CaseSignature(shop.Case.Configuration,shop.Case.EronyaWeight,shop.Case.LegacyWeight)==intent.CaseRewardSignature);
                    OnlineGeneralShopWire.Amounts(w.Get("ShopReceipt").Get("CaseOpening").Get("Amounts"),false);
                }
                else
                {
                    var nativeShop=w.Get("ShopReceipt");
                    OnlineGeneralShopWire.Require((shop.Offer.Kind!=GuestShopOfferKind.FactionCase||economy)&&
                        EmptyCase(nativeShop.Get("Case"))&&OnlineGeneralShopWire.Neutral(nativeShop.Get("CaseOpening")));
                }
                ValidateUnlocks(r,wallet,profile);
                Guard();return new OnlineGeneralShopPurchase(status,intent.RequestId,profile,w.Raw);
            }
            catch(OnlineGeneralShopFault){throw;}
            catch(Exception){throw new OnlineGeneralShopFault("invalid-general-shop-response");}
        }
        void ValidateOffer(GuestShopOffer o)
        {
            OnlineGeneralShopWire.Require(o!=null&&OnlineGeneralShopWire.Id(o.Id)&&!string.IsNullOrWhiteSpace(o.NameEs)&&o.NameEs.Length<=80&&
                !string.IsNullOrWhiteSpace(o.NameEn)&&o.NameEn.Length<=80&&o.RequiredTrophies>=0&&o.EarthCost>=0&&o.SunCost>=0&&o.SaturnCost>0&&
                o.EarthCost<=OnlineCanonicalProfileWire.Max&&o.SunCost<=OnlineCanonicalProfileWire.Max&&o.SaturnCost<=OnlineCanonicalProfileWire.Max&&
                o.MaximumCharacterPool>=1&&o.MaximumCharacterPool<=44&&o.CharacterIds!=null&&o.CharacterIds.Length<=44&&
                o.CharacterChanceBasisPoints>=0&&o.CharacterChanceBasisPoints<=10000&&o.ProposedPityAfterAttempts>0&&o.CharacterCategories!=null&&
                (o.CharacterCategories.Length==0||o.CharacterCategories.Length==o.CharacterIds.Length)&&o.CharacterCategories.All(c=>c>=0&&c<=3)&&
                o.CharacterIds.Distinct(StringComparer.Ordinal).Count()==o.CharacterIds.Length&&o.CharacterIds.All(id=>catalogue.Find(id)!=null)&&
                o.Resources!=null&&o.Resources.Length>0&&o.Resources.Length<=40&&o.Resources.All(v=>v!=null&&v.Amount>0&&v.Amount<=OnlineCanonicalProfileWire.Max&&v.Weight>=1&&v.Weight<=10000));
        }
        // Inactive inline objects retain Unity initializer defaults in historical native wires.
        static bool EmptyCase(OnlineAuthorityJson n)
        {
            if(n.Kind=='n')return true;
            foreach(string key in new[]{"Id","MatchId","Day","CharacterId","WorldId","SlotIndex","Kind","ResourceRoll","BasicWorldIds","CharacterOrder","EconomyPool","GroupRoll"})
                if(!OnlineGeneralShopWire.Neutral(n.Get(key)))return false;
            n.Get("CharacterRoll").Integer(-1,0);long eronya=n.Get("EronyaWeight").Integer(0,3);n.Get("LegacyWeight").Integer(0,1);
            if(eronya!=0&&eronya!=3)return false;
            var config=n.Get("Configuration");if(config.Kind=='n')return true;
            foreach(string key in new[]{"EconomyTable","BasicCharacterChanceBasisPoints","ApprovalId","ResourceTableId","Resources"})
                if(!OnlineGeneralShopWire.Neutral(config.Get(key)))return false;
            config.Get("Version").Integer(0,1);return true;
        }
        void ValidateUnlocks(OnlineAuthorityJson r,GuestWalletEvent wallet,OnlineCanonicalProfile profile)
        {
            var characters=r.Get("characterUnlocks").Array();var abilities=r.Get("abilityUnlocks").Array();string id=wallet.ShopReceipt.CharacterId;
            if(string.IsNullOrEmpty(id)){OnlineGeneralShopWire.Require(characters.Count==0&&abilities.Count==0);return;}
            var unit=catalogue.Find(id);OnlineGeneralShopWire.Require(unit!=null&&wallet.ShopReceipt.EligibleCharacterIds.Contains(id)&&
                wallet.ShopReceipt.RewardAmounts.Length==0&&characters.Count==1&&abilities.Count==3&&profile.CharacterIds.Contains(id));
            var c=characters[0];c.Keys("ReceiptId,CharacterId,TimestampUtc,Source");
            OnlineGeneralShopWire.Require(c.Get("ReceiptId").String()==wallet.Id+":character"&&c.Get("CharacterId").String()==id&&c.Get("Source").Integer()==6&&c.Get("TimestampUtc").String()==wallet.TimestampUtc);
            var ids=new HashSet<string>(StringComparer.Ordinal);var receipts=new HashSet<string>(StringComparer.Ordinal);
            foreach(var b in abilities)
            {
                b.Keys("ReceiptId,CharacterId,AbilityId,Source,TimestampUtc");string receipt=b.Get("ReceiptId").String(),ability=b.Get("AbilityId").String();
                OnlineGeneralShopWire.Require(receipt.StartsWith("character-tricks:v1:",StringComparison.Ordinal)&&OnlineGeneralShopWire.Hex(receipt.Substring(20),64,true)&&
                    receipts.Add(receipt)&&ids.Add(ability)&&unit.AbilityIds.Contains(ability)&&b.Get("CharacterId").String()==id&&b.Get("Source").Integer()==6&&b.Get("TimestampUtc").String()==wallet.TimestampUtc);
            }
            OnlineGeneralShopWire.Require(profile.AbilityAccess.Any(entry=>entry.CharacterId==id&&ids.All(a=>entry.AbilityIds.Contains(a))));
        }
        static void Header(OnlineAuthorityJson n)=>OnlineGeneralShopWire.Require(n.Get("schema").Integer()==1&&n.Get("authority").String()=="canonical-general-shop-v1");
        async Task<OnlineAuthorityJson> SendAsync(string action,string body,CancellationToken cancel)
        {
            using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
            {
                stop.CancelAfter(RequestTimeoutMilliseconds);string token=await ValidateIdentityAsync(stop.Token);OnlineAuthorityResponse response;
                try{response=await transport.PostAsync(Origin+"/v2/match/shop/"+action,token,body,MaxResponseBytes,stop.Token);}
                catch(OperationCanceledException){throw;}
                catch(Exception){throw new OnlineGeneralShopFault("general-shop-transport-unavailable");}
                stop.Token.ThrowIfCancellationRequested();await ValidateIdentityAsync(stop.Token);
                try
                {
                    OnlineGeneralShopWire.Require(response!=null&&response.ContentType!=null&&response.ContentType.Split(';')[0].Trim().Equals("application/json",StringComparison.OrdinalIgnoreCase)&&
                        response.Body!=null&&Encoding.UTF8.GetByteCount(response.Body)<=MaxResponseBytes);
                    if(response.Status!=200)
                    {
                        var error=OnlineAuthorityJson.Parse(response.Body,1024);error.Keys("error");string code=error.Get("error").String();
                        // All are emitted only after this requestId was checked for an earlier receipt.
                        string[] definitive={"general_shop_native_InsufficientFunds","general_shop_native_Locked","general_shop_native_InvalidRequest",
                            "general_shop_native_MissingProfile","general_shop_native_StarterRequired","general_shop_native_LegacyUnavailable","general_shop_native_RecoveryRequired","general_shop_native_NoEligibleCharacters"};
                        bool terminal=action=="purchase"&&response.Status==409&&definitive.Contains(code);
                        string[] known={"unauthorized","canonical_profile_migration_required","general_shop_request_conflict","general_shop_revision_conflict","general_shop_catalogue_conflict",
                            "general_shop_debt","general_shop_profile_locked","general_shop_native_Conflict","general_shop_ledger_corrupt","general_shop_native_invalid",
                            "general_shop_native_NeedsConfiguration","general_shop_history_capacity","general_shop_native_capacity","general_shop_native_legacy_state_required","rate_limited","rate_limit_capacity"};
                        throw new OnlineGeneralShopFault(terminal||known.Contains(code)?code:"general-shop-server-rejected",response.Status>=400&&response.Status<=599?response.Status:0,terminal);
                    }
                    // The outer shop envelope is schema1 even when its complete profile is schema2.
                    return OnlineAuthorityJson.Parse(response.Body,MaxResponseBytes,100000,64);
                }
                catch(OnlineGeneralShopFault){throw;}
                catch(Exception){throw new OnlineGeneralShopFault("invalid-general-shop-response");}
            }
        }
        internal async Task<string> ValidateIdentityAsync(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();Guard();string token;
            try{token=await identity.AccessTokenAsync(cancel);}
            catch(OperationCanceledException){throw;}
            catch(Exception){throw new OnlineGeneralShopFault("general-shop-authentication-required");}
            cancel.ThrowIfCancellationRequested();Guard();
            if(string.IsNullOrEmpty(token)||token.Length>8192||token.Any(c=>c<=32||c>=127))throw new OnlineGeneralShopFault("general-shop-authentication-required");
            return token;
        }
        void Guard()
        {
            if(disposed)throw new ObjectDisposedException(nameof(OnlineGeneralShopClient));
            if(identity.PlayerId!=player)throw new OnlineGeneralShopFault("general-shop-identity-changed");
        }
        public void Dispose(){if(disposed)return;disposed=true;lifetime.Cancel();}
    }
}
