using System;
using System.Reflection;
using NUnit.Framework;
namespace MonsterPouch.Local.Tests
{
    public sealed class CharacterSkinImportedArtTests
    {
        [Test] public void AcceptedResourcesPassNativeImportAndImmutableCatalogueChecks()
        {
            var type=Type.GetType("CharacterSkinReleaseQa, Assembly-CSharp-Editor");Assert.NotNull(type);
            try{type.GetMethod("Verify",BindingFlags.Public|BindingFlags.Static).Invoke(null,null);}
            catch(TargetInvocationException error){throw error.InnerException??error;}
        }
    }
}
