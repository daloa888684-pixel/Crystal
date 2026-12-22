# DELITEMBYMAKEINDEX 按唯一编号删除背包物品

NPC #ACT 中可写 DELITEMBYMAKEINDEX 12345，也可一次写多个编号，例如 DELITEMBYMAKEINDEX 12345,12346。只删除当前人物背包内编号完全一致的这件物品。编号不存在或重复时跳过。叠加物品匹配整个格。保护中的租赁物和结婚戒指沿用通用脚本扣除规则。

装备、仓库、其他角色的同名物品不受影响。仍可使用 TAKE 按物品名称和数量扣除。