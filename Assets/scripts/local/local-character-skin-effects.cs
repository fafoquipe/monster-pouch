using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        MatchController skinEffectsOwner;
        Transform skinEffectsLayer;
        readonly HashSet<string> skinDefeatRounds=new HashSet<string>(StringComparer.Ordinal);
        // Root may supply a frozen, verified per-actor cosmetic snapshot. Never a raw network string.
        public Func<BattleUnit,string,CharacterSkin> VerifiedCharacterSkinForActor;
        public UnitArt CharacterSkinArtForActor(BattleUnit actor,OwnedUnit owned,UnitArt source)
        {
            if(actor!=null)actor.GetComponent<CharacterSkinBinding>()?.Bind(null);
            if(actor==null||owned==null||Match==null)return source;
            string owner=Match?.SummonerCharacterId(actor,owned);bool summon=!string.IsNullOrEmpty(owner);
            string character=owner??owned.Definition.Id;
            var skin=VerifiedCharacterSkinForActor!=null?VerifiedCharacterSkinForActor(actor,character):
                Match.IsOnline||Match.OnlineAdmissionPrepared?online?.PresentationCharacterSkin(actor.Side,character):
                actor.Side==Match.LocalSide?CharacterSkinRuntime.Selection?.Selected(character):null;
            if(skin?.CharacterId!=character)return source;
            // Flowers have no entry in UnitArt. The effect owner configures their art
            // after ActorCreated; retain verified ownership through that second configure.
            if(source==null)
            {
                if(summon)(actor.GetComponent<CharacterSkinBinding>()??actor.gameObject.AddComponent<CharacterSkinBinding>()).Bind(skin);
                return null;
            }
            var art=summon?CharacterSkinArtwork.Summon(source,skin):CharacterSkinArtwork.Resolve(source,skin);
            if(ReferenceEquals(source,art))return source;
            (actor.GetComponent<CharacterSkinBinding>()??actor.gameObject.AddComponent<CharacterSkinBinding>()).Bind(skin);
            return art;
        }
        public void ConfigureCharacterSkinActor(UnitPresentation view,BattleUnit actor)
        {
            if(view==null)return;
            var skin=actor?.GetComponent<CharacterSkinBinding>()?.Skin;
            view.BindCharacterSkinDash(skin?.Id=="pombu-dragon"?CharacterSkinEffects.DragonDash:null);
            if(skin!=null&&!actor.IsCombatSummon)view.SetAnimationProfiles(
                CharacterSkinArtwork.Animations(view.AnimationProfiles,skin),CharacterUiArtwork.GetCharacter(skin.CharacterId));
        }
        public void SetupCharacterSkinEffects()
        {
            if(skinEffectsOwner==Match)return;DisposeCharacterSkinEffects();if(Match==null)return;
            skinEffectsOwner=Match;skinEffectsLayer=new GameObject("Character skin cosmetic effects").transform;
            skinEffectsOwner.DashStarted+=SkinDashStarted;skinEffectsOwner.Died+=SkinActorDied;skinEffectsOwner.Changed+=SkinRoundChanged;
        }
        public void DisposeCharacterSkinEffects()
        {
            ResetSkinKills();
            if(skinEffectsOwner!=null){skinEffectsOwner.DashStarted-=SkinDashStarted;skinEffectsOwner.Died-=SkinActorDied;skinEffectsOwner.Changed-=SkinRoundChanged;}
            skinEffectsOwner=null;skinDefeatRounds.Clear();if(skinEffectsLayer!=null)Destroy(skinEffectsLayer.gameObject);skinEffectsLayer=null;
        }
        float SkinEffectDelta()=>Match!=null&&!Match.Paused?Time.deltaTime:0;
        void SkinDashStarted(BattleUnit actor,BoardCell from,BoardCell through,BoardCell to,float affectedWidth,float duration)
        {
            if(actor?.GetComponent<CharacterSkinBinding>()?.Skin?.Id!="pombu-dragon"||from==null||through==null||to==null||skinEffectsLayer==null)return;
            var simulation=Match.Simulation;int generation=actor.CombatResetVersion;
            // The dash clock can pause, advance in fixed steps or catch up after a slow frame.
            // Animate the gifts on the same flight timeline as the wings.
            float previous=simulation.PrecisionElapsed;
            float FlightDelta()
            {
                if(Match==null||Match.Paused||Match.Simulation!=simulation)return 0f;
                float now=simulation.PresentationElapsed;
                float step=Mathf.Max(0f,now-previous);
                previous=now;
                return step;
            }
            StartCoroutine(CharacterSkinEffects.GiftVolley(skinEffectsLayer,Match.Mapper.GetWorldPosition(from),Match.Mapper.GetWorldPosition(through),
                Match.Mapper.GetWorldPosition(to),duration,Mathf.Abs(Match.Mapper.CellSize.x),180,FlightDelta,
                ()=>this!=null&&Match!=null&&Match.Simulation==simulation&&Match.Phase==MatchPhase.Combat&&actor!=null&&actor.IsAlive&&actor.CombatResetVersion==generation));
        }
        void SkinActorDied(BattleUnit actor)
        {
            if(PlaySkinKillOnVictim(actor))return;
            var skin=actor?.GetComponent<CharacterSkinBinding>()?.Skin;if(skin==null||skinEffectsLayer==null)return;
            var view=actor.GetComponent<UnitPresentation>();if(view==null)return;
            var simulation=Match.Simulation;int generation=actor.CombatResetVersion;
            CharacterSkinKillPlayer.PlayOwnDeath(skinEffectsLayer,skin,actor,view,Mathf.Abs(Match.Mapper.CellSize.x)*.65f,
                ()=>this!=null&&isActiveAndEnabled&&Match!=null&&Match.Simulation==simulation&&
                    (Match.Phase==MatchPhase.Combat||Match.Phase==MatchPhase.RoundResult||Match.Phase==MatchPhase.MatchResult)&&
                    actor!=null&&actor.CombatResetVersion==generation&&!actor.IsAlive);
        }
        void SkinRoundChanged()
        {
            SyncSkinKillRound();
            if(Match==null||skinEffectsLayer==null)return;
            if(Match.Phase==MatchPhase.Menu){skinDefeatRounds.Clear();return;}
            if((Match.Phase!=MatchPhase.RoundResult&&Match.Phase!=MatchPhase.MatchResult)||!Match.LastRoundWinner.HasValue)return;
            string key=Match.SessionId+":"+Match.Round;if(!skinDefeatRounds.Add(key))return;
            var simulation=Match.Simulation;
            foreach(var pair in Match.Actors)
            {
                var actor=pair.Value;var skin=actor?.GetComponent<CharacterSkinBinding>()?.Skin;
                if(skin==null||!actor.IsAlive||actor.Side==Match.LastRoundWinner.Value)continue;
                StartCoroutine(CharacterSkinEffects.PlayDefeat(skinEffectsLayer,skin,actor.transform.position,Mathf.Abs(Match.Mapper.CellSize.x)*.5f,182,SkinEffectDelta,
                    ()=>this!=null&&Match!=null&&Match.Simulation==simulation&&(Match.Phase==MatchPhase.RoundResult||Match.Phase==MatchPhase.MatchResult)));
            }
        }
    }
}
