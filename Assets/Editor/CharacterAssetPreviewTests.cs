using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed class CharacterAssetPreviewTests
{
    const string Output="Logs/local-validation/animation-assets";
    static void Capture(Texture source,string name)
    {
        Assert.NotNull(source);var active=RenderTexture.active;RenderTexture.active=(RenderTexture)source;
        var image=new Texture2D(source.width,source.height,TextureFormat.RGB24,false);
        try{image.ReadPixels(new Rect(0,0,source.width,source.height),0,0);image.Apply();Directory.CreateDirectory(Output);File.WriteAllBytes(Output+"/"+name+".png",image.EncodeToPNG());}
        finally{RenderTexture.active=active;Object.DestroyImmediate(image);}
    }
    [Test] public void EveryProjectileHasAnIsolatedPreviewWithoutTheAttackingBody()
    {
        int count=0;
        foreach(var c in Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").Characters)
        foreach(var entry in CharacterAnimationPanel.ProjectileEntries(c,true))
        {
            using(var preview=new CharacterAssetPreview())
            {
                string before=JsonUtility.ToJson(c);
                var image=preview.RenderProjectile(c,entry.Action,entry.Visual,UnitFacing.East,.13f,true,false);
                Assert.IsNull(preview.Error,c.Id+" / "+entry.Title);Assert.NotNull(image);Assert.IsFalse(preview.HasCharacterBody);
                if(entry.Visual!=null)Assert.Greater(preview.VisibleProjectilePixels,0,c.Id);
                if(c.Id=="sepora"||c.Id=="canonero-del-orvek"||c.Id=="tsu")Capture(image,c.Id+"-"+entry.Action.Property+"-"+entry.VariantIndex+"-"+count);
                Assert.AreEqual(before,JsonUtility.ToJson(c));count++;
            }
        }
        Assert.GreaterOrEqual(count,34);
    }
    [TestCase("arboreo")][TestCase("flo")][TestCase("anuik")][TestCase("kayon")][TestCase("jazar")]
    public void SummonSizeChangesTheRealSummonAgainstAFixedGrid(string id)
    {
        var original=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");
        var c=Object.Instantiate(original);string before=JsonUtility.ToJson(original);
        using(var preview=new CharacterAssetPreview())
        try
        {
            float low=id=="arboreo"?220:70;
            c.Animations.SummonSizePercent=low;
            var image=preview.RenderSummon(c,UnitFacing.South,0,true);Assert.IsNull(preview.Error);Assert.NotNull(preview.Summon);
            var view=preview.Summon;Assert.NotNull(view.Renderer.sprite);float small=view.VisualRoot.localScale.x;
            bool calibrated=UnitVisibleGeometry.TryBounds(id,view.Renderer.sprite,out var ink);
            float feet=calibrated?view.Renderer.transform.TransformPoint(new Vector3(0,ink.min.y,0)).y:0;
            Capture(image,id+"-summon-"+low);
            c.Animations.SummonSizePercent=low*2;
            image=preview.RenderSummon(c,UnitFacing.South,0,true);Assert.IsNull(preview.Error);
            Assert.That(preview.Summon.VisualRoot.localScale.x/small,Is.EqualTo(2).Within(.001f));
            if(calibrated)
            {
                Assert.IsTrue(UnitVisibleGeometry.TryBounds(id,preview.Summon.Renderer.sprite,out ink));
                Assert.That(preview.Summon.Renderer.transform.TransformPoint(new Vector3(0,ink.min.y,0)).y,Is.EqualTo(feet).Within(.001f),"Scaled clones must keep their feet on the same tile.");
            }
            Capture(image,id+"-summon-"+(low*2));
            Assert.AreEqual(before,JsonUtility.ToJson(original));
        }
        finally{Object.DestroyImmediate(c);}
    }
    [Test] public void BrolCanGrowBeyondTheOldLimitAndCannotShrinkBelowItsCurrentSize()
    {
        var original=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/arboreo/Character");
        var c=Object.Instantiate(original);
        using(var preview=new CharacterAssetPreview())
        try
        {
            c.Animations.SummonSizePercent=10;
            Assert.That(c.Animations.SummonScaleFor(c.Id),Is.EqualTo(2.2f).Within(.001f));
            preview.RenderSummon(c,UnitFacing.South,0,true);
            float minimum=preview.Summon.VisualRoot.localScale.x;
            c.Animations.SummonSizePercent=600;
            var image=preview.RenderSummon(c,UnitFacing.South,0,true);Assert.IsNull(preview.Error);
            Assert.That(preview.Summon.VisualRoot.localScale.x/minimum,Is.EqualTo(600f/220).Within(.001f));
            Capture(image,"arboreo-summon-600");
            c.Animations.SummonSizePercent=900;Assert.AreEqual(6,c.Animations.SummonScaleFor(c.Id));
            Assert.AreEqual(3,c.Animations.SummonScaleFor("flo"),"Other summoners retain their existing limit.");
        }
        finally{Object.DestroyImmediate(c);}
    }
}
