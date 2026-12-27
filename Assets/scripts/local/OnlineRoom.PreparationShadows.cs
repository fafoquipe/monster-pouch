namespace MonsterPouch.Local
{
    public sealed partial class OnlineRoom
    {
        // Both peers know the previous formation from the completed reveal.
        // Keep the legacy hooks without ever producing placement traffic.
        void ResetShadowTransport() { }
        void TickPreparationShadows() { }
        Packet BuildPreparationShadowPacket() => null;
    }
}
