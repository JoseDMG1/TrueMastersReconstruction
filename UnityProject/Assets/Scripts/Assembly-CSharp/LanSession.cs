using System.Collections.Generic;
using System.Net.Sockets;
using UnityEngine;

// The LAN lobby lives over StartMenu and owns one transport through the scene change.
[DefaultExecutionOrder(-150)]
public sealed class LanSession : MonoBehaviour
{
    private enum Phase { Browse, Waiting, Connecting, Handshake, Selecting, Loading, Playing, Returning, Finished, Interrupted, Leaving }
    internal bool PointerOnPrompt => ui != null && ui.PointerOnPrompt;
    internal bool ReturningToSelection => phase == Phase.Returning;
    public static LanSession Current { get; private set; }
    public static bool Guest => Current && !Current.host;
    internal System.Func<InputSet> ReadControls = LocalControls.ReadPlayerOne;
    public readonly string[] fighters = { "Sora", "Amon" };
    public int Stage { get; private set; }
    internal int Speed { get; private set; } = 1;
    internal int Minutes { get; private set; } = 3;
    private static readonly float[] scales = { 1.15f, 1.275f, 1.4f };
    public InputSet GuestInput { get; private set; } = new InputSet();
    private readonly InputSet held = new InputSet();
    private float lastInput;
    private readonly bool[] ready = new bool[2];
    private readonly List<string> roster = new List<string>();
    private Phase phase;
    private StarMenuManager menu;
    private LanDiscovery discovery;
    private LanLobby ui;
    private TCPConnection tcp;
    private LanBattle battle;
    private bool host, previousBackground, localLoaded, remoteLoaded, lost;
    private float deadline, heartbeat;
    private string roomId;
    private int requestId, requester = -1;
    private float requestUntil, hideNoticeAt;
    private bool accepted;
    private int round;
    private readonly bool[] rematch = new bool[2];
    internal enum ResultAction { RematchReady, SelectFighters, StartRematch }
    private int Me => host ? 0 : 1;
    private static float Now => Time.realtimeSinceStartup;

    public static void Open(StarMenuManager menu)
    {
        if (Current) return;
        var go = new GameObject("LanSession");
        DontDestroyOnLoad(go);
        Current = go.AddComponent<LanSession>();
        Current.Initialize(menu);
    }

    private void Initialize(StarMenuManager owner)
    {
        previousBackground = Application.runInBackground;
        Application.runInBackground = true;
        menu = owner;
        menu.multiplayer_UI.SetActive(false);
        roster.AddRange(CharactersManager.i.playableCharacters);
        roster.Remove("?");
        tcp = gameObject.AddComponent<TCPConnection>();
        tcp.onClientConnected.AddListener(address =>
        {
            discovery.Withdraw();
            phase = Phase.Handshake;
            deadline = Now + 5f;
        });
        tcp.onConnect.AddListener(address =>
        {
            if (!tcp.Connected) { Browse("No se pudo entrar. Comprueba la red o el firewall de Windows."); return; }
            phase = Phase.Handshake;
            deadline = Now + 5f;
            tcp.CreateAndSendMessage(NetFastEvent.JoinRoom, LanDiscovery.Protocol, roomId, fighters[1]);
        });
        tcp.onMessageReceived.AddListener(Receive);
        ui = new LanLobby(this);
        Browse("");
    }

    private void Browse(string message)
    {
        tcp.CloseConnection();
        phase = Phase.Browse;
        ready[0] = ready[1] = false;
        fighters[0] = "Sora";
        fighters[1] = "Amon";
        Stage = 0;
        Speed = 1;
        Minutes = 3;
        ui.Browse(message);
        try
        {
            if (discovery == null) discovery = new LanDiscovery(ui.Rooms);
            discovery.Clear();
        }
        catch (SocketException) { ui.Browse("No se pudo abrir el puerto UDP 47777. Comprueba el firewall de Windows."); }
    }

