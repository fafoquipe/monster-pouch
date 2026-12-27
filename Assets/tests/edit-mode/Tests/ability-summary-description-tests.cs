using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class AbilitySummaryDescriptionTests
    {
        [TestCase(true)] [TestCase(false)]
        public void EveryCurrentCharacterHasConciseSummariesWithoutTechnicalFlightDetails(bool spanish)
        {
            var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters");
            Assert.IsNotEmpty(characters,"Load the real resource catalogue.");
            var registered=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").Characters;
            CollectionAssert.IsSubsetOf(registered.Select(c=>c.Id),characters.Select(c=>c.Id));
            Assert.AreEqual(characters.Length,characters.Select(c=>c.Id).Distinct().Count(),"Stable character IDs must be unique.");
            int abilities=0;
            foreach(var character in characters)
            {
                var unit=character.CreateRuntimeDefinition();
                foreach(var ability in AuthoredAbilities(unit))
                {
                    string before=JsonUtility.ToJson(ability);
                    Assert.IsTrue(AbilitySummaryDescriptions.HasSummary(ability.EffectId),character.General.DisplayName+" / "+ability.Id);
                    string text=GameText.AbilityDescription(ability,unit,spanish);
                    Assert.IsNotEmpty(text,ability.Id);
                    // The player viewport scrolls; preserve every authored paragraph.
                    Assert.That(text,Does.Not.Contain("{").And.Not.Contain("}"),ability.Id);
                    string lower=text.ToLowerInvariant();
                    foreach(string technical in new[]{"velocidad de vuelo","velocidad del proyectil","projectile speed","flight speed","casillas/s","tiles/s","castduration","recoveryduration"})
                        Assert.That(lower,Does.Not.Contain(technical),ability.Id);
                    Assert.AreEqual(before,JsonUtility.ToJson(ability),"Presentation must not modify balance: "+ability.Id);
                    abilities++;
                }
            }
            Assert.GreaterOrEqual(abilities,registered.Sum(c=>AuthoredAbilities(c.CreateRuntimeDefinition()).Count()));
        }

        // Unity serializes a missing optional inline passive as an empty object.
        // Match the actual ability-card predicate; base skills/tricks are never skipped.
        static System.Collections.Generic.IEnumerable<TrickDefinition> AuthoredAbilities(UnitDefinition unit)
        {
            var passive=unit.PassiveAbility;
            bool hasPassive=passive!=null&&(!string.IsNullOrWhiteSpace(passive.EffectId)||!string.IsNullOrWhiteSpace(passive.Id))&&
                !AbilityBalance.IsRetiredArmorEffect(passive.EffectId??passive.Id);
            return new[]{unit.BaseAbility}.Concat(hasPassive?new[]{passive}:System.Array.Empty<TrickDefinition>()).Concat(unit.Tricks).Where(a=>a!=null);
        }

        [TestCase(true)] [TestCase(false)]
        public void AkrynEmptyOptionalPassiveDoesNotHideRealSkillsOrLiveEditedValues(bool spanish)
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/aky/Character");
            string authored=JsonUtility.ToJson(character);
            var unit=character.CreateRuntimeDefinition();
            // Make the optional inline placeholder explicit in the temporary copy,
            // so a later authored Akryn rework may add a real passive freely.
            unit.PassiveAbility=new TrickDefinition();
            unit.BaseAbility=new TrickDefinition{Id="aky-energy-drain",EffectId="akryn-draining-spin"};
            unit.Tricks=new[]{new TrickDefinition{Id="aky-opening-flight",EffectId="aky-opening-flight"},
                new TrickDefinition{Id="aky-drain-heal",EffectId="akryn-vital-drain"},new TrickDefinition{Id="aky-sweep",EffectId="akryn-emergency-veil"}};
            unit=JsonUtility.FromJson<UnitDefinition>(JsonUtility.ToJson(unit));
            Assert.IsNotNull(unit.PassiveAbility,"Exercise the serialized optional placeholder without constraining future authored skills.");
            Assert.IsTrue(string.IsNullOrWhiteSpace(unit.PassiveAbility.Id));
            Assert.IsTrue(string.IsNullOrWhiteSpace(unit.PassiveAbility.EffectId));
            Assert.AreEqual(4,AuthoredAbilities(unit).Count(),"The real base ability and all three tricks remain covered.");
            unit.BaseAbility.Parameters=new[]{new AbilityParameter{Key="energyDrain",Value=17}};
            unit.Tricks[1].Parameters=new[]{new AbilityParameter{Key="heal",Value=37}};
            Assert.That(GameText.AbilityDescription(unit.BaseAbility,unit,spanish),Does.Contain("17"));
            Assert.That(GameText.AbilityDescription(unit.Tricks[1],unit,spanish),Does.Contain("37"));
            Assert.AreEqual(authored,JsonUtility.ToJson(character),"Editing a runtime copy must not modify authored assets or balance.");
        }

        [TestCase(true)] [TestCase(false)]
        public void MartioLiveParametersAndNamesNeverFallBackToStaleSavedCopy(bool spanish)
        {
            var unit=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/martio/Character").CreateRuntimeDefinition();
            var all=new[]{unit.BaseAbility}.Concat(unit.Tricks).ToArray();
            var es=new[]{"Sistema planetario","Onda expansiva","Perforación","Abanico planetario"};
            var en=new[]{"Planetary System","Shock Wave","Piercing","Planetary Fan"};
            for(int i=0;i<all.Length;i++)
            {
                var ability=all[i];ability.Description="STALE SAVED COPY 98765";ability.Name=spanish?en[i]:es[i];
                ability.NameEs="Nombre elegido ES "+i;ability.NameEn="Chosen name EN "+i;
                ability.Parameters=AbilityBalance.Resolve(ability).Select((p,j)=>new AbilityParameter{Key=p.Key,Value=31+j*6}).ToArray();
                string before=JsonUtility.ToJson(ability),text=GameText.AbilityDescription(ability,unit,spanish);
                Assert.That(text,Does.Not.Contain("STALE").And.Not.Contain("98765").And.Not.Contain("{"));
                // Only sheet-visible fields belong to player copy; animation and geometry
                // parameters remain editable without being injected into the card.
                if(ability.EffectId=="martio-explosion")foreach(var key in new[]{"marsDamage","firstMoonDamage","secondMoonDamage"})
                    Assert.That(text,Does.Contain(ability.Parameters.Single(p=>p.Key==key).Value.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)));
                Assert.AreEqual((spanish?"Nombre elegido ES ":"Chosen name EN ")+i,GameText.AbilityName(ability,spanish),"Authored names override fallback titles in either language.");
                Assert.AreEqual(before,JsonUtility.ToJson(ability));
            }
        }

        [TestCase(true)] [TestCase(false)]
        public void FlowerInvulnerabilityUsesAbsoluteLifeInsteadOfSubtractingEditedBaseLife(bool spanish)
        {
            var unit=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/flo/Character").CreateRuntimeDefinition();
            unit.BaseAbility.Parameters=new[]{new AbilityParameter{Key="health",Value=50}};
            unit.Tricks[2].Parameters=new[]{new AbilityParameter{Key="health",Value=1},new AbilityParameter{Key="duration",Value=2}};
            string text=GameText.AbilityDescription(unit.Tricks[2],unit,spanish);
            Assert.That(text,Does.Contain(spanish?"Vida: 1":"Health: 1").And.Contain(spanish?"INVULNERABILIDAD: 2 s":"INVULNERABILITY: 2 s"));
            Assert.That(text,Does.Not.Contain("49").And.Not.Contain("50"));
            unit.Tricks[2].Parameters[0].Value=3;
            Assert.That(GameText.AbilityDescription(unit.Tricks[2],unit,spanish),Does.Contain(spanish?"Vida: 3":"Health: 3"));
        }

        [TestCase(true)] [TestCase(false)]
        public void SummaryNumbersFollowLiveStatsAndKeepBasicAttackPercentagesClear(bool spanish)
        {
            var flo=DocumentedRoster.CreateFlo();
            flo.BaseAbility.Parameters=new[]{new AbilityParameter{Key="heal",Value=12}};
            flo.Tricks[0].Parameters=new[]{new AbilityParameter{Key="heal",Value=35}};
            Assert.That(GameText.AbilityDescription(flo.Tricks[0],flo,spanish),Does.Contain("35").And.Not.Contain("+23"));
            var tokoro=DocumentedRoster.CreateTokoro();
            tokoro.BaseAbility.Parameters=new[]{new AbilityParameter{Key="damageOverride",Value=27}};
            Assert.That(GameText.AbilityDescription(tokoro.BaseAbility,tokoro,spanish),Does.Contain(spanish?"Daño: 27":"Damage: 27"));
            tokoro.BaseAbility.Parameters[0].Value=-1;
            Assert.That(GameText.AbilityDescription(tokoro.BaseAbility,tokoro,spanish),Does.Not.Contain(spanish?"Daño:":"Damage:"));
            var atori=DocumentedRoster.CreateAtori();
            var payload=atori.Effects.Alarde.Single(p=>p.RequiredTrick==1).Payloads.Single(p=>p.Effect==RuleEffectId.Enrage);payload.Amount=25;
            Assert.That(GameText.AbilityDescription(atori.Tricks[1],atori,spanish),Does.Contain("+25 %"));
        }

        [Test]
        public void AutomaticHeadbuttSummaryMatchesRealImpactEvenWithDifferentBasicDamage()
        {
            var root=new GameObject("headbutt-summary-combat");
            CombatSimulation simulation=null;
            try
            {
                var board=root.AddComponent<BoardManager>();board.BuildBoard();
                var definition=DocumentedRoster.CreateTokoro();
                definition.Damage=99;definition.MaxHealth=1000;definition.AttackInterval=100;definition.MoveInterval=100;
                definition.EnergyPerAttack=definition.EnergyOnDamage=definition.EnergyPerSecond=0;
                definition.BaseAbility.Parameters=new[]{new AbilityParameter{Key="damageOverride",Value=-1},new AbilityParameter{Key="castDuration",Value=0}};
                BattleUnit Spawn(UnitDefinition unit,int y,BoardSide side)
                {
                    var go=new GameObject(unit.Id);go.transform.SetParent(root.transform);
                    var actor=go.AddComponent<WhelpUnit>();actor.Initialize(unit.Id,side,UnitStats.FromDefinition(unit));
                    Assert.IsTrue(board.TryOccupyCell(actor,2,y));return actor;
                }
                var caster=Spawn(definition,5,BoardSide.Blue);
                var target=Spawn(new UnitDefinition{Id="summary-target",MaxHealth=1000,Damage=0,AttackRange=9,AttackInterval=100,MoveInterval=100},4,BoardSide.Red);
                simulation=new CombatSimulation(board);simulation.Begin(new[]{caster,target});
                caster.AddEnergy(100);simulation.Step(.1f);
                Assert.AreEqual(1000,target.CurrentHealth,"A control-only headbutt preserves health.");
                Assert.IsTrue(target.IsStunned);
                Assert.That(GameText.AbilityDescription(definition.BaseAbility,definition,true),Does.Not.Contain("Daño:"));
            }
            finally {simulation?.Stop();Object.DestroyImmediate(root);}
        }

        [TestCase(true)] [TestCase(false)]
        public void SquareAreaUsesActualCombatGeometryForAnEvenConfiguredWidth(bool spanish)
        {
            var unit=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/kazuru/Character").CreateRuntimeDefinition();
            unit.BaseAbility.Parameters=new[]{new AbilityParameter{Key="width",Value=10}};
            unit.BaseAbility.Area=null; // Explicitly exercise the original geometry, independently of saved edited areas.
            var cells=CombatSimulation.PokrakBubbleCells(Vector2Int.zero,10);
            Assert.AreEqual(121,cells.Count,"Combat centers an even width as an 11-by-11 square.");
            Assert.That(GameText.AbilityDescription(unit.BaseAbility,unit,spanish),Does.Not.Contain("×"));
        }
        [TestCase(true)] [TestCase(false)]
        public void EditedAreaDescriptionTakesPriorityOverTheLegacyWidth(bool spanish)
        {
            var unit=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/kazuru/Character").CreateRuntimeDefinition();
            unit.BaseAbility.Parameters=new[]{new AbilityParameter{Key="width",Value=10}};
            unit.BaseAbility.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=5};
            Assert.That(GameText.AbilityDescription(unit.BaseAbility,unit,spanish),Does.Not.Contain("×"));
        }

        [TestCase(true)] [TestCase(false)]
        public void MarkSummaryFollowsConfiguredFrontDistanceAndStatesNextPreparationRestriction(bool spanish)
        {
            var unit=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/tauris/Character").CreateRuntimeDefinition();
            unit.Tricks[0].Parameters=new[]{new AbilityParameter{Key="energy",Value=5},new AbilityParameter{Key="range",Value=4}};
            string text=GameText.AbilityDescription(unit.Tricks[0],unit,spanish);
            Assert.That(text,Does.Contain("5").And.Not.Contain("4×4"));
            Assert.That(text,Does.Contain(spanish?"siguiente ronda":"next round"));
        }

        [TestCase(true)] [TestCase(false)]
        public void FlightKeepsItsGameplayProtectionAndLiveDuration(bool spanish)
        {
            var unit=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/aky/Character").CreateRuntimeDefinition();
            string text=GameText.AbilityDescription(unit.Tricks[0],unit,spanish);
            var duration=AbilityBalance.Resolve(unit.Tricks[0]).Single(p=>p.Key=="duration").Value.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
            Assert.That(text,Does.Not.Contain("Duración:").And.Not.Contain("Duration:"));
            Assert.That(text,Does.Contain("FLASH"));
        }
    }
}
