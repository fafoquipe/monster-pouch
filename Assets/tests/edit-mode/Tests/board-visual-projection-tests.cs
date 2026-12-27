using MonsterPouch.Gameplay.Board;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

public sealed class BoardVisualProjectionTests
{
    static readonly string[] Maps={"classic","lounge","casino-night","royal","naturalis","aquarion","geothar","volkanar","aireola"};
    GameObject root;
    Camera camera, scenery;
    BoardManager board;
    BoardWorldMapper mapper;
    readonly Rect bounds=new Rect(-3.9f,-5.5f,7.8f,11);

    [SetUp]public void Setup()
    {
        root=new GameObject("Projection numeric test");
        camera=new GameObject("Board camera").AddComponent<Camera>();camera.transform.SetParent(root.transform);
        camera.enabled=false;camera.orthographic=true;camera.orthographicSize=12.2f;
        camera.transform.position=new Vector3(0,0,-10);camera.aspect=540f/960;
        camera.pixelRect=new Rect(37,21,540,960);camera.aspect=540f/960;
        scenery=new GameObject("Scenery camera").AddComponent<Camera>();scenery.transform.SetParent(root.transform);scenery.enabled=false;
        board=root.AddComponent<BoardManager>();board.BuildBoard();mapper=root.AddComponent<BoardWorldMapper>();
        mapper.Configure(board,root.transform,new Vector2(1.3f,-1.1f),new Vector2(-3.25f,4.95f));
    }
    [TearDown]public void Cleanup()=>Object.DestroyImmediate(root);
    void Apply(string map,bool separate=true)
    { BoardVisualProjection.SetMap(camera,map,bounds,separate);BoardVisualProjection.Connect(camera,scenery); }
    Vector3 RoundTrip(Vector3 world)=>BoardVisualProjection.ScreenToWorldPlane(camera,camera.WorldToScreenPoint(world),world.z);

    [Test]public void EveryMapAndPerspectiveRoundTripsEveryCellAndKeepsCentreAndWorldCoordinates()
    {
        Vector3 centreBefore=camera.WorldToScreenPoint(Vector3.zero);
        foreach(var map in Maps)foreach(bool flip in new[]{false,true})
        {
            mapper.Flipped=flip;Apply(map);
            Assert.Less(Vector2.Distance(centreBefore,camera.WorldToScreenPoint(Vector3.zero)),.001f,map+" board centre");
            foreach(var cell in board.GetAllCells())
            {
                var world=mapper.GetWorldPosition(cell);var restored=RoundTrip(world);
                Assert.Less(Vector3.Distance(world,restored),.0001f,map+" "+cell.Coordinates);
                Assert.IsTrue(mapper.TryGetCell(restored,out var hit));Assert.AreSame(cell,hit);
                Assert.AreEqual(world,mapper.GetWorldPosition(cell),"Projection must never move simulation objects.");
            }
        }
    }
    [Test]public void CornerSelectionRejectsOutsideButAcceptsTheWholeInsideOfAllFourCornerCells()
    {
        foreach(var map in Maps)foreach(bool flip in new[]{false,true})
        {
            mapper.Flipped=flip;Apply(map);
            foreach(int x in new[]{0,5})foreach(int y in new[]{0,9})
            {
                var cell=board.GetCell(x,y);var centre=mapper.GetWorldPosition(cell);
                float sx=Mathf.Sign(centre.x),sy=Mathf.Sign(centre.y);
                var inside=centre+new Vector3(sx*1.3f*.499f,sy*1.1f*.499f);
                Assert.IsTrue(mapper.TryGetCell(RoundTrip(inside),out var hit),map);Assert.AreSame(cell,hit);
                var outside=centre+new Vector3(sx*1.3f*.501f,sy*1.1f*.501f);
                Assert.IsFalse(mapper.TryGetCell(RoundTrip(outside),out _),map+" must not steal a pointer beyond the board");
                var clip=camera.projectionMatrix*camera.worldToCameraMatrix*new Vector4(inside.x,inside.y,0,1);
                Assert.LessOrEqual(Mathf.Abs(clip.z),Mathf.Abs(clip.w),"Homogeneous depth must not clip the lower corners.");
            }
        }
    }
    [Test]public void JumpsAndVfxUseTheSameInvertiblePlaneWithoutChangingTheirTrajectories()
    {
        foreach(var map in Maps)
        {
            Apply(map);var from=mapper.GetWorldPosition(board.GetCell(0,8));var to=mapper.GetWorldPosition(board.GetCell(5,2));
            for(int i=0;i<=20;i++)
            {
                float t=i/20f;var point=Vector3.Lerp(from,to,t)+Vector3.up*Mathf.Sin(t*Mathf.PI);
                Assert.Less(Vector3.Distance(point,RoundTrip(point)),.0001f,map+" arc t="+t);
            }
        }
    }
    [Test]public void PaintedEnvironmentStaysOnItsOriginalCameraAndLegacyMapRestoresIdentity()
    {
        var original=camera.projectionMatrix;var paint=scenery.projectionMatrix;int mask=camera.cullingMask;var clear=camera.clearFlags;
        Apply("naturalis");Assert.IsTrue(camera.GetComponent<BoardVisualProjection>().IsProjected);
        Assert.AreEqual(paint,scenery.projectionMatrix);Assert.AreEqual(BoardVisualProjection.EnvironmentMask,scenery.cullingMask);
        Assert.AreEqual(mask,camera.cullingMask);Assert.AreEqual(clear,camera.clearFlags);
        Apply("naturalis",false);Assert.IsFalse(camera.GetComponent<BoardVisualProjection>().IsProjected);
        Assert.AreEqual(original,camera.projectionMatrix);Assert.AreEqual(mask,camera.cullingMask);Assert.AreEqual(clear,camera.clearFlags);
        Apply("old-scene");Assert.AreEqual(original,camera.projectionMatrix);
    }

    [Test]public void EveryRegisteredBoardHasTheMeasuredNearAndFarWidthsAndCentredRows()
    {
        foreach(var id in Maps)
        {
            Apply(id);
            Vector3 farLeft=camera.WorldToScreenPoint(new Vector3(bounds.xMin,bounds.yMax));
            Vector3 farRight=camera.WorldToScreenPoint(new Vector3(bounds.xMax,bounds.yMax));
            Vector3 nearLeft=camera.WorldToScreenPoint(new Vector3(bounds.xMin,bounds.yMin));
            Vector3 nearRight=camera.WorldToScreenPoint(new Vector3(bounds.xMax,bounds.yMin));
            Assert.That((farRight.x-farLeft.x)/(nearRight.x-nearLeft.x),Is.EqualTo(.90f).Within(.001f),id);
            Assert.That(farLeft.x+farRight.x,Is.EqualTo(nearLeft.x+nearRight.x).Within(.01f),id);
        }
    }

    [Test]public void AnImpactSurvivesRefreshAndAllCellsReturnToTheirPositionsAfterwards()
    {
        Apply("aquarion");
        var projection=camera.GetComponent<BoardVisualProjection>();
        var before=camera.WorldToScreenPoint(Vector3.zero);
        projection.SetShakeOffset(new Vector2(.05f,0));
        projection.Refresh();
        Assert.Greater(camera.WorldToScreenPoint(Vector3.zero).x,before.x);
        Assert.Less(Vector3.Distance(Vector3.zero,RoundTrip(Vector3.zero)),.0001f);
        projection.SetShakeOffset(Vector2.zero);
        projection.Refresh();
        Assert.Less(Vector3.Distance(camera.WorldToScreenPoint(Vector3.zero),before),.001f);
    }
}
