using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Public discovery is read-only. Only explicit buttons call PlazaAct.
    public sealed partial class LocalGameUI
    {
        RectTransform plazaDirectoryContent, plazaEntryForms, plazaMembersInfo, plazaListingInfo;
        Text plazaDirectoryEmpty, plazaOwnDescription, plazaOwnSummary, plazaPublicDescription, plazaPublicSummary, plazaPublicTitle;
        Text plazaDescriptionCount, plazaRequestHeading, plazaSheetLiveNotice;
        InputField plazaDescriptionInput, plazaEditDescriptionInput, plazaEditTitleInput;
        Button plazaEditAccessButton, plazaEditDescriptionButton, plazaSaveDescriptionButton;
        Button plazaEditTitleButton, plazaSaveTitleButton;
        Button plazaListingActionButton, plazaConfirmCreateButton;
        Text plazaListingActionLabel;
        ScrollRect plazaListingScroll, plazaEditDescriptionScroll, plazaEditTitleScroll;
        RectTransform plazaListingContent;
        readonly Dictionary<string, PlazaDirectoryRow> plazaDirectoryRows = new Dictionary<string, PlazaDirectoryRow>(StringComparer.Ordinal);
        readonly Dictionary<string, PlazaRequestRow> plazaRequestRows = new Dictionary<string, PlazaRequestRow>(StringComparer.Ordinal);
        readonly Dictionary<string, Button> plazaCreateModes = new Dictionary<string, Button>(StringComparer.Ordinal);
        readonly Dictionary<string, Button> plazaAccessModes = new Dictionary<string, Button>(StringComparer.Ordinal);
        string plazaCreateAccess = "open", plazaPublicId;
        string plazaDescriptionEditRoom, plazaDescriptionOriginal;
        string plazaTitleEditRoom, plazaTitleOriginal;

        sealed class PlazaDirectoryRow
        {
            public RectTransform Root;
            public Text Title, Summary, Mode, Total;
            public PlazaFlagGraphic Flag;
            public Button Button;
            public PlazaListing Listing;
            public readonly PlayerAvatarGraphic[] Avatars = new PlayerAvatarGraphic[3];
            public readonly string[] AvatarIds = new string[3];
        }
        sealed class PlazaRequestRow
        {
            public RectTransform Root;
            public Text Name, Detail, Total;
            public PlayerAvatarGraphic Avatar;
            public string AvatarId;
            public PlazaMember Member;
            public Button Approve, Reject;
        }

        Text plazaOwnTotal, plazaOwnCapacity, plazaPublicTotal, plazaPublicCapacity;
        Text plazaInvitation;
        Button plazaCopyInvitation;
        // Use the same heading face as the lobby (Lilita One).
        Font HeadingFont => headingFont ?? font;

        Text PlazaIdentity(Transform parent, string name, Rect bounds)
        {
            var label = PlazaLabel(parent, "", bounds, 28, PlazaInk, true, TextAnchor.MiddleLeft);
            label.name = name; label.font = HeadingFont;
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 20; label.resizeTextMaxSize = 28;
            label.lineSpacing = 1; label.horizontalOverflow = HorizontalWrapMode.Wrap;
            return label;
        }

        Text PlazaTrophyTotal(Transform parent, string name, Rect bounds, Color tint)
        {
            var root = Panel(parent, name, bounds, Color.clear, false);
            var art = Panel(root, "Plaza trophy artwork", new Rect(0, 0, 34, bounds.height), Color.clear, false).gameObject.AddComponent<Image>();
            art.preserveAspect = true; art.raycastTarget = false;
            var number = PlazaLabel(root, "", new Rect(40, 0, bounds.width - 40, bounds.height), 23, tint, true, TextAnchor.MiddleLeft);
            number.name = "Plaza trophy number"; // The Lilita heading already has a heavy stroke. Synthetic bold closes the counters on small phones.
            number.font = HeadingFont; number.fontStyle = FontStyle.Normal;
            number.resizeTextForBestFit = true; number.resizeTextMinSize = 12; number.resizeTextMaxSize = 23;
            number.horizontalOverflow = HorizontalWrapMode.Wrap; number.lineSpacing = 1;
            return number;
        }

        void SetPlazaTrophyTotal(Text number, long value)
        {
            number.text = PlazaNumber(value);
            var art = number.transform.parent.GetComponentInChildren<Image>(true);
            art.sprite = Boards.TrophyPlatformArtwork.Trophy(Boards.FactionTrophyProgress.For(value).Current);
            art.color = art.sprite == null ? Color.clear : Color.white;
        }

        string PlazaNumber(long value) => value.ToString("N0", GameText.Spanish ? CultureInfo.GetCultureInfo("es-ES") : CultureInfo.GetCultureInfo("en-US"));
        string PlazaAccessLabel(string mode) => mode == "open" ? PlazaText("ENTRADA LIBRE", "OPEN ENTRY") : mode == "request" ? PlazaText("POR SOLICITUD", "BY REQUEST") : PlazaText("CON CÓDIGO", "BY CODE");
        PlazaListing PlazaCurrentListing => plazaSnapshot?.Directory.FirstOrDefault(g => g.Id == plazaPublicId);
        bool PlazaHasPending => plazaSnapshot != null && plazaSnapshot.Directory.Any(g => g.Pending);

        void BuildPlazaDirectoryEntry()
        {
            plazaEntryScroll = PlazaScroll(plazaBody, "Plaza entry scroll", new Rect(0, 0, 520, 400), out plazaDirectoryContent, true);
            PlazaLabel(plazaDirectoryContent, PlazaText("ENCUENTRA TU PLAZA", "FIND YOUR PLAZA"), new Rect(24, 14, 472, 38), 27, LobbyGold, true, TextAnchor.MiddleCenter);
            PlazaLabel(plazaDirectoryContent, PlazaText("Un lugar para conversar y compartir Eronya.\nExplora sus integrantes antes de entrar.", "A place to chat and share Eronya.\nMeet its members before joining."), new Rect(28, 62, 464, 64), 19, LobbyPaper, false, TextAnchor.MiddleCenter);
            PlazaButton(plazaDirectoryContent, "Plaza browse create", PlazaText("CREAR PLAZA", "CREATE PLAZA"), new Rect(24, 142, 232, 54), () => ScrollToPlazaEntryForm(0), false, 20);
            PlazaButton(plazaDirectoryContent, "Plaza browse code", PlazaText("TENGO CÓDIGO", "I HAVE A CODE"), new Rect(264, 142, 232, 54), () => ScrollToPlazaEntryForm(618), false, 20);
            plazaDirectoryEmpty = PlazaLabel(plazaDirectoryContent, "", new Rect(30, 224, 460, 70), 19, PlazaMint, false, TextAnchor.MiddleCenter);
            plazaDirectoryEmpty.name = "Plaza directory empty";
            plazaEntryForms = Panel(plazaDirectoryContent, "Plaza entry forms", new Rect(0, 228, 520, 812), Color.clear, false);
            PlazaPlate(plazaEntryForms, "Plaza create panel", new Rect(14, 0, 492, 598), new Color32(23, 79, 108, 255), 18);
            PlazaLabel(plazaEntryForms, PlazaText("CREA UN NUEVO ENCUENTRO", "CREATE A NEW MEETING PLACE"), new Rect(28, 16, 464, 34), 23, LobbyGold, true, TextAnchor.MiddleCenter);
            PlazaLabel(plazaEntryForms, PlazaText("NOMBRE DE LA PLAZA", "PLAZA NAME"), new Rect(28, 66, 464, 27), 17, LobbyPaper, true);
            plazaNameInput = PlazaInput(plazaEntryForms, "Plaza name input", new Rect(28, 100, 362, 60), PlazaText("De 3 a 22 caracteres", "3 to 22 characters"), 22);
            var flag = LobbyButton(plazaEntryForms, "Plaza creation flag", new Rect(402, 94, 90, 74), () => OpenPlazaFlagPicker(true));
            Panel(flag, "Plaza creation emblem", new Rect(13, 0, 64, 64), Color.clear, false).gameObject.AddComponent<PlazaFlagGraphic>().Configure(plazaCreateFlag);
            PlazaLabel(plazaEntryForms, PlazaText("DESCRIPCIÓN · OPCIONAL", "DESCRIPTION · OPTIONAL"), new Rect(28, 182, 464, 26), 17, LobbyPaper, true);
            plazaDescriptionInput = PlazaDescriptionField(plazaEntryForms, "Plaza description input", new Rect(28, 216, 464, 100));
            plazaDescriptionCount = PlazaLabel(plazaEntryForms, "0/120", new Rect(340, 319, 150, 20), 12, PlazaMint, false, TextAnchor.MiddleRight);
            PlazaLabel(plazaEntryForms, PlazaText("CÓMO SE ENTRA", "HOW TO JOIN"), new Rect(28, 354, 464, 27), 17, LobbyPaper, true);
            BuildPlazaModeButtons(plazaEntryForms, 390, 28, 464, "Plaza create mode ", plazaCreateModes, mode => { plazaCreateAccess = mode; RefreshPlazaEntryControls(); });
            plazaCreateButton = PlazaButton(plazaEntryForms, "Plaza create", PlazaText("CREAR · 5 SATURNKENS", "CREATE · 5 SATURNKENS"), new Rect(28, 476, 464, 62), ConfirmPlazaCreate, true, 23);
            plazaCreateHint = PlazaLabel(plazaEntryForms, "", new Rect(28, 549, 464, 34), 15, LobbyPaper, false, TextAnchor.MiddleCenter);
            PlazaPlate(plazaEntryForms, "Plaza code panel", new Rect(14, 618, 492, 174), new Color32(23, 79, 108, 255), 18);
            PlazaLabel(plazaEntryForms, PlazaText("¿TIENES UNA INVITACIÓN CON CÓDIGO?", "HAVE A CODE INVITATION?"), new Rect(28, 634, 464, 34), 20, LobbyGold, true);
            plazaCodeInput = PlazaInput(plazaEntryForms, "Plaza code input", new Rect(28, 690, 288, 62), PlazaText("CÓDIGO DE 10 CARACTERES", "10 CHARACTER CODE"), 10);
            plazaCodeInput.keyboardType = TouchScreenKeyboardType.ASCIICapable;
            plazaCodeInput.onValidateInput = (text, index, c) => { c = char.ToUpperInvariant(c); return c >= 'A' && c <= 'Z' || c >= '2' && c <= '9' ? c : '\0'; };
            plazaJoinButton = PlazaButton(plazaEntryForms, "Plaza join", PlazaText("UNIRME", "JOIN"), new Rect(328, 690, 164, 62), () => { if (!plazaBusy && plazaSnapshot != null && plazaCodeInput.text.Length == 10) PlazaAct("join", plazaCodeInput.text); }, true, 21);
            plazaNameInput.onValueChanged.AddListener(_ => RefreshPlazaEntryControls());
            plazaCodeInput.onValueChanged.AddListener(_ => RefreshPlazaEntryControls());
            plazaDescriptionInput.onValueChanged.AddListener(_ => RefreshPlazaEntryControls());
            SyncPlazaDirectory();
        }

        InputField PlazaDescriptionField(Transform parent, string name, Rect bounds)
        {
            var field = PlazaInput(parent, name, bounds, PlazaText("Cuéntanos cómo es tu Plaza…", "Tell us about your Plaza…"), 120);
            field.lineType = InputField.LineType.MultiLineSubmit;
            field.textComponent.alignment = TextAnchor.UpperLeft;
            ((Text)field.placeholder).alignment = TextAnchor.UpperLeft;
            field.onValidateInput = (text, index, c) => char.IsControl(c) || c == '<' || c == '>' ? '\0' : c;
            return field;
        }

        void ScrollToPlazaEntryForm(float section)
        {
            if (plazaEntryScroll == null || plazaEntryForms == null) return;
            plazaEntryScroll.StopMovement();
            float offset = -plazaEntryForms.anchoredPosition.y + section;
            float limit = Mathf.Max(0, plazaDirectoryContent.rect.height - plazaEntryScroll.viewport.rect.height);
            plazaDirectoryContent.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, limit));
        }

        void BuildPlazaModeButtons(Transform parent, float top, float left, float width, string prefix, Dictionary<string, Button> buttons, Action<string> choose)
        {
            var modes = new[] { "open", "code", "request" };
            float cell = (width - 16) / 3;
            for (int i = 0; i < modes.Length; i++)
            {
                string mode = modes[i];
                var button = PlazaButton(parent, prefix + mode, PlazaAccessLabel(mode), new Rect(left + i * (cell + 8), top, cell, 64), () => { if (!plazaBusy) choose(mode); }, false, 16);
                buttons.Add(mode, button);
            }
        }

        void RefreshPlazaModeButtons(Dictionary<string, Button> buttons, string selected, bool enabled)
        {
            foreach (var pair in buttons)
            {
                if (pair.Value == null) continue;
                pair.Value.interactable = enabled;
                var modeFace = pair.Value.GetComponent<LobbyControlFace>();
                modeFace.Fill = pair.Key == selected ? PlazaMint : new Color32(40, 87, 115, 255);
                modeFace.SetVerticesDirty();
                var label = pair.Value.GetComponentInChildren<Text>(true);
                label.color = pair.Key == selected ? PlazaInk : LobbyPaper;
            }
        }

        void RefreshPlazaDirectoryControls()
        {
            if (plazaCreateButton != null) plazaCreateButton.interactable = !plazaBusy && plazaSnapshot != null && plazaSnapshot.Balance >= 5 && plazaNameInput.text.Trim().Length >= 3;
            if (plazaJoinButton != null) plazaJoinButton.interactable = !plazaBusy && plazaSnapshot != null && plazaCodeInput.text.Length == 10;
            if (plazaCreateHint != null) plazaCreateHint.text = plazaSnapshot == null ? PlazaText("Cargando tu Plaza…", "Loading your Plaza…") : plazaSnapshot.Balance < 5 ? PlazaText("Necesitas 5 Saturnkens para crearla.", "You need 5 Saturnkens to create it.") : PlazaText("El importe se confirma antes de crearla.", "You confirm the cost before creating it.");
            if (plazaDescriptionCount != null) plazaDescriptionCount.text = plazaDescriptionInput.text.Length + "/120";
            RefreshPlazaModeButtons(plazaCreateModes, plazaCreateAccess, !plazaBusy);
        }

        void ConfirmPlazaDirectoryCreate()
        {
            if (plazaBusy || plazaSnapshot == null || plazaSnapshot.Balance < 5 || plazaNameInput == null) return;
            string title = plazaNameInput.text.Trim(), description = plazaDescriptionInput.text.Trim(), access = plazaCreateAccess;
            int flag = plazaCreateFlag;
            if (title.Length < 3 || title.Length > 22 || description.Length > 120) return;
            OpenPlazaSheet("create", PlazaText("CREAR PLAZA", "CREATE PLAZA"), 410);
            var scroll = PlazaScroll(plazaSheetCard, "Plaza create confirmation scroll", new Rect(16, 82, 424, plazaSheetCard.rect.height - 98), out var content);
            PlazaLabel(content, "«" + title + "»", new Rect(10, 4, 404, 54), 26, LobbyGold, true, TextAnchor.MiddleCenter);
            PlazaLabel(content, PlazaAccessLabel(access), new Rect(12, 66, 400, 30), 19, PlazaMint, true, TextAnchor.MiddleCenter);
            PlazaLabel(content, PlazaText("Crear esta Plaza cuesta 5 Saturnkens.\nSe descontarán de tu saldo al confirmar.", "Creating this Plaza costs 5 Saturnkens.\nThey will be deducted when you confirm."), new Rect(12, 114, 400, 84), 20, LobbyPaper, false, TextAnchor.MiddleCenter);
            var confirm = PlazaButton(content, "Plaza confirm cost", PlazaText("PAGAR 5 Y CREAR", "PAY 5 AND CREATE"), new Rect(8, 220, 408, 65), () =>
            {
                if (plazaBusy || plazaSnapshot == null || !string.IsNullOrEmpty(plazaSnapshot.Room) || plazaSnapshot.Balance < 5) return;
                ClosePlazaSheet(); PlazaAct("create", title, target: access, flag: flag, description: description);
            }, true, 23);
            content.sizeDelta = new Vector2(424, 303);
            plazaConfirmCreateButton = confirm;
            plazaMutationButtons.Add(confirm);
        }

        void SyncPlazaDirectory()
        {
            if (plazaDirectoryContent == null || plazaInRoom) return;
            var listings = plazaSnapshot?.Directory ?? Array.Empty<PlazaListing>();
            var keep = new HashSet<string>(listings.Select(g => g.Id), StringComparer.Ordinal);
            foreach (string id in plazaDirectoryRows.Keys.Where(id => !keep.Contains(id)).ToArray())
            { var root = plazaDirectoryRows[id].Root; root.gameObject.SetActive(false); Destroy(root.gameObject); plazaDirectoryRows.Remove(id); }
            float oldFormTop = -plazaEntryForms.anchoredPosition.y;
            float oldOffset = plazaDirectoryContent.anchoredPosition.y;
            float top = 216;
            plazaDirectoryEmpty.gameObject.SetActive(listings.Length == 0);
            plazaDirectoryEmpty.text = plazaSnapshot == null ? PlazaText("Buscando puntos de encuentro…", "Finding meeting places…") : PlazaText("Aún no hay Plazas disponibles.\n¡La tuya puede ser la primera!", "No Plazas are available yet.\nYours could be the first!");
            foreach (var listing in listings)
            {
                if (!plazaDirectoryRows.TryGetValue(listing.Id, out var row))
                {
                    row = new PlazaDirectoryRow();
                    row.Root = PlazaPlate(plazaDirectoryContent, "Plaza listing " + listing.Id, new Rect(18, top, 484, 188), PlazaCream, 17);
                    row.Flag = Panel(row.Root, "Plaza listing flag", new Rect(8, 8, 82, 82), Color.clear, false).gameObject.AddComponent<PlazaFlagGraphic>();
                    row.Title = PlazaIdentity(row.Root, "Plaza listing title", new Rect(100, 8, 368, 60));
                    row.Total = PlazaTrophyTotal(row.Root, "Plaza listing total", new Rect(100, 76, 230, 34), PlazaInk);
                    row.Summary = PlazaLabel(row.Root, "", new Rect(346, 76, 122, 34), 19, new Color32(66, 96, 117, 255), true, TextAnchor.MiddleRight);
                    row.Summary.name = "Plaza listing capacity";
                    row.Mode = PlazaLabel(row.Root, "", new Rect(12, 134, 256, 40), 16, new Color32(14, 104, 84, 255), true);
                    for (int i = 0; i < 3; i++) row.Avatars[i] = PlazaAvatar(row.Root, LobbyAvatarSelection.DefaultId, new Rect(290 + i * 54, 126, 48, 48));
                    row.Button = row.Root.gameObject.AddComponent<Button>(); row.Button.transition = Selectable.Transition.None;
                    var captured = row; row.Button.onClick.AddListener(() => OpenPlazaListing(captured.Listing.Id));
                    plazaDirectoryRows.Add(listing.Id, row);
                }
                row.Listing = listing; row.Flag.Configure(listing.Flag); row.Title.text = listing.Title;
                var members = listing.Members;
                SetPlazaTrophyTotal(row.Total, listing.Total);
                row.Summary.text = members.Length + "/20";
                row.Mode.text = listing.Pending ? PlazaText("SOLICITUD PENDIENTE ›", "REQUEST PENDING ›") : PlazaAccessLabel(listing.Access) + " ›";
                for (int i = 0; i < 3; i++)
                {
                    row.Avatars[i].transform.parent.gameObject.SetActive(i < members.Length);
                    if (i < members.Length && row.AvatarIds[i] != members[i].Avatar) { ConfigurePlazaPortrait(row.Avatars[i], members[i].Avatar); row.AvatarIds[i] = members[i].Avatar; }
                }
                SetRect(row.Root, new Rect(18, top, 484, 188)); top += 202;
            }
            if (listings.Length == 0) top = 306;
            SetRect(plazaEntryForms, new Rect(0, top + 10, 520, 812));
            plazaDirectoryContent.sizeDelta = new Vector2(520, top + 842);
            // If the directory changes above an open form, keep that form at its old screen position.
            if (oldOffset >= oldFormTop && oldFormTop != top + 10)
                plazaDirectoryContent.anchoredPosition = new Vector2(0, Mathf.Max(0, oldOffset + top + 10 - oldFormTop));
        }

        RectTransform plazaMasthead, plazaAdmissionStrip, plazaRosterStrip;
        Text plazaThreshold;
        Text plazaOwnTitle;
        PlazaFlagGraphic plazaRosterFlag;
        Button plazaRosterLeave;

        // The public card and the owner's view share the same layout and portraits.
        void BuildPlazaMasthead(RectTransform info, bool mine)
        {
            string prefix = mine ? "Plaza own " : "Plaza public ";
            plazaMasthead = PlazaPlate(info, prefix+"masthead", new Rect(0,0,428,160), new Color32(239,247,240,255), 14);
            var flag = Panel(plazaMasthead,prefix+"flag",new Rect(14,2,104,104),Color.clear,false);
            plazaRosterFlag = flag.gameObject.AddComponent<PlazaFlagGraphic>();
            plazaRosterFlag.raycastTarget = false;
            PlazaPlate(plazaMasthead, prefix+"score plate",new Rect(4,109,124,42),new Color32(196,222,227,255),12).GetComponent<PlazaSurfaceGraphic>().raycastTarget=false;
            var total = PlazaTrophyTotal(plazaMasthead,prefix+"total",new Rect(9,111,115,38),PlazaInk);
            var title = PlazaIdentity(plazaMasthead,prefix+"title",new Rect(135,5,285,57));
            title.alignment=TextAnchor.MiddleCenter;
            var description = PlazaLabel(plazaMasthead,"",new Rect(136,64,283,80),18,new Color32(48,76,95,255),false,TextAnchor.UpperCenter);
            description.name=prefix+"description";
            plazaAdmissionStrip=PlazaPlate(info,prefix+"admission",new Rect(0,164,428,64),new Color32(33,122,161,255),12);
            var access=PlazaLabel(plazaAdmissionStrip,"",new Rect(8,3,412,54),18,LobbyPaper,true,TextAnchor.MiddleCenter);
            access.name=prefix+"summary";
            access.resizeTextForBestFit=true;access.resizeTextMinSize=14;access.resizeTextMaxSize=18;
            plazaRosterStrip=PlazaPlate(info,prefix+"roster",new Rect(0,235,428,65),new Color32(206,229,232,255),12);
            PlazaLabel(plazaRosterStrip,PlazaText("MIEMBROS","MEMBERS"),new Rect(14,0,140,29),16,new Color32(57,91,111,255),true,TextAnchor.MiddleLeft);
            var capacity=PlazaLabel(plazaRosterStrip,"",new Rect(14,24,140,35),25,PlazaInk,true,TextAnchor.MiddleLeft);
            capacity.name=prefix+"capacity";
            PlazaLabel(plazaRosterStrip,PlazaText("MÍNIMO","MINIMUM"),new Rect(149,0,120,29),16,new Color32(57,91,111,255),true,TextAnchor.MiddleCenter);
            plazaThreshold=PlazaTrophyTotal(plazaRosterStrip,prefix+"minimum",new Rect(153,23,116,36),PlazaInk);
            if(!mine)
            {
                plazaPublicTitle=title;plazaPublicSummary=access;plazaPublicCapacity=capacity;
                plazaPublicTotal=total;plazaPublicDescription=description;
                return;
            }
            plazaOwnTitle=title;plazaOwnSummary=access;plazaOwnCapacity=capacity;
            plazaOwnTotal=total;plazaOwnDescription=description;
            plazaEditTitleButton=PlazaButton(info,"Plaza edit title",PlazaText("CAMBIAR NOMBRE","CHANGE NAME"),new Rect(0,164,428,48),OpenPlazaTitleEditor,false,20);
            plazaInvitation=PlazaLabel(plazaAdmissionStrip,"",new Rect(10,60,278,44),17,LobbyPaper,true,TextAnchor.MiddleLeft);
            plazaCopyInvitation=PlazaButton(plazaAdmissionStrip,"Plaza copy code",PlazaText("COPIAR","COPY"),new Rect(292,59,130,48),
                ()=>{if(plazaSnapshot!=null && plazaInRoom && plazaSnapshot.Access=="code")GUIUtility.systemCopyBuffer=plazaSnapshot.Room;},false,16);
            plazaEditDescriptionButton=PlazaButton(plazaAdmissionStrip,"Plaza edit description",PlazaText("DESCRIPCIÓN","DESCRIPTION"),new Rect(155,5,147,52),OpenPlazaDescriptionEditor,false,17);
            plazaEditAccessButton=PlazaButton(plazaAdmissionStrip,"Plaza edit access",PlazaText("ACCESO","ACCESS"),new Rect(306,5,116,52),OpenPlazaAccessEditor,false,17);
            plazaRosterLeave=PlazaButton(plazaRosterStrip,"Plaza leave",PlazaText("SALIR","LEAVE"),new Rect(275,6,145,52),ConfirmPlazaLeave,false,19);
            var leave=plazaRosterLeave.GetComponent<LobbyControlFace>();
            leave.Fill=new Color32(178,55,60,255);leave.Edge=new Color32(107,43,50,255);leave.Shine=new Color32(243,135,110,255);
            plazaMutationButtons.Add(plazaRosterLeave);
        }

        float LayoutPlazaMasthead(bool mine,string title,int flag,string access,string description,long trophies,int count,long minimum)
        {
            var name=mine?plazaOwnTitle:plazaPublicTitle;
            var detail=mine?plazaOwnDescription:plazaPublicDescription;
            var mode=mine?plazaOwnSummary:plazaPublicSummary;
            name.text=title;
            plazaRosterFlag.Configure(flag);
            SetPlazaTrophyTotal(mine?plazaOwnTotal:plazaPublicTotal,trophies);
            SetPlazaTrophyTotal(plazaThreshold,minimum);
            (mine?plazaOwnCapacity:plazaPublicCapacity).text=count+"/20";
            mode.text=PlazaAccessLabel(access);
            detail.text=description??"";
            float h=Mathf.Max(40,Mathf.Ceil(detail.preferredHeight));
            SetRect(detail.rectTransform,new Rect(136,64,283,h));
            float top=Mathf.Max(160,h+78);
            SetRect(plazaMasthead,new Rect(0,0,428,top));
            bool byCode=mine && access=="code";
            bool editable=mine && MayManageAccess;
            if(mine)
            {
                plazaEditTitleButton.gameObject.SetActive(PlazaOwner);
                plazaEditTitleButton.interactable=!plazaBusy;
                SetRect(plazaEditTitleButton.GetComponent<RectTransform>(),new Rect(0,top+4,428,48));
                if(PlazaOwner)top+=56;
                plazaInvitation.text=byCode?PlazaText("CÓDIGO: ","CODE: ")+plazaSnapshot.Room:"";
                plazaInvitation.gameObject.SetActive(byCode);
                plazaCopyInvitation.gameObject.SetActive(byCode);
                plazaEditAccessButton.gameObject.SetActive(editable);
                plazaEditDescriptionButton.gameObject.SetActive(editable&&PlazaOwner);
                plazaEditDescriptionButton.interactable=plazaEditAccessButton.interactable=!plazaBusy;
            }
            float strip=byCode?114:editable?62:46;
            SetRect(mode.rectTransform,new Rect(6,1,editable?(PlazaOwner?144:294):416,strip==46?44:56));
            SetRect(plazaAdmissionStrip,new Rect(0,top+4,428,strip));
            top+=strip+12;
            SetRect(plazaRosterStrip,new Rect(0,top,428,64));
            top+=71;
            SetRect(mine?plazaMembersInfo:plazaListingInfo,new Rect(0,0,428,top));
            return top;
        }

        void OpenPlazaListing(string id)
        {
            if (plazaSnapshot == null || plazaInRoom || !plazaSnapshot.Directory.Any(g => g.Id == id)) return;
            OpenPlazaSheet("listing", PlazaText("CONOCE LA PLAZA", "MEET THE PLAZA"), Mathf.Min(836, plazaAvailableHeight - 20));
            plazaPublicId = id;
            plazaListingScroll = PlazaScroll(plazaSheetCard, "Plaza listing scroll", new Rect(14, 84, 428, plazaSheetCard.rect.height - 184), out plazaListingContent);
            plazaListingInfo = Panel(plazaListingContent, "Plaza public information", new Rect(0, 0, 428, 170), Color.clear, false);
            BuildPlazaMasthead(plazaListingInfo,false);
            plazaListingActionButton = PlazaButton(plazaSheetCard, "Plaza listing action", "", new Rect(24, plazaSheetCard.rect.height - 78, 408, 58), SubmitPlazaListingAction, true, 21);
            plazaListingActionLabel = plazaListingActionButton.GetComponentInChildren<Text>(true);
            SyncPlazaListing();
        }

        void SyncPlazaListing()
        {
            if (plazaSheetKind != "listing") return;
            var listing = PlazaCurrentListing;
            if (listing == null || plazaInRoom) { ClosePlazaSheet(); return; }
            var roster=listing.Members;
            float top=LayoutPlazaMasthead(false,listing.Title,listing.Flag,listing.Access,listing.Description,listing.Total,roster.Length,listing.Minimum);
            SyncPlazaMemberRows(roster,plazaListingContent,ref top,false);
            plazaListingContent.sizeDelta = new Vector2(428, top + 8);
            bool full = roster.Length >= 20;
            bool below = CurrentCanonicalLobbyProfile!=null && CurrentCanonicalLobbyProfile.Trophies<listing.Minimum;
            plazaListingActionLabel.text = listing.Pending ? PlazaText("RETIRAR SOLICITUD", "WITHDRAW REQUEST") : below ? PlazaText("FALTAN COPAS","MORE TROPHIES NEEDED") : full ? PlazaText("PLAZA COMPLETA", "PLAZA FULL") : listing.Access == "open" ? PlazaText("UNIRME GRATIS", "JOIN FOR FREE") : listing.Access == "request" ? PlazaHasPending ? PlazaText("YA TIENES UNA SOLICITUD", "YOU HAVE A PENDING REQUEST") : PlazaText("SOLICITAR ENTRADA", "REQUEST TO JOIN") : PlazaText("ENTRADA CON CÓDIGO", "ENTRY BY CODE");
            plazaListingActionButton.interactable = !plazaBusy && (listing.Pending || !below && !full && (listing.Access == "open" || listing.Access == "request" && !PlazaHasPending));
        }

        void SubmitPlazaListingAction()
        {
            var listing = PlazaCurrentListing;
            if (plazaBusy || plazaInRoom || listing == null) return;
            string action = listing.Pending ? "withdraw" : listing.Access == "open" ? "enter" : listing.Access == "request" && !PlazaHasPending ? "apply" : null;
            if (action == null || !listing.Pending && listing.Members.Length >= 20) return;
            // Keep the sheet and member scroll until the canonical response changes it.
            PlazaAct(action, target: listing.Id);
        }

        void OpenPlazaAccessMembers()
        {
            if (plazaSnapshot == null || string.IsNullOrEmpty(plazaSnapshot.Room)) return;
            OpenPlazaSheet("members", PlazaText("MI PLAZA","MY PLAZA"), Mathf.Min(836, plazaAvailableHeight - 20));
            plazaMemberScroll = PlazaScroll(plazaSheetCard, "Plaza members scroll", new Rect(14, 84, 428, plazaSheetCard.rect.height - 100), out plazaMemberContent);
            plazaMembersInfo = Panel(plazaMemberContent, "Plaza member information", new Rect(0, 0, 428, 270), Color.clear, false);
            BuildPlazaMasthead(plazaMembersInfo,true);
            plazaRequestHeading = PlazaLabel(plazaMemberContent, "", new Rect(8, 270, 412, 34), 22, LobbyGold, true);
            plazaRequestHeading.name = "Plaza requests heading";
            SyncPlazaAccessMembers();
        }

        void SyncPlazaAccessMembers()
        {
            if (plazaMemberContent == null || plazaSnapshot == null || plazaSheetKind != "members") return;
            var members = plazaSnapshot.Members;
            float top=LayoutPlazaMasthead(true,plazaSnapshot.Title,plazaSnapshot.Flag,plazaSnapshot.Access,plazaSnapshot.Description,members.Sum(m=>m.Trophies),members.Length,plazaSnapshot.Minimum);
            bool requests=MayApprovePlaza && plazaSnapshot.Access=="request" && plazaSnapshot.Requests.Length>0;
            plazaRequestHeading.gameObject.SetActive(requests);
            if (requests)
            {
                plazaRequestHeading.text = PlazaText("SOLICITUDES", "REQUESTS") + " · " + plazaSnapshot.Requests.Length;
                SetRect(plazaRequestHeading.rectTransform, new Rect(8, top, 412, 34)); top += 46;
            }
            SyncPlazaRequestRows(requests ? plazaSnapshot.Requests : Array.Empty<PlazaMember>(), ref top);
            SyncPlazaMemberRows(members, plazaMemberContent, ref top, true);
            plazaMemberContent.sizeDelta = new Vector2(428, top + 8);
        }

        string MyPlazaRank=>plazaSnapshot?.Members.FirstOrDefault(m=>m.Id==plazaSnapshot.Self)?.Role;
        bool MayApprovePlaza=>MyPlazaRank is "owner" or "deputy" or "veteran";
        bool MayRejectPlaza=>MayApprovePlaza;

        string PlazaRankCaption(string rank)
        {
            switch(rank)
            {
                case "owner":return PlazaText("Jefe","Leader");
                case "deputy":return PlazaText("Subjefe","Co-leader");
                case "veteran":return PlazaText("Veterano","Veteran");
                default:return PlazaText("Miembro","Member");
            }
        }

        static void PaintRosterPanel(PlazaSurfaceGraphic graphic,Color tint)
        {
            if(graphic.Fill==tint)return;
            graphic.Fill=tint;graphic.SetVerticesDirty();
        }

        void SyncPlazaMemberRows(PlazaMember[] members,RectTransform parent,ref float top,bool moderation)
        {
            var keep=new HashSet<string>(members.Select(m=>m.Id),StringComparer.Ordinal);
            foreach(string id in plazaMemberRows.Keys.Where(id=>!keep.Contains(id)).ToArray())
            {var root=plazaMemberRows[id].Root;root.gameObject.SetActive(false);Destroy(root.gameObject);plazaMemberRows.Remove(id);}
            // A trophy distinction has no effect on admission or moderation capabilities.
            long best=0;
            foreach(var m in members)if(!m.Owner&&m.Trophies>best)best=m.Trophies;
            for(int i=0;i<members.Length;i++)
            {
                var member=members[i];
                if(!plazaMemberRows.TryGetValue(member.Id,out var row))
                {
                    row=new PlazaMemberRow();
                    row.Root=PlazaPlate(parent,"Plaza member "+member.Id,new Rect(0,top,428,76),PlazaCream,13);
                    row.Face=row.Root.GetComponent<PlazaSurfaceGraphic>();
                    row.Badge=PlazaPlate(row.Root,"Plaza place badge",new Rect(6,17,37,42),PlazaMint,10).GetComponent<PlazaSurfaceGraphic>();
                    row.Badge.raycastTarget=false;
                    row.Position=PlazaLabel(row.Badge.transform,"",new Rect(0,0,37,42),22,PlazaInk,true,TextAnchor.MiddleCenter);
                    row.Position.name="Plaza position";
                    row.Avatar=PlazaAvatar(row.Root,member.Avatar,new Rect(49,10,56,56));row.AvatarId=member.Avatar;
                    row.Name=PlazaIdentity(row.Root,"Plaza member name",new Rect(112,4,193,36));
                    row.Name.resizeTextMaxSize=25;
                    row.Detail=PlazaLabel(row.Root,"",new Rect(112,39,193,28),17,new Color32(46,68,83,255),true,TextAnchor.MiddleLeft);
                    row.Detail.resizeTextForBestFit=true;row.Detail.resizeTextMinSize=13;row.Detail.resizeTextMaxSize=17;
                    row.Detail.name="Plaza member role";
                    row.ScorePlate=PlazaPlate(row.Root,"Plaza member score plate",new Rect(307,16,115,44),PlazaMint,12).GetComponent<PlazaSurfaceGraphic>();
                    row.ScorePlate.raycastTarget=false;
                    row.Total=PlazaTrophyTotal(row.Root,"Plaza member total",new Rect(311,18,109,40),PlazaInk);
                    if(moderation&&member.Id!=plazaSnapshot.Self)
                    {
                        var captured=row;
                        var button=row.Root.gameObject.AddComponent<Button>();
                        button.transition=Selectable.Transition.None;
                        button.onClick.AddListener(()=>OpenPlazaMemberMenu(captured.Member));
                    }
                    plazaMemberRows.Add(member.Id,row);
                }
                row.Member=member;
                if(row.AvatarId!=member.Avatar){ConfigurePlazaPortrait(row.Avatar,member.Avatar);row.AvatarId=member.Avatar;}
                bool self=moderation&&member.Id==plazaSnapshot.Self;
                bool champion=!member.Owner&&best>0&&member.Trophies==best;
                row.Position.text=(i+1).ToString();
                PaintRosterPanel(row.Face,self?new Color32(255,208,87,255):new Color32(240,246,242,255));
                PaintRosterPanel(row.ScorePlate,self?new Color32(255,231,152,255):new Color32(210,229,234,255));
                PaintRosterPanel(row.Badge,i==0?new Color32(255,188,54,255):i==1?new Color32(183,204,222,255):
                    i==2?new Color32(231,162,114,255):new Color32(209,225,229,255));
                row.Name.text=member.Name;
                row.Detail.text=PlazaRankCaption(member.Role)+(champion?PlazaText(" · Campeón"," · Champion"):"");
                row.Detail.color=champion?new Color32(116,61,20,255):new Color32(47,69,89,255);
                SetPlazaTrophyTotal(row.Total,member.Trophies);
                float width=row.Name.preferredWidth;
                float h=width>380?124:width>192?100:76;
                SetRect(row.Name.rectTransform,new Rect(112,4,193,h-40));
                SetRect(row.Detail.rectTransform,new Rect(112,h-36,193,28));
                SetRect(row.Badge.rectTransform,new Rect(6,(h-42)*.5f,37,42));
                SetRect((RectTransform)row.Avatar.transform.parent,new Rect(49,(h-56)*.5f,56,56));
                SetRect(row.ScorePlate.rectTransform,new Rect(307,(h-44)*.5f,115,44));
                SetRect((RectTransform)row.Total.transform.parent,new Rect(311,(h-40)*.5f,109,40));
                SetRect(row.Root,new Rect(0,top,428,h));top+=h+7;
            }
        }

        void SyncPlazaRequestRows(PlazaMember[] requests, ref float top)
        {
            var keep = new HashSet<string>(requests.Select(m => m.Id), StringComparer.Ordinal);
            foreach (string id in plazaRequestRows.Keys.Where(id => !keep.Contains(id)).ToArray())
            { var root = plazaRequestRows[id].Root; root.gameObject.SetActive(false); Destroy(root.gameObject); plazaRequestRows.Remove(id); }
            foreach (var member in requests)
            {
                if (!plazaRequestRows.TryGetValue(member.Id, out var row))
                {
                    row = new PlazaRequestRow();
                    row.Root = PlazaPlate(plazaMemberContent, "Plaza request " + member.Id, new Rect(0, top, 428, 190), PlazaMint, 14);
                    row.Avatar = PlazaAvatar(row.Root, member.Avatar, new Rect(8, 23, 64, 64)); row.AvatarId = member.Avatar;
                    row.Name = PlazaIdentity(row.Root, "Plaza request name", new Rect(86, 8, 328, 62));
                    row.Detail = PlazaLabel(row.Root, PlazaText("SOLICITANTE", "APPLICANT"), new Rect(86, 80, 138, 28), 16, PlazaInk, false, TextAnchor.MiddleLeft);
                    row.Detail.name = "Plaza request role";
                    row.Total = PlazaTrophyTotal(row.Root, "Plaza request total", new Rect(230, 80, 186, 28), PlazaInk);
                    var captured = row;
                    row.Approve = PlazaButton(row.Root, "Plaza approve " + member.Id, PlazaText("ACEPTAR", "APPROVE"), new Rect(10, 124, 199, 54), () => SubmitPlazaRequest("approve", captured.Member.Id), true, 20);
                    row.Reject = PlazaButton(row.Root, "Plaza reject " + member.Id, PlazaText("RECHAZAR", "REJECT"), new Rect(219, 124, 199, 54), () => SubmitPlazaRequest("reject", captured.Member.Id), false, 20);
                    plazaRequestRows.Add(member.Id, row);
                }
                row.Member = member; row.Name.text = member.Name; SetPlazaTrophyTotal(row.Total, member.Trophies);
                if (row.AvatarId != member.Avatar) { ConfigurePlazaPortrait(row.Avatar, member.Avatar); row.AvatarId = member.Avatar; }
                bool reject=MayRejectPlaza;
                row.Approve.interactable=!plazaBusy && MayApprovePlaza && plazaSnapshot.Members.Length<20 && member.Trophies>=plazaSnapshot.Minimum;
                row.Reject.gameObject.SetActive(reject);
                SetRect((RectTransform)row.Approve.transform,new Rect(10,124,reject?199:408,54));
                row.Reject.interactable = !plazaBusy && reject;
                SetRect(row.Root, new Rect(0, top, 428, 190)); top += 202;
            }
        }

        void SubmitPlazaRequest(string action, string id)
        {
            if (plazaBusy || !MayApprovePlaza || action!="approve" && (action!="reject" || !MayRejectPlaza) || plazaSnapshot.Access != "request" || !plazaSnapshot.Requests.Any(m => m.Id == id) || action == "approve" && plazaSnapshot.Members.Length >= 20) return;
            PlazaAct(action, target: id);
        }

        InputField plazaMinimumInput;
        Button plazaMinimumSave;
        long plazaMinimumOriginal;
        string plazaMinimumRoom;
        bool MayManageAccess => MyPlazaRank is "owner" or "deputy";

        void OpenPlazaAccessEditor()
        {
            if(plazaBusy||!MayManageAccess)return;
            OpenPlazaSheet("access",PlazaText("ACCESO A LA PLAZA","PLAZA ACCESS"),456);
            plazaMinimumRoom=plazaSnapshot.Room;
            plazaMinimumOriginal=plazaSnapshot.Minimum;
            var scroll=PlazaScroll(plazaSheetCard,"Plaza access scroll",new Rect(14,84,428,plazaSheetCard.rect.height-100),out var content);
            PlazaLabel(content,PlazaText("TIPO DE ENTRADA","ADMISSION"),new Rect(8,2,412,36),21,LobbyGold,true,TextAnchor.MiddleCenter);
            BuildPlazaModeButtons(content,46,4,420,"Plaza access mode ",plazaAccessModes,mode=>
            {
                if(plazaBusy||!MayManageAccess||plazaSnapshot.Access==mode||plazaSnapshot.Room!=plazaMinimumRoom)return;
                ClosePlazaSheet();PlazaAct("access",target:mode);
            });
            PlazaLabel(content,PlazaText("COPAS NECESARIAS","REQUIRED TROPHIES"),new Rect(8,137,412,36),20,LobbyGold,true,TextAnchor.MiddleCenter);
            plazaMinimumInput=PlazaInput(content,"Plaza minimum input",new Rect(103,185,222,61),"0",7);
            plazaMinimumInput.textComponent.alignment=TextAnchor.MiddleCenter;
            plazaMinimumInput.keyboardType=TouchScreenKeyboardType.NumberPad;
            plazaMinimumInput.onValidateInput=(_,__,ch)=>ch>='0'&&ch<='9'?ch:'\0';
            plazaMinimumInput.SetTextWithoutNotify(plazaMinimumOriginal.ToString(System.Globalization.CultureInfo.InvariantCulture));
            plazaMinimumInput.onValueChanged.AddListener(_=>RefreshPlazaMinimum());
            PlazaButton(content,"Plaza less trophies","-",new Rect(16,185,74,61),()=>AdjustPlazaMinimum(-50),false,28);
            PlazaButton(content,"Plaza more trophies","+",new Rect(338,185,74,61),()=>AdjustPlazaMinimum(50),false,28);
            plazaMinimumSave=PlazaButton(content,"Plaza save minimum",PlazaText("GUARDAR MÍNIMO","SAVE MINIMUM"),new Rect(22,268,384,60),()=>
            {
                if(plazaBusy||!MayManageAccess||plazaSnapshot.Room!=plazaMinimumRoom||plazaSnapshot.Minimum!=plazaMinimumOriginal||
                    !TryPlazaMinimum(out var n)||n==plazaMinimumOriginal)return;
                ClosePlazaSheet();PlazaAct("minimum",text:n.ToString(System.Globalization.CultureInfo.InvariantCulture));
            },true,21);
            content.sizeDelta=new Vector2(428,342);
            RefreshPlazaModeButtons(plazaAccessModes,plazaSnapshot.Access,!plazaBusy);
            RefreshPlazaMinimum();
        }
        bool TryPlazaMinimum(out int n)
        {
            n=0;
            return plazaMinimumInput!=null&&int.TryParse(plazaMinimumInput.text,System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,out n)&&n>=0&&n<=9999999;
        }
        void AdjustPlazaMinimum(int delta)
        {
            if(plazaBusy||!MayManageAccess||plazaMinimumInput==null)return;
            TryPlazaMinimum(out var n);
            plazaMinimumInput.text=Mathf.Clamp(n+delta,0,9999999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        void RefreshPlazaMinimum()
        {
            if(plazaMinimumSave!=null)plazaMinimumSave.interactable=!plazaBusy&&MayManageAccess&&
                TryPlazaMinimum(out var n)&&n!=plazaMinimumOriginal&&plazaSnapshot.Minimum==plazaMinimumOriginal;
        }


        void OpenPlazaTitleEditor()
        {
            if(plazaBusy||!PlazaOwner)return;
            OpenPlazaSheet("title",PlazaText("NOMBRE DE LA PLAZA","PLAZA NAME"),370);
            plazaTitleEditRoom=plazaSnapshot.Room;plazaTitleOriginal=plazaSnapshot.Title;
            plazaEditTitleScroll=PlazaScroll(plazaSheetCard,"Plaza title scroll",new Rect(14,84,428,plazaSheetCard.rect.height-100),out var content);
            PlazaLabel(content,PlazaText("Solo el jefe puede cambiar el nombre. De 3 a 22 caracteres. Es gratis.","Only the leader can change the name. 3 to 22 characters. It is free."),new Rect(10,4,408,72),18,LobbyPaper);
            plazaEditTitleInput=PlazaInput(content,"Plaza edit title input",new Rect(8,92,412,60),PlazaText("De 3 a 22 caracteres","3 to 22 characters"),22);
            plazaEditTitleInput.SetTextWithoutNotify(plazaTitleOriginal);
            plazaSaveTitleButton=PlazaButton(content,"Plaza save title",PlazaText("GUARDAR GRATIS","SAVE FOR FREE"),new Rect(8,180,412,62),()=>
            {
                if(!MaySavePlazaTitle())return;
                PlazaAct("retitle",plazaEditTitleInput.text.Trim());
            },true,22);
            content.sizeDelta=new Vector2(428,262);
            plazaEditTitleInput.onValueChanged.AddListener(_=>RefreshPlazaTitleControl());
            RefreshPlazaTitleControl();
        }

        bool MaySavePlazaTitle()=>!plazaBusy&&PlazaOwner&&plazaEditTitleInput!=null&&
            plazaSnapshot.Room==plazaTitleEditRoom&&plazaSnapshot.Title==plazaTitleOriginal&&plazaSnapshot.PolicyRevision>0&&
            PlazaWire.Plain(plazaEditTitleInput.text.Trim(),3,22)&&plazaEditTitleInput.text.Trim()!=plazaSnapshot.Title;

        void RefreshPlazaTitleControl()
        {
            if(plazaSaveTitleButton!=null)plazaSaveTitleButton.interactable=MaySavePlazaTitle();
            if(plazaSheetKind=="title"&&PlazaOwner&&plazaSnapshot.Title!=plazaTitleOriginal&&plazaSheetLiveNotice!=null)
                plazaSheetLiveNotice.text=PlazaText("El nombre cambió. Cierra y vuelve a abrir para editarlo.","The name changed. Close and reopen to edit it.");
        }

        void OpenPlazaDescriptionEditor()
        {
            if (plazaBusy || !PlazaOwner) return;
            OpenPlazaSheet("description", PlazaText("DESCRIPCIÓN", "DESCRIPTION"), 420);
            plazaDescriptionEditRoom = plazaSnapshot.Room; plazaDescriptionOriginal = plazaSnapshot.Description;
            plazaEditDescriptionScroll = PlazaScroll(plazaSheetCard, "Plaza description scroll", new Rect(14, 84, 428, plazaSheetCard.rect.height - 100), out var content);
            PlazaLabel(content, PlazaText("Hasta 120 caracteres, sin enlaces ni datos personales. Déjala vacía para borrarla.", "Up to 120 characters, without links or personal details. Leave blank to remove it."), new Rect(10, 4, 408, 80), 18, LobbyPaper);
            plazaEditDescriptionInput = PlazaDescriptionField(content, "Plaza edit description input", new Rect(8, 104, 412, 100));
            plazaEditDescriptionInput.SetTextWithoutNotify(plazaDescriptionOriginal);
            plazaSaveDescriptionButton = PlazaButton(content, "Plaza save description", PlazaText("GUARDAR GRATIS", "SAVE FOR FREE"), new Rect(8, 232, 412, 62), () =>
            {
                if (plazaBusy || !PlazaOwner || plazaSnapshot.Room != plazaDescriptionEditRoom) return;
                string description = plazaEditDescriptionInput.text.Trim();
                if (description.Length > 120) return;
                PlazaAct("describe", description);
            }, true, 22);
            content.sizeDelta = new Vector2(428, 314);
            plazaEditDescriptionInput.onValueChanged.AddListener(_ => RefreshPlazaDescriptionControl());
            RefreshPlazaDescriptionControl();
        }

        void RefreshPlazaDescriptionControl()
        {
            if (plazaSaveDescriptionButton != null) plazaSaveDescriptionButton.interactable = !plazaBusy && PlazaOwner && plazaEditDescriptionInput.text.Trim() != plazaSnapshot.Description;
        }

        void RefreshPlazaAccess()
        {
            RefreshPlazaSheetNotice();
            if (!plazaInRoom) SyncPlazaDirectory();
            if (plazaConfirmCreateButton != null) plazaConfirmCreateButton.interactable = !plazaBusy && plazaSnapshot != null && !plazaInRoom && plazaSnapshot.Balance >= 5;
            if (plazaSheetKind == "listing") SyncPlazaListing();
            if (plazaSheetKind == "access")
            {
                if(!MayManageAccess||plazaSnapshot.Room!=plazaMinimumRoom||plazaMinimumOriginal!=plazaSnapshot.Minimum){ClosePlazaSheet();return;}
                RefreshPlazaModeButtons(plazaAccessModes,plazaSnapshot.Access,!plazaBusy);
                RefreshPlazaMinimum();
            }
            if (plazaSheetKind == "description")
            {
                if (!PlazaOwner || plazaSnapshot.Room != plazaDescriptionEditRoom) ClosePlazaSheet();
                else
                {
                    // Do not replace a draft after an error or an unrelated refresh.
                    if (plazaSnapshot.Description != plazaDescriptionOriginal && plazaEditDescriptionInput.text.Trim() == plazaSnapshot.Description) ClosePlazaSheet();
                    else RefreshPlazaDescriptionControl();
                }
            }
            if(plazaSheetKind=="title")
            {
                if(!PlazaOwner||plazaSnapshot.Room!=plazaTitleEditRoom)ClosePlazaSheet();
                else if(plazaSnapshot.Title!=plazaTitleOriginal&&plazaEditTitleInput.text.Trim()==plazaSnapshot.Title)ClosePlazaSheet();
                else RefreshPlazaTitleControl();
            }
        }

        void ConfigurePlazaSheetNotice()
        {
            plazaSheetLiveNotice = PlazaLabel(plazaSheetCard, "", new Rect(18, 41, 354, 26), 12, PlazaCream);
            plazaSheetLiveNotice.name = "Plaza sheet notice";
            RefreshPlazaSheetNotice();
        }

        void RefreshPlazaSheetNotice()
        {
            if (plazaSheetLiveNotice != null) plazaSheetLiveNotice.text = !string.IsNullOrEmpty(plazaNotice) ? plazaNotice : plazaBusy ? PlazaText("Conectando…", "Connecting…") : "";
        }

        void LayoutPlazaAccessSheet()
        {
            if(plazaSheetCard!=null&&plazaSheetKind=="title"&&plazaEditTitleInput!=null)
            {
                float titleHeight=Mathf.Min(370,Mathf.Max(150,plazaAvailableHeight-20));
                SetRect(plazaSheetCard,new Rect(32,10,456,titleHeight));
                SetRect(plazaEditTitleScroll.GetComponent<RectTransform>(),new Rect(14,84,428,Mathf.Max(40,titleHeight-100)));
                if(plazaEditTitleInput.isFocused)
                {
                    float view=plazaEditTitleScroll.viewport.rect.height;
                    float offset=plazaEditTitleScroll.content.anchoredPosition.y;
                    if(152>offset+view)offset=152-view;
                    if(92<offset)offset=92;
                    plazaEditTitleScroll.content.anchoredPosition=new Vector2(0,Mathf.Max(0,offset));
                }
                return;
            }
            if (plazaSheetCard == null || plazaSheetKind != "description" || plazaEditDescriptionInput == null) return;
            // IME changes shrink the scroll viewport; the editor itself stays the same instance.
            float height = Mathf.Min(420, Mathf.Max(150, plazaAvailableHeight - 20));
            SetRect(plazaSheetCard, new Rect(32, 10, 456, height));
            SetRect(plazaEditDescriptionScroll.GetComponent<RectTransform>(), new Rect(14, 84, 428, Mathf.Max(40, height - 100)));
            if (plazaEditDescriptionInput.isFocused)
            {
                float view = plazaEditDescriptionScroll.viewport.rect.height;
                float offset = plazaEditDescriptionScroll.content.anchoredPosition.y;
                if (204 > offset + view) offset = 204 - view;
                if (104 < offset) offset = 104;
                plazaEditDescriptionScroll.content.anchoredPosition = new Vector2(0, Mathf.Max(0, offset));
            }
        }

        void ClearPlazaAccessBody()
        {
            if (plazaDescriptionInput != null) { plazaDescriptionInput.DeactivateInputField(); plazaDescriptionInput.onValueChanged.RemoveAllListeners(); plazaDescriptionInput.onValidateInput = null; }
            plazaDescriptionInput = null; plazaDirectoryContent = plazaEntryForms = null; plazaDirectoryEmpty = plazaDescriptionCount = null;
            plazaDirectoryRows.Clear(); plazaCreateModes.Clear();
        }

        void ClearPlazaAccessSheet()
        {
            if(plazaEditTitleInput!=null){plazaEditTitleInput.DeactivateInputField();plazaEditTitleInput.onValueChanged.RemoveAllListeners();plazaEditTitleInput.onValidateInput=null;}
            plazaEditTitleInput=null;plazaEditTitleScroll=null;plazaEditTitleButton=plazaSaveTitleButton=null;
            plazaTitleEditRoom=plazaTitleOriginal=null;
            if (plazaEditDescriptionInput != null) { plazaEditDescriptionInput.DeactivateInputField(); plazaEditDescriptionInput.onValueChanged.RemoveAllListeners(); plazaEditDescriptionInput.onValidateInput = null; }
            plazaEditDescriptionInput = null; plazaEditDescriptionScroll = plazaListingScroll = null;
            plazaSheetLiveNotice = null;
            plazaOwnTotal = plazaOwnCapacity = plazaPublicTotal = plazaPublicCapacity = null;
            plazaInvitation = null; plazaCopyInvitation = null;
            if(plazaMinimumInput!=null){plazaMinimumInput.onValueChanged.RemoveAllListeners();plazaMinimumInput.onValidateInput=null;plazaMinimumInput.DeactivateInputField();}
            plazaMinimumInput=null;plazaMinimumSave=null;plazaThreshold=null;plazaMinimumRoom=null;
            plazaMasthead=plazaAdmissionStrip=plazaRosterStrip=null;
            plazaOwnTitle=null;plazaRosterFlag=null;plazaRosterLeave=null;
            plazaMembersInfo = plazaListingContent = plazaListingInfo = null;
            plazaOwnDescription = plazaOwnSummary = plazaPublicDescription = plazaPublicSummary = plazaPublicTitle = plazaRequestHeading = plazaListingActionLabel = null;
            plazaEditAccessButton = plazaEditDescriptionButton = plazaSaveDescriptionButton = plazaListingActionButton = plazaConfirmCreateButton = null;
            plazaPublicId = plazaDescriptionEditRoom = plazaDescriptionOriginal = null;
            plazaAccessModes.Clear(); plazaRequestRows.Clear();
        }

        void ReleasePlazaAccess()
        {
            // The outgoing artwork must remain visible throughout its slide.
            ClearPlazaAccessSheet(); ClearPlazaAccessBody();
        }
    }
}
