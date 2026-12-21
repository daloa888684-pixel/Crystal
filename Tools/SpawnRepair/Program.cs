using System.Buffers.Binary;
using System.Drawing;
using System.Security.Cryptography;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirEnvir;

if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine("Usage: SpawnRepair <server-root> <new-output-directory> [input-db-directory]");
    return 2;
}

string serverRoot = Path.GetFullPath(args[0]);
string output = Path.GetFullPath(args[1]);
string databaseRoot = args.Length == 3 ? Path.GetFullPath(args[2]) : serverRoot;
string source = Path.Combine(databaseRoot, "Server.MirDB");
if (Directory.Exists(output) || File.Exists(output))
    throw new IOException($"The output must be a new directory: {output}");

byte[] original = File.ReadAllBytes(source);
string baseline = Convert.ToHexString(SHA256.HashData(original));
using (var reader = new BinaryReader(new MemoryStream(original)))
{
    if (reader.ReadInt32() != Envir.Version || reader.ReadInt32() != Envir.CustomVersion)
        throw new InvalidDataException("Use the engine revision matching the database format.");
}

Packet.IsServer = true;
Directory.SetCurrentDirectory(databaseRoot);
var world = Envir.Edit;
if (!world.LoadDB() || !SHA256.HashData(File.ReadAllBytes(source)).AsSpan().SequenceEqual(SHA256.HashData(original)))
    throw new InvalidDataException("The source database changed or could not be read.");

var changes = new Dictionary<RespawnInfo, SpawnChange>();
var skips = new List<SpawnSkip>();
var mobs = world.MonsterInfoList.ToDictionary(monster => monster.Index);
int scanned = 0, previouslyUnspawnable = 0;

Directory.SetCurrentDirectory(serverRoot);
foreach (MapInfo info in world.MapInfoList)
{
    scanned += info.Respawns.Count;
    if (info.Respawns.Count == 0) continue;

    // Reuse the engine's map reader without instantiating NPCs or respawns.
    var map = new Map(new MapInfo { Index = info.Index, FileName = info.FileName, Title = info.Title });
    if (!map.Load() || map.WalkableCells.Count == 0)
    {
        string reason = map.Cells == null ? "Map file missing or invalid" : "No walkable cells";
        foreach (RespawnInfo spawn in info.Respawns)
            skips.Add(new SpawnSkip(info.Index, info.FileName, spawn.RespawnIndex, spawn.MonsterIndex,
                spawn.Location.X, spawn.Location.Y, spawn.Spread, reason));
        continue;
    }

    foreach (RespawnInfo spawn in info.Respawns)
    {
        Point origin = spawn.Location;
        if (!mobs.TryGetValue(spawn.MonsterIndex, out MonsterInfo? monster))
        {
            skips.Add(new SpawnSkip(info.Index, info.FileName, spawn.RespawnIndex, spawn.MonsterIndex,
                origin.X, origin.Y, spawn.Spread, "Monster index missing"));
            continue;
        }

        if (map.ValidPoint(origin) && map.GetCell(origin).Attribute == CellAttribute.Walk)
            continue;

        Point target = ClosestWalkableCell(map.WalkableCells, origin, out long distance);
        bool outsideOriginalArea = distance > spawn.Spread;
        if (outsideOriginalArea && spawn.Count != 0) previouslyUnspawnable++;
        ushort spread = outsideOriginalArea && spawn.Count > 1 && spawn.Spread < 4
            ? SmallGroupSpread(map, target, spawn.Count, spawn.Spread)
            : spawn.Spread;

        changes.Add(spawn, new SpawnChange(info.Index, info.FileName, spawn.RespawnIndex, spawn.MonsterIndex,
            monster.Name, spawn.Count, origin.X, origin.Y, spawn.Spread, target.X, target.Y, spread,
            outsideOriginalArea));
    }
}

byte[] repaired = PatchRespawnRecords(original, world.MapInfoList, changes);
Directory.CreateDirectory(output);
string candidate = Path.Combine(output, "Server.MirDB");
using (var stream = new FileStream(candidate, FileMode.CreateNew))
    stream.Write(repaired);
string resultHash = Convert.ToHexString(SHA256.HashData(repaired));

File.WriteAllText(Path.Combine(output, "SpawnRepair.json"), JsonSerializer.Serialize(new
{
    OriginalSha256 = baseline,
    CandidateSha256 = resultHash,
    MapCount = world.MapInfoList.Count,
    RespawnsScanned = scanned,
    Changed = changes.Count,
    UnspawnableBefore = previouslyUnspawnable,
    Changes = changes.Values,
    Skipped = skips
}, new JsonSerializerOptions { WriteIndented = true }));

