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

        public static string ReimportTemplateHash(string path) => ReadReimportTemplate(path).WorldTemplateHash();

        // Existing characters and account history refer to world indexes. Protect their meaning
        // and carry the live respawn clock and dynamic-map tail over verbatim.
        public static bool PrepareReimportTemplate(string current, string next, string output)
        {
            byte[] tail = [];
            bool currentFormat = false;
            var old = ReadReimportTemplate(current, reader =>
            {
                currentFormat = LoadVersion == Version && LoadCustomVersion == CustomVersion;
                if (currentFormat)
                    tail = reader.ReadBytes(checked((int)(reader.BaseStream.Length - reader.BaseStream.Position)));
            });
            var fresh = ReadReimportTemplate(next);
            if (!currentFormat ||
                !SameIds(old.MapInfoList, fresh.MapInfoList, x => x.Index, x => x.FileName, old.MapIndex) ||
                !SameIds(old.ItemInfoList, fresh.ItemInfoList, x => x.Index, x => x.Name, old.ItemIndex) ||
                !SameIds(old.MonsterInfoList, fresh.MonsterInfoList, x => x.Index, x => x.Name, old.MonsterIndex) ||
                !SameIds(old.NPCInfoList, fresh.NPCInfoList, x => x.Index, x => (x.FileName, x.Name), old.NPCIndex) ||
                !SameIds(old.QuestInfoList, fresh.QuestInfoList, x => x.Index, x => (x.NpcIndex, x.FinishNpcIndex), old.QuestIndex) ||
                !SameIds(old.GameShopList, fresh.GameShopList, x => x.GIndex, x => x.ItemIndex, old.GameshopIndex) ||
                !old.ConquestInfoList.Select(x => (x.Index, x.Name, x.MapIndex, x.PalaceIndex))
                    .SequenceEqual(fresh.ConquestInfoList.Select(x => (x.Index, x.Name, x.MapIndex, x.PalaceIndex))))
                return false;

            fresh.MapIndex = Math.Max(fresh.MapIndex, old.MapIndex);
            fresh.ItemIndex = Math.Max(fresh.ItemIndex, old.ItemIndex);
            fresh.MonsterIndex = Math.Max(fresh.MonsterIndex, old.MonsterIndex);
            fresh.NPCIndex = Math.Max(fresh.NPCIndex, old.NPCIndex);
            fresh.QuestIndex = Math.Max(fresh.QuestIndex, old.QuestIndex);
            fresh.GameshopIndex = Math.Max(fresh.GameshopIndex, old.GameshopIndex);
            fresh.ConquestIndex = Math.Max(fresh.ConquestIndex, old.ConquestIndex);
            fresh.RespawnIndex = Math.Max(fresh.RespawnIndex, old.RespawnIndex);
            using var writer = new BinaryWriter(new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None));
            fresh.WriteWorldTemplate(writer, old.RespawnTick.CurrentTickcounter);
            writer.Write(tail);
            return true;
        }

        private static Envir ReadReimportTemplate(string path, Action<BinaryReader> tail = null)
        {
            var world = new Envir();
            if (!world.LoadDatabase(path, false, readTail: tail))
                throw new InvalidDataException("世界库版本不受支持，请先核对版本。");
            return world;
        }

        private static bool SameIds<T, TIdentity>(IEnumerable<T> before, IEnumerable<T> after,
            Func<T, int> index, Func<T, TIdentity> identity, int reserved)
        {
            var known = before.ToDictionary(index, identity);
            var next = after.ToDictionary(index, identity);
            var equality = EqualityComparer<TIdentity>.Default;
            return known.All(pair => next.TryGetValue(pair.Key, out var value) && equality.Equals(pair.Value, value)) &&
                next.Keys.All(key => known.ContainsKey(key) || key > reserved);
        }
    }
}
