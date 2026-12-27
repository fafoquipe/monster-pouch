#if !ERONYA_BOT_BETA
using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Tests
{
    // Shares the isolated, inactive host from the v1 lifecycle fixture.
    // No account, identity, request, startup or network is created by these tests.
    public sealed partial class PlazaUiLifecyclePlayTests
    {
        const string GroupA = "g_aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string GroupB = "g_bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        PlazaSnapshot Outside(params PlazaListing[] directory) => new PlazaSnapshot("p_self", 25, 13, "", "", 0, false,
            Array.Empty<PlazaMember>(), Array.Empty<PlazaMessage>(), Array.Empty<PlazaMember>(), directory: directory);
        PlazaSnapshot Inside(string access = "request", PlazaMember[] members = null, PlazaMember[] requests = null, string description = "Jugamos en equipo") =>
            new PlazaSnapshot("p_self", 25, 13, "ABCD234567", "La Arboleda", 2, true, members ?? new[] { self, other },
                Array.Empty<PlazaMessage>(), Array.Empty<PlazaMember>(), access, requests: requests, description: description);
        PlazaListing Listing(string access = "open", bool pending = false, string id = GroupA, int count = 2, int flag = 3) =>
            new PlazaListing(id, "La Arboleda", flag, access, count == 2 ? 300 : 3000, pending,
                Enumerable.Range(0, count).Select(i => i == 0 ? self : i == 1 ? other : new PlazaMember("p_f" + i, "Miembro " + i, "profile-neutral", 100, false, false)).ToArray(),
                "<b>Una Plaza con estilo</b>");
        static void AssertPlazaTextFits(Text text)
        {
            text.cachedTextGenerator.Populate(text.text, text.GetGenerationSettings(text.rectTransform.rect.size));
            Assert.GreaterOrEqual(text.cachedTextGenerator.characterCountVisible, text.text.Length, text.name + ": " + text.text);
        }

        static void AssertPlazaTrophy(Transform root, long value)
        {
            Assert.NotNull(root);
            var image = root.GetComponentInChildren<Image>(true);
            var expected = MonsterPouch.Local.Boards.TrophyPlatformArtwork.Trophy(MonsterPouch.Local.Boards.FactionTrophyProgress.For(value).Current);
            Assert.NotNull(expected, "The road trophy sprite must exist");
            Assert.AreSame(expected, image.sprite); Assert.IsTrue(image.preserveAspect); Assert.IsFalse(image.raycastTarget);
            Assert.AreEqual(Color.white, image.color);
            var number = root.GetComponentInChildren<Text>(true);
            Assert.AreEqual(value.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo(GameText.Spanish ? "es-ES" : "en-US")), number.text);
            Assert.AreEqual(FontStyle.Normal, number.fontStyle, "Use the native thick heading glyphs without a synthetic outline"); Assert.IsFalse(number.supportRichText);
            Assert.AreSame(Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular"), number.font);
            AssertPlazaTextFits(number);
        }

        Button Button(string name) => Named(name).GetComponent<Button>();

        [Test] public void PublicDirectoryAndDetailsUseCanonicalTotalsPortraitsAndPlainTextWithoutPrivateCode()
        {
            Render(Outside(Listing()));
            var card = Named("Plaza listing " + GroupA);
            Assert.NotNull(card);
            Assert.AreEqual(3, card.GetComponentInChildren<PlazaFlagGraphic>(true).FlagIndex);
            Assert.AreEqual(3, card.GetComponentsInChildren<PlayerAvatarGraphic>(true).Length);
            Assert.AreEqual(2, card.GetComponentsInChildren<PlayerAvatarGraphic>(true).Count(a => a.transform.parent.gameObject.activeSelf));
            AssertPlazaTrophy(card.Find("Plaza listing total"), 300);
            Assert.AreEqual("2/20", card.Find("Plaza listing capacity").GetComponent<Text>().text);
            Call("OpenPlazaListing", GroupA);
            Assert.NotNull(Named("Plaza member p_self")); Assert.NotNull(Named("Plaza member p_other"));
            var description = Named("Plaza public description").GetComponent<Text>();
            Assert.AreEqual("<b>Una Plaza con estilo</b>", description.text); Assert.IsFalse(description.supportRichText);
            AssertPlazaTrophy(Named("Plaza public total"), 300);
            Assert.AreEqual("2/20", Named("Plaza public capacity").GetComponent<Text>().text);
            Assert.IsFalse(Get<RectTransform>("plazaSheet").GetComponentsInChildren<Text>(true).Any(t => t.text.Contains("ABCD234567")));
            Assert.IsNull(Named("Plaza copy code")); Assert.IsNull(Named("Plaza accept rules"));
            Assert.IsTrue(Button("Plaza listing action").interactable);
        }

        [Test] public void PublicActionsFollowPendingModeCapacityAndBusyWithoutRebuildingDetails()
        {
            Render(Outside(Listing("request"))); Call("OpenPlazaListing", GroupA);
            var action = Button("Plaza listing action"); var scroll = Get<ScrollRect>("plazaListingScroll");
            Assert.IsTrue(action.interactable);
            Set("plazaBusy", true); Call("RefreshPlaza"); Assert.IsFalse(action.interactable);
            Set("plazaBusy", false);
            Set("plazaSnapshot", Outside(Listing("request"), Listing("request", true, GroupB))); Call("RefreshPlaza");
            Assert.IsFalse(action.interactable, "A second pending application must not be offered");
            Set("plazaSnapshot", Outside(Listing("request", true, count: 20))); Call("RefreshPlaza");
            Assert.IsTrue(action.interactable, "A pending request remains withdrawable when full");
            Set("plazaSnapshot", Outside(Listing("open", count: 20))); Call("RefreshPlaza"); Assert.IsFalse(action.interactable);
            Set("plazaSnapshot", Outside(Listing("code"))); Call("RefreshPlaza"); Assert.IsFalse(action.interactable);
            Set("plazaSnapshot", Outside(Listing("open"))); Call("RefreshPlaza"); Assert.IsTrue(action.interactable);
            Assert.AreSame(action, Button("Plaza listing action")); Assert.AreSame(scroll, Get<ScrollRect>("plazaListingScroll"));
            Set("plazaSnapshot", Outside()); Call("RefreshPlaza"); Assert.IsNull(Get<RectTransform>("plazaSheet"));
        }

        [Test] public void DirectoryUpdatesKeepFormDraftsScrollAndExistingCards()
        {
            Render(Outside(Listing()));
            var name = Get<InputField>("plazaNameInput"); var description = Get<InputField>("plazaDescriptionInput");
            var code = Get<InputField>("plazaCodeInput"); var scroll = Get<ScrollRect>("plazaEntryScroll");
            var card = Named("Plaza listing " + GroupA);
            name.text = "Mi nueva Plaza"; description.text = "Mi descripción sin enviar"; code.text = "CDEF234567";
            scroll.content.anchoredPosition = new Vector2(0, 200);
            Set("plazaSnapshot", Outside(Listing("request", true))); Call("RefreshPlaza");
            Assert.AreSame(name, Get<InputField>("plazaNameInput")); Assert.AreSame(description, Get<InputField>("plazaDescriptionInput"));
            Assert.AreSame(code, Get<InputField>("plazaCodeInput")); Assert.AreSame(scroll, Get<ScrollRect>("plazaEntryScroll"));
            Assert.AreSame(card, Named("Plaza listing " + GroupA));
            Assert.AreEqual("Mi nueva Plaza", name.text); Assert.AreEqual("Mi descripción sin enviar", description.text);
            Assert.AreEqual("CDEF234567", code.text); Assert.AreEqual(200, scroll.content.anchoredPosition.y);
            Assert.IsInstanceOf<MenuCollectionScroll>(scroll); Assert.IsFalse(scroll.horizontal);
            float oldFormTop = -Get<RectTransform>("plazaEntryForms").anchoredPosition.y;
            scroll.content.anchoredPosition = new Vector2(0, oldFormTop + 50);
            Set("plazaSnapshot", Outside(Listing(), Listing(id: GroupB))); Call("RefreshPlaza");
            float newFormTop = -Get<RectTransform>("plazaEntryForms").anchoredPosition.y;
            Assert.AreEqual(-50, newFormTop - scroll.content.anchoredPosition.y, "New directory cards must not move the open form on screen");
        }

        [Test] public void CreationKeepsOldControlsAndIndependentFlagsAndModeSelection()
        {
            Render(Outside(Listing(flag: 7)));
            var name = Get<InputField>("plazaNameInput"); var description = Get<InputField>("plazaDescriptionInput");
            name.text = "Mi Plaza"; description.text = "Descripción opcional";
            Assert.AreEqual("open", Get<string>("plazaCreateAccess")); Assert.AreEqual(120, description.characterLimit);
            Button("Plaza create mode request").onClick.Invoke(); Assert.AreEqual("request", Get<string>("plazaCreateAccess"));
            Call("OpenPlazaFlagPicker", true); Button("Plaza flag 4").onClick.Invoke();
            Assert.AreEqual(4, Get<int>("plazaCreateFlag"));
            Assert.AreEqual(7, Named("Plaza listing " + GroupA).GetComponentInChildren<PlazaFlagGraphic>(true).FlagIndex);
            Assert.AreSame(description, Get<InputField>("plazaDescriptionInput")); Assert.AreEqual("Descripción opcional", description.text);
            Call("ConfirmPlazaCreate"); Assert.NotNull(Named("Plaza confirm cost"));
            Assert.IsTrue(Get<RectTransform>("plazaSheet").GetComponentsInChildren<Text>(true).Any(t => t.text.Contains("5 Saturnkens")));
            Set("plazaSnapshot", new PlazaSnapshot("p_self", 0, 14, "", "", 0, false, Array.Empty<PlazaMember>(), Array.Empty<PlazaMessage>(), Array.Empty<PlazaMember>()));
            Call("RefreshPlaza"); Assert.IsFalse(Button("Plaza confirm cost").interactable);
        }

        [Test] public void RosterPlacesRankPortraitNameRoleAndTrophyInOrderAndRefreshesRoles()
        {
            var a=new PlazaMember("p_apply","Sol","miko",904,false,false,144);
            var chief=new PlazaMember("p_other","Luz","miko",1400,true,false);
            var veteran=new PlazaMember("p_self","Yo","miko",1300,false,false,role:"veteran");
            var deputy=new PlazaMember("p_self","Yo","miko",1300,false,false,role:"deputy");
            var normal=new PlazaMember("p_self","Yo","miko",1300,false,false);
            Render(Inside(members:new[]{chief,veteran},requests:new[]{a}));Call("OpenPlazaMembers");
            var row=Named("Plaza member p_self");
            var pos=row.Find("Plaza place badge").GetComponent<RectTransform>();
            var portrait=row.Find("Plaza profile icon").GetComponent<RectTransform>();
            var title=row.Find("Plaza member name").GetComponent<Text>();
            var detail=row.Find("Plaza member role").GetComponent<Text>();
            var score=row.Find("Plaza member total").GetComponent<RectTransform>();
            Assert.AreEqual("2",pos.GetComponentInChildren<Text>().text);
            Assert.LessOrEqual(pos.anchoredPosition.x+pos.rect.width,portrait.anchoredPosition.x);
            Assert.LessOrEqual(portrait.anchoredPosition.x+portrait.rect.width,title.rectTransform.anchoredPosition.x);
            Assert.LessOrEqual(title.rectTransform.anchoredPosition.x+title.rectTransform.rect.width,score.anchoredPosition.x);
            Assert.Less(title.color.grayscale,.40f);Assert.Less(detail.color.grayscale,.40f);
            StringAssert.Contains(GameText.Spanish?"Veterano":"Veteran",detail.text);
            StringAssert.Contains(GameText.Spanish?"Campeón":"Champion",detail.text);
            AssertPlazaTextFits(detail);
            Assert.AreNotEqual(row.GetComponent<PlazaSurfaceGraphic>().Fill,Named("Plaza member p_other").GetComponent<PlazaSurfaceGraphic>().Fill);
            Assert.IsTrue(Button("Plaza approve p_apply").interactable);
            Assert.IsTrue(Button("Plaza reject p_apply").gameObject.activeSelf);
            Assert.IsTrue(Button("Plaza reject p_apply").interactable);
            Assert.IsFalse(Button("Plaza edit access").gameObject.activeSelf);
            Set("plazaSnapshot",Inside(members:new[]{chief,deputy},requests:new[]{a}));Call("RefreshPlaza");
            Assert.AreSame(row,Named("Plaza member p_self"));
            Assert.IsTrue(Button("Plaza edit access").gameObject.activeSelf);
            Assert.IsFalse(Button("Plaza edit description").gameObject.activeSelf);
            Assert.IsTrue(Button("Plaza reject p_apply").gameObject.activeSelf);
            Assert.IsTrue(Button("Plaza reject p_apply").interactable);
            StringAssert.Contains(GameText.Spanish?"Subjefe":"Co-leader",detail.text);
            Set("plazaSnapshot",Inside(members:new[]{chief,normal}));Call("RefreshPlaza");
            Assert.IsFalse(Get<Text>("plazaRequestHeading").gameObject.activeSelf);
            StringAssert.Contains(GameText.Spanish?"Miembro":"Member",detail.text);
            Assert.IsFalse(Button("Plaza edit description").gameObject.activeSelf);
        }

        [Test] public void RequestControlsRespectCapacityAndCurrentOwnershipAndPreserveMemberScroll()
        {
            var applicant = new PlazaMember("p_apply", "Nombre de veinte WWW", "miko", 1855, false, false);
            Render(Inside(requests: new[] { applicant })); Call("OpenPlazaMembers");
            var scroll = Get<ScrollRect>("plazaMemberScroll"); var row = Named("Plaza member p_other");
            var requestRow = Named("Plaza request p_apply");
            AssertPlazaTrophy(requestRow.Find("Plaza request total"), 1855);
            AssertPlazaTrophy(Named("Plaza own total"), 300);
            Assert.AreEqual("2/20", Named("Plaza own capacity").GetComponent<Text>().text);
            Assert.AreEqual("Nombre de veinte WWW", requestRow.Find("Plaza request name").GetComponent<Text>().text);
            Assert.IsTrue(Button("Plaza approve p_apply").interactable); Assert.IsTrue(Button("Plaza reject p_apply").interactable);
            Assert.IsTrue(Button("Plaza edit access").gameObject.activeSelf); Assert.IsTrue(Button("Plaza edit description").gameObject.activeSelf);
            var full = new[] { self, other }.Concat(Enumerable.Range(2, 18).Select(i => new PlazaMember("p_f" + i, "Miembro " + i, "profile-neutral", 100, false, false))).ToArray();
            Set("plazaSnapshot", Inside(members: full, requests: new[] { applicant })); Call("RefreshPlaza");
            Assert.IsFalse(Button("Plaza approve p_apply").interactable); Assert.IsTrue(Button("Plaza reject p_apply").interactable);
            Assert.AreSame(scroll, Get<ScrollRect>("plazaMemberScroll")); Assert.AreSame(row, Named("Plaza member p_other"));
            Assert.AreEqual("20/20", Named("Plaza own capacity").GetComponent<Text>().text);
            AssertPlazaTrophy(Named("Plaza own total"), 2100);
            Set("plazaSnapshot", Inside(members: new[] { new PlazaMember("p_self", "Yo", "miko", 120, false, false), new PlazaMember("p_other", "Luz", "flo", 180, true, false) }));
            Call("RefreshPlaza");
            Assert.IsFalse(Button("Plaza edit access").gameObject.activeSelf); Assert.IsFalse(Button("Plaza edit description").gameObject.activeSelf);
            Assert.IsFalse(Get<Text>("plazaRequestHeading").gameObject.activeSelf);
            Assert.IsFalse(requestRow.gameObject.activeSelf);
        }

        [Test] public void DescriptionEditorKeepsDraftDuringErrorsAndAcknowledgesCanonicalSaveIncludingEmpty()
        {
            Render(Inside(description: "Anterior")); Call("OpenPlazaDescriptionEditor");
            var field = Get<InputField>("plazaEditDescriptionInput"); var save = Button("Plaza save description");
            Assert.AreEqual("Anterior", field.text); Assert.IsFalse(save.interactable);
            field.text = "Nuevo texto"; Assert.IsTrue(save.interactable);
            Set("plazaBusy", true); Call("RefreshPlaza"); Assert.IsFalse(save.interactable);
            Set("plazaBusy", false); Set("plazaNotice", "No se pudo guardar"); Call("RefreshPlaza");
            Assert.AreSame(field, Get<InputField>("plazaEditDescriptionInput")); Assert.AreEqual("Nuevo texto", field.text); Assert.IsTrue(save.interactable);
            Assert.AreEqual("No se pudo guardar", Named("Plaza sheet notice").GetComponent<Text>().text);
            Set("plazaSnapshot", Inside(description: "Nuevo texto")); Call("RefreshPlaza"); Assert.IsNull(Get<RectTransform>("plazaSheet"));
            Call("OpenPlazaDescriptionEditor"); Get<InputField>("plazaEditDescriptionInput").text = "";
            Assert.IsTrue(Button("Plaza save description").interactable);
            Set("plazaSnapshot", Inside(description: "")); Call("RefreshPlaza"); Assert.IsNull(Get<RectTransform>("plazaSheet"));
        }

        [Test] public void OwnerAccessEditorAndLifecycleDoNotReplaceOrReleaseChatDraftUntilLeaving()
        {
            Render(Inside()); var input = Get<InputField>("plazaMessageInput"); input.text = "Sigo escribiendo";
            Call("OpenPlazaMembers"); Call("OpenPlazaAccessEditor");
            Assert.NotNull(Named("Plaza access mode open")); Assert.NotNull(Named("Plaza access mode code")); Assert.NotNull(Named("Plaza access mode request"));
            Assert.AreSame(input, Get<InputField>("plazaMessageInput")); Assert.AreEqual("Sigo escribiendo", input.text);
            Set("plazaBusy", true); Call("RefreshPlaza"); Assert.IsFalse(Button("Plaza access mode open").interactable);
            Call("ClosePlazaSheet"); Set("plazaBusy", false); Call("OpenPlazaDescriptionEditor");
            var editor = Get<InputField>("plazaEditDescriptionInput"); var art = Get<RectTransform>("plazaRoot");
            Call("ReleaseOutgoingPlaza");
            Assert.IsTrue(art.gameObject.activeSelf); Assert.IsTrue(editor.gameObject.activeSelf);
            Assert.IsNull(Get<InputField>("plazaEditDescriptionInput")); Assert.IsNull(Get<RectTransform>("plazaDirectoryContent"));
        }

        PlazaSnapshot TitledPlaza(string title="La Arboleda",long policyRevision=7,PlazaMember[] members=null,string room="ABCD234567")=>
            new PlazaSnapshot("p_self",25,13,room,title,2,true,members??new[]{self,other},
                new[]{new PlazaMessage("m_title_history","p_self","Seguimos aquí",100)},Array.Empty<PlazaMember>(),"request",
                requests:new[]{new PlazaMember("p_apply","Sol","miko",904,false,false,144)},description:"Jugamos en equipo",
                policyRevision:policyRevision,events:new[]{new PlazaEvent("e_00000000000000000000000000000001","join","Luz","",0,99)});

        [TestCase(true)][TestCase(false)] public void TitleEditorHasLocalizedFreeControlsAndKeepsDeputyAccess(bool spanish)
        {
            var language=typeof(GameText).GetProperty("Spanish").GetSetMethod(true);bool previous=GameText.Spanish;
            try
            {
                language.Invoke(null,new object[]{spanish});
                Render(TitledPlaza());Call("OpenPlazaMembers");
                var edit=Button("Plaza edit title");
                Assert.IsTrue(edit.gameObject.activeSelf);Assert.IsTrue(edit.interactable);
                Assert.AreEqual(spanish?"CAMBIAR NOMBRE":"CHANGE NAME",edit.GetComponentInChildren<Text>(true).text);
                AssertPlazaTextFits(edit.GetComponentInChildren<Text>(true));
                var masthead=Named("Plaza own masthead").GetComponent<RectTransform>();
                var titleButton=edit.GetComponent<RectTransform>();var admission=Named("Plaza own admission").GetComponent<RectTransform>();
                Assert.LessOrEqual(-masthead.anchoredPosition.y+masthead.rect.height,-titleButton.anchoredPosition.y);
                Assert.LessOrEqual(-titleButton.anchoredPosition.y+titleButton.rect.height,-admission.anchoredPosition.y);
                edit.onClick.Invoke();
                var field=Get<InputField>("plazaEditTitleInput");
                Assert.AreEqual("La Arboleda",field.text);Assert.AreEqual(22,field.characterLimit);
                Assert.AreEqual(InputField.LineType.SingleLine,field.lineType);
                Assert.IsFalse(field.textComponent.supportRichText);
                Assert.AreEqual(spanish?"GUARDAR GRATIS":"SAVE FOR FREE",Button("Plaza save title").GetComponentInChildren<Text>(true).text);
                Assert.IsFalse(Button("Plaza save title").interactable);
                var chief=new PlazaMember("p_other","Luz","miko",1400,true,false);
                var deputy=new PlazaMember("p_self","Yo","miko",1300,false,false,role:"deputy");
                Set("plazaSnapshot",TitledPlaza(members:new[]{chief,deputy}));Call("RefreshPlaza");
                Assert.IsNull(Get<RectTransform>("plazaSheet"));
                Call("OpenPlazaTitleEditor");Assert.IsNull(Get<RectTransform>("plazaSheet"));
                Call("OpenPlazaMembers");
                Assert.IsFalse(Button("Plaza edit title").gameObject.activeSelf);
                Assert.IsTrue(Button("Plaza edit access").gameObject.activeSelf);
                Assert.IsFalse(Button("Plaza edit description").gameObject.activeSelf);
                Call("OpenPlazaAccessEditor");Assert.NotNull(Named("Plaza access mode request"));
            }
            finally{language.Invoke(null,new object[]{previous});}
        }

        [Test] public void TitleEditorPreservesDraftOnErrorsAndCanonicalRenameKeepsChatHistoryAndRequests()
        {
            Render(TitledPlaza());var chat=Get<InputField>("plazaMessageInput");chat.text="Mi mensaje pendiente";
            var chatScroll=Get<ScrollRect>("plazaChatScroll");var history=Named("Plaza message m_title_history");
            var notice=Named("Plaza event e_00000000000000000000000000000001");
            Call("OpenPlazaMembers");Button("Plaza edit title").onClick.Invoke();
            var field=Get<InputField>("plazaEditTitleInput");var save=Button("Plaza save title");
            field.text="Nueva Arboleda";Assert.IsTrue(save.interactable);
            Set("plazaBusy",true);Call("RefreshPlaza");Assert.IsFalse(save.interactable);
            Set("plazaBusy",false);Set("plazaNotice","No se pudo guardar");Call("RefreshPlaza");
            Assert.AreSame(field,Get<InputField>("plazaEditTitleInput"));Assert.AreEqual("Nueva Arboleda",field.text);
            Assert.AreEqual("No se pudo guardar",Named("Plaza sheet notice").GetComponent<Text>().text);Assert.IsTrue(save.interactable);
            Set("plazaAvailableHeight",190f);Call("LayoutPlazaAccessSheet");
            Assert.Greater(Get<ScrollRect>("plazaEditTitleScroll").content.rect.height,Get<ScrollRect>("plazaEditTitleScroll").viewport.rect.height);
            Set("plazaSnapshot",TitledPlaza("Nueva Arboleda",8));Call("RefreshPlaza");
            Assert.IsNull(Get<RectTransform>("plazaSheet"));Assert.AreEqual("Nueva Arboleda",Get<Text>("plazaHeading").text);
            Assert.AreSame(chat,Get<InputField>("plazaMessageInput"));Assert.AreEqual("Mi mensaje pendiente",chat.text);
            Assert.AreSame(chatScroll,Get<ScrollRect>("plazaChatScroll"));Assert.AreSame(history,Named("Plaza message m_title_history"));
            Assert.AreSame(notice,Named("Plaza event e_00000000000000000000000000000001"));
            Assert.AreEqual(25,Get<PlazaSnapshot>("plazaSnapshot").Balance);
            Call("OpenPlazaMembers");Assert.AreEqual("Nueva Arboleda",Named("Plaza own title").GetComponent<Text>().text);
            Assert.NotNull(Named("Plaza member p_other"));Assert.NotNull(Named("Plaza request p_apply"));
        }

        [Test] public void TitleEditorRejectsInvalidOrStaleDraftAndReleasesInputOnNavigation()
        {
            Render(TitledPlaza());Call("OpenPlazaTitleEditor");
            var field=Get<InputField>("plazaEditTitleInput");var save=Button("Plaza save title");
            foreach(var invalid in new[]{"","  ","ab","<b>Hola</b>","Con\u200bnombre"})
            {field.SetTextWithoutNotify(invalid);Call("RefreshPlazaTitleControl");Assert.IsFalse(save.interactable,invalid);}
            field.characterLimit=0;field.text=new string('W',23);Assert.IsFalse(save.interactable);
            field.text="  Nuevo equipo  ";Assert.IsTrue(save.interactable);
            Set("plazaSnapshot",TitledPlaza(policyRevision:0));Call("RefreshPlaza");Assert.IsFalse(save.interactable);
            Set("plazaSnapshot",TitledPlaza("Otro nombre",8));Call("RefreshPlaza");
            Assert.AreSame(field,Get<InputField>("plazaEditTitleInput"));Assert.IsFalse(save.interactable,"A concurrent rename must not silently overwrite the draft's original title");
            Set("plazaSnapshot",TitledPlaza(room:"BCDE234567"));Call("RefreshPlaza");Assert.IsNull(Get<RectTransform>("plazaSheet"));
            Call("OpenPlazaTitleEditor");field=Get<InputField>("plazaEditTitleInput");Assert.NotNull(field);
            Call("ReleaseOutgoingPlaza");Assert.IsNull(Get<InputField>("plazaEditTitleInput"));
            Assert.IsNull(field.onValidateInput);
        }

        [Test] public void RetitlePreparationUsesCurrentPolicyRevisionAndOnlyOwner()
        {
            var prepare=typeof(LocalGameUI).GetMethod("PreparePlazaAction",BindingFlags.Static|BindingFlags.NonPublic);
            object[] args={TitledPlaza(policyRevision:79),"retitle","",0L};
            Assert.IsNull(prepare.Invoke(null,args));Assert.AreEqual(79L,args[3]);
            foreach(var role in new[]{"deputy","veteran","member"})
            {
                var chief=new PlazaMember("p_other","Luz","miko",1400,true,false);
                var member=new PlazaMember("p_self","Yo","miko",1300,false,false,role:role);
                args=new object[]{TitledPlaza(members:new[]{chief,member}),"retitle","",0L};
                Assert.AreEqual("plaza_forbidden",prepare.Invoke(null,args));
                if(role=="deputy")
                {
                    args=new object[]{TitledPlaza(members:new[]{chief,member}),"access","open",0L};
                    Assert.IsNull(prepare.Invoke(null,args));Assert.AreEqual(7L,args[3]);
                }
            }
            args=new object[]{TitledPlaza(policyRevision:0),"retitle","",0L};Assert.AreEqual("plaza_stale",prepare.Invoke(null,args));
        }

        sealed class TitleIdentity:IOnlineMatchResolverIdentity
        {
            public string PlayerId=>"Blue";
            public Task<string> AccessTokenAsync(CancellationToken cancel){cancel.ThrowIfCancellationRequested();return Task.FromResult("fixture-token");}
        }
        sealed class TitleTransport:IOnlineAuthorityTransport
        {
            internal string Body;internal int Calls;
            public Task<OnlineAuthorityResponse> PostAsync(string url,string token,string body,int limit,CancellationToken cancel)
            {
                cancel.ThrowIfCancellationRequested();Calls++;Body=body;
                Assert.AreEqual("https://fixture.invalid/v2/match/plaza",url);
                return Task.FromResult(new OnlineAuthorityResponse{Status=200,ContentType="application/json",Body=
                    "{\"self\":\"p_self\",\"balance\":25,\"revision\":13,\"room\":\"ABCD234567\",\"title\":\"Nuevo equipo\",\"flag\":0,\"accepted\":true,"+
                    "\"members\":[{\"id\":\"p_self\",\"name\":\"Yo\",\"avatar\":\"miko\",\"trophies\":120,\"owner\":true,\"blocked\":false,\"role\":\"owner\"}],"+
                    "\"messages\":[{\"id\":\"m_history\",\"author\":\"p_self\",\"text\":\"Hola\",\"time\":100}],\"world\":[],\"access\":\"request\",\"directory\":[],"+
                    "\"requests\":[{\"id\":\"p_apply\",\"name\":\"Sol\",\"avatar\":\"miko\",\"trophies\":120,\"owner\":false,\"blocked\":false,\"ticket\":144}],"+
                    "\"description\":\"Jugamos en equipo\",\"minimum\":0,\"policyRevision\":8,\"events\":[]}"});
            }
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url,string token,CancellationToken cancel)=>throw new AssertionException("No sockets");
        }
        static OnlineCanonicalProfileClient TitleClient(TitleTransport transport)
        {
            var units=new[]{new OnlineCanonicalUnit("miko",true,Array.Empty<string>())}.Concat(
                Enumerable.Range(0,43).Select(i=>new OnlineCanonicalUnit("unit"+i,false,Array.Empty<string>())));
            return new OnlineCanonicalProfileClient("https://fixture.invalid",new TitleIdentity(),new OnlineCanonicalCatalogue(new string('a',64),units),transport);
        }

        [Test] public async Task RetitleSerializesFullProtocolAndReadsCanonicalStateWithoutWalletWrites()
        {
            var transport=new TitleTransport();using(var client=TitleClient(transport))
            {
                var snapshot=await client.PlazaV2Async("retitle",new string('a',32),"ABCD234567","Yo","miko","Nuevo equipo","",0,7);
                Assert.AreEqual("{\"action\":\"retitle\",\"requestId\":\""+new string('a',32)+"\",\"room\":\"ABCD234567\",\"name\":\"Yo\",\"avatar\":\"miko\",\"text\":\"Nuevo equipo\",\"target\":\"\",\"flag\":0,\"revision\":7,\"directory\":true,\"roles\":true,\"settings\":true,\"events\":true}",transport.Body);
                Assert.AreEqual("Nuevo equipo",snapshot.Title);Assert.AreEqual(25,snapshot.Balance);Assert.AreEqual(8,snapshot.PolicyRevision);
                Assert.AreEqual("m_history",snapshot.Messages.Single().Id);Assert.AreEqual("p_apply",snapshot.Requests.Single().Id);
                Assert.AreEqual("Jugamos en equipo",snapshot.Description);Assert.IsNull(client.Last);
            }
        }

        [Test] public void RetitleRejectsInvalidContractBeforeTransportAndLegacyProtocol()
        {
            var transport=new TitleTransport();using(var client=TitleClient(transport))
            {
                Action<string,string,int,long,string,string> invalid=(room,text,flag,revision,target,description)=>
                    Assert.Throws<ArgumentException>(()=>client.PlazaV2Async("retitle",new string('a',32),room,"Yo","miko",text,target,flag,revision,description:description));
                invalid("","Nuevo equipo",0,7,"","");invalid("ABCD234567","ab",0,7,"","");
                invalid("ABCD234567",new string('W',23),0,7,"","");invalid("ABCD234567","<b>Hola</b>",0,7,"","");
                invalid("ABCD234567","Nuevo equipo",1,7,"","");invalid("ABCD234567","Nuevo equipo",0,0,"","");
                invalid("ABCD234567","Nuevo equipo",0,7,"p_other","");invalid("ABCD234567","Nuevo equipo",0,7,"","Otra descripción");
                Assert.Throws<ArgumentException>(()=>client.PlazaAsync("retitle",new string('a',32),"ABCD234567","Yo","miko","Nuevo equipo","",0,7));
                Assert.AreEqual(0,transport.Calls);
            }
        }

        [TestCase(true)] [TestCase(false)] public void LocalizedControlsAndLongPlainNamesRemainInsideSeparateScrollableRegions(bool spanish)
        {
            var language = typeof(GameText).GetProperty("Spanish").GetSetMethod(true);
            bool previous = GameText.Spanish;
            try
            {
                // Change only the in-memory language, never PlayerPrefs or a real profile.
                language.Invoke(null, new object[] { spanish });
                var wide = new PlazaMember("p_wide", new string('W', 20), "miko", 123456, true, false);
                var literal = new PlazaMember("p_literal", "PARTIDA", "profile-neutral", 123, false, false);
                var roster = new[] { wide, literal }.Concat(Enumerable.Range(2, 18).Select(i => new PlazaMember("p_long" + i, "Integrante " + i, "profile-neutral", 10, false, false))).ToArray();
                var listing = new PlazaListing(GroupA, new string('W', 22), 8, "open", 123759, false, roster, new string('W', 120));
                Render(Outside(listing));
                Assert.AreEqual(spanish ? "CREAR PLAZA" : "CREATE PLAZA", Button("Plaza browse create").GetComponentInChildren<Text>(true).text);
                var root = Get<RectTransform>("plazaRoot");
                Assert.GreaterOrEqual(root.anchoredPosition.x, 0); Assert.LessOrEqual(root.anchoredPosition.x + root.rect.width, page.rect.width);
                var heading = Get<Text>("plazaHeading").rectTransform; var members = Named("Plaza members").GetComponent<RectTransform>();
                Assert.LessOrEqual(heading.anchoredPosition.x + heading.rect.width, members.anchoredPosition.x);
                var name = Get<InputField>("plazaNameInput").GetComponent<RectTransform>(); var flag = Named("Plaza creation flag").GetComponent<RectTransform>();
                Assert.LessOrEqual(name.anchoredPosition.x + name.rect.width, flag.anchoredPosition.x);
                Call("OpenPlazaListing", GroupA);
                var publicTitle = Named("Plaza public title").GetComponent<Text>();
                Assert.IsTrue(publicTitle.resizeTextForBestFit); Assert.AreEqual(new string('W', 22), publicTitle.text);
                var description = Named("Plaza public description").GetComponent<Text>();
                Assert.GreaterOrEqual(description.rectTransform.rect.height + .1f, description.preferredHeight);
                var row = Named("Plaza member p_wide").GetComponent<RectTransform>();
                Assert.GreaterOrEqual(-row.anchoredPosition.y, -description.rectTransform.anchoredPosition.y + description.rectTransform.rect.height);
                var memberName = Named("Plaza member p_literal").GetComponentsInChildren<Text>(true).First(t => t.text == "PARTIDA");
                Assert.IsFalse(memberName.supportRichText);
                foreach (var member in roster)
                {
                    var memberRow = Named("Plaza member " + member.Id);
                    var title = memberRow.Find("Plaza member name").GetComponent<Text>();
                    Assert.AreEqual(member.Name, title.text);
                    Assert.AreSame(Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular"), title.font);
                    Assert.GreaterOrEqual(title.resizeTextMinSize, 20);
                    AssertPlazaTextFits(title);
                    AssertPlazaTrophy(memberRow.Find("Plaza member total"), member.Trophies);
                    var role = memberRow.Find("Plaza member role").GetComponent<RectTransform>();
                    Assert.LessOrEqual(-title.rectTransform.anchoredPosition.y + title.rectTransform.rect.height, -role.anchoredPosition.y);
                    var metric = memberRow.Find("Plaza member total").GetComponent<RectTransform>();
                    Assert.LessOrEqual(role.anchoredPosition.x + role.rect.width, metric.anchoredPosition.x);
                    Assert.LessOrEqual(-role.anchoredPosition.y + role.rect.height, memberRow.GetComponent<RectTransform>().rect.height);
                }
                var rows = roster.Select(m => Named("Plaza member " + m.Id).GetComponent<RectTransform>()).ToArray();
                Assert.AreEqual(20, rows.Length);
                for (int i = 1; i < rows.Length; i++)
                    Assert.LessOrEqual(-rows[i - 1].anchoredPosition.y + rows[i - 1].rect.height, -rows[i].anchoredPosition.y);
                AssertPlazaTrophy(Named("Plaza public total"), 123759);
                Assert.AreEqual("20/20", Named("Plaza public capacity").GetComponent<Text>().text);
                var scroll = Get<ScrollRect>("plazaListingScroll");
                Assert.IsFalse(scroll.horizontal); Assert.IsTrue(scroll.vertical); Assert.Greater(scroll.content.rect.height, scroll.viewport.rect.height);
                var action = Button("Plaza listing action").GetComponent<RectTransform>(); var viewport = scroll.GetComponent<RectTransform>();
                Assert.LessOrEqual(-viewport.anchoredPosition.y + viewport.rect.height, -action.anchoredPosition.y);
            }
            finally { language.Invoke(null, new object[] { previous }); }
        }
    }
}
#endif
