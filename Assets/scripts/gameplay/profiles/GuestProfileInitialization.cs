using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace MonsterPouch.Gameplay.Profiles
{
    /// <summary>Durable first-start decision. Does not read PlayerPrefs or open other stores.</summary>
    public sealed class GuestProfileInitialization
    {
        public const string StateFileName = "guest-bootstrap.state";
        const string Magic = "ERONYA-GUEST-BOOTSTRAP";
        readonly string directory, statePath;
        sealed class State { public bool Legacy; public string ProfileId; }

        public GuestProfileInitialization(string profileDirectory)
        {
            directory = Path.GetFullPath(profileDirectory);
            statePath = Path.Combine(directory, StateFileName);
        }

        // The account lock spans decision, profile open and confirmation. No dependent
        // store may start until this returns successfully. A fresh instance/process reads
        // the published decision; it never infers legacy from files made by a failed boot.
        public T Open<T>(Func<bool> captureLegacy, Func<T> reload, Func<bool,T> create, Func<T,string> profileId, Func<T,bool> existingLegacy=null)
        {
            if(captureLegacy==null||reload==null||create==null||profileId==null)throw new ArgumentNullException();
            Directory.CreateDirectory(directory);
            using(new FileStream(Path.Combine(directory,"guest-bootstrap.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
            {
                State state = ReadOptional();
                bool primary = ExistsStrict(Path.Combine(directory,"guest-profile.json"));
                bool backup = ExistsStrict(Path.Combine(directory,"guest-profile.backup.json"));
                T result;
                if(primary||backup)
                {
                    // Existing identities, including backups, are authoritative. Do not
                    // manufacture one on corruption, unsupported version or disappearance.
                    result = reload();
                    string id = ValidId(profileId(result));
                    if(state!=null)
                    {
                        if(state.ProfileId!=null&&state.ProfileId!=id)throw new InvalidDataException("Bootstrap identity mismatch.");
                        if(state.ProfileId==null){state.ProfileId=id;Publish(state,true);}
                    }
                    else Publish(new State { Legacy=existingLegacy?.Invoke(result)??false,ProfileId=id },false);
                    return result;
                }
                if(state?.ProfileId!=null)throw new InvalidDataException("Previously initialized guest profile is missing. Original bootstrap data was preserved.");
                if(state==null)
                {
                    state = new State { Legacy = captureLegacy() };
                    Publish(state,false);
                }
                result = create(state.Legacy);
                state.ProfileId = ValidId(profileId(result));
                Publish(state,true);
                return result;
            }
        }

        // Unlike File.Exists this cannot silently classify inaccessible data as absent.
        public static bool ExistingDataFile(string path) => ExistsStrict(path);
        static bool ExistsStrict(string path)
        {
            try
            {
                if((File.GetAttributes(path)&FileAttributes.Directory)!=0)throw new InvalidDataException("A guest profile path is a directory.");
                return true;
            }
            catch(FileNotFoundException){return false;}
            catch(DirectoryNotFoundException){return false;}
        }
        State ReadOptional()
        {
            byte[] bytes;
            try
            {
                using(var stream=new FileStream(statePath,FileMode.Open,FileAccess.Read,FileShare.Read))
                {
                    if(stream.Length>512)throw new InvalidDataException("Bootstrap state exceeds its limit.");
                    bytes=new byte[(int)stream.Length];
                    int count=0,read;
                    while(count<bytes.Length&&(read=stream.Read(bytes,count,bytes.Length-count))>0)count+=read;
                    if(count!=bytes.Length)throw new InvalidDataException("Incomplete bootstrap state.");
                }
            }
            catch(FileNotFoundException){return null;}
            catch(DirectoryNotFoundException){return null;}
            string text;
            try{text=new UTF8Encoding(false,true).GetString(bytes);}
            catch(DecoderFallbackException error){throw new InvalidDataException("Invalid bootstrap encoding.",error);}
            var fields=text.Split('\n');
            if(fields.Length!=5||fields[0]!=Magic||fields[4]!="")throw new InvalidDataException("Invalid bootstrap state.");
            if(fields[1]!="1")
            {
                if(int.TryParse(fields[1],NumberStyles.None,CultureInfo.InvariantCulture,out int version)&&version>1)
                    throw new NotSupportedException("Unsupported bootstrap version.");
                throw new InvalidDataException("Invalid bootstrap version.");
            }
            if(fields[2]!="new"&&fields[2]!="legacy")throw new InvalidDataException("Invalid bootstrap classification.");
            return new State { Legacy=fields[2]=="legacy", ProfileId=fields[3]=="pending"?null:ValidId(fields[3]) };
        }
        static string ValidId(string id)
        {
            if(id==null||!Guid.TryParseExact(id,"N",out _))
                throw new InvalidDataException("Invalid bootstrap profile identity.");
            return id;
        }
        void Publish(State state,bool replace)
        {
            string temporary=Path.Combine(directory,"guest-bootstrap."+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                byte[] bytes=Encoding.UTF8.GetBytes(Magic+"\n1\n"+(state.Legacy?"legacy":"new")+"\n"+(state.ProfileId??"pending")+"\n");
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {stream.Write(bytes,0,bytes.Length);stream.Flush(true);}
                // The initial publication cannot replace an earlier classification.
                // A failure committing the identity stops startup; retry loads the guest
                // already saved and completes this receipt before opening XP/decks.
                if(replace)File.Replace(temporary,statePath,null);
                else File.Move(temporary,statePath);
            }
            finally{if(File.Exists(temporary))File.Delete(temporary);}
        }
    }
}
