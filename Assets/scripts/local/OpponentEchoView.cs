using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
namespace MonsterPouch.Local
{
    /// <summary>A handle to one rival figure and its own contact shadow, never a second circle.</summary>
    public sealed class OpponentEchoView : MonoBehaviour
    {
        public int Token { get; private set; }
        public string UnitId => Figure != null ? Figure.FigureId : null;
        public Vector2Int SnapshotPosition { get; private set; }
        public bool IsHologram => false;
        public UnitPresentation Figure { get; private set; }
        public SpriteRenderer Renderer => Figure != null ? Figure.ContactShadowRenderer : null;
        public Vector3 FootPosition => Figure != null && Figure.TryGetPresentationAnchors(out var anchors)
            ? anchors.GroundWorldPosition : Figure != null ? Figure.transform.position : transform.position;
        UnitPresentation temporary;
        UnitArt preparationArt;
        public void Bind(int token,Vector2Int cell,UnitPresentation figure)
        {
            ReleaseTemporary();Token=token;SnapshotPosition=cell;Figure=figure;
            Figure.SetRivalContact(true);
        }
        public void Configure(int token,Vector2Int cell,Vector3 center,float tileWidth,UnitArt art=null,BoardWorldMapper mapper=null,BoardSide side=BoardSide.Red,MatchController owner=null)
        {
            Token=token;SnapshotPosition=cell;
            // The owner can live below a scaled screen-space Canvas. Keep world art at unit scale.
            Vector3 parentScale=transform.parent!=null?transform.parent.lossyScale:Vector3.one;
            transform.localScale=new Vector3(1/parentScale.x,1/parentScale.y,1/parentScale.z);
            transform.rotation=Quaternion.identity;
            bool created=temporary==null || temporary.FigureId!=art?.Id;
            if(created)
            {
                ReleaseTemporary();
                var root=new GameObject("rival-figure");root.transform.SetParent(transform,false);
                temporary=root.AddComponent<UnitPresentation>();temporary.ConfigurePreparationFigure(mapper,art);
            }
            else if(!ReferenceEquals(preparationArt,art))temporary.ConfigurePreparationFigure(mapper,art);
            preparationArt=art;
            Figure=temporary;Figure.transform.position=center;
            // Preparation portraits always face the viewer, regardless of team or board flip.
            Figure.Face(0,1);
            Figure.SetRivalContact(true);
            if (created && owner != null) PlayArrival(owner, token, cell);
        }

        // Allocate the arrival callbacks once, only when a new figure is created.
        void PlayArrival(MatchController owner, int token, Vector2Int cell)
        {
            int round = owner.Round;
            string session = owner.SessionId;
            Figure.PlayArrivalLanding(() => this != null && isActiveAndEnabled && owner != null &&
                owner.Phase == MatchPhase.Preparation && owner.Round == round && owner.SessionId == session &&
                Token == token && SnapshotPosition == cell,
                () => owner.Paused, true);
        }
        void ReleaseTemporary()
        {
            if(temporary==null)return;
            temporary.gameObject.SetActive(false);
            if(Application.isPlaying)Destroy(temporary.gameObject);else DestroyImmediate(temporary.gameObject);
            temporary=null;
            preparationArt=null;
        }
    }
    public sealed class OpponentEchoOwner : MonoBehaviour
    {
        readonly Dictionary<int,OpponentEchoView> views=new Dictionary<int,OpponentEchoView>();
        readonly List<PreparationShadowPosition> positions=new List<PreparationShadowPosition>();
        readonly HashSet<int> wanted=new HashSet<int>();
        readonly List<int> expired=new List<int>();
        readonly HashSet<UnitPresentation> tinted=new HashSet<UnitPresentation>();
        readonly HashSet<UnitPresentation> wantedFigures=new HashSet<UnitPresentation>();
        readonly Dictionary<UnitPresentation,bool> suppressed=new Dictionary<UnitPresentation,bool>();
        readonly HashSet<UnitPresentation> hiddenRivals = new HashSet<UnitPresentation>();
        readonly List<UnitPresentation> retiredFigures = new List<UnitPresentation>();
        MatchController match;
        UnitArtCatalog catalog;
        System.Func<BoardSide,string,CharacterSkin> characterSkin;
        public void Configure(MatchController owner,UnitArtCatalog art=null,System.Func<BoardSide,string,CharacterSkin> skinForCharacter=null)
        {
            Unsubscribe();Clear();match=owner;catalog=art;characterSkin=skinForCharacter;
            if(match!=null){match.Changed+=Refresh;match.ActorCreated+=Created;}Refresh();
        }
        void Created(BattleUnit actor,OwnedUnit owned)=>Refresh();
        void Update()=>Refresh();
        OpponentEchoView View(int token)
        {
            if(!views.TryGetValue(token,out var view)||view==null)
            {
                var root=new GameObject("rival-position-"+token);root.transform.SetParent(transform,false);
                views[token]=view=root.AddComponent<OpponentEchoView>();
            }
            wanted.Add(token);return view;
        }
        UnitArt Art(string id)
        {
            var drawing=catalog?.Get(id);if(drawing!=null)return drawing;
            if(id==BrolReworkDefinition.Tree)return BrolTreeArtwork.Art;
            if(id=="toxic-barrel")return ToxicBarrelArt.Create();
            if(string.IsNullOrEmpty(id))return null;
            return Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character")?.Visuals
                ??Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt")?.Get(id);
        }
        void TrackActor(BattleUnit actor)
        {
            if (actor == null || !actor.isActiveAndEnabled || actor.CurrentCell == null) return;
            bool allied = actor.Side == match.LocalSide;
            if (!allied && match.IsTraining) return;
            if (!actor.TryGetComponent<UnitPresentation>(out var figure)) return;

            // Combat summons may also be present in the roster. Process their figure once.
            if (!allied && match.Phase == MatchPhase.Preparation)
            {
                if (!hiddenRivals.Add(figure)) return;
                if (!suppressed.ContainsKey(figure)) suppressed.Add(figure, figure.IsFullyHidden);
                figure.SetFullyHidden(true);
                return;
            }

            if (!wantedFigures.Add(figure)) return;
            if (allied) figure.SetAlliedContact();
            else
            {
                int token = -Mathf.Abs(actor.GetInstanceID());
                View(token).Bind(token, actor.CurrentCell.Coordinates, figure);
            }
            tinted.Add(figure);
        }

