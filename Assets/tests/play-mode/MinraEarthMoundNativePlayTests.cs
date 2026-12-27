using System.Collections;
using System.IO;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Opt-in portrait captures of the actual production Graphic through Unity's UI shader.
// This is a controlled board fixture, not a claim of in-match or Android validation.
public sealed class MinraEarthMoundNativePlayTests
{
    [UnityTest]
    public IEnumerator MoundAtBothPortraitResolutionsFourDirectionsAndEveryLifecyclePhase()
    {
        foreach (var resolution in new[] { new Vector2Int(540,960), new Vector2Int(1080,2400) })
        {
            var root = new GameObject("Minra native mound capture fixture");
            var target = new RenderTexture(resolution.x, resolution.y, 24, RenderTextureFormat.ARGB32);
            Texture2D read = null;
            var previous = RenderTexture.active;
            try
            {
                var cameraGo = new GameObject("native capture camera");cameraGo.transform.SetParent(root.transform,false);
                var camera = cameraGo.AddComponent<Camera>(); camera.enabled = false;
                camera.orthographic = true; camera.orthographicSize = resolution.y * .5f;
                camera.transform.position = new Vector3(0,0,-100);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.075f,.11f,.12f,1);
                camera.cullingMask = 1 << 31; camera.targetTexture = target;
                camera.aspect = resolution.x / (float)resolution.y;
                var canvasGo = new GameObject("native board canvas", typeof(RectTransform), typeof(Canvas));
                canvasGo.layer = 31; canvasGo.transform.SetParent(root.transform,false);
                var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                canvasGo.GetComponent<RectTransform>().sizeDelta = resolution;
                float tile = resolution.x * .86f / 6;
                for (int row = 0; row < 10; row++) for (int col = 0; col < 6; col++)
                {
                    var cell = new GameObject("cell", typeof(RectTransform), typeof(Image));
                    cell.layer = 31; cell.transform.SetParent(canvasGo.transform,false);
                    var rect = cell.GetComponent<RectTransform>();
                    rect.anchoredPosition = new Vector2((col-2.5f)*tile,(row-4.5f)*tile);
                    rect.sizeDelta = Vector2.one * (tile-1);
                    var image = cell.GetComponent<Image>(); image.raycastTarget = false;
                    image.color = (row+col)%2 == 0 ? new Color(.25f,.34f,.29f) : new Color(.275f,.365f,.305f);
                }
                var moundGo = new GameObject("production mound", typeof(RectTransform), typeof(MinraEarthMoundGraphic));
                moundGo.layer = 31; moundGo.transform.SetParent(canvasGo.transform,false);
                var mound = moundGo.GetComponent<MinraEarthMoundGraphic>();
                mound.rectTransform.sizeDelta = Vector2.one * tile * 8;
                target.Create(); read = new Texture2D(resolution.x,resolution.y,TextureFormat.RGBA32,false);
                string folder = Path.GetFullPath("Logs/local-validation/astra-minra-tierra/"+resolution.x+"x"+resolution.y);
                Directory.CreateDirectory(folder);
                void Present(Vector3 point, float clock, bool paused=false, float width=1)
                {
                    mound.Present(point,clock,1,new Vector2(tile,0),new Vector2(0,tile),tile,width,1,3,paused);
                    mound.rectTransform.anchoredPosition = (Vector2)mound.Surface.Head * tile;
                    Canvas.ForceUpdateCanvases();
                }
                int Capture(string name)
                {
                    Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active=target;
                    read.ReadPixels(new Rect(0,0,resolution.x,resolution.y),0,0); read.Apply();
                    File.WriteAllBytes(Path.Combine(folder,name+".png"),read.EncodeToPNG());
                    int brown=0;foreach(var pixel in read.GetPixels32())
                        if(pixel.r>pixel.g+12&&pixel.g>pixel.b+9)brown++;
                    return brown;
                }
                var directions = new[] { Vector3.up,Vector3.right,Vector3.down,Vector3.left };
                var names = new[] { "north", "east", "south", "west" };
                for(int d=0;d<directions.Length;d++)
                {
                    moundGo.SetActive(false); moundGo.SetActive(true);
                    Present(Vector3.zero,0); Present(Vector3.zero,.09f);
                    yield return null;
                    Assert.Greater(Capture(names[d]+"-start"),20,"Grounded entrance must be visible.");
                    for(int f=1;f<=36;f++) Present(directions[d]*f/36f,.09f+f/60f);
                    yield return null;
                    Assert.Greater(Capture(names[d]+"-advance"),40);
                    Assert.That(Vector3.Distance(mound.Surface.Head,directions[d]),Is.LessThan(.00001));
                    Assert.AreEqual(1,moundGo.GetComponentsInChildren<CanvasRenderer>().Length,"One renderer; no loose particles.");
                    Assert.IsFalse(mound.raycastTarget);
                    int count=mound.Surface.VertexCount;
                    var frozen=new Vector2[count];System.Array.Copy(mound.Surface.Vertices,frozen,count);
                    float clock=mound.Surface.Clock;
                    Present(directions[d]*3,20,true);yield return null;
                    Assert.AreEqual(clock,mound.Surface.Clock);Assert.AreEqual(count,mound.Surface.VertexCount);
                    for(int v=0;v<count;v++)Assert.AreEqual(frozen[v],mound.Surface.Vertices[v]);
                    Capture(names[d]+"-pause");
                    Present(directions[d]*1.15f,.76f);yield return null;
                    Assert.Greater(Capture(names[d]+"-resume"),40);
                    Present(directions[d]*1.15f,.77f,false,2);yield return null;
                    Capture(names[d]+"-width-2");
                    mound.BeginExit();Present(directions[d]*1.15f,.88f);yield return null;
                    Capture(names[d]+"-settle");
                    Present(directions[d]*1.15f,1.42f);yield return null;
                    Assert.IsTrue(mound.Surface.Finished);Assert.Zero(mound.Surface.VertexCount);
                    Assert.Zero(Capture(names[d]+"-final"),"All brown earth must settle away.");
                    moundGo.SetActive(false);yield return null;
                    Assert.Zero(mound.Surface.HistoryCount);Assert.Zero(mound.Surface.VertexCount);
                    Assert.Zero(Capture(names[d]+"-cleanup"));
                }
                File.WriteAllText(Path.Combine(folder,"fixture.txt"),
                    "Actual MinraEarthMoundGraphic, Unity Canvas/UI shader; controlled 6x10 board.\n"+
                    "Four directions; start, advance, pause, resume, width=2, settle, final, cleanup.\n"+
                    "No combat mechanics or Android performance claim. Run the production lifecycle regression too.\n");
            }
            finally
            {
                RenderTexture.active=previous;
                if(read!=null)Object.DestroyImmediate(read);
                target.Release();Object.DestroyImmediate(target);Object.DestroyImmediate(root);
            }
        }
    }

    [Test]
    public void PausedExitAndInvalidClockCannotLeakOrReviveTheMound()
    {
        var s=new MinraEarthMoundMesh();s.Advance(Vector3.zero,0,1);
        s.Advance(Vector3.right,.2f,1);s.BeginExit();
        s.Advance(Vector3.right,100,1,true);Assert.IsFalse(s.Finished);
        s.Advance(Vector3.right,float.NaN,1);Assert.IsFalse(s.Finished);
        s.Advance(Vector3.right,.83f,1);Assert.IsTrue(s.Finished);
        s.Clear();Assert.IsFalse(s.Started);Assert.Zero(s.HistoryCount);
    }
}
