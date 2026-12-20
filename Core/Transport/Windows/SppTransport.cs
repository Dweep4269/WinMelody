using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using BudsTrayApp.Core.Protocol;
using BudsTrayApp.Core.Services;

namespace BudsTrayApp.Core.Transport.Windows;

/// <summary>
/// Winsock RFCOMM fallback transport. Tries the ordered OPPO RFCOMM service UUID candidates via
/// SDP (official UUID first, previous UUID on failure) and then raw RFCOMM channels 15/1.
/// Uses the shared OPOv1 0xAA link codec.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SppTransport : IPodTransport, ISequencedPodTransport
{
    private IntPtr _socket = IntPtr.Zero;
    private IntPtr _connectingSocket = IntPtr.Zero;
    private readonly object _socketLock = new();
    private readonly object _codecLock = new();
    private readonly byte[] _receiveChunk = new byte[512];
    private readonly List<byte> _receiveBuffer = new();
    private readonly OpoLinkCodec _codec = new(OpoLinkCodec.SppDefaultFrameSize);
    private readonly IDeviceLocator _locator;
    private int _connectGeneration;
    private bool _disposed;

    public SppTransport(IDeviceLocator locator)
    {
        _locator = locator ?? throw new ArgumentNullException(nameof(locator));
    }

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
    private const int ReceiveTimeoutMs = 400;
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
            var wsaData = Marshal.AllocHGlobal(512);
            try
            {
                int result = WSAStartup(0x0202, wsaData);
                if (result != 0)
                    throw new InvalidOperationException($"WSAStartup failed: {FormatWsa(result)}");
                Volatile.Write(ref _wsaStarted, 1);
            }
            finally
            {
                Marshal.FreeHGlobal(wsaData);
            }
        }
    }

    public bool Connect()
    {
        int generation = Interlocked.Increment(ref _connectGeneration);
        try
        {
            Log.D("BT", "Connect: start Winsock SPP fallback");
            EnsureWsaStarted();
            CloseSockets(invalidateAttempt: false);

            var locateWatch = System.Diagnostics.Stopwatch.StartNew();
            var (addr, name) = _locator.Locate();
            Log.D("BT", $"Connect: locate took {locateWatch.ElapsedMilliseconds}ms -> addr={addr:X12} name=\"{name}\"");
            if (addr == 0)
            {
                LastError = "Paired device not found";
                Log.Result("BT", "Connect", false, LastError);
                return false;
            }

            DeviceName = string.IsNullOrEmpty(name) ? "Earbuds " + addr.ToString("X12") : name;
            Log.D("BT", $"Connect: target addr={addr:X12} name=\"{DeviceName}\"");

            IntPtr sock = IntPtr.Zero;
            string connectedVia = "";
            foreach (var candidateUuid in OpoLinkIdentifiers.RfcommServiceUuidCandidates)
            {
                sock = TryConnectRaw(addr, candidateUuid, 0);
                if (sock == IntPtr.Zero) continue;
                connectedVia = $"RFCOMM service UUID {candidateUuid.ToString("D").ToUpperInvariant()}";
                break;
            }
            if (sock == IntPtr.Zero)
            {
                sock = TryConnectRaw(addr, Guid.Empty, 15);
                if (sock != IntPtr.Zero) connectedVia = "raw RFCOMM channel 15";
            }
            if (sock == IntPtr.Zero)
            {
                sock = TryConnectRaw(addr, Guid.Empty, 1);
                if (sock != IntPtr.Zero) connectedVia = "raw RFCOMM channel 1";
            }
            if (sock == IntPtr.Zero)
            {
                CloseSockets(invalidateAttempt: false);
                LastError = generation == Volatile.Read(ref _connectGeneration)
                    ? "Winsock RFCOMM fallback failed (tried RFCOMM UUID candidates, ch 15, ch 1)"
                    : "Winsock RFCOMM connect cancelled";
                Log.Result("BT", "Connect", false, LastError);
                return false;
            }
            Log.D("BT", $"Connect: RFCOMM link established via {connectedVia}");

            lock (_socketLock)
            {
                if (generation != _connectGeneration)
                {
                    closesocket(sock);
                    return false;
                }
                _socket = sock;
            }

            int receiveTimeout = ReceiveTimeoutMs;
            setsockopt(sock, SOL_SOCKET, SO_RCVTIMEO, ref receiveTimeout, sizeof(int));

            lock (_codecLock)
            {
                _codec.Reset();
                _receiveBuffer.Clear();
            }

            IsConnected = true;
            LastError = null;
            Log.Result("BT", "Connect", true, connectedVia);
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Log.Ex("BT", "Connect", ex);
            return false;
        }
    }

    private void CloseSockets(bool invalidateAttempt = true)
    {
        if (invalidateAttempt) Interlocked.Increment(ref _connectGeneration);
        lock (_socketLock)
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
        var watch = System.Diagnostics.Stopwatch.StartNew();

        IntPtr sock = socket(AF_BTH, SOCK_STREAM, BTHPROTO_RFCOMM);
        if (sock == InvalidSocket || sock == IntPtr.Zero)
        {
            Log.Result("BT", $"{label} socket()", false, FormatWsa(WSAGetLastError()));
            return IntPtr.Zero;
        }
        Log.D("BT", $"{label} new socket=0x{sock.ToInt64():X}");

        var address = new SockAddrBth { family = AF_BTH, btAddr = btAddr, serviceClassId = serviceUuid, port = port };
        IntPtr addressPtr = Marshal.AllocHGlobal(Marshal.SizeOf(address));
        Marshal.StructureToPtr(address, addressPtr, false);
        bool connected = false;
        try
        {
            uint nonBlocking = 1;
            ioctlsocket(sock, FIONBIO, ref nonBlocking);
            int result = connect(sock, addressPtr, Marshal.SizeOf(address));
            if (result == 0)
            {
                Log.Result("BT", label, true, $"connected immediately ({watch.ElapsedMilliseconds}ms)");
                connected = RestoreBlocking(sock);
            }
            else if (WSAGetLastError() != WSAEWOULDBLOCK)
            {
                Log.Result("BT", label, false, $"connect failed ({watch.ElapsedMilliseconds}ms)");
                return IntPtr.Zero;
            }
            else
            {
                var writable = new FdSet { fd_count = 1, fd_array0 = sock };
                var except = new FdSet { fd_count = 1, fd_array0 = sock };
                var timeout = new TimeVal
                {
                    tv_sec = ConnectTimeoutMs / 1000,
                    tv_usec = (ConnectTimeoutMs % 1000) * 1000,
                };
                int selected = select(0, IntPtr.Zero, ref writable, ref except, ref timeout);
                if (selected <= 0)
                {
                    Log.Result("BT", label, false, "select timeout/failed");
                    return IntPtr.Zero;
                }
                int error = 0;
                int errorLength = sizeof(int);
                if (getsockopt(sock, SOL_SOCKET, SO_ERROR, ref error, ref errorLength) != 0 || error != 0)
                {
                    Log.Result("BT", label, false, "SO_ERROR");
                    return IntPtr.Zero;
                }
                Log.Result("BT", label, true, $"took {watch.ElapsedMilliseconds}ms");
                connected = RestoreBlocking(sock);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(addressPtr);
        }

        if (connected) return sock;
        closesocket(sock);
        return IntPtr.Zero;
    }

    private static string FormatWsa(int code)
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
        byte[] bytes;
        lock (_codecLock) bytes = _codec.Encode(cmd, payload);
        SendBytes(cmd, payload, bytes);
    }

    void ISequencedPodTransport.SendWithSequence(ushort cmd, byte[] payload, byte sequence)
    {
        byte[] bytes;
        lock (_codecLock) bytes = _codec.Encode(cmd, payload, sequence);
        SendBytes(cmd, payload, bytes);
    }

    private void SendBytes(ushort cmd, byte[]? payload, byte[] bytes)
    {
        lock (_socketLock)
        {
            if (_socket == IntPtr.Zero)
            {
                Log.D("BT", $"Send cmd=0x{cmd:X4} failed: socket closed");
                return;
            }

            int sent = send(_socket, bytes, bytes.Length, 0);
            if (sent < 0)
                Log.Result("BT", $"Send cmd=0x{cmd:X4} ({bytes.Length}B)", false, FormatWsa(WSAGetLastError()));
            else
                Log.D("BT", $"Send cmd=0x{cmd:X4} payload={payload?.Length ?? 0}B -> {sent}B");
        }
    }

    public void Poll(int timeoutMs)
    {
        IntPtr sock;
        lock (_socketLock) sock = _socket;
        if (sock == IntPtr.Zero) return;

        var endTime = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < endTime)
        {
            int got = recv(sock, _receiveChunk, _receiveChunk.Length, 0);
            if (got == 0)
            {
                Log.D("BT", "Poll: remote closed connection (recv=0)");
                OnDisconnected();
                return;
            }
            if (got < 0)
            {
                int error = WSAGetLastError();
                if (error == WSAETIMEDOUT || error == WSAEWOULDBLOCK) return;
                Log.D("BT", $"Poll: recv error {FormatWsa(error)}, triggering disconnect");
                OnDisconnected();
                return;
            }

            Log.D("BT", $"Poll: recv {got}B");
            var frames = new List<PodFrame>();
            lock (_codecLock)
            {
                for (int i = 0; i < got; i++) _receiveBuffer.Add(_receiveChunk[i]);
                while (_codec.TryDecode(_receiveBuffer, out var frame)) frames.Add(frame);
            }

            foreach (var frame in frames)
            {
                Log.D("BT", $"Poll: decoded frame cmd=0x{frame.Cmd:X4} seq={frame.Seq} payload={frame.Payload.Length}B");
                TransportEvents.RaiseFrame(FrameReceived, frame, "BT");
            }
        }
    }

    private void OnDisconnected()
    {
        Log.D("BT", "OnDisconnected: link disconnected");
        IsConnected = false;
        CloseSockets();
        TransportEvents.RaiseDisconnected(Disconnected, "BT");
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
