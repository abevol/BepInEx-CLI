namespace Il2CppInteropCli;

/// <summary>
/// Il2CppInterop CLI — 独立工具，从 Unity IL2CPP 游戏生成 Interop Assemblies
///
/// 用法:
///   dotnet run -- -g "游戏路径" -m 游戏模块名
///   dotnet run -- -g "/mnt/d/SteamLibrary/steamapps/common/Kingdom Two Crowns/" -m KingdomTwoCrowns
/// </summary>
internal static class Program
{
    static int Main(string[] args)
    {
        Console.WriteLine("╔══════════════════════════════════════════════╗");
        Console.WriteLine("║    Il2CppInterop CLI - Interop Generator     ║");
        Console.WriteLine("╚══════════════════════════════════════════════╝");
        Console.WriteLine();

        try
        {
            if (args.Length == 0)
            {
                Console.Error.WriteLine("错误: 未提供参数。使用 --help 查看帮助。");
                return 1;
            }

            var options = CliOptions.Parse(args);
            PrintSummary(options);

            var generator = new InteropGenerator(options);
            generator.Run();

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"\n致命错误: {ex.Message}");
            if (ex is not InvalidOperationException)
                Console.Error.WriteLine(ex.ToString());
            return 1;
        }
    }

    private static void PrintSummary(CliOptions options)
    {
        Console.WriteLine("═══════ 配置 ═══════");
        Console.WriteLine($"  游戏路径:      {options.GamePath}");
        Console.WriteLine($"  游戏模块名:    {options.GameModule}");
        Console.WriteLine($"  游戏平台:      {options.GamePlatform}");
        Console.WriteLine($"  Data 目录:     {options.GameDataPath}");
        Console.WriteLine($"  Metadata:      {options.GetMetadataPath()}");
        Console.WriteLine($"  GameAssembly:  {options.GetGameAssemblyPath()}");
        Console.WriteLine($"  Unity Libs:    {(options.NoDownload ? "(不下载)" : options.UnityLibsDir ?? options.UnityLibsUrl)}");
        Console.WriteLine($"  输出目录:      {Path.GetFullPath(options.OutputDir)}");
        Console.WriteLine($"  扫描 xref:     {options.ScanMethodRefs}");
        Console.WriteLine($"  Dump Dummy:    {options.DumpDummy}");
        Console.WriteLine($"  Verbose:       {options.Verbose}");
        Console.WriteLine("══════════════════════");
        Console.WriteLine();
    }
}
