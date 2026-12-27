using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

public sealed class SummonTeamContactTests
{
    [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
    public void CreateVisualGivesEverySummonItsInvokersTeamContactBeforeAnOwnerRefresh(BoardSide local)
    {
        var root = new GameObject("Summon team contact");
        var uiRoot = new GameObject("Inactive UI fixture"); uiRoot.SetActive(false);
        MatchConfig config = null;
        try
        {
            var board = root.AddComponent<BoardManager>(); board.BuildBoard();
            var mapper = root.AddComponent<BoardWorldMapper>(); mapper.Configure(board, root.transform, new Vector2(.6f, .4f), Vector2.zero);
            config = ScriptableObject.CreateInstance<MatchConfig>(); config.Units = DocumentedRoster.CreateAll(); config.RoundIncome = new[] { 50 };
            var match = root.AddComponent<MatchController>(); match.Configure(config, board, mapper); match.enabled = false;
            Assert.IsTrue(match.StartOnlineMatch(local, "bugaloo", new[] { "tsu" }, "popow", new[] { "tsu" }, 7117));
            var ui = uiRoot.AddComponent<LocalGameUI>();
            typeof(LocalGameUI).GetProperty("Match").SetValue(ui, match);
            typeof(LocalGameUI).GetField("art", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(ui, Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt"));
            var create = typeof(LocalGameUI).GetMethod("CreateVisual", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (var side in new[] { match.LocalSide, match.RivalSide })
            {
                UnitPresentation invoker = null;
                foreach (string id in new[] { "invoker", "dummy", "flower", "anuik", "brol-tree-summon", "toxic-barrel" })
                {
                    bool summon = id != "invoker";
                    var go = new GameObject(summon ? "Opaque summon identity" : "Invoker"); go.transform.SetParent(root.transform);
                    var actor = go.AddComponent<WhelpUnit>(); actor.Initialize(go.name, side, new UnitStats(10, 1), summon);
                    create.Invoke(ui, new object[] { actor, new OwnedUnit(new UnitDefinition { Id = id == "invoker" ? "tsu" : id, MaxHealth = 10, Damage = 1 }) });
                    var figure = actor.GetComponent<UnitPresentation>();
                    Assert.NotNull(figure.ContactShadowRenderer);
                    Assert.AreEqual(side == local ? "123978" : "731248", ColorUtility.ToHtmlStringRGB(figure.ContactShadowRenderer.color));
                    Assert.AreSame(UnitPresentation.ContactShadowSprite, figure.ContactShadowRenderer.sprite);
                    var size = Vector3.Scale(figure.ContactShadowRenderer.sprite.bounds.size, figure.ContactShadowRenderer.transform.lossyScale);
                    Assert.That(size.x, Is.EqualTo(.9f * Mathf.Abs(mapper.CellSize.x)).Within(.0001f));
                    Assert.That(size.y, Is.EqualTo(.56f * Mathf.Abs(mapper.CellSize.y)).Within(.0001f));
                    Assert.Greater(size.x, size.y, "The contact is the shared flattened ellipse.");
                    Assert.AreEqual(1, System.Array.FindAll(go.GetComponentsInChildren<SpriteRenderer>(), r => r.name == "ground-shadow").Length);
                    if (!summon) invoker = figure;
                    else Assert.AreEqual(invoker.ContactShadowRenderer.color, figure.ContactShadowRenderer.color);
                    // Floru changes the body's artwork after the generic visual is created.
                    // Reconfiguration must retain the contact before another Update runs.
                    figure.Configure(actor, mapper, null);
                    Assert.AreEqual(side == local ? "123978" : "731248", ColorUtility.ToHtmlStringRGB(figure.ContactShadowRenderer.color), id + " after reconfiguration");
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(uiRoot); Object.DestroyImmediate(root);
            if (config != null) Object.DestroyImmediate(config);
        }
    }
}
