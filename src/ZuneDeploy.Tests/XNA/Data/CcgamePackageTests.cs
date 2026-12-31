using ZuneDeploy.XNA.Data;

namespace ZuneDeploy.Tests.XNA.Data;

public class CcgamePackageTests {
    private static readonly string SamplePath = Path.Combine(AppContext.BaseDirectory, "XNA", "Data", "Samples", "ZuneGame1.ccgame");

    [Fact]
    public void ReadsMetadata() {
        var package = CcgamePackage.Read(File.ReadAllBytes(SamplePath));

        Assert.Equal(new Guid("be6fee19-5907-4d85-bf6d-dcae42ce6a19"), package.Id);
        Assert.Equal("ZuneGame1", package.Title);
        Assert.Equal("", package.Description);
        Assert.Equal("ZuneGame1.exe", package.StartupAssembly);
        Assert.Equal("Zune.v4.0.Beta", package.RuntimeToken);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, package.Thumbnail![..4]);
    }

    [Fact]
    public void ReadsFilesWithTheirPathsInTheGame() {
        var package = CcgamePackage.Read(File.ReadAllBytes(SamplePath));

        Assert.Equal(["ZuneGame1.exe"], package.Files.Select(f => f.PathInContainer));

        var exe = ReadAll(package.Files[0]);
        Assert.Equal(4096, exe.Length);
        Assert.Equal("MZ"u8.ToArray(), exe[..2]);
    }

    [Fact]
    public void RejectsDamagedFiles() {
        var data = File.ReadAllBytes(SamplePath);

        Assert.Throws<ContainerImportException>(() => CcgamePackage.Read(data[..^100]));
        Assert.Throws<ContainerImportException>(() => CcgamePackage.Read([1, 2, 3, 4]));
    }

    [Fact]
    public void ImportsAsApplicationContainer() {
        var app = ApplicationContainer.FromFile(new FileInfo(SamplePath));

        Assert.Equal("ZuneGame1", app.DisplayName);
        Assert.Equal("ZuneGame1.exe", app.EntryPoint);
        Assert.Equal(new Guid("be6fee19-5907-4d85-bf6d-dcae42ce6a19"), app.ContainerId);
        Assert.Single(app.Files);
        Assert.NotNull(app.Thumbnail);
    }

    private static byte[] ReadAll(ContainerFile file) {
        using var stream = file.Open();
        var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
