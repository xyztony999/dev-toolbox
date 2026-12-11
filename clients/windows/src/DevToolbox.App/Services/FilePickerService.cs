using Windows.Storage;
using Windows.Storage.Pickers;

namespace DevToolbox.App.Services;

/// <summary>
/// 文件/目录选择（D4 §0：Windows.Storage.Pickers 取代 app.pickFolder——该桥接已退役）。
/// 非打包应用必须挂窗口 HWND。
/// </summary>
public static class FilePickerService
{
    private static nint WindowHandle
        => WinRT.Interop.WindowNative.GetWindowHandle(App.Current?.MainWindow ?? throw new InvalidOperationException("主窗口未就绪。"));

    private static void Initialize(object picker)
    {
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WindowHandle);
    }

    /// <summary>原生文件夹选择器（单选）。</summary>
    public static async Task<string?> PickFolderAsync()
    {
        var picker = new FolderPicker();
        Initialize(picker);
        picker.FileTypeFilter.Add("*");
        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    /// <summary>保存文件（快照落盘 / 公钥导出）。</summary>
    public static async Task<string?> SaveFileAsync(string suggestedName, IReadOnlyDictionary<string, IReadOnlyList<string>> choiceExtensions)
    {
        var picker = new FileSavePicker();
        Initialize(picker);
        picker.SuggestedFileName = suggestedName;
        foreach (var (name, exts) in choiceExtensions)
        {
            picker.FileTypeChoices.Add(name, new List<string>(exts));
        }
        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    /// <summary>打开文件（快照导入）。</summary>
    public static async Task<string?> OpenTextFileAsync(params string[] extensions)
    {
        var picker = new FileOpenPicker();
        Initialize(picker);
        foreach (var ext in extensions)
        {
            picker.FileTypeFilter.Add(ext);
        }
        var file = await picker.PickSingleFileAsync();
        if (file is null)
        {
            return null;
        }
        return await FileIO.ReadTextAsync(file);
    }
}
