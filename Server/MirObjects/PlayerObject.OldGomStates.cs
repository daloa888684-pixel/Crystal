using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>脚本能禁的几件事。</summary>
internal enum ScriptBan { None, Chat, Trade, Drop, UseItem }

//老 GOM 的 ChangeModeEx（人物模式）、ChangeSP（特殊属性）、AddMaxWeight。全在内存里，下线就没了，不存档
public partial class PlayerObject
{
    /// <summary>一条生效中的状态。Until 为 0 就是一直到下线。</summary>
    private sealed class ScriptState
    {
        public long Until;
        public (Stat Stat, int Value)[] Add = Array.Empty<(Stat, int)>();     //加上去
        public (Stat Stat, int Value)[] Set = Array.Empty<(Stat, int)>();     //不管装备是多少，就按这个数
        public SpecialItemMode On, Off;
        public ParalysisActions Stops;
        public ScriptBan Ban;
        public bool Invincible, Invisible;
        public int Special = -1;                                              //ChangeSP 的编号，到时间触发 [@ChangeSPTimeOut编号]
        public Action<MapObject, int> Hit;
        public int Lives;                                                     //还能复活几次，-1 是不限次数、按复活戒指的冷却
        public int Chance = 100;
    }

    private readonly Dictionary<string, ScriptState> _scriptStates = new();
    private int _scriptBagWeight;

    internal int ScriptBagWeight
    {
        get => _scriptBagWeight;
        set
        {
            _scriptBagWeight = value;
            RefreshStats();
            RefreshBagWeight();
            PlayerAttrSystem.SendState(this);
        }
    }

    internal bool ScriptInvincible => _scriptStates.Count > 0 && _scriptStates.Values.Any(s => s.Invincible);
    internal bool ScriptInvisible => _scriptStates.Count > 0 && _scriptStates.Values.Any(s => s.Invisible);

    #region ChangeModeEx

    /// <summary>人物模式。seconds 为 0 是马上取消。返回空就是成功，否则是写给脚本作者看的原因。</summary>
    internal string ChangeScriptMode(int mode, int seconds, int a, int b)
    {
        int percent = Math.Clamp(a, 0, 100);
        ScriptState state = mode switch
        {
            1 => new() { Invincible = true },
            2 => new() { Invisible = true },
            3 => new() { Add = new[] { (Stat.HP, a) } },
            4 => new() { Add = new[] { (Stat.MP, a) } },
            5 => new() { Add = new[] { (Stat.MinDC, a), (Stat.MaxDC, a) } },
            6 => new() { Add = new[] { (Stat.MinMC, a), (Stat.MaxMC, a) } },
            7 => new() { Add = new[] { (Stat.MinSC, a), (Stat.MaxSC, a) } },
            8 => new() { Add = new[] { (Stat.AttackSpeed, a) } },
            9 => new() { Stops = ParalysisActions.Attack | ParalysisActions.Cast },
            10 => new() { Stops = ParalysisActions.All },
            12 => new() { Hit = Strike(PoisonType.Frozen, false, a, b) },
            13 => new() { Hit = Strike(PoisonType.Paralysis, true, a, b) },
            14 => new() { Set = new[] { (Stat.EtResistParalysis, 100) } },
            16 => new() { Set = new[] { (Stat.EtResistFreeze, 100) } },
            17 => new() { Set = new[] { (Stat.EtResistWeb, 100) } },
            18 => new() { Hit = Strike(PoisonType.Paralysis, false, a, b) },
            19 => new() { On = SpecialItemMode.Protection },
            20 => new() { Hit = (_, damage) => Drain(percent, damage, b, false) },
            21 => new() { Hit = (_, damage) => Drain(percent, damage, b, true) },
            22 => new() { On = SpecialItemMode.ClearRing },
            23 => new() { Lives = a > 0 ? a : 1 },
            24 => new() { Set = new[] { (Stat.EtPreventRevival, 100) } },
            25 => new() { Stops = ParalysisActions.Walk | ParalysisActions.Run },
            11 or 15 => null,
            _ => null
        };
        if (state == null)
            return mode is 11 or 15 ? "引擎没有禁锢，这一项没有做。只是不让动用 25" : mode is >= 26 and <= 29 ? $"引擎没有 {mode} 号模式" : $"模式要写 1 到 25，现在是“{mode}”";
        if (seconds == 0) state = null;
        else state.Until = Envir.Time + seconds * (long)Settings.Second;
        SetScriptState("模式" + mode, state);
        if (mode == 1 && state != null && !Dead) SetHP(Stats[Stat.HP]);
        return null;
    }

