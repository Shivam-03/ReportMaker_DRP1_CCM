using System.Buffers.Binary;
using PelletTester.Core.Models;

namespace PelletTester.Core.Plc;

/// <summary>Big-endian S7 data type encoding (Int = short, Word = ushort, Real = float).</summary>
public static class S7Codec
{
    public static short GetInt(ReadOnlySpan<byte> b, int offset) => BinaryPrimitives.ReadInt16BigEndian(b[offset..]);
    public static ushort GetWord(ReadOnlySpan<byte> b, int offset) => BinaryPrimitives.ReadUInt16BigEndian(b[offset..]);
    public static float GetReal(ReadOnlySpan<byte> b, int offset) => BinaryPrimitives.ReadSingleBigEndian(b[offset..]);

    public static void SetInt(Span<byte> b, int offset, short value) => BinaryPrimitives.WriteInt16BigEndian(b[offset..], value);
    public static void SetWord(Span<byte> b, int offset, ushort value) => BinaryPrimitives.WriteUInt16BigEndian(b[offset..], value);
    public static void SetReal(Span<byte> b, int offset, float value) => BinaryPrimitives.WriteSingleBigEndian(b[offset..], value);

    public static byte[] Int(short value)
    {
        var b = new byte[2];
        SetInt(b, 0, value);
        return b;
    }

    public static byte[] Real(float value)
    {
        var b = new byte[4];
        SetReal(b, 0, value);
        return b;
    }

    /// <summary>Decodes consecutive DB11 elements starting at pellet <paramref name="firstPellet"/>.</summary>
    public static List<PelletResult> DecodePellets(ReadOnlySpan<byte> data, int firstPellet)
    {
        int count = data.Length / PlcAddresses.PelletElementSize;
        var list = new List<PelletResult>(count);
        for (int i = 0; i < count; i++)
        {
            var e = data.Slice(i * PlcAddresses.PelletElementSize, PlcAddresses.PelletElementSize);
            list.Add(new PelletResult(
                firstPellet + i,
                GetReal(e, PlcAddresses.Pellet_Strength),
                GetReal(e, PlcAddresses.Pellet_Diameter),
                GetReal(e, PlcAddresses.Pellet_Deformation)));
        }
        return list;
    }
}
