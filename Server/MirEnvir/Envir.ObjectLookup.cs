using System.Collections.Concurrent;
using Server.MirObjects;

namespace Server.MirEnvir;

public partial class Envir
{
    // 和 Objects 一起增减。放技能、脚本找对方都按编号查，不用把全服的怪从头翻一遍。怪物多线程开着时别的线程也会加减。
    private readonly ConcurrentDictionary<uint, MapObject> objectsById = new();

    internal LinkedListNode<MapObject> AddObject(MapObject actor)
    {
        var node = Objects.AddLast(actor);
        objectsById[actor.ObjectID] = actor;
        return node;
    }

    internal void RemoveObject(LinkedListNode<MapObject> node)
    {
        Objects.Remove(node);
        objectsById.TryRemove(node.Value.ObjectID, out _);
    }

    private void ClearObjects()
    {
        Objects.Clear();
        objectsById.Clear();
    }
}
