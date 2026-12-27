using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Local
{
    // Canonical, rebuildable match model. The peer never supplies any of this material.
    public sealed class OnlineAuthorityReplay : IDisposable
    {
        readonly string reservationJson,preparationJson,matchId,epoch;
        readonly Bo5MatchReplay replay;
        MatchConfig publishedConfig;
        static void ReleaseConfig(MatchConfig value)
        {
            if(value==null)return;
            if(UnityEngine.Application.isPlaying)UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
        bool faulted;
        void Guard(){if(faulted)throw new InvalidOperationException("authority-rebuild-required");}
        public OnlineVerifiedCharacterSkins CharacterSkins {get;}
        public int Seed {get;}
        public string[] Users {get;}
        public Bo5Loadout Blue {get;}
        public Bo5Loadout Red {get;}
        public int NextRound {get{Guard();return replay.Round;}}
        public int BlueWins=>replay.BlueWins;
        public int RedWins=>replay.RedWins;
        public bool Complete=>replay.Complete;
        public Bo5RoundReceipt LastReceipt {get;private set;}
        public OnlineAuthorityReplay(MatchConfig config,OnlineMatchReservation reservation,OnlineAuthorityBootstrap bootstrap,string localCatalogueHash)
        {
            if(bootstrap==null||reservation==null||localCatalogueHash!=reservation.Content)
                throw new InvalidOperationException("authority-catalogue-not-pinned");
            reservationJson=bootstrap.ReservationJson;preparationJson=bootstrap.PreparationJson;
            var r=OnlineAuthorityJson.Parse(reservationJson,OnlineAuthorityClient.RoundResponseBytes);
            var p=OnlineAuthorityJson.Parse(preparationJson,OnlineAuthorityClient.RoundResponseBytes);
            matchId=r.Get("matchId").String();epoch=r.Get("epoch").String();
            if(matchId!=reservation.MatchId||epoch!=reservation.Epoch||r.Get("content").String()!=localCatalogueHash||
                r.Get("protocol").String()!=reservation.Protocol||r.Get("rules").String()!=reservation.Rules||
                p.Get("catalogueSha256").String()!=localCatalogueHash||p.Get("mechanicsVersion").String()!=EronyaMechanics.Version||
                p.Get("abilitySignature").String()!=EronyaAbilityParameters.Signature||p.Get("clockPolicy").String()!=Bo5MatchReplay.ClockVersion)
                throw new InvalidOperationException("authority-material-version-mismatch");
            CharacterSkins=bootstrap.CharacterSkins;
            if(CharacterSkins==null||CharacterSkins.MatchId!=matchId||CharacterSkins.Epoch!=epoch)
                throw new InvalidOperationException("authority-cosmetics-binding");
            Seed=(int)r.Get("seed").Integer(int.MinValue,int.MaxValue);
            Users=r.Get("users").Array().Select(x=>x.String()).ToArray();
            var loadouts=p.Get("loadouts").Array();
            if(Users.Length!=2||Users[0]==Users[1]||loadouts.Count!=2)throw new InvalidOperationException("authority-loadouts-required");
            // Keep the full local roster out of validation and the replay itself.
            // Synthetic, unpinned fixtures still exercise their own explicit catalogue.
            if(reservation.Protocol==OnlineAuthorityRelease.Protocol && reservation.Content==OnlineAuthorityRelease.CatalogueSha256)
            {
                OnlineAuthorityRelease.VerifyCatalogue(config);
                var released=OnlineAuthorityRelease.PublishedUnits(config);
                if(!ReferenceEquals(released,config.Units))
                {
                    publishedConfig=UnityEngine.ScriptableObject.CreateInstance<MatchConfig>();
                    publishedConfig.RoundIncome=config.RoundIncome;
                    publishedConfig.BlueDeployment=config.BlueDeployment;publishedConfig.RedDeployment=config.RedDeployment;
                    publishedConfig.GlobalEffects=config.GlobalEffects;publishedConfig.RoundUI=config.RoundUI;
                    publishedConfig.Frenzy=config.Frenzy;publishedConfig.ReturnSoldCopies=config.ReturnSoldCopies;
                    publishedConfig.OpeningAbilityWindowSeconds=config.OpeningAbilityWindowSeconds;
                    publishedConfig.TeamWhelpLimit=config.TeamWhelpLimit;publishedConfig.Units=released;
                    config=publishedConfig;
                }
            }
            Bo5Loadout Load(int side)
            {
                var l=loadouts[side];var access=l.Get("abilityAccess");
                if(l.Get("userId").String()!=Users[side]||access.Get("unrestricted").Boolean())throw new InvalidOperationException("authority-loadout-binding");
                return new Bo5Loadout {Monster=l.Get("monsterId").String(),Whelps=l.Get("whelpIds").Array().Select(x=>x.String()).ToArray(),
                    Access=AbilityAccessSnapshot.Create(config,access.Get("entries").Array().Select(e=>new AbilityAccessEntry {
                        characterId=e.Get("characterId").String(),abilityIds=e.Get("abilityIds").Array().Select(x=>x.String()).ToArray()}))};
            }
            try
            {
                Blue=Load(0);Red=Load(1);
                replay=new Bo5MatchReplay(config,Seed,Blue,Red,matchId,EronyaMechanics.Version,EronyaAbilityParameters.Signature,localCatalogueHash,reservation.Protocol,epoch);
            }
            catch {ReleaseConfig(publishedConfig);publishedConfig=null;throw;}
        }
        // A received draft is a list of proposals. Run the identical atomic domain
        // filter, preserving server ticks and raw order. Rejected proposals are no-ops.
        public Bo5PreparationView Draft(OnlineAuthorityDraft draft,int ticks,CancellationToken cancel=default)
        {
            Guard();
            if(draft==null||draft.Round!=NextRound||draft.Side<0||draft.Side>1||draft.Commands.Length!=draft.CommandTicks.Length)
                throw new InvalidOperationException("authority-draft-context");
            // The journal and tick arrays already share a validated length. Fill
            // one exact-size projection, retaining order and command identity.
            var commands=draft.Commands.Length==0?Array.Empty<Bo5CommandAt>():new Bo5CommandAt[draft.Commands.Length];
            for(int i=0;i<commands.Length;i++)
                commands[i]=new Bo5CommandAt {Command=draft.Commands[i],Tick=draft.CommandTicks[i]};
            int last=draft.CommandTicks.Length==0?0:draft.CommandTicks[draft.CommandTicks.Length-1];
            // Server's sealed duration takes precedence. Waiting for the other journal
            // never advances our own speculative preparation past its last projection.
            var input=new Bo5RoundInput {InputId="client-draft",Round=NextRound,PreviousResultTicks=replay.PreviousResultTicks,
                PreparationTicks=draft.Sealed?draft.PreparationTicks.Value:Math.Max(last,Math.Min(12000,ticks)),
                Blue=draft.Side==0?commands:Array.Empty<Bo5CommandAt>(),Red=draft.Side==1?commands:Array.Empty<Bo5CommandAt>()};
            // A legal journal can be applied and copied in one non-committing
            // transaction. Most actions take this path, without a second replay
            // and a separate deep copy of both offers and roster per command.
            cancel.ThrowIfCancellationRequested();
            try { return replay.CreatePreparationView(input,cancel); }
            catch(InvalidOperationException error) when(error.Message=="Illegal authority view.")
            {
                // The scratch transaction has already been discarded. Apply the
                // normal per-command filter when even one proposal was refused.
                var filtered=replay.FilterRoundCommands(input,out _,out _,cancel);
                return replay.CreatePreparationView(filtered,cancel);
            }
        }
        public Bo5PreparationView EmptyPreparation(){Guard();return replay.CreatePreparationView(new Bo5RoundInput {
            InputId="client-loading",Round=NextRound,PreviousResultTicks=replay.PreviousResultTicks,PreparationTicks=0});}

        // Each round is accepted once, in order. Historical rounds have no public
        // result; their receipts are committed only as the immutable chain that the
        // latest authoritative receipt will subsequently bind.
        public Bo5PreparationView Accept(OnlineAuthorityRound material,bool requireResult,CancellationToken cancel=default)
            =>AcceptBatches(material,requireResult,cancel).Last();

        // Only null checkpoints escape until the same complete receipt as Accept has
        // been verified. Guard also blocks drafts while this transaction is suspended.
        internal IEnumerable<Bo5PreparationView> AcceptBatches(OnlineAuthorityRound material,bool requireResult,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            if(material==null||material.Round!=NextRound||material.ReservationJson!=reservationJson||material.PreparationJson!=preparationJson)
                throw new InvalidOperationException("authority-prefix-mismatch");
            if(requireResult&&material.Result==null)throw new InvalidOperationException("authority-result-required");
            faulted=true;
            var input=Bo5JournalEnvelope.Bind(material.Blue.Json,material.Red.Json,matchId,epoch,material.InputId,material.Round,replay.PreviousResultTicks);
            yield return null;
            var filtered=replay.FilterRoundCommands(input,out var blue,out var red,cancel);
            var result=material.Result;
            if(result!=null&&(result.AcceptedBlue==null||result.AcceptedRed==null||!blue.SequenceEqual(result.AcceptedBlue)||!red.SequenceEqual(result.AcceptedRed)))
                throw new InvalidOperationException("authority-accepted-mask-mismatch");
            yield return null;
            cancel.ThrowIfCancellationRequested();
            var view=replay.CreatePreparationView(filtered,cancel);
            yield return null;
            Bo5RoundReceipt receipt=null;
            foreach(var batch in replay.RunRoundBatches(filtered,cancel))
            {
                if(batch==null){yield return null;continue;}
                receipt=batch;
            }
            if(receipt==null)throw new InvalidOperationException("authority-receipt-required");
            if(result!=null&&(result.InputId!=material.InputId||result.Round!=receipt.Round||
                result.MatchId!=receipt.MatchId||result.Epoch!=receipt.Epoch||result.BlueWins!=receipt.BlueWins||result.RedWins!=receipt.RedWins||
                result.Terminal!=receipt.Complete||result.Winner!=receipt.Winner?.ToLowerInvariant()||
                result.RoundWinner!=(receipt.RoundWinner=="draw"?null:receipt.RoundWinner.ToLowerInvariant())||
                result.Reason!=receipt.ReasonCode||result.CombatTicks!=receipt.CombatSteps||result.ResultTicks!=receipt.ResultTicks||
                !string.Equals(result.ReceiptHash,receipt.ReceiptHash,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("authority-receipt-mismatch");
            LastReceipt=receipt;faulted=false;yield return view;
        }
        public void Dispose()
        {
            try {replay.Dispose();}
            finally {ReleaseConfig(publishedConfig);publishedConfig=null;}
        }
    }
}
