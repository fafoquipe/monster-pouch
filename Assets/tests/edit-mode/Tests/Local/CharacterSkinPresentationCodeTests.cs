using System;
using System.Reflection;
using NUnit.Framework;
namespace MonsterPouch.Local.Tests
{
    public sealed class CharacterSkinPresentationCodeTests
    {
        [Test] public void FrozenCodeChecksFiveSkinsAndAllFortyFourBaseSelections()
        {
            // Execute the delivered code acceptance with its fake ownership/preferences.
            // This deliberately does not assert artwork that has not been accepted/imported.
            var type=Type.GetType("CharacterSkinReleaseQa, Assembly-CSharp-Editor");
            Assert.NotNull(type);var method=type.GetMethod("VerifyCode",BindingFlags.Public|BindingFlags.Static);Assert.NotNull(method);
            try{method.Invoke(null,null);}catch(TargetInvocationException error){throw error.InnerException??error;}
        }
    }
}
