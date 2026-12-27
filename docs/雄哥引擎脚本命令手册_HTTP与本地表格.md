# 脚本 HTTP、JSON 和表格

## 启用 HTTP

服务端默认关闭脚本 HTTP。需要时新建独立的 Configs/ScriptExternalData.ini，下次开服生效。公网接口用 HTTPS，白名单逐项写完整的协议、主机和端口。同一主机上未列出的端口也会拒绝。需要在测试机访问自己的本地服务时，才启用 AllowLoopback。

    [HTTP]
    Enabled=True
    TimeoutMs=3000
    AllowLoopback=False
    AllowedOrigins=https://api.example.com

本机验收时可将白名单写成 http://127.0.0.1:7141 并设置 AllowLoopback=True。服务端只发出请求，不为这些命令开监听端口。请求不跟随重定向。请求正文和响应各限 16 KiB，超时范围 200 至 15000 毫秒，同一角色一次只能有一笔待处理请求，全服最多 16 笔。

## 请求和回调

- HTTPGET URL [结果变量]。需要回调时也可写 HTTPGET URL @页名 结果变量。
- HTTPGETEX URL @页名 结果变量。
- HTTPPOST URL 格式 正文。格式 0 为纯文本，1 为 JSON。
- HTTPPOSTEX URL 正文 格式 @页名 结果变量。格式可为 text、json 或 form。

使用 T 类个人变量或旧式 S 字符串变量接收 UTF-8 内容，成功或失败都异步返回。<$HUMAN(HttpStatus)> 为 HTTP 状态码，0 表示尚未取得 HTTP 状态。<$HUMAN(HttpError)> 成功时为空，其他可能值为 blocked、timeout、http、too-large、network、stopped。角色离线后不执行回调。

    HttpGetEx https://api.example.com/notice @结果 S20

    [@结果]
    #ACT
    ParseJsonToStr S20 notice.title T11 rows.0.count T12
    #SAY
    标题 <$STR(T11)>，数量 <$STR(T12)>

## 解析 JSON

ParseJsonToStr 输入 [字段路径 结果变量 …]。输入可写为现有 S/T 字符串变量或 JSON 正文，嵌套属性用点分隔，数组下标从 0 开始。缺字段时清空对应结果变量。未指定字段时将根对象的简单字段写入个人命名变量 Json_字段名，例如 <$HUMAN(Json_title)>。脚本根据接口定义检查状态和字段后再发放奖励。

## 读取本地表格

ReadExcel 文件名 行号，从第一行开始编号。目录固定为 Envir/QuestDiary，支持 UTF-8 CSV、TSV 和 XLSX 第一张工作表。CSV 的双引号和字段内逗号按标准处理，XLSX 读取字符串、数值或公式的已保存结果。旧式二进制 XLS 需先导出 CSV 或另存 XLSX。同一行最多 128 列，文件大小不超过 1 MiB。

    ReadExcel 每日奖励.csv 2
    LOCALMESSAGE "<$GLOBAL(Excel0)>：<$GLOBAL(Excel1)>" Hint

全局变量 Excel0 从第一列开始，ExcelCount 保存本次列数。读更短的行或读取失败会清除上次的多余列。表格内容用于服务器脚本，本地表格读取不依赖 HTTP 开关。
