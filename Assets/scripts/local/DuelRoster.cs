using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Local
{
    // The server's inventory determines the required count. The guest deck supplies
    // preferences only if this account has no saved team. No guest unlocks are imported.
    internal sealed class DuelRoster
    {
        internal readonly string Owner;
        internal readonly string[] Heroes, Supports;
        readonly OnlineCanonicalLoadout saved;
        readonly IReadOnlyList<string> inventory;
        internal bool Matches(OnlineCanonicalProfile profile)=>
            Owner==profile.UserId && inventory.SequenceEqual(profile.CharacterIds) &&
            (saved==null ? profile.SelectedLoadout==null : saved.MonsterId==profile.SelectedLoadout?.MonsterId &&
                saved.WhelpIds.SequenceEqual(profile.SelectedLoadout.WhelpIds));

        internal DuelRoster(OnlineCanonicalProfile profile, Func<string,bool?> isHero)
        {
            Owner=profile.UserId;
            inventory=profile.CharacterIds;
            Heroes=profile.CharacterIds.Where(id=>isHero(id)==true).ToArray();
            Supports=profile.CharacterIds.Where(id=>isHero(id)==false).ToArray();
            saved=profile.SelectedLoadout;
        }

        internal SavedDeck Resolve(string hero,IEnumerable<string> supports,bool restoreSaved)
        {
            if(Heroes.Length==0||Supports.Length==0)
                throw new OnlineCanonicalProfileFault("canonical_loadout_required");
            if(restoreSaved && saved!=null)
            {
                hero=saved.MonsterId;
                supports=saved.WhelpIds;
            }
            // Profile parsing already enforces unique, sorted inventory IDs and
            // a complete, owned saved team. Preserve the user's order when filling gaps.
            var result=new SavedDeck{Monster=Heroes.Contains(hero)?hero:Heroes[0]};
            var ids=(supports??Array.Empty<string>()).Where(id=>Supports.Contains(id))
                .Concat(Supports).Distinct(StringComparer.Ordinal).Take(OnlineCanonicalCatalogue.SelectionLimit).ToArray();
            Array.Copy(ids,result.Whelps,ids.Length);
            return result;
        }

        internal DeckLibrary CopyForDuel(DeckLibrary local)
        {
            var result=new DeckLibrary{Active=local.Active};
            for(int i=0;i<result.Decks.Length;i++)
            {
                var slot=local.Decks[i];
                result.Decks[i]=i!=local.Active&&(slot==null||slot.IsEmpty)
                    ?new SavedDeck():Resolve(slot?.Monster,slot?.Whelps,i==local.Active);
            }
            return result;
        }
    }

    public sealed partial class LocalGameUI
    {
        DuelRoster duelRoster;
        DeckLibrary duelDecks,guestDecksBeforeDuel;
        bool duelDeckRefresh,duelDeckEdited;
        bool ViewingDuelDeck=>guestDecksBeforeDuel!=null;
        void RestoreGuestDeck()
        {
            if(!ViewingDuelDeck)return;
            decks=guestDecksBeforeDuel;
            guestDecksBeforeDuel=null;
            ApplyDeck();
        }
        void ForgetDuelDeck()
        {
            RestoreGuestDeck();
            duelRoster=null;
            duelDecks=null;
            duelDeckEdited=false;
            duelDeckRefresh=true;
        }
        // Only swap the view. LocalDeckStore and the tutorial never receive online IDs.
        bool SyncDuelDeck()
        {
            var profile=SelectedLobbyMode=="duel" && !CanResumeTutorial ? CurrentCanonicalLobbyProfile : null;
            if(profile==null||decks==null){RestoreGuestDeck();return false;}
            if(duelRoster!=null && duelRoster.Owner!=profile.UserId)ForgetDuelDeck();
            if(duelRoster==null||duelDeckRefresh)
            {
                var next=new DuelRoster(profile,id=>Match.Config.Get(id)?.IsMonster);
                if(next.Heroes.Length==0||next.Supports.Length==0){ForgetDuelDeck();return false;}
                if(duelDecks==null)duelDecks=next.CopyForDuel(decks);
                else
                {
                    duelDecks.NormalizeAvailableWhelps(Match.Config,next.Supports);
                    duelDecks.NormalizeAvailableMonsters(Match.Config,next.Heroes);
                    var active=duelDecks.Current;
                    var saved=profile.SelectedLoadout;
                    if(saved!=null && active.Monster==saved.MonsterId &&
                       active.Whelps.Where(id=>!string.IsNullOrEmpty(id)).SequenceEqual(saved.WhelpIds))
                        duelDeckEdited=false;
                    if(saved!=null && !duelDeckEdited)
                        duelDecks.Decks[duelDecks.Active]=next.Resolve(active.Monster,active.Whelps,true);
                }
                duelRoster=next;
                duelDeckRefresh=false;
            }
            if(!ViewingDuelDeck)guestDecksBeforeDuel=decks;
            decks=duelDecks;
            ApplyDeck();
            return true;
        }
    }
}
