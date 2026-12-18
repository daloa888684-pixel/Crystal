using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Server.MirEnvir.Recharge
{
    /// <summary>
    /// 充值通知的协议部分（不依赖游戏世界，方便单独测试）。
    ///
    /// 请求：POST {Path}，Content-Type: application/x-www-form-urlencoded，UTF-8。
    /// 字段：order_id（必填）、amount（必填，单位元，最多两位小数）、timestamp（必填，Unix 秒）、
    ///       account 或 character（至少一个）、note（可选）、nonce（可选）、sign（必填）。
    /// 签名：除 sign 外所有非空字段按键名 ASCII 升序，拼成 k1=v1&amp;k2=v2（值用原文，不做 URL 编码），
    ///       sign = 小写十六进制 HMAC-SHA256(key = SecretKey, message = 上面的字符串)。
    /// </summary>
    public static class RechargeProtocol
    {
        public const int MaxBodyBytes = 16 * 1024;

        private static readonly Regex OrderIdRegex = new Regex(@"^[A-Za-z0-9_\-\.]{1,64}$", RegexOptions.Compiled);
        private static readonly Regex AmountRegex = new Regex(@"^\d{1,9}(\.\d{1,2})?$", RegexOptions.Compiled);

        public static Dictionary<string, string> ParseForm(string body)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(body)) return result;

            foreach (string pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.IndexOf('=');
                string key = eq < 0 ? pair : pair.Substring(0, eq);
                string value = eq < 0 ? string.Empty : pair.Substring(eq + 1);
                key = Decode(key).Trim();
                value = Decode(value);
                if (key.Length == 0) continue;
                result[key] = value; // 重复键以最后一个为准
            }
            return result;
        }

        private static string Decode(string text)
        {
            return Uri.UnescapeDataString(text.Replace('+', ' '));
        }

        public static string BuildCanonical(IDictionary<string, string> fields)
        {
            var keys = fields.Keys
                .Where(k => !string.Equals(k, "sign", StringComparison.Ordinal) && !string.IsNullOrEmpty(fields[k]))
                .OrderBy(k => k, StringComparer.Ordinal);
            return string.Join("&", keys.Select(k => k + "=" + fields[k]));
        }

        public static string Sign(IDictionary<string, string> fields, string secret)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(BuildCanonical(fields)));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        public static bool VerifySign(IDictionary<string, string> fields, string secret)
        {
            if (!fields.TryGetValue("sign", out string given) || string.IsNullOrEmpty(given)) return false;
            string expected = Sign(fields, secret);
            byte[] a = Encoding.ASCII.GetBytes(expected);
            byte[] b = Encoding.ASCII.GetBytes(given.Trim().ToLowerInvariant());
            return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
        }

        public static bool IsValidOrderId(string orderId) => orderId != null && OrderIdRegex.IsMatch(orderId);

        /// <summary>把“6”“6.5”“6.00”解析成分。</summary>
        public static bool TryParseAmount(string text, out long fen)
        {
            fen = 0;
            if (text == null || !AmountRegex.IsMatch(text.Trim())) return false;
            decimal yuan = decimal.Parse(text.Trim(), CultureInfo.InvariantCulture);
            fen = (long)(yuan * 100m);
            return fen > 0;
        }

        public static string FormatYuan(long fen) => (fen / 100m).ToString("0.00", CultureInfo.InvariantCulture);

        /// <summary>名字里不允许出现制表符、换行等控制字符（流水文件按制表符分列）。</summary>
        public static bool IsCleanText(string text, int maxLength)
        {
            if (text == null) return true;
            if (text.Length > maxLength) return false;
            foreach (char c in text)
                if (char.IsControl(c)) return false;
            return true;
        }

        public static string CleanNote(string note)
        {
            if (string.IsNullOrEmpty(note)) return string.Empty;
            var sb = new StringBuilder(note.Length);
            foreach (char c in note)
                sb.Append(char.IsControl(c) ? ' ' : c);
            string s = sb.ToString().Trim();
            return s.Length > 64 ? s.Substring(0, 64) : s;
        }

        /// <summary>
        /// 计算元宝：基础 = 分 × 比例 ÷ 100（向下取整）；档位加赠取满足的最高档；首充另加百分比和固定值。
        /// </summary>
        public static void CalculateCredit(long fen, bool isFirst, out uint baseCredit, out uint bonus)
        {
            ulong b = (ulong)fen * RechargeConfig.Ratio / 100UL;
            decimal yuan = fen / 100m;

            int tierPct = 0;
            foreach (var tier in RechargeConfig.TierList)
                if (yuan >= tier.Key) tierPct = tier.Value;

            ulong extra = b * (ulong)tierPct / 100UL;

            if (isFirst && yuan >= RechargeConfig.FirstBonusMinAmount)
            {
                extra += b * (ulong)RechargeConfig.FirstBonusPercent / 100UL;
                extra += RechargeConfig.FirstBonusFixed;
            }

            baseCredit = (uint)Math.Min(b, uint.MaxValue);
            bonus = (uint)Math.Min(extra, uint.MaxValue - (ulong)baseCredit);
        }

        public static string JsonEscape(string s)
        {
            if (s == null) return string.Empty;
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
