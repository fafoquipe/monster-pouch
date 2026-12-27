using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;

namespace MonsterPouch.Gameplay.Units
{
    public abstract partial class BattleUnit
    {
        private BattleUnit mikoHost;
        private int mikoHostVersion;
        internal int MikoImpactSequence { get; private set; }
        internal float MikoJumpSeconds { get; set; }
        internal BattleUnit MikoGroundTarget { get; set; }
        internal float MikoWindupSeconds { get; set; }
        internal bool MikoPalmReady { get; set; }
        internal int MikoEntryX { get; private set; }
        internal int MikoEntryY { get; private set; }
        internal void CommitMikoImpact(){unchecked{MikoImpactSequence++;}}
        private List<BattleUnit> mikoRiders;
        public BattleUnit MikoHost => mikoHost;
        public BattleUnit MikoRider => HasMikoRider?mikoRiders[0]:null;
        public bool IsMikoAttached => mikoHost!=null;
        internal bool HasMikoRider => mikoRiders!=null&&mikoRiders.Count>0;
        internal bool HasValidMikoAttachment(BoardManager board) =>
            BaseStats.DefinitionId=="miko" && mikoHost!=null && mikoHost!=this &&
            mikoHost.CombatResetVersion==mikoHostVersion && mikoHost.IsAlive &&
            mikoHost.isActiveAndEnabled && mikoHost.Side!=Side && !mikoHost.IsReviving &&
            !mikoHost.IsMikoAttached && CurrentCell!=null && ReferenceEquals(CurrentCell,mikoHost.CurrentCell) &&
            board.IsManagedCell(CurrentCell) && ReferenceEquals(CurrentCell.OccupiedBy,mikoHost);

        internal bool AttachMiko(BoardManager board,BattleUnit host)
        {
            if(BaseStats.DefinitionId!="miko" || !IsAlive || !isActiveAndEnabled || host==null || host==this ||
                !host.IsAlive || !host.isActiveAndEnabled || host.IsReviving || host.Side==Side ||
                host.IsMikoAttached || HasMikoRider || host.CurrentCell==null ||
                !board.IsManagedCell(host.CurrentCell) || !ReferenceEquals(host.CurrentCell.OccupiedBy,host))return false;
            MikoEntryX=CurrentCell.X-host.CurrentCell.X;MikoEntryY=CurrentCell.Y-host.CurrentCell.Y;
            board.ReleaseUnit(this); // ClearOccupant only succeeds for this unit, never the host.
            mikoHost=host;mikoHostVersion=host.CombatResetVersion;
            if(host.mikoRiders==null)host.mikoRiders=new List<BattleUnit>(1);
            host.mikoRiders.Add(this);
            SetCurrentCell(host.CurrentCell);BindBoard(board);return true;
        }
        internal void ClearMikoAttachment()
        {
            if(mikoHost!=null)mikoHost.mikoRiders?.Remove(this);
            mikoHost=null;mikoHostVersion=0;MikoPalmReady=false;
            MikoGroundTarget=null;MikoWindupSeconds=0;
        }
        private void FollowMikoRiders(BoardCell cell)
        {
            // Same logical commit as host movement, including push/pull/teleport.
            // An exiting host leaves riders on the last reached cell until the simulation dismounts them.
            if(cell==null||!HasMikoRider)return;
            foreach(var rider in mikoRiders)
                if(rider!=null&&ReferenceEquals(rider.mikoHost,this))rider.CurrentCell=cell;
        }
    }
}
