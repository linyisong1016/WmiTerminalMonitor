using System.Management;

namespace Wtm.Core.Wmi;

/// <summary>
/// WMI 查询统一入口：封装 ManagementObjectSearcher，支持指定命名空间，
/// 查询失败时返回空集合而不是抛异常（不同机型对个别 WMI 类支持程度不一）。
/// </summary>
public class WmiQueryService
{
    public const string Cimv2 = @"root\cimv2";
    public const string WmiNamespace = @"root\wmi";

    public List<T> Query<T>(string wql, string scope = Cimv2) where T : class, new()
    {
        var list = new List<T>();
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, wql);
            using var col = searcher.Get();
            foreach (ManagementBaseObject bo in col)
            {
                using (bo)
                {
                    list.Add(WmiValueMapper.Map<T>(bo));
                }
            }
        }
        catch (ManagementException)
        {
        }
        catch (PlatformNotSupportedException)
        {
        }
        catch (System.Runtime.InteropServices.COMException)
        {
        }
        return list;
    }

    /// <summary>对某个对象做关联查询（ASSOCIATORS OF），用于磁盘到分区到逻辑盘的链路。</summary>
    public List<T> Associators<T>(string sourceRelPath, string resultClass, string scope = Cimv2) where T : class, new()
    {
        if (string.IsNullOrEmpty(sourceRelPath)) return new List<T>();
        return Query<T>($"ASSOCIATORS OF {{{sourceRelPath}}} WHERE ResultClass = {resultClass}", scope);
    }

    /// <summary>取对象的 __RELPATH，供关联查询使用。</summary>
    public static string? RelPath(ManagementBaseObject bo)
    {
        try
        {
            return bo.SystemProperties["__RELPATH"]?.Value as string;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>执行原始查询，用回调处理每个对象（回调后自动释放）。</summary>
    public void QueryRaw(string wql, Action<ManagementBaseObject> handler, string scope = Cimv2)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, wql);
            using var col = searcher.Get();
            foreach (ManagementBaseObject bo in col)
            {
                using (bo)
                {
                    handler(bo);
                }
            }
        }
        catch (ManagementException)
        {
        }
        catch (PlatformNotSupportedException)
        {
        }
        catch (System.Runtime.InteropServices.COMException)
        {
        }
    }
}
