namespace PatchConverter;

/// <summary>碰到输出文件夹里已经有同名库时怎么办。</summary>
public enum ConvertMode
{
    /// <summary>新建。已经有同名库就停下这个库，不动它。</summary>
    New,
    /// <summary>按编号覆盖进已有的库，没给的编号保持原样。</summary>
    Merge,
    /// <summary>重做。已经有同名库就先备份，再整个换成新的。</summary>
    Rebuild
}

/// <summary>纯黑像素怎么处理。</summary>
public enum BlackMode
{
    /// <summary>图片自己带透明信息就按图片的来；完全没有透明信息才把纯黑当透明。</summary>
    Auto,
    Always,
    Never
}

public sealed class ConvertOptions
{
    public ConvertMode Mode { get; set; } = ConvertMode.New;
    public BlackMode Black { get; set; } = BlackMode.Auto;

    /// <summary>
    /// 合并时旧库所在的文件夹。空着表示旧库就在输出文件夹里，直接改它（先备份）；
    /// 填了就只读这里的旧库，合并好的整库按原来的子文件夹位置另存到输出文件夹。
    /// </summary>
    public string BaseDir { get; set; } = "";
    public string RecordDir { get; set; } = "";

    /// <summary>把 1×1 的全透明小图当成空号（有些导出工具用它代表“这个编号没有图”）。</summary>
    public bool TinyBlankAsEmpty { get; set; }

    /// <summary>用“子文件夹\库名”当库名，避免不同文件夹里的同名库撞在一起。</summary>
    public bool KeepFolders { get; set; }

    /// <summary>图片文件名模板，例如 {库}_{编号}_{X}_{Y}。空着就自动认。</summary>
    public string NameTemplate { get; set; } = "";

    /// <summary>坐标汇总文件每一行的模板，例如 {编号},{X},{Y}。空着就自动认。</summary>
    public string CoordTemplate { get; set; } = "";

    /// <summary>允许的最大编号。超过的多半不是图片编号（例如日期）。</summary>
    public int MaxIndex { get; set; } = 199_999;
}

/// <summary>说给用户听的错误，内容直接显示，不带程序细节。</summary>
public sealed class UserException : Exception
{
    public UserException(string message) : base(message) { }
}
