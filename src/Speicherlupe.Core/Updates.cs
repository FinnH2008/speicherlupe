using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Speicherlupe.Core;

public sealed record Offer(Version Version, Uri Url, string Sha256, long Size)
{
    /// <summary>Liest die Antwort von GitHub. Ohne Prüfsumme wird nichts angenommen.</summary>
    public static Offer? Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        var release = document.RootElement;
        if (release.ValueKind != JsonValueKind.Object
            || !release.TryGetProperty("tag_name", out var tag)
            || !Regex.IsMatch(tag.GetString() ?? "", @"^v\d+\.\d+\.\d+$")
            || !release.TryGetProperty("assets", out var assets)) return null;
        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            if (!Regex.IsMatch(name, @"^Speicherlupe-Setup-[\d.]+\.exe$")) continue;
            var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
            var match = Regex.Match(digest, "^sha256:([0-9a-f]{64})$");
            if (!match.Success || !Uri.TryCreate(asset.GetProperty("browser_download_url").GetString(), UriKind.Absolute, out var url)
                || url.Scheme != Uri.UriSchemeHttps) return null;
            return new(Version.Parse(tag.GetString()![1..]), url, match.Groups[1].Value, asset.GetProperty("size").GetInt64());
        }
        return null;
    }
}

/// <summary>Holt neue Versionen von GitHub und hält sie geprüft bereit.</summary>
public sealed class Updater(HttpClient http, Uri feed, Version current, string folder)
{
    public static readonly Uri Feed = new("https://api.github.com/repos/FinnH2008/speicherlupe/releases/latest");

    public Offer? Ready { get; private set; }
    private string? _file;

    /// <summary>Sucht und lädt. Gibt die neue Version zurück oder <c>null</c>, wenn alles aktuell ist.</summary>
    public async Task<Offer?> LookAsync(IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, feed);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Speicherlupe", current.ToString(3)));
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var answer = await http.SendAsync(request, cancel).ConfigureAwait(false);
        if (answer.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // Noch nichts veröffentlicht.
        answer.EnsureSuccessStatusCode();
        var offer = Offer.Read(await answer.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));
        if (offer is null || offer.Version <= current) return null;
        if (Ready == offer) return offer;

        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"Speicherlupe-Setup-{offer.Version}.exe");
        if (!Matches(file, offer.Sha256))
        {
            foreach (var old in Directory.EnumerateFiles(folder)) File.Delete(old);
            var partial = file + ".teil";
            using (var download = await http.GetAsync(offer.Url, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false))
            {
                download.EnsureSuccessStatusCode();
                await using var source = await download.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
                await using var target = File.Create(partial);
                var buffer = new byte[128 * 1024];
                long loaded = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                    loaded += read;
                    progress?.Report(Math.Min(1, (double)loaded / Math.Max(1, offer.Size)));
                }
            }
            if (!Matches(partial, offer.Sha256))
            {
                File.Delete(partial);
                throw new InvalidDataException("Die geladene Datei war beschädigt.");
            }
            File.Move(partial, file, true);
        }
        _file = file;
        Ready = offer;
        return offer;
    }

    /// <summary>Prüft die Datei direkt vor dem Start noch einmal.</summary>
    public string? VerifiedFile() => Ready is { } offer && _file is not null && Matches(_file, offer.Sha256) ? _file : null;

    private static bool Matches(string file, string sha256)
    {
        if (!File.Exists(file)) return false;
        using var stream = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA256.HashData(stream)) == sha256;
    }
}