    internal void Create()
    {
        if (phase != Phase.Browse) return;
        if (discovery == null) { Browse("Vuelve a intentar crear la sala."); return; }
        host = true;
        tcp.StartServer(7777);
        if (!tcp.Listening) tcp.StartServer(0);
        if (!tcp.Listening) { Browse("No se pudo abrir la sala en este equipo."); return; }
        discovery.Advertise(tcp.port);
        roomId = discovery.Id;
        phase = Phase.Waiting;
        ui.Notice("Sala de " + System.Environment.MachineName, "Esperando a otro jugador en la red local...", "Cancelar");
    }

    internal void Join(LanDiscovery.Room room)
    {
        if (phase != Phase.Browse) return;
        host = false;
        phase = Phase.Connecting;
        roomId = room.id;
        ui.Notice("Conectando", room.name, "Cancelar");
        tcp.ConnectToHost(room.address, room.port);
    }

    internal void Back()
    {
        if (phase == Phase.Browse)
        {
            menu.ShowMultiplayerUI(true);
            Close();
        }
        else if (phase == Phase.Returning && localLoaded) Browse("");
        else if (phase == Phase.Finished || phase == Phase.Interrupted || phase == Phase.Playing) LevelChanger.i.MainMenu();
        else if (phase == Phase.Selecting || phase == Phase.Connecting || phase == Phase.Waiting || phase == Phase.Handshake)
            Browse("");
    }

    private void Select()
    {
        phase = Phase.Selecting;
        deadline = Now + 12f;
        ready[0] = ready[1] = false;
        ui.Selection(host);
        ShowChoices();
    }

    private void ShowChoices() => ui.Refresh(fighters, ready, Stage, ready[Me]);

    internal enum Option { Fighter, Map, Speed, Time }

    internal void Cycle(int step, Option option)
    {
        if (phase != Phase.Selecting || ready[Me] || (option != Option.Fighter && !host)) return;
        switch (option)
        {
            case Option.Map: Stage = (Stage + step + 7) % 7; break;
            case Option.Speed: Speed = (Speed + step + scales.Length) % scales.Length; break;
            case Option.Time: Minutes = 3 + (Minutes - 3 + 2 * step + 8) % 8; break;
            case Option.Fighter:
                fighters[Me] = roster[(roster.IndexOf(fighters[Me]) + step + roster.Count) % roster.Count];
                break;
        }
        SendChoice();
    }

    internal void Ready()
    {
        if (phase != Phase.Selecting || ready[Me]) return;
        ready[Me] = true;
        SendChoice();
    }

    private void SendChoice()
    {
        tcp.CreateAndSendMessage(host ? NetFastEvent.HostCharacterSelected : NetFastEvent.GuestCharacterSelected,
            fighters[Me], ready[Me], Stage, Speed, Minutes);
        ShowChoices();
        TryStart();
    }

    private void TryStart()
    {
        if (!host || !ready[0] || !ready[1]) return;
        tcp.SendShortMessage(NetFastEvent.SceneChange);
        Load();
    }

    private void Load()
    {
        round++;
        phase = Phase.Loading;
        deadline = Now + 45f;
        localLoaded = remoteLoaded = false;
        GuestInput = new InputSet();
        held.x = held.y = 0;
        held.a = held.b = held.s = false;
        discovery?.Dispose();
        discovery = null;
        ui.Hide();
        SystemManager.i.ChangePlayingMode(GameMode.LocalMultiplayer);
        LevelChanger.i.FadeToLevel(5);
    }

    private static bool ValidFighter(string value) => value != "?" && CharactersManager.i.characters.Contains(value);

    // Only the host issues a vote number and commits the scene change. A late
    // response cannot approve a newer request, even across consecutive rounds.
    private enum Vote { Request, HostAsked, GuestAsked, Accept, Decline, Expired, Confirm }

    private void SendVote(Vote vote) => tcp.CreateAndSendMessage(NetFastEvent.PlayAgain, requestId, (int)vote);

