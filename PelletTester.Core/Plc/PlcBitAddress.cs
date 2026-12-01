using System.Globalization;
using System.Text.RegularExpressions;

namespace PelletTester.Core.Plc;

/// <summary>
/// A writable PLC bit: merker "%M4.2" or data block bit "DB10.DBX0.0".
/// Merkers are passed to <see cref="IPlcService"/> as data block number 0 (<see cref="PlcAddresses.MemoryArea"/>).
/// Inputs (%I) and outputs (%Q) are refused: the PC must never write the machine outputs directly.
/// </summary>
public sealed partial record PlcBitAddress(int Db, int Byte, int Bit)
{
    public bool IsMemory => Db == PlcAddresses.MemoryArea;

    public static PlcBitAddress Parse(string text)
    {
        if (TryParse(text, out var a)) return a!;
        throw new FormatException($"\"{text}\" is not a PLC bit address. Use e.g. %M4.2 or DB10.DBX0.0.");
    }

    public static bool TryParse(string? text, out PlcBitAddress? address)
    {
        address = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim().TrimStart('%').ToUpperInvariant().Replace(" ", "");

        var m = MemoryRegex().Match(t);
        if (m.Success)
        {
            address = Create(PlcAddresses.MemoryArea, m.Groups[1].Value, m.Groups[2].Value);
            return address is not null;
        }
        var d = DbRegex().Match(t);
        if (d.Success)
        {
            int db = int.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture);
            if (db < 1) return false;
            address = Create(db, d.Groups[2].Value, d.Groups[3].Value);
            return address is not null;
        }
        return false;
    }

    private static PlcBitAddress? Create(int db, string byteText, string bitText)
    {
        int b = int.Parse(byteText, CultureInfo.InvariantCulture);
        int bit = int.Parse(bitText, CultureInfo.InvariantCulture);
        return bit is >= 0 and <= 7 && b is >= 0 and <= 65535 ? new PlcBitAddress(db, b, bit) : null;
    }

    public override string ToString() => IsMemory ? $"%M{Byte}.{Bit}" : $"DB{Db}.DBX{Byte}.{Bit}";

    [GeneratedRegex(@"^M(?:X)?(\d+)\.(\d+)$")]
    private static partial Regex MemoryRegex();

    [GeneratedRegex(@"^DB(\d+)\.DBX(\d+)\.(\d+)$")]
    private static partial Regex DbRegex();
}

/// <summary>A PLC word (Int): merker "%MW122" or data block word "DB10.DBW6".</summary>
public sealed partial record PlcWordAddress(int Db, int Byte)
{
    public bool IsMemory => Db == PlcAddresses.MemoryArea;

    public static PlcWordAddress Parse(string text) =>
        TryParse(text, out var a) ? a! : throw new FormatException($"\"{text}\" is not a PLC word address. Use e.g. %MW122 or DB10.DBW6.");

    public static bool TryParse(string? text, out PlcWordAddress? address)
    {
        address = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim().TrimStart('%').ToUpperInvariant().Replace(" ", "");
        var m = MemoryWordRegex().Match(t);
        if (m.Success)
        {
            int b = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            if (b > 65534) return false;
            address = new PlcWordAddress(PlcAddresses.MemoryArea, b);
            return true;
        }
        var d = DbWordRegex().Match(t);
        if (d.Success)
        {
            int db = int.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture);
            int b = int.Parse(d.Groups[2].Value, CultureInfo.InvariantCulture);
            if (db < 1 || b > 65534) return false;
            address = new PlcWordAddress(db, b);
            return true;
        }
        return false;
    }

    public override string ToString() => IsMemory ? $"%MW{Byte}" : $"DB{Db}.DBW{Byte}";

    [GeneratedRegex(@"^MW(\d+)$")]
    private static partial Regex MemoryWordRegex();

    [GeneratedRegex(@"^DB(\d+)\.DBW(\d+)$")]
    private static partial Regex DbWordRegex();
}

public static class PlcPulse
{
    /// <summary>Writes an Int (S7 "Int", big-endian) to a word address and reads it back to check it.</summary>
    public static async Task WriteIntAsync(IPlcService plc, PlcWordAddress address, short value, CancellationToken ct = default)
    {
        await plc.WriteBytesAsync(address.Db, address.Byte, S7Codec.Int(value), ct).ConfigureAwait(false);
        var back = await plc.ReadBytesAsync(address.Db, address.Byte, 2, ct).ConfigureAwait(false);
        short read = S7Codec.GetInt(back, 0);
        if (read != value)
            throw new IOException($"{address} reads {read} after writing {value} - is the PLC overwriting it?");
    }

    /// <summary>
    /// New Test confirmed: first the number of pellets to <paramref name="pelletTarget"/> (e.g. Pellet_Target_N %MW122),
    /// then one start pulse on <paramref name="startPulse"/> (e.g. Start_Test %M4.2). Either may be null (switched off).
    /// </summary>
    public static async Task SendNewTestAsync(IPlcService plc, PlcWordAddress? pelletTarget, int pellets,
        PlcBitAddress? startPulse, TimeSpan pulseWidth, CancellationToken ct = default)
    {
        if (pellets is < 1 or > short.MaxValue) throw new ArgumentOutOfRangeException(nameof(pellets));
        if (pelletTarget is not null)
            await WriteIntAsync(plc, pelletTarget, (short)pellets, ct).ConfigureAwait(false);
        if (startPulse is not null)
            await SendAsync(plc, startPulse, pulseWidth, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends one pulse: writes the bit TRUE, waits <paramref name="width"/>, writes it FALSE again.
    /// The bit is reset even if the wait is cancelled.
    /// </summary>
    public static async Task SendAsync(IPlcService plc, PlcBitAddress address, TimeSpan width, CancellationToken ct = default)
    {
        await plc.WriteBitAsync(address.Db, address.Byte, address.Bit, true, ct).ConfigureAwait(false);
        try
        {
            await Task.Delay(width, ct).ConfigureAwait(false);
        }
        finally
        {
            await plc.WriteBitAsync(address.Db, address.Byte, address.Bit, false, CancellationToken.None).ConfigureAwait(false);
        }
    }
}