        void ShowRevealedFormation()
        {
            // Only use the frozen formation and the skin snapshot for this side.
            match.RefreshRivalShadowBuffer(positions);
            foreach (var position in positions)
            {
                var cell = match.Board.GetCell(position.X, position.Y);
                if (cell == null || wanted.Contains(position.Token)) continue;
                string id = position.FigureId;
                var drawing = CharacterSkinArtwork.Resolve(Art(id), characterSkin?.Invoke(match.RivalSide, id));
                View(position.Token).Configure(position.Token, position.Cell, match.Mapper.GetWorldPosition(cell),
                    match.Mapper.CellSize.x, drawing, match.Mapper, match.RivalSide, match);
            }
        }

        void RestoreVisibility()
        {
            // Defer removals so neither collection needs a snapshot every frame.
            retiredFigures.Clear();
            foreach (var pair in suppressed)
                if (pair.Key == null || !hiddenRivals.Contains(pair.Key)) retiredFigures.Add(pair.Key);
            foreach (var figure in retiredFigures)
            {
                if (figure != null) figure.SetFullyHidden(suppressed[figure]);
                suppressed.Remove(figure);
            }

            retiredFigures.Clear();
            foreach (var figure in tinted)
                if (figure == null || !wantedFigures.Contains(figure)) retiredFigures.Add(figure);
            foreach (var figure in retiredFigures)
            {
                if (figure != null) figure.SetRivalContact(false);
                tinted.Remove(figure);
            }
            retiredFigures.Clear();
        }

        public void Refresh()
        {
            if (match == null || (match.Phase != MatchPhase.Preparation && match.Phase != MatchPhase.Combat))
            {
                Clear();
                return;
            }

            wanted.Clear();
            wantedFigures.Clear();
            hiddenRivals.Clear();
            foreach (var actor in match.Actors.Values) TrackActor(actor);
            var summons = match.Simulation?.CombatOnlyUnits;
            if (summons != null)
                for (int i = 0; i < summons.Count; i++) TrackActor(summons[i]);

            if (match.Phase == MatchPhase.Preparation && !match.IsTraining) ShowRevealedFormation();
            RestoreVisibility();

            expired.Clear();
            foreach (var pair in views)
                if (!wanted.Contains(pair.Key)) expired.Add(pair.Key);
            foreach (int token in expired)
            {
                Release(views[token]);
                views.Remove(token);
            }
        }
        static void Release(OpponentEchoView view)
        {if(view==null)return;view.gameObject.SetActive(false);if(Application.isPlaying)Object.Destroy(view.gameObject);else Object.DestroyImmediate(view.gameObject);}
        public void Clear()
        {
            foreach(var pair in suppressed)if(pair.Key!=null)pair.Key.SetFullyHidden(pair.Value);suppressed.Clear();
            foreach(var figure in tinted)if(figure!=null)figure.SetRivalContact(false);tinted.Clear();
            foreach(var view in views.Values)Release(view);views.Clear();
            positions.Clear();
            wanted.Clear();
            wantedFigures.Clear();
            hiddenRivals.Clear();
            retiredFigures.Clear();
            expired.Clear();
        }
        void Unsubscribe(){if(match!=null){match.Changed-=Refresh;match.ActorCreated-=Created;}}
        void OnDisable(){Unsubscribe();Clear();match=null;characterSkin=null;}
        void OnDestroy()=>Clear();
    }
}