    internal void RequestSelection()
    {
        if (phase != Phase.Playing || requester >= 0 || Score.score.battleFinish) return;
        if (host) BeginVote(0);
        else SendVote(Vote.Request);
    }

    private void BeginVote(int player)
    {
        if (host)
        {
            requestId++;
            SendVote(player == 0 ? Vote.HostAsked : Vote.GuestAsked);
        }
        requester = player;
        accepted = player == Me;
        requestUntil = Now + 15f;
        hideNoticeAt = 0;
        ui.Prompt(accepted ? "Solicitud enviada. Esperando al rival..." : "¿Volver a elegir personajes?", !accepted);
    }

    internal void Respond(bool yes)
    {
        if (phase != Phase.Playing || requester != 1 - Me || accepted) return;
        accepted = yes;
        if (host) ResolveVote(yes ? Vote.Confirm : Vote.Decline);
        else
        {
            SendVote(yes ? Vote.Accept : Vote.Decline);
            ui.Hide();
        }
    }

    private void ReceiveVote(byte[] data)
    {
        var fields = tcp.ParseMessage(data, NetFastEvent.PlayAgain, ParamType.Int, ParamType.Int);
        if (fields == null) return;
        int id = (int)fields[0];
        var vote = (Vote)(int)fields[1];
        if (host)
        {
            if (vote == Vote.Request && requester < 0 && !Score.score.battleFinish) BeginVote(1);
            else if (id == requestId && requester == 0 && (vote == Vote.Accept || vote == Vote.Decline))
                ResolveVote(vote == Vote.Accept ? Vote.Confirm : Vote.Decline);
        }
        else if (id > requestId && (vote == Vote.HostAsked || vote == Vote.GuestAsked))
        {
            requestId = id;
            BeginVote(vote == Vote.HostAsked ? 0 : 1);
        }
        else if (id == requestId && requester >= 0 &&
            (vote == Vote.Decline || vote == Vote.Expired || (vote == Vote.Confirm && accepted)))
            ResolveVote(vote);
    }

    private void ResolveVote(Vote result)
    {
        if (host) SendVote(result);
        requester = -1;
        accepted = false;
        if (result != Vote.Confirm)
        {
            ui.Prompt(result == Vote.Expired ? "La solicitud ha caducado." : "Solicitud rechazada.", false);
            hideNoticeAt = Now + 2.5f;
            return;
        }
        ReturnToSelection();
    }

    private void ReturnToSelection()
    {
        phase = Phase.Returning;
        deadline = Now + 45f;
        localLoaded = remoteLoaded = false;
        battle = null;
        ui.Hide();
        // The LAN selector lives over StartMenu. Unload the old fight, keeping
        // this session, its TCP channel, both characters and all room settings.
        LevelChanger.i.FadeToLevel(1);
    }

    private void TryReopen()
    {
        if (localLoaded && remoteLoaded) Select();
    }

