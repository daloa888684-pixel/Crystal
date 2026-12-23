# GOM 打开商铺触发

在 `Envir/NPCs/00Default.txt` 写 `[@OpenShop]` 或 `[@_OpenShop]`。玩家实际打开游戏商铺时，在本人身上执行。用客户端入口打开，或使用 `OpenSndaShopDlg` 打开，走同一条游戏商铺通知。连续打开的通知仍沿用服务端原有的 400 毫秒间隔。

已写 `OpenGameShop` 的脚本继续优先执行该页。购买完成事件仍用原有 `GameShopBought`，可读取物品名、数量和实际金额。

~~~text
[@OpenShop]
#ACT
LOCALMESSAGE "已进入游戏商铺。" System
~~~
