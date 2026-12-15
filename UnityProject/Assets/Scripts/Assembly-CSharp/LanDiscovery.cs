using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

// Only open rooms advertise. Use the datagram source, never a reported IP address.
internal sealed class LanDiscovery : IDisposable
{
    private const int Port = 47777;
    internal const string Protocol = "TM-LAN-4";
    internal sealed class Room
    {
        public string id, name, address;
        public int port;
        public float expires;
    }

    private readonly UdpClient socket = new UdpClient(AddressFamily.InterNetwork);
    private readonly List<IPEndPoint> targets = new List<IPEndPoint>();
    private readonly List<Room> rooms = new List<Room>();
    private readonly Action<List<Room>> display;
    private float nextAnnouncement;
    private byte[] announcement, goodbye;
    public string Id { get; private set; }

    public LanDiscovery(Action<List<Room>> display)
    {
        this.display = display;
        try
        {
            socket.ExclusiveAddressUse = false;
            socket.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            socket.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
            socket.EnableBroadcast = true;
        }
        catch { socket.Close(); throw; }
    }

    public void Advertise(int port)
    {
        targets.Clear();
        targets.Add(new IPEndPoint(IPAddress.Broadcast, Port));
        // Limited broadcast alone often goes to a virtual adapter on Windows.
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var ip in adapter.GetIPProperties().UnicastAddresses)
                {
                    if (ip.Address.AddressFamily != AddressFamily.InterNetwork || ip.IPv4Mask == null) continue;
                    var mask = ip.IPv4Mask.GetAddressBytes();
                    var bytes = ip.Address.GetAddressBytes();
                    if (mask[3] >= 254) continue;
                    for (int i = 0; i < bytes.Length; i++) bytes[i] |= (byte)~mask[i];
                    var target = new IPEndPoint(new IPAddress(bytes), Port);
                    if (!targets.Contains(target)) targets.Add(target);
                }
            }
        }
        catch (NetworkInformationException) { }
        catch (NotImplementedException) { }
        Id = Guid.NewGuid().ToString("N");
        string prefix = Protocol + "|" + Id + "|";
        announcement = Encoding.UTF8.GetBytes(prefix + port + "|" + Environment.MachineName);
        goodbye = Encoding.UTF8.GetBytes(prefix + "0|");
        nextAnnouncement = 0;
    }

    private void Send(byte[] data)
    {
        foreach (var target in targets)
        {
            try { socket.Send(data, data.Length, target); }
            catch (SocketException) { } // Adapter went offline. Try the next interface.
        }
    }

    public void Withdraw()
    {
        if (announcement == null) return;
        Send(goodbye);
        announcement = null;
    }

    public void Tick(float now, bool browsing)
    {
        if (announcement != null && now >= nextAnnouncement)
        {
            Send(announcement);
            nextAnnouncement = now + .75f;
        }
        bool changed = rooms.RemoveAll(room => room.expires < now) > 0;
        for (int i = 0; i < 64 && socket.Available > 0; i++)
        {
            IPEndPoint source = null;
            var bytes = socket.Receive(ref source);
            if (!browsing || bytes.Length > 160) continue;
            string[] fields = Encoding.UTF8.GetString(bytes).Split('|');
            if (fields.Length != 4 || fields[0] != Protocol || !Guid.TryParseExact(fields[1], "N", out _) ||
                !int.TryParse(fields[2], out int port) || port < 0 || port > 65535) continue;
            Room room = rooms.Find(r => r.id == fields[1]);
            if (port == 0)
            {
                if (room != null) changed |= rooms.Remove(room);
                continue;
            }
            if (fields[3].Length == 0 || fields[3].Length > 63 || Array.Exists(fields[3].ToCharArray(), char.IsControl)) continue;
            if (room == null)
            {
                if (rooms.Count >= 100) continue;
                room = new Room { id = fields[1], name = fields[3], port = port, address = source.Address.ToString() };
                rooms.Add(room);
                changed = true;
            }
            room.expires = now + 3f;
        }
        if (browsing && changed) display(rooms);
    }

    public void Clear()
    {
        Withdraw();
        rooms.Clear();
        display(rooms);
    }

    public void Dispose()
    {
        Withdraw();
        socket.Close();
    }
}
