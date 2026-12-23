# SORTVARTOLIST 导出自定义变量排行

写法为 `SORTVARTOLIST 变量名 来源文件 输出文件 排序模式 输出格式`。排序模式 0 为降序、1 为升序。输出格式 0 只写角色名，1 在角色名后写数值。同分按角色名排序。支持负数和 64 位整数。

例如 `SORTVARTOLIST 积分 ..\QuestDiary\积分.txt ..\QuestDiary\积分排名.txt 0 1`。两个路径沿用现有脚本文本目录和扩展名设置。同一文件不能同时作来源和输出。缺少对应记录、数值有误或同名重复且分数冲突时，保留已有排行榜。

来源可以按变量分节，例如 `[积分]` 下列出 `角色甲=10`、`角色乙=-2`。也可以按角色分节，例如 `[角色甲]` 下写 `积分=10`。同时存在两种记录时，以同名变量节为准。排序读取这份变量文件。雄哥自己的自动存档变量可继续用 `SORTVAR` 直接求排行。

命令参数依据 [GOM 自定义变量排序](https://gomwxf.com/help/gamrofmir1108/topics/%E6%B8%B8%E6%88%8F%E5%BC%95%E6%93%8E%E5%8F%8D%E5%A4%96%E6%8C%82%E7%B3%BB%E7%BB%9F/%E5%8A%9F%E8%83%BD%E6%93%8D%E4%BD%9C%E5%91%BD%E4%BB%A4/%E8%87%AA%E5%AE%9A%E4%B9%89%E5%8F%98%E9%87%8F%E6%8C%89%E5%8F%98%E9%87%8F%E5%80%BC%E5%A4%A7%E5%B0%8F%E6%8E%92%E5%BA%8F%5B%21%5D.htm)。

## 自定义积分榜 NPC 示例

`ConfigExamples/Envir/NPCs/CustomRankingExample.txt` 是一个只读取积分榜的 NPC。用 `SORTVAR` 读取引擎保存的个人变量，再用 `GETRANK` 查当前查看者的名次。示例使用前两名，人数不足时留空角色名，未上榜的个人名次为 0。

把以下两句加入服务端活动的成功结算页，按玩法调整增加值。保留 NPC 示例中的同名个人变量。战斗、累积在线、任务结算等可各用不同变量，配置独立榜单。

    VAR Integer HUMAN ArenaRankScore
    CALCVAR HUMAN ArenaRankScore + 1

默认统计有记录的角色，包括下线角色。只看在线时，在 NPC 的两句排行命令后都加 `ONLINE`。扩展名次时同步调整 `SORTVAR` 的名额和对应的名字、分数显示行。角色名和分数的变量区间应各自连续，并避开正在使用的变量编号。
