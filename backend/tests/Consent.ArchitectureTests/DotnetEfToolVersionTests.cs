using System.Text.Json;
using System.Xml.Linq;

namespace Consent.ArchitectureTests;

/// <summary>
/// Công cụ dotnet-ef (dotnet-tools.json) phải cùng phiên bản với các gói EF Core (Directory.Packages.props).
/// Công cụ này sinh script cập nhật CSDL trong gói triển khai IIS; nâng EF Core mà quên nâng công cụ thì chỉ có cảnh báo, build vẫn qua.
/// </summary>
public sealed class DotnetEfToolVersionTests
{
    [Fact]
    public void DotnetEfTool_HasSameVersionAsEfCorePackages()
    {
        var tool = DotnetEfToolVersion();
        var efCorePackages = EfCorePackageVersions();

        Assert.NotEmpty(efCorePackages);
        Assert.All(efCorePackages, package => Assert.True(
            package.Version == tool,
            $"dotnet-tools.json: dotnet-ef {tool} phải cùng phiên bản với {package.Id} {package.Version} trong Directory.Packages.props."));
    }

    private static (string Id, string Version)[] EfCorePackageVersions() =>
        XDocument.Parse(ReadEmbedded("Build.Directory.Packages.props"))
            .Descendants()
            .Where(element => element.Name.LocalName == "PackageVersion")
            .Select(element => (Id: element.Attribute("Include")?.Value ?? "", Version: element.Attribute("Version")?.Value ?? ""))
            .Where(package => package.Id.StartsWith("Microsoft.EntityFrameworkCore.", StringComparison.Ordinal))
            .ToArray();

    private static string DotnetEfToolVersion()
    {
        using var manifest = JsonDocument.Parse(ReadEmbedded("Build.dotnet-tools.json"));
        return manifest.RootElement.GetProperty("tools").GetProperty("dotnet-ef").GetProperty("version").GetString() ?? "";
    }

    private static string ReadEmbedded(string name)
    {
        using var stream = typeof(DotnetEfToolVersionTests).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Không tìm thấy tài nguyên nhúng {name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
