using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    public sealed partial class OnlineRoom
    {
        bool serviceOfferPending;
        int serviceOfferGeneration=-1;
        async Task AcceptCasualOfferAfterServiceCheck(Packet packet,int expectedGeneration)
        {
            if(serviceOfferPending&&serviceOfferGeneration==expectedGeneration)return;
            serviceOfferPending=true;serviceOfferGeneration=expectedGeneration;
            try
            {
                if(!await ServiceEntryGuard.VerifyAsync())return;
                if(destroyed||expectedGeneration!=generation||match.IsOnline||casualPending)return;
                // Only the initial offer is gated. Once accepted, preserve the peer's
                // ready/start/ack barrier even if maintenance begins during loading.
                BeginCasualPreparation(packet.matchId,packet.seed);
                await PrepareCasualViewAsync(generation,casualCancel.Token);
            }
            finally{if(serviceOfferGeneration==expectedGeneration)serviceOfferPending=false;}
        }
    }
}
