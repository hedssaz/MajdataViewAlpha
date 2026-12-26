/*
  Copyright (c) Moying-moe All rights reserved. Licensed under the MIT license.
  See LICENSE in the project root for license information.
*/

using System.IO;
using MajdataCore;
using Newtonsoft.Json;

namespace MajdataEdit.AutoSaveModule;

public class AutoSaveRecoverer : IAutoSaveRecoverer
{
    private readonly IAutoSaveContext globalContext = new GlobalAutoSaveContext();
    private readonly IAutoSaveContext localContext = new LocalAutoSaveContext();

    public List<AutoSaveIndex.FileInfo> GetLocalAutoSaves()
    {
        try
        {
            var files = Collect(localContext.GetSavePath(), AutoSaveManager.LOCAL_AUTOSAVE_MAX_COUNT);
            // The chart folder may have been moved or copied since.
            foreach (var file in files) file.RawPath = MainWindow.maidataDir;
            return files;
        }
        catch (LocalDirNotOpenYetException)
        {
            return new List<AutoSaveIndex.FileInfo>();
        }
    }

    public List<AutoSaveIndex.FileInfo> GetGlobalAutoSaves()
    {
        return Collect(globalContext.GetSavePath(), AutoSaveManager.GLOBAL_AUTOSAVE_MAX_COUNT);
    }

    // Every session saves into a folder of its own, so what a crashed one left behind is beside the
    // folder of this session. Sessions that still run keep their autosaves to themselves.
    private static List<AutoSaveIndex.FileInfo> Collect(string ownFolder, int maxCount)
    {
        var result = new List<AutoSaveIndex.FileInfo>();
        var current = AlphaSession.Current;
        var root = current == null ? ownFolder : Path.GetDirectoryName(ownFolder)!;
        if (!Directory.Exists(root)) return result;

        var running = AlphaSession.List()
            .Where(session => session.Id != current?.Id && AlphaSession.IsProcess(session.EditPid, session.EditStart))
            .Select(session => session.Id).ToHashSet();
        foreach (var folder in Directory.GetDirectories(root).Append(root))
        {
            var indexPath = Path.Combine(folder, ".index.json");
            if (running.Contains(Path.GetFileName(folder)) || !File.Exists(indexPath)) continue;
            AutoSaveIndex? index;
            try { index = JsonConvert.DeserializeObject<AutoSaveIndex>(File.ReadAllText(indexPath)); }
            // A crash can interrupt the writing of an index.
            catch (JsonException) { continue; }
            foreach (var file in index?.FilesInfo ?? new List<AutoSaveIndex.FileInfo>())
            {
                file.FileName = Path.Combine(folder, Path.GetFileName(file.FileName!));
                if (File.Exists(file.FileName)) result.Add(file);
            }
        }
        return result.OrderByDescending(file => file.SavedTime).Take(maxCount).ToList();
    }

    public List<AutoSaveIndex.FileInfo> GetAllAutoSaves()
    {
        var result = new List<AutoSaveIndex.FileInfo>();

        result.AddRange(GetLocalAutoSaves());
        result.AddRange(GetGlobalAutoSaves());

        return result;
    }

    public FumenInfos GetFumenInfos(string path)
    {
        return FumenInfos.FromFile(path);
    }

    public bool RecoverFile(AutoSaveIndex.FileInfo recoveredFileInfo)
    {
        // Original maidata path
        var rawMaidataPath = recoveredFileInfo.RawPath + "/maidata.txt";
        // Backup path for the original maidata before recovery
        var backupMaidataPath = recoveredFileInfo.RawPath + "/maidata.before_recovery.txt";
        // Autosaved maidata path
        var autosaveMaidataPath = recoveredFileInfo.FileName;

        try
        {
            // Back up maidata before recovery, replacing the previous backup.
            File.Copy(rawMaidataPath, backupMaidataPath, true);
            // Restore the autosaved maidata to its original directory.
            File.Copy(autosaveMaidataPath!, rawMaidataPath, true);
        }
        catch
        {
            return false;
        }

        return true;
    }
}