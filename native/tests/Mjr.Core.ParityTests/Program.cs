using Mjr.Core;

void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
Check(ProxyProfile.IsValid("proxy.example.com", 8080, ProxyType.Http), "valid proxy");
Check(ProxyProfile.IsValid("::1", 1080, ProxyType.Socks5), "IPv6");
foreach (var host in new[] { "", "http://example.com", "user@example.com", "example.com/path", "example com", "example.com:8080" })
    Check(!ProxyProfile.IsValid(host, 8080, ProxyType.Http), "invalid host: " + host);
Check(!ProxyProfile.IsValid("localhost", 0, ProxyType.Http), "invalid port");
Check(!ProxyProfile.IsValid("localhost", 65536, ProxyType.Http), "invalid port");
Check(!ProxyProfile.IsValid("localhost", 80, (ProxyType)99), "invalid type");
var profile = new ProxyProfile { Host = "PROXY.EXAMPLE.COM", Port = 8080, Type = ProxyType.Http };
Check(profile.Matches("proxy.example.com", 8080, ProxyType.Http), "host case insensitive");
Check(!profile.Matches("proxy.example.com", 8080, ProxyType.Socks5), "different schemes must not overwrite");
Check(AiWelcome.Suggestions.Length == 4, "welcome prompt parity");
Check(AiWelcome.ModelLabel(new AiSettings { Model = "example-model" }).Contains("example-model"), "display selected model");
var fixture = Convert.FromBase64String("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaG+qfsdAn+ofcW+SeGYZIUiu6k4Doz4/1/OLWShCtzz7B502TfSJeTdrEQPQkFOTiXZOC+D66gmrTmogyC4pl7RRUfKC3R8azdqQ=");
Check(MjrSync.DecryptBlob(fixture, "MJR-sync-é-test") == "[{\"Id\":\"test\",\"Title\":\"MJR\",\"Url\":\"https://example.com\"}]", "iOS-compatible encrypted fixture");
var item = new SyncCollections.Item("dcba45da-04d7-4eef-96a7-632f5c7fa76e", "Example", "https://example.com", DateTime.UnixEpoch.AddSeconds(1700000000), true);
Check(SyncCollections.Parse("reading-list", SyncCollections.Encode("reading-list", new[] { item })).Single() == item, "Swift reading-list wire format");
Check(SyncCollections.Merge("reading-list", new[] { item }, new[] { item with { Title = "duplicate" } }).Single() == item, "remote-first additive sync");

Check(SyncCollections.ToLocalTheme("premiumDark") == "premium-dark", "iOS theme mapping");
var testRoot = Path.Combine(Path.GetTempPath(), "mjr-parity-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(testRoot);
try
{
    var file = DownloadFileOps.Child(testRoot, testRoot, "example.txt");
    File.WriteAllText(file, "original");
    Check(!DownloadFileOps.IsInside(testRoot, testRoot + "-other"), "prefix traversal");
    try { DownloadFileOps.Child(testRoot, testRoot, "../escape"); throw new Exception("traversal allowed"); } catch (IOException) { }
    DownloadFileOps.SaveText(testRoot, file, "original", "changed");
    Check(DownloadFileOps.ReadText(testRoot, file) == "changed", "atomic text edit");
    try { DownloadFileOps.SaveText(testRoot, file, "original", "bad"); throw new Exception("overwrote changed file"); } catch (IOException) { }
    DownloadFileOps.Rename(testRoot, file, "renamed.txt");
    Check(File.Exists(Path.Combine(testRoot, "renamed.txt")), "rename");
    var originalPath = Path.Combine(testRoot, "renamed.txt");
    Check(File.Exists(DownloadFileOps.Duplicate(testRoot, originalPath)), "duplicate");
    var archive = Path.Combine(testRoot, "unsafe.zip");
    using (var zip = System.IO.Compression.ZipFile.Open(archive, System.IO.Compression.ZipArchiveMode.Create))
    {
        using var stream = zip.CreateEntry("../escape.txt").Open();
        stream.WriteByte(65);
    }
    try { DownloadFileOps.ExtractZip(testRoot, archive); throw new Exception("zip slip allowed"); } catch (IOException) { }
    Check(!Directory.Exists(Path.Combine(testRoot, "unsafe - extracted")), "failed extraction cleanup");
}
finally { Directory.Delete(testRoot, recursive: true); }

Console.WriteLine("Parity tests OK");
