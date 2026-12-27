using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class DocumentedBattleEffects
    {
        float ProjectileAnimationTime(BattleUnit actor,float elapsed,ProjectileVisualSource source=ProjectileVisualSource.Basic,string variant="flight")
            =>ProjectileVisualSizing.Resolve(projectileVisuals,actor,source,variant)?.AnimationTime(elapsed)??elapsed;
        float SizeProjectile(Image image, BattleUnit actor, Vector2 original, Vector3 position,
            ProjectileVisualSource source = ProjectileVisualSource.Basic, string variant = "flight")
        {
            var slot = ProjectileVisualSizing.Resolve(projectileVisuals, actor, source, variant);
            return SizeProjectile(image, slot, original, position);
        }

        float SizeProjectile(Image image, MonsterPouch.Gameplay.Presentation.ProjectileVisualSlot slot, Vector2 original, Vector3 position)
        {
            float tile = slot?.OverrideSize == true ? ContactCellPixels(position) : 0;
            ProjectileVisualSizing.Apply(image, slot, tile, original);
            return ProjectileVisualSizing.Ratio(slot, original, image.rectTransform.sizeDelta);
        }
    }

    public sealed partial class LocalGameUI
    {
        void SizeProjectile(Image image, BattleUnit actor, string variant, Vector3 position)
        {
            var slot = ProjectileVisualSizing.Resolve(projectileVisuals, actor, ProjectileVisualSource.Basic, variant);
            // Existing charged appearances keep their own optional slot. Other legacy users share flight.
            if (slot == null && variant == "charged") slot = ProjectileVisualSizing.Resolve(projectileVisuals, actor);
            float tile = Vector2.Distance(ToCanvas(GameCamera.WorldToScreenPoint(position)),
                ToCanvas(GameCamera.WorldToScreenPoint(position + Vector3.right * Match.Mapper.CellSize.x)));
            ProjectileVisualSizing.Apply(image, slot, tile, image.rectTransform.sizeDelta);
        }
    }
}
