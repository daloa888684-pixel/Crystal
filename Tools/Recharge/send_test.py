#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Crystal 通用充值接口 —— 测试发送脚本（只用 Python 自带库）。

你自己的支付回调收到“支付成功”后，按这里的格式签名、POST 给游戏服务器即可。

用法示例：
  python send_test.py --secret 你的密钥 --account test1 --amount 6 --order T0001
  python send_test.py --secret 你的密钥 --character 角色名 --amount 30.00
  python send_test.py --secret 错误密钥 --account test1 --amount 6      # 测试签名错误
  python send_test.py --secret 你的密钥 --account test1 --amount 6 --order T0001   # 再发一次测试重复订单
"""
import argparse
import hashlib
import hmac
import json
import sys
import time
import urllib.error
import urllib.parse
import urllib.request


def sign(fields: dict, secret: str) -> str:
    """除 sign 外的非空字段按键名升序拼成 k=v&k=v（值不做 URL 编码），HMAC-SHA256 后转小写十六进制。"""
    canonical = "&".join(f"{k}={fields[k]}" for k in sorted(fields) if k != "sign" and fields[k] != "")
    return hmac.new(secret.encode("utf-8"), canonical.encode("utf-8"), hashlib.sha256).hexdigest()


def main() -> int:
    ap = argparse.ArgumentParser(description="向 Crystal 服务器发送一条测试充值通知")
    ap.add_argument("--url", default="http://127.0.0.1:5680/recharge")
    ap.add_argument("--secret", required=True, help="与 Configs/Recharge.ini 里的 SecretKey 一致")
    ap.add_argument("--account", default="", help="游戏账号（account 和 character 至少填一个）")
    ap.add_argument("--character", default="", help="角色名")
    ap.add_argument("--amount", required=True, help="金额，单位元，如 6 或 6.00")
    ap.add_argument("--order", default="", help="订单号，不填自动生成")
    ap.add_argument("--note", default="", help="备注（可选）")
    ap.add_argument("--timestamp", type=int, default=0, help="Unix 秒，不填用当前时间；填很早的时间可测过期")
    args = ap.parse_args()

    fields = {
        "order_id": args.order or f"TEST{int(time.time() * 1000)}",
        "amount": args.amount,
        "timestamp": str(args.timestamp or int(time.time())),
        "account": args.account,
        "character": args.character,
        "note": args.note,
    }
    fields = {k: v for k, v in fields.items() if v != ""}
    fields["sign"] = sign(fields, args.secret)

    body = urllib.parse.urlencode(fields).encode("utf-8")
    req = urllib.request.Request(args.url, data=body, method="POST",
                                 headers={"Content-Type": "application/x-www-form-urlencoded; charset=utf-8"})
    print("发送：", fields)
    try:
        with urllib.request.urlopen(req, timeout=15) as resp:
            status, text = resp.status, resp.read().decode("utf-8")
    except urllib.error.HTTPError as e:
        status, text = e.code, e.read().decode("utf-8", "replace")
    except urllib.error.URLError as e:
        print("连不上服务器：", e.reason)
        return 2

    print("HTTP", status)
    try:
        print(json.dumps(json.loads(text), ensure_ascii=False, indent=2))
    except ValueError:
        print(text)
    return 0 if status == 200 else 1


if __name__ == "__main__":
    sys.exit(main())
