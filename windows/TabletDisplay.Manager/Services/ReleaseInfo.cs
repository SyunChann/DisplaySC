using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TabletDisplay.Manager.Services;
internal static class ReleaseInfo
{
    internal static string Current => Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
    internal const string Releases = "https://github.com/SyunChann/DisplaySC/releases/latest";
    internal static async Task<string> LatestAsync()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DisplaySC/" + Current);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.GetAsync("https://api.github.com/repos/SyunChann/DisplaySC/releases/latest");
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var tag = json.RootElement.GetProperty("tag_name").GetString() ?? "";
        if (!Regex.IsMatch(tag, @"^v\d+\.\d+\.\d+$") || !Version.TryParse(tag[1..], out _))
            throw new InvalidOperationException("릴리스 버전 형식이 올바르지 않습니다.");
        return tag[1..];
    }
}
