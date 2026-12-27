using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    /// <summary>Registered alpha-mass coordinates. No readable textures, GPU readback or image copies at runtime.</summary>
    public static class UnitPoseInterpolation
    {
        public const int Grid = 17;
        public const int FaceLow = 4, FaceHigh = 12;
        internal static uint Revision{get;private set;}
        static Dictionary<string, int> rows;
        static byte[] packed;
        static readonly HashSet<int> protectedFaces=new HashSet<int>();
        static readonly Dictionary<(string,Sprite),int> offsets=new Dictionary<(string,Sprite),int>();
        static readonly Dictionary<int,Vector2[]> decoded=new Dictionary<int,Vector2[]>();
        static readonly Queue<int> decodeOrder=new Queue<int>();
        public readonly struct Sample
        {
            public readonly Sprite From, To;
            public readonly float Blend;
            public Sample(Sprite from, Sprite to, float blend)
            { From=from;To=to;Blend=Mathf.SmoothStep(0,1,float.IsNaN(blend)||float.IsInfinity(blend)?0:Mathf.Clamp01(blend)); }
        }
        public static Sample Sequence(Sprite[] frames,float progress,Sprite end=null)
        {
            if(frames==null||frames.Length==0)return default;
            if(float.IsNaN(progress)||float.IsInfinity(progress))progress=0;
            int segments=frames.Length-1+(end!=null?1:0);
            if(segments<=0)return new Sample(frames[0],frames[0],0);
            float phase=Mathf.Clamp01(progress)*segments;int index=Mathf.Min((int)phase,segments-1);
            Sprite from=frames[Mathf.Min(index,frames.Length-1)];
            Sprite to=index+1<frames.Length?frames[index+1]:end??from;
            return new Sample(from,to,phase-index);
        }
        public static Sample Attack(Sprite[] frames,int contact,float windup,float recovery,bool released,Sprite idle)
        {
            if(frames==null||frames.Length==0)return default;
            contact=Mathf.Clamp(contact,0,frames.Length-1);
            if(!released)
            {
                // The contact drawing is unavailable before the authoritative contact event.
                // Approach the windup from idle, rather than exposing hit ink halfway through it.
                if(contact==0)return new Sample(idle??frames[0],idle??frames[0],0);
                float phase=Mathf.Clamp01(windup)*contact;
                int i=Mathf.Min((int)phase,contact-1);
                return new Sample(i==0?idle??frames[0]:frames[i-1],frames[i],phase-i);
            }
            float tail=Mathf.Clamp01(recovery)*(frames.Length-contact);
            int at=Mathf.Min((int)tail,frames.Length-contact-1)+contact;
            return new Sample(frames[at],at+1<frames.Length?frames[at+1]:idle??frames[at],tail-(at-contact));
        }
        public static Sample Hop(Sprite[] frames,Sprite idle,float progress,float prepare,float air)
        {
            if(frames==null||frames.Length<3)return default;
            float p=Mathf.Clamp01(progress),launch=Mathf.Max(.0001f,prepare);
            if(p<launch*.5f)return new Sample(idle??frames[0],frames[0],p/(launch*.5f));
            if(p<launch)return new Sample(frames[0],frames[1],(p-launch*.5f)/(launch*.5f));
            if(p<prepare+air)return new Sample(frames[1],frames[2],(p-prepare)/Mathf.Max(.0001f,air));
            return new Sample(frames[2],idle??frames[2],(p-prepare-air)/Mathf.Max(.0001f,1-prepare-air));
        }
        public static bool TryCoordinates(string id,Sprite sprite,out Vector2[] coordinates)
        {
            coordinates=null;if(sprite==null)return false;
            if(rows==null)Load();
            var identity=(id,sprite);
            if(!offsets.TryGetValue(identity,out int start))
            {
                start=-1;
                if(!sprite.packed)rows.TryGetValue(id+"|"+sprite.texture.name+"|"+sprite.name,out start);
                if(start==0)start=-1; // Header/keys occupy the start of the file; no coordinate starts at zero.
                offsets[identity]=start;
            }
            if(start<0)return false;
            if(decoded.TryGetValue(start,out coordinates))return true;
            int offset=start;
            coordinates=new Vector2[Grid*Grid];
            for(int i=0;i<coordinates.Length;i++)
            {
                coordinates[i]=new Vector2((packed[offset]|packed[offset+1]<<8)/65535f,(packed[offset+2]|packed[offset+3]<<8)/65535f);
                offset+=4;
            }
            if(decoded.Count>=96)decoded.Remove(decodeOrder.Dequeue());
            decoded[start]=coordinates;decodeOrder.Enqueue(start);return true;
        }
        public static bool HasProtectedFace(string id,Sprite sprite)
        {return TryCoordinates(id,sprite,out _)&&offsets.TryGetValue((id,sprite),out int start)&&protectedFaces.Contains(start);}
        public static Sprite NativeEndpoint(Sample sample)
        {return sample.From==sample.To?sample.From:sample.Blend<=0?sample.From:sample.Blend>=1?sample.To:null;}
        /// <summary>All face vertices must differ by the same translation in presentation space.</summary>
        public static bool RigidFaces(Vector3[] a,Vector3[] b,float tolerance=.00015f)
        {
            if(a==null||b==null||a.Length!=Grid*Grid||b.Length!=Grid*Grid)return false;
            Vector3 delta=b[FaceLow*Grid+FaceLow]-a[FaceLow*Grid+FaceLow];
            for(int y=FaceLow;y<=FaceHigh;y++)for(int x=FaceLow;x<=FaceHigh;x++)
                if((b[y*Grid+x]-a[y*Grid+x]-delta).sqrMagnitude>tolerance*tolerance)return false;
            return true;
        }
        static void Load()
        {
            rows=new Dictionary<string,int>(StringComparer.Ordinal);
            var data=Resources.Load<TextAsset>("MonsterPouch/unit-pose-coordinates");if(data==null)return;
            try
            {
                packed=data.bytes;
                using(var reader=new BinaryReader(new MemoryStream(packed)))
                {
                    if(reader.ReadInt32()!=0x45504f54||reader.ReadInt32()!=Grid)return;
                    int count=reader.ReadInt32();if(count<0||count>30000)return;
                    for(int n=0;n<count;n++)
                    {
                        string key=System.Text.Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16()));
                        bool face=reader.ReadByte()!=0;
                        int offset=(int)reader.BaseStream.Position;
                        reader.BaseStream.Position+=Grid*Grid*4;
                        if(reader.BaseStream.Position>packed.Length)throw new EndOfStreamException();
                        rows[key]=offset;
                        if(face)protectedFaces.Add(offset);
                    }
                }
            }
            catch(EndOfStreamException){rows.Clear();protectedFaces.Clear();packed=null;}
            finally{Resources.UnloadAsset(data);}
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear(){unchecked{Revision++;}rows=null;packed=null;protectedFaces.Clear();offsets.Clear();decoded.Clear();decodeOrder.Clear();}
    }
}
