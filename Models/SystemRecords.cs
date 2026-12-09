namespace BossPcManager.Models;

public sealed record ProcessEntry(int Id, string Name, string Cpu, string Memory, bool CanStop, string Protection);
public sealed record StartupEntry(string Name, string Command, string RegistryName);
public sealed record InstalledApplication(string Name, string Version, string Publisher);
public sealed record NetworkAdapterInfo(string Name, string Status, string Speed, string Addresses);
public sealed record NetworkTestResult(double DownloadMbps, double UploadMbps);