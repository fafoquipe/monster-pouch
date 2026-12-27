using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Reuses the existing isolated account/scene fixture without modifying its suite.
public sealed partial class AbilitySummaryCardsPlayTests
{
    [UnityTest] public IEnumerator MatchLocksFollowExistingPurchaseEligibilityAndAcquiredState()
    {
        Assert.IsTrue(ui.Match.StartMatch("alveyr",new[]{"palista"},10429));
        var owned=ui.Match.Player.Monster;
        var show=typeof(LocalGameUI).GetMethod("ShowAbilityCard",BindingFlags.Instance|BindingFlags.NonPublic);
        show.Invoke(ui,new object[]{owned,false,false,0,null});yield return null;
        var sheet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Unit sheet");
#if !ERONYA_BOT_BETA
        Assert.IsFalse(sheet.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="Character role emblem"));
#endif
        void AssertLocks()
        {
            foreach(var visual in sheet.GetComponentsInChildren<MatchAbilityLock>())
            {
                int index=int.Parse(visual.name.Substring("ability-".Length));
                bool can=ui.Match.CanPurchaseAbility(owned,index,out _);
                visual.Refresh();
                Assert.AreEqual(!owned.Tricks[index]&&!can,visual.transform.Find("Match ability lock").gameObject.activeSelf);
                Assert.AreEqual(can,ui.Match.CanPurchaseAbility(owned,index,out _),"A visual refresh cannot change eligibility.");
            }
        }
        AssertLocks();
        ui.Match.Ready();yield return null;Assert.AreEqual(MatchPhase.Combat,ui.Match.Phase);
        AssertLocks();
        owned.Tricks[0]=true;AssertLocks();
        var acquired=sheet.GetComponentsInChildren<MatchAbilityLock>().Single(v=>v.name=="ability-0");
        Assert.IsFalse(acquired.transform.Find("Match ability lock").gameObject.activeSelf);
    }
    [UnityTest] public IEnumerator MatchSummaryUsesBriefCopyAndEnemyHasLocksWithoutPurchaseControls()
    {
        Assert.IsTrue(ui.Match.StartMatch("alveyr",new[]{"palista"},10429));
        var owned=ui.Match.Player.Monster;
        var show=typeof(LocalGameUI).GetMethod("ShowAbilityCard",BindingFlags.Instance|BindingFlags.NonPublic);
        show.Invoke(ui,new object[]{owned,true,false,0,null});yield return null;
        var sheet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Unit sheet");
#if !ERONYA_BOT_BETA
        Assert.IsFalse(sheet.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="Character role emblem"));
#endif
        Assert.IsFalse(sheet.GetComponentsInChildren<Button>(true).Single(b=>b.name=="ability-upgrade").gameObject.activeSelf);
        Assert.IsTrue(sheet.GetComponentsInChildren<MatchAbilityLock>().All(l=>l.transform.Find("Match ability lock").gameObject.activeSelf));
        foreach(bool es in new[]{true,false})
        {
            GameText.SetLanguage(es);
            show.Invoke(ui,new object[]{owned,true,false,0,null});yield return null;
            sheet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Unit sheet");
            string text=sheet.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Description viewport").GetComponentInChildren<Text>().text;
            Assert.AreEqual(MatchAbilitySummaries.Content(owned.Definition.Tricks[0],owned.Definition,es).Plain,PlayerDescriptionFormatter.WithoutMarkup(text));
            Assert.IsFalse(PlayerDescriptionFormatter.WithoutMarkup(text).Any(char.IsDigit));
        }
    }
    [UnityTest] public IEnumerator MatchGlyphRowsTrackActorChangesAndLanguageWithoutAdvancingCombat()
    {
        Assert.IsTrue(ui.Match.StartMatch("alveyr",new[]{"palista"},10429));
        ui.Match.Ready();yield return null;yield return null;
        Assert.AreEqual(MatchPhase.Combat,ui.Match.Phase);
        var owned=ui.Match.Player.Monster;var actor=ui.Match.Actors[owned];var simulation=ui.Match.Simulation;
        ui.ShowInspection(owned,false);yield return null;
        var view=ui.CanvasRoot.GetComponentInChildren<MatchInspectionStats>();Assert.IsNotNull(view);
        var glyphs=view.GetComponentsInChildren<LobbyPictogram>();
        foreach(string name in new[]{"Health","Damage","AttackSpeed"})Assert.IsTrue(glyphs.Any(g=>g.name==name),name);
        string Values()=>string.Join("|",view.GetComponentsInChildren<Text>().Where(t=>t.transform.parent.name.StartsWith("Match stat ")).Select(t=>t.text));
        string before=Values();float elapsed=simulation.Elapsed;
        var clock=((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(simulation)).Cast<object>()
            .Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==actor);
        actor.ApplyDamage(7);actor.AddEnergy(3);
        clock.GetType().GetField("DamageBonus").SetValue(clock,3);
        clock.GetType().GetField("SpeedBonus").SetValue(clock,.25f);
        view.Refresh();Assert.AreNotEqual(before,Values());
        var expected=MatchInspectionValues.Read(ui.Match,owned);
        foreach(string value in new[]{expected.Health,expected.Damage,expected.AttackSpeed,expected.Energy})
            Assert.IsTrue(view.GetComponentsInChildren<Text>().Any(t=>t.text==value),value);
        GameText.SetLanguage(false);view.Refresh();Assert.IsTrue(view.GetComponentsInChildren<Text>().Any(t=>t.text=="Health"));
        Assert.AreEqual(elapsed,simulation.Elapsed);
        var other=ui.Match.Actors.First(p=>p.Key!=owned);
        var otherValues=MatchInspectionValues.Read(ui.Match,other.Key);
        Assert.AreEqual(other.Value.PreciseHealth.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture),otherValues.Health.Split('/')[0]);
        Assert.AreEqual(expected.Health,MatchInspectionValues.Read(ui.Match,owned).Health,"Other actors must not pollute the inspected actor.");
        var snapshot=new OwnedUnit(owned.Definition);
        var privateView=MatchInspectionValues.Read(ui.Match,snapshot);
        Assert.AreNotEqual(expected.Health,privateView.Health,"A snapshot with the same ID must not bind to the current live actor.");
    }
}
