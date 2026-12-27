# 老 GOM 命令第五批：状态、精准爆率、随机抽字、对着别人跑命令

（待并入总手册和 CHM）

## 精准爆率

爆率文件里，物品名后面加 `|@页面`。几率中了以后，再问脚本这一件掉不掉。

```
1/50 屠龙|@爆屠龙
```

页面写在 `00Default.txt`：

```text
[@爆屠龙]
#IF
SMALL <$STR(G61)> 3
#ACT
INC G61 1
ALLOWDROP 1
GLOBALMESSAGE "<$USERNAME> 在 <$MONNAME> 身上爆出了 <$SCATTERITEMNAME>" System
```

上面的意思是全服最多掉 3 把。

- 写了 `ALLOWDROP 1` 才掉。没写、写 0、`00Default.txt` 里没有这一页，都不掉。
- 算在打死怪的那个人头上。没有人打死（比如怪打死怪），这一件不掉。
- 分组爆率里的物品也能写。金币不能写。
- 只有怪物（挖肉也算）、钓鱼和脚本 `DROP` 用的爆率文件能写。宝箱、黑铁盒、分解的爆率文件（`00Strongbox`、`00Blackstone`、`00Awakening`）里写了，启动时报错，那一行不用。
- 次数在掉之前就加了。地上放不下没掉成，也算用掉一次。
- 页面里能用 `<$SCATTERITEMNAME>`（物品）、`<$MONNAME>`（怪物）、`<$SCATTERITEMX>`、`<$SCATTERITEMY>`（掉在哪）。
- 每次中了几率都要跑一遍，页面里别写重活。

## 身上的状态

| 写法 | 做什么 |
|---|---|
| `CHECKSTATEVALUE 11` | 现在有没有这种状态 |
| `GETSTATEVALUE 11 N1` | 还剩几秒，放进 N1。没有是 0 |

编号和老 GOM 一样：0 绿毒、1 红毒、2 不能攻击、4 不能移动、5 麻痹、8 隐身、9 神圣战甲、10 幽灵盾、11 魔法盾、12 冰冻、14 蛛网、16 无极真气。13 紫毒和 15 护体神盾引擎没有，写了会报错。

状态变化时跑的页，写在 `00Default.txt`，`<$PARAM1>` 是编号：

| 页面 | 什么时候跑 |
|---|---|
| `[@BuffClose]` | 隐身、神圣战甲、幽灵盾、魔法盾没了（8、9、10、11） |
| `[@Buff2Open]`、`[@Buff2Close]` | 增益药水开始、结束：0 攻击、1 魔法、2 道术、3 攻速、4 生命、5 魔法值 |

## 对着别人跑一条命令

命令前面加前缀，这一条就换成别人来跑：

| 前缀 | 是谁 |
|---|---|
| `P.` | 自己面前一格的人 |
| `S1.`、`<$STR(S1)>.` | 变量 S1 里写着名字的那个人，要在线 |

```text
[@给对面回血]
#IF
P.CHECKLEVELEX > 0
CHECKGOLD >= 10000
#ACT
TAKEGOLD 10000
P.HUMANHP + 500
P.LOCALMESSAGE "有人花 1 万金币给你回了 500 血" System
#ELSEACT
LOCALMESSAGE "面前没有人，或者金币不够 1 万" System
```

- 面前没人、名字不在线、那条命令没做成，都停在这一条，后面的不跑。所以先扣后给：要收别人的东西，把收的那条写在前面，给的写在后面。
- 页面里的 `<$USERNAME>` 这些，在带前缀的那一条里是**对方**的。要把自己的名字带过去，用 `P.MOVEX S9 <$USERNAME>`：变量是对方的，值是自己的。
- `GOTO`、`BREAK`、`CLOSE` 这些换页面、停脚本的，不能加前缀，写了会报错。
- 收别人的东西、扣别人的钱，对方不会先看到提示。要让对方同意的，别这么写。

## 数字输入框

```text
[@Main]
#SAY
<买几个/@@InputInteger1>

[@InputInteger1]
#IF
LARGE N1 0
SMALL N1 100
#ACT
LOCALMESSAGE "你填了 <$STR(N1)>" System
#ELSEACT
LOCALMESSAGE "一次买 1 到 99 个" System
```

填的数放进同号的 N 变量，编号 1 到 99。只收 0 以上的整数，别的会提示“只能填数字”，页面不跑。大小要自己在 `#IF` 里再查。

## 抽字

| 写法 | 做什么 |
|---|---|
| `RANDOMTEXT NEWRANDOM*甲|乙|丙* | S1` | 三个里随便抽一个，放进 S1。倒数第二个参数是隔开用的字符 |
| `RANDOMTEXT RANDOM*{1/10}甲|{1/1}乙* | S1` | 从左到右一个个试，1/10 中甲，不中就是乙。都没中，S1 是空的 |
| `RANDOMSPLIT 甲#2|乙#1 0 S1 2 S2` | 按几率抽一个放进 S1（甲占两份，乙占一份），剩下的放进 S2，能接着抽。0 只要名字，1 只要几率，2 两样都要 |

抽到的是字，要给东西还得自己写 `GIVE`，也要先收了钱再抽。

## 当前怪物的血

写在 `[@Attack]`、`[@MagicAttack]` 这些打怪的页里。

- `M.CHECKHPPER < 30`：怪剩的血不到三成。后面加 1 按千分比，加 2 按万分比。
- `M.ADDHPPER + 10`、`- 10`、`= 50`：按最大血量的百分比加、扣、改成。后面的 1、2 一样。

## 别的

| 写法 | 做什么 |
|---|---|
| `INC N1 1`、`DEC N1` | 临时变量加减。原来只有 U、G 这些能用，N1、S1 写了没反应 |
| `CHECKWARGUILD`、`CHECKALLYGUILD` | 不写行会名，就是查当前对象的行会和自己的是不是敌对、同盟 |
| `CHECKREVIVAL N1` | 现在死了，身上的复活装备能不能救回来。N1 是还要等几秒，没戴是一个很大的数 |
| `CHECKLEVELEX > 40` | 等级比较，和 `LEVEL > 40` 一样，能加前缀 |
| `ENABLESENDSAY` | 解除禁言 |
| `CHANGEPERMISSION 0` | 收回管理权限，到他下线为止。给权限的写法（`CHANGEPERMISSION 10`）引擎不收：老版本里常拿它藏后门 |
| `PLAYMUSIC 100.mp3 1 0`、`PLAY 100.mp3` | 放声音。最后一个数：0 自己、1 全服、2 同地图、4 同屏。次数引擎不认，都放一遍 |

声音文件要先登记：第一次用会生成 `Configs\GomSounds.txt`，一行写一个 `100.mp3 19000`，编号就是客户端 `Sound` 文件夹里的文件（`1900-0.wav`）。

对话里能显示：

| 写法 | 是什么 |
|---|---|
| `<$REPAIRDOORGOLD>`、`<$REPAIRWALLGOLD>`、`<$ARCHERFEE>` | 修沙城的门、墙、弓箭手要多少金币 |
| `<$UPGRADEWEAPONFEE>`、`<$USERWEAPON>` | 升级手上武器要多少金币、正在升级（没有就是手上）的武器名 |
| `<$CURRTEMCOLOR>`、`<$CURITEMCOLOR>` | 触发页里那件物品的名字颜色，0 到 255，没改过是 255 |
| `<$NPCINPUT(1)>` | 和 `<$ETNPCINPUT(1)>` 一样 |
