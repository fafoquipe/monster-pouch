using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using NUnit.Framework;
using UnityEngine;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class WhelpAuthoringContractTests
    {
        [TestCase("flo","Floru",FormationPreference.Front)]
        [TestCase("gochan","Gochar",FormationPreference.BackMiddle)]
        [TestCase("hymay","Hymal",FormationPreference.BackMiddle)]
        [TestCase("jazar","Jazzy",FormationPreference.BackMiddle)]
        [TestCase("kayon","Wudo",FormationPreference.Back)]
        public void CanonicalFallbackAndRealResourcesAgreeOnDocumentedNameAndFormation(string id,string name,FormationPreference formation)
        {
            var canonical=DocumentedRoster.CreateAll().Single(d=>d.Id==id);var resource=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character").CreateRuntimeDefinition();
            Assert.AreEqual(name,canonical.DisplayName);Assert.AreEqual(name,resource.DisplayName);Assert.AreEqual(formation,canonical.Formation);Assert.AreEqual(formation,resource.Formation);
        }
    }
}
