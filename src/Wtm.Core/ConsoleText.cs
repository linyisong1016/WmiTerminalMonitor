using System.Runtime.InteropServices;
using System.Text;

namespace Wtm.Core;

/// <summary>
/// 控制台文本解码：兼容 UTF-8 与系统 OEM 代码页（中文 Windows 为 GBK/CP936）。
/// 策略：先按 UTF-8 严格解码，字节序列非法时回退到当前 OEM 代码页，
/// 保证在中英文系统读取 pnputil 等命令输出都不乱码，且不写死单一编码。
/// </summary>
public static class ConsoleText
{
    [DllImport("kernel32.dll", SetLastError = false)]
    private static extern uint GetOEMCP();

    private static Encoding? _oem;

    /// <summary>当前系统 OEM 代码页对应编码（首次访问时解析并缓存）。</summary>
    public static Encoding Oem
    {
        get
        {
            if (_oem is null)
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                uint cp = GetOEMCP();
                if (cp == 0) cp = 936;
                try { _oem = Encoding.GetEncoding((int)cp); }
                catch { _oem = Encoding.UTF8; }
            }
            return _oem;
        }
    }

    private static readonly Encoding StrictUtf8 =
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>把命令输出的原始字节解码为正确字符串。</summary>
    public static string Decode(byte[] data)
    {
        if (data.Length == 0) return "";
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
            return StrictUtf8.GetString(data, 3, data.Length - 3);
        try
        {
            return StrictUtf8.GetString(data);
        }
        catch (DecoderFallbackException)
        {
            return Oem.GetString(data);
        }
    }

    /// <summary>读取整个流为字节数组。</summary>
    public static byte[] ReadAll(Stream s)
    {
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }
}
