using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir.Recharge
{
    public enum RechargeCode
    {
        Success = 0,
        Duplicate = 1,
        BadRequest = 400,
        BadSign = 401,
        Expired = 402,
        IpDenied = 403,
        NotFound = 404,
        Conflict = 409,
        ServerError = 500,
        Disabled = 503,
        Timeout = 504,
    }

    public sealed class RechargeResult
    {
        public RechargeCode Code;
        public string Message = string.Empty;
        public string OrderId = string.Empty;
        public uint Credit;
        public uint Bonus;

        public bool IsSuccess => Code == RechargeCode.Success || Code == RechargeCode.Duplicate;

        public static RechargeResult Fail(RechargeCode code, string orderId, string message)
        {
            return new RechargeResult { Code = code, OrderId = orderId ?? string.Empty, Message = message };
        }

        public int HttpStatus
        {
            get
            {
                switch (Code)
                {
                    case RechargeCode.Success:
                    case RechargeCode.Duplicate: return 200;
                    case RechargeCode.BadSign: return 401;
                    case RechargeCode.IpDenied: return 403;
                    case RechargeCode.NotFound: return 404;
                    case RechargeCode.Conflict: return 409;
                    case RechargeCode.ServerError: return 500;
                    case RechargeCode.Disabled: return 503;
                    case RechargeCode.Timeout: return 504;
                    default: return 400;
                }
            }
        }

        public string ToJson()
        {
            string result = Code == RechargeCode.Success ? "success" : Code == RechargeCode.Duplicate ? "duplicate" : "fail";
            return "{\"code\":" + (int)Code +
                   ",\"result\":\"" + result + "\"" +
                   ",\"msg\":\"" + RechargeProtocol.JsonEscape(Message) + "\"" +
                   ",\"order_id\":\"" + RechargeProtocol.JsonEscape(OrderId) + "\"" +
                   ",\"credit\":" + Credit +
                   ",\"bonus\":" + Bonus + "}";
        }
    }

    /// <summary>流水文件里的一行（一笔已到账的订单）。</summary>
    public sealed class RechargeRecord
    {
        public DateTime Time;
        public string OrderId, Account, Character, Source, Ip, Note;
        public long Fen;
        public uint Base, Bonus, Balance;

        public uint Total => (uint)Math.Min((ulong)Base + Bonus, uint.MaxValue);

        public const string Header = "#时间\t订单号\t账号\t角色\t金额(元)\t基础元宝\t赠送元宝\t到账后余额\t来源\tIP\t备注";

        public string ToLine()
        {
            return string.Join("\t",
                Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                OrderId, Account, Character ?? string.Empty, RechargeProtocol.FormatYuan(Fen),
                Base, Bonus, Balance, Source, Ip ?? string.Empty, Note ?? string.Empty);
        }

        public static RechargeRecord Parse(string line)
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#")) return null;
            string[] p = line.Split('\t');
            if (p.Length < 11) return null;
            if (!RechargeProtocol.TryParseAmount(p[4], out long fen)) return null;

            DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time);
            uint.TryParse(p[5], out uint b);
            uint.TryParse(p[6], out uint bonus);
            uint.TryParse(p[7], out uint balance);

            return new RechargeRecord
            {
                Time = time, OrderId = p[1], Account = p[2], Character = p[3], Fen = fen,
                Base = b, Bonus = bonus, Balance = balance, Source = p[8], Ip = p[9], Note = p[10]
            };
        }

        public string Describe()
        {
            return $"{Time:yyyy-MM-dd HH:mm:ss} 订单 {OrderId} 账号 {Account}" +
                   (string.IsNullOrEmpty(Character) ? "" : $" 角色 {Character}") +
                   $" 金额 {RechargeProtocol.FormatYuan(Fen)} 元 到账 {Total} 元宝（基础 {Base} + 赠送 {Bonus}） 来源 {Source}";
        }
    }

    internal sealed class PendingOrder
    {
        public string OrderId, Account, Character, Note, Source, Ip;
        public long Fen;
        public TaskCompletionSource<RechargeResult> Completion;
    }

    /// <summary>
    /// 通用充值到账接口。HTTP 线程只做校验和排队，真正发元宝在游戏主线程（Envir.Process）里做，
    /// 所以不会和游戏逻辑抢数据。按订单号去重，流水先落盘再发元宝。
    /// </summary>
    public static class RechargeSystem
    {
        public static readonly string RootPath = Path.Combine(".", "Recharge");
        public static string LedgerPath => Path.Combine(RootPath, "orders.txt");
        public static string LogPath => Path.Combine(RootPath, "Logs");

        private static readonly object FileLock = new object();
        private static readonly object RejectLock = new object();

        private static readonly Dictionary<string, RechargeRecord> Orders = new Dictionary<string, RechargeRecord>(StringComparer.Ordinal);
        private static readonly HashSet<string> AccountsWithOrders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly LinkedList<string> RecentRejects = new LinkedList<string>();
        private static readonly ConcurrentQueue<PendingOrder> Incoming = new ConcurrentQueue<PendingOrder>();

        private static HttpListener _listener;
        private static Thread _thread;
        private static volatile bool _running;
        private static long _saveAt;

        public static bool Listening => _running;

        // ---------------------------------------------------------------- 启动 / 停止

        public static void Start()
        {
            RechargeConfig.Load();
            LoadLedger();

            if (!RechargeConfig.Enabled)
            {
                Log("充值接口未开启（Configs/Recharge.ini [General] Enabled=False），GM 补单仍可用。", console: false);
                return;
            }

            if (!RechargeConfig.SecretUsable(out string reason))
            {
                Log($"充值接口没有启动：{reason}。请在 Configs/Recharge.ini 里设置 SecretKey。");
                return;
            }

            if (_running) return;

            try
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add(RechargeConfig.ListenPrefix);
                _listener.Start();
            }
            catch (Exception ex)
            {
                _listener = null;
                Log($"充值接口启动失败（{RechargeConfig.ListenPrefix}）：{ex.Message}。" +
                    "如果监听的不是 127.0.0.1/localhost，Windows 需要用管理员身份运行，或先执行 netsh http add urlacl。");
                return;
            }

            _running = true;
            _thread = new Thread(ListenLoop) { IsBackground = true, Name = "RechargeListener" };
            _thread.Start();

            Log($"充值接口已启动：{RechargeConfig.ListenPrefix.TrimEnd('/')}{RechargeConfig.Path}  比例 1 元 = {RechargeConfig.Ratio} 元宝  " +
                $"允许 IP：{(RechargeConfig.AllowedIPSet.Count == 0 ? "不限" : string.Join(",", RechargeConfig.AllowedIPSet))}");
        }

        public static void Stop()
        {
            if (!_running && _listener == null) return;
            _running = false;
            try { _listener?.Stop(); _listener?.Close(); } catch { }
            _listener = null;
            _thread = null;

            // 还在排队的请求直接告诉对方稍后重试（订单号去重，重试安全）
            while (Incoming.TryDequeue(out PendingOrder pending))
                pending.Completion?.TrySetResult(RechargeResult.Fail(RechargeCode.Disabled, pending.OrderId, "服务器正在关闭，请稍后重试"));

            Log("充值接口已停止。", console: false);
        }

        private static void LoadLedger()
        {
            Orders.Clear();
            AccountsWithOrders.Clear();

            try
            {
                Directory.CreateDirectory(RootPath);
                if (!File.Exists(LedgerPath))
                {
                    File.WriteAllText(LedgerPath, RechargeRecord.Header + Environment.NewLine, new UTF8Encoding(false));
                    return;
                }

                foreach (string line in File.ReadLines(LedgerPath, Encoding.UTF8))
                {
                    RechargeRecord record = RechargeRecord.Parse(line);
                    if (record == null) continue;
                    Orders[record.OrderId] = record;
                    AccountsWithOrders.Add(record.Account);
                }

                Log($"充值流水已读取：{Orders.Count} 笔订单。", console: false);
            }
            catch (Exception ex)
            {
                Log("读取充值流水失败：" + ex.Message);
            }
        }

        // ---------------------------------------------------------------- HTTP 线程

        private static void ListenLoop()
        {
            while (_running)
            {
                HttpListenerContext context;
                try
                {
                    context = _listener.GetContext();
                }
                catch
                {
                    if (!_running) break;
                    continue;
                }

                ThreadPool.QueueUserWorkItem(_ => HandleRequest(context));
            }
        }

        private static void HandleRequest(HttpListenerContext context)
        {
            string ip = "-";
            RechargeResult result;

            try
            {
                IPAddress address = null;
                try { address = context.Request.RemoteEndPoint?.Address; } catch { }
                if (address != null)
                {
                    if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
                    ip = address.ToString();
                }

                result = Validate(context.Request, ip, out PendingOrder pending);

                if (result == null)
                {
                    pending.Completion = new TaskCompletionSource<RechargeResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                    Incoming.Enqueue(pending);

                    if (!pending.Completion.Task.Wait(TimeSpan.FromSeconds(RechargeConfig.ResponseTimeoutSeconds)))
                    {
                        // 没在时限内处理完：订单仍在队列里，稍后会到账；对方重试会得到 duplicate。
                        result = RechargeResult.Fail(RechargeCode.Timeout, pending.OrderId, "处理超时，请稍后用同一订单号重试");
                        LogReject(result, ip);
                    }
                    else
                        result = pending.Completion.Task.Result;
                }
                else
                    LogReject(result, ip);
            }
            catch (Exception ex)
            {
                result = RechargeResult.Fail(RechargeCode.ServerError, null, "服务器内部错误");
                Log("处理充值请求出错：" + ex);
            }

            WriteResponse(context.Response, result);
        }

        /// <summary>返回 null 表示校验通过，pending 已填好。</summary>
        private static RechargeResult Validate(HttpListenerRequest request, string ip, out PendingOrder pending)
        {
            pending = null;

            if (RechargeConfig.AllowedIPSet.Count > 0 && !RechargeConfig.AllowedIPSet.Contains(ip))
                return RechargeResult.Fail(RechargeCode.IpDenied, null, "IP 不在白名单：" + ip);

            string path = request.Url?.AbsolutePath ?? string.Empty;
            if (path.Length > 1) path = path.TrimEnd('/');
            if (!string.Equals(path, RechargeConfig.Path.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                return RechargeResult.Fail(RechargeCode.NotFound, null, "路径不存在");

            if (!string.Equals(request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
                return RechargeResult.Fail(RechargeCode.BadRequest, null, "只接受 POST");

            string body;
            using (var reader = new StreamReader(request.InputStream, Encoding.UTF8))
            {
                char[] buffer = new char[RechargeProtocol.MaxBodyBytes + 1];
                int read = reader.ReadBlock(buffer, 0, buffer.Length);
                if (read > RechargeProtocol.MaxBodyBytes)
                    return RechargeResult.Fail(RechargeCode.BadRequest, null, "请求体太大");
                body = new string(buffer, 0, read);
            }

            Dictionary<string, string> f = RechargeProtocol.ParseForm(body);
            f.TryGetValue("order_id", out string orderId);
            orderId = orderId?.Trim();

            if (!f.ContainsKey("sign"))
                return RechargeResult.Fail(RechargeCode.BadSign, orderId, "缺少 sign");
            if (!RechargeProtocol.VerifySign(f, RechargeConfig.SecretKey))
                return RechargeResult.Fail(RechargeCode.BadSign, orderId, "签名错误");

            if (!RechargeProtocol.IsValidOrderId(orderId))
                return RechargeResult.Fail(RechargeCode.BadRequest, orderId, "order_id 缺失或格式不对（1-64 位字母、数字、_ - .）");

            if (!f.TryGetValue("amount", out string amountText) || !RechargeProtocol.TryParseAmount(amountText, out long fen))
                return RechargeResult.Fail(RechargeCode.BadRequest, orderId, "amount 缺失或格式不对（单位元，最多两位小数）");

            decimal yuan = fen / 100m;
            if (yuan < RechargeConfig.MinAmount || yuan > RechargeConfig.MaxAmount)
                return RechargeResult.Fail(RechargeCode.BadRequest, orderId, $"金额超出范围（{RechargeConfig.MinAmount}-{RechargeConfig.MaxAmount} 元）");

            if (!f.TryGetValue("timestamp", out string tsText) || !long.TryParse(tsText, out long ts))
                return RechargeResult.Fail(RechargeCode.BadRequest, orderId, "timestamp 缺失或格式不对（Unix 秒）");

            if (RechargeConfig.TimestampWindowSeconds > 0)
            {
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (Math.Abs(now - ts) > RechargeConfig.TimestampWindowSeconds)
                    return RechargeResult.Fail(RechargeCode.Expired, orderId, $"timestamp 超出允许误差 {RechargeConfig.TimestampWindowSeconds} 秒（服务器时间 {now}）");
            }

            f.TryGetValue("account", out string account);
            f.TryGetValue("character", out string character);
            account = account?.Trim();
            character = character?.Trim();

            if (string.IsNullOrEmpty(account) && string.IsNullOrEmpty(character))
                return RechargeResult.Fail(RechargeCode.BadRequest, orderId, "account 和 character 至少填一个");
            if (!RechargeProtocol.IsCleanText(account, 32) || !RechargeProtocol.IsCleanText(character, 32))
                return RechargeResult.Fail(RechargeCode.BadRequest, orderId, "account / character 含非法字符或太长");

            f.TryGetValue("note", out string note);

            pending = new PendingOrder
            {
                OrderId = orderId,
                Account = account,
                Character = character,
                Fen = fen,
                Note = RechargeProtocol.CleanNote(note),
                Source = "api",
                Ip = ip,
            };
            return null;
        }

        private static void WriteResponse(HttpListenerResponse response, RechargeResult result)
        {
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(result.ToJson());
                response.StatusCode = result.HttpStatus;
                response.ContentType = "application/json; charset=utf-8";
                response.ContentLength64 = data.Length;
                response.OutputStream.Write(data, 0, data.Length);
            }
            catch { }
            finally
            {
                try { response.OutputStream.Close(); } catch { }
            }
        }

        // ---------------------------------------------------------------- 游戏主线程

        /// <summary>由 Envir.Process 每帧调用。</summary>
        public static void Process(Envir envir)
        {
            int handled = 0;
            while (handled < 200 && Incoming.TryDequeue(out PendingOrder pending))
            {
                handled++;
                RechargeResult result;
                try
                {
                    result = ProcessOrder(envir, pending);
                }
                catch (Exception ex)
                {
                    result = RechargeResult.Fail(RechargeCode.ServerError, pending.OrderId, "到账处理出错");
                    Log($"订单 {pending.OrderId} 到账处理出错：{ex}");
                }
                pending.Completion?.TrySetResult(result);
            }

            if (_saveAt != 0 && envir.Time >= _saveAt && !envir.Saving)
            {
                _saveAt = 0;
                envir.BeginSaveAccounts();
            }
        }

        private static RechargeResult ProcessOrder(Envir envir, PendingOrder order)
        {
            // 1. 去重
            if (Orders.TryGetValue(order.OrderId, out RechargeRecord existing))
            {
                bool sameAccount = string.IsNullOrEmpty(order.Account)
                    ? string.Equals(existing.Character, order.Character, StringComparison.OrdinalIgnoreCase)
                    : string.Equals(existing.Account, order.Account, StringComparison.OrdinalIgnoreCase);

                if (sameAccount && existing.Fen == order.Fen)
                {
                    var dup = new RechargeResult
                    {
                        Code = RechargeCode.Duplicate,
                        OrderId = order.OrderId,
                        Message = "订单已到账过，未重复发放",
                        Credit = existing.Total,
                        Bonus = existing.Bonus,
                    };
                    LogLine($"重复\t{order.OrderId}\t{order.Account}\t{order.Character}\t{RechargeProtocol.FormatYuan(order.Fen)}\t来源 {order.Source}\tIP {order.Ip}\t首次到账 {existing.Time:yyyy-MM-dd HH:mm:ss}");
                    return dup;
                }

                var conflict = RechargeResult.Fail(RechargeCode.Conflict, order.OrderId,
                    $"订单号已存在但账号或金额不同（原：{existing.Account} {RechargeProtocol.FormatYuan(existing.Fen)} 元）");
                LogReject(conflict, order.Ip, order);
                return conflict;
            }

            // 2. 找账号 / 角色
            AccountInfo account = null;
            string characterName = order.Character;

            if (!string.IsNullOrEmpty(order.Account))
            {
                account = envir.GetAccount(order.Account);
                if (account == null)
                    return Reject(RechargeCode.NotFound, order, "账号不存在：" + order.Account);
            }

            if (!string.IsNullOrEmpty(order.Character))
            {
                CharacterInfo character = FindCharacter(envir, account, order.Character);
                if (character == null)
                    return Reject(RechargeCode.NotFound, order,
                        account == null ? "角色不存在：" + order.Character : $"角色 {order.Character} 不属于账号 {account.AccountID}");
                account = character.AccountInfo ?? account;
                characterName = character.Name;
            }

            if (account == null)
                return Reject(RechargeCode.NotFound, order, "找不到账号");

            // 3. 算元宝
            bool isFirst = !AccountsWithOrders.Contains(account.AccountID);
            RechargeProtocol.CalculateCredit(order.Fen, isFirst, out uint baseCredit, out uint bonus);
            ulong total = (ulong)baseCredit + bonus;
            ulong room = uint.MaxValue - (ulong)account.Credit;
            if (total > room)
            {
                // 元宝上限：超出部分不发，记在备注里方便人工处理
                order.Note = RechargeProtocol.CleanNote($"{order.Note} 超上限少发{total - room}".Trim());
                if (bonus >= total - room) bonus -= (uint)(total - room);
                else { baseCredit = (uint)room; bonus = 0; }
                total = room;
            }

            var record = new RechargeRecord
            {
                Time = envir.Now,
                OrderId = order.OrderId,
                Account = account.AccountID,
                Character = characterName ?? string.Empty,
                Fen = order.Fen,
                Base = baseCredit,
                Bonus = bonus,
                Balance = (uint)(account.Credit + total),
                Source = order.Source,
                Ip = order.Ip,
                Note = order.Note,
            };

            // 4. 先落盘流水，写失败就不发（对方会重试）
            try
            {
                AppendLedger(record);
            }
            catch (Exception ex)
            {
                Log("写充值流水失败，本单未到账：" + ex.Message);
                return Reject(RechargeCode.ServerError, order, "写流水失败，未到账，请重试");
            }

            Orders[record.OrderId] = record;
            AccountsWithOrders.Add(account.AccountID);

            // 5. 发元宝：在线直接加并通知，离线直接加到账号上（登录后客户端读到的就是新余额）
            PlayerObject player = FindOnlinePlayer(envir, account);
            if (player != null)
            {
                player.GainCredit((uint)total);
                if (RechargeConfig.NotifyPlayer)
                {
                    string msg = bonus > 0
                        ? $"充值到账：{RechargeProtocol.FormatYuan(order.Fen)} 元，获得 {total} 元宝（含赠送 {bonus}）。"
                        : $"充值到账：{RechargeProtocol.FormatYuan(order.Fen)} 元，获得 {total} 元宝。";
                    player.ReceiveChat(msg, ChatType.Hint);
                }
            }
            else
            {
                account.Credit = (uint)Math.Min((ulong)account.Credit + total, uint.MaxValue);
            }

            if (_saveAt == 0)
                _saveAt = envir.Time + RechargeConfig.SaveDelaySeconds * 1000L;

            LogLine($"到账\t{record.ToLine()}\t{(player != null ? "在线" : "离线")}{(isFirst ? "\t首充" : "")}");
            MessageQueue.Instance.Enqueue($"[充值] {record.Describe()}");

            return new RechargeResult
            {
                Code = RechargeCode.Success,
                OrderId = order.OrderId,
                Message = player != null ? "已到账（玩家在线）" : "已到账（玩家离线，登录后可见）",
                Credit = (uint)total,
                Bonus = bonus,
            };
        }

        private static RechargeResult Reject(RechargeCode code, PendingOrder order, string message)
        {
            var result = RechargeResult.Fail(code, order.OrderId, message);
            LogReject(result, order.Ip, order);
            return result;
        }

        private static CharacterInfo FindCharacter(Envir envir, AccountInfo account, string name)
        {
            if (account != null)
            {
                foreach (CharacterInfo c in account.Characters)
                    if (!c.Deleted && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))
                        return c;
                return null;
            }

            foreach (AccountInfo a in envir.AccountList)
                foreach (CharacterInfo c in a.Characters)
                    if (!c.Deleted && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        c.AccountInfo ??= a;
                        return c;
                    }
            return null;
        }

        private static PlayerObject FindOnlinePlayer(Envir envir, AccountInfo account)
        {
            foreach (PlayerObject p in envir.Players)
                if (p.Account == account) return p;
            return null;
        }

        // ---------------------------------------------------------------- GM 命令

        /// <summary>@补单 账号或角色名 金额(元) 订单号 —— 走和接口一样的流程（去重、赠送、流水），只是不验签。</summary>
        public static List<string> ManualCredit(Envir envir, string gmName, string target, string amountText, string orderId)
        {
            var lines = new List<string>();
            if (!RechargeProtocol.IsValidOrderId(orderId))
            {
                lines.Add("订单号格式不对（1-64 位字母、数字、_ - .）");
                return lines;
            }
            if (!RechargeProtocol.TryParseAmount(amountText, out long fen))
            {
                lines.Add("金额格式不对（单位元，例如 6 或 6.00）");
                return lines;
            }

            AccountInfo account = envir.GetAccount(target);
            var order = new PendingOrder
            {
                OrderId = orderId,
                Account = account?.AccountID,
                Character = account == null ? target : null,
                Fen = fen,
                Note = "GM补单",
                Source = "gm:" + gmName,
                Ip = "-",
            };

            RechargeResult result = ProcessOrder(envir, order);
            switch (result.Code)
            {
                case RechargeCode.Success:
                    lines.Add($"补单成功：订单 {orderId} 发放 {result.Credit} 元宝（含赠送 {result.Bonus}）。{result.Message}");
                    break;
                case RechargeCode.Duplicate:
                    lines.Add($"订单 {orderId} 已经到账过（{result.Credit} 元宝），没有重复发放。");
                    break;
                default:
                    lines.Add($"补单失败：{result.Message}");
                    break;
            }
            return lines;
        }

        public static List<string> QueryOrder(string orderId)
        {
            var lines = new List<string>();
            if (orderId != null && Orders.TryGetValue(orderId, out RechargeRecord record))
            {
                lines.Add("已到账：" + record.Describe());
                lines.Add($"到账后余额 {record.Balance}  IP {record.Ip}  备注 {record.Note}");
            }
            else
                lines.Add($"流水里没有订单 {orderId}。");

            lock (RejectLock)
            {
                foreach (string reject in RecentRejects)
                    if (orderId != null && reject.Contains(orderId, StringComparison.Ordinal))
                        lines.Add("最近被拒：" + reject);
            }
            return lines;
        }

        public static List<string> ListAccount(Envir envir, string target, int max = 10)
        {
            var lines = new List<string>();
            AccountInfo account = envir.GetAccount(target) ?? envir.GetAccountByCharacter(target);
            string accountId = account?.AccountID ?? target;

            var list = Orders.Values
                .Where(r => string.Equals(r.Account, accountId, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.Time)
                .ToList();

            if (list.Count == 0)
            {
                lines.Add($"账号 {accountId} 没有充值记录。");
                return lines;
            }

            long fen = list.Sum(r => r.Fen);
            ulong credit = (ulong)list.Sum(r => (long)r.Total);
            lines.Add($"账号 {accountId} 共 {list.Count} 笔，合计 {RechargeProtocol.FormatYuan(fen)} 元，{credit} 元宝。最近 {Math.Min(max, list.Count)} 笔：");
            foreach (RechargeRecord r in list.Take(max))
                lines.Add(r.Describe());
            return lines;
        }

        public static List<string> Reload()
        {
            bool wasRunning = _running;
            Stop();
            Start(); // Start 里会重新读 Recharge.ini
            return new List<string>
            {
                $"Recharge.ini 已重新读取。接口{(_running ? "已启动" : "未启动")}（之前{(wasRunning ? "在运行" : "未运行")}），比例 1 元 = {RechargeConfig.Ratio} 元宝，流水 {Orders.Count} 笔。"
            };
        }

        // ---------------------------------------------------------------- 日志

        private static void AppendLedger(RechargeRecord record)
        {
            lock (FileLock)
            {
                Directory.CreateDirectory(RootPath);
                bool exists = File.Exists(LedgerPath);
                using var stream = new FileStream(LedgerPath, FileMode.Append, FileAccess.Write, FileShare.Read);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                if (!exists) writer.WriteLine(RechargeRecord.Header);
                writer.WriteLine(record.ToLine());
                writer.Flush();
                stream.Flush(true);
            }
        }

        private static void LogReject(RechargeResult result, string ip, PendingOrder order = null)
        {
            string detail = order == null
                ? string.Empty
                : $"\t{order.Account}\t{order.Character}\t{RechargeProtocol.FormatYuan(order.Fen)}\t来源 {order.Source}";
            string line = $"拒绝\t{(int)result.Code}\t{result.OrderId}\t{result.Message}\tIP {ip}{detail}";
            LogLine(line);

            lock (RejectLock)
            {
                RecentRejects.AddFirst($"{DateTime.Now:MM-dd HH:mm:ss} {result.OrderId} [{(int)result.Code}] {result.Message} IP {ip}");
                while (RecentRejects.Count > 200) RecentRejects.RemoveLast();
            }
        }

        private static void Log(string message, bool console = true)
        {
            LogLine(message);
            if (console) MessageQueue.Instance.Enqueue("[充值] " + message);
        }

        private static void LogLine(string message)
        {
            try
            {
                lock (FileLock)
                {
                    Directory.CreateDirectory(LogPath);
                    string file = Path.Combine(LogPath, $"{DateTime.Now:yyyy-MM-dd}.log");
                    File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{message}{Environment.NewLine}", new UTF8Encoding(false));
                }
            }
            catch { }
        }
    }
}
