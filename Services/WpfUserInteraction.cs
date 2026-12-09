using System.Windows;
using Microsoft.Win32;
using BossPcManager.Models;
using MessageBox = System.Windows.MessageBox;

namespace BossPcManager.Services;

public sealed class WpfUserInteraction : IUserInteraction
{
    public bool Confirm(string title, string message) =>
        MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    public void Notify(string title, string message) =>
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title, Multiselect = false };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public string? PickSaveFile(string title, string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = suggestedFileName,
            DefaultExt = ".json",
            AddExtension = true,
            Filter = "JSON system report (*.json)|*.json",
            OverwritePrompt = true
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}