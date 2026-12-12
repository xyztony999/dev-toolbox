using Avalonia.Platform.Storage;

namespace DevToolbox.App.Services;

/// <summary>
/// 文件/目录选择（D4 §0 A-5）：Avalonia TopLevel.StorageProvider 取代
/// Windows.Storage.Pickers。调用方传窗口以获取 TopLevel。
/// </summary>
public static class FilePickerService
{
    /// <summary>原生文件夹选择器（单选）。</summary>
    public static async Task<string?> PickFolderAsync(Avalonia.Controls.Window owner)
    {
        var provider = owner.StorageProvider;
        var folders = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择项目文件夹",
            AllowMultiple = false,
        });
        foreach (var folder in folders)
        {
            return folder.TryGetLocalPath();
        }
        return null;
    }

    /// <summary>保存文件（快照落盘 / 公钥导出）。choiceExtensions: 显示名 → 扩展名列表。</summary>
    public static async Task<string?> SaveFileAsync(
        Avalonia.Controls.Window owner,
        string suggestedName,
        IReadOnlyDictionary<string, IReadOnlyList<string>> choiceExtensions)
    {
        var provider = owner.StorageProvider;
        var options = new FilePickerSaveOptions
        {
            Title = "保存文件",
            SuggestedFileName = suggestedName,
            ShowOverwritePrompt = true,
        };
        var choices = new List<Avalonia.Platform.Storage.FilePickerFileType>();
        foreach (var (name, exts) in choiceExtensions)
        {
            choices.Add(new FilePickerFileType(name) { Patterns = exts.ToList() });
        }
        options.FileTypeChoices = choices;
        var file = await provider.SaveFilePickerAsync(options);
        return file?.TryGetLocalPath();
    }

    /// <summary>打开文件（快照导入读 payload）。</summary>
    public static async Task<string?> OpenFileAsync(
        Avalonia.Controls.Window owner,
        string title,
        IReadOnlyList<string> extensions)
    {
        var provider = owner.StorageProvider;
        var options = new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
        };
        options.FileTypeFilter = new List<Avalonia.Platform.Storage.FilePickerFileType>
        {
            new FilePickerFileType(title) { Patterns = extensions.ToList() },
        };
        var files = await provider.OpenFilePickerAsync(options);
        foreach (var file in files)
        {
            return file.TryGetLocalPath();
        }
        return null;
    }

    /// <summary>读文本文件全文（快照导入读 payload）；取消/失败返回 null。</summary>
    public static async Task<string?> OpenTextFileAsync(Avalonia.Controls.Window owner, string extension)
    {
        var path = await OpenFileAsync(owner, "选择快照文件", new[] { extension });
        if (path is null)
        {
            return null;
        }
        return await File.ReadAllTextAsync(path);
    }
}
