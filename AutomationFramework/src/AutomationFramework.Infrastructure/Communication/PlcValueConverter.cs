using System.Globalization;
using System.Text;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>
/// PLC 寄存器与常见数据类型之间的转换工具。
/// 多字数据采用高字在前（大端字序）约定，字符串每个寄存器存放两个字节，高字节在前。
/// </summary>
internal static class PlcValueConverter
{
    /// <summary>把 16 位寄存器数组转换为有符号 16 位整数。</summary>
    public static short ToInt16(ushort[] registers) =>
        registers.Length > 0 ? unchecked((short)registers[0]) : (short)0;

    /// <summary>把 16 位寄存器数组转换为无符号 16 位整数。</summary>
    public static ushort ToUInt16(ushort[] registers) =>
        registers.Length > 0 ? registers[0] : (ushort)0;

    /// <summary>把两个寄存器转换为有符号 32 位整数。</summary>
    public static int ToInt32(ushort[] registers) =>
        unchecked((int)((uint)(registers.Length > 0 ? registers[0] : (ushort)0) << 16 |
                         (uint)(registers.Length > 1 ? registers[1] : (ushort)0)));

    /// <summary>把两个寄存器转换为无符号 32 位整数。</summary>
    public static uint ToUInt32(ushort[] registers) =>
        (uint)(registers.Length > 0 ? registers[0] : (ushort)0) << 16 |
        (uint)(registers.Length > 1 ? registers[1] : (ushort)0);

    /// <summary>把两个寄存器转换为单精度浮点数。</summary>
    public static float ToFloat(ushort[] registers) => BitConverter.Int32BitsToSingle(ToInt32(registers));

    /// <summary>把四个寄存器转换为双精度浮点数。</summary>
    public static double ToDouble(ushort[] registers)
    {
        uint high = ToUInt32(registers);
        uint low = registers.Length > 3
            ? (uint)registers[2] << 16 | registers[3]
            : 0u;
        return BitConverter.Int64BitsToDouble(unchecked((long)((ulong)high << 32 | low)));
    }

    /// <summary>把有符号 16 位整数转换为寄存器数组。</summary>
    public static ushort[] FromInt16(short value) => new[] { unchecked((ushort)value) };

    /// <summary>把无符号 16 位整数转换为寄存器数组。</summary>
    public static ushort[] FromUInt16(ushort value) => new[] { value };

    /// <summary>把有符号 32 位整数转换为两个寄存器。</summary>
    public static ushort[] FromInt32(int value)
    {
        uint bits = unchecked((uint)value);
        return new[] { (ushort)(bits >> 16), (ushort)bits };
    }

    /// <summary>把无符号 32 位整数转换为两个寄存器。</summary>
    public static ushort[] FromUInt32(uint value) => new[] { (ushort)(value >> 16), (ushort)value };

    /// <summary>把单精度浮点数转换为两个寄存器。</summary>
    public static ushort[] FromFloat(float value) => FromInt32(BitConverter.SingleToInt32Bits(value));

    /// <summary>把双精度浮点数转换为四个寄存器。</summary>
    public static ushort[] FromDouble(double value)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        return new[]
        {
            (ushort)(bits >> 48),
            (ushort)(bits >> 32),
            (ushort)(bits >> 16),
            (ushort)bits
        };
    }

    /// <summary>把字符串按 ASCII 编码打包为寄存器数组。</summary>
    public static ushort[] FromString(string value, int maxCharacters)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(value ?? string.Empty);
        if (bytes.Length % 2 != 0)
        {
            Array.Resize(ref bytes, bytes.Length + 1);
        }

        int registerCount = Math.Min(bytes.Length / 2, Math.Max(0, maxCharacters / 2));
        var registers = new ushort[registerCount];
        for (int i = 0; i < registerCount; i++)
        {
            registers[i] = (ushort)(bytes[i * 2] << 8 | bytes[i * 2 + 1]);
        }

        return registers;
    }

    /// <summary>把寄存器数组按 ASCII 编码还原为字符串。</summary>
    public static string ToStringValue(ushort[] registers, int length)
    {
        int registerCount = Math.Min(registers.Length, Math.Max(0, length / 2));
        var bytes = new byte[registerCount * 2];
        for (int i = 0; i < registerCount; i++)
        {
            bytes[i * 2] = (byte)(registers[i] >> 8);
            bytes[i * 2 + 1] = (byte)registers[i];
        }

        string text = Encoding.ASCII.GetString(bytes).TrimEnd('\0');
        return text.Substring(0, Math.Min(length, text.Length));
    }

    /// <summary>把对象值转换为 PLC 可写入的数值，转换失败时返回 false。</summary>
    public static bool TryConvert(object? value, Type targetType, out object? converted)
    {
        converted = null;
        if (value is null)
        {
            return targetType == typeof(string) || Nullable.GetUnderlyingType(targetType) is not null;
        }

        if (targetType == typeof(string))
        {
            converted = Convert.ToString(value, CultureInfo.InvariantCulture);
            return true;
        }

        if (targetType.IsInstanceOfType(value))
        {
            converted = value;
            return true;
        }

        try
        {
            converted = Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
