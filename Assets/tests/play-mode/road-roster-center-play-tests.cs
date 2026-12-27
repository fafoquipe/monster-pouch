using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public sealed class RoadRosterCenterPlayTests
{
    [TestCase(320f,false)]
    [TestCase(540f,true)]
    public void Qa16TurnedFiguresStayCenteredAboveTheNameBand(float width,bool owned)
    {
        var ids=GuestProgressionCatalogue.RoadWorlds.Where(w=>w.BoardId!="royal").SelectMany(w=>w.CharacterIds).ToArray();
        Assert.AreEqual(44,ids.Distinct().Count());
        CollectionAssert.Contains(ids,"atong","Include Robtron's narrow illustration.");
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        var root=new GameObject("Road figure fixture",typeof(RectTransform),typeof(Canvas));
        try
        {
            var canvas=root.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect=true;
            float w=ProgressionRoadLayout.CardWidth(width),h=ProgressionRoadLayout.CardHeight(width);
            for(int i=0;i<ids.Length;i++)
            {
                string id=ids[i];
                var character=new RoadCharacter{Id=id,Name=id,IsHero=config.Get(id)?.IsMonster==true,
                    Owned=owned,HideLockedArtwork=!GuestProgressionCatalogue.IsEronya(id)};
                RoadRosterCard.Draw(root.transform,character,new Rect(12+i%4*(w+6),12+i/4*(h+6),w,h));
            }
            Canvas.ForceUpdateCanvases();
            foreach(string id in ids)
            {
                var tile=(RectTransform)root.transform.Find("Road character "+id);
                var card=(RectTransform)tile.Find("Roster card");
                bool leader=config.Get(id).IsMonster;
                var mark=card.Find(leader?"Hero roster emblem":"Faction roster emblem").GetComponent<Image>();
                var water=card.Find("Faction watermark").GetComponent<Image>();
#if ERONYA_BOT_BETA
                var expected=leader?LeaderBadgeArtwork.Get(id,false):LeaderBadgeArtwork.Get("anuik",false);
#else
                var expected=LeaderBadgeArtwork.Get(id,leader);
#endif
                Assert.IsNotNull(expected,id);
                Assert.AreSame(expected,mark.sprite,id);
                Assert.AreSame(expected,water.sprite,id);
                Assert.IsTrue(mark.preserveAspect&&water.preserveAspect,id);
                var band=(RectTransform)card.Find("Character name band");
                var art=card.Find("Illustrated roster figure").GetComponent<Image>();
                Assert.IsTrue(art.isActiveAndEnabled&&art.preserveAspect,id);
                Assert.IsNotNull(art.sprite,id);
                Assert.AreSame(PlayableMenuIdle.Illustration(id,UnitFacing.SouthEast),art.sprite,id);
                Assert.AreEqual(!owned,card.Find("Road character lock")!=null,id);
                bool hidden=!owned&&!GuestProgressionCatalogue.IsEronya(id);
                Assert.AreEqual(hidden?Color.black:Color.white,art.color,id);
                Assert.AreEqual(!owned&&!hidden,art.GetComponent<AbilityAvailabilityVisual>()?.IsGrayscale==true,id);
                Assert.AreEqual(new Vector2(102,110),art.rectTransform.rect.size,id);
                Assert.AreEqual(new Vector2(0,-113),band.anchoredPosition,id);
                CheckRenderedQuad(tile,band,art,id);
            }
        }
        finally{root.SetActive(false);Object.Destroy(root);Object.Destroy(config);}
    }

    static void CheckRenderedQuad(RectTransform tile,RectTransform band,Image art,string id)
    {
        // The outer Image rect was already centered before the fix. Measure the fitted sprite mesh.
        var mesh=art.canvasRenderer.GetMesh();
        Assert.IsNotNull(mesh,id);
        try
        {
            Assert.AreEqual(4,mesh.vertexCount,id);
            var points=mesh.vertices.Select(v=>tile.InverseTransformPoint(art.transform.TransformPoint(v))).ToArray();
            var quad=Rect.MinMaxRect(points.Min(v=>v.x),points.Min(v=>v.y),points.Max(v=>v.x),points.Max(v=>v.y));
            float scale=tile.rect.width/112;
            float top=tile.rect.yMax-3*scale;
            float bottom=tile.InverseTransformPoint(band.TransformPoint(new Vector2(0,band.rect.yMax))).y;
            const float halfPixel=.51f;
            Assert.That(quad.center.x,Is.EqualTo(tile.rect.center.x).Within(halfPixel),id+" horizontal center");
            Assert.That(quad.center.y,Is.EqualTo((top+bottom)*.5f).Within(halfPixel),id+" vertical center");
            Assert.GreaterOrEqual(quad.xMin,5*scale-halfPixel,id);
            Assert.LessOrEqual(quad.xMax,tile.rect.width-5*scale+halfPixel,id);
            Assert.GreaterOrEqual(quad.yMin,bottom-halfPixel,id);
            Assert.LessOrEqual(quad.yMax,top+halfPixel,id);
            var source=art.sprite.rect.size;
            Assert.That(quad.width/quad.height,Is.EqualTo(source.x/source.y).Within(.001f),id+" aspect");
            Assert.That(Mathf.Max(quad.width/102,quad.height/110),Is.EqualTo(scale).Within(.011f),id+" scale");
        }
        finally{Object.Destroy(mesh);}
    }
}
