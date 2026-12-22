using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PCRydder;

public static class Animations
{
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint action, uint param, ref int value, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint action, uint param, IntPtr value, uint flags);

    public static bool Get()
    {
        var on = 1;
        SystemParametersInfoW(0x1042, 0, ref on, 0); // SPI_GETCLIENTAREAANIMATION
        return on != 0;
    }

    public static void Set(bool on)
    {
        // SPI_SETCLIENTAREAANIMATION. 3 = lagre og varsle åpne programmer
        if (!SystemParametersInfoW(0x1043, 0, (IntPtr)(on ? 1 : 0), 3)) throw new Win32Exception();
    }
}

/// <summary>Strømmodus når PC-en er koblet til strøm (samme valg som i Innstillinger).</summary>
public static class PowerMode
{
    public static readonly (string Name, Guid Id)[] Modes =
    [
        ("Best strømeffektivitet", new("961cc777-2547-4f9d-8174-7d86181b8a7a")),
        ("Balansert", Guid.Empty),
        ("Best ytelse", new("ded574b5-45a0-4f42-8737-46345c09c238")),
    ];

    [DllImport("powrprof.dll")]
    static extern uint PowerGetUserConfiguredACPowerMode(out Guid mode);

    [DllImport("powrprof.dll")]
    static extern uint PowerSetUserConfiguredACPowerMode(in Guid mode);

    /// <summary>Null hvis denne Windows-versjonen eller strømplanen ikke støtter strømmodus.</summary>
    public static Guid? Get()
    {
        try { return PowerGetUserConfiguredACPowerMode(out var mode) == 0 ? mode : null; }
        catch (EntryPointNotFoundException) { return null; }
    }

    public static bool Set(Guid mode)
    {
        try { return PowerSetUserConfiguredACPowerMode(mode) == 0; }
        catch (EntryPointNotFoundException) { return false; }
    }
}
