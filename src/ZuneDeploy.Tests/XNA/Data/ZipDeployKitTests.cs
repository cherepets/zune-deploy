using ZuneDeploy.XNA.Data;

namespace ZuneDeploy.Tests.XNA.Data;

public class ZipDeployKitTests {
    private static readonly string SamplePath = Path.Combine(AppContext.BaseDirectory, "XNA", "Data", "Samples", "ZuneGame1 [Deploy Kit].zip");

    [Fact]
    public void ReadsMetadata() {
        var app = ApplicationContainer.FromFile(new FileInfo(SamplePath));

        Assert.Equal(new Guid("be6fee19-5907-4d85-bf6d-dcae42ce6a19"), app.ContainerId);
        Assert.Equal("ZuneGame1", app.DisplayName);
        Assert.Equal("Sample application", app.Description);
        Assert.Equal("ZuneGame1.exe", app.EntryPoint);
        Assert.Equal(DeviceCompatibility.ZUNE_HD_ONLY, app.Compatibility);
        Assert.Equal(RuntimeContainer.DefaultRuntimeToken, app.RuntimeToken);
    }

    [Fact]
    public void ReadsFilesFromSourceFolder() {
        var app = ApplicationContainer.FromFile(new FileInfo(SamplePath));

        Assert.Equal(["ZuneGame1.exe"], app.Files.Select(f => f.PathInContainer));

        var exe = ReadAll(app.Files.Single(f => f.PathInContainer == "ZuneGame1.exe"));
        Assert.Equal(4096, exe.Length);
        Assert.Equal("MZ"u8.ToArray(), exe[..2]);
    }

    [Fact]
    public void ReadsThumbnail() {
        var app = ApplicationContainer.FromFile(new FileInfo(SamplePath));

        var thumbnail = ReadAll(app.Thumbnail!);
        Assert.Equal(2899, thumbnail.Length);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, thumbnail[..4]);
    }

    [Fact]
    public void RejectsDamagedFiles() {
        var data = File.ReadAllBytes(SamplePath);

        Assert.Throws<ContainerImportException>(() => ApplicationContainer.FromFile(WriteTempFile(data[..^100], ".zip")));
        Assert.Throws<ContainerImportException>(() => ApplicationContainer.FromFile(WriteTempFile([1, 2, 3, 4], ".zip")));
    }

    private static FileInfo WriteTempFile(byte[] data, string extension) {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + extension);
        File.WriteAllBytes(path, data);
        return new FileInfo(path);
    }

    private static byte[] ReadAll(ContainerFile file) {
        using var stream = file.Open();
        var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
