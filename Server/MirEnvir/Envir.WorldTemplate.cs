using System.Security.Cryptography;

namespace Server.MirEnvir
{
    public partial class Envir
    {
        // 底板内容的指纹。世界库里还存着刷怪计数，它随开服时间增长，两区底板相同也会不同，不计入。
        internal string WorldTemplateHash()
        {
            using var content = new MemoryStream();
            using (var writer = new BinaryWriter(content, System.Text.Encoding.UTF8, leaveOpen: true))
                WriteWorldTemplate(writer, 0);
            content.Position = 0;
            return Convert.ToHexString(SHA256.HashData(content));
        }
    }
}
