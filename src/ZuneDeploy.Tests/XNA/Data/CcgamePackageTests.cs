using ZuneDeploy.XNA.Data;

namespace ZuneDeploy.Tests.XNA.Data;

public class CcgamePackageTests {
    private static readonly string SamplePath = Path.Combine(AppContext.BaseDirectory, "XNA", "Data", "Samples", "ZuneBall.ccgame");

    [Fact]
    public void ReadsMetadata() {
        var package = CcgamePackage.Read(File.ReadAllBytes(SamplePath));

        Assert.Equal(new Guid("06689f35-5180-4d4e-933f-b4cb7919d8a7"), package.Id);
        Assert.Equal("testZuneGame", package.Title);
        Assert.Equal("", package.Description);
        Assert.Equal("testZuneGame.exe", package.StartupAssembly);
        Assert.Equal("Zune.v4.0.Beta", package.RuntimeToken);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, package.Thumbnail![..4]);
    }

    [Fact]
    public void ReadsFilesWithTheirPathsInTheGame() {
        var package = CcgamePackage.Read(File.ReadAllBytes(SamplePath));

        Assert.Equal(["testZuneGame.exe", "Content\\firstTexture.xnb"], package.Files.Select(f => f.PathInContainer));

        var exe = ReadAll(package.Files[0]);
        Assert.Equal(8192, exe.Length);
        Assert.Equal("MZ"u8.ToArray(), exe[..2]);

        var texture = ReadAll(package.Files[1]);
        Assert.Equal(18041, texture.Length);
        Assert.Equal("XN"u8.ToArray(), texture[..2]);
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

        Assert.Equal("testZuneGame", app.DisplayName);
        Assert.Equal("testZuneGame.exe", app.EntryPoint);
        Assert.Equal(new Guid("06689f35-5180-4d4e-933f-b4cb7919d8a7"), app.ContainerId);
        Assert.Equal(2, app.Files.Count);
        Assert.NotNull(app.Thumbnail);
    }

    private static byte[] ReadAll(ContainerFile file) {
        using var stream = file.Open();
        var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
