using System.Runtime.CompilerServices;

namespace Client
{
    internal static class ClientConfigFiles
    {
        // 键位、内挂这些配置在静态字段里就打开了，所以要在程序集一加载时选好保存方式。
        [ModuleInitializer]
        internal static void UseMergedSaves() => InIReader.MergeOnSave = true;
    }
}
