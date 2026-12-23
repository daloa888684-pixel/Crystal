# GOM 商铺购买基础触发

在 `Envir/NPCs/00Default.txt` 写 `[@BuyShopItem]` 或 `[@_BuyShopItem]`。商品交付和扣款均成功后，购买者执行此页。原生 `GameShopBought` 页面存在时优先执行原生页面。

`<$STR(S0)>` 为商品显示名，`<$STR(M0)>` 为该笔订单实际扣下的金额。这两个参数只在本次回调内可用。旧版扩展页面的货币编码及批量购买参数需另外对照原服脚本。

~~~text
[@BuyShopItem]
#ACT
LOCALMESSAGE "已购买 <$STR(S0)>，本次付款 <$STR(M0)>" System
~~~