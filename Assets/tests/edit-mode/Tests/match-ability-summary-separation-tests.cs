using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class MatchAbilitySummarySeparationTests
    {
        [TestCase(true)] [TestCase(false)]
        public void WholeRosterUsesExplicitMatchCopyAndPreservesLobby(bool es)
        {
            var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters");
            Assert.GreaterOrEqual(characters.Length,44);
            int checkedAbilities=0;
            foreach(var character in characters)
            {
                var unit=character.CreateRuntimeDefinition();var owned=new OwnedUnit(unit);
                foreach(var ability in new[]{unit.BaseAbility,unit.PassiveAbility}.Concat(unit.Tricks)
                    .Where(a=>a!=null&&(!string.IsNullOrWhiteSpace(a.EffectId)||!string.IsNullOrWhiteSpace(a.Id))&&
                        !AbilityBalance.IsRetiredArmorEffect(a.EffectId??a.Id)))
                {
                    string before=JsonUtility.ToJson(unit),lobby=GameText.AbilityDescription(ability,unit,es);
                    Assert.IsTrue(MatchAbilitySummaries.Knows(ability),unit.Id+" / "+ability.EffectId);
                    string brief=MatchAbilitySummaries.Content(ability,unit,es).Plain;
                    Assert.IsNotEmpty(brief,unit.Id+" / "+ability.Id);
                    if(ability.EffectId=="miko-branch-rhythm")
                    {
                        Assert.AreEqual("1",new string(brief.Where(char.IsDigit).ToArray()));
                        StringAssert.Contains("+1",brief);
                    }
                    else Assert.IsFalse(brief.Any(char.IsDigit),brief);
                    Assert.That(brief,Does.Not.Contain("{").And.Not.Contain("}"));
                    Assert.AreEqual(lobby,GameText.AbilityDescription(ability,unit,es),"Lobby output must be byte-for-byte unchanged.");
                    Assert.AreEqual(before,JsonUtility.ToJson(unit),"Presentation must preserve all balance values.");
                    checkedAbilities++;
                }
                Assert.IsFalse(MatchAbilitySummaries.Basic(owned,es).Any(char.IsDigit),unit.Id+" basic");
            }
            Assert.Greater(checkedAbilities,150);
        }
        [TestCase(true)] [TestCase(false)]
        public void MikoHasBriefLocalizedMatchDescriptionsAndLiveJumpBonus(bool es)
        {
            var unit=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/miko/Character").CreateRuntimeDefinition();
            var all=new[]{unit.PassiveAbility}.Concat(unit.Tricks).ToArray();
            Assert.AreEqual(4,all.Length);
            foreach(var skill in all)
            {
                Assert.True(MatchAbilitySummaries.Knows(skill));
                var copy=MatchAbilitySummaries.Content(skill,unit,es).Plain;
                StringAssert.DoesNotContain("lobby",copy);
                Assert.That(copy.Length,Is.InRange(12,75));
                StringAssert.DoesNotContain("{",copy);
                StringAssert.DoesNotContain("{",GameText.AbilityDescription(skill,unit,es));
            }
            Assert.That(MatchAbilitySummaries.Describe(unit.Tricks[0],unit,es),Is.EqualTo(es?"Extiende sus saltos entre enemigos.":"Jumps farther between enemies."));
            StringAssert.Contains(es?"ALARDEO":"TRIUMPH",MatchAbilitySummaries.Describe(unit.Tricks[2],unit,es));
            StringAssert.Contains(es?"ESCUDO":"SHIELD",MatchAbilitySummaries.Describe(unit.Tricks[2],unit,es));
            unit.Tricks[1].Parameters=new[]{new AbilityParameter{Key="damagePerJump",Value=2}};
            StringAssert.Contains("+2",MatchAbilitySummaries.Describe(unit.Tricks[1],unit,es));
        }
        [TestCase(true)] [TestCase(false)]
        public void DurationAndDamageEditsStayInLobbyAndNeverLeakIntoMatchCopy(bool es)
        {
            var unit=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/titanica/Character").CreateRuntimeDefinition();
            unit.PassiveAbility.Parameters=new[]{new AbilityParameter{Key="duration",Value=3.17f},new AbilityParameter{Key="interval",Value=7.13f}};
            string lobby=GameText.AbilityDescription(unit.PassiveAbility,unit,es);
            Assert.That(lobby,Does.Contain("3.17").And.Contain("7.13"));
            string brief=MatchAbilitySummaries.Describe(unit.PassiveAbility,unit,es);
            Assert.IsFalse(brief.Any(char.IsDigit));
            Assert.That(brief,Does.Contain(es?"INVULNERABILIDAD":"INVULNERABILITY"));
            Assert.AreEqual(lobby,GameText.AbilityDescription(unit.PassiveAbility,unit,es));
        }
        [TestCase(true)] [TestCase(false)]
        public void CompositeSummaryFollowsEditedPayloadInsteadOfFixedCharacterAssumptions(bool es)
        {
            var unit=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/atori/Character").CreateRuntimeDefinition();
            unit.Effects.Alarde=new[]{new CompositeEffectProfile{Enabled=true,RequiredTrick=1,Payloads=new[]{
                new EffectPayload{Effect=RuleEffectId.Heal,Amount=37,Target=EffectTarget.Self}}}};
            string brief=MatchAbilitySummaries.Describe(unit.Tricks[1],unit,es);
            Assert.That(brief,Does.Contain(es?"CURA":"HEALS"));
            Assert.IsFalse(brief.Any(char.IsDigit));
            Assert.That(brief,Does.Not.Contain(es?"ENFADO":"ENRAGE"));
        }
    }
}
