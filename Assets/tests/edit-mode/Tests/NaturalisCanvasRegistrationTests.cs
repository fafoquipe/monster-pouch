using System;
using System.Reflection;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

public sealed class NaturalisCanvasRegistrationTests
{
    [Test]
    public void ApprovedOpeningRegistersToExistingBoardCornersAndRoundTripsInterior()
    {
        var quad = new[] { new Vector2(244f/941,507f/1672), new Vector2(696f/941,507f/1672),
            new Vector2(724f/941,1175f/1672), new Vector2(218f/941,1175f/1672) };
        var inverse = NationArenaScenery.PaintedCanvasToBoard(quad);
        var expected = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
        for (int i = 0; i < 4; i++)
            Assert.That(Vector2.Distance(inverse.MultiplyPoint(quad[i]), expected[i]), Is.LessThan(.00001f));
        var interior = new Vector3(.42f, .61f, 0);
        Assert.That(Vector3.Distance(inverse.MultiplyPoint(inverse.inverse.MultiplyPoint(interior)), interior), Is.LessThan(.00001f));
        var frameQuad = new[] { new Vector2(.2465342622f,.3086766542f), new Vector2(.7413229594f,.3086766542f),
            new Vector2(.7705480945f,.7512484395f), new Vector2(.2186949349f,.7512484395f) };
        var frameInverse = NationArenaScenery.PaintedCanvasToBoard(frameQuad);
        for (int i = 0; i < 4; i++)
            Assert.That(Vector2.Distance(frameInverse.MultiplyPoint(frameQuad[i]), expected[i]), Is.LessThan(.00001f));
        Assert.Throws<ArgumentException>(() => NationArenaScenery.PaintedCanvasToBoard(new Vector2[4]));
    }

    [Test]
    public void SharedCanvasValidationIsOptInAndRejectsIncompleteNewMode()
    {
        var art = ScriptableObject.CreateInstance<NationBoardArtwork>();
        try
        {
            var validate = typeof(NationArenaScenery).GetMethod("ValidatePaintedCanvas", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(art.RegisterPaintedCanvas, Is.False);
            art.PaintedBoardQuad = new Vector2[4]; // Legacy data is intentionally ignored.
            Assert.DoesNotThrow(() => validate.Invoke(null, new object[] { art }));
            art.RegisterPaintedCanvas = true;
            var error = Assert.Throws<TargetInvocationException>(() => validate.Invoke(null, new object[] { art }));
            Assert.That(error.InnerException, Is.TypeOf<InvalidOperationException>());
        }
        finally { UnityEngine.Object.DestroyImmediate(art); }
    }
}
