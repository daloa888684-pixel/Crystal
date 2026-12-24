# NPC 比较运算符

LEVEL、CHECKGOLD、CHECKCREDIT 和 CHECKCALC 等原有条件支持六种比较。等于支持 = 与 ==，不等于支持 != 与 <>。比较符两边留空格。

| 比较 | 成立 | 不成立 |
| --- | --- | --- |
| 等于 | CHECKCALC 7 = 7 | CHECKCALC 7 = 8 |
| 不等于 | CHECKCALC 7 != 8 | CHECKCALC 7 != 7 |
| 大于 | CHECKCALC 7 > 6 | CHECKCALC 7 > 7 |
| 小于 | CHECKCALC 7 < 8 | CHECKCALC 7 < 7 |
| 大于等于 | CHECKCALC 7 >= 7 | CHECKCALC 7 >= 8 |
| 小于等于 | CHECKCALC 7 <= 7 | CHECKCALC 7 <= 6 |

CHECKCALC 的旧字符串等值比较区分大小写。新增的两个符号使用对应旧符号的比较规则。

测试页在 ConfigExamples/Envir/NPCs/CompareOperatorsExample.txt。将文件放入验收底板的 Envir/NPCs，绑定一个 NPC，两端各用 1 级且金币为 0 的角色打开。页面为每个条件输出一个 true 或 false，末行显示 CMP-DONE。示例另含原符号、等级、金币、负数、字符串与 NOT 的回归用例。
