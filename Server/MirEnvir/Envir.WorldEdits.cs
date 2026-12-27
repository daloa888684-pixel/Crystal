using System.Buffers.Binary;

namespace Server.MirEnvir;

public partial class Envir
{
    // 在 M2 里改过并保存的世界库：运行的那一份还是旧的，停服以后也一样，自动存盘只更新刷怪计数，不整库写回去。
    // 重新开服读库以后清掉。以下两个字段都在 DatabaseWriteLock 里读写。
    private static byte[] editedWorldTail;
    private static bool WorldEditedLive => editedWorldTail != null;

    private bool SaveWorld()
    {
        if (this == Edit)
        {
            // 赤龙设置的窗口改的是运行的那一份，停服以后也是，跟着一起存。
            if ((Main.Running || Main.databaseState == ReadState.Complete) && Main.DragonInfo != null) DragonInfo = Main.DragonInfo;
            RespawnTick.CurrentTickcounter = Math.Max(RespawnTick.CurrentTickcounter, Main.RespawnTick.CurrentTickcounter);
            if (!SaveDatabase()) return false;
            editedWorldTail = WorldTail();
            return true;
        }
        // 界面要求存运行的那一份时，编辑区里改过的也要留住。怪物调整窗口已经把改动抄给编辑区。
        return this == Main && WorldEditedLive ? Edit.SaveWorld() : SaveDatabase();
    }

    private void SaveWorldTick()
    {
        lock (DatabaseWriteLock)
        {
            if (WorldEditedLive) SaveRespawnTicks();
            else SaveDatabase();
        }
    }

    // 世界库结尾是刷怪计数和行会领地。计数在这一段的第 2 到第 9 个字节。
    private byte[] WorldTail()
    {
        using var data = new MemoryStream();
        using (var writer = new BinaryWriter(data, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            RespawnTick.Save(writer);
            writer.Write(GTMapList.Count);
            foreach (var land in GTMapList) land.Save(writer);
        }
        return data.ToArray();
    }

    private void SaveRespawnTicks()
    {
        byte[] world = File.ReadAllBytes(DatabasePath);
        // 文件又被别的工具换过时不动它。
        if (!world.AsSpan().EndsWith(editedWorldTail)) return;
        var tail = world.AsSpan(world.Length - editedWorldTail.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(tail.Slice(1, sizeof(ulong)), RespawnTick.CurrentTickcounter);
        byte[] next = tail.ToArray();
        WriteWithBackup(false, () => DurableStore.Write(DatabasePath, writer => writer.Write(world), overwrite: true));
        editedWorldTail = next;
    }
}
