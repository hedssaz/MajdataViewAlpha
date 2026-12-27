/*
  Copyright (c) Moying-moe All rights reserved. Licensed under the MIT license.
  See LICENSE in the project root for license information.
*/

namespace MajdataEdit.AutoSaveModule;

/// <summary>
///     Global autosave.
///     Stores autosave files in the Majdata root directory.
/// </summary>
public class GlobalAutoSave : IAutoSave
{
    private readonly IAutoSaveIndexManager indexManager = new AutoSaveIndexManager();
    // The working directory can change later.
    private readonly string savePath = new GlobalAutoSaveContext().GetSavePath();

    public GlobalAutoSave()
    {
        indexManager.SetMaxAutoSaveCount(AutoSaveManager.GLOBAL_AUTOSAVE_MAX_COUNT);
    }


    public bool DoAutoSave(string folder, string text)
    {
        indexManager.ChangePath(savePath);

        var newSaveFilePath = indexManager.GetNewAutoSaveFileName(folder);

        System.IO.File.WriteAllText(newSaveFilePath, text);

        indexManager.RefreshIndex();

        return true;
    }
}