using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class DocumentedBattleEffects
    {
        sealed class MartioFlightView { public RectTransform Root; public Image[] Projectiles; public readonly ProjectileFlightHeading[] Headings=new ProjectileFlightHeading[3]; }
        sealed class MartioContactView { public RectTransform Root; public Image Impact, Wave; }
        readonly Dictionary<int, MartioFlightView> martioFlightViews = new Dictionary<int, MartioFlightView>();
        readonly Dictionary<int, MartioContactView> martioContactViews = new Dictionary<int, MartioContactView>();
        readonly HashSet<int> currentMartioVolleyIds = new HashSet<int>();
        readonly HashSet<int> currentMartioContactIds = new HashSet<int>();
        readonly List<int> expiredMartioIds = new List<int>();
        MartioVisualAssets martioArt;
        CombatSimulation martioSimulation;

        void ClearMartioVisuals()
        {
            foreach (var view in martioFlightViews.Values) if (view.Root != null) Destroy(view.Root.gameObject);
            foreach (var view in martioContactViews.Values) if (view.Root != null) Destroy(view.Root.gameObject);
            martioFlightViews.Clear(); martioContactViews.Clear();
            currentMartioVolleyIds.Clear(); currentMartioContactIds.Clear(); expiredMartioIds.Clear();
        }
        Vector3 MartioWorld(double x, double y)
        {
            float flip = match.Mapper.Flipped ? -1 : 1;
            return match.Mapper.GetWorldPosition(match.Board.GetCell(0, 0)) +
                new Vector3((float)x * match.Mapper.CellSize.x * flip, (float)y * match.Mapper.CellSize.y * flip);
        }
        void DrawMartioFlights()
        {
            var sim = match.Simulation;
            if (sim != martioSimulation) { ClearMartioVisuals(); martioSimulation = sim; }
            if (sim == null || !Current(sim) || sim.Finished) { ClearMartioVisuals(); return; }
            if (sim.MartioVolleys.Count == 0 && sim.MartioContacts.Count == 0)
            {
                ClearMartioVisuals();
                return;
            }
            if (martioArt == null) martioArt = Resources.Load<MartioVisualAssets>("MonsterPouch/Martio/MartioVisualAssets");
            if (martioArt == null) return;
            float martioBetweenTicks = sim.PresentationElapsed - sim.Elapsed;
            currentMartioVolleyIds.Clear();
            for (int volleyIndex = 0; volleyIndex < sim.MartioVolleys.Count; volleyIndex++) {
                var volley = sim.MartioVolleys[volleyIndex];
                currentMartioVolleyIds.Add(volley.Id);
                if (!martioFlightViews.TryGetValue(volley.Id, out var view)) {
                    view = new MartioFlightView { Root = Rect("Martio volley " + volley.Id, layer, Vector2.zero), Projectiles = new Image[3] };
                    for (int i = 0; i < 3; i++) { view.Projectiles[i] = Box("Martio projectile " + i, view.Root, Vector2.one, Color.white); view.Projectiles[i].preserveAspect = true; }
                    martioFlightViews.Add(volley.Id, view);
                }
                double progress = System.Math.Max(0, volley.Flight.Progress - volley.Speed * (CombatSimulation.TickDuration - martioBetweenTicks));
                for (int i = 0; i < 3; i++) {
                    var image = view.Projectiles[i]; var projectile = (BraidedProjectile)i;
                    image.enabled = volley.Flight.IsActive(projectile); if (!image.enabled) { AttackSpeedAuraBinding.Clear(image); continue; }
                    var point = volley.Flight.PositionAt(projectile, progress);
                    Vector3 position = MartioWorld(point.X, point.Y) + Vector3.up * .4f;
                    float cellPixels = ContactCellPixels(position);
                    var projected=Point(position);
                    Vector2 initial=Vector2.zero;
                    if(!view.Headings[i].HasSample)
                    {
                        var ahead=volley.Flight.PositionAt(projectile,progress+.001);
                        initial=Point(MartioWorld(ahead.X,ahead.Y)+Vector3.up*.4f)-projected;
                    }
                    var frames = i == 0 ? martioArt.Mars.Flight : martioArt.Moon.Flight;
                    // i is local to this three-lane group, including both lateral groups.
                    var pose=ProjectileFlightRendering.Celestial(frames, ProjectileAnimationTime(volley.Source,sim.Elapsed+martioBetweenTicks,ProjectileVisualSource.Basic,i==0?"mars":"moons"), cellPixels, i != 0);
                    pose.Rotation=view.Headings[i].Sample(projected,initial);
                    pose.Apply(image);
                    image.rectTransform.anchoredPosition = projected;
                    SizeProjectile(image, volley.Source, image.rectTransform.sizeDelta, position, ProjectileVisualSource.Basic, i == 0 ? "mars" : "moons");
                    OwnAttackFxRuntime.ApplyBound(image,"martio","attack",i==0?"mars":"moon",view.Headings[i].Direction,Mathf.Repeat(ProjectileAnimationTime(volley.Source,sim.Elapsed+martioBetweenTicks,ProjectileVisualSource.Basic,i==0?"mars":"moons"),1),ProjectileVisualSizing.Resolve(projectileVisuals,volley.Source,ProjectileVisualSource.Basic,i==0?"mars":"moons"),source:volley.Source);
                }
            }
            expiredMartioIds.Clear();
            foreach (var id in martioFlightViews.Keys) if (!currentMartioVolleyIds.Contains(id)) expiredMartioIds.Add(id);
            foreach (var id in expiredMartioIds) {
                Destroy(martioFlightViews[id].Root.gameObject); martioFlightViews.Remove(id);
            }
            currentMartioContactIds.Clear();
            for (int contactIndex = 0; contactIndex < sim.MartioContacts.Count; contactIndex++) {
                var contact = sim.MartioContacts[contactIndex];
                if (!contact.IsCurrent) continue;
                // Match the prior cleanup predicate even for a current contact that
                // cannot be drawn because its impact cell is absent.
                currentMartioContactIds.Add(contact.Id);
                bool terminal = contact.Kind != MartioFlightEventKind.Impact;
                if (!terminal && contact.Cell == null) continue;
                if (!martioContactViews.TryGetValue(contact.Id, out var view)) {
                    var root = Rect("Martio impact " + contact.Id, layer, Vector2.zero);
                    if (terminal) root.gameObject.AddComponent<RectMask2D>();
                    view = new MartioContactView { Root = root, Wave = Box("Martio shockwave", root, Vector2.one, Color.white), Impact = Box("Martio direct impact", root, Vector2.one, Color.white) };
                    view.Wave.preserveAspect = view.Impact.preserveAspect = true; martioContactViews.Add(contact.Id, view);
                }
                float age = sim.Elapsed - contact.At + martioBetweenTicks;
                bool mars = contact.Projectile == BraidedProjectile.Center;
                var frames = mars ? martioArt.Mars.Impact : martioArt.Moon.Impact;
                Vector3 impactWorld = terminal ? MartioWorld(contact.Position.X, contact.Position.Y) : match.Mapper.GetWorldPosition(contact.Cell);
                float cellPixels = ContactCellPixels(impactWorld);
                Vector2 impactPosition;
                if (terminal) {
                    // Clip the terminal burst to the visible board, including flipped views.
                    var a = Point(MartioWorld(-.5, -.5));
                    var b = Point(MartioWorld(MonsterPouch.Gameplay.Board.BoardManager.Width - .5,
                        MonsterPouch.Gameplay.Board.BoardManager.Height - .5));
                    var minimum = Vector2.Min(a, b); var maximum = Vector2.Max(a, b);
                    view.Root.anchoredPosition = (minimum + maximum) * .5f;
                    view.Root.sizeDelta = maximum - minimum;
                    var point = Point(impactWorld + Vector3.up * .4f);
                    point = new Vector2(Mathf.Clamp(point.x, minimum.x, maximum.x), Mathf.Clamp(point.y, minimum.y, maximum.y));
                    impactPosition = point - view.Root.anchoredPosition;
                } else impactPosition = Point(impactWorld + Vector3.up * .4f);
                view.Impact.enabled = age < ProjectileFlightRendering.CelestialContactDuration && frames != null && frames.Length > 0;
                if (view.Impact.enabled) {
                    // These frames break up the actual planet/moon texture. Keep them
                    // instead of replacing them with a shared toy-like contact decal.
                    var pose=ProjectileFlightRendering.CelestialContact(frames,age,cellPixels,!mars);
                    pose.Apply(view.Impact);
                    view.Impact.rectTransform.anchoredPosition=impactPosition+pose.Offset;
                }
                view.Wave.enabled = martioArt.SampleShockwave(contact.Explodes, mars, age, out var wave, out float size, out float alpha);
                if (view.Wave.enabled) {
                    view.Wave.sprite = wave; view.Wave.color = new Color(1, 1, 1, alpha);
                    view.Wave.rectTransform.anchoredPosition = Round(Point(match.Mapper.GetWorldPosition(contact.Cell)));
                    view.Wave.rectTransform.sizeDelta = Vector2.one * cellPixels * size;
                    // The real contact snapshot alone enables the upgraded shockwave.
                    // Preserve its original textured frames and existing footprint.
                }
            }
            expiredMartioIds.Clear();
            foreach (var id in martioContactViews.Keys) if (!currentMartioContactIds.Contains(id)) expiredMartioIds.Add(id);
            foreach (var id in expiredMartioIds) {
                Destroy(martioContactViews[id].Root.gameObject); martioContactViews.Remove(id);
            }
            expiredMartioIds.Clear();
        }
    }
}
