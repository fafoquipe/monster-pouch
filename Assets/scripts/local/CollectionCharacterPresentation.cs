using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Local
{
    public enum CollectionCharacterArtwork { Color, Grayscale, Silhouette }

    // Catalogue presentation only. IsMonster selects the equipment slot; it does
    // not distinguish an Eronya leader from a secret Monster. Ownership, purchases
    // and deck eligibility remain in their existing stores and validators.
    public static class CollectionCharacterPresentation
    {
        public static bool IsEronyOrLeader(UnitDefinition definition)
            =>definition!=null&&EronyaRoster.IsId(definition.Id);

        public static CollectionCharacterArtwork Artwork(UnitDefinition definition,bool owned)
            =>owned?CollectionCharacterArtwork.Color:IsEronyOrLeader(definition)?
                CollectionCharacterArtwork.Grayscale:CollectionCharacterArtwork.Silhouette;

        public static bool CanInspect(UnitDefinition definition,bool owned)
            =>definition!=null&&(owned||IsEronyOrLeader(definition));
    }
}
