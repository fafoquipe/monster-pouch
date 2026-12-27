using System.Collections.Generic;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class EightDirectionBArtTests
    {
        [TestCase("kayon")][TestCase("kazuru")][TestCase("korran")]
        [TestCase("la-minera")][TestCase("legionario")][TestCase("maestro-de-las-mareas")]
        [TestCase("martio")][TestCase("palista")][TestCase("pokrak")][TestCase("popow")]
        [TestCase("protectora-del-mausoleo")][TestCase("rosie")][TestCase("sepora")]
        [TestCase("serya")][TestCase("stein")][TestCase("suki")][TestCase("tauris")]
        [TestCase("titanica")][TestCase("tokoro")][TestCase("trimol")][TestCase("tsu")]
        [TestCase("zephalontropo")]
        public void NativeRosterResolvesEightViewsWithGeometryAndCompressedAlpha(string id)
        {
            var owner=AssetDatabase.LoadMainAssetAtPath("Assets/resources/MonsterPouch/Characters/"+id+"/Character.asset");
            Assert.NotNull(owner,id);
            var data=new SerializedObject(owner);
            Assert.True(data.FindProperty("Visuals.PreferDirectionalClips").boolValue,id+": legacy front override");
            var clips=data.FindProperty("Visuals.DirectionalAnimations");
            Assert.AreEqual(8,clips.arraySize,id);
            var distinct=new HashSet<int>();float minHeight=float.MaxValue,maxHeight=0,minFoot=float.MaxValue,maxFoot=float.MinValue;
            for(int d=0;d<8;d++)
            {
                var clip=clips.GetArrayElementAtIndex(d);
                foreach(string field in new[]{"Idle","Attack","Death"})
                {
                    var frames=clip.FindPropertyRelative(field);Assert.GreaterOrEqual(frames.arraySize,2,id+"/"+d+"/"+field);
                    for(int n=0;n<frames.arraySize;n++)Assert.NotNull(frames.GetArrayElementAtIndex(n).objectReferenceValue,id+"/"+d+"/"+field+"/"+n);
                }
                Assert.False(clip.FindPropertyRelative("FlipX").boolValue,id+"/"+d+": unbaked mirror");
                var idle=(Sprite)clip.FindPropertyRelative("Idle").GetArrayElementAtIndex(0).objectReferenceValue;
                distinct.Add(idle.GetInstanceID());
                Assert.True(UnitVisibleGeometry.TryBounds(id,idle,(UnitFacing)d,out Bounds visible),id+"/"+d+": geometry table missing");
                minHeight=Mathf.Min(minHeight,visible.size.y);maxHeight=Mathf.Max(maxHeight,visible.size.y);
                minFoot=Mathf.Min(minFoot,visible.min.y);maxFoot=Mathf.Max(maxFoot,visible.min.y);
                var importer=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(idle));
                Assert.AreEqual(FilterMode.Bilinear,importer.filterMode,id);
                Assert.False(importer.mipmapEnabled,id);
                var android=importer.GetPlatformTextureSettings("Android");
                Assert.True(android.overridden,id+": Android override");
                Assert.AreEqual(TextureImporterFormat.ETC2_RGBA8,android.format,id+": alpha compression");
            }
            Assert.AreEqual(8,distinct.Count,id+": repeated idle views");
            if(id!="martio")
            {
                Assert.LessOrEqual(maxHeight/minHeight,1.07f,id+": camera size drift");
                Assert.LessOrEqual(maxFoot-minFoot,minHeight*.05f,id+": ground drift");
            }
        }
    }
}
