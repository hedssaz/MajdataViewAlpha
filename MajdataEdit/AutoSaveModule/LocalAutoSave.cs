/*
  Copyright (c) Moying-moe All rights reserved. Licensed under the MIT license.
  See LICENSE in the project root for license information.
*/

namespace MajdataEdit.AutoSaveModule;

/// <summary>
///     Local autosave.
///     Stores autosave files in the current chart directory.
/// </summary>
public class LocalAutoSave : IAutoSave
{
    private readonly IAutoSaveIndexManager indexManager = new AutoSaveIndexManager();

    public LocalAutoSave()
    {
        indexManager.SetMaxAutoSaveCount(AutoSaveManager.LOCAL_AUTOSAVE_MAX_COUNT);
    }


    public bool DoAutoSave(string folder, string text)
    {
        // Before local autosave, always update the current directory to the chart's folder.
        indexManager.ChangePath(LocalAutoSaveContext.GetSavePath(folder));

        var newSaveFilePath = indexManager.GetNewAutoSaveFileName(folder);

        System.IO.File.WriteAllText(newSaveFilePath, text);

        indexManager.RefreshIndex();

        return true;
    }
}