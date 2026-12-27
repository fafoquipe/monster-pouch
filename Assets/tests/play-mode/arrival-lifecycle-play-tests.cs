using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEngine;

public sealed class ArrivalLifecyclePlayTests
{
    [Test] public void ReenabledFigureCannotResumeItsOldArrival()
    {
        var root=new GameObject("arrival-lifecycle");
        try
        {
            var view=root.AddComponent<UnitPresentation>();
            view.ConfigurePreparationFigure(null,new UnitArt{Id="popow"});
            Assert.IsTrue(view.PlayArrivalLanding(()=>true,()=>false));
            Assert.IsTrue(view.IsArrivalLanding);
            root.SetActive(false);root.SetActive(true);
            Assert.IsFalse(view.IsArrivalLanding,"Native OnEnable must discard the recycled arrival.");
            Assert.AreEqual(Vector3.zero,root.transform.position);
        }
        finally { Object.DestroyImmediate(root); }
    }
}
