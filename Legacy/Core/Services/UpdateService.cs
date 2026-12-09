using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace ServSic.Core.Services;

public static class UpdateService
{
    private static readonly HttpClient HttpClient = new HttpClient();
    public const string Repository = "CompuserveAutomacao/Servsic-PV";
    public const string LegacyTagPrefix = "legacy-v";
    public const string LegacyAssetName = "servsicpv_legacy_update.zip";

    public static string ObterVersaoAtual()
    {
        var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        var version = assembly.GetName().Version;
        if (version != null)
            return $"{version.Major}.{version.Minor}.{version.Build}";
        return "1.0.0";
    }

    public static async Task<UpdateInfo?> CheckForUpdatesAsync()
    {
        try
        {
            string url = $"https://api.github.com/repos/{Repository}/releases?per_page=20";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("User-Agent", "ServsicPV-Legacy");

            var response = await HttpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                return null;

            var releases = await response.Content.ReadFromJsonAsync<List<GitHubRelease>>();
            var release = releases?.FirstOrDefault(r =>
                !string.IsNullOrWhiteSpace(r.TagName) &&
                r.TagName.StartsWith(LegacyTagPrefix, StringComparison.OrdinalIgnoreCase));

            if (release == null)
                return null;

            string remoteVersionStr = release.TagName.Substring(LegacyTagPrefix.Length).Trim();
            if (!Version.TryParse(remoteVersionStr, out Version? remoteVersion))
                return null;

            string localVersionStr = ObterVersaoAtual();
            if (!Version.TryParse(localVersionStr, out Version? localVersion))
                localVersion = new Version(1, 0, 0);

            if (remoteVersion > localVersion)
            {
                var zipAsset = release.Assets.FirstOrDefault(a =>
                    a.Name.Equals(LegacyAssetName, StringComparison.OrdinalIgnoreCase))
                    ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));

                if (zipAsset != null)
                {
                    return new UpdateInfo
                    {
                        CurrentVersion = $"v{localVersionStr}",
                        NewVersion = $"v{remoteVersionStr}",
                        Changelog = string.IsNullOrWhiteSpace(release.Body)
                            ? "Melhorias gerais e correções de estabilidade."
                            : release.Body.Trim(),
                        DownloadUrl = zipAsset.BrowserDownloadUrl,
                        ReleaseUrl = release.HtmlUrl
                    };
                }
            }
        }
        catch
        {
            // Silencia falhas de rede para não impedir a operação do PDV
        }

        return null;
    }

    public static async Task ExecuteUpdateAsync(
        string downloadUrl,
        Action<double>? progressCallback = null,
        Action<string>? statusCallback = null)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "ServsicPVLegacyUpdate");
        if (!Directory.Exists(tempDir))
            Directory.CreateDirectory(tempDir);

        string zipPath = Path.Combine(tempDir, LegacyAssetName);
        if (File.Exists(zipPath))
            File.Delete(zipPath);

        statusCallback?.Invoke("Conectando ao servidor de atualização...");

        using (var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl))
        {
            request.Headers.Add("User-Agent", "ServsicPV-Legacy");
            using var response = await HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            long? totalBytes = response.Content.Headers.ContentLength;

            using var contentStream = await response.Content.ReadAsStreamAsync();
            using var fileStream = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);
            var buffer = new byte[8192];
            long totalReadBytes = 0;
            int readBytes;

            while ((readBytes = await contentStream.ReadAsync(buffer, 0, buffer.Length)) > 0)
            {
                await fileStream.WriteAsync(buffer, 0, readBytes);
                totalReadBytes += readBytes;

                if (totalBytes.HasValue && totalBytes.Value > 0)
                {
                    double progress = (double)totalReadBytes / totalBytes.Value * 100;
                    progressCallback?.Invoke(progress);
                    statusCallback?.Invoke($"Baixando atualização... ({(int)progress}%)");
                }
            }
        }

        statusCallback?.Invoke("Download concluído! Reiniciando o SERVSIC PV Legacy...");
        progressCallback?.Invoke(100);
        await Task.Delay(1500);

        string currentDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        string batPath = Path.Combine(tempDir, "atualizar_legacy.bat");
        if (File.Exists(batPath))
            File.Delete(batPath);

        string appExeName = Path.GetFileName(Assembly.GetEntryAssembly()?.Location ?? "ServsicPV.Legacy.exe");

        string batContent = $@"@echo off
title Atualizando SERVSIC PV Legacy...
timeout /t 2 /nobreak >nul
taskkill /f /im {appExeName} >nul 2>&1

if exist ""{currentDir}\Servcom.dll"" (
    copy /y ""{currentDir}\Servcom.dll"" ""{tempDir}\Servcom.dll.bak"" >nul 2>&1
)

tar -xf ""{zipPath}"" -C ""{currentDir}"" --exclude=""Servcom.dll"" >nul 2>&1
if errorlevel 1 (
    powershell -NoProfile -Command ""Expand-Archive -Path '{zipPath}' -DestinationPath '{currentDir}' -Force""
)

if exist ""{tempDir}\Servcom.dll.bak"" (
    copy /y ""{tempDir}\Servcom.dll.bak"" ""{currentDir}\Servcom.dll"" >nul 2>&1
    del /q ""{tempDir}\Servcom.dll.bak"" >nul 2>&1
)

timeout /t 1 /nobreak >nul
start """" /d ""{currentDir}"" ""{appExeName}""
del /q ""{zipPath}"" >nul 2>&1
(goto) 2>nul & del ""%~f0""
";

        File.WriteAllText(batPath, batContent);

        Process.Start(new ProcessStartInfo
        {
            FileName = batPath,
            UseShellExecute = true,
            CreateNoWindow = false,
            WorkingDirectory = tempDir
        });

        Environment.Exit(0);
    }
}

public class UpdateInfo
{
    public string CurrentVersion { get; set; } = "";
    public string NewVersion { get; set; } = "";
    public string Changelog { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    public string ReleaseUrl { get; set; } = "";
}

public class GitHubRelease
{
    [JsonPropertyName("tag_name")]
    public string TagName { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("body")]
    public string Body { get; set; } = "";

    [JsonPropertyName("html_url")]
    public string HtmlUrl { get; set; } = "";

    [JsonPropertyName("assets")]
    public List<GitHubAsset> Assets { get; set; } = new();
}

public class GitHubAsset
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("browser_download_url")]
    public string BrowserDownloadUrl { get; set; } = "";
}