    /// <summary>打中时有 1/chance 的机会让对方中招，持续 seconds 秒。</summary>
    private Action<MapObject, int> Strike(PoisonType type, bool web, int chance, int seconds)
    {
        int odds = Math.Max(1, chance);
        int duration = seconds > 0 ? seconds : 5;
        return (target, _) =>
        {
            if (Envir.Random.Next(odds) != 0) return;
            if (web && EtElementCatalog.Resist(target, Stat.EtResistWeb)) return;
            target.ApplyPoison(new Poison { Owner = this, PType = type, Duration = duration, TickSpeed = 1000, IsSpiderWeb = web }, this);
        };
    }

    private void Drain(int chance, int damage, int percent, bool mana)
    {
        if (Dead || damage <= 0 || !EtElementCatalog.Roll(chance)) return;
        int amount = (int)Math.Min(mana ? Stats[Stat.MP] : Stats[Stat.HP], (long)damage * Math.Clamp(percent, 0, 1000) / 100);
        if (amount == 0) return;
        if (mana) ChangeMP(amount);
        else ChangeHP(amount);
    }

    #endregion

    #region ChangeSP

    private static readonly SpecialItemMode[] SpecialFlags =
    {
        SpecialItemMode.None, SpecialItemMode.Teleport, SpecialItemMode.Paralize, SpecialItemMode.None, SpecialItemMode.Revival,
        SpecialItemMode.None, SpecialItemMode.Protection, SpecialItemMode.None, SpecialItemMode.Skill, SpecialItemMode.Probe,
    };

    /// <summary>特殊属性。10 到 14 号的 value 是机率，其余 1 开 0 关。seconds 为 0 是一直到下线。</summary>
    internal string ChangeScriptSpecial(int number, int value, int seconds)
    {
        bool chance = number is >= 10 and <= 14;
        if (!chance && value is not (0 or 1)) return $"第二个参数要写 1 开启或 0 关闭，现在是“{value}”";
        if (chance && value is < 0 or > 100) return $"机率要写 1 到 100，现在是“{value}”";
        bool on = value == 1;
        int percent = value == 0 ? 100 : value;
        ScriptState state = number switch
        {
            1 or 2 or 6 or 8 or 9 => on ? new() { On = SpecialFlags[number] } : new() { Off = SpecialFlags[number] },
            3 => new() { Set = new[] { (Stat.EtResistParalysis, on ? 100 : 0) } },
            4 => on ? new() { Lives = -1 } : new() { Off = SpecialItemMode.Revival },
            5 => new() { Set = new[] { (Stat.EtPreventRevival, on ? 100 : 0) } },
            7 => new() { Set = new[] { (Stat.EtPierceProtection, on ? 100 : 0) } },
            10 or 11 => new() { Chance = percent },
            12 => new() { Set = new[] { (Stat.EtResistParalysis, percent) } },
            13 => new() { Set = new[] { (Stat.EtPreventRevival, percent) } },
            14 => new() { Set = new[] { (Stat.EtPierceProtection, percent) } },
            15 => new() { Stops = ParalysisActions.Walk | ParalysisActions.Run },
            16 => new() { Stops = ParalysisActions.Run },
            17 => new() { Stops = ParalysisActions.Attack },
            18 => new() { Stops = ParalysisActions.Cast },
            20 => new() { On = SpecialItemMode.ClearRing },
            22 => new() { Ban = ScriptBan.Chat },
            23 => new() { Ban = ScriptBan.Trade },
            24 => new() { Ban = ScriptBan.Drop },
            25 => new() { Ban = ScriptBan.UseItem },
            _ => null
        };
        if (state == null)
            return number is 0 or 19 or 21 or >= 26 and <= 30 ? $"引擎没有 {number} 号特殊属性" : $"特殊属性编号要写 1 到 25，现在是“{number}”";
        if (!on && number >= 15) state = null; //禁止类的写 0 就是解禁
        else
        {
            state.Special = number;
            state.Until = seconds == 0 ? 0 : Envir.Time + seconds * (long)Settings.Second;
        }
        SetScriptState("特殊" + number, state);
        return null;
    }

    #endregion

