using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public sealed class MenuFigureRegistrationTests
{
    [Test] public void PaperSwipeKeepsItsSoftLevelAfterUnityImport()
    {
        float Rms(string id,out float peak)
        {
            var clip=Resources.Load<AudioClip>("MonsterPouch/Sfx/Reborn/"+id);Assert.IsNotNull(clip);
            clip.LoadAudioData();var samples=new float[clip.samples*clip.channels];Assert.IsTrue(clip.GetData(samples,0));
            peak=samples.Max(x=>Mathf.Abs(x));return Mathf.Sqrt(samples.Sum(x=>x*x)/samples.Length);
        }
        float paper=Rms("UI_roce_papel",out var paperPeak),old=Rms("UI_deslizar_pagina",out var oldPeak);
        Assert.That(paperPeak,Is.InRange(.05f,.065f),"Import must not normalize this soft sound.");
        Assert.Less(paper,old*.5f,"The new swipe must be substantially quieter than the old swipe.");
        TestContext.WriteLine("Paper peak="+paperPeak+" rms="+paper+"; previous peak="+oldPeak+" rms="+old);
    }
    [Test] public void EveryFrontFigurePlantsItsMeasuredFeetAtTheSurfaceCentre()
    {
        var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters");
        Assert.AreEqual(45,characters.Length);
        foreach(var character in characters)
        {
            Assert.IsTrue(MenuFigureRegistration.IsRegistered(character.Id),character.Id);
            var go=new GameObject(character.Id,typeof(RectTransform));
            try
            {
                var drawing=go.AddComponent<LobbyFrameGraphic>();drawing.rectTransform.sizeDelta=new Vector2(116,128);
                Assert.IsTrue(drawing.Configure(character.Id,false,LobbyArtworkContext.DeckShelf,true));
                var sprite=drawing.CurrentSprite;var source=MenuFigureRegistration.SourceFeet(character.Id,sprite.bounds);
                float fraction=(source.x-sprite.bounds.min.x)/sprite.bounds.size.x;
                foreach(float time in new[]{0f,.3f,1.2f,5f})
                using(var mesh=new VertexHelper())
                {
                    drawing.SamplePlayableIdle(time);
                    typeof(LobbyFrameGraphic).GetMethod("OnPopulateMesh",BindingFlags.Instance|BindingFlags.NonPublic,null,new[]{typeof(VertexHelper)},null).Invoke(drawing,new object[]{mesh});
                    UIVertex left=default,right=default;mesh.PopulateUIVertex(ref left,0);mesh.PopulateUIVertex(ref right,1);
                    UIVertex upper=default;mesh.PopulateUIVertex(ref upper,3);
                    float height=(source.y-sprite.bounds.min.y)/sprite.bounds.size.y;
                    Vector2 feet=Vector2.Lerp(left.position,right.position,fraction)+(Vector2)(upper.position-left.position)*height;
                    Assert.Less(Vector2.Distance(drawing.FootAnchor,feet),.001f,character.Id+" feet drifted");
                }
            }
            finally{Object.DestroyImmediate(go);}
        }
    }
    [Test] public void RangedLightCharactersStaySmallerThanTheTanksWithoutChangingBalance()
    {
        float Height(string id)
        {
            var art=CharacterUiArtwork.GetCharacter(id).Visuals;var idle=new PlayableMenuIdle(art);
            return idle.Height*idle.Fit(new Rect(0,0,200,230),art.GetLobbyScale());
        }
        Assert.Less(Height("tsu"),Height("tokoro")*.82f);
        Assert.Less(Height("stein"),Height("arboreo")*.82f);
        Assert.Less(Height("antidota"),Height("arboreo")*.82f);
        Assert.AreEqual(40,CharacterUiArtwork.GetCharacter("tsu").CreateRuntimeDefinition().MaxHealth);
        Assert.AreEqual(35,CharacterUiArtwork.GetCharacter("stein").CreateRuntimeDefinition().MaxHealth);
        Assert.AreEqual(1,CharacterMenuFigureLayout.InheritedScale("tsu",CharacterUiArtwork.GetCharacter("tsu").Visuals,true,"Choose featured Monster"));
    }
    [Test] public void SelectionCardsUseTheSameFeetRegistrationInsideTheirRoundedMask()
    {
        var go=new GameObject("card fixture",typeof(RectTransform));
        try
        {
            var card=(RectTransform)go.transform;card.sizeDelta=new Vector2(112,152);
            var drawing=RosterCharacterCard.Draw(card,"korran","Korran",false);
            Assert.IsInstanceOf<LobbyFrameGraphic>(drawing);
            Assert.IsNotNull(card.GetComponent<Mask>());Assert.IsTrue(((MaskableGraphic)drawing).maskable);
            Assert.AreEqual("korran",((LobbyFrameGraphic)drawing).UnitId);
            Assert.IsFalse(card.Find("Illustrated roster figure").GetComponent<Image>().enabled);
            Vector3 feet=card.InverseTransformPoint(drawing.transform.TransformPoint(((LobbyFrameGraphic)drawing).FootAnchor));
            Assert.That(feet.x,Is.EqualTo(card.rect.xMin+56).Within(.001f));
        }
        finally{Object.DestroyImmediate(go);}
    }
}
