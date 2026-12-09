using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using BossPcManager.Models;

namespace BossPcManager.Services;

public sealed class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private readonly string _backupPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BossPcManager", "startup-backup.json");

    public IReadOnlyList<StartupEntry> GetCurrentUserEntries()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        if (key is null)
            return [];
        return key.GetValueNames()
            .Select(name => new StartupEntry(name, key.GetValue(name)?.ToString() ?? string.Empty, name))
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public void Disable(StartupEntry entry)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
            ?? throw new InvalidOperationException("The current-user startup key is unavailable.");
        var command = key.GetValue(entry.RegistryName)?.ToString();
        if (command is null)
            throw new InvalidOperationException("This startup entry has changed or is already disabled.");

        var backups = ReadBackups();
        backups[entry.RegistryName] = command;
        Directory.CreateDirectory(Path.GetDirectoryName(_backupPath)!);
        File.WriteAllText(_backupPath, JsonSerializer.Serialize(backups));
        key.DeleteValue(entry.RegistryName, throwOnMissingValue: true);
    }

    public int RestoreDisabledEntries()
    {
        var backups = ReadBackups();
        if (backups.Count == 0)
            return 0;

        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
            ?? throw new InvalidOperationException("The current-user startup key is unavailable.");
        var restored = 0;
        foreach (var (name, command) in backups)
        {
            if (key.GetValue(name) is null)
            {
                key.SetValue(name, command, RegistryValueKind.String);
                restored++;
            }
        }
        File.Delete(_backupPath);
        return restored;
    }

    private Dictionary<string, string> ReadBackups()
    {
        if (!File.Exists(_backupPath))
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_backupPath))
                   ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }
}