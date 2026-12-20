using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using BudsTrayApp.Core.Protocol;
using BudsTrayApp.Core.Services;

namespace BudsTrayApp.Core.Transport.Windows;

[SupportedOSPlatform("windows")]
public sealed class SppTransport : IPodTransport
{
    private IntPtr _socket = IntPtr.Zero;
    private IntPtr _connectingSocket = IntPtr.Zero;
    private readonly object _lock = new();
    private readonly byte[] _recvBuf = new byte[512];
    private readonly List<byte> _framer = new();
    private readonly IFrameCodec _codec = new SppFrameCodec();
    private readonly IDeviceLocator _locator;
    private int _connectGeneration;
    private bool _disposed;

    public SppTransport(IDeviceLocator locator) { _locator = locator; }

    public string? DeviceName { get; private set; }
    public string? LastError { get; private set; }
    public bool IsConnected { get; private set; }

    public event Action<PodFrame>? FrameReceived;
    public event Action? Disconnected;

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int WSAStartup(ushort version, IntPtr data);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int WSACleanup();

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern IntPtr socket(int af, int type, int protocol);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int connect(IntPtr s, IntPtr addr, int addrLen);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int send(IntPtr s, byte[] buf, int len, int flags);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int recv(IntPtr s, byte[] buf, int len, int flags);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int closesocket(IntPtr s);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int setsockopt(IntPtr s, int level, int optname, ref int optval, int optlen);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int getsockopt(IntPtr s, int level, int optname, ref int optval, ref int optlen);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int ioctlsocket(IntPtr s, int cmd, ref uint argp);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int select(int nfds, IntPtr readfds, ref FdSet writefds, ref FdSet exceptfds, ref TimeVal timeout);

    [DllImport("ws2_32.dll")]
    private static extern int WSAGetLastError();

    private const int AF_BTH = 32;
    private const int SOCK_STREAM = 1;
    private const int BTHPROTO_RFCOMM = 3;
    private static readonly IntPtr InvalidSocket = new(-1);

    private const int SOL_SOCKET = 0xFFFF;
    private const int SO_RCVTIMEO = 0x1006;
    private const int SO_ERROR = 0x1007;
    private const int WSAEWOULDBLOCK = 10035;
    private const int WSAETIMEDOUT = 10060;
    private const int FIONBIO = unchecked((int)0x8004667E);
    private const int RecvTimeoutMs = 400;
    private const int ConnectTimeoutMs = 500;

