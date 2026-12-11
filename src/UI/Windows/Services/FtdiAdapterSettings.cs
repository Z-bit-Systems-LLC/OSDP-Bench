using System.Globalization;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace OSDPBench.Windows.Services;

/// <summary>
/// Reads the settings the FTDI virtual COM port driver keeps for each adapter.
/// </summary>
/// <remarks>
/// The driver keeps each port's settings under the device's Device Parameters key, which is where
/// the Advanced port settings in Device Manager write them, and reading them needs no elevation.
/// Only the adapters the driver is running now are considered. The registry keeps the entries of
/// adapters that have been unplugged, and one of those can still name a port that belongs to
/// another device today.
/// </remarks>
internal static class FtdiAdapterSettings
{
    /// <summary>The latency timer FTDI adapters ship with, in milliseconds.</summary>
    public const int DefaultLatencyTimerMs = 16;

    /// <summary>Lists the device instances the FTDI port driver is running.</summary>
    private const string RunningPortsKey = @"SYSTEM\CurrentControlSet\Services\FTSER2K\Enum";

    private const string DeviceParametersKey = @"SYSTEM\CurrentControlSet\Enum\{0}\Device Parameters";

    /// <summary>
    /// Finds the FTDI adapter on a port.
    /// </summary>
    /// <param name="portName">The name of the serial port, such as COM3.</param>
    /// <returns>
    /// The adapter, or null when the port is not on an FTDI adapter that is plugged in, or its
    /// settings cannot be read.
    /// </returns>
    public static FtdiAdapter? FindAdapter(string portName)
    {
        try
        {
            using var runningPorts = Registry.LocalMachine.OpenSubKey(RunningPortsKey);
            if (runningPorts?.GetValue("Count") is not int count) return null;

            for (int index = 0; index < count; index++)
            {
                if (runningPorts.GetValue(index.ToString(CultureInfo.InvariantCulture)) is not string instanceId)
                {
                    continue;
                }

                using var parameters = Registry.LocalMachine.OpenSubKey(
                    string.Format(CultureInfo.InvariantCulture, DeviceParametersKey, instanceId));
                if (parameters?.GetValue("PortName") is not string name ||
                    !string.Equals(name, portName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                return new FtdiAdapter(instanceId,
                    parameters.GetValue("LatencyTimer") is int latencyTimer ? latencyTimer : null);
            }
        }
        catch (Exception exception) when (exception is SecurityException or UnauthorizedAccessException
                                              or IOException)
        {
            // A key that cannot be read leaves the adapter unknown, which the page and the report
            // treat like any other adapter the application can't identify.
        }

        return null;
    }
}

/// <summary>
/// An FTDI adapter the virtual COM port driver is running.
/// </summary>
/// <param name="InstanceId">
/// The device instance ID, such as <c>FTDIBUS\VID_0403+PID_6001+A1B2C3D4A\0000</c>.
/// </param>
/// <param name="LatencyTimerMs">
/// The latency timer the driver applies when the port opens, or null when none is set.
/// </param>
internal sealed record FtdiAdapter(string InstanceId, int? LatencyTimerMs)
{
    /// <summary>
    /// Gets whether the driver settings have the latency timer below the adapter's default.
    /// </summary>
    public bool IsLatencyTimerLowered => LatencyTimerMs < FtdiAdapterSettings.DefaultLatencyTimerMs;

    /// <summary>
    /// Gets the serial numbers D2XX may list the adapter under, most likely first, or none when the
    /// adapter has no serial number.
    /// </summary>
    /// <remarks>
    /// The instance ID carries the adapter's serial number with a letter for the channel after it.
    /// D2XX lists an adapter with several channels with that letter, one entry per channel, and an
    /// adapter with one channel without it. An adapter whose EEPROM has no serial number gets an
    /// instance ID made from where it is plugged in instead, which D2XX has no name for.
    /// </remarks>
    public IReadOnlyList<string> SerialNumberCandidates
    {
        get
        {
            // FTDIBUS\VID_0403+PID_6001+A1B2C3D4A\0000
            string[] path = InstanceId.Split('\\');
            if (path.Length < 2) return [];

            string[] parts = path[1].Split('+', 3);
            if (parts.Length < 3) return [];

            string serialNumber = parts[2];
            if (serialNumber.Length < 2 || serialNumber.Contains('&')) return [];

            return [serialNumber[..^1], serialNumber];
        }
    }
}
