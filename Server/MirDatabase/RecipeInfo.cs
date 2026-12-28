using Server.MirEnvir;
using Server.MirObjects;

namespace Server.MirDatabase
{
    public class RecipeInfo
    {
        protected static Envir Envir
        {
            get { return Envir.Main; }
        }

        protected static MessageQueue MessageQueue
        {
            get { return MessageQueue.Instance; }
        }

        public UserItem Item;
        public List<UserItem> Ingredients;
        public List<UserItem> Tools;

        public List<int> RequiredFlag = new List<int>();
        public ushort? RequiredLevel = null;
        public List<int> RequiredQuest = new List<int>();
        public List<MirClass> RequiredClass = new List<MirClass>();
        public MirGender? RequiredGender = null;

        public byte Chance = 100;
        public uint Gold = 0;

        /// <summary>不能用的原因。有原因的配方不进名单，不影响开服和进游戏。</summary>
        internal string Problem { get; private set; }

        public RecipeInfo(string name)
        {
            ItemInfo itemInfo = Envir.GetItemInfo(name);
            if (itemInfo == null)
            {
                Problem = $"物品表里没有「{name}」，配方的文件名要和成品名一样";
                return;
            }

            Item = Envir.CreateShopItem(itemInfo, ++Envir.NextRecipeID);

            try { LoadIngredients(name); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { Problem = error.Message; }
        }

        /// <summary>数字写错时整份配方不加载：换成默认值会变成不要钱、必定成功。</summary>
        private static uint Number(string text, uint least, uint most, string what, int line) =>
            uint.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out uint value) && value >= least && value <= most
                ? value : throw new InvalidDataException($"第 {line + 1} 行的{what}「{text}」写错了，要填 {least} 到 {most} 的整数");

        private static bool IsNote(string text) => text[0] is ';' or '#' || text.StartsWith("//", StringComparison.Ordinal);

        private void LoadIngredients(string recipe)
        {
            List<string> lines = File.ReadAllLines(Path.Combine(Settings.RecipePath, recipe + ".txt")).ToList();

            Tools = new List<UserItem>();
            Ingredients = new List<UserItem>();

            var mode = "ingredients";

            for (int i = 0; i < lines.Count; i++)
            {
                if (String.IsNullOrWhiteSpace(lines[i])) continue;

                if (lines[i].StartsWith("["))
                {
                    mode = lines[i].Trim().Trim('[', ']').Trim().ToLower();
                    continue;
                }

                switch (mode)
                {
                    case "recipe":
                        {
                            var data = lines[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                            if (data.Length < 2) continue;

                            switch (data[0].ToLower())
                            {
                                case "amount":
                                    Item.Count = (ushort)Number(data[1], 1, ushort.MaxValue, "成品数量", i);
                                    break;
                                case "chance":
                                    Chance = (byte)Math.Min(100, Number(data[1], 0, byte.MaxValue, "成功率", i));
                                    break;
                                case "gold":
                                    Gold = Number(data[1], 0, uint.MaxValue, "金币", i);
                                    break;
                                default:
                                    break;
                            }
                        }
                        break;
                    case "tools":
                        {
                            var data = lines[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                            ItemInfo info = Envir.GetItemInfo(data[0]);

                            if (info == null)
                            {
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotFindToolRecipe), lines[i], recipe));
                                continue;
                            }

                            UserItem tool = Envir.CreateShopItem(info, 0);

                            Tools.Add(tool);
                        }
                        break;
                    case "ingredients":
                        {
                            var data = lines[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                            ItemInfo info = Envir.GetItemInfo(data[0]);

                            if (info == null)
                            {
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotFindIngredientRecipe), lines[i], recipe));
                                continue;
                            }

                            UserItem ingredient = Envir.CreateShopItem(info, 0);

                            ushort count = 1;
                            if (data.Length >= 2 && !IsNote(data[1]))
                            {
                                count = (ushort)Number(data[1], 1, ushort.MaxValue, "材料数量", i);
                                if (data.Length >= 3 && !IsNote(data[2]))
                                    ingredient.CurrentDura = (ushort)Number(data[2], 0, ushort.MaxValue, "材料持久", i);
                            }

                            ingredient.Count = count > info.StackSize ? info.StackSize : count;

                            Ingredients.Add(ingredient);
                        }
                        break;
                    case "criteria":
                        {
                            var data = lines[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                            if (data.Length < 2) continue;

                            try
                            {
                                switch (data[0].ToLower())
                                {
                                    case "level":
                                        RequiredLevel = ushort.Parse(data[1]);
                                        break;
                                    case "class":
                                        if (Enum.TryParse<MirClass>(data[1], true, out MirClass cls))
                                        {
                                            RequiredClass.Add(cls);
                                        }
                                        else
                                        {
                                            RequiredClass.Add((MirClass)byte.Parse(data[1]));
                                        }
                                        break;
                                    case "gender":
                                        if (Enum.TryParse<MirGender>(data[1], true, out MirGender gender))
                                        {
                                            RequiredGender = gender;
                                        }
                                        else
                                        {
                                            RequiredGender = (MirGender)byte.Parse(data[1]);
                                        }
                                        break;
                                    case "flag":
                                        RequiredFlag.Add(int.Parse(data[1]));
                                        break;
                                    case "quest":
                                        RequiredQuest.Add(int.Parse(data[1]));
                                        break;
                                }
                            }
                            catch
                            {
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotParseOption), data[0], data[1]));
                                continue;
                            }
                        }
                        break;
                }
            }
        }

        public bool MatchItem(int index)
        {
            return Item != null && Item.ItemIndex == index;
        }

        public bool CanCraft(PlayerObject player)
        {
            if (RequiredLevel != null && RequiredLevel.Value > player.Level)
                return false;

            if (RequiredGender != null && RequiredGender.Value != player.Gender)
                return false;

            if (RequiredClass.Count > 0 && !RequiredClass.Contains(player.Class))
                return false;

            if (RequiredFlag.Count > 0)
            {
                foreach (var flag in RequiredFlag)
                {
                     if(!player.Info.Flags[flag])
                        return false;
                }
            }

            if (RequiredQuest.Count > 0)
            {
                foreach (var quest in RequiredQuest)
                {
                    if (!player.Info.CompletedQuests.Contains(quest))
                        return false;
                }
            }

            return true;
        }

        public ClientRecipeInfo CreateClientRecipeInfo()
        {
            ClientRecipeInfo clientInfo = new ClientRecipeInfo
            {
                Gold = Gold,
                Chance = Chance,
                Item = Item.Clone(),
                Tools = Tools.Select(x => x).ToList(),
                Ingredients = Ingredients.Select(x => x).ToList()
            };

            return clientInfo;
        }
    }
}


