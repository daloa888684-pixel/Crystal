using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(266, "补充角色资料与关联记录检查")]
    public static async Task<string> RoleContinuity(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string folder = Path.Combine(evidence, "角色资料");
        var results = new List<string>();
        foreach (string kind in new[] { "default", "enabled", "limit", "links", "auction", "mail", "rental" })
        {
            string path = Path.Combine(folder, kind);
            try
            {
                await using var lab = new Lab(root, path);
                string[]? labelsFirst = null;
                int lines = 0;
                foreach (string profile in new[] { "archive-" + kind, "resume-node" })
                {
                    await lab.Start(port, token, profile);
                    using (var first = await Join(1, port, false, token))
                    using (var second = await Join(2, port, false, token))
                    {
                        if (profile == "archive-enabled")
                        {
                            await first.Chat("@ARCHIVEPLAYER QaRole009", token);
                            await first.Expect<S.Chat>(token, text => text.Message.Contains("QaRole009") &&
                                text.Message.Contains("未归档"));
                            await first.Chat("@ARCHIVEPLAYER QaRole016", token);
                            await first.Expect<S.Chat>(token, text => text.Message.Contains("QaRole016") &&
                                !text.Message.Contains("未归档"));
                        }
                        if (kind is "auction" or "mail")
                        {
                            if (profile == "archive-mail")
                            {
                                await first.Chat("@RESTOREPLAYER QaBackup QaAccount002", token);
                                await first.Expect<S.Chat>(token, text => text.Message.Contains("QaBackup") &&
                                    text.Message.Contains("待核对"));
                            }
                            using var extra = await Join(3, port, profile != "resume-node", token);
                            await extra.Ping(token);
                        }
                        await Task.WhenAll(first.Ping(token), second.Ping(token));
                        Check.That(first.MapTitle == Fixture.Title && second.MapTitle == Fixture.Title,
                            "角色未进入预期地图");
                    }
                    await lab.Stop();
                    Check.That(lab.ExitCode(port) == 0, $"服务端退出码 {lab.ExitCode(port)}");
                    Check.That(new FileInfo(Path.Combine(path, $"server-{port}-errors.log")).Length == 0,
                        $"{profile} 产生错误日志");
                    var checks = File.ReadAllLines(Path.Combine(path, "核对.txt")).Skip(lines).ToArray();
                    Check.That(checks.Length > 0, $"{profile} 核对为空");
                    var current = checks.Select(line => line.Split(" System.")[0]).ToArray();
                    if (labelsFirst != null) Check.That(labelsFirst.SequenceEqual(current), "重启前后核对项不一致");
                    labelsFirst = current;
                    lines += checks.Length;
                    results.AddRange(checks);
                }
                string console = File.ReadAllText(Path.Combine(path, $"server-{port}.log"));
                string full = console + File.ReadAllText(Path.Combine(path, $"server-{port}-reopen.log"));
                Check.That(!full.Contains("运行异常") && !full.Contains("【存档报警】"), "服务端状态异常");
                string[] labels = kind switch
                {
                    "links" => ["配偶", "师徒"],
                    "auction" => ["卖家", "买家"],
                    "rental" => ["物主", "租客"],
                    "mail" => ["奖励邮件"],
                    _ => []
                };
                foreach (string label in labels)
                    Check.That(console.Split('\n').Any(row => row.Contains(label) && row.Contains("找不到")),
                        $"{label} 未记录中文提示");
                if (kind == "links")
                    foreach (int id in new[] { 6001, 6002, 6003 })
                        Check.That(console.Split('\n').Any(line => line.Contains($"角色 {id}") && line.Contains("找不到")),
                            $"关系记录缺少编号 {id}");
                results.Add($"通过 {kind} 双角色重登和记录");
            }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                results.Add($"失败 {kind} {error.GetBaseException().Message.ReplaceLineEndings(" ")}");
            }
        }
        File.WriteAllLines(Path.Combine(folder, "汇总.txt"), results);
        int bad = results.Count(line => !line.StartsWith("通过 "));
        Check.That(bad == 0, $"有 {bad} 项未通过，详见本机记录");
        return $"完成 {results.Count} 项角色、账号资产、交易、租赁及关系检查，七组双角色重登";
    }

    internal static void SetupRoleProbe(Envir world, string profile)
    {
        string kind = profile["archive-".Length..];
        File.WriteAllText("QaArchive", kind);
        DateTime old = world.Now.AddYears(-2);
        CharacterInfo Make(int id, bool aged = false)
        {
            var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = $"QaAccount{id:D3}",
                Password = Lab.Password, AdminAccount = id == 1 };
            var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = $"QaRole{id:D3}",
                Class = MirClass.Warrior, CreationIP = "127.0.0.1", CreationDate = aged ? old : world.Now,
                Level = 10, Heroes = new HeroInfo[1], AccountInfo = account };
            account.Characters.Add(role);
            world.AccountList.Add(account);
            return role;
        }

        var a = Make(1);
        var b = Make(2);
        var seeded = new List<ulong>();
        UserItem Item()
        {
            var item = world.CreateFreshItem(world.GetItemInfo(Fixture.Sword));
            seeded.Add(item.UniqueID);
            return item;
        }

        AuctionInfo Offer(CharacterInfo owner, MarketItemType type, int bidder = 0)
        {
            var entry = new AuctionInfo(owner, Item(), 120, type) { CurrentBuyerIndex = bidder };
            if (bidder != 0) entry.CurrentBid = 150;
            world.Auctions.AddLast(entry);
            return entry;
        }

        void Lend(CharacterInfo lender, CharacterInfo renter, bool due = false, bool equipment = false)
        {
            DateTime until = due ? world.Now.AddDays(-1) : world.Now.AddDays(2);
            var item = Item();
            item.RentalInformation = new RentalInformation { OwnerName = lender.Name,
                ExpiryDate = until, BindingFlags = BindMode.DontDrop | BindMode.DontTrade };
            if (equipment) renter.Equipment[(int)EquipmentSlot.Weapon] = item;
            else renter.Inventory[0] = item;
            renter.HasRentedItem = true;
            lender.RentedItems.Add(new ItemRentalInformation { ItemId = item.UniqueID, ItemName = "木剑",
                RentingPlayerName = renter.Name, ItemReturnDate = until });
        }

        void Award(CharacterInfo owner) => owner.Mail.Add(new MailInfo(owner.Index)
        {
            Sender = "验收", Message = "登记", Credit = 71, EtId = 12, DateSent = world.Now
        });

        switch (kind)
        {
            case "default":
            case "limit":
                Make(3, true);
                Make(4, true).LastLoginDate = old;
                var deleted = Make(5);
                deleted.Deleted = true;
                deleted.DeleteDate = world.Now.AddMonths(-3);
                for (int id = 6; id <= 8; id++)
                {
                    var account = Make(id).AccountInfo;
                    account.Characters.Clear();
                    if (id == 6) account.Gold = 73;
                    if (id == 7) account.Credit = 43;
                    if (id == 8) account.Storage[1] = Item();
                }
                break;
            case "enabled":
                Make(3, true);
                Make(4, true).AccountInfo.Gold = 73;
                Make(5, true).AccountInfo.Credit = 43;
                Make(6, true).AccountInfo.Storage[1] = Item();
                var seller = Make(7, true);
                Offer(seller, MarketItemType.Auction, Make(8, true).Index);
                Offer(Make(9, true), MarketItemType.Consign);
                Offer(Make(10, true), MarketItemType.PersonalStall);
                Offer(Make(11, true), MarketItemType.Auction, b.Index).Sold = true;
                Lend(Make(12, true), Make(13, true));
                Award(Make(14, true));
                CharacterExtraStore.Get(Make(15, true)).PersonalStallOpen = true;
                Make(16);
                var deletedRole = Make(17);
                deletedRole.Deleted = true;
                deletedRole.DeleteDate = world.Now.AddMonths(-3);
                Make(18, true).LastLoginDate = old;
                var parcel = Make(19, true);
                parcel.Mail.Add(new MailInfo(parcel.Index) { Gold = 92, Collected = true,
                    Sender = "验收", Message = "附件", DateSent = world.Now });
                break;
            case "links":
                a.Married = 6001;
                b.Mentor = 6002;
                b.IsMentor = true;
                var gone = Make(3);
                gone.Married = 6003;
                gone.Deleted = true;
                gone.DeleteDate = world.Now;
                var left = Make(4);
                var right = Make(5);
                left.Married = right.Index;
                right.Married = left.Index;
                left.Mentor = right.Index;
                right.Mentor = left.Index;
                var stale = Make(6);
                stale.Married = right.Index;
                stale.Mentor = left.Index;
                break;
            case "auction":
                world.NextCharacterID = 6003;
                Offer(a, MarketItemType.Auction, b.Index).SellerIndex = 6004;
                Offer(a, MarketItemType.Auction, 6005).ConsignmentDate = old;
                break;
            case "rental":
                var author = Make(3);
                author.RentedItems.Add(new ItemRentalInformation { ItemId = 810, ItemName = "木剑",
                    RentingPlayerName = "QaMissing", ItemReturnDate = old });
                var orphan = Make(4);
                Lend(new CharacterInfo { Name = "QaMissing" }, orphan, due: true);
                Lend(Make(5), Make(6), due: true);
                Lend(Make(7), Make(8), due: true, equipment: true);
                break;
            case "mail":
                world.NextCharacterID = 6005;
                var saved = Make(4);
                saved.Name = "QaBackup";
                world.SaveArchivedCharacter(saved);
                world.AccountList.Remove(saved.AccountInfo);
                world.NextCharacterID = 6005;
                Award(a);
                break;
            default:
                throw new InvalidOperationException(kind);
        }

        Check.That(seeded.Distinct().Count() == seeded.Count, "原物编号重复");
        File.WriteAllLines("QaArchiveItems", seeded.Select(id => id.ToString()));
        world.SaveAccounts();
        if (kind == "mail")
        {
            using var stream = File.Open(Envir.AccountPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            using var reader = new BinaryReader(stream);
            using var writer = new BinaryWriter(stream);
            stream.Position = stream.Length - 24;
            Check.That(reader.ReadInt32() == 1, "验收邮件布局不符");
            stream.Position -= sizeof(int);
            writer.Write(2);
            stream.Position = stream.Length;
            writer.Write(6030UL);
            writer.Write(6006);
            writer.Write(17);
            writer.Write(83U);
        }
    }

    internal static void InspectRoleProbe(Envir world, string report)
    {
        if (!File.Exists("QaArchive")) return;
        string kind = File.ReadAllText("QaArchive");
        var results = new List<string>();
        var expected = File.ReadAllLines("QaArchiveItems").Select(ulong.Parse).ToHashSet();
        var pendingItems = new List<ulong>();
        void Assert(string what, Func<bool> pass) => RecordContinuity(results, kind + " " + what,
            () => Check.That(pass(), "资料不符"));
        CharacterInfo Role(int id) => world.GetCharacterInfo($"QaRole{id:D3}");
        AccountInfo Account(int id) => world.AccountList.Single(account => account.AccountID == $"QaAccount{id:D3}");
        void Assets(int start)
        {
            Assert("金币", () => Account(start).Gold == 73);
            Assert("元宝", () => Account(start + 1).Credit == 43);
            Assert("仓库", () => Account(start + 2).Storage[1]?.ItemIndex == Fixture.Sword);
        }
        switch (kind)
        {
            case "default":
            case "limit":
                Assert("新建后未登录", () => Role(3) != null);
                Assert("长期离线", () => Role(4) != null);
                Assert("删除标记", () => Role(5)?.Deleted == true);
                Assert("保持原档", () => !Directory.Exists(Envir.ArchivePath) ||
                    !Directory.EnumerateFiles(Envir.ArchivePath, "*.MirCA").Any());
                Assets(6);
                break;
            case "enabled":
                Assets(4);
                foreach (int id in new[] { 3, 16, 17, 18 })
                    Assert($"合法归档 {id}", () => Role(id) == null &&
                        world.GetArchivedCharacter($"QaRole{id:D3}")?.Index == id);
                foreach (int id in Enumerable.Range(7, 9))
                    Assert($"保留关联人物 {id}", () => Role(id) != null);
                Assert("保留交易", () => world.Auctions.Count == 4 &&
                    world.Auctions.All(x => x.SellerInfo != null) && world.Auctions.First!.Value.CurrentBuyerInfo == Role(8));
                Assert("保留租赁", () => Role(12).RentedItems.Single().ItemId == Role(13).Inventory[0]?.UniqueID);
                Assert("保留奖励", () => Role(14).Mail.Single().Credit == 71);
                Assert("保留普通附件", () => Role(19).Mail.Single().Gold == 92);
                break;
            case "links":
                Assert("配偶", () => Role(1).Married == 0);
                Assert("旧关系不影响他人", () => Role(6).Married == 0 && Role(6).Mentor == 0);
                Assert("师徒", () => Role(2).Mentor == 0 && !Role(2).IsMentor);
                Assert("删除后清理", () => Role(3).Married == 0);
                Assert("正常关系", () => Role(4).Married == Role(5).Index && Role(5).Married == Role(4).Index &&
                    Role(4).Mentor == Role(5).Index && Role(5).Mentor == Role(4).Index);
                break;
            case "rental":
                Assert("不存在的租客", () => Role(3).RentedItems.Count == 0);
                Assert("原物保留", () => Role(4).Inventory[0]?.ItemIndex == Fixture.Sword);
                foreach (int id in new[] { 5, 7 })
                    Assert($"到期归还 {id}", () => Role(id).RentedItems.Count == 0 &&
                        Role(id).Mail.Single().Items.Single().ItemIndex == Fixture.Sword &&
                        !Role(id + 1).HasRentedItem && Role(id + 1).Inventory[0] == null &&
                        Role(id + 1).Equipment[(int)EquipmentSlot.Weapon] == null);
                break;
            case "mail":
                Assert("正常邮件", () => Role(1).Mail.Single() is { Credit: 71, EtId: 12 });
                Assert("保留邮件未误分配", () => Role(3).Index == 6007 && world.GetCharacterInfo("QaBackup") == null);
                Assert("无误发", () => Role(2).Mail.Count == 0);
                Assert("保留待核对数据", () =>
                {
                    using var reader = new BinaryReader(File.OpenRead(Envir.AccountPath));
                    reader.BaseStream.Position = reader.BaseStream.Length - 20;
                    return reader.ReadUInt64() == 6030 && reader.ReadInt32() == 6006 &&
                        reader.ReadInt32() == 17 && reader.ReadUInt32() == 83;
                });
                break;
            case "auction":
                Assert("交易保留编号", () => Role(3).Index == 6006);
                Assert("不参与结算", () => world.Auctions.Count == 0 && Account(1).Auctions.Count == 0 &&
                    Role(1).Mail.Count == 0 && Role(2).Mail.Count == 0);
                Assert("保留交易原件", () =>
                {
                    using var reader = new BinaryReader(File.OpenRead(Envir.AccountPath));
                    // 只有两名原角色和一名新建角色，不含额外角色数据。
                    reader.BaseStream.Position = 36;
                    if (reader.ReadInt32() != 0 || reader.ReadInt32() != 3) return false;
                    for (int i = 0; i < 3; i++) _ = new AccountInfo(reader, true);
                    _ = reader.ReadUInt64();
                    if (reader.ReadInt32() != 2) return false;
                    var one = new AuctionInfo(reader, Envir.Version, Envir.CustomVersion);
                    var two = new AuctionInfo(reader, Envir.Version, Envir.CustomVersion);
                    pendingItems.Add(one.Item.UniqueID);
                    pendingItems.Add(two.Item.UniqueID);
                    return one.SellerIndex == 6004 && two.CurrentBuyerIndex == 6005 &&
                        one.Item.UniqueID != two.Item.UniqueID && !one.Sold && !two.Sold;
                });
                break;
        }
        if (expected.Count != 0)
            Assert($"原物编号及数量 {expected.Count}", () =>
            {
                var items = world.AccountList.SelectMany(account => account.Storage)
                    .Concat(world.CharacterList.SelectMany(role => role.Inventory.Concat(role.Equipment)
                        .Concat(role.Mail.SelectMany(letter => letter.Items))))
                    .Concat(world.Auctions.Select(offer => offer.Item));
                var actual = items.Where(item => item != null).Select(item => item.UniqueID).Concat(pendingItems);
                return expected.Order().SequenceEqual(actual.Where(expected.Contains).Order());
            });
        File.AppendAllLines(Path.Combine(report, "核对.txt"), results);
    }
}
