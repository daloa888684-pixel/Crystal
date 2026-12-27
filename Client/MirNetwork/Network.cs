using System.Net.Sockets;
using Client.MirControls;
using Client.MirScenes;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirNetwork
{
    static class Network
    {
        private const int RetryInterval = 5000;
        private const int MaxAttempts = 20;

        // The game thread owns the connection and all packet state. Socket tasks
        // only complete their own operation and never replace the active socket.
        private static TcpClient _client;
        private static NetworkStream _stream;
        private static Task _connecting;
        private static Task<int> _reading;
        private static Task _writing;
        private static byte[] _readBuffer;
        private static byte[] _pendingData = Array.Empty<byte>();
        private static readonly Queue<Packet> SendQueue = new();
        private static readonly ServerListReader Lists = new();
        private static bool _retry;
        private static long _retryTime;
        private static long _handshakeDeadline;
        private static long _keepAliveTime;
        private static string _crossAddress;
        private static ushort _crossPort;
        private static long _crossConnectDeadline;
        internal static string CrossPassport { get; private set; } = string.Empty;

        public static int ConnectAttempt { get; private set; }
        public static bool ConnectionFailed { get; set; }
        public static bool Connected { get; set; }
        public static bool SupportsScriptWindowEvents { get; set; }
        public static bool SupportsCustomItemTooltip { get; set; }

        public static void Connect()
        {
            Disconnect();
            ConnectAttempt = 0;
            ConnectionFailed = false;
            _retry = true;
            _retryTime = CMain.Time;
        }

        public static void Disconnect()
        {
            SupportsCustomItemTooltip = false;
            _retry = false;
            Connected = false;
            SupportsScriptWindowEvents = false;
            CloseTransport();
        }

        private static void CloseTransport()
        {
            _client?.Dispose();
            ObserveFault(_connecting);
            ObserveFault(_reading);
            ObserveFault(_writing);

            _client = null;
            _stream = null;
            _connecting = null;
            _reading = null;
            _writing = null;
            _readBuffer = null;
            _pendingData = Array.Empty<byte>();
            Lists.Reset();
            SendQueue.Clear();
        }

        private static void ObserveFault(Task operation)
        {
            if (operation == null) return;

            // Closing a socket can complete abandoned operations with an error.
            _ = operation.ContinueWith(static failed => { _ = failed.Exception; },
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        private static void BeginConnect()
        {
            if (ConnectAttempt >= MaxAttempts)
            {
                _retry = false;
                var box = new MirMessageBox(
                    GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.ErrorConnectingToServer),
                    MirMessageBoxButtons.Cancel);
                box.CancelButton.Click += (_, _) => Program.Form.Close();
                box.Label.Text = GameLanguage.ClientTextMap.GetLocalization(
                    ClientTextKeys.MaximumConnectionAttemptsReached, MaxAttempts);
                box.Show();
                return;
            }

            ConnectAttempt++;
            _retryTime = CMain.Time + RetryInterval;
            _client = new TcpClient { NoDelay = true };
            _connecting = _client.ConnectAsync(_crossAddress ?? Settings.IPAddress,
                _crossAddress == null ? Settings.Port : _crossPort);
        }

        public static void Process()
        {
            try
            {
                if (_client == null)
                {
                    if (_retry && CMain.Time >= _retryTime)
                        BeginConnect();
                    return;
                }

                if (_connecting != null)
                {
                    if (!_connecting.IsCompleted)
                    {
                        if (CMain.Time >= _retryTime) TransportClosed();
                        return;
                    }

                    _connecting.GetAwaiter().GetResult();
                    _connecting = null;
                    _stream = _client.GetStream();
                    _readBuffer = new byte[8 * 1024];
                    _handshakeDeadline = CMain.Time + RetryInterval;
                    _keepAliveTime = CMain.Time + Settings.TimeOut;
                    ReadNext();
                }

                ProcessIncoming();
                if (_stream == null) return;

                if (!Connected && CMain.Time >= _handshakeDeadline)
                {
                    TransportClosed();
                    return;
                }

                ProcessOutgoing();
            }
            catch (InvalidDataException error)
            {
                CMain.SaveError($"读取服务端数据失败，已关闭连接。{error}");
                TransportClosed();
            }
            catch (Exception error) when (error is SocketException or IOException)
            {
                TransportClosed();
            }
        }

        private static void ReadNext()
        {
            _reading = _stream.ReadAsync(_readBuffer, 0, _readBuffer.Length);
        }

        private static void ProcessIncoming()
        {
            if (!_reading.IsCompleted) return;

            int count = _reading.GetAwaiter().GetResult();
            if (count == 0)
            {
                TransportClosed();
                return;
            }

            var stream = _stream;
            int offset = _pendingData.Length;
            Array.Resize(ref _pendingData, offset + count);
            Buffer.BlockCopy(_readBuffer, 0, _pendingData, offset, count);
            CMain.BytesReceived += count;

            while (Packet.ReceivePacket(_pendingData, out _pendingData) is Packet packet)
            {
                var complete = Lists.Accept(packet);
                if (complete == null) continue;
                MirScene.ActiveScene?.ProcessPacket(complete);
                if (_stream != stream) return;
            }

            ReadNext();
        }

        private static void ProcessOutgoing()
        {
            if (_writing != null)
            {
                if (!_writing.IsCompleted) return;
                _writing.GetAwaiter().GetResult();
                _writing = null;
            }

            if (Connected && SendQueue.Count == 0 && CMain.Time > _keepAliveTime)
                SendQueue.Enqueue(new C.KeepAlive());

            if (SendQueue.Count == 0) return;

            var data = new List<byte>();
            while (SendQueue.TryDequeue(out Packet packet))
                data.AddRange(packet.GetPacketBytes());

            byte[] bytes = data.ToArray();
            CMain.BytesSent += bytes.Length;
            _keepAliveTime = CMain.Time + Settings.TimeOut;
            _writing = _stream.WriteAsync(bytes, 0, bytes.Length);
        }

        private static void TransportClosed()
        {
            if (_crossAddress != null)
            {
                if (CrossPassport.Length != 0 && CMain.Time < _crossConnectDeadline)
                {
                    Connected = false;
                    ConnectionFailed = true;
                    CloseTransport();
                    return;
                }
                ReturnToOrigin("与跨服中心服的连接中断，已返回原区登录。");
                return;
            }
            if (Connected)
            {
                Disconnect();
                MirMessageBox.Show(GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.LostConnectionWithServer), true);
                return;
            }

            ConnectionFailed = true;
            CloseTransport();
        }

        internal static void Travel(S.CrossSiegeTravel request)
        {
            if (request.Returning)
            {
                if (_crossAddress == null) return;
                _crossAddress = null;
            }
            else
            {
                if (!System.Net.IPAddress.TryParse(request.Address, out _) || request.Port == 0 || request.Ticket.Length == 0)
                    return;
                _crossAddress = request.Address;
                _crossPort = request.Port;
                _crossConnectDeadline = CMain.Time + 22000;
            }
            CrossPassport = request.Ticket;
            RestartLogin();
        }

        internal static void ClearCrossPassport() => CrossPassport = string.Empty;

        internal static void ReturnToOrigin(string message)
        {
            _crossAddress = null;
            ClearCrossPassport();
            RestartLogin();
            MirMessageBox.Show(message);
        }

        private static void RestartLogin()
        {
            Disconnect();
            var previous = MirScene.ActiveScene;
            GameScene.User = null;
            if (Settings.Resolution != 1024) CMain.SetResolution(1024, 768);
            MirScene.ActiveScene = new LoginScene();
            previous?.Dispose();
        }

        public static void Enqueue(Packet packet)
        {
            if (_stream != null && packet != null)
                SendQueue.Enqueue(packet);
        }
    }
}