    private void SetScriptState(string key, ScriptState state)
    {
        if (state == null)
        {
            if (!_scriptStates.Remove(key)) return;
        }
        else _scriptStates[key] = state;
        ScriptStatesChanged();
    }

    private void ScriptStatesChanged()
    {
        RefreshStats();
        Hidden = ScriptInvisible || GomModeInvisible || HasAnyBuffs(BuffType.None, BuffType.ClearRing, BuffType.Hiding, BuffType.MoonLight, BuffType.DarkBody);
        PlayerAttrSystem.SendState(this);
    }

    private void ExpireScriptStates()
    {
        if (_scriptStates.Count == 0) return;
        List<(string Key, ScriptState State)> ended = null;
        foreach (var (key, state) in _scriptStates)
            if (state.Until > 0 && Envir.Time >= state.Until) (ended ??= new()).Add((key, state));
        if (ended == null) return;
        foreach (var (key, _) in ended) _scriptStates.Remove(key);
        ScriptStatesChanged();
        foreach (var (_, state) in ended)
            if (state.Special >= 0) ScriptTriggers.OnSpecialTimeOut(this, state.Special);
    }

    /// <summary>加数值的部分，和 CHANGEHUMABILITY 一起告诉客户端。</summary>
    private void AddScriptStates(Stats total)
    {
        foreach (ScriptState state in _scriptStates.Values)
            foreach (var (stat, value) in state.Add)
                total[stat] = (int)Math.Clamp((long)total[stat] + value, -MaxAbility, MaxAbility);
        if (_scriptBagWeight != 0) total[Stat.BagWeight] = (int)Math.Clamp((long)total[Stat.BagWeight] + _scriptBagWeight, -MaxAbility, MaxAbility);
    }

    /// <summary>属性都算完以后：开关特殊功能，压住或者顶替装备上的几项。</summary>
    private void ApplyScriptStates()
    {
        if (Stats[Stat.BagWeight] < 0) Stats[Stat.BagWeight] = 0;
        foreach (ScriptState state in _scriptStates.Values)
        {
            foreach (var (stat, value) in state.Set) Stats[stat] = value;
            SpecialMode |= state.On;
        }
        foreach (ScriptState state in _scriptStates.Values) SpecialMode &= ~state.Off;
    }

    internal override bool ScriptLets(ParalysisActions action)
    {
        if (_scriptStates.Count == 0) return true;
        foreach (ScriptState state in _scriptStates.Values)
            if ((state.Stops & action) != 0) return false;
        return true;
    }

    private bool ScriptForbids(ScriptBan ban)
    {
        if (_scriptStates.Count == 0 || !_scriptStates.Values.Any(s => s.Ban == ban)) return false;
        ReceiveChat(ban switch
        {
            ScriptBan.Chat => "你现在不能说话。",
            ScriptBan.Trade => "你现在不能交易。",
            ScriptBan.Drop => "你现在不能扔东西。",
            _ => "你现在不能使用物品。"
        }, ChatType.System);
        return true;
    }

    internal override void ScriptHit(MapObject target, int damage)
    {
        if (_scriptStates.Count == 0) return;
        foreach (ScriptState state in _scriptStates.Values.ToArray()) state.Hit?.Invoke(target, damage);
    }

    internal override bool ScriptParalyzeRoll() => ScriptChance(11);

    private bool ScriptChance(int number) =>
        !_scriptStates.TryGetValue("特殊" + number, out var state) || EtElementCatalog.Roll(state.Chance);

    /// <summary>脚本给的复活。成功就回满血，不会死。</summary>
    private bool ScriptRevive(MapObject hitSource)
    {
        if (_scriptStates.Count == 0) return false;
        var (key, state) = _scriptStates.FirstOrDefault(s => s.Value.Lives > 0 || s.Value.Lives < 0 && Envir.Time > LastRevivalTime);
        if (state == null || !ScriptChance(10)) return false;
        if (hitSource != null && EtElementCatalog.Roll(hitSource.Stats[Stat.EtPreventRevival])) return false;
        if (state.Lives < 0) LastRevivalTime = Envir.Time + 300000;
        else if (--state.Lives == 0) _scriptStates.Remove(key);
        ScriptTriggers.BeforePersonRevive(this, "脚本复活");
        SetHP(Stats[Stat.HP]);
        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SecondChanceAtLife), ChatType.System);
        return true;
    }
}
