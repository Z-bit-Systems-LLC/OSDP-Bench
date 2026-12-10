using System;
using System.Reflection;
using OSDP.Net.LineQuality;

namespace OSDPBench.Core.Tests.Helpers;

/// <summary>
/// Builds a <see cref="LineQualityReport"/> for tests.
/// </summary>
/// <remarks>
/// Every constructor and mutator on the results tree is internal to OSDP.Net, because nothing
/// outside the library has any business inventing measurements. A report that exercises every
/// section the written report can have is assembled here by reflection instead, as the UI tests do.
/// </remarks>
internal static class LineQualityReportBuilder
{
    private const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>
    /// Builds a report with a clean rate, a rate the responder could not do, a marginal rate and a
    /// rate whose transition failed.
    /// </summary>
    public static LineQualityReport CreateSampleReport()
    {
        var report = Construct<LineQualityReport>(TestProfile.Screening, "COM3", (byte)0x7F);

        var passing = AddBaudRate(report, 9600);
        foreach (var pattern in new[] { TestPattern.AllZeros, TestPattern.AlternatingA, TestPattern.Sequential })
        {
            AddCombination(passing, pattern, 48, sent: 10, received: 10, timeouts: 0);
        }

        var skipped = AddBaudRate(report, 19200);
        SetInternalProperty(skipped, "SkipReason", "The responder does not support this rate.");

        var marginal = AddBaudRate(report, 115200);
        AddCombination(marginal, TestPattern.WalkingOne, 128, sent: 160, received: 159, timeouts: 1);

        var failing = AddBaudRate(report, 230400);
        SetInternalProperty(failing, "FailureReason", "The responder did not acknowledge the rate change.");

        SetInternalProperty(report, "CompletedUtc", report.StartedUtc.AddSeconds(95));
        return report;
    }

    private static void AddCombination(BaudRateResult result, TestPattern pattern, int length, int sent,
        int received, int timeouts)
    {
        var combination = (CombinationResult)Invoke(result, "AddCombination", pattern, length);
        SetInternalProperty(combination, "PacketsSent", sent);
        SetInternalProperty(combination, "PacketsReceived", received);
        SetInternalProperty(combination, "Timeouts", timeouts);
        Invoke(combination, "RecordResponseTime", 31.0);
        Invoke(combination, "RecordResponseTime", 42.0);
    }

    private static BaudRateResult AddBaudRate(LineQualityReport report, int baudRate) =>
        (BaudRateResult)Invoke(report, "AddBaudRate", baudRate);

    private static T Construct<T>(params object[] arguments) =>
        (T)Activator.CreateInstance(typeof(T), Internal, null, arguments, null)!;

    private static object Invoke(object target, string methodName, params object[] arguments) =>
        target.GetType().GetMethod(methodName, Internal)!.Invoke(target, arguments)!;

    private static void SetInternalProperty(object target, string propertyName, object value) =>
        target.GetType().GetProperty(propertyName)!.SetValue(target, value);
}
