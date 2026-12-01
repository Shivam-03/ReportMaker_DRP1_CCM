namespace PelletTester.Core.Plc;

/// <summary>Turns S7 error answers into a text the lab can act on.</summary>
public static class PlcErrors
{
    /// <summary>
    /// S7netplus reports a refused read as "Received 12 bytes: '32-02-...-81-04', expected N bytes": the PLC answered
    /// with an S7 error instead of data. Error class 0x81 code 0x04 = access to the object not allowed (S7-1200 / S7-1500:
    /// PUT/GET not permitted, or the protection level blocks it).
    /// </summary>
    public static string Describe(Exception ex)
    {
        var msg = ex.InnerException is null ? ex.Message : $"{ex.Message} ({ex.InnerException.Message})";
        if (msg.Contains("81-04", StringComparison.Ordinal))
            return "PLC refused the read (S7 error 0x8104): PUT/GET access is not permitted in the CPU - " +
                   "TIA Portal: CPU properties > Protection & Security > Connection mechanisms > tick " +
                   "\"Permit access with PUT/GET communication from remote partner\", access level Full access, " +
                   "then download the HARDWARE configuration to the PLC.";
        if (msg.Contains("85-00", StringComparison.Ordinal) || msg.Contains("Address out of range", StringComparison.OrdinalIgnoreCase))
            return "PLC refused the address (out of range): the data block or merker area is too short or optimized. " + msg;
        return msg;
    }

    /// <summary>True when the PLC answered but refused access (PUT/GET).</summary>
    public static bool IsAccessDenied(Exception ex) =>
        (ex.Message + ex.InnerException?.Message).Contains("81-04", StringComparison.Ordinal);
}
