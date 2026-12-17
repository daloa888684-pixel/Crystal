// 底板数据导出：把 Server.MirDB 里的地图/物品/怪物/NPC/任务/技能名字导出成 CSV，供 check_missing.py 找出还没翻译的条目。
// 用法：dotnet run --project DbDump -- "D:\Ai\crystal\Build\Server\Release\Server.MirDB" dump
using Server.MirDatabase;
using Server.MirEnvir;
using System.Text;
var path = args[0]; var outDir = args[1];
Directory.CreateDirectory(outDir);
using var reader = new BinaryReader(File.OpenRead(path));
int ver = reader.ReadInt32(); int cver = reader.ReadInt32();
Envir.LoadVersion = ver; Envir.LoadCustomVersion = cver;
Console.WriteLine($"version {ver} custom {cver}");
for (int i=0;i<5;i++) reader.ReadInt32();
if (ver>=63) reader.ReadInt32(); if (ver>=66) reader.ReadInt32(); if (ver>=68) reader.ReadInt32();
string Q(string s)=> "\"" + (s??"").Replace("\"","\"\"") + "\"";
var sb = new StringBuilder("Index,FileName,Title\n");
int c = reader.ReadInt32(); for (int i=0;i<c;i++){var m=new MapInfo(reader); sb.Append($"{m.Index},{Q(m.FileName)},{Q(m.Title)}\n");}
File.WriteAllText(Path.Combine(outDir,"maps.csv"), sb.ToString()); Console.WriteLine($"maps {c}");
sb = new StringBuilder("Index,Name,Type,Shape,Image,RequiredClass,RequiredAmount,ToolTip\n");
c = reader.ReadInt32(); for (int i=0;i<c;i++){var m=new ItemInfo(reader,ver,cver); sb.Append($"{m.Index},{Q(m.Name)},{m.Type},{m.Shape},{m.Image},{m.RequiredClass},{m.RequiredAmount},{Q(m.ToolTip)}\n");}
File.WriteAllText(Path.Combine(outDir,"items.csv"), sb.ToString()); Console.WriteLine($"items {c}");
sb = new StringBuilder("Index,Name,Level,Image,AI,Effect\n");
c = reader.ReadInt32(); for (int i=0;i<c;i++){var m=new MonsterInfo(reader); sb.Append($"{m.Index},{Q(m.Name)},{m.Level},{m.Image},{m.AI},{m.Effect}\n");}
File.WriteAllText(Path.Combine(outDir,"monsters.csv"), sb.ToString()); Console.WriteLine($"monsters {c}");
sb = new StringBuilder("Index,FileName,Name,MapIndex\n");
c = reader.ReadInt32(); for (int i=0;i<c;i++){var m=new NPCInfo(reader); sb.Append($"{m.Index},{Q(m.FileName)},{Q(m.Name)},{m.MapIndex}\n");}
File.WriteAllText(Path.Combine(outDir,"npcs.csv"), sb.ToString()); Console.WriteLine($"npcs {c}");
sb = new StringBuilder("Index,Name,Group,FileName\n");
c = reader.ReadInt32(); for (int i=0;i<c;i++){var m=new QuestInfo(reader); sb.Append($"{m.Index},{Q(m.Name)},{Q(m.Group)},{Q(m.FileName)}\n");}
File.WriteAllText(Path.Combine(outDir,"quests.csv"), sb.ToString()); Console.WriteLine($"quests {c}");
new DragonInfo(reader);
sb = new StringBuilder("Spell,Name\n");
c = reader.ReadInt32(); for (int i=0;i<c;i++){var m=new MagicInfo(reader,ver,cver); sb.Append($"{m.Spell},{Q(m.Name)}\n");}
File.WriteAllText(Path.Combine(outDir,"magics.csv"), sb.ToString()); Console.WriteLine($"magics {c}");
