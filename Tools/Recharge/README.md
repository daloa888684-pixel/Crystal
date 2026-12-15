# Crystal 通用充值到账接口

不绑定任何支付平台。你自己的支付回调（或收款后台）确认收到钱以后，按下面的格式通知游戏服务器，服务器就给账号发元宝。

本接口**不收钱、不连支付平台**，只负责“收到可信通知 → 发元宝 → 记流水”。

## 1. 开启

第一次启动服务器后会自动生成 `Configs/Recharge.ini`（默认关闭）。改好后重启服务器，或游戏里 GM 输入 `@充值重载`。

```ini
[General]
Enabled=True                              ; 开关，默认 False
ListenPrefix=http://127.0.0.1:5680/       ; 监听地址。非本机地址在 Windows 上要管理员身份或 netsh urlacl
Path=/recharge                            ; 接口路径
SecretKey=换成至少16位的随机字符串          ; 签名密钥，和你的支付端保持一致，不要外泄
AllowedIPs=127.0.0.1                      ; IP 白名单，逗号分隔；留空=不限（不建议）
TimestampWindowSeconds=300                ; 时间戳允许误差（秒），0=不检查
ResponseTimeoutSeconds=10                 ; 等待主线程处理的最长时间
SaveDelaySeconds=10                       ; 到账后多少秒内把账号数据写盘

[Credit]
Ratio=100                                 ; 1 元 = 多少元宝
MinAmount=1                               ; 单笔最低（元）
MaxAmount=50000                           ; 单笔最高（元）
NotifyPlayer=True                         ; 在线玩家弹提示

[Bonus]
FirstBonusPercent=0                       ; 首充额外赠送百分比（每个账号第一笔）
FirstBonusFixed=0                         ; 首充额外赠送固定元宝
FirstBonusMinAmount=0                     ; 首充奖励的最低金额（元）
Tiers=                                    ; 档位加赠，满多少元:百分比，例 100:5,500:10,1000:15（取满足的最高档）
```

密钥为空、还是默认占位文字、或短于 16 位时，接口不会启动（控制台会提示）。

## 2. 请求格式

- 方法：`POST`
- 地址：`http://服务器IP:5680/recharge`
- Content-Type：`application/x-www-form-urlencoded`，UTF-8

| 字段 | 必填 | 说明 |
|---|---|---|
| order_id | 是 | 你那边的订单号，1–64 位字母/数字/`_` `-` `.`。**同一订单号只会发一次** |
| amount | 是 | 实付金额，单位**元**，最多两位小数，如 `6`、`6.00`、`68.5` |
| timestamp | 是 | 发送时的 Unix 时间（秒） |
| account | 二选一 | 游戏账号 |
| character | 二选一 | 角色名（只填角色名时，元宝发到该角色所在账号；两个都填时会检查角色是否属于该账号） |
| note | 否 | 备注，最多 64 字，会写进流水 |
| nonce | 否 | 随机串，参与签名，可不用 |
| sign | 是 | 签名，见下 |

### 签名算法

1. 取除 `sign` 以外、值不为空的所有字段；
2. 按键名 ASCII 升序排序；
3. 拼成 `键=值&键=值`，**值用原文，不做 URL 编码**；
4. `sign = HMAC-SHA256(密钥=SecretKey, 内容=上面的字符串)`，结果转**小写十六进制**（64 位）。

例：密钥 `test-secret-1234567890`，字段 `account=test1, amount=6, order_id=T0001, timestamp=1797360331`

```
签名串：account=test1&amount=6&order_id=T0001&timestamp=1797360331
sign  ：89d4fb5cdd78c82f954b85134f4ae02bef9bd4791fc653070aa06524c8f8dc5a
```

## 3. 返回

返回 JSON（UTF-8）：

```json
{"code":0,"result":"success","msg":"已到账（玩家在线）","order_id":"T0001","credit":1200,"bonus":600}
```

| code | HTTP | result | 含义 | 你的支付端应该 |
|---|---|---|---|---|
| 0 | 200 | success | 已到账 | 标记订单完成 |
| 1 | 200 | duplicate | 这个订单号之前已经到账过，本次没再发 | 也当成完成 |
| 400 | 400 | fail | 字段缺失/格式不对/金额超范围 | 检查参数 |
| 401 | 401 | fail | 签名错误 | 检查密钥和签名串 |
| 402 | 400 | fail | 时间戳超出误差 | 检查两边服务器时间 |
| 403 | 403 | fail | IP 不在白名单 | 改 AllowedIPs |
| 404 | 404 | fail | 账号/角色不存在，或角色不属于该账号 | 人工核对，必要时 GM 补单 |
| 409 | 409 | fail | 订单号已存在，但账号或金额不一样 | 人工核对 |
| 500/503/504 | 同 | fail | 服务器出错/正在关闭/处理超时 | **用同一个订单号重试**（不会重复发） |

判断成功只看 `result` 是 `success` 或 `duplicate`。

## 4. 到账规则

- 元宝 = 金额(分) × Ratio ÷ 100，向下取整；再加档位赠送和首充赠送。
- 玩家在线：立即加元宝并弹提示；离线（或在选角色界面）：直接加到账号上，登录后看到的就是新余额。
- 先写流水 `Recharge/orders.txt` 再发元宝；流水写失败就不发并返回 500，让对方重试。
- 账号数据在到账后 `SaveDelaySeconds` 秒内写盘。若服务器在这段时间里崩溃，以 `orders.txt` 为准核对（每行有“到账后余额”）。
- 所有请求（到账/重复/拒绝）都记在 `Recharge/Logs/日期.log`。

## 5. GM 命令（需要 GM 登录）

| 命令 | 作用 |
|---|---|
| `@补单 账号或角色名 金额(元) 订单号` | 手工补发一笔（走同样的去重和赠送规则，流水来源记为 gm:名字） |
| `@充值查询 订单号` | 查这笔订单是否到账，以及最近被拒的原因 |
| `@充值记录 账号或角色名` | 查账号的累计充值和最近 10 笔 |
| `@充值重载` | 重新读取 Recharge.ini 并重启接口 |

英文别名：`@RECHARGEADD` `@RECHARGEQUERY` `@RECHARGELIST` `@RECHARGERELOAD`。

## 6. 测试脚本

- `send_test.py`（Python 3，只用自带库）
- `send_test.ps1`（Windows PowerShell，不用装任何东西）

```
python send_test.py --secret 你的密钥 --account test1 --amount 6 --order T0001
powershell -ExecutionPolicy Bypass -File send_test.ps1 -Secret 你的密钥 -Account test1 -Amount 6 -Order T0001
```

## 7. 接真实支付时要做的

1. 在你的支付回调里先按**支付平台自己的规则**验签、确认已付款、核对金额；
2. 再按本文格式签名，POST 到游戏服务器；
3. 收到 `success`/`duplicate` 才告诉支付平台“处理成功”，否则让它重试；
4. 游戏服务器最好只让回调服务器的 IP 访问（AllowedIPs），端口不要对公网开放。
