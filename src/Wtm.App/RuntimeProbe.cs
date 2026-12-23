using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace Wtm.App;

/// <summary>
/// 精简根目录：.NET 托管依赖（含 WinUI 托管投影）放到 runtime\ 子文件夹，启动时由程序自己从该目录兜底加载；
/// 原生依赖（WinUI 原生库、CoreCLR、宿主引导库）仍留在 exe 同级，Windows App SDK 自包含模式要求如此。
/// 模块初始化器在 Main 之前执行，此时任何业务程序集都尚未加载。
/// 依赖清单中键为裸文件名的库由宿主直接去 runtime\ 加载，键带包内子路径的库（如 Microsoft.WinUI.dll）
/// 宿主会到根目录找而落空，由这里的 Resolving 事件兜底从 runtime\ 加载。
/// </summary>
internal static class RuntimeProbe
{
    [ModuleInitializer]
    internal static void Init()
    {
        var libDir = Path.Combine(AppContext.BaseDirectory, "runtime");
        if (!Directory.Exists(libDir)) return;

        AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            if (string.IsNullOrEmpty(name.Name)) return null;
            var p = Path.Combine(libDir, name.Name + ".dll");
            return File.Exists(p) ? ctx.LoadFromAssemblyPath(p) : null;
        };
        AssemblyLoadContext.Default.ResolvingUnmanagedDll += (asm, name) =>
        {
            var p = Path.Combine(libDir, name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll");
            return File.Exists(p) ? NativeLibrary.Load(p) : IntPtr.Zero;
        };
    }
}
