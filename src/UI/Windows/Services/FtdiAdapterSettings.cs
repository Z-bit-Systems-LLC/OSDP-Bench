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
    /// Gets the latency timer of the FTDI adapter on a port.
    /// </summary>
    /// <param name="portName">The name of the serial port, such as COM3.</param>
    /// <returns>
    /// The timer in milliseconds, or null when the port is not on an FTDI adapter that is plugged
    /// in, or its settings cannot be read.
    /// </returns>
    public static int? FindLatencyTimer(string portName)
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

                return parameters.GetValue("LatencyTimer") is int latencyTimer ? latencyTimer : null;
            }
        }
        catch (Exception exception) when (exception is SecurityException or UnauthorizedAccessException
                                              or IOException)
        {
            // A key that cannot be read leaves the setting unknown, which the report shows as a blank.
        }

        return null;
    }
}
