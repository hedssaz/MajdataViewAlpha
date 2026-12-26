/*
  Copyright (c) Moying-moe All rights reserved. Licensed under the MIT license.
  See LICENSE in the project root for license information.
*/

using System.IO;
using MajdataCore;

namespace MajdataEdit.AutoSaveModule;

/// <summary>
///     Abnormal-termination detector.
///     Runs as a singleton for the lifetime of Edit.
/// </summary>
public sealed class SafeTerminationDetector
{
    // Beside the autosaves of this run: the session folder is removed once its processes are gone.
    private readonly string folder = Path.GetFullPath(new GlobalAutoSaveContext().GetSavePath());
    private const string RecordName = "PROGRAM_RUNNING";
    private string RecordPath => Path.Combine(folder, RecordName);

    private SafeTerminationDetector()
    {
    }

    /// <summary>
    ///     Finds runs that ended without closing, and forgets them.
    /// </summary>
    /// <returns>The chart folder of the latest one, or null if every run closed normally.</returns>
    public string? TakeCrashedChart()
    {
        var root = AlphaSession.Current == null ? folder : Path.GetDirectoryName(folder)!;
        if (!Directory.Exists(root)) return null;
        var running = AlphaSession.List().Where(session => AlphaSession.IsProcess(session.EditPid, session.EditStart))
            .Select(session => session.Id).ToHashSet();
        var records = Directory.GetDirectories(root).Append(root)
            .Where(run => !running.Contains(Path.GetFileName(run)))
            .Select(run => Path.Combine(run, RecordName)).Where(File.Exists)
            .OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
        if (records.Length == 0) return null;
        var chart = File.ReadAllText(records[0]).Trim();
        foreach (var record in records) File.Delete(record);
        return chart;
    }

    public void ChangePath(string path)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(RecordPath, path);
    }

    /// <summary>
    ///     Call this function when exiting the application.
    /// </summary>
    public void RecordProgramClose()
    {
        if (Directory.Exists(folder)) File.Delete(RecordPath);
    }

    #region Singleton

    private static readonly SafeTerminationDetector _instance = new();

    public static SafeTerminationDetector Of()
    {
        return _instance;
    }

    #endregion
}