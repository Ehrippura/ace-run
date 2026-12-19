using System;
using System.Diagnostics;
using System.IO;

namespace ace_run.Services;

/// <summary>
/// What "Open File Location" starts: Explorer with the file selected, or the file manager the
/// user configured (<see cref="Models.AppSettings.FileManagerPath"/>) pointed at the folder.
/// </summary>
/// <remarks>
/// The caller tries <see cref="InManager"/> first when <see cref="UsableManager"/> names one,
/// and falls back to <see cref="InExplorer"/> if that fails to start. A configured file manager
/// is a preference, not a requirement: once it has been uninstalled, opening the folder in
/// Explorer beats opening nothing.
/// </remarks>
public static class FileLocation
{
    public const string ExplorerExe = "explorer.exe";

    /// <summary>
    /// The folder holding <paramref name="filePath"/>, or null when there is no such folder on
    /// disk to open.
    /// </summary>
    /// <param name="directoryExists">Existence test, injected for the tests.</param>
    public static string? FolderOf(string? filePath, Func<string, bool> directoryExists)
    {
        var folder = PickerStart.DirectoryOf(filePath);
        return folder is not null && directoryExists(folder) ? folder : null;
    }

    /// <summary>
    /// The configured file manager, or null to use Explorer: nothing configured, a relative
    /// path, or a file that is no longer there.
    /// </summary>
    /// <remarks>
    /// Relative paths are refused rather than resolved, for the reason
    /// <see cref="PickerStart.FirstExisting"/> gives: <see cref="File.Exists(string)"/> would
    /// resolve one against whatever directory the app happened to be started from. The picker
    /// only ever stores a full path, so this guards a hand-edited config.json.
    /// </remarks>
    /// <param name="fileExists">Existence test, injected for the tests.</param>
    public static string? UsableManager(string? configured, Func<string, bool> fileExists)
    {
        if (string.IsNullOrWhiteSpace(configured)) return null;

        var path = configured.Trim();
        if (!IsFullyQualified(path)) return null;

        return fileExists(path) ? path : null;
    }

    /// <summary>
    /// Explorer, opened on <paramref name="filePath"/>'s folder with the file selected.
    /// </summary>
    public static ProcessStartInfo InExplorer(string filePath) => new()
    {
        FileName = ExplorerExe,
        Arguments = $"/select,\"{filePath}\"",
        UseShellExecute = true
    };

    /// <summary>
    /// <paramref name="manager"/> with <paramref name="folder"/> as its only argument.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="ProcessStartInfo.ArgumentList"/>, not a hand-quoted
    /// <see cref="ProcessStartInfo.Arguments"/>. A drive root is the case that breaks naive
    /// quoting: <c>"C:\"</c> reads as <c>C:"</c> to the standard argument parser, because the
    /// backslash escapes the closing quote. ArgumentList quotes only when the value contains
    /// whitespace, which a drive root never does, so it goes out bare as <c>C:\</c> — which
    /// every parser reads the same way, including the non-MSVC ones some file managers use.
    /// </para>
    /// <para>
    /// ShellExecute rather than CreateProcess so a file manager whose manifest asks for
    /// elevation gets a UAC prompt instead of failing. ArgumentList is honoured on that path
    /// too: measured, a child started this way received <c>C:\</c> and
    /// <c>C:\Program Files\Some App</c> as single, intact arguments.
    /// </para>
    /// </remarks>
    public static ProcessStartInfo InManager(string manager, string folder)
    {
        var psi = new ProcessStartInfo
        {
            FileName = manager,
            UseShellExecute = true
        };
        psi.ArgumentList.Add(folder);
        return psi;
    }

    private static bool IsFullyQualified(string path)
    {
        try
        {
            return Path.IsPathFullyQualified(path);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
