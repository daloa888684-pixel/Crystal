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
        internal static (string Address, int Port) Destination =>
            (_crossAddress ?? Settings.IPAddress, _crossAddress == null ? Settings.Port : _crossPort);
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
            FlushMessageErrors(true);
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

        internal static bool CanDial(string address, int port) =>
            !string.IsNullOrWhiteSpace(address) && port is > 0 and <= ushort.MaxValue;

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

            var (address, port) = Destination;
            if (!CanDial(address, port))
            {
                _retry = false;
                var box = new MirMessageBox(
                    "连不上：服务器地址是空的，或者端口不在 1 到 65535 之间。\n请改好 Mir2Config.ini 里 [Network] 的 IPAddress 和 Port，再重新打开。",
                    MirMessageBoxButtons.Cancel);
                box.CancelButton.Click += (_, _) => Program.Form.Close();
                box.Show();
                return;
            }

            ConnectAttempt++;
            _retryTime = CMain.Time + RetryInterval;
            try
            {
                _client = new TcpClient { NoDelay = true };
                _connecting = _client.ConnectAsync(address, port);
            }
            catch (Exception error) when (error is SocketException or IOException) { TransportClosed(); }
        }

        public static void Process()
        {
            if (_client == null)
            {
                if (_retry && CMain.Time >= _retryTime) BeginConnect();
                return;
            }
            if (_connecting != null)
            {
                if (!_connecting.IsCompleted)
                {
                    if (CMain.Time >= _retryTime) TransportClosed();
                    return;
                }
                try
                {
                    _connecting.GetAwaiter().GetResult();
                    _connecting = null;
                    _stream = _client.GetStream();
                    _readBuffer = new byte[8 * 1024];
                    _handshakeDeadline = CMain.Time + RetryInterval;
                    _keepAliveTime = CMain.Time + Settings.TimeOut;
                    ReadNext();
                }
                catch (Exception error) when (error is SocketException or IOException)
                {
                    TransportClosed();
                    return;
                }
            }

            ProcessIncoming();
            if (_stream == null) return;
            if (!Connected && CMain.Time >= _handshakeDeadline)
            {
                TransportClosed();
                return;
            }
            ProcessOutgoing();
            FlushMessageErrors(false);
        }

        private static void ReadNext() =>
            _reading = _stream.ReadAsync(_readBuffer, 0, _readBuffer.Length);

        private static void ProcessIncoming()
        {
            if (!_reading.IsCompleted) return;

            int count;
            try
            {
                count = _reading.GetAwaiter().GetResult();
                if (count != 0)
                {
                    int offset = _pendingData.Length;
                    Array.Resize(ref _pendingData, offset + count);
                    Buffer.BlockCopy(_readBuffer, 0, _pendingData, offset, count);
                    ReadNext();
                    CMain.BytesReceived += count;
                }
            }
            catch (Exception error) when (error is SocketException or IOException)
            {
                TransportClosed();
                return;
            }

            if (count == 0 || !ProcessMessages(ref _pendingData)) TransportClosed();
        }

        // 只处理当前连接已完整收到的消息。回调切换场景和连接时，不能把旧尾部交给新连接。
        internal static bool ProcessMessages(ref byte[] pending)
        {
            var stream = _stream;
            var bytes = pending;
            int start = 0;
            while (bytes.Length - start >= 2)
            {
                int size = BitConverter.ToUInt16(bytes, start);
                if (size < Packet.HeaderSize)
                {
                    MessageError("消息头", new InvalidDataException("长度不足，已断开连接。"));
                    pending = Array.Empty<byte>();
                    return false;
                }
                if (size > bytes.Length - start) break;
                int frame = start;
                start += size;
                short kind = BitConverter.ToInt16(bytes, frame + 2);
                Packet packet = null;
                try
                {
                    packet = Packet.ReadServerFrame(bytes, frame, size);
                    if (packet == null)
                    {
                        Lists.Reset();
                        MessageError("未知消息", new InvalidDataException($"编号 {kind}"));
                        continue;
                    }
                    if (Lists.InProgress && packet is not S.ListPart)
                    {
                        Lists.Reset();
                        MessageError(nameof(S.ListPart), new InvalidDataException("清单接收中断。"));
                    }
                    packet = Lists.Accept(packet);
                    if (packet != null) MirScene.ActiveScene?.ProcessPacket(packet);
                }
                catch (Exception error)
                {
                    Lists.Reset();
                    string name = packet?.GetType().Name ?? Enum.GetName((ServerPacketIds)kind) ?? "未知消息";
                    MessageError(name, error);
                }
                if (_stream != stream) return true;
            }
            if (start != 0) pending = start == bytes.Length ? Array.Empty<byte>() : bytes[start..];
            return true;
        }

        // 同类首次写明原因，重复项每分钟合并，断线也结算。保留其他模块的错误日志配额。
        private static readonly Dictionary<string, int> Repeated = new();
        private static long _nextSummary;
        private static int _messageLogs;

        private static void MessageError(string name, Exception error)
        {
            if (Repeated.TryGetValue(name, out int count))
            {
                if (count < int.MaxValue) Repeated[name] = count + 1;
                return;
            }
            Repeated[name] = 0;
            if (_nextSummary == 0) _nextSummary = CMain.Time + 60000;
            if (_messageLogs < 20)
            {
                _messageLogs++;
                CMain.SaveError($"处理消息｜{name}｜{error.GetType().Name} {error.Message.ReplaceLineEndings(" ")}");
            }
        }

        private static void FlushMessageErrors(bool closing)
        {
            if (Repeated.Count == 0 || !closing && CMain.Time < _nextSummary) return;
            string summary = string.Join("，", Repeated.Where(x => x.Value > 0).Select(x => $"{x.Key} 重复 {x.Value} 次"));
            if (summary.Length > 0 && _messageLogs < 20)
            {
                _messageLogs++;
                CMain.SaveError("处理消息汇总｜" + summary);
            }
            if (closing) Repeated.Clear();
            else foreach (string key in Repeated.Keys.ToArray()) Repeated[key] = 0;
            _nextSummary = closing ? 0 : CMain.Time + 60000;
        }

        private static void ProcessOutgoing()
        {
            if (_writing != null)
            {
                if (!_writing.IsCompleted) return;
                try { _writing.GetAwaiter().GetResult(); }
                catch (Exception error) when (error is SocketException or IOException)
                {
                    TransportClosed();
                    return;
                }
                _writing = null;
            }

            if (Connected && SendQueue.Count == 0 && CMain.Time > _keepAliveTime)
                SendQueue.Enqueue(new C.KeepAlive());
            if (SendQueue.Count == 0) return;

            var data = new List<byte>();
            while (SendQueue.TryDequeue(out Packet packet))
            {
                try { data.AddRange(packet.GetPacketBytes()); }
                catch (Exception error) { MessageError(packet.GetType().Name, error); }
            }
            if (data.Count == 0) return;
            byte[] bytes = data.ToArray();
            CMain.BytesSent += bytes.Length;
            _keepAliveTime = CMain.Time + Settings.TimeOut;
            try { _writing = _stream.WriteAsync(bytes, 0, bytes.Length); }
            catch (Exception error) when (error is SocketException or IOException) { TransportClosed(); }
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
            GameScene.ClearServerData();
        }

        public static void Enqueue(Packet packet)
        {
            if (_stream != null && packet != null)
                SendQueue.Enqueue(packet);
        }
    }
}
