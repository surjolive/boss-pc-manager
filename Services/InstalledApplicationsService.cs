using System.IO;
using Microsoft.Win32;
using BossPcManager.Models;

namespace BossPcManager.Services;

public sealed class InstalledApplicationsService
{
    private const string UninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public IReadOnlyList<InstalledApplication> GetApplications()
    {
        var applications = new Dictionary<string, InstalledApplication>(StringComparer.OrdinalIgnoreCase);
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive.Name == Registry.CurrentUser.Name
                        ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, view);
                    using var uninstallKey = baseKey.OpenSubKey(UninstallPath);
                    if (uninstallKey is null)
                        continue;
                    foreach (var subkeyName in uninstallKey.GetSubKeyNames())
                    {
                        using var entry = uninstallKey.OpenSubKey(subkeyName);
                        var name = entry?.GetValue("DisplayName")?.ToString();
                        if (string.IsNullOrWhiteSpace(name) || entry?.GetValue("SystemComponent")?.ToString() == "1")
                            continue;
                        applications.TryAdd(name, new InstalledApplication(
                            name,
                            entry?.GetValue("DisplayVersion")?.ToString() ?? "",
                            entry?.GetValue("Publisher")?.ToString() ?? ""));
                    }
                }
                catch (Exception exception) when (exception is System.Security.SecurityException or IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        return applications.Values.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}