using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Local
{
    // Transport-independent barrier. Hashes bind decisions, not account ownership.
    public sealed class OnlinePreparationCommit
    {
        public const string Version = "eronya-preparation-commit-v1";
        public const double WindowSeconds = 20;
        readonly string matchId, compatibility, nonce;
        readonly int seed, round, lockId, hostRevision, guestRevision;
        readonly bool host;
        readonly double deadline;
        readonly PreparationCommand[] frozen;
        string peerDigest;
        public string Digest { get; }
        public bool RevealSent { get; private set; }
        public bool PeerVerified { get; private set; }
        public bool HasPeerCommit => peerDigest != null;
        public bool CanStart => RevealSent && PeerVerified;
        public bool AcceptsEnvelope(string messageMatchId,int messageRound,int messageLockId,int senderRevision,int receiverRevision)=>
            messageMatchId==matchId&&messageRound==round&&messageLockId==lockId&&
            senderRevision==(host?guestRevision:hostRevision)&&receiverRevision==(host?hostRevision:guestRevision);
        public OnlinePreparationCommit(string matchId, string compatibility, int seed, int round, int lockId,
            int hostRevision, int guestRevision, bool host, PreparationCommand[] commands, double now, string fixedNonce = null)
        {
            if(!Guid.TryParseExact(matchId,"N",out _) || string.IsNullOrEmpty(compatibility) || compatibility.Length>512 ||
                seed==0 || round<1 || lockId<1 || hostRevision<1 || guestRevision<1 || double.IsNaN(now) || double.IsInfinity(now))
                throw new InvalidOperationException("Invalid preparation context.");
            this.matchId=matchId;this.compatibility=compatibility;this.seed=seed;this.round=round;this.lockId=lockId;
            this.hostRevision=hostRevision;this.guestRevision=guestRevision;this.host=host;deadline=now+WindowSeconds;
            frozen=Copy(commands);nonce=fixedNonce??NewNonce();
            if(!ValidHex(nonce))throw new InvalidOperationException("Invalid preparation nonce.");
            nonce=nonce.ToUpperInvariant();Digest=Hash(host,nonce,frozen);
        }
        public void AcceptCommit(string value,double now)
        {
            CheckTime(now);
            if(!ValidHex(value))throw new InvalidOperationException("Invalid preparation commitment.");
            value=value.ToUpperInvariant();
            if(peerDigest!=null && !Equal(peerDigest,value))throw new InvalidOperationException("Preparation commitment changed.");
            peerDigest=value;
        }
        public PreparationCommand[] Reveal(double now,out string revealedNonce)
        {
            CheckTime(now);
            if(!HasPeerCommit || RevealSent)throw new InvalidOperationException("Both commitments are required before reveal.");
            var result=Copy(frozen);revealedNonce=nonce;RevealSent=true;return result;
        }
        public void VerifyPeer(string revealedNonce,PreparationCommand[] commands,double now)
        {
            CheckTime(now);
            if(!HasPeerCommit || !RevealSent || PeerVerified || !ValidHex(revealedNonce))
                throw new InvalidOperationException("Unexpected preparation reveal.");
            var digest=Hash(!host,revealedNonce.ToUpperInvariant(),Copy(commands));
            if(!Equal(peerDigest,digest))throw new InvalidOperationException("Preparation reveal does not match commitment.");
            PeerVerified=true;
        }
        public void CheckTime(double now)
        {
            if(double.IsNaN(now)||double.IsInfinity(now)||now>=deadline)throw new InvalidOperationException("Preparation commitment expired.");
        }
        string Hash(bool senderHost,string revealedNonce,PreparationCommand[] commands)
        {
            using(var memory=new MemoryStream())
            {
                using(var writer=new BinaryWriter(memory,new UTF8Encoding(false,true),true))
                {
                    writer.Write(Version);writer.Write(matchId);writer.Write(compatibility);writer.Write(seed);
                    writer.Write(round);writer.Write(lockId);writer.Write(hostRevision);writer.Write(guestRevision);
                    writer.Write(senderHost);writer.Write(revealedNonce);writer.Write(commands.Length);
                    foreach(var c in commands)
                    {
                        WriteNullable(writer,c.kind);WriteNullable(writer,c.unit);writer.Write(c.slot);writer.Write(c.index);
                        writer.Write(c.x);writer.Write(c.y);writer.Write(c.bench);writer.Write(c.sourceBench);
                    }
                }
                using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(memory.ToArray())).Replace("-","");
            }
        }
        static void WriteNullable(BinaryWriter writer,string value){writer.Write(value!=null);if(value!=null)writer.Write(value);}
        static PreparationCommand[] Copy(PreparationCommand[] commands)
        {
            if(commands==null || commands.Length>MatchController.MaxPreparationCommands)throw new InvalidOperationException("Invalid preparation journal.");
            var result=new PreparationCommand[commands.Length];
            for(int i=0;i<commands.Length;i++)
            {
                var c=commands[i];
                if(c==null || string.IsNullOrEmpty(c.kind) || c.kind.Length>32 || c.unit?.Length>64)
                    throw new InvalidOperationException("Invalid preparation command.");
                // Unity serializes an unused null string as an empty string on some
                // backends. Those two forms are equivalent for unused command.unit.
                result[i]=new PreparationCommand{kind=c.kind,unit=string.IsNullOrEmpty(c.unit)?null:c.unit,slot=c.slot,index=c.index,x=c.x,y=c.y,bench=c.bench,sourceBench=c.sourceBench};
            }
            return result;
        }
        static string NewNonce(){var bytes=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);return BitConverter.ToString(bytes).Replace("-","");}
        static bool ValidHex(string value)
        {
            if(value==null||value.Length!=64)return false;
            foreach(char c in value)if(!(c>='0'&&c<='9'||c>='A'&&c<='F'||c>='a'&&c<='f'))return false;
            return true;
        }
        static bool Equal(string left,string right)
        {
            if(left==null||right==null||left.Length!=64||right.Length!=64)return false;
            int difference=0;for(int i=0;i<64;i++)difference|=left[i]^right[i];return difference==0;
        }
    }
}
