using System;
using UnityEngine;

namespace MonsterPouch.Local.Boards
{
    // Presentation snapshot only. Ownership, thresholds, rewards and claims come from the store.
    public enum RoadRewardStatus { Locked, Claimable, Claimed }
    public sealed class RoadCharacter
    {
        public string Id, Name;
        public bool Owned, HideLockedArtwork, IsHero;
    }
    public sealed class RoadWorld
    {
        public string BoardId, Name;
        public long StartsAt;
        public RoadCharacter[] Characters=Array.Empty<RoadCharacter>();
    }
    public sealed class RoadReward
    {
        public string Id, Title, IconResource, Details;
        public bool Royal;
        public long Trophies;
        public RoadRewardStatus Status;
    }
    public sealed class ProgressionRoadState
    {
        public bool Spanish;
        public long Trophies;
        public long HighestTrophies;
        public long ReachedTrophies => Math.Max(Trophies, HighestTrophies);
        public RoadWorld[] Worlds=Array.Empty<RoadWorld>();
        public RoadReward[] Rewards=Array.Empty<RoadReward>();
        public string Error;
    }

    // Pure geometry shared by renderer and focused safe-area/state checks.
    public static class ProgressionRoadLayout
    {
        public const int CardColumns = 4;
        public const float CardGap = 6;
        public static float CardWidth(float width) => Mathf.Min(112, (width - 24 - (CardColumns - 1) * CardGap) / CardColumns);
        public static float CardHeight(float width) => CardWidth(width) * 152 / 112;
        public static float ArenaMiniatureSize(float width) => Mathf.Clamp(width*.38f,128,178);
        public static float ArenaHeaderHeight(float width) => Mathf.Max(160,ArenaMiniatureSize(width)+16);
        public static float WorldHeight(float width,int characters) => ArenaHeaderHeight(width)+22 + Mathf.CeilToInt(characters/(float)CardColumns) * (CardHeight(width) + CardGap);
        public static float PlatformWidth(float width) => Mathf.Min(216,width * .415f);
        public static float StepHeight(float width) => 66 + PlatformWidth(width)*261/415;
        static readonly float[] laneCenters = { .41f, .70f, .50f, .29f, .52f, .745f };
        public static float StepCenter(float width,int step) => width * laneCenters[step - 1];
        public static long CurrentStep(long trophies)=>Math.Min(MonsterPouch.Gameplay.Profiles.GuestProgressionCatalogue.FinalTrophies,Math.Max(0,trophies)/50*50);
        public static float FocusOffset(float center,float viewHeight,float contentHeight)=>Mathf.Clamp(center-viewHeight*.55f,0,Mathf.Max(0,contentHeight-viewHeight));
    }
}