    private void Receive(byte[] data)
    {
        if (data.Length == 0 || phase == Phase.Leaving) return;
        var code = (NetFastEvent)data[0];
        if (phase == Phase.Handshake)
        {
            var fields = tcp.ParseMessage(data, host ? NetFastEvent.JoinRoom : NetFastEvent.RoomJoined,
                ParamType.String, ParamType.String, ParamType.String);
            if (fields == null || (string)fields[0] != LanDiscovery.Protocol || (string)fields[1] != roomId ||
                !ValidFighter((string)fields[2])) { Browse("La sala ya no está disponible."); return; }
            fighters[1 - Me] = (string)fields[2];
            if (host) tcp.CreateAndSendMessage(NetFastEvent.RoomJoined, LanDiscovery.Protocol, roomId, fighters[0]);
            Select();
        }
        else if (phase == Phase.Selecting && code == (host ? NetFastEvent.GuestCharacterSelected : NetFastEvent.HostCharacterSelected))
        {
            var choice = tcp.ParseMessage(data, code, ParamType.String, ParamType.Bool, ParamType.Int, ParamType.Int, ParamType.Int);
            if (choice == null || !ValidFighter((string)choice[0]) || ready[1 - Me]) return;
            if (!host)
            {
                int map = (int)choice[2], speed = (int)choice[3], minutes = (int)choice[4];
                if (map < 0 || map > 6 || speed < 0 || speed >= scales.Length ||
                    minutes < 3 || minutes > 9 || minutes % 2 == 0) return;
                Stage = map;
                Speed = speed;
                Minutes = minutes;
            }
            fighters[1 - Me] = (string)choice[0];
            ready[1 - Me] = (bool)choice[1];
            ShowChoices();
            TryStart();
        }
        else if (!host && phase == Phase.Selecting && ready[0] && ready[1] && code == NetFastEvent.SceneChange) Load();
        else if (phase == Phase.Loading && code == NetFastEvent.StartCounter) remoteLoaded = true;
        else if (phase == Phase.Playing && code == NetFastEvent.PlayAgain) ReceiveVote(data);
        else if (phase == Phase.Finished && code == NetFastEvent.LanResultAction) ReceiveResultAction(data);
        else if (phase == Phase.Returning && tcp.ParseShortMessage(data, NetFastEvent.GoToCharacterSelection))
        {
            remoteLoaded = true;
            TryReopen();
        }
        else if (phase == Phase.Playing && host && code == NetFastEvent.GuestInputs)
        {
            var input = tcp.ParseMessage(data, code, ParamType.Float, ParamType.Float, ParamType.Bool, ParamType.Bool, ParamType.Bool);
            if (input == null) return;
            lastInput = Now;
            held.x = (float)input[0];
            held.y = (float)input[1];
            // Preserve short presses even when press and release arrive in one frame.
            GuestInput.a |= held.a = (bool)input[2];
            GuestInput.b |= held.b = (bool)input[3];
            GuestInput.s |= held.s = (bool)input[4];
        }
        else if (!host && phase == Phase.Playing && code == NetFastEvent.PlayersPositions) battle.Read(data);
        else if (!host && phase == Phase.Playing && code == NetFastEvent.Score)
        {
            var result = tcp.ParseMessage(data, code, ParamType.Int, ParamType.Int, ParamType.Int);
            if (result != null) Finish((int)result[0], (int)result[1], (int)result[2]);
        }
        if (phase == Phase.Selecting || phase == Phase.Playing || phase == Phase.Finished) deadline = Now + 12f;
    }

    private void Update()
    {
        if (phase == Phase.Leaving || phase == Phase.Interrupted) return;
        if (phase == Phase.Browse || phase == Phase.Waiting)
        {
            try { discovery?.Tick(Now, phase == Phase.Browse); }
            catch (SocketException) { Browse("Error de red. Comprueba tu conexión LAN."); }
            if (phase == Phase.Waiting && !tcp.Listening) Browse("No se pudo mantener la sala abierta.");
            return;
        }
        if (phase == Phase.Connecting) return;
        if (!tcp.Connected || Now > deadline || lost)
        {
            if (menu && phase != Phase.Loading && !LoadingScreen.i.loading)
            {
                lost = false;
                Browse("Se perdió la conexión con el otro jugador.");
                return;
            }
            lost = true;
            if (!LoadingScreen.i.loading)
            {
                phase = Phase.Interrupted;
                ui.Notice("Partida interrumpida", "Se perdió la conexión con el otro jugador.", "Volver");
            }
            return;
        }
        if (phase == Phase.Handshake) return;
        if (Now >= heartbeat)
        {
            tcp.SendShortMessage(NetFastEvent.LagPulse);
            heartbeat = Now + 1f;
        }
        if (phase == Phase.Returning && !localLoaded && !LoadingScreen.i.loading)
        {
            menu = FindAnyObjectByType<StarMenuManager>();
            if (!menu) return;
            menu.base_UI.SetActive(false);
            menu.multiplayer_UI.SetActive(false);
            localLoaded = true;
            ui.Notice("Selección de personajes", "Esperando al otro jugador...", "Salir");
            tcp.SendShortMessage(NetFastEvent.GoToCharacterSelection);
            TryReopen();
        }
        if (phase == Phase.Loading && GameController.i && !LoadingScreen.i.loading)
        {
            if (!localLoaded)
            {
                localLoaded = true;
                tcp.SendShortMessage(NetFastEvent.StartCounter);
            }
            if (!remoteLoaded) return;
            phase = Phase.Playing;
            deadline = Now + 12f;
            Time.timeScale = scales[Speed];
            battle = new LanBattle(GameController.i, tcp);
            GameController.i.StartCounter();
        }
        if (phase != Phase.Playing) return;
        if (host && requester >= 0 && Now >= requestUntil) ResolveVote(Vote.Expired);
        if (hideNoticeAt > 0 && Now >= hideNoticeAt)
        {
            hideNoticeAt = 0;
            ui.Hide();
        }
        if (!host)
            battle.SendControls(GameController.i.gameStarted && !GameController.i.LanMenuOpen ? ReadControls() : new InputSet());
        else
        {
            GuestInput.x = held.x;
            GuestInput.y = held.y;
            if (Now - lastInput > .5f)
            {
                GuestInput.x = GuestInput.y = 0;
                GuestInput.a = GuestInput.b = GuestInput.s = false;
            }
        }
    }

