using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

internal sealed class LanLobby
{
    private static readonly Color Ink = new Color32(10, 23, 43, 255);
    private static readonly Color Panel = new Color32(26, 48, 76, 255);
    private static readonly Color Muted = new Color32(171, 202, 226, 255);
    private static readonly Color Mint = new Color32(89, 230, 196, 255);
    private readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    private readonly LanSession session;
    private readonly RectTransform root;
    private RectTransform content;
    private Text empty, status, title;
    private Button ready, rematch, chooseFighters;
    private readonly Text[] names = new Text[2], states = new Text[2];
    private readonly Image[] faces = new Image[2];
    private readonly List<Button> arrows = new List<Button>();
    private Image stage;
    private Text mapLabel, speedLabel, timeLabel;
    private static readonly string[] speedNames = { "Lenta", "Normal", "Rápida" };
    private RectTransform prompt;

    public LanLobby(LanSession session)
    {
        this.session = session;
        var go = new GameObject("LAN", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root = (RectTransform)go.transform;
        root.SetParent(session.transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 900;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        go.AddComponent<Image>().color = Ink;
    }

    private static RectTransform Box(Transform parent, string id, float x, float y, float w, float h)
    {
        var rect = (RectTransform)new GameObject(id, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
        return rect;
    }

    private Text Label(Transform parent, string value, float x, float y, float w, int size, Color color)
    {
        var text = Box(parent, "Label", x, y, w, size * 1.6f).gameObject.AddComponent<Text>();
        text.font = font;
        text.color = color;
        text.fontStyle = FontStyle.Bold;
        text.fontSize = size;
        text.resizeTextForBestFit = true;
        text.resizeTextMaxSize = size;
        text.resizeTextMinSize = 14;
        text.alignment = TextAnchor.MiddleCenter;
        text.supportRichText = false;
        text.raycastTarget = false;
        text.text = value;
        return text;
    }

    private Button Action(Transform parent, string id, string label, float x, float y, float width,
        UnityAction click, bool primary = false)
    {
        var rect = Box(parent, id, x, y, width, 60);
        var bg = rect.gameObject.AddComponent<Image>();
        bg.color = primary ? Mint : new Color32(47, 77, 109, 255);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = bg;
        button.onClick.AddListener(click);
        Label(rect, label, 0, 0, width - 14, 25, primary ? Ink : Color.white);
        return button;
    }

    private void Clear(bool fullScreen)
    {
        root.gameObject.SetActive(true);
        root.GetComponent<Image>().enabled = fullScreen;
        arrows.Clear();
        foreach (Transform child in root)
        {
            child.gameObject.SetActive(false);
            Object.Destroy(child.gameObject);
        }
    }

    private void Reset(string heading, string back)
    {
        Clear(true);
        title = Label(root, heading, 0, 286, 790, 43, Color.white);
        Action(root, "Back", back, -516, 286, 174, session.Back);
        Box(root, "Rule", 0, 228, 1200, 2).gameObject.AddComponent<Image>().color = Panel;
        status = Label(root, "", 0, -208, 1180, 22, Muted);
    }

    private Button Footer(string id, string label, UnityAction click)
    {
        var button = Action(root, id, label, 0, 72, 342, click, true);
        var rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0);
        return button;
    }

    public void Browse(string message)
    {
        Reset("Salas en LAN", "Volver");
        status.text = message;
        var area = Box(root, "Rooms", 0, 23, 1200, 372);
        area.gameObject.AddComponent<Image>().color = new Color32(15, 31, 54, 255);
        area.gameObject.AddComponent<RectMask2D>();
        var scroll = area.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = area;
        scroll.horizontal = false;
        scroll.scrollSensitivity = 42;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        content = scroll.content = Box(area, "List", 0, 0, 1200, 0);
        content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, 1);
        empty = Label(area, "No hay ninguna sala activa ahora.", 0, 0, 1060, 31, Muted);
        Footer("Create", "Crear una sala", session.Create);
    }

    public void Rooms(List<LanDiscovery.Room> rooms)
    {
        foreach (Transform row in content) Object.Destroy(row.gameObject);
        empty.gameObject.SetActive(rooms.Count == 0);
        content.sizeDelta = new Vector2(1200, rooms.Count * 94);
        int index = 0;
        foreach (var room in rooms)
        {
            var row = Box(content, "Room", 0, -43 - 94 * index++, 1200, 86);
            row.anchorMin = row.anchorMax = new Vector2(.5f, 1);
            row.gameObject.AddComponent<Image>().color = Panel;
            Label(row, room.name, -245, 0, 630, 28, Color.white).alignment = TextAnchor.MiddleLeft;
            Label(row, "1 / 2 jugadores", 222, 0, 270, 23, Muted);
            Action(row, "Join", "Unirse", 480, 0, 190, () => session.Join(room), true);
        }
    }

    public void Notice(string heading, string message, string button)
    {
        Reset(heading, button);
        Label(root, message, 0, 0, 1120, 34, Mint);
    }

    public void Results(string heading, string score)
    {
        Clear(true);
        var card = Box(root, "Result", 0, 0, 620, 575);
        card.gameObject.AddComponent<Image>().color = Panel;
        Label(card, heading, 0, 221, 560, 52, Color.white);
        Label(card, score, 0, 149, 560, 34, Mint);
        rematch = Action(card, "Rematch", "Volver a jugar", 0, 45, 420, session.RequestRematch, true);
        chooseFighters = Action(card, "Reselect", "Volver a elegir personajes", 0, -28, 420, session.ChooseFighters);
        Action(card, "Back", "Volver al menú principal", 0, -101, 420, session.Back);
        status = Label(card, "", 0, -197, 560, 22, Muted);
    }

    public void RematchStatus(bool mine, bool rival)
    {
        if (!chooseFighters.interactable) return;
        rematch.interactable = !mine;
        status.text = mine ? (rival ? "Iniciando revancha…" : "Esperando al otro jugador…") :
            (rival ? "El otro jugador quiere volver a jugar." : "");
    }

    public void WaitForSelection()
    {
        rematch.interactable = chooseFighters.interactable = false;
        status.text = "Volviendo a la selección de personajes…";
    }

    public void Prompt(string message, bool respond)
    {
        Clear(false);
        prompt = Box(root, "SelectionRequest", -20, 28, 410, respond ? 132 : 62);
        prompt.anchorMin = prompt.anchorMax = prompt.pivot = new Vector2(1, 0);
        prompt.anchoredPosition = new Vector2(-20, 28);
        var bg = prompt.gameObject.AddComponent<Image>();
        bg.color = Panel;
        bg.raycastTarget = false;
        Label(prompt, message, 0, respond ? 37 : 0, 382, 22, Color.white);
        if (!respond) return;
        Action(prompt, "Decline", "Rechazar", -98, -24, 182, () => session.Respond(false));
        Action(prompt, "Accept", "Aceptar", 98, -24, 182, () => session.Respond(true), true);
    }

    public bool PointerOnPrompt => prompt && prompt.gameObject.activeInHierarchy &&
        RectTransformUtility.RectangleContainsScreenPoint(prompt, Input.mousePosition);

    private Text Setting(bool host, string id, string caption, float y, LanSession.Option option)
    {
        if (host)
        {
            arrows.Add(Action(root, "Previous" + id, "<", -139, y, 56, () => session.Cycle(-1, option)));
            arrows.Add(Action(root, "Next" + id, ">", 139, y, 56, () => session.Cycle(1, option)));
        }
        Label(root, caption, 0, y + 15, 210, 16, Muted);
        return Label(root, "", 0, y - 11, 210, 25, Color.white);
    }

    public void Selection(bool host)
    {
        Reset("Elige tu personaje", "Salir");
        for (int p = 0; p < 2; p++)
        {
            bool mine = host == (p == 0);
            var card = Box(root, "Player" + p, p == 0 ? -390 : 390, 20, 392, 370);
            card.gameObject.AddComponent<Image>().color = Panel;
            Label(card, mine ? "TÚ" : "RIVAL", 0, 148, 300, 22, mine ? Mint : Muted);
            faces[p] = Box(card, "Portrait", 0, 30, 162, 162).gameObject.AddComponent<Image>();
            names[p] = Label(card, "", 0, -86, 340, 33, Color.white);
            states[p] = Label(card, "", 0, -141, 340, 22, Mint);
            if (!mine) continue;
            arrows.Add(Action(card, "Previous", "<", -143, 30, 62, () => session.Cycle(-1, LanSession.Option.Fighter)));
            arrows.Add(Action(card, "Next", ">", 143, 30, 62, () => session.Cycle(1, LanSession.Option.Fighter)));
        }
        stage = Box(root, "Stage", 0, 130, 334, 150).gameObject.AddComponent<Image>();
        stage.preserveAspect = true;
        mapLabel = Setting(host, "Map", "MAPA", 11, LanSession.Option.Map);
        speedLabel = Setting(host, "Speed", "VELOCIDAD", -62, LanSession.Option.Speed);
        timeLabel = Setting(host, "Time", "TIEMPO LÍMITE", -135, LanSession.Option.Time);
        status.text = host ? "Configura la partida antes de pulsar Listo." :
            "El anfitrión configura la partida. Ambos deben pulsar Listo para empezar.";
        ready = Footer("Ready", "Listo", session.Ready);
    }

    public void Refresh(string[] fighters, bool[] confirmed, int map, bool locked)
    {
        for (int p = 0; p < 2; p++)
        {
            names[p].text = fighters[p];
            var icon = Resources.Load<GameObject>("CharactersIcons/" + fighters[p]);
            faces[p].sprite = icon ? icon.GetComponent<Image>().sprite : null;
            states[p].text = confirmed[p] ? "Listo" : "Eligiendo...";
        }
        mapLabel.text = (map + 1).ToString();
        speedLabel.text = speedNames[session.Speed];
        timeLabel.text = session.Minutes + " min";
        stage.sprite = Resources.Load<Sprite>("Images/Stages/" + map);
        foreach (var arrow in arrows) arrow.interactable = !locked;
        ready.interactable = !locked;
        if (locked) ready.GetComponentInChildren<Text>().text = "Esperando al rival...";
    }

    public void Hide() => root.gameObject.SetActive(false);
}
