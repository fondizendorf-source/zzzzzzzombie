using UnityEngine;

/// <summary>
/// Режим LAN-кооператива. Client — только в WebGL-сборке с define LAN_CLIENT.
/// HostActive включается во время работы хоста в Windows-сборке.
/// </summary>
public static class LanMode
{
#if LAN_CLIENT
    public const bool Client = true;
#else
    public const bool Client = false;
#endif

    public static bool HostActive { get; private set; }

    public static bool Active => Client || HostActive;

    internal static void SetHostActive(bool active)
    {
        HostActive = active;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        HostActive = false;
    }
}
