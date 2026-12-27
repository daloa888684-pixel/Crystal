using System.Drawing;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(321, "背包多种排列：尺寸、封包新旧互通、旧配置不变、在线更换")]
    public static async Task<string> BagLayoutChoices(string root, string evidence, CancellationToken token)
    {
        Shapes();
        Wire();
        await Configuration();
        return "4 种排列格子不重叠、1024×768 放得下；封包新旧双向都能读；旧配置单页两页原样；五种排列和玩家自选保存后在线下发";

        static void Shapes()
        {
            for (var kind = BagLayoutKind.TwoPages; kind <= BagLayoutKind.Wide; kind++)
            {
                var shape = BagLayouts.Shape(kind);
                int count = shape.Columns * shape.Rows;
                Check.That(count == (kind == BagLayoutKind.TwoPages ? 40 : BagLayouts.Cells), $"{kind} 格子数 {count}");
                Check.That(shape.Size.Width <= 1024 && shape.Size.Height <= 768 - 150, $"{kind} 会挡住底栏或出屏 {shape.Size}");
                var cells = Enumerable.Range(0, count).Select(i => new Rectangle(shape.Cell(i), new Size(36, 32))).ToArray();
                Check.That(cells.All(cell => new Rectangle(0, 0, shape.Size.Width, shape.Size.Height - 34).Contains(cell)), $"{kind} 有格子出窗口");
                for (int i = 0; i < count; i++)
                    for (int j = i + 1; j < count; j++)
                        Check.That(!cells[i].IntersectsWith(cells[j]), $"{kind} 第 {i} 和 {j} 格重叠");
            }
            // 原来单页 80 格的尺寸不能变
            Check.That(BagLayouts.Shape(BagLayoutKind.Tall) is { Size: { Width: 312, Height: 401 }, ExtraHeight: 165 }, "单页 8 × 10 和原来不一样");
            Check.That(BagLayouts.Shape(BagLayoutKind.TwoPages) is { ExtraWidth: 0, ExtraHeight: 0 }, "两页和原来不一样");
        }

        static void Wire()
        {
            var notice = new S.PickupNotice(true, 3, 4, 50, 60, true);
            S.PickupPanelOptions?[] pickups = [null, new S.PickupPanelOptions(true, false, true, false, 5, notice, notice, notice)];
            S.ItemTipOptions?[] tips = [null, new S.ItemTipOptions(1, 0, 2, 7, 99)];
            foreach (var pickup in pickups)
                foreach (var tip in tips)
                    foreach (bool overlay in new[] { false, true })
                        for (var kind = BagLayoutKind.TwoPages; kind <= BagLayoutKind.Patch; kind++)
                            foreach (bool choose in new[] { false, true })
                            {
                                var display = new S.ClientDisplayOptions(false, 11, 22, ShowCreditOverlay: overlay, CreditOverlayX: overlay ? 33 : 12)
                                    .WithBagLayout(kind) with { Pickup = pickup, PlayerBagLayout = choose };
                                var sent = new S.ExtraEquipInfo { Display = display, Tooltip = tip };
                                byte[] wire = sent.GetPacketBytes().ToArray();
                                bool wasServer = Packet.IsServer;
                                S.ExtraEquipInfo got;
                                try
                                {
                                    Packet.IsServer = false;
                                    got = (S.ExtraEquipInfo)Packet.ReceivePacket(wire, out byte[] rest);
                                    Check.That(rest.Length == 0, "封包没读完");
                                }
                                finally { Packet.IsServer = wasServer; }
                                Check.That(got.Display == display && got.Tooltip == tip && got.Display.BagLayout == kind,
                                    $"{kind} 自选{choose} 往返不一致");

                                var old = ReadLikeOldClient(wire);
                                Check.That(old.SinglePage == (kind is BagLayoutKind.Tall or BagLayoutKind.Square or BagLayoutKind.Wide) &&
                                    old.Tooltip == tip && old.HasPickup == (pickup != null) && old.CreditX == display.CreditOverlayX, $"旧客户端读 {kind} 出错");

                                // 用不到新排列时，发出去的字节和旧服务端一模一样
                                int block = 9 + (tip != null ? 7 : pickup != null ? 1 : 0) + (pickup != null ? 25 : 0);
                                if (kind <= BagLayoutKind.Tall && !choose)
                                    Check.That(old.Extra == (tip != null || pickup != null || overlay ? block : 0), "没用新排列却改了封包");
                            }
        }

        // 照 2026-12-26 之前的客户端读法抄的，证明后面追加的内容不影响它
        static (bool SinglePage, int CreditX, S.ItemTipOptions? Tooltip, bool HasPickup, long Extra) ReadLikeOldClient(byte[] wire)
        {
            using var reader = new BinaryReader(new MemoryStream(wire, 4, wire.Length - 4));
            long Left() => reader.BaseStream.Length - reader.BaseStream.Position;
            _ = new ExtraEquipTable(reader);
            reader.ReadBoolean(); reader.ReadInt32(); reader.ReadInt32();
            bool single = reader.ReadBoolean();
            reader.ReadBoolean(); reader.ReadInt32(); reader.ReadBoolean();
            long extra = Left();
            if (extra < 9) return (single, 12, null, false, extra);
            reader.ReadByte();
            int x = reader.ReadInt32();
            reader.ReadInt32();
            S.ItemTipOptions? tip = null;
            if (Left() >= 7 && reader.ReadByte() == 1)
            {
                byte preset = reader.ReadByte(), layout = reader.ReadByte(), style = reader.ReadByte(),
                    colour = reader.ReadByte(), alpha = reader.ReadByte(), flags = reader.ReadByte();
                Check.That(flags <= 127, "旧客户端读到错位的提示框设置");
                tip = new S.ItemTipOptions(preset, layout, style, colour, alpha, (flags & 1) != 0, (flags & 2) != 0,
                    (flags & 4) != 0, (flags & 8) != 0, (flags & 16) != 0, (flags & 32) != 0, (flags & 64) != 0);
            }
            return (single, x, tip, Left() >= 25 && reader.ReadByte() == 1, extra);
        }

        async Task Configuration()
        {
            await using var lab = new Lab(root, Path.Combine(evidence, "背包排列"));
            const int port = Lab.FirstPort;
            await lab.Start(port, token);
            using (var bot = await Join(1, port, true, token)) await Expect(bot, BagLayoutKind.TwoPages, false);
            await lab.Stop();
            string path = Path.Combine(lab.NodeDirectory(port), "Configs", "Setup.ini");

            foreach (var (single, layout, choose, wanted) in new (string, string?, bool, BagLayoutKind)[]
            {
                ("True", null, false, BagLayoutKind.Tall), ("False", null, false, BagLayoutKind.TwoPages),
                ("True", "0", false, BagLayoutKind.TwoPages), ("False", "2", true, BagLayoutKind.Square),
                ("True", "9", false, BagLayoutKind.Tall), ("False", "4", true, BagLayoutKind.Patch),
            })
            {
                var lines = File.ReadAllLines(path).Where(line => !line.StartsWith("InventoryLayout=") &&
                    !line.StartsWith("PlayerInventoryLayout=") && !line.StartsWith("SinglePageInventory=")).ToList();
                int at = lines.IndexOf("[Client]") + 1;
                lines.Insert(at, "SinglePageInventory=" + single);
                if (layout != null) lines.Insert(at, "InventoryLayout=" + layout);
                lines.Insert(at, "PlayerInventoryLayout=" + choose);
                File.WriteAllLines(path, lines);
                await lab.Start(port, token, "resume-node");
                using (var bot = await Join(1, port, false, token)) await Expect(bot, wanted, choose);
                await lab.Stop();
            }

            await lab.Start(port, token, "resume-node");
            using (var bot = await Join(1, port, false, token))
            {
                await Expect(bot, BagLayoutKind.Patch, true);
                await lab.RequestConfiguration(port, "bag-layout-wide", "QA-BAG-LAYOUT-SAVED", token);
                await Expect(bot, BagLayoutKind.Wide, false);
            }
            await lab.Stop();
            var saved = new InIReader(path);
            Check.That(saved.ReadExisting("Client", "InventoryLayout") == "3" && saved.ReadExisting("Client", "SinglePageInventory") == "True",
                "保存的排列不对，或者没给旧版本留单页开关");
        }

        async Task Expect(Bot bot, BagLayoutKind kind, bool choose)
        {
            var display = (await bot.Expect<S.ExtraEquipInfo>(token)).Display;
            Check.That(display.BagLayout == kind && display.PlayerBagLayout == choose,
                $"应收到 {kind}/{choose}，实际 {display.BagLayout}/{display.PlayerBagLayout}");
        }
    }
}
