using System.Reflection;

namespace MajdataEdit;

internal static partial class SimaiProcess
{
    // Serialize replaces these lists, it does not change them.
    private static readonly FieldInfo[] ChartFields = typeof(SimaiProcess).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
        .Where(field => field.Name == nameof(parsedText) || field.IsPublic && (field.FieldType == typeof(double?) ||
            field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(List<>))).ToArray();

    /// <summary>What Serialize last read, to put it back after a trial with another text.</summary>
    internal static object?[] CaptureChart() => ChartFields.Select(field => field.GetValue(null)).ToArray();

    internal static void RestoreChart(object?[] chart)
    {
        for (var index = 0; index < chart.Length; index++) ChartFields[index].SetValue(null, chart[index]);
    }
}
