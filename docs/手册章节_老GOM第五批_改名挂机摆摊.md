# 老 GOM 命令第五批：在线改名、挂机、摆摊

（待并入总手册和 CHM）

## 在线改名

```text
[@Main]
#SAY
<查一查名字能不能用/@@InputString1>
<花 100 万金币改名/@@InputString2>

[@InputString1]
#ACT
QUERYHUMNAMEEXIST S1

[@InputString2]
#IF
CHECKGOLD >= 1000000
#ACT
CHANGEHUMNAME S2
TAKEGOLD 1000000
#ELSEACT
LOCALMESSAGE "改名要 100 万金币" System
```

先改名再收钱：没改成会停在 `CHANGEHUMNAME`，后面的 `TAKEGOLD` 不跑，不会白收。

结果写在 `00Default.txt`：

```text
[@ChangeHumNameOK]
#ACT
CHANGEHUMNAMEFILE ..\QuestDiary\会员名称.txt
#SAY
改好了。旧名字：<$USERNAME>
新名字：<$USERNEWNAME>

[@HumNameExists]
#SAY
「<$USERNEWNAME>」已经有人用了，换一个吧。
```

| 页面 | 什么时候跑 |
|---|---|
| `[@QueryHumNameOK]` | 查过了，这个名字能用 |
| `[@NameLengthFail]` | 太短或太长。引擎的名字是 3 到 15 个字 |
| `[@HumNameFilter]` | 有不让用的字，或者在 `DisabledChars.txt` 里 |
| `[@HumNameExists]` | 有人用了 |
| `[@ChangeHumNameOK]` | 马上要改。这一页里 `<$USERNAME>` 还是旧名字 |
| `[@ChangeingHumName]` | 通过改名校验后显示一次进度。页面只写 `#SAY` 文字，可放 `@exit` 或 `@close` |
| `[@ChangeHumNameFail]` | 没改成：在队伍里、在跨服地图、存盘出错 |

- `Envir\NameLists` 里的名单（`ADDNAMELIST` 记的那些）自动换成新名字。
- **别的文件要自己换。** 只要是按名字记“领过没有”“是不是会员”的文件，都在 `[@ChangeHumNameOK]` 里写一条 `CHANGEHUMNAMEFILE`。漏了的话，改个名字就能再领一次。它换整行的名字、`[名字]`，还有“名字 数值”这样开头的行。
- 行会、邮件、合过区的改名记录引擎自己换。改完马上生效：自己头顶和人物面板、宝宝名字、行会名单、别人的好友名单、配偶和师徒窗口都换，不用重新登录。
- 引擎马上就出结果，所以老 GOM 的 `[@QueryingHumName]`、`[@ChangeingHumName]`（请稍候）用不上，写了也不报错。

## 离线挂机

```text
[@离线挂机]
#IF
INSAFEZONE
CHECKGOLD >= 300000
#ACT
TAKEGOLD 300000
OFFLINEPLAY 480 2000
#ELSEACT
LOCALMESSAGE "要在安全区，还要 30 万金币" System
```

意思是：下线挂 480 分钟，一分钟 2000 经验。

- **和老 GOM 不一样：** 人直接下线，不会站在地图上。下次上线时，按离开了几分钟一次给经验，最多算到买的分钟数。
- `OFFLINEPLAY` 和 `OFFLINE` 下线时会提示「已开始离线挂机。角色已下线，下次登录时结算挂机收益。」服务端日志也会写明离线挂机。请同时更新 M2 和客户端，旧客户端只会显示连接断开。
- 一次只算一回，上线就清掉。没挂满就上来的，剩下的不退。
- 有经验加成的照样加成，提示里写的是加成前的数。
- 上线那张地图不给经验的，先留着，换张给经验的地图再上线就给。留着的时候再写一次 `OFFLINEPLAY`，以新的为准，旧的就没了。
- `OFFLINEPLAY 100`：不写经验，就只是下线。最多 10080 分钟（7 天）。
- `OFFLINE 60 2000`：每 60 秒 2000 经验，最多算 24 小时。

## 自动挂机（内挂）

玩家按内挂键开始挂机时，先跑 `00Default.txt` 里的 `[@StartAutoPlayGame]`：

```text
[@StartAutoPlayGame]
#IF
CHECK [222] 1
#ACT
STARTAUTOPLAYGAME 100 60 1
#ELSEACT
LOCALMESSAGE "你没有开通挂机" System
```

- 这一页里跑到了 `STARTAUTOPLAYGAME` 才让挂，没跑到就停。没写这一页，照原来的，谁都能挂。
- 停下来以后跑 `[@StopAutoPlayGame]`。
- `STARTAUTOPLAYGAME`、`STOPAUTOPLAYGAME` 写在 NPC 上，就是叫这个人的客户端开始、停止。要新客户端。
- 后面三个数（范围、间隔、模式）收下不用：范围和打法是玩家自己在内挂窗口里设的，最大范围在 M2 里管。
- `CHECKAUTOPLAYGAME`：现在是不是在挂机。
- 禁止挂机的地图，脚本也叫不动。

## 摆摊和个人商店

引擎的摊位怎么开、怎么买，看“商城商品管理”那一章。这里是脚本能管的：

| 写法 | 做什么 |
|---|---|
| `SETSHOPNAME 【极品摊位】` | 改店名，不能和别人一样 |
| `ADDSHOPITEM 物品 数量 2 价格` | 把背包里的东西上架。第三个是货币，引擎的摊位只收金币，写 2，别的会报错 |
| `DELSHOPITEM 物品 数量 0` | 下架放回背包。最后写 1 是直接删掉。数量要和上架时那一份一样 |
| `GETSHOPITEMCOUNT 0 N0` | 摊上有几件，放进 N0。引擎摆摊和个人商店是同一个，写 0 写 1 一样 |
| `OPENSHOPDLG 0`、`OPENSHOPDLG 1` | 列出现在开着的店、列出自己摊上的东西。引擎没有商店窗口，显示在聊天栏 |
| `SETUSERSHOPBUSINESS 人名 0` | 不许他开店，马上收摊。写 1 恢复 |

上架、下架没做成（东西不够、被下面的触发拦住），后面的动作不跑。

触发页写在 `00Default.txt`：

| 页面 | 什么时候跑 | 怎么拦 |
|---|---|---|
| `[@StartMyShop]` | 开摊之前 | `FORBIDMYSHOP` |
| `[@ConfirmShopItemUp]` | 上架之前 | `CONFIRMSHOPITEMUP 1` |
| `[@ConfirmShopItemDown]` | 下架之前 | `CONFIRMSHOPITEMDOWN 1` |
| `[@BeginBuyUserItem]` | 买之前，是买的那个人在跑 | `STOPOP` |
| `[@BuyUserShopItem]` | 买家买好了 | 拦不了 |
| `[@GetUserShopItemMoney]` | 卖家收到钱（在线才跑） | 拦不了 |

```text
[@StartMyShop]
#IF
NOT INSAFEZONE
#ACT
FORBIDMYSHOP
LOCALMESSAGE "要在安全区摆摊" System
```

页面里能用：`<$USERSHOPSELLER>` 卖家、`<$USERSHOPBUYER>` 买家、`<$CURRTEMNAME>` 物品、`<$BUYITEPRICE>` 价格（老 GOM 就是这么拼的）、`<$BUYITEMMONEYTYPE>` 和 `<$BUYITEMMONEYTYPENAME>` 货币（总是 2 和金币）、`<$SHOPNAME>` 自己的店名。
