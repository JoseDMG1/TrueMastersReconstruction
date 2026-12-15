#if DEBUG || UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// Opt-in Windows two-process test. Use separate log and capture paths for each peer.
public sealed class LanProbe : MonoBehaviour
{
    private bool host;
    private string prefix, step = "menu";
    private float expires;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-lanProbe");
        if (index < 0 || index + 2 >= args.Length) return;
        var obj = new GameObject("LanProbe");
        DontDestroyOnLoad(obj);
        Application.runInBackground = true;
        var probe = obj.AddComponent<LanProbe>();
        probe.host = args[index + 1] == "host";
        probe.prefix = args[index + 2];
        probe.expires = Time.realtimeSinceStartup + 150;
    }

    private void Update()
    {
        if (Time.realtimeSinceStartup > expires) Fail("timeout");
    }

    private void Fail(string reason)
    {
        Debug.LogError("LAN_FAIL " + step + " " + reason);
        Application.Quit(1);
    }

    private static Button Find(string name) =>
        LanSession.Current.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name);

    private static bool Shows(string value) =>
        LanSession.Current.GetComponentsInChildren<Text>().Any(t => t.text == value);

    private void Click(string name) => ClickButton(Find(name));

    private void ClickButton(Button button)
    {
        Canvas.ForceUpdateCanvases();
        var events = EventSystem.current;
        var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var rect = (RectTransform)button.transform;
        var pointer = new PointerEventData(events) { position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)) };
        var hits = new System.Collections.Generic.List<RaycastResult>();
        events.RaycastAll(pointer, hits);
        if (hits.Count == 0 || hits[0].gameObject.GetComponentInParent<Button>() != button)
        { Fail("button covered " + button.name + " by " + (hits.Count == 0 ? "none" : hits[0].gameObject.name)); return; }
        if ((button.name == "Accept" || button.name == "Decline") &&
            hits.Skip(1).Any(hit => hit.gameObject.GetComponentInParent<Button>()))
        { Fail("overlapping button " + button.name); return; }
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
    }

    private static Button BoundButton(string method) => FindObjectsByType<Button>(FindObjectsInactive.Exclude)
        .First(b => Enumerable.Range(0, b.onClick.GetPersistentEventCount()).Any(i => b.onClick.GetPersistentMethodName(i) == method));

    private IEnumerator Request()
    {
        ClickButton(BoundButton("OpenExitMenu"));
        yield return new WaitForSecondsRealtime(.6f);
        yield return Capture("exit");
        ClickButton(BoundButton("PlayAgain"));
    }

    private IEnumerator Capture(string name)
    {
        step = name;
        Debug.Log("LAN_STEP " + step);
        yield return new WaitForSecondsRealtime(.25f);
        ScreenCapture.CaptureScreenshot(prefix + "-" + name + ".png");
        yield return new WaitForSecondsRealtime(.25f);
    }

    private IEnumerator Start()
    {
        StarMenuManager menu;
        while (!(menu = FindAnyObjectByType<StarMenuManager>()) || LoadingScreen.i.loading) yield return null;
        Screen.SetResolution(1024, 576, false);
        yield return new WaitForSecondsRealtime(1);
        menu.Online2Players();
        menu.multiplayer_UI.transform.Find("Local").GetComponent<Button>().onClick.Invoke();
        yield return null;
        if (!Find("Create")) { Fail("missing create"); yield break; }
        if (host)
        {
            if (Find("Join") || !Shows("No hay ninguna sala activa ahora.")) { Fail("empty list"); yield break; }
            yield return Capture("empty");
            Click("Create");
            yield return Capture("waiting");
            Click("Back");
            yield return null;
            Click("Create");
        }
        else
        {
            step = "discovery";
            while (!Find("Join")) yield return null;
            yield return Capture("rooms");
            if (Shows("No hay ninguna sala activa ahora.")) { Fail("unexpected empty label"); yield break; }
            Click("Join");
        }
        step = "selection";
        while (!Find("Ready")) yield return null;
        yield return null;
        var session = LanSession.Current;
        var connection = session.GetComponent<TCPConnection>();
        if (host)
        {
            Click("NextMap");
            Click("NextSpeed");
            Click("NextTime");
        }
        else
        {
            if (Find("NextTime") || Find("NextSpeed")) { Fail("guest settings"); yield break; }
            Click("Previous");
        }
        while (session.Stage != 1 || session.fighters[1] != "Diana" || session.Minutes != 5 || session.Speed != 2) yield return null;
        yield return Capture("selection");
        Click("Ready");
        step = "battle";
        while (!GameController.i || !GameController.i.gameStarted) yield return null;
        var game = GameController.i;
        if (!Mathf.Approximately(Time.timeScale, 1.4f) || Score.score.time != 300)
        { Fail("first settings " + Time.timeScale + " / " + Score.score.time); yield break; }
        if (!game.guestPlayer.name.StartsWith("Diana") || !game.hostPlayer.name.StartsWith("Sora") ||
            game.GetComponent<LocalOfflineSplitScreen>() || game.guestPlayer.GetComponent<AI>().enabled)
        { Fail("fighters"); yield break; }
        Debug.Log("LAN_STEP arena " + StageController.i.stage.name);
        var start = game.guestPlayer.transform.position;
        if (!host) LanSession.Current.ReadControls = () => new InputSet { y = 1f };
        yield return new WaitForSecondsRealtime(1.2f);
        if (!host) LanSession.Current.ReadControls = () => new InputSet();
        yield return new WaitForSecondsRealtime(.3f);
        float distance = Vector3.Distance(start, game.guestPlayer.transform.position);
        Debug.Log("LAN_STEP guest travel " + distance + " at " + game.guestPlayer.transform.position);
        if (distance < 2f) { Fail("no guest travel"); yield break; }
        yield return Capture("battle");
        if (!host) LanSession.Current.ReadControls = () => new InputSet { a = true };
        step = "attack";
        float until = Time.unscaledTime + 3f;
        bool attacking = false;
        while (!attacking && Time.unscaledTime < until)
        {
            var state = game.guestPlayer.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0);
            attacking = state.IsName("BasicAttack") || state.IsName("BasicAttack2");
            yield return null;
        }
        if (!attacking) { Fail("guest attack"); yield break; }
        if (!host) LanSession.Current.ReadControls = () => new InputSet();
        yield return Capture("attack");
        step = "decline";
        if (host) yield return Request();
        else
        {
            while (!Find("Decline")) yield return null;
            yield return Capture("prompt");
            Click("Decline");
        }
        while (!Shows("Solicitud rechazada.")) yield return null;
        if (GameController.i != game || !connection.Connected) { Fail("decline changed game"); yield break; }
        yield return Capture("declined");
        step = "accept";
        if (!host) yield return Request();
        else
        {
            while (!Find("Accept")) yield return null;
            yield return Capture("prompt");
            Click("Accept");
        }
        step = "reselection";
        while (!Find("Ready")) yield return null;
        yield return Capture("reselection");
        if (session != LanSession.Current || !connection.Connected || !Find("Ready").interactable ||
            session.Stage != 1 || session.Speed != 2 || session.Minutes != 5 || session.fighters[1] != "Diana")
        { Fail("lost session or settings"); yield break; }
        yield return new WaitForSecondsRealtime(.3f);
        if (host) { Click("NextSpeed"); Click("NextTime"); }
        else Click("Next");
        while (session.Minutes != 7 || session.Speed != 0 || session.fighters[1] != "Amon") yield return null;
        Click("Ready");
        step = "second battle";
        while (!GameController.i || !GameController.i.gameStarted) yield return null;
        game = GameController.i;
        if (!Mathf.Approximately(Time.timeScale, 1.15f) || Score.score.time != 420 || !game.guestPlayer.name.StartsWith("Amon"))
        { Fail("second settings " + Time.timeScale + " / " + Score.score.time); yield break; }
        yield return Capture("second");
        if (host)
        {
            game.hostPlayer.GetComponent<DamageOnCollision>().GetDamage(2);
            Score.score.enemyPoints = 1;
            Score.score.UpdateScore();
            Score.score.time = 3;
        }
        step = "score";
        while (game.hostPlayer.GetComponent<DamageOnCollision>().Damage < 2 || Score.score.enemyPoints != 1 ||
            Score.score.time > 3) yield return null;
        step = "finish";
        while (!Shows(host ? "Ganó tu rival" : "¡Ganaste!")) yield return null;
        yield return Capture("result");
        if (!Find("Rematch") || !Find("Reselect") || !Find("Back"))
        { Fail("missing result actions"); yield break; }
        if (Find("Back").GetComponentInChildren<Text>().text != "Volver al menú principal")
        { Fail("incorrect main menu label"); yield break; }
        if (host) Click("Rematch");
        yield return new WaitForSecondsRealtime(host ? .4f : 1.6f);
        if (GameController.i != game || LoadingScreen.i.loading)
        { Fail("one rematch vote started a fight"); yield break; }
        if (!host)
        {
            if (!Shows("El otro jugador quiere volver a jugar."))
            { Fail("missing rematch status"); yield break; }
            Click("Rematch");
        }

        step = "rematch";
        while (!GameController.i || GameController.i == game || !GameController.i.gameStarted) yield return null;
        game = GameController.i;
        if (session != LanSession.Current || !connection.Connected || session.Stage != 1 ||
            !game.hostPlayer.name.StartsWith("Sora") || !game.guestPlayer.name.StartsWith("Amon") ||
            !Mathf.Approximately(Time.timeScale, 1.15f) || Score.score.time != 420 ||
            Score.score.playerPoints != 0 || Score.score.enemyPoints != 0 ||
            game.hostPlayer.GetComponent<DamageOnCollision>().Damage != 0)
        { Fail("rematch did not preserve settings or reset combat"); yield break; }
        yield return Capture("rematch");

        // Either player can return both peers to selection from the results.
        for (int chooser = 0; chooser < 2; chooser++)
        {
            bool chosenByHost = chooser == 1;
            step = chosenByHost ? "host reselect" : "guest reselect";
            if (host) Score.score.time = 1;
            while (!Find("Reselect")) yield return null;
            yield return Capture(chosenByHost ? "host-reselect-result" : "guest-reselect-result");
            if (host == chosenByHost) Click("Reselect");
            while (!Find("Ready")) yield return null;
            if (session != LanSession.Current || !connection.Connected || !Find("Ready").interactable ||
                Find("Accept") || session.Stage != 1 || session.Speed != 0 || session.Minutes != 7 ||
                session.fighters[0] != "Sora" || session.fighters[1] != "Amon")
            { Fail("reselection did not preserve room and clear readiness"); yield break; }
            yield return Capture(chosenByHost ? "host-reselect" : "guest-reselect");
            Click("Ready");
            while (!GameController.i || GameController.i == game || !GameController.i.gameStarted) yield return null;
            game = GameController.i;
        }

        step = "main menu";
        if (host) Score.score.time = 1;
        while (!Find("Reselect")) yield return null;
        yield return Capture("exit-result");
        if (host)
        {
            while (connection.Connected || Find("Reselect")) yield return null;
            if (!Shows("Partida interrumpida") || !Find("Back"))
            { Fail("missing exit after disconnect"); yield break; }
            yield return Capture("rival-left");
        }
        Click("Back");
        while (!FindAnyObjectByType<StarMenuManager>() || LoadingScreen.i.loading) yield return null;
        if (LanSession.Current) { Fail("session still alive"); yield break; }
        Debug.Log("LAN_PASS");
        Application.Quit();
    }
}
#endif
