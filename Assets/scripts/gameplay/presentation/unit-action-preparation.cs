using System;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        Func<CombatActionPreparation> actionPreparationSource;
        string activeAbilityEffect;
        CombatActionPreparation actionPreparation;
        int actionResetVersion;
        bool releasedEronyaSpecial;
        bool UsesActionPreparation => actionPreparationSource!=null&&unit!=null&&unit.BaseStats.UsesEronyaRules;

        // Bind only live combat views. Existing idle previews and legacy actors retain their path.
        public void BindActionPreparation(Func<CombatActionPreparation> source,string activeEffect)
        { actionPreparationSource=source;activeAbilityEffect=activeEffect;actionResetVersion=unit?.CombatResetVersion??0; }

        void ClearBoundActionPresentation(bool clearHit=false)
        {
            actionPreparation=default;releasedEronyaSpecial=false;
            if(!UsesActionPreparation)return;
            attacking=specialActive=false;abilityRemaining=0;
            if(clearHit)hitRemaining=0;
            if(visualRoot!=null&&art!=null)ResetPose();
        }

        void ReadActionPreparation()
        {
            actionPreparation=default;
            if(actionPreparationSource==null||unit==null)return;
            bool reset=actionResetVersion!=unit.CombatResetVersion||!unit.IsAlive||unit.IsRoundFrozen;
            if(reset||unit.IsStunned||unit.IsBeingPulled)
            { ClearBoundActionPresentation(reset);actionResetVersion=unit.CombatResetVersion; }
            if(dead||reviving||frozen||displacementActive||dashMotion||flightMotion||pullMotion||backflipMotion||!unit.IsAlive||unit.IsStunned||unit.IsBeingPulled||unit.IsRoundFrozen)return;
            var sample=actionPreparationSource();
            // Classic pieces keep their existing basic/super presentation, but
            // consume the same opening Flash anticipation as Eronya pieces.
            if(!unit.BaseStats.UsesEronyaRules&&!sample.IsOpeningFlash)return;
            if(sample.Source!=unit||sample.ResetVersion!=unit.CombatResetVersion||sample.IsSuper&&!sample.IsOpeningFlash&&!HasVaultSuper)return;
            // Preparation overlays any remaining visible landing; Core still owns attack timing.
            actionPreparation=sample;
            // A real Super preparation supersedes the previous basic's cosmetic return.
            if(sample.IsSuper){attacking=false;specialActive=false;releasedEronyaSpecial=false;}
        }

        bool AnimateActionPreparation()
        {
            if(actionPreparation.Source==null)return false;
            var target=actionPreparation.Target;
            if(target!=null&&target!=unit)FaceWorld(target.transform.position-transform.position);
            var clip=art.Animation(facing);
            bool super=actionPreparation.IsSuper;
            // Opening passives reuse an existing body gesture even on basic-only pieces.
            if(actionPreparation.IsOpeningFlash&&(clip?.Special==null||clip.Special.Length==0))super=false;
            if(super&&!actionPreparation.IsOpeningFlash&&!HasVaultSuper)return false;
            bool recovering=actionPreparation.IsOpeningFlash&&actionPreparation.IsRecovering;
            if(ShowNativeAction(clip,!super,recovering?1:actionPreparation.Progress,
                recovering?actionPreparation.Progress:0,recovering,super?animationProfiles?.Main:animationProfiles?.Basic))return true;
            if(clip==null||(super?clip.Special==null||clip.Special.Length==0:clip.Attack==null||clip.Attack.Length==0))return false;
            float windup=Mathf.Clamp01(recovering?1-actionPreparation.Progress:actionPreparation.Progress);
            if(super)ShowSpecialFrame(clip,CharacterCombatMotion.SpecialFrame(clip,0,false));
            else ShowFrame(clip.Attack[CharacterCombatMotion.AttackFrame(clip,windup,0,false)],clip);
            // Same bounded anticipation as the shared full-body path; retain each character's authored art/tuning.
            float angle=(int)facing*Mathf.PI/4;Vector3 direction=new Vector3(Mathf.Sin(angle),Mathf.Cos(angle),0);
            if(super)
            {
                if(art.AuthoredBodyMotion&&CharacterCombatMotion.Supports(art.Id))
                    ApplyCombatPose(CharacterCombatMotion.Evaluate(art.Id,clip,direction,windup,0,false,true));
                else
                {
                    float launch=Mathf.SmoothStep(0,1,Mathf.Clamp01((windup-.75f)/.25f));
                    float coil=Mathf.SmoothStep(0,1,windup/.65f)*(1-launch);
                    float force=launch-coil*.28f;
                    float phase=windup*Mathf.Clamp(clip.SpecialReleasePoint,.15f,.85f);
                    visualRoot.localPosition=direction*(force*Mathf.Max(0,clip.SpecialLungeDistance))+
                        Vector3.up*(Mathf.Sin(phase*Mathf.PI)*Mathf.Max(0,clip.SpecialLift));
                    float punch=launch*Mathf.Clamp(clip.SpecialPunchScale,0,.3f);
                    visualRoot.localScale=new Vector3(baseScale*(1+punch),baseScale*(1-punch*.55f),1);
                    visualRoot.localRotation=Quaternion.Euler(0,0,-direction.x*force*5);
                }
            }
            else
            {
                float lunge=Mathf.Max(0,clip.AttackLungeDistance);
                visualRoot.localPosition=-direction*(Mathf.SmoothStep(0,1,windup)*lunge*.34f);
            }
            return true;
        }
    }
}
