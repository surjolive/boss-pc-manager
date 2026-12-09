using System.Diagnostics;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using BossPcManager.Models;

namespace BossPcManager.Services;

public sealed class NetworkService
{
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(25) };

    public async Task<string> PingAsync(string host, CancellationToken cancellationToken = default)
    {
        host = host.Trim();
        if (host.Length is 0 or > 253 || host.Any(char.IsWhiteSpace))
            throw new ArgumentException("Enter a valid host name or IP address.", nameof(host));
        using var ping = new Ping();
        var reply = await ping.SendPingAsync(host, 4000);
        return reply.Status == IPStatus.Success ? $"Reply from {reply.Address}: {reply.RoundtripTime} ms" : $"Ping result: {reply.Status}";
    }

    public async Task<NetworkTestResult> RunSpeedTestAsync(CancellationToken cancellationToken = default)
    {
        const int downloadBytes = 8 * 1024 * 1024;
        const int uploadBytes = 2 * 1024 * 1024;
        var downloadUri = new Uri($"https://speed.cloudflare.com/__down?bytes={downloadBytes}");
        using var downloadResponse = await HttpClient.GetAsync(downloadUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        downloadResponse.EnsureSuccessStatusCode();
        await using var downloadStream = await downloadResponse.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[64 * 1024];
        long downloaded = 0;
        var timer = Stopwatch.StartNew();
        int read;
        while ((read = await downloadStream.ReadAsync(buffer, cancellationToken)) > 0)
            downloaded += read;
        timer.Stop();
        var downloadMbps = downloaded * 8d / Math.Max(timer.Elapsed.TotalSeconds, 0.001) / 1_000_000;

        using var content = new ByteArrayContent(new byte[uploadBytes]);
        timer.Restart();
        using var uploadResponse = await HttpClient.PostAsync("https://speed.cloudflare.com/__up", content, cancellationToken);
        uploadResponse.EnsureSuccessStatusCode();
        timer.Stop();
        var uploadMbps = uploadBytes * 8d / Math.Max(timer.Elapsed.TotalSeconds, 0.001) / 1_000_000;
        return new NetworkTestResult(downloadMbps, uploadMbps);
    }

    public IReadOnlyList<NetworkAdapterInfo> GetAdapters() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(adapter => adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .Select(adapter =>
        {
            var addresses = adapter.GetIPProperties().UnicastAddresses
                .Where(address => address.Address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)
                .Select(address => address.Address.ToString());
            return new NetworkAdapterInfo(adapter.Name, adapter.OperationalStatus.ToString(),
                adapter.Speed > 0 ? $"{adapter.Speed / 1_000_000d:0} Mbps" : "Unavailable", string.Join(", ", addresses));
        })
        .ToArray();

    public async Task<string> FlushDnsAsync(CancellationToken cancellationToken = default)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("ipconfig.exe")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        process.StartInfo.ArgumentList.Add("/flushdns");
        process.Start();
        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        var output = await stdout;
        var error = await stderr;
        if (process.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? output : error);
        return output.Trim();
    }
}