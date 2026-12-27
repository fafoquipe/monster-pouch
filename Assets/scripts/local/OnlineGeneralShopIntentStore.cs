using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MonsterPouch.Local
{
    public sealed class OnlineGeneralShopStoreState
    {
        public long Generation { get; }
        public long FloorRevision { get; }
        public OnlineGeneralShopIntent Pending { get; }
        internal string ProfileSha256 { get; }
        internal string StorageSha256 { get; }
        internal long PreviousGeneration { get; }
        internal string PreviousSha256 { get; }
        internal string RecoveryOfSha256 { get; }
        internal OnlineGeneralShopStoreState(long generation,long revision,string profile,OnlineGeneralShopIntent pending,
            string storage=null,long previousGeneration=-1,string previousSha256=null,string recoveryOfSha256=null)
        { Generation=generation; FloorRevision=revision; ProfileSha256=profile; Pending=pending;
            StorageSha256=storage; PreviousGeneration=previousGeneration; PreviousSha256=previousSha256; RecoveryOfSha256=recoveryOfSha256; }
    }
    public interface IOnlineGeneralShopIntentStore
    {
        OnlineGeneralShopStoreState Read(string userId,string origin);
        // Compare-and-swap under an exclusive file lease; it cannot silently overwrite another session.
        OnlineGeneralShopStoreState Write(string userId,string origin,OnlineGeneralShopStoreState expected,
            OnlineGeneralShopIntent pending,long floorRevision,string profileSha256);
    }

    // One bounded state + one lock per account/origin. No token, guest save, preferences or paid-wallet access.
    public sealed class OnlineGeneralShopIntentStore : IOnlineGeneralShopIntentStore
    {
        public const int MaxStateBytes=16384, MaxAccounts=64;
        readonly string directory;
        public OnlineGeneralShopIntentStore(string directory)
        {
            if(string.IsNullOrWhiteSpace(directory))throw new ArgumentException("general-shop-store-directory-required");
            this.directory=Path.GetFullPath(directory);
        }
        string StatePath(string user,string origin)
        {
            if(!OnlineCanonicalProfileWire.User(user)||OnlineGeneralShopClient.ValidateOrigin(origin)!=origin)
                throw new OnlineGeneralShopFault("general-shop-store-binding-invalid");
            return Path.Combine(directory,"general-shop-v1-"+OnlineGeneralShopWire.Digest(user+"\n"+origin)+".json");
        }
        FileStream Lease(string path)
        {
            Directory.CreateDirectory(directory);
            if((File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)throw new OnlineGeneralShopFault("general-shop-store-path-invalid");
            if(!File.Exists(path+".lock")&&Directory.EnumerateFiles(directory,"general-shop-v1-*.json.lock",SearchOption.TopDirectoryOnly).Take(MaxAccounts+1).Count()>=MaxAccounts)
                throw new OnlineGeneralShopFault("general-shop-store-capacity");
            return new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        }
        public OnlineGeneralShopStoreState Read(string userId,string origin)
        {
            try{string path=StatePath(userId,origin);using(Lease(path))return ReadLocked(path,userId,origin);}
            catch(OnlineGeneralShopFault){throw;}
            catch(Exception){throw new OnlineGeneralShopFault("general-shop-store-unavailable");}
        }
        public OnlineGeneralShopStoreState Write(string userId,string origin,OnlineGeneralShopStoreState expected,
            OnlineGeneralShopIntent pending,long floorRevision,string profileSha256)
        {
            if(expected==null)throw new ArgumentNullException(nameof(expected));
            try
            {
                string path=StatePath(userId,origin),temporary=path+".pending";
                using(Lease(path))
                {
                    var current=ReadLocked(path,userId,origin);
                    if(current.Generation>=OnlineCanonicalProfileWire.Max)throw new OnlineGeneralShopFault("general-shop-store-capacity");
                    if(current.Generation!=expected.Generation||current.StorageSha256!=expected.StorageSha256||current.FloorRevision!=expected.FloorRevision||current.ProfileSha256!=expected.ProfileSha256||
                        IntentJson(current.Pending)!=IntentJson(expected.Pending))throw new OnlineGeneralShopFault("general-shop-store-concurrent-change");
                    if(floorRevision<current.FloorRevision||floorRevision>OnlineCanonicalProfileWire.Max||floorRevision< -1||
                        (floorRevision==-1)!=(profileSha256==null)||(profileSha256!=null&&!OnlineGeneralShopWire.Hex(profileSha256))||
                        floorRevision==current.FloorRevision&&current.ProfileSha256!=null&&profileSha256!=current.ProfileSha256)
                        throw new OnlineGeneralShopFault("general-shop-revision-conflict");
                    if(pending!=null)
                    {OnlineGeneralShopWire.Intent(pending);if(pending.UserId!=userId||pending.Origin!=origin||pending.ExpectedRevision>floorRevision)throw new OnlineGeneralShopFault("general-shop-store-binding-invalid");}
                    if(current.Pending!=null&&pending!=null&&IntentJson(current.Pending)!=IntentJson(pending))
                        throw new OnlineGeneralShopFault("general-shop-pending-purchase");
                    var next=new OnlineGeneralShopStoreState(checked(current.Generation+1),floorRevision,profileSha256,pending,
                        null,current.Generation,current.StorageSha256);
                    WriteTemporary(temporary,userId,origin,next,FileMode.CreateNew);
                    Promote(temporary,path);return ReadFile(path,userId,origin);
                }
            }
            catch(OnlineGeneralShopFault){throw;}
            catch(Exception){throw new OnlineGeneralShopFault("general-shop-store-unavailable");}
        }
        OnlineGeneralShopStoreState ReadLocked(string path,string user,string origin)
        {
            var current=File.Exists(path)?ReadFile(path,user,origin):new OnlineGeneralShopStoreState(0,-1,null,null,
                OnlineGeneralShopWire.Digest("general-shop-empty-v1\n"+user+"\n"+origin));
            string temporary=path+".pending",replayPath=path+".replay";
            if(!File.Exists(temporary))
            {if(File.Exists(replayPath))throw new OnlineGeneralShopFault("general-shop-store-recovery-required");return current;}
            // Never infer from a partial write. Complete candidates must name the exact predecessor.
            var candidate=ReadFile(temporary,user,origin);
            if(RecoveredSuccessor(current,candidate))
            {
                if(File.Exists(replayPath))throw new OnlineGeneralShopFault("general-shop-store-recovery-required");
                // A prior recovery already renamed its safe successor. Delete only the exact,
                // complete owned candidate identified by that committed recovery record.
                File.Delete(temporary);return current;
            }
            if(candidate.PreviousGeneration!=current.Generation||candidate.PreviousSha256!=current.StorageSha256||
                candidate.Generation!=current.Generation+1||candidate.FloorRevision<current.FloorRevision||
                candidate.FloorRevision==current.FloorRevision&&current.ProfileSha256!=null&&candidate.ProfileSha256!=current.ProfileSha256||
                candidate.RecoveryOfSha256!=null||current.Pending!=null&&candidate.Pending!=null&&IntentJson(current.Pending)!=IntentJson(candidate.Pending))
                throw new OnlineGeneralShopFault("general-shop-store-recovery-required");
            if(current.Pending!=null&&candidate.Pending==null)
            {
                // A crash during retirement leaves delivery of the acknowledgement uncertain.
                // Keep the exact original request while adopting the verified newer revision floor.
                var replay=new OnlineGeneralShopStoreState(candidate.Generation,candidate.FloorRevision,candidate.ProfileSha256,current.Pending,
                    null,current.Generation,current.StorageSha256,candidate.StorageSha256);
                if(File.Exists(replayPath))
                {
                    var saved=ReadFile(replayPath,user,origin);
                    if(!RecoveredSuccessor(saved,candidate)||saved.PreviousSha256!=current.StorageSha256||
                        IntentJson(saved.Pending)!=IntentJson(current.Pending))throw new OnlineGeneralShopFault("general-shop-store-recovery-required");
                }
                else WriteTemporary(replayPath,user,origin,replay,FileMode.CreateNew);
                // Original final and .pending remain intact until the safe replay state is flushed.
                Promote(replayPath,path);var recovered=ReadFile(path,user,origin);
                if(!RecoveredSuccessor(recovered,candidate))throw new OnlineGeneralShopFault("general-shop-store-recovery-required");
                File.Delete(temporary);return recovered;
            }
            if(File.Exists(replayPath))throw new OnlineGeneralShopFault("general-shop-store-recovery-required");
            Promote(temporary,path);return ReadFile(path,user,origin);
        }
        static bool RecoveredSuccessor(OnlineGeneralShopStoreState safe,OnlineGeneralShopStoreState original)=>
            safe.RecoveryOfSha256==original.StorageSha256&&original.RecoveryOfSha256==null&&safe.Pending!=null&&original.Pending==null&&
            safe.Generation==original.Generation&&safe.PreviousGeneration==original.PreviousGeneration&&safe.PreviousSha256==original.PreviousSha256&&
            safe.FloorRevision==original.FloorRevision&&safe.ProfileSha256==original.ProfileSha256;
        static void Promote(string temporary,string path)
        {if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);}
        static void WriteTemporary(string path,string user,string origin,OnlineGeneralShopStoreState state,FileMode mode)
        {
            string payload=Payload(user,origin,state),previous=state.PreviousGeneration.ToString(CultureInfo.InvariantCulture);
            string checksum=OnlineGeneralShopWire.Digest(payload+"\n"+previous+"\n"+state.PreviousSha256+"\n"+(state.RecoveryOfSha256??""));
            byte[] bytes=new UTF8Encoding(false,true).GetBytes("{\"payload\":"+payload+",\"previousGeneration\":"+previous+
                ",\"previousSha256\":"+OnlineAuthorityJson.Quote(state.PreviousSha256)+",\"recoveryOfSha256\":"+OnlineAuthorityJson.Quote(state.RecoveryOfSha256)+",\"sha256\":"+OnlineAuthorityJson.Quote(checksum)+"}");
            if(bytes.Length>MaxStateBytes)throw new OnlineGeneralShopFault("general-shop-store-capacity");
            using(var file=new FileStream(path,mode,FileAccess.Write,FileShare.None))
            {file.Write(bytes,0,bytes.Length);file.Flush(true);}
            // Failed or interrupted writes deliberately keep their bounded temporary for inspection.
        }
        OnlineGeneralShopStoreState ReadFile(string path,string user,string origin)
        {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0||new FileInfo(path).Length>MaxStateBytes)
                throw new OnlineGeneralShopFault("general-shop-store-corrupt");
            try
            {
                string text=File.ReadAllText(path,new UTF8Encoding(false,true));var root=OnlineAuthorityJson.Parse(text,MaxStateBytes);root.Keys("payload,previousGeneration,previousSha256,recoveryOfSha256,sha256");
                var payload=root.Get("payload");payload.Keys("schema,userId,origin,generation,floorRevision,profileSha256,intent");
                long previous=root.Get("previousGeneration").Integer();string previousSha=root.Get("previousSha256").String(),recovery=root.Get("recoveryOfSha256").NullableString();
                if(!OnlineGeneralShopWire.Hex(previousSha)||recovery!=null&&!OnlineGeneralShopWire.Hex(recovery)||root.Get("sha256").String()!=OnlineGeneralShopWire.Digest(payload.Raw+"\n"+previous.ToString(CultureInfo.InvariantCulture)+"\n"+previousSha+"\n"+(recovery??""))||payload.Get("schema").Integer()!=1||
                    payload.Get("userId").String()!=user||payload.Get("origin").String()!=origin)throw new InvalidDataException();
                long generation=payload.Get("generation").Integer(1),floor=payload.Get("floorRevision").Integer(-1);
                string digest=payload.Get("profileSha256").NullableString();if(digest!=null&&!OnlineGeneralShopWire.Hex(digest))throw new InvalidDataException();
                var n=payload.Get("intent");OnlineGeneralShopIntent intent=null;
                if(n.Kind!='n')
                {
                    n.Keys("request,profileId,enginePin,offerSignature");var q=n.Get("request");q.Keys("requestId,expectedRevision,offerId,payment,catalogueVersion,catalogueSignature,caseRewardSignature");
                    intent=new OnlineGeneralShopIntent(user,origin,q.Get("requestId").String(),q.Get("offerId").String(),q.Get("expectedRevision").Integer(),
                        (MonsterPouch.Gameplay.Profiles.GuestShopPayment)q.Get("payment").Integer(0,3),n.Get("profileId").String(),OnlineGeneralShopWire.Stable(n.Get("enginePin")),
                        n.Get("offerSignature").String(),(int)q.Get("catalogueVersion").Integer(1,int.MaxValue),q.Get("catalogueSignature").String(),q.Get("caseRewardSignature").NullableString());
                    OnlineGeneralShopWire.Intent(intent);
                }
                if((floor==-1)!=(digest==null)||intent!=null&&intent.ExpectedRevision>floor||previous!=generation-1)throw new InvalidDataException();
                return new OnlineGeneralShopStoreState(generation,floor,digest,intent,OnlineGeneralShopWire.Digest(text),previous,previousSha,recovery);
            }
            catch(Exception){throw new OnlineGeneralShopFault("general-shop-store-corrupt");}
        }
        static string Payload(string user,string origin,OnlineGeneralShopStoreState state)=>"{\"schema\":1,\"userId\":"+OnlineAuthorityJson.Quote(user)+
            ",\"origin\":"+OnlineAuthorityJson.Quote(origin)+",\"generation\":"+state.Generation.ToString(CultureInfo.InvariantCulture)+
            ",\"floorRevision\":"+state.FloorRevision.ToString(CultureInfo.InvariantCulture)+",\"profileSha256\":"+OnlineAuthorityJson.Quote(state.ProfileSha256)+",\"intent\":"+IntentJson(state.Pending)+"}";
        static string IntentJson(OnlineGeneralShopIntent value)=>value==null?"null":"{\"request\":"+value.Body+",\"profileId\":"+OnlineAuthorityJson.Quote(value.ProfileId)+
            ",\"enginePin\":"+value.Pin+",\"offerSignature\":"+OnlineAuthorityJson.Quote(value.OfferSignature)+"}";
    }
}
