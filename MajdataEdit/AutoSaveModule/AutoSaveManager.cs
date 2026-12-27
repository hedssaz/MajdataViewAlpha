/*
  Copyright (c) Moying-moe All rights reserved. Licensed under the MIT license.
  See LICENSE in the project root for license information.
*/

using System.Timers;
using Timer = System.Timers.Timer;

namespace MajdataEdit.AutoSaveModule;

/// <summary>
///     Autosave manager.
///     **Runs as a singleton.**
///     Schedules autosave operations and manages IAutoSave implementations.
/// </summary>
public sealed class AutoSaveManager
{
    public static readonly int LOCAL_AUTOSAVE_MAX_COUNT = 5;
    public static readonly int GLOBAL_AUTOSAVE_MAX_COUNT = 30;

    private readonly List<IAutoSave> autoSavers = new();

    /// <summary>
    ///     Autosave timer, which checks every 60 seconds by default.
    /// </summary>
    private readonly Timer autoSaveTimer = new(1000 * 60);

    /// <summary>
    ///     Whether changes have occurred since the last save.
    /// </summary>
    private bool isFileChanged;

    /// <summary>
    ///     Returns the folder and the maidata text of the chart in the editor. Also called on the timer thread.
    /// </summary>
    internal Func<(string Folder, string Text)> CaptureChart = () => (MainWindow.maidataDir, SimaiProcess.ExportText());

    /// <summary>
    ///     Called when a chart could not be stored anywhere. Not repeated until an autosave has worked again.
    ///     Also called on the timer thread.
    /// </summary>
    internal Action<Exception> ReportFailure = _ => { };

    private bool failureReported;

    private readonly object saveLock = new();

    /// <summary>
    ///     Constructor.
    /// </summary>
    private AutoSaveManager()
    {
        // Local and global autosave providers
        autoSavers.Add(new LocalAutoSave());
        autoSavers.Add(new GlobalAutoSave());

        // Save event
        autoSaveTimer.AutoReset = true;
        autoSaveTimer.Elapsed += autoSaveTimer_Elapsed;
    }

    /// <summary>
    ///     Gets the autosave timer interval.
    /// </summary>
    /// <returns></returns>
    public double GetAutoSaveTimerInterval()
    {
        return autoSaveTimer.Interval;
    }

    /// <summary>
    ///     Sets the autosave timer interval.
    /// </summary>
    /// <param name="interval"></param>
    public void SetAutoSaveTimerInterval(double interval)
    {
        autoSaveTimer.Interval = interval;
    }

    /// <summary>
    ///     Marks the file as changed.
    /// </summary>
    public void SetFileChanged()
    {
        isFileChanged = true;
    }

    /// <summary>
    ///     Handles timer events.
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void autoSaveTimer_Elapsed(object? sender, ElapsedEventArgs e)
    {
        SaveChanges();
    }

    /// <summary>
    ///     Saves now if anything changed, for example before the editor turns to another chart.
    /// </summary>
    internal void SaveChanges()
    {
        // Skip autosave if the file has not changed.
        if (!isFileChanged) return;

        // Mark the changes as saved first, so that typing during the save counts for the next one.
        isFileChanged = false;
        Exception? failure = null;
        try
        {
            // Perform autosave.
            var (folder, text) = CaptureChart();
            var saved = false;
            lock (saveLock)
                foreach (var saver in autoSavers)
                    // The folder of the chart can be write-protected, so each place counts on its own.
                    try { saved |= saver.DoAutoSave(folder, text); }
                    catch (Exception error) when (error is not LocalDirNotOpenYetException) { failure = error; }
            if (saved) failure = null;
        }
        catch
        {
            isFileChanged = true;
            throw;
        }

        if (failure == null)
        {
            failureReported = false;
            return;
        }
        isFileChanged = true;
        if (failureReported) return;
        failureReported = true;
        ReportFailure(failure);
    }

    public void SetAutoSaveEnable(bool enabled)
    {
        if (enabled)
            autoSaveTimer.Start();
        else
            autoSaveTimer.Stop();
    }

    #region Singleton

    private static volatile AutoSaveManager? _instance;
    private static readonly object syncLock = new();

    public static AutoSaveManager Of()
    {
        if (_instance == null)
            lock (syncLock)
            {
                if (_instance == null) _instance = new AutoSaveManager();
            }

        return _instance;
    }

    #endregion
}