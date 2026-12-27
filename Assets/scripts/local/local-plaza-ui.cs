using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // View only: canonical balances, membership, rules and moderation belong to the service.
    // Render once on page entry. Refresh only mutates keyed rows and live control state.
    public sealed partial class LocalGameUI
    {
        static readonly Color PlazaInk = new Color32(25, 48, 75, 255);
        static readonly Color PlazaCream = new Color32(255, 244, 220, 255);
        static readonly Color PlazaMint = new Color32(172, 240, 211, 255);
        static readonly Color PlazaBlue = new Color32(28, 66, 91, 255);
        RectTransform plazaRoot, plazaHeader, plazaBody, plazaComposer, plazaSheet, plazaSheetCard;
        Text plazaHeading, plazaDetail, plazaStatus, plazaCount, plazaCharCount, plazaCreateHint;
        InputField plazaMessageInput, plazaNameInput, plazaCodeInput;
        Button plazaSendButton, plazaCreateButton, plazaJoinButton, plazaFlagButton, plazaRefreshButton;
        PlazaFlagGraphic plazaFlagGraphic;
        ScrollRect plazaChatScroll, plazaEntryScroll, plazaMemberScroll;
        RectTransform plazaChatContent, plazaMemberContent;
        RectTransform plazaRulesPanel, plazaEmptyPanel;
        readonly Dictionary<string, PlazaMessageRow> plazaMessageRows = new Dictionary<string, PlazaMessageRow>(StringComparer.Ordinal);
        readonly Dictionary<string, PlazaMemberRow> plazaMemberRows = new Dictionary<string, PlazaMemberRow>(StringComparer.Ordinal);
        readonly List<Button> plazaMutationButtons = new List<Button>();
        readonly List<string> plazaMessageOrder = new List<string>();
        string plazaRenderedRoom, plazaSheetKind, plazaPendingDraft;
        HashSet<string> plazaBeforeSend;
        int plazaCreateFlag;
        float plazaHeight, plazaAvailableHeight;
        float plazaChatLayoutHeight = -1;
        bool plazaInRoom, plazaHadSnapshot, plazaSending, plazaSheetOwner;

        bool PlazaModalOpen => plazaSheet != null;
        string PlazaText(string es, string en) => GameText.Spanish ? es : en;
        bool PlazaOwner => plazaSnapshot != null && plazaSnapshot.Members.Any(m => m.Id == plazaSnapshot.Self && m.Owner);

        sealed class PlazaMessageRow
        {
            public RectTransform Root, Bubble;
            public Text Name, Body, Stamp;
            public PlayerAvatarGraphic Avatar;
            public PlazaMessage Message;
            public PlazaEvent Notice;
            public string AvatarId;
            public float Top, Height;
        }
        sealed class PlazaMemberRow
        {
            public RectTransform Root;
            public Text Name, Detail, Total, Position;
            public PlazaSurfaceGraphic Face, Badge, ScorePlate;
            public PlayerAvatarGraphic Avatar;
            public string AvatarId;
            public PlazaMember Member;
        }

        void RenderPlaza()
        {
            ClearPlazaView();
            plazaHeight = Mathf.Max(1, LobbyFooterTop - (LobbyTop + 70) - 6);
            plazaAvailableHeight = plazaHeight;
            plazaRoot = PlazaPlate(page, "Plaza native", new Rect(10, LobbyTop + 70, 520, plazaHeight), PlazaBlue, 18);
            // A local watcher only reflows geometry; it never fetches data or changes a draft.
            plazaRoot.gameObject.AddComponent<PlazaKeyboardLayout>().Configure(CanvasRoot, plazaRoot, PlazaKeyboardChanged);
            plazaHeader = PlazaPlate(plazaRoot, "Plaza header", new Rect(0, 0, 520, 94), new Color32(36, 101, 139, 255), 18);
            var flag = LobbyButton(plazaHeader, "Plaza flag", new Rect(10, 9, 74, 74), () => OpenPlazaFlagPicker(false));
            flag.GetComponent<LobbyControlFace>().Fill = new Color32(40, 87, 115, 255);
            plazaFlagButton = flag.GetComponent<Button>();
            plazaFlagGraphic = Panel(flag, "Plaza emblem", new Rect(3, 1, 68, 68), Color.clear, false).gameObject.AddComponent<PlazaFlagGraphic>();
            plazaFlagGraphic.Configure(0);
            plazaHeading = PlazaLabel(plazaHeader, "PLAZA", new Rect(98, 16, 298, 35), 27, LobbyPaper, true);
            plazaHeading.resizeTextForBestFit = true; plazaHeading.resizeTextMinSize = 14; plazaHeading.resizeTextMaxSize = 27;
            plazaDetail = PlazaLabel(plazaHeader, "", new Rect(99, 53, 301, 25), 16, LobbyGold);
            var members = PlazaButton(plazaHeader, "Plaza members", "", new Rect(405, 15, 105, 64), OpenPlazaMembers, false, 15);
            PlazaLabel(members.transform, PlazaText("MIEMBROS", "MEMBERS"), new Rect(5, 7, 95, 23), 15, LobbyPaper, true, TextAnchor.MiddleCenter);
            plazaCount = PlazaLabel(members.transform, "", new Rect(8, 31, 89, 23), 17, LobbyPaper, true, TextAnchor.MiddleCenter);
            plazaBody = Panel(plazaRoot, "Plaza body", new Rect(0, 94, 520, plazaHeight - 128), Color.clear, false);
            plazaStatus = PlazaLabel(plazaRoot, "", new Rect(14, plazaHeight - 31, 362, 27), 14, new Color32(191, 222, 229, 255), false, TextAnchor.MiddleCenter);
            plazaStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
            plazaRefreshButton = PlazaButton(plazaRoot, "Plaza refresh", PlazaText("ACTUALIZAR", "REFRESH"), new Rect(384, plazaHeight - 33, 128, 33), () => { if (!plazaBusy) PlazaAct("view"); }, false, 15);
            RefreshPlaza();
        }

        void RefreshPlaza()
        {
            if (plazaRoot == null) return;
            bool inRoom = plazaSnapshot != null && !string.IsNullOrEmpty(plazaSnapshot.Room);
            string room = inRoom ? plazaSnapshot.Room : "";
            if (!plazaHadSnapshot || inRoom != plazaInRoom || room != plazaRenderedRoom)
            {
                ClosePlazaSheet();
                ClearPlazaBody();
                plazaInRoom = inRoom; plazaRenderedRoom = room; plazaHadSnapshot = true;
                if (inRoom) BuildPlazaChat(); else BuildPlazaEntry();
            }
            plazaHeading.text = inRoom ? plazaSnapshot.Title : PlazaText("TU PLAZA", "YOUR PLAZA");
            SetRect(plazaHeading.rectTransform, new Rect(98, inRoom ? 30 : 16, 298, 35));
            plazaDetail.gameObject.SetActive(!inRoom);
            plazaDetail.text = inRoom ? "" : PlazaText("Busca o crea tu grupo", "Find or create your group");
            plazaFlagGraphic.Configure(inRoom ? plazaSnapshot.Flag : plazaCreateFlag);
            plazaFlagButton.interactable = inRoom && PlazaOwner && !plazaBusy;
            plazaCount.text = inRoom ? plazaSnapshot.Members.Length + "/20" : "";
            if (inRoom && MayApprovePlaza && plazaSnapshot.Requests.Length > 0)
                plazaCount.text = PlazaText("+" + plazaSnapshot.Requests.Length + " SOL.", "+" + plazaSnapshot.Requests.Length + " NEW");
            var membersButton = plazaCount.GetComponentInParent<Button>(true);
            if (membersButton != null) { membersButton.gameObject.SetActive(inRoom); membersButton.interactable = inRoom; }
            plazaStatus.text = !string.IsNullOrEmpty(plazaNotice) ? plazaNotice : plazaBusy ? PlazaText("Conectando…", "Connecting…") : "";
            plazaRefreshButton.gameObject.SetActive(!inRoom || !plazaSnapshot.Accepted || plazaErrors>0);
            plazaRefreshButton.interactable = !plazaBusy;
            if (plazaCharCount != null) plazaCharCount.gameObject.SetActive(string.IsNullOrEmpty(plazaStatus.text));
            LayoutPlaza();
            foreach (var button in plazaMutationButtons) if (button != null) button.interactable = !plazaBusy;
            if (!inRoom)
            {
                RefreshPlazaEntryControls();
            }
            else
            {
                if (plazaRulesPanel != null) plazaRulesPanel.gameObject.SetActive(!plazaSnapshot.Accepted);
                plazaComposer.gameObject.SetActive(plazaSnapshot.Accepted);
                plazaChatScroll.gameObject.SetActive(plazaSnapshot.Accepted);
                if (plazaSnapshot.Accepted) SyncPlazaMessages();
                if (plazaSheetKind == "members") SyncPlazaMembers();
                if (plazaPendingDraft != null && plazaSnapshot.Messages.Any(m => m.Author == plazaSnapshot.Self && m.Text == plazaPendingDraft && !plazaBeforeSend.Contains(m.Id)))
                {
                    // Clear only an acknowledged send, and never erase a newer draft.
                    if (plazaMessageInput != null && plazaMessageInput.text.Trim() == plazaPendingDraft) plazaMessageInput.SetTextWithoutNotify("");
                    plazaPendingDraft = null; plazaBeforeSend = null; plazaSending = false;
                }
                if (!plazaBusy) plazaSending = false;
                RefreshPlazaSendControl();
            }
            RefreshPlazaAccess();
            // Ownership can change while the member sheet is open.
            if (plazaSheetKind == "flags" && plazaInRoom && !PlazaOwner) ClosePlazaSheet();
            if ((plazaSheetKind == "member" || plazaSheetKind == "message" || plazaSheetKind == "confirm" || plazaSheetKind == "access" || plazaSheetKind == "description" || plazaSheetKind == "title") && plazaSheetOwner != PlazaOwner) ClosePlazaSheet();
            LayoutPlaza();
        }

        void ClearPlazaView()
        {
            ClosePlazaSheet();
            ClearPlazaBody();
            if (plazaRoot != null) { plazaRoot.gameObject.SetActive(false); Destroy(plazaRoot.gameObject); }
            plazaRoot = plazaHeader = plazaBody = plazaComposer = null;
            plazaHeading = plazaDetail = plazaStatus = plazaCount = plazaCharCount = plazaCreateHint = null;
            plazaFlagGraphic = null; plazaFlagButton = plazaRefreshButton = null;
            plazaHadSnapshot = false; plazaRenderedRoom = null; plazaPendingDraft = null; plazaBeforeSend = null; plazaSending = false;
            plazaMutationButtons.Clear();
        }

        // Button navigation retains page as outgoingMenu until its slide finishes.
        // Release behaviour/references without hiding or destroying its visible artwork.
        void ReleaseOutgoingPlaza()
        {
            if (plazaRoot != null)
            {
                foreach (var field in plazaRoot.GetComponentsInChildren<InputField>(true))
                {
                    field.DeactivateInputField(); field.onValueChanged.RemoveAllListeners(); field.onEndEdit.RemoveAllListeners(); field.onValidateInput = null;
                }
                foreach (var button in plazaRoot.GetComponentsInChildren<Button>(true)) button.onClick.RemoveAllListeners();
                foreach (var scroll in plazaRoot.GetComponentsInChildren<MenuCollectionScroll>(true)) scroll.Owner = null;
                plazaRoot.GetComponent<PlazaKeyboardLayout>()?.Release();
            }
            plazaRoot = plazaHeader = plazaBody = plazaComposer = plazaSheet = plazaSheetCard = null;
            plazaHeading = plazaDetail = plazaStatus = plazaCount = plazaCharCount = plazaCreateHint = null;
            plazaMessageInput = plazaNameInput = plazaCodeInput = null;
            plazaSendButton = plazaCreateButton = plazaJoinButton = plazaFlagButton = plazaRefreshButton = null;
            plazaFlagGraphic = null;
            plazaChatScroll = plazaEntryScroll = plazaMemberScroll = null;
            plazaChatContent = plazaMemberContent = plazaRulesPanel = plazaEmptyPanel = null;
            plazaMessageRows.Clear(); plazaMemberRows.Clear(); plazaMutationButtons.Clear(); plazaMessageOrder.Clear(); plazaChatLayoutHeight = -1;
            plazaRenderedRoom = plazaSheetKind = plazaPendingDraft = null; plazaBeforeSend = null;
            plazaHadSnapshot = plazaSending = false;
            ReleasePlazaAccess();
        }

        void ClearPlazaBody()
        {
            ClearPlazaAccessBody();
            foreach (var field in new[] { plazaMessageInput, plazaNameInput, plazaCodeInput })
                if (field != null) { field.DeactivateInputField(); field.onValueChanged.RemoveAllListeners(); field.onEndEdit.RemoveAllListeners(); }
            if (plazaBody != null) foreach (Transform child in plazaBody) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            if (plazaComposer != null) { plazaComposer.gameObject.SetActive(false); Destroy(plazaComposer.gameObject); }
            plazaMessageInput = plazaNameInput = plazaCodeInput = null;
            plazaSendButton = plazaCreateButton = plazaJoinButton = null;
            plazaChatScroll = plazaEntryScroll = null; plazaChatContent = plazaComposer = plazaRulesPanel = plazaEmptyPanel = null;
            plazaCharCount = plazaCreateHint = null;
            plazaMessageRows.Clear(); plazaMutationButtons.Clear(); plazaMessageOrder.Clear(); plazaChatLayoutHeight = -1;
        }

        void BuildPlazaEntry()
        {
            BuildPlazaDirectoryEntry();
        }

        void RefreshPlazaEntryControls()
        {
            RefreshPlazaDirectoryControls();
        }

        void ConfirmPlazaCreate()
        {
            ConfirmPlazaDirectoryCreate();
        }

        void BuildPlazaChat()
        {
            plazaChatScroll = PlazaScroll(plazaBody, "Plaza chat scroll", new Rect(0, 0, 520, 400), out plazaChatContent, true);
            plazaEmptyPanel = Panel(plazaChatContent, "Plaza empty chat", new Rect(20, 20, 480, 118), Color.clear, false);
            PlazaLabel(plazaEmptyPanel, PlazaText("AQUÍ EMPIEZA LA CONVERSACIÓN", "THE CONVERSATION STARTS HERE"), new Rect(10, 8, 460, 44), 21, LobbyGold, true, TextAnchor.MiddleCenter);
            PlazaLabel(plazaEmptyPanel, PlazaText("Saluda a tu Plaza. Tus mensajes aparecerán cuando el servidor los confirme.", "Say hello to your Plaza. Messages appear after the server confirms them."), new Rect(14, 56, 452, 62), 17, LobbyPaper, false, TextAnchor.MiddleCenter);
            plazaComposer = PlazaPlate(plazaRoot, "Plaza composer", new Rect(0, plazaHeight - 110, 520, 76), new Color32(20, 53, 77, 255), 13);
            var self = plazaSnapshot.Members.FirstOrDefault(m => m.Id == plazaSnapshot.Self);
            PlazaAvatar(plazaComposer, self?.Avatar ?? SelectedProfileAvatar, new Rect(9, 10, 50, 50));
            plazaMessageInput = PlazaInput(plazaComposer, "Plaza message input", new Rect(69, 9, 355, 57), PlazaText("Escribe a tu Plaza…", "Write to your Plaza…"), 180);
            plazaMessageInput.characterValidation = InputField.CharacterValidation.None;
            plazaMessageInput.onValidateInput = (text, index, c) => char.IsControl(c) || c == '<' || c == '>' ? '\0' : c;
            plazaMessageInput.onValueChanged.AddListener(_ => RefreshPlazaSendControl());
            var send = LobbyButton(plazaComposer, "Plaza send", new Rect(434, 9, 77, 57), SendPlazaDraft, true);
            plazaSendButton = send.GetComponent<Button>();
            var plane = Panel(send, "Plaza paper plane", new Rect(16, 6, 45, 42), Color.clear, false);
            plane.gameObject.AddComponent<PlazaPlaneGraphic>().raycastTarget = false;
            send.gameObject.AddComponent<PlazaSendPress>().Layout = plazaRoot.GetComponent<PlazaKeyboardLayout>();
            plazaCharCount = PlazaLabel(plazaComposer, "", new Rect(245, 81, 112, 20), 14, new Color32(207, 235, 240, 255), false, TextAnchor.MiddleRight);
            BuildPlazaRules();
        }

        void BuildPlazaRules()
        {
            plazaRulesPanel = Panel(plazaBody, "Plaza rules", new Rect(0, 0, 520, 400), Color.clear, false);
            var scroll = PlazaScroll(plazaRulesPanel, "Plaza rules scroll", new Rect(0, 0, 520, 400), out var content, true);
            content.sizeDelta = new Vector2(520, 480);
            PlazaLabel(content, PlazaText("ANTES DE CONVERSAR", "BEFORE YOU CHAT"), new Rect(24, 25, 472, 46), 27, LobbyGold, true, TextAnchor.MiddleCenter);
            PlazaLabel(content, PlazaText("Cuida a tu Plaza", "Look after your Plaza"), new Rect(24, 84, 472, 38), 23, LobbyPaper, true, TextAnchor.MiddleCenter);
            var rules = PlazaLabel(content, PlazaText("• Trata a los demás con respeto. Sin acoso, odio ni amenazas.\n\n• No compartas datos personales, contactos, enlaces ni información privada.\n\n• Bloquea a quien te moleste y denuncia mensajes inapropiados. La persona que administra la Plaza puede moderarla.", "• Treat everyone with respect. No harassment, hate or threats.\n\n• Do not share personal details, contact information, links or private information.\n\n• Block people who bother you and report inappropriate messages. The Plaza’s owner can moderate it."), new Rect(32, 140, 456, 236), 19, PlazaCream);
            float rulesHeight = Mathf.Max(236, rules.preferredHeight);
            SetRect(rules.rectTransform, new Rect(32, 140, 456, rulesHeight));
            var agree = PlazaButton(content, "Plaza accept rules", PlazaText("ACEPTO LAS NORMAS", "I ACCEPT THE RULES"), new Rect(36, rulesHeight + 164, 448, 66), () => { if (!plazaBusy) PlazaAct("rules", "plaza-rules-1"); }, true, 23);
            content.sizeDelta = new Vector2(520, rulesHeight + 252);
            plazaMutationButtons.Add(agree);
        }

        void RefreshPlazaSendControl()
        {
            if (plazaMessageInput == null || plazaSendButton == null) return;
            plazaSendButton.interactable = plazaSnapshot != null && plazaSnapshot.Accepted && !plazaBusy && !plazaSending && !string.IsNullOrWhiteSpace(plazaMessageInput.text);
            // Keep the draft editable during a request. Native focus/caret/keyboard stay intact.
            if (plazaCharCount != null) plazaCharCount.text = plazaMessageInput.text.Length >= 140 ? plazaMessageInput.text.Length + "/180" : "";
        }

        void SendPlazaDraft()
        {
            if (plazaBusy || plazaSending || plazaSnapshot == null || !plazaSnapshot.Accepted || plazaMessageInput == null) return;
            string text = plazaMessageInput.text.Trim();
            if (text.Length == 0 || text.Length > 180) return;
            plazaPendingDraft = text; plazaBeforeSend = new HashSet<string>(plazaSnapshot.Messages.Select(m => m.Id), StringComparer.Ordinal); plazaSending = true;
            PlazaAct("send", text); RefreshPlazaSendControl();
        }

        readonly struct PlazaChatItem
        {
            public readonly PlazaMessage Message;
            public readonly PlazaEvent Notice;
            public PlazaChatItem(PlazaMessage message){Message=message;Notice=null;}
            public PlazaChatItem(PlazaEvent notice){Message=null;Notice=notice;}
            public string Id=>Notice?.Id??Message.Id;
            public long Time=>Notice?.Time??Message.Time;
        }

        string PlazaNoticeText(PlazaEvent entry)
        {
            string name=entry.Name;
            switch(entry.Kind)
            {
                case "join":return name+PlazaText(" se ha unido a la Plaza."," joined the Plaza.");
                case "leave":return name+PlazaText(" ha abandonado la Plaza."," left the Plaza.");
                case "kick":return name+PlazaText(" fue expulsado por "," was removed by ")+entry.By+".";
                case "below":
                    var n=PlazaNumber(entry.Minimum);
                    return name+(entry.Minimum==1?PlazaText(" bajó de una copa."," dropped below one trophy."):
                        PlazaText(" bajó de las "+n+" copas."," dropped below "+n+" trophies."));
                default:return "";
            }
        }

        void PositionPlazaNotice(PlazaEvent entry,ref float top)
        {
            if(!plazaMessageRows.TryGetValue(entry.Id,out var line))
            {
                var tint=entry.Kind=="join"?new Color32(180,234,212,255):
                    entry.Kind=="below"?new Color32(255,220,147,255):
                    entry.Kind=="kick"?new Color32(255,199,177,255):new Color32(207,229,238,255);
                line=new PlazaMessageRow();
                line.Root=PlazaPlate(plazaChatContent,"Plaza event "+entry.Id,new Rect(32,top,456,44),tint,16);
                line.Root.GetComponent<PlazaSurfaceGraphic>().raycastTarget=false;
                line.Body=PlazaLabel(line.Root,"",new Rect(12,6,432,32),17,PlazaInk,true,TextAnchor.MiddleCenter);
                line.Body.name="Plaza event caption";
                plazaMessageRows.Add(entry.Id,line);
            }
            line.Notice=entry;
            line.Body.text=PlazaNoticeText(entry);
            float h=Mathf.Max(40,Mathf.Ceil(line.Body.preferredHeight)+16);
            float width=Mathf.Clamp(Mathf.Ceil(line.Body.preferredWidth)+32,180,456);
            SetRect(line.Root,new Rect((520-width)*.5f,top,width,h));
            SetRect(line.Body.rectTransform,new Rect(12,5,width-24,h-10));
            line.Top=top;line.Height=h+14;
            top+=line.Height;
        }


        void SyncPlazaMessages()
        {
            if (plazaChatContent == null || plazaSnapshot == null) return;
            var members = plazaSnapshot.Members.ToDictionary(m => m.Id, StringComparer.Ordinal);
            var visible = plazaSnapshot.Events.Select(n=>new PlazaChatItem(n))
                .Concat(plazaSnapshot.Messages.Where(m=>members.ContainsKey(m.Author)).Select(m=>new PlazaChatItem(m)))
                .OrderBy(item=>item.Time).ToArray();
            float viewportHeight = plazaChatScroll.viewport.rect.height;
            bool changed = plazaChatLayoutHeight != viewportHeight || !plazaMessageOrder.SequenceEqual(visible.Select(m => m.Id), StringComparer.Ordinal);
            if (!changed) foreach (var item in visible)
            {
                var row = plazaMessageRows[item.Id];
                if(item.Notice!=null)
                {
                    if(row.Notice==null||row.Body.text!=PlazaNoticeText(item.Notice)){changed=true;break;}
                    continue;
                }
                var message=item.Message;
                var member=members[message.Author];
                if (row.Body.text != message.Text || row.Name.text != member.Name || row.AvatarId != member.Avatar || row.Message.Time != message.Time) { changed = true; break; }
            }
            if (!changed) return;
            float oldOffset = plazaChatContent.anchoredPosition.y;
            float oldHeight = plazaChatContent.rect.height;
            float previousViewport = plazaChatLayoutHeight >= 0 ? plazaChatLayoutHeight : viewportHeight;
            bool atBottom = oldHeight <= previousViewport || oldHeight - previousViewport - oldOffset <= 40;
            string anchor = null; float anchorDelta = 0;
            foreach (var row in plazaMessageRows.Values.OrderBy(r => r.Top))
                if (row.Top + row.Height >= oldOffset) { anchor = row.Notice?.Id ?? row.Message.Id; anchorDelta = oldOffset - row.Top; break; }
            var keep = new HashSet<string>(visible.Select(m => m.Id), StringComparer.Ordinal);
            foreach (string id in plazaMessageRows.Keys.Where(id => !keep.Contains(id)).ToArray())
            { var root = plazaMessageRows[id].Root; root.gameObject.SetActive(false); Destroy(root.gameObject); plazaMessageRows.Remove(id); }
            float top = 18;
            foreach (var item in visible)
            {
                if(item.Notice!=null){PositionPlazaNotice(item.Notice,ref top);continue;}
                var message=item.Message;
                if (!members.TryGetValue(message.Author, out var member)) continue;
                bool own = message.Author == plazaSnapshot.Self;
                if (!plazaMessageRows.TryGetValue(message.Id, out var row))
                {
                    row = CreatePlazaMessageRow(message.Id, own);
                    plazaMessageRows.Add(message.Id, row);
                }
                row.Message = message;
                row.Name.text = member.Name;
                row.Body.text = message.Text;
                row.Stamp.text = PlazaMessageTime(message.Time);
                if (row.AvatarId != member.Avatar) { ConfigurePlazaPortrait(row.Avatar, member.Avatar); row.AvatarId = member.Avatar; }
                float bodyHeight = Mathf.Max(26, row.Body.preferredHeight);
                float height = Mathf.Max(72, bodyHeight + 50);
                row.Top = top; row.Height = height + 18;
                SetRect(row.Root, new Rect(12, top, 496, height));
                SetRect(row.Bubble, new Rect(own ? 8 : 70, 0, 410, height));
                SetRect(row.Body.rectTransform, new Rect(15, 35, 380, bodyHeight + 3));
                top += row.Height;
            }
            plazaEmptyPanel.gameObject.SetActive(plazaMessageRows.Count == 0);
            float total = plazaMessageRows.Count == 0 ? 156 : top;
            plazaChatContent.sizeDelta = new Vector2(520, Mathf.Max(total, viewportHeight));
            float offset = atBottom ? Mathf.Max(0, total - viewportHeight) : anchor != null && plazaMessageRows.TryGetValue(anchor, out var anchorRow) ? anchorRow.Top + anchorDelta : oldOffset;
            // Set one geometry value, without replacing ScrollRect or a user's text selection.
            plazaChatContent.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, Mathf.Max(0, total - viewportHeight)));
            plazaChatLayoutHeight = viewportHeight; plazaMessageOrder.Clear(); plazaMessageOrder.AddRange(visible.Select(m => m.Id));
        }

        PlazaMessageRow CreatePlazaMessageRow(string id, bool own)
        {
            var row = new PlazaMessageRow();
            row.Root = Panel(plazaChatContent, "Plaza message " + id, new Rect(12, 0, 496, 80), Color.clear, false);
            row.Avatar = PlazaAvatar(row.Root, LobbyAvatarSelection.DefaultId, new Rect(own ? 440 : 0, 4, 56, 56));
            row.Bubble = PlazaPlate(row.Root, "Plaza message bubble", new Rect(own ? 8 : 70, 0, 410, 80), own ? PlazaMint : PlazaCream, 15);
            var face = row.Bubble.GetComponent<PlazaSurfaceGraphic>(); face.Tail = own ? 1 : -1;
            var button = row.Bubble.gameObject.AddComponent<Button>(); button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => OpenPlazaMessageMenu(row.Message));
            row.Name = PlazaLabel(row.Bubble, "", new Rect(15, 7, 292, 28), 20, own ? new Color32(14, 104, 84, 255) : new Color32(170, 82, 42, 255), true);
            row.Stamp = PlazaLabel(row.Bubble, "", new Rect(314, 10, 80, 23), 13, new Color32(66, 96, 117, 255), false, TextAnchor.MiddleRight);
            row.Body = PlazaLabel(row.Bubble, "", new Rect(15, 35, 380, 30), 20, PlazaInk);
            row.Body.verticalOverflow = VerticalWrapMode.Overflow;
            return row;
        }

        static string PlazaMessageTime(long unixMilliseconds)
        {
            try { return DateTimeOffset.FromUnixTimeMilliseconds(unixMilliseconds).ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture); }
            catch (ArgumentOutOfRangeException) { return ""; }
        }

        void OpenPlazaMembers()
        {
            OpenPlazaAccessMembers();
        }

        void SyncPlazaMembers()
        {
            SyncPlazaAccessMembers();
        }

        void OfferPlazaRank(PlazaMember member,string rank,float x,float width)
        {
            bool selected=member.Role==rank;
            var button=PlazaButton(plazaSheetCard,"Plaza rank "+rank,PlazaRankCaption(rank),
                new Rect(x,126,width,56),()=>ConfirmPlazaRank(member,rank),selected,19);
            button.interactable=!selected&&!plazaBusy;
            if(!selected)plazaMutationButtons.Add(button);
        }

        void ConfirmPlazaRank(PlazaMember member,string rank)
        {
            if(!PlazaOwner||plazaBusy||member.Id==plazaSnapshot.Self||member.Owner||member.Role==rank)return;
            var oldDeputy=plazaSnapshot.Members.FirstOrDefault(m=>m.Role=="deputy");
            string transfer=rank=="deputy" ? (oldDeputy!=null ?
                PlazaText(oldDeputy.Name+" pasará a ser miembro.",oldDeputy.Name+" will become a member.") :
                PlazaText("Podrá cambiar el acceso y el mínimo de copas. Será jefe si sales.","They can manage access and the trophy minimum and take over if you leave.")) :
                rank=="veteran"?PlazaText("Podrá aceptar o rechazar solicitudes.","They can approve or decline requests."):
                PlazaText("Dejará de gestionar solicitudes.","They can no longer manage requests.");
            var room=plazaSnapshot.Room;
            OpenPlazaSheet("confirm",PlazaText("CAMBIAR RANGO","CHANGE ROLE"),338);
            var title=PlazaLabel(plazaSheetCard,member.Name+"  ·  "+PlazaRankCaption(rank),new Rect(20,83,416,68),23,LobbyGold,true,TextAnchor.MiddleCenter);
            title.resizeTextForBestFit=true;title.resizeTextMinSize=16;title.resizeTextMaxSize=23;
            PlazaLabel(plazaSheetCard,transfer,new Rect(22,150,412,76),19,LobbyPaper,false,TextAnchor.MiddleCenter);
            var confirm=PlazaButton(plazaSheetCard,"Plaza rank confirm",PlazaText("CONFIRMAR","CONFIRM"),new Rect(24,248,408,62),()=>
            {
                if(plazaBusy||!PlazaOwner)return;
                bool current=room==plazaSnapshot.Room&&plazaSnapshot.Members.Any(m=>m.Id==member.Id&&m.Role==member.Role&&!m.Owner);
                if(rank=="deputy"&&oldDeputy?.Id!=plazaSnapshot.Members.FirstOrDefault(m=>m.Role=="deputy")?.Id)current=false;
                ClosePlazaSheet();
                if(current)PlazaAct(rank,target:member.Id);else OpenPlazaMembers();
            },true,21);
            plazaMutationButtons.Add(confirm);
        }

        void OpenPlazaMemberMenu(PlazaMember member)
        {
            if (member == null || plazaSnapshot == null || member.Id == plazaSnapshot.Self) return;
            string target = member.Id;
            bool owner = PlazaOwner;
            OpenPlazaSheet("member", member.Name, owner ? 380 : 248);
            if(owner && !member.Owner)
            {
                PlazaLabel(plazaSheetCard,PlazaText("RANGO","ROLE"),new Rect(22,82,412,38),18,LobbyGold,true,TextAnchor.MiddleCenter);
                OfferPlazaRank(member,"member",18,136);
                OfferPlazaRank(member,"veteran",160,136);
                OfferPlazaRank(member,"deputy",302,136);
            }
            var block = PlazaButton(plazaSheetCard, "Plaza block member", member.Blocked ? PlazaText("DESBLOQUEAR", "UNBLOCK") : PlazaText("BLOQUEAR", "BLOCK"), new Rect(24, owner ? 204 : 100, 408, 62), () => { if (plazaBusy) return; ClosePlazaSheet(); PlazaAct(member.Blocked ? "unblock" : "block", target: target); }, false, 23);
            plazaMutationButtons.Add(block);
            if (owner && !member.Owner)
            {
                var kick = PlazaButton(plazaSheetCard, "Plaza kick member", PlazaText("EXPULSAR DE LA PLAZA", "REMOVE FROM PLAZA"), new Rect(24, 286, 408, 62), () => ConfirmPlazaModeration("kick", target, member.Name), false, 21);
                plazaMutationButtons.Add(kick);
            }
        }

        void OpenPlazaMessageMenu(PlazaMessage message)
        {
            if (message == null || plazaSnapshot == null || !plazaSnapshot.Messages.Any(m => m.Id == message.Id)) return;
            bool own = message.Author == plazaSnapshot.Self, owner = PlazaOwner;
            // Authors cannot report themselves; non-owners have no delete action.
            if (own && !owner) return;
            OpenPlazaSheet("message", PlazaText("MENSAJE", "MESSAGE"), owner && !own ? 334 : 254);
            int y = 100;
            if (!own)
            {
                var report = PlazaButton(plazaSheetCard, "Plaza report message", PlazaText("DENUNCIAR MENSAJE", "REPORT MESSAGE"), new Rect(24, y, 408, 62), () => ConfirmPlazaModeration("report", message.Id, ""), false, 22);
                plazaMutationButtons.Add(report); y += 82;
            }
            if (owner)
            {
                var remove = PlazaButton(plazaSheetCard, "Plaza remove message", PlazaText("ELIMINAR MENSAJE", "DELETE MESSAGE"), new Rect(24, y, 408, 62), () => ConfirmPlazaModeration("remove", message.Id, ""), false, 22);
                plazaMutationButtons.Add(remove);
            }
        }

        void ConfirmPlazaLeave()
        {
            OpenPlazaSheet("leave", PlazaText("SALIR DE LA PLAZA", "LEAVE PLAZA"), 354);
            PlazaLabel(plazaSheetCard, PlazaText("Si eres jefe, el subjefe tomará tu lugar. Si no hay subjefe, lo hará el miembro más antiguo.", "If you lead this Plaza, the co-leader takes over. Otherwise the longest-serving remaining member succeeds you."), new Rect(30, 96, 396, 116), 20, LobbyPaper, false, TextAnchor.MiddleCenter);
            var leave = PlazaButton(plazaSheetCard, "Plaza confirm leave", PlazaText("CONFIRMAR SALIDA", "CONFIRM LEAVE"), new Rect(24, 250, 408, 62), () => { if (plazaBusy) return; ClosePlazaSheet(); PlazaAct("leave"); }, true, 23);
            plazaMutationButtons.Add(leave);
        }

        void ConfirmPlazaModeration(string action, string target, string memberName)
        {
            string heading = action == "report" ? PlazaText("DENUNCIAR MENSAJE", "REPORT MESSAGE") : action == "remove" ? PlazaText("ELIMINAR MENSAJE", "DELETE MESSAGE") : PlazaText("EXPULSAR MIEMBRO", "REMOVE MEMBER");
            OpenPlazaSheet("confirm", heading, 348);
            string body = action == "report" ? PlazaText("¿Quieres denunciar este mensaje como inapropiado?", "Report this message as inappropriate?") : action == "remove" ? PlazaText("Este mensaje dejará de verse en la Plaza. ¿Continuar?", "This message will no longer be visible in the Plaza. Continue?") : PlazaText("¿Quieres expulsar a «", "Remove “") + memberName + PlazaText("» de la Plaza?", "” from the Plaza?");
            PlazaLabel(plazaSheetCard, body, new Rect(30, 100, 396, 108), 21, LobbyPaper, false, TextAnchor.MiddleCenter);
            var confirm = PlazaButton(plazaSheetCard, "Plaza confirm moderation", PlazaText("CONFIRMAR", "CONFIRM"), new Rect(24, 244, 408, 62), () => { if (plazaBusy) return; ClosePlazaSheet(); PlazaAct(action, target: target); }, true, 23);
            plazaMutationButtons.Add(confirm);
        }

        void OpenPlazaFlagPicker(bool creating)
        {
            if (plazaBusy || !creating && !PlazaOwner) return;
            OpenPlazaSheet("flags", PlazaText("BANDERA DE LA PLAZA", "PLAZA FLAG"), 530);
            string[] es = { "Brote", "Llama", "Ola", "Luna", "Rayo", "Huella", "Corazón", "Ala", "Sol" };
            string[] en = { "Sprout", "Flame", "Wave", "Moon", "Bolt", "Paw", "Heart", "Wing", "Sun" };
            var scroll = PlazaScroll(plazaSheetCard, "Plaza flag scroll", new Rect(12, 86, 432, plazaSheetCard.rect.height - 104), out var content);
            content.sizeDelta = new Vector2(432, 424);
            int selected = creating ? plazaCreateFlag : plazaSnapshot.Flag;
            for (int i = 0; i < 9; i++)
            {
                int index = i;
                var choice = LobbyButton(content, "Plaza flag " + i, new Rect((i % 3) * 144 + 4, (i / 3) * 140, 136, 132), () =>
                {
                    if (plazaBusy) return;
                    ClosePlazaSheet();
                    if (creating)
                    {
                        plazaCreateFlag = index;
                        foreach (var graphic in plazaRoot.GetComponentsInChildren<PlazaFlagGraphic>(true))
                            if (graphic.name == "Plaza creation emblem" || graphic == plazaFlagGraphic) graphic.Configure(index);
                    }
                    else if (PlazaOwner) PlazaAct("flag", flag: index);
                }, selected == i);
                var graphic = Panel(choice, "Plaza flag artwork", new Rect(21, 3, 94, 94), Color.clear, false).gameObject.AddComponent<PlazaFlagGraphic>(); graphic.Configure(i);
                PlazaLabel(choice, GameText.Spanish ? es[i] : en[i], new Rect(4, 98, 128, 28), 18, selected == i ? PlazaInk : LobbyPaper, true, TextAnchor.MiddleCenter);
                plazaMutationButtons.Add(choice.GetComponent<Button>());
            }
        }

        void OpenPlazaSheet(string kind, string title, float desiredHeight)
        {
            ClosePlazaSheet();
            plazaMessageInput?.DeactivateInputField(); plazaNameInput?.DeactivateInputField(); plazaCodeInput?.DeactivateInputField(); plazaDescriptionInput?.DeactivateInputField();
            plazaSheetKind = kind; plazaSheetOwner = PlazaOwner;
            plazaSheet = PlazaPlate(plazaRoot, "Plaza sheet", new Rect(0, 0, 520, plazaHeight), new Color(0.025f, .065f, .11f, .94f), 18);
            float height = Mathf.Min(Mathf.Max(150, desiredHeight), plazaHeight - 20);
            plazaSheetCard = PlazaPlate(plazaSheet, "Plaza sheet card", new Rect(32, Mathf.Max(10, (plazaHeight - height) * .5f), 456, height), new Color32(17, 48, 73, 255), 20);
            PlazaPlate(plazaSheetCard, "Plaza sheet heading", new Rect(0, 0, 456, 70), new Color32(36, 101, 139, 255), 18);
            PlazaLabel(plazaSheetCard, title, new Rect(18, 6, 354, 34), 24, LobbyPaper, true);
            ConfigurePlazaSheetNotice();
            PlazaButton(plazaSheetCard, "Plaza close sheet", "×", new Rect(384, 12, 54, 48), ClosePlazaSheet, false, 29);
            plazaSheet.SetAsLastSibling();
        }

        void ClosePlazaSheet()
        {
            ClearPlazaAccessSheet();
            if (plazaSheet != null) { plazaSheet.gameObject.SetActive(false); plazaSheet.SetParent(null, false); Destroy(plazaSheet.gameObject); }
            plazaSheet = plazaSheetCard = null; plazaSheetKind = null;
            plazaMemberScroll = null; plazaMemberContent = null; plazaMemberRows.Clear();
            plazaMutationButtons.RemoveAll(button => button == null || !button.gameObject.activeInHierarchy);
        }

        void PlazaKeyboardChanged(float coveredPixels)
        {
            if (plazaRoot == null) return;
            plazaHeight = Mathf.Max(1, LobbyFooterTop - (LobbyTop + 70) - 6);
            SetRect(plazaRoot, new Rect(10, LobbyTop + 70, 520, plazaHeight));
            float bottom = LobbyFooterTop - 6;
            if (coveredPixels > 0)
            {
                // Screen pixels, relative to the actual game surface after any dynamic resolution change.
                float topInCanvas = ToCanvas(new Vector2(Screen.width * .5f, coveredPixels)).y;
                bottom = Mathf.Min(bottom, topInCanvas - 8);
            }
            plazaAvailableHeight = Mathf.Max(160, Mathf.Min(plazaHeight, bottom - (LobbyTop + 70)));
            LayoutPlaza();
            LayoutPlazaAccessSheet();
            if (plazaInRoom && plazaSnapshot != null && plazaSnapshot.Accepted) SyncPlazaMessages();
            // Keep a focused entry field in view without selecting it again or dismissing IME.
            if (plazaEntryScroll != null)
            {
                var focused = plazaNameInput != null && plazaNameInput.isFocused ? plazaNameInput : plazaDescriptionInput != null && plazaDescriptionInput.isFocused ? plazaDescriptionInput : plazaCodeInput != null && plazaCodeInput.isFocused ? plazaCodeInput : null;
                if (focused != null)
                {
                    float top = -plazaEntryScroll.content.InverseTransformPoint(focused.transform.position).y;
                    float fieldHeight = focused.GetComponent<RectTransform>().rect.height;
                    float offset = plazaEntryScroll.content.anchoredPosition.y;
                    float view = plazaEntryScroll.viewport.rect.height;
                    if (top + fieldHeight + 8 > offset + view) offset = top + fieldHeight + 8 - view;
                    if (top < offset) offset = top;
                    plazaEntryScroll.content.anchoredPosition = new Vector2(0, Mathf.Max(0, offset));
                }
            }
        }

        void LayoutPlaza()
        {
            if (plazaRoot == null) return;
            float height = Mathf.Max(160, plazaAvailableHeight);
            // Collapse only the local group header on a constrained IME viewport.
            // The composer and the native keyboard retain a useful strip of chat.
            bool compact = height < 320 && height < plazaHeight;
            plazaHeader.gameObject.SetActive(!compact);
            float headerHeight = compact ? 0 : 94;
            bool chat = plazaInRoom && plazaSnapshot != null && plazaSnapshot.Accepted;
            float bodyHeight = Mathf.Max(30, height - headerHeight - 34 - (chat ? 76 : 0));
            SetRect(plazaBody, new Rect(0, headerHeight, 520, bodyHeight));
            SetRect(plazaStatus.rectTransform, new Rect(14, height - 31, 362, 27));
            if (plazaRefreshButton != null) SetRect(plazaRefreshButton.GetComponent<RectTransform>(), new Rect(384, height - 33, 128, 33));
            if (plazaComposer != null) SetRect(plazaComposer, new Rect(0, height - 110, 520, 76));
            if (plazaChatScroll != null) SetRect(plazaChatScroll.GetComponent<RectTransform>(), new Rect(0, 0, 520, bodyHeight));
            if (plazaEntryScroll != null) SetRect(plazaEntryScroll.GetComponent<RectTransform>(), new Rect(0, 0, 520, bodyHeight));
            if (plazaRulesPanel != null)
            {
                SetRect(plazaRulesPanel, new Rect(0, 0, 520, bodyHeight));
                var rulesScroll = plazaRulesPanel.GetComponentInChildren<ScrollRect>(true);
                if (rulesScroll != null) SetRect(rulesScroll.GetComponent<RectTransform>(), new Rect(0, 0, 520, bodyHeight));
            }
        }

        RectTransform PlazaPlate(Transform parent, string name, Rect bounds, Color fill, float radius)
        {
            var rt = Panel(parent, name, bounds, Color.clear, false);
            var graphic = rt.gameObject.AddComponent<PlazaSurfaceGraphic>(); graphic.Fill = fill; graphic.Radius = radius;
            return rt;
        }
        Text PlazaLabel(Transform parent, string caption, Rect bounds, int size, Color tint, bool heading = false, TextAnchor alignment = TextAnchor.UpperLeft)
        {
            var label = Label(parent, caption, bounds, size, tint, heading ? FontStyle.Bold : FontStyle.Normal, alignment);
            // Captions are localized by PlazaText; public names are never translation keys.
            label.text = caption;
            label.supportRichText = false; label.raycastTarget = false;
            return label;
        }
        Button PlazaButton(Transform parent, string name, string caption, Rect bounds, Action action, bool primary, int size)
        {
            var root = LobbyButton(parent, name, bounds, action, primary);
            PlazaLabel(root, caption, new Rect(7, 5, bounds.width - 14, bounds.height - 10), size, primary ? PlazaInk : LobbyPaper, true, TextAnchor.MiddleCenter);
            return root.GetComponent<Button>();
        }
        InputField PlazaInput(Transform parent, string name, Rect bounds, string placeholder, int limit)
        {
            var field = PlazaPlate(parent, name, bounds, new Color32(255, 251, 241, 255), 12);
            var input = field.gameObject.AddComponent<InputField>();
            input.targetGraphic = field.GetComponent<PlazaSurfaceGraphic>();
            input.textComponent = PlazaLabel(field, "", new Rect(13, 6, bounds.width - 26, bounds.height - 12), 21, PlazaInk, false, TextAnchor.MiddleLeft);
            input.placeholder = PlazaLabel(field, placeholder, new Rect(13, 6, bounds.width - 26, bounds.height - 12), 17, new Color32(96, 120, 128, 255), false, TextAnchor.MiddleLeft);
            input.characterLimit = limit; input.lineType = InputField.LineType.SingleLine;
            input.contentType = InputField.ContentType.Standard; input.shouldHideMobileInput = false;
            input.caretColor = PlazaInk; input.customCaretColor = true;
            input.selectionColor = new Color(.20f, .62f, .73f, .4f);
            return input;
        }
        static void ConfigurePlazaPortrait(PlayerAvatarGraphic portrait, string id)
        {
            if (!portrait.Configure(id)) portrait.Configure(LobbyAvatarSelection.DefaultId);
            var frame = portrait.transform.parent.GetComponent<PlazaSurfaceGraphic>();
            if (frame != null)
            {
                frame.Fill = portrait.CharacterId == LobbyAvatarSelection.DefaultId ?
                    new Color32(59, 104, 116, 255) : new Color32(255, 224, 161, 255);
                frame.SetVerticesDirty();
            }
        }
        PlayerAvatarGraphic PlazaAvatar(Transform parent, string id, Rect bounds)
        {
            var frame = PlazaPlate(parent, "Plaza profile icon", bounds, new Color32(255, 224, 161, 255), 12);
            frame.GetComponent<PlazaSurfaceGraphic>().raycastTarget = false;
            var portrait = Panel(frame, "Plaza real portrait", new Rect(3, 3, bounds.width - 6, bounds.height - 6), Color.clear, false).gameObject.AddComponent<PlayerAvatarGraphic>();
            ConfigurePlazaPortrait(portrait, id);
            return portrait;
        }
        ScrollRect PlazaScroll(Transform parent, string name, Rect bounds, out RectTransform content, bool pager = false)
        {
            var root = HitArea(parent, name, bounds);
            var viewport = Panel(root, "Viewport", new Rect(0, 0, bounds.width, bounds.height), Color.clear, false);
            viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one; viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            viewport.gameObject.AddComponent<RectMask2D>();
            content = Panel(viewport, "Content", new Rect(0, 0, bounds.width, 1), Color.clear, false);
            ScrollRect scroll;
            if (pager) { var collection = root.gameObject.AddComponent<MenuCollectionScroll>(); collection.Owner = this; scroll = collection; }
            else scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false; scroll.vertical = true;
            scroll.viewport = viewport; scroll.content = content; scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true; scroll.decelerationRate = .10f; scroll.scrollSensitivity = 32;
            return scroll;
        }
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PlazaSurfaceGraphic : MaskableGraphic
    {
        public Color Fill = Color.white;
        public float Radius = 14;
        public int Tail;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); var r = rectTransform.rect; var tint = Fill * color;
            LobbyControlFace.Round(mesh, r, Radius, tint, tint);
            if (Tail != 0)
            {
                float x = Tail < 0 ? r.xMin : r.xMax;
                float y = r.yMax - 19;
                int first = mesh.currentVertCount;
                mesh.AddVert(new Vector2(x - Tail * 2, y + 7), tint, Vector2.zero);
                mesh.AddVert(new Vector2(x + Tail * 9, y), tint, Vector2.zero);
                mesh.AddVert(new Vector2(x - Tail * 2, y - 9), tint, Vector2.zero);
                mesh.AddTriangle(first, first + 1, first + 2);
            }
        }
    }

    // One untouched atlas: matches the nine CSS windows of the approved Plaza.html.
    // No subassets, texture duplication, re-encoding or shared texture/filter mutation.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PlazaFlagGraphic : MaskableGraphic
    {
        Texture2D atlas;
        int index;
        public int FlagIndex => index;
        public override Texture mainTexture => atlas != null ? atlas : Texture2D.whiteTexture;
        public void Configure(int flag)
        {
            int clamped = Mathf.Clamp(flag, 0, 8);
            if (atlas != null && index == clamped) return;
            index = clamped; raycastTarget = false;
            if (atlas == null) atlas = Resources.Load<Texture2D>("MonsterPouch/UI/Lobby/plaza-flags");
            SetAllDirty();
        }
        public static Rect AtlasUv(int flag)
        {
            flag = Mathf.Clamp(flag, 0, 8);
            const float size = 1f / 3.135f;
            float[] columns = { .0316f, .5f, .9684f }, rows = { .0129f, .4778f, .9474f };
            float x = (1 - size) * columns[flag % 3];
            float top = (1 - size) * rows[flag / 3];
            return new Rect(x, 1 - top - size, size, size);
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); if (atlas == null) return;
            var r = rectTransform.rect; float size = Mathf.Min(r.width, r.height);
            r = new Rect(r.center - Vector2.one * size * .5f, Vector2.one * size);
            Rect uv = AtlasUv(index);
            mesh.AddVert(new Vector2(r.xMin, r.yMin), color, new Vector2(uv.xMin, uv.yMin));
            mesh.AddVert(new Vector2(r.xMin, r.yMax), color, new Vector2(uv.xMin, uv.yMax));
            mesh.AddVert(new Vector2(r.xMax, r.yMax), color, new Vector2(uv.xMax, uv.yMax));
            mesh.AddVert(new Vector2(r.xMax, r.yMin), color, new Vector2(uv.xMax, uv.yMin));
            mesh.AddTriangle(0, 1, 2); mesh.AddTriangle(0, 2, 3);
        }
    }

    // One folded paper plane, in local vector coordinates. The button owns all taps.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PlazaPlaneGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = rectTransform.rect;
            Vector2 P(float x, float y) => new Vector2(r.xMin + x * r.width / 45, r.yMax - y * r.height / 42);
            void Facet(Vector2 a, Vector2 b, Vector2 c, Color32 tint)
            {
                int i = mesh.currentVertCount;
                mesh.AddVert(a, tint, Vector2.zero); mesh.AddVert(b, tint, Vector2.zero); mesh.AddVert(c, tint, Vector2.zero);
                mesh.AddTriangle(i, i + 1, i + 2);
            }
            Color32 ink = new Color32(19, 51, 77, 255);
            var tip = P(44, 1);
            Facet(P(0, 17), tip, P(15, 25), ink);
            Facet(P(12, 22), tip, P(14, 39), ink);
            Facet(P(14, 39), tip, P(26, 30), ink);
            Facet(P(14, 26), tip, P(35, 41), ink);
            Facet(P(6, 17.5f), P(38, 5.5f), P(14, 22), new Color32(255, 255, 250, 255));
            Facet(P(14, 22), P(38, 5.5f), P(16, 34), new Color32(54, 121, 165, 255));
            Facet(P(16, 34), P(19, 25), P(23, 28), new Color32(140, 207, 231, 255));
            Facet(P(18, 25), P(40, 6), P(33.5f, 36.5f), new Color32(221, 248, 255, 255));
            Facet(P(18, 25), P(40, 6), P(24, 23), Color.white);
        }
    }

    // Selecting the button dismisses some Android keyboards on touch-down.
    // Keep the hit target under the finger until Unity dispatches the click or drag cancel.
    public sealed class PlazaSendPress : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler
    {
        internal PlazaKeyboardLayout Layout;
        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) { if (Layout != null) Layout.SendingPress = true; }
        public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) { Release(); }
        void OnDisable() { Release(); }
        void OnApplicationPause(bool paused) { if (paused) Release(); }
        void Release() { if (Layout != null) Layout.SendingPress = false; }
    }

    public sealed class PlazaKeyboardLayout : MonoBehaviour
    {
        RectTransform canvasRoot, view;
        Action<float> changed;
        Rect lastSafe, lastCanvas;
        Vector2Int lastScreen;
        float lastHeight = -1;
        internal bool SendingPress;
        internal void Configure(RectTransform canvas, RectTransform root, Action<float> callback)
        { canvasRoot = canvas; view = root; changed = callback; }
        internal void Release() { changed = null; canvasRoot = view = null; }
        void LateUpdate()
        {
            if (view == null || canvasRoot == null || changed == null || SendingPress) return;
            var screen = new Vector2Int(Screen.width, Screen.height);
            float covered = AndroidGameWindow.KeyboardPixels(screen.y);
            if (lastHeight == covered && lastSafe == Screen.safeArea && lastScreen == screen && lastCanvas == canvasRoot.rect) return;
            lastHeight = covered; lastSafe = Screen.safeArea; lastScreen = screen; lastCanvas = canvasRoot.rect;
            changed(covered);
        }
        void OnDestroy() { Release(); }
    }
}
