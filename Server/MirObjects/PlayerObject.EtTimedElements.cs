namespace Server.MirObjects;

public partial class PlayerObject
{
    internal const int OnlineElementSource = -1, LegacyElementSource = -2;

    private sealed record TimedElement(ulong ItemId, int Value, long Expiry, int Power);
    private readonly Dictionary<(int Slot, Stat Stat), TimedElement> _etTimedElements = new();
    private long _nextEtElementExpiry = long.MaxValue;

    internal int LegacyElementPower(Stat stat, int fallback) =>
        _etTimedElements.TryGetValue((LegacyElementSource, stat), out var entry) &&
        entry.Expiry > Envir.Time && entry.Power > 0 ? entry.Power : fallback;

    internal void ChangeEtTimedElement(int slot, Stat stat, string operation, int amount, long expiry, int power = 0)
    {
        ulong item = slot >= 0 ? Info.Equipment[slot]?.UniqueID ?? 0 : 0;
        if (slot >= 0 && item == 0) return;

        var key = (slot, stat);
        int previous = _etTimedElements.TryGetValue(key, out var current) &&
            current.ItemId == item && current.Expiry > Envir.Time ? current.Value : 0;
        long next = operation switch
        {
            "+" => (long)previous + amount,
            "-" => (long)previous - amount,
            _ => amount
        };

        if (next > 0)
            _etTimedElements[key] = new(item, (int)Math.Min(int.MaxValue, next), expiry, power);
        else
            _etTimedElements.Remove(key);
        RefreshStats();
    }

    private void RefreshEtTimedElements()
    {
        _nextEtElementExpiry = long.MaxValue;
        if (_etTimedElements.Count == 0) return;

        foreach (var (key, entry) in _etTimedElements.ToArray())
        {
            if (entry.Expiry <= Envir.Time || (key.Slot >= 0 && Info.Equipment[key.Slot]?.UniqueID != entry.ItemId))
            {
                _etTimedElements.Remove(key);
                continue;
            }

            Stats[key.Stat] = (int)Math.Clamp((long)Stats[key.Stat] + entry.Value, int.MinValue, int.MaxValue);
            _nextEtElementExpiry = Math.Min(_nextEtElementExpiry, entry.Expiry);
        }
    }
}
