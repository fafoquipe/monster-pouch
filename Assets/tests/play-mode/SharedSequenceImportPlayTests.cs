using System.Linq;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEngine;

public sealed class SharedSequenceImportPlayTests
{
    [TestCase("disarm")][TestCase("rage-far")][TestCase("rage-near")][TestCase("damage")][TestCase("heal")]
    [TestCase("spread")][TestCase("digIn")][TestCase("digTrail")][TestCase("digOut")][TestCase("moonkenFlash")]
    public void ThirtyTwoOrderedFramesUseCroppedLogicalGeometryWithoutRuntimeTextureReads(string id)
    {
        var frames=SharedCombatSequence.Frames(id);Assert.AreEqual(32,frames.Length,id);
        Assert.NotNull(Resources.Load<TextAsset>("MonsterPouch/Effects/SharedSequences/atlas"));
        Assert.AreEqual(SharedCombatSequence.Layout(id).width,frames[0].rect.width);
        Assert.AreEqual(SharedCombatSequence.Layout(id).height,frames[0].rect.height);
        Assert.AreEqual(8,frames.Select(s=>s.rect.x).Distinct().Count());
        for(int i=0;i<32;i++)
        {
            Assert.AreEqual(id+"_"+i.ToString("00"),frames[i].name);
            float width=frames[i].texture.width/8f,height=frames[i].texture.height/4f;Assert.AreEqual(new Rect(i%8*width,(3-i/8)*height,width,height),frames[i].rect);
            Assert.That(Vector2.Distance(Vector2.one*.5f,new Vector2(frames[i].pivot.x/frames[i].rect.width,frames[i].pivot.y/frames[i].rect.height)),Is.LessThan(.001f));
        }
        Assert.IsFalse(frames[0].texture.isReadable);Assert.AreEqual(FilterMode.Bilinear,frames[0].texture.filterMode);Assert.LessOrEqual(frames[0].texture.width,4096);
        Assert.AreSame(frames[0],SharedCombatSequence.Frame(id,0,.8f,true));
        Assert.AreSame(frames[31],SharedCombatSequence.Frame(id,.799f,.8f,true));
        Assert.AreSame(frames[0],SharedCombatSequence.Frame(id,.8f,.8f,true));
        Assert.AreSame(frames[31],SharedCombatSequence.Frame(id,2,.8f,false));
    }
    [TestCase("spread",false)][TestCase("rage-far",false)][TestCase("rage-near",false)][TestCase("digTrail",false)][TestCase("moonkenFlash",true)]
    public void CroppedFramesPreserveLogicalFeetAndCoinAnchors(string id,bool coin)
    {
        var go=new GameObject("logical crop test",typeof(RectTransform),typeof(UnityEngine.UI.Image));
        try
        {
            var image=go.GetComponent<UnityEngine.UI.Image>();var box=SharedCombatSequence.Layout(id);
            float size=SharedCombatSequence.CanvasSize(46);Assert.AreEqual(96,size);
            SharedCombatSequence.PlaceImage(image,id,size,coin);
            Assert.That(Vector2.Distance(image.rectTransform.sizeDelta,new Vector2(box.width,box.height)*.25f),Is.LessThan(.001f));
            var expected=new Vector2(box.left+box.width*.5f-192,(coin?192:300)-box.top-box.height*.5f)*.25f;
            Assert.That(Vector2.Distance(expected,image.rectTransform.anchoredPosition),Is.LessThan(.001f));
        }
        finally{Object.DestroyImmediate(go);}
    }

}
