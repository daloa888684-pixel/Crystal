# 老 GOM 命令：结婚和拜师

（待并入总手册和 CHM）

结婚、师徒用的是引擎自己的那一套，等级、职业、冷却时间照 `MarriageSystem.ini`、`MentorSystem.ini` 走。这里的命令让 NPC 脚本能办仪式，GOM 说明书里的结婚脚本、收徒脚本可以直接用。

## 判断

| 命令 | 成立 |
| --- | --- |
| `CHECKMARRY` | 自己结过婚 |
| `CHECKPOSEMARRY` | 正前方那个人结过婚 |
| `CHECKMASTER` | 自己有师父 |
| `CHECKISMASTER` | 自己是别人的师父 |
| `HAVEMASTER` | 自己在师徒关系里，师父徒弟都算 |
| `CHECKPOSEMASTER` | 正前方那个人是别人的徒弟 |
| `CHECKPOSEDIR` | 两个人面对面站好 |
| `CHECKPOSEDIR 1`、`CHECKPOSEDIR 2` | 面对面站好，而且 1 是同性别，2 是不同性别 |

## 结婚和离婚

| 命令 | 作用 | 会打开的页面 |
| --- | --- | --- |
| `MARRY` | 开始仪式 | 两边都打开 `[@StartMarry]` |
| `MARRY REQUESTMARRY` | 向对面的人求婚 | 自己 `[@WateMarry]`，对方 `[@RevMarry]` |
| `MARRY RESPONSEMARRY OK` | 答应。写 `FAIL` 是拒绝 | 两边 `[@EndMarry]`，没成是 `[@EndMarryFail]` |
| `UNMARRY` | 开始离婚 | 两边 `[@StartUnMarry]`。没结过婚是 `[@ExeMarryFail]` |
| `UNMARRY REQUESTUNMARRY` | 提出离婚。对方也执行一次就是同意 | 自己 `[@WateUnMarry]`，对方 `[@RevUnMarry]`，办完两边 `[@UnMarryEnd]` |
| `UNMARRY RESPONSEUNMARRY` | 同意离婚。后面写 `FAIL` 是不同意 | 两边 `[@UnMarryEnd]` |
| `UNMARRY REQUESTUNMARRY FORCE` | 强行离婚，对方不在也行 | 自己 `[@UnMarryEnd]` |
| `DELMARRY` | 清掉结婚信息 | 无 |

没站好时打开 `[@MarryCheckDir]`（对面没人）、`[@MarryDirErr]`（对方没转过来）、`[@HumanTypeErr]`（对面不是人）、`[@MarrySexErr]`（同性别）。离婚对应 `[@UnMarryCheckDir]`、`[@UnMarryTypeErr]`。

## 拜师和出师

由徒弟来点。

| 命令 | 作用 | 会打开的页面 |
| --- | --- | --- |
| `MASTER` | 开始仪式 | 徒弟 `[@StartGetMaster]`，师父 `[@StartMaster]` |
| `MASTER REQUESTMASTER` | 向对面的人拜师 | 徒弟 `[@WateMaster]`，师父 `[@RevMaster]` |
| `MASTER RESPONSEMASTER OK` | 收下。写 `FAIL` 是不收 | 两边 `[@EndMaster]`，没成是 `[@EndMasterFail]` |
| `UNMASTER` | 开始出师 | 两边 `[@StartUnMaster]`。没有师徒关系是 `[@ExeMasterFail]` |
| `UNMASTER REQUESTUNMASTER` | 提出出师。对方也执行一次就是同意 | 自己 `[@WateUnMaster]`，对方 `[@RevUnMaster]`，办完两边 `[@UnMasterEnd]` |
| `UNMASTER RESPONSEUNMASTER` | 同意出师 | 两边 `[@UnMasterEnd]` |
| `UNMASTER REQUESTUNMASTER FORCE` | 强行解除，自己进入冷却：引擎的和 `CoolDays` 哪个长算哪个 | 自己 `[@UnMasterEnd]` |

师父去点出师时打开 `[@UnIsMaster]`。没站好是 `[@MasterCheckDir]`、`[@MasterDirErr]`、`[@UnMasterCheckDir]`。

出师有两条规矩，写在 `Configs/OldGomMaster.ini`（第一次用时生成，改完存盘就生效）：

| 设置 | 默认 | 作用 |
| --- | --- | --- |
| `MinLevel` | 35 | 徒弟到了几级才能出师，0 是不限。没到时打开 `[@UnMasterError]`；强行解除还是可以，但不打开 `[@UnMasterEnd]` |
| `CoolDays` | -1 | 双方同意出师以后，师徒两人几天内不能再拜师收徒；强行出师的只管自己。-1 是照 `MentorSystem.ini` 的 `MentorshipLength`，0 是不限 |

## 请求什么时候作废

- 求婚、离婚、拜师、出师的请求，60 秒没回应，或者提出的人走出视线，就不算数了，要重新提。
- 回应只认 `OK` 和 `FAIL`。写成别的字不执行，日志会写明。

## 奖励要限次数

`[@EndMarry]`、`[@UnMasterEnd]` 里发东西，要用变量记下领过没有。离了再结、出师再拜，这些页都会再打开：

```text
[@UnMasterEnd]
#IF
CHECKVAR U21 = 0
#ACT
MOV U21 1
GIVEGOLD 100000
```

## 和引擎自己的窗口怎么配合

- 脚本写了 `[@RevMarry]`（或 `[@RevUnMarry]`、`[@RevMaster]`）：由这一页来问对方，不再弹引擎的窗口，也不要求对方先打开“允许求婚”“允许拜师”。
- 脚本没写：弹引擎自己的窗口，对方的开关照旧要打开。
- 上面任何一页没写，就不打开，不影响结果。条件不够时引擎会在聊天栏说明原因。

## 示例

```text
[@Main]
#SAY
<我要结婚/@结婚> <我要离婚/@离婚>

[@结婚]
#IF
CHECKPOSEDIR 2
#ACT
MARRY
#ELSESAY
两个人面对面站好再来。

[@StartMarry]
#SAY
你愿意和对方共度一生吗？
<我愿意，我来说/@求婚>

[@求婚]
#ACT
MARRY REQUESTMARRY

[@RevMarry]
#SAY
对方向你求婚了。
<答应/@答应> <再想想/@拒绝>

[@答应]
#ACT
MARRY RESPONSEMARRY OK

[@拒绝]
#ACT
MARRY RESPONSEMARRY FAIL

[@EndMarry]
#SAY
恭喜二位！

[@离婚]
#ACT
UNMARRY REQUESTUNMARRY

[@RevUnMarry]
#SAY
对方想和你离婚。
<同意/@离婚>
```