Console.WriteLine($"Scanned {scanned} respawns on {world.MapInfoList.Count} maps.");
Console.WriteLine($"Changed {changes.Count}; empty original areas {previouslyUnspawnable}; skipped {skips.Count}.");
Console.WriteLine($"Candidate: {candidate}");
return 0;

static byte[] PatchRespawnRecords(byte[] original, List<MapInfo> maps, Dictionary<RespawnInfo, SpawnChange> changes)
{
    byte[] result = original.ToArray();
    using var reader = new BinaryReader(new MemoryStream(original));
    // The current world header contains two version fields and eight object ID counters.
    reader.BaseStream.Position = 10 * sizeof(int);
    if (reader.ReadInt32() != maps.Count)
        throw new InvalidDataException("The map table does not match the source database.");

    int applied = 0;
    foreach (MapInfo map in maps)
    {
        long mapStart = reader.BaseStream.Position;
        var decodedMap = new MapInfo(reader);
        long nextMap = reader.BaseStream.Position;
        if (decodedMap.Index != map.Index || decodedMap.FileName != map.FileName)
            throw new InvalidDataException($"Unexpected source map record: {map.Index}");

        if (!map.Respawns.Any(changes.ContainsKey)) continue;

        // A normal save can reserialize unrelated legacy fields. Read the map
        // prefix to locate the respawn table and change only fixed-size fields.
        reader.BaseStream.Position = mapStart;
        reader.ReadInt32();  // Map ID
        reader.ReadString(); // Map file
        reader.ReadString(); // Map title
        reader.ReadUInt16(); // Minimap
        reader.ReadByte();   // Light
        reader.ReadUInt16(); // Big map
        int safeZoneCount = reader.ReadInt32();
        for (int i = 0; i < safeZoneCount; i++) _ = new SafeZoneInfo(reader);

        if (reader.ReadInt32() != map.Respawns.Count)
            throw new InvalidDataException($"Unexpected respawn count on map {map.Index}");

        foreach (RespawnInfo spawn in map.Respawns)
        {
            int offset = checked((int)reader.BaseStream.Position);
            var decoded = new RespawnInfo(reader, Envir.Version, Envir.CustomVersion);
            if (!changes.TryGetValue(spawn, out SpawnChange? change)) continue;
            if (decoded.RespawnIndex != change.RespawnIndex || decoded.MonsterIndex != change.MonsterIndex ||
                decoded.Location != new Point(change.OldX, change.OldY) || decoded.Spread != change.OldSpread ||
                decoded.Count != change.Count)
                throw new InvalidDataException($"Unexpected source respawn record: {map.Index}/{spawn.RespawnIndex}");

            // Monster ID (int), X and Y (int), count and spread (ushort).
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(offset + sizeof(int), sizeof(int)), change.NewX);
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(offset + 2 * sizeof(int), sizeof(int)), change.NewY);
            BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(offset + 3 * sizeof(int) + sizeof(ushort), sizeof(ushort)), change.NewSpread);
            applied++;
        }
        reader.BaseStream.Position = nextMap;
    }

    if (applied != changes.Count)
        throw new InvalidDataException("Some planned spawn fixes did not match source records.");

    return result;
}

static Point ClosestWalkableCell(List<Point> cells, Point origin, out long distance)
{
    Point target = default;
    distance = long.MaxValue;
    long secondary = long.MaxValue;
    foreach (Point point in cells)
    {
        long dx = Math.Abs((long)point.X - origin.X);
        long dy = Math.Abs((long)point.Y - origin.Y);
        long candidateDistance = Math.Max(dx, dy);
        long candidateSecondary = dx + dy;
        if (candidateDistance > distance || (candidateDistance == distance && candidateSecondary >= secondary))
            continue;

        target = point;
        distance = candidateDistance;
        secondary = candidateSecondary;
    }
    return target;
}

static ushort SmallGroupSpread(Map map, Point target, ushort count, ushort start)
{
    int required = Math.Min(count, (ushort)4);
    for (int radius = start; radius <= 4; radius++)
    {
        int cells = 0;
        for (int x = target.X - radius; x <= target.X + radius; x++)
        for (int y = target.Y - radius; y <= target.Y + radius; y++)
            if (map.ValidPoint(x, y) && map.GetCell(x, y).Attribute == CellAttribute.Walk)
                cells++;

        if (cells >= required) return (ushort)radius;
    }
    return start;
}

sealed record SpawnChange(int MapIndex, string MapFile, int RespawnIndex, int MonsterIndex, string Monster,
    int Count, int OldX, int OldY, ushort OldSpread, int NewX, int NewY, ushort NewSpread, bool OutsideOldArea);

sealed record SpawnSkip(int MapIndex, string MapFile, int RespawnIndex, int MonsterIndex, int X, int Y,
    ushort Spread, string Reason);
