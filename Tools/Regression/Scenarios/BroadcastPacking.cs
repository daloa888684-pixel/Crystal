using System.Collections;
using System.Reflection;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(330, "群发只打一次包，内容和逐个打包一致")]
    public static Task<string> BroadcastPacking(string root, string evidence, CancellationToken token)
    {
        // 1. 协议里每一种包都填上内容，和直接按写包函数拼出来的字节逐个比对。
        var write = typeof(Packet).GetMethod("WritePacket", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var compress = typeof(Packet).GetMethod("CompressPacket", BindingFlags.Instance | BindingFlags.NonPublic)!;
        int compared = 0, refused = 0;
        foreach (Type type in typeof(Packet).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(Packet)) && !type.IsAbstract))
        {
            token.ThrowIfCancellationRequested();
            var packet = (Packet)Activator.CreateInstance(type)!;
            Fill(packet, 0);
            byte[]? expected = Expected(packet);
            byte[]? alone = Pack(packet), again = Pack(packet);
            packet.ShareBytes();
            byte[]? shared = Pack(packet), repeated = Pack(packet);
            Check.That(Same(expected, alone) && Same(expected, again) && Same(expected, shared) && Same(expected, repeated),
                $"{type.FullName} 打包结果变了");
            if (expected == null) refused++; else compared++;
        }
        Check.That(compared > 400, $"只比对了 {compared} 种包，填内容的办法没起作用");

        // 2. 群发之后所有人拿到同一份；同一个包改过再群发，要拿到新内容；不是群发的包永远按当前内容打。
        var walk = new S.ObjectWalk { ObjectID = 1, Location = new System.Drawing.Point(3, 4) };
        byte[] first = Pack(walk)!;
        walk.Location = new System.Drawing.Point(5, 6);
        byte[] moved = Pack(walk)!;
        Check.That(!Same(first, moved), "单独发送的包没有按当前内容打包");
        walk.ShareBytes();
        Check.That(Same(Pack(walk), moved) && ReferenceEquals(walk.GetPacketBytes(), walk.GetPacketBytes()), "群发没有共用同一份字节");
        walk.Location = new System.Drawing.Point(3, 4);
        walk.ShareBytes();
        Check.That(Same(Pack(walk), first), "同一个包改过再群发，发出去的还是旧内容");

        // 3. 超长的包照旧拒绝，而且不影响后面的包。
        var tooLong = new S.Chat { Message = new string('a', ushort.MaxValue) };
        Check.That(Pack(tooLong) == null && Same(Pack(walk), first), "超长包没有拒绝，或者弄脏了后面的包");

        // 4. 仓库这类会按对方客户端分段的清单不共用：新客户端拿分段的，老客户端照旧拒绝。
        var storage = new S.UserStorage { Storage = Enumerable.Range(0, 3000).Select(id => new UserItem(new ItemInfo { Index = 1 }) { UniqueID = (ulong)id }).ToArray() };
        storage.ShareBytes();
        byte[] parts = storage.GetDeliveryBytes(true);
        Check.That(parts.Length > ushort.MaxValue && Pack(storage) == null && Same(storage.GetDeliveryBytes(true), parts), "分段清单被群发共用了");
        return Task.FromResult($"{compared} 种包内容一致，{refused} 种填不出内容的两边都同样拒绝；群发共用一份，改过再发是新内容");

        static byte[]? Pack(Packet packet)
        {
            try { return packet.GetPacketBytes().ToArray(); }
            catch (Exception) { return null; }
        }

        byte[]? Expected(Packet packet)
        {
            if (packet.Index < 0) return [];
            bool before = Packet.Serializing;
            try
            {
                Packet.Serializing = true;
                using var body = new MemoryStream();
                write.Invoke(packet, [new BinaryWriter(body)]);
                byte[] content = packet.Compressed ? (byte[])compress.Invoke(packet, [body.ToArray()])! : body.ToArray();
                if (content.Length > ushort.MaxValue - 4) return null;
                return [.. BitConverter.GetBytes((ushort)(content.Length + 4)), .. BitConverter.GetBytes(packet.Index), .. content];
            }
            catch (TargetInvocationException) { return null; }
            finally { Packet.Serializing = before; }
        }

        static bool Same(byte[]? left, byte[]? right) =>
            left == null || right == null ? left == right : left.AsSpan().SequenceEqual(right);

        static void Fill(object target, int depth)
        {
            foreach (var field in target.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public).Where(field => !field.IsInitOnly && !field.IsLiteral))
                if (Sample(field.FieldType, depth) is { } value) field.SetValue(target, value);
        }

        static object? Sample(Type type, int depth)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type == typeof(string)) return "验收Ab1";
            if (type == typeof(bool)) return true;
            if (type.IsEnum) return Enum.GetValues(type).GetValue(0);
            if (type.IsPrimitive) return Convert.ChangeType(7, type);
            if (type == typeof(DateTime)) return new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            if (depth > 3) return null;
            if (type.IsArray)
            {
                Type part = type.GetElementType()!;
                object? value = type.GetArrayRank() == 1 ? Sample(part, depth + 1) : null;
                if (value == null) return null;
                var array = Array.CreateInstance(part, 2);
                array.SetValue(value, 0); array.SetValue(value, 1);
                return array;
            }
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
            {
                var list = (IList)Activator.CreateInstance(type)!;
                if (Sample(type.GetGenericArguments()[0], depth + 1) is { } value) list.Add(value);
                return list;
            }
            if (type.IsAbstract || type.IsInterface || !type.IsValueType && type.GetConstructor(Type.EmptyTypes) == null) return null;
            object created = Activator.CreateInstance(type)!;
            Fill(created, depth + 1);
            return created;
        }
    }
}
