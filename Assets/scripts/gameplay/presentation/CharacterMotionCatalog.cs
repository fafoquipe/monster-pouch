using System;
using System.Collections.Generic;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public enum CharacterMotionAction { Idle, Basic, Main, Hop, Down }
    public sealed class CharacterMotionSet
    {
        public string Id{get;}
        readonly Sprite[] poses = new Sprite[CharacterMotionCatalog.PoseNames.Length];
        readonly bool[] tried = new bool[CharacterMotionCatalog.PoseNames.Length];
        readonly Sprite[] directional = new Sprite[8*CharacterMotionCatalog.PoseNames.Length];
        readonly bool[] directionalTried = new bool[8*CharacterMotionCatalog.PoseNames.Length];
        uint cacheRevision=uint.MaxValue;
        internal CharacterMotionSet(string id) { Id = id; }
        void EnsureFresh()
        {
            if(cacheRevision==CharacterMotionCatalog.CacheRevision)return;
            Array.Clear(poses,0,poses.Length);Array.Clear(tried,0,tried.Length);
            Array.Clear(directional,0,directional.Length);Array.Clear(directionalTried,0,directionalTried.Length);
            cacheRevision=CharacterMotionCatalog.CacheRevision;
        }

        public Sprite Sprite(string pose)
        {
            EnsureFresh();
            int index = Array.IndexOf(CharacterMotionCatalog.PoseNames, pose);
            if (index < 0) return null;
            if (!tried[index])
            {
                tried[index] = true; // Missing poses are cached too: no resource lookups in a hot loop.
                poses[index] = Resources.Load<Sprite>(CharacterMotionCatalog.Root + Id + "/" + pose);
            }
            return poses[index];
        }

        public Sprite Sprite(string pose, UnitFacing facing)
        {
            EnsureFresh();
            int p=Array.IndexOf(CharacterMotionCatalog.PoseNames,pose),d=(int)facing;
            if(p<0||d<0||d>=8)return null;
            int i=d*poses.Length+p;
            if(!directionalTried[i])
            {
                directionalTried[i]=true;
                directional[i]=Resources.Load<Sprite>(CharacterMotionCatalog.Root+Id+"/"+CharacterMotionCatalog.DirectionNames[d]+"/"+pose);
            }
            return directional[i]??(CharacterMotionCatalog.SupportsLegacy(facing)?Sprite(pose):null);
        }
        public int AvailableCount
        {
            get
            {
                int count = 0;
                foreach (var pose in CharacterMotionCatalog.PoseNames) if (Sprite(pose) != null) count++;
                return count;
            }
        }
        public bool Complete => AvailableCount == poses.Length;
        public bool Sample(UnitFacing facing,CharacterMotionAction action,float progress,float clock,CharacterActionAnimation profile,
            out Sprite sprite,out bool mirror,out string pose)
        {
            sprite=null;mirror=false;pose=null;
            if(!CharacterMotionCatalog.Supports(facing))return false;
            pose=CharacterMotionCatalog.Pose(action,progress,clock,profile);sprite=Sprite(pose,facing);
            int p=Array.IndexOf(CharacterMotionCatalog.PoseNames,pose);
            bool authored=directional[(int)facing*poses.Length+p]!=null;
            mirror=!authored&&(facing==UnitFacing.SouthWest||facing==UnitFacing.West);
            return sprite!=null;
        }
    }
    public static class CharacterMotionCatalog
    {
        public static readonly string[] PoseNames={"idle","breath","basic-windup","basic-hit","main-windup","main-hit","hop","down"};
        public static readonly string[] DirectionNames={"north","north-east","east","south-east","south","south-west","west","north-west"};
        public const string Root="MonsterPouch/CharacterMotion/";
        static readonly Dictionary<string,CharacterMotionSet> cached=new Dictionary<string,CharacterMotionSet>(StringComparer.Ordinal);
        internal static uint CacheRevision {get;private set;}
        public static bool Supports(UnitFacing facing)=>(int)facing>=0&&(int)facing<8;
        public static bool SupportsLegacy(UnitFacing facing)=>facing==UnitFacing.East||facing==UnitFacing.SouthEast||facing==UnitFacing.SouthWest||facing==UnitFacing.West;
        public static CharacterMotionSet Load(string id)
        {
            if(string.IsNullOrWhiteSpace(id))return null;
            if (cached.TryGetValue(id, out var existing)) return existing;
            var result = new CharacterMotionSet(id);
            // A collection card only needs idle. Load other poses when they first play.
            foreach (var pose in PoseNames)
            {
                if (result.Sprite(pose) == null) continue;
                cached.Add(id, result);
                return result;
            }
            // A directional-only set is valid as well. Probe idle only, never preload full atlases.
            foreach(UnitFacing facing in Enum.GetValues(typeof(UnitFacing)))
                if(result.Sprite("idle",facing)!=null){cached[id]=result;return result;}
            cached[id]=null;
            return null;
        }
        public static string Pose(CharacterMotionAction action,float progress,float clock,CharacterActionAnimation profile=null)
        {
            if(float.IsNaN(progress)||float.IsInfinity(progress))progress=0;
            progress=Mathf.Clamp01(progress);if(float.IsNaN(clock)||float.IsInfinity(clock))clock=0;
            if(action==CharacterMotionAction.Idle)return Mathf.Repeat(clock,3.2f)>=1.1f&&Mathf.Repeat(clock,3.2f)<2.3f?"breath":"idle";
            if(action==CharacterMotionAction.Down)return "down";
            if(action==CharacterMotionAction.Hop)return progress>=.15f&&progress<.75f?"hop":"idle";
            string prefix=action==CharacterMotionAction.Basic?"basic":"main";
            if(progress<.45f)
            {
                float phase=profile?.Phase(progress/.45f,profile.PreparationSpeed)??progress/.45f;
                return phase<.15f?"idle":prefix+"-windup";
            }
            if(progress<.55f)return prefix+"-hit";
            float recovery=profile?.Phase((progress-.55f)/.45f,profile.RecoverySpeed)??(progress-.55f)/.45f;
            return recovery<.65f?prefix+"-hit":"idle";
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear()
        {
            // Existing actors/previews can retain a set after its dictionary entry was cleared.
            // Refresh those sets lazily as well, including cached misses; imported Sprites are not owned here.
            unchecked{CacheRevision++;}cached.Clear();
        }
    }
}
