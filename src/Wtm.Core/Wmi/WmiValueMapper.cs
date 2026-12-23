using System.Management;
using System.Reflection;
using System.Globalization;

namespace Wtm.Core.Wmi;

/// <summary>
/// 把 WMI 返回对象映射到普通 C# 类：按属性名匹配并做类型转换。
/// 属性不存在、类型转换失败时保持默认值，不抛异常（兼容性采集的核心）。
/// </summary>
public static class WmiValueMapper
{
    public static T Map<T>(ManagementBaseObject bo) where T : class, new()
    {
        var target = new T();
        foreach (var prop in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!prop.CanWrite) continue;
            object? raw;
            try
            {
                var pd = bo.Properties[prop.Name];
                if (pd is null) continue;
                raw = pd.Value;
            }
            catch
            {
                continue;
            }
            if (raw is null) continue;
            try
            {
                Assign(prop, target, raw);
            }
            catch
            {
                // 单个属性转换失败不影响其余属性
            }
        }
        return target;
    }

    private static void Assign(PropertyInfo prop, object target, object raw)
    {
        var t = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
        object? value;
        if (t == typeof(DateTime))
        {
            value = raw is string s ? ParseWmiDateTime(s) : Convert.ToDateTime(raw, CultureInfo.InvariantCulture);
        }
        else if (t == typeof(string))
        {
            value = raw is string rs ? rs : Convert.ToString(raw, CultureInfo.InvariantCulture);
        }
        else if (t.IsArray && raw is Array arr)
        {
            var elem = t.GetElementType()!;
            var list = Array.CreateInstance(elem, arr.Length);
            for (int i = 0; i < arr.Length; i++)
            {
                var item = arr.GetValue(i);
                if (item is not null) list.SetValue(Convert.ChangeType(item, elem, CultureInfo.InvariantCulture), i);
            }
            value = list;
        }
        else if (t.IsEnum && raw is not null)
        {
            value = Enum.ToObject(t, Convert.ChangeType(raw, Enum.GetUnderlyingType(t), CultureInfo.InvariantCulture));
        }
        else
        {
            value = Convert.ChangeType(raw, t, CultureInfo.InvariantCulture);
        }
        prop.SetValue(target, value);
    }

    /// <summary>解析 WMI 时间串，如 20261219012345.123456+480；也兼容仅日期 20261219。</summary>
    public static DateTime? ParseWmiDateTime(string? wmi)
    {
        if (string.IsNullOrWhiteSpace(wmi)) return null;
        try
        {
            string s = wmi.Trim();
            if (s.Length < 8) return null;
            int year = int.Parse(s.Substring(0, 4));
            int month = int.Parse(s.Substring(4, 2));
            int day = int.Parse(s.Substring(6, 2));
            int hour = 0, minute = 0, second = 0;
            if (s.Length >= 14)
            {
                hour = int.Parse(s.Substring(8, 2));
                minute = int.Parse(s.Substring(10, 2));
                second = int.Parse(s.Substring(12, 2));
            }
            var local = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified);
            int plus = s.IndexOf('+');
            int minus = s.IndexOf('-');
            int signPos = plus >= 0 ? plus : minus;
            if (signPos > 0)
            {
                int offsetMin = int.Parse(s.Substring(signPos + 1));
                if (minus >= 0 && (plus < 0 || minus < plus)) offsetMin = -offsetMin;
                var utc = local.AddMinutes(-offsetMin);
                return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local);
            }
            return local;
        }
        catch
        {
            return null;
        }
    }
}