    [StructLayout(LayoutKind.Sequential)]
    private struct TimeVal
    {
        public int tv_sec;
        public int tv_usec;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FdSet
    {
        public uint fd_count;
        public IntPtr fd_array0;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct SockAddrBth
    {
        public ushort family;
        public ulong btAddr;
        public Guid serviceClassId;
        public uint port;
    }

    private static readonly object WsaStartLock = new();
    private static int _wsaStarted;

    private static void EnsureWsaStarted()
    {
        if (Volatile.Read(ref _wsaStarted) != 0) return;
        lock (WsaStartLock)
        {
            if (_wsaStarted != 0) return;
            var wsaPtr = Marshal.AllocHGlobal(512);
            try
            {
                int result = WSAStartup(0x0202, wsaPtr);
                if (result != 0)
                    throw new InvalidOperationException($"WSAStartup failed: {Wsa(result)}");
                Volatile.Write(ref _wsaStarted, 1);
            }
            finally { Marshal.FreeHGlobal(wsaPtr); }
        }
    }

    public bool Connect()
    {
        int generation = Interlocked.Increment(ref _connectGeneration);
        try
        {
            Log.D("BT", "Connect: Start (Winsock SPP Fallback)");
            EnsureWsaStarted();
            CloseSockets(invalidateAttempt: false);

            var swLoc = System.Diagnostics.Stopwatch.StartNew();
            var (addr, name) = _locator.Locate();
            Log.D("BT", $"Connect: Locate took {swLoc.ElapsedMilliseconds}ms -> addr={addr:X12} name=\"{name}\"");
            if (addr == 0)
            {
                LastError = "Paired device not found";
                Log.Result("BT", "Connect", false, LastError);
                return false;
            }
            DeviceName = name ?? ("Earbuds " + addr.ToString("X12"));
            Log.D("BT", $"Connect: Target addr={addr:X12} name=\"{DeviceName}\"");

            IntPtr sock = TryConnectRaw(addr, OppoProtocol.OppoSppUuid, 0);
            if (sock == IntPtr.Zero) sock = TryConnectRaw(addr, Guid.Empty, 15);
            if (sock == IntPtr.Zero) sock = TryConnectRaw(addr, Guid.Empty, 1);
            if (sock == IntPtr.Zero)
            {
                CloseSockets(invalidateAttempt: false);
                LastError = generation == Volatile.Read(ref _connectGeneration)
                    ? "Winsock RFCOMM fallback failed (tried UUID SDP, ch 15, ch 1)"
                    : "Winsock RFCOMM connect cancelled";
                Log.Result("BT", "Connect", false, LastError);
                return false;
            }

            lock (_lock)
            {
                if (generation != _connectGeneration) { closesocket(sock); return false; }
                _socket = sock;
            }

            int rcvTimeout = RecvTimeoutMs;
            setsockopt(_socket, SOL_SOCKET, SO_RCVTIMEO, ref rcvTimeout, sizeof(int));

            _framer.Clear();
            IsConnected = true;
            LastError = null;
            Log.Result("BT", "Connect", true, $"name=\"{DeviceName}\"");
            return true;
        }
        catch (Exception e)
        {
            LastError = e.Message;
            Log.Ex("BT", "Connect", e);
            return false;
        }
    }

    private void CloseSockets(bool invalidateAttempt = true)
    {
        if (invalidateAttempt) Interlocked.Increment(ref _connectGeneration);
        lock (_lock)
        {
            if (_socket != IntPtr.Zero)
            {
                closesocket(_socket);
                _socket = IntPtr.Zero;
            }
            if (_connectingSocket != IntPtr.Zero)
            {
                closesocket(_connectingSocket);
                _connectingSocket = IntPtr.Zero;
            }
        }
    }

    private IntPtr TryConnectRaw(ulong btAddr, Guid serviceUuid, uint port)
    {
        string uuidTag = serviceUuid == Guid.Empty ? "empty" : serviceUuid.ToString("D")[..8];
        string label = $"TryConnect(addr={btAddr:X12}, uuid={uuidTag}, port={port})";
        var sw = System.Diagnostics.Stopwatch.StartNew();

        IntPtr sock = socket(AF_BTH, SOCK_STREAM, BTHPROTO_RFCOMM);
        if (sock == InvalidSocket || sock == IntPtr.Zero) { Log.Result("BT", $"{label} socket()", false, Wsa(WSAGetLastError())); return IntPtr.Zero; }
        Log.D("BT", $"{label} new socket=0x{sock.ToInt64():X}");

        var sa = new SockAddrBth { family = AF_BTH, btAddr = btAddr, serviceClassId = serviceUuid, port = port };
        var saPtr = Marshal.AllocHGlobal(Marshal.SizeOf(sa));
        Marshal.StructureToPtr(sa, saPtr, false);
        bool connected = false;
        try
        {
            uint nb = 1; ioctlsocket(sock, FIONBIO, ref nb);
            int res = connect(sock, saPtr, Marshal.SizeOf(sa));
            if (res == 0) { Log.Result("BT", label, true, $"Connected immediately ({sw.ElapsedMilliseconds}ms)"); connected = RestoreBlocking(sock); }
            else if (WSAGetLastError() != WSAEWOULDBLOCK) { Log.Result("BT", label, false, $"connect failed ({sw.ElapsedMilliseconds}ms)"); return IntPtr.Zero; }
            else
            {
                var wfds = new FdSet { fd_count = 1, fd_array0 = sock };
                var efds = new FdSet { fd_count = 1, fd_array0 = sock };
                var tv = new TimeVal { tv_sec = ConnectTimeoutMs / 1000, tv_usec = (ConnectTimeoutMs % 1000) * 1000 };
                int sel = select(0, IntPtr.Zero, ref wfds, ref efds, ref tv);
                if (sel <= 0) { Log.Result("BT", label, false, "select timeout/failed"); return IntPtr.Zero; }
                int soErr = 0, soLen = sizeof(int);
                if (getsockopt(sock, SOL_SOCKET, SO_ERROR, ref soErr, ref soLen) != 0 || soErr != 0) { Log.Result("BT", label, false, "SO_ERROR"); return IntPtr.Zero; }
                Log.Result("BT", label, true, $"took {sw.ElapsedMilliseconds}ms");
                connected = RestoreBlocking(sock);
            }
        }
        finally { Marshal.FreeHGlobal(saPtr); }
        if (connected) return sock;
        closesocket(sock);
        return IntPtr.Zero;
    }

    private static string Wsa(int code)
    {
        var name = Log.DescribeWsaOrWin32(code);
        return name != null ? $"WSAErr={code}({name})" : $"WSAErr={code}";
    }

    private static bool RestoreBlocking(IntPtr sock)
    {
        uint blocking = 0;
        ioctlsocket(sock, FIONBIO, ref blocking);
        return true;
    }

    public void Send(ushort cmd, byte[] payload)
    {
        var bytes = _codec.Encode(cmd, payload);
        lock (_lock)
        {
            if (_socket == IntPtr.Zero)
            {
                Log.D("BT", $"Send cmd=0x{cmd:X4} failed: socket closed");
                return;
            }
            int sent = send(_socket, bytes, bytes.Length, 0);
            if (sent < 0)
                Log.Result("BT", $"Send cmd=0x{cmd:X4} ({bytes.Length}B)", false, Wsa(WSAGetLastError()));
            else
                Log.D("BT", $"Send cmd=0x{cmd:X4} payload={payload?.Length ?? 0}B -> {sent}B");
        }
    }

    public void Poll(int timeoutMs)
    {
        if (_socket == IntPtr.Zero) return;
        var endTime = DateTime.UtcNow.AddMilliseconds(timeoutMs);

        while (DateTime.UtcNow < endTime)
        {
            int got = recv(_socket, _recvBuf, _recvBuf.Length, 0);
            if (got == 0) { Log.D("BT", "Poll: Remote closed connection (recv=0)"); OnDisconnected(); return; }
            if (got < 0)
            {
                int err = WSAGetLastError();
                if (err == WSAETIMEDOUT || err == WSAEWOULDBLOCK) return;
                Log.D("BT", $"Poll: recv error {Wsa(err)}, triggering disconnected");
                OnDisconnected();
                return;
            }

            Log.D("BT", $"Poll: recv {got}B");
            for (int i = 0; i < got; i++)
            {
                _framer.Add(_recvBuf[i]);
                while (_codec.TryDecode(_framer, out var frame))
                {
                    Log.D("BT", $"Poll: Decoded frame cmd=0x{frame.Cmd:X4} payload={frame.Payload.Length}B");
                    FrameReceived?.Invoke(frame);
                }
            }
        }
    }

    private void OnDisconnected()
    {
        Log.D("BT", "OnDisconnected: Link disconnected");
        IsConnected = false;
        CloseSockets();
        Disconnected?.Invoke();
    }

    public void Close()
    {
        IsConnected = false;
        CloseSockets();
    }

    public void Dispose()
    {
        if (_disposed) return;
        Close();
        _disposed = true;
    }
}
