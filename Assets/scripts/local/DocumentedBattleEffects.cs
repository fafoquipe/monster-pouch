using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    /// <summary>Presentation only: consumes authoritative combat targets, energy and tile effects.</summary>
    public sealed partial class DocumentedBattleEffects : MonoBehaviour
    {
        private sealed class Badge
        {
            public RectTransform Root;
            public UnitPresentation View;
            public AlveyrWindsGraphic Winds;
            public ProjectileVisualTarget WindsCenter;
        }
        private MatchController match;
        private RectTransform canvas, layer;
        private Camera worldCamera;
        private Font font;
        private ProjectileArtCatalog projectiles;
        private ProjectileVisualRegistry projectileVisuals;
        private readonly Dictionary<BattleUnit, Badge> badges = new Dictionary<BattleUnit, Badge>();
        private readonly Dictionary<string, Image> ground = new Dictionary<string, Image>();
        private readonly Dictionary<string, Sprite> pixels = new Dictionary<string, Sprite>();
        private readonly Dictionary<BattleUnit, (int frame, int count)> volleys = new Dictionary<BattleUnit, (int, int)>();
        private readonly Dictionary<BattleUnit, int> rollingFrames = new Dictionary<BattleUnit, int>();
        // Reuse removal buffers instead of copying both dictionaries every update.
        private readonly List<BattleUnit> expiredBadges = new List<BattleUnit>(16);
        private readonly List<string> expiredGround = new List<string>(32);
        // Keep the string identities shared by icons and persistent visuals for one simulation.
        private readonly Dictionary<(string kind, BoardSide side, int x, int y), string> groundKeys =
            new Dictionary<(string, BoardSide, int, int), string>();
        private readonly HashSet<string> wantedGround = new HashSet<string>();
        private float groundRefresh;
        private CombatSimulation visibleSimulation;
        private UnitArt flower;
        private Sprite authoredFlower;

        public void Configure(MatchController owner, RectTransform uiCanvas, Camera camera, ProjectileVisualRegistry visualRegistry = null)
        {
            Unsubscribe(); ClearGumTiles(); ClearImpactVisuals(); match = owner; canvas = uiCanvas; worldCamera = camera;
            naturalisClips.Clear();
            projectileVisuals = visualRegistry;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            projectiles = Resources.Load<ProjectileArtCatalog>("MonsterPouch/ProjectileArt");
            if (layer == null) layer = Rect("Documented battle effects", canvas, Vector2.zero);
            layer.anchorMin = Vector2.zero; layer.anchorMax = Vector2.one; layer.offsetMin = layer.offsetMax = Vector2.zero;
            match.ActorCreated += ActorCreated; match.Attacked += Attacked; match.AbilityUsed += AbilityUsed; match.Impacted += Impacted;
            match.ActorCreated += PlantedBrolTree;
            match.ProjectileBounced += ContactProjectileBounced;
            match.FishShieldLaunched += FishShieldLaunched;
            match.HealingRoseLaunched += HealingRoseLaunched;
            match.AlvoraNoteLaunched += AlvoraNoteLaunched;
            match.BoulderRolled += BoulderRolled;
            match.ReflectedMoonLaunched += ReflectedMoonLaunched;
            match.KazuruRingLaunched += KazuruRingLaunched;
            match.DashStarted += DashStarted;
            match.FlowerCastStarted += FlowerCastStarted;
            match.ConesLaunched += ConesLaunched;
            match.ColoredGumLaunched += ColoredGumLaunched;
            match.AreaEffect += AreaEffect;
            match.JazzyBarrelDetonated += BarrelBurst;
            match.Displaced += GeotharDisplaced;
            foreach (var entry in match.Actors) ActorCreated(entry.Value, entry.Key);
        }

        // Existing Anuik/Bugui/Kayon artwork remains owned by LocalGameUI. All other documented ranged attacks use this helper.
        public static bool HandlesProjectile(BattleUnit actor)
        {
            if (actor == null || !actor.BaseStats.UsesDocumentedRules || actor.BaseStats.AttackRange <= 1) return false;
            string id = actor.BaseStats.DefinitionId;
            return id != "anuik" && id != "kayon";
        }

        private void ActorCreated(BattleUnit actor, OwnedUnit owned)
        {
            if (actor == null || badges.ContainsKey(actor)) return;
            var root = Rect("energy-status-" + actor.UnitId, layer, new Vector2(58, 26));
            var view = actor.GetComponent<UnitPresentation>();
            if (owned.Definition.Id == "flower" && view != null)
            {
                if (flower == null)
                {
                    Sprite bloom = FlowerSprite();
                    flower = new UnitArt { Id = "flower", Portrait = bloom, WorldWidth = .4f,
                        ReferencePixelWidth = authoredFlower != null ? bloom.rect.width : 15,
                        IdleDirections = Enumerable.Repeat(bloom, 8).ToArray(), AttackDirections = Enumerable.Repeat(bloom, 8).ToArray() };
                }
                var skin=actor.GetComponent<CharacterSkinBinding>()?.Skin;
                view.Configure(actor, match.Mapper, CharacterSkinArtwork.Summon(flower,skin));
            }
            if(owned.Definition.Id=="toxic-barrel"&&view!=null&&match.Simulation.TryGetJazzyBarrelLaunch(actor,out var launch))
                view.Move(match.Mapper.GetWorldPosition(launch),match.Mapper.GetWorldPosition(actor.CurrentCell),actor.FlightDuration);
            if (owned.Definition.Id == "kazuru")
            {
                var orbit = actor.GetComponent<KazuruRingOrbit>() ?? actor.gameObject.AddComponent<KazuruRingOrbit>();
                orbit.Configure(actor, match);
            }
            if (owned.Definition.Id == "martio")
                (actor.GetComponent<MartioCelestialOrbit>() ?? actor.gameObject.AddComponent<MartioCelestialOrbit>()).Configure(actor, match);
            badges[actor] = new Badge { Root = root, View = view };
        }

        void PlantedBrolTree(BattleUnit actor, OwnedUnit owned)
        {
            if (owned.Definition.Id != BrolReworkDefinition.Tree || match.Phase != MatchPhase.Combat ||
                actor == null || actor.UnitId.EndsWith("/brol-tree-decoy", System.StringComparison.Ordinal)) return;
            var clip = CharacterUiArtwork.GetCharacter("arboreo")?.Animations?.Trick(2);
            actor.GetComponent<UnitPresentation>()?.StartBrolEmergence(match.Simulation, clip?.Duration(.48f) ?? .48f);
        }

        private void Attacked(BattleUnit actor, BattleUnit target, bool projectile)
        {
            if(TryAlvoraNote(actor,target))return;
            if (TryMaestroWave(match.CurrentAttackPresentation)) return;
            TryBoardWeaponStrike(actor, target);
            ContactEffects?.TrackContactFlight(match.CurrentAttackPresentation, projectile, projectileVisuals);
            if (TryVolkanarAttack(actor, target)) return;
            if (TryNaturalisBasic(actor, target)) return;
            if (actor != null && actor.BaseStats.DefinitionId == "martio")
            { actor.GetComponent<MartioCelestialOrbit>()?.Attack(); return; }
            if (actor != null && target != null && actor.BaseStats.DefinitionId == "hymay")
            {
                StartWhip(actor, target);
                return;
            }
            if (actor != null && target != null && actor.BaseStats.DefinitionId == "kazuru" && !projectile)
                actor.GetComponent<KazuruRingOrbit>()?.Strike(target);
            // A released ability has its own schedule even when the owner's basic is melee.
            if (actor != null && target != null && (projectile || match.CurrentAttackPresentation?.IsAbility == true) && TryAquarionBasicFlight(actor, target)) return;
            if (!projectile || !HandlesProjectile(actor) || target == null) return;
            if (TryAireolaFlight(actor, target)) return;
            if (CombatSimulation.IsInstantRay(actor))
            {
                // Impacted draws the ray on the authoritative hit tick, including the first preparation after a Super.
                return;
            }
            if (actor.BaseStats.DefinitionId == "trimol" && rollingFrames.TryGetValue(actor, out int rolledFrame) && rolledFrame == Time.frameCount) return;
            volleys.TryGetValue(actor, out var previous);
            int order = previous.frame == Time.frameCount ? previous.count : 0;
            volleys[actor] = (Time.frameCount, order + 1);
            var emission = match.CurrentAttackPresentation; // Immutable context captured inside the synchronous callback.
            StartCoroutine(Flight(actor, target, order, CombatSimulation.GetImpactDelay(actor, target), -1, emission));
        }

        static float ContactCells(BattleUnit source,bool ability)
            => ImpactPresentationSettings.ContactCells(source!=null&&source.BaseStats.EnergyMax>0,ability);

        private IEnumerator InstantRay(BattleUnit owner, Vector3 source, Vector3 target, bool electric, bool ability,ProjectileVisualTarget follow=null)
        {
            var simulation = match.Simulation;
            var root = Rect(electric?"super-ray-stein":"instant-ray-sepora", layer, Vector2.zero);
            var launch=new ProjectileVisualTarget(owner,Vector3.up*.5f);
            source=launch.Sample();if(follow!=null)target=follow.Sample();
            Vector2 from = Point(source), to = Point(target);
            UnitArt art=projectileVisuals?.Get(owner.BaseStats.DefinitionId)?.Visuals;
            float width=ability ? art?.AbilityRayWidth ?? 1 : art?.BasicRayWidth ?? 1;
            const int segments = CharacterVfxGeometry.Segments;
            var beams=new Image[segments*2];
            Vector2 last = from;
            for (int i = 1; i <= segments; i++)
            {
                Vector2 next = Round(CharacterVfxGeometry.RayPoint(from,to,i));
                Vector2 delta = next - last;
                for (int pass = 0; pass < 2; pass++)
                {
                    float thickness = CharacterVfxGeometry.RayThickness(pass,width);
                    var segment = Box(pass == 0 ? "ray-glow" : "ray-core", root, new Vector2(delta.magnitude + 1, thickness),
                        pass == 0 ? (electric?new Color(.15f,.72f,1,.9f):new Color(.89f,.2f,1f,.85f)) : new Color(1,.98f,1));
                    segment.rectTransform.anchoredPosition = Round((last + next) * .5f);
                    segment.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                    beams[(i-1)*2+pass]=segment;
                    SmoothAttackFxRuntime.Segment(segment,owner.BaseStats.DefinitionId,"beam");
                }
                last = next;
            }
            Color contactColor=electric?new Color(.48f,.88f,1f):new Color(.96f,.56f,1f);
            var contact = Box("ray-contact", root, Vector2.one*ContactCellPixels(target)*ContactCells(owner,ability), contactColor);
            contact.sprite=SmoothAttackFxRuntime.Sprite(owner.BaseStats.DefinitionId,"impact");
            contact.rectTransform.anchoredPosition = Round(to);
            // Create the complete visible ray synchronously before yielding, without any travel/windup animation.
            float elapsed = 0;
            float duration=electric?.32f:.18f;
            while (elapsed < duration && match.Simulation == simulation && match.Phase != MatchPhase.Menu)
            {
                float t=Mathf.Clamp01(elapsed/duration);
                source=launch.Sample();if(follow!=null)target=follow.Sample();
                from=Point(source);to=Point(target);last=from;
                for(int i=1;i<=segments;i++)
                {
                    var next=Round(CharacterVfxGeometry.RayPoint(from,to,i));var delta=next-last;
                    for(int pass=0;pass<2;pass++)
                    {
                        var beam=beams[(i-1)*2+pass];
                        beam.rectTransform.anchoredPosition=Round((last+next)*.5f);
                        beam.rectTransform.sizeDelta=new Vector2(delta.magnitude+1,CharacterVfxGeometry.RayThickness(pass,width));
                        beam.rectTransform.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
                    }
                    last=next;
                }
                contact.rectTransform.anchoredPosition=Round(to);
                contact.color=Alpha(contactColor,1f-t);
                contact.rectTransform.localScale=Vector3.one*Mathf.Lerp(.65f,1f,t);
                OwnAttackFxRuntime.ApplyBound(contact,owner.BaseStats.DefinitionId,ability?"special":"attack","impact",target-source,t);
                elapsed += EffectDelta;
                yield return null;
            }
            if (root != null) Destroy(root.gameObject);
        }

        private void BoulderRolled(BattleUnit actor, BoardCell from, BoardCell to, float travel)
        {
            if (actor == null || from == null || to == null) return;
            rollingFrames[actor] = Time.frameCount;
            StartCoroutine(RollingRock(actor, match.Mapper.GetWorldPosition(from), match.Mapper.GetWorldPosition(to), Mathf.Max(.1f, travel), true));
        }

        private IEnumerator RollingRock(BattleUnit actor, Vector3 from, Vector3 to, float duration, bool large, BattleUnit homingTarget=null)
        {
            var simulation = match.Simulation;
            var endpoint=homingTarget!=null?ProjectileVisualTarget.Center(homingTarget):null;
            var floorTarget=homingTarget!=null?new ProjectileVisualTarget(homingTarget,Vector3.zero):null;
            var root = Rect("rolling-rock-trimol", layer, Vector2.zero);
            var shadow = Box("rock-shadow", root, new Vector2(large ? 35 : 24, 10), new Color(0, 0, 0, .35f));
            shadow.sprite = ProjectileProceduralArt.Pixel("rock-shadow",pixels);
            var rock = Box("rolling-rock", root, Vector2.one * (large ? 38 : 27), Color.white);
            rock.sprite = ProjectileProceduralArt.Pixel("trimol",pixels);
            var dust = new Image[3];
            for (int i = 0; i < dust.Length; i++) dust[i] = Box("rock-dust", root, Vector2.one * (5 - i), new Color(.76f, .68f, .49f, .65f));
            Vector2 start = Point(from), end = Point(to), direction = (end - start).normalized;
            float elapsed = 0,released=simulation.Elapsed;
            var heading = new ProjectileFlightHeading();
            while (simulation.Elapsed-released < duration && Current(simulation) && (endpoint==null||endpoint.IsCurrent))
            {
                if(endpoint!=null){to=endpoint.Sample();end=Point(to);direction=(end-start).normalized;}
                elapsed = ProjectileFlightRendering.TimelineElapsed(simulation,released,duration); float t = Mathf.Clamp01(elapsed / duration);
                Vector3 position = Vector3.Lerp(from, to, t);
                Vector3 floor=Vector3.Lerp(from,floorTarget!=null?floorTarget.Sample():to,t);
                root.anchoredPosition = Round(Point(floor));
                rock.sprite=ProjectileProceduralArt.Pixel("trimol",pixels);
                var pose=ProjectileFlightRendering.Rock(rock.sprite,large,ProjectileAnimationTime(actor,t,large?ProjectileVisualSource.Ability:ProjectileVisualSource.Basic),Vector2.Distance(start,end),direction.x);
                var projected=Point(position)+pose.Offset*(endpoint!=null?1-t:1);
                pose.Rotation=heading.Sample(projected,end-start);
                pose.Apply(rock);
                rock.rectTransform.anchoredPosition=projected-Point(floor);
                float sizeRatio = SizeProjectile(rock, actor, pose.Size, position, large ? ProjectileVisualSource.Ability : ProjectileVisualSource.Basic);
                    OwnAttackFxRuntime.ApplyBound(rock,"trimol",large?"passive":"attack","flight",heading.Direction,t,source:actor);
                ProjectileFlightRendering.RockShadow(shadow.sprite,large,sizeRatio).Apply(shadow);
                for (int i = 0; i < dust.Length; i++)
                {
                    var dustPose=ProjectileFlightRendering.RockDust(i,ProjectileAnimationTime(actor,elapsed,large?ProjectileVisualSource.Ability:ProjectileVisualSource.Basic),direction,sizeRatio);
                    dustPose.Apply(dust[i]);dust[i].rectTransform.anchoredPosition=dustPose.Offset;
                }
                yield return null;
            }
            if (root != null) Destroy(root.gameObject);
        }

        private void KazuruRingLaunched(BattleUnit actor, BattleUnit target, float travel)
        {
            ContactEffects?.TrackReleasedContactFlight(actor,target,travel);
            // The follow-up starts on the simulation release tick, without a new basic attack animation.
            if (actor != null && target != null) StartCoroutine(Flight(actor, target, 1, travel, 0, null, ProjectileVisualSizing.Resolve(projectileVisuals, actor)));
        }

        private IEnumerator Flight(BattleUnit actor, BattleUnit target, int order, float impactDelay, float releaseWindup = -1, CombatAttackPresentationSnapshot emission = null, ProjectileVisualSlot releasedSlot = null)
        {
            CombatSimulation simulation = match.Simulation;
            var visualSlot = releasedSlot ?? ProjectileVisualSizing.ResolveEmission(projectileVisuals, emission, actor, target);
            string id = actor.BaseStats.DefinitionId;
            bool stickyGum = id == "tsu" && simulation.IsStickyGumAttack(actor);
            float windup = releaseWindup >= 0 ? releaseWindup : CombatSimulation.GetAttackWindup(actor), elapsed = 0;
            float released=(emission?.EmittedAtSeconds??simulation.Elapsed)+windup;
            int attackVersion=actor.AttackResetVersion;
            while (simulation.PrecisionElapsed+.00001f<released && Current(simulation) && actor!=null && actor.AttackResetVersion==attackVersion)yield return null;
            if (!Current(simulation) || actor == null || target == null) yield break;
            if (id == "bugui" && emission != null && !emission.IsAbility)
            {
                if (actor.CombatResetVersion != emission.SourceResetVersion ||
                    target.CombatResetVersion != emission.TargetResetVersion ||
                    emission.PinnyLaunchConfirmed == false) yield break;
            }
            if (actor.AttackResetVersion != attackVersion && emission?.PinnyLaunchConfirmed != true) yield break;
            if (id == "trimol")
            {
                yield return RollingRock(actor, new ProjectileVisualTarget(actor,Vector3.zero).Sample(), ProjectileVisualTarget.Center(target).Sample(), Mathf.Max(.1f, impactDelay - windup), false,target);
                yield break;
            }
            if(id=="jazar")
            {
                yield return ToxicFlight(actor,target,Mathf.Max(.1f,impactDelay-windup));
                yield break;
            }
            if (stickyGum)
            {
                yield return GumFlight(actor, target, null, Mathf.Max(.1f, impactDelay - windup));
                yield break;
            }
            var style = id == "gochan" || id == "tsu" ? null : projectiles?.Get(id);
            var image = Box("documented-projectile-" + id, layer, new Vector2(24, 24), Color.white);
            Vector3 start = new ProjectileVisualTarget(actor,Vector3.up*.5f).Sample();
            var endpoint=ProjectileVisualTarget.Center(target);
            float travel = Mathf.Max(.01f, impactDelay - windup); elapsed = 0;
            var heading = new ProjectileFlightHeading();
            Vector2 FlightPoint(float phase,Vector3 destination)
            {
                float spread=order%2==0?-1:1;
                return Point(Vector3.Lerp(start,destination,phase))+new Vector2(spread*Mathf.Sin(phase*Mathf.PI)*(6+order*3),Mathf.Sin(phase*Mathf.PI)*3);
            }
            // One independent drawing per Pinny flight even if a single Step spanned
            // its entire trajectory. Never restart the clock or replay the impact.
            bool firstPinnySample = id == "bugui" && emission != null && !emission.IsAbility;
            while ((firstPinnySample || simulation.PrecisionElapsed-released < travel) && Current(simulation) && endpoint.IsCurrent)
            {
                bool skipped = firstPinnySample && simulation.PrecisionElapsed-released >= travel;
                firstPinnySample = false;
                elapsed = skipped ? travel * .5f : ProjectileFlightRendering.TimelineElapsed(simulation,released,travel);
                float t = Mathf.Clamp01(elapsed / travel);
                Vector3 end = endpoint.Sample();
                Vector3 position = Vector3.Lerp(start, end, t);
                // Separate twin/triple trajectories even if they strike the same captured target.
                Vector2 p = FlightPoint(t,end);
                image.rectTransform.anchoredPosition = p;
                if (style != null && style.Flight != null && style.Flight.Length > 0)
                {
                    ProjectileFlightRendering.Catalog(style, visualSlot?.AnimationTime(elapsed)??elapsed).Apply(image);

                }
                else
                {
                    image.rectTransform.sizeDelta = new Vector2(24, 24);
                    image.sprite = ProjectileProceduralArt.Pixel(id,pixels);
                    if(id=="gochan")
                    {
                        ProjectileFlightRendering.FireSeal(image.sprite,visualSlot?.AnimationTime(t)??t).Apply(image);
                    }
                }
                image.rectTransform.localRotation=Quaternion.Euler(0,0,heading.Sample(p,heading.HasSample ? Vector2.zero : FlightPoint(Mathf.Min(1,t+.001f),end)-FlightPoint(Mathf.Max(0,t-.001f),end)));
                SizeProjectile(image, visualSlot, image.rectTransform.sizeDelta, position);
                    OwnAttackFxRuntime.ApplyBound(image,id,emission?.IsAbility==true?"special":"attack","flight",heading.Direction,t,visualSlot,source:actor);
                yield return null;
            }
            if (image != null) Destroy(image.gameObject);
        }

        private void AbilityUsed(BattleUnit actor, string kind)
        {
            if (actor == null || layer == null) return;
            if (UnitPresentation.IsPinnyStackFeedback(actor.BaseStats.DefinitionId,kind)) return;
            if (IsVolkanarEffect(kind) && VolkanarArt != null) return;
            if (TryNaturalisActive(actor, kind)) return;
            if (IsAireolaAbility(kind)) return;
            if (IsAquarionAbility(kind)) return;
            if (GeotharOwns(actor) && GeotharHasArea(kind)) return;
            // The persistent lunar shields own Bugaloo's cast visual, without a generic golden burst.
            if (kind == "bugaloo-super") return;
            if (kind == "hymay-super") MarkWhipSuper(actor);
            // Income uses the actual Moonken artwork and the currency HUD flight.
            if (kind == "blotan-income" || kind == "blotun-moonken-generation") return;
            string word = kind == "tokoro-sleep" ? "ZZZ" : "";
            Color color = kind.Contains("flo") ? new Color(.5f, 1, .65f) : kind.Contains("sepora") ? new Color(1, .4f, .85f) : new Color(1, .82f, .25f);
            float duration = actor.GetComponent<UnitPresentation>()?.GetAbilityDuration(kind) ?? .55f;
            StartCoroutine(Pulse(actor.transform.position + Vector3.up * .65f, word, color, duration));
        }

        private void Impacted(BattleUnit actor, BattleUnit target, int damage)
        {
            ContactBoardWeaponStrike(actor, target);
            var contact=match.Simulation?.CurrentImpactPresentation;
            if(ContactEffects==null||!ContactEffects.ObserveContact(actor,target,damage,contact))return;
            // ObserveContact already rejected stale versions, duplicate receipts and unapplied hits.
            if (contact != null && contact.EffectId == AireolaWindsEffect && !contact.IsBasic &&
                !contact.IsAbility && !contact.IsPeriodic && actor.BaseStats.DefinitionId == "alveyr")
            {
                StartCoroutine(AlveyrReflection(match.Simulation, contact));
                return;
            }
            if(actor.BaseStats.DefinitionId=="martio")return; // Authoritative MartioContacts owns each lane impact/terminal.
            if(contact?.EffectId=="stein-super")
            { StartCoroutine(InstantRay(actor,Vector3.zero,ContactPosition(target),true,true,ProjectileVisualTarget.Center(target)));return; }
            // Preserve authored area contacts; adding a second common flash would double the impact.
            if(contact!=null&&contact.IsAbility&&
                (IsVolkanarEffect(contact.EffectId)||(IsAquarionAbility(contact.EffectId)&&contact.EffectId!=MaestroWaveFlight.EffectId)||
                 GeotharHasArea(contact.EffectId)||contact.EffectId=="korran-bastion-imperial:rupture"))return;
            // Aireola contact clips come from settled, origin-aware module events.
            if (AireolaOwns(actor)&&(contact==null||contact.IsBasic||contact.IsAbility&&IsAireolaAbility(contact.EffectId))) return;
            if (GeotharImpact(actor, target, damage)) return;
            if (actor != null && target != null)
            {
                if(CombatSimulation.IsInstantRay(actor))
                { StartCoroutine(InstantRay(actor,actor.transform.position+Vector3.up*.5f,ContactPosition(target),false,contact!=null&&contact.IsAbility,ProjectileVisualTarget.Center(target))); return; }
                if(actor.BaseStats.DefinitionId=="hymay")
                {if(!ResolveWhipContact(actor,target))ContactEffects.PresentContact(actor,target,contact,null);return;}
                if (damage > 0 && actor.BaseStats.DefinitionId == "atong")
                { StartCoroutine(HammerGroundImpact(new ProjectileVisualTarget(target,Vector3.zero).Sample(),new ProjectileVisualTarget(target,Vector3.zero))); return; }
                if (damage > 0 && actor.BaseStats.DefinitionId == "popow")
                { StartCoroutine(PunchImpact(ContactPosition(target),actor.transform.position,ContactCellPixels(ContactPosition(target))*ContactCells(actor,contact!=null&&contact.IsAbility)/70f,actor.BaseStats.DefinitionId,ProjectileVisualTarget.Center(target))); return; }
            }
            if (NaturalisOwns(actor?.BaseStats.DefinitionId)&&(contact==null||contact.IsBasic)) return;
            if(actor.BaseStats.DefinitionId=="jazar")
            {StartCoroutine(ToxicSplash(ContactPosition(target),ProjectileVisualTarget.Center(target)));return;}
            ContactEffects.PresentContact(actor,target,contact,projectiles?.Get(actor.BaseStats.DefinitionId));
        }

        private IEnumerator Pulse(Vector3 position, string word, Color color, float duration = .55f)
        {
            var simulation = match.Simulation;
            var root = Rect("ability-feedback", layer, new Vector2(32, 32));
            var sparks = new Image[4];
            for (int i = 0; i < 4; i++) sparks[i] = Box("spark", root, new Vector2(4, 4), color);
            Text label = word.Length > 0 ? Label(root, word, new Vector2(100, 18), 11) : null;
            if (label != null) label.color = color;
            float elapsed = 0;
            while (elapsed < duration && match.Simulation == simulation && match.Phase != MatchPhase.Menu)
            {
                elapsed += Time.deltaTime; float t = Mathf.Clamp01(elapsed / duration);
                root.anchoredPosition = Round(Point(position) + Vector2.up * t * 12);
                for (int i = 0; i < 4; i++)
                {
                    float angle = i * Mathf.PI * .5f;
                    sparks[i].rectTransform.anchoredPosition = Round(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (8 + t * 21));
                    sparks[i].color = new Color(color.r, color.g, color.b, 1 - t);
                }
                if (label != null) { label.rectTransform.anchoredPosition = new Vector2(0, 22); label.color = new Color(color.r, color.g, color.b, 1 - t * .7f); }
                yield return null;
            }
            if (root != null) Destroy(root.gameObject);
        }

        private void LateUpdate()
        {
            if (match == null || layer == null) return;
            ResumeMineraDust();
            bool layerVisible = match.Phase != MatchPhase.Menu;
            if (layer.gameObject.activeSelf != layerVisible) layer.gameObject.SetActive(layerVisible);
            DrawMartioFlights();
            expiredBadges.Clear();
            foreach (var pair in badges)
            {
                BattleUnit unit = pair.Key; Badge badge = pair.Value;
                if (badge.Winds != null || (unit != null && unit.BaseStats.DefinitionId == "alveyr"))
                    RefreshAlveyrWinds(unit, badge);
                if (unit == null) { if (badge.Root != null) Destroy(badge.Root.gameObject); expiredBadges.Add(pair.Key); continue; }
                bool visible = unit.IsAlive && !unit.IsUnderground && unit.gameObject.activeInHierarchy &&
                    (match.Phase == MatchPhase.Preparation || match.Phase == MatchPhase.Combat);
                var badgeObject = badge.Root.gameObject;
                if (badgeObject.activeSelf != visible) badgeObject.SetActive(visible);
                if (!visible) continue;
                badge.Root.anchoredPosition = Round(Point(unit.transform.position + Vector3.up * 1.38f) + Vector2.down * 2);

            }
            foreach (var unit in expiredBadges)
            {
                badges.Remove(unit); volleys.Remove(unit); rollingFrames.Remove(unit);
            }
            expiredBadges.Clear();
            if (match.Simulation != visibleSimulation)
            {
                ClearPersistentGround();
                groundKeys.Clear();
                visibleSimulation = match.Simulation; groundRefresh = 0;
                volleys.Clear(); rollingFrames.Clear();
            }
            groundRefresh -= Time.unscaledDeltaTime;
            if (groundRefresh <= 0) { groundRefresh = .1f; RefreshGround(); RefreshGumTiles(); }
            AnimatePersistentGround();
        }

        private void RefreshGround()
        {
            wantedGround.Clear();
            if (match.Phase == MatchPhase.Combat && match.Simulation != null)
            {
                var effects = match.Simulation.GroundEffects;
                for (int i = 0; i < effects.Count; i++)
                {
                    var effect = effects[i];
                    var identity = (effect.Kind, effect.Side, effect.Cell.X, effect.Cell.Y);
                    if (!groundKeys.TryGetValue(identity, out string key))
                    {
                        key = effect.Kind + ":" + effect.Side + ":" + effect.Cell.X + ":" + effect.Cell.Y;
                        groundKeys.Add(identity, key);
                    }
                    wantedGround.Add(key);
                    if (RefreshPersistentGround(key, effect)) continue;
                    if (!ground.TryGetValue(key, out var icon))
                    {
                        icon = Box("ground-" + key, layer, effect.Kind == "cone" ? new Vector2(30, 30) : new Vector2(26, 26), new Color(1, 1, 1, effect.Kind == "cone" ? 1f : .8f));
                        icon.sprite = PixelSprite(effect.Kind); icon.transform.SetAsFirstSibling(); ground[key] = icon;
                    }
                    icon.rectTransform.anchoredPosition = Round(Point(match.Mapper.GetWorldPosition(effect.Cell)));
                }
            }
            expiredGround.Clear();
            foreach (var pair in ground)
                if (!wantedGround.Contains(pair.Key))
                {
                    if (pair.Value != null) Destroy(pair.Value.gameObject);
                    expiredGround.Add(pair.Key);
                }
            foreach (var key in expiredGround) ground.Remove(key);
            expiredGround.Clear();
            PrunePersistentGround();
        }

        private bool Current(CombatSimulation simulation) => isActiveAndEnabled && match != null && match.Simulation == simulation && match.Phase == MatchPhase.Combat;
        private Vector2 Point(Vector3 world)
        {
            var owner=canvas.GetComponentInParent<Canvas>();
            var root=owner!=null?owner.rootCanvas:null;
            // Overlay uses screen coordinates directly; camera/world-space Canvas needs its rendering camera.
            var uiCamera=root!=null&&root.renderMode!=RenderMode.ScreenSpaceOverlay?root.worldCamera??worldCamera:null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, worldCamera.WorldToScreenPoint(world), uiCamera, out Vector2 point);
            return point;
        }
        private static Vector2 Round(Vector2 p) => new Vector2(Mathf.Round(p.x), Mathf.Round(p.y));
        private static RectTransform Rect(string name, Transform parent, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f); rect.sizeDelta = size; return rect;
        }
        private static Image Box(string name, Transform parent, Vector2 size, Color color)
        {
            var image = Rect(name, parent, size).gameObject.AddComponent<Image>(); image.color = color; image.raycastTarget = false; return image;
        }
        private Text Label(Transform parent, string text, Vector2 size, int fontSize)
        {
            var label = Rect("status-text", parent, size).gameObject.AddComponent<Text>(); label.font = font; label.fontSize = fontSize;
            label.text = text; label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow; label.verticalOverflow = VerticalWrapMode.Overflow; return label;
        }

        private Sprite FlowerSprite()
        {
            if (authoredFlower == null)
                authoredFlower = Resources.LoadAll<Sprite>("MonsterPouch/Effects/Floral/flo-healing-bloom-v1").FirstOrDefault();
            // Imported art stays owned by Resources; only generated fallback sprites are disposed below.
            return authoredFlower != null ? authoredFlower : PixelSprite("flower");
        }

        // Small code-native pixel symbols: no character image is modified or redrawn here.
        private Sprite PixelSprite(string kind)
        {
            if(MonsterPouch.Gameplay.Presentation.SmoothAttackFxCatalog.Supports(kind))return SmoothAttackFxRuntime.Sprite(kind);
            switch(kind)
            {
                case "heart":return SmoothAttackFxRuntime.Sprite("anuik");
                case "toxic-glob":case "toxic-bubble":return SmoothAttackFxRuntime.Sprite("jazar");
                case "toxic-pop":case "toxic-puddle":return SmoothAttackFxRuntime.Sprite("jazar","impact");
                case "flower":return SmoothAttackFxRuntime.Sprite("flo","flight");
            }
            return ProjectileProceduralArt.Pixel(kind,pixels);
        }

        private void Unsubscribe()
        {
            ClearPersistentGround();
            ClearMartioVisuals();
            if (match == null) return;
            match.ActorCreated -= ActorCreated; match.Attacked -= Attacked; match.AbilityUsed -= AbilityUsed; match.Impacted -= Impacted;
            match.ActorCreated -= PlantedBrolTree;
            match.ProjectileBounced -= ContactProjectileBounced;
            match.FishShieldLaunched -= FishShieldLaunched;
            match.HealingRoseLaunched -= HealingRoseLaunched;
            match.AlvoraNoteLaunched -= AlvoraNoteLaunched;
            match.BoulderRolled -= BoulderRolled;
            match.ReflectedMoonLaunched -= ReflectedMoonLaunched;
            match.KazuruRingLaunched -= KazuruRingLaunched;
            match.DashStarted -= DashStarted;
            match.FlowerCastStarted -= FlowerCastStarted;
            match.ConesLaunched -= ConesLaunched;
            match.ColoredGumLaunched -= ColoredGumLaunched;
            ClearGumTiles();
            match.AreaEffect -= AreaEffect;
            match.JazzyBarrelDetonated -= BarrelBurst;
            match.Displaced -= GeotharDisplaced;
        }
        private void OnDestroy()
        {
            Unsubscribe();
            ClearImpactVisuals();
            foreach (Sprite sprite in pixels.Values) if (sprite != null) { ProjectileVisualSizing.UnregisterProcedural(sprite); Destroy(sprite.texture); Destroy(sprite); }
            if (layer != null) Destroy(layer.gameObject);
        }
    }
}
