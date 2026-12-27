using System.Reflection;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed class CharacterConfiguredSizePreviewTests
{
    static readonly FieldInfo CameraField=typeof(CharacterMotionPreview).GetField("camera",BindingFlags.Instance|BindingFlags.NonPublic);
    [TestCase("maestro-de-las-mareas")]
    [TestCase("antidota")]
    public void RealPanelPreviewPreservesSelectedSizeAndFramesAllEightDirections(string id)
    {
        var original=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");Assert.NotNull(original);
        string unchanged=EditorJsonUtility.ToJson(original);var character=Object.Instantiate(original);
        var catalog=Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt").ForCharacters(new[]{character});
        try
        {
            var runtimeArt=catalog.Get(id);
            Assert.IsTrue(UnitVisibleGeometry.TryBounds(id,runtimeArt.Idle(UnitFacing.South),out var canonical));
            float selected=character.Visuals.GetInGameSizePercent(UnitPresentation.ReferenceTileWidth);
            foreach(float percent in new[]{selected,0f,41f,100f})
            {
                character.Visuals.InGameSizePercent=runtimeArt.InGameSizePercent=percent;
                // CharacterAnimationPanel disposes/rebuilds this preview after a slider edit.
                using(var preview=new CharacterMotionPreview())
                {
                    for(int i=0;i<8;i++)
                    {
                        var direction=(UnitFacing)i;
                        Assert.NotNull(preview.RenderSample(character,direction,CharacterMotionPreview.Idle,null,0));
                        Assert.IsTrue(preview.Presentation.TryVisibleWorldBounds(out var idle),id+" idle bounds");
                        float expectedHeight=canonical.size.y*UnitPresentation.PresentationScale(runtimeArt);
                        Assert.That(idle.size.y/expectedHeight,Is.InRange(.85f,1.15f),id+"/"+direction+" configured size "+percent);
                        AssertFramed(preview,id+"/"+direction+" idle "+percent);
                        // Both the source figure and combat clone use the same size policy.
                        Assert.That(UnitPresentation.PresentationScale(character.Visuals),Is.EqualTo(UnitPresentation.PresentationScale(runtimeArt)).Within(.00001f));
                        Assert.NotNull(preview.RenderSample(character,direction,CharacterMotionPreview.Move,null,.5f));
                        Assert.IsTrue(preview.Presentation.TryVisibleWorldBounds(out var moving),id+" travel bounds");
                        Assert.That(moving.size.y/expectedHeight,Is.InRange(.65f,1.25f),id+"/"+direction+" travel size "+percent);
                        AssertFramed(preview,id+"/"+direction+" travel "+percent);
                        TestContext.WriteLine(id+","+direction+",size="+percent+",idleHeight="+idle.size.y+",travelHeight="+moving.size.y);
                    }
                }
            }
            Assert.AreEqual(unchanged,EditorJsonUtility.ToJson(original),"QA must not edit the character asset.");
        }
        finally{Object.DestroyImmediate(catalog);Object.DestroyImmediate(character);}
    }
    static void AssertFramed(CharacterMotionPreview preview,string message)
    {
        var camera=(Camera)CameraField.GetValue(preview);Assert.NotNull(camera);Assert.IsTrue(preview.Presentation.TryVisibleWorldBounds(out var visible));
        foreach(float x in new[]{visible.min.x,visible.max.x})foreach(float y in new[]{visible.min.y,visible.max.y})
        {
            var point=camera.WorldToViewportPoint(new Vector3(x,y,visible.center.z));
            Assert.Greater(point.z,0,message+" in front of camera");
            Assert.That(point.x,Is.InRange(.001f,.999f),message+" horizontal crop");
            Assert.That(point.y,Is.InRange(.001f,.999f),message+" vertical crop");
        }
    }
}