    private void LateUpdate()
    {
        if (phase != Phase.Playing) return;
        battle.Tick(host);
        GuestInput.a = held.a;
        GuestInput.b = held.b;
        GuestInput.s = held.s;
    }

    public void Finish(int winner, int left, int right)
    {
        if (phase != Phase.Playing) return;
        requester = -1;
        if (host) tcp.CreateAndSendMessage(NetFastEvent.Score, winner, left, right);
        phase = Phase.Finished;
        deadline = Now + 12f;
        rematch[0] = rematch[1] = false;
        Score.score.battleFinish = true;
        ui.Results(winner < 0 ? "Empate" : winner == Me ? "¡Ganaste!" : "Ganó tu rival",
            fighters[0] + "   " + left + "   -   " + right + "   " + fighters[1]);
    }

    internal void RequestRematch()
    {
        if (phase != Phase.Finished || rematch[Me]) return;
        rematch[Me] = true;
        ui.RematchStatus(rematch[Me], rematch[1 - Me]);
        SendResultAction(ResultAction.RematchReady);
        TryRematch();
    }

    internal void ChooseFighters()
    {
        if (phase != Phase.Finished) return;
        SendResultAction(ResultAction.SelectFighters);
        if (host) ReturnToSelection();
        else ui.WaitForSelection();
    }

    private void SendResultAction(ResultAction action) =>
        tcp.CreateAndSendMessage(NetFastEvent.LanResultAction, round, (int)action);

    private void ReceiveResultAction(byte[] data)
    {
        var fields = tcp.ParseMessage(data, NetFastEvent.LanResultAction, ParamType.Int, ParamType.Int);
        if (fields == null || (int)fields[0] != round) return;
        switch ((ResultAction)(int)fields[1])
        {
            case ResultAction.RematchReady:
                rematch[1 - Me] = true;
                ui.RematchStatus(rematch[Me], rematch[1 - Me]);
                TryRematch();
                break;
            case ResultAction.SelectFighters:
                if (host) ChooseFighters();
                else ReturnToSelection();
                break;
            case ResultAction.StartRematch:
                if (!host && rematch[Me] && rematch[1 - Me]) Load();
                break;
        }
    }

    private void TryRematch()
    {
        if (!host || !rematch[0] || !rematch[1]) return;
        SendResultAction(ResultAction.StartRematch);
        Load();
    }

    public void Close()
    {
        phase = Phase.Leaving;
        discovery?.Dispose();
        discovery = null;
        tcp.CloseConnection();
        Application.runInBackground = previousBackground;
        Current = null;
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        discovery?.Dispose();
        if (Current == this) Current = null;
    }
}
