using System;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

public sealed class LobbyAvatarTests
{
    static UnitDefinition Character(string id="pokrak")=>new UnitDefinition{Id=id,Tricks=new[]{new TrickDefinition{Id="a"},new TrickDefinition{Id="b"},new TrickDefinition{Id="c"}}};
    static LocalGuestProfile Profile()=>new LocalGuestProfile{CollectionMode=GuestCollectionMode.StarterInventory};
    static void OwnCharacter(LocalGuestProfile profile,string id)=>profile.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt{CharacterId=id});
    static void OwnTricks(LocalGuestProfile profile,string id,int count){foreach(string trick in new[]{"a","b","c"}.Take(count))profile.AbilityUnlocks.Add(new GuestAbilityUnlockReceipt{CharacterId=id,AbilityId=trick});}

    [TestCase(0,false)] [TestCase(1,false)] [TestCase(2,false)] [TestCase(3,true)]
    public void RequiresAllThreePermanentTricks(int count,bool unlocked)
    {
        var profile=Profile();OwnCharacter(profile,"pokrak");OwnTricks(profile,"pokrak",count);
        string before=JsonUtility.ToJson(profile);
        Assert.AreEqual(unlocked,LobbyAvatarSelection.IsUnlocked(profile,Character()));
        Assert.AreEqual(before,JsonUtility.ToJson(profile),"Cosmetic eligibility must never modify receipts.");
    }
    [Test] public void TricksCannotSubstituteForCharacterOrBelongToAnotherCharacter()
    {
        var profile=Profile();OwnTricks(profile,"pokrak",3);
        Assert.IsFalse(LobbyAvatarSelection.IsUnlocked(profile,Character()));
        OwnCharacter(profile,"pokrak");profile.AbilityUnlocks.Clear();OwnTricks(profile,"other",3);
        Assert.IsFalse(LobbyAvatarSelection.IsUnlocked(profile,Character()));
    }
    [Test] public void MalformedTrickCatalogueNeverUnlocks()
    {
        var profile=Profile();OwnCharacter(profile,"pokrak");OwnTricks(profile,"pokrak",3);
        var character=Character();character.Tricks[2].Id="a";Assert.IsFalse(LobbyAvatarSelection.IsUnlocked(profile,character));
        character.Tricks[2]=null;Assert.IsFalse(LobbyAvatarSelection.IsUnlocked(profile,character));
        character.Tricks=Array.Empty<TrickDefinition>();Assert.IsFalse(LobbyAvatarSelection.IsUnlocked(profile,character));
        character.Tricks=null;Assert.IsFalse(LobbyAvatarSelection.IsUnlocked(profile,character));
    }
    [Test] public void LegacyAndMissingProfilesNeverGrantCharacterIcons()
    {
        var legacy=Profile();legacy.CollectionMode=GuestCollectionMode.Legacy;OwnCharacter(legacy,"pokrak");OwnTricks(legacy,"pokrak",3);
        Assert.IsEmpty(LobbyAvatarSelection.Available(legacy,new[]{Character()}));
        Assert.IsEmpty(LobbyAvatarSelection.Available(null,new[]{Character()}));
    }
    [Test] public void NeutralFallbackAndSavedChoiceStayScopedToProfile()
    {
        var first=Profile();OwnCharacter(first,"pokrak");OwnTricks(first,"pokrak",3);
        var available=LobbyAvatarSelection.Available(first,new[]{Character(),Character()});
        CollectionAssert.AreEqual(new[]{"pokrak"},available);
        Assert.AreEqual("pokrak",LobbyAvatarSelection.Resolve("pokrak","other",available));
        Assert.AreEqual(LobbyAvatarSelection.DefaultId,LobbyAvatarSelection.Resolve("other","pokrak",available));
        Assert.AreEqual(LobbyAvatarSelection.DefaultId,LobbyAvatarSelection.Resolve("pokrak","pokrak",LobbyAvatarSelection.Available(Profile(),new[]{Character()})));
        Assert.AreEqual(LobbyAvatarSelection.DefaultId,LobbyAvatarSelection.Resolve(LobbyAvatarSelection.DefaultId,"pokrak",available));
        Assert.AreNotEqual(LobbyAvatarSelection.PreferenceKey("one"),LobbyAvatarSelection.PreferenceKey("two"));
    }
    [Test] public void EveryCatalogueCharacterHasADedicatedSquareAvatar()
    {
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        try
        {
            var units=config.Units.Where(u=>u!=null).ToArray();
            Assert.AreEqual(45,units.Length);
            Assert.AreEqual(45,units.Select(u=>u.Id).Distinct().Count());
            foreach(var unit in units)
            {
                var texture=Resources.Load<Texture2D>("MonsterPouch/UI/ProfilePersonalityIcons/"+unit.Id);
                Assert.IsNotNull(texture,unit.Id);
                Assert.AreEqual(512,texture.width,unit.Id);
                Assert.AreEqual(512,texture.height,unit.Id);
                Assert.AreEqual(FilterMode.Bilinear,texture.filterMode,unit.Id);
            }
        }
        finally{UnityEngine.Object.DestroyImmediate(config);}
    }
}
